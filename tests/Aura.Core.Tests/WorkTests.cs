using System.Net;
using System.Text;
using System.Text.Json;
using Aura.Core.Desktop;
using Aura.Core.Diagrams;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Work;

namespace Aura.Core.Tests;

public sealed class WorkTests : IDisposable
{
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2027, 1, 13, 15, 0, 0, TimeSpan.Zero); public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    /// <summary>Um Trello e um Jira de mentira, com as respostas no formato dos de verdade.</summary>
    private sealed class Net : HttpMessageHandler
    {
        public List<(string Method, string Url, string Key, string Body)> Seen = []; public HttpStatusCode? Fail; public int FailAfter; public string Limited = "";
        public IEnumerable<(string Method, string Url, string Key, string Body)> Writes => Seen.Where(s => s.Method != "GET" && !s.Url.EndsWith("/search/jql", StringComparison.Ordinal));
        private const string B = "aaaaaaaaaaaaaaaaaaaaaaa1", L1 = "bbbbbbbbbbbbbbbbbbbbbbb1", L2 = "bbbbbbbbbbbbbbbbbbbbbbb2", L3 = "bbbbbbbbbbbbbbbbbbbbbbb3";
        private static string Card(string n, string name, string list, string due = "null", string at = "2027-01-12T10:00:00.000Z", string who = "") => $$"""{"id":"cccccccccccccccccccccc{{n}}","name":"{{name}}","idList":"{{list}}","due":{{due}},"dueComplete":false,"dateLastActivity":"{{at}}","idMembers":[{{who}}],"shortUrl":"https://trello.com/c/x{{n}}"}""";
        private static string Issue(int n, string title, string status, string category, string who = "null", string due = "null") =>
            "{\"key\":\"PORT-" + n + "\",\"fields\":{\"summary\":\"" + title + "\",\"status\":{\"id\":\"" + category + "\",\"name\":\"" + status + "\",\"statusCategory\":{\"key\":\"" + category + "\"}},\"assignee\":" + who + ",\"duedate\":" + due + ",\"updated\":\"2027-01-02T09:00:00.000+0000\"}}";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            var url = r.RequestUri!.AbsoluteUri; var body = r.Content is null ? "" : await r.Content.ReadAsStringAsync(c); Seen.Add((r.Method.Method, url, r.Headers.Authorization?.ToString() ?? "", body)); HttpResponseMessage Say(string s, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(s) };
            if (Fail is { } f && (r.Method != HttpMethod.Get && !url.Contains("search/jql")) && Writes.Count() > FailAfter) return Say("""{"errorMessages":[],"errors":{"priority":"Prioridade é obrigatória"}}""", f);
            if (Limited.Length > 0 && url.StartsWith("https://" + Limited, StringComparison.Ordinal) && !url.Contains("tenant_info")) return Say("", HttpStatusCode.Unauthorized);
            var path = r.RequestUri.AbsolutePath; if (path.StartsWith("/ex/jira/", StringComparison.Ordinal)) path = path[(path.IndexOf("/rest", StringComparison.Ordinal))..];
            return Say((r.Method.Method, path) switch
            {
                (_, "/1/members/me") => """{"id":"me1","fullName":"Pessoa Teste"}""", (_, "/1/members/me/boards") => $$"""[{"id":"{{B}}","name":"Portal do Cliente","dateLastActivity":"2027-01-10T00:00:00.000Z"},{"id":"aaaaaaaaaaaaaaaaaaaaaaa2","name":"Casa Nova","dateLastActivity":"2027-01-11T00:00:00.000Z"}]""",
                ("GET", $"/1/boards/{B}/lists") => $$"""[{"id":"{{L1}}","name":"Backlog"},{"id":"{{L2}}","name":"Em andamento"},{"id":"{{L3}}","name":"Concluído"}]""", ("GET", $"/1/boards/{B}/members") => """[{"id":"me1","fullName":"Pessoa Teste"},{"id":"ana","fullName":"Ana Souza"}]""",
                ("GET", $"/1/boards/{B}/cards/visible") => "[" + string.Join(",", Card("01", "Revisar contrato", L1, "\"2027-01-08T12:00:00.000Z\"", who: "\"ana\""), Card("02", "Tela de login", L2, at: "2027-01-03T10:00:00.000Z", who: "\"me1\""), Card("03", "Integrar pagamento", L2), Card("04", "Logo novo", L3, "\"2027-01-01T12:00:00.000Z\"")) + "]",
                (_, "/_edge/tenant_info") => """{"cloudId":"11111111-2222-3333-4444-555555555555"}""", (_, "/rest/api/3/myself") => """{"accountId":"eu","displayName":"Pessoa Teste"}""", (_, "/rest/api/3/project/search") => """{"values":[{"id":"1","key":"PORT","name":"Portal Interno"}]}""",
                (_, "/rest/api/3/search/jql") => body.Contains("nextPageToken") ? "{\"issues\":[" + Issue(13, "Relatório mensal", "A fazer", "new") + "],\"isLast\":true}" : "{\"issues\":[" + Issue(12, "Erro no boleto", "Fazendo", "indeterminate", """{"accountId":"eu","displayName":"Pessoa Teste"}""", "\"2027-01-12\"") + "],\"nextPageToken\":\"t2\"}",
                ("GET", "/rest/api/3/issue/PORT-12/transitions") => """{"transitions":[{"id":"31","name":"Terminar","to":{"id":"9","name":"Feito","statusCategory":{"key":"done"}}},{"id":"11","name":"Voltar","to":{"id":"1","name":"A fazer","statusCategory":{"key":"new"}}}]}""",
                (_, "/rest/api/3/issue/createmeta/PORT/issuetypes") => """{"issueTypes":[{"id":"1","name":"Epic","subtask":false,"hierarchyLevel":1},{"id":"2","name":"Subtarefa","subtask":true,"hierarchyLevel":-1},{"id":"3","name":"História","subtask":false,"hierarchyLevel":0},{"id":"4","name":"Tarefa","subtask":false,"hierarchyLevel":0}]}""",
                _ when r.Method != HttpMethod.Get => "", _ => throw new InvalidOperationException("caminho inesperado: " + url),
            });
        }
    }
    private sealed class Screen : IDisplay { public void Send(UiMessage m) { } }
    private sealed class Opener : IOpener { public List<Uri> Pages = []; public void OpenPage(Uri p) => Pages.Add(p); public void OpenFile(string p) => throw new NotSupportedException(); public void OpenFolder(string p) => throw new NotSupportedException(); public void Reveal(string p) => throw new NotSupportedException(); public void OpenSettings(string p) => throw new NotSupportedException(); }
    private readonly Net _net = new(); private readonly WorkWeb _web; private readonly AuraDatabase _db = new(":memory:"); private readonly Board _board = new(new Screen()); private readonly Opener _opener = new(); private TrelloAccount? _trello = new(new string('a', 32), "S3GR3D0" + new string('b', 60)); private JiraAccount? _jira; private readonly List<string> _windows = []; private string? _question; private readonly Choices _choices = new(new Clock()); private WorkPlace? _kept; private readonly ToolExecutor _tools;
    public WorkTests()
    {
        _web = new(_net); _tools = new([.. new WorkTools([new Trello(_web, () => _trello), new Jira(_web, () => _jira)], _board, _db, _opener, _choices, _windows.Add, s => { if (s == "trello") _trello = null; else _jira = null; }, null, p => _kept = p, new Clock()).Create()], new PermissionPolicy(), _db);
    }
    public void Dispose() { _web.Dispose(); _db.Dispose(); }
    private void UseJira() { _trello = null; _jira = new("empresa.atlassian.net", "eu@example.com", "S3GR3D0" + new string('t', 60), null, "eu"); }
    private Task<ToolResult> Say(string said, bool yes = true) { var call = new IntentRouter().Interpret(said, "pt"); Assert.NotNull(call); Assert.StartsWith("work.", call.Tool); return Run(call.Tool, yes, [.. call.Arguments.Select(a => (a.Key, a.Value))]); }
    private Task<ToolResult> Run(string tool, bool yes = true, params (string, object)[] a) { _question = null; return _tools.RunAsync(new(tool, a.ToDictionary(x => x.Item1, x => x.Item2)), "pt", (p, _) => { _question = p.Question; return Task.FromResult(yes); }, default); }

    [Fact]
    public async Task TellsHowTheBoardIsWithTheUrgentFirst()
    {
        Assert.Equal("Qual quadro? Tenho: Casa Nova, Portal do Cliente.", (await Say("como está o quadro")).Speech);
        var r = await Say("como está o quadro do portal"); Assert.Equal("Portal do Cliente tem 3 itens abertos, 2 em andamento. 1 atrasado; o mais antigo é Revisar contrato, com Ana Souza. 1 parado há 5 dias ou mais. 1 em andamento sem responsável.", r.Speech); Assert.Equal("Trello", r.Panel!.Source); Assert.Equal("Portal do Cliente", _kept!.Name);
        // Dali em diante não precisa repetir o nome.
        Assert.StartsWith("1 cartão com prazo vencido em Portal do Cliente. Revisar contrato, venceu há 5 dias.", (await Say("o que está atrasado no quadro")).Speech); Assert.StartsWith("1 cartão com você em Portal do Cliente. Tela de login.", (await Say("minhas tarefas no trello")).Speech); Assert.StartsWith("1 cartão sem movimento há 5 dias ou mais", (await Say("o que está parado no trello")).Speech);
        _choices.Current[0].Open(new("pt", new Dictionary<string, object>())); Assert.Equal("https://trello.com/c/x02", _opener.Pages.Single().AbsoluteUri); Assert.Empty(_net.Writes);
    }

    [Fact]
    public async Task CreatesAndMovesOnlyWithAYesAndSaysWhere()
    {
        await Say("cria um cartão no trello para ligar para o fornecedor", yes: false); Assert.Null(_question); await Say("como está o quadro do portal"); await Say("cria um cartão no trello para Ligar para o José", yes: false); Assert.Equal("Crio \"Ligar para o José\", na lista Backlog, no Trello, quadro Portal do Cliente?", _question); Assert.Empty(_net.Writes);
        await Say("cria um cartão no trello para Ligar para o José"); var made = _net.Writes.Single(); Assert.Equal("POST", made.Method); Assert.Contains("name=Ligar%20para%20o%20Jos%C3%A9", made.Url); Assert.Contains("idList=bbbbbbbbbbbbbbbbbbbbbbb1", made.Url);
        await Say("move o cartão tela de login para concluído", yes: false); Assert.Equal("Movo \"Tela de login\" de Em andamento para Concluído, no Trello, quadro Portal do Cliente?", _question); Assert.Single(_net.Writes); Assert.Equal("Pronto, está em Concluído.", (await Say("move o cartão tela de login para feito")).Speech); Assert.EndsWith("/1/cards/cccccccccccccccccccccc02?idList=bbbbbbbbbbbbbbbbbbbbbbb3", _net.Writes.Last().Url);
        Assert.StartsWith("Já existe um cartão aberto", (await Run("work.add", false, ("title", "revisar contrato"))) is { } && _question is { } q ? q : ""); Assert.Contains("senha", (await Run("work.add", true, ("title", "a senha é abacaxi123"))).Speech); Assert.Equal(2, _net.Writes.Count());
        Assert.StartsWith("Não sei qual etapa é", (await Run("work.move", true, ("which", "tela de login"), ("to", "homologação"))).Speech); Assert.StartsWith("Não achei esse cartão", (await Run("work.move", true, ("which", "foguete"), ("to", "feito"))).Speech);
    }

    [Fact]
    public async Task WhatTheMindMadeUpDoesNotGoToTheBoard()
    {
        Task<ToolResult> Said(string said, string tool, params (string, object)[] a) => _tools.RunAsync(new(tool, a.ToDictionary(x => x.Item1, x => x.Item2)) { Said = said, Origin = CallOrigin.LanguageModel }, "pt", (p, _) => { _question = p.Question; return Task.FromResult(true); }, default);
        await Said("bota um cartão no portal pra revisar o contrato", "work.add", ("title", "Rever contrato"), ("detail", "Garantir conformidade e melhores condições."), ("place", "portal")); Assert.DoesNotContain("descrição", _question); Assert.EndsWith("desc=", _net.Writes.Single().Url);
        await Said("cria revisar proposta no portal, com a descrição falar com a Ana primeiro", "work.add", ("title", "Revisar proposta"), ("detail", "Falar com a Ana primeiro."), ("place", "portal")); Assert.EndsWith(", com a descrição: Falar com a Ana primeiro?", _question);
        // Só o Trello está ligado: o Jira que ninguém citou não atrapalha, o que foi citado é avisado.
        Assert.StartsWith("Portal do Cliente tem", (await Said("como anda o quadro", "work.show", ("place", "jira"))).Speech); Assert.StartsWith("O Jira não está conectado", (await Said("como anda o Jira", "work.show", ("place", "jira"))).Speech);
    }

    [Fact]
    public async Task WithBothConnectedOnlyTheServiceSaidCounts()
    {
        _jira = new("empresa.atlassian.net", "eu@example.com", new string('t', 60), null, "eu"); await Run("work.show", true, ("place", "jira"));
        await _tools.RunAsync(new("work.move", new Dictionary<string, object> { ["which"] = "PORT-12", ["to"] = "concluído", ["place"] = "trello" }) { Said = "o PORT-12 já terminou", Origin = CallOrigin.LanguageModel }, "pt", (p, _) => { _question = p.Question; return Task.FromResult(false); }, default); Assert.StartsWith("Movo PORT-12", _question);
    }

    [Fact]
    public async Task SendsTheStoryMapWithoutRepeatingWhatExists()
    {
        _board.Put(new Diagram(DiagramKind.Stories, "Portal", [new(1, "Entrar"), new(2, "Tela de login", "MVP", Parent: 1), new(3, "Recuperar senha", "MVP", Parent: 1), new(4, "Entrar com Google", "Entrega 2", Parent: 1)], []) { Releases = ["MVP", "Entrega 2"] });
        await Say("manda as histórias para o quadro do portal", yes: false); Assert.Equal("Crio 2 cartões, na lista Backlog, no Trello, quadro Portal do Cliente? Pulei 1 que já existe.", _question); Assert.Empty(_net.Writes);
        _net.Fail = HttpStatusCode.TooManyRequests; _net.FailAfter = 1; var r = await Say("manda as histórias para o quadro do portal"); Assert.StartsWith("Criei 1 de 2 e parei.", r.Speech); Assert.False(r.Ok); _net.Fail = null;
        Assert.Contains("Entrega%3A%20MVP", _net.Writes.First().Url); Assert.Equal("Pronto, 2 cartões criados em Portal do Cliente.", (await Say("joga isso no trello")).Speech);
    }

    [Fact]
    public async Task SpeaksJiraTheSameWay()
    {
        UseJira(); Assert.StartsWith("Portal Interno tem 2 itens abertos, 1 em andamento. 1 atrasado; o mais antigo é Erro no boleto, com Pessoa Teste.", (await Say("como está o jira")).Speech); Assert.Contains("statusCategory != Done", _net.Seen.First(s => s.Url.EndsWith("jql")).Body);
        await Say("como está a sprint"); Assert.Contains("openSprints", _net.Seen.Last().Body);
        await Run("work.move", true, ("which", "PORT 12"), ("to", "concluído")); Assert.Equal("Movo PORT-12, Erro no boleto de Fazendo para Feito, no Jira, projeto Portal Interno?", _question); Assert.Equal("""{"transition":{"id":"31"}}""", _net.Writes.Single().Body); await Run("work.move", false, ("which", "12"), ("to", "a fazer")); Assert.Contains("para A fazer", _question);
        await Run("work.add", true, ("title", "Trocar logo"), ("detail", "Usar o novo.\nAprovado.")); using var sent = JsonDocument.Parse(_net.Writes.Last().Body); var f = sent.RootElement.GetProperty("fields"); Assert.Equal(("PORT", "4", "Trocar logo", 2), (f.GetProperty("project").GetProperty("key").GetString(), f.GetProperty("issuetype").GetProperty("id").GetString(), f.GetProperty("summary").GetString(), f.GetProperty("description").GetProperty("content").GetArrayLength()));
        _net.Fail = HttpStatusCode.BadRequest; _net.FailAfter = 0; Assert.Equal("O serviço recusou o pedido. Prioridade é obrigatória", (await Run("work.add", true, ("title", "Outra"))).Speech); await Run("work.open", true, ("which", "port 12")); Assert.Equal("https://empresa.atlassian.net/browse/PORT-12", _opener.Pages.Single().AbsoluteUri);
    }

    [Fact]
    public async Task AdviceCarriesFactsAndTheirSource()
    {
        var r = await Run("work.advise", true, ("place", "portal")); Assert.Equal("Trello, Portal do Cliente", r.NotesFrom); Assert.Contains("- Revisar contrato [Backlog] Ana Souza, ATRASADO há 5 dias", r.Notes); Assert.Contains("- Tela de login [Em andamento] Pessoa Teste, parado há 10 dias", r.Notes); Assert.DoesNotContain("Logo novo", r.Notes);
    }

    [Fact]
    public async Task KeysGoOnlyInTheHeaderAndOnlyToTheService()
    {
        await Run("work.show", true, ("place", "portal")); UseJira(); await Run("work.show"); Assert.All(_net.Seen, s => { Assert.DoesNotContain("S3GR3D0", s.Url + s.Body); Assert.StartsWith("https://", s.Url); }); Assert.Contains(_net.Seen, s => s.Key.StartsWith("OAuth oauth_consumer_key=\"aaaa")); Assert.Contains(_net.Seen, s => s.Key == "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_jira!.Email}:{_jira.Token}")));
        Assert.DoesNotContain("S3GR3D0", $"{_jira} {new TrelloAccount("k", "S3GR3D0")}"); foreach (var host in new[] { "evil.com", "atlassian.net.evil.com", "a.b.atlassian.net", "empresa.atlassian.net@evil.com" }) await Assert.ThrowsAsync<InvalidOperationException>(() => _web.SendAsync(HttpMethod.Get, host, "/", null, null, default));
    }

    [Theory, InlineData("o LOJA-7 já está pronto", true), InlineData("terminei o PORT-12", true), InlineData("PORT 12 concluído", true), InlineData("a sprint 7 já está pronta", false), InlineData("o Windows 11 está pronto", false), InlineData("o contrato já está pronto", false)]
    public void AFinishedCardMoves(string said, bool moves)
    {
        var call = new IntentRouter().Interpret(said, "pt"); Assert.Equal(moves, call?.Tool == "work.move"); if (moves) Assert.Equal("concluído", call!.Arguments["to"]);
    }

    [Theory]
    [InlineData("https://Empresa.atlassian.net/jira/software/projects/X", "empresa.atlassian.net")] [InlineData("empresa", "empresa.atlassian.net")] [InlineData("http://empresa.atlassian.net", null)] [InlineData("jira.empresa.com.br", null)] [InlineData("empresa.atlassian.net.evil.com", null)] [InlineData("", null)]
    public void OnlyAtlassianGetsTheKey(string typed, string? site) => Assert.Equal(site, JiraAccount.SiteOf(typed));

    [Fact]
    public async Task ALimitedTokenGoesThroughTheCentralGate()
    {
        _net.Limited = "empresa.atlassian.net"; var (a, name) = await Jira.CheckAsync(_web, new("empresa.atlassian.net", "eu@example.com", new string('t', 60)), default); Assert.Equal(("Pessoa Teste", "eu", "11111111-2222-3333-4444-555555555555"), (name, a.Me, a.Cloud)); Assert.StartsWith("https://api.atlassian.com/ex/jira/11111111-", _net.Seen.Last().Url); Assert.Empty(_net.Seen.Single(s => s.Url.Contains("tenant_info")).Key);
    }

    [Fact]
    public async Task WithoutAnAccountItOffersToConnect()
    {
        Assert.Contains("Cole a chave", (await Say("conecta o jira")).Speech); Assert.Equal(["jira"], _windows); await Say("desconecta o trello", yes: false); Assert.NotNull(_trello); await Say("desconecta o trello"); Assert.Null(_trello);
        Assert.StartsWith("O Trello e o Jira não estão conectados", (await Say("como está o trello")).Speech); Assert.Empty(_net.Seen); Assert.False(WorkTools.Offered(new("work.show", "", Risk.Network), false)); Assert.True(WorkTools.Offered(new("work.connect", "", Risk.Reversible), false));
    }

    [Theory]
    [InlineData("como está a sprint hoje", "work.show")] [InlineData("quais são os quadros do trello", "work.places")] [InlineData("manda o cronograma para o jira", "work.send")] [InlineData("coloca as tarefas do projeto no trello", "work.send")] [InlineData("integra com o trello", "work.connect")] [InlineData("tem algo atrasado no jira", "work.show")]
    [InlineData("abre o trello", "programs.open")] [InlineData("passa a história cinco para a segunda entrega", "diagram.edit")] [InlineData("coloca a música para tocar", null)] [InlineData("me lembra da sprint amanhã às nove", "reminder.add")] [InlineData("o que é um quadro kanban", null)]
    public void KnowsWhatIsForTheBoard(string said, string? tool) => Assert.Equal(tool, new IntentRouter().Interpret(said, "pt")?.Tool);
}
