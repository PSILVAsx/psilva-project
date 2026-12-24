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
    /// <summary>Volume percebido de 0 a 1, para a animação do núcleo.</summary>
    public static double Loudness(ReadOnlySpan<float> x) => Math.Clamp((20 * Math.Log10(Rms(x) + 1e-6) + 52) / 40, 0, 1);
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
