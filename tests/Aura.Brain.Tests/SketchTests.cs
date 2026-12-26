using System.Text.Json.Nodes;
using Aura.Core.Assistant;
using Aura.Core.Diagrams;
using Aura.Core.Tools;

namespace Aura.Brain.Tests;

public class SketchTests
{
    private const string Flow = """{"kind": "flow","title": "Reembolso","steps": [{"n": 1,"type": "step","who": "","text": "Início","next": 2},{"n": 2,"type": "step","who": "Cliente","text": "pedir reembolso.","next": 3},{"n": 3,"type": "question","who": "Suporte","text": "Prazo ok?","yes": 4,"no": 5},{"n": 4,"type": "step","who": "Suporte","text": "Devolver {valor}","next": 6},{"n": 5,"type": "step","who": "Suporte","text": "Avisar a recusa","next": 0},{"n": 6,"type": "step","who": "","text": "Fim","next": 0}],"note": "Falta definir o prazo."}""";
    private sealed class Model(string answer) : ILanguageModel
    {
        public List<ChatRequest> Seen { get; } = [];
        public Task<string> CompleteAsync(ChatRequest r, Action<string>? partial, CancellationToken c) { Seen.Add(r); for (var i = 1; i <= answer.Length; i++) partial?.Invoke(answer[..i]); return Task.FromResult(answer); }
    }
    private static Diagram Read(string s) => Sketch.Read(s, "pt").Diagram!;

    [Fact]
    public void ReadsAFlowWithoutRepeatingStartAndEnd()
    {
        var d = Read(Flow); Assert.Equal(["Pedir reembolso", "Prazo ok?", "Devolver {valor}", "Avisar a recusa"], d.Nodes.Select(n => n.Text));
        Assert.Equal([new(1, 2), new(2, 3, "Sim"), new(2, 4, "Não"), new(3, 0), new(4, 0)], d.Links); Assert.Equal("Falta definir o prazo.", Sketch.Read(Flow, "pt").Note);
        // O que ela escreve de volta para o modelo é lido igual.
        Assert.Equal(d.Links, Read(Sketch.Write(d).Replace("\"steps\"", "\"note\":\"\",\"steps\"")).Links); Assert.Equal(d.Nodes, Read(Sketch.Write(d)).Nodes);
    }

    [Fact]
    public async Task GrowsWhileItIsWritten()
    {
        var m = new Model(Flow); var seen = new List<Diagram>(); var mind = new LocalMind(m, () => [], TimeProvider.System);
        var draft = await mind.DraftAsync(new(new("desenha o reembolso", "pt"), "flow", null), seen.Add, default);
        Assert.Equal(4, draft.Diagram!.Nodes.Count); Assert.Equal([0 + 1, 1, 2, 3, 4, 4], seen.Select(d => d.Nodes.Count)); foreach (var d in seen) Assert.All(d.Links, l => Assert.InRange(l.To, 0, d.Nodes.Count));
        Assert.Contains("desenha o reembolso", m.Seen[0].Messages[^1].Content);
    }

    [Fact]
    public async Task ChangesKeepTheRestAndNoActionFitsTheFormat()
    {
        var m = new Model("""{"kind":"none","note":"Não dá."}"""); var mind = new LocalMind(m, () => [new("windows.close", "fechar", Risk.Sensitive)], TimeProvider.System, onScreen: () => Read(Flow));
        var draft = await mind.DraftAsync(new(new("inclui o financeiro", "pt"), "flow", Read(Flow)), _ => { }, default); Assert.Null(draft.Diagram); Assert.Equal("Não dá.", draft.Note);
        var asked = m.Seen[0].Messages[^1].Content; Assert.Equal(asked.IndexOf("Devolver {valor}", StringComparison.Ordinal), asked.LastIndexOf("Devolver {valor}", StringComparison.Ordinal)); Assert.DoesNotContain("windows.close", m.Seen[0].Schema.ToJsonString());
        await mind.ThinkAsync(new("falta algo nesse fluxo?", "pt"), _ => { }, default); Assert.Contains("Avisar a recusa", m.Seen[1].Messages[^1].Content);
    }

    [Theory, InlineData("{}"), InlineData("[]"), InlineData("x"), InlineData("""{"kind":"flow","title":"a","steps":[],"note":""}"""), InlineData("""{"kind":"flow","title":"a","steps":[{"n":"1"}],"note":""}"""), InlineData("""{"kind":"shell","title":"a","note":""}""")]
    public void StrangeDescriptionsAreNotDiagrams(string s) => Assert.Null(Sketch.Read(s, "pt").Diagram);

    [Fact]
    public void WrongNumbersNeverBreakTheDrawing()
    {
        var d = Read("""{"kind":"flow","title":"a","steps":[{"n":7,"type":"step","who":"","text":"um","next":7},{"n":7,"type":"step","who":"","text":"repetido","next":0},{"n":9,"type":"question","who":"","text":"dois?","yes":99,"no":-3}],"note":""}""");
        Assert.Equal(2, d.Nodes.Count); Assert.Equal([new(2, 0, "Sim"), new(2, 0, "Não")], d.Links); Assert.NotEmpty(Layout.Of(d).Shapes);
    }

    [Theory, InlineData("escreve uma história de usuário para recuperar senha", false, false), InlineData("queria ver o reembolso num desenho", false, true), InlineData("o gerente precisa aprovar antes", true, false)]
    public async Task DrawingIsOfferedOnlyWhenItMakesSense(string said, bool open, bool draw)
    {
        var m = new Model("""{"tool":"ignore"}"""); var mind = new LocalMind(m, () => [new("diagram.draw", "desenhar", Risk.Reversible), new("diagram.change", "mudar", Risk.Reversible)], TimeProvider.System, onScreen: () => open ? Read(Flow) : null);
        await mind.ThinkAsync(new(said, "pt"), _ => { }, default); var offered = m.Seen[0].Schema.ToJsonString(); Assert.Equal(draw, offered.Contains("diagram.draw")); Assert.Equal(open, offered.Contains("diagram.change"));
    }

    [Fact]
    public void ReadsPlansAndNeverWaitsInCircles()
    {
        var d = Read("""{"kind":"schedule","title":"site","start":"2027-01-04","tasks":[{"n":1,"text":"desenhar","who":"Ana","days":5,"after":[3]},{"n":2,"text":"programar","who":"","days":9999,"after":[1,2,8]},{"n":3,"text":"publicar","who":"","days":0,"after":[2]}],"note":""}""");
        Assert.Equal([new(3, 1), new(1, 2)], d.Links); Assert.Equal([5, Schedule.MostDays, 0], d.Nodes.Select(n => n.Days)); Assert.Equal(new(2027, 1, 4), d.Start); Assert.Equal(3, Schedule.Of(d).Count);
        var m = Read("""{"kind":"stories","title":"loja","activities":[{"text":"buscar","stories":[{"text":"buscar por nome","release":1},{"text":"filtrar","release":2}]}],"note":""}""");
        Assert.Equal(["MVP", "Entrega 2"], m.Releases); Assert.Equal([null, "MVP", "Entrega 2"], m.Nodes.Select(n => n.Who));
        foreach (var x in new[] { d, m }) { var back = Read(Sketch.Write(x)); Assert.Equal(x.Nodes, back.Nodes); Assert.Equal(x.Links.OrderBy(l => l.To), back.Links.OrderBy(l => l.To)); Assert.Equal(x.Start, back.Start); Assert.Equal(x.Releases, back.Releases); }
    }

    [Fact]
    public async Task ANewStoryNeverCostsAnOldOne()
    {
        var map = new Diagram(DiagramKind.Stories, "loja", [new(1, "Buscar"), new(2, "Buscar por nome", "MVP", Parent: 1), new(3, "Pagar"), new(4, "Pagar com Pix", "MVP", Parent: 3)], []) { Releases = ["MVP"] };
        var m = new Model("""{"kind":"add","stories":[{"activity":"buscar","text":"filtrar por preço","release":2},{"activity":"Avaliar","text":"dar nota","release":2},{"activity":"Pagar","text":"pagar com pix","release":1}]}""");
        var d = (await new LocalMind(m, () => [], TimeProvider.System).DraftAsync(new(new("inclui filtro e nota na segunda entrega", "pt"), "stories", map), _ => { }, default)).Diagram!;
        Assert.Equal(["Buscar", "Buscar por nome", "Filtrar por preço", "Pagar", "Pagar com Pix", "Avaliar", "Dar nota"], d.Nodes.Select(n => n.Text)); Assert.Equal([0, 1, 1, 0, 4, 0, 6], d.Nodes.Select(n => n.Parent)); Assert.Equal("Entrega 2", d.Nodes[2].Who);
        Assert.Equal("Entrega 2", Sketch.Grow("""{"kind":"add","stories":[{"activity":"Pagar","text":"Pagar com Pix","release":2}]}""", map, "pt").Diagram!.Nodes[3].Who); Assert.Equal("Essa história já está no mapa.", Sketch.Grow("""{"kind":"add","stories":[{"activity":"Pagar","text":"Pagar com Pix","release":1}]}""", map, "pt").Note);
        Assert.False(Sketch.Adds(new(new("tira o pix e coloca boleto", "pt"), "stories", map)));
    }

    [Fact]
    public void AStepLeftBehindReturnsToThePath()
    {
        var d = Read("""{"kind":"flow","title":"a","steps":[{"n":1,"type":"step","who":"","text":"liberar","next":3},{"n":2,"type":"step","who":"","text":"emitir nota","next":3},{"n":3,"type":"question","who":"","text":"acima de dez mil?","yes":4,"no":0},{"n":4,"type":"step","who":"","text":"conferir contrato","next":0}],"note":""}""");
        Assert.Equal([new(1, 2), new(2, 3), new(3, 4, "Sim"), new(3, 0, "Não"), new(4, 0)], d.Links);
    }

    [Fact]
    public void OtherKindsAreReadAndWrittenBack()
    {
        foreach (var s in new[] { """{"kind":"sequence","title":"Login","messages":[{"from":"Cliente","to":"Site","text":"Entra","reply":false},{"from":"site","to":"cliente","text":"Ok","reply":true}],"note":""}""", """{"kind":"mind","title":"Riscos","branches":[{"text":"Prazo","items":["Atraso","Férias"]},{"text":"Custo","items":[]}],"note":""}""", """{"kind":"structure","title":"Time","links":[{"from":"Ana","text":"","to":"Bruno"},{"from":"Ana","text":"Lidera","to":"Carla"}],"note":""}""" })
        { var d = Read(s); Assert.Equal(d.Kind == DiagramKind.Sequence ? 2 : 3 + (d.Kind == DiagramKind.Mind ? 1 : 0), d.Nodes.Count); var again = Read(Sketch.Write(d)); Assert.Equal(d.Nodes, again.Nodes); Assert.Equal(d.Links, again.Links); }
    }

    [Fact]
    public void TheEngineAcceptsEveryFormat() { foreach (var kind in DiagramKind.All.Append(null)) { var g = Grammar.From(Sketch.Schema(kind)); Assert.Contains("root ::=", g); Assert.Contains("none", g); } }
}
