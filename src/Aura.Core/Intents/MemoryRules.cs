using System.Text.RegularExpressions;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Intents;

public sealed partial class IntentRouter
{
    private const string Kinds_ = "decis(?:ao|oes)|riscos?|impedimentos?|bloqueios?|pendencias?|tarefas?|preferencias?|decisions?|risks?|blockers?|impediments?|tasks?|preferences?";
    private const string Note = "anot[ae]|anotar|registr[ae]|registrar|guard[ae]|guardar|salv[ae]|salvar|memoriz[ae]|adicion[ae]|adicionar|coloc[ae]|colocar|note|record|save|add";
    private const string Erase = "esquec[ae]|esquecer|apag(?:ue|ar?)|delet(?:e|ar?)|remov(?:a|er?)|exclu(?:a|ir?)|forget|delete|erase";

    private static readonly Rule[] Remembering =
    [
        // Guardar. "Me lembra de..." é lembrete com hora, não memória: fica de fora.
        R("memory.save", $@"^(?:{Note}) (?:(?:ai|mais|como|a|o|uma|um|nova|novo|essa|esse|esta|este|the|an|this|as|new) )*(?<k>{Kinds_})(?: d[oe]ste projeto| do projeto| no projeto)?(?: de que| que| that)? (?<t>.+)$", m => Save(m)),
        R("memory.save", $@"^(?:lembr[ae](?: se)?|nao (?:se )?esquec[ae]|{Note}|remember|don t forget)(?: ai| isso)*(?: de)? (?:que|that) (?!(?:horas?|dia|mes|ano)\b)(?<t>.+)$", m => Save(m)),
        R("memory.save", @"^(?:anot[ae]|note)(?: ai| isso| ai isso| down)? (?!(?:ai )?(?:uma|um) (?:ideia|coisa|negocio|recado)$|(?:a|this) (?:thing|note)$)(?<t>.+)$", m => Save(m)),
        R("memory.save", @"^(?<t>(?:pode )?(?:me cham[ae]|me chamar) de .+|call me .+)$", m => new() { ["text"] = m.Groups["t"].Value, ["kind"] = MemoryKind.Preference }),
        // Contou uma decisão, mas não mandou guardar: ela pergunta.
        R("memory.suggest", @"^(?:(?:nos |a gente |o time |a equipe )?(?:decidimos|decidiu|combinamos|combinou|ficou decidido|foi decidido|ficou combinado)|(?:we |the team )decided)(?: hoje| agora)? (?:que|that) (?<t>.+)$", m => new() { ["text"] = m.Groups["t"].Value, ["kind"] = MemoryKind.Decision }),

        // Mostrar.
        R("memory.recall", @"^o que (?:e que )?(?:voce|vc|tu) (?:ja )?(?:sabe|lembra|guardou|anotou|aprendeu)(?: (?:de|sobre) (?:mim|nos))?$|^what do you (?:know|remember)(?: about me)?$"),
        R("memory.recall", @"^(?:o que (?:e que )?(?:voce|vc|tu) (?:ja )?sabe (?:sobre|de|do|da|dos|das)|what do you know about) (?:o |a |os |as |the )?(?<q>.+)$", m => new() { ["about"] = m.Groups["q"].Value, ["else"] = true }),
        R("memory.recall", @"^(?:o que (?:e que )?(?:(?:voce|vc|tu) (?:ja )?(?:lembra|guardou|anotou|tem anotado)|eu (?:te )?(?:disse|falei|contei|anotei)) (?:sobre|de|do|da|dos|das)|what do you remember about|what did i (?:say|tell you) about) (?:o |a |os |as |the )?(?<q>.+)$", m => new() { ["about"] = m.Groups["q"].Value }),
        R("memory.recall", @"^(?:quais|qual|list\w*|mostr\w*|abr\w*|ver|show|list|what)(?: sao| e| are| me| todas| as| a| minhas| suas| sua| my| your| the| all)* (?:memorias|anotacoes|notas|memories|notes)$|^(?:mostr\w*|abr\w*|show)(?: me| a)* (?:sua|your) (?:memoria|memory)$"),
        R("memory.recall", $@"^(?:(?:quais|qual|list\w*|mostr\w*|ver|show|what)(?: sao| e| are| me| todas| todos| as| os| minhas| meus| my| the| all)* )?(?<k>{Kinds_})(?: d[oe]ste projeto| do projeto| of the project)?$", m => new() { ["kind"] = KindOf(m.Groups["k"].Value) }),

        R("memory.forget", @"^(?:apag|delet|remov|tir|delete|erase|remove)\w* (?:da (?:sua )?memoria|from (?:your )?memory) (?:(?:tudo )?o que (?:eu )?(?:te )?(?:disse|falei|contei) |what i said )?(?:sobre |de |do |da |about )?(?:o |a |os |as |the )?(?<q>.+)$", m => new() { ["about"] = m.Groups["q"].Value }),
        // Apagar. "Esquece" e "esquece tudo" sozinhos continuam sendo "cancela".
        R("memory.forget", $@"^(?:{Erase}) (?:tudo (?:o )?que (?:voce |vc |tu )?(?:ja )?(?:sabe|lembra|guardou|anotou|aprendeu)(?: (?:de|sobre) mim)?|(?:toda )?(?:a )?sua memoria|(?:todas )?(?:as )?(?:suas |minhas )?(?:memorias|anotacoes)|everything you (?:know|remember)(?: about me)?|your memory|all (?:my |your )?(?:memories|notes))$", _ => new() { ["all"] = true }),
        R("memory.forget", $@"^(?:{Erase}) (?:a |o |as |os |the )?(?:memorias?|anotac(?:ao|oes)|notas?|memory|note|{Kinds_}) (?:(?:sobre|de que|que|de|do|da|about|that|of) )?(?:o |a |the )?(?<q>.+)$", m => new() { ["about"] = m.Groups["q"].Value }),
        R("memory.forget", @"^(?:esquec[ae]|esquecer|forget) (?:que|sobre|tudo sobre|o que (?:eu (?:te )?(?:disse|falei|contei)|voce sabe) (?:sobre|de|do|da)|that|about|everything about|what (?:i said|you know) about) (?:o |a |os |as |the )?(?<q>.+)$", m => new() { ["about"] = m.Groups["q"].Value }),

        // Projetos.
        R("project.create", @"^(?:cri(?:a|e|ar)|comec(?:a|ar)|comece|inici(?:a|e|ar)|create|start)(?: um| o| a| new| novo)* (?:projeto|project)(?: novo)?(?: chamado| com o nome(?: de)?| de nome| called| named)? (?<n>.+)$|^(?:novo projeto|new project)(?: chamado| called)? (?<n>.+)$", Name),
        R("project.delete", @"^(?:apag(?:ue|ar?)|delet(?:e|ar?)|remov(?:a|er?)|exclu(?:a|ir?)|esquec[ae]|erase)(?: o| the)? (?:projeto|project) (?<n>.+)$", Name),
        R("project.close", @"^(?:fech(?:a|e|ar)|sai(?:a|r)?|close|leave)(?: do| o| the)? (?:projeto|project)(?: atual)?$"),
        R("project.list", @"^(?:quais|list\w*|mostr\w*|what|show)(?: sao| are| me| os| todos| meus| my| the| all)* (?:projetos|projects)(?: (?:eu )?tenho| do i have)?$|^(?:em )?(?:qual|que) (?:e )?(?:o )?projeto (?:esta |ta )?(?:aberto|atual|estamos)$"),
        R("project.summary", @"^(?:como (?:esta|ta|vai|anda|estao as coisas)|resum[aoe]|resumir|status|situacao|qual (?:e )?(?:a situacao|o status)|summary|summarize|how is)(?: n[oe]| d[oe]| o| of| the)* (?:projeto|project)(?: atual)?$"),
        R("project.summary", @"^(?:como (?:esta|ta|vai|anda|estao as coisas)|resum[aoe]|resumir|status|situacao|qual (?:e )?(?:a situacao|o status)|summary|summarize|how is)(?: n[oe]| d[oe]| o| of| the)* (?:projeto|project) (?<n>.+)$", Name),
        R("project.open", @"^(?:abr(?:a|e|ir)|mud(?:a|e|ar)|troc(?:a|ar)|troque|volt(?:a|e|ar)|vamos|entr(?:a|e|ar)|open|switch|go back|let s)(?: falar| trabalhar| voltar| talk| work)?(?: sobre| para| pra| pro| no| do| de| ao| o| to| about| on| the)* (?:projeto|project) (?<n>.+)$", Name),
    ];

    private static Dictionary<string, object> Save(Match m)
    {
        var a = new Dictionary<string, object> { ["text"] = m.Groups["t"].Value };
        if (m.Groups["k"].Success) a["kind"] = KindOf(m.Groups["k"].Value);
        return a;
    }
    private static Dictionary<string, object> Name(Match m) => new() { ["name"] = m.Groups["n"].Value };

    private static string KindOf(string word) => word[..3] switch
    {
        "dec" => MemoryKind.Decision, "ris" => MemoryKind.Risk, "imp" or "blo" => MemoryKind.Blocker, "pre" => MemoryKind.Preference, _ => MemoryKind.Task,
    };

    /// <summary>
    /// As regras leem a frase sem acento nem pontuação; o que vai ser guardado precisa sair como foi dito.
    /// O trecho capturado é sempre o fim da frase: anda de trás para a frente até achar onde ele começa.
    /// </summary>
    private static ToolCall Restore(ToolCall call, string said)
    {
        if (call.Tool.StartsWith("diagram.", StringComparison.Ordinal)) return call with { Arguments = call.Arguments.ToDictionary(a => a.Key, a => a.Value is string v && a.Key is "text" or "at" or "name" ? Slice(said, (string)a.Value) : a.Value) };
        if (call.Tool.StartsWith("work.", StringComparison.Ordinal)) return call with { Arguments = call.Arguments.ToDictionary(a => a.Key, a => a.Value is string v && a.Key is "title" or "which" or "to" or "place" ? Slice(said, (string)a.Value) : a.Value) };
        if (call.Tool.StartsWith("map.", StringComparison.Ordinal) || call.Tool.StartsWith("weather.", StringComparison.Ordinal) || call.Tool is "web.lookup" or "world.time" or "minutes.start" or "focus.start")
            return call with { Arguments = call.Arguments.ToDictionary(a => a.Key, a => a.Value is string v && a.Key is "place" or "what" or "to" or "from" or "query" or "title" or "on" ? Slice(said, (string)a.Value) : a.Value) };
        if (!call.Tool.StartsWith("memory.", StringComparison.Ordinal) && !call.Tool.StartsWith("project.", StringComparison.Ordinal)) return call;
        var exact = new Dictionary<string, object>(call.Arguments);
        foreach (var key in new[] { "text", "name", "about" }) if (exact.TryGetValue(key, out var v)) exact[key] = AsSaid(said, (string)v);
        return call with { Arguments = exact };
    }

    /// <summary>O mesmo trecho com os acentos e a pontuação de quem falou, e nada além dele.</summary>
    internal static string Slice(string said, string plain)
    {
        var wanted = plain.Split(' '); var words = Regex.Matches(said, @"[\p{L}\p{M}\p{Nd}]+");
        for (var i = words.Count - wanted.Length; i >= 0; i--)
            if (wanted.Select((w, j) => Plain(words[i + j].Value) == w).All(x => x)) return said[words[i].Index..(words[i + wanted.Length - 1].Index + words[i + wanted.Length - 1].Length)];
        return plain;
    }

    internal static string AsSaid(string said, string plain)
    {
        var wanted = plain.Split(' '); var words = Regex.Matches(said, @"[\p{L}\p{M}\p{Nd}]+"); var at = wanted.Length - 1;
        for (var i = words.Count - 1; i >= 0; i--)
            if (Plain(words[i].Value) == wanted[at] && --at < 0) return said[words[i].Index..].Trim().TrimEnd('.', '!', '?', ',', ';', ' ');
        return plain;
    }
    internal static string Plain(string word) => string.Concat(word.Normalize(System.Text.NormalizationForm.FormD).Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}
