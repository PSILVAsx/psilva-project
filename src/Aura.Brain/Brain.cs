using System.Diagnostics;
using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Tools;

namespace Aura.Brain;

/// <summary>
/// O cérebro completo: instala se a pessoa quiser, abre só quando precisa e fecha depois de um tempo parado.
/// Em espera ele não existe na memória.
/// </summary>
public sealed class LocalBrain : IMind, ILanguageModel, IDisposable
{
    private readonly BrainStore _store; private readonly OnDemand<LlamaServer> _server; private readonly LocalMind _mind; private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new(); private Task? _download; private bool _offered;
    /// <summary>Avisa na tela o andamento do download. Vazio limpa.</summary>
    public Action<string>? Notice { get; set; }

    public LocalBrain(BrainStore store, Func<IEnumerable<ToolDefinition>> tools, TimeProvider clock, TimeSpan idle, int threads, int gpuLayers, Action<string> log, Action<Process>? adopt = null, Func<string, string>? knowledge = null)
    {
        (_store, _log) = (store, log); _mind = new(this, tools, clock, knowledge);
        _server = new(() => { var watch = Stopwatch.StartNew(); var s = WithOrWithoutGpu(gpuLayers, layers => LlamaServer.Start(store.ProgramPath, store.ModelPath, threads, layers, TimeSpan.FromMinutes(2), adopt, store.Folder), log); log($"Cérebro aberto em {watch.Elapsed.TotalSeconds:0.0} s"); return s; }, idle);
    }

    /// <summary>Placa ocupada por um jogo ou sem driver: abre de novo, só com o processador.</summary>
    internal static T WithOrWithoutGpu<T>(int layers, Func<int, T> open, Action<string> log)
    {
        try { return open(layers); }
        catch (Exception e) when (layers > 0 && e is (InvalidOperationException or TimeoutException)) { log("Cérebro sem a placa de vídeo: " + e.Message); return open(0); }
    }

    public bool Loaded => _server.IsLoaded;
    public void Remember(string said, string answered) => _mind.Remember(said, answered);
    public void ForgetTalk() => _mind.ForgetTalk();

    public async Task<Thought> ThinkAsync(Utterance heard, Action<string> notice, CancellationToken cancellation)
    {
        string Say(string pt, string en) => Lang.Pick(heard.Language, pt, en);
        if (_store.Progress is { } done) return Thought.Say(new(false, Say($"Meu cérebro ainda está baixando, {done * 100:0}%. Enquanto isso, só faço os comandos que já conheço.", $"My brain is still downloading, {done * 100:0}%. Until then I can only do the commands I know.")));
        if (!_store.Installed)
        {
            if (_offered) return Thought.Say(new(false, Say("Isso eu ainda não sei fazer. Se quiser que eu converse sobre qualquer assunto, diga: baixa o cérebro.", "I can't do that yet. If you want me to talk about anything, say: download the brain.")));
            _offered = true; return Thought.Use(new("brain.install"));
        }
        if (!Loaded) notice(Say("Um instante.", "One moment."));
        try { return await _mind.ThinkAsync(heard, notice, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception)
        { _log("Cérebro falhou: " + e.Message); return Thought.Say(new(false, Say("Meu cérebro local não respondeu. O detalhe está no registro.", "My local brain didn't respond. The detail is in the log."))); }
    }

    Task<string> ILanguageModel.CompleteAsync(ChatRequest request, Action<string>? partial, CancellationToken cancellation) =>
        _server.UseAsync(s => s.Alive ? s.CompleteAsync(request, partial, cancellation).GetAwaiter().GetResult() : throw new InvalidOperationException("O motor fechou sozinho. " + s.Tail()), cancellation);

    public IEnumerable<ITool> Tools()
    {
        var size = $"{_store.Bytes / 1e9:0.0}";
        yield return new ConfirmedTool(new("brain.install", "baixar o cérebro local", Risk.Sensitive) { Hosts = ["github.com", "huggingface.co"] }, (c, _) =>
        {
            Prepared Done(bool ok, string pt, string en) => Prepared.Done(new(ok, c.Say(pt, en)));
            if (_store.Progress is { } p) return Task.FromResult(Done(true, $"Já estou baixando, {p * 100:0}%.", $"Already downloading, {p * 100:0}%."));
            if (_store.Installed) return Task.FromResult(Done(true, "Meu cérebro já está instalado.", "My brain is already installed."));
            if (!_store.HasRoom()) return Task.FromResult(Done(false, $"Não há espaço livre suficiente no disco. O cérebro ocupa {size.Replace('.', ',')} GB e o Windows precisa de folga.", $"There isn't enough free disk space. The brain takes {size} GB and Windows needs some room."));
            return Task.FromResult(Prepared.Ask(new(c.Say($"Para conversar sobre isso eu preciso do meu cérebro local. São {size.Replace('.', ',')} GB, de graça, e depois funciona sem internet. Baixo agora?", $"To talk about that I need my local brain. It's {size} GB, free, and works offline afterwards. Download it now?"), _ =>
            {
                _download = Task.Run(DownloadAsync);
                return Task.FromResult(new ToolResult(true, c.Say("Baixando. Pode continuar usando o computador; o andamento aparece na tela.", "Downloading. You can keep using the computer; progress is on screen.")));
            })));
        });
        yield return new ConfirmedTool(new("brain.remove", "apagar o cérebro local", Risk.Sensitive), (c, _) => Task.FromResult(
            _store.Progress is not null ? Prepared.Done(new(false, c.Say("Ele ainda está baixando.", "It's still downloading.")))
            : !_store.Installed ? Prepared.Done(new(true, c.Say("O cérebro não está instalado.", "The brain isn't installed.")))
            : Prepared.Ask(new(c.Say($"Apago o cérebro local e libero {size.Replace('.', ',')} GB?", $"Delete the local brain and free {size} GB?"), async ct =>
            {
                await _server.ReleaseAsync(ct); _store.Remove(); _offered = true;
                return new(true, c.Say("Apagado. Os comandos do computador continuam funcionando.", "Deleted. Computer commands still work."));
            }))));
    }

    private async Task DownloadAsync()
    {
        try
        {
            var work = _store.InstallAsync(_stop.Token);
            for (var shown = -1; !work.IsCompleted; await Task.WhenAny(work, Task.Delay(1000)))
                if ((int)((_store.Progress ?? 0) * 100) is var percent && percent != shown) Notice?.Invoke($"Baixando o cérebro: {shown = percent}%");
            await work; Notice?.Invoke("Cérebro baixado. Lendo as instruções pela primeira vez.");
            await _server.UseAsync(s => { s.PrepareAsync(_mind.Opening, _stop.Token).GetAwaiter().GetResult(); return 0; }, _stop.Token);
            Notice?.Invoke("Cérebro pronto. Pode me chamar.");
            await Task.Delay(8000, _stop.Token); Notice?.Invoke("");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log("Download do cérebro parou: " + e.Message); Notice?.Invoke(e.Message + " Diga \"baixa o cérebro\" para continuar."); }
    }

    public void Dispose() { _stop.Cancel(); try { _download?.Wait(3000); } catch (AggregateException) { } _server.Dispose(); _stop.Dispose(); }
}
