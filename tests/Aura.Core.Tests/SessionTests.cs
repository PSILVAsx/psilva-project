using System.Threading.Channels;
using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public class SessionTests
{
    /// <summary>Ouvidos roteirizados: cada item é uma fala; null é silêncio.</summary>
    private sealed class FakeEars(params string?[] lines) : IEars
    {
        private readonly Queue<string?> _lines = new(lines);
        public Channel<bool> Wake { get; } = Channel.CreateUnbounded<bool>();
        public int Listens { get; private set; }
        public int Waiting; private int _most;
        /// <summary>O microfone é um só: duas esperas ao mesmo tempo seriam um defeito.</summary>
        public async Task<bool> WaitForWakeWordAsync(CancellationToken c)
        {
            _most = Math.Max(_most, Interlocked.Increment(ref Waiting)); if (_most > 1) throw new InvalidOperationException("duas escutas ao mesmo tempo");
            try { return await Wake.Reader.ReadAsync(c); } finally { Interlocked.Decrement(ref Waiting); }
        }
        public Task<Utterance?> ListenAsync(TimeSpan limit, CancellationToken c) { Listens++; return Task.FromResult(_lines.TryDequeue(out var t) && t is not null ? new Utterance(t, "pt") : null); }
    }
    private sealed class FakeVoice(TimeSpan length = default) : IVoice
    {
        public List<string> Said { get; } = []; public List<string> Finished { get; } = []; public Action? Speaking;
        public async Task SpeakAsync(string text, string lang, Action<TimeSpan> started, CancellationToken c) { Said.Add(text); Sealed.Add(Private); started(length); Speaking?.Invoke(); await Task.Delay(length, c); Finished.Add(text); }
        public List<Cue> Played { get; } = []; public List<string> Prepared { get; } = [];
        public void Prepare(string text, string lang, CancellationToken c) => Prepared.Add($"{text} ({Finished.Count} ditas)");
        public bool Private { get; set; } public List<bool> Sealed { get; } = [];
        public void Play(Cue cue) => Played.Add(cue);
    }
    private sealed class FakeDisplay : IDisplay
    {
        public List<UiMessage> Sent { get; } = [];
        public void Send(UiMessage m) { lock (Sent) Sent.Add(m); }
        public AssistantState[] States => [.. Sent.OfType<StateMessage>().Select(s => s.State)];
    }
    private static readonly SessionOptions Fast = new() { FirstSilence = TimeSpan.FromMilliseconds(50), FollowUpSilence = TimeSpan.FromMilliseconds(50) };
    private readonly FakeDisplay _screen = new(); private readonly MemoryAudit _audit = new();

    private AuraSession Session(FakeEars ears, FakeVoice voice, params ITool[] tools) => new(ears, voice, _screen, new IntentRouter(),
        new ToolExecutor([new DelegateTool(new("session.end", "fim", Risk.ReadOnly), _ => new(true, "") { EndsConversation = true }), .. tools], new PermissionPolicy(), _audit), Fast);
    private static DelegateTool Clock(Risk risk = Risk.ReadOnly, Func<CancellationToken, Task>? work = null) => new(new("clock.now", "ver a hora", risk),
        async (_, c) => { if (work is not null) await work(c); return new(true, "São dez horas.") { Panel = new("clock", "Agora", [new NumberBlock("10:00")]) }; });

    [Fact]
    public async Task FollowsTheWholeCycle()
    {
        var voice = new FakeVoice();
        await Session(new FakeEars("que horas são", null), voice, Clock()).ConverseAsync(true, default);
        Assert.Equal([AssistantState.Activating, AssistantState.Listening, AssistantState.Thinking, AssistantState.Executing, AssistantState.Speaking, AssistantState.Listening], _screen.States);
        Assert.Equal("clock", _screen.Sent.OfType<PanelMessage>().Single().Panel.Id);
        Assert.Equal(["São dez horas."], voice.Finished);
    }

    [Fact]
    public async Task PrivateTextIsMarkedForTheVoiceAndTheMarkDoesNotStick()
    {
        var voice = new FakeVoice(); var mail = new DelegateTool(new("mail.list", "ver e-mails", Risk.ReadOnly) { Parameters = [new("what", "quais")] }, _ => new(true, "De Ana: Demissão.") { Private = true });
        await Session(new FakeEars("tenho e-mail novo", "que horas são", "repete", null), voice, Clock(), mail, new DelegateTool(new("session.repeat", "repetir", Risk.ReadOnly), _ => new(true, "") { Repeats = true })).ConverseAsync(true, default);
        Assert.Equal("De Ana: Demissão.", voice.Said[0]); Assert.Equal([true, false, true], voice.Sealed);
    }

    [Fact]
    public async Task DoubtfulNameStaysSilentUnlessARealRequestFollows()
    {
        var voice = new FakeVoice();
        await Session(new FakeEars("ontem o jogo foi muito bom"), voice, Clock()).ConverseAsync(false, default);
        Assert.Empty(voice.Said); Assert.Empty(voice.Played); Assert.Equal([AssistantState.Listening], _screen.States); Assert.Empty(_screen.Sent.OfType<CaptionMessage>());

        await Session(new FakeEars("que horas são", null), voice, Clock()).ConverseAsync(false, default);
        Assert.Equal(["São dez horas."], voice.Finished); Assert.Equal([Cue.Wake], voice.Played);
    }

    [Fact]
    public async Task RepeatingTheNameConfirmsADoubtfulOne()
    {
        var ears = new FakeEars("Aura", "que horas são", null); var voice = new FakeVoice();
        await Session(ears, voice, Clock()).ConverseAsync(false, default);
        Assert.Equal([Cue.Wake], voice.Played); Assert.Equal(["São dez horas."], voice.Finished); Assert.Equal(3, ears.Listens);
    }

    [Fact]
    public async Task KeepsTalkingWithoutTheNameUntilDismissed()
    {
        var ears = new FakeEars("que horas são", "e agora, que horas são", "obrigado", "que horas são"); var voice = new FakeVoice();
        await Session(ears, voice, Clock()).ConverseAsync(true, default);
        Assert.Equal(3, ears.Listens); Assert.Equal(2, voice.Said.Count);
    }

    [Fact]
    public async Task CallingTheNameInterruptsSpeech()
    {
        var ears = new FakeEars("que horas são", "cancela"); var voice = new FakeVoice(TimeSpan.FromSeconds(20)); voice.Speaking = () => ears.Wake.Writer.TryWrite(true);
        await Session(ears, voice, Clock()).ConverseAsync(true, default).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Single(voice.Said); Assert.Empty(voice.Finished); Assert.Equal(2, ears.Listens);
    }

    [Fact]
    public async Task CancelByVoiceStopsARunningTask()
    {
        var ears = new FakeEars("que horas são", "cancela", null); var voice = new FakeVoice(); var stopped = false;
        ears.Wake.Writer.TryWrite(true);
        await Session(ears, voice, Clock(work: async c => { try { await Task.Delay(10000, c); } catch (OperationCanceledException) { stopped = true; throw; } })).ConverseAsync(true, default).WaitAsync(TimeSpan.FromSeconds(4));
        Assert.True(stopped); Assert.Equal(["Cancelado."], voice.Said); Assert.Equal("cancelled", _audit.Entries[0].Outcome);
    }

    [Theory]
    [InlineData("sim", true)] [InlineData("não", false)] [InlineData(null, false)] [InlineData("como assim", false)]
    public async Task SensitiveActionNeedsASpokenYesAndSilenceIsNo(string? answer, bool runs)
    {
        var ran = false;
        await Session(new FakeEars("que horas são", answer, null), new FakeVoice(), Clock(Risk.Sensitive, _ => { ran = true; return Task.CompletedTask; })).ConverseAsync(true, default);
        Assert.Equal(runs, ran); Assert.Contains(AssistantState.Confirming, _screen.States);
        var asked = _screen.Sent.OfType<AskMessage>().ToArray(); Assert.Equal(2, asked.Length); Assert.NotNull(asked[0].Question);
        Assert.Equal((null, answer switch { "sim" => true, "não" => false, _ => null }), (asked[1].Question, asked[1].Answer));
    }

    [Fact]
    public async Task SlowPreparationHandsTheMicrophoneToTheQuestion()
    {
        // Procurar o pacote passa do tempo em que ela começa a esperar "Aura, cancela"; a pergunta precisa tomar o microfone de volta.
        var ears = new FakeEars("que horas são", "sim", null); var voice = new FakeVoice(); var ran = false;
        var tool = new ConfirmedTool(new("clock.now", "teste", Risk.Sensitive), async (_, c) =>
        {
            await Task.Delay(1000, c);
            return Prepared.Ask(new("Instalo?", _ => { ran = true; return Task.FromResult(new ToolResult(true, "Pronto.")); }) { Started = "Instalando.", Panel = new("install", "Confirmar", []) });
        });
        await Session(ears, voice, tool).ConverseAsync(true, default).WaitAsync(TimeSpan.FromSeconds(6));
        Assert.True(ran); Assert.Equal(["Instalo?", "Instalando.", "Pronto."], voice.Finished); Assert.Equal("install", _screen.Sent.OfType<PanelMessage>().Single().Panel.Id); Assert.Contains(_screen.Sent, m => m is RemovePanelMessage { Id: "install" });
        Assert.Equal(0, ears.Waiting);
    }

    [Fact]
    public async Task FailureWhilePreparingNeverAsks()
    {
        var voice = new FakeVoice(); var tool = new ConfirmedTool(new("clock.now", "teste", Risk.Sensitive), (_, _) => throw new IOException("sem internet"));
        await Session(new FakeEars("que horas são", "sim", null), voice, tool).ConverseAsync(true, default);
        Assert.DoesNotContain(AssistantState.Confirming, _screen.States); Assert.Contains("IOException", _audit.Entries.Single().Outcome);
    }

    [Fact]
    public async Task ChimeInsteadOfTalkingOverTheMusic()
    {
        var voice = new FakeVoice(); await Session(new FakeEars("que horas são", null), voice, new DelegateTool(new("clock.now", "x", Risk.Reversible), _ => new(true, "") { Chime = true })).ConverseAsync(true, default);
        Assert.Empty(voice.Said); Assert.Equal([Cue.Wake, Cue.Done], voice.Played);
    }

    [Fact]
    public async Task AdmitsWhatItCannotDo()
    {
        var voice = new FakeVoice();
        await Session(new FakeEars("me conta uma piada", null), voice).ConverseAsync(true, default);
        Assert.Equal(["Isso eu ainda não sei fazer."], voice.Said); Assert.Empty(_audit.Entries);
    }

    [Fact]
    public void MessagesMatchTheContractTheScreenExpects()
    {
        Assert.Equal("""{"type":"state","state":"standby"}""", new StateMessage(AssistantState.Standby).ToJson());
        Assert.Equal("""{"type":"panel","panel":{"id":"a","title":"b","blocks":[{"type":"rows","items":[{"label":"x","level":"warn"}]}]}}""", new PanelMessage(new("a", "b", [new RowsBlock([new("x", Level: Level.Warn)])])).ToJson());
    }

    private sealed class FakeMind(Func<Action<string>, CancellationToken, Task<Thought>> think) : IMind
    {
        public List<string> Kept { get; } = [];
        public Task<Thought> ThinkAsync(Utterance heard, Action<string> notice, CancellationToken c) => think(notice, c);
        public void Remember(string said, string answered) => Kept.Add($"{said} > {answered}");
        public void ForgetTalk() => Kept.Clear();
    }
    private AuraSession Thinking(FakeEars ears, FakeVoice voice, IMind mind, params ITool[] tools) => new(ears, voice, _screen, new IntentRouter(),
        new ToolExecutor([new DelegateTool(new("session.end", "fim", Risk.ReadOnly), _ => new(true, "") { EndsConversation = true }), .. tools], new PermissionPolicy(), _audit), Fast, mind);

    [Fact]
    public async Task UnknownRequestsGoToTheMindAndKnownOnesDoNot()
    {
        var voice = new FakeVoice(); var asked = 0; var mind = new FakeMind((n, _) => { asked++; n("Um instante."); return Task.FromResult(Thought.Say(new(true, "É a menor versão útil."))); });
        await Thinking(new FakeEars("que horas são", "o que é um MVP", null), voice, mind, Clock()).ConverseAsync(true, default);
        Assert.Equal(1, asked); Assert.Equal(["São dez horas.", "Um instante.", "É a menor versão útil."], voice.Finished); Assert.Equal(["que horas são > São dez horas.", "o que é um MVP > É a menor versão útil."], mind.Kept);
    }

    [Fact]
    public async Task ToolsChosenByTheMindStillAskFirst()
    {
        var ran = false; var close = new DelegateTool(new("windows.close", "fechar a janela", Risk.Sensitive), _ => { ran = true; return new(true, "Fechei."); });
        var mind = new FakeMind((_, _) => Task.FromResult(Thought.Use(new("windows.close"))));
        await Thinking(new FakeEars("essa janela feia está me atrapalhando", "não"), new FakeVoice(), mind, close).ConverseAsync(true, default); Assert.False(ran);
        await Thinking(new FakeEars("essa janela feia está me atrapalhando", "sim"), new FakeVoice(), mind, close).ConverseAsync(true, default); Assert.True(ran);
        Assert.Contains(_audit.Entries, e => e.Origin == CallOrigin.LanguageModel && e.Outcome == "not-confirmed");
    }

    [Fact]
    public async Task ThoughtsCanBeCancelledAndSideTalkIsIgnored()
    {
        var voice = new FakeVoice(); var ears = new FakeEars("me explica a teoria das cordas", "cancela"); ears.Wake.Writer.TryWrite(true);
        await Thinking(ears, voice, new FakeMind(async (_, c) => { await Task.Delay(Timeout.Infinite, c); return Thought.NotForMe; })).ConverseAsync(true, default); Assert.Equal(["Cancelado."], voice.Said);
        voice.Said.Clear(); await Thinking(new FakeEars("e aí ele falou pra ela"), voice, new FakeMind((_, _) => Task.FromResult(Thought.NotForMe))).ConverseAsync(true, default); Assert.Empty(voice.Said);
    }

    private sealed class FakeFlow(Panel? panel, params string[] parts) : ISpeechFlow
    {
        private int _next; public bool Cancelled; public bool Endless;
        public async Task<string?> NextAsync(CancellationToken c) { if (_next < parts.Length) { await Task.Yield(); return parts[_next++]; } if (Endless) await Task.Delay(Timeout.Infinite, c); return null; }
        public Task<Panel?> Panel => Task.FromResult(panel);
        public void Cancel() => Cancelled = true;
    }

    [Fact]
    public async Task SpeaksWhileTheAnswerIsStillBeingWritten()
    {
        var voice = new FakeVoice(); var ears = new FakeEars("o que é um MVP", null); var flow = new FakeFlow(new("mind", "MVP", []), "É a menor versão útil.", "Serve para aprender cedo.");
        var mind = new FakeMind((_, _) => Task.FromResult(Thought.Say(new(true, "") { Flow = flow })));
        await Thinking(ears, voice, mind).ConverseAsync(true, default);
        Assert.Equal(["É a menor versão útil.", "Serve para aprender cedo."], voice.Finished); Assert.Equal(["o que é um MVP > É a menor versão útil. Serve para aprender cedo."], mind.Kept);
        Assert.Equal("mind", _screen.Sent.OfType<PanelMessage>().Single().Panel.Id); Assert.Equal(0, ears.Waiting);
    }

    [Fact]
    public async Task TheNextSentenceBecomesSoundWhileThisOneIsHeard()
    {
        var voice = new FakeVoice(TimeSpan.FromMilliseconds(600)); var flow = new FakeFlow(null, "Primeira frase.", "Segunda frase."); // Com 80 ms, uma máquina ocupada da conferência perdia a corrida.
        await Thinking(new("o que é um MVP", null), voice, new FakeMind((_, _) => Task.FromResult(Thought.Say(new(true, "") { Flow = flow })))).ConverseAsync(true, default);
        Assert.Equal(["Primeira frase.", "Segunda frase."], voice.Finished); Assert.Equal(["Segunda frase. (0 ditas)"], voice.Prepared);
    }

    [Fact]
    public async Task CallingHerNameStopsAnAnswerStillBeingWritten()
    {
        var voice = new FakeVoice(); var ears = new FakeEars("me explica o universo", null); var flow = new FakeFlow(null, "Começou há muito tempo.") { Endless = true };
        voice.Speaking = () => _ = Task.Delay(100).ContinueWith(_ => ears.Wake.Writer.TryWrite(true));
        await Thinking(ears, voice, new FakeMind((_, _) => Task.FromResult(Thought.Say(new(true, "") { Flow = flow })))).ConverseAsync(true, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(flow.Cancelled); Assert.Equal(["Começou há muito tempo."], voice.Finished); Assert.Equal(0, ears.Waiting);
    }

    private sealed class FakeShell : IShell { public bool Off; public void SetMode(string mode) { } public void TurnOff() => Off = true; }

    [Theory, InlineData("sim", true), InlineData("não", false), InlineData(null, false)]
    public async Task TurnsOffCompletelyOnlyAfterYes(string? answer, bool off)
    {
        var shell = new FakeShell(); var voice = new FakeVoice(); var tool = Aura.Core.Tools.InterfaceTools.Create(_screen, shell, null!, null!, null!, TimeProvider.System).First(t => t.Definition.Name == "aura.off");
        await Session(new FakeEars("desativa", answer, "que horas são"), voice, tool).ConverseAsync(true, default);
        Assert.Equal(off, shell.Off); Assert.Equal(off, voice.Finished.Contains("Até logo."));
    }

    [Fact]
    public async Task DoesSeveralThingsFromOneSentenceAndStopsAtTheFirstFailure()
    {
        var voice = new FakeVoice(); var done = new List<string>();
        DelegateTool Tool(string name, bool ok, params ToolParameter[] p) => new(new(name, name, Risk.Reversible) { Parameters = p }, _ => { done.Add(name); return new(ok, name + "."); });
        await Session(new FakeEars("abre o mapa, que horas são e fecha o mapa"), voice, Tool("map.show", true), Tool("clock.now", false), Tool("map.close", true)).ConverseAsync(true, default);
        Assert.Equal(["map.show", "clock.now"], done); Assert.Equal(["map.show. clock.now."], voice.Finished);
    }

    private sealed class Reader(string? answer) : IMind
    {
        public string? Notes;
        public Task<Thought> ThinkAsync(Utterance h, Action<string> n, CancellationToken c) => Task.FromResult(Thought.NotForMe);
        public Task<ToolResult?> AnswerAsync(Utterance h, string notes, string? from, CancellationToken c) { Notes = notes; return Task.FromResult<ToolResult?>(answer is null ? null : new(true, answer)); }
        public void Remember(string said, string answered) { }
        public void ForgetTalk() { }
    }

    [Theory, InlineData("Ela descobriu o rádio.", "Ela descobriu o rádio."), InlineData(null, "Marie Curie foi uma física.")]
    public async Task AnswersFromWhatWasReadOrReadsItAloudWithoutABrain(string? answer, string expected)
    {
        var voice = new FakeVoice(); var mind = new Reader(answer);
        var look = new DelegateTool(new("web.lookup", "ler", Risk.Network) { Parameters = [new("query", "q") { Required = true }] }, c => new(true, "Marie Curie foi uma física.") { Notes = "texto de " + c.Text("query") });
        await new AuraSession(new FakeEars("pesquisa sobre Marie Curie"), voice, _screen, new IntentRouter(), new ToolExecutor([look], new PermissionPolicy(), _audit), Fast, mind).ConverseAsync(true, default);
        Assert.Equal("texto de Marie Curie", mind.Notes); Assert.Equal([expected], voice.Finished);
    }

    private sealed class Investigator(params ToolCall[] looks) : IMind
    {
        public IReadOnlyList<Finding> Found = []; public bool Answers = true;
        public Task<Thought> ThinkAsync(Utterance h, Action<string> n, CancellationToken c) { n("Vou verificar."); return Task.FromResult(new Thought(null, null) { Look = looks }); }
        public Task<ToolResult?> ConcludeAsync(Utterance h, IReadOnlyList<Finding> f, CancellationToken c) { Found = f; return Task.FromResult(Answers ? new ToolResult(true, "É a memória.") : null); }
        public void Remember(string said, string answered) { }
        public void ForgetTalk() { }
    }

    [Theory, InlineData(true, "É a memória."), InlineData(false, "Memória em 94 por cento. Falhou.")]
    public async Task LooksBeforeConcludingAndNeverActs(bool answers, string expected)
    {
        var voice = new FakeVoice(); var acted = false; var mind = new Investigator(new ToolCall("system.overview"), new ToolCall("system.disks"), new ToolCall("volume.set")) { Answers = answers };
        ITool[] tools = [new DelegateTool(new("system.overview", "ver", Risk.ReadOnly), _ => new(true, "Memória em 94 por cento.") { Panel = new("system", "PC", [new RowsBlock([new Row("Memória", "30 de 32 GB", "quase cheia")])]) }),
            new DelegateTool(new("system.disks", "discos", Risk.ReadOnly), _ => new(false, "Falhou.")), new DelegateTool(new("volume.set", "som", Risk.Reversible), _ => { acted = true; return new(true, "Mudei."); })];
        await new AuraSession(new FakeEars("por que essa máquina anda tão devagar"), voice, _screen, new IntentRouter(), new ToolExecutor(tools, new PermissionPolicy(), _audit), Fast, mind).ConverseAsync(true, default);
        Assert.False(acted); Assert.Equal(["Memória em 94 por cento.\n- Memória: 30 de 32 GB (quase cheia)", "Falhou.", ""], mind.Found.Select(f => f.Text)); Assert.Equal(expected, voice.Finished[^1]);
    }

    [Fact]
    public async Task FollowsTheLeadTheNumbersGive()
    {
        var mind = new Investigator(new ToolCall("system.overview")); var ran = new List<string>();
        ITool[] tools = [new DelegateTool(new("system.overview", "ver", Risk.ReadOnly), _ => new(true, "Memória cheia.") { Leads = [new("system.processes"), new("volume.set"), new("system.overview")] }),
            new DelegateTool(new("system.processes", "quem", Risk.ReadOnly), _ => new(true, "Chrome, 9 GB.") { Leads = [new("system.disks")] }), new DelegateTool(new("system.disks", "discos", Risk.ReadOnly), _ => { ran.Add("disks"); return new(true, ""); }), new DelegateTool(new("volume.set", "som", Risk.Reversible), _ => { ran.Add("volume"); return new(true, ""); })];
        await new AuraSession(new FakeEars("por que essa máquina anda tão devagar"), new FakeVoice(), _screen, new IntentRouter(), new ToolExecutor(tools, new PermissionPolicy(), _audit), Fast, mind).ConverseAsync(true, default);
        Assert.Equal(["Memória cheia.", "Chrome, 9 GB.", ""], mind.Found.Select(f => f.Text)); Assert.Empty(ran);          // uma pista só puxa mais uma rodada, e nunca uma ação
    }

    private sealed class Alerts(params string[] speeches) : IAlerts
    {
        private readonly Queue<string> _left = new(speeches); public TaskCompletionSource Due = new(TaskCreationOptions.RunContinuationsAsynchronously); public bool Ready;
        public Task DueAsync(CancellationToken c) => Due.Task.WaitAsync(c);
        public Alert? Take() => Ready && _left.TryDequeue(out var s) ? new(s, "pt", null) : null;
    }

    [Fact]
    public async Task AnAlertRingsWhileWaitingAndListensForAnAnswer()
    {
        var ears = new FakeEars("que horas são", null); var voice = new FakeVoice(); var alerts = new Alerts("Lembrete: daily."); using var stop = new CancellationTokenSource();
        var session = new AuraSession(ears, voice, _screen, new IntentRouter(), new ToolExecutor([Clock()], new PermissionPolicy(), _audit), Fast, null, alerts); var run = session.RunAsync(stop.Token);
        await Task.Delay(60); Assert.Empty(voice.Said); Assert.Equal(1, ears.Waiting); alerts.Ready = true; alerts.Due.SetResult(); for (var i = 0; i < 100 && voice.Finished.Count < 2; i++) await Task.Delay(20);
        Assert.Equal(["Lembrete: daily.", "São dez horas."], voice.Finished); Assert.Equal([Cue.Warning], voice.Played); await stop.CancelAsync(); await run;
    }

    [Fact]
    public async Task AnAlertWaitsForTheAnswerToEnd()
    {
        var voice = new FakeVoice(); var alerts = new Alerts("Lembrete: daily."); voice.Speaking = () => alerts.Ready = true;
        await new AuraSession(new FakeEars("que horas são", null), voice, _screen, new IntentRouter(), new ToolExecutor([Clock()], new PermissionPolicy(), _audit), Fast, null, alerts).ConverseAsync(true, default);
        Assert.Equal(["São dez horas.", "Lembrete: daily."], voice.Finished);
    }

    private sealed class DeafEars : IEars { public Task<bool> WaitForWakeWordAsync(CancellationToken c) => throw new InvalidOperationException("sem microfone"); public Task<Utterance?> ListenAsync(TimeSpan l, CancellationToken c) => throw new InvalidOperationException("sem microfone"); }
    [Fact]
    public async Task AnAlertRingsEvenWithoutAMicrophone()
    {
        var voice = new FakeVoice(); using var stop = new CancellationTokenSource(); var run = new AuraSession(new DeafEars(), voice, _screen, new IntentRouter(), new ToolExecutor([Clock()], new PermissionPolicy(), _audit), Fast, null, new Alerts("Lembrete: daily.") { Ready = true }).RunAsync(stop.Token);
        for (var i = 0; i < 100 && voice.Finished.Count == 0; i++) await Task.Delay(20); Assert.Contains("Lembrete: daily.", voice.Finished); await stop.CancelAsync(); await run;
    }

    [Fact]
    public async Task TheSameFaultIsAnnouncedOnce()
    {
        var voice = new FakeVoice(); using var stop = new CancellationTokenSource(); var run = new AuraSession(new DeafEars(), voice, _screen, new IntentRouter(), new ToolExecutor([], new PermissionPolicy(), _audit), Fast with { RetryAfterFailure = TimeSpan.FromMilliseconds(5) }).RunAsync(stop.Token);
        await Task.Delay(300); await stop.CancelAsync(); await run; Assert.Equal([Cue.Error], voice.Played); Assert.Single(_screen.Sent.OfType<CaptionMessage>()); Assert.Equal([AssistantState.Standby, AssistantState.Error], _screen.States);
    }

    /// <summary>Botão com o microfone defeituoso: o pedido chega pronto, e a resposta sai inteira.</summary>
    private sealed class ButtonOnly(string phrase) : IEars { private int _n; public Task<bool> WaitForWakeWordAsync(CancellationToken c) => throw new InvalidOperationException("sem microfone"); public Task<Utterance?> ListenAsync(TimeSpan l, CancellationToken c) => Task.FromResult(_n++ == 0 ? new Utterance(phrase, "pt") : null); }
    [Fact]
    public async Task AButtonStillGetsItsAnswerWithoutAMicrophone()
    {
        var voice = new FakeVoice(TimeSpan.FromMilliseconds(50)); await new AuraSession(new ButtonOnly("que horas são"), voice, _screen, new IntentRouter(), new ToolExecutor([Clock(work: c => Task.Delay(900, c))], new PermissionPolicy(), _audit), Fast).ConverseAsync(true, default);
        Assert.Equal(["São dez horas."], voice.Finished);
    }

    private sealed class MuteVoice : IVoice { public Task SpeakAsync(string t, string l, Action<TimeSpan> s, CancellationToken c) => throw new InvalidOperationException("sem caixa de som"); public void Play(Cue cue) { } }
    [Fact]
    public async Task WithoutSoundTheAnswerIsWritten()
    {
        await new AuraSession(new FakeEars("que horas são", null), new MuteVoice(), _screen, new IntentRouter(), new ToolExecutor([Clock()], new PermissionPolicy(), _audit), Fast).ConverseAsync(true, default);
        Assert.Contains(_screen.Sent.OfType<CaptionMessage>(), m => m.Who == "notice" && m.Text.Contains("São dez horas.") && m.Text.Contains("sem caixa"));
    }

    [Fact]
    public async Task AMaybeDoesNotCutHerSpeech()
    {
        var ears = new FakeEars("que horas são", null); var voice = new FakeVoice(TimeSpan.FromMilliseconds(80)); voice.Speaking = () => ears.Wake.Writer.TryWrite(false);
        await Session(ears, voice, Clock()).ConverseAsync(true, default); Assert.Equal(["São dez horas."], voice.Finished);
    }

    private sealed class Absent : IMind { public bool Ready => false; public Task<Thought> ThinkAsync(Utterance h, Action<string> n, CancellationToken c) => throw new InvalidOperationException("não era para pensar"); public void Remember(string a, string b) { } public void ForgetTalk() { } }

    [Theory] [InlineData(true, "Converse com ele hoje.")] [InlineData(false, "Nenhum erro.")]
    public async Task ADoubtfulRuleGivesWayToTheBrain(bool ready, string said)
    {
        var voice = new FakeVoice(); IMind mind = ready ? new FakeMind((_, _) => Task.FromResult(Thought.Say(new(true, "Converse com ele hoje.")))) : new Absent(); var tool = new DelegateTool(new("system.incidents", "erros", Risk.ReadOnly), _ => new(true, "Nenhum erro."));
        await Thinking(new("tive um problema com o cliente hoje", null), voice, mind, tool).ConverseAsync(true, default); Assert.Equal([said], voice.Finished);
        voice = new(); await Thinking(new("mostra os erros do computador", null), voice, mind, tool).ConverseAsync(true, default); Assert.Equal(["Nenhum erro."], voice.Finished);
        // Conversa de fundo não a acorda.
        voice = new(); await Thinking(new("tive um problema com o cliente hoje", null), voice, mind, tool).ConverseAsync(false, default); Assert.Empty(voice.Finished);
    }

    [Fact]
    public async Task WhatARuleCannotFindIsAskedToTheBrainOnce()
    {
        var voice = new FakeVoice(); var thought = 0; var tool = new DelegateTool(new("programs.open", "abrir", Risk.Reversible) { Parameters = [new("name", "nome")] }, c => new(false, "Não achei.") { AskMind = c.Heard });
        await Thinking(new("abre uma exceção", null), voice, new FakeMind((_, _) => { thought++; return Task.FromResult(Thought.Use(new("programs.open", new Dictionary<string, object> { ["name"] = "exceção" }) { Origin = CallOrigin.LanguageModel })); }), tool).ConverseAsync(true, default);
        Assert.Equal(1, thought); Assert.Equal(["Não achei."], voice.Finished);
    }

    private sealed class Teacher : IMind
    {
        public Aura.Core.Documents.Reading? Read;
        public Task<Thought> ThinkAsync(Utterance h, Action<string> n, CancellationToken c) => Task.FromResult(Thought.Say(new(true, "Não sei o que é isso.")));
        public Task<ToolResult?> StudyAsync(Utterance h, Aura.Core.Documents.Reading r, CancellationToken c) { Read = r; return Task.FromResult<ToolResult?>(new(true, "O prazo é dia 20.") { Panel = new("mind", "Prazos", [new RowsBlock([new("Entrega", Detail: "20 de janeiro")])]) }); }
        public void Remember(string said, string answered) { }
        public void ForgetTalk() { }
    }

    [Theory, InlineData("sim", true), InlineData("não", false), InlineData(null, false)]
    public async Task LearnsFromACorrectionOnlyWithAYes(string? answer, bool learns)
    {
        var voice = new FakeVoice(); var taught = new List<string>(); ITool[] tools = [new DelegateTool(new("volume.set", "volume", Risk.Reversible) { Parameters = [new("percent", "de 0 a 100", ParameterKind.Number)] }, _ => new(true, "Volume no máximo.")),
            new DelegateTool(new("vocabulary.learn", "aprender", Risk.Reversible) { Parameters = [new("phrase", "p"), new("meaning", "m")] }, c => { taught.Add($"{c.Text("phrase")}={c.Text("meaning")}"); return new(true, "ok"); })];
        await Thinking(new("põe no talo", "não, eu queria o volume em cem por cento", answer, null), voice, new Teacher(), tools).ConverseAsync(true, default);
        Assert.Contains("Volume no máximo.", voice.Finished); Assert.Contains(voice.Finished, f => f.Contains("põe no talo") && f.EndsWith('?')); Assert.Equal(learns ? ["põe no talo=o volume em cem por cento"] : [], taught); Assert.Equal(learns, voice.Finished.Contains("Aprendi."));
    }

    [Fact]
    public async Task ANewRequestInsteadOfTheYesIsStillDone()
    {
        var voice = new FakeVoice(); var levels = new List<double>(); ITool[] tools = [new DelegateTool(new("volume.set", "volume", Risk.Reversible) { Parameters = [new("percent", "de 0 a 100", ParameterKind.Number)] }, c => { levels.Add(c.Number("percent") ?? -1); return new(true, "Feito."); })];
        await Thinking(new("põe no talo", "não, eu queria o volume em cem por cento", "volume em trinta por cento", null), voice, new Teacher(), tools).ConverseAsync(true, default);
        Assert.Equal([100, 30], levels); Assert.DoesNotContain("Aprendi.", voice.Finished);
    }

    [Fact]
    public async Task StudiesADocumentAndCopiesTheAnswer()
    {
        var voice = new FakeVoice(); var mind = new Teacher(); string? pasted = null; ITool[] tools = [new DelegateTool(new("document.read", "ler", Risk.ReadOnly) { Parameters = [new("from", "de onde")] }, _ => new(true, "Sem cérebro.") { Reading = new("ata.docx", "O prazo é dia 20.") }),
            new DelegateTool(new("text.copy", "copiar", Risk.Reversible), _ => new(true, "") { WithLast = t => { pasted = t; return new(true, "Copiado."); } })];
        await Thinking(new("resume o que eu copiei", "copia isso", null), voice, mind, tools).ConverseAsync(true, default);
        Assert.Equal("ata.docx", mind.Read!.Title); Assert.Equal(["O prazo é dia 20.", "Copiado."], voice.Finished); Assert.Equal("O prazo é dia 20.\n\n- Entrega: 20 de janeiro", pasted);
        voice = new(); await Thinking(new("copia isso", null), voice, mind, tools).ConverseAsync(true, default); Assert.Equal(["Ainda não disse nada."], voice.Finished);
    }
}
