using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Aura.Core;
using Aura.Core.Guardian;
using LibreHardwareMonitor.Hardware;

namespace Aura.App;

/// <summary>
/// Leitura do Windows sob demanda. Nada fica monitorando em segundo plano: os sensores
/// são abertos na pergunta e liberados depois de dois minutos sem uso.
/// </summary>
public sealed partial class WindowsProbe : ISystemProbe, IDisposable
{
    private readonly OnDemand<Sensors> _sensors = new(() => new Sensors(), TimeSpan.FromMinutes(2));

    public async Task<SystemSnapshot> SnapshotAsync(CancellationToken cancellation)
    {
        var before = CpuTimes();
        // O sensor é opcional: sem ele, CPU, memória e discos ainda respondem.
        Reading? r = null;
        try { r = await _sensors.UseAsync(s => s.Read(), cancellation); } catch (Exception e) when (e is not OperationCanceledException) { Log.Write("Sensores indisponíveis: " + e.Message); }
        await Task.Delay(350, cancellation);
        var after = CpuTimes(); var total = after.Total - before.Total;
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() }; var hasMemory = GlobalMemoryStatusEx(ref memory);
        const double Gb = 1024.0 * 1024 * 1024;
        return new(DateTimeOffset.Now)
        {
            CpuName = r?.CpuName, CpuPercent = total > 0 ? Math.Clamp(100.0 * (total - (after.Idle - before.Idle)) / total, 0, 100) : null,
            CpuTemperature = r?.CpuTemperature, CpuClockMhz = r?.CpuClock,
            GpuName = r?.GpuName, GpuPercent = r?.GpuLoad, GpuTemperature = r?.GpuTemperature, VramUsedGb = r?.VramUsed / 1024, VramTotalGb = r?.VramTotal / 1024,
            Fans = r?.Fans ?? [],
            RamTotalGb = hasMemory ? memory.TotalPhysical / Gb : null, RamUsedGb = hasMemory ? (memory.TotalPhysical - memory.AvailablePhysical) / Gb : null,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
            ProcessCount = Process.GetProcesses().Select(p => { p.Dispose(); return 1; }).Sum(),
            Volumes = [.. DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }).Select(d => new Volume(d.Name.TrimEnd('\\'), d.AvailableFreeSpace / Gb, d.TotalSize / Gb))
                .OrderByDescending(v => Environment.SystemDirectory.StartsWith(v.Name, StringComparison.OrdinalIgnoreCase))],
        };
    }

    public async Task<IReadOnlyList<ProcessUsage>> ProcessesAsync(CancellationToken cancellation)
    {
        static Dictionary<int, TimeSpan> Times()
        {
            var t = new Dictionary<int, TimeSpan>();
            foreach (var p in Process.GetProcesses()) using (p) try { t[p.Id] = p.TotalProcessorTime; } catch (Exception e) when (Gone(e)) { }
            return t;
        }
        var before = Times(); var clock = Stopwatch.StartNew();
        await Task.Delay(600, cancellation);
        var seconds = clock.Elapsed.TotalSeconds; var all = new List<(string Name, double Mb, double Cpu, bool Responding)>();
        foreach (var p in Process.GetProcesses())
            using (p)
                try
                {
                    if (p.Id is 0 or 4) continue;
                    double cpu = 0;
                    try { if (before.TryGetValue(p.Id, out var b)) cpu = 100 * (p.TotalProcessorTime - b).TotalSeconds / seconds / Environment.ProcessorCount; } catch (Exception e) when (Gone(e)) { }
                    all.Add((p.ProcessName, p.WorkingSet64 / 1048576.0, Math.Max(0, cpu), p.MainWindowHandle == 0 || p.Responding));
                }
                catch (Exception e) when (Gone(e)) { }          // terminou ou é protegido pelo sistema
        return [.. all.GroupBy(x => x.Name).Select(g => new ProcessUsage(g.Key, g.Count(), g.Sum(x => x.Mb), g.Sum(x => x.Cpu), g.All(x => x.Responding)))];
    }
    private static bool Gone(Exception e) => e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException;

    public Task<IReadOnlyList<DiskHealth>> DisksAsync(CancellationToken cancellation) => Task.Run<IReadOnlyList<DiskHealth>>(() =>
    {
        var list = new List<DiskHealth>();
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage"); scope.Connect();
            using var search = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk"));
            foreach (var item in search.Get())
                using (item)
                    // 0 saudável, 1 alerta, 2 em falha; qualquer outro valor é "não sei".
                    list.Add(new((item["FriendlyName"] as string)?.Trim() ?? "Disco", Convert.ToInt32(item["HealthStatus"] ?? 5) switch { 0 => true, 1 or 2 => false, _ => null }));
        }
        catch (ManagementException e) { Log.Write("Saúde dos discos indisponível: " + e.Message); }
        return list;
    }, cancellation);

    public Task<IReadOnlyList<Incident>> IncidentsAsync(TimeSpan window, CancellationToken cancellation) => Task.Run(() =>
    {
        var events = new List<RawEvent>();
        foreach (var log in new[] { "System", "Application" })
            try
            {
                using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, IncidentClassifier.Query(log, window)) { ReverseDirection = true });
                for (var n = 0; n < 2000 && reader.ReadEvent() is { } e; n++)
                    using (e)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        events.Add(new(e.ProviderName ?? "", e.Id, e.TimeCreated ?? DateTimeOffset.Now, [.. e.Properties.Select(p => p.Value?.ToString() ?? "")]));
                    }
            }
            catch (EventLogException e) { Log.Write($"Log {log} indisponível: {e.Message}"); }
        return IncidentClassifier.Group(events);
    }, cancellation);

    private sealed record Reading(string? CpuName, double? CpuTemperature, double? CpuClock, string? GpuName, double? GpuTemperature, double? GpuLoad, double? VramUsed, double? VramTotal, IReadOnlyList<Fan> Fans);

    private sealed class Sensors : IDisposable
    {
        private readonly Computer _computer = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMotherboardEnabled = true };
        public Sensors() => _computer.Open();
        public Reading Read()
        {
            foreach (var h in _computer.Hardware) { h.Update(); foreach (var s in h.SubHardware) s.Update(); }
            var cpu = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
            // Com mais de uma placa (vídeo integrado), vale a dedicada.
            var gpu = _computer.Hardware.Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel).OrderBy(h => h.HardwareType switch { HardwareType.GpuNvidia => 0, HardwareType.GpuAmd => 1, _ => 2 }).FirstOrDefault();
            static double? Get(IHardware? h, SensorType type, params string[] names)
            {
                var all = h?.Sensors.Where(s => s.SensorType == type && s.Value is > 0).ToList();
                if (all is null) return null;
                foreach (var n in names) if (all.FirstOrDefault(s => s.Name.Contains(n, StringComparison.OrdinalIgnoreCase)) is { } s) return s.Value;
                return null;
            }
            return new(cpu?.Name, Get(cpu, SensorType.Temperature, "Tctl", "Package", "Tdie", "Core"), Get(cpu, SensorType.Clock, "Core"),
                gpu?.Name, Get(gpu, SensorType.Temperature, "GPU Core"), gpu?.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name == "GPU Core")?.Value,
                Get(gpu, SensorType.SmallData, "GPU Memory Used", "Memory Used"), Get(gpu, SensorType.SmallData, "GPU Memory Total", "Memory Total"),
                [.. _computer.Hardware.SelectMany(h => h.Sensors.Concat(h.SubHardware.SelectMany(s => s.Sensors))).Where(s => s is { SensorType: SensorType.Fan, Value: > 0 }).Select(s => new Fan(s.Name, s.Value!.Value))]);
        }
        public void Dispose() => _computer.Close();
    }

    private static (long Idle, long Total) CpuTimes() => GetSystemTimes(out var idle, out var kernel, out var user) ? (idle, kernel + user) : default;
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetSystemTimes(out long idle, out long kernel, out long user);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public uint Length, Load; public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtended; }
    public void Dispose() => _sensors.Dispose();
}
