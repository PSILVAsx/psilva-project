using System.Runtime.InteropServices;

namespace Aura.Voice.Tests;

public class VoiceStyleTests
{
    [Fact]
    public void FinishKeepsTheVoiceCleanAndEven()
    {
        const int rate = 44100;
        float[] Speech(double loudness) => [.. Enumerable.Range(0, rate).Select(i => (float)(loudness * Math.Sin(2 * Math.PI * 140 * i / rate) * (.6 + .4 * Math.Sin(2 * Math.PI * 4 * i / rate))))];
        var quiet = VoiceFinish.Apply(Speech(.1), rate); var loud = VoiceFinish.Apply(Speech(.9), rate);
        Assert.Equal(rate + (int)(.09 * rate), quiet.Length); Assert.All(new[] { quiet, loud }, y => { Assert.All(y, v => Assert.True(float.IsFinite(v))); Assert.InRange(y.Max(Math.Abs), .84f, .86f); });
        double Rms(float[] y) => Math.Sqrt(y.Average(v => (double)v * v));
        Assert.InRange(Rms(quiet) / Rms(loud), .95, 1.05);                                    // fala baixa e alta saem parelhas
        Assert.True(quiet[^1] is > -.01f and < .01f);                                         // termina sem estalo
        Assert.Empty(VoiceFinish.Apply([], rate)); Assert.Equal(new float[100], VoiceFinish.Apply(new float[100], rate));
    }

    [Fact]
    public void BlendMixesOnlyTheReservedSlots()
    {
        var folder = Directory.CreateTempSubdirectory("aura-voz-").FullName;
        try
        {
            const int timbre = 50 * 256, rhythm = 8 * 16; var data = new float[10 * (timbre + rhythm)];
            for (var v = 0; v < 10; v++) { Array.Fill(data, v, v * timbre, timbre); Array.Fill(data, v * 10, 10 * timbre + v * rhythm, rhythm); }
            File.WriteAllBytes(Path.Combine(folder, "voice.bin"), [.. new byte[48], .. MemoryMarshal.AsBytes<float>(data)]);
            var mixed = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(VoiceStyle.Blend(folder)).AsSpan(48)).ToArray();
            Assert.Equal(8.2f, mixed[0], 3); Assert.Equal(82f, mixed[10 * timbre], 2);        // 60% da 9 e 40% da 7
            Assert.Equal(7.5f, mixed[timbre], 3); Assert.Equal(6.5f, mixed[2 * timbre], 3);
            for (var v = 3; v < 10; v++) Assert.Equal(v, mixed[v * timbre]);                  // a original continua igual
            File.WriteAllBytes(Path.Combine(folder, "voice.bin"), new byte[100]); Assert.EndsWith("voice.bin", VoiceStyle.Blend(folder));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void HintsAreCleanAndOptional()
    {
        var folder = Directory.CreateTempSubdirectory("aura-dicas-").FullName;
        try
        {
            File.WriteAllLines(Path.Combine(folder, "tokens.txt"), ["<unk> 0", "▁a 1", "bre 2", "<blk> 3"]);
            var (names, vocabulary) = Recognizers.WriteHints(folder, ["Spotify", "spotify", "7-Zip", "Notepad++", "PC", "Área de Trabalho Remota"])!.Value;
            Assert.Equal(["Spotify", "Zip", "Notepad", "Área de Trabalho Remota"], File.ReadAllLines(names)); Assert.Equal(["<unk>\t0", "▁a\t-1", "bre\t-2"], File.ReadAllLines(vocabulary));
            Assert.Null(Recognizers.WriteHints(folder, null)); Assert.Null(Recognizers.WriteHints(folder, ["--"]));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void EveryStyleCanBeAskedByNumber()
    {
        Assert.Equal((0, 8), (Array.FindIndex(VoiceStyle.All, s => !s.Finished), VoiceStyle.All[0].Slot));
        var local = VoiceStyle.All.Where(s => !s.Online).ToArray();
        Assert.All(local.Skip(1), s => { Assert.InRange(s.Slot, 0, 2); Assert.Equal(1f, s.Mix.Sum(m => m.Share), 3); });
        Assert.Equal(local.Length, local.Select(s => s.Slot).Distinct().Count());
        Assert.Equal(4, VoiceStyle.William); Assert.Equal(VoiceStyle.All[0].Slot, VoiceStyle.All[4].Slot);   // "voz William" é a 4; sem internet, fala a original
    }
}
