using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Reminders;

/// <summary>Lembretes, alarmes e contagens. O horário sai sempre da frase da pessoa, nunca do que o cérebro escreveu.</summary>
/// <param name="startsAlone">Se ela abre junto com o Windows. Quando não, avisa que precisa estar aberta na hora.</param>
public sealed class ReminderTools(ReminderBook book, Func<bool> startsAlone, TimeProvider clock)
{
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);
    private (string Said, string? Text, DateTimeOffset At)? _asked;

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("reminder.add", "avisar a pessoa em um dia e hora que ela disse: lembrete, alarme ou contagem", Risk.Reversible)
        { Parameters = [new("text", "o que lembrar, curto, sem o horário") { MaxLength = 160 }] }, c => Add(c, c.Text("words") ?? c.Said, c.Text("text")));

        yield return new DelegateTool(new("reminder.time", "responder o horário que ela perguntou", Risk.Reversible), c =>
            _asked is { } a && clock.GetUtcNow() - a.At < Patience ? Add(c, a.Said + " " + c.Said, a.Text) : new(false, c.Say("Não entendi esse horário.", "I didn't get that time.")) { AskMind = true });

        yield return new DelegateTool(new("reminder.list", "mostrar os lembretes marcados", Risk.ReadOnly), c =>
        {
            var all = book.All; if (SpokenWhen.Read(c.Said, book.Now).Day is { } day) all = [.. all.Where(r => DateOnly.FromDateTime(r.At) == day)];
            if (all.Count == 0) return new(true, c.Say("Nenhum lembrete marcado.", "No reminders set."));
            return new(true, all.Count == 1 ? c.Say($"Um lembrete: {Describe(c, all[0])}.", $"One reminder: {Describe(c, all[0])}.") : c.Say($"São {all.Count} lembretes. O próximo é {Describe(c, all[0])}.", $"{all.Count} reminders. The next is {Describe(c, all[0])}.")) { Panel = Panel(c, all) };
        });

        yield return new DelegateTool(new("reminder.cancel", "cancelar um lembrete marcado", Risk.Reversible) { Parameters = [new("which", "assunto ou hora do lembrete") { MaxLength = 120 }] }, c =>
        {
            var (one, no) = Pick(c, c.Text("which") ?? ""); if (one is null) return no!;
            book.Delete(one); return new(true, c.Say($"Cancelado: {Describe(c, one)}.", $"Cancelled: {Describe(c, one)}."));
        });

        yield return new ConfirmedTool(new("reminder.clear", "cancelar todos os lembretes", Risk.Sensitive), (c, _) => Task.FromResult(book.All is { Count: > 0 } all
            ? Prepared.Ask(new(c.Say(all.Count == 1 ? $"Cancelo o lembrete {Describe(c, all[0])}?" : $"Cancelo os {all.Count} lembretes?", all.Count == 1 ? $"Cancel the reminder {Describe(c, all[0])}?" : $"Cancel all {all.Count} reminders?"), _ => { foreach (var r in all) book.Delete(r); return Task.FromResult(new ToolResult(true, c.Say("Cancelados.", "Cancelled."))); }) { Panel = Panel(c, all) })
            : Prepared.Done(new(true, c.Say("Nenhum lembrete marcado.", "No reminders set.")))));

        yield return new DelegateTool(new("reminder.snooze", "adiar o lembrete que acabou de tocar", Risk.Reversible) { Parameters = [new("when", "por quanto tempo") { MaxLength = 80 }] }, c =>
        {
            if (book.Last is not { } last) return new(false, c.Say("Nenhum lembrete tocou agora há pouco.", "No reminder went off just now.")) { AskMind = true };
            var when = SpokenWhen.Read(c.Text("when") ?? "", book.Now); var at = when.At ?? book.Now.AddMinutes(10);
            book.Add(last.Text, at, null, c.Language); book.Snoozed(); return new(true, c.Say($"Aviso de novo {Soon(c, at)}.", $"I'll remind you again {Soon(c, at)}."));
        });

        yield return new DelegateTool(new("reminder.move", "mudar a hora de um lembrete", Risk.Reversible) { Parameters = [new("which", "assunto ou hora do lembrete") { MaxLength = 120 }, new("when", "novo horário") { Required = true, MaxLength = 120 }] }, c =>
        {
            var (one, no) = Pick(c, c.Text("which") ?? ""); if (one is null) return no!;
            var when = SpokenWhen.Read(c.Text("when")!, book.Now); var every = when.Every ?? one.Every;
            // "Para as dez": o dia continua o mesmo. "Para sexta": a hora continua a mesma.
            var at = when switch
            {
                { Clock: { } hour } when when.Day is null && when.Every is null => Same(one, hour, when),
                { At: { } full } => full, { Day: { } day } => day.ToDateTime(TimeOnly.FromTimeSpan(one.At.TimeOfDay)), { Every: { } days } => days.Next(one.At.TimeOfDay, book.Now), _ => (DateTime?)null,
            };
            if (at is not { } next || next <= book.Now) return new(false, c.Say("Não entendi o novo horário. Diga, por exemplo: muda o lembrete para as dez.", "I didn't get the new time. Say, for example: move the reminder to ten."));
            var moved = one with { At = next, Every = when.Day is not null || when.Length is not null ? null : every }; book.Change(moved); return new(true, c.Say($"Mudei: {Describe(c, moved)}.", $"Changed: {Describe(c, moved)}."));
        });
    }

    private DateTime? Same(Reminder one, TimeSpan hour, When when)
    {
        TimeSpan[] options = when.At is { } found && !when.Sure ? [hour, hour + TimeSpan.FromHours(hour.Hours < 12 ? 12 : 0)] : [when.At?.TimeOfDay ?? hour];
        // Entre dez da manhã e dez da noite, a mais perto da hora que era.
        var time = options.OrderBy(o => (o - one.At.TimeOfDay).Duration()).First();
        if (one.Every is { } every) return every.Next(time, book.Now);
        var at = one.At.Date + time; return at > book.Now ? at : when.At;
    }

    /// <summary>O que ela diz ao desligar por completo: desligada, não avisa.</summary>
    public string? Leaving(string language) => book.All.Count is > 0 and var n ? Lang.Pick(language, n == 1 ? "Você tem um lembrete marcado, e desligada eu não aviso." : $"Você tem {n} lembretes marcados, e desligada eu não aviso.", n == 1 ? "You have a reminder set, and I can't remind you while I'm off." : $"You have {n} reminders set, and I can't remind you while I'm off.") : null;

    private ToolResult Add(ToolContext c, string said, string? told)
    {
        _asked = null; var now = book.Now; var when = SpokenWhen.Read(said, now); // O cérebro às vezes repete a hora dentro do assunto.
        var text = (told is { Length: > 0 } ? SpokenWhen.Read(told, now).Text is { Length: > 0 } clean ? clean : told : when.Text).Trim().TrimEnd('.');
        if (Secrets.In(text)) return new(false, c.Say("Isso parece senha, cartão ou documento. Eu não guardo. Use um cofre de senhas.", "That looks like a password, card or ID number. I don't store those. Use a password manager.")) { ForgetsTalk = true };
        // "Me lembra disso": quem sabe o que é "isso" é a conversa.
        if (told is null && IntentRouter.Normalize(text) is "isso" or "disso" or "disto" or "this" or "that" or "it") return new(false, c.Say("Diga do que você quer ser lembrado.", "Tell me what to remind you of.")) { AskMind = true };
        if (when.Unknown) return new(false, c.Say("Assim eu não sei. Repito por dia, dia útil, dia da semana ou do mês, um horário de cada vez.", "I can't do that one. I can repeat daily, on workdays, on weekdays you pick, or monthly, one time each."));
        if (when.Past) { _asked = ("", text, clock.GetUtcNow()); return new(false, c.Say("Esse horário já passou. Me diga outro.", "That time has passed. Give me another one.")); }
        if (when.At is not { } at) { _asked = (said, told, clock.GetUtcNow()); return new(true, when.Day is null && when.Every is null ? c.Say("Para quando?", "For when?") : c.Say("A que horas?", "At what time?")); }
        if (at > now.AddYears(2)) return new(false, c.Say("Marco até dois anos para a frente.", "I can set reminders up to two years ahead."));
        if (book.All.Count >= ReminderBook.Most) return new(false, c.Say("Já são duzentos lembretes. Cancele algum antes.", "There are already two hundred reminders. Cancel some first."));
        if (book.All.Any(r => r.At == at && r.Every == when.Every && IntentRouter.Normalize(r.Text) == IntentRouter.Normalize(text))) return new(true, c.Say("Esse já está marcado.", "That one is already set."));
        if (text.Length == 0 && when.Length is { } length) text = c.Say("acabou a contagem de ", "time's up: ") + Long(c, length);
        book.Add(text, at, when.Every, c.Language);
        var moment = when.Length is { } wait && wait < TimeSpan.FromHours(1) ? c.Say("daqui a ", "in ") + Long(c, wait) : when.Every is { } e ? $"{e.Spoken(c.Language)} {SpokenWhen.Spoken(at, now, c.Language, false)}" + (at.Date == now.Date ? "" : c.Say(", a partir de ", ", starting ") + Date(c, at, now)) : SpokenWhen.Spoken(at, now, c.Language);
        var open = !startsAlone() && (when.Every is not null || at.Date != now.Date) ? c.Say(" Preciso estar aberta na hora.", " I need to be open at that time.") : "";
        return new(true, c.Say("Marcado ", "Set ") + moment + (text.Length == 0 || when.Length is not null && when.Text.Length == 0 && told is null ? "" : $": {text}") + "." + open);
    }

    /// <summary>Acha pelo assunto, pela hora ("das nove") ou pela ordem. Havendo dúvida, mostra a lista e não mexe em nada.</summary>
    private (Reminder? One, ToolResult? No) Pick(ToolContext c, string which)
    {
        var all = book.All; if (all.Count == 0) return (null, new(true, c.Say("Nenhum lembrete marcado.", "No reminders set.")));
        if (SpokenNumber.Ordinal(IntentRouter.Normalize(which)) is { } n && (n == -1 ? all.Count : n) is var i && i >= 1) return i <= all.Count ? (all[i - 1], null) : Unsure(all);
        var when = SpokenWhen.Read(which, book.Now); IEnumerable<Reminder> some = all;
        if (when.Clock is { } hour) some = some.Where(r => r.At.TimeOfDay == hour || !when.Sure && hour.Hours < 12 && r.At.TimeOfDay == hour + TimeSpan.FromHours(12) || when.At?.TimeOfDay == r.At.TimeOfDay);
        if (when.Day is { } day) some = some.Where(r => DateOnly.FromDateTime(r.At) == day);
        if (when.Text.Length > 0) some = some.Where(r => MemorySearch.Holds(r.Text, when.Text));
        var found = some.ToArray(); return found.Length == 1 ? (found[0], null) : Unsure(found.Length == 0 ? all : found);
        (Reminder?, ToolResult?) Unsure(IReadOnlyList<Reminder> list) => (null, new(false, list.Count == all.Count && which.Length > 0 ? c.Say("Não achei esse. Os marcados estão na tela.", "I couldn't find that one. The ones set are on screen.") : c.Say("Há mais de um. Diga qual, pelo assunto ou pela ordem na lista.", "There's more than one. Tell me which, by subject or by position.")) { Panel = Panel(c, all) });
    }

    private string Describe(ToolContext c, Reminder r) => $"{r.Every?.Spoken(c.Language) + (r.Every is null ? "" : " ")}{SpokenWhen.Spoken(r.At, book.Now, c.Language, r.Every is null)}" + (r.Text.Length > 0 ? $", {r.Text}" : "");
    private string Soon(ToolContext c, DateTime at) => (at - book.Now) is var left && left < TimeSpan.FromHours(1) ? c.Say("daqui a ", "in ") + Long(c, TimeSpan.FromMinutes(Math.Round(left.TotalMinutes))) : SpokenWhen.Spoken(at, book.Now, c.Language);
    private static string Date(ToolContext c, DateTime at, DateTime now) => at.Date == now.Date.AddDays(1) ? c.Say("amanhã", "tomorrow") : at.ToString(c.Language == Lang.English ? "dddd, MMMM d" : "d 'de' MMMM", Lang.Culture(c.Language));
    private static string Long(ToolContext c, TimeSpan t)
    {
        if (t < TimeSpan.FromMinutes(2) && t.Seconds > 0) return c.Say($"{(int)t.TotalSeconds} segundos", $"{(int)t.TotalSeconds} seconds");
        var h = (int)t.TotalHours; var m = t.Minutes; var hours = h == 0 ? "" : h == 1 ? c.Say("uma hora", "one hour") : c.Say($"{h} horas", $"{h} hours"); var minutes = m == 0 && h > 0 ? "" : m == 1 ? c.Say("um minuto", "one minute") : c.Say($"{m} minutos", $"{m} minutes");
        return hours.Length > 0 && minutes.Length > 0 ? hours + c.Say(" e ", " and ") + minutes : hours + minutes;
    }
    private Panel Panel(ToolContext c, IReadOnlyList<Reminder> all) => new("reminders", c.Say("Lembretes", "Reminders"), [.. all.Any(r => r.At.Date == book.Now.Date) ? [new AgendaBlock(book.Now.TimeOfDay.TotalHours, [.. all.Where(r => r.At.Date == book.Now.Date).Select(r => r.At.TimeOfDay.TotalHours)])] : Array.Empty<Block>(), new RowsBlock([.. all.Take(12).Select((r, i) => new Row($"{i + 1}. {(r.Text.Length > 0 ? r.Text : c.Say("aviso", "alert"))}", $"{(r.At.Date == book.Now.Date ? c.Say("hoje", "today") : r.At.Date == book.Now.Date.AddDays(1) ? c.Say("amanhã", "tomorrow") : r.At.ToString(c.Language == Lang.English ? "MMM d" : "dd/MM", System.Globalization.CultureInfo.InvariantCulture))} {r.At:HH:mm}", r.Every?.Spoken(c.Language)))])]);
}
