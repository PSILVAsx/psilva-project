using System.Globalization;
using Aura.Core.Reminders;

namespace Aura.Core.Storage;

public sealed partial class AuraDatabase
{
    private readonly List<Reminder> _reminders = [];
    public IReadOnlyList<Reminder> Reminders { get { lock (_gate) return [.. _reminders]; } }
    private static string Stamp(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

    private void LoadReminders()
    {
        using var c = _db.CreateCommand(); c.CommandText = "SELECT id, text, at, repeat, language FROM reminders ORDER BY id"; using var r = c.ExecuteReader();
        while (r.Read()) _reminders.Add(new(r.GetInt64(0), r.GetString(1), DateTime.Parse(r.GetString(2), CultureInfo.InvariantCulture), Repeat.Read(r.GetString(3)), r.GetString(4)));
    }
    public void AddReminder(string text, DateTime at, Repeat? every, string language)
    {
        lock (_gate) { Run("INSERT INTO reminders(text, at, repeat, language) VALUES($t, $a, $r, $l)", null, ("$t", text), ("$a", Stamp(at)), ("$r", every?.Code ?? ""), ("$l", language)); _reminders.Add(new((long)Scalar("SELECT last_insert_rowid()")!, text, at, every, language)); }
    }
    public void ChangeReminder(Reminder x)
    {
        lock (_gate) { Run("UPDATE reminders SET text = $t, at = $a, repeat = $r WHERE id = $i", null, ("$t", x.Text), ("$a", Stamp(x.At)), ("$r", x.Every?.Code ?? ""), ("$i", x.Id)); if (_reminders.FindIndex(r => r.Id == x.Id) is >= 0 and var i) _reminders[i] = x; }
    }
    public void DeleteReminder(long id) { lock (_gate) { Run("DELETE FROM reminders WHERE id = $i", null, ("$i", id)); _reminders.RemoveAll(r => r.Id == id); Wipe(); } }
}
