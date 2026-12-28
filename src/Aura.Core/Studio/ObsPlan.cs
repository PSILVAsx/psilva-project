namespace Aura.Core.Studio;

public enum ObsQuality { Light, Balanced, Best }

/// <summary>
/// As escolhas de um especialista em OBS para este computador. São contas e regras conferidas, e não palpite do cérebro: um número errado aqui
/// estraga uma gravação inteira.
/// </summary>
/// <param name="Encoder">Como o OBS chama o codificador no modo simples: nvenc, amd, qsv ou x264.</param>
/// <param name="Live">Serve para live: nunca abaixo de 1080p a 60 quadros, regra do dono (28/12/2026). O que falta vira aviso, e não imagem pior.</param>
/// <param name="Swift">Codificador no ajuste rápido, para sobrar mais placa de vídeo para o jogo.</param>
public sealed record ObsPlan(int Width, int Height, int Fps, string Encoder, int StreamKbps, string RecQuality, string RecFormat, string Platform, bool Swift, bool Live)
{
    /// <summary>Internet de envio para transmitir com folga de um terço.</summary>
    public int UploadMbps => (int)Math.Ceiling(StreamKbps * 1.35 / 1000);

    private const int LiveHeight = 1080, LiveFps = 60, LiveKbps = 4500;

    /// <param name="baseWidth">Tamanho da tela, como o OBS a vê.</param>
    /// <param name="purpose">live, record ou both.</param>
    /// <param name="height">Altura pedida, ou nulo para decidir aqui.</param>
    /// <param name="upload">Internet de envio em Mbps, se a pessoa disse.</param>
    public static ObsPlan For(int baseWidth, int baseHeight, string? card, ObsQuality quality, string purpose, string platform, int? height, int? fps, double? upload, Version obs)
    {
        // Codificar na placa de vídeo quase não tira desempenho do jogo; no processador, tira muito.
        var name = card ?? ""; bool Has(params string[] any) => any.Any(a => name.Contains(a, StringComparison.OrdinalIgnoreCase));
        var encoder = Has("nvidia", "geforce", "rtx", "gtx", "quadro") ? "nvenc" : Has("amd", "radeon") ? "amd" : Has("intel", "arc") ? "qsv" : "x264"; var chip = encoder != "x264"; var record = purpose == "record"; var live = !record; var light = quality == ObsQuality.Light;
        // Com codificador na placa, 1080p a 60 já é leve: baixar a imagem só se a medição mostrar que precisa. Gravação na melhor qualidade fica no tamanho da tela, até 1440p.
        var tall = Math.Min(baseHeight, height ?? (!chip ? 720 : record && quality == ObsQuality.Best ? 1440 : 1080)); var rate = fps ?? (chip ? 60 : 30);
        if (live) { tall = Math.Min(baseHeight, Math.Max(tall, LiveHeight)); rate = Math.Max(rate, LiveFps); }
        var kbps = Rate(tall, rate, platform); if (live && upload is { } up) kbps = Math.Clamp((int)(up * 750), Math.Min(LiveKbps, kbps), kbps);            // um quarto da internet fica de folga
        var (w, h) = Size(baseWidth, baseHeight, tall);
        // Gravar com qualidade própria só custa espaço. Na live leve, a gravação aproveita a imagem que já foi codificada, sem trabalho a mais.
        var rec = light ? record ? "Small" : "Stream" : quality == ObsQuality.Best || record ? "HQ" : "Small";
        return new(w, h, rate, encoder, kbps, rec, obs >= new Version(30, 2) ? "hybrid_mp4" : "mkv", platform, light, live);
    }

    /// <summary>Medida par: o codificador não aceita ímpar.</summary>
    private static (int W, int H) Size(int baseWidth, int baseHeight, int tall) { var h = tall / 2 * 2; return ((int)Math.Round(baseWidth * (double)h / baseHeight / 2) * 2, h); }

    /// <summary>A Twitch recomenda até 6 Mbps. No YouTube valem os números que ele recomenda para H.264.</summary>
    private static int Rate(int h, int fps, string platform)
    {
        var fast = fps > 30; if (platform == "youtube") return h switch { <= 720 => fast ? 6000 : 4000, <= 1080 => fast ? 12000 : 10000, <= 1440 => fast ? 24000 : 15000, _ => fast ? 35000 : 30000 };
        return h switch { <= 720 => fast ? 4500 : 3000, <= 1080 => fast ? 6000 : 4500, _ => 6000 };
    }

    /// <summary>
    /// O próximo passo quando a medição mostra quadros perdidos: primeiro o que não se vê, depois o tamanho da imagem, e só no fim os 60 quadros.
    /// Se quem falta é a placa de vídeo inteira, e não o codificador, o ajuste rápido não ajuda e é pulado.
    /// </summary>
    /// <returns>Nulo: não há mais o que baixar aqui.</returns>
    public ObsPlan? Lighter(bool encoder)
    {
        if (encoder && !Swift) return this with { Swift = true };
        if (Live && Height <= LiveHeight) return null;            // os 60 quadros também ficam
        if (Height > 720) { var (w, h) = Size(Width, Height, Height > 1080 ? 1080 : 720); return this with { Width = w, Height = h, Swift = true, StreamKbps = Math.Min(StreamKbps, Rate(h, Fps, Platform)) }; }
        return Fps > 30 ? this with { Fps = 30, Swift = true, StreamKbps = Math.Min(StreamKbps, Rate(Height, 30, Platform)) } : null;
    }

    /// <summary>Os valores do perfil do OBS, com os nomes que ele mesmo usa.</summary>
    public IEnumerable<(string Category, string Name, string Value)> Parameters()
    {
        yield return ("Output", "Mode", "Simple"); yield return ("Output", "Reconnect", "true"); yield return ("Output", "DynamicBitrate", "true");            // internet oscilou: baixa a qualidade em vez de travar
        yield return ("SimpleOutput", "ABitrate", "160"); yield return ("SimpleOutput", "StreamEncoder", Encoder); yield return ("SimpleOutput", "RecEncoder", Encoder);
        yield return ("SimpleOutput", "RecQuality", RecQuality); yield return ("SimpleOutput", "RecFormat2", RecFormat);
        yield return ("SimpleOutput", "RecRB", Swift ? "false" : "true"); yield return ("SimpleOutput", "RecRBTime", "30"); yield return (Own, "Purpose", Live ? "live" : "record");
        yield return ("Audio", "SampleRate", "48000"); yield return ("Audio", "ChannelSetup", "Stereo");
        yield return ("Video", "ColorFormat", "NV12"); yield return ("Video", "ColorSpace", "709"); yield return ("Video", "ColorRange", "Partial");
        foreach (var x in Weight()) yield return x;
    }

    /// <summary>Uma seção só da Aura no perfil, para ela lembrar para que ele serve.</summary>
    public const string Own = "AURA";

    /// <summary>Só o que <see cref="Lighter"/> muda.</summary>
    public IEnumerable<(string Category, string Name, string Value)> Weight()
    {
        yield return ("SimpleOutput", "VBitrate", StreamKbps.ToString(System.Globalization.CultureInfo.InvariantCulture)); yield return ("SimpleOutput", "NVENCPreset2", Swift ? "p3" : "p5");
        yield return ("SimpleOutput", "AMDPreset", Swift ? "speed" : "quality"); yield return ("SimpleOutput", "QSVPreset", Swift ? "speed" : "quality"); yield return ("Video", "ScaleType", Swift ? "bicubic" : "lanczos");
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
        if (Render > 1) found.Add(S($"A placa de vídeo está sem folga: {Render:0.#}% dos quadros atrasaram. Limite os quadros do jogo, baixe um pouco o gráfico e abra o OBS como administrador; mexer no bitrate não resolve.", $"The graphics card has no headroom: {Render:0.#}% of frames were late. Cap the game's frame rate, lower its graphics a little and open OBS as administrator; changing the bitrate won't help."));
        if (Encode > 1) found.Add(S($"O codificador não acompanha: {Encode:0.#}% dos quadros foram pulados. Baixe para 720p ou 30 quadros.", $"The encoder can't keep up: {Encode:0.#}% of frames were skipped. Go down to 720p or 30 frames."));
        if (Network > 1) found.Add(S($"A internet está falhando: {Network:0.#}% dos quadros se perderam no envio. Use cabo e baixe o bitrate; gráfico do jogo não muda isso.", $"The network is failing: {Network:0.#}% of frames were lost in transit. Use a cable and lower the bitrate; game graphics won't change it."));
        if (DiskGb < 10) found.Add(S($"Sobram só {DiskGb:0.#} gigas no disco das gravações.", $"Only {DiskGb:0.#} gigabytes are left on the recording disk."));
        return found.Count > 0 ? string.Join(" ", found) : S("Está tudo saudável: nenhum quadro perdido de verdade.", "All healthy: no meaningful frame loss.");
    }
}
