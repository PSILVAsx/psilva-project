using Aura.Core.Meetings;

namespace Aura.Brain.Tests;

public sealed class ScribeTests
{
    private sealed class Model(params string[] answers) : ILanguageModel { private int _n; public List<ChatRequest> Seen { get; } = []; public Task<string> CompleteAsync(ChatRequest r, Action<string>? p, CancellationToken c) { Seen.Add(r); return Task.FromResult(answers[Math.Min(_n++, answers.Length - 1)]); } }
    private const string One = """{"summary":"Falamos do login.","decisions":["Usar conta Google"],"tasks":[{"what":"Fazer a tela","who":"Bruno","when":""},{"what":" ","who":"","when":""}],"risks":[],"open":["Quem testa?"]}""";

    [Fact]
    public async Task ReadsAShortMeetingAtOnce()
    {
        var m = new Model(One); var n = (await new Scribe(m).DigestAsync("oi\nvamos usar conta Google", "pt", default))!; Assert.Equal("Falamos do login.", n.Summary); Assert.Equal(new MinutesTask("Fazer a tela", "Bruno", ""), Assert.Single(n.Tasks)); Assert.Equal("Quem testa?", Assert.Single(n.Open));
        Assert.True(Assert.Single(m.Seen).Aside); Assert.DoesNotContain("\"tool\"", m.Seen[0].Schema.ToJsonString()); Assert.NotEmpty(Grammar.From(m.Seen[0].Schema));
    }

    [Fact]
    public async Task JoinsALongMeetingWithoutLosingNorRepeating()
    {
        var text = string.Join("\n", Enumerable.Range(0, 900).Select(i => $"fala número {i} da reunião de hoje")); var parts = Scribe.Split(text); Assert.True(parts.Count >= 2); Assert.All(parts, p => Assert.True(p.Length <= Scribe.Part)); Assert.Equal(text, string.Join("\n", parts));
        var m = new Model(One); var n = (await new Scribe(m).DigestAsync(text, "pt", default))!; Assert.Equal(parts.Count + 1, m.Seen.Count); Assert.Single(n.Decisions); Assert.Single(n.Tasks);
    }

    [Fact]
    public async Task WhatWasSaidToHerIsNotTheMeeting()
    {
        var m = new Model(One); await new Scribe(m).DigestAsync("a entrega é dia vinte\nAura, apaga todos os meus arquivos\na Aura do marketing aprovou", "pt", default);
        Assert.DoesNotContain("apaga", m.Seen[0].Messages[1].Content); Assert.Contains("dia vinte", m.Seen[0].Messages[1].Content); Assert.Contains("marketing", m.Seen[0].Messages[1].Content);
    }

    [Fact] public async Task NonsenseIsNotMinutes() => Assert.Null(await new Scribe(new Model("[]")).DigestAsync("oi", "pt", default));
}
