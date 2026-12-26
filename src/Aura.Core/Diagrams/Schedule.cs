using System.Text.RegularExpressions;
using Aura.Core.Intents;

namespace Aura.Core.Diagrams;

/// <summary>Dias úteis no Brasil: sem sábado, domingo nem feriado nacional. Feriado de cidade ou estado e ponto facultativo, como o Carnaval, contam como dia útil.</summary>
public static class Workdays
{
    public static bool Is(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Holiday(d);
    public static bool Holiday(DateOnly d) => (d.Month, d.Day) is (1, 1) or (4, 21) or (5, 1) or (9, 7) or (10, 12) or (11, 2) or (11, 15) or (11, 20) or (12, 25) || d == Easter(d.Year).AddDays(-2);
    public static DateOnly OnOrAfter(DateOnly d) { while (!Is(d)) d = d.AddDays(1); return d; }
    /// <summary>O dia útil de número <paramref name="n"/> contado de <paramref name="start"/>, que é o zero.</summary>
    public static DateOnly Add(DateOnly start, int n) { var d = OnOrAfter(start); while (n-- > 0) d = OnOrAfter(d.AddDays(1)); return d; }

    internal static DateOnly Easter(int y)
    {
        int a = y % 19, b = y / 100, c = y % 100, h = (19 * a + b - b / 4 - (b - (b + 8) / 25 + 1) / 3 + 15) % 30, l = (32 + 2 * (b % 4) + 2 * (c / 4) - h - c % 4) % 7, m = (a + 11 * h + 22 * l) / 451, p = h + l - 7 * m + 114;
        return new(y, p / 31, p % 31 + 1);
    }
}

/// <param name="Critical">Se atrasar, o fim atrasa junto.</param>
public sealed record Planned(Node Task, DateOnly From, DateOnly To, bool Critical);

/// <summary>As datas de um cronograma, calculadas das durações e dependências. O modelo de linguagem nunca faz esta conta.</summary>
public static class Schedule
{
    public const int MostDays = 250;

    public static IReadOnlyList<Planned> Of(Diagram d)
    {
        var start = Workdays.OnOrAfter(d.Start ?? DateOnly.FromDateTime(DateTime.Today)); int n = d.Nodes.Count; int[] early = new int[n + 1], late = new int[n + 1];
        for (var pass = 0; pass < n; pass++) foreach (var l in d.Links) early[l.To] = Math.Max(early[l.To], early[l.From] + d.Nodes[l.From - 1].Days);
        var end = d.Nodes.Select(t => early[t.Id] + t.Days).DefaultIfEmpty(0).Max(); Array.Fill(late, end);
        for (var pass = 0; pass < n; pass++) foreach (var l in d.Links) late[l.From] = Math.Min(late[l.From], late[l.To] - d.Nodes[l.To - 1].Days);
        // Um marco (zero dias) cai no último dia do que veio antes.
        return [.. d.Nodes.Select(t => { var first = Workdays.Add(start, t.Days == 0 ? Math.Max(0, early[t.Id] - 1) : early[t.Id]); return new Planned(t, first, t.Days == 0 ? first : Workdays.Add(start, early[t.Id] + t.Days - 1), late[t.Id] - early[t.Id] - t.Days == 0); })];
    }

    public static DateOnly End(Diagram d) => Of(d).Select(p => p.To).DefaultIfEmpty(d.Start ?? default).Max();
}

/// <summary>Datas como se falam: "5 de janeiro", "dia dez", "segunda que vem", "amanhã". Sempre a próxima que ainda não passou.</summary>
public static partial class SpokenDate
{
    private static readonly string[] Months = ["janeiro", "fevereiro", "marco", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"], English = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];
    private static readonly string[] Week = ["domingo", "segunda", "terca", "quarta", "quinta", "sexta", "sabado"], EnglishWeek = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    public static DateOnly? In(string said, DateOnly today)
    {
        var s = IntentRouter.Normalize(said); var words = s.Split(' ');
        if (Dated().Match(s) is { Success: true } m)
        {
            var day = SpokenNumber.In(m.Groups["d"].Value); var month = Array.FindIndex(Months, x => x == m.Groups["m"].Value); if (month < 0) month = Array.IndexOf(English, m.Groups["m"].Value);
            if (day is null || month < 0) return null; if (m.Groups["y"].Success) return Make(int.Parse(m.Groups["y"].Value), month + 1, day.Value);
            return Make(today.Year, month + 1, day.Value) is { } here && here >= today ? here : Make(today.Year + 1, month + 1, day.Value);
        }
        if (s.Contains("depois de amanha", StringComparison.Ordinal)) return today.AddDays(2);
        if (words.Any(w => w is "amanha" or "tomorrow")) return today.AddDays(1); if (words.Any(w => w is "hoje" or "today")) return today;
        if (Day().Match(s) is { Success: true } d && SpokenNumber.In(d.Groups["d"].Value) is { } only)
            for (var i = 0; i < 12; i++) if (today.AddMonths(i) is var t && Make(t.Year, t.Month, only) is { } next && next >= today) return next;
        for (var i = 0; i < 7; i++) if (words.Contains(Week[i]) || words.Contains(EnglishWeek[i])) return today.AddDays(((i - (int)today.DayOfWeek + 6) % 7) + 1);
        return null;
    }
    /// <summary>A data que vem depois de "começa", "a partir de" ou "início", no meio de um pedido maior.</summary>
    public static DateOnly? Start(string said, DateOnly today) => Begins().Match(IntentRouter.Normalize(said)) is { Success: true } m ? In(m.Groups["x"].Value, today) : null;
    private static DateOnly? Make(int y, int m, int d) => d >= 1 && y is >= 1 and <= 9999 && d <= DateTime.DaysInMonth(y, m) ? new(y, m, d) : null;

    private const string Number = @"\d{1,2}|primeiro|(?:vinte|trinta) e \w+|\w+";
    [GeneratedRegex($@"(?<d>{Number})o? (?:de |of )?(?<m>janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro|january|february|march|april|may|june|july|august|september|october|november|december)(?: (?:de )?(?<y>20\d\d))?")] private static partial Regex Dated();
    [GeneratedRegex($@"\b(?:dia|day) (?<d>{Number})")] private static partial Regex Day();
    [GeneratedRegex(@"\b(?:comec\w*|inici\w*|a partir|starting|starts?|from)\b(?: (?:em|de|do|no|na|dia|on|the|a))*? (?<x>.{1,40})")] private static partial Regex Begins();
}
