using System.Text.RegularExpressions;
using Aura.Core.Intents;

namespace Aura.Brain;

/// <summary>
/// Habilidades: uma ficha curta de método por assunto, no formato aberto SKILL.md (nome, descrição e texto). O cérebro sabe de tudo um pouco, mas,
/// pequeno, erra o detalhe técnico com firmeza. A ficha traz a regra e o modo de pensar, nunca uma resposta pronta, e só entra quando a frase toca
/// no assunto: as instruções fixas não crescem.
/// </summary>
internal static partial class Skills
{
    public sealed record Skill(string Name, string Description, string[] When, string Body, bool Careful);

    private const int Most = 2;
    /// <summary>Só para as provas medirem quanto as fichas ajudam.</summary>
    internal static bool Off { get; set; }
    public static readonly IReadOnlyList<Skill> All = Load();

    /// <returns>As fichas do assunto, da mais para a menos próxima.</returns>
    public static IReadOnlyList<Skill> Find(string said, int most = Most)
    {
        var text = " " + IntentRouter.Normalize(said) + " "; if (Off || Order().IsMatch(text)) return [];
        var scored = All.Select(s => (Skill: s, Score: s.When.Sum(w => Weight(text, w)))).Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(most).ToList();
        // A segunda só entra quando toca no assunto quase tanto quanto a primeira: texto a mais distrai um cérebro pequeno.
        return [.. scored.Where(x => x.Score * 2 >= scored[0].Score).Select(x => x.Skill)];
    }

    /// <returns>Texto para juntar ao pedido, ou vazio.</returns>
    public static string For(string said, int most = Most) => Find(said, most) is { Count: > 0 } all
        ? $"[Ficha de especialista para este assunto. Raciocine com estas regras no caso concreto da pessoa e responda na sua voz; não recite a ficha nem diga que ela existe. Pedido para agir continua sendo ação.\n{string.Join("\n", all.Select(s => s.Body))}]\n" : "";

    /// <summary>Assunto em que a primeira resposta costuma errar: conta com regra, ou regra com exceção.</summary>
    public static bool Careful(string said) => Find(said) is { Count: > 0 } all && all[0].Careful;

    /// <summary>Expressão de duas palavras diz mais sobre o assunto do que uma palavra só.</summary>
    private static int Weight(string text, string when) => text.Contains(when.EndsWith('*') ? " " + when[..^1] : " " + when + " ", StringComparison.Ordinal) ? when.Contains(' ') ? 2 : 1 : 0;

    private static Skill[] Load()
    {
        var from = typeof(Skills).Assembly;
        return [.. from.GetManifestResourceNames().Where(n => n.EndsWith(".md", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(n => { using var r = new StreamReader(from.GetManifestResourceStream(n)!); return Parse(r.ReadToEnd()); })];
    }

    internal static Skill Parse(string text)
    {
        var parts = text.ReplaceLineEndings("\n").Split("---\n", 3); if (parts.Length != 3 || parts[0].Length > 0) throw new FormatException("Ficha sem cabeçalho.");
        var head = parts[1].Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(": ", 2)).ToDictionary(l => l[0], l => l[1], StringComparer.Ordinal);
        return new(head["name"], head["description"], [.. head["quando"].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(w => w.EndsWith('*') ? IntentRouter.Normalize(w[..^1]) + "*" : IntentRouter.Normalize(w))], parts[2].Trim(), head.GetValueOrDefault("pensar") == "sim");
    }

    /// <summary>Ordem curta para o computador: a ficha só atrasaria.</summary>
    [GeneratedRegex(@"^ (?:aura )?(?:pode |por favor )?(?:abr[aei]|abrir|fech\w+|toc[aru]\w*|paus\w+|aument\w+|abaix\w+|diminu\w+|instal\w+|desinstal\w+|bot[ae]|poe|coloc\w+|configur\w+|prepar[ae]|ajust[ae]|comec[ae]|inici[ae]|grav[ae]|salv[ae]|test[ae]|lig[ae]|deix[ae]|mand[ae]|troc[ae] (?:a cena|para a cena)|start|stop|record|set up|deslig\w+|lembr\w+|anot\w+|guard\w+|mostr\w+|open|close|play|pause|install|remind)(?: \S+){1,9} $", RegexOptions.CultureInvariant)] private static partial Regex Order();
}
