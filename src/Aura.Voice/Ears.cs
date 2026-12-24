using Aura.Core;
using Aura.Core.Assistant;
using SherpaOnnx;

namespace Aura.Voice;

public sealed record EarsOptions
{
    /// <summary>Silêncio que marca o fim do pedido.</summary>
    public double EndOfSpeech { get; init; } = 0.8;
    public double LongestRequest { get; init; } = 15;
    /// <summary>Áudio de antes da detecção incluído na escuta, para quem emenda "AURA, que horas são".</summary>
    public double PreRoll { get; init; } = 0.4;
}

/// <summary>Espera o nome, percebe quando a pessoa terminou de falar e transcreve. Tudo local.</summary>
public sealed class Ears(IMicrophone microphone, WakeWordDetector detector, Recognizers recognizers, string vadModel,
    Func<string, string, bool> understands, Action<double> level, EarsOptions? options = null) : IEars, IDisposable
{
    private readonly EarsOptions _options = options ?? new();
    private readonly RingBuffer _recent = new(AudioFormat.Rate * 2);
    private VoiceActivityDetector? _vad;
    private bool _justWoken;
    private string _language = Lang.Portuguese;

    public async Task<bool> WaitForWakeWordAsync(CancellationToken cancellation)
    {
        detector.Reset(); _recent.Clear(); _justWoken = false;
        while (true)
        {
            var frame = await microphone.ReadAsync(cancellation);
            _recent.Add(frame);
            var signal = detector.Process(frame);
            if (signal == WakeSignal.None) continue;
            detector.Settle();
            _ = recognizers.WarmAsync(_language);        // o pedido vem a seguir: o modelo de fala já começa a carregar
            _justWoken = true;
            return signal == WakeSignal.Certain;
        }
    }

    public async Task<Utterance?> ListenAsync(TimeSpan silenceLimit, CancellationToken cancellation)
    {
        _vad ??= CreateVad();
        _vad.Reset();
        var audio = new List<float>();
        double waited = 0, silence = 0; var speaking = false;
        if (_justWoken) { var before = _recent.Last((int)(_options.PreRoll * AudioFormat.Rate)); audio.AddRange(before); }
        else microphone.Discard();                       // não ouvir o eco da própria resposta
        _justWoken = false;
        try
        {
            while (true)
            {
                var frame = await microphone.ReadAsync(cancellation);
                level(AudioFormat.Loudness(frame));
                _vad.AcceptWaveform(frame);
                while (!_vad.IsEmpty()) _vad.Pop();        // só interessa o "está falando?"; o áudio fica conosco
                audio.AddRange(frame);
                if (_vad.IsSpeechDetected()) { speaking = true; silence = 0; }
                else if (speaking) silence += AudioFormat.FrameSeconds;
                else
                {
                    waited += AudioFormat.FrameSeconds;
                    var keep = (int)(_options.PreRoll * AudioFormat.Rate) + AudioFormat.Frame;
                    if (audio.Count > keep) audio.RemoveRange(0, audio.Count - keep);
                    if (waited >= silenceLimit.TotalSeconds) return null;
                }
                var tooLong = audio.Count >= _options.LongestRequest * AudioFormat.Rate;
                if (!speaking || (silence < _options.EndOfSpeech && !tooLong)) continue;

                var (text, language) = await recognizers.TranscribeAnyAsync([.. audio], _language, understands, cancellation);
                if (text.Any(char.IsLetterOrDigit)) { _language = language; return new(text, language); }
                // Só ruído: segue esperando o pedido.
                audio.Clear(); speaking = false; silence = 0; _vad.Reset();
            }
        }
        finally { level(0); }
    }

    private VoiceActivityDetector CreateVad()
    {
        var c = new VadModelConfig { SampleRate = AudioFormat.Rate, NumThreads = 1 };
        c.SileroVad.Model = vadModel; c.SileroVad.Threshold = 0.5f; c.SileroVad.MinSilenceDuration = 0.2f; c.SileroVad.MinSpeechDuration = 0.15f; c.SileroVad.WindowSize = 512;
        return new VoiceActivityDetector(c, 30);
    }

    public void Dispose() => _vad?.Dispose();
}
