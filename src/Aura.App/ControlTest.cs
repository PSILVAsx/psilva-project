using System.Diagnostics;
using Aura.Core;
using Aura.Core.Desktop;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.App;

/// <summary>
/// Prova do controle do Windows, da frase ao efeito: cada passo passa pelas mesmas regras, permissões e
/// ferramentas da conversa, e confere no Windows se aconteceu. Abre e fecha programas: só roda com --controle.
/// </summary>
internal sealed class ControlTest(Action<string, Func<string>, bool> step, bool install) : IAuditLog
{
    private readonly StartMenu _programs = new();
    private readonly WindowsWindows _windows = new();
    private readonly List<string> _questions = [];
    private ToolExecutor? _executor;
    private bool _answer = true;
    public void Write(AuditEntry entry) { if (entry.Outcome.StartsWith("error", StringComparison.Ordinal)) _questions.Add(entry.Outcome); }

    private ToolResult Ask(string phrase)
    {
        var call = new IntentRouter().Interpret(phrase, Lang.Portuguese) ?? throw new InvalidOperationException($"não entendeu \"{phrase}\"");
        _executor ??= new ToolExecutor(Composition.Control(_programs, TimeProvider.System), new PermissionPolicy(), this);
        _questions.Clear();
        var result = _executor.RunAsync(call, Lang.Portuguese, (p, _) => { _questions.Add(p.Question); return Task.FromResult(_answer); }, default).GetAwaiter().GetResult();
        return _questions.FirstOrDefault(q => q.StartsWith("error", StringComparison.Ordinal)) is { } error ? throw new InvalidOperationException($"\"{phrase}\": {error}") : result;
    }
    private static bool Until(Func<bool> done, int seconds = 12) { for (var w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < seconds; Thread.Sleep(100)) if (done()) return true; return done(); }
    private static void Must(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }

    public void Run()
    {
        step("Menu Iniciar", () =>
        {
            var w = Stopwatch.StartNew(); var list = _programs.ListAsync(default).GetAwaiter().GetResult();
            Must(list.Count > 3, $"só {list.Count} programas");
            return $"{list.Count} programas em {w.ElapsedMilliseconds} ms: {string.Join(", ", list.Take(12).Select(p => p.Name))}";
        }, true);

        step("Abrir, mexer e fechar uma janela", () =>
        {
            var name = _programs.Known.Select(p => p.Name).FirstOrDefault(n => n is "Notepad" or "Bloco de Notas" or "Bloco de notas") ?? throw new InvalidOperationException("sem Bloco de Notas");
            var before = _windows.List().Select(w => w.Handle).ToHashSet(); WindowEntry? note = null;
            var open = Ask("Abre o " + name); Must(open.Ok, open.Speech);
            Must(Until(() => (note = _windows.List().FirstOrDefault(w => !before.Contains(w.Handle))) is not null), "a janela não apareceu");
            var said = note!.Program; var seen = new List<string>();
            foreach (var (phrase, state) in new[] { ("minimiza o " + said, "minimizada"), ("vai para o " + said, "normal"), ("maximiza o " + said, "maximizada") })
            {
                var r = Ask(phrase); Must(Until(() => WindowsWindows.StateOf(note.Handle) == state, 5), $"\"{phrase}\" deixou a janela {WindowsWindows.StateOf(note.Handle)}: {r.Speech}"); seen.Add(state);
            }
            _answer = false; Ask("fecha o " + said); Thread.Sleep(500); Must(WindowsWindows.StateOf(note.Handle) != "fechada", "fechou sem confirmação"); var asked = _questions[0];
            _answer = true; Ask("fecha o " + said); Must(Until(() => WindowsWindows.StateOf(note.Handle) == "fechada", 8), "não fechou");
            return $"{said}: {string.Join(", ", seen)}; com \"não\" continuou aberta; com \"sim\" fechou. Pergunta: \"{asked}\"";
        }, true);

        step("Procurar arquivo", () =>
        {
            var folder = Explorer.PersonalFolders().First(f => f.Portuguese == "Documentos").Path; var file = Path.Combine(folder, "Orçamento da prova.xlsx"); File.WriteAllText(file, "");
            try { var w = Stopwatch.StartNew(); var r = Ask("procura a planilha orçamento da prova"); Must(r.Ok && r.Speech.Contains("Orçamento da prova", StringComparison.Ordinal), r.Speech); return $"[{w.ElapsedMilliseconds} ms] {r.Speech}"; } finally { File.Delete(file); }
        }, true);

        step("Configurações", () =>
        {
            var before = _windows.List().Select(w => w.Handle).ToHashSet(); Ask("abre as configurações de som"); WindowEntry? page = null;
            Must(Until(() => (page = _windows.List().FirstOrDefault(w => !before.Contains(w.Handle))) is not null), "a janela não apareceu"); _windows.Do(page!, WindowAction.Close); return page!.Title;
        }, false);

        step("Volume", () =>
        {
            var volume = new WindowsVolume(); var old = volume.Read();
            try
            {
                Ask("volume em trinta por cento"); var set = volume.Read(); Ask("aumenta o volume"); var up = volume.Read(); Ask("tira o som"); var off = volume.Read(); Ask("volta o som"); var on = volume.Read();
                Must(set.Percent == 30 && up.Percent == 40 && off.Muted && !on.Muted, $"{set} {up} {off} {on}"); return "30%, 40%, sem som, com som";
            }
            finally { volume.Set(old.Percent); volume.Mute(old.Muted); }
        }, false);

        step("Mídia", () => { var r = Ask("o que está tocando"); return r.Speech; }, false);

        var packages = new WinGet();
        step("WinGet", () =>
        {
            Must(packages.Available, "não está neste Windows"); _answer = false; var w = Stopwatch.StartNew(); var r = Ask("instala o hyperfine");
            return $"[{w.ElapsedMilliseconds} ms] {(_questions.Count > 0 ? "perguntou: \"" + _questions[0] + "\"; com \"não\": " : "")}{r.Speech}";
        }, false);
        if (install) step("Instalar com confirmação", () =>
        {
            Must(packages.Available, "não está neste Windows"); _answer = true; var w = Stopwatch.StartNew(); var r = Ask("instala o hyperfine"); Must(r.Ok, r.Speech);
            Must(packages.IsInstalledAsync("sharkdp.hyperfine", default).GetAwaiter().GetResult(), "o WinGet não lista o programa"); return $"[{w.ElapsedMilliseconds} ms] {r.Speech}";
        }, false);
    }
}
