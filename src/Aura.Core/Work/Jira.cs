using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aura.Core.Intents;

namespace Aura.Core.Work;

public sealed partial class Jira(WorkWeb web, Func<JiraAccount?> account) : IWorkService
{
    private const string Gate = "api.atlassian.com"; private const int Pages = 4;
    public string Id => "jira"; public string Name => "Jira"; public bool Connected => account() is { Valid: true };

    private Task<JsonDocument> Send(HttpMethod method, string path, object? body, CancellationToken ct) => Send(web, account() ?? throw new WorkException(WorkTrouble.Denied), method, path, body, ct);
    private static Task<JsonDocument> Send(WorkWeb web, JiraAccount a, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (!a.Valid) throw new WorkException(WorkTrouble.Denied); var key = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{a.Email}:{a.Token}")));
        return a.Cloud is { } cloud ? web.SendAsync(method, Gate, $"/ex/jira/{cloud}/rest/api/3{path}", key, body, ct) : web.SendAsync(method, a.Site, "/rest/api/3" + path, key, body, ct);
    }

    /// <summary>Confere a chave antes de guardar. Um token com permissões limitadas é recusado no endereço do site; aí tenta pela porta central.</summary>
    public static async Task<(JiraAccount Account, string Name)> CheckAsync(WorkWeb web, JiraAccount a, CancellationToken ct)
    {
        try { return await Ask(a with { Cloud = null }); }
        catch (WorkException e) when (e.Trouble == WorkTrouble.Denied)
        {
            string cloud; using (var j = await web.SendAsync(HttpMethod.Get, a.Site, "/_edge/tenant_info", null, null, ct)) cloud = j.RootElement.Text("cloudId");
            if (!JiraAccount.CloudForm().IsMatch(cloud)) throw; return await Ask(a with { Cloud = cloud });
        }
        async Task<(JiraAccount, string)> Ask(JiraAccount x) { using var j = await Send(web, x, HttpMethod.Get, "/myself", null, ct); return j.RootElement.Text("accountId") is { Length: > 0 } me ? (x with { Me = me }, j.RootElement.Line("displayName", 60)) : throw new WorkException(WorkTrouble.Denied); }
    }

    public async Task<IReadOnlyList<WorkPlace>> PlacesAsync(CancellationToken ct)
    {
        using var j = await Send(HttpMethod.Get, "/project/search?maxResults=100&orderBy=-lastIssueUpdatedTime", null, ct);
        return [.. j.RootElement.List("values").Select(p => new WorkPlace(Id, p.Text("key"), p.Line("name", 100)))];
    }

    // A sigla entra em uma consulta: só letras, números e sublinhado.
    private static string Key(string key) => KeyForm().IsMatch(key) ? key : throw new WorkException(WorkTrouble.Refused);
    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,50}$")] private static partial Regex KeyForm();
    private static string IssueKey(string key) => key.LastIndexOf('-') is > 0 and var at && key[(at + 1)..].All(char.IsAsciiDigit) && Key(key[..at]).Length > 0 ? key : throw new WorkException(WorkTrouble.Refused);
    private static WorkColumn Column(JsonElement? status, string? id = null) => new(id ?? status?.Text("id") ?? "", status?.Line("name", 80) ?? "?", (status?.Part("statusCategory")?.Text("key")) switch { "done" => Stage.Done, "indeterminate" => Stage.Doing, _ => Stage.ToDo });

    public async Task<WorkPage> ReadAsync(WorkPlace place, bool sprint, CancellationToken ct)
    {
        var a = account() ?? throw new WorkException(WorkTrouble.Denied); var items = new List<WorkItem>(); string? next = null; var complete = false;
        var jql = $"project = \"{Key(place.Id)}\" AND {(sprint ? "sprint in openSprints()" : "statusCategory != Done")} ORDER BY updated DESC";
        for (var page = 0; page < Pages && !complete; page++)
        {
            var body = new Dictionary<string, object> { ["jql"] = jql, ["maxResults"] = 100, ["fields"] = new[] { "summary", "status", "assignee", "duedate", "updated" } }; if (next is not null) body["nextPageToken"] = next;
            using var j = await Send(HttpMethod.Post, "/search/jql", body, ct);
            foreach (var x in j.RootElement.List("issues"))
            {
                var f = x.Part("fields") ?? default; var who = f.Part("assignee"); var key = x.Text("key"); if (items.Any(i => i.Key == key)) continue;
                items.Add(new(key, key, f.Line("summary"), Column(f.Part("status")), who is { } w ? [w.Line("displayName", 60)] : [], who?.Text("accountId") is { Length: > 0 } id && id == a.Me, DateOnly.TryParseExact(f.Text("duedate"), "yyyy-MM-dd", out var due) ? due : null, f.Time("updated"), Work.Reading.Page($"https://{a.Site}/browse/{Uri.EscapeDataString(key)}", a.Site)));
            }
            var token = j.RootElement.Text("nextPageToken"); complete = token.Length == 0 || token == next || j.RootElement.Yes("isLast"); next = token;
        }
        return new([.. items.Select(i => i.Column).DistinctBy(c => c.Id).OrderBy(c => c.Stage)], items, complete);
    }

    public async Task<IReadOnlyList<WorkColumn>> TargetsAsync(WorkPlace place, WorkItem item, CancellationToken ct)
    {
        using var j = await Send(HttpMethod.Get, $"/issue/{IssueKey(item.Key)}/transitions", null, ct);
        return [.. j.RootElement.List("transitions").Select(t => Column(t.Part("to"), t.Text("id"))).Where(t => t.Name != item.Column.Name)];
    }
    public async Task MoveAsync(WorkItem item, WorkColumn target, CancellationToken ct) { using var _ = await Send(HttpMethod.Post, $"/issue/{IssueKey(item.Key)}/transitions", new { transition = new { id = target.Id } }, ct); }

    public async Task<IWorkIntake> IntakeAsync(WorkPlace place, CancellationToken ct)
    {
        using var j = await Send(HttpMethod.Get, $"/issue/createmeta/{Key(place.Id)}/issuetypes?maxResults=100", null, ct);
        // Épico fica acima da tarefa e subtarefa precisa de uma dona: nenhum dos dois serve sozinho.
        (string Id, string Name)[] kinds = [.. j.RootElement.List("issueTypes").Where(t => !t.Yes("subtask") && !(t.TryGetProperty("hierarchyLevel", out var h) && h.ValueKind == JsonValueKind.Number && h.GetInt32() != 0)).Select(t => (t.Text("id"), t.Line("name", 60)))];
        if (kinds.Length == 0) throw new WorkException(WorkTrouble.Denied);
        string Pick(params string[] names) => names.Select(n => kinds.FirstOrDefault(k => IntentRouter.Normalize(k.Name) == n).Id).FirstOrDefault(i => i is not null) ?? kinds[0].Id;
        return new Intake(this, place, Pick("tarefa", "task"), Pick("historia", "story", "user story", "historia de usuario", "tarefa", "task"));
    }
    private sealed class Intake(Jira jira, WorkPlace place, string task, string story) : IWorkIntake
    {
        public string Where => "";
        public async Task CreateAsync(NewWork w, CancellationToken ct)
        {
            // Texto longo no Jira tem formato próprio: um documento com parágrafos. A data vai no texto porque muitos projetos não têm o campo de prazo na tela.
            var lines = (w.Detail + (w.Due is { } d ? $"\nPrazo: {d:dd/MM/yyyy}" : "")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var fields = new Dictionary<string, object> { ["project"] = new { key = place.Id }, ["issuetype"] = new { id = w.Story ? story : task }, ["summary"] = w.Title };
            if (lines.Length > 0) fields["description"] = new { type = "doc", version = 1, content = lines.Select(l => new { type = "paragraph", content = new[] { new { type = "text", text = l } } }) };
            using var _ = await jira.Send(HttpMethod.Post, "/issue", new { fields }, ct);
        }
    }
}
