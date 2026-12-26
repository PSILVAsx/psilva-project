using System.Text.RegularExpressions;
using Aura.Core.Diagrams;
using Aura.Core.Tools;

namespace Aura.Core.Intents;

/// <summary>Pedidos sobre diagramas. O conteúdo do desenho nunca sai daqui: a frase inteira vai para o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string FlowWord = @"fluxos?|fluxogramas?|processos?|bpmn|passo a passo|flow ?charts?|flows?|process", SequenceWord = "sequencias?|sequence", MindWord = "mapas? menta(?:l|is)|mind ?maps?",
        StructureWord = "organogramas?|estruturas?|arquiteturas?|modelo de dados|entidades|org charts?|structures?|architectures?",
        StoryWord = "mapas? d[ea]s? (?:historias?|usuarios?)|story ?maps?(?:ping)?", ScheduleWord = "cronogramas?|(?:grafico de )?gantt(?: chart)?|linhas? do tempo|timelines?|schedules?", PlainWord = "diagramas?|desenhos?|esquemas?|diagrams?|drawings?";
    private const string AnyDrawing = $"(?:{PlainWord}|fluxos?|fluxogramas?|{MindWord}|{StoryWord}|{ScheduleWord}|organogramas?|flow ?charts?|flows?)";
    private const string Step = "(?:passo|etapa|caixa|mensagem|ramo|historia|step|box|message|branch|story)";
    // "Apaga a tarefa de ligar" é da memória; com número, é do cronograma.
    private const string Numbered = @"(?:tarefa|atividade|task) (?:numero )?(?:\d{1,2}|um|uma|dois|duas|tres|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|one|two|three|four|five|six|seven|eight|nine|ten)";

    private static readonly Rule[] Drawing =
    [
        R("diagram.undo", @"^(?:desfaz\w*|desfaca|undo)(?: (?:isso|a ultima(?: mudanca)?|that|the last change))?$|^volt\w* (?:como|ao que) (?:estava|era)(?: antes)?$"),
        R("diagram.save", $@"^(?:salv|guard|export|save)\w* (?:(?:o|a|esse|este|the|this) )?{AnyDrawing}(?: (?:em|no|na|como|as|in|to|para|pra)(?: (?:uma?|formato|an|arquivo))* (?<f>planilha|excel|csv|spreadsheet|bpmn|bizagi|mermaid|draw ?io|drawio|svg|imagem|figura|image))?$", m => m.Groups["f"].Success ? new() { ["format"] = m.Groups["f"].Value switch { "bpmn" or "bizagi" => Export.Bpmn, "mermaid" => Export.Mermaid, "planilha" or "excel" or "csv" or "spreadsheet" => Export.Sheet, "svg" or "imagem" or "figura" or "image" => Export.Image, _ => Export.DrawIo } } : []),
        R("diagram.close", $@"^(?:fech|escond|tir|sai|close|hide)\w* (?:(?:o|a|do|da|esse|este|the|this) )?{AnyDrawing}(?: da tela)?$"),
        R("diagram.delete", $@"^(?:{Erase}) (?:o |a |the )?(?:{AnyDrawing}) (?:(?:d[eoa]s?|chamado|com o nome|of|called|named) )?(?:(?:o|a|the) )?(?<n>.+)$", Name),
        R("diagram.list", $@"^(?:quais|list\w*|mostr\w*|ver|what|show)(?: (?:sao|os|as|meus|todos|me|my|the|all))* (?:diagramas|desenhos|fluxos|diagrams|drawings)(?: (?:eu )?(?:tenho|salvei|salvos|do i have|saved))*$"),
        R("diagram.open", $@"^(?:abr|mostr|ver|volt|open|show)\w*(?: (?:me|de novo|o|a|para|pra|pro|ao|esse|este|the|this))* {AnyDrawing}(?: (?:de novo|again|atual))?(?: (?:(?:d[eoa]s?|chamado|com o nome|of|called|named) )(?:(?:o|a|the) )?(?<n>.+))?$", m => m.Groups["n"].Success ? Name(m) : []),

        // Com o nome da coisa na frase, ou com "passo", não há dúvida de que é do diagrama.
        R("diagram.edit", $@"^(?:(?:aument|diminu|mud|alter|pass|reduz|estic|change)\w* )?(?:(?:o|a|the) )?(?<y>{Step} .+?|{Numbered}|(?:tarefa|atividade|task) .+?)(?: (?:que|agora|vai|deve))* (?:leva(?:r|va)?|dura(?:r)?|demora(?:r)?|para|pra|em|takes?|to) (?<x>\w+(?: e \w+)? (?:dias?|semanas?|days?|weeks?))(?: uteis)?$", m => Edit("days", m)),
        R("diagram.edit", $@"^(?:(?:o|esse|este|the) )?(?:{ScheduleWord}) (?:comec|inici|start)\w* (?<y>.+)$|^(?:comec|inici|start)\w* (?:(?:o|esse|este|the) )?(?:{ScheduleWord}) (?<y>.+)$", m => Edit("start", m)),
        R("diagram.edit", $@"^(?:mov|pass|coloc|jog|mand|deix|move|put)\w* (?:(?:o|a|the) )?(?<y>(?:historia|story) .+?) (?:para|pra|no|na|em|to|in)(?: (?:o|a|the))? (?<x>.+)$", m => Regex.IsMatch(m.Groups["x"].Value, "^(?:antes|depois)") ? null : Edit("move", m)),
        R("diagram.edit", $@"^(?:tir|remov|apag|exclu|delet|remove|delete)\w* (?:(?:o|a|the) )?(?<y>{Numbered})$|^tir\w* a (?<y>tarefa .+)$", m => Edit("remove", m)),
        R("diagram.edit", $@"^(?:tir|remov|apag|exclu|delet|remove|delete)\w* (?:(?:o|a|os|as|the) )?{Step} (?<y>.+?)(?: (?:do|da|from the) {AnyDrawing})?$", m => Edit("remove", m)),
        R("diagram.edit", $@"^(?:tir|remov|apag|exclu|delet|remove|delete)\w* (?:(?:o|a|os|as|the) )?(?<y>.+?) (?:do|da|desse|deste|from the) {AnyDrawing}$", m => Edit("remove", m)),
        R("diagram.edit", $@"^(?:troc|troqu|mud|renome|alter|change|rename)\w* (?:(?:o|a|the) )?(?:(?:nome|texto) d[oa] )?{Step} (?<y>.+?) (?:por|para|pra|to) (?<x>.+)$", m => Edit("rename", m)),
        R("diagram.edit", $@"^(?:coloc|adicion|inclu|inser|acrescent|bot|po[en]|add|insert|put)\w* (?:(?:o|a|um|uma|mais|the|an|{Step}) )*(?<x>.+?),? (?<w>antes|depois|before|after)(?: (?:d[eoa]s?|of))?(?: (?:o|a|the))?(?: {Step})? (?<y>.+)$", m => Regex.IsMatch(m.Groups["x"].Value, $@"^(?:{Kinds_})\b(?! de )") ? null : Edit(m.Groups["w"].Value is "antes" or "before" ? "before" : "after", m)),
        R("diagram.change", $@"^(?:coloc|adicion|inclu|inser|acrescent|bot|po[en]|mud|troc|troqu|alter|ajust|corrij|corrig|faz|faca|deix|simplific|detalh|complet|quebr|junt|lig|separ|add|put|change|fix|make|simplif|split|connect)\w* .*\b(?:no|na|do|da|o|esse|este|nesse|neste|desse|to the|in the|the|this) (?:{AnyDrawing})\b(?!.* (?:de|do|da|para|pra) (?:um|uma)\b).*$", _ => []),

        R("diagram.draw", $@"^(?:(?:me )?(?:desenh|model|diagram|rabisc|esboc|mont|faz|faca|cri|ger|prepar|quero|preciso|draw|sketch|make|create|build|model)\w* )(?:(?:me|para mim|pra mim|um|uma|o|a|de|do|da|ver|aqui|an|the|novo|nova|outro|new|another) )*(?:(?:{PlainWord}) (?:de |do |da |of (?:the )?)?)?(?<k>{SequenceWord}|{MindWord}|{StoryWord}|{ScheduleWord}|{StructureWord}|{FlowWord}|{PlainWord})\b(?!.*\b(?:computador|windows|pc|programas?|abertos|memoria)$).*$", m => Kind(m.Groups["k"].Value)),
        R("diagram.draw", @"^(?:me )?(?:desenh(?:a|e|ar)|rabisc(?:a|ar)|esboc(?:a|ar)|diagram(?:e|ar)|model(?:a|e|ar)|draw|sketch) (?!.*\b(?:rota|caminho|trajeto|route|map|mapa (?!mental))\b).+$", _ => []),
    ];

    private static Dictionary<string, object> Edit(string how, Match m)
    {
        var a = new Dictionary<string, object> { ["how"] = how, ["at"] = m.Groups["y"].Value };
        if (m.Groups["x"].Success) a["text"] = m.Groups["x"].Value;
        return a;
    }
    private static Dictionary<string, object> Kind(string word) =>
        Regex.IsMatch(word, $"^(?:{SequenceWord})$") ? new() { ["kind"] = DiagramKind.Sequence } : Regex.IsMatch(word, $"^(?:{MindWord})$") ? new() { ["kind"] = DiagramKind.Mind }
        : Regex.IsMatch(word, $"^(?:{StoryWord})$") ? new() { ["kind"] = DiagramKind.Stories } : Regex.IsMatch(word, $"^(?:{ScheduleWord})$") ? new() { ["kind"] = DiagramKind.Schedule }
        : Regex.IsMatch(word, $"^(?:{StructureWord})$") ? new() { ["kind"] = DiagramKind.Structure } : Regex.IsMatch(word, $"^(?:{FlowWord})$") ? new() { ["kind"] = DiagramKind.Flow } : [];
}
