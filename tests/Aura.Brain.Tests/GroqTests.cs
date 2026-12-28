using System.Net;
using System.Text.Json.Nodes;
using Aura.Core.Assistant;
using Aura.Core.Tools;

namespace Aura.Brain.Tests;

public class GroqTests
{
    private const string Key = "gsk_abcdefghijklmnopqrstuvwxyz0123456789";
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Web(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(Uri? To, string? Auth, string Body)> Sent { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { Sent.Add((r.RequestUri, r.Headers.Authorization?.ToString(), r.Content is null ? "" : await r.Content.ReadAsStringAsync(c))); return answer(); }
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

    [Fact]
    public async Task HardQuestionsGoOutAlone()
    {
        var web = new Web(() => Said("Use HAVING.")); var mind = new LocalMind(new Local(Think), () => Tools, new Clock(), said => "", groq: new(new(web), () => Key, new Clock(), _ => { }));
        mind.Remember("meu segredo é azul", "guardado"); Assert.Equal("Use HAVING.", await Speech(mind, "como acho valores repetidos em SQL"));
        var (to, auth, body) = Assert.Single(web.Sent); Assert.Equal(Groq.Host, to!.Host); Assert.Equal("Bearer " + Key, auth);
        Assert.DoesNotContain("azul", body); Assert.DoesNotContain("volume.set", body); Assert.DoesNotContain("maxLength", body); Assert.DoesNotContain(Key, body); Assert.True(body.Length < 9000, "o limite por minuto é pequeno");
    }

    [Fact]
    public async Task TheLocalBrainAnswersWhenTheLimitEnds()
    {
        var clock = new Clock(); var log = ""; var web = new Web(() => { var r = new HttpResponseMessage((HttpStatusCode)429); r.Headers.RetryAfter = new(TimeSpan.FromMinutes(5)); return r; });
        var groq = new Groq(new(web), () => Key, clock, t => log += t); var mind = new LocalMind(new Local(Own, Own, Own), () => Tools, clock, groq: groq);
        Assert.Equal("Resposta daqui.", await Speech(mind, "o que é um épico")); Assert.False(groq.Ready); Assert.Contains("limite", log); Assert.DoesNotContain("gsk_", log);
        Assert.Equal("Resposta daqui.", await Speech(mind, "o que é um épico")); Assert.Equal(Groq.Minds.Length, web.Sent.Count);
        clock.Now += TimeSpan.FromMinutes(6); Assert.True(groq.Ready);
    }

    [Fact]
    public async Task AnotherModelOfTheSameAccountTakesOver()
    {
        var first = true; var web = new Web(() => { if (!first) return Said("Do segundo."); first = false; return new((HttpStatusCode)429); }); var groq = new Groq(new(web), () => Key, new Clock(), _ => { });
        Assert.Equal("Do segundo.", await Speech(new(new Local(Think), () => Tools, new Clock(), groq: groq), "o que é um épico")); Assert.True(groq.Ready);
        Assert.Contains(Groq.Minds[0], web.Sent[0].Body); Assert.Contains(Groq.Minds[1], web.Sent[1].Body); Assert.Equal(web.Sent[0].Auth, web.Sent[1].Auth);
    }

    [Fact]
    public async Task ARefusedKeyIsNotInsistedOn()
    {
        var web = new Web(() => new(HttpStatusCode.Unauthorized)); var groq = new Groq(new(web), () => Key, new Clock(), _ => { });
        Assert.Equal("Resposta daqui.", await Speech(new(new Local(Own), () => Tools, new Clock(), groq: groq), "o que é um épico")); Assert.Single(web.Sent); Assert.False(groq.Ready); groq.Retry(); Assert.True(groq.Ready);
    }

    [Fact]
    public async Task ActionsStayHere()
    {
        var web = new Web(() => Said("não")); var mind = new LocalMind(new Local("""{"tool":"volume.set","percent":20}"""), () => Tools, new Clock(), groq: new(new(web), () => Key, new Clock(), _ => { }));
        Assert.Equal("volume.set", (await mind.ThinkAsync(new("deixa o som em vinte", "pt"), _ => { }, default)).Call!.Tool); Assert.Empty(web.Sent);
    }

    [Theory] [InlineData("minha senha é gato, ela é boa")] [InlineData("como a minha empresa pode vender mais")] [InlineData("resume isso")] [InlineData("explica o contrato que eu recebi")]
    public async Task PrivateThingsNeverLeave(string said)
    {
        var web = new Web(() => Said("não")); var mind = new LocalMind(new Local(Own, Own, Own), () => Tools, new Clock(), groq: new(new(web), () => Key, new Clock(), _ => { }));
        await Speech(mind, said); Assert.Empty(web.Sent);
    }

    [Fact]
    public async Task WhatSheRemembersStaysHere()
    {
        var web = new Web(() => Said("não")); var mind = new LocalMind(new Local(Own), () => Tools, new Clock(), _ => "- a mãe faz aniversário em maio", groq: new(new(web), () => Key, new Clock(), _ => { }));
        await Speech(mind, "quando é o aniversário da minha mãe"); Assert.Empty(web.Sent);
    }

    [Fact] public void WithoutAKeyNothingChanges() => Assert.False(new Groq(new(), () => null, new Clock(), _ => { }).Ready);
    [Theory] [InlineData(Key, true)] [InlineData("gsk_curta", false)] [InlineData("minha chave gsk_abcdefghijklmnopqrstuvwxyz", false)] [InlineData("", false)]
    public void KnowsAKey(string text, bool ok) => Assert.Equal(ok, Groq.Valid(text));
}
