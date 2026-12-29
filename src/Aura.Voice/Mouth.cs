using System.Collections;
using Aura.Core;
using Aura.Core.Assistant;
using SherpaOnnx;

namespace Aura.Voice;

/// <summary>Fala e efeitos sonoros. Uma só voz por vez, a mesma em todos os idiomas. Se a da internet falhar, a local assume.</summary>
public sealed class Mouth(ISpeaker speaker, ModelStore store, string soundFolder, Action<double> level, TimeSpan idle, int threads, int style = 0, OnlineVoice? online = null) : IVoice, IDisposable
{
    private volatile int _style = Math.Clamp(style, 0, VoiceStyle.All.Length - 1);
    /// <summary>Qual das vozes de <see cref="VoiceStyle.All"/>. Vale a partir da próxima fala.</summary>
    public int Style { get => _style; set => _style = Math.Clamp(value, 0, VoiceStyle.All.Length - 1); }
    public bool Private { get => _private; set => _private = value; } private volatile bool _private;
    /// <summary>A pessoa autorizou a voz da internet também para e-mail, conversa e agenda.</summary>
    public bool PrivateOnline { get; set; }
    private readonly OnDemand<OfflineTts> _tts = new(() => Load(store.PathOf(ModelStore.Voice), threads), idle);

    public async Task SpeakAsync(string text, string language, Action<TimeSpan> started, CancellationToken cancellation)
    {
        var (samples, rate) = await ReadyAsync(text, language, cancellation) ?? await SynthesizeAsync(text, language, cancellation);
        if (samples.Length == 0) return;
        started(TimeSpan.FromSeconds((double)samples.Length / rate));
        try { await speaker.PlayAsync(samples, rate, level, cancellation); }
        finally { level(0); }
    }

    private (string Text, string Language, int Style, bool Private, Task<(float[] Samples, int Rate)> Sound)? _next;
    public void Prepare(string text, string language, CancellationToken cancellation) => _next = (text, language, _style, Private, SynthesizeAsync(text, language, cancellation));

    /// <summary>O som feito antes da hora, se ainda for este texto, com a mesma voz e o mesmo cuidado com o que é particular.</summary>
    private async Task<(float[] Samples, int Rate)?> ReadyAsync(string text, string language, CancellationToken cancellation)
    {
        if (_next is not { } n) return null;
        _next = null; if ((n.Text, n.Language, n.Style, n.Private) != (text, language, _style, Private)) return null;
        try { return await n.Sound.WaitAsync(cancellation); } catch (Exception) when (!cancellation.IsCancellationRequested) { return null; }
    }

    internal async Task<(float[] Samples, int Rate)> SynthesizeAsync(string text, string language, CancellationToken cancellation)
    {
        if (VoiceStyle.All[_style].Online && online is not null && (!Private || PrivateOnline) && await online.SynthesizeAsync(Pronunciation.Prepare(text, language), language, cancellation) is { } remote) return (remote, OnlineVoice.Rate);
        return await LocalAsync(text, language, cancellation);
    }

    private Task<(float[] Samples, int Rate)> LocalAsync(string text, string language, CancellationToken cancellation) =>
        _tts.UseAsync(tts =>
        {
            var voice = VoiceStyle.All[_style];
            var config = new OfflineTtsGenerationConfig { Sid = voice.Slot, Speed = voice.Speed, NumSteps = 5, SilenceScale = 0.2f, Extra = new Hashtable { ["lang"] = language } };
            var audio = tts.GenerateWithConfig(Pronunciation.Prepare(text, language), config, KeepGoing);
            try { return (voice.Finished ? VoiceFinish.Apply(audio.Samples, audio.SampleRate) : audio.Samples, audio.SampleRate); } finally { audio.Dispose(); }
        }, cancellation);

    // A referência estática impede que o coletor de lixo recolha o callback usado pelo código nativo.
    private static readonly OfflineTtsCallbackProgressWithArg KeepGoing = (_, _, _, _) => 1;

    public void Play(Cue cue)
    {
        if (cue == Cue.Wake) _ = VoiceStyle.All[_style].Online && online is { Configured: true } ? online.WarmAsync() : _tts.WarmAsync();         // a resposta vem a seguir: a voz já começa a carregar
        var file = Path.Combine(soundFolder, cue.ToString().ToLowerInvariant() + ".wav");
        if (File.Exists(file)) speaker.PlayFile(file);
    }

    private static OfflineTts Load(string folder, int threads)
    {
        string F(string name) => Path.Combine(folder, name);
        var c = new OfflineTtsConfig(); ref var s = ref c.Model.Supertonic;
        s.DurationPredictor = F("duration_predictor.int8.onnx"); s.TextEncoder = F("text_encoder.int8.onnx"); s.VectorEstimator = F("vector_estimator.int8.onnx");
        s.Vocoder = F("vocoder.int8.onnx"); s.TtsJson = F("tts.json"); s.UnicodeIndexer = F("unicode_indexer.bin"); s.VoiceStyle = VoiceStyle.Blend(folder);
        c.Model.NumThreads = threads; c.Model.Debug = 0;
        return new OfflineTts(c);
    }
    public void Dispose() => _tts.Dispose();
}
