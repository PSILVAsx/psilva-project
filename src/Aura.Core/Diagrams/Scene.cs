using System.Globalization;
using System.Text;

namespace Aura.Core.Diagrams;

/// <param name="Form">start, end, step, question, box, person, root, branch, item, activity, story, bar, critical, milestone; label e tick são só texto.</param>
public sealed record Shape(string Key, string Form, double X, double Y, double W, double H, IReadOnlyList<string> Lines, int Number = 0)
{
    [System.Text.Json.Serialization.JsonIgnore] public double Right => X + W;
    [System.Text.Json.Serialization.JsonIgnore] public double Bottom => Y + H;
    [System.Text.Json.Serialization.JsonIgnore] public double MiddleX => X + W / 2;
    [System.Text.Json.Serialization.JsonIgnore] public double MiddleY => Y + H / 2;
}
public sealed record Wire(string Key, string Path)
{
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<(double X, double Y)> Points { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public string? From { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string? To { get; init; }
    public string? Label { get; init; }
    public double LabelX { get; init; }
    public double LabelY { get; init; }
    /// <summary>start ou middle.</summary>
    public string Anchor { get; init; } = "start";
    public bool Dashed { get; init; }
    public bool Arrow { get; init; } = true;
}
/// <summary>Raia: a faixa de quem faz.</summary>
public sealed record Band(string Text, double Y, double H);

/// <summary>O diagrama com posição e tamanho. A tela, a imagem, o draw.io e o BPMN saem todos daqui.</summary>
public sealed record Scene(double W, double H, IReadOnlyList<Shape> Shapes, IReadOnlyList<Wire> Wires, IReadOnlyList<Band> Bands)
{
    public const double Font = 17, Line = 22, BandTitle = 38;

    internal static string N(double v) => Math.Round(v, 1).ToString(CultureInfo.InvariantCulture);
    internal static double Width(string s) => s.Sum(c => c is 'i' or 'l' or 'j' or 't' or 'f' or 'r' or 'I' or '.' or ',' or ' ' or '\'' ? .33 : c is 'm' or 'w' or 'M' or 'W' ? .88 : char.IsUpper(c) || char.IsDigit(c) ? .66 : .56) * Font;

    internal static string[] Wrap(string text, double width, int most)
    {
        var lines = new List<string>(); var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word; while (Width(w) > width && w.Length > 4) { if (line.Length > 0) { lines.Add(line); line = ""; } var cut = w.Length - 1; while (cut > 3 && Width(w[..cut] + "-") > width) cut--; lines.Add(w[..cut] + "-"); w = w[cut..]; }
            if (line.Length == 0) line = w; else if (Width(line + " " + w) <= width) line += " " + w; else { lines.Add(line); line = w; }
        }
        if (line.Length > 0) lines.Add(line);
        return lines.Count <= most ? [.. lines] : [.. lines.Take(most - 1), lines[most - 1].TrimEnd('-') + "…"];
    }

    /// <summary>Linha de cantos arredondados passando pelos pontos.</summary>
    internal static string Bend(IReadOnlyList<(double X, double Y)> p)
    {
        var s = new StringBuilder($"M{N(p[0].X)} {N(p[0].Y)}");
        for (var i = 1; i < p.Count - 1; i++)
        {
            double a = Far(p[i - 1], p[i]), b = Far(p[i], p[i + 1]), r = Math.Min(12, Math.Min(a, b) / 2);
            var (from, to) = (Toward(p[i], p[i - 1], r / Math.Max(a, .1)), Toward(p[i], p[i + 1], r / Math.Max(b, .1)));
            s.Append($"L{N(from.X)} {N(from.Y)}Q{N(p[i].X)} {N(p[i].Y)} {N(to.X)} {N(to.Y)}");
        }
        return s.Append($"L{N(p[^1].X)} {N(p[^1].Y)}").ToString();
        static double Far((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
        static (double X, double Y) Toward((double X, double Y) a, (double X, double Y) b, double t) => (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }

    /// <summary>Tira pontos repetidos e os que ficam no meio de uma reta.</summary>
    internal static List<(double X, double Y)> Clean(IEnumerable<(double X, double Y)> points)
    {
        var p = new List<(double X, double Y)>();
        foreach (var q in points)
        {
            if (p.Count > 0 && Math.Abs(p[^1].X - q.X) < .5 && Math.Abs(p[^1].Y - q.Y) < .5) continue;
            if (p.Count > 1 && (Math.Abs(p[^1].X - q.X) < .5 && Math.Abs(p[^2].X - q.X) < .5 || Math.Abs(p[^1].Y - q.Y) < .5 && Math.Abs(p[^2].Y - q.Y) < .5)) p[^1] = q; else p.Add(q);
        }
        return p;
    }
}
