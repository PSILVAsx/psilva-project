using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class DesktopToolTests : IDisposable
{
    // ---- Windows de mentira
    private sealed class FakeVolume : IVolumeControl { public VolumeState State = new(50, false); public VolumeState Read() => State; public void Set(int p) => State = State with { Percent = p }; public void Mute(bool on) => State = State with { Muted = on }; }
    private sealed class FakeMedia(MediaState? state) : IMediaControl { public List<MediaAction> Did { get; } = []; public Task<MediaState?> ReadAsync(CancellationToken c) => Task.FromResult(state); public Task<bool> DoAsync(MediaAction a, CancellationToken c) { Did.Add(a); return Task.FromResult(true); } }
    private sealed class FakePrograms(params string[] names) : IProgramCatalog { public List<string> Opened { get; } = []; public Task<IReadOnlyList<ProgramEntry>> ListAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<ProgramEntry>>([.. names.Select(n => new ProgramEntry(n, "id:" + n))]); public void Open(ProgramEntry p) => Opened.Add(p.Name); }
    private sealed class FakeWindows(params WindowEntry[] list) : IWindowControl { public List<string> Did { get; } = []; public IReadOnlyList<WindowEntry> List() => list; public bool Do(WindowEntry w, WindowAction a) { Did.Add($"{a} {w.Handle}"); return true; } public void MinimizeAll() => Did.Add("all"); }
    private sealed class FakeOpener : IOpener { public List<string> Did { get; } = []; public void OpenFile(string p) => Did.Add("file " + Path.GetFileName(p)); public void OpenFolder(string p) => Did.Add("folder " + Path.GetFileName(p)); public void Reveal(string p) => Did.Add("reveal " + Path.GetFileName(p)); public void OpenSettings(string p) => Did.Add("settings " + p); }
    private sealed class FakePackages : IPackageManager
    {
        public bool Available { get; init; } = true; public string? Searched; public List<string> Installed { get; } = []; public PackageDetails? Details = new("VLC media player", "VideoLAN.VLC", "3.0.21", "VideoLAN", "get.videolan.org"); public bool Has; public bool Works = true;
        public PackageSummary[] Results = [new("VLC media player", "VideoLAN.VLC"), new("VLC Skins", "Alguem.Skins")];
        public Task<IReadOnlyList<PackageSummary>> SearchAsync(string n, CancellationToken c) { Searched = n; return Task.FromResult<IReadOnlyList<PackageSummary>>(Results); }
        public Task<PackageDetails?> DescribeAsync(string id, CancellationToken c) => Task.FromResult(Details); public Task<bool> IsInstalledAsync(string id, CancellationToken c) => Task.FromResult(Has);
        public Task<bool> InstallAsync(string id, CancellationToken c) { Installed.Add(id); return Task.FromResult(Works); }
    }
    private sealed class Clock(DateTime local) : TimeProvider { public DateTime Local = local; public override DateTimeOffset GetUtcNow() => new(Local, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }

    private readonly MemoryAudit _audit = new(); private readonly Clock _clock = new(new(2026, 12, 24, 15, 0, 0)); private readonly string _home = Directory.CreateTempSubdirectory("aura-").FullName;
    private readonly List<Proposal> _asked = []; private bool _answer = true;
    public void Dispose() => Directory.Delete(_home, true);

    private Task<ToolResult> Run(IEnumerable<ITool> tools, string tool, params (string, object)[] arguments) =>
        new ToolExecutor(tools, new PermissionPolicy(), _audit).RunAsync(new(tool, arguments.ToDictionary(a => a.Item1, a => a.Item2)), "pt", (p, _) => { _asked.Add(p); return Task.FromResult(_answer); }, default);

    [Theory]
    [InlineData("volume.change", "by", 10, 60)] [InlineData("volume.change", "by", 100, 100)] [InlineData("volume.change", "by", -100, 0)] [InlineData("volume.set", "percent", 35, 35)]
    public async Task VolumeStaysWithinLimits(string tool, string argument, int value, int expected)
    {
        var volume = new FakeVolume(); var r = await Run(DesktopTools.Sound(volume), tool, (argument, value));
        Assert.True(r.Ok); Assert.Equal(expected, volume.State.Percent); Assert.Equal("volume", r.Panel!.Id);
    }

    [Fact]
    public async Task SaysWhenThereIsNoSoundDevice()
    {
        var r = await Run(DesktopTools.Sound(new NoVolume()), "volume.change", ("by", 10)); Assert.False(r.Ok); Assert.Contains("aparelho de som", r.Speech);
    }
    private sealed class NoVolume : IVolumeControl { public VolumeState Read() => throw new NoSoundDeviceException(); public void Set(int p) => throw new NoSoundDeviceException(); public void Mute(bool on) => throw new NoSoundDeviceException(); }

    [Fact]
    public async Task RaisingTheVolumeAlsoUnmutes()
    {
        var volume = new FakeVolume { State = new(20, true) }; await Run(DesktopTools.Sound(volume), "volume.change", ("by", 10));
        Assert.Equal(new(30, false), volume.State);
    }

    [Fact]
    public async Task PauseDoesNotStartSomethingAlreadyPaused()
    {
        var paused = new FakeMedia(new(false, "Aquarela", "Toquinho")); await Run(DesktopTools.Media(paused), "media.pause"); Assert.Empty(paused.Did);
        var playing = new FakeMedia(new(true, "Aquarela", "Toquinho")); var r = await Run(DesktopTools.Media(playing), "media.pause"); Assert.Equal([MediaAction.Pause], playing.Did); Assert.Equal("", r.Speech); Assert.True(r.Chime);
        Assert.False((await Run(DesktopTools.Media(new FakeMedia(null)), "media.pause")).Ok);
        Assert.Equal("Aquarela, Toquinho.", (await Run(DesktopTools.Media(playing), "media.now")).Speech);
    }

    [Theory]
    [InlineData("chrome", "Google Chrome")] [InlineData("espotifai", "Spotify")] [InlineData("discorde", "Discord")] [InlineData("minicraft", "Minecraft")] [InlineData("bloco de notas", "Bloco de Notas")]
    [InlineData("fotosshop", "Adobe Photoshop 2025")] [InlineData("visual estudio code", "Visual Studio Code")] [InlineData("leg off legends", "League of Legends")]
    public async Task OpensTheProgramEvenWhenTheNameIsHeardWrong(string said, string expected)
    {
        var programs = new FakePrograms("Google Chrome", "Spotify", "Discord", "Minecraft", "Bloco de Notas", "Adobe Photoshop 2025", "Visual Studio Code", "Visual Studio 2022", "League of Legends", "Microsoft Teams", "PowerToys", "Lixeira");
        var r = await Run(DesktopTools.Programs(programs, new(_clock)), "programs.open", ("name", said)); Assert.True(r.Ok, r.Speech); Assert.Equal([expected], programs.Opened);
    }

    [Theory]
    [InlineData("microsoft edge")] [InlineData("powerpoint")] [InlineData("cmd exe del tudo")] [InlineData("microsoft")]
    public async Task NeverOpensSomethingElseInstead(string said)
    {
        var programs = new FakePrograms("Microsoft Teams", "PowerToys", "Google Chrome"); var r = await Run(DesktopTools.Programs(programs, new(_clock)), "programs.open", ("name", said));
        Assert.False(r.Ok); Assert.Empty(programs.Opened);
    }

    [Fact]
    public async Task AsksWhichWhenTwoAreTooSimilarThenOpensThePick()
    {
        var programs = new FakePrograms("Visual Studio 2022", "Visual Studio 2019", "Paint"); var tools = DesktopTools.Programs(programs, new(_clock)).ToList();
        var r = await Run(tools, "programs.open", ("name", "visual studio")); Assert.Empty(programs.Opened); Assert.Equal("choices", r.Panel!.Id);
        await Run(tools, "list.open", ("item", 2)); Assert.Single(programs.Opened);
        _clock.Local += TimeSpan.FromMinutes(11); Assert.False((await Run(tools, "list.open", ("item", 1))).Ok);          // lista velha não vale mais
    }

    [Fact]
    public async Task BrowserIsAKindOfProgramNotAName()
    {
        var programs = new FakePrograms("Microsoft Edge", "Mozilla Firefox", "Paint"); Assert.True((await Run(DesktopTools.Programs(programs, new(_clock)), "programs.open", ("name", "navegador"))).Ok); Assert.Equal(["Mozilla Firefox"], programs.Opened);
        var windows = new FakeWindows(new(1, "Desenho - Paint", "Paint"), new(2, "Notícias - Microsoft Edge", "Microsoft Edge"), new(3, "E-mail - Google Chrome", "Google Chrome"));
        var p = await DesktopTools.Windows(windows).Single(t => t.Definition.Name == "windows.close").PrepareAsync(new("pt", new Dictionary<string, object> { ["name"] = "navegador" }), default); Assert.Equal("Fechar Microsoft Edge?", p.Proposal!.Question);
    }

    [Fact]
    public async Task ClosingAlwaysAsksAndClosesOnlyWhatWasConfirmed()
    {
        var windows = new FakeWindows(new(1, "Notícias - Google Chrome", "Google Chrome"), new(2, "gastos.xlsx - Excel", "Microsoft Excel"), new(3, "E-mail - Google Chrome", "Google Chrome")); var tools = DesktopTools.Windows(windows).ToList();
        _answer = false; await Run(tools, "windows.close", ("name", "chrome")); Assert.Empty(windows.Did); Assert.Contains("2 janelas de Google Chrome", _asked.Single().Question);
        _answer = true; await Run(tools, "windows.close", ("name", "chrome")); Assert.Equal(["Close 1", "Close 3"], windows.Did);
        Assert.False((await Run(tools, "windows.close", ("name", "spotify"))).Ok); Assert.Equal(2, _asked.Count);           // não pergunta sobre o que não existe
        await Run(tools, "windows.minimize"); Assert.Equal("Minimize 1", windows.Did[^1]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => tools.Single(t => t.Definition.Name == "windows.close").ExecuteAsync(new("pt", new Dictionary<string, object>()), default));
    }

    [Fact]
    public async Task InstallReadsNamePublisherAndOriginBeforeAsking()
    {
        var packages = new FakePackages(); _answer = false;
        await Run([InstallTools.Create(packages)], "programs.install", ("name", "velice")); Assert.Equal("VLC", packages.Searched); Assert.Empty(packages.Installed);
        var asked = _asked.Single(); foreach (var part in new[] { "VLC media player", "VideoLAN", "WinGet", "get.videolan.org" }) Assert.Contains(part, asked.Question);
        Assert.Contains("VideoLAN.VLC", new PanelMessage(asked.Panel!).ToJson()); Assert.NotNull(asked.Started);
        _answer = true; var r = await Run([InstallTools.Create(packages)], "programs.install", ("name", "vlc")); Assert.Equal(["VideoLAN.VLC"], packages.Installed); Assert.Contains("instalado", r.Speech);
    }

    [Fact]
    public async Task InstallRefusesWithoutAskingWhenSomethingIsMissing()
    {
        async Task Refuses(FakePackages p, string name = "vlc") { await Run([InstallTools.Create(p)], "programs.install", ("name", name)); Assert.Empty(p.Installed); Assert.Empty(_asked); }
        await Refuses(new() { Available = false }); await Refuses(new() { Results = [] }); await Refuses(new() { Results = [new("Outra Coisa", "Outra.Coisa")] }); await Refuses(new() { Has = true });
        await Refuses(new() { Details = null }); await Refuses(new() { Details = new("VLC", "VideoLAN.VLC", "3", null, "x.org") }); await Refuses(new() { Details = new("VLC", "VideoLAN.VLC", "3", "VideoLAN", null) });
        var failing = new FakePackages { Works = false }; Assert.False((await Run([InstallTools.Create(failing)], "programs.install", ("name", "vlc"))).Ok);
    }

    private FileFinder Files(params (string Path, int DaysAgo)[] files)
    {
        foreach (var (path, days) in files)
        {
            var full = Path.Combine(_home, path.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllText(full, "x"); File.SetLastWriteTime(full, _clock.Local.AddDays(-days));
        }
        return new([_home], _clock);
    }
    private static string[] Names(IEnumerable<FoundFile> f) => [.. f.Select(x => Path.GetFileName(x.Path))];

    [Fact]
    public void FindsFilesByNameKindAndTime()
    {
        var finder = Files(("Documentos/Orçamento_2026-final.xlsx", 3), ("Documentos/orcamento antigo.xlsx", 400), ("Documentos/orçamento.docx", 1), ("Fotos/praia.jpg", 1), ("Fotos/festa.png", 0), ("node_modules/orcamento.xlsx", 0), ("Contrato de Aluguel.pdf", 40), ("ManualDaPlaca.pdf", 90));
        Assert.Equal(["Orçamento_2026-final.xlsx", "orcamento antigo.xlsx"], Names(finder.Find(new("orçamento", "sheet", null), 8, default)));
        Assert.Equal(["praia.jpg"], Names(finder.Find(new(null, "image", "yesterday"), 8, default)));
        Assert.Equal(["festa.png", "praia.jpg"], Names(finder.Find(new(null, "image", "recent"), 8, default)));
        Assert.Equal(["Contrato de Aluguel.pdf"], Names(finder.Find(new("contrato aluguel", null, null), 8, default)));
        Assert.Equal(["ManualDaPlaca.pdf"], Names(finder.Find(new("manual da placa", "pdf", null), 8, default)));
        Assert.Equal(["Documentos"], Names(finder.Find(new("documentos", "folder", null), 8, default)));
        Assert.Empty(finder.Find(new("inexistente", null, null), 8, default));
    }

    [Fact]
    public void WeeksAndMonthsFollowTheCalendar()       // 24/12/2026 é quinta-feira
    {
        var finder = new FileFinder([], _clock);
        Assert.Equal((new(2026, 12, 21), DateTime.MaxValue), finder.Range("week")); Assert.Equal((new DateTime(2026, 12, 14), new DateTime(2026, 12, 21)), finder.Range("lastweek"));
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)), finder.Range("lastmonth")); Assert.Equal((DateTime.MinValue, new DateTime(2025, 12, 24)), finder.Range("old"));
        _clock.Local = new(2026, 12, 27); Assert.Equal(new DateTime(2026, 12, 21), finder.Range("week").From);               // domingo ainda é da mesma semana
    }

    [Theory]
    [InlineData("gastos.xlsx", "file gastos.xlsx")] [InlineData("gastos.exe", "reveal gastos.exe")] [InlineData("gastos.bat", "reveal gastos.bat")] [InlineData("gastos.docm", "reveal gastos.docm")] [InlineData("gastos.pdf.lnk", "reveal gastos.pdf.lnk")] [InlineData("gastos.html", "reveal gastos.html")]
    public async Task OnlyOpensFilesThatCannotRunAnything(string file, string expected)
    {
        var opener = new FakeOpener(); var choices = new Choices(_clock); var tools = FileTools.Create(Files((file, 0)), [new(_home, "Documentos", "Documents", "documentos|documents")], opener, choices, _clock).Concat(DesktopTools.Programs(new FakePrograms(), choices)).ToList();
        var r = await Run(tools, "files.find", ("name", "gastos")); Assert.Contains("Documentos", r.Speech); Assert.Contains("hoje", r.Speech); Assert.Empty(opener.Did);
        await Run(tools, "list.open", ("item", 1)); Assert.Equal([expected], opener.Did);
        await Run(tools, "folders.open", ("name", "documentos")); Assert.Equal("folder " + Path.GetFileName(_home), opener.Did[^1]);
    }

    [Fact]
    public void ReadsTheWinGetTableInAnyLanguage()
    {
        const string table = "   - \r   \\ \r                                   \rNome                Id                   Versão  Correspondência Origem\n--------------------------------------------------------------\nVLC media player    VideoLAN.VLC         3.0.21  Moniker: vlc    winget\nVLC UWP             XPDM1ZW6815MQM       Unknown                 msstore\nNome muito compri…  Editora.IdCortadoNo… 1.0                     winget\nMau                 a&calc.exe           1.0                     winget\n";
        Assert.Equal([new("VLC media player", "VideoLAN.VLC"), new("VLC UWP", "XPDM1ZW6815MQM")], WinGetOutput.Table(table));
        Assert.Empty(WinGetOutput.Table("Nenhum pacote encontrado para os critérios de entrada."));
    }

    [Fact]
    public void ReadsPublisherAndInstallerHost()
    {
        const string show = "Encontrado VLC media player [VideoLAN.VLC]\nVersão: 3.0.21\nEditor: VideoLAN\nURL do Editor: https://www.videolan.org/\nDescrição:\n  Um tocador livre: toca tudo.\n  Veja https://exemplo.org\nPágina Inicial: https://www.videolan.org/vlc/\nInstalador:\n  Tipo de Instalador: wix\n  URL do Instalador: https://get.videolan.org/vlc/3.0.21/win64/vlc-3.0.21-win64.msi\n  SHA256 do Instalador: abc\n";
        Assert.Equal(new("VLC media player", "VideoLAN.VLC", "3.0.21", "VideoLAN", "get.videolan.org"), WinGetOutput.Details(show, "VideoLAN.VLC"));
        Assert.Null(WinGetOutput.Details(show, "Outro.Pacote")); Assert.Null(WinGetOutput.Details("Nenhum pacote", "VideoLAN.VLC"));
    }

    [Theory]
    [InlineData("VideoLAN.VLC", true)] [InlineData("Notepad++.Notepad++", true)] [InlineData("--override", false)] [InlineData("a b", false)] [InlineData("a;calc", false)] [InlineData("", false)]
    public void PackageIdMustHaveTheOfficialShape(string id, bool ok) => Assert.Equal(ok, WinGetOutput.IsId(id));

    [Fact]
    public async Task AFileTypeSaidAsANameIsStillAType()
    {
        var choices = new Choices(_clock); var tools = FileTools.Create(Files(("praia.jpg", 0), ("gastos.xlsx", 0), ("foto do time.docx", 0)), [], new FakeOpener(), choices, _clock).Concat([]).ToArray();
        var photos = (await Run(tools, "files.find", ("name", "Fotos"))).Speech; Assert.Contains("praia", photos);
        var team = (await Run(tools, "files.find", ("name", "foto do time"))).Speech; Assert.Contains("foto do time", team);
    }
}
