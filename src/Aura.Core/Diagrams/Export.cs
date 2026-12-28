using System.Text;
using System.Xml.Linq;

namespace Aura.Core.Diagrams;

/// <summary>Arquivos abertos, editáveis em outras ferramentas. O texto das caixas é sempre dado: passa pelo escritor de XML ou pelo escape do Mermaid.</summary>
public static class Export
{
    public const string DrawIo = "drawio", Image = "svg", Mermaid = "mermaid", Bpmn = "bpmn", Sheet = "csv";
    public static readonly string[] All = [DrawIo, Image, Mermaid, Bpmn, Sheet];
    /// <summary>BPMN só descreve processo; planilha só faz sentido para o que é lista.</summary>
    public static bool Fits(Diagram d, string format) => format switch { Bpmn => d.Kind == DiagramKind.Flow, Sheet => d.Kind is DiagramKind.Stories or DiagramKind.Schedule, _ => true };
    public static string Extension(string format) => format == Mermaid ? "mmd" : format;

    public static string Write(Diagram d, string format, string language) => format switch
    {
        DrawIo => ToDrawIo(d, Layout.Of(d, language)), Image => ToSvg(d, Layout.Of(d, language)), Bpmn => ToBpmn(d, Layout.Of(d, language)), Mermaid => ToMermaid(d, language), Sheet => ToSheet(d, language), _ => throw new ArgumentException("Formato desconhecido.", nameof(format)),
    };

    private static string N(double v) => Scene.N(v);
    private static string Text(XElement root) => new XDeclaration("1.0", "UTF-8", null) + "\n" + root;

    // Fundo claro: a imagem costuma ir para documento, slide ou conversa.
    private static string ToSvg(Diagram d, Scene s)
    {
        XNamespace ns = "http://www.w3.org/2000/svg"; const double pad = 28, title = 46;
        XElement E(string name, params object?[] parts) => new(ns + name, parts); XAttribute A(string name, object v) => new(name, v is double x ? N(x) : v);
        XElement Words(IReadOnlyList<string> lines, double x, double y, string color, string weight = "400") => E("text", A("text-anchor", "middle"), A("fill", color), A("font-weight", weight),
            lines.Select((l, i) => E("tspan", A("x", x), A("y", y + (i - (lines.Count - 1) / 2d) * Scene.Line + 6), l)));
        var body = E("g", A("transform", $"translate({N(pad)} {N(pad + title)})"));
        foreach (var b in s.Bands) body.Add(E("rect", A("x", 0d), A("y", b.Y), A("width", s.W), A("height", b.H), A("fill", "#f5f8fd"), A("stroke", "#c3d0e4")), E("rect", A("x", 0d), A("y", b.Y), A("width", Scene.BandTitle), A("height", b.H), A("fill", "#dfe9f8"), A("stroke", "#c3d0e4")),
            E("text", A("text-anchor", "middle"), A("fill", "#22406b"), A("font-weight", "600"), A("transform", $"translate({N(Scene.BandTitle / 2 + 6)} {N(b.Y + b.H / 2)}) rotate(-90)"), b.Text));
        foreach (var w in s.Wires)
        {
            body.Add(E("path", A("d", w.Path), A("fill", "none"), A("stroke", "#5b7396"), A("stroke-width", "1.6"), w.Dashed ? A("stroke-dasharray", "6 5") : null, w.Arrow ? A("marker-end", "url(#seta)") : null));
            if (w.Label is not null) body.Add(E("text", A("x", w.LabelX), A("y", w.LabelY), A("text-anchor", w.Anchor), A("font-size", "15"), A("fill", "#22406b"), A("stroke", "#fff"), A("stroke-width", "4"), A("paint-order", "stroke"), w.Label));
        }
        foreach (var p in s.Shapes)
        {
            if (p.Form is "label" or "tick") { body.Add(E("text", A("x", p.Form == "tick" ? p.MiddleX : p.X), A("y", p.MiddleY + 6), A("text-anchor", p.Form == "tick" ? "middle" : "start"), A("fill", p.Key[0] == 't' ? "#152238" : "#4a6286"), p.Lines[0])); continue; }
            body.Add(p.Form switch
            {
                "question" or "milestone" => E("polygon", A("points", $"{N(p.X)},{N(p.MiddleY)} {N(p.MiddleX)},{N(p.Y)} {N(p.Right)},{N(p.MiddleY)} {N(p.MiddleX)},{N(p.Bottom)}"), A("fill", "#fff3dc"), A("stroke", "#d9912b"), A("stroke-width", "1.6")),
                "start" or "end" => E("circle", A("cx", p.MiddleX), A("cy", p.MiddleY), A("r", p.W / 2 - 2), A("fill", p.Form == "start" ? "#dff5e8" : "#fbe3e3"), A("stroke", p.Form == "start" ? "#2f9e63" : "#c94f4f"), A("stroke-width", p.Form == "start" ? "1.6" : "4")),
                _ => E("rect", A("x", p.X), A("y", p.Y), A("width", p.W), A("height", p.H), A("rx", p.Form is "branch" or "item" or "root" ? "18" : "10"), A("fill", p.Form is "root" or "person" or "activity" ? "#2563b8" : p.Form is "item" or "story" ? "#fff" : p.Form == "critical" ? "#f0a94a" : p.Form == "bar" ? "#7fb0ec" : "#e8f1fd"), A("stroke", p.Form == "critical" ? "#c77f1c" : "#4a83cc"), A("stroke-width", "1.6")),
            });
            if (p.Lines.Count > 0) body.Add(Words(p.Lines, p.MiddleX, p.MiddleY, p.Form is "root" or "person" or "activity" ? "#fff" : "#152238", p.Form is "root" or "person" or "activity" or "branch" ? "600" : "400"));
        }
        double w0 = Math.Max(s.W, Scene.Width(d.Title) * 1.4) + 2 * pad, h0 = s.H + 2 * pad + title;
        return Text(E("svg", A("width", w0), A("height", h0), A("viewBox", $"0 0 {N(w0)} {N(h0)}"), A("font-family", "Segoe UI, Arial, sans-serif"), A("font-size", N(Scene.Font)),
            E("title", d.Title), E("defs", E("marker", A("id", "seta"), A("viewBox", "0 0 10 10"), A("refX", "9"), A("refY", "5"), A("markerWidth", "8"), A("markerHeight", "8"), A("orient", "auto"), E("path", A("d", "M0 0L10 5L0 10z"), A("fill", "#5b7396")))),
            E("rect", A("width", "100%"), A("height", "100%"), A("fill", "#fff")), E("text", A("x", pad), A("y", pad + 14), A("font-size", "23"), A("font-weight", "600"), A("fill", "#152238"), d.Title), body));
    }

    // Formato descrito em https://www.drawio.com/docs/reference/file-format/, sem compressão.
    private static string ToDrawIo(Diagram d, Scene s)
    {
        var root = new XElement("root", new XElement("mxCell", new XAttribute("id", "0")), new XElement("mxCell", new XAttribute("id", "1"), new XAttribute("parent", "0")));
        XElement Geometry(params object?[] parts) => new("mxGeometry", new XAttribute("as", "geometry"), parts);
        XElement Point(double x, double y, string? role = null) => new("mxPoint", new XAttribute("x", N(x)), new XAttribute("y", N(y)), role is null ? null : new XAttribute("as", role));
        for (var i = 0; i < s.Bands.Count; i++) root.Add(new XElement("mxCell", new XAttribute("id", $"lane{i}"), new XAttribute("value", s.Bands[i].Text), new XAttribute("style", $"swimlane;horizontal=0;startSize={N(Scene.BandTitle)};html=0;fontSize=14;fillColor=#dfe9f8;strokeColor=#9db4d6;"),
            new XAttribute("vertex", "1"), new XAttribute("parent", "1"), Geometry(new XAttribute("x", "0"), new XAttribute("y", N(s.Bands[i].Y)), new XAttribute("width", N(s.W)), new XAttribute("height", N(s.Bands[i].H)))));
        foreach (var p in s.Shapes)
        {
            var style = p.Form switch
            {
                "label" => "text;align=left;verticalAlign=middle;", "tick" => "text;align=center;", "critical" => "rounded=1;fillColor=#f0a94a;strokeColor=#c77f1c;", "bar" => "rounded=1;fillColor=#7fb0ec;strokeColor=#4a83cc;", "story" => "rounded=1;fillColor=#ffffff;strokeColor=#4a83cc;",
                "question" or "milestone" => "rhombus;fillColor=#fff3dc;strokeColor=#d9912b;", "start" => "ellipse;fillColor=#dff5e8;strokeColor=#2f9e63;", "end" => "ellipse;fillColor=#fbe3e3;strokeColor=#c94f4f;strokeWidth=4;",
                "root" or "person" or "activity" => "rounded=1;fillColor=#2563b8;strokeColor=#2563b8;fontColor=#ffffff;fontStyle=1;", "item" => "rounded=1;arcSize=40;fillColor=#ffffff;strokeColor=#4a83cc;", "branch" => "rounded=1;arcSize=40;fillColor=#e8f1fd;strokeColor=#4a83cc;fontStyle=1;", _ => "rounded=1;fillColor=#e8f1fd;strokeColor=#4a83cc;",
            };
            var lane = s.Bands.ToList().FindIndex(b => p.MiddleY >= b.Y && p.MiddleY <= b.Y + b.H); var top = lane < 0 ? 0 : s.Bands[lane].Y;
            root.Add(new XElement("mxCell", new XAttribute("id", p.Key), new XAttribute("value", FullText(d, p)), new XAttribute("style", style + "whiteSpace=wrap;html=0;fontSize=14;"), new XAttribute("vertex", "1"), new XAttribute("parent", lane < 0 ? "1" : $"lane{lane}"),
                Geometry(new XAttribute("x", N(p.X)), new XAttribute("y", N(p.Y - top)), new XAttribute("width", N(p.W)), new XAttribute("height", N(p.H)))));
        }
        foreach (var w in s.Wires)
        {
            var mind = d.Kind == DiagramKind.Mind; var edge = new XElement("mxCell", new XAttribute("id", "e-" + w.Key), new XAttribute("value", w.Label ?? ""), new XAttribute("style", (mind ? "edgeStyle=entityRelationEdgeStyle;curved=1;" : w.From is null ? "" : "edgeStyle=orthogonalEdgeStyle;rounded=1;") + $"html=0;fontSize=13;strokeColor=#5b7396;endArrow={(w.Arrow ? "block" : "none")};" + (w.Dashed ? "dashed=1;" : "") + (w.From is null ? "verticalAlign=bottom;" : "labelBackgroundColor=#ffffff;")), new XAttribute("edge", "1"), new XAttribute("parent", "1"));
            if (w.From is not null) { edge.Add(new XAttribute("source", w.From)); edge.Add(new XAttribute("target", w.To!)); }
            var g = Geometry(new XAttribute("relative", "1")); if (w.From is null) { g.Add(Point(w.Points[0].X, w.Points[0].Y, "sourcePoint")); g.Add(Point(w.Points[^1].X, w.Points[^1].Y, "targetPoint")); }
            if (w.Points.Count > 2) g.Add(new XElement("Array", new XAttribute("as", "points"), w.Points.Skip(1).Take(w.Points.Count - 2).Select(p => Point(p.X, p.Y)))); edge.Add(g); root.Add(edge);
        }
        return Text(new("mxfile", new XAttribute("host", "AURA"), new XElement("diagram", new XAttribute("id", "aura"), new XAttribute("name", d.Title), new XElement("mxGraphModel", new XAttribute("grid", "1"), new XAttribute("gridSize", "10"), new XAttribute("page", "0"), root))));
    }
    // Sem o corte de linhas feito para a tela: lá a caixa pode crescer.
    private static string FullText(Diagram d, Shape p) => p.Key == "root" ? d.Title : d.Kind == DiagramKind.Schedule ? p.Key[0] == 't' ? d.Nodes[int.Parse(p.Key[1..]) - 1].Text : string.Join(' ', p.Lines) : p.Key[0] == 'n' && int.TryParse(p.Key[1..], out var id) ? d.Nodes[id - 1].Text : "";

    private static string ToBpmn(Diagram d, Scene s)
    {
        if (d.Kind != DiagramKind.Flow) throw new ArgumentException("BPMN é só para fluxo.", nameof(d));
        XNamespace b = "http://www.omg.org/spec/BPMN/20100524/MODEL", di = "http://www.omg.org/spec/BPMN/20100524/DI", dc = "http://www.omg.org/spec/DD/20100524/DC", dd = "http://www.omg.org/spec/DD/20100524/DI"; const double gate = 50;
        var process = new XElement(b + "process", new XAttribute("id", "processo"), new XAttribute("name", d.Title), new XAttribute("isExecutable", "false")); var plane = new XElement(di + "BPMNPlane", new XAttribute("id", "plano"), new XAttribute("bpmnElement", s.Bands.Count > 0 ? "colaboracao" : "processo"));
        XElement Bounds(double x, double y, double w, double h) => new(dc + "Bounds", new XAttribute("x", N(x)), new XAttribute("y", N(y)), new XAttribute("width", N(w)), new XAttribute("height", N(h)));
        XElement Drawn(string of, XElement bounds, params object[] more) => new(di + "BPMNShape", new XAttribute("id", of + "_di"), new XAttribute("bpmnElement", of), more.OfType<XAttribute>(), bounds, more.OfType<XElement>());
        if (s.Bands.Count > 0)
        {
            plane.Add(Drawn("piscina", Bounds(-30, 0, s.W + 30, s.Bands[^1].Y + s.Bands[^1].H), new XAttribute("isHorizontal", "true"))); var set = new XElement(b + "laneSet", new XAttribute("id", "raias")); process.Add(set);
            for (var i = 0; i < s.Bands.Count; i++)
            {
                var band = s.Bands[i]; set.Add(new XElement(b + "lane", new XAttribute("id", $"raia{i}"), new XAttribute("name", band.Text), s.Shapes.Where(p => p.MiddleY >= band.Y && p.MiddleY <= band.Y + band.H).Select(p => new XElement(b + "flowNodeRef", p.Key))));
                plane.Add(Drawn($"raia{i}", Bounds(0, band.Y, s.W, band.H), new XAttribute("isHorizontal", "true")));
            }
        }
        foreach (var p in s.Shapes)
        {
            var name = p.Form switch { "start" => "startEvent", "end" => "endEvent", "question" => "exclusiveGateway", _ => "task" };
            process.Add(new XElement(b + name, new XAttribute("id", p.Key), p.Form is "start" or "end" ? null : new XAttribute("name", FullText(d, p)), s.Wires.Where(w => w.To == p.Key).Select(w => new XElement(b + "incoming", "f-" + w.Key)), s.Wires.Where(w => w.From == p.Key).Select(w => new XElement(b + "outgoing", "f-" + w.Key))));
            plane.Add(p.Form == "question" ? Drawn(p.Key, Bounds(p.MiddleX - gate / 2, p.MiddleY - gate / 2, gate, gate), new XAttribute("isMarkerVisible", "true"), new XElement(di + "BPMNLabel", Bounds(p.MiddleX - 60, p.MiddleY - gate / 2 - 32, 120, 28))) : Drawn(p.Key, Bounds(p.X, p.Y, p.W, p.H)));
        }
        foreach (var w in s.Wires)
        {
            process.Add(new XElement(b + "sequenceFlow", new XAttribute("id", "f-" + w.Key), new XAttribute("sourceRef", w.From!), new XAttribute("targetRef", w.To!), w.Label is null ? null : new XAttribute("name", w.Label)));
            var points = w.Points.ToArray(); foreach (var (end, key) in new[] { (0, w.From), (points.Length - 1, w.To) })
                if (s.Shapes.First(p => p.Key == key) is { Form: "question" } q) points[end] = (q.MiddleX + Math.Clamp(points[end].X - q.MiddleX, -gate / 2, gate / 2), q.MiddleY + Math.Clamp(points[end].Y - q.MiddleY, -gate / 2, gate / 2));
            plane.Add(new XElement(di + "BPMNEdge", new XAttribute("id", $"f-{w.Key}_di"), new XAttribute("bpmnElement", "f-" + w.Key), points.Select(p => new XElement(dd + "waypoint", new XAttribute("x", N(p.X)), new XAttribute("y", N(p.Y))))));
        }
        return Text(new(b + "definitions", new XAttribute(XNamespace.Xmlns + "bpmn", b), new XAttribute(XNamespace.Xmlns + "bpmndi", di), new XAttribute(XNamespace.Xmlns + "dc", dc), new XAttribute(XNamespace.Xmlns + "di", dd), new XAttribute("id", "aura"), new XAttribute("targetNamespace", "http://bpmn.io/schema/bpmn"),
            s.Bands.Count > 0 ? new XElement(b + "collaboration", new XAttribute("id", "colaboracao"), new XElement(b + "participant", new XAttribute("id", "piscina"), new XAttribute("name", d.Title), new XAttribute("processRef", "processo"))) : null, process, new XElement(di + "BPMNDiagram", new XAttribute("id", "diagrama"), plane)));
    }

    private static string ToSheet(Diagram d, string language)
    {
        // Ponto e vírgula é o que o Excel em português espera. Célula que começa como fórmula ganha um apóstrofo: vira texto.
        static string Cell(string s) { s = s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' ? "'" + s : s; return s.IndexOfAny([';', '"', '\n', ',']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s; }
        static string Row(params string[] cells) => string.Join(';', cells.Select(Cell)) + "\r\n"; string Day(DateOnly x) => x.ToString(language == Lang.English ? "yyyy-MM-dd" : "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture); string Say(string pt, string en) => Lang.Pick(language, pt, en);
        if (d.Kind == DiagramKind.Stories) return Row(Say("História", "Summary"), Say("Atividade", "Activity"), Say("Entrega", "Release")) + string.Concat(d.Nodes.Where(n => n.Parent > 0).OrderBy(n => d.Releases.ToList().IndexOf(n.Who ?? "")).Select(n => Row(n.Text, d.Nodes[n.Parent - 1].Text, n.Who ?? "")));
        return Row("N", Say("Tarefa", "Task"), Say("Responsável", "Owner"), Say("Dias úteis", "Workdays"), Say("Início", "Start"), Say("Fim", "End"), Say("Depende de", "Depends on"), Say("Atrasa o fim", "Critical"))
            + string.Concat(Schedule.Of(d).Select(p => Row($"{p.Task.Id}", p.Task.Text, p.Task.Who ?? "", $"{p.Task.Days}", Day(p.From), Day(p.To), string.Join(" ", d.Links.Where(l => l.To == p.Task.Id).Select(l => l.From)), p.Critical ? Say("sim", "yes") : Say("não", "no"))));
    }

    private static string ToMermaid(Diagram d, string language)
    {
        // Entre aspas, só estes sinais ainda teriam sentido para o Mermaid.
        static string Q(string s) { var t = new StringBuilder(); foreach (var c in s) t.Append(c switch { '"' => "#quot;", '#' => "#35;", '<' => "#lt;", '>' => "#gt;", '`' => "'", _ => c.ToString() }); return t.ToString(); }
        static string P(string s) => Q(s).Replace(";", "#59;").Replace("#quot#59;", "#quot;").Replace("#35#59;", "#35;").Replace("#lt#59;", "#lt;").Replace("#gt#59;", "#gt;").Replace(":", "#58;");
        var s = new StringBuilder("---\ntitle: ").Append(System.Text.Json.JsonSerializer.Serialize(d.Title, Plain)).Append("\n---\n");
        if (d.Kind == DiagramKind.Sequence)
        {
            s.Append("sequenceDiagram\n    autonumber\n"); foreach (var n in d.Nodes) s.Append($"    participant p{n.Id} as {P(n.Text)}\n");
            foreach (var l in d.Links) s.Append($"    p{l.From}{(l.Reply ? "-->>" : "->>")}p{l.To}: {P(l.Label ?? "")}\n"); return s.ToString();
        }
        if (d.Kind == DiagramKind.Mind)
        {
            s.Append($"mindmap\n  c((\"{Q(d.Title)}\"))\n"); foreach (var n in d.Nodes.Where(n => n.Parent == 0)) { s.Append($"    n{n.Id}[\"{Q(n.Text)}\"]\n"); foreach (var i in d.Nodes.Where(i => i.Parent == n.Id)) s.Append($"      n{i.Id}[\"{Q(i.Text)}\"]\n"); } return s.ToString();
        }
        if (d.Kind == DiagramKind.Stories)
        {
            s.Append($"mindmap\n  c((\"{Q(d.Title)}\"))\n"); foreach (var a in d.Nodes.Where(n => n.Parent == 0)) { s.Append($"    n{a.Id}[\"{Q(a.Text)}\"]\n"); foreach (var h in d.Nodes.Where(h => h.Parent == a.Id)) s.Append($"      n{h.Id}[\"{Q(h.Who ?? "")}: {Q(h.Text)}\"]\n"); } return s.ToString();
        }
        if (d.Kind == DiagramKind.Schedule)
        {
            // Aqui o Mermaid não tem aspas: os sinais que ele usa saem do nome.
            static string Plainly(string t) => string.Concat(t.Select(c => c is ':' or ';' or '#' or ',' or '<' or '>' or '%' or '`' ? ' ' : c)).Trim();
            s.Append("gantt\n    dateFormat YYYY-MM-DD\n    axisFormat %d/%m\n    section ").Append(Lang.Pick(language, "Tarefas", "Tasks")).Append('\n');
            foreach (var p in Schedule.Of(d)) s.Append($"    T{p.Task.Id} {Plainly(p.Task.Text)} :{(p.Task.Days == 0 ? "milestone, " : p.Critical ? "crit, " : "")}t{p.Task.Id}, {p.From:yyyy-MM-dd}, {(p.Task.Days == 0 ? "0d" : p.To.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))}\n"); return s.ToString();
        }
        s.Append("flowchart LR\n"); string Shape(Node n) => n.Question ? $"n{n.Id}{{\"{Q(n.Text)}\"}}" : $"n{n.Id}[\"{Q(n.Text)}\"]"; string[] people = [.. d.Nodes.Select(n => n.Who).OfType<string>().Distinct()]; if (people.Length < 2) people = [];
        for (var i = 0; i < people.Length; i++) { s.Append($"    subgraph r{i}[\"{Q(people[i])}\"]\n"); foreach (var n in d.Nodes.Where(n => n.Who == people[i])) s.Append("        ").Append(Shape(n)).Append('\n'); s.Append("    end\n"); }
        foreach (var n in d.Nodes.Where(n => people.Length == 0 || n.Who is null)) s.Append("    ").Append(Shape(n)).Append('\n');
        if (d.Kind == DiagramKind.Flow && d.Nodes.Count > 0) s.Append($"    inicio(({Lang.Pick(language, "Início", "Start")})) --> n1\n");
        foreach (var l in d.Links) s.Append($"    n{l.From} -->{(string.IsNullOrEmpty(l.Label) ? "" : $"|\"{Q(l.Label)}\"|")} {(l.To == 0 ? $"fim(({Lang.Pick(language, "Fim", "End")}))" : $"n{l.To}")}\n"); return s.ToString();
    }
    private static readonly System.Text.Json.JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
