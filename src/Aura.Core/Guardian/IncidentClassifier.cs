namespace Aura.Core.Guardian;

public sealed record RawEvent(string Provider, int Id, DateTimeOffset At, IReadOnlyList<string> Data);

/// <summary>Seleciona, entre milhares de eventos do Windows, os poucos que explicam um problema.</summary>
public static class IncidentClassifier
{
    /// <summary>Consulta usada nos logs System e Application: só estes provedores e números são lidos.</summary>
    public static readonly (string Log, string Provider, int[] Ids, IncidentKind Kind)[] Sources =
    [
        ("System", "Microsoft-Windows-Kernel-Power", [41], IncidentKind.UnexpectedShutdown),
        ("System", "Microsoft-Windows-WER-SystemErrorReporting", [1001], IncidentKind.BlueScreen),
        ("System", "disk", [7, 11, 51, 153], IncidentKind.DiskError),
        ("System", "Ntfs", [55], IncidentKind.DiskError),
        ("System", "Microsoft-Windows-Ntfs", [55], IncidentKind.DiskError),
        ("System", "stornvme", [11, 129], IncidentKind.DiskError),
        ("System", "storahci", [11, 129], IncidentKind.DiskError),
        ("System", "Microsoft-Windows-WHEA-Logger", [17, 18, 19, 20, 47], IncidentKind.HardwareError),
        ("System", "Display", [4101], IncidentKind.DisplayDriverReset),
        ("System", "Service Control Manager", [7026], IncidentKind.DriverFailure),
        ("System", "Service Control Manager", [7000, 7001, 7009, 7011, 7023, 7024, 7031, 7034], IncidentKind.ServiceFailure),
        ("System", "Microsoft-Windows-WindowsUpdateClient", [20], IncidentKind.UpdateFailure),
        ("Application", "Application Error", [1000], IncidentKind.AppCrash),
        ("Application", "Application Hang", [1002], IncidentKind.AppHang),
    ];

    public static string Query(string log, TimeSpan window)
    {
        var parts = Sources.Where(s => s.Log == log).Select(s => $"(Provider[@Name='{s.Provider}'] and ({string.Join(" or ", s.Ids.Select(i => $"EventID={i}"))}))");
        return $"*[System[TimeCreated[timediff(@SystemTime) <= {(long)window.TotalMilliseconds}] and ({string.Join(" or ", parts)})]]";
    }

    public static IReadOnlyList<Incident> Group(IEnumerable<RawEvent> events) =>
        [.. events.Select(e => (Event: e, Kind: KindOf(e))).Where(x => x.Kind is not null)
            .Select(x => (x.Event, Kind: x.Kind!.Value, Subject: SubjectOf(x.Event, x.Kind.Value)))
            .Where(x => x.Kind != IncidentKind.DriverFailure || x.Subject.Length > 0)
            .GroupBy(x => (x.Kind, x.Subject))
            .Select(g => { var last = g.MaxBy(x => x.Event.At).Event; return new Incident(g.Key.Kind, last.Provider, last.Id, g.Key.Subject, g.Count(), last.At); })
            .OrderBy(i => i.Kind).ThenByDescending(i => i.Count)];

    private static IncidentKind? KindOf(RawEvent e)
    {
        foreach (var s in Sources) if (s.Provider == e.Provider && s.Ids.Contains(e.Id)) return s.Kind;
        return null;
    }
    // Nesses eventos o Windows põe o nome do programa, serviço ou driver no primeiro campo de dados.
    private static string SubjectOf(RawEvent e, IncidentKind kind) => kind is IncidentKind.DriverFailure ? Drivers(e) : kind is IncidentKind.AppCrash or IncidentKind.AppHang or IncidentKind.ServiceFailure
        ? e.Data.FirstOrDefault(d => !string.IsNullOrWhiteSpace(d))?.Trim() is { } name ? name.Length > 60 ? name[..60] : name : e.Provider : "";

    // "dam" (economia de energia de tablets) não carrega em quase nenhum PC de mesa. Não é defeito.
    private static string Drivers(RawEvent e) => string.Join(", ", e.Data.SelectMany(d => d.Split(['\r', '\n', ' '], StringSplitOptions.RemoveEmptyEntries)).Where(d => d != "dam").Distinct().Take(3));
}
