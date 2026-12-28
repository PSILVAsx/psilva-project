using System.Text.Json;
using Aura.Core.Diagrams;
using Aura.Core.Intents;

namespace Aura.Core.Storage;

/// <summary>Diagramas que a pessoa mandou salvar, para abrir e mudar outro dia.</summary>
public sealed partial class AuraDatabase
{
    private readonly List<SavedDiagram> _diagrams = [];
    public IReadOnlyList<SavedDiagram> Diagrams { get { lock (_gate) return [.. _diagrams]; } }

    private void LoadDiagrams()
    {
        using var c = _db.CreateCommand(); c.CommandText = "SELECT id, project, body, at FROM diagrams ORDER BY id"; using var r = c.ExecuteReader();
        while (r.Read()) if (JsonSerializer.Deserialize<Diagram>(r.GetString(2)) is { } d) _diagrams.Add(new(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), d, DateTimeOffset.Parse(r.GetString(3))));
    }

    public void SaveDiagram(Diagram diagram, long? project, DateTimeOffset at)
    {
        lock (_gate)
        {
            var name = IntentRouter.Normalize(diagram.Title); var body = JsonSerializer.Serialize(diagram);
            if (_diagrams.FindIndex(d => d.Project == project && IntentRouter.Normalize(d.Diagram.Title) == name) is >= 0 and var i)
            { Run("UPDATE diagrams SET title = $t, body = $b, at = $a WHERE id = $i", null, ("$t", diagram.Title), ("$b", body), ("$a", at.ToString("O")), ("$i", _diagrams[i].Id)); _diagrams[i] = _diagrams[i] with { Diagram = diagram, At = at }; return; }
            Run("INSERT INTO diagrams(project, title, body, at) VALUES($p, $t, $b, $a)", null, ("$p", (object?)project ?? DBNull.Value), ("$t", diagram.Title), ("$b", body), ("$a", at.ToString("O")));
            _diagrams.Add(new((long)Scalar("SELECT last_insert_rowid()")!, project, diagram, at));
        }
    }

    public void DeleteDiagram(long id) { lock (_gate) { Run("DELETE FROM diagrams WHERE id = $i", null, ("$i", id)); _diagrams.RemoveAll(d => d.Id == id); Wipe(); } }
}
