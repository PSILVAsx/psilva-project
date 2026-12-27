using Aura.Core.Display;
using Aura.Core.Storage;

namespace Aura.Core.Tools;

/// <summary>Memória e projetos. Só guarda o que foi pedido ou confirmado, mostra tudo o que sabe e apaga de verdade.</summary>
public static class MemoryTools
{
    private const int Letters = 500, Rows = 10;

    public static IEnumerable<ITool> Create(IMemories memory, IDisplay display, TimeProvider clock)
    {
        ToolParameter Text(string what) => new("text", what) { Required = true, MaxLength = Letters };
        ToolParameter Kind(bool must = false) => new("kind", "tipo; preference é só gosto da própria pessoa, exigência de cliente é decision") { Allowed = MemoryKind.All, Required = must };
        ToolParameter Project(bool must = true) => new("name", "nome do projeto") { Required = must, MaxLength = 80 };

        ToolResult Save(ToolContext c)
        {
            if (Refused(c) is { } no) return no;
            var kind = c.Text("kind") ?? MemoryKind.Note; var project = kind == MemoryKind.Preference ? null : memory.Current;
            return memory.Save(c.Text("text")!.Trim(), kind, project?.Id, clock.GetLocalNow()) switch
            {
                Saved.Known => new(true, c.Say("Isso eu já tinha guardado.", "I already had that.")),
                Saved.Full => new(false, c.Say("Minha memória está cheia. Apague algo antes.", "My memory is full. Delete something first.")),
                _ => new(true, project is null ? c.Say("Guardado.", "Saved.") : c.Say($"Guardado no projeto {project.Name}.", $"Saved in the {project.Name} project.")),
            };
        }
        static ToolResult? Refused(ToolContext c) => Secrets.In(c.Text("text") ?? c.Text("name") ?? "")
            ? new(false, c.Say("Isso parece senha, cartão ou documento. Eu não guardo. Use um cofre de senhas.", "That looks like a password, card or ID number. I don't store those. Use a password manager.")) { ForgetsTalk = true } : null;

        yield return new DelegateTool(new("memory.save", "guardar o que a pessoa mandou lembrar", Risk.Reversible) { Parameters = [Text("o que lembrar"), Kind()] }, Save);

        yield return new ConfirmedTool(new("memory.suggest", "guardar para outros dias um fato, decisão, risco, impedimento, tarefa ou preferência que a pessoa acabou de contar; se ela pediu para ser avisada em uma hora, use reminder.add", Risk.Sensitive)
        { Parameters = [Text("o que guardar, em uma frase completa, sem inventar nada"), Kind(true)] }, (c, _) => Task.FromResult(Refused(c) is { } no ? Prepared.Done(no)
            : Prepared.Ask(new(c.Say($"Guardo na memória, como {MemoryKind.Name(c.Text("kind")!, c.Language).ToLowerInvariant()}: {c.Text("text")}?", $"Should I remember, as a {MemoryKind.Name(c.Text("kind")!, c.Language).ToLowerInvariant()}: {c.Text("text")}?"), _ => Task.FromResult(Save(c))))));

        yield return new DelegateTool(new("memory.recall", "mostrar na tela a lista do que foi guardado, só quando a pessoa pede para ver", Risk.ReadOnly)
        { Parameters = [new("about", "assunto") { MaxLength = 120 }, Kind(), new("else", "se não houver nada, o cérebro responde", ParameterKind.Flag)] }, c =>
        {
            var about = c.Text("about"); var kind = c.Text("kind"); var project = kind is null or MemoryKind.Preference || about is not null ? null : memory.Current;
            Memory[] found = [.. (about is null ? memory.Memories.OrderByDescending(m => m.Id) : (IEnumerable<Memory>)memory.About(about)).Where(m => (kind is null || m.Kind == kind) && (project is null || m.Project == project.Id))];
            if (found.Length == 0)
                return new(false, about is not null ? c.Say($"Não tenho nada guardado sobre {about}.", $"I have nothing saved about {about}.")
                    : kind is null ? c.Say("Ainda não guardei nada. Diga, por exemplo: lembra que a reunião do time é na terça.", "I haven't saved anything yet. Say, for example: remember that the team meeting is on Tuesday.")
                    : c.Say("Não tenho nada desse tipo guardado.", "I have nothing of that kind saved.")) { AskMind = c.Flag("else") };
            var speech = found.Length == 1 ? c.Say($"Você me contou: {found[0].Text}.", $"You told me: {found[0].Text}.")
                : c.Say($"Tenho {found.Length} anotações. A mais recente: {found[0].Text}.", $"I have {found.Length} notes. The latest: {found[0].Text}.");
            return new(true, speech) { Panel = Panel(c, "memory", about ?? (project is not null ? project.Name : c.Say("O que eu guardei", "What I saved")), found) };
        });

        yield return new ConfirmedTool(new("memory.forget", "apagar algo guardado na memória", Risk.Sensitive)
        { Parameters = [new("about", "assunto do que apagar") { MaxLength = 120 }, new("all", "apagar tudo", ParameterKind.Flag)] }, (c, _) =>
        {
            var all = c.Flag("all"); var about = c.Text("about");
            if (!all && about is null) return Task.FromResult(Prepared.Done(new(false, c.Say("O que você quer que eu esqueça?", "What should I forget?"))));
            var found = all ? memory.Memories : memory.About(about!); long[] ids = [.. found.Select(m => m.Id)];
            if (ids.Length == 0) return Task.FromResult(Prepared.Done(new(false, all ? c.Say("Não há nada guardado.", "There's nothing saved.") : c.Say($"Não tenho nada guardado sobre {about}.", $"I have nothing saved about {about}."))));
            var question = all ? c.Say($"Apago tudo o que guardei? No total, {Notes(c, ids.Length)}. Os nomes dos projetos ficam. Não dá para desfazer.", $"Delete everything I saved? That's {Notes(c, ids.Length)}. Project names stay. It can't be undone.")
                : ids.Length == 1 ? c.Say($"Apago da memória: {found[0].Text}?", $"Delete from memory: {found[0].Text}?")
                : c.Say($"Achei {ids.Length} anotações sobre {about}. Apago todas?", $"I found {ids.Length} notes about {about}. Delete them all?");
            return Task.FromResult(Prepared.Ask(new(question, _ => { memory.Delete(ids); return Task.FromResult(Gone(c)); }) { Panel = ids.Length > 1 ? Panel(c, "memory", c.Say("Vou apagar", "About to delete"), found) : null }));
        });

        // O que foi apagado não pode continuar na tela nem na conversa.
        ToolResult Gone(ToolContext c)
        {
            display.Send(new RemovePanelMessage("memory")); display.Send(new RemovePanelMessage("project"));
            return new(true, c.Say("Apagado.", "Deleted.")) { ForgetsTalk = true };
        }

        yield return new DelegateTool(new("project.create", "criar um projeto na memória", Risk.Reversible) { Parameters = [Project()] }, c =>
        {
            if (Refused(c) is { } no) return no;
            var name = c.Text("name")!.Trim(); if (name.Length > 0) name = char.ToUpper(name[0], Lang.Culture(c.Language)) + name[1..];
            var known = memory.Projects.FirstOrDefault(p => Same(p.Name, name)); memory.Open((known ?? memory.AddProject(name, clock.GetLocalNow())).Id);
            return new(true, known is not null ? c.Say($"O projeto {known.Name} já existia. Abri.", $"The {known.Name} project already existed. It's open.")
                : c.Say($"Projeto {name} criado e aberto. O que você mandar guardar agora vai para ele.", $"Project {name} created and open. What you ask me to save now goes there."));
        });

        ToolResult Missing(ToolContext c) => new(false, memory.Projects.Count == 0 ? c.Say("Ainda não há projetos. Diga: cria o projeto, e o nome.", "There are no projects yet. Say: create the project, and its name.")
            : c.Text("name") is { } n ? c.Say($"Não achei um projeto chamado {n}.", $"I couldn't find a project called {n}.") : c.Say("Nenhum projeto está aberto.", "No project is open."))
        { Panel = memory.Projects.Count == 0 ? null : Projects(c) };
        Panel Projects(ToolContext c) => new("projects", c.Say("Projetos", "Projects"), [new RowsBlock([.. memory.Projects.OrderByDescending(p => p.Id).Take(Rows).Select(p => new Row(p.Name, p.Id == memory.Current?.Id ? c.Say("aberto", "open") : null, Notes(c, memory.Memories.Count(m => m.Project == p.Id))))])]);

        yield return new DelegateTool(new("project.open", "abrir um projeto guardado na memória", Risk.Reversible) { Parameters = [Project()] }, c =>
        {
            if (memory.FindProject(c.Text("name")!) is not { } p) return Missing(c);
            memory.Open(p.Id); return Summary(c, p, c.Say($"Projeto {p.Name} aberto.", $"Project {p.Name} is open."));
        });
        yield return new DelegateTool(new("project.close", "sair do projeto aberto, quando a pessoa pede para sair ou fechar o projeto", Risk.Reversible), c =>
        {
            if (memory.Current is not { } p) return new(true, c.Say("Nenhum projeto está aberto.", "No project is open."));
            memory.Open(null); display.Send(new RemovePanelMessage("project")); return new(true, c.Say($"Saí do projeto {p.Name}. O que eu guardar agora não vai para ele.", $"Left the {p.Name} project. What I save now won't go there."));
        });
        yield return new DelegateTool(new("project.list", "listar os projetos guardados", Risk.ReadOnly), c =>
            memory.Projects.Count == 0 ? Missing(c) : new(true, (memory.Projects.Count == 1 ? c.Say("Você tem um projeto.", "You have one project.") : c.Say($"Você tem {memory.Projects.Count} projetos.", $"You have {memory.Projects.Count} projects."))
                + (memory.Current is { } p ? c.Say($" O {p.Name} está aberto.", $" {p.Name} is open.") : "")) { Panel = Projects(c) });
        yield return new DelegateTool(new("project.summary", "mostrar decisões, riscos, impedimentos e tarefas guardados de um projeto", Risk.ReadOnly) { Parameters = [Project(false)] }, c =>
            (c.Text("name") is { } n ? memory.FindProject(n) : memory.Current) is { } p ? Summary(c, p, "") : Missing(c));
        yield return new ConfirmedTool(new("project.delete", "apagar um projeto e tudo o que foi guardado nele", Risk.Sensitive) { Parameters = [Project()] }, (c, _) =>
        {
            if (memory.FindProject(c.Text("name")!) is not { } p) return Task.FromResult(Prepared.Done(Missing(c)));
            var count = memory.Memories.Count(m => m.Project == p.Id);
            var drawn = (memory as Diagrams.IDiagrams)?.Diagrams.Any(d => d.Project == p.Id) == true;
            return Task.FromResult(Prepared.Ask(new(c.Say($"Apago o projeto {p.Name}, com {Notes(c, count)}{(drawn ? " e os diagramas dele" : "")}? Não dá para desfazer.", $"Delete the {p.Name} project, with {Notes(c, count)}{(drawn ? " and its diagrams" : "")}? It can't be undone."), _ =>
            { memory.DeleteProject(p.Id); display.Send(new RemovePanelMessage("projects")); return Task.FromResult(Gone(c)); })));
        });

        ToolResult Summary(ToolContext c, Project p, string start)
        {
            Memory[] mine = [.. memory.Memories.Where(m => m.Project == p.Id).OrderByDescending(m => m.Id)];
            if (mine.Length == 0) return new(true, $"{start} {c.Say("Ainda não há nada guardado nele.", "Nothing is saved in it yet.")}".Trim());
            string Count(string kind, string one, string many) => mine.Count(m => m.Kind == kind) is var n && n == 0 ? "" : n == 1 ? one : $"{n} {many}";
            string[] parts = [.. new[] { Count(MemoryKind.Blocker, c.Say("um impedimento", "one blocker"), c.Say("impedimentos", "blockers")), Count(MemoryKind.Risk, c.Say("um risco", "one risk"), c.Say("riscos", "risks")), Count(MemoryKind.Task, c.Say("uma tarefa", "one task"), c.Say("tarefas", "tasks")), Count(MemoryKind.Decision, c.Say("uma decisão", "one decision"), c.Say("decisões", "decisions")), Count(MemoryKind.Note, c.Say("uma anotação", "one note"), c.Say("anotações", "notes")) }.Where(x => x.Length > 0)];
            var list = parts.Length == 1 ? parts[0] : string.Join(", ", parts[..^1]) + c.Say(" e ", " and ") + parts[^1];
            // O urgente primeiro: impedimento trava o time hoje.
            var urgent = mine.FirstOrDefault(m => m.Kind == MemoryKind.Blocker) is { } b ? c.Say($" Impedimento mais recente: {b.Text}.", $" Latest blocker: {b.Text}.") : "";
            string[] order = [MemoryKind.Blocker, MemoryKind.Risk, MemoryKind.Task, MemoryKind.Decision, MemoryKind.Note];
            return new(true, $"{start} {c.Say("Tem", "It has")} {list}.{urgent}".Trim()) { Panel = Panel(c, "project", p.Name, [.. mine.OrderBy(m => Array.IndexOf(order, m.Kind))]) };
        }

        Panel Panel(ToolContext c, string id, string title, IReadOnlyList<Memory> list)
        {
            var rows = list.Take(Rows).Select(m => new Row(MemoryKind.Name(m.Kind, c.Language) + (id != "project" && memory.ProjectName(m) is { } p ? $" · {p}" : ""), m.At.ToLocalTime().ToString("d", Lang.Culture(c.Language)), m.Text));
            if (list.Count > Rows) rows = rows.Append(new(c.Say($"e mais {list.Count - Rows}", $"and {list.Count - Rows} more")));
            return new(id, title, [new RowsBlock([.. rows])]) { Source = c.Say("Memória neste computador", "Memory on this computer") };
        }
        static string Notes(ToolContext c, int n) => n switch { 0 => c.Say("nenhuma anotação", "no notes"), 1 => c.Say("uma anotação", "one note"), _ => c.Say($"{n} anotações", $"{n} notes") };
        static bool Same(string a, string b) => Intents.IntentRouter.Normalize(a) == Intents.IntentRouter.Normalize(b);
    }
}
