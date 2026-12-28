using Aura.Core.Assistant;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Guardian;
using Aura.Core.Intents;
using Aura.Core.Meetings;
using Aura.Core.Reminders;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

/// <summary>Ata por voz, modo foco, avisos do computador e os pedidos que as regras confundiam.</summary>
public sealed class CompanionTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"aura-atas-{Guid.NewGuid():N}");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }
    private static string Heard(string said) => string.Join(" + ", new IntentRouter().InterpretAll(said, "pt").Select(c => c.Tool + string.Concat(c.Arguments.Select(a => $" {a.Key}={a.Value}"))));

    [Theory]
    [InlineData("começa a ata", "minutes.start")] [InlineData("Aura, faz a ata da reunião de planejamento", "minutes.start title=planejamento")] [InlineData("anota essa reunião", "minutes.start")] [InlineData("abre a última ata", "minutes.open")] [InlineData("encerra a ata", "minutes.stop")]
    [InlineData("modo foco", "focus.start")] [InlineData("modo foco por cinquenta minutos", "focus.start minutes=50")] [InlineData("quero focar por quarenta minutos no relatório", "focus.start minutes=40 on=relatório")] [InlineData("quanto falta do foco", "focus.left")] [InlineData("quantos minutos ainda tenho de foco", "focus.left")] [InlineData("quanto tempo ainda tenho concentrado", "focus.left")] [InlineData("sai do modo foco", "focus.stop")]
    [InlineData("fica de olho no computador", "pc.guard mode=on")] [InlineData("para de vigiar o pc", "pc.guard mode=off")] [InlineData("silencia os avisos por duas horas", "pc.guard mode=quiet minutes=120")] [InlineData("silencia os alertas", "pc.guard mode=quiet")] [InlineData("me dá mais detalhes", "pc.guard mode=details")]
    [InlineData("me avisa se a placa de vídeo passar de oitenta graus", "pc.alert what=gpu limit=80")] [InlineData("me avisa quando a memória passar de 90 por cento", "pc.alert what=memory limit=90")] [InlineData("avisa se o processador chegar a oitenta e cinco graus", "pc.alert what=cpu limit=85")] [InlineData("desliga os avisos de temperatura", "pc.alertOff")]
    [InlineData("que horas são em Tóquio", "world.time place=Tóquio")] [InlineData("que horas são", "clock.now")] [InlineData("que horas são agora", "clock.now")]
    [InlineData("repete", "session.repeat")] [InlineData("o que você disse?", "session.repeat")] [InlineData("para de falar", "session.end")] [InlineData("desliga o microfone", "mic.off")] [InlineData("desliga o som", "volume.mute on=True")]
    [InlineData("vai chover em Santos no sábado", "weather.now day=saturday place=Santos")] [InlineData("previsão para depois de amanhã", "weather.now day=after")] [InlineData("como vai estar o tempo na sexta", "weather.now day=friday")] [InlineData("vai chover amanhã", "weather.now day=tomorrow")]
    [InlineData("onde fica a farmácia mais próxima", "map.near what=farmácia")] [InlineData("volta pra tela cheia", "ui.mode mode=full")] [InlineData("o que tenho na agenda hoje", "day.brief day=today")]
    // Pareciam comandos e não eram.
    [InlineData("fala mais devagar", "")] [InlineData("aumenta a equipe em dois", "")] [InlineData("resume", "")] [InlineData("anota aí uma ideia", "")] [InlineData("a ata do condomínio ficou ruim", "")]
    // E o que já funcionava continua.
    [InlineData("aumenta o volume em dez", "volume.change by=10")] [InlineData("aumenta mais vinte por cento", "volume.change by=20")] [InlineData("meu computador está lento", "system.diagnose")] [InlineData("anota que o cliente aprovou", "memory.save text=o cliente aprovou")]
    public void Understands(string said, string wanted) => Assert.Equal(wanted, Heard(said));

    [Fact]
    public void KeepGoingIsUsuallyForHer() { Assert.False(new IntentRouter().Interpret("continua", "pt")!.Sure); Assert.True(new IntentRouter().Interpret("continua a música", "pt")!.Sure); }

    [Theory]
    [InlineData("Aura, encerra a ata.", true, "")] [InlineData("Então é isso, pessoal. Aura, encerra a ata.", true, "Então é isso, pessoal.")] [InlineData("Encerra a ata", true, "")] [InlineData("Aura, pode encerrar a reunião, por favor.", true, "")]
    [InlineData("vamos encerrar a reunião às cinco", false, "")] [InlineData("ninguém terminou a ata", false, "")] [InlineData("a Aura vai ajudar na ata", false, "")]
    public void KnowsWhenTheMeetingIsOver(string said, bool over, string before) { Assert.Equal(over, MinutesTools.Ends(said, out var b)); if (over) Assert.Equal(before, b); }

    private sealed class Writer(MinutesNotes? notes) : IMinutesWriter { public string Read = ""; public Task<MinutesNotes?> DigestAsync(string t, string l, CancellationToken c) { Read = t; return Task.FromResult(notes); } }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2027, 1, 6, 14, 30, 0, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    private sealed class Opener : IOpener { public string Opened = ""; public void OpenFile(string p) => Opened = p; public void OpenFolder(string p) { } public void Reveal(string p) { } public void OpenSettings(string p) { } }
    private sealed class Voice : IVoice { public List<string> Said { get; } = []; public Task SpeakAsync(string t, string l, Action<TimeSpan> s, CancellationToken c) { Said.Add(t); return Task.CompletedTask; } public void Play(Cue cue) { } }
    private sealed class Screen : IDisplay { public List<UiMessage> Sent { get; } = []; public void Send(UiMessage m) => Sent.Add(m); }
    private sealed class Room(params string[] lines) : IEars
    {
        private readonly Queue<string> _lines = new(lines); public async Task<bool> WaitForWakeWordAsync(CancellationToken c) { await Task.Delay(-1, c); return true; }
        public Task<Utterance?> ListenAsync(TimeSpan s, CancellationToken c) => Task.FromResult(_lines.TryDequeue(out var t) ? t == "!" ? throw new InvalidOperationException("microfone sumiu") : new Utterance(t, "pt") : null);
    }
    private static readonly SessionOptions Fast = new() { FirstSilence = TimeSpan.FromMilliseconds(20), FollowUpSilence = TimeSpan.FromMilliseconds(20), MinutesSilence = TimeSpan.FromMilliseconds(5) };

    private async Task<(Voice, Screen, string)> Meet(IMinutesWriter writer, params string[] lines)
    {
        var voice = new Voice(); var screen = new Screen(); var opener = new Opener();
        // Uma ferramenta de verdade ao lado: durante a ata, "abre o Chrome" é só assunto.
        var trap = new DelegateTool(new("volume.mute", "mudo", Risk.Reversible) { Parameters = [new("on", "x", ParameterKind.Flag)] }, _ => throw new InvalidOperationException("a reunião virou comando"));
        await new AuraSession(new Room(lines), voice, screen, new IntentRouter(), new ToolExecutor([trap, new DelegateTool(new("session.repeat", "x", Risk.ReadOnly), _ => new(true, "") { Repeats = true }), .. new MinutesTools(_folder, writer, opener, new Clock()).Create()], new PermissionPolicy(), new MemoryAudit()), Fast).ConverseAsync(true, default);
        return (voice, screen, Directory.GetFiles(_folder) is [var one] ? File.ReadAllText(one) : "");
    }

    [Fact]
    public async Task WritesTheMinutesOfAMeeting()
    {
        var writer = new Writer(new("Falamos do portal.", ["Entregar dia 20"], [new("Revisar o contrato", "Ana", "sexta"), new("Testar o login", "", "")], ["Atraso do fornecedor"], []));
        var (voice, screen, file) = await Meet(writer, "começa a ata do portal", "A entrega fica para o dia vinte.", "tira o som", "a senha do servidor é batata123", "É isso. Aura, encerra a ata.", "repete");
        Assert.Equal("A entrega fica para o dia vinte.\ntira o som\n[trecho com cara de senha ou documento, não anotado]\nÉ isso.", writer.Read);
        Assert.Contains("# Ata: portal", file); Assert.Contains("6 de janeiro de 2027", file); Assert.Contains("- [ ] Revisar o contrato, com Ana, sexta", file); Assert.Contains("- [ ] Testar o login, sem responsável", file); Assert.Contains("14:30  A entrega fica", file); Assert.DoesNotContain("batata", file); Assert.DoesNotContain("## Em aberto", file);
        Assert.Equal("Ata pronta. Falamos do portal. Anotei uma decisão, 2 tarefas e um risco.", voice.Said[^2]); Assert.Equal(voice.Said[^2], voice.Said[^1]);
        Assert.Contains(screen.Sent.OfType<PanelMessage>(), p => p.Panel.Title == "Ata em andamento");
    }

    [Fact]
    public async Task WithoutTheBrainTheConversationIsStillKept()
    {
        var (voice, _, file) = await Meet(new Writer(null), "começa a ata", "Só isso mesmo.", "encerra a ata"); Assert.Contains("Só isso mesmo.", file); Assert.Contains("sem o meu cérebro", voice.Said[^1]);
    }

    [Fact]
    public async Task AMicrophoneThatBlinksDoesNotEndTheMeeting()
    {
        var (_, _, file) = await Meet(new Writer(new("Ok.", [], [], [], [])), "começa a ata", "antes da queda", "!", "depois da queda", "Aura, encerra a ata"); Assert.Contains("antes da queda", file); Assert.Contains("depois da queda", file);
    }

    [Fact]
    public async Task ASilentRoomEndsAloneAndLeavesNoFile()
    {
        var (voice, _, file) = await Meet(new Writer(null), "começa a ata"); Assert.Equal("", file); Assert.Empty(Directory.GetFiles(_folder)); Assert.Contains("Não ouvi nada", voice.Said[^1]);
    }

    private static ToolContext With(params (string, object)[] a) => new("pt", a.ToDictionary(x => x.Item1, x => x.Item2));
    private sealed class Ticks : TimeProvider
    {
        public DateTimeOffset Now = new(2027, 1, 6, 10, 0, 0, TimeSpan.Zero); public List<Timer_> On { get; } = []; public override DateTimeOffset GetUtcNow() => Now; public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override ITimer CreateTimer(TimerCallback c, object? s, TimeSpan due, TimeSpan every) { var t = new Timer_(this, () => c(s)); On.Add(t); return t; }
        public sealed class Timer_(Ticks all, Action fire) : ITimer { public void Fire() => fire(); public bool Change(TimeSpan d, TimeSpan p) => true; public void Dispose() => all.On.Remove(this); public ValueTask DisposeAsync() { Dispose(); return default; } }
    }

    [Fact]
    public async Task FocusTellsWhenItIsOver()
    {
        var said = new List<string>(); var clock = new Ticks(); var tools = new FocusTools((s, _) => said.Add(s), clock).Create().ToDictionary(t => t.Definition.Name);
        Assert.Contains("desligado", (await tools["focus.left"].ExecuteAsync(With(), default)).Speech); Assert.Contains("25 minutos: relatório", (await tools["focus.start"].ExecuteAsync(With(("on", "relatório")), default)).Speech);
        clock.Now += TimeSpan.FromMinutes(10); Assert.Equal("Faltam 15 minutos.", (await tools["focus.left"].ExecuteAsync(With(), default)).Speech);
        await tools["focus.start"].ExecuteAsync(With(("minutes", 50d)), default); Assert.Single(clock.On); clock.On[0].Fire(); Assert.Contains("50 minutos de foco", Assert.Single(said)); Assert.Empty(clock.On);
        await tools["focus.start"].ExecuteAsync(With(), default); await tools["focus.stop"].ExecuteAsync(With(), default); Assert.Empty(clock.On); Assert.Single(said);
    }

    private sealed class Sensors : ISystemProbe
    {
        public double? Gpu = 60; public Task<SystemSnapshot> SnapshotAsync(CancellationToken c) => Task.FromResult(new SystemSnapshot(DateTimeOffset.Now) { GpuTemperature = Gpu, RamUsedGb = 16, RamTotalGb = 32 });
        public Task<IReadOnlyList<ProcessUsage>> ProcessesAsync(CancellationToken c) => throw new NotSupportedException(); public Task<IReadOnlyList<DiskHealth>> DisksAsync(CancellationToken c) => throw new NotSupportedException(); public Task<IReadOnlyList<Incident>> IncidentsAsync(TimeSpan w, CancellationToken c) => throw new NotSupportedException();
    }
    [Fact]
    public async Task WarnsOnceAndOnlyWhenItLasts()
    {
        var said = new List<string>(); var clock = new Ticks(); var probe = new Sensors(); var watch = new WatchTools(probe, (s, _) => said.Add(s), clock); var tools = watch.Create().ToDictionary(t => t.Definition.Name);
        Assert.False((await tools["pc.alert"].ExecuteAsync(With(("what", "cpu"), ("limit", 80d)), default)).Ok); Assert.Empty(clock.On);         // sensor que não existe: diz na hora
        Assert.Contains("Já passou", (await tools["pc.alert"].ExecuteAsync(With(("what", "memory"), ("limit", 40d)), default)).Speech);
        Assert.Contains("Agora está em 60 graus", (await tools["pc.alert"].ExecuteAsync(With(("what", "gpu"), ("limit", 80d)), default)).Speech); Assert.Single(clock.On);
        probe.Gpu = 90; await watch.LookAsync(); probe.Gpu = 70; await watch.LookAsync(); Assert.Empty(said);                                     // pico de um instante
        probe.Gpu = 86; await watch.LookAsync(); await watch.LookAsync(); await watch.LookAsync(); Assert.Equal("Atenção: a temperatura da placa de vídeo está em 86 graus. Você pediu aviso acima de 80 graus.", Assert.Single(said)); Assert.Empty(clock.On);
    }

    private sealed class Pc : ISystemProbe
    {
        public double Gpu = 60, Free = 500; public List<Incident> Errors = [];
        public Task<SystemSnapshot> SnapshotAsync(CancellationToken c) => Task.FromResult(new SystemSnapshot(DateTimeOffset.Now) { GpuTemperature = Gpu, RamUsedGb = 16, RamTotalGb = 32, Volumes = [new("D:", Free, 1000)] });
        public Task<IReadOnlyList<ProcessUsage>> ProcessesAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<ProcessUsage>>([new("Jogo", 1, 8000, 70, true)]);
        public Task<IReadOnlyList<DiskHealth>> DisksAsync(CancellationToken c) => throw new NotSupportedException(); public Task<IReadOnlyList<Incident>> IncidentsAsync(TimeSpan w, CancellationToken c) => Task.FromResult<IReadOnlyList<Incident>>(Errors);
    }
    private static async Task<List<string>> Minutes(Sentry sentry, Ticks clock, List<string> said, int minutes) { said.Clear(); for (var i = 0; i < minutes; i++) { clock.Now += TimeSpan.FromMinutes(1); await sentry.LookAsync(); } return said; }

    [Fact]
    public async Task TheSentryWarnsAloneAndSaysWhenItIsOver()
    {
        var said = new List<string>(); var clock = new Ticks(); var pc = new Pc(); bool? kept = null; using var sentry = new Sentry(pc, (s, _) => said.Add(s), clock, true, v => kept = v); sentry.Start(); Assert.Single(clock.On);
        var guard = sentry.Create().Single(); Task<ToolResult> Do(string mode) => guard.ExecuteAsync(With(("mode", mode)), default);
        Assert.False((await Do("details")).Ok);
        pc.Gpu = 84; Assert.Empty(await Minutes(sentry, clock, said, 5));                              // quente de jogo não é perigo
        pc.Gpu = 91; Assert.Empty(await Minutes(sentry, clock, said, 2)); Assert.Equal("Atenção: a placa de vídeo está em 91 graus há alguns minutos.", Assert.Single(await Minutes(sentry, clock, said, 6)));
        var more = await Do("details"); Assert.Contains("Placa de vídeo quente", more.Speech); Assert.NotNull(more.Panel);
        pc.Gpu = 85; Assert.Empty(await Minutes(sentry, clock, said, 3)); pc.Gpu = 70; Assert.Equal("A placa de vídeo voltou ao normal, em 70 graus.", Assert.Single(await Minutes(sentry, clock, said, 4)));
        pc.Gpu = 91; Assert.Empty(await Minutes(sentry, clock, said, 5));                              // de novo, cedo demais para repetir
        Assert.Contains("uma hora", (await Do("quiet")).Speech); Assert.Empty(await Minutes(sentry, clock, said, 55)); Assert.Single(await Minutes(sentry, clock, said, 10));
        await Do("off"); Assert.False(kept); Assert.Empty(clock.On); Assert.Empty(await Minutes(sentry, clock, said, 40)); await Do("on"); Assert.True(kept); Assert.Single(clock.On);
    }

    [Fact]
    public async Task TheSentryTellsOnlyNewSeriousErrorsAndAFullDisk()
    {
        var said = new List<string>(); var clock = new Ticks(); var pc = new Pc { Free = 20 }; using var sentry = new Sentry(pc, (s, _) => said.Add(s), clock, true, _ => { });
        pc.Errors = [new(IncidentKind.DiskError, "disk", 7, "", 1, clock.Now.AddHours(-3)), new(IncidentKind.AppCrash, "app", 1000, "x", 1, clock.Now.AddMinutes(5))];
        Assert.Equal("Atenção: restam só 20 gigabytes no disco D.", Assert.Single(await Minutes(sentry, clock, said, 40)));
        pc.Errors.Add(new(IncidentKind.DisplayDriverReset, "Display", 4101, "", 1, clock.Now)); Assert.Equal("O Windows registrou um erro grave: driver de vídeo reiniciou.", Assert.Single(await Minutes(sentry, clock, said, 16)));
        Assert.Contains("Driver de vídeo", (await sentry.Create().Single().ExecuteAsync(With(("mode", "details")), default)).Panel is { } p ? string.Join(" ", ((RowsBlock)p.Blocks[0]).Items.Select(r => r.Label)) : "");
    }
}
