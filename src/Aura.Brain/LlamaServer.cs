using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aura.Brain;

public sealed record ChatMessage(string Role, string Content);
public sealed record ChatRequest(IReadOnlyList<ChatMessage> Messages, JsonNode Schema, bool Reason, int MaxTokens)
{
    /// <summary>Um trabalho à parte, com instruções próprias: não ocupa o lugar das instruções de sempre no disco.</summary>
    public bool Aside { get; init; }
}

/// <summary>Quem transforma mensagens em texto no formato pedido. Separado para os testes não precisarem do modelo.</summary>
public interface ILanguageModel 
{
    /// <param name="partial">Recebe o texto acumulado a cada pedaço novo.</param>
    Task<string> CompleteAsync(ChatRequest request, Action<string>? partial, CancellationToken cancellation);
}

/// <summary>
/// O motor llama.cpp como processo à parte. Encerrar o processo devolve toda a memória de vídeo,
/// o que uma biblioteca dentro do aplicativo não garante. Só atende este computador, com senha sorteada a cada partida.
/// </summary>
public sealed class LlamaServer : IDisposable
{
    public const int Context = 8192;
    /// <summary>A saída e 15 das 32 camadas na placa: tira 2,8 GB da memória comum, e o processador fica com as outras 17.</summary>
    public const int SharedLayers = 16;
    /// <summary>O modelo inteiro na placa: o mais rápido, e quase nada na memória comum. Pede uns 6,5 GB livres de vídeo.</summary>
    public const int AllLayers = 99;
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(4), DeepPatience = TimeSpan.FromMinutes(8), FirstPatience = TimeSpan.FromMinutes(12);
    private readonly Process _process; private readonly HttpClient _http; private readonly Queue<string> _tail = new();
    private const string State = "estado"; private readonly string _stateFolder; private readonly string _model; private string? _ready;

    /// <param name="gpuLayers">Quantas camadas do modelo moram na placa de vídeo. Zero: tudo na memória comum, com o processador pensando.</param>
    /// <param name="adopt">Amarra o processo ao aplicativo, para não sobrar se ele cair.</param>
    public static LlamaServer Start(string program, string model, int threads, int gpuLayers, TimeSpan patience, Action<Process>? adopt = null)
    {
        var server = new LlamaServer(program, model, threads, gpuLayers, adopt);
        try { server.WaitUntilReady(patience); return server; } catch { server.Dispose(); throw; }
    }

    private LlamaServer(string program, string model, int threads, int gpuLayers, Action<Process>? adopt)
    {
        int port; using (var probe = new TcpListener(IPAddress.Loopback, 0)) { probe.Start(); port = ((IPEndPoint)probe.LocalEndpoint).Port; }
        Layers = gpuLayers; var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(program)! };
        // "-ctxcp 2": o padrão guarda 32 cópias do estado da conversa, 50 MB cada.
        // "-ctk/-ctv q8_0" e "-ub 256": a conversa ocupa metade; 210 MB a menos, medidos, sem ficar mais lento.
        // "-lm none": sem isso o arquivo do modelo e a cópia preparada para o processador ficam os dois na memória.
        foreach (var a in new[] { "-m", model, "--host", "127.0.0.1", "--port", $"{port}", "-c", $"{Context}", "-np", "1", "-t", $"{threads}", "-fit", "off", "-ngl", $"{gpuLayers}", "-lm", "none", "--cache-ram", "0", "-ctxcp", "2", "-ub", "256", "-fa", "on", "-ctk", "q8_0", "-ctv", "q8_0", "--offline", "--no-ui", "--no-slots", "-lv", "2", "--slot-save-path", State }) start.ArgumentList.Add(a);
        // O caminho é relativo à pasta do motor: ele não abre pastas com acento, e o nome do usuário pode ter.
        _stateFolder = Directory.CreateDirectory(Path.Combine(start.WorkingDirectory, State)).FullName; _model = Path.GetFileName(model);
        start.Environment["LLAMA_API_KEY"] = key;                     // por variável: argumentos aparecem no Gerenciador de Tarefas
        _process = Process.Start(start) ?? throw new InvalidOperationException("O motor do cérebro não abriu.");
        // Pensar ocupa vários núcleos: abaixo do normal, o jogo ou o trabalho aberto passa na frente.
        try { adopt?.Invoke(_process); _process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { /* fechou logo ao abrir; a espera conta o motivo */ } catch { _process.Kill(true); _process.Dispose(); throw; }
        DataReceivedEventHandler keep = (_, e) => { if (e.Data is { Length: > 0 } line) lock (_tail) { _tail.Enqueue(line); if (_tail.Count > 8) _tail.Dequeue(); } };
        _process.ErrorDataReceived += keep; _process.OutputDataReceived += keep; _process.BeginErrorReadLine(); _process.BeginOutputReadLine();
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { BaseAddress = new($"http://127.0.0.1:{port}/"), Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    private void WaitUntilReady(TimeSpan patience)
    {
        for (var watch = Stopwatch.StartNew(); watch.Elapsed < patience; Thread.Sleep(100))
        {
            if (_process.HasExited) throw new InvalidOperationException("O motor do cérebro fechou ao abrir o modelo. " + Tail());
            try { using var limit = new CancellationTokenSource(2000); using var r = _http.Send(new(HttpMethod.Get, "health"), limit.Token); if (r.IsSuccessStatusCode) return; }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { /* ainda abrindo */ }
        }
        throw new TimeoutException("O cérebro demorou demais para abrir.");
    }

    /// <summary>O trabalho de cada passada do motor: peças lidas e escritas. Vale para comparar mudanças em qualquer máquina, com ou sem placa.</summary>
    public Action<Pass>? Measured { get; set; }
    public readonly record struct Pass(int Read, double ReadMs, int Written, double WrittenMs);

    public bool Alive => !_process.HasExited;
    /// <summary>As camadas que de fato foram para a placa, depois de tentar.</summary>
    public int Layers { get; private init; }

    /// <summary>Palavras por segundo, medidas neste computador com um texto curto e fixo.</summary>
    public async Task<double> MeasureAsync(CancellationToken cancellation)
    {
        _ready = null;                                            // a medida ocupa o lugar das instruções; o próximo pedido as traz de volta
        var said = await PostAsync("completion", new JsonObject { ["prompt"] = "Explique, em um parágrafo simples, para que serve uma reunião de planejamento:", ["n_predict"] = 48, ["ignore_eos"] = true, ["temperature"] = 0, ["id_slot"] = 0 }, cancellation);
        var words = said.GetProperty("content").GetString()!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length; var timings = said.GetProperty("timings");
        return words / Math.Max(0.001, timings.GetProperty("predicted_ms").GetDouble() / 1000);
    }
    public string Tail() { lock (_tail) return string.Join(" | ", _tail); }

    /// <summary>
    /// As instruções têm milhares de palavras e são sempre as mesmas. Lidas uma vez, o estado do motor vai para o disco
    /// e as próximas aberturas partem dali. O arquivo só tem as instruções: nada do que a pessoa disse.
    /// </summary>
    public async Task PrepareAsync(string system, CancellationToken cancellation)
    {
        if (_ready == system) return;
        const string mark = "\u241E", turn = "<|im_start|>";
        var template = await PostAsync("apply-template", new JsonObject { ["messages"] = new JsonArray(Message(new("system", system)), Message(new("user", mark))) }, cancellation);
        var prefix = template.GetProperty("prompt").GetString()!; prefix = prefix[..prefix.IndexOf(mark, StringComparison.Ordinal)];
        // Termina em um marcador do próprio modelo: ali a divisão em palavras não muda com o que vem depois.
        if (prefix.LastIndexOf(turn, StringComparison.Ordinal) is > 0 and var at) prefix = prefix[..(at + turn.Length)];
        var name = $"inicio-{Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(_model + prefix)))[..16]}.bin";
        try { await PostAsync("slots/0?action=restore", new JsonObject { ["filename"] = name }, cancellation); _ready = system; return; }
        catch (InvalidOperationException) { /* primeira vez, ou arquivo estragado */ }
        await PostAsync("completion", new JsonObject { ["prompt"] = prefix, ["n_predict"] = 0, ["cache_prompt"] = true, ["id_slot"] = 0 }, cancellation); _ready = system;
        try
        {
            foreach (var old in Directory.GetFiles(_stateFolder, "inicio-*.bin*")) File.Delete(old);
            await PostAsync("slots/0?action=save", new JsonObject { ["filename"] = name }, cancellation);
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException) { /* sem o arquivo, só demora mais na próxima abertura */ }
    }

    private static JsonNode Message(ChatMessage m) => new JsonObject { ["role"] = m.Role, ["content"] = m.Content };
    private async Task<JsonElement> PostAsync(string path, JsonObject body, CancellationToken cancellation)
    {
        using var response = await _http.PostAsJsonAsync(path, body, cancellation);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"O motor do cérebro respondeu {(int)response.StatusCode} em {path}.");
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellation);
    }

    public async Task<string> CompleteAsync(ChatRequest request, Action<string>? partial, CancellationToken cancellation)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); // Ler as instruções pela primeira vez, só com o processador, pode passar de quatro minutos; depois disso vem do disco. A espera da resposta conta à parte.
        limit.CancelAfter(FirstPatience);
        try { if (!request.Aside) await PrepareAsync(request.Messages[0].Content, limit.Token); limit.CancelAfter(request.Reason ? DeepPatience : Patience); return await StreamAsync(request, partial, limit.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new TimeoutException("O cérebro demorou demais para responder."); }
        // O motor guarda só dois pontos de volta, para gastar pouca memória. Em uma conversa o das instruções logo saía da lista,
        // e ele relia tudo (3.900 peças; 110 s no processador). Voltar do arquivo leva 80 ms: todo pedido recomeça dele.
        finally { _ready = null; }
    }

    private async Task<string> StreamAsync(ChatRequest request, Action<string>? partial, CancellationToken cancellation)
    {
        // Temperatura zero na escolha: o mesmo pedido leva sempre à mesma ação.
        var body = new JsonObject
        {
            ["messages"] = new JsonArray([.. request.Messages.Select(Message)]),
            ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = request.Reason }, ["thinking_budget_tokens"] = request.Reason ? 400 : 0,
            ["max_tokens"] = request.MaxTokens, ["temperature"] = request.Reason ? .4 : 0, ["top_p"] = .9, ["cache_prompt"] = true, ["id_slot"] = 0, ["stream"] = true,
        };
        // Quando pensa antes, o formato só vale depois do pensamento, e disso quem cuida é o motor.
        if (request.Reason) body["response_format"] = new JsonObject { ["type"] = "json_schema", ["json_schema"] = new JsonObject { ["name"] = "aura", ["schema"] = request.Schema.DeepClone() } };
        else body["grammar"] = Grammar.From(request.Schema, string.Join('\n', request.Messages.Skip(1).Select(m => m.Content)));
        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = JsonContent.Create(body) };
        using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"O motor do cérebro respondeu {(int)response.StatusCode}.");
        using var lines = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation)); var text = new System.Text.StringBuilder();
        while (await lines.ReadLineAsync(cancellation) is { } line)
        {
            if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;
            if (line == "data: [DONE]") return text.ToString();
            using var json = JsonDocument.Parse(line.AsMemory(6));
            if (json.RootElement.TryGetProperty("error", out _)) throw new InvalidOperationException("O motor do cérebro interrompeu a resposta.");
            if (Measured is { } tell && json.RootElement.TryGetProperty("timings", out var t)) tell(new(t.GetProperty("prompt_n").GetInt32(), t.GetProperty("prompt_ms").GetDouble(), t.GetProperty("predicted_n").GetInt32(), t.GetProperty("predicted_ms").GetDouble()));
            if (json.RootElement.GetProperty("choices") is { } c && c.GetArrayLength() > 0 && c[0].GetProperty("delta").TryGetProperty("content", out var piece) && piece.GetString() is { Length: > 0 } added) { text.Append(added); partial?.Invoke(text.ToString()); }
        }
        throw new InvalidOperationException("O motor do cérebro parou no meio da resposta.");
    }

    public void Dispose()
    {
        _http?.Dispose();
        try { if (!_process.HasExited) { _process.Kill(true); _process.WaitForExit(5000); } } catch (InvalidOperationException) { }
        _process.Dispose();
    }
}
