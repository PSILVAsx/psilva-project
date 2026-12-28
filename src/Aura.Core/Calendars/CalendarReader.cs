using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Work;
using Aura.Core.World;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace Aura.Core.Calendars;

/// <summary>Um compromisso, já no horário local.</summary>
/// <param name="Join">Endereço para entrar na reunião, só dos serviços conhecidos.</param>
public sealed record Meeting(string Title, DateTime Start, DateTime End, bool AllDay, string Place, Uri? Join, string From);

/// <summary>
/// O endereço secreto que o Google e o Outlook dão para ver a agenda em outro programa. Quem tem o endereço lê a agenda:
/// por isso ele é tratado como chave. Ele só permite ler, então daqui nada é criado, mudado ou apagado.
/// </summary>
public sealed record CalendarAccount(string Service, Uri Address)
{
    public string Name => NameOf(Service);
    public static string NameOf(string service) => service == "outlook" ? "Outlook" : "Google";

    /// <summary>Aceita só https, só dos dois serviços e só no formato do endereço de agenda.</summary>
    public static CalendarAccount? Of(string? pasted)
    {
        var s = pasted?.Trim() ?? ""; if (s.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s[9..];
        if (s.Length is 0 or > 2000 || !Uri.TryCreate(s, UriKind.Absolute, out var u) || u is not { Scheme: "https", IsDefaultPort: true, UserInfo: "" } || !u.AbsolutePath.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)) return null;
        return Hosts.TryGetValue(u.Host, out var service) && u.AbsolutePath.Contains("/calendar/", StringComparison.OrdinalIgnoreCase) ? new(service, u) : null;
    }
    internal static readonly IReadOnlyDictionary<string, string> Hosts = new Dictionary<string, string> { ["calendar.google.com"] = "google", ["outlook.live.com"] = "outlook", ["outlook.office365.com"] = "outlook", ["outlook.office.com"] = "outlook" };
}

/// <summary>De onde vêm os compromissos.</summary>
public interface ICalendarSource { string Service { get; } string Name { get; } Task<IReadOnlyList<Meeting>> ReadAsync(DateTime from, DateTime to, CancellationToken cancellation); }

/// <summary>Baixa e entende a agenda. Fica só na memória, por poucos minutos; nada é gravado no disco.</summary>
public sealed partial class CalendarReader : IDisposable
{
    private const int Largest = 12_000_000, Hops = 2; private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(3);
    private readonly HttpClient _http; private readonly TimeProvider _clock; private readonly Lock _gate = new(); private readonly Dictionary<Uri, (DateTimeOffset At, Ical.Net.Calendar Read)> _kept = [];

    public CalendarReader(HttpMessageHandler handler, TimeProvider clock) { _clock = clock; _http = new(handler) { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = Largest }; _http.DefaultRequestHeaders.UserAgent.ParseAdd("AURA-Assistente/1.0"); }
    /// <summary>Uma agenda ligada pelo endereço secreto.</summary>
    public ICalendarSource Of(CalendarAccount account) => new Source(this, account);
    private sealed record Source(CalendarReader Reader, CalendarAccount Account) : ICalendarSource { public string Service => Account.Service; public string Name => Account.Name; public Task<IReadOnlyList<Meeting>> ReadAsync(DateTime from, DateTime to, CancellationToken cancellation) => Reader.ReadAsync(Account, from, to, cancellation); }

    public void Forget() { lock (_gate) _kept.Clear(); }

    /// <returns>Os compromissos que tocam o período, em ordem.</returns>
    public async Task<IReadOnlyList<Meeting>> ReadAsync(CalendarAccount account, DateTime from, DateTime to, CancellationToken cancellation)
    {
        Ical.Net.Calendar? calendar = null; lock (_gate) if (_kept.TryGetValue(account.Address, out var k) && _clock.GetUtcNow() - k.At < Fresh) calendar = k.Read;
        if (calendar is null) { calendar = Parse(await GetAsync(account.Address, cancellation)); lock (_gate) _kept[account.Address] = (_clock.GetUtcNow(), calendar); }
        return Between(calendar, account.Name, from, to, _clock.LocalTimeZone);
    }

    private async Task<string> GetAsync(Uri address, CancellationToken cancellation)
    {
        try
        {
            for (var hop = 0; ; hop++)
            {
                using var answer = await _http.GetAsync(address, cancellation);
                // Só segue um desvio para outro endereço de agenda dos mesmos serviços: o endereço é um segredo.
                if ((int)answer.StatusCode is >= 300 and < 400 && hop < Hops && answer.Headers.Location is { } next && CalendarAccount.Of(new Uri(address, next).AbsoluteUri) is { } moved) { address = moved.Address; continue; }
                if (answer.IsSuccessStatusCode) return Encoding.UTF8.GetString(await answer.Content.ReadAsByteArrayAsync(cancellation));
                throw new WorkException(answer.StatusCode switch { HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => WorkTrouble.Denied, HttpStatusCode.NotFound or HttpStatusCode.Gone => WorkTrouble.Missing, HttpStatusCode.TooManyRequests => WorkTrouble.Busy, >= HttpStatusCode.InternalServerError => WorkTrouble.Offline, _ => WorkTrouble.Refused });
            }
        }
        catch (HttpRequestException) { throw new WorkException(WorkTrouble.Offline); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new WorkException(WorkTrouble.Offline); }
    }

    internal static Ical.Net.Calendar Parse(string text)
    {
        if (!text.TrimStart('\uFEFF', ' ', '\r', '\n').StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)) throw new WorkException(WorkTrouble.Refused);
        try { return Ical.Net.Calendar.Load(text.TrimStart('\uFEFF', ' ', '\r', '\n')) ?? throw new WorkException(WorkTrouble.Refused); }
        catch (Exception e) when (e is not WorkException and not OutOfMemoryException) { throw new WorkException(WorkTrouble.Refused, e.GetType().Name); }
    }

    internal static IReadOnlyList<Meeting> Between(Ical.Net.Calendar calendar, string from, DateTime start, DateTime end, TimeZoneInfo zone)
    {
        var found = new List<Meeting>(); var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(start, DateTimeKind.Unspecified), zone);
        // Volta um mês para pegar o que começou antes e ainda não acabou, como férias.
        foreach (var o in calendar.GetOccurrences<CalendarEvent>(new CalDateTime(utc.AddDays(-31))))
        {
            var at = o.Period.StartTime; var begins = Local(at); if (begins >= end) break;
            if (o.Source is not CalendarEvent e || string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            var ends = o.Period.EffectiveEndTime is { } last ? Local(last) : begins; if (ends <= start && !(begins >= start)) continue;
            var title = Line(e.Summary, 160); found.Add(new(title.Length > 0 ? title : "Compromisso sem título", begins, ends, !at.HasTime, Line(e.Location, 120), JoinOf(e), from));
        }
        return [.. found.OrderByDescending(m => m.AllDay).ThenBy(m => m.Start).ThenBy(m => m.End)];

        DateTime Local(CalDateTime t) => !t.HasTime || t.TzId is null ? t.Value : TimeZoneInfo.ConvertTimeFromUtc(t.AsUtc, zone);
    }

    /// <summary>O Teams e o Meet põem o endereço da reunião em campos próprios, no local ou no meio do texto.</summary>
    private static Uri? JoinOf(CalendarEvent e)
    {
        string?[] places = [.. e.Properties.Where(p => p.Name is "X-MICROSOFT-SKYPETEAMSMEETINGURL" or "X-GOOGLE-CONFERENCE").Select(p => p.Value?.ToString()), e.Location, e.Url?.ToString(), e.Description];
        return places.Where(p => p is { Length: > 0 }).SelectMany(p => Links().Matches(p!).Select(m => Rss.Safe(m.Value.TrimEnd('.', ',', ')', '>', ']'), Sites.Meetings))).FirstOrDefault(u => u is { AbsolutePath.Length: > 1 });
    }

    /// <summary>Texto de fora: uma linha só e de tamanho limitado.</summary>
    private static string Line(string? s, int most) { var t = string.Join(' ', new string([.. (s ?? "").Take(2000).Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries)); return t.Length <= most ? t : t[..most].TrimEnd() + "…"; }
    [GeneratedRegex(@"https://[^\s<>""']{4,1500}")] private static partial Regex Links();
    public void Dispose() => _http.Dispose();
}
