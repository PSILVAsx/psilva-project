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
public sealed record ChatRequest(IReadOnlyList<ChatMessage> Messages, JsonNode Schema, bool Reason, int MaxTokens);

/// <summary>Quem transforma mensagens em texto no formato pedido. Separado para os testes não precisarem do modelo.</summary>
public interface ILanguageModel { Task<string> CompleteAsync(ChatRequest request, CancellationToken cancellation); }

/// <summary>
/// O motor llama.cpp como processo à parte. Encerrar o processo devolve toda a memória de vídeo,
/// o que uma biblioteca dentro do aplicativo não garante. Só atende este computador, com senha sorteada a cada partida.
/// </summary>
public sealed class LlamaServer : IDisposable
{
    public const int Context = 8192;
    /// <summary>14 das 32 camadas na placa: tira 2,6 GB da memória comum e o processador ainda faz a maior parte.</summary>
    public const int SharedLayers = 14;
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(4);
    private readonly Process _process; private readonly HttpClient _http; private readonly Queue<string> _tail = new();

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
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(program)! };
        // "-ctxcp 2": o padrão guarda 32 cópias do estado da conversa, 50 MB cada.
        // "-lm none": sem isso o arquivo do modelo e a cópia preparada para o processador ficam os dois na memória.
        foreach (var a in new[] { "-m", model, "--host", "127.0.0.1", "--port", $"{port}", "-c", $"{Context}", "-np", "1", "-t", $"{threads}", "-fit", "off", "-ngl", $"{gpuLayers}", "-lm", "none", "--cache-ram", "0", "-ctxcp", "2", "--offline", "--no-ui", "--no-slots", "-lv", "2" }) start.ArgumentList.Add(a);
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

    public bool Alive => !_process.HasExited;
    public string Tail() { lock (_tail) return string.Join(" | ", _tail); }

    public async Task<string> CompleteAsync(ChatRequest request, CancellationToken cancellation)
    {
        // Temperatura zero na escolha: o mesmo pedido leva sempre à mesma ação.
        var body = new JsonObject
        {
            ["messages"] = new JsonArray([.. request.Messages.Select(m => (JsonNode)new JsonObject { ["role"] = m.Role, ["content"] = m.Content })]),
            ["response_format"] = new JsonObject { ["type"] = "json_schema", ["json_schema"] = new JsonObject { ["name"] = "aura", ["schema"] = request.Schema.DeepClone() } },
            ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = request.Reason }, ["thinking_budget_tokens"] = request.Reason ? 800 : 0,
            ["max_tokens"] = request.MaxTokens, ["temperature"] = request.Reason ? .4 : 0, ["top_p"] = .9, ["cache_prompt"] = true,
        };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Patience);
        HttpResponseMessage response; string text;
        try { response = await _http.PostAsJsonAsync("v1/chat/completions", body, limit.Token); text = await response.Content.ReadAsStringAsync(limit.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new TimeoutException("O cérebro demorou demais para responder."); }
        using var _ = response;
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"O motor do cérebro respondeu {(int)response.StatusCode}.");
        using var json = JsonDocument.Parse(text);
        return json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public void Dispose()
    {
        _http?.Dispose();
        try { if (!_process.HasExited) { _process.Kill(true); _process.WaitForExit(5000); } } catch (InvalidOperationException) { }
        _process.Dispose();
    }
}
