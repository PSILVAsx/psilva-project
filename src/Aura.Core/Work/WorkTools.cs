using System.Text;
using Aura.Core.Desktop;
using Aura.Core.Diagrams;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Work;

/// <summary>Trello e Jira por voz. Ler é livre; criar e mover sempre perguntam, dizendo o item, o quadro e o destino. Apagar não existe.</summary>
/// <param name="connect">Abre a janela para colar a chave: chave não se diz em voz alta.</param>
/// <param name="keep">Guarda o último quadro usado, para a pessoa não precisar repetir o nome.</param>
public sealed class WorkTools(IReadOnlyList<IWorkService> services, Board? board, IMemories memory, IOpener opener, Choices choices, Action<string> connect, Action<string> disconnect, WorkPlace? last, Action<WorkPlace> keep, TimeProvider clock)
{
    private const int Shown = 8, StuckDays = 5; private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1), Known = TimeSpan.FromMinutes(10);
    private static readonly string[] Hosts = ["api.trello.com", "api.atlassian.com", "*.atlassian.net"];
    private readonly Lock _gate = new(); private WorkPlace? _last = last; private (DateTimeOffset At, string For, IReadOnlyList<WorkPlace> All)? _places; private (DateTimeOffset At, WorkPlace Place, bool Sprint, WorkPage Page)? _read; private (DateTimeOffset At, WorkPlace Place, WorkItem[] Items)? _list;

    /// <summary>Sem conta ligada, o cérebro só conhece a ferramenta de ligar: lista menor, resposta mais rápida.</summary>
    public static bool Offered(ToolDefinition d, bool connected) => connected || !d.Name.StartsWith("work.", StringComparison.Ordinal) || d.Name == "work.connect";
    public bool Connected => services.Any(s => s.Connected);

    public IEnumerable<ITool> Create()
    {
        ToolParameter Place() => new("place", "nome do quadro ou projeto, ou trello ou jira, só se a pessoa disser") { MaxLength = 100 };
        ToolParameter Which() => new("which", "o cartão: título, código ou posição na lista") { Required = true, MaxLength = 160 };
        ToolParameter Service() => new("service", "qual") { Required = true, Allowed = ["trello", "jira"] };

        yield return new DelegateTool(new("work.connect", "conectar a conta do Trello ou do Jira; também quando pedem algo deles e ainda não está conectado", Risk.Reversible) { Parameters = [Service()] }, c =>
        {
            var s = Of(c.Text("service")!); connect(s.Id);
            return new(true, c.Say($"Abri uma janela para conectar o {s.Name}. Cole a chave ali; ela fica no cofre do Windows. Não me diga a chave em voz alta.", $"I opened a window to connect {s.Name}. Paste the key there; it stays in the Windows vault. Don't say the key out loud."));
        });
        yield return new ConfirmedTool(new("work.disconnect", "desconectar o Trello ou o Jira", Risk.Sensitive) { Parameters = [Service()] }, (c, _) =>
        {
            var s = Of(c.Text("service")!); if (!s.Connected) return Task.FromResult(Prepared.Done(new(true, c.Say($"O {s.Name} já está desconectado.", $"{s.Name} is already disconnected."))));
            return Task.FromResult(Prepared.Ask(new(c.Say($"Apago a chave do {s.Name} deste computador? Nada muda nos seus quadros.", $"Delete the {s.Name} key from this computer? Nothing changes on your boards."), _ =>
            { disconnect(s.Id); Forget(); return Task.FromResult(new ToolResult(true, c.Say($"{s.Name} desconectado. Para garantir, cancele a chave também no site.", $"{s.Name} disconnected. To be safe, revoke the key on the website too."))); })));
        });

        yield return new DelegateTool(new("work.show", "mostrar os cartões e tarefas do Trello ou do Jira: como está o quadro ou a sprint, o que está atrasado, parado, sem responsável ou é da pessoa", Risk.Network)
        { Parameters = [new("what", "all: visão geral; mine: só os da própria pessoa; late: atrasados; stuck: parados; free: sem responsável, sem dono; doing: em andamento; todo: por fazer; sprint: a sprint aberta") { Allowed = ["all", "mine", "late", "stuck", "free", "doing", "todo", "sprint"] }, Place()], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, ShowAsync));

        yield return new DelegateTool(new("work.advise", "analisar o quadro do Trello ou do Jira e aconselhar: riscos, se a sprint fecha no prazo, o que priorizar, o que dizer na daily", Risk.Network) { Parameters = [Place()], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, AdviseAsync));

        yield return new DelegateTool(new("work.places", "listar os quadros do Trello e projetos do Jira", Risk.Network) { Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, async (_, t) =>
        {
            var all = await PlacesAsync(t); return new(true, all.Count == 0 ? c.Say("A conta está conectada, mas não vi nenhum quadro.", "The account is connected, but I saw no boards.") : c.Say($"{all.Count} {(all.Count == 1 ? "quadro" : "quadros")}. Diga: como está o quadro, e o nome.", $"{all.Count} {(all.Count == 1 ? "board" : "boards")}. Say: how is the board, and its name."))
            { Panel = all.Count == 0 ? null : new("work", c.Say("Quadros", "Boards"), [new RowsBlock([.. all.Take(12).Select(p => new Row(p.Name, Of(p.Service).Name))])]) };
        }));

        yield return new ConfirmedTool(new("work.add", "criar um cartão ou tarefa no Trello ou no Jira", Risk.Sensitive)
        { Parameters = [new("title", "título curto, com as palavras da pessoa") { Required = true, MaxLength = 200 }, new("detail", "descrição, só se a pessoa disser") { MaxLength = 1000 }, Place()], Hosts = Hosts, PrepareTimeout = TimeSpan.FromSeconds(45), Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Ready(c, ct, async (_, t) =>
        {
            var title = Tidy(c.Text("title")!); var detail = Dictated(c.Text("detail"), c.Said); if (title.Length == 0) return Prepared.Done(new(false, c.Say("Qual é o título do cartão?", "What's the card's title?")));
            if (Secrets.In(title) || Secrets.In(detail)) return Prepared.Done(Private(c));
            var place = await PlaceAsync(c, t); var into = await Of(place.Service).IntakeAsync(place, t); var same = (await ReadAsync(place, false, t)).Items.Any(i => Same(i.Title, title));
            return Prepared.Ask(new((same ? c.Say("Já existe um cartão aberto com esse título. ", "An open card with that title already exists. ") : "") + c.Say($"Crio \"{title}\"{At(c, into)} no {Full(c, place)}{(detail.Length > 0 ? $", com a descrição: {detail.TrimEnd('.')}" : "")}?", $"Create \"{title}\"{At(c, into)} in {Full(c, place)}{(detail.Length > 0 ? $", with the description: {detail.TrimEnd('.')}" : "")}?"), async run =>
            {
                try { await into.CreateAsync(new(title, detail), run); } catch (WorkException e) { return Trouble(c, e, place); } finally { Forget(); }
                return new(true, c.Say("Criado.", "Created."));
            }));
        }));

        yield return new ConfirmedTool(new("work.move", "mudar a etapa de um cartão ou tarefa do Trello ou do Jira; também quando a pessoa conta que começou ou terminou um item, como o ABC-12", Risk.Sensitive)
        { Parameters = [Which(), new("to", "para qual coluna ou etapa; começou: em andamento; terminou: concluído") { Required = true, MaxLength = 80 }, Place()], Hosts = Hosts, PrepareTimeout = TimeSpan.FromSeconds(45), Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Ready(c, ct, async (_, t) =>
        {
            var (place, found) = await FindAsync(c, t); if (One(c, found, place) is { } no) return Prepared.Done(no); var item = found[0]; var service = Of(place.Service);
            var targets = await service.TargetsAsync(place, item, t); var said = c.Text("to")!; var hits = Targets(targets, said);
            if (Same(item.Column.Name, said)) return Prepared.Done(new(true, c.Say($"{Label(item)} já está em {item.Column.Name}.", $"{Label(item)} is already in {item.Column.Name}.")));
            if (hits.Length != 1) return Prepared.Done(new(false, targets.Count == 0 ? c.Say($"O {service.Name} não deixa mover {Label(item)} agora.", $"{service.Name} won't let {Label(item)} move now.") : c.Say($"Não sei qual etapa é {said}. {Label(item)} pode ir para: {string.Join(", ", targets.Take(6).Select(x => x.Name))}.", $"I'm not sure which step {said} is. {Label(item)} can go to: {string.Join(", ", targets.Take(6).Select(x => x.Name))}.")));
            return Prepared.Ask(new(c.Say($"Movo {Label(item)} de {item.Column.Name} para {hits[0].Name}, no {Full(c, place)}?", $"Move {Label(item)} from {item.Column.Name} to {hits[0].Name}, in {Full(c, place)}?"), async run =>
            {
                try { await service.MoveAsync(item, hits[0], run); } catch (WorkException e) { return Trouble(c, e, place); } finally { Forget(); }
                return new(true, c.Say($"Pronto, está em {hits[0].Name}.", $"Done, it's in {hits[0].Name}."));
            }));
        }));

        yield return new ConfirmedTool(new("work.send", "mandar para o Trello ou o Jira o mapa de histórias ou cronograma da tela, ou as tarefas guardadas do projeto", Risk.Sensitive)
        { Parameters = [new("what", "drawing: o que está na tela; tasks: tarefas guardadas do projeto") { Allowed = ["drawing", "tasks"] }, Place()], Hosts = Hosts, PrepareTimeout = TimeSpan.FromSeconds(45), Timeout = TimeSpan.FromMinutes(3) }, (c, ct) => Ready(c, ct, SendAsync));

        yield return new DelegateTool(new("work.open", "abrir no navegador um cartão do Trello ou do Jira", Risk.Network) { Parameters = [Which(), Place()], Hosts = Hosts, Timeout = TimeSpan.FromSeconds(45) }, (c, ct) => Safe(c, ct, async (_, t) =>
        {
            var (place, found) = await FindAsync(c, t); return One(c, found, place) ?? Open(c, found[0]);
        }));
    }

    private ToolResult Open(ToolContext c, WorkItem i) { if (i.Link is not { } link) return new(false, c.Say("Esse cartão veio sem endereço.", "That card came without a link.")); opener.OpenPage(link); return new(true, c.Say("Abrindo no navegador.", "Opening in your browser.")); }

    // ---- Ver
    private async Task<ToolResult> ShowAsync(ToolContext c, CancellationToken ct)
    {
        var what = c.Text("what") ?? "all"; var place = await PlaceAsync(c, ct); var sprint = what == "sprint" && place.Service == "jira"; var page = await ReadAsync(place, sprint, ct); var open = page.Items.Where(i => i.Column.Stage != Stage.Done).ToArray();
        if (sprint && page.Items.Count == 0) return new(true, c.Say($"{place.Name} não tem sprint aberta no Jira, ou ela está vazia.", $"{place.Name} has no open sprint in Jira, or it's empty."));
        if (what is "all" or "sprint") return Overview(c, place, page, open, sprint);
        var (name, chosen) = what switch
        {
            "mine" => (c.Say("com você", "assigned to you"), open.Where(i => i.Mine)), "late" => (c.Say("com prazo vencido", "past due"), open.Where(Late).OrderBy(i => i.Due)), "stuck" => (c.Say($"sem movimento há {StuckDays} dias ou mais", $"without movement for {StuckDays} days or more"), open.Where(Stuck).OrderBy(i => i.Changed)),
            "free" => (c.Say("sem responsável", "with no owner"), open.Where(i => i.Who.Count == 0)), "doing" => (c.Say("em andamento", "in progress"), open.Where(i => i.Column.Stage == Stage.Doing)), _ => (c.Say("por fazer", "to do"), open.Where(i => i.Column.Stage == Stage.ToDo)),
        };
        var items = chosen.ToArray(); if (items.Length == 0) return new(true, c.Say($"Nada {name} em {place.Name}.", $"Nothing {name} in {place.Name}.") + Partial(c, page));
        var speech = c.Say($"{Count(items.Length, "cartão", "cartões")} {name} em {place.Name}. ", $"{Count(items.Length, "card", "cards")} {name} in {place.Name}. ") + string.Join(". ", items.Take(3).Select(i => i.Title.TrimEnd('.') + (what is "late" ? Overdue(c, i) : what is "stuck" ? c.Say($", há {Idle(i)} dias", $", {Idle(i)} days") : ""))) + ". " + (items.Length > 3 ? c.Say("O resto está na tela.", "The rest is on screen.") : "") + Partial(c, page);
        return new(true, speech.TrimEnd()) { Panel = Panel(c, place, [Rows(c, Offer(c, place, items))]) };
    }

    private ToolResult Overview(ToolContext c, WorkPlace place, WorkPage page, WorkItem[] open, bool sprint)
    {
        if (page.Items.Count == 0) return new(true, c.Say($"{place.Name} não tem nada aberto.", $"{place.Name} has nothing open."));
        WorkItem[] late = [.. open.Where(Late).OrderBy(i => i.Due)], stuck = [.. open.Where(Stuck).OrderBy(i => i.Changed)], free = [.. open.Where(i => i.Column.Stage == Stage.Doing && i.Who.Count == 0)]; var doing = open.Count(i => i.Column.Stage == Stage.Doing);
        var s = new StringBuilder(sprint ? c.Say($"Na sprint de {place.Name}, {page.Items.Count - open.Length} de {page.Items.Count} concluídos e {doing} em andamento.", $"In the {place.Name} sprint, {page.Items.Count - open.Length} of {page.Items.Count} done and {doing} in progress.") : c.Say($"{place.Name} tem {Count(open.Length, "item aberto", "itens abertos")}, {doing} em andamento.", $"{place.Name} has {Count(open.Length, "open item", "open items")}, {doing} in progress."));
        if (late.Length > 0) s.Append(c.Say($" {Count(late.Length, "atrasado", "atrasados")}; o mais antigo é {late[0].Title.TrimEnd('.')}{By(c, late[0])}.", $" {late.Length} late; the oldest is {late[0].Title.TrimEnd('.')}{By(c, late[0])}."));
        if (stuck.Length > 0) s.Append(c.Say($" {Count(stuck.Length, "parado", "parados")} há {StuckDays} dias ou mais{(late.Length == 0 ? $", como {stuck[0].Title.TrimEnd('.')}{By(c, stuck[0])}" : "")}.", $" {stuck.Length} stuck for {StuckDays} days or more{(late.Length == 0 ? $", like {stuck[0].Title.TrimEnd('.')}{By(c, stuck[0])}" : "")}."));
        if (free.Length > 0) s.Append(c.Say($" {Count(free.Length, "em andamento sem responsável", "em andamento sem responsável")}.", $" {free.Length} in progress with no owner."));
        if (late.Length + stuck.Length + free.Length == 0) s.Append(c.Say(" Nada atrasado nem parado.", " Nothing late or stuck."));
        var counts = new RowsBlock([.. page.Columns.Select(l => new Row(l.Name, page.Items.Count(i => i.Column.Id == l.Id).ToString(Lang.Culture(c.Language)))).Take(8)]); WorkItem[] care = [.. late.Concat(stuck).Concat(free).DistinctBy(i => i.Id).Take(5)];
        return new(true, s + Partial(c, page)) { Panel = Panel(c, place, care.Length == 0 ? [counts] : [counts, Rows(c, Offer(c, place, care))]) };
    }

    /// <summary>Os fatos são contados aqui; o cérebro só interpreta. O que veio do quadro é texto de outras pessoas, entregue como informação.</summary>
    private async Task<ToolResult> AdviseAsync(ToolContext c, CancellationToken ct)
    {
        var place = await PlaceAsync(c, ct); var page = await ReadAsync(place, false, ct); var open = page.Items.Where(i => i.Column.Stage != Stage.Done).ToArray(); var view = Overview(c, place, page, open, false); if (open.Length == 0) return view;
        var s = new StringBuilder(view.Speech).Append('\n'); foreach (var g in open.Where(i => i.Column.Stage == Stage.Doing).SelectMany(i => i.Who).GroupBy(w => w).OrderByDescending(g => g.Count()).Take(6)) s.Append(g.Key).Append(": ").Append(g.Count()).Append(" em andamento. ");
        foreach (var i in open.OrderByDescending(i => (Late(i) ? 4 : 0) + (Stuck(i) ? 2 : 0) + (i.Column.Stage == Stage.Doing ? 1 : 0)))
        {
            var line = $"\n- {Cut(i.Title, 90)} [{i.Column.Name}] {(i.Who.Count == 0 ? "sem responsável" : string.Join(", ", i.Who))}{(Late(i) ? $", ATRASADO há {Today.DayNumber - i.Due!.Value.DayNumber} dias" : i.Due is { } d ? $", prazo {d:dd/MM}" : "")}{(Stuck(i) ? $", parado há {Idle(i)} dias" : "")}"; if (s.Length + line.Length > 2300) break; s.Append(line);
        }
        return view with { Notes = s.ToString(), NotesFrom = $"{Of(place.Service).Name}, {place.Name}" };
    }

    // ---- Mandar
    private async Task<Prepared> SendAsync(ToolContext c, CancellationToken ct)
    {
        var drawn = board?.Current is { Kind: DiagramKind.Stories or DiagramKind.Schedule } d && c.Text("what") != "tasks" ? d : null; NewWork[] all;
        if (drawn is { Kind: DiagramKind.Stories }) all = [.. drawn.Nodes.Where(n => n.Parent > 0).OrderBy(n => drawn.Releases.ToList().IndexOf(n.Who ?? "")).Select(n => new NewWork(n.Text, c.Say($"Atividade: {drawn.Nodes[n.Parent - 1].Text}\nEntrega: {n.Who}", $"Activity: {drawn.Nodes[n.Parent - 1].Text}\nRelease: {n.Who}"), Story: true))];
        else if (drawn is not null) { var plan = Schedule.Of(drawn); all = [.. drawn.Nodes.Zip(plan, (n, p) => new NewWork(n.Text, c.Say($"Início: {p.From:dd/MM/yyyy}", $"Start: {p.From:yyyy-MM-dd}") + (n.Who is { Length: > 0 } w ? c.Say($"\nQuem faz: {w}", $"\nOwner: {w}") : ""), p.To))]; }
        else if (c.Text("what") == "drawing") return Prepared.Done(new(false, c.Say("Não há mapa de histórias nem cronograma na tela. Peça um, e depois mande para o quadro.", "There's no story map or schedule on screen. Ask for one, then send it to the board.")));
        else if (memory.Current is not { } p) return Prepared.Done(new(false, c.Say("Não há nada para mandar: nenhum mapa de histórias ou cronograma na tela e nenhum projeto aberto.", "There's nothing to send: no story map or schedule on screen and no open project.")));
        else if ((all = [.. memory.Memories.Where(m => m.Project == p.Id && m.Kind == MemoryKind.Task).OrderBy(m => m.Id).Select(m => new NewWork(Cut(m.Text, 200)))]).Length == 0) return Prepared.Done(new(false, c.Say($"O projeto {p.Name} não tem tarefas guardadas.", $"The {p.Name} project has no saved tasks.")));
        all = [.. all.Where(w => !Secrets.In(w.Title)).DistinctBy(w => IntentRouter.Normalize(w.Title)).Take(Diagram.Most)];
        var place = await PlaceAsync(c, ct); var into = await Of(place.Service).IntakeAsync(place, ct); var has = (await ReadAsync(place, false, ct)).Items.Select(i => IntentRouter.Normalize(i.Title)).ToHashSet(); NewWork[] fresh = [.. all.Where(w => !has.Contains(IntentRouter.Normalize(w.Title)))]; var repeated = all.Length - fresh.Length;
        if (fresh.Length == 0) return Prepared.Done(new(true, c.Say($"Tudo isso já está em {place.Name}. Não criei nada repetido.", $"All of that is already in {place.Name}. I created nothing twice.")));
        return Prepared.Ask(new(c.Say($"Crio {Count(fresh.Length, "cartão", "cartões")}{At(c, into)} no {Full(c, place)}?{(repeated > 0 ? $" Pulei {repeated} que já {(repeated == 1 ? "existe" : "existem")}." : "")}", $"Create {Count(fresh.Length, "card", "cards")}{At(c, into)} in {Full(c, place)}?{(repeated > 0 ? $" I skipped {repeated} that already exist." : "")}"), async run =>
        {
            // Um por um: se falhar no meio, dá para dizer exatamente quantos entraram.
            var done = 0; try { foreach (var w in fresh) { await into.CreateAsync(w, run); done++; } }
            catch (WorkException e) { var t = Trouble(c, e, place); return t with { Speech = c.Say($"Criei {done} de {fresh.Length} e parei. ", $"I created {done} of {fresh.Length} and stopped. ") + t.Speech + (done > 0 ? c.Say(" Se pedir de novo, crio só o que faltou.", " Ask again and I'll create only what's missing.") : "") }; }
            finally { Forget(); }
            return new(true, c.Say($"Pronto, {Count(done, "cartão criado", "cartões criados")} em {place.Name}.", $"Done, {Count(done, "card", "cards")} created in {place.Name}."));
        })
        { Started = fresh.Length > 5 ? c.Say("Certo, criando.", "All right, creating them.") : null, Panel = new("work", c.Say("Vou criar", "About to create"), [new RowsBlock([.. fresh.Take(12).Select(w => new Row(w.Title, w.Due is { } due ? due.ToString("d", Lang.Culture(c.Language)) : null)), .. fresh.Length > 12 ? [new Row(c.Say($"e mais {fresh.Length - 12}", $"and {fresh.Length - 12} more"))] : Array.Empty<Row>()])]) { Source = Full(c, place) } });
    }

    // ---- Achar
    private IWorkService Of(string id) => services.First(s => s.Id == id);
    private void Forget() { lock (_gate) { _read = null; _places = null; } }

    private async Task<IReadOnlyList<WorkPlace>> PlacesAsync(CancellationToken ct)
    {
        IWorkService[] on = [.. services.Where(s => s.Connected)]; var key = string.Join(",", on.Select(s => s.Id)); lock (_gate) if (_places is { } p && p.For == key && clock.GetUtcNow() - p.At < Known) return p.All;
        var found = await Task.WhenAll(on.Select(async s => { try { return (All: await s.PlacesAsync(ct), Failure: (WorkException?)null); } catch (WorkException e) { return ([], new WorkException(e.Trouble, s.Name)); } }));
        // Um serviço fora do ar não impede de usar o outro.
        if (found.All(f => f.Failure is not null)) throw found[0].Failure!; IReadOnlyList<WorkPlace> all = [.. found.SelectMany(f => f.All)]; if (found.All(f => f.Failure is null)) lock (_gate) _places = (clock.GetUtcNow(), key, all); return all;
    }

    /// <summary>O quadro dito; senão o do projeto aberto; senão o último usado; senão o único que existe. Na dúvida, pergunta.</summary>
    private async Task<WorkPlace> PlaceAsync(ToolContext c, CancellationToken ct)
    {
        var all = await PlacesAsync(ct); var said = c.Text("place") is { } t ? IntentRouter.Normalize(t) : ""; WorkPlace? one = null; string? only = null;
        foreach (var s in services) { var bare = System.Text.RegularExpressions.Regex.Replace(said, $@"\s*\b(?:(?:n[oa]|do|da|de|on|in) )?(?:o |the )?{s.Id}\b\s*", " ").Trim(); if (bare != said) { said = bare; /* O cérebro às vezes completa com o serviço errado, que a pessoa não citou. */ if (c.Said.Length > 0 && !IntentRouter.Normalize(c.Said).Contains(s.Id, StringComparison.Ordinal)) continue; only = s.Id; if (!s.Connected) throw new NoPlace(c.Say($"O {s.Name} não está conectado. Diga: conecta o {s.Name}.", $"{s.Name} isn't connected. Say: connect {s.Name}.")); } }
        said = System.Text.RegularExpressions.Regex.Replace(said, @"^(?:(?:o|a|do|da|no|na|the|my|meu) )*(?:quadro|projeto|board|project|sprint|kanban)\b ?(?:(?:do|da|de|of) )?", ""); if (only is not null) all = [.. all.Where(p => p.Service == only)];
        if (all.Count == 0) throw new NoPlace(c.Say("A conta está conectada, mas não vi nenhum quadro.", "The account is connected, but I saw no boards."));
        if (said.Length > 0)
        {
            WorkPlace[] near = [.. Nearest(said, all)]; if (near.Length == 1) one = near[0]; else throw new NoPlace(near.Length == 0 ? c.Say($"Não achei um quadro chamado {c.Text("place")}. Tenho: {Names(all)}.", $"I couldn't find a board called {c.Text("place")}. I have: {Names(all)}.") : c.Say($"Achei mais de um: {string.Join(", ", near.Take(4).Select(p => Full(c, p)))}. Qual deles?", $"I found more than one: {string.Join(", ", near.Take(4).Select(p => Full(c, p)))}. Which one?"));
        }
        if (one is null && memory.Current is { } project && Nearest(IntentRouter.Normalize(project.Name), all).ToArray() is [var mine]) one = mine;
        one ??= all.FirstOrDefault(p => p.Service == _last?.Service && p.Id == _last.Id) ?? (all.Count == 1 ? all[0] : throw new NoPlace(c.Say($"Qual quadro? Tenho: {Names(all)}.", $"Which board? I have: {Names(all)}.")));
        if (_last?.Id != one.Id) { _last = one; keep(one); } return one;
        static string Names(IReadOnlyList<WorkPlace> all) => string.Join(", ", all.Take(5).Select(p => p.Name));
    }
    private static IEnumerable<WorkPlace> Nearest(string said, IReadOnlyList<WorkPlace> all)
    {
        if (all.Where(p => IntentRouter.Normalize(p.Name) == said || IntentRouter.Normalize(p.Id) == said).ToArray() is { Length: > 0 } same) return same;
        var ranked = NameMatcher.Rank(said, all, p => p.Name); return ranked.TakeWhile(r => ranked[0].Score - r.Score < NameMatcher.Clear).Select(r => r.Item);
    }

    private async Task<WorkPage> ReadAsync(WorkPlace place, bool sprint, CancellationToken ct)
    {
        lock (_gate) if (_read is { } r && r.Place == place && r.Sprint == sprint && clock.GetUtcNow() - r.At < Fresh) return r.Page;
        var page = await Of(place.Service).ReadAsync(place, sprint, ct); lock (_gate) _read = (clock.GetUtcNow(), place, sprint, page); return page;
    }

    private async Task<(WorkPlace Place, WorkItem[] Found)> FindAsync(ToolContext c, CancellationToken ct)
    {
        var said = IntentRouter.Normalize(c.Text("which")!); said = System.Text.RegularExpressions.Regex.Replace(said, @"^(?:(?:o|a|the) )?(?:(?:cartao|card|tarefa|issue|ticket|historia|task|story) )?(?:(?:de|do|da|numero|number) )?", "");
        // "A segunda" é da lista que está na tela, seja de que quadro for.
        if (c.Text("place") is null && _list is { } l && clock.GetUtcNow() - l.At < TimeSpan.FromMinutes(30) && SpokenNumber.Ordinal(said) is { } n && (n == -1 ? l.Items.Length : n) is var at && at >= 1 && at <= l.Items.Length) return (l.Place, [l.Items[at - 1]]);
        var place = await PlaceAsync(c, ct); var all = (await ReadAsync(place, false, ct)).Items;
        WorkItem[] exact = [.. all.Where(i => i.Key.Length > 0 && IntentRouter.Normalize(i.Key) == said || i.Key.Length > 0 && said.All(char.IsAsciiDigit) && i.Key.EndsWith("-" + said, StringComparison.Ordinal))]; if (exact.Length > 0) return (place, exact);
        exact = [.. all.Where(i => IntentRouter.Normalize(i.Title) == said)]; if (exact.Length == 0) exact = [.. all.Where(i => MemorySearch.Holds(i.Title, said))]; if (exact.Length > 1 && exact.Count(i => i.Column.Stage != Stage.Done) > 0) exact = [.. exact.Where(i => i.Column.Stage != Stage.Done)];
        return (place, exact);
    }
    private static ToolResult? One(ToolContext c, WorkItem[] found, WorkPlace place) => found.Length switch
    {
        1 => null, 0 => new(false, c.Say($"Não achei esse cartão em {place.Name}.", $"I couldn't find that card in {place.Name}.")),
        _ => new(false, c.Say($"Achei {found.Length} parecidos: {string.Join("; ", found.Take(3).Select(i => i.Title))}. Diga o título mais completo.", $"I found {found.Length} similar: {string.Join("; ", found.Take(3).Select(i => i.Title))}. Say a fuller title.")),
    };
    /// <summary>O nome dito, ou o sentido: "concluído" serve para a única coluna que encerra.</summary>
    private static WorkColumn[] Targets(IReadOnlyList<WorkColumn> all, string said)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(IntentRouter.Normalize(said), @"^(?:(?:a|o|the) )?(?:(?:coluna|lista|etapa|column|list) )?(?:(?:de|do|da) )?", ""); WorkColumn[] same = [.. all.Where(t => IntentRouter.Normalize(t.Name) == s)]; if (same.Length > 0) return same;
        var ranked = NameMatcher.Rank(s, all, t => t.Name); if (ranked.Count > 0) return [.. ranked.TakeWhile(r => ranked[0].Score - r.Score < NameMatcher.Clear).Select(r => r.Item)];
        Stage? meant = Stages.Of(s, 1) switch { Stage.Done => Stage.Done, Stage.ToDo => Stage.ToDo, _ => System.Text.RegularExpressions.Regex.IsMatch(s, @"\b(?:fazendo|andamento|doing|progress|progresso|execucao|comec\w+|inici\w+)\b") ? Stage.Doing : null };
        return meant is { } m ? [.. all.Where(t => t.Stage == m)] : [];
    }

    // ---- Dizer
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    private bool Late(WorkItem i) => i.Due < Today;
    private int Idle(WorkItem i) => i.Changed is { } t ? (int)(clock.GetUtcNow() - t).TotalDays : 0;
    private bool Stuck(WorkItem i) => i.Column.Stage == Stage.Doing && Idle(i) >= StuckDays;
    private string Overdue(ToolContext c, WorkItem i) { var n = Today.DayNumber - i.Due!.Value.DayNumber; return c.Say(n == 1 ? ", venceu ontem" : $", venceu há {n} dias", n == 1 ? ", due yesterday" : $", due {n} days ago"); }
    private static string By(ToolContext c, WorkItem i) => i.Who.Count == 0 ? "" : c.Say($", com {i.Who[0]}", $", with {i.Who[0]}");
    private static string Label(WorkItem i) => i.Key.Length > 0 ? $"{i.Key}, {i.Title}" : $"\"{i.Title}\"";
    private string Full(ToolContext c, WorkPlace p) => $"{Of(p.Service).Name}, {(p.Service == "jira" ? c.Say("projeto", "project") : c.Say("quadro", "board"))} {p.Name}";
    private static string At(ToolContext c, IWorkIntake into) => into.Where.Length == 0 ? "" : c.Say($", na lista {into.Where},", $", in the {into.Where} list,");
    private static string Partial(ToolContext c, WorkPage p) => p.Complete ? "" : c.Say($" Li só os {p.Items.Count} mais recentes.", $" I only read the {p.Items.Count} most recent.");
    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
    private static string Cut(string s, int most) => s.Length <= most ? s : s[..most].TrimEnd() + "…";
    private static string Tidy(string s) { s = s.Trim().Trim('"', '.', ':', ',').Trim(); return s.Length == 0 ? s : char.ToUpper(s[0], Lang.Culture(Lang.Portuguese)) + s[1..]; }
    private static bool Same(string a, string b) => IntentRouter.Normalize(a) == IntentRouter.Normalize(b);
    /// <summary>O cérebro às vezes escreve uma descrição que ninguém ditou. Só fica a que saiu da fala.</summary>
    private static string Dictated(string? detail, string? said)
    {
        if (string.IsNullOrWhiteSpace(detail)) return ""; if (string.IsNullOrWhiteSpace(said)) return detail.Trim(); var heard = IntentRouter.Normalize(said).Split(' ').ToHashSet(); string[] words = [.. IntentRouter.Normalize(detail).Split(' ').Where(w => w.Length > 3)];
        return words.Length > 0 && words.Count(heard.Contains) >= words.Length * 0.7 ? detail.Trim() : "";
    }
    private static ToolResult Private(ToolContext c) => new(false, c.Say("Isso parece ter uma senha ou número de documento. Não vou mandar para fora do computador.", "That looks like a password or ID number. I won't send it off this computer."));

    private WorkItem[] Offer(ToolContext c, WorkPlace place, WorkItem[] items)
    {
        WorkItem[] shown = [.. items.Take(Shown)]; _list = (clock.GetUtcNow(), place, shown); choices.Offer([.. shown.Select(i => new Choices.Item(i.Title, x => Open(x, i)))]); return shown;
    }
    private RowsBlock Rows(ToolContext c, WorkItem[] items) => new([.. items.Select((i, n) => new Row($"{n + 1}. {i.Title}", null, string.Join(", ", new[] { i.Key, i.Column.Name, i.Who.Count == 0 ? c.Say("sem responsável", "no owner") : string.Join(", ", i.Who.Take(2)), Late(i) ? c.Say("venceu em ", "due ") + i.Due!.Value.ToString("d", Lang.Culture(c.Language)) : "", Stuck(i) ? c.Say($"parado há {Idle(i)} dias", $"stuck for {Idle(i)} days") : "" }.Where(x => x.Length > 0)), Late(i) ? Level.Critical : Stuck(i) ? Level.Warn : null))]);
    private Panel Panel(ToolContext c, WorkPlace place, IReadOnlyList<Block> blocks) => new("work", place.Name, blocks) { Source = Of(place.Service).Name, Updated = clock.GetLocalNow().ToString("HH:mm", Lang.Culture(c.Language)) };

    private sealed class NoPlace(string say) : Exception(say);
    private ToolResult Off(ToolContext c) => new(false, c.Say("O Trello e o Jira não estão conectados. Diga: conecta o Trello, ou: conecta o Jira.", "Trello and Jira aren't connected. Say: connect Trello, or: connect Jira.")) { AskMind = c.Heard && !System.Text.RegularExpressions.Regex.IsMatch(IntentRouter.Normalize(c.Said), @"\b(?:trello|jira)\b") };
    private async Task<ToolResult> Safe(ToolContext c, CancellationToken ct, Func<ToolContext, CancellationToken, Task<ToolResult>> work)
    {
        if (!Connected) return Off(c); try { return await work(c, ct); } catch (WorkException e) { return Trouble(c, e, null); } catch (NoPlace e) { return new(false, e.Message); }
    }
    private async Task<Prepared> Ready(ToolContext c, CancellationToken ct, Func<ToolContext, CancellationToken, Task<Prepared>> work)
    {
        if (!Connected) return Prepared.Done(Off(c)); try { return await work(c, ct); } catch (WorkException e) { return Prepared.Done(Trouble(c, e, null)); } catch (NoPlace e) { return Prepared.Done(new(false, e.Message)); }
    }
    private static ToolResult Trouble(ToolContext c, WorkException e, WorkPlace? place) => new(false, e.Trouble switch
    {
        WorkTrouble.Denied => c.Say("O serviço recusou o acesso. A chave pode ter vencido, ou sua conta não tem permissão para isso. Para trocar, diga: conecta o Trello, ou: conecta o Jira.", "The service denied access. The key may have expired, or your account isn't allowed to do this. To replace it, say: connect Trello, or: connect Jira."),
        WorkTrouble.Missing => c.Say("Isso não existe mais no quadro, ou você perdeu o acesso.", "That's no longer on the board, or you lost access."),
        WorkTrouble.Busy => c.Say("O serviço pediu para esperar um pouco. Tente de novo em um minuto.", "The service asked us to wait. Try again in a minute."),
        WorkTrouble.Offline => c.Say("O serviço não respondeu. Se eu estava criando ou movendo algo, confira no quadro antes de repetir.", "The service didn't respond. If I was creating or moving something, check the board before repeating."),
        _ => c.Say("O serviço recusou o pedido.", "The service refused the request.") + (e.Detail.Length > 0 ? " " + e.Detail : ""),
    });
}
