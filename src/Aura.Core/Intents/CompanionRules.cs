using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Ata, modo foco, avisos do computador, hora no mundo e pedidos sobre a própria conversa.</summary>
public sealed partial class IntentRouter
{
    private static readonly Rule[] Companion =
    [
        R("session.repeat", @"^(?:(?:pode )?(?:repet[ei]\w*|fal[ae] de novo|diz de novo|diga de novo|repeat|say (?:that|it) again)(?: (?:isso|ai|de novo|o que (?:voce|vc) (?:disse|falou)|a ultima|that))*|(?:o )?que (?:foi que )?(?:e que )?(?:voce|vc) (?:disse|falou)|what did you say)$"),
        R("aura.space", @"^(?:quanto (?:(?:de |em |no )?(?:espaco|disco) )*(?:e que )?(?:voce|vc|a aura) (?:ocupa|gasta|usa|consome)|how much (?:disk )?space do you (?:use|take)(?: up)?)(?: (?:de |em |no |do )?(?:espaco|disco|disk))?$"),
        R("text.copy", @"^(?:pode )?(?:copi[ae]r?|copy) (?:(?:isso|isto|ai|a|essa|sua|o|esse|this|that|the|your|ultima|last) ?)*(?:resposta|texto|mensagem|answer|text|message)?(?: (?:ai|pra eu colar|para eu colar|so i can paste it))?$"),
        // "Resume o que eu copiei" não deixa dúvida; o resto, com nome de arquivo no meio, o cérebro entende melhor.
        R("document.read", @"^(?:resum\w*|expliq\w*|explic\w*|le|leia|ler|analis\w*|traduz\w*|traduza|summari[sz]e|explain|read|translate) (?:(?:pra mim|o|the|esse|este|this) )*(?:que (?:eu )?copiei|texto (?:que (?:eu )?)?copi(?:ei|ado)|text i copied|copied text|what i copied)(?: .*)?$", _ => new() { ["from"] = "copied" }),
        R("document.read", @"^(?:(?:o que|oque) (?:esta|ta|tem) escrito|(?:me )?(?:le|leia|ler|resum\w*|expliq\w*|traduz\w*|traduza)(?: (?:pra|para) mim)?(?: o que (?:esta|ta|tem)(?: escrito)?| o texto)?|what does it say|read(?: what's| the text)?) (?:na|da|a|on|on the|the) (?:minha |my )?(?:tela|janela|screen|window)(?: .*)?$", _ => new() { ["from"] = "screen" }),
        // "Para de falar" encerra a fala e a conversa; o som do computador é outra coisa.
        R("session.end", @"^(?:(?:pode )?(?:par[ae]|parar) de falar|(?:pode )?parar|cala (?:a |essa )?boca|(?:fica|fique) quiet[oa]|chega(?: disso)?|ja (?:chega|deu)|valeu (?:demais|mesmo|aura)|muito obrigad[oa](?: mesmo)?|obrigad[oa] (?:mesmo|por enquanto)|(?:be quiet|shut up|stop talking))$"),
        R("mic.off", @"^(?:desl?ig\w*|desativ\w*|mut\w*|silenci\w*|fech\w*|turn off|disable|mute) (?:o |seu |the |your )*(?:microfone|mic|microphone)$|^(?:par[ae] de|nao) me (?:ouvir|escutar)$"),

        R("minutes.start", @"^(?:(?:pode )?(?:comec|inici|abr|faz|faca|fazer|cri|ger|start|take|begin)\w*(?: a fazer)?|quero(?: fazer)?|vamos(?: fazer| comecar)?) (?:(?:a|uma|the|nova) )*(?:ata|minutes|meeting minutes)(?: (?:(?:da|de|do|dessa|desta|sobre|of|for|about) )?(?:(?:a|o|the) )?(?<t>.+))?$|^(?:anot[ae]|transcrev[ae]|registr[ae]) (?:a|essa|esta|toda a|tudo n?(?:a|essa|esta)) (?:reuniao|conversa)$|^modo (?:ata|reuniao)$",
            m => m.Groups["t"].Success && !Regex.IsMatch(m.Groups["t"].Value, "^(?:reuniao|conversa|meeting|agora|now)$") ? new() { ["title"] = Regex.Replace(m.Groups["t"].Value, "^reuniao (?:de |do |da |sobre |com )?(?=.)", "") } : []),
        R("minutes.stop", @"^(?:encerr|termin|finaliz|conclu|par|end|finish)\w* (?:a |essa |the )?(?:ata|minutes)$"),
        R("minutes.open", @"^(?:abr|mostr|ver|le|open|show)\w* (?:a |minha |the |last |ultima )*(?:ata|minutes)(?: (?:da (?:ultima )?reuniao|de hoje|anterior))?$"),

        R("english.stop", @"^(?:encerr|termin|finaliz|par|acab|cancel|stop|end|finish)\w* (?:(?:com|o|a|de|the|english) )*(?:treino|treinar|pratica|aula|practice|lesson)(?: (?:de |do |in )?(?:ingles|english))?$"),
        R("english.practice", @"^(?:(?:vamos|vem|bora|quero|queria|gostaria de|preciso|pode|me ajuda a|i want to|i d like to|let s|let me|can we|help me) )*(?:pratic|trein|convers|falar|practice|train)\w* (?:(?:um pouco|um pouquinho|o|a|de|em|meu|minha|comigo|com voce|my|some|in) )*(?:ingles|english)(?: comigo| com voce| with me| with you)?(?: (?:sobre|para|pra|como se fosse|about|for|as if it were) (?:(?:uma|um|a|an|o|the) )?(?<t>.+))?$|^(?:me |pode me )?entrevist\w* (?:comigo )?em ingles(?: (?:para|pra) (?<job>.+))?$",
            m => m.Value.Contains("entrevist", StringComparison.Ordinal) && !m.Groups["t"].Success ? new() { ["about"] = "entrevista de emprego" + (m.Groups["job"].Success ? " para " + m.Groups["job"].Value : "") } : m.Groups["t"].Success ? new() { ["about"] = m.Groups["t"].Value } : []),

        R("focus.stop", @"^(?:(?:desl?ig|desativ|encerr|par|sai|cancel|termin|turn off|stop|end)\w* (?:d?o |the )?(?:modo )?(?:foco|pomodoro|focus)(?: mode)?)$"),
        R("focus.left", @"^(?:quanto (?:tempo )?falta|how (?:much time|long)(?: is)? left)(?: (?:do|no|para|pro|pra|de|in|of|o|acabar|terminar|fim|the))* (?:modo )?(?:foco|pomodoro|focus)(?: mode)?(?: acabar| terminar)?$|^quant[oa]s? (?:tempo |minutos? )?(?:(?:ainda|eu|mais|me) )*(?:tenho|falta|faltam|resta|restam) (?:.* )?(?:foco|focad[oa]|concentrad[oa]|concentracao)$"),
        R("focus.start", @"^(?:(?:lig|ativ|entr|inici|comec|quero|coloc|start|turn on)\w* )?(?:(?:o|em|no|um|the|a) )*(?:modo (?:de )?foco|pomodoro|focus mode)(?: (?:de|por|durante|for) (?<n>.+?) ?(?:minutos?|min|minutes?))?(?: (?:em|no|na|para|pra|on|to) (?<o>.+))?$|^(?:quero |vou |preciso )(?:me )?(?:focar|concentrar)(?: (?:por|durante) (?<n>.+?) (?:minutos?|min))?(?: (?:em|no|na) (?<o>.+))?$",
            m => { var a = new Dictionary<string, object>(); if (m.Groups["n"].Success) { if (SpokenNumber.In(m.Groups["n"].Value) is not { } n || n < 5) return null; a["minutes"] = (double)n; } if (m.Groups["o"].Success) a["on"] = m.Groups["o"].Value; return a; }),

        R("pc.alertOff", @"^(?:desl?ig|desativ|cancel|par|tir|turn off|stop)\w* (?:de )?(?:os? |the |me )*(?:avis(?:o|os|ar)|alertas?|warnings?|alerts?) (?:d[eao]s? |sobre )?(?:temperatura|memoria|computador|pc|processador|placa(?: de video)?|temperature|memory)$"),
        R("pc.alert", @"^(?:me )?(?:avis|alert|warn|tell|let)\w*(?: me)?(?: know)? (?:se|quando|caso|if|when) (?:a |o |the )?(?:temperatura d[ao] |uso d[ao] )?(?<w>processador|cpu|processor|placa(?: de video)?|gpu|graphics card|memoria|ram|memory)(?: temperature)? (?:(?:estiver|ficar|for|chegar|pass|subir|ultrapass|bater|goes?|gets?|is|hits?)\w* )(?:(?:de|dos|a|em|acima|mais|above|over|past|to) )*(?<n>.+?)(?: (?:graus|por cento|percent|degrees|celsius))?$",
            m => SpokenNumber.In(m.Groups["n"].Value) is { } n and >= 30 ? new() { ["what"] = m.Groups["w"].Value[..2] switch { "me" or "ra" => "memory", "pr" or "cp" => "cpu", _ => "gpu" }, ["limit"] = (double)n } : null),

        R("pc.guard", @"^(?:(?<off>par[ae]|pode parar|desl?ig\w*|desativ\w*|stop)(?: de)? (?:vigi\w+|cuidar d\w+|ficar de olho n\w+|a vigia d\w+|o vigia d\w+|watching|guarding)|(?<on>vigi[ae]|fi(?:ca|que) de olho n[oa]|watch|guard|keep an eye on)) ?(?:(?:o|a|no|na|meu|my|the) )*(?:pc|computador|maquina|computer)$",
            m => new() { ["mode"] = m.Groups["off"].Success ? "off" : "on" }),
        R("pc.guard", @"^(?:silenci\w*|cal[ae]|paus\w*|ignor\w*|snooze|mute|silence) (?:(?:o|os|esse|esses|the) )?(?:avis(?:o|os)|alertas?|vigia|alerts?|warnings?)(?: (?:do|da|of the) (?:pc|computador|maquina|computer))?(?: (?:por|durante|for) (?<n>.+?) ?(?<u>horas?|minutos?|hours?|minutes?))?$",
            m => { var a = new Dictionary<string, object> { ["mode"] = "quiet" }; if (m.Groups["n"].Success) { if (SpokenNumber.In(m.Groups["n"].Value) is not { } n || n < 1) return null; var minutes = m.Groups["u"].Value.StartsWith('h') ? n * 60 : n; if (minutes is < 5 or > 1440) return null; a["minutes"] = (double)minutes; } return a; }),
        R("pc.guard", @"^(?:(?:me )?(?:da|de|mostr\w*|quais (?:sao )?|quero|give me|show)(?: me)? )?(?:(?:os|mais|the|more) )*(?:detalhes?|details?)(?: (?:do|desse|deste|sobre o|of the|about the) (?:ultimo )?(?:aviso|alerta|warning|alert))?$", _ => new() { ["mode"] = "details" }),

        // Só o que é sobre ela: "está tudo bem com o computador?" é o diagnóstico.
        R("aura.check", @"^(?:o que|quais? (?:coisas?|pedidos?)|what)(?: foi que| that)? (?:(?:falh\w+|deu erro|failed)(?: (?:hoje|em voce|com voce|contigo|na aura|today|in you))*|(?:deu errado|quebr\w+|went wrong|broke) (?:em voce|com voce|contigo|na aura|in you|with you)(?: hoje| today)?)$", _ => new() { ["what"] = "failures" }),
        R("aura.check", @"^(?:confer|confir|verific|test|chec|check|ve|veja|olh|see)\w* (?:se |if )?(?:(?:esta|ta|estao|is) )?(?:tudo|everything)(?: (?:esta|ta|is))? (?:(?:funcion\w*|working)(?: (?:em voce|com voce|contigo|na aura|ai|direito|with you))*|(?:certo|em ordem|ok|bem|fine) (?:em voce|com voce|contigo|na aura|with you))$|^(?:voce|aura|you) (?:esta|ta|are|is) (?:funcionando|working)(?: (?:direito|bem|certo|well|properly))?$|^(?:esta|ta|is) tudo (?:funcionando|certo|em ordem|bem) (?:em voce|com voce|contigo|na aura)$|^(?:se test\w*|(?:faz|faca|fazer) (?:um |uma )?(?:autoteste|auto teste|check up|checkup|conferencia)(?: (?:em voce|seu|sua|geral))?|teste a si mesm[oa]|test yourself|self test|run a self check)$"),

        R("world.time", @"^(?:(?:e |agora )?que horas? (?:sao|e|sera que sao|sera|deu)(?: agora)?|what time is it(?: now)?|what s the time) (?:la )?(?:em|no|na|nos|nas|in) (?<p>.+?)(?: agora| now)?$", Where),
    ];
}
