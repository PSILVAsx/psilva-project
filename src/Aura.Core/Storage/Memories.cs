using System.Text;
using Aura.Core.Intents;

namespace Aura.Core.Storage;

public sealed record Project(long Id, string Name);
public sealed record Memory(long Id, long? Project, string Kind, string Text, DateTimeOffset At);

/// <summary>O que a pessoa mandou guardar. Fica só no aura.db deste computador.</summary>
public interface IMemories
{
    IReadOnlyList<Memory> Memories { get; }
    IReadOnlyList<Project> Projects { get; }
    Project? Current { get; }
    void Open(long? project);
    Project AddProject(string name, DateTimeOffset at);
    void DeleteProject(long id);
    /// <summary>false: a mesma coisa já estava guardada ou a memória está cheia.</summary>
    Saved Save(string text, string kind, long? project, DateTimeOffset at);
    void Delete(IReadOnlyCollection<long> ids);
}
public enum Saved { Yes, Known, Full }

public static class MemoryKind
{
    public const string Note = "note", Decision = "decision", Risk = "risk", Blocker = "blocker", Task = "task", Preference = "preference";
    public static readonly string[] All = [Note, Decision, Risk, Blocker, Task, Preference];
    public static string Name(string kind, string language) => kind switch
    {
        Decision => Lang.Pick(language, "Decisão", "Decision"), Risk => Lang.Pick(language, "Risco", "Risk"), Blocker => Lang.Pick(language, "Impedimento", "Blocker"),
        Task => Lang.Pick(language, "Tarefa", "Task"), Preference => Lang.Pick(language, "Preferência", "Preference"), _ => Lang.Pick(language, "Anotação", "Note"),
    };
}

/// <summary>Busca por palavras, sem modelo: imediata e previsível.</summary>
public static class MemorySearch
{
    private static readonly HashSet<string> Empty = [.. "que com sem por para pra pro uma uns umas dos das nos nas aos the and for with about voce voces ele ela eles elas meu meus minha minhas seu sua seus suas isso isto esse essa este esta aquele aquela como qual quais quando onde foi era sao ser sou esta estao tem ter tinha mais muito sobre the what when where who how you your are was were have has did does nao sim ainda ja eu me the of is it to in on my".Split(' ')];

    private static string[] Words(string text) => [.. IntentRouter.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => (w.Length > 2 || char.IsDigit(w[0])) && !Empty.Contains(w)).Distinct()];
    // "reuniões" encontra "reunião", "pagamentos" encontra "pagamento": o começo da palavra basta.
    private static bool Same(string a, string b) => a == b || Math.Min(a.Length, b.Length) >= 4 && Common(a, b) >= Math.Max(4, Math.Max(a.Length, b.Length) - 3);
    private static int Common(string a, string b) { var n = 0; while (n < a.Length && n < b.Length && a[n] == b[n]) n++; return n; }

    /// <summary>O texto tem todas as palavras ditas, mesmo no plural ou em outra forma.</summary>
    internal static bool Holds(string text, string said) => Words(said) is { Length: > 0 } asked && Words(text) is var has && asked.All(a => has.Any(h => Same(a, h)));

    /// <summary>As que contêm todas as palavras do assunto. Serve para mostrar e para apagar, por isso é rigorosa.</summary>
    public static IReadOnlyList<Memory> About(this IMemories store, string subject)
    {
        var asked = Words(subject); if (asked.Length == 0) return [];
        return [.. store.Memories.Where(m => Words(Full(store, m)) is var has && asked.All(a => has.Any(h => Same(a, h)))).OrderByDescending(m => m.Id)];
    }

    /// <summary>As que têm alguma relação com a frase, da mais para a menos ligada. Palavra rara pesa mais.</summary>
    public static IReadOnlyList<Memory> Related(this IMemories store, string text)
    {
        var asked = Words(text); if (asked.Length == 0) return [];
        var all = store.Memories.Select(m => (Memory: m, Words: Words(Full(store, m)))).ToArray();
        var weight = asked.ToDictionary(a => a, a => Math.Log(1 + (double)all.Length / Math.Max(1, all.Count(m => m.Words.Any(h => Same(a, h))))));
        return [.. all.Select(m => (m.Memory, Score: asked.Where(a => m.Words.Any(h => Same(a, h))).Sum(a => weight[a]))).Where(m => m.Score > 0).OrderByDescending(m => m.Score).ThenByDescending(m => m.Memory.Id).Select(m => m.Memory)];
    }

    /// <summary>O que a pessoa ensinou e serve para esta frase: a mesma expressão, ou uma bem parecida.</summary>
    internal static string Lessons(IReadOnlyDictionary<string, string> taught, string text)
    {
        var said = Words(text); var whole = $" {IntentRouter.Normalize(text)} ";
        return string.Join('\n', taught.Select(t => (t.Key, t.Value, Words: Words(t.Key))).Select(t => (t.Key, t.Value, Score: whole.Contains($" {t.Key} ", StringComparison.Ordinal) ? 1 : t.Words.Length < 2 ? 0 : (double)t.Words.Count(w => said.Any(s => Same(w, s))) / t.Words.Length))
            .Where(t => t.Score >= .6).OrderByDescending(t => t.Score).Take(3).Select(t => $"- Ela te ensinou: \"{t.Key}\" quer dizer \"{t.Value}\""));
    }

    /// <summary>Quanto cada trecho tem a ver com a pergunta, de 0 (nada) a 1 (todas as palavras). Palavra rara pesa mais.</summary>
    public static double[] Closeness(IReadOnlyList<string> texts, string asked)
    {
        var words = Words(asked); if (words.Length == 0) return new double[texts.Count];
        var has = texts.Select(Words).ToArray(); var weight = words.Select(w => Math.Log(1 + (double)texts.Count / Math.Max(1, has.Count(h => h.Any(x => Same(w, x)))))).ToArray(); var total = weight.Sum();
        return [.. has.Select(h => words.Select((w, i) => h.Any(x => Same(w, x)) ? weight[i] : 0).Sum() / total)];
    }

    public static string? ProjectName(this IMemories store, Memory m) => m.Project is { } id ? store.Projects.FirstOrDefault(p => p.Id == id)?.Name : null;
    private static string Full(IMemories store, Memory m) => $"{m.Text} {store.ProjectName(m)} {MemoryKind.Name(m.Kind, Lang.Portuguese)} {MemoryKind.Name(m.Kind, Lang.English)}";

    /// <summary>O projeto com esse nome; senão, o único que contém todas as palavras ditas.</summary>
    public static Project? FindProject(this IMemories store, string name)
    {
        var said = IntentRouter.Normalize(name);
        if (store.Projects.FirstOrDefault(p => IntentRouter.Normalize(p.Name) == said) is { } exact) return exact;
        var asked = Words(name); if (asked.Length == 0) return null;
        Project[] close = [.. store.Projects.Where(p => Words(p.Name) is var has && asked.All(a => has.Any(h => Same(a, h))))];
        return close.Length == 1 ? close[0] : null;
    }

    /// <summary>Resumo curto para o cérebro: o projeto aberto, as preferências e o que tem a ver com o pedido.</summary>
    public static string Brief(this IMemories store, string text)
    {
        const int most = 14, letters = 2200; var current = store.Current; var s = new StringBuilder();
        if (current is not null) s.Append("Projeto aberto: ").Append(current.Name).Append('\n');
        var newest = store.Memories.OrderByDescending(m => m.Id).ToArray();
        // As preferências entram primeiro, poucas; depois o assunto; o que sobrar é do projeto aberto.
        var picked = newest.Where(m => m.Kind == MemoryKind.Preference).Take(5).Concat(store.Related(text).Take(8)).Concat(newest.Where(m => current is not null && m.Project == current.Id)).Distinct().Take(most);
        foreach (var m in picked)
        {
            var line = $"- {MemoryKind.Name(m.Kind, Lang.Portuguese)}{(store.ProjectName(m) is { } p ? $" do projeto {p}" : "")}, em {m.At.ToLocalTime():dd/MM/yyyy}: {m.Text}\n";
            if (s.Length + line.Length > letters) break; s.Append(line);
        }
        return s.ToString().TrimEnd();
    }
}

public sealed partial class AuraDatabase
{
    private const int MostMemories = 3000;
    private readonly List<Memory> _memories = []; private readonly List<Project> _projects = []; private long? _current;

    public IReadOnlyList<Memory> Memories { get { lock (_gate) return [.. _memories]; } }
    public IReadOnlyList<Project> Projects { get { lock (_gate) return [.. _projects]; } }
    public Project? Current { get { lock (_gate) return _projects.FirstOrDefault(p => p.Id == _current); } }
    /// <summary>Para entregar ao cérebro sem que ele conheça o banco.</summary>
    public string Brief(string text)
    {
        var lessons = MemorySearch.Lessons(All, text); var known = MemorySearch.Brief(this, text);
        return lessons.Length == 0 ? known : known.Length == 0 ? lessons : lessons + "\n" + known;
    }

    private void LoadMemories()
    {
        using var c = _db.CreateCommand(); c.CommandText = "SELECT id, name FROM projects ORDER BY id";
        using (var r = c.ExecuteReader()) while (r.Read()) _projects.Add(new(r.GetInt64(0), r.GetString(1)));
        c.CommandText = "SELECT id, project, kind, text, at FROM memories ORDER BY id";
        using (var r = c.ExecuteReader()) while (r.Read()) _memories.Add(new(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.GetString(2), r.GetString(3), DateTimeOffset.Parse(r.GetString(4))));
        _current = long.TryParse(Scalar("SELECT value FROM state WHERE key = 'project'") as string, out var id) ? id : null;
    }

    public void Open(long? project)
    {
        lock (_gate)
        {
            if (project is null) Run("DELETE FROM state WHERE key = 'project'");
            else Run("INSERT INTO state VALUES('project', $v) ON CONFLICT(key) DO UPDATE SET value = $v", null, ("$v", $"{project}"));
            _current = project;
        }
    }

    public Project AddProject(string name, DateTimeOffset at)
    {
        lock (_gate)
        {
            Run("INSERT INTO projects(name, created_at) VALUES($n, $a)", null, ("$n", name), ("$a", at.ToString("O")));
            var added = new Project((long)Scalar("SELECT last_insert_rowid()")!, name); _projects.Add(added); return added;
        }
    }

    public void DeleteProject(long id)
    {
        lock (_gate)
        {
            using (var step = _db.BeginTransaction())
            {
                foreach (var sql in new[] { "DELETE FROM memories WHERE project = $i", "DELETE FROM diagrams WHERE project = $i", "DELETE FROM projects WHERE id = $i", "DELETE FROM state WHERE key = 'project' AND value = CAST($i AS TEXT)" }) Run(sql, step, ("$i", id));
                step.Commit();
            }
            _memories.RemoveAll(m => m.Project == id); _projects.RemoveAll(p => p.Id == id); _diagrams.RemoveAll(d => d.Project == id); if (_current == id) _current = null;
            Wipe();
        }
    }

    public Saved Save(string text, string kind, long? project, DateTimeOffset at)
    {
        lock (_gate)
        {
            var same = IntentRouter.Normalize(text);
            if (_memories.Any(m => m.Project == project && m.Kind == kind && IntentRouter.Normalize(m.Text) == same)) return Saved.Known;
            if (_memories.Count >= MostMemories) return Saved.Full;
            Run("INSERT INTO memories(project, kind, text, at) VALUES($p, $k, $t, $a)", null, ("$p", (object?)project ?? DBNull.Value), ("$k", kind), ("$t", text), ("$a", at.ToString("O")));
            _memories.Add(new((long)Scalar("SELECT last_insert_rowid()")!, project, kind, text, at)); return Saved.Yes;
        }
    }

    public void Delete(IReadOnlyCollection<long> ids)
    {
        lock (_gate)
        {
            using (var step = _db.BeginTransaction()) { foreach (var id in ids) Run("DELETE FROM memories WHERE id = $i", step, ("$i", id)); step.Commit(); }
            _memories.RemoveAll(m => ids.Contains(m.Id)); Wipe();
        }
    }

    // O texto apagado some também do arquivo: secure_delete limpa o banco e isto esvazia o diário de escrita.
    private void Wipe() => Run("PRAGMA wal_checkpoint(TRUNCATE)");
}
