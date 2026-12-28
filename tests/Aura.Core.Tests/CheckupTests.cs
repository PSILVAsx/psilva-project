using Aura.Core.Care;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Work;

namespace Aura.Core.Tests;

/// <summary>A Aura confere a si mesma: o que quebrou é dito, o que está desligado não é defeito, e nada do conteúdo vaza.</summary>
public sealed class CheckupTests
{
    [Theory]
    [InlineData("confere se está tudo funcionando", "all")] [InlineData("Aura, verifica se tudo está funcionando", "all")] [InlineData("você está funcionando direito?", "all")] [InlineData("está tudo certo com você?", "all")] [InlineData("faz um autoteste", "all")] [InlineData("check if everything is working", "all")]
    [InlineData("o que falhou hoje?", "failures")] [InlineData("o que deu errado com você", "failures")] [InlineData("confere se está tudo certo com você", "all")] [InlineData("what failed today", "failures")]
    public void Understands(string said, string what) { var call = new IntentRouter().Interpret(said, "pt"); Assert.Equal("aura.check", call?.Tool); Assert.Equal(what, call!.Arguments.GetValueOrDefault("what") as string ?? "all"); }
    // O computador, o projeto e a pessoa não são a Aura.
    [Theory, InlineData("está tudo bem com o computador"), InlineData("confere se está tudo funcionando no servidor"), InlineData("o que deu errado no projeto"), InlineData("o que deu errado"), InlineData("confere se está tudo certo"), InlineData("tudo certo"), InlineData("verifica o computador"), InlineData("testa o microfone do OBS")]
    public void LeavesOthersAlone(string said) => Assert.NotEqual("aura.check", new IntentRouter().Interpret(said, "pt")?.Tool);

    private static Part Is(string name, PartState state, bool online = false) => new(name, name, online, _ => Task.FromResult(state));
    private static Part Fails(string name, Exception why) => new(name, name, true, _ => Task.FromException<PartState>(why));
    private readonly List<string> _said = []; private readonly List<AuditEntry> _log = []; private bool _online = true;
    private Checkup Of(params Part[] parts) => new(parts, () => _log, t => t == "mail.list" ? "ver os e-mails da pessoa: os não lidos" : null, (s, _) => _said.Add(s), TimeProvider.System, _ => Task.FromResult(_online));
    private static Task<ToolResult> Ask(Checkup c, string? what = null) => c.Create().Single().ExecuteAsync(new("pt", what is null ? new Dictionary<string, object>() : new Dictionary<string, object> { ["what"] = what }), default);
    private static Row[] Rows(ToolResult r) => [.. r.Panel!.Blocks.OfType<RowsBlock>().Single().Items];

    [Fact]
    public async Task WhatIsOffIsNotAProblem()
    {
        var r = await Ask(Of(Is("Voz", PartState.Good("instalado", "installed")), Is("Trello", PartState.Off("não conectado", "not connected"), true)));
        Assert.Equal("Está tudo funcionando.", r.Speech); Assert.Equal(["Internet", "Voz", "Trello"], Rows(r).Select(x => x.Label)); Assert.Null(Rows(r)[2].Level);
    }
    [Fact]
    public async Task SaysWhatBrokeAndNeverTheRawError()
    {
        var r = await Ask(Of(Is("Voz", PartState.Good("instalado", "installed")), Fails("Jira", new WorkException(WorkTrouble.Denied, "segredo")), Fails("Agenda", new InvalidOperationException("https://agenda/segredo"))));
        Assert.Contains("Achei 2 problemas.", r.Speech); Assert.Contains("Jira: recusou o acesso", r.Speech); Assert.Contains("Agenda: não respondeu.", r.Speech); Assert.DoesNotContain("segredo", r.Speech + string.Concat(Rows(r).Select(x => x.ToString())));
        Assert.Equal(Level.Critical, Rows(r)[1].Level);
    }
    [Fact]
    public async Task OfflineDoesNotBlameTheAccounts()
    {
        _online = false; var asked = false; var r = await Ask(Of(Is("Voz", PartState.Good("instalado", "installed")), new("Gmail", "Gmail", true, _ => { asked = true; return Task.FromResult(PartState.Good("x", "x")); })));
        Assert.False(asked); Assert.StartsWith("Estou sem internet", r.Speech); Assert.DoesNotContain(Rows(r), x => x.Label == "Gmail");
    }
    [Fact]
    public async Task OnlyRealFailuresAreCounted()
    {
        void Add(string tool, string outcome, double hours = 1) => _log.Add(new(DateTimeOffset.Now.AddHours(-hours), tool, CallOrigin.Voice, outcome, 5));
        Add("mail.list", "timeout"); Add("mail.list", "error: X: nome@empresa.com", 2); Add("files.find", "failed"); Add("web.lookup", "ok"); Add("map.show", "error: Y", 30);
        var r = await Ask(Of(), "failures"); Assert.Equal("Ao ver os e-mails da pessoa, demorou demais 2 vezes.", r.Speech); Assert.DoesNotContain("empresa.com", string.Concat(Rows(r).Select(x => x.ToString())));
        Assert.Contains("Um pedido falhou", (await Ask(Of())).Speech); _log.Clear(); Assert.StartsWith("Nenhum pedido falhou", (await Ask(Of(), "failures")).Speech);
    }
    [Fact]
    public async Task WarnsOnceAboutAnAccountThatStoppedAccepting()
    {
        var broken = true; var c = Of(new("Jira", "Jira", true, _ => broken ? throw new WorkException(WorkTrouble.Denied) : Task.FromResult(PartState.Good("x", "x"))), Fails("Trello", new WorkException(WorkTrouble.Offline)));
        await c.WatchAsync(); await c.WatchAsync(); Assert.Equal(["Perdi o acesso: Jira. É preciso conectar de novo."], _said);
        broken = false; await c.WatchAsync(); broken = true; await c.WatchAsync(); Assert.Equal(2, _said.Count); _online = false; _said.Clear(); await Of(Fails("Jira", new WorkException(WorkTrouble.Denied))).WatchAsync(); Assert.Empty(_said);
    }
}
