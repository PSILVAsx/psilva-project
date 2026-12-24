// Gera a identidade sonora da AURA a partir de matemática: nenhum som foi gravado ou copiado.
// Uso: dotnet run --project tools/Aura.SoundForge -- assets/sons
//
// Assinatura: o intervalo ré–lá–mi (duas quintas empilhadas), aberto e sem maior nem menor.
// Tudo o que é positivo sobe por ele; avisos param no meio; erros descem.

const int Rate = 44100;
const double D2 = 73.42, D4 = 293.66, A4 = 440.00, E5 = 659.26, A5 = 880.00, B5 = 987.77;
var folder = args.Length > 0 ? args[0] : "assets/sons";
Directory.CreateDirectory(folder);

Save("startup", 2.1, 0.80, Startup());
Save("wake", 0.32, 0.42, Mix(Bell(A4, 0, .30, .55), Bell(E5, .055, .26, .75), Air(0, .16, .10, 3000)));
Save("execute", 0.26, 0.30, Mix(Tick(0, 1900), Tick(.07, 2500), Bell(D4, 0, .22, .35)));
Save("done", 0.50, 0.42, Mix(Bell(D4, 0, .30, .5), Bell(A4, .07, .32, .6), Bell(E5, .14, .34, .7)));
Save("warning", 0.62, 0.50, Mix(Bell(A4, 0, .26, .8), Bell(A4 * 16 / 15, .20, .40, .8), Sub(D2 * 2, 0, .5, .30)));
Save("error", 0.75, 0.55, Mix(Bell(E5 / 2, 0, .28, .8), Bell(D4 * .75, .17, .50, .9), Sub(D2, .1, .6, .55), Grit(.17, .22, .10)));

// Início: um grave que acorda, partículas digitais que se juntam, a quinta que abre e um fecho seco.
static Func<double, double> Startup()
{
    var random = new Random(7);
    var particles = Enumerable.Range(0, 26).Select(i =>
    {
        var at = .25 + 1.05 * Math.Pow(i / 26.0, .75); double[] scale = [D4, A4, E5, A5, B5, E5 * 2];
        return (At: at, F: scale[Math.Min(5, (int)(i / 26.0 * 4 + random.NextDouble() * 2))] * 2, G: .05 + .07 * random.NextDouble());
    }).ToArray();
    return t =>
    {
        // Grave: ré grave com leve desafinação, cresce por 1,3 s e some depois do fecho.
        var swell = Math.Pow(Math.Clamp(t / 1.35, 0, 1), 1.6) * (t < 1.42 ? 1 : Math.Exp(-(t - 1.42) * 5));
        var low = (Sine(D2, t) + .7 * Sine(D2 * 1.004, t) + .35 * Sine(D2 * 2, t) + .16 * Sine(D2 * 3, t)) * swell * .34;
        // Subida: três vozes deslizam até ré–lá–mi. A fase é a integral exata da frequência.
        double rise = 0; var grow = Smooth(.15, 1.25, t) * (t < 1.42 ? 1 : Math.Exp(-(t - 1.42) * 6));
        foreach (var (target, g) in new[] { (D4, .20), (A4, .15), (E5, .11) })
            rise += Math.Sin(2 * Math.PI * GlidePhase(target * .5, target, 1.38, t)) * (1 + .25 * Sine(7, t)) * g;
        double dust = 0;
        foreach (var p in particles) if (t >= p.At) dust += Sine(p.F, t - p.At) * Math.Exp(-(t - p.At) * 46) * p.G;
        // Fecho: impacto grave curto e o acorde da assinatura em sino.
        var k = t - 1.42; double hit = 0;
        if (k >= 0) hit = Math.Sin(2 * Math.PI * (46 * k + 60 / 22.0 * (1 - Math.Exp(-22 * k)))) * Math.Exp(-k * 7) * .8
            + (Sine(D4 * 2, k) * .26 + Sine(A4 * 2, k) * .22 + Sine(E5 * 2, k) * .20 + Sine(D4 * 4.02, k) * .06) * Math.Exp(-k * 5.2);
        return low + rise * grow + dust + hit;
    };
}

static double GlidePhase(double from, double to, double length, double t)
{
    var ratio = Math.Log(to / from) / length;
    return t < length ? from * (Math.Exp(ratio * t) - 1) / ratio : (to - from) / ratio + to * (t - length);
}
static double Sine(double f, double t) => Math.Sin(2 * Math.PI * f * t);
static double Smooth(double a, double b, double t) { t = Math.Clamp((t - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
static Func<double, double> Mix(params Func<double, double>[] parts) => t => parts.Sum(p => p(t));
static Func<double, double> Bell(double f, double at, double length, double gain) => t =>
{
    t -= at; if (t < 0 || t > length + .2) return 0;
    var e = Math.Min(1, t / .004) * Math.Exp(-t * 4.6 / length);
    return gain * e * (Sine(f, t) + .32 * Sine(f * 2.003, t) * Math.Exp(-t * 14) + .14 * Sine(f * 3.01, t) * Math.Exp(-t * 26));
};
static Func<double, double> Sub(double f, double at, double length, double gain) => t => t < at || t > at + length ? 0 : gain * Sine(f, t - at) * Math.Sin(Math.PI * (t - at) / length);
static Func<double, double> Tick(double at, double f) => t => t < at ? 0 : .55 * Sine(f, t - at) * Math.Exp(-(t - at) * 130);
static Func<double, double> Air(double at, double length, double gain, double f)
{
    var r = new Random(3); double low = 0, band = 0;
    return t => { var x = r.NextDouble() * 2 - 1; var k = 2 * Math.Sin(Math.PI * f / Rate); low += k * band; band += k * (x - low - .5 * band); return t < at || t > at + length ? 0 : gain * band * Math.Sin(Math.PI * (t - at) / length); };
}
static Func<double, double> Grit(double at, double length, double gain) => t => t < at || t > at + length ? 0 : gain * Math.Sign(Sine(61, t)) * Sine(740, t) * (1 - (t - at) / length);

void Save(string name, double seconds, double peak, Func<double, double> sound)
{
    var n = (int)(seconds * Rate); var x = new double[n];
    for (var i = 0; i < n; i++) x[i] = Math.Tanh(sound((double)i / Rate) * 1.1);
    for (int i = 0, f = Rate / 40; i < f; i++) x[n - 1 - i] *= (double)i / f;      // termina sem estalo
    var max = x.Max(Math.Abs);
    using var w = new BinaryWriter(File.Create(Path.Combine(folder, name + ".wav")));
    w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
    w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
    foreach (var v in x) w.Write((short)(v / max * peak * short.MaxValue));
    Console.WriteLine($"{name}.wav  {seconds:0.00} s  {new FileInfo(Path.Combine(folder, name + ".wav")).Length / 1024} KB");
}
