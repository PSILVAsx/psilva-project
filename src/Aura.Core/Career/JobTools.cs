using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;
using Aura.Core.World;

namespace Aura.Core.Career;

/// <summary>
/// Vagas no Canadá, por voz: procura, conta o que uma pede e abre a página dela. Quem se candidata é a pessoa.
/// </summary>
public sealed partial class JobTools(IFeeds web, IOpener opener, Choices choices, TimeProvider clock)
{
    private const int Spoken = 2, Shown = 8, Letters = 2300; private static readonly TimeSpan Keep = TimeSpan.FromMinutes(30);
    private IReadOnlyList<Job> _all = []; private DateTimeOffset _at; private int _focus;
    private IReadOnlyList<Job> Current => clock.GetUtcNow() - _at < Keep ? _all : [];

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("jobs.search", "procurar vagas de emprego no Canadá, no site oficial do governo de lá", Risk.Network)
        {
            Hosts = [Sites.Jobs], Timeout = TimeSpan.FromSeconds(60),
            Parameters = [new("role", "o cargo, em inglês, como project manager; se a pessoa não disse, o do trabalho dela") { Required = true, MaxLength = 60 }, new("also", "outro nome em inglês para o mesmo trabalho, mais comum em anúncios") { MaxLength = 60 }, new("province", "sigla da província, se a pessoa citou uma cidade ou província") { Allowed = [.. JobBoard.Provinces.Keys] }],
        }, SearchAsync);

        yield return new DelegateTool(new("jobs.more", "contar o que pede uma das vagas do Canadá que você acabou de mostrar: requisitos, idioma, experiência, quem pode se candidatar", Risk.Network)
        { Hosts = [Sites.Jobs], Timeout = TimeSpan.FromSeconds(40), Parameters = [new("which", "a posição dita, como segunda, ou o cargo ou a empresa") { MaxLength = 80 }] }, MoreAsync);

        yield return new DelegateTool(new("jobs.open", "abrir no navegador uma das vagas que você acabou de mostrar", Risk.Reversible)
        { Parameters = [new("which", "a posição dita, como segunda, ou o cargo ou a empresa; vazio para a última comentada") { MaxLength = 80 }] }, c => Current.Count == 0 ? Nothing(c) : Find(c.Text("which")) is { } at ? Open(c, _all[at]) : Unsure(c));
    }

    private async Task<ToolResult> SearchAsync(ToolContext c, CancellationToken cancellation)
    {
        var role = Ascii(c.Text("role")!); var also = c.Text("also") is { } other && Ascii(other) is { Length: > 2 } name && !name.Equals(role, StringComparison.OrdinalIgnoreCase) ? name : null; var province = c.Text("province");
        if (role.Length < 3) return new(false, c.Say("Qual cargo eu procuro?", "Which job should I look for?"));
        // Primeiro quem aceita gente de fora. Só se não houver ninguém, as outras, dizendo isso.
        (string Role, bool Abroad)[] tries = also is null ? [(role, true), (role, false)] : [(role, true), (also, true), (role, false), (also, false)]; var reached = false;
        foreach (var (wanted, abroad) in tries.Take(3))
        {
            if (await ReadAsync(JobBoard.Search(wanted, province, abroad), cancellation) is not { } html) continue; reached = true;
            var fit = JobBoard.List(html).Where(j => JobBoard.Fits(wanted, j.Title)).OrderByDescending(j => JobBoard.Closeness(wanted, j.Title)).ToArray(); if (fit.Length == 0) continue;
            _all = fit; _at = clock.GetUtcNow(); _focus = 0; return Told(c, wanted, wanted != role ? role : null, province, abroad);
        }
        if (!reached) return new(false, c.Say("O site de empregos do Canadá não respondeu. Tente de novo daqui a pouco.", "Canada's job site didn't respond. Try again shortly."));
        var where = province is null ? "" : c.Say(" em ", " in ") + Province(c, province);
        return new(!c.Heard, c.Say($"Não achei vaga de {role}{where} no site oficial do Canadá agora. Posso procurar com outro nome para o cargo.", $"I found no {role} opening{where} on Canada's official site right now. I can try another name for the job."));
    }

    private ToolResult Told(ToolContext c, string role, string? asked, string? province, bool abroad)
    {
        var page = _all.Take(Shown).ToArray(); Offer(); var n = _all.Count; var where = province is null ? "" : c.Say(" em ", " in ") + Province(c, province);
        var opening = (asked is null ? "" : c.Say($"Com o nome {asked} não havia. ", $"Nothing under {asked}. "))
            + (abroad ? c.Say($"Achei {(n == 1 ? "uma vaga" : $"{n} vagas")} de {role}{where}, em {(n == 1 ? "empresa que aceita" : "empresas que aceitam")} candidatos de fora do Canadá. ", $"I found {(n == 1 ? "one" : n)} {role} opening{(n == 1 ? "" : "s")}{where} at {(n == 1 ? "an employer" : "employers")} that accept{(n == 1 ? "s" : "")} candidates from outside Canada. ")
                : c.Say($"Achei {(n == 1 ? "uma vaga" : $"{n} vagas")} de {role}{where}, mas nenhuma avisa que aceita candidatos de fora do Canadá: em geral pedem permissão de trabalho. ", $"I found {(n == 1 ? "one" : n)} {role} opening{(n == 1 ? "" : "s")}{where}, but none says it accepts candidates from outside Canada: they usually require a work permit. "));
        return new(true, opening + string.Join(" ", page.Take(Spoken).Select(j => Line(c, j))) + (n > Spoken ? c.Say(" As outras estão na tela.", " The others are on screen.") : "") + (abroad ? c.Say(" Para saber o que uma pede, diga: conta mais da primeira.", " To hear what one requires, say: tell me more about the first.") : ""))
        {
            Panel = new("jobs", c.Say("Vagas no Canadá: ", "Jobs in Canada: ") + role, [new RowsBlock([.. page.Select((j, i) => new Row($"{i + 1}. {j.Title}", Money(c, j.Pay, spoken: false), string.Join(", ", new[] { j.Company, j.Place, Setting(c, j.Setting), j.On is { } on ? on.ToString("d MMM", Lang.Culture(c.Language)) : "" }.Where(x => x.Length > 0))))])])
            { Source = "Job Bank, Government of Canada", Updated = clock.GetLocalNow().ToString("HH:mm", Lang.Culture(c.Language)) },
        };
    }
    private static string Line(ToolContext c, Job j)
    {
        var place = Town().Match(j.Place) is { Success: true } m ? m.Groups[1].Value + ", " + Province(c, m.Groups[2].Value) : j.Place; var pay = Money(c, j.Pay, spoken: true);
        return $"{char.ToUpperInvariant(j.Title[0])}{j.Title[1..]}{(j.Company.Length > 0 ? c.Say(", na ", ", at ") + j.Company.TrimEnd('.') : "")}{(place.Length > 0 ? c.Say(", em ", ", in ") + place : "")}{(pay is null ? "" : ", " + pay)}.";
    }

    private async Task<ToolResult> MoreAsync(ToolContext c, CancellationToken cancellation)
    {
        if (Current.Count == 0) return Nothing(c); if (Find(c.Text("which")) is not { } at) return Unsure(c);
        var job = _all[at]; _focus = at; Offer();
        if (await ReadAsync(job.Page.AbsolutePath, cancellation) is not { } html || JobBoard.Details(html, Letters) is not { Length: > 0 } text) return new(false, c.Say("Não consegui ler essa vaga agora. Para ver no navegador, diga: abre a vaga.", "I couldn't read that job right now. To see it in the browser, say: open the job."));
        var rows = Facts(c, text); return new(true, Line(c, job) + " " + string.Join(". ", rows.Select(r => $"{r.Label}: {r.Detail}")) + c.Say(". Para se candidatar, diga: abre a vaga.", ". To apply, say: open the job."))
        {
            Notes = $"Vaga: {job.Title}, {job.Company}, {job.Place}, {job.Pay} (dólares canadenses)\n{text}", NotesFrom = c.Say("Job Bank, o site de empregos do governo do Canadá", "Job Bank, the Government of Canada's job site"),
            Panel = rows.Count == 0 ? null : new("jobs", job.Title, [new RowsBlock(rows)]) { Source = "Job Bank, Government of Canada" },
        };
    }

    /// <summary>O que decide se vale a pena, sem depender do cérebro: idioma, estudo, experiência e se aceita quem está fora.</summary>
    private static List<Row> Facts(ToolContext c, string text)
    {
        var lines = text.Split('\n'); string After(string head) => Array.IndexOf(lines, head) is >= 0 and var i && i + 1 < lines.Length ? lines[i + 1] : ""; var rows = new List<Row>();
        void Add(string pt, string en, string value) { if (value.Length > 0) rows.Add(new(c.Say(pt, en), Detail: value)); }
        Add("Idioma", "Language", c.Language == Lang.English ? After("Languages") : After("Languages").Replace("English", "inglês", StringComparison.Ordinal).Replace("French", "francês", StringComparison.Ordinal).Replace(" or ", " ou ", StringComparison.Ordinal).Replace(" and ", " e ", StringComparison.Ordinal));
        Add("Estudo", "Education", Study(c, After("Education"))); Add("Experiência", "Experience", Years(c, After("Experience")));
        if (text.Contains("Who can apply", StringComparison.Ordinal)) Add("Candidato de fora", "From abroad", text.Contains("with or without a valid Canadian work permit", StringComparison.Ordinal) ? c.Say("aceita, com ou sem permissão de trabalho", "accepted, with or without a work permit") : c.Say("só com permissão de trabalho no Canadá", "only with a Canadian work permit"));
        return rows;
    }

    private static string Study(ToolContext c, string s) => c.Language == Lang.English ? s : s switch
    {
        "No degree, certificate or diploma" => "não exige diploma", "Bachelor's degree" => "graduação", "Master's degree" => "mestrado", "Doctorate" => "doutorado", "Secondary (high) school graduation certificate" => "ensino médio",
        _ when s.StartsWith("College", StringComparison.Ordinal) => "curso técnico", _ => s,
    };
    /// <summary>Os anos saem em português; o que ela não conhece fica como o site escreveu.</summary>
    private static string Years(ToolContext c, string s) => c.Language == Lang.English ? s : Between().Match(s) is { Success: true } m ? $"de {m.Groups[1].Value} a {m.Groups[2].Value} anos" : AtLeast().Match(s) is { Success: true } a ? $"{a.Groups[1].Value} {(a.Groups[1].Value == "1" ? "ano" : "anos")} ou mais" : s switch { "Will train" => "a empresa ensina", "1 to less than 7 months" => "até 7 meses", "7 months to less than 1 year" => "de 7 meses a 1 ano", "1 year to less than 2 years" => "de 1 a 2 anos", _ => s };
    [GeneratedRegex(@"^(\d+) years to less than (\d+) years$")] private static partial Regex Between();
    [GeneratedRegex(@"^(\d+) years? or more$")] private static partial Regex AtLeast();

    /// <summary>"$143,500.00 to $166,500.00 annually" vira "de 143.500 a 166.500 dólares por ano".</summary>
    internal static string? Money(ToolContext c, string pay, bool spoken)
    {
        var values = Amount().Matches(pay).Select(m => decimal.Parse(m.Groups[1].Value, NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)).Take(2).ToArray(); if (values.Length == 0) return null;
        string N(decimal v) => v.ToString(v == Math.Floor(v) ? "#,0" : "#,0.00", Lang.Culture(c.Language));
        var per = pay.Contains("hourly", StringComparison.OrdinalIgnoreCase) ? c.Say("por hora", "an hour") : pay.Contains("annually", StringComparison.OrdinalIgnoreCase) ? c.Say("por ano", "a year") : pay.Contains("monthly", StringComparison.OrdinalIgnoreCase) ? c.Say("por mês", "a month") : pay.Contains("weekly", StringComparison.OrdinalIgnoreCase) ? c.Say("por semana", "a week") : pay.Contains("daily", StringComparison.OrdinalIgnoreCase) ? c.Say("por dia", "a day") : "";
        var range = values.Length == 2 && values[0] != values[1] ? (spoken ? c.Say("de ", "") + N(values[0]) + c.Say(" a ", " to ") + N(values[1]) : $"{N(values[0])} – {N(values[1])}") : N(values[0]);
        return (spoken ? range + c.Say(" dólares ", " dollars ") + per : "C$ " + range + " " + per).Trim();
    }
    private static string Setting(ToolContext c, string s) => s switch { "On site" => c.Say("presencial", "on site"), "Hybrid" => c.Say("híbrido", "hybrid"), "Remote" or "Virtual" or "Work from home" => c.Say("remoto", "remote"), _ => s };
    private static string Province(ToolContext c, string code) => !JobBoard.Provinces.TryGetValue(code, out var name) ? code : c.Language != Lang.English ? name : code switch { "BC" => "British Columbia", "NB" => "New Brunswick", "NL" => "Newfoundland", "NS" => "Nova Scotia", "NT" => "Northwest Territories", "ON" => "Ontario", "PE" => "Prince Edward Island", _ => name };

    private async Task<string?> ReadAsync(string path, CancellationToken cancellation)
    {
        try { return Encoding.UTF8.GetString(await web.ReadAsync(Sites.Jobs, path, cancellation)); }
        catch (Exception e) when (!cancellation.IsCancellationRequested && e is HttpRequestException or OperationCanceledException) { return null; }
    }

    // "Abre a segunda" vale também para as vagas.
    private void Offer() => choices.Offer([.. _all.Take(Shown).Select(j => new Choices.Item(j.Title, x => Open(x, j)))], _focus);
    private ToolResult Open(ToolContext c, Job j)
    {
        if (Rss.Safe(j.Page.AbsoluteUri, [Sites.Jobs]) is not { } page) return Nothing(c);
        opener.OpenPage(page); return new(true, c.Say("Abrindo a vaga no navegador.", "Opening the job in your browser."));
    }
    private int? Find(string? which)
    {
        var s = which is null ? "" : Regex.Replace(IntentRouter.Normalize(which), "^(?:(?:a|o|da|do|de|na|no|numero|vaga|the|job|number)(?: |$))+|(?:(?:^| )(?:vaga|job|one))+$", "").Trim(); var page = Math.Min(Shown, _all.Count);
        if (s.Length == 0) return _focus; if (SpokenNumber.Ordinal(s) is { } n) return n == -1 ? page - 1 : n >= 1 && n <= page ? n - 1 : null;
        var asked = s.Split(' ').Where(w => w.Length > 2).ToArray(); if (asked.Length == 0) return null;
        var best = _all.Take(page).Select((j, i) => (At: i, Hits: IntentRouter.Normalize($"{j.Title} {j.Company} {j.Place}").Split(' ') is var has ? asked.Count(has.Contains) : 0)).MaxBy(x => x.Hits); return best.Hits * 2 >= asked.Length && best.Hits > 0 ? best.At : null;
    }
    private static ToolResult Nothing(ToolContext c) => new(false, c.Say("Não mostrei nenhuma vaga agora há pouco. Diga o cargo que eu procuro.", "I haven't shown any jobs just now. Tell me the role and I'll look.")) { AskMind = c.Heard };
    private static ToolResult Unsure(ToolContext c) => new(false, c.Say("Não sei de qual vaga você fala. Diga a posição, como a segunda.", "I'm not sure which job you mean. Say its position, like the second one."));
    private static string Ascii(string s) => Odd().Replace(Rss.Plain(s, 60), " ").Trim();

    [GeneratedRegex(@"[^\p{L}\d+#./ -]+")] private static partial Regex Odd();
    [GeneratedRegex(@"\$\s*([\d,]+(?:\.\d+)?)")] private static partial Regex Amount();
    [GeneratedRegex(@"^(.+?) \(([A-Z]{2})\)")] private static partial Regex Town();
}
