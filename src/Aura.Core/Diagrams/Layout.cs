namespace Aura.Core.Diagrams;

/// <summary>
/// Decide onde cada coisa fica. Fluxo e estrutura andam da esquerda para a direita, em colunas; o caminho principal segue reto,
/// os desvios descem, e as voltas passam por baixo de tudo, para nenhuma linha atravessar uma caixa.
/// </summary>
public static class Layout
{
    public static Scene Of(Diagram d, string language = Lang.Portuguese) => d.Kind switch { DiagramKind.Sequence => Sequence(d), DiagramKind.Mind => Mind(d), DiagramKind.Stories => Stories(d), DiagramKind.Schedule => Gantt(d, language), _ => Layered(d, language) };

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

    private static Scene Stories(Diagram d)
    {
        const double wide = 196, gap = 18, left = Scene.BandTitle + 18; var shapes = new List<Shape>(); var bands = new List<Band>();
        var columns = d.Nodes.Where(n => n.Parent == 0).Select((n, i) => (Node: n, X: left + i * (wide + gap), Lines: Scene.Wrap(n.Text, wide - 30, 3))).ToArray(); var width = left + columns.Length * (wide + gap);
        var head = columns.Select(c => c.Lines.Length).DefaultIfEmpty(1).Max() * Scene.Line + 26; foreach (var c in columns) shapes.Add(new($"n{c.Node.Id}", "activity", c.X, 0, wide, head, c.Lines, c.Node.Id));
        var y = head + 20;
        foreach (var release in d.Releases)
        {
            var top = y; var low = y + 14;
            foreach (var c in columns)
            {
                var at = top + 14; foreach (var s in d.Nodes.Where(n => n.Parent == c.Node.Id && n.Who == release)) { var lines = Scene.Wrap(s.Text, wide - 34, 4); var tall = lines.Length * Scene.Line + 20; shapes.Add(new($"n{s.Id}", "story", c.X, at, wide, tall, lines, s.Id)); at += tall + 14; }
                low = Math.Max(low, at);
            }
            y = Math.Max(low, top + Scene.Width(release) + 30); bands.Add(new(release, top, y - top)); y += 8;
        }
        return new(width, y, shapes, [], bands);
    }

    private static Scene Gantt(Diagram d, string language)
    {
        var plan = Schedule.Of(d); if (plan.Count == 0) return new(10, 10, [], [], []); const double names = 300, row = 46, bar = 30, top = 40, chart = 1080;
        DateOnly from = plan.Min(p => p.From), to = plan.Max(p => p.To); var days = to.DayNumber - from.DayNumber + 1; var one = Math.Clamp(chart / days, 2, 46); double X(DateOnly day) => names + (day.DayNumber - from.DayNumber) * one;
        var shapes = new List<Shape>(); var wires = new List<Wire>(); var tall = top + plan.Count * row;
        // Uma marca por semana ou por mês, conforme o espaço; sempre com lugar para a data.
        var last = double.MinValue; for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day != from && !(one * 7 < 58 ? day.Day == 1 : day.DayOfWeek == DayOfWeek.Monday) || X(day) - last < 58) continue; last = X(day); var name = $"d{day:yyyyMMdd}";
            shapes.Add(new(name, "tick", last - 28, 0, 56, 24, [day.ToString(language == Lang.English ? "MMM d" : "dd/MM", System.Globalization.CultureInfo.InvariantCulture)])); wires.Add(Straight("g" + name, (last, 26), (last, tall)) with { Dashed = true, Arrow = false });
        }
        var right = 0d;
        for (var i = 0; i < plan.Count; i++)
        {
            var (task, a, b, critical) = plan[i]; var y = top + i * row + (row - bar) / 2; var lines = Scene.Wrap(task.Text, names - 60, 1); if (lines.Length == 0) lines = [task.Text];
            shapes.Add(new($"t{task.Id}", "label", 0, y, names - 20, bar, lines, task.Id)); var x = X(a); var w = Math.Max(8, (b.DayNumber - a.DayNumber + 1) * one);
            shapes.Add(task.Days == 0 ? new($"n{task.Id}", "milestone", x + one - 13, y + 2, 26, 26, []) : new($"n{task.Id}", critical ? "critical" : "bar", x, y, w, bar, []));
            var end = task.Days == 0 ? x + one + 13 : x + w; var about = task.Days == 0 ? b.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture) : Lang.Pick(language, $"{task.Days} {(task.Days == 1 ? "dia" : "dias")}", $"{task.Days} {(task.Days == 1 ? "day" : "days")}") + (task.Who is { } who ? $", {who}" : "");
            shapes.Add(new($"w{task.Id}", "label", end + 10, y, Scene.Width(about) + 14, bar, [about])); right = Math.Max(right, end + 24 + Scene.Width(about));
        }
        var by = shapes.ToDictionary(s => s.Key);
        foreach (var l in d.Links)
        {
            Shape a = by[$"n{l.From}"], b = by[$"n{l.To}"]; var down = b.MiddleY > a.MiddleY; var x = a.Form == "milestone" ? a.MiddleX : a.Right - Math.Min(7, a.W / 2); 
            // Quem começa logo depois recebe a seta de lado; um marco no mesmo dia, por cima (ou por baixo).
            var into = b.Form == "milestone" && x > b.X - 2; if (into) x = b.MiddleX - 4; else x = Math.Min(x, Math.Max(a.X, b.X - 10));
            var points = into ? Scene.Clean([(x, down ? a.Bottom : a.Y), (x, down ? b.Y + 4 : b.Bottom - 4)]) : Scene.Clean([(x, down ? a.Bottom : a.Y), (x, b.MiddleY), (b.X, b.MiddleY)]); wires.Add(new($"n{l.From}-n{l.To}", Scene.Bend(points)) { Points = points, From = a.Key, To = b.Key });
        }
        return new(Math.Max(right, names + days * one), tall, shapes, wires, []);
    }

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
