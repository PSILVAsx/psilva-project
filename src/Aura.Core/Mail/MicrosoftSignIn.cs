using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aura.Core.Work;

namespace Aura.Core.Mail;

/// <summary>A autorização guardada. Não há senha: a pessoa entra na página da Microsoft, e o que volta é esta chave, que ela pode cancelar.</summary>
/// <param name="Refresh">Vale como chave: renova o acesso.</param>
public sealed record MicrosoftKey(string Client, string Tenant, string Name, bool Chats, string Refresh);

/// <summary>
/// Entrar com a conta da empresa pela página oficial, no navegador da pessoa (código de autorização com PKCE).
/// A Aura não vê a senha nem o código do celular, e só pede permissões de leitura.
/// </summary>
public sealed class MicrosoftSignIn(HttpMessageHandler handler) : IDisposable
{
    public const string Host = "login.microsoftonline.com"; private static readonly TimeSpan Patience = TimeSpan.FromMinutes(5);
    private readonly HttpClient _http = new(handler) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 500_000 };

    /// <summary>Nada de escrever, enviar ou apagar: sem a permissão, nem um defeito da Aura conseguiria.</summary>
    public static string Scopes(bool chats) => "offline_access User.Read Mail.Read Calendars.Read" + (chats ? " Chat.Read" : "");
    public static bool Valid(string id) => Guid.TryParseExact(id, "D", out _);

    /// <summary>Abre a página e espera a pessoa entrar.</summary>
    public async Task<(string Access, MicrosoftKey Key)> EnterAsync(string client, string tenant, bool chats, Action<Uri> open, CancellationToken cancellation)
    {
        if (!Valid(client) || !Valid(tenant)) throw new FormatException("Confira os dois códigos. Cada um tem 36 letras e números, com traços.");
        using var door = new Door(); string state = Random(), proof = Random(); var challenge = Url(SHA256.HashData(Encoding.ASCII.GetBytes(proof)));
        open(new($"https://{Host}/{tenant}/oauth2/v2.0/authorize?" + Form(("client_id", client), ("response_type", "code"), ("redirect_uri", door.Address), ("response_mode", "query"), ("scope", Scopes(chats)), ("state", state), ("code_challenge", challenge), ("code_challenge_method", "S256"), ("prompt", "select_account"))));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Patience); string code;
        try { code = await door.WaitAsync(state, limit.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new WorkException(WorkTrouble.Offline, "tempo"); }
        var (access, refresh, _) = await TokenAsync(tenant, cancellation, ("client_id", client), ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", door.Address), ("code_verifier", proof), ("scope", Scopes(chats)));
        return (access, new(client, tenant, "", chats, refresh));
    }

    public Task<(string Access, string Refresh, TimeSpan For)> RenewAsync(MicrosoftKey k, CancellationToken cancellation) => TokenAsync(k.Tenant, cancellation, ("client_id", k.Client), ("grant_type", "refresh_token"), ("refresh_token", k.Refresh), ("scope", Scopes(k.Chats)));

    private async Task<(string Access, string Refresh, TimeSpan For)> TokenAsync(string tenant, CancellationToken cancellation, params (string, string)[] fields)
    {
        try
        {
            using var content = new StringContent(Form(fields), Encoding.UTF8, "application/x-www-form-urlencoded"); using var answer = await _http.PostAsync(new Uri($"https://{Host}/{tenant}/oauth2/v2.0/token"), content, cancellation);
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(cancellation)); var root = json.RootElement;
            if (!answer.IsSuccessStatusCode) throw (int)answer.StatusCode >= 500 ? new WorkException(WorkTrouble.Offline) : Refusal(root.Text("error"), root.Text("error_description"));
            var refresh = root.Text("refresh_token"); if (refresh.Length == 0) refresh = fields.FirstOrDefault(f => f.Item1 == "refresh_token").Item2 ?? ""; var access = root.Text("access_token");
            return access.Length > 0 && refresh.Length > 0 ? (access, refresh, TimeSpan.FromSeconds(root.TryGetProperty("expires_in", out var s) && s.TryGetInt32(out var n) ? n : 3000)) : throw new WorkException(WorkTrouble.Refused);
        }
        catch (HttpRequestException) { throw new WorkException(WorkTrouble.Offline); }
        catch (JsonException) { throw new WorkException(WorkTrouble.Refused); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new WorkException(WorkTrouble.Offline); }
    }

    /// <summary>Do aviso da Microsoft fica só o código AADSTS: o resto traz identificadores da empresa.</summary>
    internal static WorkException Refusal(string error, string detail)
    {
        var code = System.Text.RegularExpressions.Regex.Match(detail, @"AADSTS\d{4,7}").Value;
        return code is "AADSTS65001" or "AADSTS90094" or "AADSTS90095" or "AADSTS65004" || error is "access_denied" or "consent_required" ? new(WorkTrouble.Refused, "aprovação " + code) : error is "invalid_grant" or "interaction_required" ? new(WorkTrouble.Denied, code) : new(WorkTrouble.Refused, code);
    }

    private static string Random() => Url(RandomNumberGenerator.GetBytes(32));
    private static string Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string Form(params (string Name, string Value)[] fields) => string.Join('&', fields.Select(f => f.Name + "=" + Uri.EscapeDataString(f.Value)));
    public void Dispose() => _http.Dispose();

    /// <summary>A volta do navegador. Só atende este computador, por uma porta sorteada, e fecha depois da resposta.</summary>
    private sealed class Door : IDisposable
    {
        private readonly HttpListener _listener = new(); public string Address { get; }
        public Door()
        {
            using (var free = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0)) { free.Start(); Address = $"http://localhost:{((IPEndPoint)free.LocalEndpoint).Port}/"; free.Stop(); }
            _listener.Prefixes.Add(Address); _listener.Start();
        }
        public async Task<string> WaitAsync(string state, CancellationToken cancellation)
        {
            while (true)
            {
                var visit = await _listener.GetContextAsync().WaitAsync(cancellation); var q = visit.Request.QueryString;
                // Quem não trouxer o número sorteado não é a resposta que se espera.
                var ours = q["state"] is { } s && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(s), Encoding.UTF8.GetBytes(state)); var good = ours && q["code"] is { Length: > 0 };
                var page = Encoding.UTF8.GetBytes($"<!doctype html><meta charset=utf-8><title>AURA</title><body style=\"background:#01040a;color:#cfe8ff;font:20px 'Segoe UI';display:grid;place-items:center;height:90vh\"><p>{(good ? "Pronto. Pode fechar esta página e voltar para a AURA." : ours ? "A Microsoft não liberou o acesso. Volte para a AURA." : "Nada aqui.")}</p>");
                visit.Response.ContentLength64 = page.Length; visit.Response.KeepAlive = false; visit.Response.StatusCode = ours ? 200 : 404; visit.Response.ContentType = "text/html; charset=utf-8"; visit.Response.Headers["Cache-Control"] = "no-store"; visit.Response.Headers["Referrer-Policy"] = "no-referrer";
                try { await visit.Response.OutputStream.WriteAsync(page, cancellation); visit.Response.Close(); } catch (HttpListenerException) { }
                if (good) return q["code"]!; if (ours) throw Refusal(q["error"] ?? "", q["error_description"] ?? "");
            }
        }
        /// <summary>No Windows, fechar na hora corta a página no meio do caminho: a pessoa veria um erro depois de entrar.</summary>
        public void Dispose() => _ = Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ => _listener.Close(), TaskScheduler.Default);
    }
}
