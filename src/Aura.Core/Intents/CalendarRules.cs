using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>A agenda, só quando a frase inteira é o pedido. "Dá tempo de almoçar antes da reunião?" é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Meetings_ = "(?:agenda|calendario|compromissos?|reuni(?:ao|oes)|calendar|meetings?|appointments?|events?)";
    private const string On_ = @"(?: (?:(?:para|pra|de|da|na|no|em|nesta|nessa|desta|dessa|essa|esta|for|on|this) )*(?<d>hoje|amanha|semana|segunda|terca|quarta|quinta|sexta|sabado|domingo|today|tomorrow|week|monday|tuesday|wednesday|thursday|friday|saturday|sunday)(?:[- ]feira)?)?";

    private static readonly Rule[] Scheduling =
    [
        R("calendar.connect", @"^(?:quero |vamos |pode )?(?:(?:re)?conect|integr|lig|configur|vincul|connect|link|set up)\w* (?:(?:o|a|as|meu|minha|minhas|conta|com|na|no|do|ao|the|my|to|aura|se) )*(?:agendas?|calendarios?|google (?:agenda|calendar)|calendar)(?: (?:d[oa] )?(?:google|outlook|teams|gmail|trabalho|empresa))?$"),
        R("calendar.disconnect", @"^(?:desconect|desvincul|disconnect|unlink)\w* (?:(?:o|a|meu|minha|the|my) )*(?:agenda|calendario|calendar)(?: d[oa])? (?<s>google|outlook)$|^(?:disconnect|unlink) (?:(?:the|my) )*(?<s>google|outlook) calendar$", m => new() { ["service"] = m.Groups["s"].Value }),
        R("calendar.join", @"^(?:pode |vamos |quero )?(?:entr|abr|join|open|enter)\w* (?:(?:n?[ao]|em|minha|proxima|the|my|next) )*(?:reuniao|call|chamada|daily|meeting)(?: (?:do |de |on )?(?:teams|meet|zoom))?(?: agora| now)?$"),
        R("calendar.show", @"^(?:(?:qual|quando|que horas|a que horas|what|when)(?: (?:e|is|s))* )?(?:(?:a|o|minha|meu|the|my) )*(?:proxim[oa]|next) (?:reuniao|compromisso|call|meeting|appointment|event)$", _ => new() { ["day"] = "next" }),
        R("calendar.show", $@"^(?:(?:qual|quais|que|como|o que|mostr\w*|ver|ve|abr\w*|le|tem|tenho|show|what|which|how|open)(?: (?:e|sao|esta|ta|ficou|tem|ha|marcado|eu|tenho|is|are|s|do i have))* )(?:(?:a|o|as|os|na|no|me|minha|minhas|meu|meus|algum|alguma|the|my|on|any) )*{Meetings_}(?: (?:(?:eu )?tenho|do i have))?{On_}$", m => new() { ["day"] = Day(m.Groups["d"].Value) }),
        R("calendar.show", $@"^(?:minha agenda|my calendar){On_}$", m => new() { ["day"] = Day(m.Groups["d"].Value) }),
    ];

    private static string Day(string d) => d switch
    {
        "" or "hoje" or "today" => "today", "amanha" or "tomorrow" => "tomorrow", "semana" or "week" => "week", "segunda" => "monday", "terca" => "tuesday", "quarta" => "wednesday", "quinta" => "thursday", "sexta" => "friday", "sabado" => "saturday", "domingo" => "sunday", _ => d,
    };
}
