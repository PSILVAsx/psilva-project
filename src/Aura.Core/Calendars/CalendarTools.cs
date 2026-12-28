using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Tools;
using Aura.Core.Work;

namespace Aura.Core.Calendars;

/// <summary>A agenda da pessoa por voz: Google, Outlook e as reuniões do Teams, que moram na agenda do Outlook. Só leitura.</summary>
/// <param name="connect">Abre a janela para colar o endereço: ele vale como chave e não se diz em voz alta.</param>
public sealed class CalendarTools(CalendarReader reader, Func<IReadOnlyList<ICalendarSource>> accounts, IOpener opener, Action connect, Action<string> disconnect, TimeProvider clock)
{
    private const int Shown = 8; private static readonly TimeSpan Soon = TimeSpan.FromMinutes(20), Gap = TimeSpan.FromMinutes(30);
    private static readonly string[] Hosts = [.. CalendarAccount.Hosts.Keys], Weekdays = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    public static bool Offered(ToolDefinition d, bool connected) => connected || !d.Name.StartsWith("calendar.", StringComparison.Ordinal) || d.Name is "calendar.connect" or "calendar.show";
    public bool Connected => accounts().Count > 0;
    private DateTime Now => clock.GetLocalNow().DateTime;

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("calendar.connect", "conectar a agenda do Google ou do Outlook, onde também ficam as reuniões do Teams", Risk.Reversible), c =>
        { connect(); return new(true, c.Say("Abri uma janela para conectar a agenda. Cole ali o endereço secreto dela; os passos estão na janela. Não me diga o endereço em voz alta.", "I opened a window to connect your calendar. Paste its secret address there; the steps are in the window. Don't say the address out loud.")); });

        yield return new ConfirmedTool(new("calendar.disconnect", "desconectar a agenda do Google ou do Outlook", Risk.Sensitive) { Parameters = [new("service", "qual") { Required = true, Allowed = ["google", "outlook"] }] }, (c, _) =>
        {
            var id = c.Text("service")!; var name = CalendarAccount.NameOf(id);
            return Task.FromResult(accounts().All(a => a.Service != id) ? Prepared.Done(new(true, c.Say($"A agenda do {name} já está desconectada.", $"The {name} calendar is already disconnected.")))
                : Prepared.Ask(new(c.Say($"Apago deste computador o acesso à agenda do {name}? Nada muda na agenda.", $"Delete access to the {name} calendar from this computer? Nothing changes in the calendar."), _ =>
                { disconnect(id); reader.Forget(); return Task.FromResult(new ToolResult(true, c.Say($"Agenda do {name} desconectada.", $"{name} calendar disconnected."))); })));
        });

        yield return new DelegateTool(new("calendar.show", "ver a agenda da pessoa: reuniões e compromissos de um dia ou da semana, a próxima reunião, horários livres e choques de horário", Risk.Network)
        { Parameters = [new("day", "next: só a próxima reunião; week: os próximos sete dias; um dia da semana é o próximo com esse nome") { Allowed = ["today", "tomorrow", "week", "next", .. Weekdays] }], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(40) }, ShowAsync);

        yield return new DelegateTool(new("calendar.join", "entrar na reunião de agora ou na próxima, abrindo o Teams, Meet ou Zoom", Risk.Network) { Hosts = Hosts, Timeout = TimeSpan.FromSeconds(40) }, async (c, ct) =>
        {
            if (!Connected) return Missing(c); var now = Now; var (all, lost) = await ReadAsync(now, now.Date.AddDays(1), ct);
            // Primeiro a que começa já ou começou há pouco; uma longa que está quase no fim fica para depois.
            var near = all.Where(m => !m.AllDay && m.End > now && m.Start <= now + Soon).OrderBy(m => (m.Start - now).Duration()).ToArray();
            if (near.FirstOrDefault(m => m.Join is not null) is { Join: { } link } go) { opener.OpenPage(link); return new(true, c.Say($"Abrindo {go.Title}.", $"Opening {go.Title}.")) { Private = true }; }
            if (near.Length > 0) return new(false, c.Say($"{near[0].Title} não tem endereço para entrar{(near[0].Place.Length > 0 ? $". O local é {near[0].Place}" : "")}.", $"{near[0].Title} has no link to join{(near[0].Place.Length > 0 ? $". The place is {near[0].Place}" : "")}."));
            return all.FirstOrDefault(m => !m.AllDay && m.Start > now) is { } later ? new(false, c.Say($"Nenhuma reunião agora. A próxima é {later.Title}, {At(c, later.Start)}.", $"No meeting right now. The next is {later.Title}, {At(c, later.Start)}."))
                : new(lost.Count == 0, c.Say("Nenhuma reunião por perto hoje.", "No meeting coming up today.") + Lost(c, lost));
        });
    }

    private async Task<ToolResult> ShowAsync(ToolContext c, CancellationToken ct)
    {
        if (!Connected) return Missing(c); var now = Now; var today = now.Date; var day = c.Text("day") ?? "today";
        if (day == "next") return await NextAsync(c, now, ct);
        var from = day switch { "today" or "week" => today, "tomorrow" => today.AddDays(1), _ => today.AddDays((Array.IndexOf(Weekdays, day) - (int)today.DayOfWeek + 6) % 7 + 1) };
        var days = day == "week" ? 7 : 1; var (all, lost) = await ReadAsync(from, from.AddDays(days), ct); if (lost.Count == accounts().Count) return Failed(c, lost);
        var name = day switch { "today" => c.Say("hoje", "today"), "tomorrow" => c.Say("amanhã", "tomorrow"), "week" => c.Say("os próximos sete dias", "the next seven days"), _ => from.ToString(c.Say("dddd, d 'de' MMMM", "dddd, MMMM d"), Lang.Culture(c.Language)) };
        var timed = all.Where(m => !m.AllDay).ToArray(); var whole = all.Where(m => m.AllDay).ToArray(); var clash = Clash(timed); var ahead = day == "today" ? timed.FirstOrDefault(m => m.Start > now) : timed.FirstOrDefault();
        var said = new List<string>();
        if (all.Count == 0) said.Add(c.Say($"Nada na agenda para {name}.", $"Nothing on the calendar for {name}."));
        if (timed.Length > 0) said.Add(c.Say($"{(timed.Length == 1 ? "Um compromisso" : $"{timed.Length} compromissos")} para {name}.", $"{timed.Length} {(timed.Length == 1 ? "event" : "events")} for {name}."));
        if (whole.Length > 0) said.Add(c.Say($"O dia todo: {string.Join(", ", whole.Take(2).Select(m => m.Title))}.", $"All day: {string.Join(", ", whole.Take(2).Select(m => m.Title))}."));
        if (ahead is not null) said.Add(timed.Length == 1 ? $"{ahead.Title}, {When(c, ahead.Start, day == "week")}." : c.Say($"{(day == "today" && ahead != timed[0] ? "O próximo" : "O primeiro")} é {ahead.Title}, {When(c, ahead.Start, day == "week")}.", $"The {(day == "today" && ahead != timed[0] ? "next" : "first")} is {ahead.Title}, {When(c, ahead.Start, day == "week")}."));
        else if (timed.Length > 0 && day == "today") said.Add(c.Say("Já passaram todos.", "They're all done."));
        if (clash is { } two) said.Add(c.Say($"Atenção: {two.A.Title} e {two.B.Title} batem de horário{(day == "week" ? $" {two.B.Start.ToString("dddd", Lang.Culture(c.Language))}" : "")}.", $"Careful: {two.A.Title} and {two.B.Title} overlap{(day == "week" ? $" on {two.B.Start.ToString("dddd", Lang.Culture(c.Language))}" : "")}."));
        var speech = string.Join(" ", said) + Lost(c, lost); if (all.Count == 0) return new(true, speech) { Private = true, Notes = speech };
        List<Block> blocks = []; if (days == 1 && timed.Length > 0) blocks.Add(new AgendaBlock(day == "today" ? now.TimeOfDay.TotalHours : null, [.. timed.Where(m => m.Start >= from).Select(m => m.Start.TimeOfDay.TotalHours)]));
        blocks.Add(new RowsBlock([.. all.Take(Shown).Select(m => new Row(m.Title, Hours(c, m, days > 1), m.Place.Length > 0 && !m.Place.Contains("://", StringComparison.Ordinal) ? m.Place : null)), .. all.Count > Shown ? [new Row(c.Say($"e mais {all.Count - Shown}", $"and {all.Count - Shown} more"))] : Array.Empty<Row>()]));
        return new(true, speech) { Private = true, Panel = new("calendar", c.Say("Agenda", "Calendar"), blocks) { Source = string.Join(", ", all.Select(m => m.From).Distinct()), Updated = now.ToString("t", Lang.Culture(c.Language)) }, Notes = Notes(speech, all, from, days, now), NotesFrom = c.Say("agenda da pessoa", "the person's calendar") };
    }

    private async Task<ToolResult> NextAsync(ToolContext c, DateTime now, CancellationToken ct)
    {
        var (all, lost) = await ReadAsync(now, now.Date.AddDays(8), ct); if (lost.Count == accounts().Count) return Failed(c, lost);
        if (all.FirstOrDefault(m => !m.AllDay && m.Start > now) is not { } next) return new(true, c.Say("Nenhum compromisso nos próximos sete dias.", "Nothing in the next seven days.") + Lost(c, lost));
        var wait = next.Start - now; var minutes = (int)Math.Ceiling(wait.TotalMinutes);
        var when = minutes < 60 ? c.Say($"em {minutes} {(minutes == 1 ? "minuto" : "minutos")}", $"in {minutes} {(minutes == 1 ? "minute" : "minutes")}") : When(c, next.Start, next.Start.Date != now.Date);
        return new(true, c.Say($"O próximo é {next.Title}, {when}.", $"Next is {next.Title}, {when}.") + (next.Join is not null && minutes <= 20 ? c.Say(" Quando quiser, diga: entra na reunião.", " When you're ready, say: join the meeting.") : "") + Lost(c, lost))
        { Private = true, Panel = new("calendar", c.Say("Próximo compromisso", "Next event"), [new RowsBlock([new Row(next.Title, Hours(c, next, next.Start.Date != now.Date), next.Place.Length > 0 && !next.Place.Contains("://", StringComparison.Ordinal) ? next.Place : null)])]) { Source = next.From } };
    }

    /// <summary>Uma agenda fora do ar não esconde a outra.</summary>
    private async Task<(IReadOnlyList<Meeting> All, List<(string Name, WorkTrouble Why)> Lost)> ReadAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        var parts = await Task.WhenAll(accounts().Select(async a => { try { return (a, Read: (IReadOnlyList<Meeting>)await a.ReadAsync(from, to, ct), Why: (WorkTrouble?)null); } catch (WorkException e) { return (a, [], e.Trouble); } }));
        // O mesmo convite costuma estar nas duas agendas.
        return ([.. parts.SelectMany(p => p.Read).DistinctBy(m => (m.Title, m.Start, m.End)).OrderByDescending(m => m.AllDay).ThenBy(m => m.Start)], [.. parts.Where(p => p.Why is not null).Select(p => (p.a.Name, p.Why!.Value))]);
    }

    /// <summary>Para o cérebro responder "tenho uma hora livre à tarde?": as contas são feitas aqui.</summary>
    private static string Notes(string speech, IReadOnlyList<Meeting> all, DateTime from, int days, DateTime now)
    {
        var s = new System.Text.StringBuilder(speech); var pt = Lang.Culture(Lang.Portuguese);
        for (var d = from; d < from.AddDays(days); d = d.AddDays(1))
        {
            var here = all.Where(m => m.Start < d.AddDays(1) && (m.End > d || m.Start >= d)).ToArray(); s.Append($"\n{d.ToString("dddd dd/MM", pt)}: ");
            s.Append(here.Length == 0 ? "nada marcado" : string.Join("; ", here.Take(12).Select(m => m.AllDay ? $"{m.Title} (dia todo)" : $"{m.Start:HH:mm} às {m.End:HH:mm} {m.Title}")));
            var at = d.AddHours(9); if (d == now.Date && now > at) at = now; var stop = d.AddHours(18); List<string> free = [];
            foreach (var m in here.Where(m => !m.AllDay).OrderBy(m => m.Start)) { if (m.Start - at >= Gap && at < stop) free.Add($"{at:HH:mm} às {(m.Start < stop ? m.Start : stop):HH:mm}"); if (m.End > at) at = m.End; }
            if (stop - at >= Gap) free.Add($"{at:HH:mm} às {stop:HH:mm}"); s.Append(free.Count == 0 ? ". Sem horário livre das 9h às 18h." : $". Livre das 9h às 18h: {string.Join(", ", free)}.");
        }
        return s.Length <= 2600 ? s.ToString() : s.ToString(0, 2600);
    }

    private static (Meeting A, Meeting B)? Clash(Meeting[] timed)
    {
        for (var i = 0; i < timed.Length; i++) for (var j = i + 1; j < timed.Length && timed[j].Start < timed[i].End; j++) if (timed[j].End > timed[j].Start) return (timed[i], timed[j]);
        return null;
    }

    private static string At(ToolContext c, DateTime t) => c.Language == Lang.English ? "at " + t.ToString("h:mm tt", Lang.Culture(Lang.English)) : $"{(t.Hour is 0 or 1 ? "à" : "às")} {t.Hour}{(t.Minute == 0 ? (t.Hour is 0 or 1 ? " hora" : " horas") : $" e {t.Minute}")}";
    private static string When(ToolContext c, DateTime t, bool day) => (day ? t.ToString("dddd", Lang.Culture(c.Language)) + " " : "") + At(c, t);
    private static string Hours(ToolContext c, Meeting m, bool day) => (day ? m.Start.ToString("ddd ", Lang.Culture(c.Language)) : "") + (m.AllDay ? c.Say("dia todo", "all day") : $"{m.Start.ToString("t", Lang.Culture(c.Language))} – {m.End.ToString("t", Lang.Culture(c.Language))}");
    private static ToolResult Missing(ToolContext c) => new(false, c.Say("Nenhuma agenda conectada ainda. Diga: conecta a minha agenda.", "No calendar connected yet. Say: connect my calendar."));
    private static string Lost(ToolContext c, List<(string Name, WorkTrouble Why)> lost) => lost.Count == 0 ? "" : c.Say($" Não consegui abrir a agenda do {string.Join(" nem a do ", lost.Select(l => l.Name))}.", $" I couldn't open the {string.Join(" or ", lost.Select(l => l.Name))} calendar.");
    private static ToolResult Failed(ToolContext c, List<(string Name, WorkTrouble Why)> lost) => new(false, lost.Any(l => l.Why is WorkTrouble.Denied or WorkTrouble.Missing or WorkTrouble.Refused)
        ? c.Say("O endereço da agenda não vale mais. Gere outro e diga: conecta a minha agenda.", "The calendar address no longer works. Create a new one and say: connect my calendar.") : c.Say("A agenda não respondeu. Confira a internet e tente de novo.", "The calendar didn't respond. Check the internet and try again."));
}
