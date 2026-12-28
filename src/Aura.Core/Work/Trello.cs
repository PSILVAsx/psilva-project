using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace Aura.Core.Work;

public sealed partial class Trello(WorkWeb web, Func<TrelloAccount?> account) : IWorkService
{
    private const string Host = "api.trello.com"; private (string Token, string Me)? _me;
    public string Id => "trello"; public string Name => "Trello"; public bool Connected => account() is { Valid: true };

    private Task<System.Text.Json.JsonDocument> Send(HttpMethod method, string path, CancellationToken ct) => Send(web, account() ?? throw new WorkException(WorkTrouble.Denied), method, path, ct);
    private static Task<System.Text.Json.JsonDocument> Send(WorkWeb web, TrelloAccount a, HttpMethod method, string path, CancellationToken ct) =>
        a.Valid ? web.SendAsync(method, Host, path, new AuthenticationHeaderValue("OAuth", $"oauth_consumer_key=\"{a.Key}\", oauth_token=\"{a.Token}\""), null, ct) : throw new WorkException(WorkTrouble.Denied);
    // Um código vindo de fora não pode mudar o endereço chamado.
    private static string Code(string id) => CodeForm().IsMatch(id) ? id : throw new WorkException(WorkTrouble.Refused);
    [GeneratedRegex("^[0-9a-f]{24}$")] private static partial Regex CodeForm();

    /// <summary>Confere a chave antes de guardar. Devolve o nome da conta.</summary>
    public static async Task<string> CheckAsync(WorkWeb web, TrelloAccount a, CancellationToken ct) { using var j = await Send(web, a, HttpMethod.Get, "/1/members/me?fields=fullName", ct); return j.RootElement.Line("fullName", 60); }

    public async Task<IReadOnlyList<WorkPlace>> PlacesAsync(CancellationToken ct)
    {
        using var j = await Send(HttpMethod.Get, "/1/members/me/boards?filter=open&fields=name,dateLastActivity", ct);
        return [.. j.RootElement.List().OrderByDescending(b => b.Time("dateLastActivity") ?? DateTimeOffset.MinValue).Select(b => new WorkPlace(Id, b.Text("id"), b.Line("name", 100)))];
    }

    private async Task<IReadOnlyList<WorkColumn>> ListsAsync(WorkPlace place, CancellationToken ct)
    {
        using var j = await Send(HttpMethod.Get, $"/1/boards/{Code(place.Id)}/lists?filter=open&fields=name", ct);
        return [.. j.RootElement.List().Select((l, i) => new WorkColumn(l.Text("id"), l.Line("name", 80), Stages.Of(l.Text("name"), i)))];
    }

    public async Task<WorkPage> ReadAsync(WorkPlace place, bool sprint, CancellationToken ct)
    {
        var board = Code(place.Id); var token = account()?.Token ?? "";
        if (_me?.Token != token) { using var m = await Send(HttpMethod.Get, "/1/members/me?fields=id", ct); _me = (token, m.RootElement.Text("id")); }
        var lists = ListsAsync(place, ct); var people = Send(HttpMethod.Get, $"/1/boards/{board}/members?fields=fullName", ct); var cards = Send(HttpMethod.Get, $"/1/boards/{board}/cards/visible?fields=name,idList,due,dueComplete,dateLastActivity,idMembers,shortUrl", ct);
        await Task.WhenAll(lists, people, cards); using var p = await people; using var c = await cards; var columns = await lists; var known = columns.ToDictionary(l => l.Id); var names = p.RootElement.List().DistinctBy(x => x.Text("id")).ToDictionary(x => x.Text("id"), x => x.Line("fullName", 60));
        var items = new List<WorkItem>();
        foreach (var x in c.RootElement.List())
        {
            if (!known.TryGetValue(x.Text("idList"), out var at)) continue; string[] who = [.. x.List("idMembers").Select(m => m.ToString())];
            if (x.Yes("dueComplete")) at = at with { Stage = Stage.Done };
            items.Add(new(x.Text("id"), "", x.Line("name"), at, [.. who.Select(w => names.GetValueOrDefault(w, "?"))], who.Contains(_me.Value.Me), x.Time("due") is { } due ? DateOnly.FromDateTime(due.LocalDateTime) : null, x.Time("dateLastActivity"), Work.Reading.Page(x.Text("shortUrl"), "trello.com")));
        }
        return new(columns, items, true);
    }

    public async Task<IReadOnlyList<WorkColumn>> TargetsAsync(WorkPlace place, WorkItem item, CancellationToken ct) => [.. (await ListsAsync(place, ct)).Where(l => l.Id != item.Column.Id)];
    public async Task MoveAsync(WorkItem item, WorkColumn target, CancellationToken ct) { using var _ = await Send(HttpMethod.Put, $"/1/cards/{Code(item.Id)}?idList={Code(target.Id)}", ct); }

    public async Task<IWorkIntake> IntakeAsync(WorkPlace place, CancellationToken ct)
    {
        var lists = await ListsAsync(place, ct); return lists.FirstOrDefault(l => l.Stage == Stage.ToDo) is { } first ? new Intake(this, first) : throw new WorkException(WorkTrouble.Refused, "o quadro não tem lista aberta");
    }
    private sealed class Intake(Trello trello, WorkColumn list) : IWorkIntake
    {
        public string Where => list.Name;
        public async Task CreateAsync(NewWork w, CancellationToken ct)
        {
            var due = w.Due is { } d ? "&due=" + Uri.EscapeDataString(new DateTimeOffset(d.ToDateTime(new(18, 0)), TimeZoneInfo.Local.GetUtcOffset(d.ToDateTime(new(18, 0)))).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)) : "";
            using var _ = await trello.Send(HttpMethod.Post, $"/1/cards?idList={Code(list.Id)}&pos=bottom&name={Uri.EscapeDataString(w.Title)}&desc={Uri.EscapeDataString(w.Detail)}{due}", ct);
        }
    }
}
