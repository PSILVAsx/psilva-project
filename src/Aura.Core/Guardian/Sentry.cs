using System.Globalization;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Guardian;

/// <summary>
/// Avisa sozinha quando o computador entra em perigo de verdade, e quando sai dele. Só lê: nunca fecha nem muda nada.
/// Os limites são os críticos de <see cref="Diagnosis"/>, e não os de atenção: uma placa a 80 graus num jogo é normal, e aviso à toa vira ruído.
/// </summary>
public sealed class Sentry(ISystemProbe probe, Action<string, string> tell, TimeProvider clock, bool on, Action<bool> keep) : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(1);
    /// <summary>Três leituras seguidas acima, para falar; duas abaixo, com folga, para dizer que passou.</summary>
    internal const int Lasting = 3, Calm = 2;
    private static readonly TimeSpan Again = TimeSpan.FromMinutes(30), Full = TimeSpan.FromDays(1), Errors = TimeSpan.FromMinutes(15), Recent = TimeSpan.FromMinutes(30);
    // Um programa que fechou sozinho não entra: a pessoa viu acontecer.
    private static readonly IncidentKind[] Serious = [IncidentKind.BlueScreen, IncidentKind.UnexpectedShutdown, IncidentKind.DiskError, IncidentKind.HardwareError, IncidentKind.DisplayDriverReset];

    private sealed class State { public int Above, Below; public bool Told; public DateTimeOffset At = DateTimeOffset.MinValue; }
    private readonly Lock _gate = new(); private readonly Dictionary<string, State> _states = []; private ITimer? _timer; private int _busy; private bool _on = on;
    private DateTimeOffset _quiet = DateTimeOffset.MinValue, _checked = clock.GetUtcNow(), _seen = clock.GetUtcNow(); private (string What, DateTimeOffset At)? _last; private string _language = Lang.Portuguese;

    public bool On => _on;
    /// <summary>Começa a olhar, se estiver ligado. Desligado não há relógio nem leitura.</summary>
    public void Start() { lock (_gate) if (_on) _timer ??= clock.CreateTimer(_ => _ = LookAsync(), null, Every, Every); }

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("pc.guard", "vigiar o computador e avisar sozinha de calor, memória ou disco no limite e erro grave: ligar, desligar, silenciar por um tempo, ou dar detalhes do último aviso", Risk.Reversible)
        { Parameters = [new("mode", "o que fazer") { Required = true, Allowed = ["on", "off", "quiet", "details"] }, new("minutes", "por quantos minutos silenciar", ParameterKind.Number) { Min = 5, Max = 1440 }] }, async (c, ct) =>
        {
            _language = c.Language;
            switch (c.Text("mode"))
            {
                case "on": lock (_gate) { _on = true; _quiet = DateTimeOffset.MinValue; } keep(true); Start(); return new(true, c.Say("Estou de olho no computador. Só falo se algo chegar ao limite.", "I'm watching the computer. I'll only speak up if something hits its limit."));
                case "off": lock (_gate) { _on = false; _timer?.Dispose(); _timer = null; _states.Clear(); } keep(false); return new(true, c.Say("Parei de vigiar o computador.", "I stopped watching the computer."));
                case "quiet":
                    if (!_on) return new(false, c.Say("Não estou vigiando o computador agora.", "I'm not watching the computer right now."));
                    var minutes = c.Number("minutes") ?? 60; lock (_gate) _quiet = clock.GetUtcNow().AddMinutes(minutes);
                    return new(true, c.Say($"Sem avisos do computador por {Span(minutes, "pt")}.", $"No computer warnings for {Span(minutes, "en")}."));
                default: return await DetailsAsync(c, ct);
            }
        });
    }

    internal async Task LookAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var now = clock.GetUtcNow(); var s = await probe.SnapshotAsync(CancellationToken.None); var say = new List<string>();
            lock (_gate)
            {
                if (!_on) return; var quiet = now < _quiet;
                foreach (var (key, value, limit, back, rest) in Readings(s))
                {
                    var t = _states.TryGetValue(key, out var known) ? known : _states[key] = new();
                    t.Above = value >= limit ? t.Above + 1 : 0; t.Below = value < back ? t.Below + 1 : 0;
                    if (!t.Told && t.Above >= Lasting && now - t.At >= rest && !quiet) { t.Told = true; t.At = now; _last = (key, now); say.Add(Warning(key, value, s)); }
                    else if (t.Told && t.Below >= Calm) { t.Told = false; if (!quiet) say.Add(Passed(key, value)); }
                }
            }
            if (now - _checked >= Errors)
            {
                _checked = now;
                foreach (var i in (await probe.IncidentsAsync(Errors * 2, CancellationToken.None)).Where(i => Serious.Contains(i.Kind) && i.Last > _seen).OrderBy(i => i.Kind).Take(2).ToArray())
                {
                    lock (_gate) { if (i.Last > _seen) _seen = i.Last; if (now < _quiet || !_on) continue; _last = ("error", now); }
                    say.Add(Lang.Pick(_language, "O Windows registrou um erro grave: ", "Windows logged a serious error: ") + Lower(Diagnosis.Describe(i, _language)) + ".");
                }
            }
            if (say.Count > 0) tell(string.Join(" ", say), _language);
        }
        catch (Exception) { /* um sensor que falhou agora é lido de novo no minuto seguinte */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    private static IEnumerable<(string Key, double Value, double Limit, double Back, TimeSpan Wait)> Readings(SystemSnapshot s)
    {
        if (s.CpuTemperature is { } c) yield return ("cpu", c, Diagnosis.CpuCritical, Diagnosis.CpuWarn, Again);
        if (s.GpuTemperature is { } g) yield return ("gpu", g, Diagnosis.GpuCritical, Diagnosis.GpuWarn, Again);
        if (s.RamPercent is { } r) yield return ("memory", r, Diagnosis.RamCritical, Diagnosis.RamWarn, Again);
        foreach (var v in s.Volumes) yield return ("disk " + v.Name, v.UsedPercent, Diagnosis.VolumeCritical, Diagnosis.VolumeWarn, Full);
    }

    private string Warning(string key, double value, SystemSnapshot s) => key switch
    {
        "cpu" => T($"Atenção: o processador está em {N(value)} graus há alguns minutos.", $"Heads up: the processor has been at {N(value)} degrees for a few minutes."),
        "gpu" => T($"Atenção: a placa de vídeo está em {N(value)} graus há alguns minutos.", $"Heads up: the graphics card has been at {N(value)} degrees for a few minutes."),
        "memory" => T($"Atenção: a memória está quase cheia, em {N(value)} por cento.", $"Heads up: memory is almost full, at {N(value)} percent."),
        _ => T($"Atenção: restam só {N(s.Volumes.First(v => key.EndsWith(v.Name, StringComparison.Ordinal)).FreeGb)} gigabytes no disco {key[5..].TrimEnd(':', '\\')}.", $"Heads up: only {N(s.Volumes.First(v => key.EndsWith(v.Name, StringComparison.Ordinal)).FreeGb)} gigabytes left on drive {key[5..].TrimEnd(':', '\\')}."),
    };
    private string Passed(string key, double value) => key switch
    {
        "cpu" => T($"O processador voltou ao normal, em {N(value)} graus.", $"The processor is back to normal, at {N(value)} degrees."),
        "gpu" => T($"A placa de vídeo voltou ao normal, em {N(value)} graus.", $"The graphics card is back to normal, at {N(value)} degrees."),
        "memory" => T($"A memória voltou ao normal, em {N(value)} por cento.", $"Memory is back to normal, at {N(value)} percent."),
        _ => T($"O disco {key[5..].TrimEnd(':', '\\')} já tem espaço de novo.", $"Drive {key[5..].TrimEnd(':', '\\')} has room again."),
    };

    /// <summary>O que está por trás do último aviso, medido agora: os mesmos achados do diagnóstico, e quem mais pesa.</summary>
    private async Task<ToolResult> DetailsAsync(ToolContext c, CancellationToken ct)
    {
        if (_last is not { } last || clock.GetUtcNow() - last.At > Recent) return new(false, c.Say("Não dei nenhum aviso do computador agora há pouco.", "I haven't given any computer warning lately.")) { AskMind = c.Heard };
        var snapshot = await probe.SnapshotAsync(ct); var processes = await probe.ProcessesAsync(ct); var incidents = last.What == "error" ? await probe.IncidentsAsync(TimeSpan.FromDays(1), ct) : [];
        var heavy = (last.What == "memory" ? processes.OrderByDescending(p => p.MemoryMb) : processes.OrderByDescending(p => p.CpuPercent)).Take(3).ToArray();
        // Num erro do Windows, só ele interessa: o disco cheio ao lado não explica o driver que caiu.
        var found = last.What != "error" ? Diagnosis.Analyze(c.Language, snapshot, processes, [], []) : Diagnosis.Analyze(c.Language, new(snapshot.At), [], [], incidents);
        var advice = found.Count > 0 ? $"{found[0].Title}: {found[0].Evidence}. {found[0].Advice}" : c.Say("Agora está tudo dentro do normal.", "Everything is within normal range now.");
        var who = last.What is "cpu" or "memory" && heavy.Length > 0 ? c.Say($" Quem mais pesa é {heavy[0].Name}.", $" The heaviest is {heavy[0].Name}.") : "";
        Row[] rows = [.. found.Select(f => new Row(f.Title, f.Evidence, f.Level) { Detail = f.Advice }), .. last.What == "error" ? [] : heavy.Select(p => new Row(p.Name, last.What == "memory" ? $"{(p.MemoryMb / 1024).ToString("0.0", Lang.Culture(c.Language))} GB" : $"{p.CpuPercent.ToString("0", CultureInfo.InvariantCulture)}%"))];
        return new(true, advice + who) { Panel = new("guard", c.Say("Último aviso", "Last warning"), [new RowsBlock(rows)]) };
    }

    private string T(string pt, string en) => Lang.Pick(_language, pt, en);
    private static string N(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    private static string Lower(string s) => char.ToLowerInvariant(s[0]) + s[1..];
    private static string Span(double m, string l) => m % 60 == 0 ? m == 60 ? Lang.Pick(l, "uma hora", "one hour") : Lang.Pick(l, $"{N(m / 60)} horas", $"{N(m / 60)} hours") : Lang.Pick(l, $"{N(m)} minutos", $"{N(m)} minutes");
    public void Dispose() { lock (_gate) { _on = false; _timer?.Dispose(); _timer = null; } }
}
