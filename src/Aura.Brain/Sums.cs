using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aura.Core.World;

namespace Aura.Brain;

/// <summary>
/// O cérebro entende o problema e monta a conta; quem calcula é o computador. Pensando sozinho ele acertava o caminho e errava a multiplicação:
/// mil reais a 1% ao mês "viravam" 1.116 em um ano, e são 1.126,83. Nenhuma resposta está pronta aqui: só a troca de quem faz a aritmética.
/// </summary>
internal static partial class Sums
{
    private const int Most = 6;
    public const string Ask = """

        [Não responda ainda. Primeiro monte a conta deste pedido:
        - "relation": em poucas palavras, o que foi pedido, a regra ou fórmula que vale nesse caso e o que ela dá quando os números são extremos; desconfie da primeira ideia;
        - "sums": os passos da conta, na ordem. Em "what", o que o passo descobre, com a unidade. Em "expression", só números, ponto decimal, + - * / ^ e parênteses. Para usar o resultado de um passo anterior, escreva a letra dele: a é o primeiro, b o segundo, c o terceiro.
        Não calcule de cabeça: escreva a expressão e ela será resolvida exatamente. Se não há conta nenhuma a fazer, deixe "sums" vazio.]
        """;

    public static JsonObject Schema => new()
    {
        ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("tool", "relation", "sums"),
        ["properties"] = new JsonObject
        {
            ["tool"] = new JsonObject { ["const"] = "sums" }, ["relation"] = new JsonObject { ["type"] = "string", ["maxLength"] = 600 },
            ["sums"] = new JsonObject
            {
                ["type"] = "array", ["maxItems"] = Most,
                ["items"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("what", "expression"), ["properties"] = new JsonObject { ["what"] = new JsonObject { ["type"] = "string", ["maxLength"] = 80 }, ["expression"] = new JsonObject { ["type"] = "string", ["maxLength"] = 120 } } },
            },
        },
    };

    /// <returns>As contas resolvidas, para juntar ao pedido; vazio se não havia conta ou se nenhuma pôde ser feita.</returns>
    public static string Solve(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var results = new List<decimal?>(); var lines = new StringBuilder();
            foreach (var s in json.RootElement.GetProperty("sums").EnumerateArray().Take(Most))
            {
                var what = LocalMind.Clean(s.GetProperty("what").GetString()); var expression = s.GetProperty("expression").GetString() ?? ""; var lost = false;
                var ready = Letter().Replace(expression, m => m.Value[0] - 'a' is var i && i < results.Count && results[i] is { } r ? $"({r.ToString(CultureInfo.InvariantCulture)})" : Lost());
                var v = lost ? null : Calculator.Solve(ready); results.Add(v); if (v is { } done) lines.Append($"- {what}: {expression} = {done.ToString("0.######", CultureInfo.InvariantCulture)}\n");
                string Lost() { lost = true; return "?"; }
            }
            if (lines.Length == 0) return "";
            return $"\n[Você já montou este problema assim: {LocalMind.Clean(json.RootElement.GetProperty("relation").GetString())}\nContas resolvidas pela calculadora, exatas:\n{lines}Use estes resultados sem refazer nenhuma conta de cabeça; arredonde só na fala. Se algum deles contradiz o enunciado, diga o que vale. Comece pela resposta, com o número e a unidade.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }

    [GeneratedRegex(@"(?<![A-Za-z])[a-f](?![A-Za-z])", RegexOptions.CultureInvariant)] private static partial Regex Letter();
}
