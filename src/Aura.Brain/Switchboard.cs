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
    private sealed class Health { public DateTimeOffset Rest; public int Falls; public readonly Dictionary<string, DateTimeOffset> Tired = []; public readonly Dictionary<string, DateTimeOffset> Refused = []; public int Turn, KeyTurn; public readonly Queue<(DateTimeOffset At, string Model, long Tokens)> Minute = []; }
    private readonly Lock _gate = new(); private readonly Dictionary<string, Health> _health = []; private bool _remembered; private Dictionary<string, Usage>? _usage; private ProviderPlan? _plan;
    private string? PlanFile => folder is null ? null : Path.Combine(folder, "provedores.json");
    private string? UsageFile => folder is null ? null : Path.Combine(folder, "provedores-uso.json");

    // ---- configuração central

    public ProviderPlan Plan { get { lock (_gate) return _plan ??= PlanFile is { } f && File.Exists(f) ? ProviderPlan.Read(File.ReadAllText(f)) : new(); } }
    public void Save(ProviderPlan plan)
    {
        lock (_gate)
        {
            Recall(); _plan = ProviderPlan.Read(plan.Write()); if (PlanFile is { } f) Replace(f, _plan.Write());
            // Mudar a configuração perdoa chave recusada e queda, mas não o limite do serviço: senão trocar a chave serviria para passar dele.
            foreach (var h in _health.Values) { h.Refused.Clear(); h.Rest = default; h.Falls = 0; }
            Keep();
        }
    }
    private string? HistoryFile => folder is null ? null : Path.Combine(folder, "provedores-historico.jsonl");
    private static void Replace(string file, string text) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file + ".novo", text); File.Move(file + ".novo", file, true); }

    // ---- disponibilidade

    public bool Ready { get { lock (_gate) return Plan.Enabled && Plan.Providers.Any(p => Look(p).State == ProviderState.Ready); } }
    public IReadOnlyList<ProviderStatus> Status() { lock (_gate) return [.. Plan.Providers.OrderBy(p => p.Priority).Select(Look)]; }

    /// <summary>Cada credencial cadastrada: se está em uso, esperando, recusada ou sem segredo no cofre, e o consumo dela hoje.</summary>
    public IReadOnlyList<CredentialStatus> Credentials(Provider p)
    {
        lock (_gate) { var active = Pool(p); var now = clock.GetUtcNow(); var state = Look(p); var quota = string.Join("; ", p.Models.Where(m => Limits(p, m).Requests > 0).Select(m => $"{m}: {Today(p.Id + "#" + m).Asked} de {Limits(p, m).Requests} hoje"));
            return [.. p.Keys.Select(k => new CredentialStatus(k, !k.Enabled ? "desligada" : Of(p.Id).Refused.TryGetValue(k.Id, out var until) && now < until ? "recusada, tento em " + ProviderStatus.Span(until - now) : secret(p.Id, k.Id) is not { Length: > 0 } ? "fora do cofre" : active.Contains(k) ? state.State == ProviderState.Ready ? "disponível" : state.Describe() : "reserva",
                Today(p.Id + "/" + k.Id), Total(p.Id + "/" + k.Id), quota) { Checked = _checked.TryGetValue(p.Id + "/" + k.Id, out var seen) ? seen : null })]; }
    }

    /// <summary>As organizações do provedor, na ordem de prioridade, com o consumo somado das chaves de cada uma.</summary>
    public IReadOnlyList<OrganizationStatus> Organizations(Provider p)
    {
        lock (_gate)
        {
            var pool = Pool(p); var now = clock.GetUtcNow(); var measured = p.Models.Where(m => Limits(p, m).Requests > 0).Select(m => (double)Today(p.Id + "#" + m).Asked / Limits(p, m).Requests).DefaultIfEmpty(-1).Max();
            return [.. p.Keys.GroupBy(k => k.Organization.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => new OrganizationStatus(g.Key, g.Any(k => pool.Contains(k)), g.Count(), g.Count(k => k.Enabled && now >= Of(p.Id).Refused.GetValueOrDefault(k.Id) && secret(p.Id, k.Id) is { Length: > 0 }),
                g.Select(k => Today(p.Id + "/" + k.Id)).Aggregate(new Usage(Day), (a, u) => a with { Asked = a.Asked + u.Asked, Answered = a.Answered + u.Answered, Limited = a.Limited + u.Limited, Failed = a.Failed + u.Failed, TokensIn = a.TokensIn + u.TokensIn, TokensOut = a.TokensOut + u.TokensOut, Seconds = a.Seconds + u.Seconds }), g.Any(k => pool.Contains(k)) && measured >= 0 ? measured : null))];
        }
    }

    private Health Of(string id) { Recall(); return _health.TryGetValue(id, out var h) ? h : _health[id] = new(); }

    // ---- o que sobrevive a fechar e abrir: sem isto, reiniciar esqueceria o limite e insistiria em quem pediu para esperar

    private sealed record Saved(DateTimeOffset Rest, int Falls, Dictionary<string, DateTimeOffset> Tired, Dictionary<string, DateTimeOffset> Refused, Dictionary<string, Cap> Limits);
    private sealed record Cap(int Requests, long Tokens);
    private string? StateFile => folder is null ? null : Path.Combine(folder, "provedores-estado.json");
    private void Recall()
    {
        if (_remembered) return; _remembered = true;
        try
        {
            if (StateFile is not { } f || !File.Exists(f)) return; var latest = clock.GetUtcNow() + Longest; DateTimeOffset Sane(DateTimeOffset t) => t < latest ? t : latest;   // relógio adiantado não prende ninguém
            foreach (var (id, s) in JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(f)) ?? [])
            {
                if (s is null) continue; var h = _health[id] = new() { Rest = Sane(s.Rest), Falls = Math.Clamp(s.Falls, 0, 20) }; foreach (var (k, t) in s.Tired ?? []) h.Tired[k] = Sane(t); foreach (var (k, t) in s.Refused ?? []) h.Refused[k] = Sane(t);
                foreach (var (m, c) in s.Limits ?? []) if (c is not null) _limits[id + "#" + m] = (c.Requests, c.Tokens);
            }
        }
        catch (Exception e) when (e is JsonException or IOException) { log("A situação dos provedores não foi lida: " + e.Message); }
    }
    private void Keep()
    {
        if (StateFile is not { } f) return;
        try { Replace(f, JsonSerializer.Serialize(_health.ToDictionary(h => h.Key, h => new Saved(h.Value.Rest, h.Value.Falls, h.Value.Tired, h.Value.Refused, _limits.Where(l => l.Key.StartsWith(h.Key + "#", StringComparison.Ordinal)).ToDictionary(l => l.Key[(h.Key.Length + 1)..], l => new Cap(l.Value.Requests, l.Value.Tokens)))))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("A situação dos provedores não foi gravada: " + e.Message); }
    }
    private string? Key(Provider p, out string id)
    {
        var pool = Pool(p); if (pool.Length == 0) { id = ""; return null; }
        double Slow(Credential k) => Total(p.Id + "/" + k.Id) is { Answered: > 0 } u ? u.Latency : 0;                 // sem medida: é experimentada primeiro
        var chosen = p.Strategy switch
        {
            KeyStrategy.LeastUsed => pool.MinBy(k => Today(p.Id + "/" + k.Id).TokensIn + Today(p.Id + "/" + k.Id).TokensOut)!, KeyStrategy.LowestLatency => pool.MinBy(Slow)!,
            KeyStrategy.Failover => pool[0], _ => pool[Of(p.Id).KeyTurn % pool.Length],
        };
        id = chosen.Id; return secret(p.Id, chosen.Id);
    }
    /// <summary>
    /// As chaves que se revezam agora: as disponíveis da organização da primeira que serve. As de outra organização são reserva e só entram quando esta não tem mais chave aceita.
    /// O limite de uso é da organização, e as regras dos serviços proíbem somar o de várias.
    /// </summary>
    private Credential[] Pool(Provider p)
    {
        var now = clock.GetUtcNow(); var usable = p.Keys.Where(k => k.Enabled && now >= Of(p.Id).Refused.GetValueOrDefault(k.Id) && secret(p.Id, k.Id) is { Length: > 0 }).ToArray();
        return usable.Length == 0 ? [] : [.. usable.Where(k => string.Equals(k.Organization.Trim(), usable[0].Organization.Trim(), StringComparison.OrdinalIgnoreCase))];
    }

    // ---- a cota compartilhada

    private readonly Dictionary<string, (int Requests, long Tokens)> _limits = [];
    private (int Requests, long Tokens) Limits(Provider p, string model) => _limits.GetValueOrDefault(p.Id + "#" + model);
    /// <summary>Quando este modelo pode ser usado. Conta o uso de todas as chaves juntas contra o limite que o serviço informou para uma: mais chaves não viram mais cota.</summary>
    private DateTimeOffset Free(Provider p, string model)
    {
        var h = Of(p.Id); var now = clock.GetUtcNow(); var free = h.Tired.GetValueOrDefault(model); var (requests, tokens) = Limits(p, model);
        if (requests > 0 && Today(p.Id + "#" + model).Asked >= requests) { var midnight = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero); if (midnight > free) free = midnight; }
        while (h.Minute.TryPeek(out var old) && now - old.At >= TimeSpan.FromMinutes(1)) h.Minute.Dequeue();
        if (tokens > 0 && h.Minute.Where(x => x.Model == model).Sum(x => x.Tokens) is var spent && spent >= tokens) { var next = h.Minute.First(x => x.Model == model).At + TimeSpan.FromMinutes(1); if (next > free) free = next; }
        return free;
    }
    private void Learn(Provider p, string model, HttpResponseMessage answer)
    {
        long Read(string name) => answer.Headers.TryGetValues(name, out var v) && long.TryParse(v.FirstOrDefault(), out var n) && n > 0 ? n : 0;
        var (requests, tokens) = (p.DailyQuota ? Read("x-ratelimit-limit-requests") : 0, Read("x-ratelimit-limit-tokens")); if (requests + tokens == 0) return;
        lock (_gate)
        {
            _limits[p.Id + "#" + model] = ((int)Math.Min(requests, int.MaxValue), tokens); var used = Today(p.Id + "#" + model).Asked;
            if (requests > 0 && used == (int)Math.Ceiling(requests * OrganizationStatus.Near)) log($"{p.Name}: {model} perto do limite do dia, {used} de {requests}.");
        }
    }
    private ProviderStatus Look(Provider p)
    {
        var h = Of(p.Id); var now = clock.GetUtcNow(); var today = Today(p.Id); ProviderStatus Is(ProviderState s, TimeSpan wait = default) => new(p, s, wait, today);
        if (!p.Enabled || !Plan.Enabled) return Is(ProviderState.Off); if (p.Keys.All(k => !k.Enabled)) return Is(ProviderState.NoKey); if (p.Models.Count == 0) return Is(ProviderState.NoModel);
        var models = Allowed(p); if (models.Length == 0) return Is(ProviderState.Blocked);
        if (Key(p, out _) is null) return Is(h.Refused.Values.Any(t => now < t) ? ProviderState.KeyRefused : ProviderState.NoKey);
        if (now < h.Rest) return Is(ProviderState.Resting, h.Rest - now); if (p.DailyLimit > 0 && today.Asked >= p.DailyLimit) return Is(ProviderState.OverBudget);
        var free = models.Min(m => Free(p, m)); return now < free ? Is(ProviderState.Limited, free - now) : Is(ProviderState.Ready);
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
            foreach (var model in Allowed(p))
                while (true)
                {
                    string? key; string id; lock (_gate) { if (Look(p).State != ProviderState.Ready || clock.GetUtcNow() < Free(p, model)) break; key = Key(p, out id); Of(p.Id).KeyTurn++; if (key is not null) Count(p.Id, u => u with { Asked = u.Asked + 1 }, id, model); }   // conta junto com a escolha: dois pedidos ao mesmo tempo não usam a mesma vaga
                    if (key is null) break; var (text, again) = await TryAsync(p, model, key, id, persona, question, schema, limit.Token, cancellation);
                    if (text is not null) return (text, p.Name + ", na internet"); if (!again) break;
                }
        }
        cancellation.ThrowIfCancellationRequested(); return null;
    }

    private async Task<(string? Text, bool Again)> TryAsync(Provider p, string model, string key, string keyId, string persona, string question, JsonNode schema, CancellationToken whole, CancellationToken person)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(whole); limit.CancelAfter(Each); var watch = Stopwatch.StartNew(); void Both(Func<Usage, Usage> change) => Count(p.Id, change, keyId, model);
        void Note(string result, long tokens = 0) => Write(new(clock.GetUtcNow(), p.Name, p.Keys.FirstOrDefault(k => k.Id == keyId)?.Label ?? keyId, model, result, Math.Round(watch.Elapsed.TotalSeconds, 2), tokens));
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Post, p.At("chat/completions")) { Content = JsonContent.Create(Body(p, model, persona, question, schema)) }; ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var answer = await http.SendAsync(ask, limit.Token); Learn(p, model, answer);
            if (!answer.IsSuccessStatusCode) { Note($"erro {(int)answer.StatusCode}"); return (null, Refuse(p, model, keyId, answer)); }
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(limit.Token)); var root = json.RootElement;
            var text = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? ""; if (!Speaks(ref text)) { Note("fora do formato"); Fall(p, keyId, "resposta fora do formato", rest: false); return (null, false); }
            var used = root.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object ? u : default; long Tokens(string n) => used.ValueKind == JsonValueKind.Object && used.TryGetProperty(n, out var v) && v.TryGetInt64(out var t) ? t : 0;
            var tokens = Tokens("prompt_tokens") + Tokens("completion_tokens"); lock (_gate) { Of(p.Id).Falls = 0; Of(p.Id).Minute.Enqueue((clock.GetUtcNow(), model, tokens)); } Note("respondeu", tokens); Both(x => x with { Answered = x.Answered + 1, Seconds = x.Seconds + watch.Elapsed.TotalSeconds, TokensIn = x.TokensIn + Tokens("prompt_tokens"), TokensOut = x.TokensOut + Tokens("completion_tokens") });
            return (text, false);
        }
        catch (OperationCanceledException) when (!person.IsCancellationRequested) { Note("tempo esgotado"); Fall(p, keyId, "demorou demais"); return (null, false); }
        catch (Exception e) when (e is HttpRequestException or IOException) { Note("sem conexão"); Fall(p, keyId, "sem conexão"); return (null, false); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException) { Note("fora do formato"); Fall(p, keyId, "resposta fora do formato", rest: false); return (null, false); }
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
                // 401: a chave não vale; tenta de novo só amanhã, ou quando alguém mexer no cadastro. 403: falta permissão, que o serviço pode devolver; tenta em uma hora.
                lock (_gate) Of(p.Id).Refused[keyId] = now + (answer.StatusCode is HttpStatusCode.Unauthorized ? Longest : TimeSpan.FromHours(1)); Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = "chave recusada" }, keyId); log($"{p.Name} recusou uma chave ({code})."); return true;
            case HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity:
                lock (_gate) Of(p.Id).Tired[model] = now + TimeSpan.FromHours(1); Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = $"erro {code}" }); log($"{p.Name}: {model} não aceitou o pedido ({code})."); return false;
            case HttpStatusCode.RequestEntityTooLarge: Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = "pedido grande" }, keyId); log($"{p.Name}: o pedido não coube em {model}."); return false;
            default:
                Fall(p, keyId, $"erro {code}"); if (answer.Headers.RetryAfter?.Delta is { } asked && asked > TimeSpan.Zero) lock (_gate) { var until = now + (asked < Longest ? asked : Longest); if (until > Of(p.Id).Rest) Of(p.Id).Rest = until; }
                return false;
        }
    }

    /// <summary>Caiu: descansa, e o descanso dobra a cada queda seguida, de 30 segundos até 15 minutos.</summary>
    private void Fall(Provider p, string keyId, string why, bool rest = true)
    {
        lock (_gate) { var h = Of(p.Id); if (rest) h.Rest = clock.GetUtcNow() + TimeSpan.FromSeconds(Math.Min(900, 30 * Math.Pow(2, h.Falls++))); }
        Count(p.Id, u => u with { Failed = u.Failed + 1, LastTrouble = why }, keyId); log($"{p.Name}: {why}.");
    }

    private static JsonObject Body(Provider p, string model, string persona, string question, JsonNode schema)
    {
        var body = new JsonObject { ["model"] = model, [p.Reasons ? "max_completion_tokens" : "max_tokens"] = p.OwnPace ? 4000 : 2500 };
        if (!p.OwnPace) body["temperature"] = .2; if (p.Reasons) { body["reasoning_effort"] = "medium"; if (!p.OwnPace) body["include_reasoning"] = false; }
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

    private string[] Allowed(Provider p) => [.. p.Models.Where(m => !Plan.FreeOnly || !p.Costs(m))];

    private readonly Dictionary<string, DateTimeOffset> _checked = [];
    /// <summary>
    /// Confere cada chave de cada organização ligada, sem gastar pergunta: só pede a lista de modelos. Chave que voltou a valer volta sozinha para a fila; a que deixou de valer sai antes de atrapalhar uma resposta.
    /// </summary>
    public async Task WatchAsync(CancellationToken cancellation)
    {
        foreach (var p in Plan.Enabled ? Plan.Providers.Where(p => p.Enabled).ToArray() : [])
            foreach (var k in p.Keys.Where(k => k.Enabled))
            {
                if (secret(p.Id, k.Id) is not { Length: > 0 } key) continue;
                try
                {
                    var good = await ModelsAsync(p, key, cancellation) is not null;
                    lock (_gate)
                    {
                        var h = Of(p.Id); var id = p.Id + "/" + k.Id; _checked[id] = clock.GetUtcNow(); var out_ = h.Refused.ContainsKey(k.Id);
                        if (good && h.Refused.Remove(k.Id)) log($"{p.Name}: uma chave voltou a ser aceita."); else if (!good) { h.Refused[k.Id] = clock.GetUtcNow() + Longest; if (!out_) log($"{p.Name}: uma chave deixou de ser aceita."); }
                        Keep();
                    }
                }
                catch (Exception e) when (e is HttpRequestException or IOException or JsonException || e is OperationCanceledException && !cancellation.IsCancellationRequested) { break; }   // serviço fora do ar não é culpa da chave
            }
    }
    /// <summary>A vigilância contínua, enquanto o programa estiver aberto.</summary>
    public async Task KeepWatchAsync(TimeSpan every, CancellationToken cancellation)
    {
        try { using var timer = new PeriodicTimer(every, clock); do await WatchAsync(cancellation); while (await timer.WaitForNextTickAsync(cancellation)); } catch (OperationCanceledException) { }
    }

    // ---- consumo

    private string Day => clock.GetUtcNow().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private Usage Today(string id)
    {
        if (_usage is null) try { _usage = UsageFile is { } f && File.Exists(f) ? JsonSerializer.Deserialize<Dictionary<string, Usage>>(File.ReadAllText(f)) ?? [] : []; } catch (Exception e) when (e is JsonException or IOException) { _usage = []; }
        return _usage.TryGetValue(id, out var u) && u?.Day == Day ? u : new(Day);
    }
    private const string Ever = "sempre";
    private Usage Total(string id) { Today(id); return _usage!.TryGetValue(Ever + ":" + id, out var u) && u is not null ? u : new(Ever); }
    private void Count(string id, Func<Usage, Usage> change, string? key = null, string? model = null)
    {
        lock (_gate)
        {
            _usage = new(_usage ?? []) { [id] = change(Today(id)) }; if (model is not null) _usage[id + "#" + model] = change(Today(id + "#" + model));
            if (key is not null) { var k = id + "/" + key; _usage[k] = change(Today(k)) with { LastUsed = clock.GetUtcNow() }; _usage[Ever + ":" + k] = change(Total(k)) with { LastUsed = clock.GetUtcNow() }; }
            try { if (UsageFile is { } f) Replace(f, JsonSerializer.Serialize(_usage)); Keep(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("O consumo dos provedores não foi gravado: " + e.Message); }
        }
    }

    private const int KeepEvents = 500; private List<Event>? _events;
    /// <summary>Os últimos pedidos, do mais novo ao mais antigo.</summary>
    public IReadOnlyList<Event> History() { lock (_gate) return [.. Events().AsEnumerable().Reverse()]; }
    private List<Event> Events()
    {
        if (_events is not null) return _events; _events = [];
        try { if (HistoryFile is { } f && File.Exists(f)) foreach (var line in File.ReadLines(f)) try { if (JsonSerializer.Deserialize<Event>(line) is { } e) _events.Add(e); } catch (JsonException) { /* linha cortada por uma queda de luz */ } } catch (IOException e) { log("O histórico dos provedores não foi lido: " + e.Message); }
        return _events;
    }
    private void Write(Event e)
    {
        lock (_gate)
        {
            var all = Events(); all.Add(e); var trim = all.Count > KeepEvents + 100; if (trim) all.RemoveRange(0, all.Count - KeepEvents);
            try { if (HistoryFile is { } f) { if (trim) Replace(f, string.Join('\n', all.Select(x => JsonSerializer.Serialize(x))) + "\n"); else { Directory.CreateDirectory(folder!); File.AppendAllText(f, JsonSerializer.Serialize(e) + "\n"); } } } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { log("O histórico dos provedores não foi gravado: " + x.Message); }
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
