using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Guardian;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Voice;

namespace Aura.App;

/// <summary>Monta as peças. É o único lugar que conhece todas elas.</summary>
public sealed class Composition : IDisposable
{
    public static string Resources { get; } = AppContext.BaseDirectory;
    public static string Sounds => Path.Combine(Resources, "assets", "sons");
    public static string Listening => Path.Combine(Resources, "assets", "escuta");
    public static ModelStore Models { get; } = new(Path.Combine(Settings.Folder, "modelos"));
    public static ModelPack[] Packs => [ModelStore.HearPortuguese, ModelStore.Voice, ModelStore.HearEnglish];

    public WasapiMicrophone Microphone { get; } = new();
    public Mouth Mouth { get; }
    public AuraSession Session { get; }
    private readonly List<IDisposable> _owned = [];

    public Composition(Settings settings, IDisplay display, IShell shell)
    {
        T Own<T>(T x) where T : IDisposable { _owned.Add(x); return x; }
        var idle = TimeSpan.FromMinutes(Math.Clamp(settings.UnloadAfterMinutes, 0.5, 120)); var threads = Math.Clamp(settings.VoiceThreads, 1, Environment.ProcessorCount);
        void Level(double v) => display.Send(new LevelMessage(Math.Round(v, 2)));

        var database = Own(new AuraDatabase(Path.Combine(Settings.Folder, "aura.db")));
        var router = new IntentRouter(database);
        var executor = new ToolExecutor([.. InterfaceTools.Create(display, shell, database, router, TimeProvider.System), .. GuardianTools.Create(Own(new WindowsProbe()))], new PermissionPolicy(), database);

        Own(Microphone);
        var recognizers = Own(new Recognizers(Models, idle, threads));
        var detector = Own(new WakeWordDetector(Listening, Path.Combine(Listening, "aura.nome")));
        var ears = Own(new Ears(Microphone, detector, recognizers, Path.Combine(Listening, "silero_vad.onnx"),
            (text, language) => IntentRouter.Normalize(text).Length == 0 || router.Interpret(text, language) is not null || IntentRouter.YesOrNo(text) is not null, Level));
        Mouth = Own(new Mouth(Own(new WasapiSpeaker()), Models, Sounds, Level, idle, threads));
        Session = new AuraSession(ears, Mouth, display, router, executor);
    }

    public static string Greeting(string name, DateTime now)
    {
        var part = now.Hour switch { >= 5 and < 12 => "Bom dia", < 18 and >= 12 => "Boa tarde", _ => "Boa noite" };
        return $"{part}{(string.IsNullOrWhiteSpace(name) ? "" : ", " + name.Trim())}. Estou pronta.";
    }

    public void Dispose() { for (var i = _owned.Count - 1; i >= 0; i--) try { _owned[i].Dispose(); } catch (Exception e) { Log.Write("Ao encerrar: " + e.Message); } }
}
