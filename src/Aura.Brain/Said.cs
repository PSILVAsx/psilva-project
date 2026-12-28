using System.Globalization;
using System.Text.RegularExpressions;

namespace Aura.Brain;

/// <summary>
/// Os números chegam ditos, por extenso, e um cérebro pequeno os lê mal: "mil e oitenta" virou 1.800. Aqui a leitura é feita por regra,
/// e o cérebro recebe cada número já em algarismos.
/// </summary>
internal static partial class Said
{
    private static readonly Dictionary<string, int> Small = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zero"] = 0, ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["três"] = 3, ["tres"] = 3, ["quatro"] = 4, ["cinco"] = 5, ["seis"] = 6, ["sete"] = 7, ["oito"] = 8, ["nove"] = 9, ["dez"] = 10,
        ["onze"] = 11, ["doze"] = 12, ["treze"] = 13, ["quatorze"] = 14, ["catorze"] = 14, ["quinze"] = 15, ["dezesseis"] = 16, ["dezessete"] = 17, ["dezoito"] = 18, ["dezenove"] = 19,
        ["vinte"] = 20, ["trinta"] = 30, ["quarenta"] = 40, ["cinquenta"] = 50, ["sessenta"] = 60, ["setenta"] = 70, ["oitenta"] = 80, ["noventa"] = 90, ["cem"] = 100, ["cento"] = 100,
        ["duzentos"] = 200, ["duzentas"] = 200, ["trezentos"] = 300, ["trezentas"] = 300, ["quatrocentos"] = 400, ["quatrocentas"] = 400, ["quinhentos"] = 500, ["quinhentas"] = 500, ["seiscentos"] = 600, ["seiscentas"] = 600,
        ["setecentos"] = 700, ["setecentas"] = 700, ["oitocentos"] = 800, ["oitocentas"] = 800, ["novecentos"] = 900, ["novecentas"] = 900,
    };

    /// <returns>Cada número por extenso com o seu valor, na ordem. "Um" sozinho é artigo e fica de fora.</returns>
    public static IReadOnlyList<(string Words, decimal Value)> Numbers(string text)
    {
        var words = Word().Matches(text); var all = new List<(string, decimal)>();
        for (var i = 0; i < words.Count;)
        {
            var start = i; if (i > 0 && words[i].Value.Equals("cento", StringComparison.OrdinalIgnoreCase) && words[i - 1].Value.Equals("por", StringComparison.OrdinalIgnoreCase)) { i++; continue; }
            if (Whole(words, ref i) is not { } n) { i = start + 1; continue; }
            // "zero vírgula oito", "um ponto cinco", "zero vírgula zero cinco": depois da vírgula, zeros na frente contam.
            if (i + 1 < words.Count && words[i].Value.ToLowerInvariant() is "vírgula" or "virgula" or "ponto")
            {
                var at = i + 1; var zeros = ""; while (at < words.Count && words[at].Value.Equals("zero", StringComparison.OrdinalIgnoreCase)) { zeros += "0"; at++; }
                var from = at; var rest = Whole(words, ref at); if (rest is not null || zeros.Length > 0) { i = rest is null ? from : at; n += decimal.Parse("0." + zeros + (rest?.ToString(CultureInfo.InvariantCulture) ?? ""), CultureInfo.InvariantCulture); }
            }
            var next = i < words.Count ? words[i].Value : ""; if (i == start + 1 && words[start].Value.ToLowerInvariant() is "um" or "uma" && next is not "por") continue;
            var end = words[i - 1]; all.Add((text[words[start].Index..(end.Index + end.Length)], n));
        }
        return all;
    }

    /// <returns>Lembrete para juntar ao pedido, ou vazio.</returns>
    public static string Reminder(string text) => Numbers(text).DistinctBy(n => n.Words).ToArray() is { Length: > 0 } all
        ? $"\n[Os números ditos, em algarismos: {string.Join("; ", all.Select(n => $"{n.Words} = {n.Value.ToString("0.######", CultureInfo.InvariantCulture)}"))}.]" : "";

    private static decimal? Whole(MatchCollection words, ref int i)
    {
        decimal total = 0, group = 0; var room = 1000; var any = false; var top = decimal.MaxValue; var joined = false;
        for (; i < words.Count; i++)
        {
            var w = words[i].Value.ToLowerInvariant();
            if (Small.TryGetValue(w, out var v) && (v < room && v > 0 || !any && v == 0))
            {
                group += v; any = true; joined = false; room = v >= 100 ? 100 : v is >= 20 and < 100 ? 10 : 0; if (v == 0) { i++; break; }
            }
            else if (w is "mil" or "milhão" or "milhões" or "milhoes" && (w == "mil" ? 1000m : 1_000_000m) is var scale && scale < top && (any ? group > 0 : w == "mil"))
            {
                total += (group == 0 ? 1 : group) * scale; group = 0; room = 1000; top = scale; any = true; joined = false;
            }
            else if (w == "e" && any && room > 1 && i + 1 < words.Count && Small.TryGetValue(words[i + 1].Value, out var after) && after > 0 && after < room) { joined = true; }
            else break;
            // Texto entre as palavras, como uma vírgula, separa dois números.
            if (i + 1 < words.Count && words[i + 1].Index - (words[i].Index + words[i].Length) != 1) { i++; break; }
        }
        if (joined) i--;
        return any ? total + group : null;
    }

    [GeneratedRegex(@"[\p{L}\d]+", RegexOptions.CultureInvariant)] private static partial Regex Word();
}
