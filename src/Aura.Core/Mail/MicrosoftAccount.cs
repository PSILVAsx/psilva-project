using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aura.Core.Calendars;
using Aura.Core.Work;
using Aura.Core.World;

namespace Aura.Core.Mail;

/// <summary>E-mails, agenda e conversas da conta da empresa, pelo Microsoft Graph. Só existe o pedido de leitura: aqui não há como enviar nem apagar.</summary>
/// <param name="save">A Microsoft troca a chave de renovação de tempos em tempos; a nova precisa ser guardada.</param>
public sealed class MicrosoftAccount(HttpMessageHandler handler, MicrosoftSignIn door, Func<MicrosoftKey?> load, Action<MicrosoftKey> save, TimeProvider clock) : IMailbox, IChats, ICalendarSource, IDisposable
{
    public const string Host = "graph.microsoft.com";
    private readonly HttpClient _http = new(handler) { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 12_000_000 }; private readonly SemaphoreSlim _turn = new(1, 1); private (string For, string Access, DateTimeOffset Until)? _pass;

    public bool Connected => load() is not null; bool IChats.Connected => load() is { Chats: true };
    public string Name => "Outlook"; public string Service => "microsoft";

    // ---- E-mail
    private const string Fields = "$select=id,subject,from,receivedDateTime,isRead,importance,bodyPreview,webLink";
    public async Task<(int Unread, IReadOnlyList<MailItem> Items)> ListAsync(MailQuery q, CancellationToken cancellation)
    {
        var count = GetAsync("/me/mailFolders/inbox?$select=unreadItemCount", cancellation); string path;
        if (q.From is not null || q.About is not null)
        {
            // Os dois jeitos de filtrar não se misturam no Graph: aqui a busca, e o resto é filtrado depois.
            var words = string.Join(" AND ", new[] { Words(q.From) is { Length: > 0 } f ? $"from:{f}" : "", Words(q.About) }.Where(s => s.Length > 0)); path = $"/me/messages?{Fields}&$top=25&$search={Uri.EscapeDataString($"\"{words}\"")}";
        }
        else
        {
            var since = (q.Since is { } s ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(s, DateTimeKind.Unspecified), clock.LocalTimeZone) : clock.GetUtcNow().UtcDateTime.AddDays(-60)).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            path = $"/me/mailFolders/inbox/messages?{Fields}&$top=25&$orderby={Uri.EscapeDataString("receivedDateTime desc")}&$filter={Uri.EscapeDataString($"receivedDateTime ge {since}{(q.Unread ? " and isRead eq false" : "")}{(q.Important ? " and importance eq 'high'" : "")}")}";
        }
        using var json = await GetAsync(path, cancellation); using var inbox = await count;
        var items = json.RootElement.List("value").Select(m => new MailItem(m.Text("id"), m.Line("subject", 160), Who(m.Part("from")), m.Part("from")?.Part("emailAddress")?.Line("address") ?? "", Local(m.Time("receivedDateTime")), !m.Yes("isRead"), m.Text("importance") == "high", m.Line("bodyPreview", 200), Rss.Safe(m.Text("webLink"), Sites.Mail)))
            .Where(m => m.Id.Length > 0 && (!q.Unread || m.Unread) && (!q.Important || m.Important) && (q.Since is null || m.At >= q.Since)).OrderByDescending(m => m.At).Take(q.Most).ToArray();
        return (inbox.RootElement.TryGetProperty("unreadItemCount", out var n) && n.TryGetInt32(out var unread) ? unread : 0, items);
    }
    public async Task<string> ReadAsync(MailItem item, CancellationToken cancellation)
    {
        using var json = await GetAsync($"/me/messages/{Uri.EscapeDataString(item.Id)}?$select=body", cancellation, "outlook.body-content-type=\"text\""); var body = json.RootElement.Part("body") ?? default;
        return body.Text("contentType") == "html" ? Rss.Plain(body.Text("content"), 60_000) : body.Text("content");
    }

    // ---- Agenda
    public async Task<IReadOnlyList<Meeting>> ReadAsync(DateTime from, DateTime to, CancellationToken cancellation)
    {
        string Utc(DateTime t) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(t, DateTimeKind.Unspecified), clock.LocalTimeZone).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        using var json = await GetAsync($"/me/calendarView?startDateTime={Utc(from)}&endDateTime={Utc(to)}&$select=subject,start,end,isAllDay,isCancelled,location,onlineMeeting,responseStatus&$orderby={Uri.EscapeDataString("start/dateTime")}&$top=100", cancellation, "outlook.timezone=\"UTC\"");
        return [.. json.RootElement.List("value").Where(e => !e.Yes("isCancelled") && e.Part("responseStatus")?.Text("response") != "declined").Select(e =>
        {
            // O dia inteiro vem como meia-noite, sem fuso: converter jogaria para a véspera.
            var whole = e.Yes("isAllDay"); DateTime When(string side) => e.Part(side)?.Time("dateTime") is { } t ? whole ? t.UtcDateTime : Local(t) : from;
            return new Meeting(e.Line("subject", 160) is { Length: > 0 } s ? s : "Compromisso sem título", When("start"), When("end"), whole, e.Part("location")?.Line("displayName", 120) ?? "", Rss.Safe(e.Part("onlineMeeting")?.Text("joinUrl"), Sites.Meetings), Name);
        }).Where(m => m.Start < to && (m.End > from || m.Start >= from))];
    }

    // ---- Teams
    async Task<IReadOnlyList<Chat>> IChats.ListAsync(CancellationToken cancellation)
    {
        using var me = await GetAsync("/me?$select=id", cancellation); var mine = me.RootElement.Text("id");
        using var json = await GetAsync($"/me/chats?$expand=members,lastMessagePreview&$orderby={Uri.EscapeDataString("lastMessagePreview/createdDateTime desc")}&$top=25", cancellation);
        return [.. json.RootElement.List("value").Select(c =>
        {
            var others = c.List("members").Where(m => m.Text("userId") != mine).Select(m => m.Line("displayName", 60)).Where(n => n.Length > 0).ToArray(); var topic = c.Line("topic", 80);
            return new Chat(c.Text("id"), topic.Length > 0 ? topic : others.Length == 0 ? "conversa sem nome" : string.Join(", ", others.Take(3)) + (others.Length > 3 ? $" e mais {others.Length - 3}" : ""), c.Part("lastMessagePreview") is { } p ? Said(p, mine) : null, Rss.Safe(c.Text("webUrl"), Sites.Meetings));
        }).Where(c => c.Id.Length > 0)];
    }
    async Task<IReadOnlyList<ChatLine>> IChats.ReadAsync(Chat chat, CancellationToken cancellation)
    {
        using var me = await GetAsync("/me?$select=id", cancellation); var mine = me.RootElement.Text("id"); using var json = await GetAsync($"/chats/{Uri.EscapeDataString(chat.Id)}/messages?$top=30", cancellation);
        return [.. json.RootElement.List("value").Select(m => Said(m, mine)).OfType<ChatLine>().OrderBy(l => l.At)];
    }
    private ChatLine? Said(JsonElement m, string mine)
    {
        var text = Rss.Plain(m.Part("body")?.Text("content"), 1500); if (text.Length == 0 || m.Yes("isDeleted") || m.Part("from")?.Part("user") is not { } who) return null;
        return new(who.Text("id") == mine ? "você" : who.Line("displayName", 60), Local(m.Time("createdDateTime")), text);
    }

    /// <summary>O nome da conta, para confirmar que entrou.</summary>
    public static async Task<string> CheckAsync(HttpMessageHandler handler, string access, CancellationToken cancellation)
    {
        using var http = new HttpClient(handler, false) { Timeout = TimeSpan.FromSeconds(25) }; using var json = await FetchAsync(http, "/me?$select=displayName", access, null, cancellation); return json.RootElement.Line("displayName", 80);
    }

    // ---- Caminho
    private async Task<JsonDocument> GetAsync(string path, CancellationToken cancellation, string? prefer = null)
    {
        try { return await FetchAsync(_http, path, await PassAsync(false, cancellation), prefer, cancellation); }
        catch (WorkException e) when (e is { Trouble: WorkTrouble.Denied, Detail: "401" }) { return await FetchAsync(_http, path, await PassAsync(true, cancellation), prefer, cancellation); }
    }
    private async Task<string> PassAsync(bool renew, CancellationToken cancellation)
    {
        await _turn.WaitAsync(cancellation);
        try
        {
            var key = load() ?? throw new WorkException(WorkTrouble.Denied); if (!renew && _pass is { } p && p.For == key.Client + key.Name && p.Until > clock.GetUtcNow()) return p.Access;
            var (access, refresh, time) = await door.RenewAsync(key, cancellation); if (refresh != key.Refresh) save(key with { Refresh = refresh });
            _pass = (key.Client + key.Name, access, clock.GetUtcNow() + time - TimeSpan.FromMinutes(5)); return access;
        }
        finally { _turn.Release(); }
    }
    private static async Task<JsonDocument> FetchAsync(HttpClient http, string path, string access, string? prefer, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://" + Host + "/v1.0" + path); request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access); if (prefer is not null) request.Headers.TryAddWithoutValidation("Prefer", prefer);
        try
        {
            using var answer = await http.SendAsync(request, cancellation); if (answer.IsSuccessStatusCode) return JsonDocument.Parse(await answer.Content.ReadAsStringAsync(cancellation));
            throw new WorkException(answer.StatusCode switch { HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => WorkTrouble.Denied, HttpStatusCode.NotFound or HttpStatusCode.Gone => WorkTrouble.Missing, HttpStatusCode.TooManyRequests => WorkTrouble.Busy, >= HttpStatusCode.InternalServerError => WorkTrouble.Offline, _ => WorkTrouble.Refused }, ((int)answer.StatusCode).ToString(CultureInfo.InvariantCulture));
        }
        catch (HttpRequestException) { throw new WorkException(WorkTrouble.Offline); }
        catch (JsonException) { throw new WorkException(WorkTrouble.Refused); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new WorkException(WorkTrouble.Offline); }
    }

    public void Forget() => _pass = null;
    private DateTime Local(DateTimeOffset? t) => t is { } v ? TimeZoneInfo.ConvertTime(v, clock.LocalTimeZone).DateTime : DateTime.MinValue;
    private static string Who(JsonElement? from) => from?.Part("emailAddress") is { } a ? a.Line("name", 60) is { Length: > 0 } n ? n : a.Line("address", 80) : "";
    /// <summary>Só letras, números e espaço: o que a pessoa disse não vira comando da busca.</summary>
    private static string Words(string? s) => string.Join(' ', new string([.. (s ?? "").Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("AND" or "OR" or "NOT")).Take(6));
    public void Dispose() { _http.Dispose(); _turn.Dispose(); }
}
