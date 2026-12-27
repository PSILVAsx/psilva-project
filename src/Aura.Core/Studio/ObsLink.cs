using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aura.Core.Studio;

public enum ObsTrouble { Closed, Password, Refused }
public sealed class ObsException(ObsTrouble trouble, string detail = "") : Exception($"OBS: {trouble} {detail}") { public ObsTrouble Trouble => trouble; public string Detail => detail; }

/// <summary>Uma conversa com o OBS aberto.</summary>
public interface IObs : IAsyncDisposable
{
    Version Version { get; }
    /// <returns>Os dados da resposta. Lança <see cref="ObsException"/> se o OBS recusar.</returns>
    Task<JsonObject> AskAsync(string request, JsonObject? data, CancellationToken cancellation);
}

/// <summary>
/// O controle remoto oficial do OBS (obs-websocket 5, embutido desde o OBS 28). Só fala com este computador, e a senha nunca vai pela conexão:
/// vai um resumo dela com o desafio que o OBS manda.
/// </summary>
public sealed class ObsLink : IObs
{
    public const int Port = 4455; private const int MostBytes = 4 << 20;
    private readonly ClientWebSocket _socket = new(); private int _next;
    public Version Version { get; private set; } = new(0, 0);
    private ObsLink() { }

    public static async Task<IObs> OpenAsync(string password, int port, CancellationToken cancellation)
    {
        var link = new ObsLink();
        try
        {
            link._socket.Options.Proxy = null;
            using (var soon = CancellationTokenSource.CreateLinkedTokenSource(cancellation)) { soon.CancelAfter(TimeSpan.FromSeconds(4)); await link._socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), soon.Token); }
            var hello = await link.ReadAsync(cancellation) ?? throw new ObsException(ObsTrouble.Closed); var d = hello["d"]!.AsObject(); link.Version = ParseVersion(d["obsStudioVersion"]?.GetValue<string>());
            var me = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 }; if (d["authentication"] is JsonObject a) me["authentication"] = Answer(password, a["salt"]!.GetValue<string>(), a["challenge"]!.GetValue<string>());
            await link.SendAsync(1, me, cancellation); if (await link.ReadAsync(cancellation) is not { } reply) throw new ObsException((int?)link._socket.CloseStatus == 4009 ? ObsTrouble.Password : ObsTrouble.Refused, link._socket.CloseStatusDescription ?? "");
            if (reply["op"]?.GetValue<int>() != 2) throw new ObsException(ObsTrouble.Refused); return link;
        }
        catch (Exception e) when (e is WebSocketException or HttpRequestException or JsonException or InvalidOperationException or NullReferenceException || e is OperationCanceledException && !cancellation.IsCancellationRequested) { await link.DisposeAsync(); throw new ObsException(ObsTrouble.Closed, e.GetType().Name); }
        catch { await link.DisposeAsync(); throw; }
    }

    /// <summary>A resposta ao desafio, como manda o protocolo: base64(sha256(base64(sha256(senha + sal)) + desafio)).</summary>
    public static string Answer(string password, string salt, string challenge)
    {
        static string Hash(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s))); return Hash(Hash(password + salt) + challenge);
    }

    internal static Version ParseVersion(string? text) => Version.TryParse(string.Concat((text ?? "").TakeWhile(c => char.IsAsciiDigit(c) || c == '.')), out var v) ? v : new(0, 0);

    public async Task<JsonObject> AskAsync(string request, JsonObject? data, CancellationToken cancellation)
    {
        try
        {
            var id = (++_next).ToString(System.Globalization.CultureInfo.InvariantCulture); var body = new JsonObject { ["requestType"] = request, ["requestId"] = id }; if (data is not null) body["requestData"] = data.DeepClone(); await SendAsync(6, body, cancellation);
            while (await ReadAsync(cancellation) is { } m)
            {
                if (m["op"]?.GetValue<int>() != 7 || m["d"]?["requestId"]?.GetValue<string>() != id) continue;
                var s = m["d"]!["requestStatus"]!; if (!s["result"]!.GetValue<bool>()) throw new ObsException(ObsTrouble.Refused, $"{request} {s["code"]} {s["comment"]}"); return m["d"]!["responseData"] as JsonObject ?? [];
            }
            throw new ObsException(ObsTrouble.Closed);
        }
        catch (Exception e) when (e is WebSocketException or JsonException or InvalidOperationException) { throw new ObsException(ObsTrouble.Closed, e.GetType().Name); }
    }

    private Task SendAsync(int op, JsonObject d, CancellationToken c) => _socket.SendAsync(Encoding.UTF8.GetBytes(new JsonObject { ["op"] = op, ["d"] = d }.ToJsonString()), WebSocketMessageType.Text, true, c);

    /// <returns>Nulo quando o OBS encerrou.</returns>
    private async Task<JsonObject?> ReadAsync(CancellationToken c)
    {
        using var all = new MemoryStream(); var piece = new byte[16 << 10];
        while (true)
        {
            var r = await _socket.ReceiveAsync(piece, c); if (r.MessageType == WebSocketMessageType.Close) return null; all.Write(piece, 0, r.Count);
            if (all.Length > MostBytes) throw new ObsException(ObsTrouble.Refused, "resposta grande demais"); if (r.EndOfMessage) return JsonNode.Parse(all.ToArray()) as JsonObject;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { if (_socket.State == WebSocketState.Open) { using var soon = new CancellationTokenSource(TimeSpan.FromSeconds(1)); await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, soon.Token); } } catch (Exception e) when (e is WebSocketException or OperationCanceledException) { /* o OBS já fechou */ }
        _socket.Dispose();
    }
}
