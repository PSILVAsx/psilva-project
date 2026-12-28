using System.Text;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;
using Aura.Core.World;

namespace Aura.Core.Tests;

public sealed class NewsTests
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2027, 1, 6, 13, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc; }
    private sealed class Opener : IOpener { public List<string> Pages { get; } = []; public void OpenFile(string p) { } public void OpenFolder(string p) { } public void Reveal(string p) { } public void OpenSettings(string p) { } public void OpenPage(Uri p) => Pages.Add(p.AbsoluteUri); }
    private sealed class Papers : IFeeds
    {
        public Dictionary<string, string> Xml { get; } = []; public List<string> Asked { get; } = [];
        public Task<byte[]> ReadAsync(string host, string path, CancellationToken c) { lock (Asked) Asked.Add(host + path); return Xml.TryGetValue(host, out var x) ? Task.FromResult(Encoding.UTF8.GetBytes(x)) : Task.FromException<byte[]>(new HttpRequestException("fora do ar")); }
    }
    private static string Feed(params string[] items) => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><rss version=\"2.0\"><channel><title>x</title>" + string.Concat(items) + "</channel></rss>";
    private static string Item(string title, string text = "", string link = "https://g1.globo.com/a.ghtml", string at = "Wed, 06 Jan 2027 09:00:00 -0300", string? by = null) =>
        $"<item><title>{title}</title><link>{link}</link><description><![CDATA[{text}]]></description><pubDate>{at}</pubDate>{(by is null ? "" : $"<source url=\"https://x.com\">{by}</source>")}</item>";

    private readonly Clock _clock = new(); private readonly Papers _web = new(); private readonly Opener _opener = new(); private readonly Choices _choices; private readonly ITool[] _tools;
    public NewsTests() { _choices = new(_clock); _tools = [.. new NewsTools(_web, _opener, _choices, _clock).Create()]; }
    private Task<ToolResult> Run(string tool, string? which = null) => _tools.First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", which is null ? new Dictionary<string, object>() : new() { [tool == "news.today" ? "topic" : "which"] = which }), default);
    private void Morning()
    {
        _web.Xml[Sites.G1] = Feed(Item("Chuva forte alaga ruas de Porto Alegre", "<img src='x'/> A <b>chuva</b> desta manhã alagou ruas. A Defesa Civil pediu cuidado. Não há feridos. O sol volta amanhã."), Item("Banco Central mantém taxa de juros em 12%", "", "https://g1.globo.com/juros.ghtml"), Item("Notícia velha que não interessa mais", at: "Mon, 04 Jan 2027 09:00:00 GMT"));
        _web.Xml[Sites.Agencia] = Feed(Item("Banco Central mantém juros em 12% ao ano", "O Banco Central decidiu manter a taxa. A decisão foi unânime entre os diretores do comitê de política monetária.", "https://agenciabrasil.ebc.com.br/juros"));
        _web.Xml[Sites.Search] = Feed(Item("Seleção vence amistoso no Maracanã - ge", link: "https://news.google.com/rss/articles/CBM", by: "ge"));
    }

    [Fact]
    public async Task ReadsTheHeadlinesWithTheirSources()
    {
        Morning(); var r = await Run("news.today");
        // O que dois veículos contaram vem primeiro; o site fora do ar não atrapalha; a de dois dias atrás some.
        Assert.Equal("As principais de agora. Banco Central mantém juros em 12% ao ano. Chuva forte alaga ruas de Porto Alegre. Seleção vence amistoso no Maracanã. Fonte: G1, Agência Brasil e ge.", r.Speech);
        var rows = Assert.IsType<RowsBlock>(r.Panel!.Blocks.Single()).Items; Assert.Equal(3, rows.Count); Assert.Equal("G1, Agência Brasil, há 1 h", rows[0].Detail); Assert.Equal(4, _web.Asked.Count);
    }

    [Fact]
    public async Task TellsMoreAndOpensOnlyWhatWasAsked()
    {
        Assert.True((await Run("news.more", "segunda")).AskMind); Morning(); await Run("news.today");
        Assert.Equal("Segundo o G1: A chuva desta manhã alagou ruas. A Defesa Civil pediu cuidado. Não há feridos. Para ler inteira, diga: abre a notícia.", (await Run("news.more", "a segunda")).Speech);
        Assert.Contains("unânime", (await Run("news.more", "a do banco central")).Speech); Assert.StartsWith("ge mandou só a manchete", (await Run("news.more", "terceira")).Speech); Assert.True((await Run("news.more", "vulcão na Islândia")).AskMind);
        await Run("news.open"); await Run("news.open", "primeira"); Assert.Equal(["https://news.google.com/rss/articles/CBM", "https://agenciabrasil.ebc.com.br/juros"], _opener.Pages);
        // "Abre a segunda" e "abre essa", sem dizer notícia.
        await Run("news.more", "segunda"); Assert.Equal(1, _choices.Focus); _choices.Current[1].Open(new("pt", new Dictionary<string, object>())); Assert.Equal("https://g1.globo.com/a.ghtml", _opener.Pages[^1]);
        Assert.Contains("alagou", (await Run("news.more", "alaga ruas")).Speech);
        _clock.Now += TimeSpan.FromHours(1); Assert.True((await Run("news.more", "segunda")).AskMind);
    }

    [Fact]
    public async Task ReadsTheNextPageAndASubject()
    {
        _web.Xml[Sites.G1] = Feed([.. new[] { "Chuva alaga cidade", "Dólar fecha estável", "Museu reabre portas", "Vacina chega amanhã", "Metrô ganha estação", "Safra bate recorde", "Baleia encalha outra vez", "Teatro estreia temporada" }.Select(t => Item(t))]);
        await Run("news.today"); var next = await Run("news.next"); Assert.StartsWith("Baleia encalha outra vez. Teatro estreia temporada.", next.Speech); Assert.Equal("Essas eram todas.", (await Run("news.next")).Speech);
        _web.Asked.Clear(); _web.Xml[Sites.Search] = Feed(Item("Petrobras anuncia novo plano - Valor", by: "Valor")); Assert.Equal("Petrobras anuncia novo plano. Fonte: Valor.", (await Run("news.today", "Petrobras")).Speech); Assert.StartsWith("news.google.com/rss/search?q=Petrobras%20when%3A7d&hl=pt-BR", _web.Asked.Single());
        _web.Asked.Clear(); await Run("news.today", "a economia"); Assert.Contains("g1.globo.com/rss/g1/economia/", _web.Asked); _web.Asked.Clear(); await Run("news.today", "do dia"); Assert.Contains("g1.globo.com/rss/g1/", _web.Asked);
        _web.Xml.Clear(); Assert.False((await Run("news.today")).Ok);
    }

    [Theory]
    [InlineData("https://g1.globo.com/x", true)] [InlineData("http://agenciabrasil.ebc.com.br/x", true)] [InlineData("https://www.bbc.com/portuguese/x", true)] [InlineData("https://g1.globo.com.golpe.com/x", false)] [InlineData("https://golpeglobo.com/x", false)] [InlineData("https://g1.globo.com@golpe.com/x", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)] [InlineData("javascript:alert(1)", false)] [InlineData("https://g1.globo.com:8443/x", false)] [InlineData("ms-settings:", false)] [InlineData("", false)]
    public void OpensOnlyTheListedSites(string link, bool allowed) => Assert.Equal(allowed, Rss.Safe(link) is not null);

    [Fact]
    public void AHostileFeedIsJustText()
    {
        Assert.Throws<System.Xml.XmlException>(() => Rss.Read(Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///etc/passwd\">]><rss><channel><item><title>&a; título comprido</title></item></channel></rss>"), "x"));
        var s = Rss.Read(Encoding.UTF8.GetBytes(Feed(Item("Um título normal &amp; comprido", "<script>roubar()</script>Texto&nbsp;<a href='x'>limpo</a> aqui."))), "x").Single(); Assert.Equal(("Um título normal & comprido", "Texto limpo aqui."), (s.Title, s.Text));
    }

    [Theory]
    [InlineData("notícias do dia", "news.today", null)] [InlineData("Aura, quais são as notícias de hoje?", "news.today", null)] [InlineData("me conta as principais notícias", "news.today", null)] [InlineData("notícias de tecnologia", "news.today", "tecnologia")] [InlineData("tem alguma notícia sobre a Petrobras hoje", "news.today", "petrobras")]
    [InlineData("o que está acontecendo no mundo", "news.today", "mundo")] [InlineData("what's the latest news", "news.today", null)] [InlineData("mais notícias", "news.next", null)] [InlineData("fala mais da segunda", "news.more", "segunda")] [InlineData("conta mais sobre a notícia do Banco Central", "news.more", "banco central")]
    [InlineData("abre a notícia", "news.open", null)] [InlineData("abre a terceira notícia", "news.open", "terceira")] [InlineData("fecha as notícias", "ui.remove", "news")] [InlineData("tenho uma notícia ruim para dar ao cliente", null, null)] [InlineData("como dar uma notícia ruim", null, null)] [InlineData("notícias do projeto", null, null)] [InlineData("me lembra de ver as notícias às oito", "reminder.add", null)]
    public void UnderstandsOnlyClearRequests(string said, string? tool, string? value) { var c = new IntentRouter().Interpret(said, "pt"); Assert.Equal(tool, c?.Tool); if (value is not null) Assert.Equal(value, IntentRouter.Normalize((string)c!.Arguments.Values.First())); else Assert.True(c is null || c.Arguments.Count == 0); }

    [Fact]
    public async Task FollowsTheTopicsThatWereAsked()
    {
        IReadOnlyList<string> kept = []; var tools = new NewsTools(_web, _opener, _choices, _clock, () => kept, v => kept = v).Create().ToArray();
        Task<ToolResult> Do(string tool, params (string, string)[] with) => tools.First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", with.ToDictionary(w => w.Item1, w => (object)w.Item2)), default);
        Assert.False((await Do("news.today", ("topic", "meus"))).Ok); Assert.Empty(_web.Asked);
        Assert.Contains("política, trabalho, Canadá e vistos", (await Do("news.follow", ("topics", "política, trabalho, o Canadá e vistos"), ("mode", "add"))).Speech); await Do("news.follow", ("topics", "Politica"), ("mode", "add")); Assert.Equal(4, kept.Count);
        _web.Xml[Sites.G1] = Feed(Item("Senado vota projeto na quarta"), Item("Câmara instala comissão especial")); _web.Xml[Sites.Search] = Feed(Item("Emprego cresce em dezembro - Valor", by: "Valor"), Item("Ottawa muda regra de entrada - CBC", by: "CBC"));
        var r = await Do("news.today", ("topic", "meus")); Assert.StartsWith("Política: Senado vota projeto na quarta. Trabalho: Emprego cresce em dezembro. Canadá: Ottawa muda regra de entrada. Fonte", r.Speech); Assert.EndsWith("Nada recente sobre vistos.", r.Speech);
        Assert.Contains(_web.Asked, a => a.Contains("g1/politica", StringComparison.Ordinal)); Assert.Contains(_web.Asked, a => a.Contains("q=visto%20imigra", StringComparison.Ordinal)); Assert.StartsWith("Política, ", Assert.IsType<RowsBlock>(r.Panel!.Blocks.Single()).Items[0].Detail);
        Assert.Contains("Ottawa", (await Do("news.more", ("which", "terceira"))).Speech);
        Assert.False((await Do("news.follow", ("topics", "futebol"), ("mode", "remove"))).Ok); await Do("news.follow", ("topics", "vistos e trabalho"), ("mode", "remove")); Assert.Equal(["política", "Canadá"], kept);
        Assert.False((await Do("news.follow", ("topics", "arte, moda, carros, filmes, jogos, livros, vinhos"), ("mode", "add"))).Ok); Assert.Equal(2, kept.Count);
    }

    [Theory, InlineData("notícias dos meus assuntos", "news.today", "meus"), InlineData("me mostra as notícias dos meus interesses hoje", "news.today", "meus"), InlineData("acompanha as notícias do Canadá", "news.follow", "canada"), InlineData("acompanha notícias de política e trabalho", "news.follow", "politica e trabalho"), InlineData("para de acompanhar notícias de política", "news.follow", "politica"), InlineData("acompanha notícias de investimentos, política e Canadá", null, null)]
    public void KnowsTheFollowedTopics(string said, string? tool, string? value) { var c = new IntentRouter().Interpret(said, "pt"); Assert.Equal(tool, c?.Tool); if (value is not null) Assert.Equal(value, IntentRouter.Normalize((string)c!.Arguments.Values.First())); }
}
