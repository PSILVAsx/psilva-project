using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Storage;

namespace Aura.Core.Reminders;

/// <param name="At">Hora do relógio da parede: se o fuso mudar, nove horas continua sendo nove horas.</param>
public sealed record Reminder(long Id, string Text, DateTime At, Repeat? Every, string Language);

public interface IReminders
{
    IReadOnlyList<Reminder> Reminders { get; }
    void AddReminder(string text, DateTime at, Repeat? every, string language);
    void ChangeReminder(Reminder reminder);
    void DeleteReminder(long id);
}

/// <summary>
/// Os lembretes e a espera pelo próximo. Sem nenhum marcado, nada roda; com algum, confere o relógio a cada meio minuto,
/// para acertar também depois de o computador dormir ou a hora mudar.
/// </summary>
public sealed class ReminderBook(IReminders store, TimeProvider clock, Action<string, string>? notify = null) : IAlerts
{
    public const int Most = 200; private static readonly TimeSpan Look = TimeSpan.FromSeconds(30), Late = TimeSpan.FromMinutes(3), Again = TimeSpan.FromHours(1);
    private readonly Lock _gate = new(); private TaskCompletionSource _changed = New(); private Reminder? _last; private DateTime _told;
    private static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Queue<(string Speech, string Language)> _news = [];
    /// <summary>Diz algo assim que puder: um trabalho longo terminou.</summary>
    public void Tell(string speech, string language)
    {
        lock (_gate) _news.Enqueue((speech, language)); Wake(); try { notify?.Invoke("AURA", speech); } catch (Exception) { /* ainda há a voz */ }
    }

    public DateTime Now => clock.GetLocalNow().DateTime;
    /// <summary>Do mais próximo para o mais distante.</summary>
    public IReadOnlyList<Reminder> All => [.. store.Reminders.OrderBy(r => r.At).ThenBy(r => r.Id)];
    /// <summary>O último que ela avisou, enquanto ainda faz sentido adiar.</summary>
    public Reminder? Last => _last is { } r && Now - _told < Again ? r : null;

    public void Add(string text, DateTime at, Repeat? every, string language) { store.AddReminder(text, at, every, language); Wake(); }
    public void Change(Reminder r) { store.ChangeReminder(r); Wake(); }
    public void Delete(Reminder r) { store.DeleteReminder(r.Id); Wake(); }
    public void Snoozed() => _last = null;
    private void Wake() { lock (_gate) { _changed.TrySetResult(); _changed = New(); } }

    public async Task DueAsync(CancellationToken cancellation)
    {
        while (true)
        {
            Task changed; lock (_gate) { if (_news.Count > 0) return; changed = _changed.Task; }
            if (All.FirstOrDefault() is not { } next) { await changed.WaitAsync(cancellation); continue; }
            var left = next.At - Now; if (left <= TimeSpan.Zero) return;
            using var enough = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            await Task.WhenAny(changed, Task.Delay(left < Look ? left + TimeSpan.FromMilliseconds(20) : Look, clock, enough.Token)); await enough.CancelAsync(); cancellation.ThrowIfCancellationRequested();
        }
    }

    public Alert? Take()
    {
        lock (_gate) if (_news.TryDequeue(out var said)) return new(said.Speech, said.Language, null);
        var now = Now; Reminder[] due = [.. All.Where(r => r.At <= now)]; if (due.Length == 0) return null;
        foreach (var r in due) if (r.Every is { } every) store.ChangeReminder(r with { At = every.Next(r.At.TimeOfDay, now) }); else store.DeleteReminder(r.Id);
        _last = due[^1]; _told = now; var language = due[^1].Language; string Say(string pt, string en) => Lang.Pick(language, pt, en);
        string One(Reminder r) => r.Text.Length > 0 ? r.Text : Say("está na hora", "it's time");
        string Tell(Reminder r) => now - r.At <= Late ? One(r) : Say($"{One(r)}, que era {SpokenWhen.Spoken(r.At, now, language, r.At.Date != now.Date)}", $"{One(r)}, from {SpokenWhen.Spoken(r.At, now, language, r.At.Date != now.Date)}");
        var late = due.Any(r => now - r.At > Late);
        var speech = due.Length == 1 ? (late ? Say("Lembrete atrasado: ", "Late reminder: ") : Say("Lembrete: ", "Reminder: ")) + Tell(due[0]) + "."
            : Say($"Você tem {due.Length} lembretes. ", $"You have {due.Length} reminders. ") + string.Join(". ", due.Take(5).Select(r => { var s = Tell(r); return char.ToUpper(s[0], Lang.Culture(language)) + s[1..]; })) + (due.Length > 5 ? Say(". Os outros estão na tela.", ". The others are on screen.") : ".");
        try { notify?.Invoke(Say("Lembrete", "Reminder"), string.Join('\n', due.Take(5).Select(r => $"{r.At:HH:mm}  {One(r)}"))); } catch (Exception) { /* sem o aviso do Windows, ainda há a voz e a tela */ }
        return new(speech, language, new("reminders", Say(due.Length == 1 ? "Lembrete" : "Lembretes", due.Length == 1 ? "Reminder" : "Reminders"), [new RowsBlock([.. due.Take(12).Select(r => new Row(Upper(One(r)), $"{r.At:HH:mm}"))])]));
        string Upper(string s) => char.ToUpper(s[0], Lang.Culture(language)) + s[1..];
    }
}
