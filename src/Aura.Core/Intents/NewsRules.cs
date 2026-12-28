using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Só os pedidos de notícia que não deixam dúvida. Qualquer outro jeito de pedir é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Papers_ = "(?:noticias?|manchetes?|noticiario|jornal|news|headlines?)", Item_ = "(?:noticia|materia|manchete|story|headline)";

    // Uma lista maior precisa das vírgulas, que aqui já se perderam: vai para o cérebro.
    private const string Topic_ = @"(?:(?:de|do|da|dos|das|sobre|about|on) (?:(?:o|a|os|as|the) )?)?(?<t>[^\W\d]+(?: e (?:(?:de|do|da|dos|das) )?[^\W\d]+)?)";

    private static readonly Rule[] Reading =
    [
        R("news.today", $@"^(?:(?:quais|qual|me|mostr\w*|le|leia|ler|ver|quero|ouvir|conta|da|diz|fala|tem|show|read|tell|give) )*(?:(?:as|the) )?{Papers_} (?:(?:do|de|da|dos|das|sobre|on|about) )?(?:(?:os|as) )?(?:meus|minhas|my) (?:assuntos|temas|interesses|topicos|topics|interests)(?: (?:de hoje|hoje|agora|today))?$", _ => new() { ["topic"] = "meus" }),
        R("news.follow", $@"^(?:acompanh\w*|siga|segue|follow) (?:(?:as|the) )?{Papers_} {Topic_}(?: (?:pra|para) mim| for me)?$", m => new() { ["topics"] = m.Groups["t"].Value, ["mode"] = "add" }),
        R("news.follow", $@"^(?:par[ae]|pode parar|deix\w*|stop) (?:de )?(?:acompanhar|seguir|following) (?:(?:as|the) )?{Papers_} {Topic_}$", m => new() { ["topics"] = m.Groups["t"].Value, ["mode"] = "remove" }),
        R("news.next", $@"^(?:(?:le|leia|me da|quero|mostr\w*|read|show) )?(?:(?:as |the )?(?:mais|proximas|outras|more|next|other)) {Papers_}$"),
        R("news.today", $@"^(?:(?:quais|qual|me|mostr\w*|le|leia|ler|ver|quero|ouvir|saber|conta|da|diz|fala|tem|what|show|read|tell|give|s|are|is) )*(?:sao |foram )?(?:(?:as|os|o|a|the|minhas|ultimas|principais|algum|alguma|latest|top|today s|today) )*{Papers_}(?<r>(?: (?:do dia|de hoje|hoje|agora|da manha|da noite|desta manha|mais importantes|principais|recentes|do brasil|today|now|right now))*)(?: (?:de|do|da|dos|das|sobre|about|on) (?:(?:o|a|os|as|the) )?(?<t>.+?))?(?: (?:de hoje|hoje|agora|today))?$",
            m => m.Groups["t"] is { Success: true, Value: var t } ? Regex.IsMatch(t, $@"\b(?:{Talk})\b") || t.Split(' ').Length > 4 ? null : new() { ["topic"] = t } : []),
        R("news.today", @"^(?:o que (?:esta|ta) (?:acontecendo|rolando)|o que (?:aconteceu|rolou)|what s (?:happening|going on))(?: (?:hoje|agora|de importante|today|now))*(?: (?:no|in the) (?<t>mundo|brasil|world))(?: (?:hoje|agora|today|now))*$", m => new() { ["topic"] = m.Groups["t"].Value }),
        R("news.more", $@"^(?:(?:me )?(?:fal|cont|diz|diga|expli|detalh|le|tell|read)\w*(?: me)?(?: (?:mais|melhor|more))?(?: (?:sobre|de|da|do|about))?) (?:(?:a|essa|the|that) )?(?:{Item_} )?(?:numero )?(?<n>{SpokenNumber.Ordinals})(?: {Item_}| one)?$|^(?:me )?(?:fal|cont|diz|tell)\w*(?: me)? (?:mais|more) (?:sobre|da|about) (?:essa |a |that |the )?{Item_}(?: (?:do|da|de|sobre|about) (?<n>.+))?$", Story),
        R("news.open", $@"^(?:pode )?{Open} (?:(?:a|o|essa|the|that) )?(?:{Item_}(?: (?:numero )?(?<n>{SpokenNumber.Ordinals}))?|(?<n>{SpokenNumber.Ordinals}) {Item_}|{Item_} (?:do|da|de|sobre|about) (?<n>.+))(?: inteira| completa| no navegador)?$", Story),
    ];

    private static Dictionary<string, object> Story(Match m) => m.Groups["n"].Success ? new() { ["which"] = m.Groups["n"].Value } : [];
}
