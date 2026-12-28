using System.Text.Json.Nodes;
using Aura.Core.Storage;
using Aura.Core.Studio;
using Aura.Core.Tools;

namespace Aura.Core.Tests;

public sealed class ObsTests : IDisposable
{
    /// <summary>Um OBS de mentira que guarda perfis, cenas e fontes como o de verdade.</summary>
    private sealed class Fake : IObs
    {
        public Version Version { get; set; } = new(31, 0); public List<(string Request, JsonObject? Data)> Seen { get; } = []; public readonly List<string> Profiles = ["Meu"], Collections = ["Minhas"], Inputs = [], Filters = []; public Dictionary<string, List<string>> Scenes { get; } = new() { ["Minhas"] = ["Cena"] };
        public string Profile = "Meu", Collection = "Minhas", Scene = "Cena"; public bool Recording, Live, Mic = true, Camera = true, General = false; public JsonObject Stats = new() { ["renderSkippedFrames"] = 0, ["renderTotalFrames"] = 1000, ["outputSkippedFrames"] = 0, ["outputTotalFrames"] = 1000, ["activeFps"] = 60.0, ["availableDiskSpace"] = 512000.0, ["cpuUsage"] = 2.0 };
        public int Height = 1080, Fps = 60; public Func<Fake, int>? Drops;
        private static JsonArray List(IEnumerable<string> all, string? field = null) => new([.. all.Select(x => field is null ? (JsonNode)x : new JsonObject { [field] = x })]);
        public Task<JsonObject> AskAsync(string request, JsonObject? d, CancellationToken c)
        {
            Seen.Add((request, d)); string S(string n) => d![n]!.GetValue<string>(); JsonObject r = [];
            switch (request)
            {
                case "GetRecordStatus": r = new() { ["outputActive"] = Recording, ["outputPaused"] = false, ["outputDuration"] = 75000 }; break; case "GetStreamStatus": r = new() { ["outputActive"] = Live, ["outputSkippedFrames"] = 0, ["outputTotalFrames"] = 0 }; break;
                case "GetRecordDirectory": r = new() { ["recordDirectory"] = @"D:\videos" }; break; case "StartRecord": Recording = true; break; case "StopRecord": Recording = false; r = new() { ["outputPath"] = @"D:\videos\a.mp4" }; break; case "StartStream": Live = true; break; case "StopStream": Live = false; break;
                case "GetProfileList": r = new() { ["currentProfileName"] = Profile, ["profiles"] = List(Profiles) }; break; case "CreateProfile": Profiles.Add(Profile = S("profileName")); break; case "SetCurrentProfile": Profile = S("profileName"); break;
                case "GetSceneCollectionList": r = new() { ["currentSceneCollectionName"] = Collection, ["sceneCollections"] = List(Collections) }; break; case "CreateSceneCollection": Collections.Add(Collection = S("sceneCollectionName")); Scenes[Collection] = ["Scene"]; Scene = "Scene"; break; case "SetCurrentSceneCollection": Collection = S("sceneCollectionName"); break;
                case "GetVideoSettings": r = new() { ["baseWidth"] = 2560, ["baseHeight"] = 1440, ["outputWidth"] = Height * 16 / 9, ["outputHeight"] = Height, ["fpsNumerator"] = Fps, ["fpsDenominator"] = 1 }; break; case "SetVideoSettings": Height = d!["outputHeight"]!.GetValue<int>(); Fps = d["fpsNumerator"]!.GetValue<int>(); break;
                case "GetProfileParameter": r = new() { ["parameterValue"] = Parameter(S("parameterName")) }; break; case "GetInputKindList": r = new() { ["inputKinds"] = List(["game_capture", "monitor_capture", "dshow_input", "wasapi_output_capture", .. Mic ? new[] { "wasapi_input_capture" } : []]) }; break;
                case "GetSceneList": r = new() { ["currentProgramSceneName"] = Scene, ["scenes"] = List(Scenes[Collection], "sceneName") }; break; case "RemoveScene": Assert.Equal("AURA", Collection); Scenes[Collection].Remove(S("sceneName")); break; case "CreateScene": Scenes[Collection].Add(S("sceneName")); break; case "SetCurrentProgramScene": Scene = S("sceneName"); break;
                case "GetInputList": r = new() { ["inputs"] = List(Inputs, "inputName") }; break; case "CreateInput": Inputs.Add(S("inputName")); break; case "RemoveInput": Inputs.Remove(S("inputName")); break; case "GetSceneItemId": r = new() { ["sceneItemId"] = 1 }; break; case "GetInputSettings": r = new() { ["inputSettings"] = new JsonObject() }; break;
                case "GetInputPropertiesListPropertyItems": r = new() { ["propertyItems"] = S("propertyName") == "video_device_id" && !Camera ? [] : new JsonArray(new JsonObject { ["itemName"] = "x", ["itemEnabled"] = true, ["itemValue"] = "DUMMY" }, new JsonObject { ["itemName"] = "Monitor", ["itemEnabled"] = true, ["itemValue"] = "id-1" }) }; break;
                case "GetSpecialInputs": r = new() { ["mic1"] = General ? "Mic/Aux" : null, ["desktop1"] = General ? "Desktop Audio" : null }; break; case "GetSourceFilterList": r = new() { ["filters"] = List(Filters, "filterName") }; break; case "CreateSourceFilter": Filters.Add(S("filterName")); break;
                case "GetInputVolume": r = new() { ["inputVolumeDb"] = -2.0 }; break; case "GetStats": if (Drops is { } drops && Recording) { Stats["outputTotalFrames"] = Stats["outputTotalFrames"]!.GetValue<int>() + 100; Stats["outputSkippedFrames"] = Stats["outputSkippedFrames"]!.GetValue<int>() + drops(this); } r = (JsonObject)Stats.DeepClone(); break; case "GetReplayBufferStatus": throw new ObsException(ObsTrouble.Refused, "desligado"); case "StartReplayBuffer": throw new ObsException(ObsTrouble.Refused);
            }
            return Task.FromResult(r);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public string? Parameter(string name) => Seen.LastOrDefault(s => s.Request == "SetProfileParameter" && s.Data!["parameterName"]!.GetValue<string>() == name).Data?["parameterValue"]!.GetValue<string>();
    }

    private readonly Fake _obs = new(); private readonly AuraDatabase _db = new(":memory:"); private int _windows, _launched; private ObsKey? _key = new("senha-boa", 4455); private Func<ObsKey, CancellationToken, Task<IObs>>? _open;
    public void Dispose() => _db.Dispose();
    private ToolExecutor Run() => new([.. new ObsTools(() => _key, _open ?? ((_, _) => Task.FromResult<IObs>(_obs)), () => _windows++, _ => { _launched++; return Task.FromResult(true); }, _ => Task.FromResult<string?>("NVIDIA GeForce RTX 3070"), TimeSpan.FromMilliseconds(1), _discarded.Add).Create()], new PermissionPolicy(), _db); private readonly List<string> _discarded = [];
    private Task<ToolResult> Do(string tool, bool yes = false, params (string, object)[] a) => Run().RunAsync(new(tool, a.ToDictionary(x => x.Item1, x => x.Item2)), "pt", (_, _) => Task.FromResult(yes), default);

    [Fact]
    public void AnswersTheChallengeLikeTheProtocol()
    {
        // Conferido à parte com o openssl, com o exemplo de senha, sal e desafio do protocolo.
        Assert.Equal("1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=", ObsLink.Answer("supersecretpassword", "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=", "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY="));
        Assert.Throws<FormatException>(() => ObsKey.Of("abc", "4455")); Assert.Throws<FormatException>(() => ObsKey.Of("senha-boa", "80")); Assert.Equal(4455, ObsKey.Of(" senha-boa ", "").Port);
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Balanced, "live", "twitch", null, null, null, 1080, 60, "nvenc", 6000, "Small")] [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Best, "both", "youtube", null, null, null, 1080, 60, "nvenc", 12000, "HQ")] [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Best, "live", "youtube", 1440, 60, null, 1440, 60, "nvenc", 24000, "HQ")]
    // Live nunca desce de 1080p a 60: nem leve, nem com placa fraca, nem com internet ruim, nem pedindo menos.
    [InlineData("AMD Radeon RX 6600", ObsQuality.Light, "live", "twitch", null, null, null, 1080, 60, "amd", 6000, "Stream")] [InlineData(null, ObsQuality.Balanced, "live", "twitch", null, null, null, 1080, 60, "x264", 6000, "Small")] [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Light, "live", "twitch", 720, 30, 2.0, 1080, 60, "nvenc", 4500, "Stream")] [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Balanced, "live", "youtube", null, null, 10.0, 1080, 60, "nvenc", 7500, "Small")]
    [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Best, "record", "other", null, null, null, 1440, 60, "nvenc", 6000, "HQ")] [InlineData("NVIDIA GeForce RTX 3070", ObsQuality.Light, "record", "other", null, null, null, 1080, 60, "nvenc", 6000, "Small")] [InlineData(null, ObsQuality.Balanced, "record", "other", null, null, null, 720, 30, "x264", 3000, "HQ")]
    public void ChoosesLikeAnExpert(string? card, ObsQuality q, string purpose, string platform, int? height, int? fps, double? upload, int h, int f, string encoder, int kbps, string rec)
    {
        var p = ObsPlan.For(2560, 1440, card, q, purpose, platform, height, fps, upload, new(31, 0)); Assert.Equal((h, f, encoder, kbps, rec), (p.Height, p.Fps, p.Encoder, p.StreamKbps, p.RecQuality)); Assert.Equal(0, p.Width % 2); Assert.Equal("hybrid_mp4", p.RecFormat);
        Assert.Equal("mkv", ObsPlan.For(1366, 768, card, q, purpose, platform, null, null, upload, new(30, 0)).RecFormat); Assert.True(ObsPlan.For(1366, 768, card, q, purpose, platform, 1080, null, upload, new(30, 0)).Height <= 768);
    }

    [Theory] [InlineData("live")] [InlineData("record")]
    public async Task GoesBackWhenLoweringDoesNotHelp(string purpose)
    {
        await Do("obs.setup", false, ("purpose", purpose), ("quality", "balanced")); _obs.Drops = _ => 5; var r = await Do("obs.test"); Assert.False(r.Ok); Assert.Equal(purpose == "record", _obs.Seen.Any(s => s.Request == "SetVideoSettings" && s.Data!["outputHeight"]!.GetValue<int>() < 1080)); Assert.Equal(("p5", 1080, 60), (_obs.Parameter("NVENCPreset2")!, _obs.Height, _obs.Fps)); Assert.False(_obs.Recording);
        if (purpose == "live") Assert.Contains("1080p a 60", r.Speech); Assert.All(_discarded, f => Assert.EndsWith("a.mp4", f)); Assert.NotEmpty(_discarded);
    }

    [Fact]
    public async Task StopsLoweringAsSoonAsItIsClean()
    {
        await Do("obs.setup", false, ("purpose", "record")); Assert.Contains("nenhum quadro perdido", (await Do("obs.test")).Speech); Assert.Equal((1080, 60), (_obs.Height, _obs.Fps)); _obs.Drops = o => o.Height > 720 ? 8 : 0;
        var r = await Do("obs.test"); Assert.True(r.Ok, r.Speech); Assert.Contains("720p a 60", r.Speech);
    }

    [Fact]
    public async Task OnlyMeasuresAProfileThatIsNotHers()
    {
        _obs.Drops = _ => 5; Assert.False((await Do("obs.test")).Ok); Assert.DoesNotContain(_obs.Seen, s => s.Request.StartsWith("Set", StringComparison.Ordinal)); _obs.Live = true; _discarded.Clear(); Assert.False((await Do("obs.test")).Ok); Assert.Empty(_discarded);
    }

    [Fact]
    public async Task SetsUpBesideWhatThePersonHad()
    {
        var r = await Do("obs.setup", false, ("purpose", "live"), ("platform", "twitch"), ("camera", true)); Assert.True(r.Ok, r.Speech); Assert.Contains("1080p a 60", r.Speech); Assert.DoesNotContain("Não consegui", r.Speech); Assert.Equal("nvenc", _obs.Parameter("RecEncoder")); Assert.Equal("6000", _obs.Parameter("VBitrate")); Assert.Equal(@"D:\videos", _obs.Parameter("FilePath"));
        Assert.Equal(["Meu", "AURA"], _obs.Profiles); Assert.Equal("AURA", _obs.Profile); Assert.Equal(["Cena"], _obs.Scenes["Minhas"]); Assert.Equal("Jogo", _obs.Scene); Assert.Equal(["Jogo", "Tela"], _obs.Scenes["AURA"]); Assert.Equal(3, _obs.Filters.Count); Assert.DoesNotContain(_obs.Seen, s => s.Request is "RemoveProfile" or "SetStreamServiceSettings");
        // Entrou no perfil antes de mudar qualquer valor: nada foi escrito no perfil da pessoa.
        Assert.True(_obs.Seen.FindIndex(s => s.Request == "CreateProfile") < _obs.Seen.FindIndex(s => s.Request == "SetProfileParameter")); Assert.Contains(_obs.Seen, s => s.Request == "SetInputSettings" && s.Data!["inputSettings"]!["monitor_id"]?.GetValue<string>() == "id-1");
        Assert.Contains("AURA microfone", _obs.Inputs); Assert.Contains("AURA som do PC", _obs.Inputs); var inputs = _obs.Inputs.Count; await Do("obs.setup", false, ("purpose", "both"), ("quality", "light")); Assert.Equal(inputs, _obs.Inputs.Count); Assert.Equal(3, _obs.Filters.Count); Assert.Equal(2, _obs.Profiles.Count);
        Assert.True((await Do("obs.restore")).Ok); Assert.Equal(("Meu", "Minhas"), (_obs.Profile, _obs.Collection));
    }

    [Fact]
    public async Task DoesNotDoubleTheSoundThePersonAlreadyHas()
    {
        _obs.General = true; var r = await Do("obs.setup", false, ("purpose", "both")); Assert.True(r.Ok, r.Speech); Assert.DoesNotContain(_obs.Inputs, i => i is "AURA microfone" or "AURA som do PC"); Assert.Contains(_obs.Seen, s => s.Request == "CreateSourceFilter" && s.Data!["sourceName"]!.GetValue<string>() == "Mic/Aux");
    }

    [Fact]
    public async Task SaysWhatItCouldNotAdd()
    {
        _obs.Camera = false; _obs.Mic = false; var r = await Do("obs.setup", false, ("purpose", "both"), ("camera", true)); Assert.True(r.Ok); Assert.Contains("o microfone nem a câmera", r.Speech); Assert.DoesNotContain("AURA câmera", _obs.Inputs);
    }

    [Fact]
    public async Task NeverTouchesTheSetupWhileRecording()
    {
        _obs.Recording = true; Assert.False((await Do("obs.setup", false, ("purpose", "both"))).Ok); Assert.False((await Do("obs.restore")).Ok); Assert.DoesNotContain(_obs.Seen, s => s.Request.StartsWith("Set", StringComparison.Ordinal) || s.Request.StartsWith("Create", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GoesLiveOnlyAfterAYes()
    {
        await Do("obs.live", false, ("action", "start")); Assert.False(_obs.Live); Assert.Empty(_obs.Seen); var r = await Do("obs.live", true, ("action", "start")); Assert.True(_obs.Live); Assert.Contains("ao vivo", r.Speech); await Do("obs.live", false, ("action", "stop")); Assert.True(_obs.Live);
    }

    [Fact]
    public async Task RecordsAndDiagnoses()
    {
        Assert.Contains("Gravando", (await Do("obs.record", false, ("action", "start"))).Speech); Assert.Contains("1 min e 15", (await Do("obs.record", false, ("action", "stop"))).Speech); Assert.False((await Do("obs.record", false, ("action", "pause"))).Ok);
        Assert.Contains("saudável", (await Do("obs.check")).Speech); _obs.Stats["renderSkippedFrames"] = 80; var r = await Do("obs.check"); Assert.Contains("placa de vídeo está sem folga", r.Speech); Assert.DoesNotContain("internet está", r.Speech); Assert.Contains("8%", r.Notes);
        Assert.Contains("Minhas", _obs.Collections); Assert.Contains("Cena", (await Do("obs.scene", false, ("name", "lista"))).Speech); _obs.General = true; Assert.Contains("1 decibéis", (await Do("obs.sound", false, ("action", "louder"))).Speech);
    }

    [Fact]
    public async Task OpensObsAndAsksForThePasswordOnlyWhenNeeded()
    {
        var tries = 0; _open = (_, _) => ++tries < 3 ? throw new ObsException(ObsTrouble.Closed) : Task.FromResult<IObs>(_obs); Assert.True((await Do("obs.check")).Ok); Assert.Equal((1, 0), (_launched, _windows));
        _open = (_, _) => throw new ObsException(ObsTrouble.Password); Assert.False((await Do("obs.check")).Ok); Assert.Equal(1, _windows); _key = null; Assert.Contains("Ainda não estou ligada", (await Do("obs.check")).Speech); Assert.Equal(2, _windows);
    }

    [Theory]
    [InlineData("configura o meu OBS", "obs.setup")] [InlineData("configura o OBS para live", "obs.setup")] [InlineData("configura o OBS para gravar vídeos", "obs.setup")] [InlineData("testa o OBS", "obs.test")] [InlineData("configura meu OBS pra live na Twitch", "obs.setup")] [InlineData("conecta o OBS", "obs.connect")] [InlineData("volta o meu OBS como era", "obs.restore")] [InlineData("grava a tela", "obs.record")] [InlineData("para a gravação do jogo", "obs.record")] [InlineData("salva o clipe", "obs.record")]
    [InlineData("grava a reunião", null)] [InlineData("para de gravar", null)] [InlineData("configura o OBS e abre o jogo", null)]
    public void HearsStudioRequests(string said, string? tool)
    {
        var call = new Aura.Core.Intents.IntentRouter(_db).Interpret(said, "pt"); if (tool is null) Assert.False(call?.Tool.StartsWith("obs.", StringComparison.Ordinal) ?? false); else Assert.Equal(tool, call?.Tool);
        if (tool == "obs.setup") Assert.Equal(said.Contains("live") ? "live" : said.Contains("gravar") ? "record" : "both", call!.Arguments["purpose"]);
    }

    /// <summary>Contra um OBS de verdade, só quando há um aberto: AURA_OBS=porta, com a senha "senha-de-teste".</summary>
    [Fact]
    public async Task ConfiguresARealObs()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("AURA_OBS"), out var port)) return; _key = new("senha-de-teste", port); _open = (k, c) => ObsLink.OpenAsync(k.Password, k.Port, c); var card = Environment.GetEnvironmentVariable("AURA_OBS_CARD"); var log = new List<string>();
        Assert.Equal(ObsTrouble.Password, (await Assert.ThrowsAsync<ObsException>(() => ObsLink.OpenAsync("senha-errada", port, default))).Trouble);
        var run = new ToolExecutor([.. new ObsTools(() => _key, _open, () => _windows++, _ => Task.FromResult(false), _ => Task.FromResult(card)).Create()], new PermissionPolicy(), _db); async Task<ToolResult> Ask(string t, params (string, object)[] a) { var r = await run.RunAsync(new(t, a.ToDictionary(x => x.Item1, x => x.Item2)), "pt", (_, _) => Task.FromResult(false), default); log.Add($"{t}: {r.Ok} {r.Speech} {r.Recall}"); return r; }
        await Ask("obs.setup", ("purpose", "live")); await Ask("obs.scene", ("name", "lista")); await Ask("obs.record", ("action", "start")); await Task.Delay(4000); await Ask("obs.check"); await Ask("obs.record", ("action", "stop")); await Ask("obs.sound", ("action", "louder")); await Ask("obs.sound", ("action", "clean")); await Ask("obs.scene", ("name", "jogo")); await Ask("obs.test"); await Ask("obs.restore"); await Ask("obs.setup", ("purpose", "record"), ("quality", "best")); await Ask("obs.record", ("action", "clip")); await Task.Delay(1500); await Ask("obs.record", ("action", "clip")); await Ask("obs.setup", ("purpose", "record"), ("quality", "balanced"), ("height", 1080d), ("fps", 60d)); await Ask("obs.test");
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "aura-obs.txt"), log); Assert.All(log.Where(l => !l.StartsWith("obs.test", StringComparison.Ordinal)), l => Assert.Contains(": True ", l));            // sem placa de vídeo, perder quadro é esperado
    }
}
