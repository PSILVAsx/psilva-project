using System.Net;
using System.Text;
using System.Text.Json;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;
using Aura.Core.World;

namespace Aura.Core.Tests;

public sealed class CameraTests : IDisposable
{
    [Theory]
    [InlineData("mostra as câmeras de Copacabana", "camera.show", "copacabana")] [InlineData("abre uma câmera ao vivo em Tóquio", "camera.show", "toquio")] [InlineData("tem câmera ao vivo em Santos?", "camera.show", "santos")] [InlineData("quero ver a câmera da Times Square", "camera.show", "times square")] [InlineData("show me a live camera in New York", "camera.show", "new york")] [InlineData("mostra as câmeras daqui", "camera.show", null)]
    [InlineData("fecha a câmera", "camera.close", null)] [InlineData("conecta as câmeras", "camera.connect", null)] [InlineData("desconecta as câmeras", "camera.disconnect", null)]
    public void Understands(string said, string tool, string? place)
    {
        var call = new IntentRouter().Interpret(said, "pt"); Assert.Equal(tool, call?.Tool);
        if (place is not null) Assert.Equal(place, IntentRouter.Normalize((string)call!.Arguments["place"]));
    }
    // A webcam da pessoa, o celular e a câmera do vizinho não são câmeras do mapa.
    [Theory, InlineData("liga a minha câmera"), InlineData("mostra a câmera do meu celular"), InlineData("abre a câmera do vizinho"), InlineData("coloca a câmera no OBS"), InlineData("qual a melhor câmera para vídeo"), InlineData("abre a câmera do computador"), InlineData("abre a câmera")]
    public void LeavesOtherCamerasAlone(string said) => Assert.NotEqual("camera.show", new IntentRouter().Interpret(said, "pt")?.Tool);

    private sealed class Wire(Func<HttpRequestMessage, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { Asked.Add(r); var (code, text) = answer(r); return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(text, Encoding.UTF8, "application/json") }); }
    }
    private sealed class Lands : IWeb { public string Kind = "city", Name = "Copacabana", Street = ""; public Task<JsonDocument> GetAsync(string h, string p, CancellationToken c) => Task.FromResult(JsonDocument.Parse($$$"""{"features":[{"geometry":{"coordinates":[-43.18,-22.97]},"properties":{"name":"{{{Name}}}","type":"{{{Kind}}}","city":"Rio de Janeiro","state":"Rio de Janeiro","countrycode":"BR"}}]}""")); }
    private sealed class House : IHome { public Place? Current { get; set; } public void Save(Place p) => Current = p; public void Forget() => Current = null; }
    private sealed class Screen : IDisplay { public List<UiMessage> All { get; } = []; public void Send(UiMessage m) => All.Add(m); }
    private sealed class Browser : IOpener { public List<Uri> Pages { get; } = []; public void OpenFile(string p) { } public void OpenFolder(string p) { } public void Reveal(string p) { } public void OpenSettings(string p) { } public void OpenPage(Uri u) => Pages.Add(u); }

    private static string Item(string id, string title, string state = "live", string about = "") => $$$"""{"id":{"videoId":"{{{id}}}"},"snippet":{"title":"{{{title}}}","channelTitle":"Canal","description":"{{{about}}}","liveBroadcastContent":"{{{state}}}"}}""";
    private static string Items(params string[] all) => "{\"items\":[" + string.Join(",", all) + "]}";
    private readonly House _home = new(); private readonly Screen _screen = new(); private readonly Browser _browser = new(); private readonly Choices _choices = new(TimeProvider.System); private readonly Lands _lands = new(); private LiveCameras? _cameras; private string? _key = "AIza" + new string('x', 35);
    private Task<ToolResult> Run(Wire wire, string tool = "camera.show", string? place = "Copacabana")
    {
        _cameras ??= new(wire, () => _key, TimeProvider.System);
        return new WorldTools(new(_lands), _screen, _home, _choices, TimeProvider.System).Create(_cameras, _browser, () => { }, () => _key = null).First(t => t.Definition.Name == tool).ExecuteAsync(new("pt", place is null ? new Dictionary<string, object>() : new Dictionary<string, object> { ["place"] = place }), default);
    }
    public void Dispose() => _cameras?.Dispose();

    [Fact]
    public async Task ShowsTheOneThatNamesThePlaceAndOffersTheOthers()
    {
        var wire = new Wire(_ => (HttpStatusCode.OK, Items(Item("aaaaaaaaaaa", "Webcam da serra"), Item("bbbbbbbbbbb", "Copacabana &amp; Leme: câmera ao vivo"), Item("ccccccccccc", "Notícias ao vivo, câmera na rua"), Item("ddddddddddd", "Webcam gravada", "none"), Item("<script>xx", "Webcam falsa"))));
        var r = await Run(wire); Assert.True(r.Ok); Assert.StartsWith("Copacabana & Leme: câmera ao vivo. É do canal Canal. Achei 2.", r.Speech);
        Assert.Equal("bbbbbbbbbbb", r.Panel!.Blocks.OfType<LiveBlock>().Single().Id); Assert.Equal("YouTube, Canal", r.Panel.Source); Assert.Contains("\"type\":\"live\"", new PanelMessage(r.Panel).ToJson());
        Assert.Equal("aaaaaaaaaaa", _choices.Current[1].Open(new("pt", new Dictionary<string, object>())).Panel!.Blocks.OfType<LiveBlock>().Single().Id); Assert.Contains(_screen.All, m => m is MapMessage);
        await Run(wire); Assert.Single(wire.Asked);
    }
    [Fact]
    public async Task TheKeyGoesOnlyInTheHeader()
    {
        var wire = new Wire(_ => (HttpStatusCode.OK, Items())); var r = await Run(wire); Assert.False(r.Ok); Assert.Contains("Não achei câmera pública", r.Speech);
        var asked = wire.Asked.Single(); Assert.Equal(_key, asked.Headers.GetValues("X-Goog-Api-Key").Single()); Assert.DoesNotContain("AIza", asked.RequestUri!.AbsoluteUri); Assert.Equal("www.googleapis.com", asked.RequestUri.Host); Assert.Contains("videoEmbeddable=true", asked.RequestUri.Query);
    }
    [Fact]
    public async Task WithoutAKeyItOpensTheBrowser()
    {
        _key = null; var wire = new Wire(_ => throw new InvalidOperationException()); var r = await Run(wire); Assert.True(r.Ok); Assert.Contains("conecta as câmeras", r.Speech); Assert.Empty(wire.Asked);
        Assert.NotNull(Rss.Safe(_browser.Pages.Single().AbsoluteUri, Sites.Video)); Assert.Null(r.Panel);
    }
    [Fact]
    public async Task TheStreetOfHomeStaysHere()
    {
        _home.Current = new("Rua das Flores, 100", "Rua das Flores, 100, Centro, Santos, São Paulo, Brasil", 0, 0, "house"); var wire = new Wire(_ => (HttpStatusCode.OK, Items())); await Run(wire, place: "casa");
        var q = Uri.UnescapeDataString(wire.Asked.Single().RequestUri!.Query); Assert.Contains("q=Santos ", q); Assert.DoesNotContain("Flores", q);
    }
    [Theory, InlineData(HttpStatusCode.Forbidden, "{\"error\":{\"errors\":[{\"reason\":\"quotaExceeded\"}]}}", "Voltam amanhã"), InlineData(HttpStatusCode.BadRequest, "{}", "não aceitou a chave"), InlineData(HttpStatusCode.InternalServerError, "{}", "não respondeu"), InlineData(HttpStatusCode.OK, "<html>", "não respondeu")]
    public async Task SaysWhatWentWrong(HttpStatusCode code, string text, string want) { var r = await Run(new Wire(_ => (code, text))); Assert.False(r.Ok); Assert.Contains(want, r.Speech); }
    [Fact] public async Task ForgetsTheKey() { await Run(new Wire(_ => (HttpStatusCode.OK, "{}")), "camera.disconnect", null); Assert.Null(_key); }
}
