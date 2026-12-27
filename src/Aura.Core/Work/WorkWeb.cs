using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Aura.Core.Work;

/// <summary>
/// O caminho até o Trello e o Jira. A chave vai só no cabeçalho, só por https e só para o endereço do serviço;
/// não segue desvios, que poderiam levá-la a outro lugar. O que altera nunca é repetido sozinho, para não duplicar.
/// </summary>
public sealed class WorkWeb : IDisposable
{
    private readonly HttpClient _http;
    public WorkWeb(HttpMessageHandler handler) { _http = new(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8_000_000 }; _http.DefaultRequestHeaders.UserAgent.ParseAdd("AURA-Assistente/1.0"); _http.DefaultRequestHeaders.Accept.ParseAdd("application/json"); }

    public static bool Allowed(string host) => host is "api.trello.com" or "api.atlassian.com" || JiraAccount.SiteOf(host) == host;

    public async Task<JsonDocument> SendAsync(HttpMethod method, string host, string path, AuthenticationHeaderValue? key, object? body, CancellationToken cancellation)
    {
        if (!Allowed(host) || !path.StartsWith('/')) throw new InvalidOperationException("Endereço fora da lista.");
        using var request = new HttpRequestMessage(method, "https://" + host + path); request.Headers.Authorization = key;
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            using var answer = await _http.SendAsync(request, cancellation); var text = await answer.Content.ReadAsStringAsync(cancellation);
            if (answer.IsSuccessStatusCode) return JsonDocument.Parse(text.Length == 0 ? "{}" : text);
            throw new WorkException(answer.StatusCode switch { HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => WorkTrouble.Denied, HttpStatusCode.NotFound or HttpStatusCode.Gone => WorkTrouble.Missing, HttpStatusCode.TooManyRequests => WorkTrouble.Busy, >= HttpStatusCode.InternalServerError => WorkTrouble.Offline, _ => WorkTrouble.Refused }, Why(text));
        }
        catch (HttpRequestException) { throw new WorkException(WorkTrouble.Offline); }
        catch (JsonException) { throw new WorkException(WorkTrouble.Refused); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new WorkException(WorkTrouble.Offline); }
    }

    /// <summary>O Jira explica a recusa por campo; é o que ajuda a pessoa a resolver.</summary>
    private static string Why(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var all = new List<string>(); if (json.RootElement.ValueKind != JsonValueKind.Object) return "";
            if (json.RootElement.TryGetProperty("errorMessages", out var m) && m.ValueKind == JsonValueKind.Array) all.AddRange(m.EnumerateArray().Select(x => x.ToString()));
            if (json.RootElement.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Object) all.AddRange(e.EnumerateObject().Select(x => x.Value.ToString()));
            var s = string.Join(" ", all).ReplaceLineEndings(" "); return s.Length <= 160 ? s : s[..160];
        }
        catch (JsonException) { return ""; }
    }
    public void Dispose() => _http.Dispose();
}

internal static class Reading
{
    public static string Text(this JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    public static JsonElement? Part(this JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.Object or JsonValueKind.Array ? v : null;
    public static IEnumerable<JsonElement> List(this JsonElement e, string? name = null) => (name is null ? e : e.Part(name) ?? default) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];
    public static bool Yes(this JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    public static DateTimeOffset? Time(this JsonElement e, string name)
    {
        // O Jira escreve o fuso como +0000, sem os dois pontos.
        var s = e.Text(name); if (s.Length > 5 && s[^5] is '+' or '-' && s[^3] != ':') s = s[..^2] + ":" + s[^2..];
        return DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;
    }
    /// <summary>Texto de fora: uma linha só e de tamanho limitado.</summary>
    public static string Line(this JsonElement e, string name, int most = 200) { var s = string.Join(' ', new string([.. e.Text(name).Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries)); return s.Length <= most ? s : s[..most]; }
    public static Uri? Page(string s, string host) => Uri.TryCreate(s, UriKind.Absolute, out var u) && u is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } && u.Host == host ? u : null;
}
