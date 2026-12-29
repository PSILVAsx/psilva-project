using Aura.Brain;
using Aura.Core;
using Aura.Core.Calendars;
using Aura.Core.Mail;
using Aura.Core.Studio;
using Aura.Core.Tuning;
using Aura.Core.Assistant;
using Aura.Core.Day;
using Aura.Core.Desktop;
using Aura.Core.Diagrams;
using Aura.Core.Display;
using Aura.Core.Documents;
using Aura.Core.Guardian;
using Aura.Core.Intents;
using Aura.Core.Care;
using Aura.Core.Meetings;
using Aura.Core.Reminders;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Work;
using Aura.Core.World;
using Aura.Voice;

namespace Aura.App;

/// <summary>Monta as peças. É o único lugar que conhece todas elas.</summary>
public sealed class Composition : IDisposable
{
    public static string Resources { get; } = AppContext.BaseDirectory;
    public static string Sounds => Path.Combine(Resources, "assets", "sons");
    public static string Listening => Path.Combine(Resources, "assets", "escuta");
    public static ModelStore Models { get; } = new(Path.Combine(Settings.Folder, "modelos"));
    public static BrainStore BrainFiles { get; } = new(Path.Combine(Settings.Folder, "cerebro"),
        new("motor.zip", "https://github.com/ggml-org/llama.cpp/releases/download/b13721/llama-b13721-bin-win-vulkan-x64.zip", "3f70ff3e095674ff18579206c09eaf1a19f662b59fdea535fca6d7a589bdc2f5", 31_191_694),
        new("Qwen3.5-9B-Q4_K_M.gguf", "https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/3885219b6810b007914f3a7950a8d1b469d598a5/Qwen3.5-9B-Q4_K_M.gguf", "03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8", 5_680_522_464));
    public static string Drawings => DataFolder.Usual == Settings.Folder ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AURA", "Diagramas") : Path.Combine(Path.GetDirectoryName(Settings.Folder)!, "Diagramas");
    public static string Minutes => Path.Combine(Path.GetDirectoryName(Drawings)!, "Atas");
    /// <summary>Comprime, pelo Windows, o que é do programa e do motor. Os dados da pessoa ficam como estão.</summary>
    public static long Compact(CancellationToken cancellation) => Compactor.Run(Path.Combine(Settings.Folder, "compacto.txt"), cancellation, Resources, BrainFiles.EngineFolder);
    public static DiskPart[] Parts => [new("Meu cérebro", "My brain", Path.Combine(Settings.Folder, "cerebro")), new("A escuta e a voz", "Hearing and voice", Path.Combine(Settings.Folder, "modelos")), new("O programa", "The app", Resources.TrimEnd(Path.DirectorySeparatorChar)) { Except = Settings.Folder },
        new("A tela", "The screen", Path.Combine(Settings.Folder, "tela")), new("Memórias e projetos", "Memories and projects", Path.Combine(Settings.Folder, "aura.db"))];
    public static ModelPack[] Packs => [ModelStore.HearPortuguese, ModelStore.Voice, ModelStore.HearEnglish];

    public WasapiMicrophone Microphone { get; } = new();
    public Ears Listener { get; }
    public Mouth Mouth { get; }
    public OnlineVoice Online { get; }
    public AuraSession Session { get; }
    public LocalBrain Brain { get; }
    /// <summary>Os provedores de IA da internet, opcionais, para as perguntas difíceis.</summary>
    public Aura.Brain.Switchboard Far { get; }
    public ISystemProbe Probe { get; }
    private readonly Recognizers _recognizers; private readonly IntentRouter _router; private readonly Action<double> _level;
    private readonly List<IDisposable> _owned = [];

    private sealed class Voices(Func<Mouth> mouth, OnlineVoice online) : IVoiceChoice
    {
        public int Count => VoiceStyle.All.Length;
        public int Current => mouth().Style;
        public string NameOf(int index, string language) => Lang.Pick(language, VoiceStyle.All[index].Portuguese, VoiceStyle.All[index].English);
        public void Choose(int index) { mouth().Style = index; Settings.Change(s => s with { Voice = index }); }
        public bool Available(int index) => !VoiceStyle.All[index].Online || online.Configured;
    }

    private sealed class HomeSetting(Place? saved) : IHome
    {
        public Place? Current { get; private set; } = saved;
        public void Save(Place place) { Current = place; Settings.Change(s => s with { Home = place }); }
        public void Forget() { Current = null; Settings.Change(s => s with { Home = null }); }
    }

    public Composition(Settings settings, IDisplay screen, IShell shell, Func<bool>? attentive = null)
    {
        var board = new Board(screen); IDisplay display = board;
        T Own<T>(T x) where T : IDisposable { _owned.Add(x); return x; }
        var idle = TimeSpan.FromMinutes(Math.Clamp(settings.UnloadAfterMinutes, 0.5, 120)); var threads = Math.Clamp(settings.VoiceThreads, 1, Environment.ProcessorCount);
        void Level(double v) => display.Send(new LevelMessage(Math.Round(v, 2)));

        var database = Own(new AuraDatabase(Path.Combine(Settings.Folder, "aura.db")));
        var router = new IntentRouter(database);
        var programs = new StartMenu(); var clock = TimeProvider.System; var choices = new Choices(clock);
        var web = Own(new WebReader(new HttpClientHandler { AllowAutoRedirect = false }, clock));
        Online = new(Own(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })), SpeechKey.Load, new(Path.Combine(Settings.Folder, "voz-uso.txt"), OnlineVoice.FreeLetters, clock), clock, Log.Write);
        var book = new ReminderBook(database, clock, shell.Notify); var reminders = new ReminderTools(book, () => Startup.Enabled, clock);
        ToolExecutor? executor = null; var home = new HomeSetting(settings.Home); var probe = Own(new WindowsProbe());
        var workWeb = Own(new WorkWeb(new HttpClientHandler { AllowAutoRedirect = false })); WorkTools? work = null;
        var calendars = Own(new CalendarReader(new HttpClientHandler { AllowAutoRedirect = false }, clock)); var company = Own(new MicrosoftAccount(new HttpClientHandler { AllowAutoRedirect = false }, Own(new MicrosoftSignIn(new HttpClientHandler { AllowAutoRedirect = false })), WorkKeys.Microsoft, WorkKeys.Save, clock));
        ILetterWriter? pen = null; var documents = new DocumentTools(new FileFinder([.. Explorer.PersonalFolders().Select(f => f.Path)], clock).Find, new WindowsClipboard(), clock, new WindowsEyes()); var mail = new MailTools([company, new GmailBox(WorkKeys.Gmail, clock)], company, documents.Study, new Explorer(), choices,
            [new("microsoft", () => shell.Connect("microsoft"), () => { WorkKeys.DeleteMicrosoft(); company.Forget(); }, () => company.Connected), new("gmail", () => shell.Connect("gmail"), () => WorkKeys.Delete("gmail"), () => WorkKeys.Gmail() is not null)], clock, () => pen, new WindowsClipboard());
        var studio = new ObsTools(WorkKeys.Obs, (k, ct) => ObsLink.OpenAsync(k.Password, k.Port, ct), () => shell.Connect("obs"), async ct =>
        {
            var found = NameMatcher.Rank("obs studio", await programs.ListAsync(ct), p => p.Name); if (found.Count == 0) return false; programs.Open(found[0].Item); return true;
        }, async ct => (await probe.SnapshotAsync(ct)).GpuName, discard: file =>
        {
            // Só o vídeo que o teste acabou de criar.
            try { var f = new FileInfo(file); if (f.Exists && f.Extension is ".mp4" or ".mkv" && DateTime.UtcNow - f.CreationTimeUtc < TimeSpan.FromMinutes(1)) f.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("O vídeo de teste ficou na pasta: " + e.Message); }
        });
        var agenda = new CalendarTools(calendars, () => [.. WorkKeys.Calendars().Select(calendars.Of), .. company.Connected ? new ICalendarSource[] { company } : []], new Explorer(), () => shell.Connect("calendar"), WorkKeys.Delete, clock);
        Far = new(Own(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })), ProviderKeys.Load, clock, Log.Write, Settings.Folder);
        var watching = Own(new Stop()); _ = Task.Run(() => Far.KeepWatchAsync(TimeSpan.FromMinutes(15), watching.Token));
        var brain = Own(new LocalBrain(BrainFiles, () => executor!.Definitions.Where(d => WorkTools.Offered(d, work!.Connected) && CalendarTools.Offered(d, agenda.Connected) && mail.Offered(d) && studio.Offered(d)), clock, TimeSpan.FromMinutes(Math.Clamp(settings.BrainStayMinutes, 0.5, 120)), Math.Clamp(Environment.ProcessorCount / 2, 1, 8), Math.Clamp(settings.BrainLayers, Aura.Brain.Graphics.Automatic, 99), Log.Write, ChildProcesses.Adopt, database.Brief, layers => Settings.Change(s => s with { BrainLayers = layers }), WindowsScreen.Now, () => board.Shown ? board.Current : null, Far, () => shell.Connect("providers")) { Notice = t => display.Send(new CaptionMessage("notice", t)) }); pen = brain;
        (Brain, Probe) = (brain, probe);
        work = new WorkTools([new Trello(workWeb, WorkKeys.Trello), new Jira(workWeb, WorkKeys.Jira)], board, database, new Explorer(), choices, shell.Connect, WorkKeys.Delete, settings.Board, p => Settings.Change(s => s with { Board = p }), clock);
        var sentry = Own(new Sentry(probe, book.Tell, clock, settings.GuardPc, v => Settings.Change(s => s with { GuardPc = v }))); sentry.Start();
        // Onde já existe um teste de verdade ele é usado; para as contas, a menor leitura possível.
        PartState Pack(bool installed) => installed ? PartState.Good("instalado", "installed") : PartState.Broken("os arquivos não estão no computador", "the files aren't on this computer");
        var checkup = Own(new Checkup([
            new("Microfone", "Microphone", false, _ => Task.FromResult(Microphone.Muted ? PartState.Off("desligado por você", "turned off by you") : WasapiMicrophone.Devices().Count is var n and > 0 ? PartState.Good(n == 1 ? "um aparelho" : $"{n} aparelhos", n == 1 ? "one device" : $"{n} devices") : PartState.Broken("nenhum aparelho ligado", "no device plugged in"))),
            new("Entender português", "Understanding Portuguese", false, _ => Task.FromResult(Pack(Models.IsInstalled(ModelStore.HearPortuguese)))), new("Voz", "Voice", false, _ => Task.FromResult(Pack(Models.IsInstalled(ModelStore.Voice)))),
            new("Cérebro", "Brain", false, _ => Task.FromResult(BrainFiles.Progress is { } p ? PartState.Off($"baixando, {p * 100:0}%", $"downloading, {p * 100:0}%") : BrainFiles.Installed ? PartState.Good("instalado", "installed") : PartState.Off("ainda não baixado", "not downloaded yet"))),
            new("Lembretes", "Reminders", false, _ => Task.FromResult(PartState.Good($"{book.All.Count} marcados", $"{book.All.Count} set"))),
            new("IA da internet", "Internet AI", true, _ => Task.FromResult(Far.Status().Where(s => s.State is not (ProviderState.Off or ProviderState.NoKey)).ToArray() is { Length: > 0 } on ? on.Any(s => s.State == ProviderState.Ready) ? PartState.Good("pronta", "ready") : PartState.Broken(on[0].Describe(), "not ready", on[0].State == ProviderState.KeyRefused) : PartState.Off("desligada", "off"))),
            Checkup.Of(company, "Conta da empresa", "Work account"), Checkup.Of(new GmailBox(WorkKeys.Gmail, clock), "Gmail", "Gmail"), Checkup.Of(() => [.. WorkKeys.Calendars().Select(calendars.Of)], clock),
            Checkup.Of(new Trello(workWeb, WorkKeys.Trello)), Checkup.Of(new Jira(workWeb, WorkKeys.Jira)),
        ], () => database.RecentAudit(1000), name => executor!.Definitions.FirstOrDefault(d => d.Name == name)?.Description, book.Tell, clock)); checkup.Start();
        executor = new ToolExecutor([.. work.Create(), .. agenda.Create(), .. mail.Create(), .. studio.Create(), .. new PcTuning(new WindowsSettings(), () => Settings.Load().PcBefore, v => Settings.Change(s => s with { PcBefore = v }), t => book.Tell(t, "pt")).Create(), .. InterfaceTools.Create(display, shell, database, router, new Voices(() => Mouth!, Online), clock, reminders.Leaving, () => ((IMind)brain).Ready), SpaceTools.Create(Parts, BrainFiles.Tidy), .. documents.Create(), .. reminders.Create(), .. new FocusTools(book.Tell, clock, display).Create(), .. new WatchTools(probe, book.Tell, clock).Create(), .. sentry.Create(), .. checkup.Create(), .. new MinutesTools(Minutes, brain, new Explorer(), clock).Create(), .. new Aura.Core.Learning.PracticeTools(brain, () => ((IMind)brain).Ready).Create(), .. GuardianTools.Create(probe), .. MemoryTools.Create(database, display, clock), .. Control(programs, clock, choices), .. new CareTools(new Caretaker(), probe, Environment.GetFolderPath(Environment.SpecialFolder.Windows), [Path.GetTempPath()], book.Tell, clock).Create(), .. new WorldTools(new(web), display, home, choices, clock).Create(Own(new LiveCameras(new HttpClientHandler { AllowAutoRedirect = false }, WorkKeys.Cameras, clock)), new Explorer(), () => shell.Connect("cameras"), () => WorkKeys.Delete("cameras")), .. KnowledgeTools.Create(web, clock), .. new Aura.Core.Career.JobTools(web, new Explorer(), choices, clock).Create(), .. new NewsTools(web, new Explorer(), choices, clock, () => Settings.Load().NewsTopics, v => Settings.Change(s => s with { NewsTopics = [.. v] })).Create(), .. new DiagramTools(board, brain, database, database, Drawings, clock).Create(), .. new DayTools(book, (call, language, ct) => executor!.RunAsync(call, language, (_, _) => Task.FromResult(false), ct), () => home.Current is not null, () => work.Connected, calendar: () => agenda.Connected, mail: () => mail.Mail).Create(), .. brain.Tools()], new PermissionPolicy(), database);
        _ = Task.Run(async () => { try { await programs.ListAsync(default); } catch (Exception e) { Log.Write("Menu Iniciar não foi lido: " + e.Message); } });

        Own(Microphone); Microphone.Device = settings.Microphone;
        var recognizers = Own(new Recognizers(Models, idle, threads, () => programs.Known.Select(p => p.Name).Concat(PopularPrograms.Names)));
        (_recognizers, _router, _level) = (recognizers, router, Level);
        var ears = Listener = Own(Ears(Microphone, Own(Detector()), attentive, Log.Write));
        Mouth = Own(new Mouth(Own(new WasapiSpeaker()), Models, Sounds, Level, idle, threads, settings.Voice, Online));
        Session = new AuraSession(ears, Mouth, display, router, executor, mind: brain, alerts: book);
    }

    public WakeWordDetector Detector() => new(Listening, Path.Combine(Listening, "aura.nome"));
    public Ears Ears(IMicrophone microphone, WakeWordDetector detector, Func<bool>? attentive = null, Action<string>? note = null) => new(microphone, detector, _recognizers, Path.Combine(Listening, "silero_vad.onnx"),
        (text, language) => IntentRouter.Normalize(text).Length == 0 || _router.Interpret(text, language) is not null || IntentRouter.YesOrNo(text) is not null, _level, attentive: attentive, note: note);

    /// <summary>O controle do Windows: som, mídia, programas, janelas, arquivos, configurações e instalação.</summary>
    public static IEnumerable<ITool> Control(IProgramCatalog programs, TimeProvider clock, Choices choices)
    {
        var folders = Explorer.PersonalFolders(); var opener = new Explorer();
        return [.. DesktopTools.Sound(new WindowsVolume()), .. DesktopTools.Media(new WindowsMedia()), .. DesktopTools.Programs(programs, choices), .. DesktopTools.Windows(new WindowsWindows()), .. DesktopTools.Settings(opener),
            .. FileTools.Create(new FileFinder([.. folders.Select(f => f.Path)], clock), folders, opener, choices, clock), InstallTools.Create(new WinGet())];
    }

    /// <summary>Encerra a vigilância dos provedores junto com o programa.</summary>
    private sealed class Stop : IDisposable { private readonly CancellationTokenSource _s = new(); public CancellationToken Token => _s.Token; public void Dispose() => _s.Cancel(); }

    public static string Greeting(string name, DateTime now)
    {
        var part = now.Hour switch { >= 5 and < 12 => "Bom dia", < 18 and >= 12 => "Boa tarde", _ => "Boa noite" };
        return $"{part}{(string.IsNullOrWhiteSpace(name) ? "" : ", " + name.Trim())}. Estou pronto.";
    }

    public void Dispose() { for (var i = _owned.Count - 1; i >= 0; i--) try { _owned[i].Dispose(); } catch (Exception e) { Log.Write("Ao encerrar: " + e.Message); } }
}
