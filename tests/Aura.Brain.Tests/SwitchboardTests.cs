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
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { var body = r.Content is null ? "" : await r.Content.ReadAsStringAsync(c); lock (Sent) Sent.Add((r.RequestUri!, r.Headers.Authorization?.ToString(), body)); return answer(r); }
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
        Assert.Equal("BB, na internet", await Ask(board)); Assert.Equal(2, web.Sent.Count(s => s.To.Host == "api.aa.com"));   // uma tentativa por modelo, e não por chave
        board.Save(board.Plan.With(P("aa", 1, 1, "k2"))); web.Sent.Clear(); Assert.Equal("BB, na internet", await Ask(board)); Assert.Single(web.Sent);   // trocar a chave não zera o limite
    }

    [Fact]
    public async Task ARefusedKeyGivesWayToTheReserve()
    {
        var web = new Web(r => r.Headers.Authorization!.Parameter!.EndsWith("k1", StringComparison.Ordinal) ? Status(401) : Said("x")); var board = Board(web, new(), null, P("aa", 1, 1, "k1", "k2"));
        Assert.NotNull(await Ask(board)); Assert.NotNull(await Ask(board)); Assert.Equal(3, web.Sent.Count);
        var keys = board.Credentials(board.Plan.Providers.First(p => p.Id == "aa")); Assert.Equal(["recusada, tento em 24 h", "disponível"], keys.Select(k => k.State)); Assert.Equal([1, 2], keys.Select(k => k.Today.Asked));
    }

    private static Provider Keys(KeyStrategy how, params (string Id, string Org)[] keys) => P("groq") with { Address = "https://api.groq.com/openai/v1", Strategy = how, Models = ["m1"], Keys = [.. keys.Select(k => new Credential(k.Id, k.Id) { Organization = k.Org })] };
    private static HttpResponseMessage Quota(HttpResponseMessage r, int day, int minute = 0) { r.Headers.Add("x-ratelimit-limit-requests", $"{day}"); if (minute > 0) r.Headers.Add("x-ratelimit-limit-tokens", $"{minute}"); return r; }
    private static string[] Used(Web web) => [.. web.Sent.Select(s => s.Auth![^2..])];

    [Fact]
    public async Task KeysOfOneOrganizationTakeTurns()
    {
        var web = new Web(_ => Said("x")); var board = Board(web, new(), null, Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "Minha"), ("k3", "outra"))); for (var i = 0; i < 4; i++) await Ask(board);
        Assert.Equal(["k1", "k2", "k1", "k2"], Used(web)); Assert.Equal(["disponível", "disponível", "reserva"], board.Credentials(board.Plan.Providers[0]).Select(k => k.State));
    }

    [Fact]
    public async Task MoreKeysAreNotMoreQuota()
    {
        var clock = new Clock(); var web = new Web(_ => Quota(Said("x"), 5)); var board = Board(web, clock, null, Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "minha"), ("k3", "outra"))); for (var i = 0; i < 12; i++) await Ask(board);
        Assert.Equal(5, web.Sent.Count); Assert.Equal(ProviderState.Limited, board.Status()[0].State); board.Save(board.Plan.With(Keys(KeyStrategy.RoundRobin, ("k3", "outra")))); Assert.Null(await Ask(board));
        clock.Now += TimeSpan.FromHours(10); Assert.True(board.Ready);
    }

    [Fact]
    public async Task OrganizationsAreMeasuredAndWarnNearTheLimit()
    {
        var log = ""; var web = new Web(_ => Quota(Said("x"), 10)); var board = Board(web, new(), t => log += t, Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "minha"), ("k3", "outra"))); for (var i = 0; i < 7; i++) await Ask(board); Assert.DoesNotContain("perto", log); await Ask(board);
        var orgs = board.Organizations(board.Plan.Providers[0]); Assert.Contains("perto do limite do dia, 8 de 10", log); Assert.Equal([("minha", true, 2, 8), ("outra", false, 1, 0)], orgs.Select(o => (o.Name, o.Active, o.Keys, o.Today.Asked))); Assert.Equal("em uso, perto do limite: 80%", orgs[0].Describe()); Assert.Equal("reserva", orgs[1].Describe());
        board.Save(board.Plan.With(Keys(KeyStrategy.RoundRobin, ("k3", "outra"), ("k1", "minha")))); web.Sent.Clear(); await Ask(board); Assert.Equal(["k3"], Used(web));   // a prioridade é da pessoa
        for (var i = 0; i < 5; i++) await Ask(board); Assert.Equal(2, web.Sent.Count);                                                                                             // e a conta do dia continua
    }

    [Fact]
    public async Task ARestartDoesNotForgetLimitsAndRests()
    {
        var folder = Directory.CreateTempSubdirectory().FullName; var clock = new Clock(); var web = new Web(_ => Quota(Said("x"), 2)); Switchboard New() => new(new(web), (_, k) => Key + k, clock, _ => { }, folder);
        var board = New(); board.Save(new() { Providers = [Keys(KeyStrategy.RoundRobin, ("k1", ""), ("k2", ""))] }); await Ask(board); await Ask(board); Assert.Null(await Ask(New())); Assert.Equal(2, web.Sent.Count); Assert.Equal(ProviderState.Limited, New().Status()[0].State);
        clock.Now += TimeSpan.FromHours(10); var down = new Web(_ => Status(503)); board = new(new(down), (_, k) => Key + k, clock, _ => { }, folder); await Ask(board); Assert.Equal(ProviderState.Resting, New().Status()[0].State);
        File.WriteAllText(Path.Combine(folder, "provedores-estado.json"), "cortado"); Assert.True(New().Ready); Directory.Delete(folder, true);
    }

    [Theory] [InlineData("a festa vai ter quarenta pessoas")] [InlineData("hoje o dia foi bem cansativo")]
    public async Task RemarksDoNotSpendTheQuota(string said) { var web = new Web(_ => Said("não")); await Speech(Mind(Board(web, new(), null, P("aa"))), said); Assert.Empty(web.Sent); }

    [Fact]
    public async Task ManyAtOnceStayInsideTheSharedQuota()
    {
        var web = new Web(_ => Quota(Said("x"), 10)); var board = Board(web, new(), null, Keys(KeyStrategy.RoundRobin, ("k1", ""), ("k2", ""), ("k3", ""))); await Ask(board); await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => Ask(board)))); Assert.Equal(10, web.Sent.Count);
    }

    /// <summary>De ponta a ponta por HTTP de verdade, com um serviço local que recusa, limita, cai e volta.</summary>
    [Fact]
    public async Task EndToEndOverRealHttp()
    {
        using var server = new HttpListener(); var port = 20000 + Random.Shared.Next(20000); server.Prefixes.Add($"http://127.0.0.1:{port}/"); server.Start(); var seen = new List<string>();
        var serving = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext c; try { c = await server.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                var key = c.Request.Headers["Authorization"]![^2..]; var body = JsonNode.Parse(await new StreamReader(c.Request.InputStream, System.Text.Encoding.UTF8).ReadToEndAsync())!; var model = body["model"]!.GetValue<string>(); lock (seen) seen.Add(key + model);
                c.Response.Headers["x-ratelimit-limit-requests"] = "100"; if (key == "k1") c.Response.StatusCode = 401; else if (model == "m1") { c.Response.StatusCode = 429; c.Response.Headers["Retry-After"] = "120"; }
                else { var ok = System.Text.Encoding.UTF8.GetBytes(await Said("Resposta de fora.").Content.ReadAsStringAsync()); await c.Response.OutputStream.WriteAsync(ok); } c.Response.Close();
            }
        });
        var clock = new Clock(); var board = new Switchboard(new(new ToHere(port)), (_, k) => Key + k, clock, _ => { }); board.Save(new() { Providers = [Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "minha")) with { Models = ["m1", "m2"] }] });
        Assert.Equal("Resposta de fora.", await Speech(Mind(board), "me explica o que é um banco de dados relacional")); Assert.Equal(["k1m1", "k2m1", "k2m2"], seen); Assert.Equal(["respondeu", "erro 429", "erro 401"], board.History().Select(e => e.Result));
        server.Stop(); await serving; Assert.Equal("Resposta daqui.", await Speech(Mind(board), "me explica o que é um banco de dados relacional")); Assert.Equal(ProviderState.Resting, board.Status()[0].State);
    }
    private sealed class ToHere(int port) : DelegatingHandler(new HttpClientHandler { UseProxy = false }) { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { r.RequestUri = new($"http://127.0.0.1:{port}{r.RequestUri!.AbsolutePath}"); return base.SendAsync(r, c); } }

    [Fact]
    public async Task TheWatchFindsAndRecoversKeys()
    {
        var bad = true; var web = new Web(r => r.Headers.Authorization!.Parameter!.EndsWith("k1", StringComparison.Ordinal) && bad ? Status(401) : new(HttpStatusCode.OK) { Content = new StringContent("""{"data":[{"id":"m1"}]}""") }); var board = Board(web, new(), null, Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "outra")));
        await board.WatchAsync(default); Assert.All(web.Sent, s => Assert.EndsWith("/models", s.To.AbsolutePath)); Assert.Equal([false, true], board.Organizations(board.Plan.Providers[0]).Select(o => o.Active)); Assert.Equal(0, board.Status()[0].Today.Asked);
        bad = false; await board.WatchAsync(default); Assert.Equal([true, false], board.Organizations(board.Plan.Providers[0]).Select(o => o.Active)); Assert.All(board.Credentials(board.Plan.Providers[0]), k => Assert.NotNull(k.Checked));
    }

    [Fact]
    public async Task AFallenServiceDoesNotCondemnTheKeys()
    {
        var board = Board(new Web(_ => Status(503)), new(), null, Keys(KeyStrategy.RoundRobin, ("k1", ""))); await board.WatchAsync(default); Assert.True(board.Ready);
    }

    [Fact]
    public async Task WhenGroqRunsOutMuseAnswersInItsOwnWay()
    {
        var web = new Web(r => r.RequestUri!.Host == "api.groq.com" ? Status(429, 3600) : Quota(Said("Do Muse."), 1)); var muse = ProviderPlan.Known.First(p => p.Id == "muse") with { Enabled = true, Keys = [new("k9", "minha conta")] };
        var board = Board(web, new(), null, Keys(KeyStrategy.RoundRobin, ("k1", "")), muse); Assert.Equal(ProviderState.Blocked, board.Status().First(s => s.Provider.Id == "muse").State);
        Assert.Null(await Ask(board)); Assert.DoesNotContain(web.Sent, s => s.To.Host == "api.meta.ai"); web.Sent.Clear(); board.Save(board.Plan with { FreeOnly = false }); const string said = "me explica qual é a diferença entre o Scrum e o Kanban"; Assert.Equal("Do Muse.", await Speech(Mind(board), said)); Assert.Equal("Do Muse.", await Speech(Mind(board), said));
        Assert.Equal(["api.meta.ai", "api.meta.ai"], web.Sent.Select(s => s.To.Host));   // o 1 do Muse é por minuto, e não a cota do dia
        var body = JsonNode.Parse(web.Sent[0].Body)!; Assert.Equal(("muse-ember-1.1", "medium", "json_schema"), (body["model"]!.GetValue<string>(), body["reasoning_effort"]!.GetValue<string>(), body["response_format"]!["type"]!.GetValue<string>())); Assert.Null(body["temperature"]); Assert.Null(body["include_reasoning"]);
        Assert.Equal(100, board.Plan.Providers.First(p => p.Id == "muse").DailyLimit);
    }

    [Fact]
    public async Task FreeOnlySkipsThePaidModels()
    {
        var web = new Web(_ => Said("x")); var router = ProviderPlan.Known.First(p => p.Id == "openrouter") with { Enabled = true, Models = ["a/caro", "a/leve:free"], Keys = [new("k1", "k1")] }; var board = Board(web, new(), null, router); await Ask(board); Assert.Contains("a/leve:free", Assert.Single(web.Sent).Body);
        Assert.True(ProviderPlan.Read("{\"Providers\":[]}").FreeOnly); Assert.True(ProviderPlan.Read("estragado").FreeOnly);
    }

    [Fact]
    public async Task TheConversationSurvivesAKeyChange()
    {
        var web = new Web(r => r.Headers.Authorization!.Parameter!.EndsWith("k1", StringComparison.Ordinal) ? Status(401) : Said("Do reserva.")); var local = new Local(Think, """{"tool":"answer","speech":"Lembro do Kanban.","title":"x","points":[]}"""); var mind = Mind(Board(web, new(), null, Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "outra"))), local);
        const string said = "me explica qual é a diferença entre o Scrum e o Kanban"; Assert.Equal("Do reserva.", await Speech(mind, said)); mind.Remember(said, "Do reserva."); Assert.Contains("Kanban", mind.Lately()); Assert.Equal("Lembro do Kanban.", await Speech(mind, "e qual você prefere"));
    }

    [Fact]
    public async Task TokensPerMinuteAreSharedToo()
    {
        var clock = new Clock(); var web = new Web(_ => { var r = Said("x"); r.Content = new StringContent(r.Content.ReadAsStringAsync().Result[..^1] + ",\"usage\":{\"prompt_tokens\":300,\"completion_tokens\":100}}"); return Quota(r, 100, 800); });
        var board = Board(web, clock, null, Keys(KeyStrategy.RoundRobin, ("k1", ""), ("k2", ""))); for (var i = 0; i < 5; i++) await Ask(board); Assert.Equal(2, web.Sent.Count); clock.Now += TimeSpan.FromSeconds(61); Assert.NotNull(await Ask(board));
    }

    [Fact]
    public async Task AnotherOrganizationOnlyReplacesARefusedOne()
    {
        var clock = new Clock(); var web = new Web(r => r.Headers.Authorization!.Parameter!.EndsWith("k3", StringComparison.Ordinal) ? Said("x") : Status(401)); var board = Board(web, clock, null, Keys(KeyStrategy.RoundRobin, ("k1", "minha"), ("k2", "minha"), ("k3", "outra")));
        Assert.NotNull(await Ask(board)); Assert.Equal(["k1", "k2", "k3"], Used(web).Order());
    }

    [Fact]
    public async Task StrategiesPickTheKey()
    {
        var web = new Web(_ => Said("x")); var board = Board(web, new(), null, Keys(KeyStrategy.Failover, ("k1", ""), ("k2", ""))); await Ask(board); await Ask(board); Assert.Equal(["k1", "k1"], Used(web));
        var heavy = new Web(r => { var a = Said("x"); if (r.Headers.Authorization!.Parameter!.EndsWith("k1", StringComparison.Ordinal)) a.Content = new StringContent(a.Content.ReadAsStringAsync().Result[..^1] + ",\"usage\":{\"prompt_tokens\":900,\"completion_tokens\":1}}"); return a; });
        board = Board(heavy, new(), null, Keys(KeyStrategy.LeastUsed, ("k1", ""), ("k2", ""))); for (var i = 0; i < 3; i++) await Ask(board); Assert.Equal(["k1", "k2", "k2"], Used(heavy));
        board.Save(board.Plan.With(Keys(KeyStrategy.LeastUsed, ("k1", ""), ("k2", "")) with { Keys = [new("k1", "k1"), new("k2", "k2") { Enabled = false }] })); await Ask(board); Assert.Equal("k1", Used(heavy)[^1]);
    }

    [Theory] [InlineData(401, 2, 23)] [InlineData(403, 2, 0.9)] [InlineData(500, 1, 0)] [InlineData(502, 1, 0)] [InlineData(503, 1, 0)] [InlineData(413, 1, 0)] [InlineData(400, 1, 0.9)]
    public async Task EveryErrorHasItsOwnTreatment(int code, int asked, double hoursOut)
    {
        var clock = new Clock(); var web = new Web(_ => Status(code)); var board = Board(web, clock, null, Keys(KeyStrategy.RoundRobin, ("k1", ""), ("k2", ""))); Assert.Null(await Ask(board)); Assert.Equal(asked, web.Sent.Count);   // nunca em laço
        if (hoursOut > 0) { clock.Now += TimeSpan.FromHours(hoursOut); Assert.False(board.Ready); clock.Now += TimeSpan.FromHours(1.1); } else clock.Now += TimeSpan.FromSeconds(31); Assert.True(board.Ready);
        Assert.All(board.History(), e => Assert.Equal($"erro {code}", e.Result));
    }

    [Fact]
    public async Task HistoryHasNumbersAndNoSecrets()
    {
        var folder = Directory.CreateTempSubdirectory().FullName; var web = new Web(_ => Said("resposta secreta")); Switchboard New() => new(new(web), (_, _) => Key, new Clock(), _ => { }, folder); var board = New(); board.Save(new() { Providers = [Keys(KeyStrategy.RoundRobin, ("k1", ""))] });
        for (var i = 0; i < 3; i++) await board.AskAsync("p", "pergunta secreta", new JsonObject(), default); var again = New(); Assert.Equal(3, again.History().Count); Assert.Equal(("respondeu", "k1", "m1"), (again.History()[0].Result, again.History()[0].Key, again.History()[0].Model));
        var total = again.Credentials(again.Plan.Providers[0])[0].Total; Assert.Equal(3, total.Answered); Assert.NotNull(total.LastUsed); var files = string.Concat(Directory.GetFiles(folder).Select(File.ReadAllText)); Assert.DoesNotContain("secreta", files); Assert.DoesNotContain("gsk_", files); Directory.Delete(folder, true);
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
        Assert.Equal(["aa", "gemini", "groq", "muse", "openrouter"], plan.Providers.Select(p => p.Id).Order()); Assert.Equal(4, ProviderPlan.Read("estragado").Providers.Count); Assert.All(ProviderPlan.Known, p => Assert.True(p.Safe && !p.Enabled));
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
