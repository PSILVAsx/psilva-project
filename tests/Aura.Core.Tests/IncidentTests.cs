using Aura.Core.Guardian;

namespace Aura.Core.Tests;

public class IncidentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private static RawEvent E(string provider, int id, int hoursAgo, params string[] data) => new(provider, id, Now.AddHours(-hoursAgo), data);

    [Fact]
    public void GroupsRepeatedCrashesByProgramAndKeepsTheLatest()
    {
        var found = IncidentClassifier.Group([E("Application Error", 1000, 5, "jogo.exe", "1.0"), E("Application Error", 1000, 1, "jogo.exe"), E("Application Error", 1000, 2, "outro.exe")]);
        Assert.Equal(2, found.Count);
        var game = found.Single(i => i.Subject == "jogo.exe");
        Assert.Equal((IncidentKind.AppCrash, 2, Now.AddHours(-1)), (game.Kind, game.Count, game.Last));
    }

    [Fact]
    public void IgnoresOrdinaryEvents() =>
        Assert.Empty(IncidentClassifier.Group([E("Service Control Manager", 7036, 1, "Spooler"), E("Microsoft-Windows-WindowsUpdateClient", 19, 1), E("Desconhecido", 41, 1)]));

    [Fact]
    public void HarmlessDriverNoticeIsNotAnAlarm()
    {
        Assert.Empty(IncidentClassifier.Group([E("Service Control Manager", 7026, 1, "\r\ndam")]));
        Assert.Equal("vgk", IncidentClassifier.Group([E("Service Control Manager", 7026, 1, "\r\ndam\r\nvgk")]).Single().Subject);
    }

    [Fact]
    public void SameNumberFromDifferentSourcesIsNotConfused()
    {
        // 1001 só é tela azul quando vem do relator de erros do sistema.
        Assert.Empty(IncidentClassifier.Group([E("Windows Error Reporting", 1001, 1)]));
        Assert.Equal(IncidentKind.BlueScreen, IncidentClassifier.Group([E("Microsoft-Windows-WER-SystemErrorReporting", 1001, 1)]).Single().Kind);
    }

    [Theory]
    [InlineData("System", "Kernel-Power", "Application Error")][InlineData("Application", "Application Error", "Kernel-Power")]
    public void EachLogIsAskedOnlyForItsOwnSources(string log, string present, string absent)
    {
        var q = IncidentClassifier.Query(log, TimeSpan.FromDays(7));
        Assert.Contains(present, q); Assert.DoesNotContain(absent, q); Assert.Contains("604800000", q);
        Assert.Equal(q.Count(c => c == '('), q.Count(c => c == ')'));
    }
}

public class OnDemandTests
{
    private sealed class Heavy : IDisposable { public bool Disposed; public void Dispose() => Disposed = true; }

    [Fact]
    public async Task LoadsOnFirstUseAndReleasesWhenIdle()
    {
        var made = new List<Heavy>();
        using var r = new OnDemand<Heavy>(() => { made.Add(new()); return made[^1]; }, TimeSpan.FromMilliseconds(80));
        Assert.Empty(made);
        await r.UseAsync(_ => 1, default); await r.UseAsync(_ => 1, default);
        Assert.Single(made); Assert.True(r.IsLoaded);
        for (var i = 0; i < 100 && r.IsLoaded; i++) await Task.Delay(20);
        Assert.False(r.IsLoaded); Assert.True(made[0].Disposed);
        await r.UseAsync(_ => 1, default); Assert.Equal(2, made.Count);
    }
}
