using System.Text.RegularExpressions;
using Aura.Core.Intents;
using Aura.Core.Storage;

namespace Aura.Core.Diagrams;

public static class DiagramKind
{
    /// <summary>Processo com passos e decisões; quem faz vira raia. Conversa entre partes. Ideias em volta de um tema. Partes ligadas entre si.</summary>
    public const string Flow = "flow", Sequence = "sequence", Mind = "mind", Structure = "structure";
    /// <summary>Atividades em colunas e entregas em faixas. Tarefas com duração e dependência.</summary>
    public const string Stories = "stories", Schedule = "schedule";
    public static readonly string[] All = [Flow, Sequence, Mind, Structure, Stories, Schedule];
    public static string Name(string kind, string language) => kind switch
    {
        Sequence => Lang.Pick(language, "diagrama de sequência", "sequence diagram"), Mind => Lang.Pick(language, "mapa mental", "mind map"),
        Stories => Lang.Pick(language, "mapa de histórias", "story map"), Schedule => Lang.Pick(language, "cronograma", "schedule"),
        Structure => Lang.Pick(language, "diagrama", "diagram"), _ => Lang.Pick(language, "fluxo", "flow"),
    };
}

/// <param name="Id">Sempre a posição na lista, a partir de 1: é o número que aparece na tela e que a pessoa diz.</param>
/// <param name="Who">Quem faz. No mapa de histórias, a entrega em que a história sai.</param>
/// <param name="Parent">No mapa mental, 0 é ligado ao centro. No de histórias, 0 é uma atividade.</param>
/// <param name="Days">No cronograma, dias úteis; 0 é um marco.</param>
public sealed record Node(int Id, string Text, string? Who = null, bool Question = false, int Parent = 0, int Days = 0);
/// <param name="To">No fluxo, 0 é o fim do processo. No cronograma, a tarefa que espera <paramref name="From"/> acabar.</param>
public sealed record Link(int From, int To, string? Label = null, bool Reply = false);

/// <summary>
/// Um diagrama como dado, sem posição nem cor. No diagrama de sequência os nós são as partes e as ligações são as mensagens, em ordem.
/// Toda mudança devolve um diagrama novo; o anterior serve para desfazer.
/// </summary>
public sealed record Diagram(string Kind, string Title, IReadOnlyList<Node> Nodes, IReadOnlyList<Link> Links)
{
    public const int Most = 40, Letters = 90, MostReleases = 4;
    public static string Release(int n, string language) => n == 1 ? "MVP" : Lang.Pick(language, $"Entrega {n}", $"Release {n}");
    /// <summary>Quando o cronograma começa.</summary>
    public DateOnly? Start { get; init; }
    /// <summary>As entregas do mapa de histórias, da primeira para a última.</summary>
    public IReadOnlyList<string> Releases { get; init; } = [];

    /// <summary>Quantas coisas a pessoa pode apontar pelo número.</summary>
    public int Steps => Kind == DiagramKind.Sequence ? Links.Count : Nodes.Count;
    private string TextAt(int step) => Kind == DiagramKind.Sequence ? Links[step - 1].Label ?? "" : Nodes[step - 1].Text;

    /// <summary>"3", "três", "o último" ou parte do texto. Nulo se não achar ou se servir para mais de um.</summary>
    public int? Find(string said)
    {
        var s = IntentRouter.Normalize(said); foreach (var lead in new[] { "o ", "a ", "the ", "passo ", "etapa ", "tarefa ", "historia ", "atividade ", "task ", "story ", "step ", "numero ", "number " }) if (s.StartsWith(lead, StringComparison.Ordinal)) s = s[lead.Length..];
        if (s.Length == 0 || Steps == 0) return null;
        if (s is "ultimo" or "ultima" or "last") return Steps;
        if (!s.Contains(' ') && SpokenNumber.In(s) is { } n) return n >= 1 && n <= Steps ? n : null;
        int[] all = [.. Enumerable.Range(1, Steps)]; int[] same = [.. all.Where(i => IntentRouter.Normalize(TextAt(i)) == s)]; if (same.Length == 1) return same[0];
        int[] close = [.. all.Where(i => MemorySearch.Holds(TextAt(i), said))]; return close.Length == 1 ? close[0] : null;
    }

    /// <summary>"Coloca aprovação antes do envio". Nulo quando a mudança tem mais de um jeito de ser feita: aí quem decide é o cérebro.</summary>
    public Diagram? Insert(string text, string beside, bool before)
    {
        if (Kind != DiagramKind.Flow || Nodes.Count >= Most || Trim(text) is not { Length: > 0 } clean || Find(beside) is not { } at) return null;
        var near = Nodes[at - 1]; if (!before && near.Question) return null;            // depois do sim ou depois do não?
        const int fresh = -1; var added = new Node(fresh, clean, near.Who, clean.EndsWith('?'));
        if (added.Question) return null;                                                   // uma decisão precisa de dois caminhos
        var links = before
            ? Links.Select(l => l.To == at ? l with { To = fresh } : l).Append(new(fresh, at))
            : Links.Select(l => l.From == at ? l with { From = fresh } : l).Append(new(at, fresh));
        var nodes = Nodes.ToList(); nodes.Insert(before ? at - 1 : at, added); return Renumber(nodes, links);
    }

    public Diagram? Remove(string which)
    {
        if (Find(which) is not { } at || Steps < 2) return null;
        if (Kind == DiagramKind.Sequence) return Used(Links.Where((_, i) => i != at - 1));
        if (Kind is DiagramKind.Mind or DiagramKind.Stories) return Renumber(Nodes.Where(n => n.Id != at && n.Parent != at), []);
        if (Kind == DiagramKind.Structure) return Renumber(Nodes.Where(n => n.Id != at), Links.Where(l => l.From != at && l.To != at));
        // Quem esperava a tarefa que saiu passa a esperar o que ela esperava.
        if (Kind == DiagramKind.Schedule) return Renumber(Nodes.Where(n => n.Id != at), Links.Where(l => l.From != at && l.To != at).Concat(from a in Links where a.To == at from b in Links where b.From == at select new Link(a.From, b.To)).Distinct());
        Link[] outgoing = [.. Links.Where(l => l.From == at)]; if (outgoing.Length > 1) return null;    // tirar uma decisão muda os dois caminhos
        var next = outgoing.Length == 1 ? outgoing[0].To : 0;
        return Renumber(Nodes.Where(n => n.Id != at), Links.Where(l => l.From != at).Select(l => l.To == at ? l with { To = next } : l).Where(l => l.From != l.To));
    }

    public Diagram? Rename(string which, string text)
    {
        if (Find(which) is not { } at || Trim(text) is not { Length: > 0 } clean) return null;
        return Kind == DiagramKind.Sequence ? this with { Links = [.. Links.Select((l, i) => i == at - 1 ? l with { Label = clean } : l)] } : this with { Nodes = [.. Nodes.Select(n => n.Id == at ? n with { Text = clean } : n)] };
    }

    /// <summary>"A tarefa dois leva uma semana."</summary>
    public Diagram? Last(string which, string howLong)
    {
        var s = IntentRouter.Normalize(howLong); if (Kind != DiagramKind.Schedule || Find(which) is not { } at || SpokenNumber.In(s) is not { } n) return null;
        var days = n * (s.Contains("seman", StringComparison.Ordinal) || s.Contains("week", StringComparison.Ordinal) ? 5 : 1); return days is >= 0 and <= Schedule.MostDays ? this with { Nodes = [.. Nodes.Select(t => t.Id == at ? t with { Days = days } : t)] } : null;
    }

    /// <summary>"Passa a história cinco para a segunda entrega", ou pelo nome dela.</summary>
    public Diagram? Move(string which, string release, string language = "pt")
    {
        if (Kind != DiagramKind.Stories || Find(which) is not { } at || Nodes[at - 1].Parent == 0) return null; var s = IntentRouter.Normalize(release);
        var names = Releases.Where(r => IntentRouter.Normalize(r) == s).ToArray(); if (names.Length == 0) names = [.. Releases.Where(r => MemorySearch.Holds(r, release))];
        if (names.Length == 0 && Regex.Match(s, @"^(?:a |the )?(?<n>\w+)(?: (?:entrega|versao|release|fase))?$|^(?:entrega|versao|release|fase) (?<n>\w+)$") is { Success: true } m && SpokenNumber.In(m.Groups["n"].Value) is { } n)
        {
            // "Para a terceira entrega" quando só há duas: nasce a terceira.
            if (n == Releases.Count + 1 && n <= MostReleases && Release(n, language) is var born && !Releases.Contains(born)) return (this with { Releases = [.. Releases, born] }).Move(which, born, language);
            names = n == -1 ? [Releases[^1]] : n >= 1 && n <= Releases.Count ? [Releases[n - 1]] : [];
        }
        return names.Length == 1 ? this with { Nodes = [.. Nodes.Select(x => x.Id == at ? x with { Who = names[0] } : x)] } : null;
    }

    /// <summary>Histórias novas, sem tirar nenhuma das que já existem.</summary>
    public Diagram Grow(IEnumerable<(string Activity, string Story, int Release)> more, string language)
    {
        var d = this;
        foreach (var (activity, story, release) in more)
        {
            var s = IntentRouter.Normalize(story); if (d.Nodes.Count >= Most - 1 || s.Length == 0) continue;
            var names = d.Releases.ToList(); while (names.Count < Math.Clamp(release, 1, MostReleases)) names.Add(Release(names.Count + 1, language)); var name = names[Math.Clamp(release, 1, MostReleases) - 1];
            // Já existe: o pedido só pode ser para mudar de entrega.
            if (d.Nodes.FirstOrDefault(n => IntentRouter.Normalize(n.Text) == s) is { } same) { if (same.Parent > 0 && same.Who != name) d = d with { Releases = names, Nodes = [.. d.Nodes.Select(n => n == same ? n with { Who = name } : n)] }; continue; }
            var nodes = d.Nodes.ToList(); var into = nodes.FirstOrDefault(n => n.Parent == 0 && IntentRouter.Normalize(n.Text) == IntentRouter.Normalize(activity));
            if (into is null) { if (activity.Length == 0) continue; into = new(nodes.Count + 1, activity); nodes.Add(into); }
            nodes.Insert(nodes.FindLastIndex(n => n.Id == into.Id || n.Parent == into.Id) + 1, new(-1, story, name, Parent: into.Id));
            d = (d with { Releases = names }).Renumber(nodes, []);
        }
        return d;
    }

    /// <summary>No cronograma, o que a pessoa disse vale mais que o que o modelo entendeu: "A em paralelo com B" começa junto com B, e responsável que ela não citou sai.</summary>
    public Diagram Heed(string said, Diagram? before)
    {
        if (Kind != DiagramKind.Schedule) return this; var s = IntentRouter.Normalize(said); var d = this;
        // "Transforma isso em cronograma" fala de nomes ditos antes, que não estão nesta frase.
        if (!Regex.IsMatch(s, @"\b(?:isso|this|that)\b")) d = d with { Nodes = [.. d.Nodes.Select(n => n.Who is null || MemorySearch.Holds(said, n.Who) || before?.Nodes.Any(o => o.Who == n.Who) == true ? n : n with { Who = null })] };
        foreach (Match m in Regex.Matches(s, @"(?: em paralelo (?:com|a|ao)| ao mesmo tempo (?:que|da|do)| junto com| in parallel with) "))
        {
            // As palavras coladas na expressão, da mais perto para a mais longe.
            int? Near(string[] words, bool end) { for (var k = 1; k <= Math.Min(4, words.Length); k++) { var part = string.Join(' ', end ? words[^k..] : words[..k]); if (part.Length > 3 && SpokenNumber.In(part) is null && d.Find(part) is { } at) return at; } return null; }
            if (Near(s[..m.Index].Split(' '), true) is not { } a || Near(s[(m.Index + m.Length)..].Split(' '), false) is not { } b || a == b) continue;
            bool Leads(int from, int to) => from == to || d.Links.Any(l => l.From == from && Leads(l.To, to));
            if (Leads(a, b)) (a, b) = (b, a);                                              // quem esperava passa a começar com o outro
            int[] waits = [.. d.Links.Where(l => l.To == b).Select(l => l.From)]; d = d with { Links = [.. d.Links.Where(l => l.To != a)] };
            foreach (var w in waits) if (!Leads(a, w)) d = d with { Links = [.. d.Links, new(w, a)] };
        }
        return d;
    }

    // Sai junto a parte que não conversa mais com ninguém.
    private Diagram Used(IEnumerable<Link> links) { Link[] kept = [.. links]; return Renumber(Nodes.Where(n => kept.Any(l => l.From == n.Id || l.To == n.Id)), kept); }

    private Diagram Renumber(IEnumerable<Node> nodes, IEnumerable<Link> links)
    {
        Node[] kept = [.. nodes]; var ids = kept.Select((n, i) => (n.Id, New: i + 1)).ToDictionary(p => p.Id, p => p.New); ids[0] = 0;
        return this with { Nodes = [.. kept.Select(n => n with { Id = ids[n.Id], Parent = ids.GetValueOrDefault(n.Parent) })], Links = [.. links.Where(l => ids.ContainsKey(l.From) && ids.ContainsKey(l.To)).Select(l => l with { From = ids[l.From], To = ids[l.To] })] };
    }

    /// <summary>Uma linha, sem sobras, com a primeira letra maiúscula e tamanho que caiba em uma caixa.</summary>
    public static string Trim(string? text)
    {
        var s = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('.', ',', ';', ' ');
        if (s.Length > Letters) s = s[..Letters].TrimEnd() + "…";
        return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    }
}
