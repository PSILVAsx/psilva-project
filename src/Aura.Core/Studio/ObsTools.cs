using System.Text.Json.Nodes;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Studio;

/// <summary>A senha que o próprio OBS mostra em Ferramentas, Configurações do servidor WebSocket.</summary>
public sealed record ObsKey(string Password, int Port)
{
    public static ObsKey Of(string password, string port) => password.Trim() is { Length: >= 6 and <= 200 } p && !p.Any(char.IsWhiteSpace) && int.TryParse(port.Trim().Length == 0 ? "4455" : port.Trim(), out var n) && n is > 1023 and < 65536 ? new(p, n) : throw new FormatException("Copie a senha que o OBS mostra. A porta normal é 4455.");
}

/// <summary>
/// Configura e usa o OBS por voz, pelo controle remoto oficial dele: nada de mexer no cursor. A configuração vai para um perfil e uma coleção de cenas
/// novos, chamados AURA; o que a pessoa já tinha fica intacto, e "volta o meu OBS" desfaz.
/// </summary>
public sealed class ObsTools(Func<ObsKey?> key, Func<ObsKey, CancellationToken, Task<IObs>> open, Action connect, Func<CancellationToken, Task<bool>> launch, Func<CancellationToken, Task<string?>> card, TimeSpan? patience = null, Action<string>? discard = null)
{
    internal const string Ours = "AURA"; private const string Game = "Jogo", Screen = "Tela", Mic = "AURA microfone", Desk = "AURA som do PC";
    /// <summary>Sem ligação, o cérebro só vê as duas que abrem a janela: menos opções, resposta mais rápida e certeira.</summary>
    public bool Offered(ToolDefinition d) => !d.Name.StartsWith("obs.", StringComparison.Ordinal) || d.Name is "obs.connect" or "obs.setup" || key() is not null;
    private sealed class HaltException(ToolResult answer) : Exception { public ToolResult Answer => answer; }

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("obs.connect", "conectar a Aura ao OBS Studio, na primeira vez", Risk.Reversible), c => { connect(); return new(true, c.Say("Abri a janela para conectar o OBS. Os passos estão nela.", "I opened the window to connect OBS. The steps are there.")); });
        yield return new DelegateTool(new("obs.setup", "configurar o OBS Studio inteiro, para gravar ou transmitir: qualidade, resolução, codificador, cenas de jogo e tela, câmera e microfone limpo", Risk.Reversible)
        {
            Parameters = [new("purpose", "live é transmitir ao vivo; record é gravar vídeo; both quando ela não diz ou quer os dois") { Required = true, Allowed = ["live", "record", "both"] }, new("platform", "onde vai transmitir, só se a pessoa disser") { Allowed = ["twitch", "youtube", "other"] }, new("quality", "light quando o que importa é não perder FPS no jogo; best quando o que importa é a imagem; balanced quando quer os dois ou não diz") { Allowed = ["light", "balanced", "best"] },
                new("height", "resolução pedida: 720, 1080, 1440 ou 2160", ParameterKind.Number) { Min = 480, Max = 2160 }, new("fps", "quadros por segundo pedidos", ParameterKind.Number) { Min = 24, Max = 120 }, new("upload", "internet de envio em mega, só se a pessoa disser", ParameterKind.Number) { Min = 1, Max = 1000 }, new("camera", "a pessoa quer aparecer com a câmera", ParameterKind.Flag)], Timeout = TimeSpan.FromSeconds(90),
        }, (c, ct) => With(c, ct, SetupAsync));
        yield return new DelegateTool(new("obs.test", "testar o OBS com o jogo aberto: grava uns segundos, mede quadros perdidos e ajusta sozinha até parar de travar", Risk.Reversible) { Timeout = TimeSpan.FromSeconds(120) }, (c, ct) => With(c, ct, TestAsync));
        yield return new DelegateTool(new("obs.restore", "voltar o OBS para a configuração que a pessoa tinha antes da Aura", Risk.Reversible) { Timeout = TimeSpan.FromSeconds(40) }, (c, ct) => With(c, ct, RestoreAsync));
        yield return new DelegateTool(new("obs.record", "gravar a tela ou o jogo com o OBS: começar, parar, pausar, continuar, ou guardar a jogada que acabou de acontecer (clip: os últimos 30 segundos)", Risk.Reversible)
        { Parameters = [new("action", "o que fazer") { Required = true, Allowed = ["start", "stop", "pause", "resume", "clip"] }], Timeout = TimeSpan.FromSeconds(60) }, (c, ct) => With(c, ct, RecordAsync));
        yield return new ConfirmedTool(new("obs.live", "começar ou encerrar a transmissão ao vivo no OBS", Risk.Sensitive) { Parameters = [new("action", "começar ou encerrar") { Required = true, Allowed = ["start", "stop"] }], Timeout = TimeSpan.FromSeconds(60), PrepareTimeout = TimeSpan.FromSeconds(60) }, (c, _) =>
        {
            var start = c.Text("action") == "start";
            return Task.FromResult(Prepared.Ask(new(start ? c.Say("Entro ao vivo agora? Quem acompanha o canal vai ver a sua tela.", "Go live now? People following the channel will see your screen.") : c.Say("Encerro a transmissão?", "End the stream?"), ct => With(c, ct, (o, x, t) => LiveAsync(o, x, start, t)))));
        });
        yield return new DelegateTool(new("obs.scene", "trocar a cena do OBS, ou dizer quais existem", Risk.Reversible) { Parameters = [new("name", "nome da cena que a pessoa disse; lista: só dizer quais existem") { Required = true, MaxLength = 80 }], Timeout = TimeSpan.FromSeconds(60) }, (c, ct) => With(c, ct, SceneAsync));
        yield return new DelegateTool(new("obs.sound", "microfone ou som do computador dentro do OBS: silenciar, devolver, aumentar, abaixar, ou limpar o ruído da voz", Risk.Reversible)
        { Parameters = [new("target", "mic é o microfone; desktop é o som do jogo e do computador") { Allowed = ["mic", "desktop"] }, new("action", "o que fazer") { Required = true, Allowed = ["mute", "unmute", "louder", "quieter", "clean"] }], Timeout = TimeSpan.FromSeconds(60) }, (c, ct) => With(c, ct, SoundAsync));
        yield return new DelegateTool(new("obs.check", "ver como está o OBS e por que a gravação ou a live está travando", Risk.ReadOnly) { Timeout = TimeSpan.FromSeconds(60) }, (c, ct) => With(c, ct, CheckAsync));
    }

    private async Task<ToolResult> With(ToolContext c, CancellationToken ct, Func<IObs, ToolContext, CancellationToken, Task<ToolResult>> run)
    {
        if (key() is not { } k) { connect(); return new(false, c.Say("Ainda não estou ligada ao OBS. Abri a janela com os passos; depois é só pedir de novo.", "I'm not linked to OBS yet. I opened the window with the steps; then just ask again.")); }
        try { await using var obs = await ReachAsync(k, ct); return await run(obs, c, ct); }
        catch (HaltException e) { return e.Answer; }
        catch (ObsException e) when (e.Trouble == ObsTrouble.Password) { connect(); return new(false, c.Say("O OBS não aceitou a senha guardada. Abri a janela para você colar a nova.", "OBS didn't accept the saved password. I opened the window so you can paste the new one.")); }
        catch (ObsException e) when (e.Trouble == ObsTrouble.Closed) { return new(false, c.Say("Não consegui falar com o OBS. Confira se ele está instalado e aberto, e se o servidor WebSocket está ligado no menu Ferramentas.", "I couldn't reach OBS. Check that it's installed and open, and that the WebSocket server is on in the Tools menu.")); }
        catch (ObsException e) { return new(false, c.Say("O OBS recusou o pedido. ", "OBS refused the request. ") + e.Detail); }
    }

    /// <summary>Com o OBS fechado, abre e espera ele ficar pronto.</summary>
    private async Task<IObs> ReachAsync(ObsKey k, CancellationToken ct)
    {
        try { return await open(k, ct); } catch (ObsException e) when (e.Trouble == ObsTrouble.Closed) { if (!await launch(ct)) throw; }
        for (var i = 0; ; i++) { await Task.Delay(patience ?? TimeSpan.FromSeconds(2), ct); try { return await open(k, ct); } catch (ObsException e) when (e.Trouble == ObsTrouble.Closed && i < 12) { } }
    }

    private static string Text(JsonNode? n) => n?.GetValue<string>() ?? ""; private static double Number(JsonNode? n) => n is not JsonValue v ? 0 : v.TryGetValue(out double d) ? d : v.TryGetValue(out long l) ? l : v.TryGetValue(out int i) ? i : 0; private static bool Flag(JsonNode? n) => n?.GetValue<bool>() == true;
    private static string[] Names(JsonNode? list, string? field = null) => [.. (list as JsonArray ?? []).Select(x => Text(field is null ? x : x?[field])).Where(x => x.Length > 0)];
    private static async Task<bool> Try(IObs o, string request, JsonObject? data, CancellationToken ct) { try { await o.AskAsync(request, data, ct); return true; } catch (ObsException e) when (e.Trouble == ObsTrouble.Refused) { return false; } }

    /// <summary>Uma saída ligada. O OBS recusa a pergunta quando ela nem existe.</summary>
    private static async Task<bool> On(IObs o, string status, CancellationToken ct) { try { return Flag((await o.AskAsync(status, null, ct))["outputActive"]); } catch (ObsException e) when (e.Trouble == ObsTrouble.Refused) { return false; } }

    private static async Task Idle(IObs o, ToolContext c, CancellationToken ct)
    {
        if (Flag((await o.AskAsync("GetRecordStatus", null, ct))["outputActive"]) || Flag((await o.AskAsync("GetStreamStatus", null, ct))["outputActive"]))
            throw new HaltException(new(false, c.Say("O OBS está gravando ou ao vivo. Mexer na configuração agora cortaria a gravação; pare primeiro e peça de novo.", "OBS is recording or live. Changing settings now would cut it off; stop first and ask again.")));
        if (await On(o, "GetVirtualCamStatus", ct)) throw new HaltException(new(false, c.Say("A câmera virtual do OBS está ligada, talvez em uma reunião. Desligue e peça de novo.", "The OBS virtual camera is on, maybe in a meeting. Turn it off and ask again.")));
        if (!await On(o, "GetReplayBufferStatus", ct)) return; await o.AskAsync("StopReplayBuffer", null, ct);            // o clipe ligado trava a troca de imagem; ele não guarda nada que a pessoa já não tenha pedido
        for (var i = 0; i < 25 && await On(o, "GetReplayBufferStatus", ct); i++) await Task.Delay(200, ct);
    }

    private async Task<ToolResult> SetupAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        await Idle(o, c, ct);
        var folder = Text((await o.AskAsync("GetRecordDirectory", null, ct))["recordDirectory"]);
        var profiles = await o.AskAsync("GetProfileList", null, ct); var was = Text(profiles["currentProfileName"]); var fresh = !Names(profiles["profiles"]).Contains(Ours);
        await Enter(o, "Profile", Names(profiles["profiles"]), was, ct);
        var v = await o.AskAsync("GetVideoSettings", null, ct); int W = (int)Number(v["baseWidth"]), H = (int)Number(v["baseHeight"]);
        var quality = c.Text("quality") switch { "light" => ObsQuality.Light, "best" => ObsQuality.Best, _ => ObsQuality.Balanced };
        var purpose = c.Text("purpose") ?? "both"; var plan = ObsPlan.For(W, H, await card(ct), quality, purpose, c.Text("platform") ?? "twitch", (int?)c.Number("height"), (int?)c.Number("fps"), c.Number("upload"), o.Version);
        await Write(o, plan.Parameters(), ct); await Size(o, plan, W, H, ct);
        if (fresh && folder.Length > 0) await o.AskAsync("SetProfileParameter", new() { ["parameterCategory"] = "SimpleOutput", ["parameterName"] = "FilePath", ["parameterValue"] = folder }, ct);            // as gravações continuam indo para onde iam
        // O codificador só é trocado quando o perfil é carregado de novo.
        await Reload(o, Names(profiles["profiles"]).FirstOrDefault(p => p != Ours) ?? was, ct); _plan = plan;

        var collections = await o.AskAsync("GetSceneCollectionList", null, ct); var empty = !Names(collections["sceneCollections"]).Contains(Ours); await Enter(o, "SceneCollection", Names(collections["sceneCollections"]), Text(collections["currentSceneCollectionName"]), ct);
        var kinds = Names((await o.AskAsync("GetInputKindList", null, ct))["inputKinds"]); var missing = new List<string>();
        foreach (var scene in new[] { Game, Screen }) if (!Names((await o.AskAsync("GetSceneList", null, ct))["scenes"], "sceneName").Contains(scene)) await o.AskAsync("CreateScene", new() { ["sceneName"] = scene }, ct);
        if (empty) foreach (var blank in Names((await o.AskAsync("GetSceneList", null, ct))["scenes"], "sceneName").Where(x => x is not (Game or Screen))) await Try(o, "RemoveScene", new() { ["sceneName"] = blank }, ct);            // a cena vazia que o OBS põe em toda coleção nova
        await Source(o, Game, "AURA jogo", First(kinds, "game_capture"), new() { ["capture_mode"] = "any_fullscreen", ["capture_cursor"] = true }, null, missing, c.Say("a captura de jogo", "game capture"), ct);
        await Source(o, Screen, "AURA tela", First(kinds, "monitor_capture", "xshm_input_v2", "xshm_input"), new(), "monitor_id", missing, c.Say("a captura da tela", "screen capture"), ct);
        // Uma coleção de cenas nova nasce sem som nenhum.
        await Sound(o, "desktop1", Desk, First(kinds, "wasapi_output_capture", "pulse_output_capture"), missing, c.Say("o som do computador", "computer sound"), ct); await Sound(o, "mic1", Mic, First(kinds, "wasapi_input_capture", "pulse_input_capture"), missing, c.Say("o microfone", "the microphone"), ct);
        var mic = await Heard(o, true, ct); var clean = mic.Length > 0 && await CleanAsync(o, mic, ct);
        await o.AskAsync("SetCurrentProgramScene", new() { ["sceneName"] = missing.Contains(c.Say("a captura de jogo", "game capture")) ? Screen : Game }, ct);
        if (c.Flag("camera")) { await Source(o, Game, "AURA câmera", First(kinds, "dshow_input", "v4l2_input"), new(), "video_device_id", missing, c.Say("a câmera", "the camera"), ct, corner: true); if (!missing.Contains(c.Say("a câmera", "the camera"))) await Try(o, "CreateSceneItem", new() { ["sceneName"] = Screen, ["sourceName"] = "AURA câmera" }, ct); }            // por último: se a câmera falhar, o resto já está pronto

        var chip = plan.Encoder switch { "nvenc" => c.Say("na placa NVIDIA", "on the NVIDIA card"), "amd" => c.Say("na placa AMD", "on the AMD card"), "qsv" => c.Say("no vídeo Intel", "on Intel graphics"), _ => c.Say("no processador", "on the processor") };
        var speech = c.Say($"OBS configurado: {plan.Height}p a {plan.Fps} quadros, codificando {chip}, com as cenas Jogo e Tela{(clean ? " e o microfone sem ruído" : "")}. ", $"OBS is set: {plan.Height}p at {plan.Fps} frames, encoding {chip}, with the scenes Jogo and Tela{(clean ? " and a clean microphone" : "")}. ")
            + (missing.Count > 0 ? c.Say($"Não consegui pôr {string.Join(" nem ", missing)}. ", $"I couldn't add {string.Join(" or ", missing)}. ") : "") + (plan.Live && c.Number("upload") is { } up && up < plan.UploadMbps ? c.Say($"Para 1080p a 60 sem falhas, a internet de envio devia ter {plan.UploadMbps} mega, e você disse {up:0.#}: use cabo ou fale com o provedor. ", $"For steady 1080p60 your upload should be {plan.UploadMbps} megabits, and you said {up:0.#}: use a cable or talk to your provider. ") : "")
            + (plan.Live && plan.Encoder == "x264" ? c.Say("Sem codificador na placa de vídeo, 1080p a 60 vai pesar no processador. ", "Without a hardware encoder, 1080p60 will be heavy on the processor. ") : "") + c.Say("O que você já tinha ficou guardado. Com o jogo aberto, diga: testa o OBS. Eu meço e ajusto se perder quadros.", "What you already had is kept. With the game open, say: test OBS. I'll measure and adjust if frames drop.");
        Row R(string pt, string en, string value, string? detail = null) => new(c.Say(pt, en), value, detail);
        return new(true, speech)
        {
            Panel = new("obs", "OBS", [new RowsBlock([
                R("Imagem", "Picture", $"{plan.Width}×{plan.Height}, {plan.Fps} fps"), R("Codificador", "Encoder", plan.Encoder switch { "nvenc" => "NVIDIA NVENC", "amd" => "AMD", "qsv" => "Intel", _ => "x264" }, plan.Encoder == "x264" ? c.Say("pesa no processador", "heavy on the processor") : c.Say("quase não pesa no jogo", "barely affects the game")),
                R("Gravação", "Recording", plan.RecQuality switch { "HQ" => c.Say("qualidade máxima", "top quality"), "Small" => c.Say("alta qualidade", "high quality"), _ => c.Say("a mesma da live", "same as the stream") }, plan.RecFormat == "mkv" ? "MKV" : c.Say("MP4 que não se perde se cair a luz", "MP4 that survives a crash")),
                .. purpose == "record" ? [] : new[] { R("Transmissão", "Streaming", $"{plan.StreamKbps} kbps", c.Say($"pede {plan.UploadMbps} Mbps de envio", $"needs {plan.UploadMbps} Mbps upload")) },
                .. plan.Swift ? [] : new[] { R("Últimos 30 segundos", "Last 30 seconds", c.Say("pronto", "ready"), c.Say("diga: salva o clipe", "say: save the clip")) }])]),
            Recall = speech + $" Bitrate {plan.StreamKbps} kbps, gravação {plan.RecQuality} em {plan.RecFormat}, pasta {folder}.",
        };
    }

    /// <summary>O último plano, para o teste saber de onde partir.</summary>
    private ObsPlan? _plan;
    private static async Task Write(IObs o, IEnumerable<(string Category, string Name, string Value)> all, CancellationToken ct) { foreach (var (category, name, value) in all) await o.AskAsync("SetProfileParameter", new() { ["parameterCategory"] = category, ["parameterName"] = name, ["parameterValue"] = value }, ct); }
    private static Task Size(IObs o, ObsPlan p, int w, int h, CancellationToken ct) => o.AskAsync("SetVideoSettings", new() { ["fpsNumerator"] = p.Fps, ["fpsDenominator"] = 1, ["baseWidth"] = w, ["baseHeight"] = h, ["outputWidth"] = p.Width, ["outputHeight"] = p.Height }, ct);
    private static async Task Reload(IObs o, string? other, CancellationToken ct) { if (other is not { Length: > 0 } || other == Ours) return; await o.AskAsync("SetCurrentProfile", new() { ["profileName"] = other }, ct); await o.AskAsync("SetCurrentProfile", new() { ["profileName"] = Ours }, ct); }

    /// <summary>Lê do perfil da Aura o que está valendo, se ela foi reaberta depois de configurar.</summary>
    private static async Task<ObsPlan> Current(IObs o, JsonObject v, CancellationToken ct)
    {
        async Task<string> P(string name, string category = "SimpleOutput") => Text((await o.AskAsync("GetProfileParameter", new() { ["parameterCategory"] = category, ["parameterName"] = name }, ct))["parameterValue"]);
        return new((int)Number(v["outputWidth"]), (int)Number(v["outputHeight"]), (int)Math.Round(Number(v["fpsNumerator"]) / Math.Max(1, Number(v["fpsDenominator"]))), await P("RecEncoder"), int.TryParse(await P("VBitrate"), out var k) ? k : 6000, await P("RecQuality"), await P("RecFormat2"), "twitch", await P("NVENCPreset2") == "p3", await P("Purpose", ObsPlan.Own) != "record");
    }

    /// <summary>
    /// Nenhuma tabela sabe quanto o jogo da pessoa pesa: aqui ela mede. Grava alguns segundos, compara os contadores do OBS, e baixa um degrau
    /// de cada vez enquanto se perde quadro. Só mexe no perfil da Aura; no da pessoa, mede e aconselha.
    /// </summary>
    private async Task<ToolResult> TestAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        await Idle(o, c, ct); var profiles = await o.AskAsync("GetProfileList", null, ct); var ours = Text(profiles["currentProfileName"]) == Ours; var other = Names(profiles["profiles"]).FirstOrDefault(p => p != Ours);
        var v = await o.AskAsync("GetVideoSettings", null, ct); int W = (int)Number(v["baseWidth"]), H = (int)Number(v["baseHeight"]); var plan = ours ? _plan is { } known && known.Height == (int)Number(v["outputHeight"]) ? known : await Current(o, v, ct) : null; var first = plan; var steps = new List<string>();
        while (true)
        {
            var (render, encode) = await MeasureAsync(o, c, ct); var bad = render > 1 || encode > 1; var h = new ObsHealth(render, encode, 0, 0, double.MaxValue, false, true);
            var lighter = bad && steps.Count < 4 ? plan?.Lighter(encode > 1) : null;
            if (lighter is null)
            {
                // Baixou tudo e não adiantou: imagem pior sem ganho nenhum não fica.
                var back = bad && steps.Count > 0; if (back) { plan = first; await Write(o, plan!.Weight(), ct); await Size(o, plan, W, H, ct); await Reload(o, other, ct); }
                if (plan is not null) _plan = plan; var now = plan is null ? "" : c.Say($"{plan.Height}p a {plan.Fps} quadros", $"{plan.Height}p at {plan.Fps} frames");
                var speech = !bad ? steps.Count == 0 ? c.Say("Testei: nenhum quadro perdido na gravação.", "Tested: no frames lost in the recording.") + (now.Length > 0 ? c.Say($" Fica em {now}.", $" Staying at {now}.") : "") : c.Say($"Estava perdendo quadros. Ajustei até parar: {now}.", $"It was dropping frames. I adjusted until it stopped: {now}.") : (back ? c.Say($"Tentei deixar mais leve e não resolveu, então voltei para {now}. ", $"I tried lighter settings and it didn't help, so I went back to {now}. ") : "") + (plan is { Live: true } ? c.Say("A live fica em 1080p a 60, como você quer; o que muda agora é o jogo. ", "The stream stays at 1080p60, as you want; what has to change is the game. ") : "") + h.Verdict(c.Language);
                Row R(string pt, string en, double share) => new(c.Say(pt, en), $"{share:0.#}%", null, share > 1 ? "warn" : null);
                return new(!bad, speech) { Recall = speech + " " + string.Join("; ", steps), Panel = new("obs", "OBS", [new RowsBlock([R("Atraso na placa de vídeo", "Late on the graphics card", render), R("Pulados pelo codificador", "Skipped by the encoder", encode), .. plan is null ? [] : new[] { new Row(c.Say("Imagem", "Picture"), now, first != plan ? c.Say($"antes: {first!.Height}p a {first.Fps}", $"before: {first!.Height}p at {first.Fps}") : null) }])]) };
            }
            steps.Add($"{lighter.Height}p{lighter.Fps}{(lighter.Swift ? " rápido" : "")}: placa {render:0.#}%, codificador {encode:0.#}%"); plan = lighter; await Write(o, plan.Weight(), ct); await Size(o, plan, W, H, ct); await Reload(o, other, ct);
        }
    }

    private async Task<(double Render, double Encode)> MeasureAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        await o.AskAsync("StartRecord", null, ct); await Task.Delay(Pace(2), ct); var file = ""; JsonObject a, b;            // o começo de toda gravação perde alguns quadros
        try
        {
            if (!Flag((await o.AskAsync("GetRecordStatus", null, ct))["outputActive"])) throw new HaltException(new(false, c.Say("O OBS não começou a gravar o teste. Costuma ser a pasta de gravação ou o codificador; diga: configura o meu OBS.", "OBS didn't start the test recording. It's usually the recording folder or the encoder; say: set up my OBS.")));
            a = await o.AskAsync("GetStats", null, ct); await Task.Delay(Pace(8), ct); b = await o.AskAsync("GetStats", null, ct);
        }
        finally
        {
            // Mesmo interrompido, o teste não pode ficar gravando.
            using var end = new CancellationTokenSource(TimeSpan.FromSeconds(8)); try { file = Text((await o.AskAsync("StopRecord", null, end.Token))["outputPath"]); for (var i = 0; i < 25 && Flag((await o.AskAsync("GetRecordStatus", null, end.Token))["outputActive"]); i++) await Task.Delay(Pace(0.2), end.Token); } catch (Exception e) when (e is ObsException or OperationCanceledException) { }
        }
        if (file.Length > 0) discard?.Invoke(file);
        double Share(string part, string whole) => Number(b[whole]) - Number(a[whole]) is > 0 and var all ? Math.Max(0, (Number(b[part]) - Number(a[part])) / all * 100) : 0;
        return (Share("renderSkippedFrames", "renderTotalFrames"), Share("outputSkippedFrames", "outputTotalFrames"));
    }
    private TimeSpan Pace(double seconds) => patience is { } p && p < TimeSpan.FromSeconds(1) ? p : TimeSpan.FromSeconds(seconds);

    private static string? First(string[] kinds, params string[] wanted) => wanted.FirstOrDefault(kinds.Contains);

    private static async Task Enter(IObs o, string what, string[] all, string now, CancellationToken ct)
    {
        if (now == Ours) return; var field = what == "Profile" ? "profileName" : "sceneCollectionName"; await o.AskAsync((all.Contains(Ours) ? "SetCurrent" : "Create") + what, new() { [field] = Ours }, ct);
    }

    /// <summary>Põe uma fonte na cena, escolhe o aparelho e ajusta o tamanho. Se já existe, só confere.</summary>
    private static async Task Source(IObs o, string scene, string name, string? kind, JsonObject settings, string? device, List<string> missing, string said, CancellationToken ct, bool corner = false)
    {
        if (kind is null) { missing.Add(said); return; }
        var exists = Names((await o.AskAsync("GetInputList", null, ct))["inputs"], "inputName").Contains(name);
        if (!exists && !await Try(o, "CreateInput", new() { ["sceneName"] = scene, ["inputName"] = name, ["inputKind"] = kind, ["inputSettings"] = settings }, ct)) { missing.Add(said); return; }
        if (device is not null && !kind.StartsWith("xshm", StringComparison.Ordinal))
        {
            JsonArray items = []; try { items = (await o.AskAsync("GetInputPropertiesListPropertyItems", new() { ["inputName"] = name, ["propertyName"] = device }, ct))["propertyItems"] as JsonArray ?? []; } catch (ObsException e) when (e.Trouble == ObsTrouble.Refused) { }
            var chosen = Text((await o.AskAsync("GetInputSettings", new() { ["inputName"] = name }, ct))["inputSettings"]?[device]);
            var usable = items.Where(i => Flag(i?["itemEnabled"]) && i?["itemValue"] is JsonValue x && x.TryGetValue(out string? s) && s is { Length: > 0 } && s != "DUMMY").Select(i => Text(i!["itemValue"])).ToArray();
            if (usable.Length == 0) { missing.Add(said); if (!exists) await Try(o, "RemoveInput", new() { ["inputName"] = name }, ct); return; }
            if (!usable.Contains(chosen)) await o.AskAsync("SetInputSettings", new() { ["inputName"] = name, ["inputSettings"] = new JsonObject { [device] = usable[0] } }, ct);
        }
        if (exists) return;
        var v = await o.AskAsync("GetVideoSettings", null, ct); double w = Number(v["baseWidth"]), h = Number(v["baseHeight"]); var item = (await o.AskAsync("GetSceneItemId", new() { ["sceneName"] = scene, ["sourceName"] = name }, ct))["sceneItemId"]!.DeepClone();
        await o.AskAsync("SetSceneItemTransform", new() { ["sceneName"] = scene, ["sceneItemId"] = item, ["sceneItemTransform"] = new JsonObject { ["boundsType"] = "OBS_BOUNDS_SCALE_INNER", ["boundsWidth"] = corner ? w / 5 : w, ["boundsHeight"] = corner ? h / 5 : h, ["positionX"] = corner ? w - w / 5 - w / 60 : 0, ["positionY"] = corner ? h - h / 5 - w / 60 : 0 } }, ct);
    }

    /// <summary>O nome da fonte de som: a geral do OBS, se a pessoa usa, ou a que a Aura criou.</summary>
    private static async Task<string> Heard(IObs o, bool mic, CancellationToken ct) =>
        Text((await o.AskAsync("GetSpecialInputs", null, ct))[mic ? "mic1" : "desktop1"]) is { Length: > 0 } general ? general : Names((await o.AskAsync("GetInputList", null, ct))["inputs"], "inputName").Contains(mic ? Mic : Desk) ? (mic ? Mic : Desk) : "";

    private static async Task Sound(IObs o, string general, string name, string? kind, List<string> missing, string said, CancellationToken ct)
    {
        if ((await Heard(o, general == "mic1", ct)).Length > 0) return;            // duas fontes do mesmo aparelho dariam eco
        if (kind is null || !await Try(o, "CreateInput", new() { ["sceneName"] = Game, ["inputName"] = name, ["inputKind"] = kind, ["inputSettings"] = new JsonObject { ["device_id"] = "default" } }, ct)) { missing.Add(said); return; }
        await Try(o, "CreateSceneItem", new() { ["sceneName"] = Screen, ["sourceName"] = name }, ct);
    }

    private static async Task<bool> CleanAsync(IObs o, string mic, CancellationToken ct)
    {
        var has = Names((await o.AskAsync("GetSourceFilterList", new() { ["sourceName"] = mic }, ct))["filters"], "filterName"); var ok = true;
        foreach (var (name, kind, values) in ObsPlan.Voice)
        {
            if (has.Contains(name)) continue; var s = new JsonObject(); foreach (var (k, x) in values) s[k] = x switch { string t => t, double d => d, int i => i, _ => null };
            ok &= await Try(o, "CreateSourceFilter", new() { ["sourceName"] = mic, ["filterName"] = name, ["filterKind"] = kind, ["filterSettings"] = s }, ct);
        }
        return ok;
    }

    private static async Task<ToolResult> RestoreAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        await Idle(o, c, ct); var p = await o.AskAsync("GetProfileList", null, ct); var s = await o.AskAsync("GetSceneCollectionList", null, ct); string[] profiles = [.. Names(p["profiles"]).Where(x => x != Ours)], scenes = [.. Names(s["sceneCollections"]).Where(x => x != Ours)];
        if (Text(p["currentProfileName"]) != Ours && Text(s["currentSceneCollectionName"]) != Ours) return new(true, c.Say("O OBS já está com a sua configuração.", "OBS is already on your own setup."));
        if (profiles.Length == 0 || scenes.Length == 0) return new(false, c.Say("Não achei outra configuração no OBS para voltar.", "I found no other OBS setup to go back to."));
        if (Text(p["currentProfileName"]) == Ours) await o.AskAsync("SetCurrentProfile", new() { ["profileName"] = profiles[0] }, ct); if (Text(s["currentSceneCollectionName"]) == Ours) await o.AskAsync("SetCurrentSceneCollection", new() { ["sceneCollectionName"] = scenes[0] }, ct);
        return new(true, c.Say($"Voltei para o perfil {profiles[0]} e as cenas {scenes[0]}. A configuração da Aura continua guardada.", $"Back to the profile {profiles[0]} and the scenes {scenes[0]}. Aura's setup is still kept.") + (profiles.Length > 1 || scenes.Length > 1 ? c.Say(" Você tem mais de uma; se não era esta, troque no menu Perfil do OBS.", " You have more than one; if this isn't it, switch in OBS's Profile menu.") : ""));
    }

    private static async Task<ToolResult> RecordAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        var s = await o.AskAsync("GetRecordStatus", null, ct); bool on = Flag(s["outputActive"]), paused = Flag(s["outputPaused"]); var action = c.Text("action");
        if (action == "clip")
        {
            if (!await On(o, "GetReplayBufferStatus", ct)) { return await Try(o, "StartReplayBuffer", null, ct) ? new(true, c.Say("O clipe estava desligado; liguei agora. A partir de já, diga salva o clipe e guardo os últimos 30 segundos.", "Clips were off; I turned them on. From now on, say save the clip and I keep the last 30 seconds.")) : new(false, c.Say("O clipe não está ligado nesta configuração do OBS. Diga: configura o meu OBS.", "Clips aren't enabled in this OBS setup. Say: set up my OBS.")); }
            await o.AskAsync("SaveReplayBuffer", null, ct); return new(true, c.Say("Clipe salvo.", "Clip saved."));
        }
        if (action == "start") { if (on) return new(true, c.Say("Já está gravando.", "It's already recording.")); await o.AskAsync("StartRecord", null, ct); await Task.Delay(700, ct); return Flag((await o.AskAsync("GetRecordStatus", null, ct))["outputActive"]) ? new(true, c.Say("Gravando.", "Recording.")) : new(false, c.Say("O OBS não começou a gravar. Costuma ser a pasta de gravação ou o codificador; diga: configura o meu OBS.", "OBS didn't start recording. It's usually the recording folder or the encoder; say: set up my OBS.")); }
        if (!on) return new(false, c.Say("O OBS não está gravando.", "OBS isn't recording."));
        if (action == "pause") { if (!paused) await o.AskAsync("PauseRecord", null, ct); return new(true, c.Say("Gravação pausada.", "Recording paused.")); }
        if (action == "resume") { if (paused) await o.AskAsync("ResumeRecord", null, ct); return new(true, c.Say("Gravando de novo.", "Recording again.")); }
        var file = Text((await o.AskAsync("StopRecord", null, ct))["outputPath"]); var length = TimeSpan.FromMilliseconds(Number(s["outputDuration"]));
        for (var i = 0; i < 25 && Flag((await o.AskAsync("GetRecordStatus", null, ct))["outputActive"]); i++) await Task.Delay(200, ct);            // o OBS ainda fecha o arquivo por um instante
        return new(true, c.Say($"Gravação salva, com {(length.TotalMinutes >= 1 ? $"{(int)length.TotalMinutes} min e " : "")}{length.Seconds} segundos.", $"Recording saved, {(length.TotalMinutes >= 1 ? $"{(int)length.TotalMinutes} min " : "")}{length.Seconds} seconds long.")) { Recall = "Gravação salva em " + file, Panel = new("obs", "OBS", [new RowsBlock([new Row(c.Say("Gravação", "Recording"), $"{(int)length.TotalMinutes}:{length.Seconds:00}", file)])]) };
    }

    private static async Task<ToolResult> LiveAsync(IObs o, ToolContext c, bool start, CancellationToken ct)
    {
        var on = Flag((await o.AskAsync("GetStreamStatus", null, ct))["outputActive"]);
        if (!start) { if (!on) return new(true, c.Say("Você não está ao vivo.", "You're not live.")); await o.AskAsync("StopStream", null, ct); return new(true, c.Say("Transmissão encerrada.", "Stream ended.")); }
        if (on) return new(true, c.Say("Você já está ao vivo.", "You're already live.")); await o.AskAsync("StartStream", null, ct); await Task.Delay(2500, ct);
        return Flag((await o.AskAsync("GetStreamStatus", null, ct))["outputActive"]) ? new(true, c.Say("Você está ao vivo.", "You're live.")) : new(false, c.Say("O OBS não entrou ao vivo. Confira a conta em Configurações, Transmissão: é lá que você entra na Twitch ou no YouTube, e eu não mexo nisso.", "OBS didn't go live. Check the account in Settings, Stream: that's where you sign in to Twitch or YouTube, and I don't touch it."));
    }

    private static async Task<ToolResult> SceneAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        var list = await o.AskAsync("GetSceneList", null, ct); var all = Names(list["scenes"], "sceneName").Reverse().ToArray(); var now = Text(list["currentProgramSceneName"]);
        if (c.Text("name") is not { } name || name.Trim().Equals("lista", StringComparison.OrdinalIgnoreCase)) return new(true, c.Say($"Você está na cena {now}. As cenas são: {string.Join(", ", all)}.", $"You're on the scene {now}. The scenes are: {string.Join(", ", all)}."));
        var near = NameMatcher.Rank(name, all, x => x); if (near.Count == 0) return new(false, c.Say($"Não achei a cena {name}. Tem: {string.Join(", ", all)}.", $"I couldn't find the scene {name}. There are: {string.Join(", ", all)}."));
        await o.AskAsync("SetCurrentProgramScene", new() { ["sceneName"] = near[0].Item }, ct); return new(true, c.Say($"Cena {near[0].Item}.", $"Scene {near[0].Item}."));
    }

    private static async Task<ToolResult> SoundAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        var mic = (c.Text("target") ?? "mic") == "mic"; var name = await Heard(o, mic, ct); var what = mic ? c.Say("microfone", "microphone") : c.Say("som do computador", "computer sound");
        if (name.Length == 0) return new(false, c.Say($"O {what} não está ligado no OBS. Diga: configura o meu OBS.", $"The {what} isn't set up in OBS. Say: set up my OBS.")); JsonObject For(string key, JsonNode value) => new() { ["inputName"] = name, [key] = value };
        switch (c.Text("action"))
        {
            case "mute": await o.AskAsync("SetInputMute", For("inputMuted", true), ct); return new(true, c.Say($"Silenciei o {what} no OBS.", $"Muted the {what} in OBS."));
            case "unmute": await o.AskAsync("SetInputMute", For("inputMuted", false), ct); return new(true, c.Say($"O {what} voltou no OBS.", $"The {what} is back in OBS."));
            case "clean": if (!mic) return new(false, c.Say("A limpeza de ruído é para o microfone.", "Noise cleaning is for the microphone.")); return await CleanAsync(o, name, ct) ? new(true, c.Say("Microfone limpo: tirei o chiado, nivelei a voz e protegi contra estouro.", "Microphone cleaned: noise removed, voice leveled and peaks protected.")) : new(false, c.Say("O OBS não aceitou um dos filtros de voz.", "OBS didn't accept one of the voice filters."));
        }
        var up = c.Text("action") == "louder"; var db = Math.Clamp(Number((await o.AskAsync("GetInputVolume", new() { ["inputName"] = name }, ct))["inputVolumeDb"]) + (up ? 3 : -3), -60, mic ? 12 : 0);
        await o.AskAsync("SetInputVolume", For("inputVolumeDb", db), ct); return new(true, c.Say($"{(up ? "Aumentei" : "Abaixei")} o {what} no OBS para {db:0} decibéis.", $"{(up ? "Raised" : "Lowered")} the {what} in OBS to {db:0} decibels."));
    }

    private static async Task<ToolResult> CheckAsync(IObs o, ToolContext c, CancellationToken ct)
    {
        var s = await o.AskAsync("GetStats", null, ct); var live = await o.AskAsync("GetStreamStatus", null, ct); var rec = await o.AskAsync("GetRecordStatus", null, ct); var v = await o.AskAsync("GetVideoSettings", null, ct);
        static double Share(JsonObject j, string part, string whole) => Number(j[whole]) is > 0 and var all ? Number(j[part]) / all * 100 : 0;
        var h = new ObsHealth(Share(s, "renderSkippedFrames", "renderTotalFrames"), Share(s, "outputSkippedFrames", "outputTotalFrames"), Share(live, "outputSkippedFrames", "outputTotalFrames"), Number(s["activeFps"]), Number(s["availableDiskSpace"]) / 1024, Flag(live["outputActive"]), Flag(rec["outputActive"]));
        var state = h.Live ? c.Say("Ao vivo. ", "Live. ") : h.Recording ? c.Say("Gravando. ", "Recording. ") : c.Say("O OBS está aberto e parado. ", "OBS is open and idle. "); var speech = state + h.Verdict(c.Language); Row R(string pt, string en, double share) => new(c.Say(pt, en), $"{share:0.#}%", null, share > 1 ? "warn" : null);
        return new(true, speech) { Notes = $"{speech}\nImagem {v["outputWidth"]}x{v["outputHeight"]}, {h.Fps:0} quadros por segundo. Quadros atrasados pela placa de vídeo {h.Render:0.##}%, pulados pelo codificador {h.Encode:0.##}%, perdidos na rede {h.Network:0.##}%. Processador usado pelo OBS {Number(s["cpuUsage"]):0.#}%. Disco livre {h.DiskGb:0} GB.", NotesFrom = "OBS",
            Panel = new("obs", "OBS", [new RowsBlock([R("Atraso na placa de vídeo", "Late on the graphics card", h.Render), R("Pulados pelo codificador", "Skipped by the encoder", h.Encode), R("Perdidos na internet", "Lost on the network", h.Network), new Row(c.Say("Disco das gravações", "Recording disk"), $"{h.DiskGb:0} GB")])]) };
    }
}
