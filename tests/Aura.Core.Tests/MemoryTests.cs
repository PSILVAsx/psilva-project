using System.Text;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class MemoryTests : IDisposable
{
    private sealed class Screen : IDisplay { public List<UiMessage> Sent { get; } = []; public void Send(UiMessage m) => Sent.Add(m); }
    private readonly string _folder = Directory.CreateTempSubdirectory("aura-memoria-").FullName; private readonly string _file; private AuraDatabase _db; private readonly Screen _screen = new(); private readonly IntentRouter _router = new();
    public MemoryTests() { _file = Path.Combine(_folder, "aura.db"); _db = new(_file); }
    public void Dispose() { _db.Dispose(); Directory.Delete(_folder, true); }

    private string? _asked;
    /// <summary>O caminho real: frase → regra → executor → ferramenta.</summary>
    private async Task<ToolResult> Say(string text, bool yes = true, CallOrigin origin = CallOrigin.Voice, string language = "pt")
    {
        _asked = null; var call = _router.Interpret(text, language); Assert.True(call is not null, text);
        return await new ToolExecutor([.. MemoryTools.Create(_db, _screen, TimeProvider.System)], new PermissionPolicy(), _db).RunAsync(call! with { Origin = origin }, language, (p, _) => { _asked = p.Question; return Task.FromResult(yes); }, default);
    }

    [Theory]
    [InlineData("Aura, lembra que a reunião do time é na terça, às 9h30.", "memory.save", "a reunião do time é na terça, às 9h30", null)]
    [InlineData("Anota aí: comprar café.", "memory.save", "comprar café", null)]
    [InlineData("não se esqueça de que o João está de férias", "memory.save", "o João está de férias", null)]
    [InlineData("Registra um risco: o fornecedor pode atrasar", "memory.save", "o fornecedor pode atrasar", "risk")]
    [InlineData("anota a decisão de que vamos usar Kanban", "memory.save", "vamos usar Kanban", "decision")]
    [InlineData("anota um impedimento, falta acesso ao servidor", "memory.save", "falta acesso ao servidor", "blocker")]
    [InlineData("Pode me chamar de senhor", "memory.save", "Pode me chamar de senhor", "preference")]
    [InlineData("Decidimos que a entrega é em março", "memory.suggest", "a entrega é em março", "decision")]
    [InlineData("remember that Anna's birthday is in May", "memory.save", "Anna's birthday is in May", null)]
    public void KeepsWhatWasSaidWithAccents(string said, string tool, string text, string? kind)
    {
        var call = _router.Interpret(said, "pt")!; Assert.Equal((tool, text), (call.Tool, (string)call.Arguments["text"])); Assert.Equal(kind, call.Arguments.GetValueOrDefault("kind"));
    }

    [Theory]
    [InlineData("esquece", "session.end")] [InlineData("esquece tudo", "session.end")] [InlineData("deixa pra lá", "session.end")] [InlineData("esquece o que é raio x", "vocabulary.forget")]
    [InlineData("como está a memória", "system.overview")] [InlineData("quem está usando a memória", "system.processes")] [InlineData("o que você sabe fazer", "aura.help")] [InlineData("fecha a memória", "ui.remove")] [InlineData("tira as anotações", "ui.remove")]
    [InlineData("o que você sabe sobre mim", "memory.recall")] [InlineData("quais são as decisões do projeto", "memory.recall")] [InlineData("mostra minhas anotações", "memory.recall")] [InlineData("esquece que o João está de férias", "memory.forget")]
    [InlineData("apaga a anotação sobre café", "memory.forget")] [InlineData("apaga tudo o que você sabe", "memory.forget")] [InlineData("cria um projeto chamado Portal do Cliente", "project.create")] [InlineData("vamos falar do projeto Portal", "project.open")]
    [InlineData("abre o projeto Portal", "project.open")] [InlineData("fecha o projeto", "project.close")] [InlineData("quais são meus projetos", "project.list")] [InlineData("como está o projeto", "project.summary")]
    [InlineData("resumo do projeto Portal", "project.summary")] [InlineData("apaga o projeto Portal", "project.delete")]
    public void EachPhraseGoesToItsPlace(string said, string tool) => Assert.Equal(tool, _router.Interpret(said, "pt")?.Tool);

    [Theory, InlineData("me lembra de ligar para o João às três"), InlineData("quais são os riscos de usar Kanban"), InlineData("lembra que dia foi a reunião")]
    public void WhatIsNotMemoryIsLeftForTheMind(string said) => Assert.NotEqual("memory", _router.Interpret(said, "pt")?.Tool.Split('.')[0]);

    [Fact]
    public async Task ProjectMemoriesSurviveARestart()
    {
        Assert.Contains("Portal do cliente", (await Say("cria o projeto portal do cliente")).Speech);
        Assert.Equal("Guardado no projeto Portal do cliente.", (await Say("anota a decisão: entrega em março")).Speech); await Say("registra um impedimento: falta acesso ao servidor");
        Assert.Equal("Isso eu já tinha guardado.", (await Say("anota a decisão: Entrega em março!")).Speech); await Say("me chama de senhor");
        _db.Dispose(); _db = new(_file);
        var r = await Say("como está o projeto"); Assert.Equal("Tem um impedimento e uma decisão. Impedimento mais recente: falta acesso ao servidor.", r.Speech); Assert.Equal("Portal do cliente", r.Panel!.Title);
        Assert.Contains("entrega em março", (await Say("quais são as decisões")).Speech); Assert.Contains("senhor", (await Say("o que você lembra sobre senhor")).Speech);
        Assert.Null(_db.Memories.Single(m => m.Kind == MemoryKind.Preference).Project);
        await Say("fecha o projeto"); Assert.Null(_db.Current); Assert.Contains("aberto", (await Say("abre o projeto portal")).Speech);
        Assert.False((await Say("abre o projeto Marte")).Ok);
    }

    [Fact]
    public async Task ForgettingAsksAndLeavesNoTraceInTheFile()
    {
        await Say("lembra que o cachorro se chama Rextalino"); await Say("lembra que gosto de café"); Assert.Contains("Rextalino", Everything());
        await Say("esquece que o cachorro se chama Rextalino", yes: false); Assert.Contains("Rextalino", _asked); Assert.Equal(2, _db.Memories.Count);
        var gone = await Say("esquece que o cachorro se chama Rextalino"); Assert.True(gone.ForgetsTalk); Assert.Equal("gosto de café", Assert.Single(_db.Memories).Text); Assert.DoesNotContain("Rextalino", Everything());
        Assert.Contains(_screen.Sent, m => m is RemovePanelMessage { Id: "memory" });
        Assert.Contains("nada guardado", (await Say("esquece que eu tenho um barco")).Speech); Assert.Null(_asked);
        await Say("apaga tudo o que você sabe"); Assert.Contains("uma anotação", _asked); Assert.Empty(_db.Memories);
    }
    private string Everything() => string.Concat(Directory.GetFiles(_folder).Select(f => { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); var b = new byte[s.Length]; s.ReadExactly(b); return Encoding.UTF8.GetString(b); }));

    [Fact]
    public async Task DeletingAProjectTakesOnlyItsOwnNotes()
    {
        await Say("cria o projeto Alfa"); await Say("anota comprar servidor"); await Say("cria o projeto Beta"); await Say("anota contratar alguém");
        await Say("apaga o projeto Alfa"); Assert.Contains("uma anotação", _asked); Assert.Equal("contratar alguém", Assert.Single(_db.Memories).Text); Assert.Equal("Beta", _db.Current!.Name);
    }

    [Theory]
    [InlineData("a senha do banco é girassol", true)] [InlineData("minha senha: girassol", true)] [InlineData("o pin do cartão 4321", true)] [InlineData("meu cartão é 4111 1111 1111 1111", true)] [InlineData("cpf 529.982.247-25", true)] [InlineData("ghp_abcdefghijklmnop1234567890", true)]
    [InlineData("preciso trocar a senha do servidor", false)] [InlineData("o telefone do João é 11 98765-4321", false)] [InlineData("a reunião é dia 20/01/2027 às 10:30", false)] [InlineData("o orçamento é 250.000,00 reais", false)]
    public async Task SecretsAreNeverKept(string text, bool secret)
    {
        var r = await Say("lembra que " + text); Assert.Equal(!secret, r.Ok); Assert.Equal(secret ? 0 : 1, _db.Memories.Count); if (secret) Assert.DoesNotContain("4111", r.Speech);
    }

    [Fact]
    public async Task TheBriefBringsWhatMattersAndStaysShort()
    {
        await Say("me chama de senhor"); await Say("cria o projeto Portal"); await Say("anota a decisão: o login usa conta Google"); await Say("fecha o projeto");
        for (var i = 0; i < 60; i++) _db.Save($"assunto número {i} " + new string('x', 200), MemoryKind.Note, null, DateTimeOffset.Now);
        var brief = _db.Brief("como vai funcionar o login do portal?"); Assert.Contains("conta Google", brief); Assert.Contains("senhor", brief); Assert.DoesNotContain("assunto número", brief);
        Assert.True(_db.Brief("assunto").Length <= 2300); Assert.Equal("", new AuraDatabase(":memory:").Brief("qualquer coisa"));
    }

    [Fact]
    public async Task OnlyGeneralQuestionsGoOnToTheMind()
    {
        Assert.True((await Say("o que você sabe sobre Scrum?")).AskMind); Assert.False((await Say("o que você lembra sobre Scrum?")).AskMind);
    }
}
