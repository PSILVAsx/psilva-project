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
        _executor ??= new ToolExecutor(Composition.Control(_programs, TimeProvider.System, new(TimeProvider.System)), new PermissionPolicy(), this);
        _questions.Clear();
        var result = _executor.RunAsync(call, Lang.Portuguese, (p, _) => { _questions.Add(p.Question); return Task.FromResult(_answer); }, default).GetAwaiter().GetResult();
        return _questions.FirstOrDefault(q => q.StartsWith("error", StringComparison.Ordinal)) is { } error ? throw new InvalidOperationException($"\"{phrase}\": {error}") : result;
    }
    private static bool Until(Func<bool> done, int seconds = 12) { for (var w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < seconds; Thread.Sleep(100)) if (done()) return true; return done(); }
    private static void Must(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }

    /// <summary>Abre uma página que toca um som gerado na hora e se anuncia ao Windows como um tocador de música.</summary>
    private static string PlayingPage(Func<string> check)
    {
        const string page = """
            <script>
            const n = 8000 * 60, b = new DataView(new ArrayBuffer(44 + n)), t = (p, s) => [...s].forEach((c, i) => b.setUint8(p + i, c.charCodeAt(0)));
            t(0, 'RIFF'); b.setUint32(4, 36 + n, true); t(8, 'WAVEfmt '); b.setUint32(16, 16, true); b.setUint16(20, 1, true); b.setUint16(22, 1, true); b.setUint32(24, 8000, true); b.setUint32(28, 8000, true); b.setUint16(32, 1, true); b.setUint16(34, 8, true); t(36, 'data'); b.setUint32(40, n, true);
            for (let i = 0; i < n; i++) b.setUint8(44 + i, 128 + 30 * Math.sin(i / 4));
            const a = new Audio(URL.createObjectURL(new Blob([b.buffer], { type: 'audio/wav' }))), m = navigator.mediaSession, nome = x => m.metadata = new MediaMetadata({ title: x, artist: 'Teste da Aura' });
            a.loop = true; nome('Primeira'); m.setActionHandler('play', () => a.play()); m.setActionHandler('pause', () => a.pause()); m.setActionHandler('nexttrack', () => nome('Segunda')); m.setActionHandler('previoustrack', () => nome('Primeira')); a.play();
            </script>
            """;
        return Sta.RunAsync(() =>
        {
            var folder = Directory.CreateTempSubdirectory("aura-midia-").FullName; Exception? failure = null; var said = "";
            using var form = new Form { Text = "Teste de mídia", Width = 300, Height = 200 }; using var web = new Microsoft.Web.WebView2.WinForms.WebView2 { Dock = DockStyle.Fill }; form.Controls.Add(web);
            form.Shown += async (_, _) =>
            {
                try
                {
                    var environment = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, folder, new("--autoplay-policy=no-user-gesture-required"));
                    await web.EnsureCoreWebView2Async(environment); web.CoreWebView2.NavigateToString(page); said = await Task.Run(check);
                }
                catch (Exception e) { failure = e; }
                finally { form.Close(); }
            };
            Application.Run(form);
            return failure is null ? said : throw new InvalidOperationException(failure.Message, failure);
        }).GetAwaiter().GetResult();
    }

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

        step("Mídia parada", () => Ask("o que está tocando").Speech, false);
        step("Mídia", () => PlayingPage(() =>
        {
            ToolResult now = new(false, ""); Must(Until(() => (now = Ask("o que está tocando")).Ok, 20), "o Windows não viu a página tocando: " + now.Speech);
            var media = new WindowsMedia(); bool Playing() => media.ReadAsync(default).GetAwaiter().GetResult() is { Playing: true };
            Must(Until(Playing, 5), "não consta como tocando");
            Ask("pausa a música"); Must(Until(() => !Playing(), 5), "não pausou"); Ask("pausa a música"); Must(!Playing(), "o segundo \"pausa\" voltou a tocar");
            Ask("continua"); Must(Until(Playing, 5), "não continuou"); Ask("próxima música"); Must(Until(() => Ask("o que está tocando").Speech.Contains("Segunda", StringComparison.Ordinal), 5), "não passou para a próxima");
            return $"\"{now.Speech}\"; pausou, continuou e passou para \"{Ask("o que está tocando").Speech}\"";
        }), false);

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
        var pc = new Aura.Core.Care.ICaretaker[] { new Caretaker() }[0]; IReadOnlyList<Aura.Core.Care.InstalledProgram> Programs() => pc.ProgramsAsync(default).GetAwaiter().GetResult();
        step("Programas instalados", () => { var all = Programs(); Must(all.Count > 3, "lista vazia"); return $"{all.Count} programas, {all.Count(p => p.SizeMb > 0)} com tamanho, {all.Count(p => p.LastUse is not null)} com data de uso, maior: {all.MaxBy(p => p.SizeMb)!.Name}"; }, true);
        step("Desinstalar", () =>
        {
            if (!install || Programs().FirstOrDefault(p => p.Name.Contains("hyperfine", StringComparison.OrdinalIgnoreCase)) is not { } one) return "nada para remover aqui";
            var w = Stopwatch.StartNew(); Must(pc.UninstallAsync(one, default).GetAwaiter().GetResult(), $"{one.Name} ({one.Code}) continua instalado"); return $"[{w.ElapsedMilliseconds} ms] {one.Name} saiu";
        }, false);
        step("O que daria para limpar", () => { var w = Stopwatch.StartNew(); var junk = Aura.Core.Care.JunkSweeper.Find(pc.Places(), DateTime.UtcNow, default); return $"[{w.ElapsedMilliseconds} ms] {pc.Places().Count} lugares, {junk.Sum(j => j.Files.Count)} arquivos, {junk.Sum(j => j.Bytes) >> 20} MB; lixeira: {pc.Bin()?.Items.ToString() ?? "sem leitura"} itens; abrem com o Windows: {pc.Startup().Count}"; }, true);
        step("Limpar", () =>
        {
            // Uma pasta de teste com um arquivo velho, um novo e um em uso; mais um atalho para fora dela.
            var root = Path.Combine(Path.GetTempPath(), $"aura-limpeza-{Guid.NewGuid():N}"); var old = Path.Combine(root, "sub", "velho.tmp"); var fresh = Path.Combine(root, "novo.tmp"); var busy = Path.Combine(root, "em-uso.tmp"); Directory.CreateDirectory(Path.GetDirectoryName(old)!);
            try
            {
                foreach (var f in new[] { old, fresh, busy }) File.WriteAllText(f, "teste"); foreach (var f in new[] { old, busy }) { File.SetCreationTimeUtc(f, DateTime.UtcNow.AddDays(-9)); File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-9)); }
                using var held = new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.Read); var junk = Aura.Core.Care.JunkSweeper.Find([new("temp", "teste", root, TimeSpan.FromDays(2))], DateTime.UtcNow, default); var (freed, kept) = Aura.Core.Care.JunkSweeper.Delete(junk, default);
                Must(!File.Exists(old) && !Directory.Exists(Path.GetDirectoryName(old)) && File.Exists(fresh) && File.Exists(busy) && freed == 5 && kept == 1, $"saiu {freed}, ficou {kept}"); return "só o velho saiu; o novo e o que estava em uso ficaram";
            }
            finally { Directory.Delete(root, true); }
        }, true);
        step("Segurança", () =>
        {
            var state = pc.SecurityAsync(default).GetAwaiter().GetResult(); var running = pc.RunningAsync(default).GetAwaiter().GetResult(); var mine = Caretaker.Signed(Environment.ProcessPath!); var shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PowerShell\7\pwsh.exe"); bool? theirs = File.Exists(shell) ? Caretaker.Signed(shell) : true;
            Must(mine == false, $"a AURA não é assinada, e a leitura disse {mine}"); Must(theirs == true, $"o PowerShell é assinado, e a leitura disse {theirs}");
            return $"antivírus: {state.Antivirus ?? "não informado"}, ativo: {state.Active?.ToString() ?? "sem leitura"}; {running.Count} programas examinados, {running.Count(p => p.Signed == true)} assinados; o antivírus sobre a AURA: {pc.IsThreatAsync(Environment.ProcessPath!, default).GetAwaiter().GetResult()?.ToString() ?? "não respondeu"}";
        }, true);
    }
}
