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
        - "facts": cada número do pedido, em pares: ["o número com a unidade","o que ele é nesta história: quem gastou, o que já ficou pronto, de quando é, o que falta, o que só começa depois de quê"]. Se um "mil" ou um "por cento" foi dito uma vez e vale para dois números, complete. Inclua o que o pedido manda tirar ou juntar, mesmo sem número;
        - "relation": em poucas palavras, o que foi pedido e a regra ou fórmula que vale nesse caso, com tudo o que o pedido manda tirar ou somar e o que a lei ou a ficha acrescenta. Desconfie da primeira ideia. Não diga o resultado: você ainda não o tem;
        - "sums": os passos da conta, na ordem, cada um assim: ["nome","o que o passo descobre, com a unidade","expressão"]. Na expressão, só números, ponto decimal, + - * / ^, sqrt(x), ceil(x) para arredondar para cima, ceil(x; 10; 16; 20) para o primeiro valor da lista que não é menor que x, min(x; y), max(x; y) e parênteses. O nome é curto, só com letras e sem acento. Para usar um passo anterior, escreva o nome dele na expressão. Se o desconhecido aparece dos dois lados, um passo só com a igualdade inteira, como 5 * x + 12 = 2 * x + 30, que sai resolvida.
        Não gaste passo para repetir um número do pedido: use-o direto. O último passo dá exatamente o que está em "asked", já somado, descontado e convertido: confira que nenhum pedaço ficou de fora e que as unidades combinam (giga são mil mega; um byte são 8 bits; uma hora são 3600 segundos); hora do relógio se conta em minutos desde a meia-noite; hora ou demora, pare nos minutos, porque as horas saem prontas deles; o que se compra ou se conta inteiro usa ceil.
        Por cento é dividir por 100: 5% é 0.05. Desconto, aumento e variação em por cento se medem sobre o valor de antes. Taxa e tempo na mesma unidade. Produção = quantos trabalham x o que um só faz por unidade de tempo x tempo. O que corre ao mesmo tempo dura o tempo do mais demorado; o que corre em sequência se soma: some primeiro cada caminho inteiro e só então pegue o maior.
        Não calcule de cabeça: escreva a expressão e ela será resolvida exatamente. Se o pedido é um conselho, uma escolha ou uma explicação, sem conta que ajude, deixe "sums" vazio.]
        """;

    // Uma linha de textos na ordem combinada: repetir "name", "what" e "expression" em cada passo era quase metade do que ela escrevia antes de poder falar.
    private static JsonObject Row(params int[] letters) => new() { ["type"] = "array", ["prefixItems"] = new JsonArray([.. letters.Select(n => (JsonNode)new JsonObject { ["type"] = "string", ["plain"] = true, ["maxLength"] = n })]) };

    // Com 16 letras o nome era cortado no meio ("nenhum_seis_quat") e as linhas seguintes saíam sem descrição e sem conta.
    private static JsonObject StepRow() { var row = Row(32, 80, 120); row["prefixItems"]![0]!["word"] = true; return row; }

    /// <summary>Devolve os nomes às linhas curtas que o cérebro escreveu.</summary>
    internal static string Named(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject root) return text;
            foreach (var (list, names) in new[] { ("facts", new[] { "number", "means" }), ("sums", ["name", "what", "expression"]) })
                if (root[list] is JsonArray rows) root[list] = new JsonArray([.. rows.Select(r => r is JsonArray cells && cells.Count == names.Length ? new JsonObject(names.Select((n, i) => KeyValuePair.Create(n, cells[i]?.DeepClone()))) : r?.DeepClone())]);
            return root.ToJsonString(Plain);
        }
        catch (JsonException) { return text; }
    }
    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Disse que há conta e não escreveu nenhuma, já avisado: agora pelo menos um passo é obrigatório.</summary>
    public static JsonObject Stern { get { var s = Schema; s["properties"]!["sums"]!["minItems"] = 1; return s; } }

    public static JsonObject Schema => new()
    {
        ["type"] = "object", ["additionalProperties"] = false, ["required"] = new JsonArray("tool", "asked", "facts", "relation", "sums"),
        ["properties"] = new JsonObject
        {
            ["tool"] = new JsonObject { ["const"] = "sums" }, ["asked"] = new JsonObject { ["type"] = "string", ["maxLength"] = 160 },
            ["facts"] = new JsonObject { ["type"] = "array", ["minItems"] = 1, ["maxItems"] = Most, ["items"] = Row(24, 80) }, ["relation"] = new JsonObject { ["type"] = "string", ["maxLength"] = 400 },
            ["sums"] = new JsonObject
            {
                ["type"] = "array", ["maxItems"] = Most,
                ["items"] = StepRow(),
            },
        },
    };

    /// <summary>
    /// O que não fecha numa conta já montada: um passo não pôde ser calculado, foi calculado e esquecido (achou "6 bits livres" e elevou 2 a 26),
    /// ou o último só repete um número em vez de fazer a conta. Não diz qual é o certo: só aponta, e ele olha de novo, uma vez.
    /// </summary>
    /// <returns>O aviso para juntar ao pedido, ou vazio.</returns>
    /// <param name="said">O pedido como foi dito, para ver se algum número dele nem chegou à conta.</param>
    public static string Doubt(string text, string said = "")
    {
        try
        {
            using var json = JsonDocument.Parse(text); var root = json.RootElement; var lost = new List<string>(); var steps = Steps(root, lost); var handed = Figures(Said.Reminder(said)); var wrong = new List<string>(lost.Take(1).Select(e => $"\"{e}\" não pôde ser calculado: use só números, passos anteriores e as funções da lista"));
            if (steps.Count > 1 && !Operator().IsMatch(steps[^1].Expression) && !steps[^1].Expression.Contains('(', StringComparison.Ordinal) && !Word().IsMatch(steps[^1].Expression)) wrong.Add("o último passo só repete um número, sem fazer a conta que leva até ele");
            if (steps.FirstOrDefault(s => Lasting().IsMatch(s.What) && s.Expression.TrimStart().StartsWith("ceil", StringComparison.OrdinalIgnoreCase)) is { Name: not null } whole) wrong.Add($"o passo \"{whole.What}\" arredondou o tempo para cima e perdeu os minutos: deixe em minutos, sem ceil");
            var joined = string.Join(" ; ", steps.Select(s => s.Expression)); if ((Up().IsMatch(joined) && Down().IsMatch(joined) || steps.Any(s => Up().Count(s.Expression) > 1)) && Bits().IsMatch(text)) wrong.Add("a conversão por 8 entrou duas vezes: um byte são 8 bits, e só um dos lados se converte");
            var filled = steps.Select(s => Word().Replace(s.Expression, m => steps.FirstOrDefault(o => o.Name.Equals(m.Value, StringComparison.OrdinalIgnoreCase)) is { Name: not null } o ? o.Value.ToString("0.######", CultureInfo.InvariantCulture) : m.Value)).ToArray();
            if (filled.Select(e => Uneven().Match(e)).FirstOrDefault(m => m.Success) is { } apart) wrong.Add($"\"{apart.Value}\" junta números de tamanhos muito diferentes: um \"mil\" dito uma vez costuma valer para os outros valores da frase");
            if (filled.Any(e => Bare().IsMatch(e))) wrong.Add("\"1 + taxa ^ n\" eleva só a taxa: em juros sobre juros o parêntese abraça a soma, (1 + taxa) ^ n");
            if (filled.Select(e => Change().Match(e)).FirstOrDefault(m => m.Success) is { } half) wrong.Add($"em \"{half.Value}\" só o segundo número foi dividido: para dividir a diferença, ela vai entre parênteses");
            if (root.GetProperty("sums").GetArrayLength() == 0 && root.TryGetProperty("relation", out var rule) && Reckoned().IsMatch(rule.GetString() ?? "")) wrong.Add("você disse que conta fazer e não escreveu nenhum passo");
            if (root.TryGetProperty("facts", out var given) && given.ValueKind == JsonValueKind.Array && given.EnumerateArray().Select(f => Cell(f, "number")).FirstOrDefault(n => Spare().IsMatch(n) && !Without().IsMatch(n) && Figures(n).Count == 0) is { } spare && !steps.Any(s => Spare().IsMatch(s.What + " " + s.Name.Replace('_', ' ')) && !Without().IsMatch(s.What))) wrong.Add($"\"{spare}\" ficou sem número e fora da conta: use o valor de costume, em por cento, e junte um passo para isso");
            if (Twice(steps, filled, root) is { } twice) wrong.Add($"em \"{twice.Expression}\" o {twice.Part} entra duas vezes: ele já estava somado dentro do {twice.Whole}");
            if (Unused(root, steps) is { } share) wrong.Add($"você disse {share}% a mais e nenhum passo usa isso: {share}% a mais é multiplicar por {(1 + share / 100).ToString("0.####", CultureInfo.InvariantCulture)}");
            if (Times(root, steps) is { } times) wrong.Add($"a regra que você escreveu diz \"{times.Rule}\" e nenhum passo multiplica por {times.Number.ToString("0.####", CultureInfo.InvariantCulture)}");
            if (steps.FirstOrDefault(s => Lone().IsMatch(s.Expression) && s.Value >= 100 && s.Value % 10 != 0 && !Customary.Contains(s.Value) && !Figures(Told(root)).Contains(s.Value) && !Clocks(root).Contains(s.Value) && !handed.Contains(s.Value)) is { Name: not null } head)
                wrong.Add($"o número {head.Expression.Trim()} foi achado de cabeça: escreva a expressão que leva até ele (hora do relógio em minutos é horas * 60 + minutos)");
            // Rede barra 26 e a conta "2 ^ 10": num expoente, um algarismo errado muda tudo, e esse 10 ninguém disse. Meses e dias do ano são de costume.
            if (steps.Select((s, i) => (s, i)).SelectMany(p => Power().Matches(p.s.Expression).Select(m => (p.i, m.Groups[1].Value))).FirstOrDefault(p => decimal.Parse(p.Value, CultureInfo.InvariantCulture) is var n && n > 3 && n is not (12 or 24 or 30 or 360 or 365) && !Figures(Told(root)).Contains(n) && !handed.Contains(n) && !steps.Take(p.i).Any(o => o.Value == n || Number().Matches(o.Expression).Any(m => m.Value == p.Value) && !Power().IsMatch(o.Expression))) is { Value: not null } power)
                wrong.Add($"o expoente {power.Value} não veio do pedido nem de um passo: escreva no lugar dele a conta que leva até ele");
            if (Total(root, steps) is { } summed) wrong.Add($"{summed} já é a soma dos outros valores: somá-lo junto conta tudo duas vezes");
            if (Dropped(root, steps, filled) is { } dropped) wrong.Add($"estes números do pedido ficaram fora da conta: {dropped}");
            // "Cinco por cento de falso positivo" não entrou nem na lista de dados, e a chance deu 1.
            var others = Said.Loose(said).Count - 1;
            if (steps.Count > 0 && Said.Loose(said).Where(n => n.Value > 2 && !(n.Value == others && new Regex($@"\b{Regex.Escape(n.Words)} (?:pontos|valores|números|notas|parcelas|partes|itens|coisas)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).IsMatch(said)) && !Figures(Told(root)).Contains(n.Value) && !Figures(Told(root)).Contains(n.Value * 1000) && !steps.Any(s => Number().Matches(s.Expression).Any(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture) is var v && (v == n.Value || v == n.Value / 100 || v == n.Value * 1000)))).Select(n => n.Words).FirstOrDefault() is { } missed) wrong.Add($"\"{missed}\", que está no pedido, não entrou nos dados nem na conta");
            if (Raw(root, steps) is { } raw) wrong.Insert(0, $"{raw} é uma taxa em por cento e entrou na conta inteira: {raw}% é {raw} / 100");
            // "Era para entregar cinquenta mil, entreguei sessenta": sem ninguém dizer o orçamento, ela supôs cem mil e previu o custo final.
            if (Said.Numbers(said).Count > 0 && Earned().IsMatch(Told(root)) && steps.Select((s, i) => (s, i)).SelectMany(p => Number().Matches(p.s.Expression).Select(m => (p.i, N: decimal.Parse(m.Value, CultureInfo.InvariantCulture)))).FirstOrDefault(p => p.N >= 1000 && !handed.Contains(p.N) && !handed.Contains(p.N / 1000) && !Figures(said).Contains(p.N) && !steps.Take(p.i).Any(o => o.Value == p.N)) is { N: > 0 } made)
                wrong.Insert(0, $"{made.N:0} ninguém disse: tire o passo que depende dele, porque sem esse valor não há como saber");
            wrong.InsertRange(0, Absurd(root, steps));
            foreach (var (s, i) in steps.SkipLast(1).Select((s, i) => (s, i)))
            {
                if (!Operator().IsMatch(s.Expression) || s.Value == steps[^1].Value || s.What.Contains("índice", StringComparison.OrdinalIgnoreCase) || Toward().IsMatch(s.Expression) || Tuned().IsMatch(s.What) && Tone().IsMatch(said)) continue; var after = steps.Skip(i + 1).Select(n => n.Expression).ToArray();
                if (after.Any(e => Word().Matches(e).Any(w => w.Value.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) || Tight(e).Contains(Tight(s.Expression), StringComparison.Ordinal) || Inside(e, s.Value) || Number().Matches(e).Any(m => m.Value == s.Value.ToString("0.######", CultureInfo.InvariantCulture)))) continue;
                var own = Number().Matches(s.Expression).Select(m => m.Value).ToHashSet(); // "32 - 26 = 6" e, no passo seguinte, "2 ^ 8": o 8 não veio do pedido, da regra nem de passo nenhum.
                var known = Figures(Listed().Match(text) is { Success: true } list ? text[..list.Index] : text); var told = known.Count > 0; foreach (var o in steps) known.Add(o.Value);
                var stray = told && after.Any(e => Number().Matches(e).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).Any(n => n > 2 && !known.Contains(n)));
                if (stray || after.Any(e => Number().Matches(e).Any(m => own.Contains(m.Value)))) wrong.Add($"o passo \"{s.What}\" deu {s.Value.ToString("0.######", CultureInfo.InvariantCulture)} e nenhum passo seguinte usou esse valor");
            }
            return wrong.Count == 0 ? "" : $"\n[Você montou antes: {string.Join("; ", root.GetProperty("sums").EnumerateArray().Select(s => s.GetProperty("expression").GetString()))}. Confira, porque {string.Join("; ", wrong.Take(2))}. Se estava certo, monte igual.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }
    /// <summary>Passar minutos para horas só para ler, ou achar cada nota de um acorde, não é passo esquecido: o aviso mandava refazer a conta inteira à toa.</summary>
    [GeneratedRegex(@"^\s*[\p{L}_\d]+ */ *60(?:\.0)?\s*$", RegexOptions.CultureInvariant)] private static partial Regex Toward();

    /// <summary>"Rendimento da poupança: 0,5 ao mês" e a conta fez 5000 * 0.5: rendeu a metade do dinheiro em um mês.</summary>
    private static string? Raw(JsonElement root, List<Step> steps)
    {
        if (!root.TryGetProperty("facts", out var facts) || facts.ValueKind != JsonValueKind.Array) return null;
        foreach (var f in facts.EnumerateArray().Where(f => Yield().IsMatch(Cell(f, "means")) && Figures(Cell(f, "number")) is { Count: 1 } one && one.First() is >= 0.2m and < 1))
        {
            var n = Figures(Cell(f, "number")).First();
            if (steps.Any(s => !s.Expression.Contains("100", StringComparison.Ordinal) && Factor().Matches(s.Expression.Replace(',', '.')).Any(m => decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) == n))) return n.ToString("0.####", CultureInfo.InvariantCulture);
        }
        return null;
    }
    [GeneratedRegex(@"\b(?:taxa|juros|rend\p{L}+)\b.*\b(?:mês|mensal|dia)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Yield();
    [GeneratedRegex(@"\* *(\d+\.\d+)(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Factor();

    /// <summary>"Tenho dez mil em três ações: seis, três e um": o dez é o total dos outros, e virou "vinte mil em quatro ações".</summary>
    private static string? Total(JsonElement root, List<Step> steps)
    {
        if (!root.TryGetProperty("facts", out var facts) || facts.ValueKind != JsonValueKind.Array) return null;
        var said = facts.EnumerateArray().Select(f => Figures(Cell(f, "number"))).Where(n => n.Count == 1).Select(n => n.First()).ToArray();
        foreach (var s in steps.Where(s => Plus().IsMatch(s.Expression)))
        {
            var parts = Number().Matches(s.Expression).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray(); if (parts.Length < 3) continue; var most = parts.Max();
            if (parts.Sum() == most * 2 && parts.All(said.Contains)) return most.ToString("0.######", CultureInfo.InvariantCulture);
        }
        return null;
    }
    /// <summary>Um índice se lê pelo lado de 1 em que ele cai, e a ficha diz o que cada lado quer dizer: 1,2 já foi explicado como "gastou demais".</summary>
    private static string Side(Step s, string story)
    {
        if (!s.What.Contains("índice", StringComparison.OrdinalIgnoreCase) || s.Value is not (> 0 and < 5) || s.Value == 1 || !s.Expression.Contains('/', StringComparison.Ordinal)) return "";
        var over = s.Value > 1; var says = !Earned().IsMatch(story) ? "diga o que isso quer dizer pela ficha"
            : Regex.IsMatch(s.What, @"\bcusto\b", RegexOptions.IgnoreCase) ? over ? "entregou mais do que gastou, então está abaixo do custo, o que é bom" : "gastou mais do que entregou, então está acima do custo"
            : Regex.IsMatch(s.What, @"\bprazo\b", RegexOptions.IgnoreCase) ? over ? "entregou mais do que o planejado, então está adiantado" : "entregou menos do que o planejado, então está atrasado" : "diga o que isso quer dizer pela ficha";
        return $"* O índice ficou {(over ? "acima" : "abaixo")} de 1: {says}\n";
    }
    [GeneratedRegex(@"\b(?:entreg\p{L}+|valor agregado|VA|ID[CP]|[CS]PI)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Earned();
    /// <summary>Mil reais a 1% ao mês por um ano, e a conta acabou em "1 + 1": o mil e o doze foram citados e não entraram. Um número só de fora pode ser de propósito; dois ou mais, quase nunca.</summary>
    private static string? Dropped(JsonElement root, List<Step> steps, string[] filled)
    {
        if (steps.Count == 0 || !root.TryGetProperty("facts", out var facts) || facts.ValueKind != JsonValueKind.Array) return null;
        // Passo que só guarda um número não o usa: vale o que entrou numa conta.
        var used = filled.Where(e => Operator().IsMatch(e) || e.Contains('(', StringComparison.Ordinal)).SelectMany(e => Number().Matches(e)).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).ToHashSet();
        bool In(decimal n) => new[] { n, n / 100, 1 + n / 100, 1 - n / 100, 100 - n, 100 + n, n * 12, n * 60, n * 1000 }.Any(used.Contains);
        var lost = facts.EnumerateArray().Select(f => Cell(f, "number")).Where(n => Figures(n) is { Count: 1 } one && one.First() > 2 && !Face().IsMatch(n) && !In(one.First())).Distinct().ToArray(); return lost.Length > 1 ? string.Join(", ", lost) : null;
    }
    [GeneratedRegex(@"\^ *(\d+)(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Power();
    [GeneratedRegex(@"^ *\d+ *$", RegexOptions.CultureInvariant)] private static partial Regex Lone();
    /// <summary>Os minutos desde a meia-noite de cada hora escrita como "11:35".</summary>
    private static HashSet<decimal> Clocks(JsonElement root) => [.. Face().Matches(Told(root)).Select(m => decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + decimal.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))];
    [GeneratedRegex(@"\b(\d{1,2}):(\d{2})\b", RegexOptions.CultureInvariant)] private static partial Regex Face();
    [GeneratedRegex(@"\b(?:perdas?|quebras?|folga|margem|sobras?|reserva)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Spare();
    [GeneratedRegex(@"\b(?:sem|before|without)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Without();
    /// <summary>Somou o caminho inteiro (4 + 9 = 13), pegou o maior e somou o 4 outra vez. Só vale para somas puras: em juros e descontos, o valor de partida volta de propósito.</summary>
    private static (string Expression, string Part, string Whole)? Twice(List<Step> steps, string[] filled, JsonElement root)
    {
        static string Said(decimal n) => n.ToString("0.######", CultureInfo.InvariantCulture);
        static decimal[] Parts(string e, bool most) => (Plus().IsMatch(e) || most && Largest().IsMatch(e)) ? [.. Number().Matches(e).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture))] : [];
        bool Holds(int before, decimal whole, decimal part)
        {
            for (var j = before - 1; j >= 0; j--)
                if (steps[j].Value == whole && Parts(filled[j], true) is { Length: > 0 } inner && (Plus().IsMatch(filled[j]) && inner.Contains(part) || inner.Any(v => v != part && Holds(j, v, part)))) return true;
            return false;
        }
        for (var i = 1; i < steps.Count; i++)
        {
            var sum = Parts(filled[i], false);
            foreach (var part in sum.Distinct()) foreach (var whole in sum)
                if (part > 0 && whole > part && Holds(i, whole, part) && !(root.TryGetProperty("facts", out var facts) && facts.EnumerateArray().Count(f => Figures(Cell(f, "number")).Contains(part)) > 1)) return (steps[i].Expression, Said(part), Said(whole));
        }
        return null;
    }
    [GeneratedRegex(@"^[\s(]*\d+(?:\.\d+)?(?:[\s)]*\+[\s(]*\d+(?:\.\d+)?)+[\s)]*$", RegexOptions.CultureInvariant)] private static partial Regex Plus();
    [GeneratedRegex(@"^\s*max\([\d.;,\s]+\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Largest();

    /// <summary>"Vale pelo menos 50% a mais, então é o dobro": disse a regra certa e montou outra. Conta como usada em qualquer forma: 50, 0.5, 1.5 ou o resultado de um passo.</summary>
    private static decimal? Unused(JsonElement root, List<Step> steps)
    {
        if (steps.Count == 0 || !root.TryGetProperty("relation", out var rule) || Extra().Match(rule.GetString() ?? "") is not { Success: true } m) return null;
        var share = decimal.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture); if (share is <= 0 or 100) return null;
        var used = steps.SelectMany(s => Number().Matches(s.Expression).Select(n => decimal.Parse(n.Value, CultureInfo.InvariantCulture)).Append(s.Value)).ToHashSet();
        return new[] { share, share / 100, 1 + share / 100, 100 + share }.Any(used.Contains) ? null : share;
    }
    [GeneratedRegex(@"(?<![\d.,])(\d+(?:[.,]\d+)?) ?(?:%|por cento) (?:a mais|de acréscimo|de adicional|more|extra)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Extra();

    /// <summary>"30 dias mais três vezes os anos", e o passo saiu "30 * 5": a regra estava certa e o número se perdeu no caminho.</summary>
    private static (string Rule, decimal Number)? Times(JsonElement root, List<Step> steps)
    {
        if (steps.Count == 0 || !root.TryGetProperty("relation", out var rule)) return null;
        var used = steps.SelectMany(s => Number().Matches(s.Expression).Select(n => decimal.Parse(n.Value, CultureInfo.InvariantCulture)).Append(s.Value)).ToHashSet();
        foreach (Match m in Multiple().Matches(rule.GetString() ?? "")) if (Figures(m.Groups[1].Value) is { Count: 1 } one && one.First() is > 2 and var n && !used.Contains(n)) return (m.Value, n);
        return null;
    }
    [GeneratedRegex(@"\b(\d+|três|quatro|cinco|seis|sete|oito|nove|dez|three|four|five|six|seven|eight|nine|ten) (?:vezes|times) (?:os?|as?|cada|the)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Multiple();

    /// <summary>A conta fechou, mas o resultado não existe no mundo. Se continua assim depois de refeita, é melhor pensar do que falar o número errado.</summary>
    public static bool Impossible(string text)
    {
        try { using var json = JsonDocument.Parse(text); return Absurd(json.RootElement, Steps(json.RootElement)).Any(); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return false; }
    }
    private static IEnumerable<string> Absurd(JsonElement root, List<Step> steps)
    {
        if (steps.Count == 0 || !root.TryGetProperty("asked", out var goal) || goal.GetString() is not { } asked) yield break; var last = steps[^1];
        if (Average().IsMatch(asked) && root.TryGetProperty("facts", out var facts))
        {
            var speeds = facts.EnumerateArray().Select(f => f.GetProperty("number").GetString() + " " + f.GetProperty("means").GetString()).Where(f => Speed().IsMatch(f)).SelectMany(f => Figures(f).Take(1)).ToArray();
            if (speeds.Length > 1 && (last.Value < speeds.Min() || last.Value > speeds.Max())) yield return $"deu {last.Value.ToString("0.##", CultureInfo.InvariantCulture)}, e uma velocidade média fica sempre entre a menor e a maior: tempo é distância dividida pela velocidade; suponha uma distância qualquer, como 120 em cada trecho";
        }
        // Desconto é a queda medida sobre o preço cheio: 120 de 1200 é 10%, e 120 / 1080 dá 11,11%.
        if (Rebate().IsMatch(asked) && steps.Select(s => Drop().Match(s.Expression)).FirstOrDefault(m => m.Success) is { } drop && drop.Groups[1].Value != drop.Groups[2].Value && decimal.Parse(drop.Groups[1].Value, CultureInfo.InvariantCulture) > decimal.Parse(drop.Groups[2].Value, CultureInfo.InvariantCulture)
            && steps.Any(s => Regex.IsMatch(s.Expression, $@"/ *{Regex.Escape(drop.Groups[2].Value)}(?![\d.])", RegexOptions.CultureInvariant))) yield return $"o desconto foi dividido por {drop.Groups[2].Value}, o preço já baixado: ele se mede sobre {drop.Groups[1].Value}, o preço cheio";
        // "Quantas redes cabem" deu 2 ^ -19: uma contagem quase zero é conta de cabeça para baixo.
        if (Count().IsMatch(asked) && !Rated().IsMatch(asked) && last.Value is > 0 and < 0.001m) yield return "uma contagem não dá quase zero: os números da divisão ou do expoente estão trocados de lugar";
        // Quem pergunta a chance de algo não espera "nunca" nem "com certeza": quase sempre um pedaço da conta virou zero.
        if (Odds().IsMatch(asked) && (last.Value is <= 0 or >= 100 || last.Value == 1 && !last.Expression.Contains("100", StringComparison.Ordinal))) yield return $"a chance deu {last.Value.ToString("0.##", CultureInfo.InvariantCulture)}, que é nunca ou com certeza: confira cada passo, porque \"1 em 1000\" deixa 999 do outro lado";
    }
    [GeneratedRegex(@"\bquant[oa]s\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Count();
    [GeneratedRegex(@"\b(?:sprints?|viagens|semanas|dias|meses|pessoas|reuniões)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Tallied();
    [GeneratedRegex(@"\bceil\(([^;()]+)(?:; *\d+(?:\.\d+)? *)+\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Sized();
    [GeneratedRegex(@"\bdesconto\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Rebate();
    [GeneratedRegex(@"(?<![\d.])(\d+(?:\.\d+)?) *- *(\d+(?:\.\d+)?)(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Drop();
    [GeneratedRegex(@"\b(?:chance|probabilidade)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Odds();
    [GeneratedRegex(@"(?<![\d.*/^] *)\d+(?:\.\d+)? *- *(\d+(?:\.\d+)?) */ *\1(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Change();
    [GeneratedRegex(@"\b(?:som(?:a|ar|e|ando)|subtra\p{L}+|multiplic\p{L}+|divid\p{L}+|elev(?:a|ar|ado|ando)|calcul\p{L}+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Reckoned();
    /// <summary>O valor do passo está dentro da conta, escrito de outro jeito: "1 - (5/6)^4" usa "(1 - 1/6)^4". Avisar aí fez trocar uma conta certa por uma errada.</summary>
    private static bool Inside(string expression, decimal value)
    {
        foreach (var signs in (string[])["+-", "*/"])
        {
            var depth = 0; var from = 0; var parts = new List<string>();
            for (var i = 0; i < expression.Length; i++)
            {
                if (expression[i] == '(') depth++; else if (expression[i] == ')') depth--;
                else if (depth == 0 && signs.Contains(expression[i], StringComparison.Ordinal)) { parts.Add(expression[from..i]); from = i + 1; }
            }
            parts.Add(expression[from..]);
            if (parts.Count > 1 && parts.Any(p => Operator().IsMatch(p) && Calculator.Solve(p) is { } v && Math.Abs(v - value) < 0.0000001m)) return true;
        }
        return false;
    }
    [GeneratedRegex(@"\bvelocidade média\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Average();
    [GeneratedRegex(@"km/h|\b(?:quilômetros )?por hora\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Speed();
    [GeneratedRegex(@"(?<![\d.])1 *\+ *(?:0?\.\d+|\( *\d+(?:\.\d+)? */ *100 *\)|\( *0?\.\d+ *\)) *\^", RegexOptions.CultureInvariant)] private static partial Regex Bare();
    [GeneratedRegex(@"%|\b(?:por cento|percentual|porcentagem|percent)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Rated();
    [GeneratedRegex("\"sums\"\\s*:\\s*\\[", RegexOptions.CultureInvariant)] private static partial Regex Listed();
    [GeneratedRegex(@"\* *8(?:000)*(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Up();
    [GeneratedRegex(@"/ *8(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Down();
    [GeneratedRegex(@"\b\p{L}*(?:bits?|bytes?|mbps|gb|mb)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Bits();
    [GeneratedRegex(@"\b(?:horas?|minutos?|segundos?|demora|hours?|minutes?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Lasting();
    [GeneratedRegex(@"(?<![\d.])\d{2,}000 *[-+] *[1-9]\d{1,2}(?![\d.]| *[*/^])", RegexOptions.CultureInvariant)] private static partial Regex Uneven();

    [GeneratedRegex(@"% *60\)? *$", RegexOptions.CultureInvariant)] private static partial Regex Rest();
    [GeneratedRegex(@"^ *ceil\(([^;]+/ *(?:60|3600)) *\) *$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Hours();

    /// <summary>
    /// A conta pedida à calculadora usa um número que ninguém disse: "60 x 8000 / 300" para um download é um problema com regra e unidade,
    /// e a calculadora só saberia dizer "1600". Cem, um e a porcentagem em decimal são só jeito de escrever a conta.
    /// </summary>
    internal static bool Modeled(string said, string expression)
    {
        var known = Figures(said); return Number().Matches(expression).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).Any(n => n > 2 && n != 100 && !known.Contains(n) && !known.Any(k => k > 0 && (k / 100 == n || k * 100 == n || (100 - k) / 100 == n || (100 + k) / 100 == n || 100 - k == n || 100 + k == n)));
    }

    /// <summary>A pergunta pede uma quantidade e a fala já traz um número que ela não disse: foi conta de cabeça, e essas saem erradas.</summary>
    internal static bool Guess(string said, string speech)
    {
        if (speech.Length == 0 || !HowMuch().IsMatch(said) || !Able.Weighs(said)) return false;
        var known = Figures(said); return Figures(speech).Any(n => n > 3 && !known.Contains(n));
    }
    internal static bool HowMany(string said) => HowMuch().IsMatch(said);
    [GeneratedRegex(@"\b(?:quant[oa]s?|(?:que|quais) horas?|how (?:much|many|long)|what time)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex HowMuch();

    private const string Missing = "Um passo não pôde ser calculado: confira se o que foi pedido está mesmo aqui.\n";
    /// <summary>O último resultado, como aparece nas contas resolvidas.</summary>
    internal static string Final(string solved) => solved.Split('\n').LastOrDefault(l => l.StartsWith("- ", StringComparison.Ordinal)) is { } line ? line[(line.LastIndexOf(" = ", StringComparison.Ordinal) + 3)..] : "";
    /// <summary>O último resultado do jeito que se diz: "500.000", "06:45", "51%", "lá#".</summary>
    internal static string Figure(string solved)
    {
        var final = Final(solved); var open = final.IndexOf(" (", StringComparison.Ordinal);
        if (open > 0) { var said = final[(open + 2)..].TrimEnd(')'); foreach (var extra in (string[])["no relógio, ", "cerca de ", "nota: "]) said = said.Replace(extra, "", StringComparison.Ordinal); return said.Split(" ou ")[0].Replace('.', ','); }
        return decimal.TryParse(final, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v.ToString("#,0.##", CultureInfo.GetCultureInfo("pt-BR")) : final;
    }
    /// <summary>A fala traz números, e nenhum deles é o do último resultado.</summary>
    internal static bool Off(string solved, string speech)
    {
        if (solved.Contains(Missing, StringComparison.Ordinal) || Final(solved) is not { Length: > 0 } final) return false;
        // Numa nota musical, o que conta é o nome dela.
        if (Chord().IsMatch(solved) && Heard().Matches(solved).Count > 1) { static string Full(string s) => s.Replace("#", " sustenido", StringComparison.Ordinal); var chord = Named().Matches(Full(solved)).Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase); return Named().Matches(Full(speech)).Any(m => !chord.Contains(m.Value)); }
        if (final.IndexOf("(nota: ", StringComparison.Ordinal) is > 0 and var at) return speech.Length > 0 && Named().Matches(speech.Replace("#", " sustenido", StringComparison.Ordinal)) is { Count: > 0 } notes && final[(at + 7)..].TrimEnd(')').Split(" ou ") is var right_ && !notes.Any(n => right_.Any(r => r.Replace("#", " sustenido", StringComparison.Ordinal).Equals(n.Value, StringComparison.OrdinalIgnoreCase)));
        var said = Figures(speech); if (said.Count == 0) return false;
        if (final.IndexOf("(no relógio, ", StringComparison.Ordinal) is >= 0 and var clock) final = final[clock..];
        // O último resultado vem com ponto decimal, do jeito da calculadora.
        var right = Number().Matches(final).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).SelectMany(v => v is > 0 and < 1 ? new[] { v, v * 100 } : [v]).ToArray();
        return !said.Any(n => right.Any(r => Math.Abs(n - r) <= Math.Max(Math.Abs(r) * 0.02m, r == Math.Floor(r) ? 0 : 1)));
    }
    /// <summary>Os números de um texto, em algarismos ou por extenso; "24,6 mil" é 24600, e hora do relógio conta como hora e como minutos.</summary>
    internal static HashSet<decimal> Figures(string text)
    {
        var all = new HashSet<decimal>(Said.Numbers(text).Select(n => n.Value));
        foreach (var (_, m) in Said.Clocks(text)) { all.Add(m / 60); all.Add(m / 60 > 12 ? m / 60 - 12 : m / 60); all.Add(m % 60); }
        foreach (Match m in Written().Matches(text))
        {
            var plain = m.Groups[1].Value; plain = Thousands().IsMatch(plain) ? plain.Replace(".", "", StringComparison.Ordinal).Replace(',', '.') : plain.Replace(',', '.');
            if (decimal.TryParse(plain, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) all.Add(v * (m.Groups[2].Value.ToLowerInvariant() switch { "" => 1, "mil" => 1000, _ => 1_000_000 }));
        }
        return all;
    }
    [GeneratedRegex(@"(?<![\d.,])(\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d+(?:[.,]\d+)?)(?: (mil|milhão|milhões)\b)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Written();
    [GeneratedRegex(@"^\d{1,3}(?:\.\d{3})+(?:,\d+)?$", RegexOptions.CultureInvariant)] private static partial Regex Thousands();
    private readonly record struct Step(string Name, string What, string Expression, decimal Value);
    [GeneratedRegex(@"\b(?:significa|quer dizer|indica|portanto|ou seja)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Prose();
    [GeneratedRegex(@"\b(?:mais|menos) (?:do )?que\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Than();
    [GeneratedRegex(@" (?:divid(?:ido|ida|indo) por|multiplicad[oa] por|vezes|mais|menos) (?=[\p{L}\d(])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Aloud();
    [GeneratedRegex(@"(?<=\d),(?=\d)", RegexOptions.CultureInvariant)] private static partial Regex Decimal();
    [GeneratedRegex(@"(?:^|; )(?:(?:o |a )?(?:número|total|quantidade)(?: total)?(?: de)? |quantas )?(?:sprints|viagens)(?: (?:necess\p{L}+|totais|que|para|até|preciso)\b|$| ;)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Entire();
    [GeneratedRegex(@"\b(?:menos|vezes|dividid[oa]|somad[oa]|multiplicad[oa]|raiz|elevad[oa])\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Asks();
    private static List<Step> Steps(JsonElement root, List<string>? failed = null, List<string>? checks = null)
    {
        var results = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase); var steps = new List<Step>(); var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var copies = new List<(string Head, string Real)>(); HashSet<decimal>? given = null;
        // Pediram hora ou demora, e não preço por hora: a hora com os minutos sai pronta, e separar "horas completas" e "minutos restantes" só dava erro.
        var time = root.TryGetProperty("asked", out var goal) && goal.GetString() is { } g && (Moment().IsMatch(g) || Lasting().IsMatch(g) || Regex.IsMatch(g, @"\btempo\b", RegexOptions.IgnoreCase)) && !Money().IsMatch(g);
        var later = root.GetProperty("sums").EnumerateArray().Take(Most).Select(s => Cell(s, "expression")).ToArray(); var at = -1;
        foreach (var s in root.GetProperty("sums").EnumerateArray().Take(Most))
        {
            at++;
            var name = s.GetProperty("name").GetString() ?? ""; var expression = s.GetProperty("expression").GetString() ?? "";
            // "Cem mil dividido por noventa mil": a conta estava certa, escrita por extenso, e era refeita inteira.
            if (!Than().IsMatch(expression)) expression = Aloud().Replace(expression, m => m.Value.Trim().ToLowerInvariant() switch { "vezes" => " * ", "mais" => " + ", "menos" => " - ", var w => w[0] is 'd' ? " / " : " * " });
            expression = Spoken(expression, results.Keys);
            // "1200 * a razao": o artigo antes do nome do passo deixava a conta sem resolver.
            foreach (var known in results.Keys) expression = new Regex($@"(?<![\p{{L}}\d_])[oa] (?={Regex.Escape(known)}(?![\p{{L}}\d_]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Replace(expression, "");
            // "ceil(sprints; 16; 20; 25)": a lista é a dos disjuntores à venda, e cinco sprints viraram dezesseis. O que se conta em tempo ou em gente não vem em tamanhos.
            if (Tallied().IsMatch(name.Replace('_', ' ') + " " + s.GetProperty("what").GetString())) expression = Sized().Replace(expression, "ceil($1)");
            // "9 + 3", "12 - 12" e, por último, "dó": é só o nome do resultado, que já sai pronto. Avisar que "não pôde ser calculado" trocou uma conta certa por uma errada.
            if (steps.Count > 0 && Notes().IsMatch(expression)) continue;
            // "0.8 significa que para cada real gasto..." depois da conta feita é comentário, e refazer tudo por ele só atrasava.
            if (steps.Count > 0 && Operator().IsMatch(steps[^1].Expression) && Prose().IsMatch(expression)) continue;
            // "O projeto gastou mais do que entregou até agora", no lugar da conta: frase comprida, sem número e sem passo nenhum, também é comentário.
            if (steps.Count > 0 && Operator().IsMatch(steps[^1].Expression) && !expression.Any(char.IsDigit) && Word().Count(expression) > 4 && !Operator().IsMatch(expression) && !Asks().IsMatch(expression) && !Word().Matches(expression).Any(w => results.ContainsKey(w.Value))) continue;
            // "80000 / 100000" e, no passo seguinte, só "0.8": é o mesmo valor com outro nome, e não um resultado sem conta.
            if (steps.Count > 0 && Operator().IsMatch(steps[^1].Expression) && Lone().IsMatch(expression) && decimal.TryParse(expression.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var same) && same == steps[^1].Value) { results[name] = same; continue; }
            // "n tal que 2^(32-n) - 2 >= 30": a frase é só o jeito de dizer qual letra procurar.
            expression = Such().Replace(expression, "");
            // "ceil(254,10 / 6)" para dividir a conta do restaurante: dinheiro tem centavos, e não se arredonda para cima.
            if (Paid().IsMatch(s.GetProperty("what").GetString() ?? "") && !Whole().IsMatch(s.GetProperty("what").GetString() + " " + name.Replace('_', ' ')) && Ceiling().Match(expression) is { Success: true } up) expression = up.Groups[1].Value;
            foreach (var (head, truth) in copies) expression = new Regex($@"(?<![\d.]){Regex.Escape(head)}(?![\d.])", RegexOptions.CultureInvariant).Replace(expression, truth, 1);
            // "Valor calculado: 48" logo depois de "30 + 3 * 12": o número saiu da cabeça dele, e o certo é o que a calculadora achou, 66.
            if (steps.Count > 0 && steps[^1] is var before && Operator().IsMatch(before.Expression) && Repeated(name + " " + s.GetProperty("what").GetString(), expression, before) is { } real)
            {
                copies.Add((expression.Trim(), $"({real})")); expression = real;
            }
            expression = Pairs().Replace(expression, m => m.Value.Contains(';', StringComparison.Ordinal) ? m.Value : m.Value.Replace(',', ';'));
            // "4 * 3,5" dá 14 certo, mas a conferência lia 3 e 5 e dizia que o 3,5 tinha ficado de fora.
            expression = Decimal().Replace(expression, ".");
            // "pow(1.03; 12) - 1 * 100", chamado de "taxa bruta vezes 100": copiou o passo sem o parêntese, e o 100 só pegou o 1.
            foreach (var o in steps.Where(o => Operator().IsMatch(o.Expression) && o.Expression.Length < expression.Length))
                if (new Regex($@"\b{Regex.Escape(o.Name)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).IsMatch(s.GetProperty("what").GetString() ?? "") && (expression.StartsWith(o.Expression + " *", StringComparison.Ordinal) || expression.StartsWith(o.Expression + " /", StringComparison.Ordinal) || expression.StartsWith(o.Expression + "*", StringComparison.Ordinal) || expression.StartsWith(o.Expression + "/", StringComparison.Ordinal))) { expression = $"({o.Expression}){expression[o.Expression.Length..]}"; break; }
            // "30 + 3 * 12" e depois "30 + 36" dão o mesmo 66: aí não há engano, é a mesma conta mais curta.
            // "2 + 4 * 5 + 14" dá 36, e o passo seguinte divide 46: um algarismo trocado na cópia, e um número que ninguém disse.
            if (steps.Count > 0 && steps[^1] is var last && Operator().IsMatch(last.Expression) && last.Value is >= 10 and < 1_000_000_000 && last.Value == Math.Floor(last.Value) && Calculator.Solve(expression) != last.Value && !Tight(expression).Contains(Tight(last.Expression), StringComparison.Ordinal) && Word().Matches(expression).All(w => !w.Value.Equals(last.Name, StringComparison.OrdinalIgnoreCase)))
            {
                given ??= Figures(Told(root)); var used = steps.SelectMany(o => Number().Matches(o.Expression).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).Append(o.Value)).ToHashSet();
                // "ceil(44; 10; 16; 20; 25...)" depois de um passo que deu 40: a lista dos valores à venda vem da ficha, e só o primeiro número pode ser cópia.
                var list = expression.IndexOf(';', StringComparison.Ordinal); if (list < 0 || !expression.TrimStart().StartsWith("ceil", StringComparison.OrdinalIgnoreCase)) list = expression.Length;
                var strange = Number().Matches(expression).Where(m => m.Index < list && decimal.Parse(m.Value, CultureInfo.InvariantCulture) is var n && n > 2 && !given.Contains(n) && !used.Contains(n)).ToArray();
                var right = last.Value.ToString("0", CultureInfo.InvariantCulture);
                if (strange is [var slip] && slip.Value.Length == right.Length && slip.Value.Zip(right).Count(p => p.First != p.Second) == 1) expression = expression[..slip.Index] + right + expression[(slip.Index + slip.Length)..];
            }
            // "32 - 26" dá 6, e o resto da conta usa "2 ^ 24"; "1200 - 1080" dá 120, e o passo seguinte divide 114. O resultado ficou esquecido e há um número só que ninguém disse, no expoente ou quase igual: era o lugar dele. Longe disso pode ser um valor da ficha, e fica.
            if (steps.Count > 0 && steps[^1] is var spare && Operator().IsMatch(spare.Expression) && spare.Value > 2 && !Uses(expression, spare) && !later.Skip(at + 1).Any(e => Uses(e, spare)))
            {
                given ??= Figures(Told(root)); var used = steps.SelectMany(o => Number().Matches(o.Expression).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).Append(o.Value)).ToHashSet();
                var strange = Number().Matches(expression).Where(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture) is var n && n > 2 && n == Math.Floor(n) && !given.Contains(n) && !used.Contains(n) && (Raised().IsMatch(expression[..m.Index]) || !Customary.Contains(n) && Math.Abs(n - spare.Value) <= spare.Value / 10)).ToArray();
                if (strange.Length > 0 && strange.All(m => m.Value == strange[0].Value) && Operator().IsMatch(expression))
                {
                    var truth = spare.Value.ToString("0.######", CultureInfo.InvariantCulture); copies.Add((strange[0].Value, truth)); expression = new Regex($@"(?<![\d.]){strange[0].Value}(?![\d.])", RegexOptions.CultureInvariant).Replace(expression, truth);
                }
            }
            if (time && Rest().IsMatch(expression)) continue; if (time && Hours().Match(expression) is { Success: true } hours) expression = hours.Groups[1].Value;
            // "2^(32-n) - 2 >= 30": resolve como igualdade e fica com o inteiro que ainda atende. Sem nada a descobrir, é só uma conferência, e não um passo.
            // "1 + taxa ^ meses" eleva só a taxa, e dois mil reais "rendiam" zero. Em juros essa conta nunca quer dizer isso: o parêntese abraça a soma.
            var unknown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Growth().IsMatch(Told(root))) expression = Loose().Replace(expression, m => Reckon(m.Groups[1].Value) is > 0 and < 1 ? $"(1 + {m.Groups[1].Value}) ^" : m.Value);
            // "0.009 ^ 12 - 1": elevou só a taxa, e o fundo rendia menos cem por cento.
            if (Growth().IsMatch(Told(root))) expression = Shrunk().Replace(expression, m => Reckon(m.Groups["rate"].Value) is > 0 and < 0.2m ? $"(1 + {m.Groups["rate"].Value}) ^ {m.Groups["time"].Value} - 1" : m.Value);
            unknown.Clear(); var limit = Bound().Match(expression); var sides = limit.Success ? [expression[..limit.Index], expression[(limit.Index + limit.Length)..]] : expression.Split('='); var value = Reckon(sides[0]);
            if (limit.Success && value is { } one && Reckon(sides[1]) is { } other)
            {
                // "200 > 150" responde "aguenta": sem o resultado da comparação, ele achou 150 de consumo e disse que 200 não bastam.
                var holds = limit.Value switch { ">=" or "≥" => one >= other, "<=" or "≤" => one <= other, ">" => one > other, _ => one < other };
                checks?.Add($"* {LocalMind.Clean(s.GetProperty("what").GetString())}: {one.ToString("0.######", CultureInfo.InvariantCulture)} {limit.Value} {other.ToString("0.######", CultureInfo.InvariantCulture)} é {(holds ? "verdadeiro" : "falso")}\n"); continue;
            }
            // "11 + 3 = 14 (ré)": vale a conta, e não o que ele escreveu como resultado.
            if (!limit.Success && sides.Length > 1 && value is not null) expression = sides[0].Trim();
            else if (sides.Length == 2) { Reckon(sides[1]); if (unknown.Count == 1 && Balance(sides[0], sides[1], unknown.First()) is { } x && (!limit.Success || Fits(x) is { } fit && (x = fit) == fit)) { value = x; results[unknown.First()] = x; found.Add(unknown.First()); } }
            if (value is not { } done) { failed?.Add(expression); continue; }
            // "100 / 18" são 5,56 sprints, e 5,56 vezes duas semanas deram onze: sprint e viagem não acontecem pela metade.
            if (done != Math.Floor(done) && Entire().IsMatch(name.Replace('_', ' ') + " ; " + s.GetProperty("what").GetString())) { done = Math.Ceiling(done); expression = $"ceil({expression})"; }
            results[name] = done; steps.Add(new(name, LocalMind.Clean(s.GetProperty("what").GetString()), expression, done));
            // Só vale quando ele mesmo diz que o passo é o resultado do anterior, e o número não é do pedido.
            string? Repeated(string label, string number, Step before)
            {
                if (!decimal.TryParse(number.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var head) || !Result().IsMatch(label.Replace('_', ' ')) || Limit().IsMatch(name.Replace('_', ' '))) return null;
                if (root.TryGetProperty("facts", out var told) && told.ValueKind == JsonValueKind.Array && told.EnumerateArray().Any(f => f.ValueKind == JsonValueKind.Object && Figures(Cell(f, "number")).Contains(head))) return null;
                return Rated().IsMatch(label.Replace('_', ' ')) && before.Value is > 0 and < 1 && head >= before.Value * 10 ? $"({before.Expression}) * 100" : before.Expression;
            }
            decimal? Reckon(string part, string? free = null, decimal trial = 0)
            {
                var lost = false;
                var ready = Word().Replace(Comma().Replace(part, ";"), m => m.Value.ToLowerInvariant() is "sqrt" or "raiz" or "ceil" or "floor" or "max" or "min" or "pow" ? m.Value.ToLowerInvariant() : m.Value.Equals(free, StringComparison.OrdinalIgnoreCase) ? $"({trial.ToString(CultureInfo.InvariantCulture)})" : results.TryGetValue(m.Value, out var r) ? $"({r.ToString(CultureInfo.InvariantCulture)})" : Fact(m.Value) is { } f ? $"({f.ToString(CultureInfo.InvariantCulture)})" : Lost(m.Value));
                return lost ? null : Calculator.Solve(ready);
                string Lost(string word) { lost = true; unknown.Add(word); return "?"; }
            }
            // No limite exato fica o próprio valor; o que se conta em inteiros vai para o vizinho que atende.
            decimal? Fits(decimal exact)
            {
                var near = Math.Round(exact); if (Math.Abs(exact - near) < 0.000001m) exact = near;
                if (!Counted().IsMatch(expression + " " + s.GetProperty("what").GetString() + " " + (root.TryGetProperty("asked", out var q) ? q.GetString() : ""))) return exact;
                return new[] { exact == near ? exact : Math.Floor(exact), Math.Ceiling(exact), exact + 1, exact - 1 }.Where(v => v == Math.Floor(v)).Cast<decimal?>().FirstOrDefault(v => Reckon(sides[0], unknown.First(), v!.Value) is { } l && Reckon(sides[1], unknown.First(), v.Value) is { } m && limit.Value switch { ">=" or "≥" => l >= m, "<=" or "≤" => l <= m, ">" => l > m, _ => l < m });
            }
            // Procura o valor que iguala os dois lados: "1 * (80 - t) = 3 * (t - 20)" dá 35. Isolar o desconhecido de cabeça era onde ele errava.
            decimal? Balance(string left, string right, string free)
            {
                decimal? Gap(decimal guess) => Reckon(left, free, guess) - Reckon(right, free, guess);
                try
                {
                    decimal a = 1, b = 2; if (Gap(a) is not { } fa || Gap(b) is not { } fb) return null;
                    for (var i = 0; i < 60; i++)
                    {
                        if (Math.Abs(fb) < 0.0000000001m) return Math.Round(b, 8); if (fa == fb) return null;
                        var next = Math.Round(b - fb * (b - a) / (fb - fa), 18); if (Math.Abs(next) > 1_000_000_000_000m || Gap(next) is not { } fn) return null; (a, fa, b, fb) = (b, fb, next, fn);
                    }
                }
                catch (Exception e) when (e is OverflowException or DivideByZeroException) { }
                return null;
            }
            // "mil_reais * fator": o número foi citado pelo nome que tem nos dados. Por cento fica de fora: não dá para saber se já foi dividido por cem.
            decimal? Fact(string word)
            {
                if (!root.TryGetProperty("facts", out var facts) || facts.ValueKind != JsonValueKind.Array) return null;
                var same = facts.EnumerateArray().Where(f => f.ValueKind == JsonValueKind.Object).Select(f => (Number: Cell(f, "number"), Means: Cell(f, "means"))).Where(f => Slug(f.Number) == Slug(word) || Slug(f.Means) == Slug(word)).ToArray();
                return same is [var one] && !Rated().IsMatch(one.Number + " " + one.Means) && Figures(one.Number) is { Count: 1 } only ? only.First() : null;
            }
            static string Slug(string text) => string.Join('_', Regex.Matches(string.Concat(text.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value));
        }
        failed?.RemoveAll(e => Word().Matches(e).Any(w => found.Contains(w.Value)));
        return steps;
    }
    private static readonly HashSet<decimal> Customary = [7, 8, 10, 12, 24, 30, 60, 100, 360, 365, 1000, 1024, 1440, 3600];
    private static bool Uses(string expression, Step s) => Word().Matches(expression).Any(w => w.Value.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) || Tight(expression).Contains(Tight(s.Expression), StringComparison.Ordinal) || Inside(expression, s.Value) || Number().Matches(expression).Any(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture) == s.Value);
    /// <summary>"cinco * dois e oitenta": escreveu os números por extenso dentro da conta, e ela ficava sem resolver.</summary>
    private static string Spoken(string expression, IEnumerable<string> names) => Decimals().Replace(Phrase().Replace(expression, m =>
    {
        if (names.Contains(m.Value, StringComparer.OrdinalIgnoreCase)) return m.Value; var text = m.Value;
        foreach (var (words, value) in Said.Numbers(text).OrderByDescending(n => n.Words.Length)) text = text.Replace(words, value.ToString("0.######", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return text;
    }), "$1.$2");
    [GeneratedRegex(@"^ *(?:(?:dó|ré|mi|fá|sol|lá|si)(?:#| sustenido| bemol)?(?: maior| menor)?(?:, *| e )?)+ *$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Notes();
    [GeneratedRegex(@"^ *\p{L}\w* +(?:tal que|onde|such that|where) +", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Such();
    [GeneratedRegex(@"\b(?:juros|taxa|rend\p{L}+|cresc\p{L}+|interest|rate)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Growth();
    [GeneratedRegex(@"(?<![\w.])1 *\+ *([\p{L}_]\w*|\d+(?:\.\d+)? */ *100|\d+(?:\.\d+)?|\([^()]*\)) *\^", RegexOptions.CultureInvariant)] private static partial Regex Loose();
    [GeneratedRegex(@"(?<![\w.] *|[-+*/^] *)(?<open>\()?(?<rate>[\p{L}_]\w*|\d+(?:\.\d+)?) *\^ *(?<time>[\p{L}_]\w*|\d+)(?(open)\)) *- *1(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Shrunk();
    [GeneratedRegex(@"(?<![\p{L}\d_])\p{L}+(?: \p{L}+)*(?![\p{L}\d_(])", RegexOptions.CultureInvariant)] private static partial Regex Phrase();
    [GeneratedRegex(@"(?<![\d.])(\d) e (\d{2})(?![\d.])", RegexOptions.CultureInvariant)] private static partial Regex Decimals();
    [GeneratedRegex(@"\^ *$", RegexOptions.CultureInvariant)] private static partial Regex Raised();
    [GeneratedRegex(@"\b(?:pag\p{L}+|reais|preço|custo)\b|R\$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Paid();
    [GeneratedRegex(@"\b(?:quant[oa]s|número|quantidade|parcelas|meses|dias|caixas|latas|unidades|pacotes)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Whole();
    [GeneratedRegex(@"^ *ceil\(((?:[^();]|\((?:[^();]|\([^();]*\))*\))+)\) *$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Ceiling();
    [GeneratedRegex(@"\bresultado\b|\bconta anterior\b|\bpasso anterior\b|\bvalor (?:calculado|numérico|obtido|encontrado|bruto|d[ao] (?:base|conta|soma|produto|passo|divisão|multiplicação))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Result();
    [GeneratedRegex(@"\b(?:limite|máxim[oa]|maximo|mínim[oa]|minimo|teto|piso|prazo|taxa)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Limit();
    [GeneratedRegex(@">=|<=|[<>≥≤]", RegexOptions.CultureInvariant)] private static partial Regex Bound();
    [GeneratedRegex(@"\b(?:quant[oa]s|prefixo|número de|quantidade|bits?|how many|menor inteiro)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Counted();
    [GeneratedRegex(@"\p{L} (?:ou|or) \p{L}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Either();
    private static string Cell(JsonElement f, string n) => f.ValueKind == JsonValueKind.Object && f.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    /// <summary>Tudo o que ele leu do pedido e a regra que escolheu, sem os passos.</summary>
    private static string Told(JsonElement root) => string.Join(" ", root.EnumerateObject().Where(p => p.Name != "sums").Select(p => p.Value.ToString()));
    [GeneratedRegex(@"\b(?:pow|max|min)\((?:[^()]|\([^()]*\))*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Pairs();
    private static string Tight(string expression) => expression.Replace(" ", "", StringComparison.Ordinal);
    [GeneratedRegex(@"[-+*/^]", RegexOptions.CultureInvariant)] private static partial Regex Operator();
    [GeneratedRegex(@"\d+(?:\.\d+)?", RegexOptions.CultureInvariant)] private static partial Regex Number();

    /// <returns>As contas resolvidas, para juntar ao pedido; vazio se não havia conta ou se nenhuma pôde ser feita.</returns>
    public static string Solve(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var root = json.RootElement; var lines = new StringBuilder(); var failed = new List<string>(); var checks = new List<string>(); var steps = Steps(root, failed, checks); if (steps.Count == 0) return "";
            var asked = root.TryGetProperty("asked", out var a) ? LocalMind.Clean(a.GetString()) : ""; Trim(steps, asked);
            foreach (var (s, i) in steps.Select((s, i) => (s, i))) lines.Append($"- {s.What}: {s.Expression} = {s.Value.ToString("0.######", CultureInfo.InvariantCulture)}{Clock(s.What, s.Value, i == steps.Count - 1 ? asked : "")}{Note(s.What + " " + asked, s)}{Share(i == steps.Count - 1 ? s.What + " " + asked : s.What, s)}\n");
            foreach (var s in steps) lines.Append(Side(s, asked + " " + Told(root) + " " + (root.TryGetProperty("relation", out var how) ? how.GetString() : ""))); foreach (var check in checks) lines.Append(check);
            if (failed.Count > 0) lines.Append(Missing);
            // "Adiantado ou atrasado em 10000": o número sozinho não diz para que lado, e a regra que ele mesmo escreveu diz.
            if (Either().IsMatch(asked) && root.TryGetProperty("relation", out var rule) && LocalMind.Clean(rule.GetString()) is { Length: > 0 } relation) lines.Append($"Regra usada: {relation}\n");
            if (failed.Count == 0 && steps.Count > 1) lines.Append($"{(Chord().IsMatch(asked) && Heard().Matches(lines.ToString()).Count > 1 ? $"O que foi pedido são todas as notas acima ({asked}): diga o nome de cada uma, sem repetir e sem número" : $"O que foi pedido é o último resultado{(asked.Length > 0 ? $" ({asked})" : "")}; os outros são o caminho até ele")}.\n");
            return $"\n[Contas resolvidas pela calculadora, exatas:\n{lines}Copie estes resultados, sem refazer nenhuma conta de cabeça; arredonde só na fala e escreva os números em algarismos, nunca por extenso. Responda só o que foi pedido, sem juntar outro total que ninguém pediu. Se algum deles contradiz o enunciado, ou se na vida real a conta sozinha engana, diga o que vale. Comece pela resposta ao que foi pedido, com o número e a unidade.]";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return ""; }
    }

    /// <summary>Pediram o índice de custo, ele achou 0,8 e juntou um passo com o custo final: 125 mil virou "o índice". O que passou do que foi pedido sai.</summary>
    private static void Trim(List<Step> steps, string asked)
    {
        static HashSet<string> Terms(string text) => [.. Word().Matches(text.ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length > 4)];
        var wanted = Terms(asked); if (steps.Count < 2 || Terms(steps[^1].What) is not { Count: > 1 } end || end.Overlaps(wanted)) return;
        var at = steps.FindLastIndex(s => Terms(s.What) is { Count: > 1 } own && own.IsSubsetOf(wanted) && Operator().IsMatch(s.Expression)); if (at >= 0) steps.RemoveRange(at + 1, steps.Count - at - 1);
    }

    [GeneratedRegex(@"[\p{L}_][\p{L}\d_]*", RegexOptions.CultureInvariant)] private static partial Regex Word();
    /// <summary>"700 minutos" não é jeito de dizer hora nem demora, e o cérebro erra ao converter: vai pronto ao lado.</summary>
    private static string Clock(string what, decimal v, string asked = "")
    {
        // "Hora de saída: 30,75" é um momento, e não uma demora: 06:45 do dia seguinte.
        if (Moment().IsMatch(what + " " + asked) && !Money().IsMatch(what) && Unit().Matches(what + " " + asked) is var units && (units.Count > 0 || Moment().IsMatch(what) || v > 72))
        {
            var at = units.Any(u => u.Value.StartsWith("min", StringComparison.OrdinalIgnoreCase)) && v >= 60 || v > 72 ? v : v * 60;
            if (at is >= 0 and < 4320 && at == Math.Floor(at)) return $" (no relógio, {(int)at / 60 % 24:00}:{(int)at % 60:00}{(at >= 1440 ? " do dia seguinte" : "")})";
        }
        // Contado desde a meia-noite é hora do relógio, e não demora: 1450 é 00:10 do dia seguinte.
        if (Midnight().IsMatch(what) && v is >= 0 and < 4320 && v == Math.Floor(v)) { var at = (int)v; return $" (no relógio, {at / 60 % 24:00}:{at % 60:00}{(at >= 1440 ? " do dia seguinte" : "")})"; }
        if (!Unit().IsMatch(what) && Long().IsMatch(asked)) what = asked; // "divide o tamanho pela velocidade" não diz que são segundos; o que foi pedido diz.
        var minutes = Money().IsMatch(what) ? 0 : Unit().Matches(what) is { Count: > 0 } all ? all[^1].Value.ToLowerInvariant()[..3] switch { "seg" when v >= 90 => v / 60, "min" when v >= 60 => v, "hor" when v != Math.Floor(v) => v * 60, _ => 0 } : 0;
        if (minutes is <= 0 or > 1_000_000) return ""; var whole = (int)Math.Round(minutes); return whole < 60 ? $" (cerca de {whole} minutos)" : $" ({whole / 60} h {whole % 60:00} min)";
    }
    [GeneratedRegex(@"\btempo\b|\bdemora\b|\bduração\b|\bquant[oa]s (?:horas|minutos|segundos)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Long();
    /// <summary>A nota vai com o nome pronto: contando de cabeça, "sol na terceira casa" já virou si menor.</summary>
    private static string Note(string what, Step s) => s.Value is >= 0 and < 60 && s.Value == Math.Floor(s.Value) && Tone().IsMatch(what) && (!Interval().IsMatch(s.What) || Tuned().IsMatch(s.What)) ? $" (nota: {Tones[(int)s.Value % 12]})" : "";
    /// <summary>"As notas do acorde" são três respostas, e não a última: "sol, si e ré" era recusada na palavra "sol", e a fala saía "², ⁵ e ⁷".</summary>
    [GeneratedRegex(@"\bnotas\b[^\n]*\b(?:acorde|escala)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Chord();
    [GeneratedRegex(@"\(nota: ", RegexOptions.CultureInvariant)] private static partial Regex Heard();
    private static readonly string[] Tones = ["dó", "dó# ou ré bemol", "ré", "ré# ou mi bemol", "mi", "fá", "fá# ou sol bemol", "sol", "sol# ou lá bemol", "lá", "lá# ou si bemol", "si"];
    [GeneratedRegex(@"\b(?:acordes?|capotraste|tônica|semito(?:m|ns)|escala (?:maior|menor|de)|notas? (?:musica(?:l|is)|do acorde|da escala)|que tom)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Tone();
    [GeneratedRegex(@"\b(?:semitons|intervalo|casas?|quant[oa]s?|segundos|batidas|bpm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Interval();
    /// <summary>"Nota que fica 4 semitons acima" é uma nota, ainda que fale em semitons: sem o nome ao lado, "sol, si, ré" saiu "sol, dó sustenido e mi".</summary>
    [GeneratedRegex(@"^(?:(?:a |qual (?:é )?a )?nota\b|(?:a )?(?:terça|terca|quinta|sétima|setima|tônica|base)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Tuned();
    [GeneratedRegex(@"\b(?:dó|ré|mi|fá|sol|lá|si)\b(?: (?:sustenido|bemol))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Named();
    [GeneratedRegex(@"\bhora (?:d[aeo]s?(?! trabalho)|em que|que|final|certa)\b|\bhorário\b|\bque horas\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Moment();
    /// <summary>"0,0045" não é jeito de dizer uma chance: a mesma conta em por cento vai pronta ao lado.</summary>
    private static string Share(string what, Step s) => s.Value is > 0 and < 1 && Percent().IsMatch(what) && !s.Expression.Contains("100", StringComparison.Ordinal) ? $" ({(s.Value * 100).ToString("0.####", CultureInfo.InvariantCulture)}%)" : "";
    [GeneratedRegex(@"\b(?:chance|probabilidade|porcentagem|percentual|por cento|taxa|juros)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Percent();
    [GeneratedRegex(@"\bminutos?\b.*\bdesde a meia[- ]noite\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Midnight();
    [GeneratedRegex(@"\breais\b|R\$|dólar|\bpor (?:hora|minuto|segundo)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Money();
    [GeneratedRegex(@"\b(?:segundos?|minutos?|horas?)\b(?! de| extras?| trabalhad)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Unit();
    /// <summary>Vírgula seguida de espaço, dentro de max ou min, separa dois valores; colada em algarismo é decimal.</summary>
    [GeneratedRegex(@",(?=\s)", RegexOptions.CultureInvariant)] private static partial Regex Comma();
}
