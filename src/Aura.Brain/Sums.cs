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
        - "facts": cada número do pedido e o que ele é nesta história, com a unidade: quem gastou, o que já ficou pronto, de quando é, o que falta. Se um "mil" ou um "por cento" foi dito uma vez e vale para dois números, complete. Inclua o que o pedido manda tirar ou juntar, mesmo sem número;
        - "relation": em poucas palavras, o que foi pedido e a regra ou fórmula que vale nesse caso, com tudo o que o pedido manda tirar ou somar. Desconfie da primeira ideia. Não diga o resultado: você ainda não o tem;
        - "sums": os passos da conta, na ordem. Em "what", o que o passo descobre, com a unidade. Em "expression", só números, ponto decimal, + - * / ^, sqrt(x), ceil(x) para arredondar para cima, ceil(x; 10; 16; 20) para o primeiro valor da lista que não é menor que x, min(x; y), max(x; y) e parênteses. Cada passo tem em "name" um nome curto, só com letras e sem acento. Para usar um passo anterior, escreva o nome dele na expressão.
        Não gaste passo para repetir um número do pedido: use-o direto. O último passo dá exatamente o que está em "asked", já somado, descontado e convertido: confira que nenhum pedaço ficou de fora e que as unidades combinam (giga são mil mega; um byte são 8 bits; uma hora são 3600 segundos); hora do relógio se conta em minutos desde a meia-noite, e pare nos minutos, porque a hora sai pronta deles; o que se compra ou se conta inteiro usa ceil.
        Por cento é dividir por 100: 5% é 0.05. Desconto, aumento e variação em por cento se medem sobre o valor de antes. Taxa e tempo na mesma unidade. Produção = quantos trabalham x o que um só faz por unidade de tempo x tempo. O que corre ao mesmo tempo dura o tempo do mais demorado; o que corre em sequência se soma: some primeiro cada caminho inteiro e só então pegue o maior.
        Não calcule de cabeça: escreva a expressão e ela será resolvida exatamente. Se o pedido é um conselho, uma escolha ou uma explicação, sem conta que ajude, deixe "sums" vazio.]
        """;

    public static JsonObject Schema => new()
    {
        ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("tool", "asked", "facts", "relation", "sums"),
        ["properties"] = new JsonObject
        {
            ["tool"] = new JsonObject { ["const"] = "sums" }, ["asked"] = new JsonObject { ["type"] = "string", ["maxLength"] = 160 },
            ["facts"] = new JsonObject { ["type"] = "array", ["maxItems"] = Most, ["items"] = new JsonObject { ["type"] = "string", ["maxLength"] = 90 } }, ["relation"] = new JsonObject { ["type"] = "string", ["maxLength"] = 600 },
            ["sums"] = new JsonObject
            {
                ["type"] = "array", ["maxItems"] = Most,
                ["items"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("name", "what", "expression"), ["properties"] = new JsonObject { ["name"] = new JsonObject { ["type"] = "string", ["maxLength"] = 16 }, ["what"] = new JsonObject { ["type"] = "string", ["maxLength"] = 80 }, ["expression"] = new JsonObject { ["type"] = "string", ["maxLength"] = 120 } } },
            },
        },
    };

    /// <summary>
    /// O que não fecha numa conta já montada: um passo não pôde ser calculado, foi calculado e esquecido (achou "6 bits livres" e elevou 2 a 26),
    /// ou o último só repete um número em vez de fazer a conta. Não diz qual é o certo: só aponta, e ele olha de novo, uma vez.
    /// </summary>
    /// <returns>O aviso para juntar ao pedido, ou vazio.</returns>
    public static string Doubt(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var root = json.RootElement; var lost = new List<string>(); var steps = Steps(root, lost); var wrong = new List<string>(lost.Take(1).Select(e => $"\"{e}\" não pôde ser calculado: use só números, passos anteriores e as funções da lista"));
            if (steps.Count > 1 && !Operator().IsMatch(steps[^1].Expression) && !steps[^1].Expression.Contains('(', StringComparison.Ordinal) && !Word().IsMatch(steps[^1].Expression)) wrong.Add("o último passo só repete um número, sem fazer a conta que leva até ele");
            foreach (var (s, i) in steps.SkipLast(1).Select((s, i) => (s, i)))
            {
                if (!Operator().IsMatch(s.Expression)) continue; var after = steps.Skip(i + 1).Select(n => n.Expression).ToArray();
                if (after.Any(e => Word().Matches(e).Any(w => w.Value.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) || Tight(e).Contains(Tight(s.Expression), StringComparison.Ordinal) || Number().Matches(e).Any(m => m.Value == s.Value.ToString("0.######", CultureInfo.InvariantCulture)))) continue;
                var own = Number().Matches(s.Expression).Select(m => m.Value).ToHashSet(); if (after.Any(e => Number().Matches(e).Any(m => own.Contains(m.Value)))) wrong.Add($"o passo \"{s.What}\" deu {s.Value.ToString("0.######", CultureInfo.InvariantCulture)} e nenhum passo seguinte usou esse valor");
            }
            return wrong.Count == 0 ? "" : $"\n[Você montou antes: {string.Join("; ", root.GetProperty("sums").EnumerateArray().Select(s => s.GetProperty("expression").GetString()))}. Confira, porque {string.Join("; ", wrong.Take(2))}. Se estava certo, monte igual.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }
    private readonly record struct Step(string Name, string What, string Expression, decimal Value);
    private static List<Step> Steps(JsonElement root, List<string>? failed = null)
    {
        var results = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase); var steps = new List<Step>();
        foreach (var s in root.GetProperty("sums").EnumerateArray().Take(Most))
        {
            var name = s.GetProperty("name").GetString() ?? ""; var expression = s.GetProperty("expression").GetString() ?? ""; var lost = false;
            var ready = Word().Replace(Comma().Replace(expression, ";"), m => m.Value.ToLowerInvariant() is "sqrt" or "raiz" or "ceil" or "max" or "min" ? m.Value.ToLowerInvariant() : results.TryGetValue(m.Value, out var r) ? $"({r.ToString(CultureInfo.InvariantCulture)})" : Lost());
            if ((lost ? null : Calculator.Solve(ready)) is not { } done) { failed?.Add(expression); continue; } results[name] = done; steps.Add(new(name, LocalMind.Clean(s.GetProperty("what").GetString()), expression, done));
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
            using var json = JsonDocument.Parse(text); var root = json.RootElement; var lines = new StringBuilder(); var failed = new List<string>(); var steps = Steps(root, failed); if (steps.Count == 0) return "";
            var asked = root.TryGetProperty("asked", out var a) ? LocalMind.Clean(a.GetString()) : "";
            foreach (var (s, i) in steps.Select((s, i) => (s, i))) lines.Append($"- {s.What}: {s.Expression} = {s.Value.ToString("0.######", CultureInfo.InvariantCulture)}{Clock(s.What, s.Value)}{Share(i == steps.Count - 1 ? s.What + " " + asked : s.What, s)}\n");
            if (failed.Count == 0 && steps.Count > 1) lines.Append($"O que foi pedido é o último resultado{(asked.Length > 0 ? $" ({asked})" : "")}; os outros são o caminho até ele.\n");
            return $"\n[Contas resolvidas pela calculadora, exatas:\n{lines}Copie estes resultados, sem refazer nenhuma conta de cabeça; arredonde só na fala e escreva os números em algarismos, nunca por extenso. Responda só o que foi pedido, sem juntar outro total que ninguém pediu. Se algum deles contradiz o enunciado, ou se na vida real a conta sozinha engana, diga o que vale. Comece pela resposta ao que foi pedido, com o número e a unidade.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }

    [GeneratedRegex(@"[\p{L}_][\p{L}\d_]*", RegexOptions.CultureInvariant)] private static partial Regex Word();
    /// <summary>"700 minutos" não é jeito de dizer hora nem demora, e o cérebro erra ao converter: vai pronto ao lado.</summary>
    private static string Clock(string what, decimal v)
    {
        // Contado desde a meia-noite é hora do relógio, e não demora: 1450 é 00:10 do dia seguinte.
        if (Midnight().IsMatch(what) && v is >= 0 and < 4320 && v == Math.Floor(v)) { var at = (int)v; return $" (no relógio, {at / 60 % 24:00}:{at % 60:00}{(at >= 1440 ? " do dia seguinte" : "")})"; }
        var minutes = Money().IsMatch(what) ? 0 : Unit().Matches(what) is { Count: > 0 } all ? all[^1].Value.ToLowerInvariant()[..3] switch { "seg" when v >= 90 => v / 60, "min" when v >= 60 => v, "hor" when v != Math.Floor(v) => v * 60, _ => 0 } : 0;
        if (minutes is <= 0 or > 1_000_000) return ""; var whole = (int)Math.Round(minutes); return whole < 60 ? $" (cerca de {whole} minutos)" : $" ({whole / 60} h {whole % 60:00} min)";
    }
    /// <summary>"0,0045" não é jeito de dizer uma chance: a mesma conta em por cento vai pronta ao lado.</summary>
    private static string Share(string what, Step s) => s.Value is > 0 and < 1 && Percent().IsMatch(what) && !s.Expression.Contains("100", StringComparison.Ordinal) ? $" ({(s.Value * 100).ToString("0.####", CultureInfo.InvariantCulture)}%)" : "";
    [GeneratedRegex(@"\b(?:chance|probabilidade|porcentagem|percentual|por cento|taxa|juros)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Percent();
    [GeneratedRegex(@"\bminutos?\b.*\bdesde a meia[- ]noite\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Midnight();
    [GeneratedRegex(@"\breais\b|R\$|dólar|\bpor (?:hora|minuto|segundo)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Money();
    [GeneratedRegex(@"\b(?:segundos?|minutos?|horas?)\b(?! de| extras?| trabalhad)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Unit();
    /// <summary>Vírgula seguida de espaço, dentro de max ou min, separa dois valores; colada em algarismo é decimal.</summary>
    [GeneratedRegex(@",(?=\s)", RegexOptions.CultureInvariant)] private static partial Regex Comma();
}
