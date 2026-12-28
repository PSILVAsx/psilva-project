using System.Runtime.InteropServices;

namespace Aura.Voice;

/// <summary>
/// Uma voz da AURA. As novas são misturas próprias dos timbres masculinos do pacote, com acabamento de som.
/// Nenhuma imita gravação de pessoa ou personagem: não existe amostra de ninguém na receita.
/// </summary>
/// <param name="Mix">Timbres do pacote e quanto de cada um. Vazio: usa <paramref name="Slot"/> como veio.</param>
public sealed record VoiceStyle(string Portuguese, string English, int Slot, float Speed, bool Finished, params (int Voice, float Share)[] Mix)
{
    /// <summary>A posição na lista é o número dito em "usa a voz dois". A zero é a original.</summary>
    public static readonly VoiceStyle[] All =
    [
        new("original", "original", 8, 1.08f, false),
        new("equilibrada", "balanced", 0, 1.10f, true, (9, .6f), (7, .4f)),
        new("ágil", "brisk", 2, 1.14f, true, (7, .5f), (6, .5f)),
        new("mais grave", "deeper", 1, 1.04f, true, (9, .5f), (6, .5f)),
        new("William", "William", 8, 1.08f, false) { Online = true },
    ];
    /// <summary>Vem da internet, se a pessoa ativou. Sem resposta, fala com os valores locais ao lado.</summary>
    public bool Online { get; init; }
    public static int William { get; } = Array.FindIndex(All, v => v.Online);

    private const int Voices = 10, Header = 48, Timbre = 50 * 256, Rhythm = 8 * 16;

    /// <summary>
    /// Escreve ao lado do original um arquivo em que as posições 0 a 2 são as misturas.
    /// Formato: cabeçalho de 6 inteiros, 10 blocos de timbre e 10 de ritmo.
    /// </summary>
    internal static string Blend(string folder)
    {
        string source = Path.Combine(folder, "voice.bin"), target = Path.Combine(folder, "aura.bin");
        var bytes = File.ReadAllBytes(source);
        if (bytes.Length != Header + Voices * (Timbre + Rhythm) * sizeof(float)) return source;          // formato mudou: segue com o original
        var from = MemoryMarshal.Cast<byte, float>(bytes.AsSpan(Header)).ToArray(); var to = MemoryMarshal.Cast<byte, float>(bytes.AsSpan(Header));
        foreach (var style in All.Where(s => s.Mix.Length > 0))
            foreach (var (start, size) in new[] { (0, Timbre), (Voices * Timbre, Rhythm) })
                for (var i = 0; i < size; i++) to[start + style.Slot * size + i] = style.Mix.Sum(m => m.Share * from[start + m.Voice * size + i]);
        File.WriteAllBytes(target, bytes);
        return target;
    }
}

/// <summary>Acabamento da voz: grave encorpado, consoantes nítidas, volume parelho e um leve som de ambiente.</summary>
internal static class VoiceFinish
{
    private enum Shape { HighPass, Peak, LowShelf, HighShelf }
    private static readonly (Shape Shape, double Hz, double Db, double Q)[] Tone = [(Shape.HighPass, 65, 0, .71), (Shape.LowShelf, 150, 2.5, .7), (Shape.Peak, 420, -2, 1), (Shape.Peak, 3000, 2.5, .9), (Shape.HighShelf, 9000, 1.5, .7)];
    private static readonly (int Ms, double Db)[] Room = [(11, -19), (17, -21), (23, -22), (31, -24), (43, -27), (59, -30)];

    public static float[] Apply(float[] samples, int rate)
    {
        if (samples.Length == 0) return samples;
        var x = Array.ConvertAll(samples, s => (double)s);
        foreach (var band in Tone) Filter(x, band, rate);

        // Volume médio igual em toda fala, depois compressão suave de 2 para 1 acima de -20 dB.
        double power = 0; var count = 0; foreach (var v in x) if (Math.Abs(v) > .01) { power += v * v; count++; }
        if (count == 0) return samples;
        var gain = .12 / (Math.Sqrt(power / count) + 1e-9); double envelope = 0, attack = Math.Exp(-1 / (.005 * rate)), release = Math.Exp(-1 / (.08 * rate));
        for (var i = 0; i < x.Length; i++)
        {
            x[i] *= gain; var level = Math.Abs(x[i]); var k = level > envelope ? attack : release;
            envelope = k * envelope + (1 - k) * level; if (envelope > .1) x[i] *= Math.Sqrt(.1 / envelope);
        }

        // Reflexos curtos de uma sala pequena, escurecidos e bem abaixo da voz.
        var y = new double[x.Length + (int)(.09 * rate)]; x.CopyTo(y, 0); var room = new double[y.Length];
        foreach (var (ms, db) in Room) { var delay = ms * rate / 1000; var g = Math.Pow(10, db / 20); for (var i = 0; i < x.Length && i + delay < room.Length; i++) room[i + delay] += x[i] * g; }
        double soft = 1 - Math.Exp(-2 * Math.PI * 4500 / rate), last = 0, peak = 1e-9;
        for (var i = 0; i < y.Length; i++) { last += soft * (room[i] - last); y[i] += last; peak = Math.Max(peak, Math.Abs(y[i])); }
        return Array.ConvertAll(y, v => (float)(v / peak * .85));
    }

    // Filtros clássicos de segunda ordem (fórmulas do "Audio EQ Cookbook").
    private static void Filter(double[] x, (Shape Shape, double Hz, double Db, double Q) band, int rate)
    {
        double a = Math.Pow(10, band.Db / 40), w = 2 * Math.PI * band.Hz / rate, c = Math.Cos(w), s = Math.Sin(w), al = s / (2 * band.Q), r = 2 * Math.Sqrt(a) * al;
        var (b0, b1, b2, a0, a1, a2) = band.Shape switch
        {
            Shape.HighPass => ((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al),
            Shape.Peak => (1 + al * a, -2 * c, 1 - al * a, 1 + al / a, -2 * c, 1 - al / a),
            Shape.LowShelf => (a * (a + 1 - (a - 1) * c + r), 2 * a * (a - 1 - (a + 1) * c), a * (a + 1 - (a - 1) * c - r), a + 1 + (a - 1) * c + r, -2 * (a - 1 + (a + 1) * c), a + 1 + (a - 1) * c - r),
            _ => (a * (a + 1 + (a - 1) * c + r), -2 * a * (a - 1 + (a + 1) * c), a * (a + 1 + (a - 1) * c - r), a + 1 - (a - 1) * c + r, 2 * (a - 1 - (a + 1) * c), a + 1 - (a - 1) * c - r),
        };
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var v = (b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0;
            x2 = x1; x1 = x[i]; y2 = y1; y1 = v; x[i] = v;
        }
    }
}
