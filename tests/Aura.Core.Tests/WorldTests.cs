using System.Net;
using System.Text.Json;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;
using Aura.Core.World;

namespace Aura.Core.Tests;

public class WorldTests
{
    [Theory]
    [InlineData("abre o mapa", "map.show")] [InlineData("modo olho de Deus", "map.show")] [InlineData("onde fica Lisboa?", "map.show place=Lisboa")] [InlineData("mostra a Torre Eiffel no mapa", "map.show place=Torre Eiffel")] [InlineData("where is Mount Fuji", "map.show place=Mount Fuji")]
    [InlineData("fecha o mapa", "map.close")] [InlineData("modo satélite", "map.view view=satellite")] [InlineData("mostra as ruas", "map.view view=streets")] [InlineData("aproxima mais", "map.zoom by=2")] [InlineData("afasta", "map.zoom by=-2")]
    [InlineData("tem farmácia perto de mim?", "map.near what=farmácia place=mim")] [InlineData("restaurantes perto daqui", "map.near what=restaurantes place=daqui")] [InlineData("acha um posto de gasolina próximo", "map.near what=posto de gasolina")] [InlineData("find pharmacies near me", "map.near what=pharmacies place=me")]
    [InlineData("traça a rota até Campinas", "map.route to=Campinas")] [InlineData("como eu chego no aeroporto de Guarulhos", "map.route to=aeroporto de Guarulhos")] [InlineData("rota de Santos para São Paulo", "map.route to=São Paulo from=Santos")] [InlineData("quanto tempo leva de carro até o Rio de Janeiro", "map.route to=Rio de Janeiro")] [InlineData("qual a distância entre Curitiba e Florianópolis", "map.route to=Florianópolis from=Curitiba")]
    [InlineData("eu moro em Moema, São Paulo", "map.home place=Moema, São Paulo")] [InlineData("esquece onde eu moro", "map.forgetHome")]
    [InlineData("previsão do tempo", "weather.now")] [InlineData("como está o tempo em Recife", "weather.now place=Recife")] [InlineData("vai chover amanhã?", "weather.now day=tomorrow")] [InlineData("como vai estar o tempo amanhã em Belo Horizonte", "weather.now day=tomorrow place=Belo Horizonte")] [InlineData("what's the weather like in London", "weather.now place=London")]
    [InlineData("teve terremoto hoje?", "map.quakes")]
    // O que se parece, mas é de outra ferramenta ou do cérebro.
    [InlineData("qual a temperatura do computador", "system.temperature")] [InlineData("próxima música", "media.next")] [InlineData("abre o Chrome", "programs.open")] [InlineData("o que é um terremoto", null)] [InlineData("qual o tempo de entrega do projeto", null)] [InlineData("como está o clima da equipe", null)] [InlineData("onde fica o arquivo de gastos", null)]
    public void Understands(string said, string? expected)
    {
        var call = new IntentRouter().Interpret(said, "pt");
        var got = call is null ? null : string.Join(" ", new[] { call.Tool }.Concat(call.Arguments.Where(a => a.Key is not ("glued" or "name")).Select(a => $"{a.Key}={a.Value}")));
        if (expected is null) Assert.False(got?.StartsWith("map", StringComparison.Ordinal) == true || got?.StartsWith("weather", StringComparison.Ordinal) == true, got); else Assert.Equal(expected, got, ignoreCase: true);
    }

    private sealed class FakeWeb : IWeb
    {
        public List<string> Asked { get; } = []; public Func<string, string, string> Answer = (_, _) => """{"features":[]}""";
        public Task<JsonDocument> GetAsync(string host, string path, CancellationToken c) { Asked.Add(host + path); return Task.FromResult(JsonDocument.Parse(Answer(host, path))); }
    }
    private sealed class FakeHome : IHome { public Place? Current { get; set; } public void Save(Place p) => Current = p; public void Forget() => Current = null; }
    private sealed class Screen : IDisplay { public List<MapMessage> Maps { get; } = []; public void Send(UiMessage m) { if (m is MapMessage x) Maps.Add(x); } }

    private readonly FakeWeb _web = new(); private readonly FakeHome _home = new(); private readonly Screen _screen = new(); private readonly Choices _choices = new(TimeProvider.System); private ITool[]? _tools;
    private Task<ToolResult> Run(string tool, params (string, object)[] args) => (_tools ??= [.. new WorldTools(new(_web), _screen, _home, _choices, TimeProvider.System).Create()]).First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", args.ToDictionary(a => a.Item1, a => a.Item2)), default);
    private static string Point(string name, double lat, double lon, string more = "") => FormattableString.Invariant($$$"""{"geometry":{"coordinates":[{{{lon}}},{{{lat}}}]},"properties":{"name":"{{{name}}}","type":"house","city":"São Paulo","countrycode":"BR"{{{more}}}}}""");
    private static string List(params string[] points) => "{\"features\":[" + string.Join(",", points) + "]}";

    [Fact]
    public async Task ShowsAPlaceWithItsCountryInPortuguese()
    {
        _web.Answer = (_, path) => path.EndsWith("lang=default", StringComparison.Ordinal) ? """{"features":[{"geometry":{"coordinates":[139.76,35.68]},"properties":{"name":"東京都","countrycode":"JP"}}]}""" : """{"features":[{"geometry":{"coordinates":[139.76,35.68]},"properties":{"name":"Tokyo","type":"city","country":"Japan","countrycode":"JP","extent":[138.9,35.9,139.9,35.5]}}]}""";
        var r = await Run("map.show", ("place", "Tóquio"));
        Assert.Equal("Tokyo fica em Japão.", r.Speech); Assert.Contains("q=T%C3%B3quio", _web.Asked[0]);
        Assert.Equal([138.9, 35.5, 139.9, 35.9], _screen.Maps[0].Bounds!); Assert.Contains("\"type\":\"map\"", _screen.Maps[0].ToJson());
    }

    [Fact]
    public async Task AsksWhereHomeIsInsteadOfGuessing()
    {
        Assert.StartsWith("Ainda não sei onde você está", (await Run("map.near", ("what", "farmácia"))).Speech); Assert.Empty(_web.Asked);
        _web.Answer = (_, _) => List(Point("Moema", -23.6, -46.66)); await Run("map.home", ("place", "Moema")); Assert.Equal("Moema", _home.Current!.Name);
        await Run("map.forgetHome"); Assert.Null(_home.Current);
    }

    [Fact]
    public async Task ListsWhatIsNearbyAndRoutesToTheSecond()
    {
        _home.Current = new("Moema", "São Paulo", -23.6, -46.66, "district");
        _web.Answer = (host, _) => host == Sites.Routes ? """{"routes":[{"distance":1530,"duration":320,"geometry":{"coordinates":[[-46.66,-23.6],[-46.65,-23.61]]}}]}""" : List(Point("Longe", -23.62, -46.66), Point("Perto", -23.601, -46.66), Point("Meio", -23.61, -46.66));
        var r = await Run("map.near", ("what", "farmácias"), ("place", "perto de casa"));
        Assert.Contains("osm_tag=amenity%3Apharmacy", _web.Asked[0]); Assert.StartsWith("Achei 3. O mais perto é Perto, a 110 m.", r.Speech);
        Assert.Equal([0, 1, 2, 3], _screen.Maps[0].Pins!.Select(p => p.Number)); Assert.Equal(3, _choices.Current.Count);
        var way = await Run("map.route", ("to", "o segundo"));
        Assert.Equal("São 1,5 km até Meio, cerca de 5 min de carro, sem contar o trânsito.", way.Speech); Assert.Contains("-46.66,-23.6;-46.66,-23.61", _web.Asked[^1]);
    }

    [Fact]
    public async Task WeatherHidesTheExactAddress()
    {
        _home.Current = new("Casa", "", -23.60123, -46.66987, "house");
        _web.Answer = (_, _) => """{"current":{"temperature_2m":24.4,"apparent_temperature":25.1,"relative_humidity_2m":60,"weather_code":3,"wind_speed_10m":9},"daily":{"time":["2026-12-27","2026-12-28"],"weather_code":[61,95],"temperature_2m_max":[28.2,30],"temperature_2m_min":[19.6,20],"precipitation_probability_max":[70,null]}}""";
        Assert.Equal("Em casa faz 24 graus agora, com céu nublado. Hoje vai de 20 a 28. Leve guarda-chuva: a chance de chuva é de 70%.", (await Run("weather.now")).Speech);
        Assert.Contains("latitude=-23.60&longitude=-46.67", _web.Asked[0]); Assert.StartsWith("Amanhã em casa, tempestade", (await Run("weather.now", ("day", "tomorrow"))).Speech);
    }

    [Fact]
    public async Task ShowsEarthquakesAndSurvivesABrokenService()
    {
        _web.Answer = (_, _) => """{"features":[{"properties":{"mag":4.6,"place":"A","time":1766700000000},"geometry":{"coordinates":[10,20,5]}},{"properties":{"mag":6.1,"place":"B","time":1766700000000},"geometry":{"coordinates":[30,40,5]}}]}""";
        Assert.Contains("magnitude 6,1", (await Run("map.quakes")).Speech); Assert.Equal([30, 40, 6.1], _screen.Maps[0].Quakes![0]);
        _web.Answer = (_, _) => throw new HttpRequestException("fora do ar"); var r = await Run("map.show", ("place", "Paris")); Assert.False(r.Ok); Assert.Contains("não respondeu", r.Speech);
    }

    private sealed class Counter : HttpMessageHandler { public int Calls; public string? Agent; protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { Calls++; Agent = r.Headers.UserAgent.ToString(); return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") }); } }

    [Fact]
    public async Task OnlyReadsListedSitesAndRemembersAnswers()
    {
        var net = new Counter(); using var web = new WebReader(net, TimeProvider.System);
        await Assert.ThrowsAsync<InvalidOperationException>(() => web.GetAsync("example.com", "/", default)); await Assert.ThrowsAsync<InvalidOperationException>(() => web.GetAsync(Sites.Places, "@example.com/", default)); Assert.Equal(0, net.Calls);
        using (await web.GetAsync(Sites.Places, "/api?q=a", default)) { } using (await web.GetAsync(Sites.Places, "/api?q=a", default)) { }
        Assert.Equal(1, net.Calls); Assert.StartsWith("AURA-Assistente/", net.Agent);
    }

    [Theory]
    [InlineData("abre o Chrome e abaixa o volume", "programs.open volume.change")] [InlineData("abre o Chrome e o Discord", "programs.open programs.open")] [InlineData("fecha o mapa e depois me diz se vai chover amanhã", "map.close weather.now")] [InlineData("fecha o Word e me ajuda com um texto", "")]
    [InlineData("rota até Campinas e vai chover amanhã?", "map.route weather.now")] [InlineData("eu moro em Moema, São Paulo", "map.home")] [InlineData("anota que o cliente quer pix e boleto", "memory.save")] [InlineData("qual a distância entre Curitiba e Florianópolis", "map.route")]
    [InlineData("pesquisa sobre a Revolução Francesa", "web.lookup")] [InlineData("procura buraco negro na Wikipédia", null)] [InlineData("procura na internet por buraco negro", "web.lookup")]
    public void SeparatesRequestsOnlyWhenEveryPartIsClear(string said, string? tools)
    {
        var got = string.Join(" ", new IntentRouter().InterpretAll(said, "pt").Select(c => c.Tool)); if (tools is null) return; Assert.Equal(tools, got);
    }

    [Theory]
    [InlineData("80*15/100", "12")] [InlineData("(2+3)*4-1", "19")] [InlineData("2^10", "1024")] [InlineData("0.1+0.2", "0.3")] [InlineData("-3^2", "-9")] [InlineData("15%*200", "30")] [InlineData("1/0", null)] [InlineData("2+", null)] [InlineData("abc", null)] [InlineData("9^9^9", null)]
    public void DoesExactMath(string text, string? expected) => Assert.Equal(expected is null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Calculator.Solve(text));
    [Fact] public void RefusesEndlessParentheses() => Assert.Null(Calculator.Solve(new string('(', 119) + "1"));

    [Fact]
    public async Task ReadsTheEncyclopediaAndSaysWhereItCameFrom()
    {
        _web.Answer = (_, _) => """{"query":{"pages":[{"title":"Rádio (elemento)","index":2,"extract":"O rádio é um elemento químico de símbolo Ra e número atômico 88."},{"title":"Marie Curie","index":1,"extract":"Marie Curie (Varsóvia, 7 de novembro de 1867) foi uma física e química polonesa. Foi a primeira mulher a ganhar um Nobel. Morreu em 1934."}]}}""";
        var r = await KnowledgeTools.Create(_web, TimeProvider.System).First(t => t.Definition.Name == "web.lookup").ExecuteAsync(new("pt", new Dictionary<string, object> { ["query"] = "Marie Curie" }), default);
        Assert.Equal("Marie Curie foi uma física e química polonesa. Foi a primeira mulher a ganhar um Nobel.", r.Speech); Assert.StartsWith("Marie Curie: ", r.Notes); Assert.Contains("Wikipédia", r.Panel!.Source);
    }
}
