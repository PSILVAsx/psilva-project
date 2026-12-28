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
    private const int Most = 8;
    public const string Ask = """

        [Não responda ainda. Primeiro monte a conta deste pedido:
        - "asked": o que exatamente a pessoa quer saber, e em que unidade a resposta serve para ela;
        - "relation": em poucas palavras, o que foi pedido e a regra ou fórmula que vale nesse caso, com tudo o que o pedido manda tirar ou somar. Desconfie da primeira ideia. Não diga o resultado: você ainda não o tem;
        - "sums": os passos da conta, na ordem. Em "what", o que o passo descobre, com a unidade. Em "expression", só números, ponto decimal, + - * / ^, sqrt(x), ceil(x) para arredondar para cima, min(x; y), max(x; y) e parênteses. Cada passo tem em "name" um nome curto, só com letras e sem acento. Para usar um passo anterior, escreva o nome dele na expressão.
        Não gaste passo para repetir um número do pedido: use-o direto. O último passo dá exatamente o que está em "asked", já somado, descontado e convertido: confira que nenhum pedaço ficou de fora e que as unidades combinam (giga são mil mega; um byte são 8 bits; uma hora são 3600 segundos); hora do relógio se conta em minutos desde a meia-noite; o que se compra ou se conta inteiro usa ceil.
        Por cento é dividir por 100: 5% é 0.05. Taxa e tempo na mesma unidade. Produção = quantos trabalham x o que um só faz por unidade de tempo x tempo. O que corre ao mesmo tempo dura o tempo do mais demorado; o que corre em sequência se soma.
        Não calcule de cabeça: escreva a expressão e ela será resolvida exatamente. Se o pedido é um conselho, uma escolha ou uma explicação, sem conta que ajude, deixe "sums" vazio.]
        """;

    public static JsonObject Schema => new()
    {
        ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("tool", "asked", "relation", "sums"),
        ["properties"] = new JsonObject
        {
            ["tool"] = new JsonObject { ["const"] = "sums" }, ["asked"] = new JsonObject { ["type"] = "string", ["maxLength"] = 160 }, ["relation"] = new JsonObject { ["type"] = "string", ["maxLength"] = 600 },
            ["sums"] = new JsonObject
            {
                ["type"] = "array", ["maxItems"] = Most,
                ["items"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("name", "what", "expression"), ["properties"] = new JsonObject { ["name"] = new JsonObject { ["type"] = "string", ["maxLength"] = 16 }, ["what"] = new JsonObject { ["type"] = "string", ["maxLength"] = 80 }, ["expression"] = new JsonObject { ["type"] = "string", ["maxLength"] = 120 } } },
            },
        },
    };

    /// <returns>As contas resolvidas, para juntar ao pedido; vazio se não havia conta ou se nenhuma pôde ser feita.</returns>
    public static string Solve(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var results = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase); var lines = new StringBuilder();
            foreach (var s in json.RootElement.GetProperty("sums").EnumerateArray().Take(Most))
            {
                var what = LocalMind.Clean(s.GetProperty("what").GetString()); var expression = s.GetProperty("expression").GetString() ?? ""; var lost = false;
                var ready = Word().Replace(Comma().Replace(expression, ";"), m => m.Value.ToLowerInvariant() is "sqrt" or "raiz" or "ceil" or "max" or "min" ? m.Value.ToLowerInvariant() : results.TryGetValue(m.Value, out var r) ? $"({r.ToString(CultureInfo.InvariantCulture)})" : Lost());
                var v = lost ? null : Calculator.Solve(ready); if (v is not { } done) continue; results[s.GetProperty("name").GetString() ?? ""] = done; lines.Append($"- {what}: {expression} = {done.ToString("0.######", CultureInfo.InvariantCulture)}{Clock(what, done)}\n");
                string Lost() { lost = true; return "?"; }
            }
            if (lines.Length == 0) return "";
            return $"\n[Contas resolvidas pela calculadora, exatas:\n{lines}Copie estes resultados, sem refazer nenhuma conta de cabeça; arredonde só na fala e escreva os números em algarismos, nunca por extenso. Responda só o que foi pedido, sem juntar outro total que ninguém pediu. Se algum deles contradiz o enunciado, ou se na vida real a conta sozinha engana, diga o que vale. Comece pela resposta ao que foi pedido, com o número e a unidade.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }

    [GeneratedRegex(@"[\p{L}_][\p{L}\d_]*", RegexOptions.CultureInvariant)] private static partial Regex Word();
    /// <summary>"700 minutos" não é jeito de dizer hora nem demora, e o cérebro erra ao converter: vai pronto ao lado.</summary>
    private static string Clock(string what, decimal v)
    {
        var minutes = Money().IsMatch(what) ? 0 : Unit().Matches(what) is { Count: > 0 } all ? all[^1].Value.ToLowerInvariant()[..3] switch { "seg" when v >= 90 => v / 60, "min" when v >= 60 => v, "hor" when v != Math.Floor(v) => v * 60, _ => 0 } : 0;
        if (minutes is <= 0 or > 1_000_000) return ""; var whole = (int)Math.Round(minutes); return whole < 60 ? $" (cerca de {whole} minutos)" : $" ({whole / 60} h {whole % 60:00} min)";
    }
    [GeneratedRegex(@"\breais\b|R\$|dólar|\bpor (?:hora|minuto|segundo)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Money();
    [GeneratedRegex(@"\b(?:segundos?|minutos?|horas?)\b(?! de| extras?| trabalhad)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Unit();
    /// <summary>Vírgula seguida de espaço, dentro de max ou min, separa dois valores; colada em algarismo é decimal.</summary>
    [GeneratedRegex(@",(?=\s)", RegexOptions.CultureInvariant)] private static partial Regex Comma();
}
