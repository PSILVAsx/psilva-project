using System.Text.RegularExpressions;
using Aura.Core.Tools;

namespace Aura.Core.Intents;

/// <summary>
/// O atalho só vale quando a frase inteira é o pedido. "Mostra os erros do computador" é; "o time cometeu muitos erros nessa sprint"
/// tem a mesma palavra e não é. Na dúvida quem decide é o cérebro: custa um instante a mais, e a resposta certa vale mais que a rápida.
/// </summary>
public sealed partial class IntentRouter
{
    // Assunto de gente e de trabalho, ou palavra de conversa: nada disso é nome de programa, janela ou lugar.
    private const string Talk = @"projetos?|sprints?|clientes?|times?|equipes?|reuni(?:ao|oes)|prazos?|escopo|contratos?|acordos?|consenso|riscos?|responsabilidades?|assuntos?|ideias?|excec(?:ao|oes)|duvidas?|discuss(?:ao|oes)|cultura|scrum|agil|empresa|chefe|equilibrio|conclus(?:ao|oes)|solucao|jeito|maneira|comigo|contigo|conosco|nessa|nesse|naquel[ea]|daquel[ea]|aquel[ea]|dess[ea]|quem|porque|quando|como|devo|devemos|acha|acho|seria|melhor|ou|se|que|para|pra|nao|project|client|team|meeting|deadline|scope|risks?|idea|should|how|why|when|because|me";
    // Tudo o que cabe num pedido sobre o próprio computador, a tela ou o som.
    private const string Device = @"(?:a|o|as|os|um|uma|uns|umas|e|eh|de|do|da|dos|das|no|na|nos|nas|ao|em|com|por|para|pra|pro|mais|menos|muito|muita|bem|tao|ta|tem|ter|tenho|teve|ha|houve|esta|estao|esse|essa|este|esta|isso|aqui|ai|ja|meu|minha|meus|minhas|seu|sua|eu|me|voce|vc|quem|onde|qual|quais|quanto|quanta|quantos|como|que|se|ver|vai|anda|sao|so|sem|boa|bom|ok|normal|alt[oa]|tudo|todos|todas|algum|alguma|agora|hoje|ontem|recente|recentes|ultimos?|ultimas?|semana|geral|complet[oa]|atual|atuais|livres?|sobr\w+|restante|disponivel|usad[oa]s?|uso|usando|usa|consum\w+|gast\w+|pesa\w*|com(?:endo|e)|demais|deix\w+|faz|faca|fazer|roda|rodar|da|dar|mostr\w+|diz|diga|fala|list\w+|abr\w+|verifi\w+|cheg\w+|checa\w*|analis\w+|diagnos\w+|limp\w+|esvazi\w+|fech\w+|tir\w+|remov\w+|escond\w+|fic\w+|lig\w+|deslig\w+|ativ\w+|coloc\w+|bot\w+|poe|aument\w+|abaix\w+|baix\w+|diminu\w+|sob[ea]|subir|apenas|somente|pouco|pouquinho|bastante|metade|maximo|minimo|modo|compacto|pequen[ao]|computador\w*|pc|maquina|sistema|windows|notebook|cpu|gpu|processador|placa|video|memoria|ram|ssds?|hds?|discos?|armazenamento|espaco|drives?|temperaturas?|quentes?|esquent\w+|superaquec\w+|fri[ao]|graus|erros?|falhas?|problemas?|alertas?|ocorrencias?|tela|azul|sozinho|processos?|programas?|aplicativos?|apps?|janelas?|abert[oa]s?|desempenho|saude|status|estado|resumo|lent[oa]|devagar|travando|trava|engasg\w+|lagad[oa]|lagando|paine(?:l|is)|nucleo|rosto|legendas?|volume|som|audio|musica|porcento|cento|por|gigas?|gb|c|d|\d+"
        + @"|the|an?|my|your|is|are|it|this|that|why|who|where|of|on|in|to|at|for|up|down|off|with|and|any|all|show|me|what|which|how|much|many|there|were|was|do|does|i|have|has|been|using|eating|hogging|most|left|free|space|pc|computer|machine|system|usage|health|performance|running|run|slow|freezing|lagging|stuttering|hot|temperatures?|errors?|failures?|problems?|crash\w*|blue|screen|process(?:es)?|programs?|memory|storage|disks?|full|check|checkup|clear|clean|close|remove|hide|everything|panels?|just|only|core|face|captions?|subtitles?|turn|disable|enable|compact|mode|sound|volume|percent|half|maximum|minimum|set|raise|lower|increase|decrease|now|today|right|so|s|open|windows|overheating)";
    // Quem pergunta o que é ou por que é quer explicação, não uma medição.
    private const string Explaining = @"^(?:me )?(?:expli\w+|ensin\w+|para que serve|pra que serve|explain|what is an?|how do i|o que (?:e|eh|sao|significa) (?:um|uma)|(?:o que e|qual (?:e )?a diferenca|devo|vale a pena|faz sentido|qual (?:e )?o melhor|qual (?:e )?a melhor|como (?:eu|se|que eu|posso|faco|fazer|melhor\w*)))\b";

    // "Fecha ele": quem é "ele" está na conversa, e só o cérebro a acompanha.
    private const string Pronoun = @"^(?:el[ea]s?|aquel[ea]s?|ess[ea] (?:ai|programa|aplicativo|app|jogo|coisa)|o mesmo|a mesma|him|them|that (?:one|app|program|game)|the same one)\b";
    // Quem quer um motivo ou uma opinião quer que o cérebro olhe os números e conclua. Sem ele instalado, a regra ainda mostra os números.
    private const string Judging = @"\b(?:por ?que|porque|sera que|vale|devo|preciso|consigo|aguenta|da (?:pra|para)|melhor|why|should i|can i|worth|enough)\b";

    /// <summary>Verdadeiro quando não há outra leitura razoável para a frase.</summary>
    private static bool Obvious(ToolCall call, string clean)
    {
        string? Said(string name) => call.Arguments.TryGetValue(name, out var v) && v is string s ? Normalize(s) : null;
        bool Name(string? s, int most) => s is null || s.Split(' ').Length <= most && !Regex.IsMatch(s, Pronoun) && !Regex.IsMatch(s, $@"\b(?:{Talk})\b");
        return call.Tool switch
        {
            "system.optimize" or "system.cleanup" or "system.emptyBin" or "system.scan" or "system.security" => true,
            _ when call.Tool.StartsWith("system.", StringComparison.Ordinal) => !Regex.IsMatch(clean, Explaining) && !Regex.IsMatch(clean, Judging) && DeviceOnly().IsMatch(clean),
            "ui.mode" when Said("mode") == "hidden" => true,
            "ui.clear" or "ui.mode" or "ui.captions" or "windows.list" => DeviceOnly().IsMatch(clean),
            "volume.set" or "volume.read" or "volume.change" => clean.Split(' ').All(w => DeviceOnly().IsMatch(w) || SpokenNumber.In(w) is not null),
            "programs.open" or "programs.install" or "programs.uninstall" or "windows.close" or "windows.focus" or "windows.minimize" or "windows.maximize" or "folders.open" => Name(Said("name"), 4),
            // "Continua" no meio da conversa costuma ser com ela, não com a música.
            "media.play" => !Regex.IsMatch(clean, "^(?:continu|retom)\\w*$"),
            "files.find" => Name(Said("name"), 5),
            "map.show" or "map.near" => Name(Said("place"), 8) && Name(Said("what"), 4),
            "map.route" => Name(Said("to"), 8) && Name(Said("from"), 8),
            "project.create" => !clean.EndsWith(" comigo", StringComparison.Ordinal),
            _ => true,
        };
    }
    [GeneratedRegex($"^{Device}(?: {Device})*$", RegexOptions.CultureInvariant, 500)] private static partial Regex DeviceOnly();
}
