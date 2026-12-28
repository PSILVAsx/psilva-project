using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Pedidos sobre lugares, rotas, tempo e terremotos.</summary>
public sealed partial class IntentRouter
{
    private const string Map = "(?:mapa|globo|map|globe)", On = @"(?:n[oa]|em|on|in)", To = "(?:ate|para|pra|pro|ao?|to)", Article = @"(?:(?:o|a|os|as|um|uma|the|an) )?";

    private static readonly Rule[] World =
    [
        R("map.close", $@"^(?:fech|tir|escond|sai|remov|close|hide)\w* (?:o |do |the )?{Map}$"),
        R("map.show", $@"^(?:(?:abr|mostr|ver|quero ver|open|show)\w*(?: ver| me)? )?(?:o |the )?{Map}(?: mundi| do mundo| terrestre| da terra)?$|^(?:(?:mod[oe]|ativ\w*|abr\w*|lig\w*) )*(?:o )?olho de deus$|^(?:mostr\w*|show)(?: me)? (?:o mundo|a terra|o planeta|the world|the earth)$", _ => []),
        R("map.view", $@"^(?:(?:mostr|mud|troc|coloc|bot|volt|ver|show|switch)\w* )?(?:(?:para|pra|pro|em|com|no|o|a|as|modo|vista|visao|imagem|imagens|de|to|the) )*(?<v>satelite|ruas|satellite|streets?)(?: (?:{On} )?{Map}| view| mode)?$", m => new() { ["view"] = m.Groups["v"].Value.StartsWith("sat", StringComparison.Ordinal) ? "satellite" : "streets" }),
        R("map.zoom", $@"^(?:aproxim\w*|cheg\w* mais perto|zoom in|zoom|(?:da|de|dar) (?:um )?zoom|aument\w* o zoom|closer)(?: mais)?(?: (?:o|no|the) {Map})?$", _ => new() { ["by"] = 2.0 }),
        R("map.zoom", $@"^(?:afast\w*|zoom out|(?:diminu\w*|tir\w*) o zoom|mais longe|farther)(?: mais)?(?: (?:o|no|the) {Map})?$", _ => new() { ["by"] = -2.0 }),
        R("map.forgetHome", @"^(?:esquec\w*|apag\w*|forget|delete) (?:onde (?:eu )?moro|(?:o )?meu endereco|a minha casa|my (?:address|home)|where i live)$"),
        R("map.home", @"^(?:(?:eu )?moro (?:em|na|no)|(?:a )?minha casa (?:fica|e|esta)(?: (?:em|na|no))?|(?:o )?meu endereco e(?: (?:em|na|no))?|i live (?:in|at|on)|my (?:home|house|address) is(?: (?:in|at|on))?) (?<p>.+)$", Where),

        R("camera.connect", @"^(?:quero |vamos |pode )?(?:(?:re)?conect|integr|configur|vincul|connect|set up)\w* (?:as? |the )?cameras?(?: (?:ao vivo|publicas?|do mapa|do youtube|live))*$"),
        R("camera.disconnect", @"^(?:desconect|apag|remov|esquec|disconnect|delete)\w* (?:a chave d)?(?:as? |the )?cameras?(?: (?:ao vivo|publicas?|do youtube))*(?: key)?$"),
        R("camera.close", @"^(?:fech|tir|escond|par|close|hide|stop)\w* (?:de mostrar )?(?:as? |essa |the |this )?cameras?(?: (?:ao vivo|da tela))*$"),
        R("camera.show", $@"^(?:(?:(?:me )?(?:mostr|abr|coloc|bot|ach|procur|busc|tem|ha|show|open|find)\w*|quero ver|ver|is there|are there)(?: me)? )?(?:(?:a|as|o|uma?|umas|alguma|the|any) )*(?:live )?(?:cameras?|webcams?)(?: (?:ao vivo|publicas?|live|agora|em tempo real))* (?:(?:{On}|d[eoa]s?|of|from) (?:o |a |the )?(?<p>.+?)|(?<p>daqui|aqui|here))(?: (?:ao vivo|agora|live|right now))?$",
            m => Regex.IsMatch(m.Groups["p"].Value, @"\b(?:obs|computador|pc|notebook|celular|telefone|iphone|teams|zoom|meet|reuniao|live|vizinh\w*|segundo plano|seguranca|carro|canon|sony|nikon|computer|phone|laptop)\b") ? null : Regex.IsMatch(m.Groups["p"].Value, "^(?:aqui|la|daqui|ali|here|there)$") ? [] : Where(m)),

        R("map.route", $@"^(?:(?:trac|faz|faca|calcul|mostr|me d|qual|abr|show|get)\w* )?(?:(?:e|a|o|me|the|uma?) )*(?:melhor )?(?:rota|caminho|trajeto|route|directions|way)(?: (?:de carro|by car))?(?: (?:de|do|da|from) (?<f>.+?))? {To} {Article}(?<t>.+)$", Trip),
        R("map.route", $@"^como (?:e que )?(?:eu )?(?:faco para |faco pra )?(?:cheg\w+|vou)(?: (?:de|do|da) (?<f>.+?))? (?:em|no|na|{To}) {Article}(?<t>.+)$|^how do i get to (?:the )?(?<t>.+)$", Trip),
        R("map.route", $@"^(?:quanto tempo|quantos minutos)(?: (?:eu )?(?:leva|levo|demora|demoro|da|e))?(?: de carro)?(?: (?:de|do|da) (?<f>.+?)| daqui)? {To} {Article}(?<t>.+)$|^(?:how long|how far)(?: (?:is it|does it take))?(?: from (?<f>.+?))? to (?:the )?(?<t>.+)$", m => m.Groups["t"].Value.Contains("entreg", StringComparison.Ordinal) ? null : Trip(m)),
        R("map.route", $@"^(?:qual (?:e )?(?:a )?)?(?:distancia|distance) (?:de|do|da|entre|from|between) (?<f>.+?) (?:{To}|e|and) {Article}(?<t>.+)$", Trip),

        R("map.near", @"^(?:(?:ach|encontr|procur|busc|mostr|list|quais|qual|onde|existe|tem|ha|find|show|is there|are there|where)\w*(?: (?:que|fica|ficam|tem|e|sao|is|are|me|a|o|as|os|um|uma|uns|umas|algum|alguma|alguns|algumas|the|any|some))* )?(?<w>.+?)(?: (?:mais|que (?:fica|esteja|esta)))? (?:perto|proxim[ao]s?|near ?by|near|close to)(?: (?:(?:de|do|da|a|ao) )?(?<p>.+))?$",
            m => m.Groups["w"].Value is "musica" or "a" or "o" or "mais" || Regex.IsMatch(m.Groups["w"].Value, @"^(?:que|quando|se|esta|estou)\b") ? null : m.Groups["p"].Success ? new() { ["what"] = m.Groups["w"].Value, ["place"] = m.Groups["p"].Value } : new() { ["what"] = m.Groups["w"].Value }),
        R("map.show", $@"^(?:(?:mostr|ach|localiz|procur|coloc|abr|ver|encontr|show|find|open)\w*(?: me| ver)? )?{Article}(?<p>.+?) (?:no|on the) (?:mapa|globo|map|globe)$|^(?:onde (?:e que )?(?:fica|ficam|se localiza)|localiz\w+|voa\w* (?:ate|para|pra|pro)|where is|fly to) {Article}(?<p>.+)$", m => m.Groups["p"].Value is var p && Regex.IsMatch(p, @"\b(?:arquivo|pasta|documento|botao|file|folder)\b") ? null : Where(m)),

        R("web.lookup", @"^(?:pesquis|procur|busc|consult|olh|look|search|google)\w* (?:(?:ai|por|sobre|na|no|a|o|in|on|the|for|up|me) )*(?:wikipedia|internet|web)(?: (?:sobre|por|for|about))? (?<q>.+)$|^(?:pesquis\w+|look up)(?: (?:ai|sobre|por|about))* (?<q>.+?)(?: (?:na|no|on|in)(?: the)? (?:wikipedia|internet|web))?$",
            m => Regex.IsMatch(m.Groups["q"].Value, @"\b(?:arquivos?|pastas?|documentos?|fotos?|files?|folders?|photos?)\b") ? null : new() { ["query"] = m.Groups["q"].Value }),
        R("map.quakes", @"\b(?:terremotos?|sismos?|tremores|earthquakes?)\b.*\b(?:hoje|agora|recentes?|mundo|mapa|globo|today|now|recent|world)\b|\b(?:teve|houve|mostr\w*|quais|ultimos|any|show|latest)\b.*\b(?:terremotos?|sismos?|earthquakes?)\b"),
        R("weather.now", @"^(?:(?:e |me )?(?:como|qual|mostr\w*|diz|ver|what|how|show)(?: (?:e|s|is|esta|ta|vai|estar|ser|sera|fica|me|a|the))* )?(?:(?:o|a|the) )?(?:previsao(?: do tempo)?|clima|tempo|weather(?: forecast)?|forecast)(?<r>(?: .+)?)$", m => Forecast(m.Groups["r"].Value)),
        R("weather.now", @"^(?:sera que |(?:(?:me )?(?:diz|diga|fala|conta|veja|ve)|tell me) (?:se|if) (?:it )?)?(?:(?:vai|esta|ta|will it|is it) (?:chov\w*|rain\w*|(?:fazer |estar )?(?:muito )?(?:frio|calor|sol|cold|hot|sunny)))(?<r>(?: .+)?)$", m => Forecast(m.Groups["r"].Value)),
        R("weather.now", @"^(?:qual (?:e )?a |what s the )?(?:temperatura|temperature)(?<r> (?:la fora|na rua|outside|hoje|amanha|em .+|in .+))$|^(?:quantos graus)(?: (?:esta|faz|ta|fazendo))*(?<r>(?: .+)?)$", m => Forecast(m.Groups["r"].Value)),
    ];

    private static Dictionary<string, object>? Where(Match m) => new() { ["place"] = m.Groups["p"].Value };
    private static Dictionary<string, object>? Trip(Match m)
    {
        var a = new Dictionary<string, object> { ["to"] = m.Groups["t"].Value };
        if (m.Groups["f"].Success) a["from"] = m.Groups["f"].Value;
        return a;
    }

    private static readonly string[] Days = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"], WeekPt = ["dom", "seg", "ter", "qua", "qui", "sex", "sab"];
    private const string Week = @"\b(?:(?:n[oa]|para|pra|pro|on|for|this|ess[ae]|est[ae]|de|do|da|a|o) )*(?<d>domingo|segunda|terca|quarta|quinta|sexta|sabado|sunday|monday|tuesday|wednesday|thursday|friday|saturday)(?: feira)?(?: que vem)?\b";

    // O que sobra depois de "tempo": dia e lugar. Qualquer outra coisa ("tempo de entrega") não é previsão.
    private static Dictionary<string, object>? Forecast(string rest)
    {
        var a = new Dictionary<string, object>(); var s = rest.Trim();
        if (Regex.IsMatch(s, @"\b(?:computador|pc|processador|cpu|gpu|placa|maquina|computer)\b")) return null;
        if (Regex.IsMatch(s, @"\bdepois de amanha\b|\bday after tomorrow\b")) a["day"] = "after"; else if (Regex.IsMatch(s, @"\b(?:amanha|tomorrow)\b")) a["day"] = "tomorrow";
        else if (Regex.Match(s, Week) is { Success: true } w) a["day"] = Days[Array.FindIndex(Days, d => d == w.Groups["d"].Value || WeekPt[Array.IndexOf(Days, d)] == w.Groups["d"].Value[..3])];
        s = Regex.Replace(Regex.Replace(s, @"\b(?:para |pra |for )?(?:depois de amanha|(?:the )?day after tomorrow)\b", " "), Week, " ");
        s = Regex.Replace(s, @"\b(?:(?:para |pra |de |for )?(?:hoje|amanha|today|tomorrow)|agora|la fora|na rua|now|outside|right now|like)\b", " ").Trim(); s = Spaces().Replace(s, " ");
        if (s.Length == 0) return a;
        if (Regex.Match(s, @"^(?:em|no|na|in|at) (?:o |a |the )?(?<p>.+)$") is not { Success: true } m || Regex.IsMatch(m.Groups["p"].Value, @"\b(?:projeto|sprint|equipe|time|reuniao)\b")) return null;
        a["place"] = m.Groups["p"].Value; return a;
    }
}
