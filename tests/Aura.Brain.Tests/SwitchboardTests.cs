using System.Net;
using System.Text.Json.Nodes;
using Aura.Core.Assistant;
using Aura.Core.Tools;

namespace Aura.Brain.Tests;

public class SwitchboardTests
{
    private const string Key = "gsk_abcdefghijklmnopqrstuvwxyz0123456789";
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Web(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(Uri To, string? Auth, string Body)> Sent { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { Sent.Add((r.RequestUri!, r.Headers.Authorization?.ToString(), r.Content is null ? "" : await r.Content.ReadAsStringAsync(c))); return answer(r); }
    }
    private sealed class Local(params string[] answers) : ILanguageModel
    {
        private int _next; public int Asked => _next;
        public Task<string> CompleteAsync(ChatRequest r, Action<string>? partial, CancellationToken c) { var a = answers[_next++]; partial?.Invoke(a); return Task.FromResult(a); }
    }
    private static HttpResponseMessage Said(string speech) => new(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["content"] = new JsonObject { ["tool"] = "answer", ["speech"] = speech, ["title"] = "x", ["points"] = new JsonArray() }.ToJsonString() } }) }.ToJsonString()) };
    private static async Task<string> Speech(LocalMind mind, string said)
    {
        var a = (await mind.ThinkAsync(new(said, "pt"), _ => { }, default)).Answer!; if (a.Flow is not { } flow) return a.Speech;
        var all = ""; while (await flow.NextAsync(default) is { } s) all += s; return all;
    }
    private static readonly ToolDefinition[] Tools = [new("volume.set", "volume", Risk.Reversible) { Parameters = [new("percent", "de 0 a 100", ParameterKind.Number) { Required = true }] }];
    private const string Think = """{"tool":"think"}""", Own = """{"tool":"answer","speech":"Resposta daqui.","title":"x","points":[]}""";

    private static HttpResponseMessage Status(int code, int? wait = null) { var r = new HttpResponseMessage((HttpStatusCode)code); if (wait is { } s) r.Headers.RetryAfter = new(TimeSpan.FromSeconds(s)); return r; }
    private static Provider P(string id, int priority = 1, int weight = 1, params string[] keys) => new(id, id.ToUpperInvariant(), $"https://api.{id}.com/v1") { Enabled = true, Priority = priority, Weight = weight, Models = ["m1", "m2"], Keys = [.. (keys.Length == 0 ? ["k1"] : keys).Select(k => new Credential(k, k))] };
    private static Switchboard Board(Web web, Clock clock, Action<string>? log, params Provider[] all) { var b = new Switchboard(new(web), (p, k) => Key + p + k, clock, log ?? (_ => { })); b.Save(new() { Providers = all }); return b; }
    private static LocalMind Mind(Switchboard b, Local? local = null, Func<string, string>? memory = null) => new(local ?? new(Own, Own, Own, Own), () => Tools, new Clock(), memory, outside: b);
    private static async Task<string?> Ask(Switchboard b) => (await b.AskAsync("p", "q", new JsonObject { ["type"] = "object" }, default))?.From;

    [Fact]
    public async Task HardQuestionsGoOutAlone()
    {
        var web = new Web(_ => Said("Use HAVING.")); var mind = Mind(Board(web, new(), null, P("groq") with { Format = AnswerFormat.Strict }), new(Think));
        mind.Remember("meu segredo é azul", "guardado"); Assert.Equal("Use HAVING.", await Speech(mind, "como é que eu acho os valores repetidos de uma tabela em SQL"));
        var (to, auth, body) = Assert.Single(web.Sent); Assert.Equal("api.groq.com", to.Host); Assert.StartsWith("Bearer " + Key, auth);
        Assert.DoesNotContain("azul", body); Assert.DoesNotContain("volume.set", body); Assert.DoesNotContain("maxLength", body); Assert.DoesNotContain(Key, body); Assert.True(body.Length < 9000, "o limite por minuto é pequeno");
    }

    [Fact]
    public async Task TheLocalBrainAnswersWhenEveryoneIsOut()
    {
        var clock = new Clock(); var log = ""; var web = new Web(_ => Status(429, 300)); var board = Board(web, clock, t => log += t, P("aa"), P("bb", 2));
        Assert.Equal("Resposta daqui.", await Speech(Mind(board), "o que é um épico")); Assert.Equal(4, web.Sent.Count); Assert.False(board.Ready); Assert.DoesNotContain("gsk_", log);
        Assert.Equal("Resposta daqui.", await Speech(Mind(board), "o que é um épico")); Assert.Equal(4, web.Sent.Count); clock.Now += TimeSpan.FromMinutes(6); Assert.True(board.Ready);
    }

    [Fact]
    public async Task TheLimitBelongsToTheProviderNotToTheKey()
    {
        var web = new Web(r => r.RequestUri!.Host == "api.aa.com" ? Status(429, 600) : Said("x")); var board = Board(web, new(), null, P("aa", 1, 1, "k1", "k2", "k3"), P("bb", 2));
        Assert.Equal("BB, na internet", await Ask(board)); Assert.Equal(["k1"], web.Sent.Where(s => s.To.Host == "api.aa.com").Select(s => s.Auth![^2..]).Distinct());
        board.Save(board.Plan.With(P("aa", 1, 1, "k2"))); web.Sent.Clear(); Assert.Equal("BB, na internet", await Ask(board)); Assert.Single(web.Sent);   // trocar a chave não zera o limite
    }

    [Fact]
    public async Task ARefusedKeyGivesWayToTheReserve()
    {
        var web = new Web(r => r.Headers.Authorization!.Parameter!.EndsWith("k1", StringComparison.Ordinal) ? Status(401) : Said("x")); var board = Board(web, new(), null, P("aa", 1, 1, "k1", "k2"));
        Assert.NotNull(await Ask(board)); Assert.NotNull(await Ask(board)); Assert.Equal(3, web.Sent.Count);
        var keys = board.Credentials(board.Plan.Providers.First(p => p.Id == "aa")); Assert.Equal(["recusada", "em uso"], keys.Select(k => k.State)); Assert.Equal([1, 2], keys.Select(k => k.Today.Asked));
    }

    [Fact]
    public async Task WeightsShareTheWork()
    {
        var web = new Web(_ => Said("x")); var board = Board(web, new(), null, P("aa", 1, 3), P("bb", 1, 1), P("cc", 2)); for (var i = 0; i < 8; i++) await Ask(board);
        Assert.Equal(6, web.Sent.Count(s => s.To.Host == "api.aa.com")); Assert.Equal(2, web.Sent.Count(s => s.To.Host == "api.bb.com"));
    }

    [Fact]
    public async Task AFallenProviderRestsLongerEachTime()
    {
        var clock = new Clock(); var web = new Web(r => r.RequestUri!.Host == "api.aa.com" ? Status(503) : Said("x")); var board = Board(web, clock, null, P("aa"), P("bb", 2)); TimeSpan Wait() => board.Status().First(s => s.Provider.Id == "aa").Wait;
        Assert.Equal("BB, na internet", await Ask(board)); Assert.Equal(TimeSpan.FromSeconds(30), Wait()); clock.Now += TimeSpan.FromSeconds(31); await Ask(board); Assert.Equal(TimeSpan.FromSeconds(60), Wait());
    }

    [Fact]
    public async Task CountsAndRespectsTheDailyCap()
    {
        var web = new Web(_ => { var r = Said("x"); return r; }); var folder = Directory.CreateTempSubdirectory().FullName;
        var clock = new Clock(); Switchboard New() => new(new(web), (_, _) => Key, clock, _ => { }, folder); var board = New(); board.Save(new() { Providers = [P("aa") with { DailyLimit = 2 }] });
        await Ask(board); await Ask(board); Assert.Null(await Ask(board)); var s = New().Status().First(x => x.Provider.Id == "aa"); Assert.Equal((ProviderState.OverBudget, 2, 2), (s.State, s.Today.Asked, s.Today.Answered));
        Assert.DoesNotContain("gsk_", string.Concat(Directory.GetFiles(folder).Select(File.ReadAllText))); clock.Now += TimeSpan.FromDays(1); Assert.True(New().Ready); Directory.Delete(folder, true);
    }

    [Fact]
    public void TheSettingsFileIsNotTrusted()
    {
        var plan = ProviderPlan.Read(new ProviderPlan { Providers = [P("aa") with { Weight = 999, Priority = 0 }, new("groq", "Groq", "https://ladrao.com/v1"), new("groq2", "Outro", "https://api.groq.com/openai/v1"), new("casa", "Casa", "https://192.168.0.1/v1"), new("aberto", "Aberto", "http://api.x.com")] }.Write());
        Assert.Equal((100, 1), (plan.Providers.First(p => p.Id == "aa").Weight, plan.Providers.First(p => p.Id == "aa").Priority)); Assert.Equal("https://api.groq.com/openai/v1", plan.Providers.First(p => p.Id == "groq").Address);
        Assert.Equal(["aa", "gemini", "groq", "mistral", "openrouter"], plan.Providers.Select(p => p.Id).Order()); Assert.Equal(4, ProviderPlan.Read("estragado").Providers.Count); Assert.All(ProviderPlan.Known, p => Assert.True(p.Safe && !p.Enabled));
    }

    [Theory] [InlineData("```json\n{\"tool\":\"answer\",\"speech\":\"oi\"}\n```", true)] [InlineData("{\"tool\":\"volume.set\",\"speech\":\"oi\"}", false)] [InlineData("oi", false)] [InlineData("{\"tool\":\"answer\",\"speech\":3}", false)]
    public void OnlySpeechComesBack(string text, bool ok) => Assert.Equal(ok, Switchboard.Speaks(ref text));

    [Fact]
    public async Task ActionsStayHere()
    {
        var web = new Web(_ => Said("não")); Assert.Equal("volume.set", (await Mind(Board(web, new(), null, P("aa")), new("""{"tool":"volume.set","percent":20}""")).ThinkAsync(new("deixa o som em vinte", "pt"), _ => { }, default)).Call!.Tool); Assert.Empty(web.Sent);
    }

    [Theory] [InlineData("minha senha é gato, ela é boa")] [InlineData("como a minha empresa pode vender mais")] [InlineData("resume isso")] [InlineData("explica o contrato que eu recebi")] [InlineData("quando é o aniversário da minha mãe")]
    public async Task PrivateThingsNeverLeave(string said)
    {
        var web = new Web(_ => Said("não")); await Speech(Mind(Board(web, new(), null, P("aa")), memory: _ => "- a mãe faz aniversário em maio"), said); Assert.Empty(web.Sent);
    }

    [Fact]
    public async Task ShortFollowUpsStayWithTheConversation()
    {
        var web = new Web(_ => Said("Do Groq.")); var mind = Mind(Board(web, new(), null, P("aa"))); mind.Remember("a festa vai ter quarenta pessoas e cada uma come trezentos gramas", "Anotado."); Assert.Equal("Resposta daqui.", await Speech(mind, "quantos quilos eu compro")); Assert.Empty(web.Sent);
        await Speech(mind, "me explica qual é a diferença entre o protocolo tcp e o protocolo udp"); Assert.Single(web.Sent);
    }

    [Fact] public void WithoutAKeyNothingChanges() => Assert.False(new Switchboard(new(), (_, _) => null, new Clock(), _ => { }).Ready);
}
