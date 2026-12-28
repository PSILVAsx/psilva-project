using Aura.Core.Care;
using Aura.Core.Guardian;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class CareTests : IDisposable
{
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2027, 1, 6, 13, 0, 0, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    private sealed class Pc : ICaretaker
    {
        public List<JunkPlace> Junk = []; public HashSet<string> Open = []; public (long, long)? Trash = (0, 0); public int Emptied; public List<InstalledProgram> All = []; public List<string> Removed = []; public List<RunningProgram> Now = []; public Dictionary<string, bool?> Threats = []; public SecurityState State = new("Windows Defender", true, 1); public bool? Scan = false;
        public IReadOnlyList<JunkPlace> Places() => Junk; public bool Running(string p) => Open.Contains(p); public (long Bytes, long Items)? Bin() => Trash; public bool EmptyBin() { Emptied++; return true; }
        public Task<IReadOnlyList<InstalledProgram>> ProgramsAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<InstalledProgram>>(All); public Task<bool> UninstallAsync(InstalledProgram p, CancellationToken c) { Removed.Add(p.Code); return Task.FromResult(true); }
        public IReadOnlyList<string> Startup() => ["Spotify", "Discord"]; public Task<SecurityState> SecurityAsync(CancellationToken c) => Task.FromResult(State); public Task<IReadOnlyList<RunningProgram>> RunningAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<RunningProgram>>(Now);
        public Task<bool?> IsThreatAsync(string p, CancellationToken c) => Task.FromResult(Threats.GetValueOrDefault(p)); public Task<bool?> QuickScanAsync(CancellationToken c) => Task.FromResult(Scan);
    }
    private sealed class Probe : ISystemProbe
    {
        public Task<SystemSnapshot> SnapshotAsync(CancellationToken c) => throw new NotSupportedException(); public Task<IReadOnlyList<DiskHealth>> DisksAsync(CancellationToken c) => throw new NotSupportedException(); public Task<IReadOnlyList<Incident>> IncidentsAsync(TimeSpan w, CancellationToken c) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProcessUsage>> ProcessesAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<ProcessUsage>>([new("llama-server", 1, 6000, 0, true), new("chrome", 12, 2900, 1, true)]);
    }
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aura-limpeza-" + Guid.NewGuid().ToString("N")); private readonly Pc _pc = new(); private readonly AuraDatabase _db = new(":memory:"); private readonly List<string> _told = []; private readonly ToolExecutor _tools; private string? _question;
    public CareTests() { Directory.CreateDirectory(_root); _tools = new([.. new CareTools(_pc, new Probe(), "/windows", ["/tmp/x"], (s, _) => _told.Add(s), new Clock()).Create()], new PermissionPolicy(), _db); }
    public void Dispose() { _db.Dispose(); Directory.Delete(_root, true); }
    private Task<ToolResult> Say(string said, bool yes = true) { var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); Assert.True(call.Sure); return Run(call, yes); }
    private Task<ToolResult> Run(ToolCall call, bool yes = true) { _question = null; return _tools.RunAsync(call, "pt", (p, _) => { _question = p.Question; return Task.FromResult(yes); }, default); }
    private string Put(string path, int days, int kb = 1024) { var f = Path.GetFullPath(Path.Combine(_root, path)); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllBytes(f, new byte[kb * 1024]); File.SetLastWriteTimeUtc(f, new DateTime(2027, 1, 6, 13, 0, 0).AddDays(-days)); return f; }
    // O relógio do teste fica no futuro da criação real dos arquivos, então a data de criação não interfere.
    private JunkPlace Place(string folder, string? busy = null) => new("temp", folder == "cache" ? "cache do Chrome" : "temporários antigos", Path.Combine(_root, folder), TimeSpan.FromDays(2), busy);

    [Fact]
    public async Task DeletesOnlyOldFilesFromTheListAndOnlyAfterAYes()
    {
        var old = Put("temp/a/velho.tmp", 10); var fresh = Put("temp/novo.tmp", 0); var personal = Put("documentos/tese.docx", 900); var cache = Put("cache/x", 5); _pc.Junk = [Place("temp"), Place("cache", "chrome")]; _pc.Open.Add("chrome");
        await Say("limpa o computador", yes: false); Assert.Equal("Achei 1 megabytes sem necessidade: temporários antigos. Nenhum documento seu entra nisso. Apago?", _question); Assert.True(File.Exists(old));
        Assert.Equal("Pronto, liberei 1 megabytes.", (await Say("apaga os arquivos inúteis")).Speech); Assert.False(Directory.Exists(Path.GetDirectoryName(old))); Assert.All([fresh, personal, cache], f => Assert.True(File.Exists(f), f));
        _pc.Open.Clear(); await Say("faz uma limpeza no pc"); Assert.False(File.Exists(cache)); Assert.StartsWith("Já está limpo", (await Say("limpa o pc")).Speech); Assert.Null(_question);
    }

    [Fact]
    public void NeverFollowsALinkOutOfTheFolderNorDeletesWhatChanged()
    {
        var personal = Put("documentos/tese.docx", 900); var changed = Put("temp/mudou.tmp", 10); var swapped = Put("temp/sub/trocado.tmp", 10); Directory.CreateSymbolicLink(Path.Combine(_root, "temp/atalho"), Path.Combine(_root, "documentos")); File.CreateSymbolicLink(Path.Combine(_root, "temp/arquivo"), personal);
        var now = new DateTime(2027, 1, 6, 13, 0, 0); var junk = JunkSweeper.Find([Place("temp")], now, default); Assert.Equal([changed, swapped], junk.Single().Files.Select(f => f.Path).Order());
        // Entre a pergunta e o sim: um arquivo voltou a ser usado e uma pasta virou atalho para os documentos.
        File.WriteAllText(changed, "em uso de novo"); Directory.Delete(Path.Combine(_root, "temp/sub"), true); Put("documentos/trocado.tmp", 10); Directory.CreateSymbolicLink(Path.Combine(_root, "temp/sub"), Path.Combine(_root, "documentos"));
        Assert.Equal((0L, 2), JunkSweeper.Delete(junk, default)); Assert.True(File.Exists(personal)); Assert.True(File.Exists(Path.Combine(_root, "documentos/trocado.tmp"))); Assert.True(File.Exists(changed));
        // E uma lista adulterada não alcança nada fora da pasta.
        var info = new FileInfo(personal); Assert.Equal((0L, 1), JunkSweeper.Delete([new(Place("temp"), [new(Path.Combine(_root, "temp/../documentos/tese.docx"), info.Length, info.LastWriteTimeUtc)])], default)); Assert.True(File.Exists(personal));
    }

    [Fact]
    public async Task OptimizeShowsWhatWeighsAndAsksOnce()
    {
        Put("temp/grande.tmp", 10, 60 * 1024); _pc.Junk = [Place("temp")]; _pc.Trash = (3L << 30, 40); _pc.All = [new("Jogo Antigo 2", "g", "Estúdio", 40_000, null, new(2026, 5, 1)), new("Sem Registro", "s", null, 90_000, null, null)];
        var r = await Say("otimiza o meu computador"); Assert.StartsWith("A lixeira tem 3 gigabytes. Jogo Antigo 2 ocupa 39,1 gigabytes e não abre há 8 meses. Achei 60 megabytes", _question); Assert.Equal("Pronto, liberei 60 megabytes.", r.Speech); Assert.Equal(0, _pc.Emptied);
        Assert.Contains("chrome", (await Say("deixa o pc mais rápido")).Panel!.Blocks.OfType<Aura.Core.Display.RowsBlock>().SelectMany(b => b.Items).Select(i => i.Label).Aggregate((a, b) => a + b));
        await Say("esvazia a lixeira", yes: false); Assert.Contains("40 itens", _question); Assert.Equal(0, _pc.Emptied); await Say("esvazia a lixeira"); Assert.Equal(1, _pc.Emptied);
    }

    [Fact]
    public async Task UninstallsOneProgramByNameAndProtectsTheParts()
    {
        _pc.All = [new("Spotify", "Spotify", "Spotify AB", 400, null, null), new("Microsoft Visual C++ 2015-2022 Redistributable", "vc", "Microsoft", 20, null, null), new("NVIDIA Driver de gráficos 566", "nv", "NVIDIA", 900, null, null), new("Editor Foto", "a", null, 1, null, null), new("Editor Foto Pro", "b", null, 1, null, null)];
        await Say("desinstala o Spotify", yes: false); Assert.Equal("Vou desinstalar Spotify, de Spotify AB, que ocupa 400 megabytes. Configurações dele podem se perder. Desinstalo?", _question); Assert.Empty(_pc.Removed); Assert.Equal("Spotify foi removido.", (await Say("remove o programa Spotify")).Speech); Assert.Equal(["Spotify"], _pc.Removed);
        Assert.Contains("dependem", (await Run(new("programs.uninstall", new Dictionary<string, object> { ["name"] = "NVIDIA Driver de gráficos 566" }))).Speech); Assert.Null(_question); Assert.Contains("dependem", (await Run(new("programs.uninstall", new Dictionary<string, object> { ["name"] = "Microsoft Visual C++ 2015-2022 Redistributable" }))).Speech); Assert.Single(_pc.Removed);
        Assert.False((await Say("desinstala o Photoshop")).Ok);
    }

    [Fact]
    public async Task SuspicionIsNotAccusation()
    {
        Assert.Contains("Nada suspeito", (await Say("tem algum programa suspeito no pc")).Speech); _pc.Now = [new("svchost", "/home/x/svchost", null, false), new("jogo", "/games/jogo", false, false), new("baixado", "/tmp/x/baixado", false, false), new("chrome", "/apps/chrome", true, true)];
        var r = await Say("tem vírus no computador"); Assert.Contains("2 programas merecem um olhar: svchost, baixado", r.Speech); Assert.Contains("não prova que é vírus", r.Speech); Assert.DoesNotContain("jogo", r.Speech);
        _pc.Threats["/tmp/x/baixado"] = true; _pc.State = new("Windows Defender", false, 1); r = await Say("detecta programas nocivos"); Assert.Contains("antivírus está desligado", r.Speech); Assert.Contains("reconhece baixado como ameaça", r.Speech);
        await Say("procura vírus"); for (var i = 0; i < 100 && _told.Count == 0; i++) await Task.Delay(10); Assert.Equal(["A verificação de vírus terminou. Nenhuma ameaça encontrada."], _told);
    }

    [Theory]
    [InlineData("quais programas eu não uso", "programs.review")] [InlineData("mostra os programas que mais ocupam espaço", "programs.review")] [InlineData("apaga os arquivos temporários", "system.cleanup")] [InlineData("limpa o cache", "system.cleanup")] [InlineData("limpa a tela", "ui.clear")] [InlineData("desinstala o cérebro", "brain.remove")]
    [InlineData("quem está usando a memória", "system.processes")] [InlineData("meu computador está seguro", "system.security")] [InlineData("desinstala o Chrome", "programs.uninstall")]
    public void UnderstandsTheObvious(string said, string? tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);
}
