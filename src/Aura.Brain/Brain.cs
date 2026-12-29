using Aura.Core.Learning;
using Aura.Core.Meetings;
using System.Diagnostics;
using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Diagrams;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Brain;

/// <summary>
/// O cérebro completo: instala se a pessoa quiser, abre só quando precisa e fecha depois de um tempo parado.
/// Em espera ele não existe na memória.
/// </summary>
public sealed class LocalBrain : IMind, IMinutesWriter, ICoach, Aura.Core.Mail.ILetterWriter, IDrafter, ILanguageModel, IDisposable
{
    private readonly BrainStore _store; private readonly OnDemand<LlamaServer> _server; private readonly LocalMind _mind; private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new(); private Task? _download; private bool _offered; private volatile int _layers; private readonly Action<int>? _keepLayers; private readonly TimeProvider _clock; private DateTimeOffset _lastUse; private readonly Timer? _watch; private bool _full; private readonly Switchboard? _outside; private readonly Action? _manage;
    /// <summary>Avisa na tela o andamento do download. Vazio limpa.</summary>
    public Action<string>? Notice { get; set; }

    public LocalBrain(BrainStore store, Func<IEnumerable<ToolDefinition>> tools, TimeProvider clock, TimeSpan idle, int threads, int gpuLayers, Action<string> log, Action<Process>? adopt = null, Func<string, string>? knowledge = null, Action<int>? keepLayers = null, Func<FullScreen>? screen = null, Func<Diagram?>? onScreen = null, Switchboard? outside = null, Action? manage = null)
    {
        (_outside, _manage) = (outside, manage);
        (_store, _log, _layers, _keepLayers, _clock) = (store, log, gpuLayers, keepLayers, clock); _mind = new(this, tools, clock, knowledge, onScreen, outside);
        _server = new(() => { var watch = Stopwatch.StartNew(); var now = screen?.Invoke() ?? FullScreen.None; var free = _layers < 0 && now != FullScreen.Game ? Graphics.FreeMegabytes(store.ProgramPath) : null; var plan = Graphics.Plan(_layers, now, free); var s = WithOrWithoutGpu(plan, layers => LlamaServer.Start(store.ProgramPath, store.ModelPath, threads, layers, TimeSpan.FromMinutes(2), adopt), log); log($"Cérebro aberto em {watch.Elapsed.TotalSeconds:0.0} s, {s.Layers} camadas na placa{(free is null ? "" : $", {free} MB livres antes")}"); return s; }, idle) { Rest = () => Stays(idle, _clock.GetUtcNow() - _lastUse) }; _screen = screen;
        if (screen is not null) _watch = new(_ => StepAside(screen()), null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
    }

    /// <summary>Placa ocupada por um jogo ou sem driver: abre de novo com menos na placa e, por fim, só com o processador.</summary>
    internal static T WithOrWithoutGpu<T>(int layers, Func<int, T> open, Action<string> log)
    {
        try { return open(layers); }
        catch (Exception e) when (layers > 0 && e is (InvalidOperationException or TimeoutException))
        { log($"Cérebro não abriu com {layers} camadas na placa de vídeo: " + e.Message); return WithOrWithoutGpu(layers > LlamaServer.SharedLayers ? LlamaServer.SharedLayers : 0, open, log); }
    }

    public bool Loaded => _server.IsLoaded;
    public void Remember(string said, string answered) => _mind.Remember(said, answered);
    public void ForgetTalk() => _mind.ForgetTalk();

    /// <summary>Um jogo abriu: devolve a placa na hora. Só na entrada em tela cheia, para um vídeo não fechar o cérebro a cada resposta.</summary>
    internal void StepAside(FullScreen now)
    {
        var entered = now != FullScreen.None && !_full; _full = now != FullScreen.None;
        if (!entered || _layers >= 0 || !Loaded) return;
        _mind.Hush(); _ = _server.ReleaseAsync(CancellationToken.None); _log("Tela cheia: cérebro fora da memória.");
    }

    /// <summary>Aberto só porque ouviu o nome, e não usado, sai em até um minuto; no meio de uma conversa, fica o tempo combinado.</summary>
    internal static TimeSpan Stays(TimeSpan idle, TimeSpan sinceUse) => sinceUse <= Recent || idle < Unused ? idle : Unused;
    /// <summary>Ao ouvir o nome, já abre o cérebro, enquanto a pessoa ainda fala. Com algo em tela cheia, só se ela pensou há pouco: "volume em quarenta" não atrapalha o jogo.</summary>
    internal static bool Opens(FullScreen now, TimeSpan sinceUse) => now == FullScreen.None || sinceUse <= Recent;
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(10), Unused = TimeSpan.FromMinutes(1); private readonly Func<FullScreen>? _screen;

    bool IMind.Ready => _store.Installed && _store.Progress is null;

    public void Woken()
    {
        if (Loaded || !_store.Installed || _store.Progress is not null || !Opens(_screen?.Invoke() ?? FullScreen.None, _clock.GetUtcNow() - _lastUse)) return;
        _ = Task.Run(async () => { try { await Ready(); } catch (Exception e) { _log("Cérebro não abriu antes da hora: " + e.Message); } });
    }

    private Task<int> Ready() => _server.UseAsync(s => { s.PrepareAsync(_mind.Opening, _stop.Token).GetAwaiter().GetResult(); return s.Layers; }, _stop.Token);

    /// <summary>Fecha, abre de novo, mede a escrita e lê as instruções: o cérebro termina pronto para uso.</summary>
    public async Task<(int Layers, double Speed)> MeasureAsync(CancellationToken cancellation)
    {
        _mind.Hush(); await _server.ReleaseAsync(cancellation); _lastUse = _clock.GetUtcNow();
        var measured = await _server.UseAsync(s => (s.Layers, s.MeasureAsync(cancellation).GetAwaiter().GetResult()), cancellation); await Ready(); return measured;
    }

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
        _lastUse = _clock.GetUtcNow();
        try { return await _mind.ThinkAsync(heard, notice, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception)
        { _log("Cérebro falhou: " + e.Message); return Thought.Say(new(false, Say("Meu cérebro local não respondeu. O detalhe está no registro.", "My local brain didn't respond. The detail is in the log."))); }
    }

    public async Task<ToolResult?> AnswerAsync(Utterance heard, string notes, string? from, CancellationToken cancellation)
    {
        if (!_store.Installed || _store.Progress is not null) return null;
        _lastUse = _clock.GetUtcNow();
        try { return await _mind.AnswerAsync(heard, notes, from, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception) { _log("Cérebro falhou ao ler a consulta: " + e.Message); return null; }
    }

    public async Task<ToolResult?> ConcludeAsync(Utterance heard, IReadOnlyList<Finding> findings, CancellationToken cancellation)
    {
        _lastUse = _clock.GetUtcNow();
        try { return await _mind.ConcludeAsync(heard, findings, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception) { _log("Cérebro falhou ao concluir: " + e.Message); return null; }
    }

    public async Task<ToolResult?> StudyAsync(Utterance heard, Aura.Core.Documents.Reading reading, CancellationToken cancellation)
    {
        if (!_store.Installed || _store.Progress is not null) return null;
        _lastUse = _clock.GetUtcNow();
        try { return await _mind.StudyAsync(heard, reading, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception) { _log("Cérebro falhou ao ler o documento: " + e.Message); return new(false, Lang.Pick(heard.Language, "Achei o documento, mas meu cérebro local não respondeu. O detalhe está no registro.", "I found the document, but my local brain didn't respond. The detail is in the log.")); }
    }

    public async Task<MinutesNotes?> DigestAsync(string transcript, string language, CancellationToken cancellation)
    {
        if (!_store.Installed || _store.Progress is not null) return null;
        _lastUse = _clock.GetUtcNow(); _mind.Hush();
        try { return await new Scribe(this).DigestAsync(transcript, language, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception) { _log("Cérebro falhou ao resumir a ata: " + e.Message); return null; }
    }

    public async Task<Coaching?> CoachAsync(Lesson lesson, IReadOnlyList<Exchange> before, Utterance? heard, CancellationToken cancellation)
    {
        if (!_store.Installed || _store.Progress is not null) return null;
        _lastUse = _clock.GetUtcNow(); _mind.Hush();
        try { return await new Coach(this).CoachAsync(lesson, before, heard, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception) { _log("Cérebro falhou no treino de inglês: " + e.Message); return null; }
    }

    public async Task<Aura.Core.Mail.Letter?> WriteAsync(Aura.Core.Mail.LetterOrder order, CancellationToken cancellation)
    {
        if (!_store.Installed || _store.Progress is not null) return null;
        _lastUse = _clock.GetUtcNow();
        try { return await new LetterWriter(this).WriteAsync(order, _mind.Lately(), cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception) { _log("Cérebro falhou ao escrever o e-mail: " + e.Message); return null; }
    }

    public ToolResult? Unavailable(string language) =>
        _store.Progress is { } done ? new(false, Lang.Pick(language, $"Meu cérebro ainda está baixando, {done * 100:0}%. Quando terminar, eu desenho.", $"My brain is still downloading, {done * 100:0}%. I'll draw when it's done."))
        : _store.Installed ? null : new(false, Lang.Pick(language, "Para desenhar eu preciso do meu cérebro local. Diga: baixa o cérebro.", "To draw I need my local brain. Say: download the brain."));

    public async Task<Draft> DraftAsync(DraftOrder order, Action<Diagram> partial, CancellationToken cancellation)
    {
        _lastUse = _clock.GetUtcNow();
        try { return await _mind.DraftAsync(order, partial, cancellation); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException or IOException or System.ComponentModel.Win32Exception)
        { _log("Cérebro falhou ao desenhar: " + e.Message); return new(null, Lang.Pick(order.Heard.Language, "Meu cérebro local não respondeu. O detalhe está no registro.", "My local brain didn't respond. The detail is in the log.")); }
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
            if (_store is { Installed: true, Outdated: false }) return Task.FromResult(Done(true, "Meu cérebro já está instalado.", "My brain is already installed."));
            if (!_store.HasRoom()) return Task.FromResult(Done(false, $"Não há espaço livre suficiente no disco. O cérebro ocupa {size.Replace('.', ',')} GB e o Windows precisa de folga.", $"There isn't enough free disk space. The brain takes {size} GB and Windows needs some room."));
            var saved = $"{_store.Savings / 1e9:0.0}";
            return Task.FromResult(Prepared.Ask(new(_store.Outdated ? c.Say($"Há uma versão mais leve do meu cérebro. Baixo {size.Replace('.', ',')} GB, apago a antiga e sobram {saved.Replace('.', ',')} GB a mais no disco. Troco agora?", $"There's a lighter version of my brain. I'd download {size} GB, delete the old one and free {saved} GB. Switch now?") : c.Say($"Para conversar sobre isso eu preciso do meu cérebro local. São {size.Replace('.', ',')} GB, de graça, e depois funciona sem internet. Baixo agora?", $"To talk about that I need my local brain. It's {size} GB, free, and works offline afterwards. Download it now?"), _ =>
            {
                _download = Task.Run(DownloadAsync);
                return Task.FromResult(new ToolResult(true, c.Say("Baixando. Pode continuar usando o computador; o andamento aparece na tela.", "Downloading. You can keep using the computer; progress is on screen.")));
            })));
        });
        if (_manage is { } manage) yield return new DelegateTool(new("brain.providers", "abrir a janela dos provedores de IA da internet", Risk.Reversible), c => { manage(); return new(true, c.Say("Abri os provedores de inteligência.", "I opened the AI providers.")); });
        if (_outside is { } outside) yield return new DelegateTool(new("brain.usage", "mostrar consumo, velocidade e erros dos provedores de IA da internet", Risk.ReadOnly), c => Report(c, outside));
        yield return new DelegateTool(new("brain.mode", "trocar entre o modo automático, o rápido e o leve do cérebro", Risk.Reversible)
        { Parameters = [new("mode", "o modo") { Required = true, Allowed = ["auto", "fast", "light"] }], Timeout = TimeSpan.FromMinutes(4) }, async (c, ct) =>
        {
            if (!_store.Installed) return new(false, c.Say("Meu cérebro ainda não está instalado. Diga: baixa o cérebro.", "My brain isn't installed yet. Say: download the brain."));
            var mode = c.Text("mode"); var fast = mode == "fast"; _layers = fast ? LlamaServer.AllLayers : mode == "light" ? LlamaServer.SharedLayers : Graphics.Automatic; _keepLayers?.Invoke(_layers);
            var (layers, speed) = await MeasureAsync(ct);
            var (pt, en) = mode switch { "fast" => ("rápido", "Fast"), "light" => ("leve", "Light"), _ => ("automático", "Automatic") };
            _log($"Modo {pt}: {layers} camadas na placa, {speed:0.0} palavras por segundo");
            var pace = speed >= 10 ? $"{speed:0}" : $"{speed:0.0}"; var ptPace = pace.Replace('.', ',');
            return fast && layers < LlamaServer.AllLayers
                ? new(true, c.Say($"Não coube tudo na placa de vídeo agora. Fiquei com o que deu: {ptPace} palavras por segundo. Feche jogos ou programas pesados e peça de novo.", $"It didn't all fit on the graphics card right now. I'm at {pace} words per second. Close games or heavy apps and ask again."))
                : new(true, c.Say($"Modo {pt} ligado. Estou escrevendo {ptPace} palavras por segundo.", $"{en} mode on. I'm writing {pace} words per second."));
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

    private static ToolResult Report(ToolContext c, Switchboard outside)
    {
        var all = outside.Status();
        var on = all.Where(s => s.State is not (ProviderState.Off or ProviderState.NoKey)).ToArray();
        if (on.Length == 0) return new(true, c.Say("Nenhum provedor da internet está ligado. Quem responde tudo é o cérebro local.", "No internet provider is on. The local brain answers everything."));
        var (asked, answered, ready) = (on.Sum(s => s.Today.Asked), on.Sum(s => s.Today.Answered), on.Count(s => s.State == ProviderState.Ready)); var said = c.Say($"{ready} de {on.Length} prontos. Hoje, {asked} pedidos e {answered} respostas.", $"{ready} of {on.Length} ready. Today, {asked} requests and {answered} answers.");
        if (all.SelectMany(s => outside.Organizations(s.Provider)).FirstOrDefault(o => o.Full >= OrganizationStatus.Near) is { } near) said += c.Say($" Já usei {Math.Min(100, near.Full!.Value * 100):0} por cento do limite do dia em um modelo.", $" I have used {Math.Min(100, near.Full!.Value * 100):0} percent of the daily limit on one model.");
        return new(true, said) { Panel = new("providers", c.Say("Provedores de IA", "AI providers"), [new RowsBlock([.. on.Select(s => new Row(s.Provider.Name, null, $"{s.Describe()}; {s.Today.Asked} pedidos, {s.Today.Answered} respostas, {s.Today.Latency:0.0} s em média, {s.Today.Limited} limites, {s.Today.Failed} erros, {s.Today.TokensIn + s.Today.TokensOut} tokens"))])]) };
    }

    private async Task DownloadAsync()
    {
        try
        {
            var work = _store.InstallAsync(_stop.Token);
            for (var shown = -1; !work.IsCompleted; await Task.WhenAny(work, Task.Delay(1000)))
                if ((int)((_store.Progress ?? 0) * 100) is var percent && percent != shown) Notice?.Invoke($"Baixando o cérebro: {shown = percent}%");
            await work; await _server.ReleaseAsync(_stop.Token); if (_store.Tidy() is > 0 and var freed) _log($"Espaço liberado: {freed / 1_000_000} MB");
            Notice?.Invoke("Cérebro baixado. Lendo as instruções pela primeira vez.");
            await Ready();
            Notice?.Invoke("Cérebro pronto. Pode me chamar.");
            await Task.Delay(8000, _stop.Token); Notice?.Invoke("");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log("Download do cérebro parou: " + e.Message); Notice?.Invoke(e.Message + " Diga \"baixa o cérebro\" para continuar."); }
    }

    public void Dispose() { _stop.Cancel(); _watch?.Dispose(); try { _download?.Wait(3000); } catch (AggregateException) { } _server.Dispose(); _stop.Dispose(); }
}
