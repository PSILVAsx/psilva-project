using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Cuidar do computador. Só as frases que não deixam dúvida; o resto é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Pc = "(?:computador|pc|notebook|maquina|windows|sistema|computer|machine|system)", Useless = "(?:inuteis|temporari[oa]s?|desnecessari[oa]s?|sem necessidade|sem uso|que nao (?:uso|preciso|servem)|velhos|junk|temporary|temp|useless|unnecessary)";

    private static readonly Rule[] Caring =
    [
        R("system.optimize", $@"^(?:pode )?(?:otimi[sz]|aceler|turbin|melhor|speed up|optimi[sz]e|tune up)\w* (?:o |meu |esse |este |the |my )*(?:desempenho do |desempenho do meu |performance of the )?{Pc}$|^(?:deix|faz|make)\w* (?:o |meu |the |my )*{Pc} (?:ficar )?(?:mais )?(?:rapido|leve|faster)$"),
        R("system.cleanup", $@"^(?:pode )?(?:limp\w+|clean(?: up)?|(?:faz|faca|fazer|da|dar) uma (?:limpeza|limpa|faxina)(?: n?[oa]| do| de)?) ?(?:(?:o|meu|esse|os|the|my) )*(?:{Pc}|disco|hd|ssd|cache|arquivos (?:{Useless}|do {Pc})|(?:temporary|junk) files)$|^(?:apag|remov|delet|exclu|limp|tir|delete|remove)\w* (?:(?:todos|os|as|the|all) )*(?:arquivos? |files? )?(?:{Useless})(?: files?)?(?: do {Pc})?$"),
        R("system.emptyBin", @"^(?:pode )?(?:esvazi|limp|empty)\w* (?:a |minha |the |my )?(?:lixeira|recycle bin|trash)$"),
        R("system.scan", $@"^(?:pode )?(?:procur|verific|busc|escane|scan|check|pass|rod)\w*(?: (?:por|se tem|se ha|o|for|um|uma|atras de))* (?:virus|malwares?|antivirus|ameacas)(?: n?[oa] {Pc}| do {Pc})?$"),
        R("system.security", $@"^(?:(?:tem|ha|existe|is there|are there|procur\w+|detect\w+|ach\w+|mostr\w+|verific\w+)(?: (?:se tem|algum|alguma|any|os|um|a))* )(?:programas?|aplicativos?|programs?|apps?|coisa) (?:nociv[oa]s?|suspeit[oa]s?|malicios[oa]s?|perigos[oa]s?|suspicious|harmful|malicious)(?: n?[oa] (?:meu )?{Pc})?$|^(?:meu |o )?{Pc} (?:esta|ta) (?:segur[oa]|protegid[oa]|com virus)$|^(?:tem|estou com|to com|do i have)(?: um| a)? (?:virus|malware)(?: n?[oa] (?:meu )?{Pc})?$"),
        R("programs.review", @"^(?:quais|que|mostr\w*|list\w*|ver|which|show|what)(?: (?:sao|os|as|me|meus|are|the|my))* (?:programas?|aplicativos?|apps?|jogos|programs?)(?: (?:instalados|que|eu|nao|uso|mais|ocupam?|ocupando|espaco|estao|tenho|parados|sem uso|pesados|grandes|muito|i|don t|use|take|space|most|unused|installed))+$"),
        R("programs.uninstall", @"^(?:pode )?(?:desinstal\w*|uninstall) (?:o |a |the )?(?:programa |aplicativo |app |jogo |program |game )?(?<x>.+)$|^(?:remov\w*|exclu\w*|delet\w*|apag\w*|tir\w*|remove) (?:o |a |the )?(?:programa|aplicativo|app|jogo|program|game) (?<x>.+)$", m => Regex.IsMatch(m.Groups["x"].Value, @"\b(?:cerebro|brain|voz|voce|aura)\b|^(?:que|da tela|do projeto)\b") ? null : new() { ["name"] = Trim(m.Groups["x"].Value) }),
    ];
}
