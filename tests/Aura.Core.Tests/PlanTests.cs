using Aura.Core.Assistant;
using Aura.Core.Diagrams;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

/// <summary>Mapa de histórias e cronograma.</summary>
public sealed class PlanTests : IDisposable
{
    private sealed class Screen : IDisplay { public void Send(UiMessage m) { } }
    private sealed class Drafter(Diagram d) : IDrafter { public ToolResult? Unavailable(string language) => null; public Task<Draft> DraftAsync(DraftOrder o, Action<Diagram> p, CancellationToken c) => Task.FromResult(new Draft(d, null)); }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }

    internal static readonly Diagram Map = new(DiagramKind.Stories, "Loja", [new(1, "Buscar produto"), new(2, "Buscar por nome", "MVP", Parent: 1), new(3, "Filtrar por preço", "Versão completa", Parent: 1), new(4, "Pagar"), new(5, "Pagar com Pix", "MVP", Parent: 4), new(6, "Guardar cartão", "Versão completa", Parent: 4)], []) { Releases = ["MVP", "Versão completa"] };
    // 1 e 2 seguram o fim; 3 tem folga. Começa numa segunda.
    internal static readonly Diagram Plan = new(DiagramKind.Schedule, "Site", [new(1, "Desenhar telas", "Ana", Days: 5), new(2, "Programar", "Bruno", Days: 3), new(3, "Escrever textos", Days: 1), new(4, "Publicar")], [new(1, 2), new(1, 3), new(2, 4), new(3, 4)]) { Start = new(2027, 1, 4) };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "aura-planos-" + Guid.NewGuid().ToString("N")); private readonly AuraDatabase _db = new(":memory:"); private readonly Board _board = new(new Screen());
    public void Dispose() { _db.Dispose(); if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }
    private Task<ToolResult> Say(string said, Diagram? drawn = null)
    {
        var tools = new ToolExecutor([.. new DiagramTools(_board, new Drafter(drawn ?? Plan), _db, _db, _folder, new Clock()).Create()], new PermissionPolicy(), _db);
        var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); return tools.RunAsync(call with { Said = said }, "pt", (_, _) => Task.FromResult(true), default);
    }

    [Fact]
    public void DatesSkipWeekendsAndShowWhatHoldsTheEnd()
    {
        var p = Schedule.Of(Plan); Assert.Equal([(4, 8), (11, 13), (11, 11), (13, 13)], p.Select(x => (x.From.Day, x.To.Day))); Assert.Equal([true, true, false, true], p.Select(x => x.Critical));
        // 25 de dezembro é sexta: depois da quinta vem a segunda.
        Assert.Equal(new(2026, 12, 28), Workdays.Add(new(2026, 12, 24), 1)); Assert.Equal(new(2026, 4, 5), Workdays.Easter(2026)); Assert.Equal(new(2027, 3, 28), Workdays.Easter(2027)); Assert.True(Workdays.Holiday(new(2027, 3, 26)));
    }

    [Theory]
    [InlineData("5 de janeiro", "2027-01-05")] [InlineData("cinco de janeiro", "2027-01-05")] [InlineData("vinte e cinco de janeiro", "2027-01-25")] [InlineData("primeiro de março", "2027-03-01")] [InlineData("dia dez", "2027-01-10")] [InlineData("dia 30", "2026-12-30")] [InlineData("segunda que vem", "2026-12-28")]
    [InlineData("amanhã", "2026-12-27")] [InlineData("depois de amanhã", "2026-12-28")] [InlineData("10 de março de 2028", "2028-03-10")] [InlineData("31 de fevereiro", null)] [InlineData("quando der", null)] [InlineData("sábado", "2027-01-02")]
    public void UnderstandsSpokenDates(string said, string? day) => Assert.Equal(day, SpokenDate.In(said, new(2026, 12, 26))?.ToString("yyyy-MM-dd"));

    [Theory]
    [InlineData("monta o cronograma do lançamento do site", "diagram.draw", "schedule")] [InlineData("faz um gráfico de gantt da migração", "diagram.draw", "schedule")] [InlineData("cria um mapa de histórias do aplicativo de entregas", "diagram.draw", "stories")] [InlineData("make a story map for the store", "diagram.draw", "stories")]
    [InlineData("a tarefa dois leva dez dias", "diagram.edit", "days")] [InlineData("muda a tarefa programar para duas semanas", "diagram.edit", "days")] [InlineData("o cronograma começa dia dez de janeiro", "diagram.edit", "start")] [InlineData("tira a tarefa três", "diagram.edit", "remove")]
    [InlineData("passa a história pagar com pix para a segunda entrega", "diagram.edit", "move")] [InlineData("salva o cronograma em planilha", "diagram.save", null)] [InlineData("fecha o mapa de histórias", "diagram.close", null)] [InlineData("abre o cronograma do site", "diagram.open", null)]
    public void UnderstandsPlanning(string said, string tool, string? detail)
    {
        var c = new IntentRouter().Interpret(said, "pt"); Assert.Equal(tool, c?.Tool); if (detail is not null) Assert.Equal(detail, c!.Arguments.GetValueOrDefault("kind") ?? c.Arguments.GetValueOrDefault("how"));
    }

    [Theory, InlineData("anota a tarefa de ligar para o cliente", "memory.save"), InlineData("fecha o mapa", "map.close"), InlineData("mostra o mapa", "map.show")]
    public void LeavesTheRestAlone(string said, string tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);

    [Fact]
    public async Task ChangingThePlanMovesTheEnd()
    {
        Assert.Equal("Pronto, 4 tarefas. Começa em 11 de janeiro e termina em 20 de janeiro. As durações que você não disse são estimativas minhas.", (await Say("monta o cronograma do site, começando dia 11 de janeiro", Plan with { Start = new(2027, 6, 1) })).Speech);
        Assert.Equal("Agora termina em 22 de janeiro.", (await Say("a tarefa dois leva uma semana")).Speech); Assert.Equal("Agora termina em 2 de fevereiro.", (await Say("o cronograma começa em 20 de janeiro")).Speech);
        // Sai a do meio e quem esperava por ela passa a esperar a anterior.
        await Say("tira a tarefa dois"); Assert.Equal([new(1, 2), new(1, 3), new(2, 3)], _board.Current!.Links.OrderBy(l => l.From).ThenBy(l => l.To)); await Say("desfaz"); Assert.Equal(4, _board.Current!.Nodes.Count);
        Assert.Equal("Pronto, 4 tarefas. Começa em 28 de dezembro e termina em 7 de janeiro. As durações que você não disse são estimativas minhas.", (await Say("faz um cronograma do site", Plan with { Start = new(2027, 6, 1) })).Speech);
    }

    [Fact]
    public void WhatThePersonSaidBeatsTheModel()
    {
        // O modelo pôs os textos logo depois das telas e deu dono a tudo.
        var d = new Diagram(DiagramKind.Schedule, "Site", [new(1, "Levantamento", "Equipe", Days: 5), new(2, "Desenho das telas", "Ana", Days: 8), new(3, "Programação", Days: 15), new(4, "Redação de textos", Days: 5), new(5, "Testes", Days: 5)], [new(1, 2), new(2, 3), new(1, 4), new(3, 5), new(4, 5)]);
        var h = d.Heed("levantamento uma semana, a Ana faz o desenho das telas em oito dias, depois programação três semanas, textos em paralelo com a programação, testes uma semana", null);
        Assert.Equal([new(1, 2), new(2, 3), new(2, 4), new(3, 5), new(4, 5)], h.Links.OrderBy(l => l.From).ThenBy(l => l.To)); Assert.Equal([null, "Ana", null, null, null], h.Nodes.Select(n => n.Who));
        var chained = d with { Links = [new(1, 2), new(2, 3), new(3, 4), new(4, 5)] }; Assert.Equal([new(1, 2), new(2, 3), new(2, 4), new(4, 5)], chained.Heed("textos em paralelo com a programação", null).Links.OrderBy(l => l.From).ThenBy(l => l.To));
        Assert.Equal("Ana", d.Heed("transforma isso em cronograma", null).Nodes[1].Who); Assert.Equal("Equipe", d.Heed("aumenta os testes", d).Nodes[0].Who);
    }

    [Fact]
    public async Task StoriesMoveBetweenReleases()
    {
        Assert.Equal("Pronto, 4 histórias, sendo 2 na primeira entrega.", (await Say("cria um mapa de histórias da loja", Map)).Speech);
        await Say("passa a história pagar com pix para a segunda entrega"); Assert.Equal("Versão completa", _board.Current!.Nodes[4].Who); await Say("passa a história pagar com pix para o MVP"); Assert.Equal("MVP", _board.Current!.Nodes[4].Who);
        await Say("passa a história pagar com pix para a terceira entrega"); Assert.Equal("Entrega 3", _board.Current!.Nodes[4].Who); Assert.Equal(3, _board.Current!.Releases.Count); await Say("desfaz"); Assert.Equal(2, _board.Current!.Releases.Count);
        await Say("salva o mapa de histórias em planilha"); Assert.Equal("História;Atividade;Entrega\r\nBuscar por nome;Buscar produto;MVP\r\nPagar com Pix;Pagar;MVP\r\nFiltrar por preço;Buscar produto;Versão completa\r\nGuardar cartão;Pagar;Versão completa\r\n", File.ReadAllText(Directory.GetFiles(_folder, "*.csv").Single()));
        _db.SaveDiagram(Plan, null, DateTimeOffset.UnixEpoch); Assert.Equal((Plan.Start, "Buscar produto"), (System.Text.Json.JsonSerializer.Deserialize<Diagram>(System.Text.Json.JsonSerializer.Serialize(Plan))!.Start, _db.Diagrams[0].Diagram.Nodes[0].Text)); Assert.Equal(Map.Releases, System.Text.Json.JsonSerializer.Deserialize<Diagram>(System.Text.Json.JsonSerializer.Serialize(Map))!.Releases);
    }

    [Fact]
    public void ASheetNeverCarriesAFormula()
    {
        var text = Export.Write(Plan with { Nodes = [new(1, "=HYPERLINK(\"x\")", "+Ana", Days: 2)], Links = [] }, Export.Sheet, "pt"); Assert.EndsWith("1;\"'=HYPERLINK(\"\"x\"\")\";'+Ana;2;04/01/2027;05/01/2027;;sim\r\n", text);
    }

    [Fact]
    public void NothingOverlapsInTheDrawing()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var r = new Random(seed); var n = r.Next(1, 25); string Text() => string.Join(' ', Enumerable.Repeat("palavra", r.Next(1, 9)));
            var plan = new Diagram(DiagramKind.Schedule, "x", [.. Enumerable.Range(1, n).Select(i => new Node(i, Text(), r.Next(2) == 0 ? "Equipe" : null, Days: r.Next(0, 40)))], [.. Enumerable.Range(2, n - 1).Select(i => new Link(r.Next(1, i), i))]) { Start = new(2027, 1, 4) };
            var map = Map with { Nodes = [.. Map.Nodes.Select(x => x with { Text = Text() })] };
            foreach (var s in new[] { Layout.Of(plan), Layout.Of(map) })
                foreach (var a in s.Shapes) { Assert.True(a.X >= 0 && a.Right <= s.W + 60, $"{seed} {a.Key} sai do desenho"); foreach (var b in s.Shapes) if (string.CompareOrdinal(a.Key, b.Key) < 0) Assert.False(a.X < b.Right - .5 && b.X < a.Right - .5 && a.Y < b.Bottom - .5 && b.Y < a.Bottom - .5, $"{seed}: {a.Key} sobre {b.Key}"); }
        }
    }
}
