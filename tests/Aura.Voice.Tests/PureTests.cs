using System.Formats.Tar;
using System.Net;
using System.Security.Cryptography;
using Aura.Core;
using ICSharpCode.SharpZipLib.BZip2;

namespace Aura.Voice.Tests;

public class PronunciationTests
{
    [Theory]
    [InlineData(0, "zero")][InlineData(16, "dezesseis")][InlineData(21, "vinte e um")][InlineData(100, "cem")][InlineData(101, "cento e um")]
    [InlineData(342, "trezentos e quarenta e dois")][InlineData(1000, "mil")][InlineData(1001, "mil e um")][InlineData(1500, "mil e quinhentos")]
    [InlineData(1250, "mil duzentos e cinquenta")][InlineData(2026, "dois mil e vinte e seis")][InlineData(1_000_000, "um milhão")][InlineData(2_300_000, "dois milhões e trezentos mil")]
    public void NumbersInWords(long n, string expected) => Assert.Equal(expected, Pronunciation.Words(n));

    [Theory]
    [InlineData("O processador está em 62 °C", "O processador está em sessenta e dois graus")]
    [InlineData("São 45,5% de uso", "São quarenta e cinco vírgula cinco por cento de uso")]
    [InlineData("Restam 1.250 GB", "Restam mil duzentos e cinquenta gigabytes")]
    [InlineData("Foram 3,05 horas", "Foram três vírgula zero cinco horas")]
    [InlineData("chrome.exe parou", "chrome parou")]
    [InlineData("2 vezes, última em 15/1 01:14", "duas vezes, última dia quinze de janeiro, à uma e catorze")]
    [InlineData("última em 3/12 22:00", "última dia três de dezembro, às vinte e duas")]
    [InlineData("São 21 horas e 1 minuto", "São vinte e uma horas e um minuto")]
    public void Portuguese(string text, string expected) => Assert.Equal(expected, Pronunciation.Prepare(text, Lang.Portuguese));

    [Fact] public void EnglishKeepsDigits() => Assert.Equal("CPU at 62 degrees", Pronunciation.Prepare("CPU at 62 °C", Lang.English));
}

public class RecognizerTextTests
{
    [Theory]
    [InlineData("atualiza o mundo dos", "atualiza o Windows")][InlineData("o uíndous travou", "o Windows travou")][InlineData("como está o esse esse dê", "como está o SSD")]
    [InlineData("o mundo é grande", "o mundo é grande")]
    public void FixesTechnicalTerms(string heard, string expected) => Assert.Equal(expected, Recognizers.Correct(heard));

    [Theory, InlineData("qual é a temperatura do meu computador", true), InlineData("abre o Spotify", false), InlineData("ótis de temperatura of mai compiúter", false)]
    public void ClearPortugueseDoesNotLoadTheOtherModel(string text, bool clear) => Assert.Equal(clear, Recognizers.Clear(text, Lang.Portuguese));

    [Fact]
    public void FamiliarityTellsLanguagesApart()
    {
        Assert.True(Recognizers.Familiarity("what is the temperature of my computer", Lang.English) > Recognizers.Familiarity("ótis de temperatura of mai compiúter", Lang.Portuguese));
        Assert.True(Recognizers.Familiarity("qual é a temperatura do meu computador", Lang.Portuguese) > Recognizers.Familiarity("call a temperature do mel computer", Lang.English));
    }
}

public class RingBufferTests
{
    [Fact]
    public void KeepsOnlyTheMostRecent()
    {
        var b = new RingBuffer(5);
        b.Add([1, 2, 3]); Assert.Equal([2f, 3f], b.Last(2)); Assert.Equal([1f, 2f, 3f], b.Last(99));
        b.Add([4, 5, 6, 7]); Assert.Equal([3f, 4f, 5f, 6f, 7f], b.Last(5));
        b.Clear(); Assert.Empty(b.Last(5));
    }
}

public sealed class ModelStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aura-").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private sealed class Fixed(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
    private static byte[] Package(params (string Name, string Text)[] files)
    {
        var o = new MemoryStream();
        using (var zip = new BZip2OutputStream(o) { IsStreamOwner = false }) using (var tar = new TarWriter(zip, TarEntryFormat.Ustar))
            foreach (var (name, text) in files) tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)) });
        return o.ToArray();
    }
    private static ModelPack Pack(byte[] body, string? hash = null) => new("teste", "Teste", "https://exemplo.invalid/p", hash ?? Convert.ToHexStringLower(SHA256.HashData(body)), body.Length, ["a.onnx"]);

    [Fact]
    public async Task InstallsOnlyWhatIsUsedAndDropsTheArchive()
    {
        var body = Package(("pacote/a.onnx", "modelo"), ("pacote/README.md", "x"), ("pacote/test_wavs/a.onnx", "errado"), ("../../fora.txt", "x"));
        var store = new ModelStore(_folder, new(new Fixed(body))); double last = 0;
        await store.InstallAsync(Pack(body), p => last = p, default);
        Assert.True(store.IsInstalled(Pack(body))); Assert.Equal(1, last);
        Assert.Equal(["a.onnx"], Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        Assert.Equal("modelo", File.ReadAllText(Path.Combine(_folder, "teste", "a.onnx")));
    }

    [Fact]
    public async Task RejectsATamperedPackage()
    {
        var body = Package(("a.onnx", "modelo")); var pack = Pack(body, new string('0', 64)); var store = new ModelStore(_folder, new(new Fixed(body)));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.InstallAsync(pack, null, default));
        Assert.False(store.IsInstalled(pack)); Assert.Empty(Directory.EnumerateFileSystemEntries(_folder));
    }

    [Fact]
    public async Task RejectsAnIncompletePackage()
    {
        var body = Package(("outro.onnx", "x")); var store = new ModelStore(_folder, new(new Fixed(body)));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.InstallAsync(Pack(body), null, default));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_folder));
    }
}
