namespace Aura.Voice.Tests;

/// <summary>Usa o detector que vai no aplicativo e gravações sintéticas curtas.</summary>
public class WakeWordTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "escuta");
    private static WakeWordDetector Create() => new(Folder, Path.Combine(Folder, "aura.nome"));

    internal static float[] Read(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "audio", name + ".wav"));
        var start = bytes.AsSpan().IndexOf("data"u8) + 8; var x = new float[(bytes.Length - start) / 2];
        for (var i = 0; i < x.Length; i++) x[i] = BitConverter.ToInt16(bytes, start + i * 2) / 32768f;
        return x;
    }
    private static (WakeSignal Best, float Score) Listen(WakeWordDetector detector, float[] audio)
    {
        var best = WakeSignal.None; float score = 0;
        for (var i = 0; i + AudioFormat.Frame <= audio.Length; i += AudioFormat.Frame)
        {
            var signal = detector.Process(audio.AsSpan(i, AudioFormat.Frame));
            if (signal > best) best = signal;
            score = Math.Max(score, detector.LastScore);
        }
        return (best, score);
    }

    [Theory]
    [InlineData("sim-aura-1")][InlineData("sim-aura-2")][InlineData("sim-aura-3")]
    public void HearsItsName(string recording) { using var d = Create(); Assert.NotEqual(WakeSignal.None, Listen(d, Read(recording)).Best); }

    [Theory]
    [InlineData("nao-agora")][InlineData("nao-laura")][InlineData("nao-conversa")]
    public void IsNeverCertainAboutOtherWords(string recording) { using var d = Create(); Assert.NotEqual(WakeSignal.Certain, Listen(d, Read(recording)).Best); }

    [Fact]
    public void SilenceCostsNothing()
    {
        using var d = Create(); var noise = new Random(1); var quiet = new float[AudioFormat.Frame];
        for (var i = 0; i < 200; i++) { for (var j = 0; j < quiet.Length; j++) quiet[j] = (float)(noise.NextDouble() - .5) * 1e-3f; Assert.Equal(WakeSignal.None, d.Process(quiet)); }
        Assert.Equal(0, d.Inferences);
    }

    [Fact]
    public void StillHearsAfterALongSilence()
    {
        using var d = Create();
        for (var i = 0; i < 500; i++) d.Process(new float[AudioFormat.Frame]);
        Assert.NotEqual(WakeSignal.None, Listen(d, Read("sim-aura-1")).Best);
    }

    [Fact]
    public void RestsAfterSettling()
    {
        using var d = Create(); var audio = Read("sim-aura-1"); var hits = 0;
        for (var i = 0; i + AudioFormat.Frame <= audio.Length; i += AudioFormat.Frame)
            if (d.Process(audio.AsSpan(i, AudioFormat.Frame)) != WakeSignal.None) { hits++; d.Settle(); }
        Assert.Equal(1, hits);
    }

    [Fact]
    public void RefusesAFileThatIsNotADetector()
    {
        var file = Path.GetTempFileName(); File.WriteAllText(file, "outra coisa qualquer");
        try { Assert.Throws<InvalidDataException>(() => new WakeWordDetector(Folder, file)); } finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("sim-aura-1")][InlineData("sim-aura-2")][InlineData("sim-aura-3")]
    public void HearsItsNameOnAFaintMicrophone(string recording)
    {
        // 1,5% do volume: com o limite antigo, duas das três nem chegavam à rede.
        using var d = Create(); var noise = new Random(1); float[] faint = [.. new float[AudioFormat.Rate * 2], .. Read(recording)];
        for (var i = 0; i < faint.Length; i++) faint[i] = faint[i] * .015f + (float)(noise.NextDouble() - .5) * .0004f;
        Assert.NotEqual(WakeSignal.None, Listen(d, faint).Best);
    }

    [Fact]
    public void RaisesAFaintVoiceAndNeverLowersALoudOne()
    {
        var voice = Read("sim-aura-1"); var loud = new Loudener(); var faint = new Loudener(); float highest = 0;
        for (var round = 0; round < 6; round++) for (var i = 0; i + AudioFormat.Frame <= voice.Length; i += AudioFormat.Frame)
        {
            var frame = voice[i..(i + AudioFormat.Frame)]; loud.Apply(frame); Assert.InRange(loud.Gain, 1, 1.5f);
            highest = Math.Max(highest, AudioFormat.Rms(faint.Apply([.. frame.Select(v => v * .02f)])));
        }
        Assert.InRange(faint.Gain, 4, 16); Assert.InRange(highest, .02f, .3f);
    }
}
