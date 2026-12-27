using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Intents;
using Aura.Core.Tools;

namespace Aura.Core.World;

/// <summary>Leitura de um texto aberto da internet, sob a mesma lista de endereços e a mesma moderação.</summary>
public interface IFeeds { Task<byte[]> ReadAsync(string host, string path, CancellationToken cancellation); }

/// <param name="Sources">Quem publicou. Mais de um veículo com a mesma história é sinal de que ela importa.</param>
public sealed record Story(string Title, string Text, IReadOnlyList<string> Sources, Uri? Link, DateTimeOffset? At);

/// <summary>Lê o formato RSS como texto puro. O que vem de fora é só lido em voz alta: nada ali vira ação.</summary>
public static partial class Rss
{
    private const int MostItems = 60;

    public static IReadOnlyList<Story> Read(byte[] xml, string source)
    {
        // Sem DTD nem referências externas: um arquivo malicioso não consegue buscar nada nem crescer sem fim.
        using var reader = XmlReader.Create(new MemoryStream(xml), new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4_000_000 });
        var list = new List<Story>();
        foreach (var item in XDocument.Load(reader).Descendants("item").Take(MostItems))
        {
            var title = Plain(item.Element("title")?.Value, 220); if (title.Length < 12) continue;
            // Na busca de notícias, o nome do veículo vem no fim do título.
            var by = Plain(item.Element("source")?.Value, 60); if (by.Length > 0 && title.EndsWith(" - " + by, StringComparison.Ordinal)) title = title[..^(by.Length + 3)].TrimEnd();
            var text = by.Length > 0 ? "" : Plain(item.Element("description")?.Value, 1500); if (Same(text, title)) text = "";
            list.Add(new(title, text, [by.Length > 0 ? by : source], Safe(item.Element("link")?.Value), When(item.Element("pubDate")?.Value)));
        }
        return list;
    }

    /// <summary>Junta a mesma história contada por veículos diferentes e põe na frente o que mais gente publicou.</summary>
    public static IReadOnlyList<Story> Merge(IEnumerable<IReadOnlyList<Story>> feeds, DateTimeOffset now, TimeSpan oldest)
    {
        var groups = new List<(Story Lead, HashSet<string> Words, int Place)>();
        foreach (var feed in feeds)
            foreach (var (story, place) in feed.Where(s => s.At is not { } at || now - at < oldest && at < now.AddHours(1)).Select((s, i) => (s, i)))
            {
                var words = Words(story.Title); var at = groups.FindIndex(g => Alike(g.Words, words));
                if (at < 0) { groups.Add((story, words, place)); continue; }
                var (lead, old, first) = groups[at]; var sources = lead.Sources.Union(story.Sources).ToArray(); var fuller = story.Text.Length > lead.Text.Length && lead.Text.Length < 80;
                groups[at] = ((fuller ? story : lead) with { Sources = sources }, old, Math.Min(first, place));
            }
        return [.. groups.OrderByDescending(g => g.Lead.Sources.Count).ThenBy(g => g.Place).Select(g => g.Lead)];
    }

    internal static HashSet<string> Words(string s) => [.. IntentRouter.Normalize(s).Split(' ').Where(w => w.Length > 3 && !Common().IsMatch(w) || w.Length > 1 && char.IsDigit(w[0]))];
    private static bool Alike(HashSet<string> a, HashSet<string> b) => a.Count(b.Contains) is var both && both >= 3 && both >= 0.5 * Math.Min(a.Count, b.Count);
    private static bool Same(string a, string b) => IntentRouter.Normalize(a) == IntentRouter.Normalize(b);

    internal static string Plain(string? html, int most)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var s = WebUtility.HtmlDecode(Tags().Replace(Hidden().Replace(html, " "), " ")); s = Spaces().Replace(new string([.. s.Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c)]), " ").Trim();
        return s.Length <= most ? s : s[..most].TrimEnd();
    }

    /// <summary>Só https, só os sites da lista, sem usuário nem porta estranha no endereço.</summary>
    public static Uri? Safe(string? link)
    {
        if (link?.Trim() is not { Length: > 0 and < 2000 } s) return null; if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s[7..];
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u is { Scheme: "https", IsDefaultPort: true, UserInfo: "" } && Sites.Readable.Any(h => u.Host == h || u.Host.EndsWith("." + h, StringComparison.Ordinal)) ? u : null;
    }

    private static DateTimeOffset? When(string? s) => DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    [GeneratedRegex(@"<(script|style)\b.*?</\1\s*>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Hidden();
    [GeneratedRegex(@"<[^>]{0,2000}>")] private static partial Regex Tags();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex("^(?:para|pelo|pela|como|sobre|apos|mais|diz|entre|contra|esta|este|esse|essa|quem|quando|onde|pode|podem|sera|seus|suas|video|veja|entenda|with|from|after|over|that|this|have|will|says|said|what|into|more|than|about)$")] private static partial Regex Common();
}

/// <summary>As notícias do dia, por voz: três manchetes faladas, o resto na tela, e detalhes só do que a pessoa quiser.</summary>
public sealed class NewsTools(IFeeds web, IOpener opener, Choices choices, TimeProvider clock)
{
    private const int Spoken = 3, Shown = 6; private static readonly TimeSpan Keep = TimeSpan.FromMinutes(30), Each = TimeSpan.FromSeconds(7);
    private sealed record Feed(string Name, string Host, string Path);
    private IReadOnlyList<Story> _all = []; private int _from; private int _focus; private DateTimeOffset _at; private string _title = "";
    private IReadOnlyList<Story> Current => clock.GetUtcNow() - _at < Keep ? _all : [];

    private static readonly (string Id, string Pt, string En, string Pattern)[] Sections =
    [
        ("politica", "política", "politics", "politica|eleicoes|governo|politics"), ("economia", "economia", "business", "economia|negocios|mercado|financas|business|economy"), ("mundo", "mundo", "world", "mundo|internacional|internacionais|exterior|world"),
        ("tecnologia", "tecnologia", "technology", "tecnologia|tech|technology"), ("ciencia", "ciência", "science", "ciencia|science"), ("saude", "saúde", "health", "saude|health"),
    ];

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("news.today", "ler as notícias de hoje, gerais ou sobre um assunto", Risk.Network)
        { Hosts = Sites.News, Parameters = [new("topic", "assunto que a pessoa citou, como economia, futebol ou o nome de uma empresa; vazio para as principais") { MaxLength = 80 }], Timeout = TimeSpan.FromSeconds(30) }, async (c, ct) =>
        {
            var topic = Subject(c.Text("topic")); var section = Sections.FirstOrDefault(s => topic is not null && Regex.IsMatch(topic, $"^(?:{s.Pattern})$")).Id;
            var feeds = Feeds(c.Language, topic is null ? "" : section, c.Text("topic")); var read = await Task.WhenAll(feeds.Select(f => ReadAsync(f, ct)));
            if (read.All(r => r is null)) return new(false, c.Say("Os sites de notícias não responderam. Confira a conexão e tente de novo daqui a pouco.", "The news sites didn't respond. Check the connection and try again shortly."));
            var stories = Rss.Merge(read.OfType<IReadOnlyList<Story>>(), clock.GetUtcNow(), topic is null || section is not null ? TimeSpan.FromHours(36) : TimeSpan.FromDays(7));
            if (stories.Count == 0) return new(false, topic is null ? c.Say("Não veio nenhuma notícia recente.", "No recent news came in.") : c.Say($"Não achei notícia recente sobre {c.Text("topic")}.", $"I found no recent news about {c.Text("topic")}."));
            _all = stories; _at = clock.GetUtcNow(); _from = 0; _focus = 0;
            _title = topic is null ? c.Say("Notícias", "News") : c.Say("Notícias: ", "News: ") + (Sections.FirstOrDefault(s => s.Id == section) is { Id: not null } known ? c.Say(known.Pt, known.En) : c.Text("topic"));
            return Page(c, topic is null ? c.Say("As principais de agora. ", "Top stories right now. ") : "");
        });

        yield return new DelegateTool(new("news.next", "ler as próximas manchetes da lista", Risk.ReadOnly), c =>
        {
            if (Current.Count == 0) return Nothing(c); if (_from + Shown >= _all.Count) return new(true, c.Say("Essas eram todas.", "That was all of them."));
            _from += Shown; return Page(c, "");
        });

        yield return new DelegateTool(new("news.more", "contar mais sobre uma das notícias que você acabou de ler", Risk.ReadOnly) { Parameters = [new("which", "a posição dita, como segunda, ou o assunto da notícia") { MaxLength = 100 }] }, c =>
        {
            if (Current.Count == 0) return Nothing(c); if (Find(c.Text("which")) is not { } at) return c.Heard ? Nothing(c) : new(false, c.Say("Não sei de qual notícia você fala. Diga a posição, como a segunda.", "I'm not sure which story you mean. Say its position, like the second one."));
            var s = _all[at]; _focus = at; Offer(); var link = s.Link is null ? "" : c.Say(" Para ler inteira, diga: abre a notícia.", " To read it all, say: open the story.");
            var told = s.Text.Length == 0 ? c.Say($"{By(c, s)} mandou só a manchete: {End(s.Title)}", $"{By(c, s)} only sent the headline: {End(s.Title)}") : c.Say($"Segundo {By(c, s)}: ", $"According to {By(c, s)}: ") + End(KnowledgeTools.Sentences(s.Text, 3));
            return new(true, told + link) { Panel = new("news", s.Title, [new TextBlock(s.Text.Length > 0 ? s.Text : s.Title)]) { Source = By(c, s), Updated = Ago(c, s) } };
        });

        yield return new DelegateTool(new("news.open", "abrir no navegador uma das notícias que você acabou de ler", Risk.Reversible) { Parameters = [new("which", "a posição dita, como segunda, ou o assunto; vazio para a última comentada") { MaxLength = 100 }] }, c =>
            Current.Count == 0 ? Nothing(c) : Find(c.Text("which")) is { } at ? Open(c, _all[at]) : Nothing(c));
    }

    private ToolResult Page(ToolContext c, string opening)
    {
        var page = _all.Skip(_from).Take(Shown).ToArray(); Offer(); var names = page.Take(Spoken).SelectMany(s => s.Sources).Distinct().Take(4).ToArray();
        return new(true, opening + string.Join(" ", page.Take(Spoken).Select(s => End(s.Title))) + c.Say($" Fonte: {Join(names, " e ")}.", $" Source: {Join(names, " and ")}.") + (page.Length > Spoken ? c.Say(" As outras estão na tela.", " The others are on screen.") : ""))
        { Panel = new("news", _title, [new RowsBlock([.. page.Select((s, i) => new Row($"{i + 1}. {s.Title}", Detail: string.Join(", ", s.Sources.Take(3)) + (Ago(c, s) is { Length: > 0 } ago ? ", " + ago : "")))])]) { Updated = clock.GetLocalNow().ToString("HH:mm", Lang.Culture(c.Language)) } };
    }

    // "Abre a segunda" e "abre essa" valem também para as notícias.
    private void Offer() => choices.Offer([.. _all.Skip(_from).Take(Shown).Select(s => new Choices.Item(s.Title, x => Open(x, s)))], _focus - _from);
    private ToolResult Open(ToolContext c, Story s)
    {
        if (s.Link is not { } link) return new(false, c.Say("Essa notícia veio sem um endereço que eu possa abrir.", "That story came without an address I can open."));
        opener.OpenPage(link); return new(true, c.Say("Abrindo no navegador.", "Opening in your browser."));
    }
    private static ToolResult Nothing(ToolContext c) => new(false, c.Say("Não li nenhuma notícia agora há pouco. Diga: notícias do dia.", "I haven't read any news just now. Say: today's news.")) { AskMind = c.Heard };

    private int? Find(string? which)
    {
        var s = which is null ? "" : Regex.Replace(IntentRouter.Normalize(which), "^(?:(?:a|o|as|os|da|do|de|sobre|essa|esse|numero|noticia|materia|manchete|que|fala|the|about|story|number) ?)+|(?: ?(?:noticia|materia|manchete|story|one))+$", "").Trim(); var page = Math.Min(Shown, _all.Count - _from);
        if (s.Length == 0) return _focus; if (SpokenNumber.Ordinal(s) is { } n) return n == -1 ? _from + page - 1 : n >= 1 && n <= page ? _from + n - 1 : null;
        var asked = Rss.Words(s); if (asked.Count == 0) return null; var best = _all.Select((x, i) => (At: i, Hits: Rss.Words(x.Title + " " + x.Text) is var has ? asked.Count(a => has.Any(h => h == a || a.Length > 4 && h.StartsWith(a[..^1], StringComparison.Ordinal))) : 0)).MaxBy(x => x.Hits);
        return best.Hits * 2 >= asked.Count && best.Hits > 0 ? best.At : null;
    }

    private async Task<IReadOnlyList<Story>?> ReadAsync(Feed f, CancellationToken cancellation)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Each);
        // Um site fora do ar não estraga as notícias dos outros.
        try { return Rss.Read(await web.ReadAsync(f.Host, f.Path, limit.Token), f.Name); }
        catch (Exception e) when (!cancellation.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or XmlException) { return null; }
    }

    private static Feed[] Feeds(string language, string? section, string? topic)
    {
        var english = language == Lang.English; var region = english ? "hl=en-US&gl=US&ceid=US:en" : "hl=pt-BR&gl=BR&ceid=BR:pt-419";
        if (section is null) return [new("Google Notícias", Sites.Search, $"/rss/search?q={Uri.EscapeDataString(topic!.Trim() + " when:7d")}&{region}")];
        if (english) return [new("BBC News", Sites.Bbc, "/news" + section switch { "politica" => "/politics", "economia" => "/business", "mundo" => "/world", "tecnologia" => "/technology", "ciencia" => "/science_and_environment", "saude" => "/health", _ => "" } + "/rss.xml"), new("Google News", Sites.Search, Top("en"))];
        Feed google = new("Google Notícias", Sites.Search, Top("pt"));
        return section switch
        {
            "" => [new("G1", Sites.G1, "/rss/g1/"), new("Agência Brasil", Sites.Agencia, "/rss/ultimasnoticias/feed.xml"), new("BBC News Brasil", Sites.Bbc, "/portuguese/rss.xml"), google],
            "mundo" => [new("G1", Sites.G1, "/rss/g1/mundo/"), new("Agência Brasil", Sites.Agencia, "/rss/internacional/feed.xml"), google],
            "politica" or "economia" or "saude" => [new("G1", Sites.G1, $"/rss/g1/{section}/"), new("Agência Brasil", Sites.Agencia, $"/rss/{section}/feed.xml"), google],
            _ => [new("G1", Sites.G1, $"/rss/g1/{section}/"), google],
        };
        string Top(string _) => section switch { "politica" => Search(english ? "politics" : "política"), "economia" => Section("BUSINESS"), "mundo" => Section("WORLD"), "tecnologia" => Section("TECHNOLOGY"), "ciencia" => Section("SCIENCE"), "saude" => Section("HEALTH"), _ => $"/rss?{region}" };
        string Section(string id) => $"/rss/headlines/section/topic/{id}?{region}"; string Search(string q) => $"/rss/search?q={Uri.EscapeDataString(q + " when:1d")}&{region}";
    }

    // "Do dia", "do Brasil", "gerais": são as principais.
    private static string? Subject(string? topic) => topic is null ? null : Regex.Replace(IntentRouter.Normalize(topic), "^(?:(?:de|do|da|sobre|as|os|a|o|the|about) )+", "") is var s && Regex.IsMatch(s, "^(?:|dia|hoje|agora|brasil|gerais|geral|principais|principal|noticias?|do dia|today|general|news|top)$") ? null : s;
    private static string By(ToolContext c, Story s) => Join([.. s.Sources.Take(2).Select(n => n switch { "G1" => c.Say("o G1", "G1"), "Agência Brasil" => c.Say("a Agência Brasil", n), "BBC News Brasil" => c.Say("a BBC News Brasil", n), _ => n })], c.Say(" e ", " and "));
    private static string Join(string[] names, string and) => names.Length < 2 ? string.Concat(names) : string.Join(", ", names[..^1]) + and + names[^1];
    private static string End(string s) => s.Length > 0 && s[^1] is '.' or '!' or '?' ? s : s + ".";
    private string Ago(ToolContext c, Story s)
    {
        if (s.At is not { } at) return ""; var t = clock.GetUtcNow() - at; var m = Math.Max(1, (int)t.TotalMinutes); var h = (int)t.TotalHours; var d = (int)t.TotalDays;
        return m < 60 ? c.Say($"há {m} min", $"{m} min ago") : h < 24 ? c.Say($"há {h} h", $"{h} h ago") : c.Say($"há {d} {(d == 1 ? "dia" : "dias")}", $"{d} day{(d == 1 ? "" : "s")} ago");
    }
}
