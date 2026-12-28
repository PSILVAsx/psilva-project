using System.Globalization;
using System.Text.Json;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Tuning;

/// <summary>Os ajustes do Windows, por chamadas próprias dele. Cada nome é um item de <see cref="PcTuning.Items"/>.</summary>
public interface IPcSettings
{
    /// <returns>O valor atual, ou nulo se este computador não tem o ajuste.</returns>
    string? Read(string item);
    /// <summary>Muda e deixa valendo. Lança <see cref="PcSettingException"/> se o Windows recusar.</summary>
    void Write(string item, string value);
    /// <summary>As taxas da tela principal na resolução atual, em hertz.</summary>
    IReadOnlyList<int> Rates();
    /// <summary>Muda só por agora: ao reiniciar, volta o que estava guardado.</summary>
    void TryRate(int hertz);
}
public sealed class PcSettingException(string message) : Exception(message);

/// <param name="Values">O que é aceito. Vazio: um número entre Min e Max.</param>
public sealed record PcItem(string Id, string Pt, string En, string[] Values, int Min = 0, int Max = 0);

/// <summary>
/// Configura o Windows por voz. A lista de ajustes é fechada e está aqui; o cérebro escolhe um item dela, e nunca escreve comando nem chave de registro.
/// O valor de antes fica guardado, e "volta como era" desfaz.
/// </summary>
public sealed class PcTuning(IPcSettings pc, Func<string?> load, Action<string?> save, Action<string> tell, TimeSpan? trial = null)
{
    private static readonly string[] Switch = ["on", "off"];
    public static readonly IReadOnlyList<PcItem> Items =
    [
        new("theme", "tema", "theme", ["dark", "light"]), new("refresh", "taxa da tela", "screen refresh rate", [], 24, 1000), new("power", "plano de energia", "power plan", ["saver", "balanced", "performance"]),
        new("screen.off", "tempo para apagar a tela", "time to turn off the screen", [], 0, 600), new("sleep", "tempo para o PC dormir", "time to sleep", [], 0, 600),
        new("mouse.acceleration", "aceleração do mouse", "mouse acceleration", Switch), new("mouse.speed", "velocidade do mouse", "mouse speed", [], 1, 20),
        new("game.mode", "modo de jogo", "game mode", Switch), new("game.recording", "gravação do Windows em segundo plano", "Windows background recording", Switch),
        new("extensions", "final do nome dos arquivos", "file name extensions", Switch), new("hidden", "arquivos ocultos", "hidden files", Switch), new("transparency", "transparência", "transparency", Switch), new("animations", "animações", "animations", Switch), new("taskbar", "ícones da barra de tarefas", "taskbar icons", ["left", "center"]),
    ];
    /// <summary>Conjuntos de quem entende. "max" é a maior taxa que a tela aceita.</summary>
    private static readonly Dictionary<string, (string Item, string Value)[]> Presets = new()
    {
        ["gaming"] = [("game.mode", "on"), ("game.recording", "off"), ("mouse.acceleration", "off"), ("power", "performance"), ("refresh", "max")],
        ["light"] = [("transparency", "off"), ("animations", "off"), ("game.recording", "off")],
        ["quiet"] = [("power", "balanced"), ("screen.off", "10"), ("sleep", "30")],
    };

    private readonly Lock _gate = new(); private (int From, int To, CancellationTokenSource Stop)? _trial;

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("pc.set", "mudar um ajuste do Windows: tema escuro ou claro, plano de energia, aceleração do mouse, modo de jogo, final do nome dos arquivos, arquivos ocultos, transparência, animações, barra de tarefas", Risk.Reversible)
        { Parameters = [new("item", "o ajuste") { Required = true, Allowed = [.. Items.Where(i => i.Values.Length > 0).Select(i => i.Id)] }, new("value", "o valor") { Required = true, Allowed = [.. Items.SelectMany(i => i.Values).Distinct()] }] }, c => Set(c, c.Text("value")!));
        // Número separado: com texto livre, o cérebro deixava o valor vazio.
        yield return new DelegateTool(new("pc.number", "mudar um ajuste do Windows que é um número: hertz do monitor, minutos até a tela apagar, minutos até o computador dormir, velocidade do mouse", Risk.Reversible)
        { Parameters = [new("item", "refresh: hertz do monitor, para a imagem ficar mais fluida. screen.off: só a tela apaga. sleep: o computador dorme. mouse.speed: rapidez do ponteiro (tirar ou pôr aceleração é pc.set)") { Required = true, Allowed = [.. Items.Where(i => i.Values.Length == 0).Select(i => i.Id)] }, new("number", "hertz (999 é a maior taxa que a tela aceita), minutos (0 é nunca) ou velocidade de 1 a 20 (10 é o normal; lento demais, use 14; rápido demais, 6)", ParameterKind.Number) { Required = true }] },
            c => Set(c, c.Number("number") is { } n && n >= 0 && n < 100000 ? c.Text("item") == "refresh" && n >= 999 ? "max" : Math.Round(n).ToString(CultureInfo.InvariantCulture) : ""));
        yield return new ConfirmedTool(new("pc.preset", "deixar o Windows pronto para um uso: jogos, PC mais leve ou economia de energia", Risk.Sensitive) { Parameters = [new("kind", "gaming é para jogos; light deixa o Windows mais leve, sem enfeites; quiet economiza energia") { Required = true, Allowed = [.. Presets.Keys] }] }, (c, _) => Task.FromResult(Prepare(c)));
        yield return new DelegateTool(new("pc.undo", "voltar os ajustes do Windows que a Aura mudou para como eram antes", Risk.Reversible), Undo);
        yield return new DelegateTool(new("pc.keep", "manter a nova taxa da tela, quando a pessoa diz que a imagem ficou boa", Risk.Reversible), Keep);
        yield return new DelegateTool(new("pc.show", "mostrar como estão os ajustes do Windows que a Aura sabe mudar", Risk.ReadOnly), Show);
    }

    private static PcItem Item(string id) => Items.First(i => i.Id == id);
    private static string Name(ToolContext c, PcItem i) => c.Say(i.Pt, i.En);
    private static string Ending(PcItem i) => i.Id switch { "game.mode" => "o", "animations" => "as", _ => "a" };
    internal static string Said(ToolContext c, PcItem i, string? value) => (i.Id, value) switch
    {
        (_, null) => c.Say("não disponível", "not available"), ("extensions" or "hidden", "on") => c.Say(i.Id == "hidden" ? "à mostra" : "visível", "shown"), ("extensions" or "hidden", "off") => c.Say(i.Id == "hidden" ? "escondidos" : "escondido", "hidden"),
        (_, "on") => c.Say("ligad" + Ending(i), "on"), (_, "off") => c.Say("desligad" + Ending(i), "off"),
        (_, "dark") => c.Say("escuro", "dark"), (_, "light") => c.Say("claro", "light"), (_, "saver") => c.Say("economia", "power saver"), (_, "balanced") => c.Say("equilibrado", "balanced"), (_, "performance") => c.Say("alto desempenho", "high performance"), (_, "left") => c.Say("à esquerda", "on the left"), (_, "center") => c.Say("no centro", "centered"),
        ("refresh", _) => value + " Hz", ("screen.off" or "sleep", "0") => c.Say("nunca", "never"), ("screen.off" or "sleep", _) => value + " min", ("theme", _) => c.Say("misto", "mixed"), ("power", _) => c.Say("plano do fabricante", "manufacturer's plan"), _ => value!,
    };

    /// <returns>O valor aceito, ou nulo.</returns>
    private string? Accept(PcItem i, string value)
    {
        value = value.Trim().ToLowerInvariant();
        if (i.Id == "refresh") { var all = pc.Rates(); if (all.Count == 0) return null; return value == "max" ? all.Max().ToString(CultureInfo.InvariantCulture) : int.TryParse(value.Replace("hz", "").Trim(), out var hz) && all.OrderBy(r => Math.Abs(r - hz)).First() is var near && Math.Abs(near - hz) <= 2 ? near.ToString(CultureInfo.InvariantCulture) : null; }
        if (i.Values.Length > 0) return i.Values.Contains(value) ? value : null; return int.TryParse(value, out var n) && n >= i.Min && n <= i.Max ? n.ToString(CultureInfo.InvariantCulture) : null;
    }

    private Dictionary<string, string> Before() { try { return load() is { Length: > 0 } s ? JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [] : []; } catch (JsonException) { return []; } }
    private void Remember(string item, string was) { var b = Before(); if (b.TryAdd(item, was)) save(JsonSerializer.Serialize(b)); }

    /// <summary>Guarda o que havia, muda e confere se o Windows aceitou.</summary>
    private void Change(string item, string was, string value) { Remember(item, was); pc.Write(item, value); if (pc.Read(item) != value) throw new PcSettingException("o Windows não manteve a mudança"); }

    private ToolResult Set(ToolContext c, string wanted)
    {
        var i = Item(c.Text("item")!); if (pc.Read(i.Id) is not { } was) return new(false, c.Say($"Este computador não me deixa ver {Name(c, i)}.", $"This computer won't let me read the {Name(c, i)}."));
        if (Accept(i, wanted) is not { } value)
            return new(false, i.Id == "refresh" ? c.Say($"A sua tela aceita {string.Join(", ", pc.Rates().Order())} hertz nesta resolução. Se falta a taxa que você esperava, confira se o cabo é DisplayPort ou HDMI novo.", $"Your screen takes {string.Join(", ", pc.Rates().Order())} hertz at this resolution. If the one you expected is missing, check that the cable is DisplayPort or a recent HDMI.") : c.Say($"Não entendi o valor para {Name(c, i)}.", $"I didn't get the value for {Name(c, i)}."));
        if (value == was) return new(true, c.Say($"Já estava assim: {Name(c, i)}, {Said(c, i, was)}.", $"It was already like that: {Name(c, i)}, {Said(c, i, was)}."));
        try { if (i.Id == "refresh") return new(true, Try(c, int.Parse(was, CultureInfo.InvariantCulture), int.Parse(value, CultureInfo.InvariantCulture))); Change(i.Id, was, value); }
        catch (PcSettingException e) { return new(false, c.Say($"O Windows não aceitou mudar {Name(c, i)}: {e.Message}.", $"Windows refused to change the {Name(c, i)}.")); }
        return new(true, c.Say($"Pronto: {Name(c, i)}, {Said(c, i, value)}. Antes era {Said(c, i, was)}.", $"Done: {Name(c, i)}, {Said(c, i, value)}. It was {Said(c, i, was)}.")) { Panel = Changes(c, [(i, was, value)]) };
    }

    private static Panel Changes(ToolContext c, IReadOnlyList<(PcItem Item, string Was, string Now)> all) => new("pc-ajustes", c.Say("Ajustes", "Settings"), [new RowsBlock([.. all.Select(x => new Row(x.Item.Id == "refresh" ? c.Say("Taxa da tela", "Refresh rate") : char.ToUpperInvariant(Name(c, x.Item)[0]) + Name(c, x.Item)[1..], Said(c, x.Item, x.Now), c.Say("antes: ", "before: ") + Said(c, x.Item, x.Was)))])]);

    /// <summary>Uma taxa errada pode deixar a tela preta, e a pessoa sem ver como desfazer: sem um "pode manter", volta sozinha.</summary>
    private string Try(ToolContext c, int from, int to)
    {
        var wait = trial ?? TimeSpan.FromSeconds(30); CancellationTokenSource stop = new(); int first;
        lock (_gate) { first = _trial?.From ?? from; _trial?.Stop.Cancel(); pc.TryRate(to); _trial = (first, to, stop); }
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(wait, stop.Token); } catch (OperationCanceledException) { return; }
            lock (_gate) { if (_trial?.Stop != stop) return; _trial = null; try { pc.TryRate(first); } catch (PcSettingException) { return; } } tell(c.Say($"Ninguém confirmou, então voltei a tela para {first} hertz.", $"Nobody confirmed, so I put the screen back to {first} hertz."));
        });
        return c.Say($"Tela em {to} hertz. Se a imagem está boa, diga: pode manter. Sem resposta, volto para {first} em {wait.TotalSeconds:0} segundos.", $"Screen at {to} hertz. If the picture is fine, say: keep it. Otherwise I go back to {first} in {wait.TotalSeconds:0} seconds.");
    }

    private ToolResult Keep(ToolContext c)
    {
        lock (_gate)
        {
            if (_trial is not { } t) return new(false, c.Say("Não há nada esperando confirmação.", "Nothing is waiting for confirmation.")); t.Stop.Cancel(); _trial = null;
            try { Remember("refresh", t.From.ToString(CultureInfo.InvariantCulture)); pc.Write("refresh", t.To.ToString(CultureInfo.InvariantCulture)); return new(true, c.Say($"Mantido em {t.To} hertz.", $"Kept at {t.To} hertz.")); }
            catch (PcSettingException e) { return new(false, c.Say($"O Windows não guardou a taxa: {e.Message}.", "Windows didn't save the rate.")); }
        }
    }

    private Prepared Prepare(ToolContext c)
    {
        var todo = new List<(PcItem Item, string Was, string Now)>(); var skipped = new List<PcItem>();
        foreach (var (id, wanted) in Presets[c.Text("kind")!]) { var i = Item(id); if (pc.Read(id) is not { } was || Accept(i, wanted) is not { } value) { skipped.Add(i); continue; } if (was != value) todo.Add((i, was, value)); }
        if (todo.Count == 0) return Prepared.Done(new(true, c.Say("O Windows já está assim: não precisei mudar nada.", "Windows is already like that: nothing to change.")));
        string One((PcItem Item, string Was, string Now) x) => $"{Name(c, x.Item)}: {Said(c, x.Item, x.Now)}";
        return Prepared.Ask(new(c.Say($"Vou mudar {(todo.Count == 1 ? "um ajuste" : todo.Count + " ajustes")}: {string.Join("; ", todo.Select(One))}. Posso?", $"I'll change {todo.Count} setting{(todo.Count == 1 ? "" : "s")}: {string.Join("; ", todo.Select(One))}. OK?"), _ =>
        {
            var done = new List<(PcItem Item, string Was, string Now)>(); var failed = new List<string>(); var rate = "";
            foreach (var x in todo) try { if (x.Item.Id == "refresh") rate = " " + Try(c, int.Parse(x.Was, CultureInfo.InvariantCulture), int.Parse(x.Now, CultureInfo.InvariantCulture)); else Change(x.Item.Id, x.Was, x.Now); done.Add(x); } catch (PcSettingException) { failed.Add(Name(c, x.Item)); }
            var speech = (done.Count == 0 ? c.Say("O Windows não aceitou.", "Windows refused.") : c.Say("Pronto. Para desfazer, diga: volta o Windows como era.", "Done. To undo, say: put Windows back.")) + (failed.Count > 0 ? c.Say($" Não deu para mudar {string.Join(" nem ", failed)}.", $" I couldn't change {string.Join(" or ", failed)}.") : "") + rate;
            return Task.FromResult(new ToolResult(done.Count > 0, speech) { Panel = done.Count > 0 ? Changes(c, done) : null });
        }));
    }

    private ToolResult Undo(ToolContext c)
    {
        lock (_gate) if (_trial is { } t) { t.Stop.Cancel(); _trial = null; try { pc.TryRate(t.From); } catch (PcSettingException) { /* o de baixo ainda tenta */ } }
        var before = Before(); var back = before.ToArray(); if (back.Length == 0) return new(true, c.Say("Não há ajuste meu para desfazer.", "There's no change of mine to undo."));
        var done = new List<(PcItem Item, string Was, string Now)>(); var failed = new List<string>();
        foreach (var (id, was) in back) { if (Items.FirstOrDefault(i => i.Id == id) is not { } i) { before.Remove(id); continue; } try { var now = pc.Read(id) ?? ""; pc.Write(id, was); before.Remove(id); done.Add((i, now, was)); } catch (PcSettingException) { failed.Add(Name(c, i)); } }
        save(before.Count == 0 ? null : JsonSerializer.Serialize(before));
        return new(failed.Count == 0, (done.Count > 0 ? c.Say($"Voltei como era: {string.Join(", ", done.Select(d => Name(c, d.Item)))}.", $"Back to how it was: {string.Join(", ", done.Select(d => Name(c, d.Item)))}.") : "") + (failed.Count > 0 ? c.Say($" Não consegui voltar {string.Join(" nem ", failed)}.", $" I couldn't restore {string.Join(" or ", failed)}.") : "")) { Panel = done.Count > 0 ? Changes(c, done) : null };
    }

    private ToolResult Show(ToolContext c)
    {
        var all = Items.Select(i => (Item: i, Now: pc.Read(i.Id))).Where(x => x.Now is not null).ToArray(); var text = string.Join("; ", all.Select(x => $"{Name(c, x.Item)}: {Said(c, x.Item, x.Now)}"));
        var rates = pc.Rates(); var slow = rates.Count > 0 && all.FirstOrDefault(x => x.Item.Id == "refresh").Now is { } hz && int.TryParse(hz, out var now) && now < rates.Max() - 2 ? c.Say($" A sua tela está em {now} hertz e aceita {rates.Max()}.", $" Your screen is at {now} hertz and takes {rates.Max()}.") : "";
        return new(true, c.Say("Os ajustes estão na tela.", "The settings are on screen.") + slow) { Notes = text + "." + slow, NotesFrom = c.Say("ajustes do Windows", "Windows settings"), Panel = new("pc-ajustes", c.Say("Ajustes", "Settings"), [new RowsBlock([.. all.Select(x => new Row(char.ToUpperInvariant(Name(c, x.Item)[0]) + Name(c, x.Item)[1..], Said(c, x.Item, x.Now)))])]) };
    }
}
