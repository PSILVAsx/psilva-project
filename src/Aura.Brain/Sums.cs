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
        - "than" e "side": o bom senso antes da conta. Em "than", um número do pedido, na mesma unidade da resposta, com que dá para comparar; em "side", se a resposta tem de sair "more" (maior) ou "less" (menor) do que ele, na vida real. Quem gasta mais do que entrega termina gastando mais; quem dorme de noite dorme menos de 12 horas. Sem comparação que valha, use "unknown";
        - "sums": os passos da conta, na ordem. Em "what", o que o passo descobre, com a unidade. Em "expression", só números, ponto decimal, + - * / ^, sqrt(x), ceil(x) para arredondar para cima, min(x; y), max(x; y) e parênteses. Cada passo tem em "name" um nome curto, só com letras e sem acento. Para usar um passo anterior, escreva o nome dele na expressão.
        Não gaste passo para repetir um número do pedido: use-o direto. O último passo dá exatamente o que está em "asked", já somado, descontado e convertido: confira que nenhum pedaço ficou de fora e que as unidades combinam (giga são mil mega; um byte são 8 bits; uma hora são 3600 segundos); hora do relógio se conta em minutos desde a meia-noite; o que se compra ou se conta inteiro usa ceil.
        Por cento é dividir por 100: 5% é 0.05. Taxa e tempo na mesma unidade. Produção = quantos trabalham x o que um só faz por unidade de tempo x tempo. O que corre ao mesmo tempo dura o tempo do mais demorado; o que corre em sequência se soma.
        Não calcule de cabeça: escreva a expressão e ela será resolvida exatamente. Se o pedido é um conselho, uma escolha ou uma explicação, sem conta que ajude, deixe "sums" vazio.]
        """;

    public static JsonObject Schema => new()
    {
        ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("tool", "asked", "relation", "than", "side", "sums"),
        ["properties"] = new JsonObject
        {
            ["tool"] = new JsonObject { ["const"] = "sums" }, ["asked"] = new JsonObject { ["type"] = "string", ["maxLength"] = 160 }, ["relation"] = new JsonObject { ["type"] = "string", ["maxLength"] = 600 },
            ["than"] = new JsonObject { ["type"] = "string", ["maxLength"] = 24 }, ["side"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("more", "less", "unknown") },
            ["sums"] = new JsonObject
            {
                ["type"] = "array", ["maxItems"] = Most,
                ["items"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("name", "what", "expression"), ["properties"] = new JsonObject { ["name"] = new JsonObject { ["type"] = "string", ["maxLength"] = 16 }, ["what"] = new JsonObject { ["type"] = "string", ["maxLength"] = 80 }, ["expression"] = new JsonObject { ["type"] = "string", ["maxLength"] = 120 } } },
            },
        },
    };

    /// <summary>
    /// O que não fecha numa conta já montada: o resultado foi para o lado contrário do que o próprio cérebro esperava, ou um passo foi calculado e
    /// esquecido (achou "6 bits livres" e elevou 2 a 26). Não diz qual é o certo: só aponta, e ele olha de novo, uma vez.
    /// </summary>
    /// <returns>O aviso para juntar ao pedido, ou vazio.</returns>
    public static string Doubt(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var root = json.RootElement; var steps = Steps(root); if (steps.Count == 0) return ""; var last = steps[^1]; var wrong = new List<string>();
            foreach (var (s, i) in steps.SkipLast(1).Select((s, i) => (s, i)))
            {
                if (!Operator().IsMatch(s.Expression)) continue; var after = steps.Skip(i + 1).Select(n => n.Expression).ToArray();
                if (after.Any(e => Word().Matches(e).Any(w => w.Value.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) || Tight(e).Contains(Tight(s.Expression), StringComparison.Ordinal) || Number().Matches(e).Any(m => m.Value == s.Value.ToString("0.######", CultureInfo.InvariantCulture)))) continue;
                var own = Number().Matches(s.Expression).Select(m => m.Value).ToHashSet(); if (after.Any(e => Number().Matches(e).Any(m => own.Contains(m.Value)))) wrong.Add($"o passo \"{s.What}\" deu {s.Value.ToString("0.######", CultureInfo.InvariantCulture)} e nenhum passo seguinte usou esse valor");
            }
            if (root.TryGetProperty("side", out var side) && side.GetString() is "more" or "less" && Calculator.Solve(root.GetProperty("than").GetString() ?? "") is { } than && than != 0 && last.Value != than && last.Value > than != (side.GetString() == "more"))
                wrong.Add($"você esperava um resultado {(side.GetString() == "more" ? "maior" : "menor")} do que {than.ToString("0.######", CultureInfo.InvariantCulture)} e a conta deu {last.Value.ToString("0.######", CultureInfo.InvariantCulture)}");
            return wrong.Count == 0 ? "" : $"\n[Você montou antes: {string.Join("; ", steps.Select(s => s.Expression))}. Confira, porque {string.Join("; ", wrong.Take(2))}. Veja se a fórmula está invertida, se um valor foi trocado por outro ou se a hora ou a unidade está errada. Se estava certo, monte igual.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }
    private readonly record struct Step(string Name, string What, string Expression, decimal Value);
    private static List<Step> Steps(JsonElement root)
    {
        var results = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase); var steps = new List<Step>();
        foreach (var s in root.GetProperty("sums").EnumerateArray().Take(Most))
        {
            var name = s.GetProperty("name").GetString() ?? ""; var expression = s.GetProperty("expression").GetString() ?? ""; var lost = false;
            var ready = Word().Replace(Comma().Replace(expression, ";"), m => m.Value.ToLowerInvariant() is "sqrt" or "raiz" or "ceil" or "max" or "min" ? m.Value.ToLowerInvariant() : results.TryGetValue(m.Value, out var r) ? $"({r.ToString(CultureInfo.InvariantCulture)})" : Lost());
            if ((lost ? null : Calculator.Solve(ready)) is not { } done) continue; results[name] = done; steps.Add(new(name, LocalMind.Clean(s.GetProperty("what").GetString()), expression, done));
            string Lost() { lost = true; return "?"; }
        }
        return steps;
    }
    private static string Tight(string expression) => expression.Replace(" ", "", StringComparison.Ordinal);
    [GeneratedRegex(@"[-+*/^]", RegexOptions.CultureInvariant)] private static partial Regex Operator();
    [GeneratedRegex(@"\d+(?:\.\d+)?", RegexOptions.CultureInvariant)] private static partial Regex Number();

    /// <returns>As contas resolvidas, para juntar ao pedido; vazio se não havia conta ou se nenhuma pôde ser feita.</returns>
    public static string Solve(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var lines = new StringBuilder();
            foreach (var s in Steps(json.RootElement)) lines.Append($"- {s.What}: {s.Expression} = {s.Value.ToString("0.######", CultureInfo.InvariantCulture)}{Clock(s.What, s.Value)}\n");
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
