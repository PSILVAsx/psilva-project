using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Intents;
using Aura.Core.World;

namespace Aura.Core.Career;

/// <param name="Pay">Como veio do site, em dólares canadenses: "$52.00 to $60.00 hourly".</param>
public sealed record Job(string Id, string Title, string Company, string Place, string Pay, DateOnly? On, string Setting)
{
    public Uri Page => new($"https://{Sites.Jobs}/jobsearch/jobposting/{Id}");
}

/// <summary>
/// Lê as páginas do Job Bank, o site oficial de empregos do governo do Canadá, como texto puro. Só leitura: sem conta, sem candidatura.
/// O arquivo RSS de lá não obedece à busca por palavra; a página, sim.
/// </summary>
public static partial class JobBoard
{
    /// <summary>Sigla e nome das províncias, que o site só dá em sigla.</summary>
    public static readonly IReadOnlyDictionary<string, string> Provinces = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["AB"] = "Alberta", ["BC"] = "Colúmbia Britânica", ["MB"] = "Manitoba", ["NB"] = "Nova Brunswick", ["NL"] = "Terra Nova", ["NS"] = "Nova Escócia", ["NT"] = "Territórios do Noroeste",
        ["NU"] = "Nunavut", ["ON"] = "Ontário", ["PE"] = "Ilha do Príncipe Eduardo", ["QC"] = "Quebec", ["SK"] = "Saskatchewan", ["YT"] = "Yukon",
    };

    /// <param name="abroad">Só empresas que aceitam candidatos de fora do Canadá.</param>
    public static string Search(string role, string? province, bool abroad) =>
        $"/jobsearch/jobsearch?searchstring={Uri.EscapeDataString(role)}{(abroad ? "&fglo=1" : "")}{(province is not null && Provinces.ContainsKey(province) ? "&fprov=" + province : "")}&sort=M";

    public static IReadOnlyList<Job> List(string html) => [.. Entry().Matches(html).Take(50).Select(m =>
    {
        var body = m.Groups["b"].Value; string Cell(string name) => Rss.Plain(Regex.Match(body, $"<li class=\"{name}\">(.*?)</li>", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Groups[1].Value, 120);
        return new Job(m.Groups["id"].Value, Rss.Plain(Name().Match(body).Groups[1].Value, 120), Cell("business"), Lead().Replace(Cell("location"), ""), Lead().Replace(Cell("salary"), ""),
            DateOnly.TryParse(Cell("date"), CultureInfo.InvariantCulture, out var on) ? on : null, Rss.Plain(Where().Match(body).Groups[1].Value, 40));
    }).Where(j => j.Title.Length > 0).DistinctBy(j => j.Id)];

    /// <summary>A busca do site é larga: "project manager" traz gerente de escritório. Fica o que tem no título uma palavra que diz o que a pessoa faz.</summary>
    public static bool Fits(string role, string title)
    {
        var asked = Words(role); var has = Words(title); var telling = asked.Where(w => !Rank().IsMatch(w)).ToArray(); return (telling.Length == 0 ? asked : telling).Any(w => has.Any(h => h == w || w.Length > 4 && h.StartsWith(w[..^1], StringComparison.Ordinal)));
    }
    /// <summary>Quantas palavras do cargo pedido o título tem: o nome inteiro vem antes do parecido.</summary>
    public static int Closeness(string role, string title) => Words(role).Intersect(Words(title)).Count();
    private static string[] Words(string s) => IntentRouter.Normalize(s).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>O que a página da vaga diz, da visão geral até quem pode se candidatar, uma linha por item.</summary>
    public static string Details(string html, int most)
    {
        var from = html.IndexOf("typeof=\"JobPosting\"", StringComparison.Ordinal); var s = Unread().Replace(from < 0 ? html : html[from..], " ");
        var lines = Tag().Replace(s, "\n").Split('\n').Select(l => Rss.Plain(l, 300)).Where(l => l.Length > 1).ToList();
        var start = lines.FindIndex(l => l == "Overview"); var end = lines.FindIndex(Math.Max(0, start), l => l.StartsWith("Show how to apply", StringComparison.Ordinal) || l.StartsWith("Important notice", StringComparison.Ordinal) || l.StartsWith("Report a problem", StringComparison.Ordinal));
        if (start < 0 || end <= start) return "";
        // Quem pode se candidatar vem no fim da página e é o que mais importa para quem está fora: vai na frente.
        var who = lines.FindIndex(start, end - start, l => l.StartsWith("Who can apply", StringComparison.Ordinal)); var text = new StringBuilder();
        foreach (var l in who < 0 ? lines[start..end] : [.. lines[who..end], .. lines[start..who]]) { if (text.Length + l.Length > most) break; text.Append(l).Append('\n'); }
        return text.ToString().TrimEnd();
    }

    [GeneratedRegex("""<article id="article-(?<id>\d{4,12})"(?<b>.*?)</article>""", RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex Entry();
    [GeneratedRegex("""<span class="noctitle">(.*?)</span>""", RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex Name();
    [GeneratedRegex("""<span class="telework">(.*?)</span>""", RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex Where();
    [GeneratedRegex(@"^(?:Location|Salary):?\s*", RegexOptions.CultureInvariant)] private static partial Regex Lead();
    [GeneratedRegex(@"<(script|style)\b.*?</\1\s*>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Unread();
    [GeneratedRegex(@"<[^>]{0,2000}>")] private static partial Regex Tag();
    [GeneratedRegex("^(?:manager|assistant|senior|junior|lead|leader|head|chief|coordinator|officer|director|specialist|analyst|supervisor|administrator|and|of|the|in|for|sr|jr|i+)$")] private static partial Regex Rank();
}
