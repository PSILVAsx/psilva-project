using System.Numerics.Tensors;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Aura.Voice;

/// <summary>
/// Classificador do nome: rede pequena treinada sobre embeddings de fala congelados.
/// Trocar o nome da assistente é trocar este arquivo. Formato em tools/palavra-de-ativacao.
/// </summary>
internal sealed class WakeWordModel
{
    public required string Name { get; init; }
    public required int Window { get; init; }
    public required float Certain { get; init; }
    public required float Possible { get; init; }
    private float[] _mean = [], _scale = [];
    private (int In, int Out, float[] Weights, float[] Bias)[] _layers = [];

    public static WakeWordModel Load(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
        if (new string(r.ReadChars(4)) != "AURK" || r.ReadInt32() != 1) throw new InvalidDataException("Arquivo do nome em formato desconhecido.");
        var name = r.ReadString(); int window = r.ReadInt32(); float certain = r.ReadSingle(), possible = r.ReadSingle();
        float[] Floats(int n) { var x = new float[n]; for (var i = 0; i < n; i++) x[i] = r.ReadSingle(); return x; }
        var size = window * WakeWordDetector.EmbeddingSize; var mean = Floats(size); var scale = Floats(size);
        var layers = new (int, int, float[], float[])[r.ReadInt32()];
        for (var l = 0; l < layers.Length; l++) { int a = r.ReadInt32(), b = r.ReadInt32(); layers[l] = (a, b, Floats(a * b), Floats(b)); }
        return new() { Name = name, Window = window, Certain = certain, Possible = possible, _mean = mean, _scale = scale, _layers = layers };
    }

    public float Score(ReadOnlySpan<float> window)
    {
        var x = new float[window.Length];
        TensorPrimitives.Subtract(window, _mean, x); TensorPrimitives.Multiply<float>(x, _scale, x);
        for (var l = 0; l < _layers.Length; l++)
        {
            var (n, m, w, b) = _layers[l]; var y = new float[m];
            for (var j = 0; j < m; j++) y[j] = TensorPrimitives.Dot(w.AsSpan(j * n, n), x) + b[j];
            if (l < _layers.Length - 1) TensorPrimitives.Max<float>(y, 0f, y);     // ReLU
            x = y;
        }
        return 1f / (1f + MathF.Exp(-x[0]));
    }
}

public enum WakeSignal { None, Possible, Certain }

/// <summary>
/// Único componente ativo em espera. Áudio → mel → embedding (a cada 80 ms) → classificador.
/// Em silêncio só mede o volume; ao surgir som, recalcula o trecho recente a partir da memória.
/// </summary>
public sealed class WakeWordDetector : IDisposable
{
    internal const int EmbeddingSize = 96;
    private const int MelBins = 32, MelWindow = 76, MelHop = 8, Context = 480, Rest = 19;
    private readonly InferenceSession _mel, _embed;
    private readonly WakeWordModel _model;
    private readonly RingBuffer _audio = new(AudioFormat.Rate * 3);
    private readonly List<float> _mels = [], _embeddings = [];
    private int _pending, _quiet = int.MaxValue / 2, _rest, _streak;
    /// <summary>Abaixo disto é silêncio digital. Um limite maior deixava microfones baixos completamente surdos.</summary>
    private const float Faint = 0.0008f;
    private float _floor = 0.0004f;

    /// <summary>Blocos em que a rede de fato rodou; usado para medir o custo em espera.</summary>
    public long Inferences { get; private set; }
    public float LastScore { get; private set; }

    public WakeWordDetector(string folder, string wakeWordFile)
    {
        using var o = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL };
        o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");       // não gira a CPU esperando trabalho
        _mel = new(Path.Combine(folder, "melspectrogram.onnx"), o);
        _embed = new(Path.Combine(folder, "embedding_model.onnx"), o);
        _model = WakeWordModel.Load(wakeWordFile);
        Reset();
    }

    public void Reset()
    {
        _audio.Clear(); _mels.Clear(); _embeddings.Clear(); _pending = 0; _streak = 0; _rest = 0; _quiet = int.MaxValue / 2;
    }

    public WakeSignal Process(ReadOnlySpan<float> frame)
    {
        _audio.Add(frame);
        _pending++;
        var loud = AudioFormat.Rms(frame);
        // Piso de ruído: desce rápido, sobe devagar.
        _floor = loud < _floor ? 0.9f * _floor + 0.1f * loud : Math.Min(0.02f, _floor * 1.004f + 1e-6f);
        _quiet = loud > Math.Max(Faint, _floor * 2.2f) ? 0 : _quiet + 1;
        if (_rest > 0) _rest--;
        if (_quiet > 10) { LastScore = 0; _streak = 0; return WakeSignal.None; }     // 0,8 s de silêncio: rede desligada

        // Volta do silêncio: refaz só o trecho que a janela do classificador enxerga.
        var maximum = _model.Window + MelWindow / MelHop + 1;
        if (_pending > maximum) { _mels.Clear(); _embeddings.Clear(); }
        var frames = Math.Min(Math.Min(_pending, maximum), _audio.Count / AudioFormat.Frame);
        var recent = _audio.Last(frames * AudioFormat.Frame + Context);
        _pending = 0;
        AddMel(recent);
        var best = WakeSignal.None;
        while (_mels.Count >= MelWindow * MelBins)
        {
            Embed(); _mels.RemoveRange(0, MelHop * MelBins);
            if (_embeddings.Count > _model.Window * EmbeddingSize) _embeddings.RemoveRange(0, _embeddings.Count - _model.Window * EmbeddingSize);
            if (_embeddings.Count < _model.Window * EmbeddingSize) continue;
            LastScore = _model.Score(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_embeddings));
            _streak = LastScore >= _model.Possible ? _streak + 1 : 0;
            if (_streak >= 2 && _rest == 0) best = LastScore >= _model.Certain ? WakeSignal.Certain : best == WakeSignal.Certain ? best : WakeSignal.Possible;
        }
        return best;
    }

    /// <summary>Depois de aceitar ou rejeitar, evita disparar de novo pela mesma palavra.</summary>
    public void Settle() { _rest = Rest; _streak = 0; }

    private void AddMel(float[] audio)
    {
        var scaled = new float[audio.Length]; TensorPrimitives.Multiply<float>(audio, 32767f, scaled);
        using var o = _mel.Run([NamedOnnxValue.CreateFromTensor("input", new DenseTensor<float>(scaled, [1, scaled.Length]))]);
        foreach (var v in o[0].AsEnumerable<float>()) _mels.Add(v / 10f + 2f);
    }

    private void Embed()
    {
        var x = new DenseTensor<float>(_mels.GetRange(0, MelWindow * MelBins).ToArray(), [1, MelWindow, MelBins, 1]);
        using var o = _embed.Run([NamedOnnxValue.CreateFromTensor("input_1", x)]);
        _embeddings.AddRange(o[0].AsEnumerable<float>()); Inferences++;
    }

    public void Dispose() { _mel.Dispose(); _embed.Dispose(); }
}
