using System.Diagnostics;
using System.Text;
using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Guardian;
using Aura.Core.Tools;
using Aura.Voice;

namespace Aura.App;

/// <summary>
/// `Aura.exe --selftest pasta [--modelos]`: prova cada peça neste computador e grava um relatório.
/// Usado na verificação automática em Windows e útil para diagnosticar um PC específico.
/// </summary>
internal static class SelfTest
{
    private static readonly StringBuilder Report = new();
    private static int _failures;

    public static int Run(string[] args)
    {
        var folder = Path.GetFullPath(args.SkipWhile(a => a != "--selftest").Skip(1).FirstOrDefault(a => !a.StartsWith('-')) ?? "."); Directory.CreateDirectory(folder);
        ApplicationConfiguration.Initialize();
        Say("Windows", WindowsVersion.Describe());
        Step("Memória inicial", () => Megabytes());
        Step("Detector do nome", () =>
        {
            using var detector = new WakeWordDetector(Composition.Listening, Path.Combine(Composition.Listening, "aura.nome"));
            var noise = new Random(1); var frame = new float[AudioFormat.Frame]; var watch = Stopwatch.StartNew(); var hits = 0;
            for (var i = 0; i < 250; i++) { for (var j = 0; j < frame.Length; j++) frame[j] = (float)(noise.NextDouble() - .5) * .2f; if (detector.Process(frame) != WakeSignal.None) hits++; }
            if (hits > 0) throw new InvalidOperationException($"disparou {hits} vezes com ruído");
            return $"20 s de ruído em {watch.ElapsedMilliseconds} ms, sem disparo; {Megabytes()}";
        });
        using (var probe = new WindowsProbe())
        {
            foreach (var tool in GuardianTools.Create(probe))
                Step(tool.Definition.Name, () => { var w = Stopwatch.StartNew(); var r = tool.ExecuteAsync(new ToolContext("pt", new Dictionary<string, object>()), default).GetAwaiter().GetResult(); return $"[{w.ElapsedMilliseconds} ms] {r.Speech}"; }, required: tool.Definition.Name != "system.temperature");
        }
        if (args.Contains("--modelos"))
        {
            foreach (var pack in Composition.Packs) Step("Pacote " + pack.Id, () => { Composition.Models.InstallAsync(pack, null, default).GetAwaiter().GetResult(); return "instalado"; });
            Say("Disco usado pelos modelos", $"{Composition.Models.InstalledBytes / 1_000_000} MB");
            Step("Falar e ouvir", () =>
            {
                using var recognizers = new Recognizers(Composition.Models, TimeSpan.FromMinutes(1), 4); using var speaker = new Recorder(); using var mouth = new Mouth(speaker, Composition.Models, Composition.Sounds, _ => { }, TimeSpan.FromMinutes(1), 4);
                var lines = new List<string>();
                foreach (var (text, language) in new[] { ("Quais processos estão consumindo mais memória?", "pt"), ("What is the temperature of my computer?", "en") })
                {
                    var w = Stopwatch.StartNew(); mouth.SpeakAsync(text, language, _ => { }, default).GetAwaiter().GetResult(); var speak = w.ElapsedMilliseconds;
                    w.Restart(); var heard = recognizers.TranscribeAsync(speaker.Resampled(), language, default).GetAwaiter().GetResult();
                    lines.Add($"\"{heard}\" (falar {speak} ms, ouvir {w.ElapsedMilliseconds} ms)");
                }
                return string.Join("; ", lines) + "; " + Megabytes();
            });
        }
        Step("Microfone", () => { using var m = new WasapiMicrophone(); using var limit = new CancellationTokenSource(4000); return $"bloco de {m.ReadAsync(limit.Token).AsTask().GetAwaiter().GetResult().Length} amostras"; }, required: false);
        Window(folder);
        File.WriteAllText(Path.Combine(folder, "relatorio.txt"), Report.ToString());
        return _failures == 0 ? 0 : 1;
    }

    private static void Window(string folder)
    {
        using var window = new AuraWindow(false); Exception? failure = null;
        async Task Drive()
        {
            try
            {
                await window.LoadAsync(Path.Combine(Composition.Resources, "ui"));
                for (var i = 0; i < 100 && !window.IsReady; i++) await Task.Delay(100);
                if (!window.IsReady) throw new TimeoutException("a página não respondeu");
                await Task.Delay(1500); await window.CaptureAsync(Path.Combine(folder, "tela-nucleo.png"));
                window.Send(new CaptionsMessage(true)); window.Send(new StateMessage(AssistantState.Speaking));
                window.Send(new PanelMessage(new("system", "Computador", [new GaugesBlock([new("Processador", 23, "23%"), new("Memória", 54, "54%")])]) { Source = "Teste" }));
                window.Send(new CaptionMessage("aura", "Processador em 23 por cento.", 400));
                await Task.Delay(2500); await window.CaptureAsync(Path.Combine(folder, "tela-painel.png"));
            }
            catch (Exception e) { failure = e; }
            finally { window.Quit(); Application.ExitThread(); }
        }
        window.Shown += (_, _) => _ = Drive(); window.Show();
        Application.Run();
        Step("Tela", () =>
        {
            if (failure is not null) throw failure;
            using var core = new Bitmap(Path.Combine(folder, "tela-nucleo.png")); using var panel = new Bitmap(Path.Combine(folder, "tela-painel.png"));
            // Sozinho: claro no meio, vazio em volta. Com painel: a área dele (à direita; embaixo em tela estreita) ganha texto.
            var narrow = core.Width <= 1080;
            double Place(Bitmap b) => narrow ? Light(b, .3, .7, .66, .84) : Light(b, .74, .98, .3, .62);
            double center = Light(core, .45, .55, .36, .56), side = Place(core), withPanel = Place(panel);
            var seen = $"{core.Width}x{core.Height}, brilho no centro {center:0.00}, área do painel vazia {side:0.000}, com painel {withPanel:0.000}";
            return center > side + .1 && withPanel > side + .015 ? seen : throw new InvalidDataException("a tela não saiu como esperado: " + seen);
        });
    }
    private static double Light(Bitmap image, double left, double right, double top, double bottom)
    {
        double sum = 0; var n = 0;
        for (var x = (int)(image.Width * left); x < image.Width * right; x += 3)
            for (var y = (int)(image.Height * top); y < image.Height * bottom; y += 3) { sum += image.GetPixel(x, y).GetBrightness(); n++; }
        return sum / n;
    }

    private static string Megabytes() { using var p = Process.GetCurrentProcess(); return $"{p.PrivateMemorySize64 / 1_000_000} MB de memória privada"; }
    private static void Say(string name, string text) { Report.AppendLine($"[ok]     {name}: {text}"); }
    private static void Step(string name, Func<string> run, bool required = true)
    {
        try { Say(name, run()); }
        catch (Exception e) { if (required) _failures++; Report.AppendLine($"[{(required ? "FALHA" : "aviso")}]  {name}: {e.GetType().Name}: {e.Message}"); }
    }

    private sealed class Recorder : ISpeaker
    {
        private float[] _samples = []; private int _rate = 1;
        public Task PlayAsync(float[] samples, int rate, Action<double>? level, CancellationToken cancellation) { (_samples, _rate) = (samples, rate); return Task.CompletedTask; }
        public void PlayFile(string path) { }
        public float[] Resampled() { var n = (int)((long)_samples.Length * AudioFormat.Rate / _rate); var y = new float[n]; for (var i = 0; i < n; i++) { var p = (double)i * _rate / AudioFormat.Rate; var k = (int)p; y[i] = (float)(_samples[k] + (p - k) * (_samples[Math.Min(k + 1, _samples.Length - 1)] - _samples[k])); } return y; }
        public void Dispose() { }
    }
}
