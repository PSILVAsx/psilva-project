using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>O resumo do dia. Só os pedidos em que a frase inteira é isso; "o que faço primeiro hoje" é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Day_ = @"(?:dia (?:de )?)?(?<d>hoje|amanha|today|tomorrow)|(?:dia|day)";

    private static readonly Rule[] Briefing =
    [
        R("day.brief", @"^(?:bom dia|good morning)(?: (?:aura|jarvis|pra voce|para voce|to you))*$", _ => new() { ["hello"] = true }),
        R("day.brief", $@"^(?:(?:me|faz|faca|da|de|quero|conta|diz|fala|mostra|le|give|tell|show|qual|e) )*(?:(?:o|um|the|a|my|meu) )*(?:resumo|briefing|panorama|summary|brief) (?:(?:do|de|da|of|for|the|my|o|meu) )*(?:{Day_})$", Which_),
        R("day.brief", $@"^(?:resum\w*|summarize|como (?:esta|ta|vai ser|sera|fica)(?= (?:o )?meu)|how (?:is|s)(?= my))(?: (?:pra|para|mim|o|meu|my|for|me))* (?:{Day_})(?: (?:pra|para|for) (?:mim|me))?$", Which_),
        R("day.brief", $@"^(?:o que (?:eu |que eu )?(?:tenho|tem)(?: (?:marcado|na agenda|agendado))?|what (?:do i have|s))(?: (?:pra|para|de|on|for|my))* (?:{Day_})$", Which_),
    ];

    private static Dictionary<string, object> Which_(Match m) => new() { ["day"] = m.Groups["d"].Value is "amanha" or "tomorrow" ? "tomorrow" : "today" };
}
