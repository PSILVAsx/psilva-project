using System.Xml.Linq;
using Aura.Core.Assistant;
using Aura.Core.Diagrams;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class DiagramTests : IDisposable
{
    private sealed class Screen : IDisplay { public List<UiMessage> Seen { get; } = []; public void Send(UiMessage m) => Seen.Add(m); }
    private sealed class Drafter : IDrafter
    {
        public List<DraftOrder> Orders { get; } = []; public Func<DraftOrder, Draft> Answer = _ => new(null, null); public bool Missing; public Diagram? Partial;
        public ToolResult? Unavailable(string language) => Missing ? new(false, "sem cérebro") : null;
        public Task<Draft> DraftAsync(DraftOrder o, Action<Diagram> partial, CancellationToken c) { Orders.Add(o); if (Partial is not null) partial(Partial); return Task.FromResult(Answer(o)); }
    }
    internal static readonly Diagram Purchase = new(DiagramKind.Flow, "Compra de material",
        [new(1, "Abrir pedido", "Solicitante"), new(2, "Conferir orçamento", "Financeiro"), new(3, "Dentro do limite?", "Financeiro", true), new(4, "Enviar ao fornecedor", "Compras"), new(5, "Avisar a recusa", "Financeiro")],
        [new(1, 2), new(2, 3), new(3, 4, "Sim"), new(3, 5, "Não"), new(4, 0), new(5, 1)]);
    private static readonly Diagram Login = new(DiagramKind.Sequence, "Login", [new(1, "Cliente"), new(2, "Site"), new(3, "Banco de dados")], [new(1, 2, "Envia senha"), new(2, 3, "Confere"), new(3, 2, "Senha certa", true), new(2, 2, "Cria sessão"), new(2, 1, "Mostra a conta", true)]);
    private static readonly Diagram Launch = new(DiagramKind.Mind, "Lançamento", [new(1, "Riscos"), new(2, "Atraso", Parent: 1), new(3, "Custo", Parent: 1), new(4, "Público"), new(5, "Lojistas", Parent: 4), new(6, "Prazo")], []);
    private static readonly Diagram Shop = new(DiagramKind.Structure, "Loja", [new(1, "Cliente"), new(2, "Pedido"), new(3, "Produto")], [new(1, 2, "faz"), new(2, 3, "contém"), new(3, 1, "interessa")]);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "aura-diagramas-" + Guid.NewGuid().ToString("N")); private readonly AuraDatabase _db = new(":memory:"); private readonly Screen _screen = new(); private readonly Drafter _drafter = new(); private readonly Board _board; private readonly ToolExecutor _tools;
    public DiagramTests() { _board = new(_screen); _tools = new([.. new DiagramTools(_board, _drafter, _db, _db, _folder, TimeProvider.System).Create()], new PermissionPolicy(), _db); }
    public void Dispose() { _db.Dispose(); if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }
    private Task<ToolResult> Say(string said, bool yes = true) { var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); return _tools.RunAsync(call with { Said = said }, "pt", (_, _) => Task.FromResult(yes), default); }

    [Theory]
    [InlineData("desenha o fluxo de aprovação de férias", "diagram.draw", "flow")] [InlineData("faz um fluxograma do cadastro", "diagram.draw", "flow")] [InlineData("Aura, monta um mapa mental sobre o lançamento", "diagram.draw", "mind")]
    [InlineData("cria um diagrama de sequência do login", "diagram.draw", "sequence")] [InlineData("desenha o organograma do time", "diagram.draw", "structure")] [InlineData("desenha isso", "diagram.draw", null)] [InlineData("draw the onboarding flow", "diagram.draw", null)]
    [InlineData("cria um diagrama da minha loja", "diagram.draw", null)] [InlineData("salva o diagrama", "diagram.save", null)] [InlineData("fecha o diagrama", "diagram.close", null)] [InlineData("desfaz", "diagram.undo", null)] [InlineData("abre o diagrama do cadastro", "diagram.open", null)]
    [InlineData("mostra o diagrama de novo", "diagram.open", null)] [InlineData("quais diagramas eu tenho", "diagram.list", null)] [InlineData("apaga o diagrama do cadastro", "diagram.delete", null)] [InlineData("tira o passo três", "diagram.edit", null)] [InlineData("coloca aprovação antes do envio", "diagram.edit", null)]
    [InlineData("coloca o jurídico no fluxo", "diagram.change", null)] [InlineData("simplifica esse diagrama", "diagram.change", null)]
    public void UnderstandsDrawingRequests(string said, string tool, string? kind)
    {
        var call = new IntentRouter().Interpret(said, "pt"); Assert.Equal(tool, call?.Tool); if (tool == "diagram.draw") Assert.Equal(kind, call!.Arguments.GetValueOrDefault("kind") ?? (said.Contains("onboarding") ? null : kind is null ? null : "?"));
    }

    [Theory]
    [InlineData("quais processos pesam mais", "system.processes")] [InlineData("mostra os processos do computador", "system.processes")] [InlineData("mostra o mapa", "map.show")] [InlineData("fecha o mapa", "map.close")] [InlineData("cria o projeto Loja Nova", "project.create")]
    [InlineData("traça a rota até Campinas", "map.route")] [InlineData("anota o risco de atraso", "memory.save")] [InlineData("tira a temperatura", "ui.remove")] [InlineData("fecha o Chrome", "windows.close")] [InlineData("abre o Word", "programs.open")] [InlineData("anota que o time decidiu mudar o fluxo", "memory.save")]
    public void LeavesOtherRequestsAlone(string said, string tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);

    [Fact]
    public void ALongDescriptionStaysWhole()
    {
        var call = Assert.Single(new IntentRouter().InterpretAll("Desenha o fluxo: o cliente pede, o vendedor abre o Word e o financeiro paga", "pt")); Assert.Equal("diagram.draw", call.Tool);
        Assert.Equal(["diagram.save", "diagram.close"], new IntentRouter().InterpretAll("salva o diagrama e fecha o diagrama", "pt").Select(c => c.Tool));
    }

    [Fact]
    public async Task SimpleChangesAreInstantAndCanBeUndone()
    {
        _drafter.Answer = _ => new(Purchase, "Faltou dizer o valor do limite."); var drawn = await Say("desenha o fluxo de compra"); Assert.Equal("Pronto, 4 passos e 1 decisão. Faltou dizer o valor do limite.", drawn.Speech); Assert.Equal("desenha o fluxo de compra", _drafter.Orders.Single().Heard.Text);
        Assert.True((await Say("coloca aprovação do diretor antes do envio ao fornecedor")).Chime);
        var d = _board.Current!; Assert.Equal(["Abrir pedido", "Conferir orçamento", "Dentro do limite?", "Aprovação do diretor", "Enviar ao fornecedor", "Avisar a recusa"], d.Nodes.Select(n => n.Text)); Assert.Equal([1, 2, 3, 4, 5, 6], d.Nodes.Select(n => n.Id));
        Assert.Contains(new Link(3, 4, "Sim"), d.Links); Assert.Contains(new Link(4, 5), d.Links); Assert.Contains(new Link(3, 6, "Não"), d.Links); Assert.Equal("Compras", d.Nodes[3].Who);
        await Say("tira o passo dois"); Assert.Contains(new Link(1, 2), _board.Current!.Links); Assert.True(_board.Current.Nodes[1].Question);
        await Say("troca o passo um por registrar o pedido"); Assert.Equal("Registrar o pedido", _board.Current.Nodes[0].Text);
        for (var i = 0; i < 3; i++) await Say("desfaz"); Assert.Equal(Purchase, _board.Current); Assert.False((await Say("desfaz")).Ok); Assert.Single(_drafter.Orders);
    }

    [Theory, InlineData("coloca assinatura depois do limite"), InlineData("tira o passo três"), InlineData("coloca assinatura antes do almoço"), InlineData("coloca o jurídico no fluxo")]
    public async Task WhatHasMoreThanOneWayGoesToTheBrain(string said)
    {
        _board.Put(Purchase); var other = Purchase with { Title = "Outro" }; _drafter.Answer = _ => new(other, null);
        Assert.Equal("Mudei.", (await Say(said)).Speech); var order = _drafter.Orders.Single(); Assert.Equal((said, Purchase), (order.Heard.Text, order.Current)); Assert.Equal(other, _board.Current); Assert.True(_board.Undo()); Assert.Equal(Purchase, _board.Current);
    }

    [Fact]
    public async Task WithoutADiagramThePhraseMayBeAboutSomethingElse()
    {
        Assert.True((await Say("coloca uma pausa depois dessa música")).AskMind); _drafter.Missing = true; Assert.Equal("sem cérebro", (await Say("desenha o fluxo de compra")).Speech); Assert.Empty(_drafter.Orders);
    }

    [Fact]
    public async Task AFailedDrawingGivesBackWhatWasThere()
    {
        _board.Put(Purchase); _drafter.Partial = Shop; _drafter.Answer = _ => new(null, "Isso não vira diagrama."); var r = await Say("desenha um gato"); Assert.False(r.Ok); Assert.Equal("Isso não vira diagrama.", r.Speech);
        Assert.Equal(Purchase, _board.Current); Assert.Equal(["Loja", "Compra de material"], _screen.Seen.OfType<DiagramMessage>().TakeLast(2).Select(m => m.Title));
        _board.Send(new ClearMessage()); Assert.False(_board.Shown); await Say("mostra o diagrama"); Assert.True(_board.Shown); _board.Send(new MapMessage("show")); Assert.False(_board.Shown);
    }

    [Fact]
    public async Task SavesWithoutOverwritingAndOpensAnotherDay()
    {
        var project = _db.AddProject("Loja", DateTimeOffset.Now); _db.Open(project.Id); _board.Put(Purchase with { Title = "Compra: A/B" }); await Say("salva o diagrama"); await Say("salva o diagrama em bpmn"); await Say("salva o diagrama");
        Assert.Equal(["Compra A B (2).drawio", "Compra A B (2).svg", "Compra A B.bpmn", "Compra A B.drawio", "Compra A B.svg"], Directory.GetFiles(_folder).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)); Assert.Single(_db.Diagrams);
        _board.Put(Shop, fresh: true); Assert.False((await Say("salva o diagrama em bpmn")).Ok); Assert.True((await Say("abre o diagrama da compra")).Ok); Assert.Equal("Compra: A/B", _board.Current!.Title); Assert.Equal(Purchase.Nodes, _board.Current.Nodes);
        await Say("apaga o diagrama da compra", yes: false); Assert.Single(_db.Diagrams); await Say("apaga o diagrama da compra"); Assert.Empty(_db.Diagrams); _db.SaveDiagram(Shop, project.Id, DateTimeOffset.Now); _db.DeleteProject(project.Id); Assert.Empty(_db.Diagrams);
    }

    [Theory, InlineData("CON", "Diagrama CON"), InlineData("../../x", "x"), InlineData("", "Diagrama "), InlineData("Ação & reação?", "Ação reação")]
    public void FileNamesAreSafe(string title, string name) => Assert.Equal(name, DiagramTools.FileName(title));

    [Fact]
    public void EveryFormatCarriesAnyTextAsData()
    {
        const string bad = "<script>alert(\"1\")</script> & ]]> `x`; end"; var evil = Purchase with { Title = bad, Nodes = [.. Purchase.Nodes.Select(n => n with { Text = bad, Who = n.Id < 3 ? bad : "Outro" })] };
        foreach (var d in new[] { Purchase, Login, Launch, Shop, PlanTests.Map, PlanTests.Plan, PlanTests.Plan with { Title = bad, Nodes = [.. PlanTests.Plan.Nodes.Select(n => n with { Text = bad, Who = bad })] }, PlanTests.Map with { Releases = [bad], Nodes = [.. PlanTests.Map.Nodes.Select(n => n with { Text = bad, Who = bad })] }, evil, evil with { Kind = DiagramKind.Mind, Links = [] }, evil with { Kind = DiagramKind.Sequence, Links = [new(1, 2, bad)] } })
            foreach (var f in Export.All.Where(f => f != Export.Sheet && Export.Fits(d, f)))
            {
                var text = Export.Write(d, f, "pt"); if (f == Export.Mermaid) { Assert.DoesNotContain("<script", text[(text.IndexOf("---\n", 4, StringComparison.Ordinal) + 4)..]); continue; }
                var xml = XDocument.Parse(text); Assert.DoesNotContain(xml.Descendants(), e => e.Name.LocalName == "script");
                string[] ids = [.. xml.Descendants().Select(e => (string?)e.Attribute("id")).OfType<string>()]; Assert.Equal(ids.Length, ids.Distinct().Count());
                foreach (var e in xml.Descendants()) foreach (var a in new[] { "source", "target", "sourceRef", "targetRef", "bpmnElement" }) if ((string?)e.Attribute(a) is { } to) Assert.Contains(to, ids);
            }
    }

    /// <summary>Fluxos sorteados, com desvios, saltos, voltas e raias: nenhuma linha atravessa uma caixa e nenhuma caixa cobre outra.</summary>
    [Fact]
    public void LinesNeverCrossBoxes()
    {
        var bad = new List<string>();
        for (var seed = 0; seed < 600; seed++)
        {
            var r = new Random(seed); var n = r.Next(1, 15); string?[] who = seed % 3 == 0 ? ["A", "B", "C"] : [null]; var nodes = Enumerable.Range(1, n).Select(i => new Node(i, new string('m', r.Next(3, 60)).Replace("mmmmmm", "mmmmm "), who[r.Next(who.Length)], r.Next(4) == 0)).ToArray();
            var links = nodes.SelectMany(a => a.Question ? new[] { new Link(a.Id, r.Next(0, n + 1), "Sim"), new Link(a.Id, r.Next(0, n + 1), "Não") } : [new Link(a.Id, r.Next(5) == 0 ? r.Next(0, n + 1) : a.Id == n ? 0 : a.Id + 1)]).Where(l => l.From != l.To).ToArray();
            var s = Layout.Of(new(seed % 4 == 1 ? DiagramKind.Structure : DiagramKind.Flow, "x", nodes, seed % 4 == 1 ? [.. links.Where(l => l.To > 0)] : links));
            foreach (var (a, i) in s.Shapes.Select((a, i) => (a, i))) { if (a.X < -1 || a.Y < -1 || a.Right > s.W + 1 || a.Bottom > s.H + 1) bad.Add($"{seed}: {a.Key} fora"); foreach (var b in s.Shapes.Skip(i + 1)) if (a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom) bad.Add($"{seed}: {a.Key} sobre {b.Key}"); }
            foreach (var w in s.Wires) for (var k = 1; k < w.Points.Count; k++) { var (p, q) = (w.Points[k - 1], w.Points[k]); if (Math.Abs(p.X - q.X) > 1 && Math.Abs(p.Y - q.Y) > 1) bad.Add($"{seed}: {w.Key} torto"); foreach (var b in s.Shapes) if (Math.Min(p.X, q.X) < b.Right - 1 && Math.Max(p.X, q.X) > b.X + 1 && Math.Min(p.Y, q.Y) < b.Bottom - 1 && Math.Max(p.Y, q.Y) > b.Y + 1) bad.Add($"{seed}: {w.Key} atravessa {b.Key}"); }
        }
        Assert.True(bad.Count == 0, $"{bad.Count}: " + string.Join("; ", bad.Take(12)));
    }

    /// <summary>Com AURA_AMOSTRAS, grava os arquivos para abrir nas ferramentas de verdade.</summary>
    [Fact]
    public void WritesSamples()
    {
        if (Environment.GetEnvironmentVariable("AURA_AMOSTRAS") is not { Length: > 0 } folder) return; Directory.CreateDirectory(folder);
        foreach (var (name, d) in new[] { ("fluxo", Purchase), ("sequencia", Login), ("mental", Launch), ("estrutura", Shop), ("historias", PlanTests.Map), ("cronograma", PlanTests.Plan) })
        { File.WriteAllText(Path.Combine(folder, name + ".json"), new DiagramMessage("show") { Title = d.Title, Scene = Layout.Of(d) }.ToJson()); foreach (var f in Export.All.Where(f => Export.Fits(d, f))) File.WriteAllText(Path.Combine(folder, $"{name}.{Export.Extension(f)}"), Export.Write(d, f, "pt")); }
    }
}
