using Aura.Core.Tools;
using Microsoft.Data.Sqlite;

namespace Aura.Core.Storage;

/// <summary>O que foi executado, por quem e com que desfecho. Não guarda a fala do usuário.</summary>
public sealed record AuditEntry(DateTimeOffset At, string Tool, CallOrigin Origin, string Outcome, long Milliseconds);

public interface IAuditLog { void Write(AuditEntry entry); }

/// <summary>Atalhos de vocabulário que o usuário ensinou por voz: "quando eu disser X, faça Y".</summary>
public interface IVocabulary
{
    IReadOnlyDictionary<string, string> All { get; }
    void Learn(string phrase, string meaning);
    bool Forget(string phrase);
}

/// <summary>Banco local único (aura.db). Tabelas novas entram por migração numerada.</summary>
public sealed partial class AuraDatabase : IAuditLog, IVocabulary, IMemories, Diagrams.IDiagrams, Reminders.IReminders, IDisposable
{
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE audit(id INTEGER PRIMARY KEY, at TEXT NOT NULL, tool TEXT NOT NULL, origin TEXT NOT NULL, outcome TEXT NOT NULL, ms INTEGER NOT NULL);
        CREATE INDEX audit_at ON audit(at);
        CREATE TABLE vocabulary(phrase TEXT PRIMARY KEY, meaning TEXT NOT NULL, learned_at TEXT NOT NULL);
        """,
        """
        CREATE TABLE projects(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, created_at TEXT NOT NULL);
        CREATE TABLE memories(id INTEGER PRIMARY KEY AUTOINCREMENT, project INTEGER REFERENCES projects(id), kind TEXT NOT NULL, text TEXT NOT NULL, at TEXT NOT NULL);
        CREATE TABLE state(key TEXT PRIMARY KEY, value TEXT NOT NULL);
        """,
        "CREATE TABLE diagrams(id INTEGER PRIMARY KEY AUTOINCREMENT, project INTEGER REFERENCES projects(id), title TEXT NOT NULL, body TEXT NOT NULL, at TEXT NOT NULL);",
        "CREATE TABLE reminders(id INTEGER PRIMARY KEY AUTOINCREMENT, text TEXT NOT NULL, at TEXT NOT NULL, repeat TEXT NOT NULL, language TEXT NOT NULL);",
    ];
    private const int KeepAuditRows = 5000;

    private readonly SqliteConnection _db;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _vocabulary = [];

    public AuraDatabase(string path)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Run("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA secure_delete=ON;");
        var version = Convert.ToInt32(Scalar("PRAGMA user_version"));
        for (var i = version; i < Migrations.Length; i++)
        {
            using var step = _db.BeginTransaction();
            Run(Migrations[i], step);
            Run($"PRAGMA user_version={i + 1}", step);
            step.Commit();
        }
        // O registro tem tamanho limitado: disco também é recurso.
        Run($"DELETE FROM audit WHERE id <= (SELECT MAX(id) FROM audit) - {KeepAuditRows}");
        using var read = _db.CreateCommand();
        read.CommandText = "SELECT phrase, meaning FROM vocabulary";
        using var rows = read.ExecuteReader();
        while (rows.Read()) _vocabulary[rows.GetString(0)] = rows.GetString(1);
        LoadMemories(); LoadDiagrams(); LoadReminders();
    }

    public IReadOnlyDictionary<string, string> All { get { lock (_gate) return new Dictionary<string, string>(_vocabulary); } }

    public void Write(AuditEntry e)
    {
        lock (_gate) Run("INSERT INTO audit(at, tool, origin, outcome, ms) VALUES($a, $b, $c, $d, $e)", null,
            ("$a", e.At.ToString("O")), ("$b", e.Tool), ("$c", e.Origin.ToString()), ("$d", e.Outcome), ("$e", e.Milliseconds));
    }

    public void Learn(string phrase, string meaning)
    {
        lock (_gate)
        {
            Run("INSERT INTO vocabulary VALUES($a, $b, $c) ON CONFLICT(phrase) DO UPDATE SET meaning = $b, learned_at = $c", null,
                ("$a", phrase), ("$b", meaning), ("$c", DateTimeOffset.Now.ToString("O")));
            _vocabulary[phrase] = meaning;
        }
    }

    public bool Forget(string phrase)
    {
        lock (_gate) { Run("DELETE FROM vocabulary WHERE phrase = $a", null, ("$a", phrase)); return _vocabulary.Remove(phrase); }
    }

    public IReadOnlyList<AuditEntry> RecentAudit(int count)
    {
        lock (_gate)
        {
            using var c = _db.CreateCommand();
            c.CommandText = "SELECT at, tool, origin, outcome, ms FROM audit ORDER BY id DESC LIMIT $n"; c.Parameters.AddWithValue("$n", count);
            using var r = c.ExecuteReader(); var list = new List<AuditEntry>();
            while (r.Read()) list.Add(new(DateTimeOffset.Parse(r.GetString(0)), r.GetString(1), Enum.Parse<CallOrigin>(r.GetString(2)), r.GetString(3), r.GetInt64(4)));
            return list;
        }
    }

    private object? Scalar(string sql) { using var c = _db.CreateCommand(); c.CommandText = sql; return c.ExecuteScalar(); }
    private void Run(string sql, SqliteTransaction? step = null, params (string, object)[] values)
    {
        using var c = _db.CreateCommand(); c.CommandText = sql; c.Transaction = step;
        foreach (var (n, v) in values) c.Parameters.AddWithValue(n, v);
        c.ExecuteNonQuery();
    }
    public void Dispose() => _db.Dispose();
}
