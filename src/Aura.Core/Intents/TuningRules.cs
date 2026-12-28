namespace Aura.Core.Intents;

/// <summary>Ajustes do Windows ditos por inteiro. O jeito livre de pedir é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private static readonly Rule[] Tuning =
    [
        R("pc.set", @"^(?:(?:ativ|coloc|lig|us|bot|poe|deix|mud|turn on|switch to|use)\w* )(?:(?:o|a|no|para|pro|em|the|to|windows|computador|pc) )*(?:tema|modo|theme|mode)?\s*(?<v>escuro|dark)(?: (?:mode|theme|(?:no|do) (?:windows|pc|computador)))*$", _ => new() { ["item"] = "theme", ["value"] = "dark" }),
        R("pc.set", @"^(?:(?:ativ|coloc|lig|us|bot|poe|deix|mud|turn on|switch to|use)\w* )(?:(?:o|a|no|para|pro|em|the|to|windows|computador|pc) )*(?:tema|modo|theme|mode) (?:claro|light)(?: (?:no|do) (?:windows|pc|computador))*$", _ => new() { ["item"] = "theme", ["value"] = "light" }),
        R("pc.number", @"^(?:coloc|bot|poe|deix|mud|set|put)\w* (?:(?:o|a|meu|minha|the|my) )*(?:monitor|tela|screen) (?:em|para|pra|a|to|at) (?<hz>\d{2,3}) ?(?:hertz|hz)$", m => new() { ["item"] = "refresh", ["number"] = double.Parse(m.Groups["hz"].Value, System.Globalization.CultureInfo.InvariantCulture) }),
        R("pc.preset", @"^(?:configur|prepar|ajust|otimiz|set up|prepare)\w* (?:(?:o|meu|the|my) )*(?:windows|pc|computador|computer) (?:para|pra|for) (?:jogar|jogos?|gaming|games?)$", _ => new() { ["kind"] = "gaming" }),
        R("pc.undo", @"^(?:volt|restaur|desfa\w|desfaz|put|restore|undo)\w* (?:(?:o|a|os|as|do|no|the|my|ajustes|configuracoes|mudancas) )*(?:windows)(?: (?:como (?:era|estava)|ao normal|de antes|back|settings|changes))?$"),
        R("pc.keep", @"^(?:(?:pode|sim|pode sim) )?(?:manter|mantem|mantenha|keep it|keep)(?: (?:assim|a tela|a taxa|sim|os hertz))?$"),
        R("pc.keep", @"^(?:sim )?(?:a )?(?:imagem|tela|picture|screen) (?:(?:esta|ficou|ta|is|looks) )?(?:muito |bem )?(?:boa|otima|perfeita|normal|legal|fine|good|great)$"),
        R("pc.show", @"^(?:mostr\w*|quais sao|como estao|show) (?:(?:os|as|the|my|meus|minhas) )*(?:ajustes|configuracoes|settings) (?:do|of|do meu) (?:windows|pc|computador)$"),
    ];
}
