namespace Aura.Core.Guardian;

/// <summary>Leitura pontual do computador. Null significa "sensor não disponível", nunca zero.</summary>
public sealed record SystemSnapshot(DateTimeOffset At)
{
    public string? CpuName { get; init; }
    public double? CpuPercent { get; init; }
    public double? CpuTemperature { get; init; }
    public double? CpuClockMhz { get; init; }
    public string? GpuName { get; init; }
    public double? GpuPercent { get; init; }
    public double? GpuTemperature { get; init; }
    public double? VramUsedGb { get; init; }
    public double? VramTotalGb { get; init; }
    public double? RamUsedGb { get; init; }
    public double? RamTotalGb { get; init; }
    public int? ProcessCount { get; init; }
    public TimeSpan? Uptime { get; init; }
    public IReadOnlyList<Volume> Volumes { get; init; } = [];
    public IReadOnlyList<Fan> Fans { get; init; } = [];
    public double? RamPercent => RamUsedGb is { } u && RamTotalGb is > 0 and { } t ? u / t * 100 : null;
}
public sealed record Volume(string Name, double FreeGb, double TotalGb) { public double UsedPercent => TotalGb > 0 ? (1 - FreeGb / TotalGb) * 100 : 0; }
public sealed record Fan(string Name, double Rpm);
/// <summary>Processos de mesmo nome somados. <c>Responding</c> só é false se alguma janela parou de responder.</summary>
public sealed record ProcessUsage(string Name, int Count, double MemoryMb, double CpuPercent, bool Responding);
public sealed record DiskHealth(string Name, bool? Healthy) { public double? Temperature { get; init; } public double? LifePercent { get; init; } }

public enum IncidentKind { UnexpectedShutdown, BlueScreen, DiskError, HardwareError, DriverFailure, DisplayDriverReset, AppCrash, AppHang, ServiceFailure, UpdateFailure, Other }
/// <summary>Eventos iguais do Windows agrupados: quantas vezes e quando foi a última.</summary>
public sealed record Incident(IncidentKind Kind, string Source, int EventId, string Subject, int Count, DateTimeOffset Last);

public interface ISystemProbe
{
    Task<SystemSnapshot> SnapshotAsync(CancellationToken cancellation);
    Task<IReadOnlyList<ProcessUsage>> ProcessesAsync(CancellationToken cancellation);
    Task<IReadOnlyList<DiskHealth>> DisksAsync(CancellationToken cancellation);
    Task<IReadOnlyList<Incident>> IncidentsAsync(TimeSpan window, CancellationToken cancellation);
}
