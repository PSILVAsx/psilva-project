using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Trello e Jira: só o que não deixa dúvida, quase sempre com o nome do serviço ou "quadro" na frase. O resto é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Service_ = "(?:trello|jira)", Board_ = "(?:quadro|kanban|board|sprint|trello|jira)", Card_ = "(?:cartao|cartoes|cards?|issues?|tickets?|tarefas?|historias?|tasks?|stories|story)";
    private const string InBoard = $"(?<p>(?:n[oa]|d[oa]|(?:em|on|in|from)(?: the)?) (?:meu |my )?{Board_}(?: (?:d[eoa] |of )?(?!hoje|agora|now).+)?)";

    private static readonly Rule[] Working =
    [
        R("work.connect", $@"^(?:quero |vamos |pode )?(?:(?:re)?conect|integr|lig|configur|vincul|connect|link|set up)\w* (?:(?:o|a|meu|minha|conta|com|no|do|ao|the|my|to|account|aura|se) )*(?<s>{Service_})$", Service),
        R("work.disconnect", $@"^(?:desconect|desvincul|disconnect|unlink)\w* (?:(?:o|a|meu|minha|conta|do|the|my|from) )*(?<s>{Service_})$", Service),
        R("work.places", $@"^(?:quais|list\w*|mostr\w*|ver|what|show|which)(?: (?:sao|os|meus|me|my|the|all|are))* (?:quadros|boards|projetos|projects) (?:(?:eu )?(?:tenho|do i have) )?(?:n?[od]o|in|from|on) (?:(?:meu|my|the) )?{Service_}$"),
        R("work.show", $@"^(?:como|qual|how|what)(?: (?:esta|ta|anda|vai|e|a situacao|o status|is|s|the status of))+ (?:(?:o|a|do|da|meu|minha|the|my) )*(?<b>{Board_})(?<n> (?:d[eoa] |of )?(?!hoje|agora|now).+)?(?: hoje| agora| now)?$|^(?:mostr|ver|abr|show|open)\w* (?:(?:me|o|a|meu|minha|the|my) )*(?<b>quadro|kanban|board|sprint)(?<n> (?:d[eoa] |of )?.+)?$", m => Seen(m, m.Groups["b"].Value == "sprint" ? "sprint" : "all")),
        R("work.show", $@"^(?:(?:o que|quais|qual|quem|tem|ha|mostr\w*|list\w*|ver|what|which|show|is|are|me|there)(?: (?:e|sao|os|as|algum|alguma|algo|any|anything|the|me))* )?(?:{Card_} )?(?:(?:que |that )?(?:esta|estao|ta|tao|is|are|s) )?(?<w>atrasad[oa]s?|vencid[oa]s?|late|overdue|parad[oa]s?|travad[oa]s?|stuck|sem (?:responsavel|dono)|unassigned|em andamento|in progress) {InBoard}$",
            m => Seen(m, m.Groups["w"].Value switch { var w when w.StartsWith("atras", StringComparison.Ordinal) || w.StartsWith("venc", StringComparison.Ordinal) || w is "late" or "overdue" => "late", var w when w.StartsWith("sem", StringComparison.Ordinal) || w == "unassigned" => "free", "em andamento" or "in progress" => "doing", _ => "stuck" })),
        R("work.show", $@"^(?:(?:quais|mostr\w*|list\w*|ver|what|which|show)(?: (?:sao|are|as|os|me|the))* )?(?:as |os )?(?:minhas|meus|my) {Card_} {InBoard}$", m => Seen(m, "mine")),
        // "O LOJA-7 já está pronto": o cérebro às vezes só dava parabéns e dizia que guardaria. "A sprint 7 está pronta" não é um cartão.
        R("work.move", $@"^(?:(?:o|a|the) )?(?<w>{Key_}) (?:(?:ja|esta|ta|foi|ficou|is|was|has|been|now) )*(?:pront[oa]|feit[oa]|concluid[oa]|terminad[oa]|finalizad[oa]|resolvid[oa]|entregue|terminou|done|finished)$|^(?:eu )?(?:ja )?(?:terminei|conclui|finalizei|i finished) (?:(?:o|a|the) )?(?<w>{Key_})$", m => new() { ["which"] = m.Groups["w"].Value, ["to"] = "concluído" }),
        R("work.move", @"^(?:mov|pass|coloc|arrast|mand|bot|move|put)\w* (?:(?:o|a|the) )?(?:cartao|card|issue|ticket) (?<w>.+) (?:para|pra|pro|em|no|na|to) (?:(?:o|a|the) )?(?<t>.+?)$", m => new() { ["which"] = m.Groups["w"].Value, ["to"] = m.Groups["t"].Value }),
        R("work.add", $@"^(?:cri|adicion|abr|coloc|inclu|bot|po[en]|add|create)\w* (?:(?:um|uma|o|a|mais|novo|nova|an?|new|the) )*(?:cartao|card|issue|ticket|tarefa|task) (?:n[oa]|in|on) (?:(?:meu|my|the) )?(?<p>trello|jira|quadro|board)(?: (?:para|pra|de|com o titulo|chamad[oa]|to|called))? (?<t>.+)$", m => With(new() { ["title"] = m.Groups["t"].Value }, "place", m.Groups["p"].Value is "trello" or "jira" ? m.Groups["p"].Value : null)),
        R("work.send", $@"^(?:mand|envi|coloc|pass|export|sob|lev|jog|cri|send|push|export)\w* (?:(?:o|a|as|os|esse|essa|este|esta|the|this) )*(?<d>{StoryWord}|historias|stories|{ScheduleWord}|isso|tudo isso|this|tarefas(?: d[oe]ste projeto| do projeto)?|(?:project )?tasks) (?:para|pra|pro|n[oa]|ao|to|in)(?: (?:o|a|meu|the|my))* (?<p>{Service_}|(?:quadro|board)(?: .+)?)$",
            m => With(With([], "place", m.Groups["p"].Value is "quadro" or "board" ? null : m.Groups["p"].Value), "what", Regex.IsMatch(m.Groups["d"].Value, "tarefa|task") ? "tasks" : null)),
    ];

    private static Dictionary<string, object> With(Dictionary<string, object> a, string name, string? value) { if (value is not null) a[name] = value; return a; }
    private static Dictionary<string, object> Service(Match m) => new() { ["service"] = m.Groups["s"].Value };
    private const string Key_ = @"(?!(?:sprint|versao|fase|etapa|parte|passo|item|capitulo|modulo|projeto|andar|sala|windows|office|dia|aula|teste|version|phase|step|part|chapter)\b)[a-z][a-z0-9]{1,9}[- ]\d{1,6}";

    private static Dictionary<string, object> Seen(Match m, string what)
    {
        var a = new Dictionary<string, object> { ["what"] = what }; var place = m.Groups["p"].Success ? Regex.Replace(m.Groups["p"].Value, "^(?:n[oa]|d[oa]|em|on|in|from)(?: the| meu| my)* ", "") : $"{m.Groups["b"].Value}{m.Groups["n"].Value}";
        if (place.Split(' ') is not ["quadro" or "kanban" or "board" or "sprint"]) a["place"] = place; return a;
    }
}
