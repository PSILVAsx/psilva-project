using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Pedidos sobre som, mídia, programas, janelas, arquivos e configurações.</summary>
public sealed partial class IntentRouter
{
    // O reconhecedor escreve "abre o" de muitos jeitos: "abra", "abri", "abriu o", "abril".
    private const string Gone = $"(?:{Close}|(?:some|suma|sumir) com)";
    private const string Open = @"(?:abr(?:e|a|ir|i|iu|il|eu|o)|inicia\w*|inicie|execut[ae]\w*|rod[ae]|open|launch|start|run)", Close = @"(?:fech\w+|encerr\w+|close|quit|exit)",
        The = @"(?:(?:o|a|os|as|um|uma|the|my|meu|minha|meus|minhas)\s)?", App = @"(?:(?:programa|aplicativo|app|jogo|program|game) )?", Window = @"(?:janela|window)", Current = @"(?:(?:ess[ae]|est[ae]|a|the|this|current) janela(?: atual| aqui)?|(?:the |this |current )*window)",
        Song = @"(?:musica|som|faixa|video|filme|podcast|reproducao|playback|music|song|track)", Sound = @"(?:volume|som|audio|sound)";

    private static readonly Rule[] Desktop =
    [
        // ---- A voz dela
        R("voice.choose", @"^(?:(?:usa|use|usar|coloca|bota|poe|troca|muda|mude|volt|quero|switch|change|set)\w* )?(?:(?:pr[ao]|para|a|sua|de|com|to|the|your) )*(?:(?:voz|voice)(?: (?:numero|number|do))? (?<n>original|normal|um|uma|dois|duas|tres|quatro|one|two|three|four|william|\d)|(?<n>primeira|segunda|terceira|first|second|third|original) (?:voz|voice))$", m => new() { ["item"] = m.Groups["n"].Value switch { "original" or "normal" => 0, "william" => 4, var n => SpokenNumber.In(n) ?? 0 } }),
        R("voice.choose", @"^(?:troca|troque|muda|mude|outra|change|switch|another)(?: (?:a|de|sua|the|your))* (?:voz|voice)$", _ => []),

        // ---- Som
        R("volume.mute", $@"^(?:mut[ae]\w*|silenci\w+|mute|(?:tir|desl?ig|cort|turn off)\w* (?:o |the )?(?:som|audio|sound)|sem som|(?:coloca|bota|poe|deixa|fica)\w* (?:o {Sound} )?(?:no |em )?mudo)(?: (?:o |the )?(?:{Sound}|computador|pc|computer))?$", _ => Flag(true)),
        R("volume.mute", $@"^(?:desmut\w+|unmute|(?:volt|lig|devolv|ativ)\w* (?:com )?o (?:som|audio)|com som|tira do mudo|(?:turn on|restore) the sound|turn the sound (?:back )?on)(?: (?:o |the )?{Sound})?$", _ => Flag(false)),
        R("volume.read", @"^(?:(?:qual|quanto|quao|como|em quanto|what|how)\b.*)?\bvolume\b(?: (?:atual|esta|ta))*$"),
        R("volume.set", $@"^.*\b(?:{Sound}|aument\w+|abaix\w+|baix\w+|diminu\w+|sob[ea]|turn it|set it)\b.*$", m => Volume(m.Value)),
        R("volume.change", $@"^(?:(?:um pouco |bem |muito |a (?:bit|little) )?(?:mais|menos) (?:alto|baixo|volume)|louder|quieter|(?:pode )?(?:aument|abaix|baix|diminu|reduz|sob|raise|lower|increase|decrease|turn)\w*\b(?: (?:ai|isso|it|up|down|o|a|the|{Sound}|musica|music|um|pouco|pouquinho|mais|muito|bastante|bem|bit|little|lot))*(?<n> (?:em|by|mais)? ?.+)?)$", m => m.Groups["n"].Success && (SpokenNumber.In(m.Groups["n"].Value) is null || !m.Groups["n"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => SpokenNumber.In(w) is not null || w is "em" or "por" or "cento" or "by" or "mais" or "e" or "percent" or "pontos" or "points" or "para" or "pra" or "to")) ? null : Change(m.Value)),

        // ---- Mídia
        R("media.pause", $@"^(?:paus\w+|par[ae]|parar|stop|pause)(?: (?:a|o|the|ess[ae]|this))? {Song}$|^(?:paus[ae]|pausar|pause|da (?:um )?pause)$", _ => []),
        R("media.now", $@"^(?:que|qual|what) (?:e |is )?(?:(?:ess[ae]|a|this|the) )?{Song}\b.*$|^o que (?:e que )?(?:esta |ta )?(?:tocando|passando)(?: agora)?$|^what s playing(?: now)?$"),
        R("media.next", $@"^(?:proxim[ao]|next|skip|(?:pul|pass|avanc|troc|mud)\w*)(?: (?:a|o|de|ess[ae]|pr[ao]|para|the|this|to|proxim[ao]|next))*(?: (?:{Song}|one|uma))*$", m => m.Value.Contains(' ') || m.Value is "next" or "skip" or "proxima" or "pula" ? [] : null),
        R("media.previous", $@"^(?:(?:volt|toc|coloc|bot|go|play)\w* )?(?:(?:a|o|uma|pr[ao]|para|the|back|to|de) )*(?:{Song} )?(?:anterior|previous)(?: {Song}| one)?$|^volt\w* uma (?:musica|faixa)$|^go back (?:a|one) (?:song|track)$", _ => []),
        R("media.play", $@"^(?:toc[ae]|toque|continu\w+|retom\w+|da play|play|resume|despaus\w+|unpause)(?: (?:a|o|the|uma))?(?: {Song})?(?: de novo| again)?(?<!^resume)$|^(?:volt|solt)\w* (?:com )?a {Song}$", _ => []),

        // ---- Janelas
        R("windows.desktop", @"^(?:(?:mostr|ir|vai|va|ver|abr|show|go)\w* )?(?:me |to |pr[ao] |para )*(?:a |the )?(?:area de trabalho|desktop)$|^minimi[sz]\w+ (?:tudo|tod[oa]s?(?: as janelas| os programas)?|everything|all(?: windows)?)$"),
        R("windows.list", @"\bjanelas\b.*\babertas?\b|\bprogramas\b.*\babertos\b|\bwindows\b.*\bopen\b|^(?:list\w*|mostr\w*) (?:as )?janelas$"),
        R("windows.minimize", $@"^minimi[sz]\w+ {The}(?:{Window} (?:d[oa] |of )?)?(?<x>.+)$|^minimi[sz]\w+ (?<w>{Current})$", Target),
        R("windows.maximize", $@"^maximi[sz]\w+ {The}(?:{Window} (?:d[oa] |of )?)?(?<x>.+)$|^(?:coloc|bot|poe|ponh|deix|put|make)\w* {The}(?<x>.+?) (?:em |na |in |no )?(?:tela cheia|tela inteira|full ?screen|maximizad[oa])$", Target),
        R("ui.mode", $@"^{Close} (?:a )?(?:aura|sua (?:janela|tela))$", _ => Mode("hidden")),
        R("windows.close", $@"^{Gone} (?<w>{Current})$|^{Gone} {The}{App}(?:{Window} (?:d[oa] |of )?)?(?<x>.+)$", m => PanelIn(m.Groups["x"].Value) is null && !Regex.IsMatch(m.Groups["x"].Value, @"\b(conversa|sessao|tudo|paine(l|is)|panels?|everything)\b") ? Target(m) : null),
        R("windows.focus", $@"^(?:(?:vai|va|volt\w+|troc\w+|mud\w+|altern\w+|pass\w+) (?:pr[ao]|para|ao?)|tr[ao][zg]\w*|foc\w+(?: n[oa])?|switch to|go to|focus(?: on)?|bring up) {The}(?:{Window} (?:d[oa] |of )?)?(?<x>.+?)(?: (?:pr[ao] frente|para frente|to the front))?$|^mostr\w+ a janela d[oa] (?<x>.+)$", m => PanelIn(m.Groups["x"].Value) is null ? Target(m) : null),

        // ---- Listas já mostradas
        R("list.reveal", $@"^(?:mostr\w+|{Open}|show)(?: {The}(?<n>{SpokenNumber.Ordinals}))? (?:n?a pasta|in (?:the |its )?folder)(?: d[oa] (?<n>{SpokenNumber.Ordinals}))?$|^(?:mostr\w+|{Open}) a pasta (?:dele|dela|desse arquivo|onde (?:ele )?(?:esta|ta))$", Item),
        R("list.open", $@"^(?:pode )?{Open} {The}(?:(?:numero|number|opcao|option|item|arquivo) )?(?<n>{SpokenNumber.Ordinals})(?: (?:arquivo|resultado|da lista|item|opcao|file|result|one|on the list))*$|^(?:pode )?{Open}(?: (?:el[ea]|ess[ea]|esse arquivo|isso|it|that|this))?$|^(?:{The})(?<n>primeir[oa]|segund[oa]|terceir[oa]|first one|second one|third one)$", Item),

        // ---- Configurações, pastas e programas
        R("settings.open", $@"^(?:{Open}|mostr\w+|vai (?:pr[ao]|para)|show|go to) {The}(?:(?:configurac\w+|ajustes|settings)(?: d(?:e|o|a|os|as) (?<p>.+))?|(?<p>.+) settings)$", m => new() { ["page"] = Aura.Core.Desktop.SettingsPages.Find(m.Groups["p"].Value) }),
        R("folders.open", $@"^(?:{Open}|mostr\w+|show) {The}(?:pasta|diretorio|folder)(?: (?:de|do|da|dos|das|chamada|named|called))?(?: {The}(?<x>.+))$|^(?:{Open}|show) {The}(?<x>.+) folder$|^(?:{Open}|mostr\w+|show) {The}(?<x>downloads?|documentos|documents|imagens|pictures|videos|musicas)$", m => new() { ["name"] = Trim(m.Groups["x"].Value) }),
        R("files.find", $@"^{Open} {The}(?<x>(?:arquivo|documento|planilha|apresentacao|foto|imagem|pdf|file|document|spreadsheet|presentation|photo|picture)\b.+)$", m => Files(m.Groups["x"].Value, strong: true, open: true)),
        R("programs.open", $@"^(?:pode )?{Open} (?<o>os |as )?{The}{App}(?<x>.+)$|^abr[oe]u?(?<x>s[tpk]\w+)$", m => Program(m)),
        R("programs.install", $@"^(?:instal[ae]\w*|install) {The}{App}(?<x>.+)$|^(?:baix\w+|download) {The}(?:programa|aplicativo|app|jogo|program|game) (?<x>.+)$", m => new() { ["name"] = Trim(m.Groups["x"].Value) }),

        // ---- Arquivos
        R("files.find", @"^(?:pode )?(?:procur\w+|localiz\w+|busc\w+|search(?: for)?|locate|look for) (?<x>.+)$", m => Files(m.Groups["x"].Value, strong: true, open: false)),
        R("files.find", @"^(?:ach[ae]\w*|encontr\w+|cade|onde (?:que )?(?:esta|ta|fica|estao|tao|foi parar)|find|where(?: is| are| s)|mostr\w+|show(?: me)?|lista\w*|quais(?: sao)?) (?<x>.+)$", m => Files(m.Groups["x"].Value, strong: false, open: false)),
    ];

    private static Dictionary<string, object> Flag(bool on) => new() { ["on"] = on };
    private static Dictionary<string, object> Target(Match m) => m.Groups["w"].Success || Regex.IsMatch(m.Groups["x"].Value, @"^(janela|window|ess[ae]|est[ae]|isso|this|it)( atual| janela)?$") ? [] : new() { ["name"] = Trim(m.Groups["x"].Value) };
    private static Dictionary<string, object> Item(Match m) => m.Groups["n"].Success ? new() { ["item"] = SpokenNumber.In(m.Groups["n"].Value.Replace(" one", "")) ?? 1 } : [];
    private static string Trim(string x) { var t = Tail().Replace(x, ""); return t.Length > 60 ? t[..60].Trim() : t; }

    private static Dictionary<string, object>? Program(Match m)
    {
        var name = Trim(m.Groups["x"].Value);
        // "abre os processos" é um painel; "abre o youtube.com" fica para quando houver navegação.
        if (PanelIn(name) is { } panel && panel != "clock") return null;
        if (name.Length < 2 || Regex.IsMatch(name, @"^(site|pagina|aba|tab|website|link|mao|boca|jogo|porta|conta)\b")) return null;
        var arguments = new Dictionary<string, object> { ["name"] = name };
        if (m.Groups["o"].Success) arguments["glued"] = true;        // "os potify": o artigo engoliu o "s" de Spotify
        return arguments;
    }

    /// <summary>"volume em 40", "aumenta para 60": um nível. "aumenta 20" é mudança, tratada na regra seguinte.</summary>
    private static Dictionary<string, object>? Volume(string s)
    {
        if (SpokenNumber.In(s) is not (>= 0 and var n)) return null;
        var direction = Direction(s); var absolute = direction == 0 || Regex.IsMatch(s, @"\b(para|pra|ate|to|maximo|minimo|metade|half|maximum|minimum)\b");
        return absolute ? new() { ["percent"] = n } : null;
    }
    private static Dictionary<string, object>? Change(string s)
    {
        var direction = Direction(s); if (direction == 0) return null;
        var step = SpokenNumber.In(s) ?? (Regex.IsMatch(s, @"\b(pouco|pouquinho|bit|little)\b") ? 5 : Regex.IsMatch(s, @"\b(muito|bastante|bem|lot)\b") ? 25 : 10);
        return new() { ["by"] = direction * step };
    }
    private static int Direction(string s) =>
        Regex.IsMatch(s, @"\b(aument\w+|sob[ea]|subir|mais (alto|volume)|menos baixo|louder|up|raise|increase)\b") ? 1 : Regex.IsMatch(s, @"\b(abaix\w+|baix\w+|diminu\w+|reduz\w*|menos (alto|volume)|quieter|down|lower|decrease)\b") ? -1 : 0;

    // ---- Arquivos: tira da frase o tipo e a época; o que sobra é o nome.
    private static readonly (string Kind, Regex Words)[] Kinds =
    [
        ("folder", W("pastas?|folders?")), ("sheet", W("planilhas?|excel|spreadsheets?")), ("slides", W("apresentac(?:ao|oes)|slides?|powerpoint|presentations?")), ("pdf", W("pdfs?")),
        ("image", W("fotos?|imagens|imagem|prints?|capturas? de tela|screenshots?|photos?|pictures?|images?")), ("video", W("videos?|gravac(?:ao|oes)|recordings?")), ("audio", W("musicas?|audios?|songs?|music")),
        ("zip", W("zips?|compactados?|zipados?")), ("document", W("documentos?|docs?|word|documents?")), ("any", W("arquivos?|files?")),
    ];
    /// <summary>O tipo de arquivo, quando o nome dito é só isso: "fotos" quer imagens, não arquivos chamados "fotos".</summary>
    internal static string? KindOnly(string name) => Kinds.FirstOrDefault(k => k.Words.Match(IntentRouter.Normalize(name)) is { Success: true } m && m.Length == IntentRouter.Normalize(name).Length).Kind;
    private static readonly (string When, Regex Words)[] Times =
    [
        ("today", W("(?:de |from )?(?:hoje|today)")), ("yesterday", W("(?:de |from )?(?:ontem|yesterday)")), ("lastweek", W("(?:d?a |from )?(?:semana passada|ultima semana|last week)")), ("week", W("(?:dessa|desta|essa|nessa|this|from this) (?:semana|week)")),
        ("lastmonth", W("(?:do |from )?(?:mes passado|ultimo mes|last month)")), ("month", W("(?:desse|deste|esse|nesse|this|from this) (?:mes|month)")), ("recent", W("(?:mais recentes?|recentes?|ultim[oa]s?|latest|most recent|recent|newest|last)")),
    ];
    private static readonly Regex Elsewhere = W("internet|web|online|google|youtube|noticias?|news|site|receitas?|restaurantes?|precos?|vou|vai|que|erros?|problemas?|janelas?|programas?|comandos?");
    private static readonly Regex Papers = W("curriculo|contrato|boleto|comprovante|relatorio|recibo|nota fiscal|orcamento|trabalho|resume|contract|invoice|receipt|report");

    private static Dictionary<string, object>? Files(string x, bool strong, bool open)
    {
        x = Tail().Replace(x, "");
        if (Elsewhere.IsMatch(x) || PanelIn(Lead().Replace(x, "")) is not null) return null;
        string? kind = null, when = null;
        foreach (var (k, words) in Kinds) if (kind is null && words.Match(x) is { Success: true } m) { kind = k; x = x.Remove(m.Index, m.Length); }
        foreach (var (t, words) in Times) if (when is null && words.Match(x) is { Success: true } m) { when = t; x = x.Remove(m.Index, m.Length); }
        if (!strong && kind is null && !Papers.IsMatch(x)) return null;
        for (string before = ""; before != x;) { before = x; x = Lead().Replace(x.Trim(), ""); }
        x = Regex.Replace(x, @"\s+(de|do|da|em|no|na|of|in|from)$", "").Trim();
        if (x.Length == 0 && kind is null or "any" && when is null) return null;
        var arguments = new Dictionary<string, object>();
        if (x.Length > 0) arguments["name"] = x.Length > 60 ? x[..60] : x;
        if (kind is not null and not "any") arguments["kind"] = kind;
        if (when is not null) arguments["when"] = when;
        if (open) arguments["open"] = true;
        return arguments;
    }

    private static Regex W(string words) => new($@"\b(?:{words})\b", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));
    [GeneratedRegex(@"^(?:(?:o|a|os|as|um|uma|the|my|meu|minha|meus|minhas|por|pelo|pela|pelos|pelas|de|do|da|dos|das|em|no|na|sobre|about|of|for|from|chamad[oa]s?|com (?:o )?nome(?: de)?|que se chama\w*|named|called|with)(?:\s+|$))+")] private static partial Regex Lead();
    [GeneratedRegex(@"(?: (?:ai|agora|ja|now|de novo|again|no computador|no pc|no windows|on my computer))+$")] private static partial Regex Tail();
}
