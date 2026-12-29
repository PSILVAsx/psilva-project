using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Intents;

/// <summary>Transforma fala em chamada de ferramenta. Null: não entendi.</summary>
public interface IIntentInterpreter
{
    ToolCall? Interpret(string text, string language);
    /// <summary>"Abre o Chrome e abaixa o volume": as ações, na ordem. Vazio: não entendi.</summary>
    IReadOnlyList<ToolCall> InterpretAll(string text, string language) => Interpret(text, language) is { } one ? [one] : [];
}

/// <summary>
/// Regras determinísticas em português e inglês. Resolvem os pedidos conhecidos na hora,
/// sem carregar modelo de linguagem. O modelo local (fase 3) entra só no que sobrar daqui.
/// </summary>
public sealed partial class IntentRouter(IVocabulary? vocabulary = null) : IIntentInterpreter
{
    private sealed record Rule(string Tool, Regex Pattern, Func<Match, Dictionary<string, object>?>? Arguments = null);
    // Uma regra cujos argumentos dão null não serve para a frase; a busca segue adiante.

    /// <summary>Nome falado do painel → identificador.</summary>
    private static readonly (string Pattern, string Id)[] Panels =
    [
        ("temperatura|temperature", "temperature"), ("processo|process|memoria|memory", "processes"),
        ("erro|error|alerta|alert|ocorrencia", "incidents"), ("disco|disk|ssd|armazenamento|storage|drive", "disks"),
        (@"diagnos\w*", "diagnosis"), ("hora|relogio|clock|time|data|date", "clock"), ("ajuda|comandos|help|commands", "help"),
        ("anotacao|anotacoes|note", "memory"), ("projetos|projects", "projects"), ("lembrete|reminder", "reminders"), ("noticia|news", "news"), ("meu dia|resumo do dia|my day", "day"), ("seguranca|security", "security"), ("limpeza|otimizacao|cleanup", "care"), ("quadro|board", "work"),
        ("sistema|computador|pc|maquina|system|computer|machine", "system"),
    ];

    // Da mais específica para a mais geral: "abre o gerenciador de discos" é um programa, não um painel.
    private static Rule[]? _all;
    private static Rule[] All => _all ??= [.. Companion, .. Reminding, .. Briefing, .. Scheduling, .. Mailing, .. Studio, .. Tuning, .. Working, .. Reading, .. Caring, .. Drawing, .. Remembering, .. Own, .. World, .. Desktop, .. Computer, .. Answering];

    private static readonly Rule[] Own =
    [
        R("session.end", @"^(cancela(r)?|cancele|para(r)?|pare|esquece|deixa (pra|para) la|nada( nao)?|cancel|stop|never ?mind|forget it)( (isso|tudo|agora|that|it|now))?$"),
        R("session.end", @"^((muito )?obrigad[oa]|valeu|so isso|e so|era so isso|tchau|ate (logo|mais)|pode descansar|encerr(a|e|ar) (a conversa|por aqui)|thanks?( you)?|that s all|goodbye|bye)( aura)?$"),
        R("vocabulary.learn", @"^(?:quando|se|sempre que) eu (?:disser|falar|dizer) (?<p>.+?) (?:quero dizer|significa|quer dizer|entenda|entende|faca|faz|e pra|e para) (?<m>.+)$", Phrase),
        R("vocabulary.learn", @"^(?:when|if|whenever) i say (?<p>.+?) (?:i mean|it means|that means|understand) (?<m>.+)$", Phrase),
        R("vocabulary.learn", @"^(?:aprenda|aprende|learn) que (?<p>.+?) (?:significa|quer dizer|e o mesmo que) (?<m>.+)$", Phrase),
        R("vocabulary.forget", @"^(?:esqueca|desaprenda|esquece|forget|unlearn) (?:o que e |a expressao |a palavra |the phrase |the word )(?<p>.+)$", m => new() { ["phrase"] = m.Groups["p"].Value }),

        R("brain.install", @"^(?:baix\w*|instal\w*|download|install) (?:o |seu |the |your )*(?:cerebro|brain)(?: local)?$"),
        R("brain.mode", @"^(?:(?:lig|ativ|us|entr|pass|volt|coloc|mud|fic|turn on|switch to|use)\w* )?(?:o |no |em |para |pro |pra |a |the )*(?:modo (?:rapido|turbo)|turbo|turbo mode|fast mode)(?: do cerebro)?$", _ => Mode("fast")),
        R("brain.mode", @"^(?:(?:lig|ativ|us|entr|pass|volt|coloc|mud|fic|turn on|switch to|use)\w* )?(?:o |no |em |para |pro |pra |a |the )*(?:modo automatico|automatic mode|auto mode)(?: do cerebro)?$|^(?:deslig|desativ|sai|turn off|leave)\w* (?:o |do |the )?(?:modo (?:rapido|turbo|leve)|(?:fast|turbo|light) mode)$", _ => Mode("auto")),
        R("brain.mode", @"^(?:(?:lig|ativ|us|entr|pass|volt|coloc|mud|fic|turn on|switch to|use)\w* )?(?:o |no |em |para |pro |pra |a |the )*(?:modo (?:leve|economico)|light mode)(?: do cerebro)?$", _ => Mode("light")),
        R("brain.remove", @"^(?:apag\w*|remov\w*|desinstal\w*|delete|remove|uninstall) (?:o |seu |the |your )*(?:cerebro|brain)(?: local)?$"),
        R("aura.off", @"^(?:(?:se |me )?(?:desativ|deslig|desligu)\w*(?: (?:se|voce|a aura|aura|por completo|completamente|tudo))*|(?:fech|encerr)\w* (?:(?:a )?aura )?(?:por completo|completamente)|sai\w* do segundo plano|(?:turn|shut) (?:yourself )?(?:off|down)(?: completely)?|turn yourself off|quit aura)$"),
        R("ui.mode", @"^(?:(?:fic|vai|va|entr|continu|rod)\w* )?(?:em|pro|para o|no|in|go to) (?:segundo plano|(?:the )?background)$", _ => Mode("hidden")),
        R("ui.clear", @"\b(limp(a|e|ar)|esvazi(a|e)|clear|clean)\b.*\b(tela|tudo|paine(l|is)|screen|everything|all|panels)\b|\b(fech|tir|remov)\w*\b.* (tudo|todos)\b|\b(close|remove|hide) (everything|all)\b|\b(so|apenas|somente|deixa so) o (nucleo|rosto)\b|\b(just|only) the (core|face)\b"),
        R("ui.mode", @"^(?:(?:sai|saia|sair|tira|tire|exit|leave)\w* (?:d[ao] |de |the )?(?:modo )?(?:tela cheia|tela inteira|full ?screen)|(?:(?:fic|vir|entr|abr|us|em|no|na|go) ?\w* )*(?:modo )?(?:janela|window(?: mode)?)|(?:diminu|reduz|encolh|shrink)\w* (?:a |sua |o |the )?(?:(?:sua )?tela|janela|window)(?: d[ao] aura)?|(?:deix|coloc|bot)\w* (?:a |sua )?(?:tela|janela)(?: d[ao] aura)? (?:menor|mais pequena))$", _ => Mode("window")),
        R("ui.mode", @"\b(modo (?:compacto|pop ?up)|fica(r)? pequen[ao]|compact mode)\b|^(?:(?:vir|fic|abr|entr|deix|coloc|us)\w* )?(?:(?:em|como|no|um|o|a|aura|de) )*pop ?up$|^minimi[sz]\w*( (a janela|a aura|the window))?$", _ => Mode("compact")),
        R("ui.mode", @"^((fica|entra|volta|voltar|vai|modo|em|na|pra|para|go|back|to) )*(completo|tela cheia|tela inteira|full ?screen|full mode)( mode)?$|^maximi[sz]\w*( (a janela|a aura|the window))?$", _ => Mode("full")),
        R("ui.mode", @"^(se )?(esconda|esconde|some da tela|hide)( (se|a janela|a tela|yourself|the window))?$", _ => Mode("hidden")),
        R("ui.mode", @"^(aparece|apareca|mostra(r)? a (tela|janela)|show (yourself|the window))$", _ => Mode("show")),
        R("ui.captions", @"\b(sem|desliga\w*|tira\w*|remov\w*|esconde\w*) (as |a )?legendas?\b|\b(no|hide|turn off|disable) (the )?(captions?|subtitles?)\b|\bcaptions? off\b", _ => new() { ["on"] = false }),
        R("ui.captions", @"\b(com|liga\w*|ativa\w*|mostra\w*) (as |a )?legendas?\b|\b(show|turn on|enable) (the )?(captions?|subtitles?)\b|\bcaptions? on\b", _ => new() { ["on"] = true }),
        R("ui.remove", @"^(?:pode )?(?:tir|remov|fech|escond|apag|close|remove|hide|dismiss)\w* (?:o |a |os |as |the )?(?:painel |paineis |panel )?(?:de |da |do |dos |das |of )?(?<x>.+)$",
            m => PanelIn(m.Groups["x"].Value) is { } id ? new() { ["panel"] = id } : null),
    ];

    private static readonly Rule[] Computer =
    [
        R("system.diagnose", @"^(?!(?:fal|diz|dig|vai|va|mais|speak|talk)\w*\b).*?(?:\bdiagnos\w*|\b(checagem|verificacao|check ?up) (completa|geral)\b|\b(travando|lento|lenta|devagar|engasgando|lagado|lagando|freezing|slow|lagging|stuttering)\b|\bfull check\b)"),
        R("system.temperature", @"\b(temperatura|temperature|esquent\w*|quente|superaquec\w*|overheat\w*|hot)\b"),
        R("system.incidents", @"\b(erros?|falhas?|problemas?|alertas?|ocorrencias?|tela azul|desligou sozinho|errors?|failures?|problems?|crash\w*|blue screen)\b"),
        R("system.processes", @"\b(processos?|programas?|aplicativos?|process(es)?|apps?|programs?)\b.*\b(process\w*|cpu|processador)\b", _ => new() { ["sort"] = "cpu" }),
        R("system.processes", @"\b(processos?|process(es)?)\b|\b(consumindo|gastando|usando|pesando|comendo|using|eating|hogging)\b.*\b(memoria|ram|memory)\b|\bo que (esta|ta) pesando\b", _ => new() { ["sort"] = "memory" }),
        R("system.disks", @"\b(ssds?|hds?|discos?|disks?|drives?|armazenamento|storage)\b|\bespaco\b.*\b(livre|sobr\w*|tenho|disponivel)\b|\bfree space\b"),
        R("system.overview", @"\b(como (esta|ta|vai|anda)|status|estado|saude|resumo|desempenho|how is|how s|health|performance)\b.*\b(computador|pc|maquina|sistema|computer|machine|system)\b|\b(uso|usage)\b.*\b(cpu|memoria|ram|gpu|memory)\b|\b(cpu|gpu|memoria|ram)\b|^(como |e |is )?(esse|este|meu|o|my|the) (computador|pc|computer)$"),
        // Só a hora de agora: "que horas começa o jogo" e "que dia é a entrega" perguntam outra coisa.
        R("clock.now", @"\bque horas?(?= (?:sao|sera|tem|temos|estao|deu|agora|ja|por favor)\b| eh?(?: agora)?$|$)|\bhoras sao\b|\bque dia(?= (?:do mes |da semana )?(?:(?:e|eh|estamos|foi|sera)(?: (?:hoje|agora|amanha))?|hoje(?: eh?)?)$| (?:do mes|da semana)$|$)|\bdata de hoje\b|\bwhat time(?= is it\b| it is\b| now\b|$)|\bwhat day(?= is (?:it|today)\b| it is\b|$)|\btoday s date\b|\bwhat s the (time|date)\b"),
        R("aura.help", @"\bo que (voce|vc|tu) (sabe|consegue|pode|faz)\b|\bquais (?:sao )?(?:os |seus )*comandos\b|^(?:ajuda|me ajuda|help|help me)$|\bwhat can you do\b"),
    ];

    public ToolCall? Interpret(string text, string language)
    {
        var clean = Normalize(text);
        if (clean.Length == 0) return null;
        // O vocabulário ensinado vale mais que as regras; um só nível, para não haver laço.
        var taught = vocabulary?.All.TryGetValue(clean, out _) == true; if (taught) text = clean = vocabulary!.All[clean];
        foreach (var rule in All)
            if (rule.Pattern.Match(clean) is { Success: true } m)
            {
                if (rule.Arguments is null) return Judge(new ToolCall(rule.Tool));
                if (rule.Arguments(m) is { } arguments) return Restore(Judge(new ToolCall(rule.Tool, arguments)), text);
            }
        return null;
        ToolCall Judge(ToolCall call) => call with { Sure = taught || Obvious(call, clean) };
    }

    public IReadOnlyList<ToolCall> InterpretAll(string text, string language)
    {
        IReadOnlyList<ToolCall> whole = Interpret(text, language) is { } one ? [one] : [];
        if (whole is [{ Tool: "reminder.add" } reminder] && After(text, reminder, language) is { } both) return both;
        if (whole.Count > 0 && Single(whole[0])) return whole;
        var parts = Joints().Split(text).Where(p => Normalize(p).Length > 0).ToArray(); if (parts.Length is < 2 or > 4) return whole;
        var calls = new List<ToolCall>();
        foreach (var part in parts)
        {
            // "Abre o Chrome e o Discord": a segunda parte herda o verbo.
            var call = Interpret(part, language) ?? (calls.Count > 0 && calls[^1].Tool is "programs.open" or "windows.close" && Bare().IsMatch(part) ? Interpret((calls[^1].Tool == "programs.open" ? "abre " : "fecha ") + part.Trim(), language) : null);
            // Só separa quando entende todas as partes. "Fecha o Word e me ajuda com um texto" não é uma janela chamada assim: vai para o cérebro.
            if (call is null && calls.Count > 0 && whole.Count > 0 && whole[0].Tool is "programs.open" or "windows.close" && Normalize(part).Split(' ').Length > 2) return [];
            // "Abre o Chrome e me lembra às três de ligar": daqui até o fim é do lembrete, que lê a frase inteira.
            if (call?.Tool == "reminder.add" && calls.Count > 0) return [.. calls, call];
            if (call is null || Single(call)) return whole;
            calls.Add(call);
        }
        return calls;
    }
    /// <summary>
    /// "Me lembra às seis de buscar a encomenda e coloca o som no mudo": o fim é uma ordem para agora. "De comprar pão e fechar a janela" continua sendo o lembrete: quem manda diz "fecha", e não "fechar".
    /// </summary>
    private ToolCall[]? After(string text, ToolCall reminder, string language)
    {
        if (Joints().Matches(text) is not { Count: > 0 } joints) return null; var cut = joints[^1]; var rest = text[(cut.Index + cut.Length)..]; var head = text[..cut.Index];
        if (Normalize(rest).Split(' ')[0] is not { Length: > 2 } verb || verb.EndsWith('r') || Interpret(rest, language) is not { Sure: true } call || !new[] { "volume.", "media.", "programs.open", "windows." }.Any(p => call.Tool.StartsWith(p, StringComparison.Ordinal))) return null;
        return Interpret(head, language)?.Tool == "reminder.add" ? [reminder with { Arguments = new Dictionary<string, object>(reminder.Arguments) { ["words"] = head } }, call] : null;
    }
    // O que guarda ou apaga leva a frase inteira; o que encerra não combina com mais nada.
    private static bool Single(ToolCall c) => c.Tool is "session.end" or "aura.off" or "map.home" or "diagram.draw" or "diagram.change" or "diagram.edit" || new[] { "minutes.", "focus.", "pc.", "reminder.", "memory.", "project.", "vocabulary.", "brain." }.Any(p => c.Tool.StartsWith(p, StringComparison.Ordinal));
    [GeneratedRegex(@"\s*[,;]\s*(?:e\s+|and\s+)?(?:depois\s+|também\s+|then\s+)?|\s+(?:e|and)\s+(?:depois\s+|também\s+|aí\s+|then\s+|also\s+)?|\s+depois\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Joints();
    [GeneratedRegex(@"^\s*(?:o|a|the)\s+\S+(?:\s+\S+)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Bare();

    /// <summary>Minúsculas, sem acento nem pontuação, sem o nome da AURA no início e sem palavras de cortesia.</summary>
    public static string Normalize(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                plain.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        var s = Spaces().Replace(plain.ToString(), " ").Trim();
        s = Name().Replace(s, "");
        s = Courtesy().Replace(s, " ");
        return Spaces().Replace(s, " ").Trim();
    }

    // A frase precisa ser só o nome do painel: "apaga os arquivos do disco" não é "fecha o painel de discos".
    public static string? PanelIn(string text) =>
        Panels.FirstOrDefault(p => Regex.IsMatch(text, $@"^(janela (de |do )?)?({p.Pattern})(s|es)?( panel| window)?$", RegexOptions.CultureInvariant)).Id;

    /// <summary>true: confirmação clara. false: recusa. null: não deu para saber.</summary>
    public static bool? YesOrNo(string text)
    {
        var s = Normalize(text);
        if (Regex.IsMatch(s, @"\b(nao|negativo|cancela\w*|para|pare|espera|melhor nao|no|nope|don t|cancel|stop|wait)\b")) return false;
        return Regex.IsMatch(s, @"^(sim|confirmo|confirmado|confirma|pode|isso|claro|com certeza|positivo|manda ver|yes|yeah|yep|sure|confirm|confirmed|go ahead|do it)\b") ? true : null;
    }

    // Sem RegexOptions.Compiled de propósito: compilar custava 0,9 s na primeira frase e 17 MB; interpretada, uma frase leva 0,3 ms.
    private static Rule R(string tool, string pattern, Func<Match, Dictionary<string, object>?>? arguments = null) =>
        new(tool, new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500)), arguments);
    private static Dictionary<string, object> Mode(string mode) => new() { ["mode"] = mode };
    private static Dictionary<string, object> Phrase(Match m) => new() { ["phrase"] = m.Groups["p"].Value, ["meaning"] = m.Groups["m"].Value };

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    // O reconhecedor às vezes escreve "Aura" como "Ora", "Hora," ou "Laura" quando ela abre a frase.
    [GeneratedRegex(@"^((ei|oi|ola|hey|hi|ok) )?(aura|laura|ora|oura|auro|auora|aurea|haura)\b ?")] private static partial Regex Name();
    [GeneratedRegex(@"\b(por favor|por gentileza|please|pra mim|para mim|for me)\b")] private static partial Regex Courtesy();
}
