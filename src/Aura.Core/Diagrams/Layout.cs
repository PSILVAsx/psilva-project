namespace Aura.Core.Diagrams;

/// <summary>
/// Decide onde cada coisa fica. Fluxo e estrutura andam da esquerda para a direita, em colunas; o caminho principal segue reto,
/// os desvios descem, e as voltas passam por baixo de tudo, para nenhuma linha atravessar uma caixa.
/// </summary>
public static class Layout
{
    public static Scene Of(Diagram d, string language = Lang.Portuguese) => d.Kind switch { DiagramKind.Sequence => Sequence(d), DiagramKind.Mind => Mind(d), _ => Layered(d, language) };

    private sealed class Spot
    {
        public string Key = "", Form = ""; public string[] Lines = []; public double W, H, X, Y; public int Id, Rank, Lane, Slot; public bool Bend => Form == "";
        public double Middle => Y + H / 2; public double Right => X + W;
    }
    private sealed record Way(string Key, Spot From, Spot To, string? Label, int Turn) { public bool Back; public List<Spot> Through = []; }

    private static Scene Layered(Diagram d, string language)
    {
        var flow = d.Kind == DiagramKind.Flow; string[] people = flow ? [.. d.Nodes.Select(n => n.Who).OfType<string>().Distinct()] : []; if (people.Length < 2) people = [];
        // Quem não tem responsável fica na raia do passo anterior.
        var lanes = new Dictionary<int, int>(); var last = 0; foreach (var n in d.Nodes) lanes[n.Id] = last = n.Who is { } who && Array.IndexOf(people, who) is >= 0 and var i ? i : last;

        var spots = new List<Spot>(); var ways = new List<Way>();
        foreach (var n in d.Nodes) spots.Add(Box(n, flow, lanes[n.Id]));
        Spot By(int id) => spots.First(s => s.Id == id);
        if (flow && d.Nodes.Count > 0) { var start = new Spot { Key = "start", Form = "start", W = 34, H = 34, Id = -1, Lane = lanes[1] }; spots.Insert(0, start); ways.Add(new("start-1", start, By(1), null, 0)); }
        foreach (var group in d.Links.GroupBy(l => l.From))
        {
            var turn = 0;
            foreach (var to in group.GroupBy(l => l.To))
            {
                var from = By(group.Key); var label = string.Join(", ", to.Select(l => l.Label).Where(l => !string.IsNullOrEmpty(l)).Distinct()); Spot target;
                if (to.Key == 0) { target = new Spot { Key = $"end{group.Key}", Form = "end", W = 34, H = 34, Id = -2, Lane = from.Lane }; spots.Add(target); } else target = By(to.Key);
                ways.Add(new($"{from.Key}-{target.Key}", from, target, label.Length > 0 ? label : null, turn++));
            }
        }
        if (spots.Count == 0) return new(10, 10, [], [], []);
        Loops(spots, ways); Rank(spots, ways);

        // Uma ligação que pula colunas ganha um ponto de passagem em cada uma, para reservar o caminho.
        foreach (var w in ways.Where(w => !w.Back))
            for (var r = w.From.Rank + 1; r < w.To.Rank; r++) { var bend = new Spot { Key = $"{w.Key}@{r}", H = 26, Rank = r, Lane = w.From.Lane }; w.Through.Add(bend); }
        List<Spot> all = [.. spots, .. ways.SelectMany(w => w.Through)]; var hops = ways.Where(w => !w.Back).SelectMany(Hops).ToList(); var ranks = all.Max(s => s.Rank) + 1;

        // Linhas: cada um tenta ficar na altura de quem vem antes; o segundo caminho de uma decisão desce um andar.
        for (var r = 0; r < ranks; r++)
            foreach (var lane in all.Where(s => s.Rank == r).GroupBy(s => s.Lane))
            {
                double Wish(Spot s) => hops.Where(h => h.To == s && h.From.Lane == s.Lane).Select(h => (double)h.From.Slot + (h.First ? h.Way.Turn : 0)).DefaultIfEmpty(0).Min();
                var next = 0; foreach (var s in lane.OrderBy(Wish).ThenBy(s => s.Bend).ThenBy(s => s.Id < 0 ? int.MaxValue : s.Id)) { s.Slot = Math.Max(next, (int)Wish(s)); next = s.Slot + 1; }
            }

        var bands = new List<Band>(); var y = 0d; var left = people.Length > 0 ? Scene.BandTitle + 20 : 0;
        foreach (var lane in all.GroupBy(s => s.Lane).OrderBy(g => g.Key))
        {
            // A raia nunca é mais baixa que o nome escrito nela.
            var top = y; var spare = people.Length == 0 ? 0 : Math.Max(0, Scene.Width(people[lane.Key]) + 24 - (Enumerable.Range(0, lane.Max(s => s.Slot) + 1).Sum(k => lane.Where(s => s.Slot == k).Select(s => s.H).DefaultIfEmpty(26).Max() + 34) - 2));
            if (people.Length > 0) y += 16 + spare / 2;
            for (var slot = 0; slot <= lane.Max(s => s.Slot); slot++)
            {
                var tall = lane.Where(s => s.Slot == slot).Select(s => s.H).DefaultIfEmpty(26).Max();
                foreach (var s in lane.Where(s => s.Slot == slot)) s.Y = y + (tall - s.H) / 2;
                y += tall + 34;
            }
            y -= 34; if (people.Length > 0) { y += 16 + spare / 2; bands.Add(new(people[lane.Key], top, y - top)); } else y += 34;
        }
        var floor = people.Length > 0 ? y : y - 34;

        // Vãos entre colunas: uma faixa para as subidas e descidas, outra para o texto da ligação.
        var tracks = new List<object>[ranks + 1]; for (var i = 0; i <= ranks; i++) tracks[i] = [];
        int Track(int gap, object owner) { if (!tracks[gap].Contains(owner)) tracks[gap].Add(owner); return tracks[gap].IndexOf(owner); }
        var words = new double[ranks + 1];
        foreach (var h in hops)
        {
            if (h.First && h.Way.Label is { } l) words[h.To.Rank] = Math.Max(words[h.To.Rank], Scene.Width(l) * .86 + 14);
            if (Math.Abs(h.From.Middle - h.To.Middle) > 1 && !Drops(h, all)) Track(h.To.Rank, h.From);
        }
        foreach (var w in ways.Where(w => w.Back)) { if (!Falls(w, all)) Track(w.From.Rank + 1, w.From); Track(w.To.Rank, w); }
        var x = left; var gapAt = new double[ranks + 1];
        for (var r = 0; r <= ranks; r++)
        {
            gapAt[r] = x; if (r > 0 || tracks[0].Count > 0) x += 40 + Math.Max(0, tracks[r].Count - 1) * 13 + words[r]; if (r == ranks) break;
            var wide = all.Where(s => s.Rank == r).Max(s => s.W); foreach (var s in all.Where(s => s.Rank == r)) s.X = x + (wide - s.W) / 2; x += wide;
        }
        double At(int gap, object owner) => gapAt[gap] + 18 + tracks[gap].IndexOf(owner) * 13;

        var wires = new List<Wire>(); var under = 0;
        foreach (var w in ways)
        {
            var p = new List<(double X, double Y)>(); (double X, double Y) label = default; var anchor = "start";
            if (w.Back)
            {
                var low = floor + 20 + under++ * 18;
                if (Falls(w, all)) { p.Add((w.From.X + w.From.W / 2, w.From.Y + w.From.H)); label = (p[0].X + 9, p[0].Y + 18); }
                else { var t = At(w.From.Rank + 1, w.From); p.Add((w.From.Right, w.From.Middle)); p.Add((t, w.From.Middle)); label = (t + 8, Math.Max(w.From.Middle + 24, w.From.Y + w.From.H + 10)); p.Add((t, low)); }
                if (p.Count == 1) p.Add((p[0].X, low));
                var back = At(w.To.Rank, w); p.Add((back, low)); p.Add((back, w.To.Middle)); p.Add((w.To.X, w.To.Middle));
            }
            else foreach (var h in Hops(w))
            {
                var (a, b) = (h.From, h.To);
                if (h.First && Drops(h, all)) { var down = b.Middle > a.Middle; p.Add((a.X + a.W / 2, down ? a.Y + a.H : a.Y)); p.Add((a.X + a.W / 2, b.Middle)); label = (a.X + a.W / 2 + 9, down ? a.Y + a.H + 18 : a.Y - 9); }
                else
                {
                    p.Add((a.Right, a.Middle)); var straight = Math.Abs(a.Middle - b.Middle) <= 1;
                    if (!straight) { var t = At(b.Rank, a); p.Add((t, a.Middle)); p.Add((t, b.Middle)); if (h.First) label = (gapAt[b.Rank] + 18 + tracks[b.Rank].Count * 13, b.Middle - 8); }
                    else if (h.First) label = (a.Right + 8, a.Middle - 8);
                }
                p.Add((b.X, b.Middle));
            }
            var points = Scene.Clean(p);
            wires.Add(new(w.Key, Scene.Bend(points)) { Points = points, From = w.From.Key, To = w.To.Key, Label = w.Label, LabelX = label.X, LabelY = label.Y, Anchor = anchor });
        }
        var bottom = under > 0 ? floor + 20 + under * 18 : floor;
        return new(x, bottom, [.. spots.Select(s => new Shape(s.Key, s.Form, s.X, s.Y, s.W, s.H, s.Lines, flow && s.Id > 0 ? s.Id : 0))], wires, bands);
    }

    private sealed record Hop(Way Way, Spot From, Spot To, bool First);
    private static IEnumerable<Hop> Hops(Way w) { var from = w.From; var first = true; foreach (var s in w.Through.Append(w.To)) { yield return new(w, from, s, first); from = s; first = false; } }

    // O segundo caminho de uma decisão sai por baixo (ou por cima) do losango, se não houver nada na coluna até lá.
    private static bool Drops(Hop h, List<Spot> all) => h.First && h.Way.Turn > 0 && h.From.Form == "question" && Math.Abs(h.From.Middle - h.To.Middle) > h.From.H / 2 && Free(h.From, h.To.Middle, all);
    private static bool Falls(Way w, List<Spot> all) => w.From.Form == "question" && w.Turn > 0 && Free(w.From, double.MaxValue, all);
    private static bool Free(Spot from, double until, List<Spot> all) => !all.Any(s => s != from && s.Rank == from.Rank && (until > from.Middle ? s.Y + s.H > from.Middle && s.Y - 8 < until && s.Middle > from.Middle : s.Y < from.Middle && s.Y + s.H + 8 > until && s.Middle < from.Middle));

    private static Spot Box(Node n, bool flow, int lane)
    {
        if (n.Question) { var asks = Scene.Wrap(n.Text, 122, 4); return new() { Key = $"n{n.Id}", Form = "question", Lines = asks, W = 200, H = Math.Max(92, asks.Length * 50 + 6), Id = n.Id, Lane = lane }; }
        var lines = Scene.Wrap(n.Text, 146, 4); return new() { Key = $"n{n.Id}", Form = flow ? "step" : "box", Lines = lines, W = 172, H = Math.Max(58, lines.Length * Scene.Line + 26), Id = n.Id, Lane = lane };
    }

    private static void Loops(List<Spot> spots, List<Way> ways)
    {
        var state = new Dictionary<Spot, int>();
        void Visit(Spot s)
        {
            state[s] = 1;
            foreach (var w in ways.Where(w => w.From == s)) { var seen = state.GetValueOrDefault(w.To); if (seen == 1) w.Back = true; else if (seen == 0) Visit(w.To); }
            state[s] = 2;
        }
        // Começa por quem não recebe ligação; o resto, na ordem.
        foreach (var s in spots.OrderBy(s => ways.Any(w => w.To == s))) if (!state.ContainsKey(s)) Visit(s);
    }

    private static void Rank(List<Spot> spots, List<Way> ways)
    {
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var w in ways.Where(w => !w.Back && w.To.Rank < w.From.Rank + 1)) { w.To.Rank = w.From.Rank + 1; changed = true; }
        }
    }

    private static Scene Sequence(Diagram d)
    {
        const double head = 58, row = 58; double[] at = new double[d.Nodes.Count]; string Words(int i) => $"{i + 1}. {d.Links[i].Label}";
        // A distância entre duas partes vizinhas precisa caber o maior texto trocado entre elas.
        for (var i = 1; i < at.Length; i++)
            at[i] = at[i - 1] + Math.Clamp(d.Links.Select((l, k) => (Low: Math.Min(l.From, l.To), High: Math.Max(l.From, l.To), Wide: Scene.Width(Words(k)) * .9)).Where(l => l.Low <= i && l.High > i).Select(l => l.Wide / (l.High - l.Low) + 40).DefaultIfEmpty(0).Max(), 210, 420);
        var tall = head + 34 + d.Links.Count * row; var half = 86d; var shapes = new List<Shape>(); var wires = new List<Wire>(); var right = at.Length == 0 ? 10 : at[^1] + 2 * half;
        for (var i = 0; i < at.Length; i++)
        {
            shapes.Add(new($"n{i + 1}", "person", at[i], 0, 2 * half, head, Scene.Wrap(d.Nodes[i].Text, 150, 2)));
            wires.Add(Straight($"life{i + 1}", (at[i] + half, head), (at[i] + half, tall)) with { Dashed = true, Arrow = false });
        }
        for (var i = 0; i < d.Links.Count; i++)
        {
            var l = d.Links[i]; double a = at[l.From - 1] + half, b = at[l.To - 1] + half, y = head + 44 + i * row;
            if (l.From == l.To)
            {
                (double, double)[] loop = [(a, y - 8), (a + 40, y - 8), (a + 40, y + 16), (a + 3, y + 16)]; right = Math.Max(right, a + 60 + Scene.Width(Words(i)));
                wires.Add(new($"m{i + 1}", Scene.Bend(loop)) { Points = loop, Label = Words(i), LabelX = a + 50, LabelY = y + 9 }); continue;
            }
            wires.Add(Straight($"m{i + 1}", (a, y), (b, y)) with { Dashed = l.Reply, Label = Words(i), LabelX = (a + b) / 2, LabelY = y - 9, Anchor = "middle" });
        }
        return new(right, tall, shapes, wires, []);
    }
    private static Wire Straight(string key, (double X, double Y) a, (double X, double Y) b) => new(key, $"M{Scene.N(a.X)} {Scene.N(a.Y)}L{Scene.N(b.X)} {Scene.N(b.Y)}") { Points = [a, b] };

    private static Scene Mind(Diagram d)
    {
        const double gap = 14, between = 26; var branches = d.Nodes.Where(n => n.Parent == 0).Select(b => (Node: b, Box: Pill(b, 170), Items: d.Nodes.Where(n => n.Parent == b.Id).Select(n => Pill(n, 230)).ToArray())).ToArray();
        double Tall(int i) => Math.Max(branches[i].Box.H, branches[i].Items.Sum(p => p.H) + Math.Max(0, branches[i].Items.Length - 1) * gap); var total = branches.Select((_, i) => Tall(i) + between).Sum();
        // Metade para cada lado, pela altura; a leitura começa à direita, em cima.
        var right = new List<int>(); var sum = 0d; for (var i = 0; i < branches.Length; i++) { if (right.Count == 0 || sum + Tall(i) / 2 <= total / 2) { right.Add(i); sum += Tall(i) + between; } else break; }
        int[] left = [.. Enumerable.Range(right.Count, branches.Length - right.Count)]; double Side(IReadOnlyCollection<int> s) => s.Sum(i => Tall(i) + between) - between; var high = Math.Max(Math.Max(right.Count > 0 ? Side(right) : 0, left.Length > 0 ? Side(left) : 0), 70);
        var center = Scene.Wrap(d.Title, 180, 3); double rw = 220, rh = center.Length * Scene.Line + 40; List<Shape> shapes = [new("root", "root", -rw / 2, (high - rh) / 2, rw, rh, center)]; var wires = new List<Wire>();
        Lay(right, 1); Lay(left, -1);
        var min = shapes.Min(s => s.X); var top = Math.Min(0, shapes.Min(s => s.Y)); var moved = shapes.Select(s => s with { X = s.X - min, Y = s.Y - top }).ToArray(); var by = moved.ToDictionary(s => s.Key);
        return new(moved.Max(s => s.Right), moved.Max(s => s.Bottom), moved, [.. wires.Select(w => Curve(w, by[w.From!], by[w.To!]))], []);

        void Lay(IReadOnlyList<int> side, int way)
        {
            if (side.Count == 0) return; var y = (high - Side(side)) / 2;
            foreach (var i in side)
            {
                var (_, box, items) = branches[i]; var tall = Tall(i); var x = way * (rw / 2 + 74); Shape Put(Shape s, double from, double at) => s with { X = way > 0 ? from : from - s.W, Y = at };
                shapes.Add(Put(box, x, y + (tall - box.H) / 2) with { Form = "branch" }); wires.Add(new($"root-{box.Key}", "") { From = "root", To = box.Key });
                var at = y + (tall - items.Sum(p => p.H) - Math.Max(0, items.Length - 1) * gap) / 2;
                foreach (var item in items) { shapes.Add(Put(item, x + way * (box.W + 52), at)); wires.Add(new($"{box.Key}-{item.Key}", "") { From = box.Key, To = item.Key }); at += item.H + gap; }
                y += tall + between;
            }
        }
        static Shape Pill(Node n, double width) { var lines = Scene.Wrap(n.Text, width, 3); return new($"n{n.Id}", "item", 0, 0, lines.Max(Scene.Width) + 34, lines.Length * Scene.Line + 16, lines); }
        static Wire Curve(Wire w, Shape a, Shape b)
        {
            var toRight = b.MiddleX > a.MiddleX; (double X, double Y) p = (toRight ? a.Right : a.X, a.MiddleY), q = (toRight ? b.X : b.Right, b.MiddleY); var m = (p.X + q.X) / 2;
            return w with { Path = $"M{Scene.N(p.X)} {Scene.N(p.Y)}C{Scene.N(m)} {Scene.N(p.Y)} {Scene.N(m)} {Scene.N(q.Y)} {Scene.N(q.X)} {Scene.N(q.Y)}", Points = [p, q], Arrow = false };
        }
    }
}
