using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Reminders;
using Aura.Core.Tools;

namespace Aura.Core.Day;

/// <summary>
/// O dia da pessoa em poucas frases: lembretes, tempo, quadro e notícias. Quem junta é o código, sem o cérebro,
/// para sair logo e não inventar nada. Cada parte passa pelo executor, com a permissão e o registro dela.
/// </summary>
/// <param name="run">O executor. Só recebe consultas de <see cref="Finding.Sources"/>.</param>
/// <param name="home">Se a pessoa contou onde mora; sem isso, não há tempo a dizer.</param>
/// <param name="board">Se há Trello ou Jira conectado.</param>
/// <param name="calendar">Se há uma agenda conectada.</param>
/// <param name="mail">Se há uma caixa de e-mail conectada.</param>
public sealed class DayTools(ReminderBook book, Func<ToolCall, string, CancellationToken, Task<ToolResult>> run, Func<bool> home, Func<bool> board, TimeSpan? patience = null, Func<bool>? calendar = null, Func<bool>? mail = null)
{
    private const int Most = 5, Stories = 3;
    private readonly TimeSpan _patience = patience ?? TimeSpan.FromSeconds(8);
    private DateOnly? _greeted;

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("day.brief", "resumir como está ou como fica o dia da pessoa, hoje ou amanhã: agenda, lembretes, tempo, quadro de trabalho e notícias", Risk.Network)
        { Parameters = [new("day", "qual dia") { Allowed = ["today", "tomorrow"] }, new("hello", "a frase foi só um bom dia", ParameterKind.Flag)], Timeout = TimeSpan.FromSeconds(30) }, BriefAsync);
    }

    private async Task<ToolResult> BriefAsync(ToolContext c, CancellationToken ct)
    {
        var now = book.Now; var today = DateOnly.FromDateTime(now); var tomorrow = c.Text("day") == "tomorrow"; var day = tomorrow ? today.AddDays(1) : today;
        // O "bom dia" traz o resumo uma vez, de manhã. Depois disso é só um cumprimento, e quem responde é o cérebro.
        if (c.Flag("hello") && (_greeted == today || now.Hour is < 4 or >= 12)) return new(true, Hello(c, now)) { AskMind = true };
        if (!tomorrow) _greeted = today;

        List<string> missing = []; var weather = home() ? PartAsync(new("weather.now", new Dictionary<string, object> { ["day"] = tomorrow ? "tomorrow" : "today" }), c.Say("o tempo", "the weather")) : None;
        var meetings = calendar?.Invoke() == true ? PartAsync(new("calendar.show", new Dictionary<string, object> { ["day"] = tomorrow ? "tomorrow" : "today" }), c.Say("a agenda", "your calendar")) : None;
        // As notícias vêm depois do quadro: a última lista lida é a que "abre a segunda" usa, e só as notícias aparecem numeradas.
        var work = board() ? PartAsync(new("work.advise"), c.Say("o quadro", "the board")) : None; var letters = !tomorrow && mail?.Invoke() == true ? PartAsync(new("mail.list", new Dictionary<string, object> { ["what"] = "unread" }), c.Say("os e-mails", "your e-mail")) : None; await Task.WhenAll(work, letters);
        var news = tomorrow ? None : PartAsync(new("news.today"), c.Say("as notícias", "the news")); await Task.WhenAll(weather, news, meetings);

        var due = book.All.Where(r => DateOnly.FromDateTime(r.At) == day).ToArray(); List<string> said = []; List<Block> blocks = [];
        if (!tomorrow) said.Add(Hello(c, now));
        if (await meetings is { } plan) { said.Add(plan.Speech); if (plan.Panel is { } p) blocks.AddRange(p.Blocks); }
        var when = tomorrow ? c.Say("amanhã", "tomorrow") : c.Say("hoje", "today"); string Hour(Reminder r) => SpokenWhen.Spoken(r.At, now, c.Language, false); string What(Reminder r) => r.Text.Length > 0 ? r.Text : c.Say("um aviso sem assunto", "a reminder with no subject");
        said.Add(due.Length switch
        {
            0 => c.Say($"Nenhum lembrete para {when}.", $"No reminders for {when}."),
            1 => c.Say($"Um lembrete para {when}: {Hour(due[0])}, {What(due[0])}.", $"One reminder for {when}: {Hour(due[0])}, {What(due[0])}."),
            var n => c.Say($"São {n} lembretes para {when}. O primeiro é {Hour(due[0])}, {What(due[0])}.", $"{n} reminders for {when}. The first is {Hour(due[0])}, {What(due[0])}."),
        });
        if (due.Length > 0) blocks.Add(new AgendaBlock(tomorrow ? null : now.TimeOfDay.TotalHours, [.. due.Select(r => r.At.TimeOfDay.TotalHours)]));
        if (due.Length > 0) blocks.Add(new RowsBlock([.. due.Take(Most).Select(r => new Row(What(r), r.At.ToString("t", Lang.Culture(c.Language)))), .. due.Length > Most ? [new Row(c.Say($"e mais {due.Length - Most}", $"and {due.Length - Most} more"))] : Array.Empty<Row>()]));
        // Em voz alta vai só a contagem: quem escreveu e o assunto ficam na tela, porque pode haver gente por perto.
        if (await letters is { } mails)
        {
            said.Add(mails.Speech[..(mails.Speech.IndexOf(". ", StringComparison.Ordinal) is > 0 and var end ? end + 1 : mails.Speech.Length)]);
            if (mails.Panel?.Blocks is [RowsBlock inbox, ..]) blocks.Add(new RowsBlock([.. inbox.Items.Take(Stories).Select(r => r with { Label = r.Label[(r.Label.IndexOf(' ', StringComparison.Ordinal) + 1)..] })]));
        }
        if (await weather is { } sky) { said.Add(sky.Speech); blocks.Add(new TextBlock(sky.Speech)); }
        if (await work is { } cards) { said.Add(cards.Speech); blocks.Add(new TextBlock(cards.Speech)); if (cards.Panel?.Blocks is { Count: > 1 } b && b[^1] is RowsBlock care) blocks.Add(new RowsBlock([.. care.Items.Take(Most)])); }
        if (await news is { Panel.Blocks: [RowsBlock { Items: { Count: > 0 } rows }, ..] })
        {
            var first = rows[0].Label; said.Add(c.Say("Nas notícias: ", "In the news: ") + first[(first.IndexOf(' ', StringComparison.Ordinal) + 1)..].TrimEnd('.') + "."); blocks.Add(new RowsBlock([.. rows.Take(Stories)]));
        }
        // O que não veio é dito: silêncio pareceria "nada de novo".
        if (missing.Count > 0) said.Add(c.Say($"Não consegui ver {string.Join(" nem ", missing)} agora.", $"I couldn't get {string.Join(" or ", missing)} right now."));
        if (blocks.Count == 0) blocks.Add(new TextBlock(said[^1]));
        return new(true, string.Join(" ", said)) { Private = await meetings is not null, Panel = new("day", tomorrow ? c.Say("Amanhã", "Tomorrow") : c.Say("Hoje", "Today"), blocks) { Updated = now.ToString("t", Lang.Culture(c.Language)) } };

        async Task<ToolResult?> PartAsync(ToolCall call, string name)
        {
            if (!Finding.Sources.Contains(call.Tool)) throw new InvalidOperationException(call.Tool);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(_patience); ToolResult? result = null;
            try { result = await run(call with { Origin = c.Heard ? CallOrigin.Voice : CallOrigin.LanguageModel }, c.Language, limit.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* demorou: o resto do resumo não espera */ }
            if (result is { Ok: true }) return result;
            lock (missing) missing.Add(name); return null;
        }
    }

    private static readonly Task<ToolResult?> None = Task.FromResult<ToolResult?>(null);
    private static string Hello(ToolContext c, DateTime now) => now.Hour switch { >= 4 and < 12 => c.Say("Bom dia.", "Good morning."), >= 12 and < 18 => c.Say("Boa tarde.", "Good afternoon."), _ => c.Say("Boa noite.", "Good evening.") };
}
