using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aura.Core.Display;
using Aura.Core.Tools;

namespace Aura.Core.World;

/// <summary>O que um modelo pequeno erra de cabeça: fatos e contas. Aqui eles vêm de uma fonte ou de cálculo de verdade.</summary>
public static partial class KnowledgeTools
{
    public static IEnumerable<ITool> Create(IWeb web, TimeProvider clock)
    {
        yield return new DelegateTool(new("web.lookup", "consultar a Wikipédia: pessoa, lugar, história, ciência, obra, empresa", Risk.Network)
        { Hosts = [Sites.WikiPt, Sites.WikiEn], Parameters = [new("query", "o assunto, em poucas palavras") { Required = true, MaxLength = 120 }], Timeout = TimeSpan.FromSeconds(30) }, async (c, ct) => await WorldTools.Online(c, async () =>
        {
            var query = c.Text("query")!; var found = await SearchAsync(web, c.Language == Lang.English ? Sites.WikiEn : Sites.WikiPt, query, ct);
            if (found.Count == 0 && c.Language != Lang.English) found = await SearchAsync(web, Sites.WikiEn, query, ct);
            if (found.Count == 0) return new(!c.Heard, c.Say($"Não achei nada sobre {query} na Wikipédia.", $"I found nothing about {query} on Wikipedia.")) { Notes = c.Heard ? null : "" };
            return new(true, Sentences(found[0].Text, 2))
            {
                Notes = string.Join("\n\n", found.Select(f => $"{f.Title}: {f.Text}")),
                Panel = new("lookup", found[0].Title, [new RowsBlock([.. found.Select(f => new Row(f.Title, Detail: Sentences(f.Text, 1)))])]) { Source = c.Say("Wikipédia, CC BY-SA", "Wikipedia, CC BY-SA"), Updated = clock.GetLocalNow().ToString("HH:mm", Lang.Culture(c.Language)) },
            };
        }, ct));

        yield return new DelegateTool(new("math.calc", "fazer uma conta exata quando a pessoa já diz os números e a operação: soma, porcentagem, divisão, potência; problema com enredo ou estimativa de prazo é think", Risk.ReadOnly)
        { Parameters = [new("expression", "só números, ponto decimal, + - * / ^ % e parênteses; 15% de 80 é 80*15/100") { Required = true, MaxLength = 120 }] }, c =>
        {
            if (Calculator.Solve(c.Text("expression")!) is not { } v) return new(false, c.Say("Não consegui fazer essa conta. Diga os números de outro jeito.", "I couldn't work that out. Say the numbers another way."));
            var shown = v.ToString(Math.Abs(v) >= 1e15m ? "0.###E+0" : "#,0.####", Lang.Culture(c.Language)); return new(true, c.Say($"Dá {shown}.", $"That's {shown}.")) { Panel = new("math", c.Say("Conta", "Math"), [new NumberBlock(shown, c.Text("expression"))]) };
        });
    }

    private static async Task<List<(string Title, string Text)>> SearchAsync(IWeb web, string host, string query, CancellationToken cancellation)
    {
        using var json = await web.GetAsync(host, $"/w/api.php?action=query&format=json&formatversion=2&generator=search&gsrlimit=2&gsrsearch={Uri.EscapeDataString(query)}&prop=extracts&exintro=1&explaintext=1&exchars=900&exlimit=2", cancellation);
        if (!json.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages)) return [];
        return [.. pages.EnumerateArray().OrderBy(p => p.TryGetProperty("index", out var i) ? i.GetInt32() : 99).Select(p => (Title: p.GetProperty("title").GetString()!, Text: p.TryGetProperty("extract", out var x) ? Tidy(x.GetString() ?? "") : "")).Where(p => p.Text.Length > 40)];
    }

    internal static string Tidy(string s) => Gaps().Replace(Asides().Replace(s, ""), " ").Trim();
    internal static string Sentences(string text, int count)
    {
        var parts = End().Split(text).Take(count); var s = string.Join(" ", parts); return s.Length <= 420 ? s : s[..s.LastIndexOf(' ', 419)] + "...";
    }
    // Pronúncias e datas entre parênteses atrapalham quem ouve.
    [GeneratedRegex(@"\s*\([^()]*\)")] private static partial Regex Asides();
    [GeneratedRegex(@"\s+")] private static partial Regex Gaps();
    [GeneratedRegex(@"(?<=[\p{Ll}\d\)][.!?])\s+(?=\p{Lu})")] private static partial Regex End();
}

/// <summary>Conta de verdade, com números decimais. Só aceita números e operações; não executa nada.</summary>
public static class Calculator
{
    public static decimal? Solve(string text)
    {
        var s = text.Replace(" ", "", StringComparison.Ordinal).Replace("**", "^", StringComparison.Ordinal).Replace('×', '*').Replace('÷', '/').Replace(',', '.'); var at = 0;
        try { var v = Sum(s, ref at, 0); return at == s.Length ? v : null; }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException) { return null; }
    }
    private static decimal Sum(string s, ref int at, int depth)
    {
        var v = Product(s, ref at, depth);
        while (at < s.Length && s[at] is '+' or '-') { var add = s[at++] == '+'; var w = Product(s, ref at, depth); v = add ? v + w : v - w; }
        return v;
    }
    private static decimal Product(string s, ref int at, int depth)
    {
        var v = Power(s, ref at, depth);
        while (at < s.Length && s[at] is '*' or '/') { var times = s[at++] == '*'; var w = Power(s, ref at, depth); v = times ? v * w : v / w; }
        return v;
    }
    private static decimal Power(string s, ref int at, int depth)
    {
        if (depth > 40) throw new FormatException();
        if (at < s.Length && s[at] == '-') { at++; return -Power(s, ref at, depth + 1); }
        var v = Atom(s, ref at, depth); while (at < s.Length && s[at] == '%') { at++; v /= 100; }
        if (at >= s.Length || s[at] != '^') return v;
        at++; return Raise(v, Power(s, ref at, depth + 1));
    }
    private static decimal Raise(decimal v, decimal e)
    {
        var r = Math.Pow((double)v, (double)e);
        return double.IsFinite(r) ? e == Math.Floor(e) && Math.Abs(e) <= 200 && Math.Abs(r) < 1e20 ? Whole(v, (int)e) : (decimal)r : throw new OverflowException();
    }
    private static decimal Root(IReadOnlyList<decimal> a) => a.Count == 1 && a[0] >= 0 ? (decimal)Math.Sqrt((double)a[0]) : throw new FormatException();
    /// <summary>Com uma lista depois do valor, "ceil" é o primeiro da lista que serve: o disjuntor que existe para vender, e não 34,1.</summary>
    private static readonly (string Name, Func<IReadOnlyList<decimal>, decimal> Does)[] Named =
    [
        ("sqrt", Root), ("raiz", Root), ("pow", a => a.Count == 2 ? Raise(a[0], a[1]) : throw new FormatException()), ("ceil", a => a.Count == 1 ? Math.Ceiling(a[0]) : a.Skip(1).Where(v => v >= a[0]) is var fits && fits.Any() ? fits.Min() : throw new FormatException()),
        ("floor", a => a.Count == 1 ? Math.Floor(a[0]) : throw new FormatException()), ("max", a => a.Count > 1 ? a.Max() : throw new FormatException()), ("min", a => a.Count > 1 ? a.Min() : throw new FormatException()),
    ];
    private static decimal Whole(decimal v, int e) { var r = 1m; for (var i = 0; i < Math.Abs(e); i++) r *= v; return e < 0 ? 1 / r : r; }
    private static decimal Atom(string s, ref int at, int depth)
    {
        if (at < s.Length && s[at] == '(') { at++; var v = Sum(s, ref at, depth + 1); if (at >= s.Length || s[at++] != ')') throw new FormatException(); return v; }
        // O cérebro às vezes escreve a raiz e o maior de dois por nome.
        foreach (var (name, does) in Named)
            if (string.CompareOrdinal(s, at, name + "(", 0, name.Length + 1) == 0)
            {
                at += name.Length + 1; var all = new List<decimal> { Sum(s, ref at, depth + 1) }; while (at < s.Length && s[at] == ';') { at++; all.Add(Sum(s, ref at, depth + 1)); }
                if (at >= s.Length || s[at++] != ')') throw new FormatException(); return does(all);
            }
        var from = at; while (at < s.Length && (char.IsAsciiDigit(s[at]) || s[at] == '.')) at++;
        return decimal.Parse(s[from..at], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }
}
