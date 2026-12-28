using Aura.Core.Tools;
using Aura.Core.Tuning;

namespace Aura.Core.Tests;

public sealed class TuningTests
{
    private sealed class Pc : IPcSettings
    {
        public readonly Dictionary<string, string> Now = new() { ["theme"] = "light", ["refresh"] = "60", ["power"] = "balanced", ["game.mode"] = "on", ["game.recording"] = "on", ["mouse.acceleration"] = "on", ["mouse.speed"] = "10", ["screen.off"] = "10", ["transparency"] = "on" };
        public string? Refuses; public int Kept = 60;
        public string? Read(string item) => Now.GetValueOrDefault(item);
        public void Write(string item, string value) { if (item == Refuses) throw new PcSettingException("não tem"); Now[item] = value; if (item == "refresh") Kept = int.Parse(value); }
        public IReadOnlyList<int> Rates() => [60, 120, 144];
        public void TryRate(int hertz) => Now["refresh"] = hertz.ToString();
    }
    private readonly Pc _pc = new(); private string? _saved; private readonly List<string> _told = [];
    private ToolExecutor Tools(double wait = 30) => new(new PcTuning(_pc, () => _saved, v => _saved = v, _told.Add, TimeSpan.FromSeconds(wait)).Create(), new PermissionPolicy(), new MemoryAudit());
    private static async Task<ToolResult> Run(ToolExecutor t, string tool, params (string, object)[] a) => await t.RunAsync(new(tool, a.ToDictionary(x => x.Item1, x => x.Item2)), "pt", (p, _) => { Asked = p.Question; return Task.FromResult(Yes); }, default);
    private static string? Asked; private static bool Yes = true;

    [Fact]
    public async Task ChangesAndPutsBackWhatWasThereFirst()
    {
        var t = Tools(); Assert.Contains("Antes era claro", (await Run(t, "pc.set", ("item", "theme"), ("value", "dark"))).Speech); Assert.Equal("dark", _pc.Now["theme"]);
        await Run(t, "pc.number", ("item", "mouse.speed"), ("number", 12d)); await Run(t, "pc.number", ("item", "mouse.speed"), ("number", 15d));
        Assert.True((await Run(Tools(), "pc.undo")).Ok); Assert.Equal(("light", "10"), (_pc.Now["theme"], _pc.Now["mouse.speed"])); Assert.Null(_saved);            // outra vez aberta, ainda sabe
        Assert.Contains("Não há ajuste", (await Run(t, "pc.undo")).Speech);
    }

    [Theory]
    [InlineData("mouse.speed", "99")] [InlineData("theme", "azul")] [InlineData("refresh", "240")] [InlineData("screen.off", "-1")] [InlineData("sleep", "30")]
    public async Task RefusesWhatDoesNotFit(string item, string value) { var before = _pc.Now.ToArray(); Assert.False((await (double.TryParse(value, out var n) ? Run(Tools(), "pc.number", ("item", item), ("number", n)) : Run(Tools(), "pc.set", ("item", item), ("value", value)))).Ok); Assert.Equal(before, _pc.Now.ToArray()); Assert.Null(_saved); }

    [Fact]
    public async Task ItemOutsideTheListNeverReachesWindows() { Assert.False((await Run(Tools(), "pc.set", ("item", "HKLM\\Software"), ("value", "on"))).Ok); Assert.Null(_saved); }

    [Fact]
    public async Task NewRateGoesBackAloneWithoutAnAnswer()
    {
        var t = Tools(0.6); await Run(t, "pc.number", ("item", "refresh"), ("number", 999d)); Assert.Equal("144", _pc.Now["refresh"]);
        for (var i = 0; i < 100 && _told.Count == 0; i++) await Task.Delay(20); Assert.Equal(("60", 60), (_pc.Now["refresh"], _pc.Kept)); Assert.Single(_told); Assert.False((await Run(t, "pc.keep")).Ok);
    }

    [Fact]
    public async Task NewRateStaysWhenThePersonSaysSo()
    {
        var t = Tools(); await Run(t, "pc.number", ("item", "refresh"), ("number", 143d)); Assert.Equal(60, _pc.Kept); Assert.True((await Run(t, "pc.keep")).Ok); Assert.Equal(144, _pc.Kept);
        await Run(t, "pc.undo"); Assert.Equal(60, _pc.Kept);
    }

    [Fact]
    public async Task PresetAsksFirstSkipsWhatIsReadyAndSaysWhatFailed()
    {
        _pc.Refuses = "power"; var t = Tools(); Yes = false; await Run(t, "pc.preset", ("kind", "gaming")); Assert.Contains("4 ajustes", Asked); Assert.DoesNotContain("modo de jogo", Asked); Assert.Equal("on", _pc.Now["mouse.acceleration"]);
        Yes = true; var done = await Run(t, "pc.preset", ("kind", "gaming")); Assert.Contains("plano de energia", done.Speech); Assert.Equal(("off", "144", "balanced"), (_pc.Now["mouse.acceleration"], _pc.Now["refresh"], _pc.Now["power"]));
        await Run(t, "pc.undo"); Assert.Equal(("on", "60"), (_pc.Now["mouse.acceleration"], _pc.Now["refresh"]));
    }

    [Theory]
    [InlineData("ativa o modo escuro", "pc.set")] [InlineData("coloca o monitor em 144 hertz", "pc.number")] [InlineData("configura o Windows para jogar", "pc.preset")] [InlineData("volta o Windows como era", "pc.undo")] [InlineData("pode manter", "pc.keep")]
    [InlineData("está escuro aqui fora", null)] [InlineData("deixa a ata em cento e quarenta e quatro palavras", null)] [InlineData("mantém o projeto no prazo", null)]
    public void HearsTuningRequests(string said, string? tool) { var call = new Aura.Core.Intents.IntentRouter().Interpret(said, "pt"); if (tool is null) Assert.False(call?.Tool.StartsWith("pc.", StringComparison.Ordinal) ?? false); else Assert.Equal(tool, call?.Tool); }
}
