using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.Wealth;

/// <summary>Um pedaço de texto e o lugar dele na imagem.</summary>
public readonly record struct Piece(string Text, double Left, double Top, double Width, double Height);

/// <summary>Um ativo cuja conta fechou: quantidade vezes preço dá o valor escrito na mesma linha.</summary>
public sealed record Holding(string Code, decimal Quantity, decimal Price, decimal Value);

/// <summary>
/// Entende uma carteira lida da tela sem conhecer o desenho do site. A prova de que leu certo está na própria linha: quantidade x preço = valor.
/// Linha em que isso não fecha não entra na soma; é dita como não conferida. Só lê: não há senha, acesso à conta nem ordem de compra ou venda.
/// </summary>
public static partial class Holdings
{
    /// <summary>O leitor do Windows quebra uma tabela larga em pedaços por coluna. Aqui o que está na mesma altura volta a ser uma linha.</summary>
    public static string Rows(IEnumerable<Piece> pieces)
    {
        var rows = new List<List<Piece>>();
        foreach (var p in pieces.Where(p => p.Text.Trim().Length > 0).OrderBy(p => p.Top + p.Height / 2))
        {
            var middle = p.Top + p.Height / 2;
            if (rows.Count > 0 && rows[^1] is var row && row.Average(o => o.Top + o.Height / 2) is var line && Math.Abs(middle - line) < Math.Min(p.Height, row.Average(o => o.Height)) * 0.6) row.Add(p); else rows.Add([p]);
        }
        return string.Join('\n', rows.Select(r => string.Join(" | ", r.OrderBy(p => p.Left).Select(p => p.Text.Trim()))));
    }

    /// <summary>
    /// O leitor do Windows confunde O com 0, I com 1 e $ com S: "RS 3.850,OO", "MXRFI 1". Só mexe em palavra que já tem algarismo e nada mais além dessas letras.
    /// </summary>
    public static string Clean(string rows) => Currency().Replace(Figure().Replace(Eleven().Replace(rows, "${code}11"), m => m.Value.Any(char.IsAsciiDigit) ? m.Value.Replace('O', '0').Replace('o', '0').Replace('I', '1').Replace('l', '1') : m.Value), "R$ ");
    [GeneratedRegex(@"(?<![\p{L}\d])(?<code>[A-Z]{4})[Il1|] ?[Il1](?![\p{L}\d])", RegexOptions.CultureInvariant)] private static partial Regex Eleven();
    [GeneratedRegex(@"(?<![\p{L}\d])[\dOoIl](?:[\dOoIl.,]*[\dOoIl])?(?![\p{L}\d])", RegexOptions.CultureInvariant)] private static partial Regex Figure();
    [GeneratedRegex(@"(?<![\p{L}\d])R[S$5] ?(?=\d)", RegexOptions.CultureInvariant)] private static partial Regex Currency();

    /// <param name="unsure">Códigos que apareceram e cuja conta não fechou.</param>
    public static IReadOnlyList<Holding> Read(string rows, out IReadOnlyList<string> unsure)
    {
        var found = new Dictionary<string, Holding>(StringComparer.Ordinal); var doubt = new List<string>(); string? heads = null;
        foreach (var line in Clean(rows).Split('\n'))
        {
            var codes = Code().Matches(line).Select(m => m.Value).Distinct().ToArray(); if (codes.Length == 0) { if (Heads().IsMatch(line)) heads = line; continue; }
            if (codes.Length > 1) continue; var code = codes[0]; var numbers = Numbers(Code().Replace(line, " "));
            var fits = new List<(int At, Holding One)>();
            for (var q = 0; q < numbers.Count; q++) for (var p = 0; p < numbers.Count; p++) for (var v = 0; v < numbers.Count; v++)
            {
                if (q == p || q == v || p == v || numbers[q] is not { Money: false, Value: > 0 } many || numbers[p] is not { Cents: true, Value: > 0 } price || numbers[v] is not { Cents: true, Value: > 0 } worth) continue;
                // O preço na tela está arredondado em centavos, e a soma dos arredondamentos cresce com a quantidade.
                if (Math.Abs(many.Value * price.Value - worth.Value) <= 0.006m + many.Value * 0.005m) fits.Add((p, new(code, many.Value, price.Value, worth.Value)));
            }
            var values = fits.Select(f => f.One.Value).Distinct().ToArray();
            // Preço médio e preço atual fecham os dois. O título das colunas diz qual é qual; sem ele, não adivinha.
            if (values.Length == 2 && heads is not null && Mean().Match(heads) is { Success: true } mean && Now().Match(heads) is { Success: true } now) { var after = now.Index > mean.Index; fits = [after ? fits.MaxBy(f => f.At) : fits.MinBy(f => f.At)]; values = [fits[0].One.Value]; }
            if (values.Length == 1) found[code] = fits[0].One; else doubt.Add(code);
        }
        unsure = [.. doubt.Distinct().Where(d => !found.ContainsKey(d))]; return [.. found.Values.OrderByDescending(h => h.Value)];
    }

    /// <summary>As contas prontas, para o cérebro interpretar sem refazer nenhuma.</summary>
    public static string Solved(IReadOnlyList<Holding> all, IReadOnlyList<string> unsure)
    {
        var total = all.Sum(h => h.Value); var s = new StringBuilder("[Contas da carteira já feitas e conferidas pelo programa (quantidade x preço = valor). Use estas, sem refazer:\n");
        foreach (var h in all) s.Append(CultureInfo.InvariantCulture, $"- {h.Code}: {h.Quantity.ToString("0.########", Pt)} x {h.Price.ToString("#,0.00", Pt)} = {h.Value.ToString("#,0.00", Pt)} reais, {Share(h, total)}% do que foi visto\n");
        s.Append(CultureInfo.InvariantCulture, $"- Soma dos {all.Count} ativos vistos: {total.ToString("#,0.00", Pt)} reais\n- Maior: {all[0].Code}, com {Share(all[0], total)}%\n");
        if (all.Count > 3) s.Append(CultureInfo.InvariantCulture, $"- Os três maiores juntos: {(all.Take(3).Sum(h => h.Value) / total * 100).ToString("0.#", Pt)}%\n");
        if (unsure.Count > 0) s.Append(CultureInfo.InvariantCulture, $"- Fora da soma, porque a leitura não fechou: {string.Join(", ", unsure)}\n");
        return s.Append("As porcentagens são só sobre os ativos vistos, e não sobre a carteira inteira.]\n").ToString();
    }

    /// <summary>O que dá para dizer sem o cérebro: soma, maior peso e o que ficou de fora.</summary>
    public static string Speech(ToolContext c, IReadOnlyList<Holding> all, IReadOnlyList<string> unsure)
    {
        var total = all.Sum(h => h.Value); var sum = Math.Round(total).ToString("#,0", Lang.Culture(c.Language)); var top = Math.Round(all[0].Value / total * 100);
        return c.Say($"Vi {all.Count} ativos, que somam {sum} reais. O maior é {all[0].Code}, com {top}% deles.", $"I saw {all.Count} assets, adding up to {sum} reais. The largest is {all[0].Code}, with {top}% of them.")
            + (unsure.Count > 0 ? c.Say($" {unsure.Count} ficaram fora da soma, porque não consegui ler direito.", $" {unsure.Count} were left out because I couldn't read them properly.") : "")
            + c.Say(" Para eu ver o resto, role a página e peça de novo.", " To let me see the rest, scroll the page and ask again.");
    }

    public static Panel Panel(ToolContext c, IReadOnlyList<Holding> all)
    {
        var total = all.Sum(h => h.Value); var culture = Lang.Culture(c.Language);
        return new("portfolio", c.Say("Carteira", "Portfolio"), [new RowsBlock([.. all.Take(12).Select(h => new Row(h.Code, (h.Value / total * 100).ToString("0.#", culture) + "%", "R$ " + h.Value.ToString("#,0.00", culture)))])])
        { Source = c.Say($"Lido na sua tela: {all.Count} ativos", $"Read on your screen: {all.Count} assets") };
    }

    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static string Share(Holding h, decimal total) => (h.Value / total * 100).ToString("0.#", Pt);
    // "R$ 3425" pode ser 34,25 com a vírgula perdida na leitura: vale como tentativa, porque só fica se a conta da linha fechar.
    private static List<(decimal Value, bool Money, bool Cents)> Numbers(string line) { var read = Plain(line); return [.. read.Select(n => n is { Money: true, Cents: false, Value: >= 100 } && n.Value == Math.Floor(n.Value) ? (n.Value / 100, true, true) : n)]; }
    private static List<(decimal Value, bool Money, bool Cents)> Plain(string line) => [.. Amount().Matches(line).Where(m => !m.Groups[3].Success).Select(m => (decimal.Parse(m.Groups[2].Value.Replace(".", "", StringComparison.Ordinal).Replace(',', '.'), CultureInfo.InvariantCulture), m.Groups[1].Success, Cents().IsMatch(m.Groups[2].Value)))];

    [GeneratedRegex(@"(?<![\p{L}\d])[A-Z]{4}(?:3[1-59]|11|12|[3-8])(?![\p{L}\d])", RegexOptions.CultureInvariant)] private static partial Regex Code();
    [GeneratedRegex(@"(R\$ ?)?(?<![\d.,])(\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d+(?:,\d+)?)(?![\d.,]*\d)( ?%)?", RegexOptions.CultureInvariant)] private static partial Regex Amount();
    [GeneratedRegex(@",\d{2}$", RegexOptions.CultureInvariant)] private static partial Regex Cents();
    [GeneratedRegex(@"\b(?:quant|qtd|preço|preco|saldo|médio|medio)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Heads();
    [GeneratedRegex(@"\bm[ée]di[oa]\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Mean();
    [GeneratedRegex(@"\b(?:atual|cotação|cotacao)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Now();
}
