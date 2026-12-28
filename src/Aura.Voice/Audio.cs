namespace Aura.Voice;

public static class AudioFormat
{
    /// <summary>Toda a escuta trabalha em 16 kHz mono.</summary>
    public const int Rate = 16000;
    /// <summary>Bloco de 80 ms: o passo do detector do nome.</summary>
    public const int Frame = 1280;
    public static double FrameSeconds => (double)Frame / Rate;

    public static float Rms(ReadOnlySpan<float> x)
    {
        double s = 0; foreach (var v in x) s += v * v;
        return x.Length == 0 ? 0 : (float)Math.Sqrt(s / x.Length);
    }
    /// <summary>Volume percebido de 0 a 1, para a animação do rosto.</summary>
    public static double Loudness(ReadOnlySpan<float> x) => Math.Clamp((20 * Math.Log10(Rms(x) + 1e-6) + 52) / 40, 0, 1);
}

/// <summary>Aprende o volume da voz e levanta a de um microfone baixo, para a transcrição não perder palavras. Nunca abaixa.</summary>
public sealed class Loudener
{
    private const float Good = 0.05f, Most = 16f;
    private float _floor = 0.0004f, _voice = Good;
    public float Gain => Math.Clamp(Good / _voice, 1f, Most);
    public void Learn(ReadOnlySpan<float> frame)
    {
        var r = AudioFormat.Rms(frame); _floor = r < _floor ? 0.9f * _floor + 0.1f * r : Math.Min(0.02f, _floor * 1.004f + 1e-6f);
        if (r > Math.Max(0.0008f, _floor * 3f)) _voice += (r > _voice ? 0.3f : 0.05f) * (r - _voice);
    }
    public float[] Apply(float[] frame)
    {
        Learn(frame); var g = Gain; if (g <= 1.01f) return frame;
        var y = new float[frame.Length]; for (var i = 0; i < y.Length; i++) y[i] = Math.Clamp(frame[i] * g, -1f, 1f); return y;
    }
}

/// <summary>Microfone. Entrega blocos de <see cref="AudioFormat.Frame"/> amostras em [-1, 1].</summary>
public interface IMicrophone : IDisposable
{
    /// <summary>Espera o próximo bloco. Lança se o dispositivo sumir.</summary>
    ValueTask<float[]> ReadAsync(CancellationToken cancellation);
    /// <summary>Descarta o que ficou na fila (por exemplo, o eco da própria fala).</summary>
    void Discard();
}

public interface ISpeaker : IDisposable
{
    Task PlayAsync(float[] samples, int rate, Action<double>? level, CancellationToken cancellation);
    /// <summary>Toca um efeito sem esperar o fim.</summary>
    void PlayFile(string path);
}

/// <summary>Os últimos segundos de áudio, só em memória. Nada disto vai para o disco.</summary>
internal sealed class RingBuffer(int capacity)
{
    private readonly float[] _data = new float[capacity];
    private int _next, _count;
    public int Count => _count;
    public void Add(ReadOnlySpan<float> x)
    {
        foreach (var v in x) { _data[_next] = v; _next = (_next + 1) % capacity; }
        _count = Math.Min(capacity, _count + x.Length);
    }
    public float[] Last(int n)
    {
        n = Math.Min(n, _count); var r = new float[n];
        for (int i = 0, p = (_next - n + capacity) % capacity; i < n; i++, p = (p + 1) % capacity) r[i] = _data[p];
        return r;
    }
    public void Clear() { _count = 0; _next = 0; Array.Clear(_data); }
}
