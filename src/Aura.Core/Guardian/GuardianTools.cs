using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Guardian;

/// <summary>Perguntas sobre o computador. Todas só leem.</summary>
public static class GuardianTools
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public static IEnumerable<ITool> Create(ISystemProbe probe)
    {
        yield return Read("system.overview", "mostrar o uso de processador, memória e vídeo", 15, async (c, ct) =>
        {
            var s = await probe.SnapshotAsync(ct); var f = new Format(c);
            var gauges = new List<Gauge>();
            if (s.CpuPercent is { } cpu) gauges.Add(new(c.Say("Processador", "Processor"), cpu, f.N(cpu) + "%", Diagnosis.Grade(cpu, 90, 98)));
            if (s.RamPercent is { } ram) gauges.Add(new(c.Say("Memória", "Memory"), ram, f.N(ram) + "%", Diagnosis.Grade(ram, Diagnosis.RamWarn, Diagnosis.RamCritical)));
            if (s.GpuPercent is { } gpu) gauges.Add(new(c.Say("Vídeo", "Graphics"), gpu, f.N(gpu) + "%"));
            var rows = new List<Row>();
            if (s.RamUsedGb is { } ru && s.RamTotalGb is { } rt) rows.Add(new(c.Say("Memória em uso", "Memory in use"), c.Say($"{f.N(ru, "0.0")} de {f.N(rt)} GB", $"{f.N(ru, "0.0")} of {f.N(rt)} GB")));
            if (s.VramUsedGb is { } vu && s.VramTotalGb is { } vt) rows.Add(new(c.Say("Memória de vídeo", "Video memory"), c.Say($"{f.N(vu, "0.0")} de {f.N(vt)} GB", $"{f.N(vu, "0.0")} of {f.N(vt)} GB")));
            if (s.CpuTemperature is { } t) rows.Add(new(c.Say("Temperatura da CPU", "CPU temperature"), f.N(t) + " °C", Level: Diagnosis.Grade(t, Diagnosis.CpuWarn, Diagnosis.CpuCritical)));
            if (s.GpuTemperature is { } g) rows.Add(new(c.Say("Temperatura da GPU", "GPU temperature"), f.N(g) + " °C", Level: Diagnosis.Grade(g, Diagnosis.GpuWarn, Diagnosis.GpuCritical)));
            if (s.ProcessCount is { } n) rows.Add(new(c.Say("Processos", "Processes"), f.N(n)));
            if (s.Uptime is { } up) rows.Add(new(c.Say("Ligado há", "Up for"), f.Span(up)));

            var parts = new List<string>();
            if (s.CpuPercent is { } a) parts.Add(c.Say($"processador em {f.N(a)} por cento", $"processor at {f.N(a)} percent"));
            if (s.RamPercent is { } b) parts.Add(c.Say($"memória em {f.N(b)} por cento", $"memory at {f.N(b)} percent"));
            var worst = Diagnosis.Analyze(c.Language, s, [], [], []).FirstOrDefault();
            var speech = parts.Count == 0 ? c.Say("Não consegui ler os sensores agora.", "I couldn't read the sensors right now.")
                : Capital(string.Join(c.Say(" e ", " and "), parts)) + ". " + (worst is null ? c.Say("Tudo dentro do normal.", "All within normal.") : c.Say($"Atenção: {worst.Title.ToLower(f.Culture)}.", $"Heads up: {worst.Title.ToLower(f.Culture)}."));
            return new(parts.Count > 0, speech) { Panel = f.Panel("system", c.Say("Computador", "Computer"), s.At, new GaugesBlock(gauges), new RowsBlock(rows)),
                Leads = [.. Diagnosis.Grade(s.RamPercent, Diagnosis.RamWarn, Diagnosis.RamCritical) is not null ? new[] { Heavy("memory") } : Diagnosis.Grade(s.CpuPercent, 90, 98) is not null || Hot(s) ? [Heavy("cpu")] : [], .. Full(s) ? new[] { new ToolCall("programs.review") } : []] };
        });

        yield return Read("system.temperature", "mostrar temperaturas e ventoinhas, inclusive quando a máquina faz barulho ou esquenta", 15, async (c, ct) =>
        {
            var s = await probe.SnapshotAsync(ct); var f = new Format(c);
            var rows = new List<Row>(); var spoken = new List<string>();
            void Add(string label, string say, double? v, double warn, double critical)
            {
                if (v is not { } t) { rows.Add(new(label, c.Say("sem leitura", "no reading"))); return; }
                rows.Add(new(label, f.N(t) + " °C", Level: Diagnosis.Grade(t, warn, critical) ?? Level.Ok));
                spoken.Add(c.Say($"{say} em {f.N(t)} graus", $"{say} at {f.N(t)} degrees"));
            }
            Add(s.CpuName ?? c.Say("Processador", "Processor"), c.Say("processador", "processor"), s.CpuTemperature, Diagnosis.CpuWarn, Diagnosis.CpuCritical);
            Add(s.GpuName ?? c.Say("Placa de vídeo", "Graphics card"), c.Say("placa de vídeo", "graphics card"), s.GpuTemperature, Diagnosis.GpuWarn, Diagnosis.GpuCritical);
            rows.AddRange(s.Fans.Where(x => x.Rpm > 0).Take(4).Select(x => new Row(x.Name, f.N(x.Rpm) + " rpm")));
            var hot = Diagnosis.Analyze(c.Language, s with { RamUsedGb = null, Volumes = [] }, [], [], []).FirstOrDefault();
            var speech = spoken.Count == 0 ? c.Say("O Windows não me deu acesso aos sensores de temperatura.", "Windows gave me no access to the temperature sensors.")
                : Capital(string.Join(c.Say(" e ", " and "), spoken)) + ". " + (hot is null ? c.Say("Está normal.", "That's normal.") : hot.Advice);
            // Falta de sensor é dita com o motivo; ver docs/06-monitoramento.md.
            if (s.CpuTemperature is null && spoken.Count > 0) speech += c.Say(" O sensor do processador precisa do driver PawnIO.", " The processor sensor needs the PawnIO driver.");
            return new(spoken.Count > 0, speech) { Panel = f.Panel("temperature", c.Say("Temperatura", "Temperature"), s.At, new RowsBlock(rows)), Leads = Hot(s) ? [Heavy("cpu")] : [] };
        });

        yield return new DelegateTool(new("system.processes", "dizer quais programas mais consomem memória ou processador, quem é o culpado", Risk.ReadOnly)
        { Parameters = [new("sort", "ordem") { Allowed = ["memory", "cpu"] }] }, async (c, ct) =>
        {
            var all = await probe.ProcessesAsync(ct); var f = new Format(c); var byCpu = c.Text("sort") == "cpu";
            var top = (byCpu ? all.OrderByDescending(p => p.CpuPercent) : all.OrderByDescending(p => p.MemoryMb)).Take(6).ToList();
            if (top.Count == 0) return new(false, c.Say("Não consegui listar os processos.", "I couldn't list the processes."));
            string Value(ProcessUsage p) => byCpu ? f.N(p.CpuPercent, "0.0") + "%" : f.Memory(p.MemoryMb);
            var rows = top.Select(p => new Row(p.Count > 1 ? $"{p.Name} ({p.Count})" : p.Name, Value(p), p.Responding ? null : c.Say("não está respondendo", "not responding"), p.Responding ? null : Level.Warn)).ToList();
            var first = top[0];
            var speech = byCpu ? c.Say($"Quem mais usa o processador é {first.Name}, com {f.N(first.CpuPercent)} por cento.", $"{first.Name} uses the most processor, at {f.N(first.CpuPercent)} percent.")
                : c.Say($"Quem mais usa memória é {first.Name}, com {f.SpokenMemory(first.MemoryMb)}.", $"{first.Name} uses the most memory, {f.SpokenMemory(first.MemoryMb)}.");
            return new(true, speech) { Panel = f.Panel("processes", byCpu ? c.Say("Quem usa o processador", "Processor usage") : c.Say("Quem usa a memória", "Memory usage"), DateTimeOffset.Now, new RowsBlock(rows)) };
        });

        yield return Read("system.disks", "mostrar espaço e saúde dos discos", 25, async (c, ct) =>
        {
            var s = await probe.SnapshotAsync(ct); var disks = await probe.DisksAsync(ct); var f = new Format(c);
            var rows = s.Volumes.Select(v => new Row(v.Name, c.Say($"{f.Gb(v.FreeGb)} livres", $"{f.Gb(v.FreeGb)} free"), Level: Diagnosis.Grade(v.UsedPercent, Diagnosis.VolumeWarn, Diagnosis.VolumeCritical))).ToList();
            var health = disks.Select(d => new Row(d.Name, d.Healthy switch { true => c.Say("saudável", "healthy"), false => c.Say("em risco", "at risk"), _ => c.Say("sem leitura", "no reading") },
                string.Join(", ", new[] { d.LifePercent is { } l ? c.Say($"{f.N(l)}% de vida útil", $"{f.N(l)}% life left") : null, d.Temperature is { } t ? f.N(t) + " °C" : null }.OfType<string>()) is { Length: > 0 } x ? x : null,
                d.Healthy switch { true => Level.Ok, false => Level.Critical, _ => null })).ToList();
            var bad = disks.Where(d => d.Healthy == false).ToList(); var system = s.Volumes.FirstOrDefault();
            var speech = (system is null ? "" : c.Say($"Você tem {f.SpokenGb(system.FreeGb)} livres em {system.Name.TrimEnd(':', '\\')}. ", $"You have {f.SpokenGb(system.FreeGb)} free on {system.Name.TrimEnd(':', '\\')}. "))
                + (bad.Count > 0 ? c.Say($"O disco {bad[0].Name} mostra sinal de falha. Faça backup hoje.", $"Disk {bad[0].Name} shows signs of failure. Back up today.")
                : disks.Any(d => d.Healthy == true) ? c.Say("Os discos que consegui ler estão saudáveis.", "The disks I could read are healthy.") : c.Say("A saúde dos discos eu não consegui ler.", "I couldn't read disk health."));
            return new(true, speech) { Panel = f.Panel("disks", c.Say("Discos", "Disks"), s.At, new RowsBlock(rows), new RowsBlock(health)), Leads = Full(s) ? [new("programs.review")] : [] };
        });

        yield return Read("system.incidents", "listar erros recentes do Windows", 30, async (c, ct) =>
        {
            var all = await probe.IncidentsAsync(Window, ct); var f = new Format(c);
            if (all.Count == 0) return new(true, c.Say("Nenhum erro importante no Windows nos últimos sete dias.", "No important Windows errors in the last seven days."));
            var rows = all.OrderBy(i => i.Kind).ThenByDescending(i => i.Count).Take(6).Select(i => new Row(Diagnosis.Describe(i, c.Language), Diagnosis.Times(i.Count, c.Language),
                c.Say($"última em {i.Last.ToString("d/M HH:mm", f.Culture)}", $"last on {i.Last.ToString("MMM d, h:mm tt", f.Culture)}"), i.Kind <= IncidentKind.HardwareError ? Level.Critical : null)).ToList();
            var first = all.OrderBy(i => i.Kind).ThenByDescending(i => i.Count).First();
            var speech = c.Say($"Encontrei {(all.Count == 1 ? "um tipo de erro" : $"{all.Count} tipos de erro")} nos últimos sete dias. O mais importante: {Diagnosis.Describe(first, c.Language)}, {(first.Count == 1 ? "uma vez" : $"{first.Count} vezes")}.",
                $"I found {(all.Count == 1 ? "one kind of error" : $"{all.Count} kinds of errors")} in the last seven days. Most important: {Diagnosis.Describe(first, c.Language)}, {Diagnosis.Times(first.Count, c.Language)}.");
            return new(true, speech) { Panel = f.Panel("incidents", c.Say("Erros em sete dias", "Errors in seven days"), DateTimeOffset.Now, new RowsBlock(rows)) with { Source = c.Say("Log de Eventos do Windows", "Windows Event Log") } };
        });

        yield return Read("system.diagnose", "fazer um diagnóstico completo", 60, async (c, ct) =>
        {
            var f = new Format(c);
            var s = await probe.SnapshotAsync(ct); var p = await probe.ProcessesAsync(ct); var d = await probe.DisksAsync(ct); var i = await probe.IncidentsAsync(Window, ct);
            var found = Diagnosis.Analyze(c.Language, s, p, d, i);
            var blind = new List<string>();        // o que não deu para examinar é dito, não escondido
            if (s.CpuTemperature is null) blind.Add(c.Say("temperatura do processador", "processor temperature"));
            if (d.All(x => x.Healthy is null)) blind.Add(c.Say("saúde dos discos", "disk health"));
            Block body = found.Count == 0 ? new TextBlock(c.Say("Nada fora do normal em sensores, processos, discos e eventos dos últimos sete dias.", "Nothing unusual in sensors, processes, disks or the last seven days of events."))
                : new RowsBlock([.. found.Take(5).Select(x => new Row(x.Title, x.Evidence, x.Advice, x.Level))]);
            var blocks = new List<Block> { body };
            if (blind.Count > 0) blocks.Add(new TextBlock(c.Say("Sem leitura: ", "No reading: ") + string.Join(", ", blind) + "."));
            var speech = found.Count switch
            {
                0 => c.Say("Diagnóstico completo. Está tudo em ordem", "Diagnosis complete. Everything is in order"),
                1 => c.Say($"Encontrei um ponto de atenção: {found[0].Title}, {found[0].Evidence}. {found[0].Advice.TrimEnd('.')}", $"I found one issue: {found[0].Title}, {found[0].Evidence}. {found[0].Advice.TrimEnd('.')}"),
                _ => c.Say($"Encontrei {found.Count} pontos de atenção. O principal: {found[0].Title}, {found[0].Evidence}. {found[0].Advice.TrimEnd('.')}", $"I found {found.Count} issues. The main one: {found[0].Title}, {found[0].Evidence}. {found[0].Advice.TrimEnd('.')}"),
            } + (blind.Count > 0 ? c.Say($". Não consegui ler {string.Join(" e ", blind)}.", $". I couldn't read {string.Join(" and ", blind)}.") : ".");
            return new(true, speech) { Panel = f.Panel("diagnosis", c.Say("Diagnóstico", "Diagnosis"), s.At, [.. blocks]) };
        });
    }

    private static ToolCall Heavy(string sort) => new("system.processes", new Dictionary<string, object> { ["sort"] = sort });
    private static bool Hot(SystemSnapshot s) => Diagnosis.Grade(s.CpuTemperature, Diagnosis.CpuWarn, Diagnosis.CpuCritical) is not null;
    private static bool Full(SystemSnapshot s) => s.Volumes.Any(v => Diagnosis.Grade(v.UsedPercent, Diagnosis.VolumeWarn, Diagnosis.VolumeCritical) is not null);

    private static DelegateTool Read(string name, string description, int seconds, Func<ToolContext, CancellationToken, Task<ToolResult>> run) =>
        new(new(name, description, Risk.ReadOnly) { Timeout = TimeSpan.FromSeconds(seconds) }, run);
    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private sealed class Format(ToolContext c)
    {
        public System.Globalization.CultureInfo Culture { get; } = Lang.Culture(c.Language);
        public string N(double v, string f = "0") => v.ToString(f, Culture);
        public string Gb(double v) => v >= 1000 ? N(v / 1024, "0.0") + " TB" : N(v) + " GB";
        public string SpokenGb(double v) => v >= 1000 ? N(v / 1024, "0.0") + " terabytes" : N(v) + " gigabytes";
        public string Memory(double mb) => mb >= 1000 ? N(mb / 1024, "0.0") + " GB" : N(mb) + " MB";
        public string SpokenMemory(double mb) => mb >= 1000 ? N(mb / 1024, "0.0") + " gigabytes" : N(mb) + " megabytes";
        public string Span(TimeSpan t) => t.TotalDays >= 1 ? c.Say($"{(int)t.TotalDays} d {t.Hours} h", $"{(int)t.TotalDays}d {t.Hours}h") : c.Say($"{(int)t.TotalHours} h {t.Minutes} min", $"{(int)t.TotalHours}h {t.Minutes}m");
        public Panel Panel(string id, string title, DateTimeOffset at, params Block[] blocks) =>
            new(id, title, blocks) { Source = c.Say("Sensores do Windows", "Windows sensors"), Updated = at.ToLocalTime().ToString(c.Say("HH:mm:ss", "h:mm:ss tt"), Culture) };
    }
}
