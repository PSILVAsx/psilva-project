namespace Aura.Core.Intents;

/// <summary>E-mail e Teams, só quando a frase inteira é o pedido. "O que respondo para a Ana?" é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Mail_ = "(?:e ?mails?|correio|inbox|caixa de entrada)", Teams_ = "(?:teams|times)";

    private static readonly Rule[] Mailing =
    [
        R("microsoft.connect", @"^(?:quero |vamos |pode )?(?:(?:re)?conect|integr|lig|configur|vincul|connect|link|set up)\w* (?:(?:o|a|meu|minha|com|no|na|ao|the|my|to|aura|se) )*(?:(?:conta|account)(?: d[aeo])? )?(?:outlook|teams|microsoft|office|empresa|trabalho|work account)(?: (?:e|and) (?:o |the )?(?:outlook|teams))?(?: da empresa)?$"),
        R("microsoft.disconnect", @"^(?:desconect|desvincul|disconnect|unlink)\w* (?:(?:o|a|meu|minha|the|my) )*(?:(?:conta|account)(?: d[aeo])? )?(?:outlook|teams|microsoft|empresa|work account)$"),
        R("gmail.connect", @"^(?:quero |vamos |pode )?(?:(?:re)?conect|integr|lig|configur|vincul|connect|link|set up)\w* (?:(?:o|a|meu|minha|com|no|na|ao|the|my|to|aura|se|conta do|e ?mail do) )*gmail$"),
        R("brain.usage", @"^(?:como (?:estao|esta|anda|andam)|mostr\w*|quanto (?:eu )?(?:usei|gastei)|show|how are) (?:(?:o|os|a|as|do|dos|the|my|consumo|uso|usage) )*(?:provedor(?:es)?|providers?|ai providers)(?: (?:de|da) (?:ia|inteligencia|internet))?$"),
        R("brain.providers", @"^(?:quero |vamos |pode )?(?:abr\w*|gerenci\w*|configur\w*|cadastr\w*|ger\w*|adicion\w*|open|manage) (?:(?:o|os|um|novo|the|my) )*(?:provedor(?:es)?|providers?|ai providers)(?: (?:de|da) (?:ia|inteligencia|internet))?$"),
        R("brain.providers", @"^(?:quero |vamos |pode )?(?:(?:re|des)?conect|(?:des)?lig|configur|connect|disconnect|link|set up)\w* (?:(?:o|a|com|no|na|ao|the|my|to|ajuda|help|do|from) )*(?:groq|grok|groc|groque|grock)$"),
        R("gmail.disconnect", @"^(?:desconect|desvincul|disconnect|unlink)\w* (?:(?:o|a|meu|the|my|conta do) )*gmail$"),
        R("mail.list", $@"^(?:(?:tem|tenho|chegou|ha|algum|quais|quantos|mostr\w*|ver|ve|list\w*|checa\w*|olha\w*|abr\w*|any|show|check|do i have|what)(?: (?:sao|algum|os|o|a|me|meus?|minha|eu|tenho|my|the|any|new|are))* )(?:{Mail_})(?: (?<w>nov[oa]s?|nao lid[oa]s?|new|unread|importantes?|important|de hoje|hoje|today))?(?: pra mim| para mim| for me)?$",
            m => new() { ["what"] = m.Groups["w"].Value switch { "importante" or "importantes" or "important" => "important", "de hoje" or "hoje" or "today" => "today", _ => "unread" } }),
        R("mail.read", $@"^(?:le|leia|ler|resum\w*|abr\w*|read|summarize|open) (?:pra mim |para mim |me )?(?:(?:o|the) )?(?<n>{SpokenNumber.Ordinals}) {Mail_}$", m => SpokenNumber.Ordinal(m.Groups["n"].Value) is > 0 and var n ? new() { ["position"] = (double)n } : []),
        R("chat.show", $@"^(?:(?:tem|tenho|chegou|quais|mostr\w*|ver|ve|list\w*|checa\w*|olha\w*|any|show|check|what)(?: (?:sao|algum|alguma|as|os|o|a|me|minhas|eu|my|the|new|are|s))* )(?:(?:mensage(?:m|ns)|conversas?|novidades?|recados?|messages?|chats?)(?: novas?| new)? )?(?:n[oa]|d[oa]|in|on|from) {Teams_}$"),
    ];
}
