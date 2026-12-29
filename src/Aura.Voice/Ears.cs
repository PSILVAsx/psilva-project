using Aura.Core;
using Aura.Core.Assistant;
using SherpaOnnx;

namespace Aura.Voice;

public sealed record EarsOptions
{
    /// <summary>Silêncio que marca o fim do pedido.</summary>
    public double EndOfSpeech { get; init; } = 0.8;
    /// <summary>Silêncio bastante quando o que já foi dito é um pedido conhecido ou uma pergunta inteira.</summary>
    public double ClearEnd { get; init; } = 0.4;
    /// <summary>Silêncio aceito quando a frase parou no meio: "marca uma reunião com a".</summary>
    public double Hesitating { get; init; } = 1.4;
    /// <summary>Silêncio em que ela já começa a transcrever, apostando que acabou. Se a pessoa continua, o trabalho é jogado fora.</summary>
    public double LikelyEnd { get; init; } = 0.3;
    public double LongestRequest { get; init; } = 15;
    /// <summary>Áudio de antes da detecção incluído na escuta, para quem emenda "AURA, que horas são".</summary>
    public double PreRoll { get; init; } = 0.4;
}

/// <summary>Espera o nome, percebe quando a pessoa terminou de falar e transcreve. Tudo local.</summary>
public sealed class Ears(IMicrophone microphone, WakeWordDetector detector, Recognizers recognizers, string vadModel,
    Func<string, string, bool> understands, Action<double> level, EarsOptions? options = null, Func<bool>? attentive = null, Action<string>? note = null) : IEars, IDisposable
{
    private readonly EarsOptions _options = options ?? new();
    private readonly RingBuffer _recent = new(AudioFormat.Rate * 2);
    private VoiceActivityDetector? _vad;
    private readonly Loudener _loudener = new();
    private bool _justWoken; private volatile bool _called; private volatile string? _given; private int _notes;
    private string _language = Lang.Portuguese;

    /// <summary>O botão "Falar": vale como dizer o nome. Com uma frase, já traz o pedido.</summary>
    public void Call(string? phrase = null) { _given = phrase; _called = true; }

    public void Expect(string language) => _language = language;

    /// <summary>Só números, para descobrir por que não ouviu. Nunca o que foi dito.</summary>
    private void Note(string text) { if (_notes++ < 40) note?.Invoke("Escuta: " + text); }

    public Task<bool> WaitForWakeWordAsync(CancellationToken cancellation) => WaitAsync(false, cancellation);
    public Task<bool> WaitForInterruptionAsync(CancellationToken cancellation) => WaitAsync(true, cancellation);

    private async Task<bool> WaitAsync(bool sure, CancellationToken cancellation)
    {
        detector.Reset(); _recent.Clear(); _justWoken = false; float best = 0, loudest = 0; var frames = 0; var heard = false;
        while (true)
        {
            // Antes do microfone: o botão funciona mesmo com ele desligado ou com defeito.
            if (_called) { _called = false; _justWoken = true; detector.Settle(); _ = recognizers.WarmAsync(_language); return true; }
            var frame = await microphone.ReadAsync(cancellation);
            _recent.Add(frame); _loudener.Learn(frame); loudest = Math.Max(loudest, AudioFormat.Rms(frame));
            var signal = detector.Process(frame); best = Math.Max(best, detector.LastScore); heard |= detector.LastScore > 0;
            if (signal == WakeSignal.None)
            {
                if (heard && detector.LastScore == 0) { Note($"som sem o nome, nota {best:0.00}, volume {loudest:0.0000}"); (best, loudest, heard) = (0, 0, false); }
                else if (++frames == 750 && !heard) Note($"um minuto sem nenhuma voz, volume máximo {loudest:0.0000}");
                continue;
            }
            Note($"nome {(signal == WakeSignal.Certain ? "certo" : "talvez")}, nota {detector.LastScore:0.00}, volume {loudest:0.0000}");
            detector.Settle(); if (sure && signal != WakeSignal.Certain) continue;
            _ = recognizers.WarmAsync(_language);        // o pedido vem a seguir: o modelo de fala já começa a carregar
            _justWoken = true;
            // Com ela na tela, "talvez" já basta: ficar calada parece defeito. Escondida, só responde com certeza.
            return signal == WakeSignal.Certain || attentive?.Invoke() == true;
        }
    }

    public Task<Utterance?> ListenAsync(TimeSpan silenceLimit, CancellationToken cancellation) => HearAsync(silenceLimit, false, cancellation);
    public async Task<Utterance?> TakeDownAsync(TimeSpan silenceLimit, CancellationToken cancellation) => await HearAsync(silenceLimit, true, cancellation);

    /// <param name="all">Anotando uma conversa: nada é descartado entre uma frase e outra, e o botão "Falar" encerra.</param>
    private async Task<Utterance?> HearAsync(TimeSpan silenceLimit, bool all, CancellationToken cancellation)
    {
        if (all) _justWoken = false;
        if (_justWoken && Interlocked.Exchange(ref _given, null) is { } given) { _justWoken = false; return new(given, Lang.Portuguese); }
        _vad ??= CreateVad();
        _vad.Reset();
        var audio = new List<float>();
        double waited = 0, silence = 0; var speaking = false; Task<(string Text, string Language)>? early = null; using var bet = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        if (_justWoken) { var before = _loudener.Apply(_recent.Last((int)(_options.PreRoll * AudioFormat.Rate))); audio.AddRange(before); }
        else if (!all) microphone.Discard();                       // não ouvir o eco da própria resposta
        _justWoken = false;
        try
        {
            while (true)
            {
                if (all && _called) return new("encerra a ata", Lang.Portuguese);
                var frame = _loudener.Apply(await microphone.ReadAsync(cancellation));
                level(AudioFormat.Loudness(frame));
                _vad.AcceptWaveform(frame);
                while (!_vad.IsEmpty()) _vad.Pop();        // só interessa o "está falando?"; o áudio fica conosco
                audio.AddRange(frame);
                if (_vad.IsSpeechDetected()) { speaking = true; silence = 0; early = null; }
                else if (speaking)
                {
                    silence += AudioFormat.FrameSeconds;
                    if (!all && early is null && silence >= _options.LikelyEnd) early = recognizers.TranscribeAnyAsync([.. audio], _language, understands, bet.Token);
                }
                else
                {
                    waited += AudioFormat.FrameSeconds;
                    var keep = (int)(_options.PreRoll * AudioFormat.Rate) + AudioFormat.Frame;
                    if (audio.Count > keep) audio.RemoveRange(0, audio.Count - keep);
                    if (waited >= silenceLimit.TotalSeconds) return null;
                }
                var tooLong = audio.Count >= _options.LongestRequest * AudioFormat.Rate;
                if (!speaking || (silence < Enough(early) && !tooLong)) continue;

                var (text, language) = await (early ?? recognizers.TranscribeAnyAsync([.. audio], _language, understands, cancellation)); early = null;
                if (text.Any(char.IsLetterOrDigit)) { _language = language; return new(text, language); }
                // Só ruído: segue esperando o pedido.
                audio.Clear(); speaking = false; silence = 0; _vad.Reset();
            }
        }
        finally { bet.Cancel(); level(0); if (_given is null) _called = false; }          // "Falar" enquanto já ouvia: nada a fazer depois
    }

    /// <summary>Enquanto a transcrição antecipada não chega, vale o tempo de sempre.</summary>
    private double Enough(Task<(string Text, string Language)>? early) => early is { IsCompletedSuccessfully: true, Result: var (text, language) } ? Turn.Wait(text, language, understands(text, language), _options) : _options.EndOfSpeech;

    private VoiceActivityDetector CreateVad()
    {
        var c = new VadModelConfig { SampleRate = AudioFormat.Rate, NumThreads = 1 };
        c.SileroVad.Model = vadModel; c.SileroVad.Threshold = 0.5f; c.SileroVad.MinSilenceDuration = 0.2f; c.SileroVad.MinSpeechDuration = 0.15f; c.SileroVad.WindowSize = 512;
        return new VoiceActivityDetector(c, 30);
    }

    public void Dispose() => _vad?.Dispose();
}
