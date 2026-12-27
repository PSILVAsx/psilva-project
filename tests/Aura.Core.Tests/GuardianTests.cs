using Aura.Core.Display;
using Aura.Core.Guardian;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public class GuardianTests
{
    private sealed class FakeProbe : ISystemProbe
    {
        public SystemSnapshot Snapshot = new(DateTimeOffset.Now) { CpuPercent = 23, CpuTemperature = 52, GpuTemperature = 47, RamUsedGb = 14, RamTotalGb = 32, Volumes = [new("C:", 204, 465)] };
        public List<ProcessUsage> Processes = [new("chrome", 31, 4200, 3, true), new("jogo", 1, 2100, 40, true)]; public List<DiskHealth> Disks = [new("SSD", true) { LifePercent = 96 }]; public List<Incident> Incidents = [];
        public Task<SystemSnapshot> SnapshotAsync(CancellationToken c) => Task.FromResult(Snapshot);
        public Task<IReadOnlyList<ProcessUsage>> ProcessesAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<ProcessUsage>>(Processes);
        public Task<IReadOnlyList<DiskHealth>> DisksAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<DiskHealth>>(Disks);
        public Task<IReadOnlyList<Incident>> IncidentsAsync(TimeSpan w, CancellationToken c) => Task.FromResult<IReadOnlyList<Incident>>(Incidents);
    }
    private readonly FakeProbe _probe = new();
    private Task<ToolResult> Ask(string tool, string lang = "pt", Dictionary<string, object>? args = null) =>
        GuardianTools.Create(_probe).Single(t => t.Definition.Name == tool).ExecuteAsync(new(lang, args ?? []), default);

    [Fact]
    public async Task HealthyComputerHasNoFindings()
    {
        var r = await Ask("system.diagnose");
        Assert.Equal("Diagnóstico completo. Está tudo em ordem.", r.Speech);
    }

    [Fact]
    public async Task MissingSensorIsSaidAndNeverShownAsZero()
    {
        _probe.Snapshot = _probe.Snapshot with { CpuTemperature = null }; _probe.Disks = [new("SSD", null)];
        var t = await Ask("system.temperature");
        Assert.Contains("PawnIO", t.Speech); Assert.DoesNotContain(" 0 ", t.Panel!.Blocks.OfType<RowsBlock>().Single().Items[0].Value);
        Assert.Contains("Não consegui ler temperatura do processador e saúde dos discos", (await Ask("system.diagnose")).Speech);
        _probe.Snapshot = new(DateTimeOffset.Now);
        Assert.False((await Ask("system.temperature")).Ok); Assert.False((await Ask("system.overview")).Ok);
    }

    [Fact]
    public async Task DiagnosisPutsTheWorstFirstWithEvidence()
    {
        _probe.Snapshot = _probe.Snapshot with { CpuTemperature = 85, RamUsedGb = 31 };
        _probe.Incidents = [new(IncidentKind.AppCrash, "Application Error", 1000, "jogo.exe", 1, DateTimeOffset.Now), new(IncidentKind.DiskError, "disk", 7, "Disk 1", 2, DateTimeOffset.Now)];
        var found = Diagnosis.Analyze("pt", _probe.Snapshot, _probe.Processes, _probe.Disks, _probe.Incidents);
        Assert.Equal(["Memória quase cheia", "Erro de leitura ou gravação em disco", "Processador quente"], found.Select(f => f.Title));   // uma queda isolada de programa não é achado
        Assert.Contains("chrome ocupa 4,1 GB", found[0].Evidence); Assert.All(found, f => Assert.NotEmpty(f.Advice));
    }

    [Fact]
    public async Task WorryingNumbersPointToTheCulprit()
    {
        Assert.Empty((await Ask("system.overview")).Leads); Assert.Empty((await Ask("system.disks")).Leads);
        _probe.Snapshot = _probe.Snapshot with { RamUsedGb = 31, Volumes = [new("C:", 10, 465)] }; var leads = (await Ask("system.overview")).Leads;
        Assert.Equal(["system.processes", "programs.review"], leads.Select(l => l.Tool)); Assert.Equal("memory", leads[0].Arguments["sort"]); Assert.All(leads, l => Assert.Contains(l.Tool, Aura.Core.Assistant.Finding.Sources));
        _probe.Snapshot = _probe.Snapshot with { RamUsedGb = 10, CpuTemperature = 91 }; Assert.Equal("cpu", (await Ask("system.temperature")).Leads.Single().Arguments["sort"]);
    }

    [Theory]
    [InlineData(81.9, null)] [InlineData(82.0, "warn")] [InlineData(90.0, "critical")] [InlineData(null, null)]
    public void GradesAtTheLimits(double? value, string? level) => Assert.Equal(level, Diagnosis.Grade(value, Diagnosis.CpuWarn, Diagnosis.CpuCritical));

    [Fact]
    public async Task SortsProcessesAndAnswersInEnglish()
    {
        Assert.StartsWith("Quem mais usa memória é chrome, com 4,1 gigabytes", (await Ask("system.processes")).Speech);
        Assert.StartsWith("jogo uses the most processor, at 40 percent", (await Ask("system.processes", "en", new() { ["sort"] = "cpu" })).Speech);
        Assert.StartsWith("You have 204 gigabytes free on C.", (await Ask("system.disks", "en")).Speech);
    }

    [Fact]
    public async Task EveryPanelWithMeasuredDataStatesSourceAndTime()
    {
        _probe.Incidents = [new(IncidentKind.BlueScreen, "BugCheck", 1001, "", 1, DateTimeOffset.Now)];
        foreach (var tool in GuardianTools.Create(_probe))
        {
            var r = await tool.ExecuteAsync(new("pt", new Dictionary<string, object>()), default);
            Assert.NotNull(r.Panel?.Source); Assert.NotNull(r.Panel!.Updated); Assert.Equal(Risk.ReadOnly, tool.Definition.Risk);
        }
    }
}
