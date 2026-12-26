using System.Text;
using System.Text.Json.Nodes;

namespace Aura.Brain;

/// <summary>
/// Traduz o formato da resposta para a gramática do motor, sem lugar para quebras de linha nem recuos.
/// A tradução do próprio motor os permite, e no processador cada símbolo a mais custa tempo.
/// O espaço depois dos dois-pontos fica: sem ele o modelo, que aprendeu a escrever assim, escolheu errado 3 de 10 vezes.
/// </summary>
internal static class Grammar
{
    private const string Letters = """
        char ::= [^"\\\x7F\x00-\x1F] | "\\" (["\\/bfnrt] | "u" [0-9a-fA-F]{4})
        integer ::= "-"? [0-9]{1,15}
        boolean ::= "true" | "false"

        """;

    public static string From(JsonNode schema) => "root ::= " + Rule(schema) + "\n" + Letters;

    private static string Rule(JsonNode s)
    {
        if (s["anyOf"] is JsonArray any) return "(" + string.Join(" | ", any.Select(a => Rule(a!))) + ")";
        if (s["const"] is { } only) return Literal(only.ToJsonString());
        if (s["enum"] is JsonArray values) return "(" + string.Join(" | ", values.Select(v => Literal(v!.ToJsonString()))) + ")";
        return (string?)s["type"] switch
        {
            "integer" => "integer", "boolean" => "boolean",
            "string" => $"\"\\\"\" char{((int?)s["maxLength"] is { } most ? $"{{0,{most}}}" : "*")} \"\\\"\"",
            "array" when (int?)s["maxItems"] is { } most => $"\"[\" ({Rule(s["items"]!)} (\",\" {Rule(s["items"]!)}){{0,{most - 1}}})? \"]\"",
            "object" => Fields(s),
            var other => throw new NotSupportedException($"Formato sem tradução: {other}"),
        };
    }

    // Obrigatórios primeiro; os opcionais vêm depois, cada um com a sua vírgula. Todo objeto daqui começa por um obrigatório.
    private static string Fields(JsonNode s)
    {
        var required = s["required"]!.AsArray().Select(r => (string)r!).ToHashSet(StringComparer.Ordinal); var text = new StringBuilder("\"{\""); var first = true;
        foreach (var (name, value) in s["properties"]!.AsObject().OrderBy(p => !required.Contains(p.Key)))
        {
            if (first && !required.Contains(name)) throw new NotSupportedException("O primeiro campo precisa ser obrigatório.");
            var field = Literal((first ? "" : ",") + JsonValue.Create(name).ToJsonString() + ": ") + " " + Rule(value!); first = false;
            text.Append(' ').Append(required.Contains(name) ? field : $"({field})?");
        }
        return text.Append(" \"}\"").ToString();
    }

    private static string Literal(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
