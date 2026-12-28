using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Aura.Core.Tools;

namespace Aura.Brain.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aura-cerebro-").FullName; public void Dispose() => Directory.Delete(_folder, true);
    private static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));
    private static readonly byte[] Weights = [.. Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7))];
    private static byte[] Zip(params string[] names)
    {
        using var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var n in names) { using var s = z.CreateEntry(n).Open(); s.WriteByte(1); }
        return m.ToArray();
    }

    /// <summary>Servidor que corta a conexão na metade da primeira vez e respeita o pedido de continuação.</summary>
    private sealed class Server(byte[] engine, byte[] model, bool cut = false) : HttpMessageHandler
    {
        public List<long> Starts { get; } = []; private bool _cut = cut;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            var body = r.RequestUri!.AbsolutePath == "/motor" ? engine : model; var from = r.Headers.Range?.Ranges.First().From ?? 0;
            if (body == model) Starts.Add(from);
            var end = body == model && _cut ? body.Length / 2 : body.Length; _cut = _cut && body != model;
            return Task.FromResult(new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(body[(int)from..end]) });
        }
    }
    private BrainStore Store(HttpMessageHandler server, byte[] engine, byte[] model) =>
        new(_folder, new("motor.zip", "https://x.test/motor", Sha(engine), engine.Length), new("modelo.gguf", "https://x.test/modelo", Sha(model), model.Length), new HttpClient(server));

    [Fact]
    public async Task ResumesChecksAndUnpacksOnlyTheEngine()
    {
        var zip = Zip("llama-server.exe", "ggml.dll", "llama-cli.exe", "../../fora.dll", "leia.txt"); var server = new Server(zip, Weights, cut: true); var store = Store(server, zip, Weights);
        Assert.False(store.Installed); await store.InstallAsync(default);
        Assert.True(store.Installed); Assert.Null(store.Progress); Assert.Equal([0, Weights.Length / 2], server.Starts); Assert.Equal(Weights, File.ReadAllBytes(store.ModelPath));
        Assert.Equal(["fora.dll", "ggml.dll", "llama-server.exe"], Directory.GetFiles(Path.GetDirectoryName(store.ProgramPath)!).Select(Path.GetFileName).Order()); Assert.False(File.Exists(Path.Combine(_folder, "..", "fora.dll")));
        File.WriteAllText(Path.Combine(_folder, "minha-nota.txt"), "fica"); store.Remove(); Assert.False(store.Installed); Assert.Equal(["minha-nota.txt"], Directory.GetFileSystemEntries(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AChangedFileIsThrownAway()
    {
        var zip = Zip("llama-server.exe"); var other = (byte[])Weights.Clone(); other[9]++;
        var store = Store(new Server(zip, other), zip, Weights); await Assert.ThrowsAsync<InvalidDataException>(() => store.InstallAsync(default));
        Assert.False(store.Installed); Assert.DoesNotContain(Directory.GetFiles(_folder), f => f.Contains("modelo"));
    }

    [Fact]
    public async Task WithoutTheBrainItOffersOnceAndNeverDownloadsAlone()
    {
        var server = new Server([], Weights); using var brain = new LocalBrain(Store(server, [], Weights), () => [], TimeProvider.System, TimeSpan.FromMinutes(1), 1, 0, _ => { });
        var first = await brain.ThinkAsync(new("o que é um MVP", "pt"), _ => { }, default); Assert.Equal("brain.install", first.Call!.Tool);
        var second = await brain.ThinkAsync(new("e um épico", "pt"), _ => { }, default); Assert.Null(second.Call); Assert.Contains("baixa o cérebro", second.Answer!.Speech);
        Assert.All(brain.Tools(), t => Assert.Equal(t.Definition.Name == "brain.mode" ? Risk.Reversible : Risk.Sensitive, t.Definition.Risk));
        brain.Woken(); Assert.False(brain.Loaded); Assert.Empty(server.Starts);
    }

    [Theory, InlineData(FullScreen.None, 600, true, 1), InlineData(FullScreen.None, 2, true, 5), InlineData(FullScreen.Game, 600, false, 1), InlineData(FullScreen.Game, 2, true, 5)]
    public void HearingTheNameOpensItAndUnusedItLeavesSoon(FullScreen screen, int minutesSinceUse, bool opens, int stays)
    {
        var since = TimeSpan.FromMinutes(minutesSinceUse); Assert.Equal(opens, LocalBrain.Opens(screen, since)); Assert.Equal(TimeSpan.FromMinutes(stays), LocalBrain.Stays(TimeSpan.FromMinutes(5), since));
    }

    [Fact]
    public void WithoutRoomOnTheGraphicsCardItOpensOnTheProcessor()
    {
        var tried = new List<int>(); var log = new List<string>();
        Assert.Equal(0, LocalBrain.WithOrWithoutGpu(14, n => { tried.Add(n); return n > 0 ? throw new InvalidOperationException("sem memória na placa") : n; }, log.Add)); Assert.Equal([14, 0], tried); Assert.Single(log);
        tried.Clear(); Assert.Equal(16, LocalBrain.WithOrWithoutGpu(99, n => { tried.Add(n); return n > 16 ? throw new InvalidOperationException("sem memória na placa") : n; }, log.Add)); Assert.Equal([99, 16], tried);
        Assert.Throws<InvalidOperationException>(() => LocalBrain.WithOrWithoutGpu<int>(0, _ => throw new InvalidOperationException("arquivo ruim"), log.Add));
    }

    [Theory]
    [InlineData(FullScreen.None, 7300, 99)] [InlineData(FullScreen.None, 5000, 16)] [InlineData(FullScreen.None, 2000, 0)] [InlineData(FullScreen.None, null, 0)]
    [InlineData(FullScreen.Something, 7300, 99)] [InlineData(FullScreen.Something, 5000, 0)] [InlineData(FullScreen.Game, 7900, 0)]
    public void TheGraphicsCardIsOnlyUsedWhenThereIsRoomAndNoGame(FullScreen screen, int? free, int layers) { Assert.Equal(layers, Graphics.Plan(Graphics.Automatic, screen, free)); Assert.Equal(16, Graphics.Plan(16, screen, free)); }

    [Fact]
    public void ReadsTheFreeVideoMemory()
    {
        Assert.Equal(7168, Graphics.Read("Available devices:\n  Vulkan0: NVIDIA GeForce RTX 3070 (8192 MiB, 7168 MiB free)\n")); Assert.Null(Graphics.Read("Available devices:\n  (none)\n")); Assert.Null(Graphics.FreeMegabytes(Path.Combine(_folder, "nada.exe")));
    }

    [Theory]
    [InlineData("llama-server-impl.dll", false)] [InlineData("llama-common.dll", false)] [InlineData("mtmd.dll", false)] [InlineData("libomp.dll", false)] [InlineData("ggml-vulkan.dll", false)] [InlineData("ggml-cpu-haswell.dll", false)] [InlineData("ggml-cpu-x64.dll", false)]
    [InlineData("llama-cli-impl.dll", true)] [InlineData("ggml-rpc.dll", true)] [InlineData("ggml-cpu-zen4.dll", true)] [InlineData("ggml-cpu-sse42.dll", true)]
    public void KeepsOnlyTheEnginePiecesThisComputerUses(string file, bool useless) => Assert.Equal(useless, BrainStore.Useless(file, avx2: true, avx512: false));

    [Fact]
    public async Task AnOlderModelStillThinksAndLeavesWhenTheNewOneArrives()
    {
        var zip = Zip("llama-server.exe"); var old = Path.Combine(_folder, "antigo.gguf"); File.WriteAllBytes(old, new byte[Weights.Length + 100]); File.WriteAllText(Path.Combine(_folder, "minha.gguf"), "fica");
        var store = new BrainStore(_folder, new("motor.zip", "https://x.test/motor", Sha(zip), zip.Length), new("modelo.gguf", "https://x.test/modelo", Sha(Weights), Weights.Length), new HttpClient(new Server(zip, Weights)), ["antigo.gguf"]);
        Assert.True(store.Outdated); Assert.Equal(old, store.ModelPath); Assert.Equal(100, store.Savings); store.Tidy(); Assert.True(File.Exists(old));
        Directory.CreateDirectory(Path.Combine(_folder, "motor-velho")); File.WriteAllBytes(Path.Combine(_folder, "motor-velho", "a.dll"), new byte[50]);
        await store.InstallAsync(default); Assert.False(store.Outdated); Assert.EndsWith("modelo.gguf", store.ModelPath); Assert.Equal(Weights.Length + 150, store.Tidy()); Assert.False(File.Exists(old)); Assert.True(File.Exists(Path.Combine(_folder, "minha.gguf"))); Assert.True(store.Installed);
    }
}
