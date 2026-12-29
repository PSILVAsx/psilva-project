using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Meetings;
using Aura.Core.Tools;

namespace Aura.Core.Assistant;

public sealed record SessionOptions
{
    public TimeSpan FirstSilence { get; init; } = TimeSpan.FromSeconds(6);
    /// <summary>Depois de responder, continua ouvindo este tempo sem exigir o nome de novo.</summary>
    public TimeSpan FollowUpSilence { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan RetryAfterFailure { get; init; } = TimeSpan.FromSeconds(3);
    /// <summary>Fazendo uma ata, de quanto em quanto tempo o silêncio é contado.</summary>
    public TimeSpan MinutesSilence { get; init; } = TimeSpan.FromMinutes(1);
    /// <summary>Quem está montando uma frase em outra língua precisa de mais tempo.</summary>
    public TimeSpan PracticeSilence { get; init; } = TimeSpan.FromSeconds(20);
    /// <summary>Depois de um defeito, quanto a escuta precisa durar para valer como consertada.</summary>
    public TimeSpan Steady { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>
/// O ciclo da conversa: espera → nome → escuta → entende → executa → fala → escuta de novo ou espera.
/// Chamar "AURA" interrompe a fala dela; durante uma execução, "AURA, cancela" para a tarefa.
/// </summary>
public sealed class AuraSession(IEars ears, IVoice voice, IDisplay display, IIntentInterpreter interpreter, ToolExecutor executor, SessionOptions? options = null, IMind? mind = null, IAlerts? alerts = null)
{
    private readonly SessionOptions _options = options ?? new();
    private string? _last;                                        // para "repete"
    private Task<Panel?>? _shown;                                  // o painel dessa resposta, que pode ainda estar sendo escrito
    private bool _private; private long _privateUntil;             // e-mail, conversa ou agenda nesta resposta, e até quando o assunto pode voltar
    private ToolCall? _did;                                        // a única ação do pedido atual, para ela aprender com uma correção
    public AssistantState State { get; private set; } = AssistantState.Standby;

    public async Task RunAsync(CancellationToken cancellation)
    {
        string? failing = null;
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                if (failing is null) Enter(AssistantState.Standby);
                // Antes do microfone: um aviso toca mesmo que a escuta esteja com defeito.
                if (alerts?.Take() is { } alert) { await ConverseAsync(await AnnounceAsync(alert, cancellation), cancellation, announced: true); continue; }
                var waiting = WaitAsync(cancellation);
                // Com defeito, só volta ao normal na tela quando a escuta se firmar.
                if (failing is not null && await Task.WhenAny(waiting, Task.Delay(_options.Steady, cancellation)) != waiting) { failing = null; display.Send(new CaptionMessage("notice", "")); Enter(AssistantState.Standby); }
                if (await waiting is { } certain) await ConverseAsync(certain, cancellation);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                // Microfone desconectado, modelo ausente: mostra o motivo, espera e tenta de novo.
                // O mesmo defeito é avisado uma vez só: um apito a cada três segundos não ajuda ninguém.
                if (failing != e.Message)
                {
                    failing = e.Message; display.Send(new CaptionMessage("notice", e.Message));
                    try { voice.Play(Cue.Error); } catch (Exception) { /* sem saída de som não há o que tocar */ }
                }
                if (State != AssistantState.Error) Enter(AssistantState.Error);
                try { await Task.Delay(_options.RetryAfterFailure, cancellation); } catch (OperationCanceledException) { return; }
            }
        }
    }

    /// <param name="certain">false quando o nome só pareceu ter sido dito: escuta em silêncio e, se não vier um pedido conhecido, volta a esperar sem incomodar.</param>
    /// <param name="announced">Ela acabou de dar um aviso: ouve "adia dez minutos" sem exigir o nome nem tocar o som de chamada.</param>
    internal async Task ConverseAsync(bool certain, CancellationToken cancellation, bool announced = false)
    {
        void Wake() { certain = true; if (announced) { announced = false; return; } Enter(AssistantState.Activating); voice.Play(Cue.Wake); mind?.Woken(); }
        if (certain) Wake();
        var patience = _options.FirstSilence; var first = true; string? before = null; Utterance? next = null;
        while (true)
        {
            // Entre uma resposta e a próxima escuta, nunca por cima da pessoa.
            if (!first && next is null && alerts?.Take() is { } alert && await AnnounceAsync(alert, cancellation)) patience = _options.FirstSilence;
            first = false;
            Enter(AssistantState.Listening);
            var heard = next ?? await ears.ListenAsync(patience, cancellation); next = null;
            if (heard is null) return;
            if (IntentRouter.Normalize(heard.Text).Length == 0) { Wake(); continue; }      // só repetiu o nome
            // "Não, eu queria o mapa": quando o que ela queria é um comando conhecido, ele já serve.
            var meant = before is null ? null : Correction.In(heard.Text);
            var calls = meant is not null && interpreter.InterpretAll(meant, heard.Language) is { Count: > 0 } known && known.All(c => c.Sure) ? known : interpreter.InterpretAll(heard.Text, heard.Language);
            // Conversa de fundo com uma palavra parecida não a acorda; e, com o cérebro pronto, regra em dúvida cede a vez a ele.
            var sure = calls.All(c => c.Sure);
            if (!certain) { if (calls.Count == 0 || !sure) return; Wake(); }
            if (!sure && mind is { Ready: true }) calls = [];
            display.Send(new CaptionMessage("user", heard.Text));

            Enter(AssistantState.Thinking); _did = null; _private = false; var asked = before; before = heard.Text;
            var result = calls.Count > 0 ? await RunAsync((confirm, ct) => ActAsync(calls, heard, confirm, ct), heard.Language, AssistantState.Executing, cancellation)
                : mind is not null ? await RunAsync((confirm, ct) => ThinkAsync(mind, heard, confirm, ct), heard.Language, AssistantState.Thinking, cancellation)
                : new(false, Lang.Pick(heard.Language, "Isso eu ainda não sei fazer.", "I can't do that yet."));
            if (result is { AskMind: true } && mind is { Ready: true }) result = await RunAsync((confirm, ct) => ThinkAsync(mind, heard, confirm, ct), heard.Language, AssistantState.Thinking, cancellation);
            if (result is null) return;                           // o cérebro percebeu que a frase não era com ela
            // O cérebro pode voltar ao assunto do e-mail nas perguntas seguintes; uma ação comum, como mexer no volume, não.
            voice.Private = _private || (calls.Count == 0 || result.AskMind || result.Repeats) && Environment.TickCount64 < _privateUntil;
            if (result.Flow is { } flow)
            {
                var (told, stopped) = await TellAsync(flow, heard.Language, cancellation);
                mind?.Remember(heard.Text, told); if (told.Length > 0) (_last, _shown) = (told, flow.Panel); patience = stopped ? _options.FirstSilence : _options.FollowUpSilence; continue;
            }
            if (result.WithLast is { } use) result = await LastAsync(cancellation) is { } text ? use(text) : new(false, Lang.Pick(heard.Language, "Ainda não disse nada.", "I haven't said anything yet."));
            else if (result.Repeats) result = new(true, _last ?? Lang.Pick(heard.Language, "Ainda não disse nada.", "I haven't said anything yet."));
            else if (result.ForgetsTalk) { mind?.ForgetTalk(); _last = null; }
            else { mind?.Remember(heard.Text, result.Recall ?? (result.Speech.Length > 0 ? result.Speech : "Feito.")); if (result.Speech.Length > 0) (_last, _shown) = (result.Speech, Task.FromResult(result.Panel)); }
            if (result.Dictation is { } dictation)
            {
                await SpeakAsync(result.Speech, heard.Language, cancellation); result = await DictateAsync(dictation, heard.Language, cancellation); _last = result.Speech; mind?.Remember(heard.Text, result.Recall ?? result.Speech);
            }
            if (result.Practice is { } practice)
            {
                await SpeakAsync(result.Speech, heard.Language, cancellation); result = await PractiseAsync(practice, heard.Language, cancellation); _last = result.Speech; mind?.Remember(heard.Text, result.Recall ?? result.Speech);
            }

            if (result.Panel is not null) display.Send(new PanelMessage(result.Panel));
            if (result.Chime) voice.Play(Cue.Done);
            var interrupted = result.Speech.Length > 0 && await SpeakAsync(result.Speech, heard.Language, cancellation);
            if (result.EndsConversation && !interrupted) return;
            if (!interrupted && result.Ok && asked is not null && meant is not null && _did is { } did && Correction.Teaches(asked, meant, did.Tool)) next = await LearnAsync(asked, meant, heard.Language, cancellation);
            patience = interrupted ? _options.FirstSilence : _options.FollowUpSilence;
        }
    }

    /// <summary>Só aprende com um "sim": o que ela guarda é a pessoa quem decide.</summary>
    /// <returns>O que a pessoa disse, se em vez de responder ela já fez outro pedido.</returns>
    private async Task<Utterance?> LearnAsync(string said, string meant, string language, CancellationToken cancellation)
    {
        said = said.Trim().TrimEnd('.', '!', '?');
        var question = Lang.Pick(language, $"Quando você disser \"{said}\", faço sempre assim?", $"When you say \"{said}\", should I always do this?"); Ask(question, language); bool? told = null; Utterance? heard;
        try
        {
            await SpeakAsync(question, language, cancellation, AssistantState.Confirming);
            Enter(AssistantState.Confirming); heard = await ears.ListenAsync(_options.FirstSilence, cancellation); if (heard is null) return null;
            told = IntentRouter.YesOrNo(heard.Text);
        }
        finally { display.Send(new AskMessage(null, Answer: told)); }
        if (told is not { } yes) return heard;
        display.Send(new CaptionMessage("user", heard.Text)); if (!yes) return null;
        var learned = await executor.RunAsync(new("vocabulary.learn", new Dictionary<string, object> { ["phrase"] = said, ["meaning"] = meant }), language, (_, _) => Task.FromResult(false), cancellation);
        await SpeakAsync(learned.Ok ? Lang.Pick(language, "Aprendi.", "Learned.") : learned.Speech, language, cancellation); return null;
    }

    /// <summary>A última resposta como texto, para colar em outro lugar. Se a tela ainda está sendo escrita, espera um pouco.</summary>
    private async Task<string?> LastAsync(CancellationToken cancellation)
    {
        if (_last is not { } text) return null; Panel? panel = null;
        try { if (_shown is { } shown) panel = await shown.WaitAsync(TimeSpan.FromSeconds(20), cancellation); } catch (Exception e) when (e is not OperationCanceledException || !cancellation.IsCancellationRequested) { /* ficou só a fala */ }
        var rows = (panel?.Rows() ?? []).Select(r => $"- {string.Join(": ", new[] { r.Label, r.Value, r.Detail }.Where(x => !string.IsNullOrWhiteSpace(x)))}").ToArray();
        return rows.Length == 0 ? text : $"{text}\n\n{string.Join("\n", rows)}";
    }

    /// <summary>Anota a conversa até mandarem encerrar. Nada do que é dito aqui vira pedido. Vinte minutos de silêncio encerram sozinhos.</summary>
    private async Task<ToolResult> DictateAsync(IDictation dictation, string language, CancellationToken cancellation)
    {
        display.Send(new PanelMessage(dictation.Panel(language))); Enter(AssistantState.Listening);
        for (var quiet = 0; quiet < 20; )
        {
            Utterance? heard;
            // Microfone que cai no meio da reunião costuma voltar. Se não voltar, a ata é encerrada com o que já tem.
            try { heard = await ears.TakeDownAsync(_options.MinutesSilence, cancellation); }
            catch (Exception e) when (e is not OperationCanceledException) { heard = null; await Task.Delay(_options.MinutesSilence < TimeSpan.FromSeconds(3) ? _options.MinutesSilence : TimeSpan.FromSeconds(3), cancellation); }
            // Um lembrete no meio da reunião aparece na tela e no aviso do Windows, sem falar por cima de ninguém.
            if (alerts?.Take() is { Panel: { } reminder }) display.Send(new PanelMessage(reminder));
            if (heard is null) { quiet++; continue; }
            quiet = 0; var over = MinutesTools.Ends(heard.Text, out var before); dictation.Add(over ? before : heard.Text, heard.Language);
            if (over) break; display.Send(new PanelMessage(dictation.Panel(language)));
        }
        try { await SpeakAsync(Lang.Pick(language, "Encerrando a ata. Um instante.", "Ending the minutes. One moment."), language, cancellation); } catch (Exception e) when (e is not OperationCanceledException) { /* a ata vale mais que o aviso */ }
        return await RunAsync(async (_, ct) => await dictation.FinishAsync(language, ct), language, AssistantState.Thinking, cancellation) ?? new(false, "");
    }

    /// <summary>Conversa em inglês até mandarem encerrar. Nada do que é dito aqui vira ação. Dois silêncios seguidos encerram: a pessoa saiu.</summary>
    private async Task<ToolResult> PractiseAsync(Learning.IPractice practice, string language, CancellationToken cancellation)
    {
        try
        {
            Utterance? heard = null; var quiet = 0;
            while (true)
            {
                if (quiet == 0)
                {
                    // "Aura, cancela" no meio encerra o treino, como em qualquer outro trabalho dela.
                    var turn = await RunAsync(async (_, ct) => await practice.AnswerAsync(heard, ct), Lang.English, AssistantState.Thinking, cancellation); if (turn is null or { Ok: false, Panel: null }) break;
                    if (turn.Panel is { } board) display.Send(new PanelMessage(board)); await SpeakAsync(turn.Speech, Lang.English, cancellation);
                }
                if (alerts?.Take() is { Panel: { } reminder }) display.Send(new PanelMessage(reminder));
                ears.Expect(Lang.English); Enter(AssistantState.Listening); var next = await ears.ListenAsync(_options.PracticeSilence, cancellation);
                if (next is null) { if (++quiet == 2) break; await SpeakAsync("Take your time. Whenever you're ready.", Lang.English, cancellation); continue; }
                if (IntentRouter.Normalize(next.Text).Length == 0) { quiet = 0; continue; }
                display.Send(new CaptionMessage("user", next.Text)); if (Learning.PracticeTools.Ends(next.Text)) break;
                (heard, quiet) = (next, 0);
            }
        }
        finally { ears.Expect(language); }
        return practice.Finish(language);
    }

    /// <summary>Espera o nome ou a hora de um aviso. Nulo: chegou a hora.</summary>
    private async Task<bool?> WaitAsync(CancellationToken cancellation)
    {
        if (alerts is null) return await ears.WaitForWakeWordAsync(cancellation);
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(cancellation); using var timing = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var wake = ears.WaitForWakeWordAsync(listening.Token); var due = alerts.DueAsync(timing.Token);
        if (await Task.WhenAny(wake, due) == wake) { await StopAsync(timing, due); return await wake; }
        await StopAsync(listening, wake); await due; return null;
    }

    /// <returns>true se a pessoa interrompeu chamando o nome dela.</returns>
    private async Task<bool> AnnounceAsync(Alert alert, CancellationToken cancellation)
    {
        Enter(AssistantState.Activating); if (alert.Panel is not null) display.Send(new PanelMessage(alert.Panel));
        try { voice.Play(Cue.Warning); } catch (Exception) { /* sem som, ainda há a tela e o aviso do Windows */ }
        return await SpeakAsync(alert.Speech, alert.Language, cancellation);
    }

    /// <summary>Uma ação, ou várias em ordem. Para na primeira que falhar e conta o que já fez.</summary>
    private async Task<ToolResult?> ActAsync(IReadOnlyList<ToolCall> calls, Utterance heard, Func<Proposal, CancellationToken, Task<bool>> confirm, CancellationToken cancellation)
    {
        var result = await DoAsync(calls[0] with { Said = heard.Text }, heard.Language, confirm, cancellation);
        _did = calls.Count == 1 ? calls[0] : null;
        if (calls.Count == 1)
        {
            if (result.Reading is not null) return await StudyAsync(result, heard, cancellation);
            if (result is not { Ok: true, Notes: { } notes } || mind is null) return result;
            if (result.Panel is { } source) display.Send(new PanelMessage(source));                 // a fonte aparece enquanto ela lê
            Enter(AssistantState.Thinking); return await mind.AnswerAsync(heard, notes, result.NotesFrom, cancellation) ?? result;
        }
        var speech = new List<string>(); var chime = false; var ends = false; var forgets = false;
        for (var i = 0; ; )
        {
            // Ler e explicar leva a resposta inteira: no fim da lista ela explica, no meio só mostra o que abriu.
            if (result.Reading is not null && i == calls.Count - 1) return await StudyAsync(result, heard, cancellation);
            if (result.Speech.Length > 0 && result.Reading is null) speech.Add(result.Speech);
            if (result.Panel is { } panel) display.Send(new PanelMessage(panel));
            chime |= result.Chime; ends |= result.EndsConversation; forgets |= result.ForgetsTalk;
            if (!result.Ok || ++i == calls.Count) break;
            result = await DoAsync(calls[i] with { Said = heard.Text }, heard.Language, confirm, cancellation);
        }
        return new(result.Ok, string.Join(" ", speech)) { Chime = chime && speech.Count == 0, EndsConversation = ends, ForgetsTalk = forgets };
    }

    private async Task<ToolResult> StudyAsync(ToolResult read, Utterance heard, CancellationToken cancellation)
    {
        if (read.Panel is { } source) display.Send(new PanelMessage(source));
        if (mind is null) return read;
        Enter(AssistantState.Thinking); return await mind.StudyAsync(heard, read.Reading!, cancellation) ?? read;
    }

    private async Task<ToolResult> DoAsync(ToolCall call, string language, Func<Proposal, CancellationToken, Task<bool>> confirm, CancellationToken cancellation)
    {
        var result = await executor.RunAsync(call, language, confirm, cancellation); if (result.Private) (_private, _privateUntil) = (true, Environment.TickCount64 + (long)TimeSpan.FromMinutes(30).TotalMilliseconds); return result;
    }

    /// <summary>O cérebro decide; ferramenta escolhida por ele passa pela mesma porta, com as mesmas perguntas.</summary>
    private async Task<ToolResult?> ThinkAsync(IMind mind, Utterance heard, Func<Proposal, CancellationToken, Task<bool>> confirm, CancellationToken cancellation)
    {
        var notice = Task.CompletedTask;
        var thought = await mind.ThinkAsync(heard, text => notice = After(notice, text), cancellation);
        if (thought.Look.Count > 0) return await LookAsync(mind, thought.Look, heard, notice, cancellation);
        await notice;                                             // não fala a resposta por cima do aviso
        if (thought.Call is not { } call) return thought.Answer;
        Enter(AssistantState.Executing);
        return await ActAsync([call, .. thought.Then], heard, confirm, cancellation);

        async Task After(Task before, string text)
        {
            await before;
            try { await voice.SpeakAsync(text, heard.Language, _ => { }, cancellation); } catch (Exception e) when (e is not OperationCanceledException) { display.Send(new CaptionMessage("notice", text)); }
        }
    }

    /// <summary>Consulta tudo ao mesmo tempo, segue as pistas que os números derem, mostra de onde veio e deixa o cérebro concluir. Uma consulta que falha não impede as outras.</summary>
    private async Task<ToolResult?> LookAsync(IMind mind, IReadOnlyList<ToolCall> looks, Utterance heard, Task notice, CancellationToken cancellation)
    {
        // Quem só consulta nunca pergunta nada; se perguntar, a resposta é não.
        Task<ToolResult[]> Read(IEnumerable<ToolCall> calls) => Task.WhenAll(calls.Select(l => Finding.Sources.Contains(l.Tool) ? DoAsync(l with { Said = heard.Text }, heard.Language, (_, _) => Task.FromResult(false), cancellation) : Task.FromResult(new ToolResult(false, ""))));
        var results = await Read(looks);
        ToolCall[] leads = [.. results.SelectMany(r => r.Leads).DistinctBy(l => l.Tool).Where(l => looks.All(x => x.Tool != l.Tool)).Take(2).Select(l => l with { Origin = CallOrigin.LanguageModel })];
        if (leads.Length > 0) { results = [.. results, .. await Read(leads)]; looks = [.. looks, .. leads]; }
        await notice; foreach (var r in results) if (r is { Ok: true, Panel: { } panel }) display.Send(new PanelMessage(panel));
        Enter(AssistantState.Thinking);
        return await mind.ConcludeAsync(heard, [.. looks.Zip(results, (l, r) => Finding.Of(l.Tool, r, 3000 / looks.Count))], cancellation)
            ?? new(results.Any(r => r.Ok), string.Join(" ", results.Select(r => r.Speech).Where(s => s.Length > 0)));
    }

    /// <summary>Faz um trabalho ouvindo o nome dela ao mesmo tempo, para "Aura, cancela" funcionar.</summary>
    private async Task<ToolResult?> RunAsync(Func<Func<Proposal, CancellationToken, Task<bool>>, CancellationToken, Task<ToolResult?>> start, string language, AssistantState busy, CancellationToken cancellation)
    {
        Enter(busy);
        using var task = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        // Só um ouve por vez: ou se espera um "Aura, cancela", ou se ouve a resposta de uma confirmação.
        using var microphone = new SemaphoreSlim(1, 1);
        var gate = new Lock(); CancellationTokenSource? waiting = null; var confirming = false;
        var work = start(async (proposal, ct) =>
        {
            lock (gate) { confirming = true; waiting?.Cancel(); }
            await microphone.WaitAsync(ct);
            try { return await ConfirmAsync(proposal, language, ct); }
            finally { lock (gate) confirming = false; microphone.Release(); Enter(busy = AssistantState.Executing); }
        }, task.Token);

        // Tarefas rápidas terminam antes de valer a pena abrir a escuta de interrupção.
        await Task.WhenAny(work, Task.Delay(700, cancellation));
        while (!work.IsCompleted)
        {
            await microphone.WaitAsync(cancellation);
            using var listening = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            try
            {
                bool asking; lock (gate) { asking = confirming; waiting = listening; }
                if (!asking)
                {
                    var wake = CalledAsync(false, listening.Token);
                    if (await Task.WhenAny(work, wake) == work) { await StopAsync(listening, wake); break; }
                    try { await wake; }
                    catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { continue; }      // chegou uma pergunta
                    Enter(AssistantState.Listening);
                    var heard = await ears.ListenAsync(_options.FirstSilence, cancellation);
                    if (heard is not null && interpreter.Interpret(heard.Text, heard.Language)?.Tool == "session.end") { await task.CancelAsync(); break; }
                    Enter(busy);
                }
            }
            finally { lock (gate) waiting = null; microphone.Release(); }
            await Task.WhenAny(work, Task.Delay(50, cancellation));
        }
        try { return await work; }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { return new(false, Lang.Pick(language, "Cancelado.", "Cancelled.")); }
    }

    private async Task<bool> ConfirmAsync(Proposal proposal, string language, CancellationToken cancellation)
    {
        if (proposal.Panel is not null) display.Send(new PanelMessage(proposal.Panel));
        Ask(proposal.Question, language); voice.Play(Cue.Warning); bool? told = null;
        try { told = await AnswerAsync(proposal, language, cancellation); }
        finally
        {
            display.Send(new AskMessage(null, Answer: told));
            // Respondida, a pergunta sai da tela: "Confirmar instalação" depois de um não parecia que ainda ia acontecer.
            if (proposal.Panel is not null) display.Send(new RemovePanelMessage(proposal.Panel.Id));
        }
        if (told == true && proposal.Started is { } started) await SpeakAsync(started, language, cancellation);
        return told == true;
    }

    private void Ask(string question, string language) => display.Send(new AskMessage(question, Lang.Pick(language, "sim", "yes"), Lang.Pick(language, "não", "no")));

    /// <returns>Nulo: silêncio, ou nada que fosse sim ou não. Nunca autoriza.</returns>
    private async Task<bool?> AnswerAsync(Proposal proposal, string language, CancellationToken cancellation)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await SpeakAsync(attempt == 0 ? proposal.Question : Lang.Pick(language, "Preciso de um sim ou um não.", "I need a yes or a no."), language, cancellation, AssistantState.Confirming);
            Enter(AssistantState.Confirming);
            var heard = await ears.ListenAsync(_options.FirstSilence, cancellation);
            if (heard is null) return null;                       // silêncio nunca autoriza
            display.Send(new CaptionMessage("user", heard.Text));
            if (IntentRouter.YesOrNo(heard.Text) is { } answer) return answer;
        }
        return null;
    }

    /// <returns>true se a pessoa chamou o nome dela e interrompeu a fala.</returns>
    private async Task<bool> SpeakAsync(string text, string language, CancellationToken cancellation, AssistantState state = AssistantState.Speaking)
    {
        Enter(state);
        using var speaking = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using var listening = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var speech = TalkAsync(speaking.Token);
        var wake = CalledAsync(true, listening.Token);
        var first = await Task.WhenAny(speech, wake);
        if (first == speech)
        {
            await StopAsync(listening, wake);
            // Sem saída de som, a resposta ainda pode ser lida.
            try { await speech; } catch (Exception e) when (e is not OperationCanceledException) { display.Send(new CaptionMessage("notice", $"{text} ({e.Message})")); }
            return false;
        }
        await StopAsync(speaking, speech);
        await wake;
        return true;

        async Task TalkAsync(CancellationToken ct) => await voice.SpeakAsync(text, language, length => display.Send(new CaptionMessage("aura", text, (int)length.TotalMilliseconds)), ct);
    }

    /// <summary>Fala conforme a resposta chega. O painel aparece quando ficar pronto, sem prender a conversa.</summary>
    private async Task<(string Told, bool Interrupted)> TellAsync(ISpeechFlow flow, string language, CancellationToken cancellation)
    {
        var told = ""; _ = ShowAsync(); using var ahead = CancellationTokenSource.CreateLinkedTokenSource(cancellation); var next = flow.NextAsync(cancellation);
        try
        {
            while (true)
            {
                if (!next.IsCompleted)
                {
                    using var listening = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    var wake = CalledAsync(false, listening.Token);
                    if (await Task.WhenAny(next, wake) == next) await StopAsync(listening, wake);
                    else { await wake; flow.Cancel(); return (told, true); }
                }
                if (await next is not { } text) return (told, false);
                told = told.Length == 0 ? text : told + " " + text;
                next = AheadAsync();                              // a frase seguinte vira som durante esta: sem buraco entre as duas
                if (await SpeakAsync(text, language, cancellation)) { flow.Cancel(); return (told, true); }
            }
        }
        catch { flow.Cancel(); throw; }
        finally { ahead.Cancel(); }

        async Task<string?> AheadAsync()
        {
            var text = await flow.NextAsync(ahead.Token); if (text is not null) voice.Prepare(text, language, ahead.Token);
            return text;
        }

        async Task ShowAsync()
        {
            try { if (await flow.Panel is { } panel) display.Send(new PanelMessage(panel)); }
            catch (Exception) { /* interrompida: não há painel para mostrar */ }
        }
    }

    /// <summary>
    /// Espera o nome dela enquanto ela trabalha ou fala. Um "talvez" não interrompe, e um microfone com defeito também não:
    /// ela termina o que está fazendo, e o defeito é avisado na volta à espera.
    /// </summary>
    private async Task CalledAsync(bool speaking, CancellationToken cancellation)
    {
        try { while (!await (speaking ? ears.WaitForInterruptionAsync(cancellation) : ears.WaitForWakeWordAsync(cancellation))) { } }
        catch (Exception e) when (e is not OperationCanceledException) { await Task.Delay(Timeout.Infinite, cancellation); }
    }

    private static async Task StopAsync(CancellationTokenSource source, Task task)
    {
        await source.CancelAsync();
        try { await task; } catch (OperationCanceledException) { }
    }

    private void Enter(AssistantState state) { State = state; display.Send(new StateMessage(state)); }
}
