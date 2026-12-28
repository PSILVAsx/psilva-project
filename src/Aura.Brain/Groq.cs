using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Aura.Brain;

/// <summary>
/// Ajuda da internet para as perguntas difíceis: um cérebro maior, no plano gratuito do Groq. Quem ouve, decide e age continua sendo o cérebro local.
/// Só vai a pergunta e a ficha do assunto: nunca memória, conversa anterior, documento, tela, e-mail ou lista de ações, e a resposta só pode ser fala.
/// Uma chave só, de uma conta só: o limite é da conta, e as regras do serviço proíbem somar contas. Acabou o limite, volta o local.
/// </summary>
public sealed partial class Groq(HttpClient http, Func<string?> key, TimeProvider clock, Action<string> log)
{
    public const string Host = "api.groq.com", Source = "Groq, na internet";
    // O limite gratuito é por modelo (100 perguntas por dia em cada um): esgotou o primeiro, vale o seguinte. Os três garantem o formato pedido.
    internal static readonly string[] Minds = ["openai/gpt-oss-120b", "qwen/qwen3.8-27b", "openai/gpt-oss-20b"];
    private static readonly Uri Chat = new($"https://{Host}/openai/v1/chat/completions"), Models = new($"https://{Host}/openai/v1/models");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20), Longest = TimeSpan.FromHours(6);
    private DateTimeOffset _rest; private readonly DateTimeOffset[] _tired = new DateTimeOffset[Minds.Length];

    /// <summary>Há chave, e o serviço não pediu para esperar.</summary>
    public bool Ready => key() is { Length: > 0 } && clock.GetUtcNow() is var now && now >= _rest && _tired.Any(t => now >= t);
    public void Retry() { _rest = default; Array.Clear(_tired); }
    /// <summary>O formato da chave: evita guardar um texto colado por engano.</summary>
    public static bool Valid(string text) => Shape().IsMatch(text);
    [GeneratedRegex("^gsk_[A-Za-z0-9]{20,120}$", RegexOptions.CultureInvariant)] private static partial Regex Shape();

    /// <returns>Se o serviço aceita esta chave.</returns>
    public static async Task<bool> CheckAsync(HttpClient http, string key, CancellationToken cancellation)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, Models); ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var answer = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (answer.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return false; answer.EnsureSuccessStatusCode(); return true;
    }

    /// <returns>A resposta no formato pedido, ou nulo quando é melhor o cérebro local responder.</returns>
    internal async Task<string?> AskAsync(string persona, string question, JsonNode schema, CancellationToken cancellation)
    {
        for (var i = 0; i < Minds.Length; i++)
            if (Ready && key() is { } secret && clock.GetUtcNow() >= _tired[i] && await TryAsync(i, secret, persona, question, schema, cancellation) is { } text) return text;
        return null;
    }

    private async Task<string?> TryAsync(int mind, string secret, string persona, string question, JsonNode schema, CancellationToken cancellation)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Patience);
        try
        {
            var body = new JsonObject
            {
                ["model"] = Minds[mind], ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = persona }, new JsonObject { ["role"] = "user", ["content"] = question }),
                ["reasoning_effort"] = "medium", ["include_reasoning"] = false, ["temperature"] = .2, ["max_completion_tokens"] = 2500,
                ["response_format"] = new JsonObject { ["type"] = "json_schema", ["json_schema"] = new JsonObject { ["name"] = "aura", ["strict"] = true, ["schema"] = Plain(schema) } },
            };
            using var ask = new HttpRequestMessage(HttpMethod.Post, Chat) { Content = JsonContent.Create(body) }; ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            using var answer = await http.SendAsync(ask, limit.Token);
            if (!answer.IsSuccessStatusCode)
            {
                // Só o código vai para o registro: o corpo do erro repete pedaços do pedido.
                if (answer.StatusCode is HttpStatusCode.TooManyRequests)
                {
                    var pause = answer.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1); _tired[mind] = clock.GetUtcNow() + (pause < Longest ? pause : Longest);
                    log($"Groq: limite de {Minds[mind]} por {pause.TotalSeconds:0} s."); return null;
                }
                var wait = answer.StatusCode switch { HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => Longest, _ => TimeSpan.FromMinutes(1) };
                Rest(wait < Longest ? wait : Longest, $"respondeu {(int)answer.StatusCode}"); return null;
            }
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(limit.Token));
            return json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() is { Length: > 0 } text ? text : null;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { Rest(TimeSpan.FromMinutes(1), "demorou demais"); return null; }
        catch (Exception e) when (e is HttpRequestException or IOException) { Rest(TimeSpan.FromMinutes(1), "sem conexão"); return null; }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException) { log("Groq: resposta fora do formato; respondi com o cérebro local."); return null; }
    }

    private void Rest(TimeSpan wait, string why) { _rest = clock.GetUtcNow() + wait; log($"Groq {why}; fico só com o cérebro local por {Math.Max(1, wait.TotalSeconds):0} s."); }

    /// <summary>O formato rígido do serviço não aceita limites de tamanho; quem confere de novo é o programa.</summary>
    internal static JsonNode Plain(JsonNode schema)
    {
        var copy = schema.DeepClone(); Strip(copy); return copy;
        static void Strip(JsonNode? n)
        {
            if (n is JsonArray list) { foreach (var i in list) Strip(i); return; }
            if (n is not JsonObject o) return; foreach (var limit in (string[])["maxLength", "minLength", "maxItems", "minItems"]) o.Remove(limit);
            if (o["const"] is { } only && !o.ContainsKey("type")) { var value = only.DeepClone(); o.Remove("const"); o["type"] = "string"; o["enum"] = new JsonArray(value); }
            foreach (var (_, v) in o.ToArray()) Strip(v);
        }
    }

    /// <summary>A pergunta toca em algo que a pessoa mandou guardar: quem sabe responder é a memória, que fica aqui.</summary>
    internal static bool About(string said, string memory) => memory.Length > 0 && Words().Matches(said).Any(w => memory.Contains(w.Value, StringComparison.OrdinalIgnoreCase));
    [GeneratedRegex(@"\p{L}{5,}", RegexOptions.CultureInvariant)] private static partial Regex Words();
    /// <summary>
    /// O que não sai do computador, mesmo com o Groq ligado: senha e documento ditos na frase, e o que é da empresa ou de um arquivo.
    /// Na dúvida, fica: o cérebro local também responde.
    /// </summary>
    internal static bool Private(string said) => Secret().IsMatch(said) || Able.Reads(said);
    [GeneratedRegex(@"\b(?:minha senha|senha (?:é|do|da)|cpf|rg|passaporte número|número do (?:cartão|passaporte)|código de segurança|my password|token)\b|\b(?:minha|nossa|da) empresa\b|\bnossos? clientes?\b|\b\d{9,}\b|\S+@\S+\.\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Secret();
}
