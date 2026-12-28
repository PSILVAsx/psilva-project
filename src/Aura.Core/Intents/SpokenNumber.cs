using System.Globalization;
using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>Lê números de 0 a 100 como o reconhecedor os escreve: "40", "quarenta e cinco", "forty five", "metade".</summary>
internal static partial class SpokenNumber
{
    private static readonly Dictionary<string, int> Values = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["tres"] = 3, ["quatro"] = 4, ["cinco"] = 5, ["seis"] = 6, ["sete"] = 7, ["oito"] = 8, ["nove"] = 9, ["dez"] = 10,
        ["onze"] = 11, ["doze"] = 12, ["treze"] = 13, ["catorze"] = 14, ["quatorze"] = 14, ["quinze"] = 15, ["dezesseis"] = 16, ["dezessete"] = 17, ["dezoito"] = 18, ["dezenove"] = 19,
        ["vinte"] = 20, ["trinta"] = 30, ["quarenta"] = 40, ["cinquenta"] = 50, ["sessenta"] = 60, ["setenta"] = 70, ["oitenta"] = 80, ["noventa"] = 90, ["cem"] = 100,
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90, ["hundred"] = 100,
        ["metade"] = 50, ["meio"] = 50, ["half"] = 50, ["maximo"] = 100, ["max"] = 100, ["maximum"] = 100, ["full"] = 100, ["minimo"] = 5, ["minimum"] = 5,
        ["primeiro"] = 1, ["primeira"] = 1, ["segundo"] = 2, ["segunda"] = 2, ["terceiro"] = 3, ["terceira"] = 3, ["quarto"] = 4, ["quarta"] = 4, ["quinto"] = 5, ["quinta"] = 5, ["sexto"] = 6, ["sexta"] = 6,
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6, ["ultimo"] = -1, ["ultima"] = -1, ["last"] = -1,
    };
    /// <summary>"o segundo", "a ultima", "numero 3": a posição, com -1 para o último. Nulo se a frase for outra coisa.</summary>
    public static int? Ordinal(string text)
    {
        var s = text; foreach (var a in new[] { "o ", "a ", "the ", "numero ", "number " }) if (s.StartsWith(a, StringComparison.Ordinal)) s = s[a.Length..];
        if (s.EndsWith(" one", StringComparison.Ordinal)) s = s[..^4];
        return System.Text.RegularExpressions.Regex.IsMatch(s, $"^(?:{Ordinals})$") ? Values.TryGetValue(s, out var v) ? v : int.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : null;
    }
    public const string Ordinals = "primeir[oa]|segund[oa]|terceir[oa]|quart[oa]|quint[oa]|sext[oa]|ultim[oa]|first|second|third|fourth|fifth|sixth|last|[1-8]";

    /// <summary>O primeiro número do texto já normalizado, ou null. Fora de 0 a 100 também é null.</summary>
    public static int? In(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            if (Read(words[i]) is not { } n) continue;
            // "um pouco" não é o número um.
            if (words[i] is "um" or "uma" && i + 1 < words.Length && words[i + 1] is "pouco" or "pouquinho" or "tanto") continue;
            if (n is >= 20 and <= 90 && n % 10 == 0)
            {
                var next = i + 1 < words.Length && words[i + 1] == "e" ? i + 2 : i + 1;
                if (next < words.Length && Read(words[next]) is >= 1 and <= 9 and var unit) n += unit;
            }
            return n is >= -1 and <= 100 ? n : null;
        }
        return null;
    }
    private static int? Read(string word) => Digits().IsMatch(word) ? int.Parse(word, CultureInfo.InvariantCulture) : Values.TryGetValue(word, out var v) ? v : null;
    [GeneratedRegex(@"^\d{1,4}$")] private static partial Regex Digits();
}
