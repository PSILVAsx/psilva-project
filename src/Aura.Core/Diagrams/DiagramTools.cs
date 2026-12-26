using Aura.Core.Intents;
using Aura.Core.Display;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Diagrams;

public sealed record SavedDiagram(long Id, long? Project, Diagram Diagram, DateTimeOffset At);
public interface IDiagrams
{
    IReadOnlyList<SavedDiagram> Diagrams { get; }
    /// <summary>Um diagrama com o mesmo nome no mesmo projeto é atualizado.</summary>
    void SaveDiagram(Diagram diagram, long? project, DateTimeOffset at);
    void DeleteDiagram(long id);
}

/// <summary>Desenhar por voz. Mudanças simples são feitas aqui, na hora; o resto vai ao cérebro, que só devolve a descrição.</summary>
public sealed class DiagramTools(Board board, IDrafter drafter, IDiagrams saved, IMemories memory, string folder, TimeProvider clock)
{
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(4);

    public IEnumerable<ITool> Create()
    {
        ToolParameter Name(bool must = false) => new("name", "nome do diagrama") { MaxLength = 120, Required = must };

        yield return new DelegateTool(new("diagram.draw", "desenhar um diagrama novo na tela: processo ou fluxo, sequência, mapa mental, organograma, arquitetura, mapa de histórias, cronograma", Risk.Reversible)
        { Parameters = [new("kind", "flow: passos e decisões; sequence: mensagens entre partes; mind: ideias em volta de um tema; structure: partes ligadas; stories: mapa de histórias por entrega; schedule: cronograma de tarefas") { Allowed = DiagramKind.All }], Timeout = Patience }, (c, ct) => DraftAsync(c, null, ct));

        yield return new DelegateTool(new("diagram.change", "mudar o diagrama que está na tela, do jeito que a pessoa pediu", Risk.Reversible) { Timeout = Patience }, (c, ct) => ChangeAsync(c, ct));

        yield return new DelegateTool(new("diagram.edit", "mudar um passo do diagrama", Risk.Reversible)
        { Parameters = [new("how", "o que fazer") { Required = true, Allowed = ["before", "after", "remove", "rename", "days", "start", "move"] }, new("at", "qual passo") { Required = true }, new("text", "texto novo")], Timeout = Patience }, (c, ct) =>
        {
            if (!board.Shown || board.Current is not { } d) return Task.FromResult(None(c));
            string at = c.Text("at")!, text = c.Text("text") ?? ""; var changed = c.Text("how") switch { "before" => d.Insert(text, at, true), "after" => d.Insert(text, at, false), "remove" => d.Remove(at), "days" => d.Last(at, text), "move" => d.Move(at, text, c.Language), "start" => d.Kind == DiagramKind.Schedule && SpokenDate.In(at, Today) is { } day ? d with { Start = Workdays.OnOrAfter(day) } : null, _ => d.Rename(at, text) };
            // Não achou o passo ou há mais de um jeito de fazer: o cérebro lê a frase inteira.
            if (changed is null) return ChangeAsync(c, ct);
            board.Put(changed); return Task.FromResult(d.Kind == DiagramKind.Schedule && c.Text("how") != "rename" ? new ToolResult(true, Ends(c, changed)) : new(true, "") { Chime = true });
        });

        yield return new DelegateTool(new("diagram.undo", "desfazer a última mudança do diagrama", Risk.Reversible), c =>
            !board.Shown ? None(c) : board.Undo() ? new(true, "") { Chime = true } : new(false, c.Say("Não há mudança para desfazer.", "There's nothing to undo.")));

        yield return new DelegateTool(new("diagram.close", "tirar o diagrama da tela", Risk.Reversible), c => { if (!board.Shown) return None(c); board.Hide(); return new(true, "") { Chime = true }; });

        yield return new DelegateTool(new("diagram.save", "salvar em arquivo o diagrama que está na tela", Risk.Reversible) { Parameters = [new("format", "formato, só se a pessoa disser") { Allowed = Export.All }] }, Save);

        yield return new DelegateTool(new("diagram.open", "abrir um diagrama já salvo, ou listar os salvos", Risk.Reversible) { Parameters = [Name()] }, c =>
        {
            if (c.Text("name") is not { } name)
            {
                if (!board.Shown && board.Show()) return new(true, "") { Chime = true };
                return List(c);
            }
            if (Match(name) is not { } one) return new(false, c.Say($"Não achei um diagrama salvo com o nome {name}. Se quiser um novo, diga: desenha o fluxo.", $"I couldn't find a saved diagram called {name}. For a new one, say: draw the flow.")) { AskMind = true };
            board.Put(one.Diagram, fresh: true); return new(true, c.Say($"Aqui está: {one.Diagram.Title}.", $"Here it is: {one.Diagram.Title}."));
        });
        yield return new DelegateTool(new("diagram.list", "listar os diagramas salvos", Risk.ReadOnly), List);

        yield return new ConfirmedTool(new("diagram.delete", "apagar um diagrama salvo", Risk.Sensitive) { Parameters = [Name(true)] }, (c, _) => Task.FromResult(Match(c.Text("name")!) is not { } one
            ? Prepared.Done(new(false, c.Say("Não achei esse diagrama entre os salvos.", "I couldn't find that saved diagram.")))
            : Prepared.Ask(new(c.Say($"Esqueço o diagrama {one.Diagram.Title}? Os arquivos na pasta Documentos continuam lá.", $"Forget the diagram {one.Diagram.Title}? The files in Documents stay there."), _ => { saved.DeleteDiagram(one.Id); return Task.FromResult(new ToolResult(true, c.Say("Apagado.", "Deleted."))); }))));
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    /// <summary>A data que a pessoa disse vale mais que a que o modelo escreveu, e a dele só vale se ela falou em alguma: sozinho, ele inventa. Sem nenhuma, o próximo dia útil.</summary>
    private Diagram Dated(Diagram d, string said, Diagram? current) => d.Kind != DiagramKind.Schedule ? d : d with { Start = Workdays.OnOrAfter(SpokenDate.Start(said, Today) ?? (SpokenDate.In(said, Today) is null ? null : d.Start) ?? current?.Start ?? Today.AddDays(1)) };
    private static string Spoken(ToolContext c, DateOnly d) => c.Language == Lang.English ? d.ToString("MMMM d", System.Globalization.CultureInfo.InvariantCulture) : d.ToString(d.Day == 1 ? "'primeiro de' MMMM" : "d 'de' MMMM", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
    private static string Ends(ToolContext c, Diagram d) => c.Say($"Agora termina em {Spoken(c, Schedule.End(d))}.", $"Now it ends on {Spoken(c, Schedule.End(d))}.");

    // Contado aqui: o modelo dizia ter estimado o que a pessoa falou.
    private static string Guessed(ToolContext c, Diagram d, Diagram? before) => before is null && System.Text.RegularExpressions.Regex.Count(IntentRouter.Normalize(c.Said), @"\b(?:dias?|semanas?|mes|meses|days?|weeks?|months?)\b") < d.Nodes.Count(n => n.Days > 0)
        ? c.Say(" As durações que você não disse são estimativas minhas.", " The durations you didn't say are my estimates.") : "";

    // Sem diagrama na tela a frase podia ser outra coisa: "coloca uma pausa depois dessa música".
    private static ToolResult None(ToolContext c) => new(false, c.Say("Não há diagrama na tela. Diga, por exemplo: desenha o fluxo de aprovação de compras.", "There's no diagram on screen. Say, for example: draw the purchase approval flow.")) { AskMind = true };

    private Task<ToolResult> ChangeAsync(ToolContext c, CancellationToken cancellation) => board is { Shown: true, Current: { } d } ? DraftAsync(c, d, cancellation) : Task.FromResult(None(c));

    private async Task<ToolResult> DraftAsync(ToolContext c, Diagram? current, CancellationToken cancellation)
    {
        if (drafter.Unavailable(c.Language) is { } no) return no;
        board.Send(new CaptionMessage("notice", c.Say(current is null ? "Desenhando" : "Mudando o diagrama", current is null ? "Drawing" : "Changing the diagram")));
        try
        {
            // Ao mudar, o atual fica na tela até o novo estar inteiro: ver tudo sumir e voltar confunde.
            var draft = await drafter.DraftAsync(new(new(c.Said, c.Language), c.Text("kind") ?? current?.Kind, current), d => { if (current is null && !cancellation.IsCancellationRequested) board.Sketch(Dated(d.Heed(c.Said, null), c.Said, null)); }, cancellation);
            if (draft.Diagram is not { } done)
            { board.Restore(); return new(false, draft.Note is { Length: > 0 } why ? why : c.Say("Não consegui montar esse diagrama. Conta os passos na ordem, que eu desenho.", "I couldn't build that diagram. Tell me the steps in order and I'll draw it.")); }
            done = Dated(done.Heed(c.Said, current), c.Said, current); board.Put(done, fresh: current is null);
            return new(true, (current is null ? Told(c, done) : c.Say("Mudei.", "Changed.") + (done.Kind == DiagramKind.Schedule ? " " + Ends(c, done) : "")) + (done.Kind == DiagramKind.Schedule ? Guessed(c, done, current) : draft.Note is { Length: > 0 } note ? " " + note : ""));
        }
        catch { board.Restore(); throw; }
        finally { board.Send(new CaptionMessage("notice", "")); }
    }

    private static string Told(ToolContext c, Diagram d)
    {
        var asks = d.Nodes.Count(n => n.Question); static string S(int n, string one, string many) => n == 1 ? "1 " + one : $"{n} {many}";
        return d.Kind switch
        {
            DiagramKind.Flow => asks == 0 ? c.Say($"Pronto, {S(d.Nodes.Count, "passo", "passos")}.", $"Done, {S(d.Nodes.Count, "step", "steps")}.")
                : c.Say($"Pronto, {S(d.Nodes.Count - asks, "passo", "passos")} e {S(asks, "decisão", "decisões")}.", $"Done, {S(d.Nodes.Count - asks, "step", "steps")} and {S(asks, "decision", "decisions")}."),
            DiagramKind.Sequence => c.Say($"Pronto, {S(d.Links.Count, "mensagem", "mensagens")} entre {d.Nodes.Count} partes.", $"Done, {S(d.Links.Count, "message", "messages")} between {d.Nodes.Count} parties."),
            DiagramKind.Stories => c.Say($"Pronto, {S(d.Nodes.Count(n => n.Parent > 0), "história", "histórias")}, sendo {d.Nodes.Count(n => n.Parent > 0 && n.Who == d.Releases[0])} na primeira entrega.", $"Done, {S(d.Nodes.Count(n => n.Parent > 0), "story", "stories")}, {d.Nodes.Count(n => n.Parent > 0 && n.Who == d.Releases[0])} in the first release."),
            DiagramKind.Schedule => c.Say($"Pronto, {S(d.Nodes.Count, "tarefa", "tarefas")}. Começa em {Spoken(c, d.Start!.Value)} e termina em {Spoken(c, Schedule.End(d))}.", $"Done, {S(d.Nodes.Count, "task", "tasks")}. It starts on {Spoken(c, d.Start!.Value)} and ends on {Spoken(c, Schedule.End(d))}."), _ => c.Say("Pronto.", "Done."),
        };
    }

    private ToolResult Save(ToolContext c)
    {
        if (board.Current is not { } d) return None(c);
        var asked = c.Text("format"); if (asked is not null && !Export.Fits(d, asked)) return new(false, asked == Export.Sheet ? c.Say("Planilha só serve para mapa de histórias e cronograma. Posso salvar em draw.io ou como imagem.", "A spreadsheet only works for story maps and schedules. I can save it as draw.io or as an image.") : c.Say("BPMN só serve para fluxo de processo. Posso salvar em draw.io ou como imagem.", "BPMN only works for process flows. I can save it as draw.io or as an image."));
        string[] formats = asked is not null ? [asked] : Export.Fits(d, Export.Sheet) ? [Export.DrawIo, Export.Image, Export.Sheet] : [Export.DrawIo, Export.Image]; Directory.CreateDirectory(folder); var name = FileName(d.Title);
        // Nunca escreve por cima: o arquivo antigo pode ter sido editado à mão.
        string At(int n, string format) => Path.Combine(folder, $"{name}{(n == 1 ? "" : $" ({n})")}.{Export.Extension(format)}"); var free = 1; while (formats.Any(f => File.Exists(At(free, f)))) free++;
        foreach (var f in formats) { using var file = new StreamWriter(new FileStream(At(free, f), FileMode.CreateNew, FileAccess.Write), new System.Text.UTF8Encoding(f == Export.Sheet)); file.Write(Export.Write(d, f, c.Language)); }
        saved.SaveDiagram(d, memory.Current?.Id, clock.GetLocalNow());
        return new(true, c.Say($"Salvei em Documentos, AURA, Diagramas{(asked is null ? (formats.Length == 3 ? ": um arquivo do draw.io, uma imagem e uma planilha" : ": um arquivo do draw.io, para editar, e uma imagem") : "")}.", $"Saved in Documents, AURA, Diagramas{(asked is null ? (formats.Length == 3 ? ": a draw.io file, an image and a spreadsheet" : ": a draw.io file to edit, and an image") : "")}."))
        { Panel = new("diagrams", c.Say("Salvo", "Saved"), [new RowsBlock([.. formats.Select(f => new Row(Path.GetFileName(At(free, f)), Detail: f switch { Export.DrawIo => c.Say("Abre no draw.io, para editar", "Opens in draw.io, to edit"), Export.Image => c.Say("Imagem para documentos e apresentações", "Image for documents and slides"), Export.Sheet => c.Say("Abre no Excel", "Opens in Excel"), Export.Bpmn => c.Say("Abre no Bizagi, Camunda e bpmn.io", "Opens in Bizagi, Camunda and bpmn.io"), _ => c.Say("Texto para GitHub, Notion e Azure DevOps", "Text for GitHub, Notion and Azure DevOps") }))])]) { Source = folder } };
    }

    internal static string FileName(string title)
    {
        var s = string.Concat(title.Select(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '-' ? ch : ' ')); s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)); if (s.Length > 60) s = s[..60].TrimEnd();
        // Nomes que o Windows reserva para aparelhos.
        return s.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(s, "^(?:con|prn|aux|nul|com[0-9]|lpt[0-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "Diagrama " + s : s;
    }

    private SavedDiagram? Match(string name)
    {
        var newest = saved.Diagrams.OrderByDescending(d => d.At).ToArray(); var said = Intents.IntentRouter.Normalize(name);
        if (newest.FirstOrDefault(d => Intents.IntentRouter.Normalize(d.Diagram.Title) == said) is { } exact) return exact;
        var close = newest.Where(d => MemorySearch.Holds(d.Diagram.Title, name)).ToArray(); return close.Length == 1 ? close[0] : null;
    }

    private ToolResult List(ToolContext c)
    {
        var all = saved.Diagrams.OrderByDescending(d => d.At).ToArray(); if (all.Length == 0) return new(true, c.Say("Você ainda não salvou nenhum diagrama.", "You haven't saved any diagram yet."));
        return new(true, all.Length == 1 ? c.Say($"Um diagrama salvo: {all[0].Diagram.Title}.", $"One saved diagram: {all[0].Diagram.Title}.") : c.Say($"{all.Length} diagramas salvos. Diga: abre o diagrama, e o nome.", $"{all.Length} saved diagrams. Say: open the diagram, and its name."))
        { Panel = new("diagrams", c.Say("Diagramas salvos", "Saved diagrams"), [new RowsBlock([.. all.Take(10).Select(d => new Row(d.Diagram.Title, d.At.ToLocalTime().ToString("dd/MM"), DiagramKind.Name(d.Diagram.Kind, c.Language) + (memory.Projects.FirstOrDefault(p => p.Id == d.Project) is { } p ? ", " + p.Name : "")))])]) };
    }
}
