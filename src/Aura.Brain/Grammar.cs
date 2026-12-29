using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Aura.Brain;

/// <summary>
/// Traduz o formato da resposta para a gramática do motor, sem lugar para quebras de linha nem recuos.
/// A tradução do próprio motor os permite, e no processador cada símbolo a mais custa tempo.
/// Além do formato comum, aceita em textos "has": a fala traz este trecho.
/// O espaço depois dos dois-pontos fica: sem ele o modelo, que aprendeu a escrever assim, escolheu errado 3 de 10 vezes.
/// </summary>
internal static partial class Grammar
{
    private const string Letters = """
        char ::= [^"\\\x7F\x00-\x1FASIA] | "\\" (["\\/bfnrt] | "u" [0-9a-fA-F]{4})
        plain ::= [^"\\\[\]{}\x7F\x00-\x1F]
        integer ::= "-"? [0-9]{1,15}
        lead ::= [^ "\\0-9²³¹⁰-⁹₀-₉½¼¾\x7F\x00-\x1FASIA]{1,18} " "
        boolean ::= "true" | "false"

        """;

    /// <param name="heard">O pedido. Sem nada de chinês, japonês ou coreano nele, essas letras ficam fora: o modelo, que nasceu na China, às vezes troca uma palavra no meio da frase.</param>
    public static string From(JsonNode schema, string heard = "") { var named = new StringBuilder(); return "root ::= " + Rule(schema, named) + "\n" + named + Letters.Replace("ASIA", Asian().IsMatch(heard) ? "" : @"\u2E80-\uD7AF\uF900-\uFAFF\uFF00-\uFFEF", StringComparison.Ordinal); }
    [GeneratedRegex(@"[\u2E80-\uD7AF\uF900-\uFAFF]|\b(?:chin[eê]s\w*|japon[eê]s\w*|corean[oa]s?|mandarim|cantonês|kanji|hiragana|katakana|hangul|china|japão|coreia|chinese|japanese|korean|mandarin)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Asian();

    private static string Rule(JsonNode s, StringBuilder named)
    {
        if (s["anyOf"] is JsonArray any) return "(" + string.Join(" | ", any.Select(a => Rule(a!, named))) + ")";
        if (s["const"] is { } only) return Literal(only.ToJsonString());
        if (s["enum"] is JsonArray values) return "(" + string.Join(" | ", values.Select(v => Literal(v!.ToJsonString()))) + ")";
        return (string?)s["type"] switch
        {
            "integer" => "integer", "boolean" => "boolean",
            // Um limite que a tradução ignora em silêncio parece valer e não vale: aconteceu com "pattern".
            "string" when s["pattern"] is not null => throw new NotSupportedException("Use \"has\" no lugar de \"pattern\"."),
            // Nome de passo de conta: "preço final" não podia ser usado na expressão seguinte, e a conta era montada de novo.
            "string" when s["word"] is not null => $"\"\\\"\" [a-z] [a-z_]{{0,{(int)s["maxLength"]! - 1}}} \"\\\"\"",
            // O resultado entra sempre entre palavras. Contado em letras, o limite caía no meio de uma, e saiu "doze metros quadrad8os".
            "string" when (string?)s["has"] is { } inside => $"\"\\\"\" lead{{1,14}} [(/]? {Literal(JsonValue.Create(inside).ToJsonString(Plain)[1..^1])} ([^\"\\\\0-9\\x7F\\x00-\\x1F] char{{0,300}})? \"\\\"\"",
            // Numa célula de tabela, "] dias" era começo de lixo que se repetia até o fim.
            "string" when s["plain"] is not null => $"\"\\\"\" plain{{0,{(int)s["maxLength"]!}}} \"\\\"\"",
            "string" => $"\"\\\"\" char{((int?)s["maxLength"] is { } most ? $"{{0,{most}}}" : "*")} \"\\\"\"",
            "array" when s["prefixItems"] is JsonArray cells => "\"[\" " + string.Join(" \",\" ", cells.Select(c => Rule(c!, named))) + " \"]\"",
            "array" when (int?)s["maxItems"] is { } most => List(s, most, named),
            "object" => Fields(s, named),
            var other => throw new NotSupportedException($"Formato sem tradução: {other}"),
        };
    }

    // O item da lista ganha nome próprio, para não repetir a definição inteira.
    private static string List(JsonNode s, int most, StringBuilder named)
    {
        var item = Rule(s["items"]!, named); var name = "item" + named.Length; named.Append(name).Append(" ::= ").Append(item).Append('\n');
        var few = (int?)s["minItems"] ?? 0; var list = $"{name} (\",\" {name}){{{Math.Max(0, few - 1)},{most - 1}}}"; return few > 0 ? $"\"[\" {list} \"]\"" : $"\"[\" ({list})? \"]\"";
    }

    // Obrigatórios primeiro; os opcionais vêm depois, cada um com a sua vírgula. Todo objeto daqui começa por um obrigatório.
    private static string Fields(JsonNode s, StringBuilder named)
    {
        var required = s["required"]!.AsArray().Select(r => (string)r!).ToHashSet(StringComparer.Ordinal); var text = new StringBuilder("\"{\""); var first = true;
        foreach (var (name, value) in s["properties"]!.AsObject().OrderBy(p => !required.Contains(p.Key)))
        {
            if (first && !required.Contains(name)) throw new NotSupportedException("O primeiro campo precisa ser obrigatório.");
            var field = Literal((first ? "" : ",") + JsonValue.Create(name).ToJsonString() + ": ") + " " + Rule(value!, named); first = false;
            text.Append(' ').Append(required.Contains(name) ? field : $"({field})?");
        }
        return text.Append(" \"}\"").ToString();
    }

    private static readonly System.Text.Json.JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Literal(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
