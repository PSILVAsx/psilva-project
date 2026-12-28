using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Desktop;

/// <summary>Som, mídia, programas, janelas e configurações. Tudo que muda algo aqui se desfaz com outro pedido, menos fechar, que pergunta.</summary>
public static class DesktopTools
{
    private static ToolParameter Name(bool required = true) => new("name", "nome falado") { Required = required, MaxLength = 60 };
    private static readonly ToolResult Quiet = new(true, "") { Chime = true };

    public static IEnumerable<ITool> Sound(IVolumeControl volume)
    {
        ToolResult Show(ToolContext c, VolumeState s, bool speak = true) => new(true, !speak ? "" : s.Muted ? c.Say("Sem som.", "Muted.") : c.Say($"Volume em {s.Percent}%.", $"Volume at {s.Percent}%."))
        { Panel = new("volume", "Volume", [new GaugesBlock([new(s.Muted ? c.Say("Sem som", "Muted") : c.Say("Volume geral", "Master volume"), s.Percent, s.Percent + "%")])]) };
        ToolResult To(ToolContext c, double percent)
        {
            var level = (int)Math.Clamp(Math.Round(percent), 0, 100);
            volume.Set(level); if (level > 0) volume.Mute(false);
            return Show(c, volume.Read());
        }
        static ToolResult Try(ToolContext c, Func<ToolResult> work) { try { return work(); } catch (NoSoundDeviceException) { return new(false, c.Say("Não encontrei nenhum aparelho de som ligado.", "I can't find a sound device.")); } }
        yield return new DelegateTool(new("volume.read", "dizer o volume", Risk.ReadOnly), c => Try(c, () => Show(c, volume.Read())));
        yield return new DelegateTool(new("volume.set", "pôr o volume em um nível que a pessoa disse: metade é 50, máximo é 100", Risk.Reversible) { Parameters = [new("percent", "de 0 a 100", ParameterKind.Number) { Required = true, Min = 0, Max = 100 }] }, c => Try(c, () => To(c, c.Number("percent")!.Value)));
        yield return new DelegateTool(new("volume.change", "aumentar ou abaixar o volume um tanto, quando não foi dito em que nível fica; serve também para quem reclama que está alto ou baixo", Risk.Reversible) { Parameters = [new("by", "quanto; negativo abaixa", ParameterKind.Number) { Required = true, Min = -100, Max = 100 }] }, c => Try(c, () => To(c, volume.Read().Percent + c.Number("by")!.Value)));
        yield return new DelegateTool(new("volume.mute", "tirar ou devolver o som", Risk.Reversible) { Parameters = [new("on", "sem som", ParameterKind.Flag) { Required = true }] }, c => Try(c, () =>
        {
            volume.Mute(c.Flag("on"));
            return Show(c, volume.Read(), speak: !c.Flag("on"));       // sem som, falar não adiantaria
        }));
    }

    public static IEnumerable<ITool> Media(IMediaControl media)
    {
        static string Title(MediaState s) => string.IsNullOrWhiteSpace(s.Artist) ? s.Title! : $"{s.Title}, {s.Artist}";
        DelegateTool Do(string name, string description, MediaAction action, Func<MediaState, bool>? already = null) => new(new(name, description, Risk.Reversible), async (c, ct) =>
        {
            if (await media.ReadAsync(ct) is not { } state) return new(false, c.Say("Não há nada tocando que eu consiga controlar.", "There's nothing playing that I can control."));
            if (already?.Invoke(state) == true) return Quiet;
            return await media.DoAsync(action, ct) ? Quiet : new(false, c.Say("O programa que está tocando não aceitou esse comando.", "The player didn't accept that."));
        });
        yield return Do("media.play", "continuar a música ou o vídeo", MediaAction.Play, s => s.Playing);
        yield return Do("media.pause", "pausar a música ou o vídeo", MediaAction.Pause, s => !s.Playing);
        yield return Do("media.next", "pular para a próxima música", MediaAction.Next);
        yield return Do("media.previous", "voltar para a música anterior", MediaAction.Previous);
        yield return new DelegateTool(new("media.now", "dizer o que está tocando", Risk.ReadOnly), async (c, ct) =>
        {
            if (await media.ReadAsync(ct) is not { Title.Length: > 0 } s) return new(false, c.Say("Não identifiquei nada tocando.", "I can't tell what's playing."));
            return new(true, (s.Playing ? "" : c.Say("Está pausado: ", "Paused: ")) + Title(s) + ".")
            { Panel = new("media", s.Playing ? c.Say("Tocando agora", "Now playing") : c.Say("Pausado", "Paused"), [new RowsBlock([new(s.Title, Detail: s.Artist)])]) };
        });
    }

    public static IEnumerable<ITool> Programs(IProgramCatalog catalog, Choices choices)
    {
        ToolResult Launch(ToolContext c, ProgramEntry p) { catalog.Open(p); return new(true, c.Say($"Abrindo {p.Name}.", $"Opening {p.Name}.")); }
        yield return new DelegateTool(new("programs.open", "abrir um programa instalado, como navegador, Spotify ou Excel", Risk.Reversible)
        { Parameters = [Name(), new("glued", "o artigo pode ter engolido um s", ParameterKind.Flag)], Timeout = TimeSpan.FromSeconds(20) }, async (c, ct) =>
        {
            var said = c.Text("name")!; var all = await catalog.ListAsync(ct); if (NameMatcher.Browser(said) && NameMatcher.Browsers.Select(b => all.FirstOrDefault(p => NameMatcher.Score(b, p.Name) >= NameMatcher.Enough)).FirstOrDefault(p => p is not null) is { } browser) return Launch(c, browser); var ranked = NameMatcher.Rank(said, all, p => p.Name);
            if (c.Flag("glued") && NameMatcher.Rank("s" + said, all, p => p.Name) is { Count: > 0 } other && (ranked.Count == 0 || other[0].Score > ranked[0].Score)) ranked = other;
            if (ranked.Count == 0) return new(false, c.Say($"Não achei {said} entre os programas instalados. Para instalar, diga: instala, e o nome.", $"I couldn't find {said} among your programs. To install it, say install and the name.")) { AskMind = c.Heard };
            var close = ranked.TakeWhile(r => ranked[0].Score - r.Score < NameMatcher.Clear).Select(r => r.Item).DistinctBy(p => p.Name).Take(6).ToList();
            if (close.Count == 1 || ranked[0].Score == 1) return Launch(c, ranked[0].Item);
            choices.Offer([.. close.Select(p => new Choices.Item(p.Name, x => Launch(x, p)))]);
            return new(true, c.Say($"Encontrei {close.Count} parecidos: {string.Join(", ", close.Take(3).Select(p => p.Name))}. Diga qual: o primeiro, o segundo.", $"I found {close.Count} similar ones: {string.Join(", ", close.Take(3).Select(p => p.Name))}. Say which: the first one, the second one."))
            { Panel = new("choices", c.Say("Qual deles?", "Which one?"), [new RowsBlock([.. close.Select((p, i) => new Row($"{i + 1}. {p.Name}"))])]) };
        });
        DelegateTool Pick(string name, string description, bool reveal) => new(new(name, description, Risk.Reversible) { Parameters = [new("item", "posição; -1 é o último", ParameterKind.Number) { Min = -1, Max = 20 }] }, c =>
        {
            var list = choices.Current; if (list.Count == 0) return new(false, c.Say("Não tenho nenhuma lista aberta agora.", "I don't have a list open right now."));
            var at = c.Number("item") is not { } n ? choices.Focus : n < 0 ? list.Count - 1 : (int)n - 1;
            if (at < 0 || at >= list.Count) return new(false, c.Say(list.Count == 1 ? "A lista só tem um item." : $"A lista só tem {list.Count} itens.", $"The list only has {list.Count}."));
            return (reveal ? list[at].Reveal ?? list[at].Open : list[at].Open)(c);
        });
        yield return Pick("list.open", "abrir um item da última lista", false);
        yield return Pick("list.reveal", "mostrar um item da última lista na pasta", true);
    }

    public static IEnumerable<ITool> Settings(IOpener opener)
    {
        yield return new DelegateTool(new("settings.open", "abrir a página certa das configurações do Windows, para conectar fone ou aparelho, trocar som, tela, internet e o resto", Risk.Reversible) { Parameters = [new("page", "página") { Required = true, Allowed = SettingsPages.All }] },
            c => { opener.OpenSettings(c.Text("page")!); return new(true, c.Say("Abrindo as configurações.", "Opening settings.")); });
    }

    public static IEnumerable<ITool> Windows(IWindowControl windows)
    {
        // Sem nome: a janela da frente. Com nome: todas as do programa mais parecido.
        List<WindowEntry> Find(string? name)
        {
            var all = windows.List(); if (name is null) return [.. all.Take(1)];
            if (NameMatcher.Browser(name) && all.FirstOrDefault(w => NameMatcher.Browsers.Any(b => NameMatcher.Score(b, w.Program) >= NameMatcher.Enough)) is { } front) return [.. all.Where(w => w.Program == front.Program)];
            var ranked = NameMatcher.Rank(name, all, w => w.Program);
            if (ranked.Count > 0) return [.. all.Where(w => w.Program == ranked[0].Item.Program)];
            // O título costuma ser "documento - Programa"; vale qualquer um dos pedaços.
            return [.. all.Where(w => w.Title.Split([" - ", " — ", " | "], StringSplitOptions.None).Any(p => NameMatcher.Score(name, p) >= NameMatcher.Enough)).Take(1)];
        }
        static ToolResult Missing(ToolContext c) => new(false, c.Text("name") is { } n ? c.Say($"Não vi nenhuma janela de {n}.", $"I don't see a {n} window.") : c.Say("Não há nenhuma janela aberta.", "There's no window open.")) { AskMind = c.Heard && c.Text("name") is not null };
        DelegateTool Do(string name, string description, WindowAction action) => new(new(name, description, Risk.Reversible) { Parameters = [Name(false)] }, c =>
        {
            var found = Find(c.Text("name")); if (found.Count == 0) return Missing(c);
            var targets = action == WindowAction.Minimize ? found : found.Take(1);
            return targets.Select(w => windows.Do(w, action)).ToList().Contains(true) ? Quiet : new(false, c.Say("O Windows não deixou mexer nessa janela.", "Windows didn't let me change that window."));
        });
        yield return Do("windows.focus", "trazer para a frente uma janela que já está aberta; para abrir um programa, use programs.open", WindowAction.Focus);
        yield return Do("windows.minimize", "minimizar uma janela", WindowAction.Minimize);
        yield return Do("windows.maximize", "maximizar uma janela", WindowAction.Maximize);
        yield return new DelegateTool(new("windows.desktop", "mostrar a área de trabalho", Risk.Reversible), _ => { windows.MinimizeAll(); return Quiet; });
        yield return new DelegateTool(new("windows.list", "listar as janelas abertas", Risk.ReadOnly), c =>
        {
            var groups = windows.List().GroupBy(w => w.Program).ToList(); if (groups.Count == 0) return Missing(c);
            return new(true, c.Say($"{(groups.Count == 1 ? "Um programa aberto" : $"{groups.Count} programas abertos")}: {string.Join(", ", groups.Take(5).Select(g => g.Key))}.", $"{groups.Count} open: {string.Join(", ", groups.Take(5).Select(g => g.Key))}."))
            { Panel = new("windows", c.Say("Janelas abertas", "Open windows"), [new RowsBlock([.. groups.Take(8).Select(g => new Row(g.Key, g.Count() > 1 ? g.Count().ToString(Lang.Culture(c.Language)) : null, g.First().Title == g.Key ? null : Shorten(g.First().Title)))])]) };
        });
        yield return new ConfirmedTool(new("windows.close", "fechar, tirar da frente ou sumir com um programa aberto", Risk.Sensitive) { Parameters = [Name(false)] }, (c, _) =>
        {
            var found = Find(c.Text("name")); if (found.Count == 0) return Task.FromResult(Prepared.Done(Missing(c)));
            var program = found[0].Program;
            return Task.FromResult(Prepared.Ask(new(found.Count == 1 ? c.Say($"Fechar {program}?", $"Close {program}?") : c.Say($"Fechar as {found.Count} janelas de {program}?", $"Close all {found.Count} {program} windows?"), _ =>
            {
                // É o mesmo que clicar no X: se houver algo sem salvar, o próprio programa pergunta.
                var closed = found.Count(w => windows.Do(w, WindowAction.Close));
                return Task.FromResult(closed > 0 ? Quiet : new ToolResult(false, c.Say("Essa janela já não estava aberta.", "That window was already gone.")));
            })));
        });
    }

    internal static string Shorten(string s, int most = 60) => s.Length <= most ? s : s[..(most - 1)].TrimEnd() + "…";
}
