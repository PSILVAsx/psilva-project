using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class MemoryAudit : IAuditLog { public List<AuditEntry> Entries { get; } = []; public void Write(AuditEntry e) { lock (Entries) Entries.Add(e); } }

public class ExecutorTests
{
    private readonly MemoryAudit _audit = new();
    private bool _ran;
    private static Task<bool> Yes(Proposal q, CancellationToken c) => Task.FromResult(true);
    private static Task<bool> No(Proposal q, CancellationToken c) => Task.FromResult(false);
    private static Task<bool> MustNotAsk(Proposal q, CancellationToken c) => throw new InvalidOperationException("não devia perguntar");

    private ToolExecutor With(Risk risk, Func<ToolContext, CancellationToken, Task<ToolResult>>? run = null, TimeSpan? timeout = null) =>
        new([new DelegateTool(new("t", "teste", risk)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(5),
            Parameters = [new("n", "número", ParameterKind.Number) { Min = 0, Max = 10 }, new("modo", "modo") { Allowed = ["a", "b"] }],
        }, run ?? ((_, _) => { _ran = true; return Task.FromResult(new ToolResult(true, "feito")); }))], new PermissionPolicy(), _audit);

    [Fact]
    public async Task UnknownToolIsRefused()
    {
        var r = await With(Risk.ReadOnly).RunAsync(new("rm -rf"), "pt", MustNotAsk, default);
        Assert.False(r.Ok); Assert.Equal("unknown-tool", _audit.Entries.Single().Outcome);
    }

    [Theory]
    [InlineData("n", 11)] [InlineData("n", -1)] [InlineData("n", "3")] [InlineData("modo", "c")] [InlineData("comando", "del *")]
    public async Task InvalidOrInventedArgumentsNeverReachTheTool(string name, object value)
    {
        var r = await With(Risk.ReadOnly).RunAsync(new("t", new Dictionary<string, object> { [name] = value }), "pt", MustNotAsk, default);
        Assert.False(r.Ok); Assert.False(_ran); Assert.StartsWith("invalid", _audit.Entries.Single().Outcome);
    }

    [Theory]
    [InlineData(Risk.ReadOnly, CallOrigin.Voice, Permission.Allow)]
    [InlineData(Risk.Reversible, CallOrigin.LanguageModel, Permission.Allow)]
    [InlineData(Risk.Reversible, CallOrigin.Proactive, Permission.Deny)]
    [InlineData(Risk.Sensitive, CallOrigin.Voice, Permission.ConfirmByVoice)]
    [InlineData(Risk.Sensitive, CallOrigin.LanguageModel, Permission.ConfirmByVoice)]
    [InlineData(Risk.Sensitive, CallOrigin.Proactive, Permission.Deny)]
    [InlineData(Risk.Forbidden, CallOrigin.Voice, Permission.Deny)]
    public void PermissionTable(Risk risk, CallOrigin origin, Permission expected) =>
        Assert.Equal(expected, new PermissionPolicy().Evaluate(new("x", "x", risk), origin));

    [Fact]
    public async Task SensitiveRunsOnlyWithAClearYes()
    {
        await With(Risk.Sensitive).RunAsync(new("t"), "pt", No, default); Assert.False(_ran);
        await With(Risk.Sensitive).RunAsync(new("t"), "pt", Yes, default); Assert.True(_ran);
        Assert.Equal(["prepared", "not-confirmed", "prepared", "ok"], _audit.Entries.Select(e => e.Outcome));
    }

    [Fact]
    public async Task ForbiddenIsRefusedWithoutEvenAsking()
    {
        var r = await With(Risk.Forbidden).RunAsync(new("t"), "pt", MustNotAsk, default);
        Assert.False(r.Ok); Assert.False(_ran);
    }

    [Fact]
    public async Task ToolThatIgnoresCancellationStillTimesOut()
    {
        var r = await With(Risk.ReadOnly, async (_, _) => { await Task.Delay(5000, CancellationToken.None); return new(true, ""); }, TimeSpan.FromMilliseconds(80)).RunAsync(new("t"), "pt", MustNotAsk, default);
        Assert.False(r.Ok); Assert.Equal("timeout", _audit.Entries.Single().Outcome);
    }

    [Fact]
    public async Task FailureIsReportedWithoutLeakingTheMessage()
    {
        var r = await With(Risk.ReadOnly, (_, _) => throw new IOException(@"C:\segredo")).RunAsync(new("t"), "pt", MustNotAsk, default);
        Assert.False(r.Ok); Assert.DoesNotContain("segredo", r.Speech); Assert.Contains("IOException", _audit.Entries.Single().Outcome);
    }

    [Fact]
    public async Task UserCancellationIsRecorded()
    {
        using var stop = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => With(Risk.ReadOnly, async (_, c) => { await Task.Delay(5000, c); return new(true, ""); }).RunAsync(new("t"), "pt", MustNotAsk, stop.Token));
        Assert.Equal("cancelled", _audit.Entries.Single().Outcome);
    }

    [Fact]
    public void DatabaseKeepsVocabularyAndAuditAcrossRestarts()
    {
        var file = Path.Combine(Path.GetTempPath(), $"aura-{Guid.NewGuid():N}.db");
        try
        {
            using (var db = new AuraDatabase(file)) { db.Learn("raio x", "diagnostico completo"); db.Learn("raio x", "limpa a tela"); db.Write(new(DateTimeOffset.Now, "t", CallOrigin.Voice, "ok", 3)); }
            using (var db = new AuraDatabase(file)) { Assert.Equal("limpa a tela", db.All["raio x"]); Assert.Equal("t", db.RecentAudit(5).Single().Tool); Assert.True(db.Forget("raio x")); Assert.False(db.Forget("raio x")); }
        }
        finally { foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(file) + "*")) File.Delete(f); }
    }
}
