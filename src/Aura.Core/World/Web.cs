using System.Text.Json;

namespace Aura.Core.World;

/// <summary>Leitura de dados abertos na internet. Só os endereços da lista, só leitura, só https.</summary>
public interface IWeb { Task<JsonDocument> GetAsync(string host, string path, CancellationToken cancellation); }

public static class Sites
{
    public const string Places = "photon.komoot.io", Routes = "router.project-osrm.org", Weather = "api.open-meteo.com", Quakes = "earthquake.usgs.gov", WikiPt = "pt.wikipedia.org", WikiEn = "en.wikipedia.org";
    public const string G1 = "g1.globo.com", Agencia = "agenciabrasil.ebc.com.br", Bbc = "feeds.bbci.co.uk", Search = "news.google.com";
    /// <summary>O site oficial de empregos do governo do Canadá. Ele pede cinco segundos entre um pedido e outro.</summary>
    public const string Jobs = "www.jobbank.gc.ca";
    public static readonly string[] News = [G1, Agencia, Bbc, Search];
    public static readonly string[] All = [Places, Routes, Weather, Quakes, WikiPt, WikiEn, .. News, Jobs];
    /// <summary>De quem ela aceita abrir uma página no navegador.</summary>
    public static readonly string[] Readable = ["globo.com", "ebc.com.br", "bbc.com", "bbc.co.uk", "news.google.com"];
    /// <summary>Onde uma câmera pública abre no navegador.</summary>
    public static readonly string[] Video = ["youtube.com"];
    /// <summary>Páginas dos quadros da pessoa.</summary>
    public static readonly string[] Work = ["trello.com", "atlassian.net"];
    /// <summary>Onde os e-mails abrem no navegador.</summary>
    public static readonly string[] Mail = ["outlook.office.com", "outlook.office365.com", "outlook.live.com", "outlook.cloud.microsoft", "mail.google.com"];
    /// <summary>Salas de reunião que ela aceita abrir a partir da agenda.</summary>
    public static readonly string[] Meetings = ["teams.microsoft.com", "teams.live.com", "meet.google.com", "zoom.us", "webex.com"];
}

/// <summary>
/// Um pedido por vez a cada serviço, com intervalo e memória das respostas: são serviços gratuitos,
/// mantidos por voluntários, e o combinado é usar com moderação.
/// </summary>
public sealed class WebReader : IWeb, IFeeds, IDisposable
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1), Fresh = TimeSpan.FromMinutes(10), Slow = TimeSpan.FromSeconds(5);
    private const int KeepAnswers = 40;
    private readonly HttpClient _http; private readonly TimeProvider _clock; private readonly SemaphoreSlim _turn = new(1, 1);
    // Cada site de notícias tem a sua fila: assim os quatro são lidos ao mesmo tempo.
    private readonly Dictionary<string, SemaphoreSlim> _lanes = Sites.News.Append(Sites.Jobs).ToDictionary(h => h, _ => new SemaphoreSlim(1, 1)); private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> _last = []; private readonly Dictionary<string, (DateTimeOffset At, byte[] Body)> _kept = [];

    public WebReader(HttpMessageHandler handler, TimeProvider clock)
    {
        _clock = clock; _http = new(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 4_000_000 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AURA-Assistente/1.0 (assistente pessoal de codigo aberto)");
    }

    public async Task<JsonDocument> GetAsync(string host, string path, CancellationToken cancellation)
    {
        if (!Sites.All.Contains(host) || !path.StartsWith('/')) throw new InvalidOperationException("Endereço fora da lista: " + host);
        var key = host + path;
        await _turn.WaitAsync(cancellation);
        try
        {
            if (_kept.TryGetValue(key, out var old) && _clock.GetUtcNow() - old.At < Fresh) return JsonDocument.Parse(old.Body);
            if (_last.TryGetValue(host, out var last) && Pause - (_clock.GetUtcNow() - last) is var wait && wait > TimeSpan.Zero) await Task.Delay(wait, cancellation);
            _last[host] = _clock.GetUtcNow();
            using var answer = await _http.GetAsync(new Uri("https://" + key), cancellation); answer.EnsureSuccessStatusCode();
            var body = await answer.Content.ReadAsByteArrayAsync(cancellation); var json = JsonDocument.Parse(body);
            if (_kept.Count >= KeepAnswers) _kept.Remove(_kept.MinBy(k => k.Value.At).Key);
            _kept[key] = (_clock.GetUtcNow(), body); return json;
        }
        finally { _turn.Release(); }
    }

    /// <summary>Sem guardar o arquivo inteiro: quem pediu fica só com o que interessa.</summary>
    public async Task<byte[]> ReadAsync(string host, string path, CancellationToken cancellation)
    {
        if (!_lanes.TryGetValue(host, out var lane) || !path.StartsWith('/')) throw new InvalidOperationException("Endereço fora da lista: " + host);
        await lane.WaitAsync(cancellation);
        try
        {
            if (_last.TryGetValue(host, out var last) && (host == Sites.Jobs ? Slow : Pause) - (_clock.GetUtcNow() - last) is var wait && wait > TimeSpan.Zero) await Task.Delay(wait, cancellation);
            _last[host] = _clock.GetUtcNow(); using var answer = await _http.GetAsync(new Uri("https://" + host + path), cancellation); answer.EnsureSuccessStatusCode(); return await answer.Content.ReadAsByteArrayAsync(cancellation);
        }
        finally { lane.Release(); }
    }

    public void Dispose() { _http.Dispose(); _turn.Dispose(); foreach (var l in _lanes.Values) l.Dispose(); }
}
