using System.Globalization;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Guardian;

/// <summary>
/// "Me avisa se a placa de vídeo passar de 80 graus". Só lê os sensores enquanto houver um aviso ligado, a cada meio minuto,
/// fala uma vez e se desliga. Nunca mexe em nada.
/// </summary>
public sealed class WatchTools(ISystemProbe probe, Action<string, string> tell, TimeProvider clock)
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(30);
    private sealed record Watch(string What, double Limit, string Language) { public int Above; }
    private readonly Lock _gate = new(); private readonly List<Watch> _on = []; private ITimer? _timer; private int _busy;

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("pc.alert", "avisar quando a temperatura do processador, a da placa de vídeo ou o uso da memória passar de um limite", Risk.Reversible)
        { Parameters = [new("what", "cpu e gpu em graus, memory em por cento") { Required = true, Allowed = ["cpu", "gpu", "memory"] }, new("limit", "o limite", ParameterKind.Number) { Required = true, Min = 30, Max = 110 }] }, async (c, ct) =>
        {
            var w = new Watch(c.Text("what")!, c.Number("limit")!.Value, c.Language); if (w.What == "memory" && w.Limit > 99) return new(false, c.Say("A memória vai até cem por cento. Diga um limite menor.", "Memory only goes up to one hundred percent. Give me a lower limit."));
            if (Read(await probe.SnapshotAsync(ct), w.What) is not { } now) return new(false, c.Say($"Não consigo ler {Name(w.What, "pt")} neste computador, então não tenho como avisar.", $"I can't read {Name(w.What, "en")} on this computer, so I can't warn you."));
            if (now >= w.Limit) return new(true, c.Say($"Já passou: {Name(w.What, "pt")} está em {Value(now, w)}.", $"It's already past that: {Name(w.What, "en")} is at {Value(now, w)}."));
            lock (_gate) { _on.RemoveAll(x => x.What == w.What); _on.Add(w); _timer ??= clock.CreateTimer(_ => _ = LookAsync(), null, Every, Every); }
            return new(true, c.Say($"Aviso se {Name(w.What, "pt")} passar de {Value(w.Limit, w)}. Agora está em {Value(now, w)}.", $"I'll warn you if {Name(w.What, "en")} goes past {Value(w.Limit, w)}. It's at {Value(now, w)} now."));
        });
        yield return new DelegateTool(new("pc.alertOff", "desligar os avisos de temperatura e memória", Risk.Reversible), c =>
        {
            int n; lock (_gate) { n = _on.Count; _on.Clear(); Stop(); } return new(true, n == 0 ? c.Say("Não havia nenhum aviso ligado.", "No warnings were on.") : c.Say("Avisos desligados.", "Warnings are off."));
        });
    }

    internal async Task LookAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;                     // uma leitura lenta não acumula outra
        try
        {
            var s = await probe.SnapshotAsync(CancellationToken.None); List<(Watch W, double V)> passed = [];
            lock (_gate)
            {
                foreach (var w in _on.ToArray())
                {
                    if (Read(s, w.What) is not { } v) continue;
                    // Um pico de um instante não é notícia: precisa passar em duas leituras seguidas.
                    w.Above = v > w.Limit ? w.Above + 1 : 0; if (w.Above >= 2) { _on.Remove(w); passed.Add((w, v)); }
                }
                if (_on.Count == 0) Stop();
            }
            foreach (var (w, v) in passed) tell(Lang.Pick(w.Language, $"Atenção: {Name(w.What, "pt")} está em {Value(v, w)}. Você pediu aviso acima de {Value(w.Limit, w)}.", $"Heads up: {Name(w.What, "en")} is at {Value(v, w)}. You asked for a warning above {Value(w.Limit, w)}."), w.Language);
        }
        catch (Exception) { /* sensor que falhou agora é lido de novo daqui a pouco */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }
    private void Stop() { _timer?.Dispose(); _timer = null; }
    private static double? Read(SystemSnapshot s, string what) => what switch { "cpu" => s.CpuTemperature, "gpu" => s.GpuTemperature, _ => s.RamPercent };
    private static string Name(string what, string language) => what switch { "cpu" => Lang.Pick(language, "a temperatura do processador", "the processor temperature"), "gpu" => Lang.Pick(language, "a temperatura da placa de vídeo", "the graphics card temperature"), _ => Lang.Pick(language, "o uso da memória", "memory use") };
    private static string Value(double v, Watch w) => v.ToString("0", CultureInfo.InvariantCulture) + (w.What == "memory" ? Lang.Pick(w.Language, " por cento", " percent") : Lang.Pick(w.Language, " graus", " degrees"));
}
