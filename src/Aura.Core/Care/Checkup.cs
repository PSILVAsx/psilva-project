using System.Net;
using System.Net.Sockets;
using Aura.Core.Calendars;
using Aura.Core.Display;
using Aura.Core.Mail;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Work;

namespace Aura.Core.Care;

public enum Health { Good, Off, Broken }

/// <param name="Person">Só a pessoa resolve: a conta recusou a chave ou pediu para entrar de novo. Uma queda de internet não é isso.</param>
public sealed record PartState(Health Health, string Portuguese, string English, bool Person = false)
{
    public static PartState Good(string pt, string en) => new(Health.Good, pt, en);
    public static PartState Off(string pt, string en) => new(Health.Off, pt, en);
    public static PartState Broken(string pt, string en, bool person = false) => new(Health.Broken, pt, en, person);
}

/// <param name="Online">Depende da internet: sem ela, nem é tentada.</param>
public sealed record Part(string Portuguese, string English, bool Online, Func<CancellationToken, Task<PartState>> Look);

/// <summary>
/// Confere se a própria AURA funciona: cada peça e cada conta ligada, com uma leitura pequena de verdade, e o que falhou nas últimas horas.
/// Só lê. A senha, o endereço e o conteúdo lido não entram na fala, na tela nem no registro.
/// </summary>
/// <param name="internet">Nulo: pergunta ao DNS se a internet responde.</param>
public sealed class Checkup(IReadOnlyList<Part> parts, Func<IEnumerable<AuditEntry>> log, Func<string, string?> describe, Action<string, string> tell, TimeProvider clock, Func<CancellationToken, Task<bool>>? internet = null) : IDisposable
{
    /// <summary>Sozinha, olha as contas dez minutos depois de abrir e de seis em seis horas.</summary>
    public static readonly TimeSpan First = TimeSpan.FromMinutes(10), Every = TimeSpan.FromHours(6);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(12), Lately = TimeSpan.FromDays(1);
    private readonly HashSet<string> _told = []; private readonly Lock _gate = new(); private ITimer? _timer; private string _language = Lang.Portuguese;

    public void Start() { lock (_gate) _timer ??= clock.CreateTimer(_ => _ = WatchAsync(), null, First, Every); }
    public void Dispose() { lock (_gate) { _timer?.Dispose(); _timer = null; } }

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("aura.check", "conferir se a própria Aura está funcionando (microfone, voz, cérebro, internet e contas ligadas), ou dizer o que falhou nela hoje; não é sobre o computador", Risk.Network)
        { Parameters = [new("what", "o que ver") { Allowed = ["all", "failures"] }], Timeout = TimeSpan.FromSeconds(40) }, async (c, ct) => { _language = c.Language; return c.Text("what") == "failures" ? Failures(c) : await AllAsync(c, ct); });
    }

    private async Task<ToolResult> AllAsync(ToolContext c, CancellationToken ct)
    {
        var (online, seen) = await LookAsync(parts, ct); string Name(Part p) => c.Say(p.Portuguese, p.English); string Of(PartState s) => c.Say(s.Portuguese, s.English);
        var broken = seen.Where(s => s.State.Health == Health.Broken).ToArray(); var off = seen.Where(s => s.State.Health == Health.Off).ToArray(); var good = seen.Length - broken.Length - off.Length + (online ? 1 : 0); var failed = Failed().Length;
        List<string> said = [!online ? c.Say("Estou sem internet, então não conferi as contas.", "I'm offline, so I didn't check the accounts.") : broken.Length == 0 ? c.Say("Está tudo funcionando.", "Everything is working.") : broken.Length == 1 ? c.Say("Achei um problema.", "I found one problem.") : c.Say($"Achei {broken.Length} problemas.", $"I found {broken.Length} problems.")];
        said.AddRange(broken.Take(3).Select(b => $"{Name(b.Part)}: {Of(b.State)}.")); if (broken.Length > 3) said.Add(c.Say("O resto está na tela.", "The rest is on screen."));
        if (broken.Length > 0 || !online) said.Add(good == 1 ? c.Say("Uma parte está bem.", "One part is fine.") : c.Say($"As outras {good} partes conferidas estão bem.", $"The other {good} parts I checked are fine."));
        if (failed > 0) said.Add(failed == 1 ? c.Say("Um pedido falhou nas últimas 24 horas; pergunte o que falhou.", "One request failed in the last 24 hours; ask me what failed.") : c.Say($"{failed} tipos de pedido falharam nas últimas 24 horas; pergunte o que falhou.", $"{failed} kinds of request failed in the last 24 hours; ask me what failed."));
        Row[] rows = [new(c.Say("Internet", "Internet"), online ? "ok" : c.Say("sem resposta", "no answer"), null, online ? Level.Ok : Level.Critical), .. seen.OrderBy(s => s.State.Health switch { Health.Broken => 0, Health.Good => 1, _ => 2 }).Select(s => s.State.Health switch
        {
            Health.Broken => new Row(Name(s.Part), c.Say("com problema", "problem"), Of(s.State), Level.Critical), Health.Off => new Row(Name(s.Part), Of(s.State)), _ => new Row(Name(s.Part), Of(s.State), null, Level.Ok),
        })];
        return new(true, string.Join(" ", said)) { Panel = new("check", c.Say("Como eu estou", "How I'm doing"), [new RowsBlock(rows)]) { Updated = clock.GetLocalNow().ToString("t", Lang.Culture(c.Language)) } };
    }

    private async Task<(bool Online, (Part Part, PartState State)[] Seen)> LookAsync(IEnumerable<Part> which, CancellationToken ct)
    {
        var online = await (internet ?? ResolvesAsync)(ct);
        return (online, await Task.WhenAll(which.Where(p => online || !p.Online).Select(async p => (p, await OneAsync(p, ct)))));
    }

    /// <summary>Uma parte presa não segura as outras, e o texto do erro não sai daqui: pode trazer endereço ou nome.</summary>
    private static async Task<PartState> OneAsync(Part part, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(Patience);
        try { return await Task.Run(() => part.Look(limit.Token), limit.Token).WaitAsync(limit.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return PartState.Broken("demorou demais para responder", "took too long to answer"); }
        catch (WorkException e) { return Trouble(e.Trouble); }
        catch (Exception e) when (e is not OperationCanceledException) { return PartState.Broken("não respondeu", "didn't answer"); }
    }
    private static PartState Trouble(WorkTrouble why) => why switch
    {
        WorkTrouble.Denied or WorkTrouble.Refused => PartState.Broken("recusou o acesso; é preciso conectar de novo", "refused access; it needs to be connected again", true),
        WorkTrouble.Missing => PartState.Broken("o endereço guardado não existe mais; é preciso conectar de novo", "the saved address no longer exists; it needs to be connected again", true),
        WorkTrouble.Busy => PartState.Broken("pediu para esperar um pouco", "asked me to wait a little"),
        _ => PartState.Broken("não respondeu", "didn't answer"),
    };

    /// <summary>Só o que quebrou ou demorou demais. "Não achei esse arquivo" é resposta, e não falha.</summary>
    private (string Tool, int Times, DateTimeOffset Last, bool Slow)[] Failed()
    {
        var from = clock.GetUtcNow() - Lately;
        return [.. log().Where(e => e.At >= from && (e.Outcome == "timeout" || e.Outcome.StartsWith("error", StringComparison.Ordinal))).GroupBy(e => e.Tool).Select(g => (g.Key, g.Count(), g.Max(e => e.At), g.MaxBy(e => e.At)!.Outcome == "timeout")).OrderByDescending(f => f.Item2).ThenByDescending(f => f.Item3)];
    }

    private ToolResult Failures(ToolContext c)
    {
        var all = Failed(); if (all.Length == 0) return new(true, c.Say("Nenhum pedido falhou nas últimas 24 horas.", "No request failed in the last 24 hours."));
        string What(string tool) => Lang.Pick(c.Language, describe(tool)?.Split(':', ';', ',', '(')[0].Trim() ?? tool, tool); string Why(bool slow) => slow ? c.Say("demorou demais", "took too long") : c.Say("deu erro", "hit an error"); string Times(int n) => n == 1 ? c.Say("uma vez", "once") : c.Say($"{n} vezes", $"{n} times");
        var said = string.Join(" ", all.Take(3).Select(f => c.Say($"Ao {What(f.Tool)}, {Why(f.Slow)} {Times(f.Times)}.", $"{What(f.Tool)} {Why(f.Slow)} {Times(f.Times)}.")));
        return new(true, said + (all.Length > 3 ? c.Say(" O resto está na tela.", " The rest is on screen.") : ""))
        { Panel = new("failures", c.Say("O que falhou em 24 horas", "Failures in 24 hours"), [new RowsBlock([.. all.Take(12).Select(f => new Row(What(f.Tool), Times(f.Times), $"{Why(f.Slow)}, {f.Last.ToLocalTime().ToString("t", Lang.Culture(c.Language))}", Level.Warn))])]) };
    }

    /// <summary>Uma conta que deixou de aceitar a chave ficaria calada até alguém precisar dela. Fala uma vez por conta, e só do que a pessoa pode resolver.</summary>
    internal async Task WatchAsync()
    {
        try
        {
            var (online, seen) = await LookAsync(parts.Where(p => p.Online), CancellationToken.None); if (!online) return; List<Part> news = [];
            lock (_gate) foreach (var (part, state) in seen) if (state is { Health: Health.Broken, Person: true }) { if (_told.Add(part.Portuguese)) news.Add(part); } else if (state.Health != Health.Broken) _told.Remove(part.Portuguese);
            if (news.Count == 0) return; var names = string.Join(Lang.Pick(_language, " e ", " and "), news.Select(p => Lang.Pick(_language, p.Portuguese, p.English)));
            tell(news.Count == 1 ? Lang.Pick(_language, $"Perdi o acesso: {names}. É preciso conectar de novo.", $"I lost access: {names}. It needs to be connected again.") : Lang.Pick(_language, $"Perdi o acesso a duas ou mais contas: {names}. É preciso conectar de novo.", $"I lost access to more than one account: {names}. They need to be connected again."), _language);
        }
        catch (Exception) { /* conferir não pode derrubar nada; daqui a seis horas tenta de novo */ }
    }

    private static async Task<bool> ResolvesAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(5));
        try { return (await Dns.GetHostAddressesAsync("pt.wikipedia.org", limit.Token)).Length > 0; }
        catch (Exception e) when (e is SocketException or OperationCanceledException && !ct.IsCancellationRequested) { return false; }
    }

    private static readonly PartState Unplugged = PartState.Off("não conectado", "not connected"), Answers = PartState.Good("respondendo", "answering");
    public static Part Of(IMailbox box, string pt, string en) => new(pt, en, true, async ct => { if (!box.Connected) return Unplugged; await box.ListAsync(new(Unread: true, Most: 1), ct); return Answers; });
    public static Part Of(IWorkService board) => new(board.Name, board.Name, true, async ct => { if (!board.Connected) return Unplugged; await board.PlacesAsync(ct); return Answers; });
    /// <summary>As agendas ligadas pelo endereço secreto; a da empresa já é conferida com o e-mail dela.</summary>
    public static Part Of(Func<IReadOnlyList<ICalendarSource>> calendars, TimeProvider clock) => new("Agenda", "Calendar", true, async ct =>
    {
        var all = calendars(); if (all.Count == 0) return Unplugged; var today = clock.GetLocalNow().DateTime.Date;
        foreach (var one in all) await one.ReadAsync(today, today.AddDays(1), ct); return Answers;
    });
}
