using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;
using Aura.Core.Work;

namespace Aura.Core.World;

/// <summary>Uma transmissão ao vivo que o próprio dono publicou no YouTube.</summary>
public sealed record Camera(string Id, string Title, string Channel)
{
    public Uri Page => new("https://www.youtube.com/watch?v=" + Id);
}
public enum CameraTrouble { Key, Limit, Offline }
public sealed class CameraException(CameraTrouble trouble) : Exception { public CameraTrouble Trouble => trouble; }

/// <summary>
/// Câmeras ao vivo pela busca oficial do YouTube: só o que alguém publicou de propósito para todos verem. Não procura câmeras na rede,
/// não aceita endereço de câmera e não grava nada. A chave é da pessoa, vai só no cabeçalho e só para o Google.
/// </summary>
public sealed partial class LiveCameras : IDisposable
{
    private const string Host = "www.googleapis.com"; private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    private readonly HttpClient _http; private readonly Func<string?> _key; private readonly TimeProvider _clock; private readonly Dictionary<string, (DateTimeOffset At, IReadOnlyList<Camera> Found)> _kept = [];
    public LiveCameras(HttpMessageHandler handler, Func<string?> key, TimeProvider clock) { _http = new(handler) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1_000_000 }; (_key, _clock) = (key, clock); }

    public bool Connected => _key() is not null;
    public static bool Valid(string key) => KeyShape().IsMatch(key);

    /// <summary>São 100 buscas grátis por dia: a mesma pergunta em dez minutos não gasta outra.</summary>
    public async Task<IReadOnlyList<Camera>> FindAsync(string place, CancellationToken cancellation)
    {
        var name = IntentRouter.Normalize(place); if (_kept.TryGetValue(name, out var old) && _clock.GetUtcNow() - old.At < Fresh) return old.Found;
        using var json = await AskAsync(_key() ?? throw new CameraException(CameraTrouble.Key), place, 15, cancellation);
        var all = json.RootElement.List("items").Select(i => (Id: i.Part("id") is { } id ? id.Text("videoId") : "", About: i.Part("snippet") ?? default)).Where(x => Video().IsMatch(x.Id) && x.About.Text("liveBroadcastContent") == "live")
            .Select(x => (Camera: new Camera(x.Id, Rss.Plain(x.About.Text("title"), 100), Rss.Plain(x.About.Text("channelTitle"), 60)), About: IntentRouter.Normalize(x.About.Text("title") + " " + x.About.Text("description"))))
            .Where(x => x.Camera.Title.Length > 0 && Looks().IsMatch(x.About) && !Other().IsMatch(IntentRouter.Normalize(x.Camera.Title))).ToArray();
        // As que citam o lugar primeiro; a ordem do YouTube desempata.
        IReadOnlyList<Camera> found = [.. all.OrderByDescending(x => x.About.Contains(name, StringComparison.Ordinal)).Select(x => x.Camera).DistinctBy(x => x.Id).Take(4)];
        if (_kept.Count >= 20) _kept.Remove(_kept.MinBy(k => k.Value.At).Key); _kept[name] = (_clock.GetUtcNow(), found); return found;
    }

    /// <summary>Confere a chave com uma busca de verdade, antes de guardar.</summary>
    public async Task CheckAsync(string key, CancellationToken cancellation) { using var _ = await AskAsync(key, "Copacabana", 1, cancellation); }

    private async Task<JsonDocument> AskAsync(string key, string place, int most, CancellationToken cancellation)
    {
        var q = Uri.EscapeDataString(place + " webcam|\"live cam\"|\"câmera ao vivo\"");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Host}/youtube/v3/search?part=snippet&type=video&eventType=live&videoEmbeddable=true&safeSearch=strict&maxResults={most}&q={q}"); request.Headers.Add("X-Goog-Api-Key", key);
        try
        {
            using var answer = await _http.SendAsync(request, cancellation); var text = await answer.Content.ReadAsStringAsync(cancellation);
            if (answer.IsSuccessStatusCode) return JsonDocument.Parse(text);
            throw new CameraException(answer.StatusCode is HttpStatusCode.TooManyRequests || Spent().IsMatch(text) ? CameraTrouble.Limit : answer.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? CameraTrouble.Key : CameraTrouble.Offline);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !cancellation.IsCancellationRequested) { throw new CameraException(CameraTrouble.Offline); }
    }
    public void Dispose() => _http.Dispose();

    [GeneratedRegex(@"^AIza[\w-]{30,60}$", RegexOptions.CultureInvariant)] private static partial Regex KeyShape();
    [GeneratedRegex(@"^[\w-]{11}$", RegexOptions.CultureInvariant)] private static partial Regex Video();
    [GeneratedRegex(@"quotaExceeded|dailyLimitExceeded|rateLimitExceeded|RESOURCE_EXHAUSTED", RegexOptions.CultureInvariant)] private static partial Regex Spent();
    [GeneratedRegex(@"\b(?:web ?cams?|cams?|cameras?|camaras?|skyline|earthcam|24/7 view|live view)\b", RegexOptions.CultureInvariant)] private static partial Regex Looks();
    [GeneratedRegex(@"\b(?:noticias?|news|jornal|radio|podcast|gameplay|gta|minecraft|roblox|jogos?|missa|culto|lofi|karaoke|react\w*|debate)\b", RegexOptions.CultureInvariant)] private static partial Regex Other();
}

/// <summary>As câmeras por voz.</summary>
public sealed partial class WorldTools
{
    private const string Seen = "camera";
    private IEnumerable<ITool> Watching(LiveCameras cameras, IOpener opener, Action connect, Action forget)
    {
        yield return Net("camera.show", "mostrar uma câmera pública ao vivo de uma cidade, praia, praça ou ponto turístico; nunca a webcam da pessoa", [Sites.Places, "www.googleapis.com"], [new("place", "o lugar; sem ele, o último mostrado no mapa") { MaxLength = 120 }], async (c, ct) =>
        {
            var said = c.Text("place") ?? "aqui"; if (await Resolve(said, c, ct) is not { } p) return Unknown(c, said);
            var name = Seat(p);
            if (!cameras.Connected)
            {
                // Sem chave ainda dá para ver: a busca do próprio YouTube, já filtrada para o que está ao vivo.
                Show(p); opener.OpenPage(new("https://www.youtube.com/results?sp=EgJAAQ%3D%3D&search_query=" + Uri.EscapeDataString(name + " webcam")));
                return new(true, c.Say($"Abri no navegador as transmissões ao vivo de {name}. Para eu mostrar aqui na tela, falta uma chave gratuita do YouTube. Diga: conecta as câmeras.", $"I opened live streams from {name} in your browser. To show them here I need a free YouTube key. Say: connect the cameras."));
            }
            IReadOnlyList<Camera> found; try { found = await cameras.FindAsync(name, ct); }
            catch (CameraException e)
            {
                return new(false, e.Trouble switch
                {
                    CameraTrouble.Limit => c.Say("As buscas gratuitas de câmera de hoje acabaram. Voltam amanhã.", "Today's free camera searches are used up. They return tomorrow."),
                    CameraTrouble.Key => c.Say("O YouTube não aceitou a chave das câmeras. Diga: conecta as câmeras.", "YouTube didn't accept the camera key. Say: connect the cameras."),
                    _ => c.Say("O YouTube não respondeu. Tente de novo daqui a pouco.", "YouTube didn't respond. Try again shortly."),
                });
            }
            Show(p); if (found.Count == 0) { display.Send(new RemovePanelMessage(Seen)); return new(false, c.Say($"Não achei câmera pública ao vivo de {name} agora.", $"I found no public live camera for {name} right now.")); }
            choices.Offer([.. found.Select(x => new Choices.Item(x.Title, y => new(true, y.Say($"{Stop(x.Title)}", $"{Stop(x.Title)}")) { Panel = Screen(x, found, y) }, y => { opener.OpenPage(x.Page); return new(true, y.Say("Abrindo no navegador.", "Opening in your browser.")); }))]);
            return new(true, Stop(found[0].Title) + c.Say($" É do canal {Stop(found[0].Channel)}", $" It's from the channel {Stop(found[0].Channel)}") + (found.Count > 1 ? c.Say($" Achei {found.Count}. Para trocar, diga: abre a segunda.", $" I found {found.Count}. To switch, say: open the second one.") : "")) { Panel = Screen(found[0], found, c) };
        });
        yield return new DelegateTool(new("camera.close", "fechar a câmera", Risk.Reversible), _ => { display.Send(new RemovePanelMessage(Seen)); return new(true, ""); });
        yield return new DelegateTool(new("camera.connect", "guardar a chave gratuita do YouTube para as câmeras", Risk.Reversible), c => { connect(); return new(true, c.Say("Abri uma janela para ligar as câmeras. Os passos estão nela.", "I opened a window to connect the cameras. The steps are there.")); });
        yield return new DelegateTool(new("camera.disconnect", "apagar a chave das câmeras", Risk.Reversible), c => { forget(); display.Send(new RemovePanelMessage(Seen)); return new(true, c.Say("Apaguei a chave das câmeras deste computador.", "I deleted the camera key from this computer.")); });
    }

    private Panel Screen(Camera x, IReadOnlyList<Camera> all, ToolContext c) =>
        new(Seen, c.Say("Câmera ao vivo", "Live camera"), [new LiveBlock(x.Id, x.Title), .. all.Count > 1 ? new Block[] { new RowsBlock([.. all.Select((o, i) => new Row($"{i + 1}. {o.Title}", Detail: o.Channel, Level: o == x ? Level.Ok : null))]) } : []]) { Source = $"YouTube, {x.Channel}", Updated = Now(c) };
    /// <summary>O endereço de casa não sai daqui: no lugar da rua vai só a cidade.</summary>
    private string Seat(Place p) => p == home.Current && p.Kind is ("house" or "street") ? p.Area.Split(", ") is { Length: >= 3 } parts ? parts[^3] : p.Area : p.Name;
    private static string Stop(string s) => s.Length > 0 && s[^1] is '.' or '!' or '?' ? s : s + ".";
}
