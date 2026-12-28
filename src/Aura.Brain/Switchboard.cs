using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Aura.Brain;

/// <summary>
/// A central de provedores: escolhe quem responde a pergunta difícil, troca sozinha quando um falha e mede cada um.
/// Quem ouve, decide e age continua sendo o cérebro local. Só saem a pergunta e a ficha do assunto, e a resposta só pode ser fala.
/// O limite de uso é da conta, não da chave: esgotou, o provedor inteiro descansa e a vez é do seguinte. Outra chave do mesmo provedor só entra se a atual for recusada.
/// </summary>
public sealed partial class Switchboard(HttpClient http, Func<string, string, string?> secret, TimeProvider clock, Action<string> log, string? folder = null)
{
    private static readonly TimeSpan Each = TimeSpan.FromSeconds(20), Whole = TimeSpan.FromSeconds(35), Longest = TimeSpan.FromHours(24);
    private sealed class Health { public DateTimeOffset Rest; public int Falls; public readonly Dictionary<string, DateTimeOffset> Tired = []; public readonly HashSet<string> Refused = []; public int Turn; }
    private readonly Lock _gate = new(); private readonly Dictionary<string, Health> _health = []; private Dictionary<string, Usage>? _usage; private ProviderPlan? _plan;
    private string? PlanFile => folder is null ? null : Path.Combine(folder, "provedores.json");
    private string? UsageFile => folder is null ? null : Path.Combine(folder, "provedores-uso.json");

    // ---- configuração central

    public ProviderPlan Plan { get { lock (_gate) return _plan ??= PlanFile is { } f && File.Exists(f) ? ProviderPlan.Read(File.ReadAllText(f)) : new(); } }
    public void Save(ProviderPlan plan)
    {
        lock (_gate)
        {
            _plan = ProviderPlan.Read(plan.Write()); if (PlanFile is { } f) Replace(f, _plan.Write());
            // Mudar a configuração perdoa chave recusada e queda, mas não o limite do serviço: senão trocar a chave serviria para passar dele.
            foreach (var h in _health.Values) { h.Refused.Clear(); h.Rest = default; h.Falls = 0; }
        }
    }
    private static void Replace(string file, string text) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file + ".novo", text); File.Move(file + ".novo", file, true); }

    // ---- disponibilidade

    public bool Ready { get { lock (_gate) return Plan.Enabled && Plan.Providers.Any(p => Look(p).State == ProviderState.Ready); } }
    public IReadOnlyList<ProviderStatus> Status() { lock (_gate) return [.. Plan.Providers.OrderBy(p => p.Priority).Select(Look)]; }

    /// <summary>Cada credencial cadastrada: se está em uso, esperando, recusada ou sem segredo no cofre, e o consumo dela hoje.</summary>
    public IReadOnlyList<CredentialStatus> Credentials(Provider p)
    {
        lock (_gate) { Key(p, out var active); return [.. p.Keys.Select(k => new CredentialStatus(k, Of(p.Id).Refused.Contains(k.Id) ? "recusada" : secret(p.Id, k.Id) is not { Length: > 0 } ? "fora do cofre" : k.Id == active ? "em uso" : "reserva", Today(p.Id + "/" + k.Id)))]; }
    }

    private Health Of(string id) => _health.TryGetValue(id, out var h) ? h : _health[id] = new();
    private string? Key(Provider p, out string id)
    {
        foreach (var k in p.Keys) if (!Of(p.Id).Refused.Contains(k.Id) && secret(p.Id, k.Id) is { Length: > 0 } s) { id = k.Id; return s; }
        id = ""; return null;
    }
    private ProviderStatus Look(Provider p)
    {
        var h = Of(p.Id); var now = clock.GetUtcNow(); var today = Today(p.Id); ProviderStatus Is(ProviderState s, TimeSpan wait = default) => new(p, s, wait, today);
        if (!p.Enabled || !Plan.Enabled) return Is(ProviderState.Off); if (p.Keys.Count == 0) return Is(ProviderState.NoKey); if (p.Models.Count == 0) return Is(ProviderState.NoModel);
        if (Key(p, out _) is null) return Is(h.Refused.Count > 0 ? ProviderState.KeyRefused : ProviderState.NoKey);
        if (now < h.Rest) return Is(ProviderState.Resting, h.Rest - now); if (p.DailyLimit > 0 && today.Asked >= p.DailyLimit) return Is(ProviderState.OverBudget);
        var free = p.Models.Min(m => h.Tired.GetValueOrDefault(m)); return now < free ? Is(ProviderState.Limited, free - now) : Is(ProviderState.Ready);
    }

    /// <summary>Menor prioridade primeiro; no empate, rodízio pelo peso, espalhado em vez de em blocos.</summary>
    private Provider? Next(HashSet<string> tried)
    {
        var open = Plan.Providers.Where(p => !tried.Contains(p.Id) && Look(p).State == ProviderState.Ready).ToArray(); if (open.Length == 0) return null;
        var top = open.Where(p => p.Priority == open.Min(x => x.Priority)).ToArray(); foreach (var p in top) Of(p.Id).Turn += p.Weight;
        var chosen = top.MaxBy(p => Of(p.Id).Turn)!; Of(chosen.Id).Turn -= top.Sum(p => p.Weight); return chosen;
    }

    // ---- pergunta

    /// <returns>A resposta no formato pedido e quem a deu, ou nulo quando é o cérebro local que deve responder.</returns>
    internal async Task<(string Text, string From)?> AskAsync(string persona, string question, JsonNode schema, CancellationToken cancellation)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Whole); var tried = new HashSet<string>();
        while (!limit.IsCancellationRequested)
        {
            Provider? p; lock (_gate) p = Next(tried); if (p is null) return null; tried.Add(p.Id);
            foreach (var model in p.Models)
                while (true)
                {
                    string? key; string id; lock (_gate) { if (Look(p).State != ProviderState.Ready || clock.GetUtcNow() < Of(p.Id).Tired.GetValueOrDefault(model)) break; key = Key(p, out id); }
                    if (key is null) break; var (text, again) = await TryAsync(p, model, key, id, persona, question, schema, limit.Token, cancellation);
                    if (text is not null) return (text, p.Name + ", na internet"); if (!again) break;
                }
        }
        cancellation.ThrowIfCancellationRequested(); return null;
    }

    private async Task<(string? Text, bool Again)> TryAsync(Provider p, string model, string key, string keyId, string persona, string question, JsonNode schema, CancellationToken whole, CancellationToken person)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(whole); limit.CancelAfter(Each); var watch = Stopwatch.StartNew(); void Both(Func<Usage, Usage> change) => Count(p.Id, change, keyId);
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Post, p.At("chat/completions")) { Content = JsonContent.Create(Body(p, model, persona, question, schema)) }; ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            Both(u => u with { Asked = u.Asked + 1 });
            using var answer = await http.SendAsync(ask, limit.Token);
            if (!answer.IsSuccessStatusCode) return (null, Refuse(p, model, keyId, answer));
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(limit.Token)); var root = json.RootElement;
            var text = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? ""; if (!Speaks(ref text)) { Fall(p, "resposta fora do formato", rest: false); return (null, false); }
            var used = root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object ? u : default; long Tokens(string n) => used.ValueKind == JsonValueKind.Object && used.TryGetProperty(n, out var v) && v.TryGetInt64(out var t) ? t : 0;
            lock (_gate) Of(p.Id).Falls = 0; Both(x => x with { Answered = x.Answered + 1, Seconds = x.Seconds + watch.Elapsed.TotalSeconds, TokensIn = x.TokensIn + Tokens("prompt_tokens"), TokensOut = x.TokensOut + Tokens("completion_tokens") });
            return (text, false);
        }
        catch (OperationCanceledException) when (!person.IsCancellationRequested) { Fall(p, "demorou demais"); return (null, false); }
        catch (Exception e) when (e is HttpRequestException or IOException) { Fall(p, "sem conexão"); return (null, false); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException) { Fall(p, "resposta fora do formato", rest: false); return (null, false); }
    }

    /// <returns>Se vale repetir com outra chave cadastrada: só quando esta foi recusada.</returns>
    private bool Refuse(Provider p, string model, string keyId, HttpResponseMessage answer)
    {
        // Só o código vai para o registro: o corpo do erro repete pedaços do pedido.
        var code = (int)answer.StatusCode; var now = clock.GetUtcNow();
        switch (answer.StatusCode)
        {
            case HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired:
                var wait = answer.Headers.RetryAfter is { } r ? r.Delta ?? r.Date - now ?? TimeSpan.FromMinutes(1) : answer.StatusCode is HttpStatusCode.PaymentRequired ? Longest : TimeSpan.FromMinutes(1);
                wait = wait < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : wait > Longest ? Longest : wait;
                lock (_gate) Of(p.Id).Tired[model] = now + wait; Count(p.Id, u => u with { Limited = u.Limited + 1, LastTrouble = "limite" }, keyId); log($"{p.Name}: limite de {model} por {wait.TotalSeconds:0} s."); return false;
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                lock (_gate) Of(p.Id).Refused.Add(keyId); Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = "chave recusada" }, keyId); log($"{p.Name} recusou uma chave ({code})."); return true;
            case HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity:
                lock (_gate) Of(p.Id).Tired[model] = now + TimeSpan.FromHours(1); Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = $"erro {code}" }); log($"{p.Name}: {model} não aceitou o pedido ({code})."); return false;
            default: Fall(p, $"erro {code}"); return false;
        }
    }

    /// <summary>Caiu: descansa, e o descanso dobra a cada queda seguida, de 30 segundos até 15 minutos.</summary>
    private void Fall(Provider p, string why, bool rest = true)
    {
        lock (_gate) { var h = Of(p.Id); if (rest) h.Rest = clock.GetUtcNow() + TimeSpan.FromSeconds(Math.Min(900, 30 * Math.Pow(2, h.Falls++))); }
        Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = why }); log($"{p.Name}: {why}.");
    }

    private static JsonObject Body(Provider p, string model, string persona, string question, JsonNode schema)
    {
        var body = new JsonObject { ["model"] = model, ["temperature"] = .2, [p.Reasons ? "max_completion_tokens" : "max_tokens"] = 2500 };
        if (p.Reasons) { body["reasoning_effort"] = "medium"; body["include_reasoning"] = false; }
        if (p.Format == AnswerFormat.Json) persona += "\nResponda só com um JSON, sem nada em volta, neste formato: {\"tool\":\"answer\",\"speech\":\"...\",\"title\":\"...\",\"points\":[{\"label\":\"...\",\"detail\":\"...\"}]}";
        else body["response_format"] = new JsonObject { ["type"] = "json_schema", ["json_schema"] = new JsonObject { ["name"] = "aura", ["strict"] = p.Format == AnswerFormat.Strict, ["schema"] = Plain(schema) } };
        body["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = persona }, new JsonObject { ["role"] = "user", ["content"] = question }); return body;
    }

    /// <summary>Tira o que vier em volta do JSON e confere que é fala, e nada além de fala.</summary>
    internal static bool Speaks(ref string text)
    {
        var (from, to) = (text.IndexOf('{'), text.LastIndexOf('}')); if (from < 0 || to < from) return false; text = text[from..(to + 1)];
        try { return JsonNode.Parse(text) is JsonObject o && o["tool"] is JsonValue t && t.TryGetValue(out string? tool) && tool == "answer" && o["speech"] is JsonValue s && s.TryGetValue(out string? speech) && !string.IsNullOrWhiteSpace(speech); } catch (JsonException) { return false; }
    }

    /// <summary>O formato rígido dos serviços não aceita limites de tamanho; quem confere de novo é o programa.</summary>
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

    // ---- administração

    /// <summary>Confere a chave e traz os modelos que ela enxerga, para a pessoa escolher em vez de digitar.</summary>
    /// <returns>Nulo se o serviço recusou a chave.</returns>
    public async Task<IReadOnlyList<string>?> ModelsAsync(Provider p, string key, CancellationToken cancellation)
    {
        if (!p.Safe) throw new FormatException("O endereço precisa ser público e começar com https://."); using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Each);
        using var ask = new HttpRequestMessage(HttpMethod.Get, p.At("models")); ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var answer = await http.SendAsync(ask, limit.Token); if (answer.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest) return null; answer.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(limit.Token));
        return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
            ? [.. data.EnumerateArray().Select(m => m.ValueKind == JsonValueKind.Object && m.TryGetProperty("id", out var i) ? i.GetString() : null).OfType<string>().Order(StringComparer.OrdinalIgnoreCase).Take(400)] : [];
    }

    // ---- consumo

    private string Day => clock.GetUtcNow().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private Usage Today(string id)
    {
        if (_usage is null) try { _usage = UsageFile is { } f && File.Exists(f) ? JsonSerializer.Deserialize<Dictionary<string, Usage>>(File.ReadAllText(f)) ?? [] : []; } catch (Exception e) when (e is JsonException or IOException) { _usage = []; }
        return _usage.TryGetValue(id, out var u) && u?.Day == Day ? u : new(Day);
    }
    private void Count(string id, Func<Usage, Usage> change, string? key = null)
    {
        lock (_gate)
        {
            _usage = new(_usage ?? []) { [id] = change(Today(id)) }; if (key is not null) _usage[id + "/" + key] = change(Today(id + "/" + key));
            try { if (UsageFile is { } f) Replace(f, JsonSerializer.Serialize(_usage)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("O consumo dos provedores não foi gravado: " + e.Message); }
        }
    }

    // ---- o que não sai do computador

    /// <summary>A pergunta toca em algo que a pessoa mandou guardar: quem sabe responder é a memória, que fica aqui.</summary>
    internal static bool About(string said, string memory) => memory.Length > 0 && Words().Matches(said).Any(w => memory.Contains(w.Value, StringComparison.OrdinalIgnoreCase));
    [GeneratedRegex(@"\p{L}{5,}", RegexOptions.CultureInvariant)] private static partial Regex Words();
    /// <summary>Senha e documento ditos na frase, e o que é da empresa ou de um arquivo. Na dúvida, fica: o cérebro local também responde.</summary>
    internal static bool Private(string said) => Secret().IsMatch(said) || Able.Reads(said);
    [GeneratedRegex(@"\b(?:minha senha|senha (?:é|do|da)|cpf|rg|passaporte número|número do (?:cartão|passaporte)|código de segurança|my password|token)\b|\b(?:minha|nossa|da) empresa\b|\bnossos? clientes?\b|\b\d{9,}\b|\S+@\S+\.\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Secret();
}
