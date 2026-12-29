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
            var start = i; if (i > 0 && words[i].Value.Equals("cento", StringComparison.OrdinalIgnoreCase) && words[i - 1].Value.Equals("por", StringComparison.OrdinalIgnoreCase) && !Price(words, i)) { i++; continue; }
            if (Whole(words, ref i) is not { } n) { i = start + 1; continue; }
            // "zero vírgula oito", "um ponto cinco", "zero vírgula zero cinco": depois da vírgula, zeros na frente contam.
            if (i + 1 < words.Count && words[i].Value.ToLowerInvariant() is "vírgula" or "virgula" or "ponto")
            {
                var at = i + 1; var zeros = ""; while (at < words.Count && words[at].Value.Equals("zero", StringComparison.OrdinalIgnoreCase)) { zeros += "0"; at++; }
                var from = at; var rest = Whole(words, ref at); if (rest is not null || zeros.Length > 0) { i = rest is null ? from : at; n += decimal.Parse("0." + zeros + (rest?.ToString(CultureInfo.InvariantCulture) ?? ""), CultureInfo.InvariantCulture); }
            }
            // "Quatro metros por três e meio": lido como 3, o aviso dizia que o três tinha ficado de fora.
            if (i + 1 < words.Count && n is > 0 and < 100 && n == Math.Floor(n) && words[i].Value.Equals("e", StringComparison.OrdinalIgnoreCase) && words[i + 1].Value.ToLowerInvariant() is "meio" or "meia" && !(i + 2 < words.Count && words[i + 2].Value.ToLowerInvariant() is "dia" or "noite" or "dúzia")) { n += 0.5m; i += 2; }
            // "Dois reais e oitenta" é 2,80, e não dois números. "Dois reais e trinta pessoas" continua sendo dois.
            if (i + 2 < words.Count && Coin(words[i].Value) && words[i + 1].Value.Equals("e", StringComparison.OrdinalIgnoreCase))
            {
                var at = i + 2; if (Whole(words, ref at) is { } cents and > 0 and < 100 && (at >= words.Count || words[at].Value.StartsWith("centavo", StringComparison.OrdinalIgnoreCase) || Bond().IsMatch(words[at].Value) || text[(words[at - 1].Index + words[at - 1].Length)..words[at].Index].Trim().Length > 0)) { n += cents / 100; i = at; }
            }
            // "Cinco metros por dois e oitenta": medida dita assim é 2,80, e não os números dois e oitenta.
            if (i + 1 < words.Count && i == start + 1 && n is > 0 and < 10 && words[i].Value.Equals("e", StringComparison.OrdinalIgnoreCase) && start > 1 && words[start - 1].Value.Equals("por", StringComparison.OrdinalIgnoreCase) && (words[start - 2].Value.StartsWith("metro", StringComparison.OrdinalIgnoreCase) || start > 3 && words[start - 2].Value.Equals("meio", StringComparison.OrdinalIgnoreCase) && Small.ContainsKey(words[start - 4].Value)))
            {
                var at = i + 1; if (Whole(words, ref at) is { } hundredths and >= 10 and < 100) { n += hundredths / 100; i = at; }
            }
            // "Noventa centavos" é 0,90: sem isto, dividir pelo preço em reais dava cem vezes mais.
            if (i < words.Count && words[i].Value.ToLowerInvariant() is "centavo" or "centavos" && n is > 0 and < 100 && n == Math.Floor(n) && i - start <= 3) { all.Add((text[words[start].Index..(words[i].Index + words[i].Length)], n / 100)); i++; continue; }
            var next = i < words.Count ? words[i].Value : ""; if (i == start + 1 && words[start].Value.ToLowerInvariant() is "um" or "uma" && next is not "por") continue;
            var end = words[i - 1]; all.Add((text[words[start].Index..(end.Index + end.Length)], n));
        }
        return all;
    }

    /// <summary>"Comprei por cento e vinte" é um preço, e era lido como vinte. Em "dez por cento e vinte reais" há um número antes do "por": aí é porcentagem.</summary>
    private static bool Price(MatchCollection words, int i) => i + 2 < words.Count && words[i + 1].Value.Equals("e", StringComparison.OrdinalIgnoreCase) && Small.TryGetValue(words[i + 2].Value, out var v) && v is > 0 and < 100
        && !(i > 1 && words[i - 2].Value.ToLowerInvariant() is var before && (Small.ContainsKey(before) || char.IsDigit(before[0]) || before is "mil" or "meio" or "meia" or "quanto" or "quantos" or "algum" or "tantos"));

    /// <summary>"Acorde de mi maior": a conta partia do zero, que é o dó. O número de cada nota vai pronto, e a teoria continua com o cérebro.</summary>
    private static IEnumerable<string> Tones(string text)
    {
        if (!Harmony().IsMatch(text)) yield break;
        foreach (var m in Tone().Matches(text).DistinctBy(m => m.Value.ToLowerInvariant()))
        {
            var at = m.Groups[1].Value.ToLowerInvariant() switch { "dó" => 0, "ré" => 2, "mi" => 4, "fá" => 5, "sol" => 7, "lá" => 9, _ => 11 } + (m.Groups[2].Value.ToLowerInvariant() switch { "" => 0, "bemol" => 11, _ => 1 });
            yield return $"a nota {m.Value} = {at % 12} na lista de semitons, e é daí que se soma cada intervalo";
        }
    }
    [GeneratedRegex(@"\b(?:acordes?|semiton\w*|semitom|capotraste|escala (?:de |maior|menor))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Harmony();
    [GeneratedRegex(@"\b(dó|ré|mi|fá|sol|lá|si)\b(?: ?(sustenido|bemol|#))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Tone();

    /// <summary>"Rede barra vinte e seis" virou 4 bilhões de aparelhos, e "quantas barra 28 cabem em uma barra 24" virou 24 / 28. O tamanho de cada rede vai pronto.</summary>
    private static IEnumerable<string> Nets(string text)
    {
        if (!Network().IsMatch(text)) yield break;
        var all = Prefix().Matches(text).Select(m => int.TryParse(m.Groups[1].Value, out var d) ? d : (int)Numbers(m.Groups[1].Value).Select(n => n.Value).FirstOrDefault()).Where(n => n is >= 8 and <= 30).Distinct().ToArray();
        foreach (var n in all) yield return $"uma rede /{n} tem {32 - n} bits livres = {1L << (32 - n)} endereços, dos quais {(1L << (32 - n)) - 2} servem para aparelhos, contando o roteador, que ocupa 1 deles (sem ele, {(1L << (32 - n)) - 3})";
        if (all.Length == 2) yield return $"dentro de uma /{all.Min()} cabem {1L << (all.Max() - all.Min())} redes /{all.Max()}, já contadas: 2 ^ ({all.Max()} - {all.Min()})";
        if (all.Length == 1 && Split().Match(text) is { Success: true } cut && Numbers(cut.Groups[1].Value + " por").Concat(int.TryParse(cut.Groups[1].Value, out var c) ? [(cut.Groups[1].Value, (decimal)c)] : []).Select(n => n.Value).FirstOrDefault() is > 1 and <= 256 and var parts)
        {
            var half = 0; while (1 << half < parts) half++;
            if (all[0] + half <= 30) yield return $"dividir a /{all[0]} em {parts:0} partes são {half} divisões ao meio: cada parte é uma /{all[0] + half}, com {(1L << (32 - all[0] - half)) - 2} endereços úteis";
        }
        if (all.Length > 0 || !Fitting().IsMatch(text) || Machines().Match(text) is not { Success: true } m || Numbers(m.Groups[1].Value + " por").Concat(int.TryParse(m.Groups[1].Value, out var d) ? [(m.Groups[1].Value, (decimal)d)] : []).Select(n => n.Value).FirstOrDefault() is not (> 0 and < 60_000 and var many)) yield break;
        // Achar o prefixo de trás para frente é procurar a potência de 2, e ela escrevia "n = 28" e depois falava 27.
        string Room(decimal need) { var bits = 2; while ((1L << bits) - 2 < need) bits++; return $"/{32 - bits} ({(1L << bits) - 2} endereços úteis)"; }
        yield return Room(many) == Room(many + 1) ? $"a menor rede onde cabem {many:0} aparelhos, com ou sem o roteador, é a {Room(many)}" : $"a menor rede onde cabem {many:0} aparelhos é a {Room(many)}, já contando o roteador entre eles; com o roteador à parte, a {Room(many + 1)}";
    }
    [GeneratedRegex(@"\b(?:redes?|sub-?redes?|endereços?|ip|roteador|máscara|hosts?|prefixo|cidr)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Network();
    [GeneratedRegex(@"(?:\bbarra |(?<!\d)/)(\d+|(?:oito|nove|dez|onze|doze|treze|catorze|quatorze|quinze|dezesseis|dezessete|dezoito|dezenove|vinte|trinta)(?: e (?:um|dois|três|quatro|cinco|seis|sete|oito|nove)\b)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Prefix();

    [GeneratedRegex(@"\b(?:divid\p{L}+|separ\p{L}+|quebr\p{L}+|part(?:o|ir))\b.*?\b(\d+|\p{L}+) (?:partes|pedaços|sub-?redes|redes|setores|departamentos|andares)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Split();
    [GeneratedRegex(@"\b(?:prefixo|sub-?rede|máscara|barra|cidr)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Fitting();
    [GeneratedRegex(@"\b(\d+|\p{L}+(?: e (?:um|dois|três|quatro|cinco|seis|sete|oito|nove|\p{L}+(?:enta|inte))(?: e (?:um|dois|três|quatro|cinco|seis|sete|oito|nove))?)?) (?:aparelhos|computadores|máquinas|dispositivos|hosts|câmeras|equipamentos)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Machines();

    /// <summary>Ida a sessenta e volta a quarenta: a média é de tempos, e a conta virava "60 / 1000 / 60". Os tempos de um trecho qualquer vão prontos; a média ela tira.</summary>
    private static IEnumerable<string> Trip(string text)
    {
        if (!There().IsMatch(text) || !Pace().IsMatch(text)) yield break;
        var paces = Numbers(text).Select(n => n.Value).Concat(Digits().Matches(text).Select(m => decimal.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture))).ToArray();
        if (paces is not [> 0 and < 1000 and var go, > 0 and < 1000 and var back] || go == back) yield break;
        string N(decimal v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        yield return $"supondo {N(go * back)} km em cada trecho, um leva {N(back)} horas e o outro {N(go)} horas: a velocidade média é a distância total dividida pelo tempo total, {N(2 * go * back)} / {N(go + back)}";
    }
    [GeneratedRegex(@"\b(?:volt(?:ei|a|amos|ou|ando)|mesmo (?:caminho|trajeto|percurso)|metade do (?:caminho|trajeto|percurso))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex There();
    [GeneratedRegex(@"\bvelocidade média\b|\bmédia\b.*\bpor hora\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Pace();

    /// <summary>A diferença de fuso e uma hora do relógio estão as duas na frase: é conta, e não consulta.</summary>
    public static bool Offset(string text) => Zone().IsMatch(text) && Clocks(text).Count > 0;

    /// <summary>"Chega num lugar três horas adiantado": lá o relógio marca mais, e a conta tirava as três horas.</summary>
    private static IEnumerable<string> Ahead(string text)
    {
        if (Zone().Match(text) is not { Success: true } m || Numbers(m.Groups[1].Value + " por").Select(n => n.Value).FirstOrDefault() is not (> 0 and < 15 and var hours)) yield break;
        var more = m.Groups[2].Value.ToLowerInvariant() is "adiantado" or "adiantada" or "adiantados" or "à frente" or "na frente" or "a mais"; var h = hours.ToString("0.#", CultureInfo.InvariantCulture);
        yield return $"lá o relógio marca {h} h {(more ? "a mais" : "a menos")}: hora de lá = hora daqui {(more ? "+" : "-")} {h} horas ({hours * 60:0} minutos), e hora daqui = hora de lá {(more ? "-" : "+")} {h} horas";
    }
    [GeneratedRegex(@"\b(?:lugar|destino|lá|onde|cidade|país|fuso)\b[^,.;]{0,24}?\b(\p{L}+) horas? (adiantad[oa]s?|à frente|na frente|a mais|atrasad[oa]s?|atrás|a menos)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Zone();

    /// <summary>Contar de cabeça quantos pares de dados dão uma soma saiu errado três vezes. A contagem vai pronta; a chance ela monta.</summary>
    private static IEnumerable<string> Dice(string text)
    {
        if (!TwoDice().IsMatch(text) || Score().Match(text) is not { Success: true } m || (int.TryParse(m.Groups[1].Value, out var d) ? d : (int)Numbers(m.Groups[1].Value).Select(n => n.Value).FirstOrDefault()) is not (>= 2 and <= 12 and var sum)) yield break;
        yield return $"dos 36 pares de dois dados, {6 - Math.Abs(7 - sum)} somam {sum}";
    }
    [GeneratedRegex(@"\b(?:dois|2) dados\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex TwoDice();
    [GeneratedRegex(@"\bsom\p{L}+ (?:(?:dar|ser|igual a|de|em) )?(\d+|\p{L}+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Score();

    /// <summary>Duas cartas sem devolver, e a segunda chance saiu "2 / 50": tirou as duas do monte antes de tirar a segunda.</summary>
    private static IEnumerable<string> Drawn(string text)
    {
        if (!Kept().IsMatch(text)) yield break; var deck = Numbers(text).Select(n => n.Value).FirstOrDefault(n => n is 40 or 52); if (deck == 0 && Deck().IsMatch(text)) deck = 52;
        yield return "sem devolver, cada retirada tira só 1 do total e, se saiu do tipo pedido, só 1 desse tipo" + (deck > 0 ? $": a primeira carta sai de {deck:0}, a segunda de {deck - 1:0}, a terceira de {deck - 2:0}; de 4 iguais, sobram 3 e depois 2" : "");
    }
    [GeneratedRegex(@"\bsem (?:devolv\p{L}+|rep(?:or|osição)|(?:colocar|botar|pôr) de volta|devolução)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Kept();
    [GeneratedRegex(@"\bbaralho\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Deck();

    /// <summary>"Dois pintores em seis dias, com três leva quanto" virou dois dias: dividiu os seis pelos três e perdeu os dois. O trabalho inteiro vai contado; a divisão ela monta.</summary>
    private static IEnumerable<string> Crew(string text)
    {
        if (Hands().Match(text) is not { Success: true } m || Of(m.Groups[1].Value) is not (> 0 and var many) || Of(m.Groups[3].Value) is not (> 0 and var time) || Of(m.Groups[5].Value) is not (> 0 and var now) || now == many) yield break;
        var unit = m.Groups[4].Value.ToLowerInvariant(); yield return $"o serviço inteiro = {many:0} x {time:0.##} = {many * time:0.##} {unit} de trabalho de um só; com {now:0} trabalhando, divida esse total por {now:0}";
    }
    [GeneratedRegex(@"\b(\d+|\p{L}+) (pintor|pedreiro|operári|funcionári|trabalhador|pesso|máquin|impressor|torneir|costureir|cozinheir|desenvolvedor|programador|eletricist|jardineir|homen|mulher)\p{L}* [^.;]*?\b(?:em|levam?|demoram?|gastam?) (\d+|\p{L}+) (dias|horas|minutos|semanas|meses)\b[^.;]*?\b(?:com|e|se (?:forem|fossem|tiver)) (\d+|\p{L}+)(?: \2| (?:deles|delas|leva|levam|demora|demoram)\b|\?|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Hands();

    /// <summary>"Uma pessoa em cada mil" virou mil doentes, e a chance deu 95%. Quantos têm e quantos não têm vai pronto; a conta ela monta.</summary>
    private static IEnumerable<string> OneIn(string text)
    {
        if (Every().Match(text) is not { Success: true } m || Numbers(m.Groups[1].Value + " por").Select(n => n.Value).FirstOrDefault() is not (> 0 and var some) || Numbers(m.Groups[2].Value + " por").Select(n => n.Value).FirstOrDefault() is not (> 1 and var all) || some >= all) yield break;
        yield return $"{m.Value} = de {all:0}, {some:0} sim e {all - some:0} não";
    }
    [GeneratedRegex(@"\b(\p{L}+)(?: \p{L}+)? (?:em|a|de) cada ((?:cem|cento|duzent[oa]s|quinhent[oa]s|mil|dez|vinte|trinta|quarenta|cinquenta)(?: mil)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Every();

    /// <summary>Taxa ao mês e prazo em anos: os meses vão contados, senão o primeiro passo se perde no caminho.</summary>
    private static IEnumerable<string> Years(string text)
    {
        if (!Monthly().IsMatch(text) || Yearly().Match(text) is not { Success: true } m || Numbers(m.Groups[1].Value + " por").Select(n => n.Value).FirstOrDefault() is not (> 0 and < 60 and var years)) yield break;
        yield return $"{m.Value} = {years * 12:0} meses";
    }
    [GeneratedRegex(@"\b(?:ao|por|no|todo) mês\b|\bmensa(?:l|is)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Monthly();
    [GeneratedRegex(@"\b(\p{L}+(?: e (?:um|dois|três|quatro|cinco|seis|sete|oito|nove))?) anos?\b(?! e mei)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Yearly();

    /// <summary>Os números soltos: "uma hora e trinta e cinco" é uma demora de 95 minutos, e o "trinta e cinco" sozinho não falta em conta nenhuma.</summary>
    public static IReadOnlyList<(string Words, decimal Value)> Loose(string text)
    {
        foreach (var (words, _) in Clocks(text)) text = text.Replace(words, ",", StringComparison.Ordinal);
        foreach (var span in Spans().Matches(text).Where(m => Span(m) > 0).Select(m => m.Value).Distinct().ToArray()) text = text.Replace(span, ",", StringComparison.Ordinal);
        return Numbers(text);
    }

    /// <summary>"Três horas por dia" em trinta dias saiu "3 * 24 * 30", e o aquecedor gastou 4.320 em vez de 180.</summary>
    private static IEnumerable<string> Daily(string text)
    {
        if (PerDay().Match(text) is not { Success: true } m || Of(m.Groups[1].Value) is not (> 0 and <= 24 and var hours) || Days().Matches(text).Select(d => Of(d.Groups[1].Value)).FirstOrDefault(d => d > 1) is not (> 1 and var days)) yield break;
        yield return $"{m.Value} em {days:0} dias = {(hours * days).ToString("0.##", CultureInfo.InvariantCulture)} horas ao todo, já contadas: não multiplique por 24";
    }
    [GeneratedRegex(@"\b(\d+|\p{L}+) horas? (?:por|ao|cada|todo) dia\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex PerDay();
    [GeneratedRegex(@"\b(\d+|\p{L}+(?: e \p{L}+)?) dias\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Days();
    private static decimal Of(string word) => decimal.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : Numbers(word + " por").Select(v => v.Value).FirstOrDefault();

    /// <summary>Achou cinco sprints e falou "cinco semanas": quanto dura cada uma ficou nos dados, sem entrar na conta.</summary>
    private static IEnumerable<string> Cadence(string text)
    {
        if (Sprint().Match(text) is not { Success: true } m || Of(m.Groups[1].Value) is not (> 1 and < 9 and var weeks)) yield break;
        yield return $"cada sprint dura {weeks:0} semanas: prazo em semanas = sprints inteiras x {weeks:0}";
    }
    [GeneratedRegex(@"\bsprints?(?: \p{L}+){0,2}? (\d+|\p{L}+) semanas\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Sprint();

    /// <summary>"Ganho cinco mil, gasto três mil e oitocentos": a sobra virou doze vezes ela mesma antes de dividir a meta.</summary>
    private static IEnumerable<string> Left(string text)
    {
        if (Budget().Match(text) is not { Success: true } m || Numbers(m.Groups[1].Value).Select(n => n.Value).ToArray() is not [var earned] || Numbers(m.Groups[2].Value).Select(n => n.Value).ToArray() is not [var spent, ..] || earned <= spent || spent < 100) yield break;
        yield return $"o que sobra por mês = {earned:0.##} - {spent:0.##} = {earned - spent:0.##}";
    }
    [GeneratedRegex(@"\b(?:ganho|recebo|tiro)\b([^.;]*?)\b(?:gasto|pago)\b([^,.;]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Budget();

    /// <summary>"Subiu de cinquenta para sessenta": achou os dez de aumento, dividiu vinte por cinquenta e deu 40%. A variação vai medida sobre o valor de antes.</summary>
    private static IEnumerable<string> Moved(string text)
    {
        if (Shift().Match(text) is not { Success: true } m || Numbers(m.Groups[1].Value + " por").Concat(Plain(m.Groups[1].Value)).ToArray() is not [var before] || Numbers(m.Groups[2].Value + " por").Concat(Plain(m.Groups[2].Value)).ToArray() is not [var after] || before.Value <= 0 || after.Value <= 0 || before.Value == after.Value) yield break;
        string N(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture); var gap = Math.Abs(after.Value - before.Value);
        yield return $"de {N(before.Value)} para {N(after.Value)} {(after.Value > before.Value ? "subiu" : "caiu")} {N(gap)}, que são {N(gap)} / {N(before.Value)} * 100 = {N(gap / before.Value * 100)}% do valor de antes";
        static IEnumerable<(string Words, decimal Value)> Plain(string part) => Digits().Matches(part).Select(d => (d.Value, decimal.Parse(d.Value.Replace(',', '.'), CultureInfo.InvariantCulture)));
    }
    [GeneratedRegex(@"\b(?:subi\w*|sobe|aument\w*|cai\w*|cresc\w*|baix(?:ou|aram)|diminu\w*|reduz\w*|pass(?:ou|aram)|foi|foram)\b[^,.;]{0,20}? de ([^,.;]{2,40}?) (?:para|pra) ([^,.;]{2,40})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Shift();

    /// <returns>Lembrete para juntar ao pedido, ou vazio.</returns>
    public static string Reminder(string text)
    {
        var hours = Clocks(text); foreach (var (words, _) in hours) text = text.Replace(words, "", StringComparison.Ordinal);
        var spans = Spans().Matches(text).Select(m => (m.Value, Minutes: Span(m))).Where(s => s.Minutes > 0).DistinctBy(s => s.Value).ToArray(); foreach (var (words, _) in spans) text = text.Replace(words, "", StringComparison.Ordinal);
        var halves = Halves().Matches(text).Select(m => (Words: m.Value, Value: Numbers(m.Groups[1].Value + " por").Select(n => n.Value).FirstOrDefault(), Unit: m.Groups[2].Value.ToLowerInvariant(), Area: m.Groups[3].Success)).Where(h => h.Value > 0).DistinctBy(h => h.Words).ToArray(); foreach (var h in halves) text = text.Replace(h.Words, "", StringComparison.Ordinal);
        string[] all = [.. halves.Select(Half), .. Numbers(text).DistinctBy(n => n.Words).Select(n => $"{n.Words} = {n.Value.ToString("0.######", CultureInfo.InvariantCulture)}"), .. hours.Select(h => $"{h.Words} = {h.Minutes / 60:00}:{h.Minutes % 60:00}, que são {h.Minutes} minutos desde a meia-noite"), .. Sizes(text), .. spans.Select(s => $"{s.Value} = {s.Minutes} minutos"), .. Between(text), .. Tones(text), .. Nets(text), .. Trip(text), .. Ahead(text), .. Dice(text), .. OneIn(text), .. Drawn(text), .. Crew(text), .. Years(text), .. Daily(text), .. Cadence(text), .. Left(text), .. Moved(text)];
        return all.Length == 0 ? "" : $"\n[Os números ditos, em algarismos: {string.Join("; ", all)}.{Shared(text)}]";
    }

    /// <summary>"Entrei em abril, quanto recebo em dezembro": contar os meses de cabeça dava dez, e são nove.</summary>
    private static IEnumerable<string> Between(string text)
    {
        if (Months().Matches(text).Select(m => m.Value.ToLowerInvariant()).Distinct().ToArray() is not [var from, var to]) yield break;
        var year = CultureInfo.GetCultureInfo("pt-BR").DateTimeFormat.MonthNames; yield return $"de {from} a {to}, contando os dois = {(Array.IndexOf(year, to) - Array.IndexOf(year, from) + 12) % 12 + 1} meses";
    }
    [GeneratedRegex(@"\b(?:janeiro|fevereiro|março|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Months();

    /// <summary>"Um metro e meio quadrado" é 1,5 m² de área, e não um quadrado de 1,5 m de lado; "dois milhões e meio" são 2.500.000.</summary>
    private static string Half((string Words, decimal Value, string Unit, bool Area) h) => h.Unit.StartsWith("milh", StringComparison.Ordinal) ? $"{h.Words} = {((h.Value > 999_999 ? h.Value / 1_000_000 : h.Value) + 0.5m) * 1_000_000:0}"
        : $"{h.Words} = {(h.Value + 0.5m).ToString("0.#", CultureInfo.InvariantCulture)} {h.Unit}{(h.Area ? " quadrados de área, já prontos: não eleve ao quadrado" : "")}";
    [GeneratedRegex(@"\b([\p{L}]+(?: e (?:uma|um|duas|dois|três|quatro|cinco|seis|sete|oito|nove))?) (metros?|quilômetros?|centímetros?|quilos?|litros?|anos?|gigas?|milhão|milhões) e mei[oa]( quadrad[oa]s?)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Halves();

    /// <summary>Arquivo se mede em byte e internet em bit: a conversão era feita duas vezes, ou nenhuma, e 27 minutos viravam 3 horas. Aqui o arquivo já vai na unidade da internet.</summary>
    private static IEnumerable<string> Sizes(string text)
    {
        if (!Transfer().IsMatch(text)) yield break;
        foreach (var (words, value) in Numbers(text).Concat(Digits().Matches(text).Select(m => (m.Value, decimal.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture)))))
        {
            var at = text.IndexOf(words, StringComparison.Ordinal); if (at < 0) continue;
            if (Giga().Match(text[(at + words.Length)..]) is { Success: true } g) yield return $"{words} {g.Groups[1].Value} de arquivo = {(value * 8000).ToString("0.######", CultureInfo.InvariantCulture)} megabits, já convertidos: divida só pela velocidade em mega para ter os segundos";
        }
    }
    [GeneratedRegex(@"\b(?:baix(?:ar|a|o|ando)|envi\w+|mand(?:ar|o)|sub(?:ir|o|e)|download|upload|transfer\w+)\b.*\b(?:internet|mega|mbps|fibra|velocidade)\b|\b(?:internet|mega|mbps|fibra)\b.*\b(?:baix(?:ar|a|o|ando)|envi\w+|mand(?:ar|o)|sub(?:ir|o|e)|download|upload|transfer\w+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Transfer();
    [GeneratedRegex(@"^ ?(gigas?|gigabytes?|GB)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Giga();
    [GeneratedRegex(@"\d+(?:[.,]\d+)?", RegexOptions.CultureInvariant)] private static partial Regex Digits();

    /// <summary>"Orçamento de quatrocentos mil, já gastei cento e cinquenta": o "mil" dito uma vez vale para os dois, e a conta saía com 150 reais.</summary>
    private static string Shared(string text)
    {
        var all = Numbers(text); if (!all.Any(n => n.Value >= 10_000 && n.Value % 1000 == 0 && n.Words.EndsWith("mil", StringComparison.OrdinalIgnoreCase))) return "";
        var from = 0; var loose = new List<string>();
        foreach (var (words, value) in all)
        {
            var at = text.IndexOf(words, from, StringComparison.Ordinal); if (at < 0) continue; from = at + words.Length;
            if (value is >= 10 and < 1000 && Alone().IsMatch(text[from..])) loose.Add($"{words} = {(value * 1000).ToString("0.######", CultureInfo.InvariantCulture)}");
        }
        return loose.Count == 0 ? "" : $" O \"mil\" foi dito uma vez e vale também para os valores sem unidade: {string.Join("; ", loose)}. Use estes.";
    }
    /// <summary>O número acabou ali, sem dizer do que é: nada de "dias", "por cento" ou "reais" logo depois.</summary>
    [GeneratedRegex(@"^\s*(?:$|[,.;:?!]|(?:e|que|mas|onde|se|já|nesse|neste|quanto|até|então)\b|\p{L}+ndo\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Alone();

    /// <summary>"Uma hora e vinte" é uma demora só, de 80 minutos, e não os números um e vinte.</summary>
    private static int Span(Match m) => (Numbers(m.Groups[1].Value + " por").Select(n => (int)n.Value).FirstOrDefault() * 60) + (m.Groups[2].Value.Equals("meia", StringComparison.OrdinalIgnoreCase) ? 30 : Numbers(m.Groups[2].Value).Select(n => (int)n.Value).FirstOrDefault(n => n < 60));
    [GeneratedRegex(@"\b([\p{L}]+(?: e (?:uma|duas|três))?) horas? e (meia|(?:vinte|trinta|quarenta|cinquenta)(?: e (?:um|dois|três|quatro|cinco|seis|sete|oito|nove))?|cinco|dez|quinze|dezesseis|dezessete|dezoito|dezenove|onze|doze|treze|catorze|quatorze)(?: minutos|(?=$|[^\p{L} ]| (?:e|a|à|às|ao|até|para|pra|por|d[aeo]|em|n[ao]|que|mais|depois|antes|cada|quando|então|começo|saio|chego)\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Spans();

    /// <summary>"Às onze e quarenta da noite" é 23:40, e o cérebro montava a conta com 11:40.</summary>
    /// <returns>Cada hora do relógio com os minutos desde a meia-noite, na ordem.</returns>
    public static IReadOnlyList<(string Words, int Minutes)> Clocks(string text)
    {
        var words = Word().Matches(text); var all = new List<(string, int)>();
        for (var i = 0; i < words.Count; i++)
        {
            if (words[i].Value.ToLowerInvariant() is not ("às" or "as" or "à" or "das" or "da" or "ao" or "até" or "acabou" or "terminou" or "começou" or "saí" or "cheguei" or "são" or "é")) continue;
            var start = i + 1; var at = start; decimal? hour = null; if (at < words.Count && words[at].Value.Equals("as", StringComparison.OrdinalIgnoreCase) || at < words.Count && words[at].Value.Equals("às", StringComparison.OrdinalIgnoreCase)) at = ++start;
            if (at + 1 < words.Count && words[at].Value.Equals("meia", StringComparison.OrdinalIgnoreCase) && words[at + 1].Value.Equals("noite", StringComparison.OrdinalIgnoreCase)) { hour = 0; at += 2; }
            else if (at < words.Count && words[at].Value.ToLowerInvariant() is "meio" && at + 1 < words.Count && words[at + 1].Value.Equals("dia", StringComparison.OrdinalIgnoreCase)) { hour = 12; at += 2; }
            else if (at < words.Count) hour = Whole(words, ref at) ?? (decimal.TryParse(words[at].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? at++ >= 0 ? d : null : null);
            if (hour is not { } h || h >= 24 || h != Math.Floor(h)) continue;
            if (at < words.Count && words[at].Value.ToLowerInvariant() is "hora" or "horas") at++;
            var minutes = 0; var told = false;
            if (at + 1 < words.Count && words[at].Value.Equals("e", StringComparison.OrdinalIgnoreCase))
            {
                var from = at + 1; if (words[from].Value.Equals("meia", StringComparison.OrdinalIgnoreCase)) { minutes = 30; at = from + 1; told = true; }
                else if (Whole(words, ref from) is { } m and > 0 and < 60) { minutes = (int)m; at = from; told = true; }
            }
            if (at < words.Count && words[at].Value.ToLowerInvariant() is "minuto" or "minutos") at++;
            var part = at + 1 < words.Count && words[at].Value.ToLowerInvariant() is "da" or "de" ? words[at + 1].Value.ToLowerInvariant() : "";
            // Sem os minutos nem a parte do dia, "às seis" pode ser hora ou não: só vale se a palavra da frente for mesmo de hora.
            if (part is not ("manhã" or "tarde" or "noite" or "madrugada")) { part = ""; if (!told && (h is not (0 or 12) && words[i].Value.ToLowerInvariant() is not "às" || words[i].Length > 3)) continue; if (words[i].Value.ToLowerInvariant() is "da" or "ao" && !told && h is not (0 or 12)) continue; } else at += 2;
            // "São dez da noite aqui" é hora; "são doze pessoas" não é.
            if (words[i].Value.ToLowerInvariant() is "são" or "é" && part.Length == 0 && !words[start].Value.StartsWith("mei", StringComparison.OrdinalIgnoreCase) && !words[at - 1].Value.Equals("meia", StringComparison.OrdinalIgnoreCase)) continue;
            var clock = (int)h; if (part is "tarde" or "noite" && clock is > 0 and < 12) clock += 12; if (part is "noite" or "madrugada" && clock == 12) clock = 0;
            all.Add((text[words[start].Index..(words[at - 1].Index + words[at - 1].Length)], clock * 60 + minutes)); i = at - 1;
        }
        return all;
    }
    private static bool Coin(string word) => word.ToLowerInvariant() is "metro" or "metros" or "real" or "reais" or "dólar" or "dólares" or "euro" or "euros";
    [GeneratedRegex(@"^(?:de|d[aeo]s?|n[ao]s?|em|por|para|pra|e|a|à|ao|cada|com|ou|que|no|mais|menos|quant[oa]s?|qual)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Bond();

    private static decimal? Whole(MatchCollection words, ref int i)
    {
        decimal total = 0, group = 0; var room = 1000; var any = false; var top = decimal.MaxValue; var joined = false;
        for (; i < words.Count; i++)
        {
            var w = words[i].Value.ToLowerInvariant();
            // "Vendi por cento e oitenta uma coisa": sem o "e", o "uma" já é do que vem depois.
            if (w is "um" or "uma" && any && !joined && group > 0) break;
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
