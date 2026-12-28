using System.Text.RegularExpressions;
using Aura.Core.Reminders;

namespace Aura.Core.Intents;

/// <summary>Lembretes com hora. As regras só reconhecem o pedido; quem lê o horário é <see cref="SpokenWhen"/>, com a frase inteira.</summary>
public sealed partial class IntentRouter
{
    private const string Please = "(?:(?:voce|vc|tu|can you|could you) )?(?:(?:pode|poderia|consegue|quero que|preciso que|nao esquec[ae] de) (?:voce |vc )?)?";
    private const string Reminders_ = $"(?:{SpokenWhen.Things})";

    private static readonly Rule[] Reminding =
    [
        R("reminder.clear", $@"^(?:cancel|apag|remov|tir|exclu|delet|desmarc|deslig|clear)\w* (?:todos|tudo|all)(?: (?:os|meus|the|my|of))* {Reminders_}$|^(?:cancel|apag|remov|exclu|delet|desmarc|clear)\w* (?:os |meus |my |the )+(?:lembretes|alarmes|avisos|reminders|alarms)$"),
        R("reminder.cancel", $@"^(?:cancel|apag|remov|tir|exclu|delet|desmarc|deslig|par|stop|turn off)\w* (?:(?:o|a|meu|esse|este|the|my|this) )*{Reminders_}(?: (?:de|da|do|das|dos|para|of|for|about|to) (?<w>.+)| (?<w>.+))?$", m => m.Groups["w"].Success ? Regex.IsMatch(m.Groups["w"].Value, "^(?:da tela|tela)$") ? null : Which(m) : []),
        R("reminder.cancel", $@"^(?:cancel|apag|remov|tir|exclu|delet|desmarc|deslig)\w* (?:o |a |the )(?<w>primeir[oa]|segund[oa]|terceir[oa]|ultim[oa]|first|second|third|last) {Reminders_}$", Which),
        R("reminder.move", $@"^(?:mud|troc|troqu|pass|remarc|alter|adi(?:a|e|ar)|change|move)\w* (?:(?:o|a|meu|the|my) )*{Reminders_}(?: (?<w>.+))? (?<t>(?:para|pra|pro|pras|to) .+)$", m => { var a = Which(m); a["when"] = m.Groups["t"].Value; return a; }),
        R("reminder.list", $@"^(?:quais|qual|que|list\w*|mostr\w*|ver|ve|tem|tenho|show|what|which|do i have)(?: (?:sao|e|o|os|as|meus?|minhas|me|eu|tenho|algum|proximo|todos|are|is|my|the|all|any|next))* {Reminders_}(?: (?:.+))?$|^quanto (?:tempo )?falta (?:para|pra|pro|no|do|da)(?: o| a)? {Reminders_}.*$|^(?:o que|que lembretes?|quais lembretes?) (?:eu )?(?:tenho|tem) (?:marcado|para lembrar|pra lembrar|{Reminders_}).*$|^(?:tem|tenho|ha) (?:algum|alguma|alguma coisa|algo|coisa) (?:marcad|agendad)[oa].*$|^(?:a )?(?:que horas|quando)(?: (?:mesmo|e que|voce|vc|tu))* (?:vai|ia|vais) me (?:lembrar|avisar|acordar)(?: .+)?$"),
        R("reminder.snooze", @"^(?:(?:adi(?:a|e|ar)|soneca|snooze)(?: (?:isso|ai|esse|este|o lembrete|por|mais|para|it|for))*|me lembr\w* (?:disso )?(?:de novo|mais tarde|outra vez)|remind me (?:again|later))(?<x>(?: .+)?)$|^(?:so )?mais (?<x>.+ (?:minutos?|horas?)|meia hora)$", m => m.Groups["x"].Value.Trim() is var x && x.Length == 0 ? [] : SpokenWhen.Only(x) ? new() { ["when"] = x } : SpokenWhen.Only("mais " + x) ? new() { ["when"] = "mais " + x } : null),

        // "Isso me lembra uma música" e "me avisa quando terminar" não são lembretes com hora.
        R("reminder.add", $@"^{Please}(?!.*\b(?:lembr|avis)\w* (?:d?o que|qual|quais|quem|como|onde|por que|se|quando|caso|assim que|what|who|when|if|how|where)\b){SpokenWhen.Lead}(?<r>(?: .+)?)$", m => Regex.IsMatch(m.Value, @"^(?:.* )?me lembr\w*(?: (?:de|da|do|das|dos|que|disso|disto|para|pra))|remind me|acord|wake|(?:cri|coloc|bot|marc|agend|poe|ponha|program|set|create|add)\w* (?:\w+ )*?(?:lembrete|alarme|timer|despertador|cronometro|temporizador|reminder|alarm)") && !Regex.IsMatch(m.Value, @"\b(?:lembr|avis)\w* (?:da|do) (?:vez|tempo|dia) (?:em )?que\b") || SpokenWhen.Timed(m.Value) ? [] : null),
        R("reminder.add", @"^(?:(?:eu|e) )?(?:nao (?:posso|quero|devo|me deixa|me deixe) (?:me )?esquecer|don t let me forget) .+$", m => SpokenWhen.Timed(m.Value) ? [] : null),
        R("reminder.add", @"^(?=(?:daqui|em|dentro|amanha|hoje|depois|dia|as|a|ao|n[ao]|segunda|terca|quarta|quinta|sexta|sabado|domingo|tod[ao]s?|in|at|tomorrow|today|every|on|\d)\b).+ (?:me (?:lembr|avis|acord)\w*|remind me|wake me)\b(?! (?:o que|qual|quando|se)\b).*$", m => SpokenWhen.Timed(m.Value) ? [] : null),
    ];

    /// <summary>A última regra: uma frase que é só um horário responde à pergunta "para quando?".</summary>
    private static readonly Rule[] Answering = [R("reminder.time", @"^.{2,60}$", m => SpokenWhen.Only(m.Value) ? [] : null)];

    private static Dictionary<string, object> Which(Match m) => m.Groups["w"].Success ? new() { ["which"] = m.Groups["w"].Value } : [];
}
