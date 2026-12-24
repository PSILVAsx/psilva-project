using System.Collections;
using Aura.Core;
using Aura.Core.Assistant;
using SherpaOnnx;

namespace Aura.Voice;

/// <summary>Fala e efeitos sonoros. Uma só voz, a mesma em todos os idiomas.</summary>
public sealed class Mouth(ISpeaker speaker, ModelStore store, string soundFolder, Action<double> level, TimeSpan idle, int threads, int voiceId = Mouth.AuraVoice) : IVoice, IDisposable
{
    public const int AuraVoice = 8;     // masculina, a pedido do usuário
    private readonly OnDemand<OfflineTts> _tts = new(() => Load(store.PathOf(ModelStore.Voice), threads), idle);

    public async Task SpeakAsync(string text, string language, Action<TimeSpan> started, CancellationToken cancellation)
    {
        var (samples, rate) = await SynthesizeAsync(text, language, cancellation);
        if (samples.Length == 0) return;
        started(TimeSpan.FromSeconds((double)samples.Length / rate));
        try { await speaker.PlayAsync(samples, rate, level, cancellation); }
        finally { level(0); }
    }

    internal Task<(float[] Samples, int Rate)> SynthesizeAsync(string text, string language, CancellationToken cancellation) =>
        _tts.UseAsync(tts =>
        {
            var config = new OfflineTtsGenerationConfig { Sid = voiceId, Speed = 1.08f, NumSteps = 8, SilenceScale = 0.2f, Extra = new Hashtable { ["lang"] = language } };
            var audio = tts.GenerateWithConfig(Pronunciation.Prepare(text, language), config, KeepGoing);
            try { return (audio.Samples, audio.SampleRate); } finally { audio.Dispose(); }
        }, cancellation);

    // A referência estática impede que o coletor de lixo recolha o callback usado pelo código nativo.
    private static readonly OfflineTtsCallbackProgressWithArg KeepGoing = (_, _, _, _) => 1;

    public void Play(Cue cue)
    {
        var file = Path.Combine(soundFolder, cue.ToString().ToLowerInvariant() + ".wav");
        if (File.Exists(file)) speaker.PlayFile(file);
    }

    private static OfflineTts Load(string folder, int threads)
    {
        string F(string name) => Path.Combine(folder, name);
        var c = new OfflineTtsConfig(); ref var s = ref c.Model.Supertonic;
        s.DurationPredictor = F("duration_predictor.int8.onnx"); s.TextEncoder = F("text_encoder.int8.onnx"); s.VectorEstimator = F("vector_estimator.int8.onnx");
        s.Vocoder = F("vocoder.int8.onnx"); s.TtsJson = F("tts.json"); s.UnicodeIndexer = F("unicode_indexer.bin"); s.VoiceStyle = F("voice.bin");
        c.Model.NumThreads = threads; c.Model.Debug = 0;
        return new OfflineTts(c);
    }
    public void Dispose() => _tts.Dispose();
}
