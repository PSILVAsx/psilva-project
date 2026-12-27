namespace Aura.Core.Studio;

public enum ObsQuality { Light, Balanced, Best }

/// <summary>
/// As escolhas de um especialista em OBS para este computador. São contas e regras conferidas, e não palpite do cérebro: um número errado aqui
/// estraga uma gravação inteira.
/// </summary>
/// <param name="Encoder">Como o OBS chama o codificador no modo simples: nvenc, amd, qsv ou x264.</param>
public sealed record ObsPlan(int Width, int Height, int Fps, string Encoder, int StreamKbps, string RecQuality, string RecFormat, string Platform)
{
    /// <summary>Internet de envio para transmitir com folga de um terço.</summary>
    public int UploadMbps => (int)Math.Ceiling(StreamKbps * 1.35 / 1000);

    /// <param name="baseWidth">Tamanho da tela, como o OBS a vê.</param>
    /// <param name="height">Altura pedida, ou nulo para decidir aqui.</param>
    public static ObsPlan For(int baseWidth, int baseHeight, string? card, ObsQuality quality, string platform, int? height, int? fps, Version obs)
    {
        // Codificar na placa de vídeo quase não tira desempenho do jogo; no processador, tira muito.
        var name = card ?? ""; bool Has(params string[] any) => any.Any(a => name.Contains(a, StringComparison.OrdinalIgnoreCase));
        var encoder = Has("nvidia", "geforce", "rtx", "gtx", "quadro") ? "nvenc" : Has("amd", "radeon") ? "amd" : Has("intel", "arc") ? "qsv" : "x264"; var chip = encoder != "x264";
        var tall = Math.Min(baseHeight, height ?? (quality == ObsQuality.Light || !chip ? 720 : 1080)); var rate = fps ?? (quality == ObsQuality.Light || !chip ? 30 : 60);
        // Medida par: o codificador não aceita ímpar.
        var h = tall / 2 * 2; var w = (int)Math.Round(baseWidth * (double)h / baseHeight / 2) * 2;
        var fast = rate > 30; var kbps = h switch { <= 720 => fast ? 4500 : 3000, <= 1080 => fast ? 6000 : 4500, <= 1440 => fast ? 16000 : 10000, _ => fast ? 35000 : 25000 };
        if (platform == "youtube" && h is > 720 and <= 1080) kbps = fast ? 9000 : 6000; if (platform != "youtube") kbps = Math.Min(kbps, 6000);            // a Twitch recomenda até 6 Mbps
        return new(w, h, rate, encoder, kbps, quality switch { ObsQuality.Best => "HQ", ObsQuality.Balanced => "Small", _ => "Stream" }, obs >= new Version(30, 2) ? "hybrid_mp4" : "mkv", platform);
    }

    /// <summary>Os valores do perfil do OBS, com os nomes que ele mesmo usa.</summary>
    public IEnumerable<(string Category, string Name, string Value)> Parameters()
    {
        yield return ("Output", "Mode", "Simple"); yield return ("Output", "Reconnect", "true"); yield return ("Output", "DynamicBitrate", "true");            // internet oscilou: baixa a qualidade em vez de travar
        yield return ("SimpleOutput", "VBitrate", StreamKbps.ToString(System.Globalization.CultureInfo.InvariantCulture)); yield return ("SimpleOutput", "ABitrate", "160");
        yield return ("SimpleOutput", "StreamEncoder", Encoder); yield return ("SimpleOutput", "RecEncoder", Encoder); yield return ("SimpleOutput", "NVENCPreset2", "p5");
        yield return ("SimpleOutput", "RecQuality", RecQuality); yield return ("SimpleOutput", "RecFormat2", RecFormat);
        yield return ("SimpleOutput", "RecRB", RecQuality == "Stream" ? "false" : "true"); yield return ("SimpleOutput", "RecRBTime", "30");
        yield return ("Audio", "SampleRate", "48000"); yield return ("Audio", "ChannelSetup", "Stereo");
        yield return ("Video", "ScaleType", "lanczos"); yield return ("Video", "ColorFormat", "NV12"); yield return ("Video", "ColorSpace", "709"); yield return ("Video", "ColorRange", "Partial");
    }

    /// <summary>Limpa a voz sem deixar metálica: tira o chiado, nivela e segura os picos.</summary>
    public static readonly (string Name, string Kind, (string Key, object Value)[] Settings)[] Voice =
    [
        ("AURA: sem ruído", "noise_suppress_filter_v2", [("method", "rnnoise")]),
        ("AURA: volume nivelado", "compressor_filter", [("ratio", 4.0), ("threshold", -20.0), ("attack_time", 6), ("release_time", 60), ("output_gain", 4.0)]),
        ("AURA: sem estouro", "limiter_filter", [("threshold", -3.0), ("release_time", 60)]),
    ];
}

/// <summary>O que os números do OBS querem dizer. Cada causa tem o seu remédio, e trocar um pelo outro piora.</summary>
public sealed record ObsHealth(double Render, double Encode, double Network, double Fps, double DiskGb, bool Live, bool Recording)
{
    public string Verdict(string language)
    {
        string S(string pt, string en) => Lang.Pick(language, pt, en); var found = new List<string>();
        if (Render > 1) found.Add(S($"A placa de vídeo está sem folga: {Render:0.#}% dos quadros atrasaram. Limite os quadros do jogo e baixe a qualidade gráfica; mexer no bitrate não resolve.", $"The graphics card has no headroom: {Render:0.#}% of frames were late. Cap the game's frame rate and lower its graphics; changing the bitrate won't help."));
        if (Encode > 1) found.Add(S($"O codificador não acompanha: {Encode:0.#}% dos quadros foram pulados. Baixe para 720p ou 30 quadros.", $"The encoder can't keep up: {Encode:0.#}% of frames were skipped. Go down to 720p or 30 frames."));
        if (Network > 1) found.Add(S($"A internet está falhando: {Network:0.#}% dos quadros se perderam no envio. Use cabo e baixe o bitrate; gráfico do jogo não muda isso.", $"The network is failing: {Network:0.#}% of frames were lost in transit. Use a cable and lower the bitrate; game graphics won't change it."));
        if (DiskGb < 10) found.Add(S($"Sobram só {DiskGb:0.#} gigas no disco das gravações.", $"Only {DiskGb:0.#} gigabytes are left on the recording disk."));
        return found.Count > 0 ? string.Join(" ", found) : S("Está tudo saudável: nenhum quadro perdido de verdade.", "All healthy: no meaningful frame loss.");
    }
}
