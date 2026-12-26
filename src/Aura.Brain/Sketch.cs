using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aura.Core;
using Aura.Core.Diagrams;
using Aura.Core.Intents;

namespace Aura.Brain;

/// <summary>
/// A língua em que o modelo descreve um diagrama: curta, porque cada palavra custa tempo, e imposta pelo motor.
/// Lê inclusive a descrição pela metade, para o desenho crescer na tela enquanto ele escreve.
/// </summary>
internal static class Sketch
{
    private static JsonObject Object(params (string Name, JsonNode Schema)[] f) { var p = new JsonObject(); foreach (var (n, s) in f) p[n] = s; return new() { ["type"] = "object", ["properties"] = p, ["required"] = new JsonArray([.. f.Select(x => (JsonNode)x.Name)]), ["additionalProperties"] = false }; }
    private static JsonObject Text(int most) => new() { ["type"] = "string", ["maxLength"] = most };
    private static JsonObject Number() => new() { ["type"] = "integer" };
    private static JsonObject Only(string v) => new() { ["const"] = v };
    private static JsonObject List(int most, JsonNode item) => new() { ["type"] = "array", ["minItems"] = 1, ["maxItems"] = most, ["items"] = item };
    private static JsonObject Either(params JsonNode[] of) => new() { ["anyOf"] = new JsonArray(of) };

    public static JsonNode Schema(string? kind)
    {
        JsonNode Of(string k) => k switch
        {
            DiagramKind.Sequence => Whole(k, "messages", List(24, Object(("from", Text(30)), ("to", Text(30)), ("text", Text(70)), ("reply", new JsonObject { ["type"] = "boolean" })))),
            DiagramKind.Mind => Whole(k, "branches", List(8, Object(("text", Text(40)), ("items", new JsonObject { ["type"] = "array", ["maxItems"] = 6, ["items"] = Text(60) })))),
            DiagramKind.Structure => Whole(k, "links", List(24, Object(("from", Text(40)), ("text", Text(30)), ("to", Text(40))))),
            _ => Whole(k, "steps", List(24, Either(Object(("n", Number()), ("type", Only("step")), ("who", Text(30)), ("text", Text(70)), ("next", Number())), Object(("n", Number()), ("type", Only("question")), ("who", Text(30)), ("text", Text(60)), ("yes", Number()), ("no", Number()))))),
        };
        return Either([.. (kind is null ? DiagramKind.All : [kind]).Select(Of), Object(("kind", Only("none")), ("note", Text(200)))]);
    }
    private static JsonObject Whole(string kind, string list, JsonObject items) => Object(("kind", Only(kind)), ("title", Text(60)), (list, items), ("note", Text(200)));

    public static string Instructions(string? kind, string language)
    {
        var s = new StringBuilder("\n\n[Desenhe agora. Em vez de escolher uma ação, descreva o diagrama neste formato:");
        void Add(string k, string text) { if (kind is null || kind == k) s.Append("\n- ").Append(text); }
        Add(DiagramKind.Flow, "\"flow\", processo: \"steps\" em ordem, numerados em \"n\" a partir de 1. Passo comum: \"next\" é o número do passo seguinte, ou 0 se o processo termina ali. Decisão: use \"question\", com uma pergunta de sim ou não curta em \"text\", e os números para onde vão \"yes\" e \"no\". Toda aprovação, conferência e condição (se, quando, acima de) vira uma question, nunca \"aprova ou rejeita\" em um passo só. O \"no\" leva a algo útil: corrigir, avisar, seguir sem aquela etapa ou encerrar; nunca de volta à mesma conferência. Cada passo começa com verbo no infinitivo e tem no máximo seis palavras. Em \"who\", quem faz o passo, sempre com o mesmo nome; deixe vazio se a pessoa não disse e não for evidente. Não crie passos chamados Início ou Fim.");
        Add(DiagramKind.Sequence, "\"sequence\", conversa entre pessoas ou sistemas: \"messages\" em ordem, de quem, para quem, e o que é dito, curto. \"reply\" é true só para a resposta a uma mensagem anterior.");
        Add(DiagramKind.Mind, "\"mind\", mapa mental: o tema em \"title\", de três a seis ramos em \"branches\", cada um com dois a quatro itens curtos e concretos.");
        Add(DiagramKind.Structure, "\"structure\", partes ligadas, como organograma, arquitetura ou entidades: cada ligação em \"links\" vai de uma parte para outra, com a relação em \"text\" (um verbo curto, ou vazio em organograma). Escreva o nome de cada parte sempre igual.");
        return s.Append("\nInclua tudo o que a pessoa disse. Se ela só deu o tema, faça a versão mais comum e útil, sem inventar nomes de pessoas, valores ou prazos. \"title\" é o nome do processo ou tema, sem a palavra diagrama nem fluxo.")
            .Append(" Em \"note\", uma frase curta e falada, dirigida à pessoa: o ponto mais importante que você supôs ou que falta definir. Não descreva o que você fez. Se nada falta, deixe vazio.")
            .Append(" Só se o pedido não puder virar diagrama, como o desenho de um animal, use \"none\" e explique em \"note\".")
            .Append(language == Lang.English ? " Escreva todos os textos em inglês." : "").Append(']').ToString();
    }

    /// <summary>O diagrama atual, na mesma língua, para o modelo devolver mudado.</summary>
    public static string Write(Diagram d)
    {
        var whole = new JsonObject { ["kind"] = d.Kind, ["title"] = d.Title };
        switch (d.Kind)
        {
            case DiagramKind.Sequence: whole["messages"] = new JsonArray([.. d.Links.Select(l => new JsonObject { ["from"] = d.Nodes[l.From - 1].Text, ["to"] = d.Nodes[l.To - 1].Text, ["text"] = l.Label ?? "", ["reply"] = l.Reply })]); break;
            case DiagramKind.Mind: whole["branches"] = new JsonArray([.. d.Nodes.Where(n => n.Parent == 0).Select(b => new JsonObject { ["text"] = b.Text, ["items"] = new JsonArray([.. d.Nodes.Where(n => n.Parent == b.Id).Select(n => (JsonNode)n.Text)]) })]); break;
            case DiagramKind.Structure: whole["links"] = new JsonArray([.. d.Links.Select(l => new JsonObject { ["from"] = d.Nodes[l.From - 1].Text, ["text"] = l.Label ?? "", ["to"] = d.Nodes[l.To - 1].Text })]); break;
            default:
                whole["steps"] = new JsonArray([.. d.Nodes.Select(n =>
                {
                    int To(int k) => d.Links.Where(l => l.From == n.Id).Select(l => l.To).ElementAtOrDefault(k);
                    var o = new JsonObject { ["n"] = n.Id, ["type"] = n.Question ? "question" : "step", ["who"] = n.Who ?? "", ["text"] = n.Text };
                    if (n.Question) { o["yes"] = To(0); o["no"] = To(1); } else o["next"] = To(0); return o;
                })]); break;
        }
        return whole.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>Fecha a descrição no último item completo. Nulo enquanto não houver nenhum.</summary>
    internal static string? Close(string text)
    {
        var open = new Stack<char>(); var quoted = false; var good = -1; var tail = "";
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; continue; }
            if (c == '"') quoted = true;
            else if (c is '{' or '[') open.Push(c);
            else if (c is '}' or ']') { if (open.Count == 0) return null; open.Pop(); if (c == '}' && open.Count == 2) { good = i + 1; tail = "]}"; } }
        }
        return good < 0 ? null : text[..good] + tail;
    }

    /// <summary>Confere tudo de novo: numeração repetida, ligação para lugar nenhum, parte sem nome. Nulo se não sobrar um diagrama.</summary>
    public static Draft Read(string text, string language)
    {
        try
        {
            using var json = JsonDocument.Parse(text); var r = json.RootElement; var kind = r.GetProperty("kind").GetString(); var note = r.TryGetProperty("note", out var n) ? LocalMind.Clean(n.GetString()) : null;
            if (kind == "none") return new(null, note);
            var title = Diagram.Trim(LocalMind.Clean(r.GetProperty("title").GetString())); if (title.Length == 0) title = Lang.Pick(language, "Diagrama", "Diagram");
            var d = kind switch { DiagramKind.Flow => Flow(r, title, language), DiagramKind.Sequence => Sequence(r, title), DiagramKind.Mind => Mind(r, title), DiagramKind.Structure => Structure(r, title), _ => null };
            return new(d is { Nodes.Count: > 0 } ? d : null, d is { Nodes.Count: > 0 } ? note : null);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return new(null, null); }
    }
    private static string Say(JsonElement e, string name) => Diagram.Trim(LocalMind.Clean(e.GetProperty(name).GetString()));

    private static Diagram Flow(JsonElement r, string title, string language)
    {
        var raw = r.GetProperty("steps").EnumerateArray().Take(Diagram.Most).Select(s => (N: s.GetProperty("n").GetInt32(), Text: Say(s, "text"), Who: Say(s, "who"), To: s.GetProperty("type").GetString() == "question" ? new[] { s.GetProperty("yes").GetInt32(), s.GetProperty("no").GetInt32() } : [s.GetProperty("next").GetInt32()])).DistinctBy(s => s.N).ToList();
        // "Início" e "Fim" já são desenhados; como passo, só repetem.
        static bool Is(string text, params string[] words) => words.Contains(IntentRouter.Normalize(text));
        bool Begin(int i) => i == 0 && raw[i].To.Length == 1 && Is(raw[i].Text, "inicio", "comeco", "start", "begin", "inicio do processo"); bool End(int i) => raw[i].To.Length == 1 && (raw[i].Text.Length == 0 || Is(raw[i].Text, "fim", "end", "fim do processo", "encerrar processo", "finish"));
        var ids = new Dictionary<int, int>(); var kept = new List<int>(); for (var i = 0; i < raw.Count; i++) if (raw.Count > 1 && Begin(i)) continue; else if (raw.Count > 1 && End(i)) ids[raw[i].N] = 0; else { kept.Add(i); ids[raw[i].N] = kept.Count; }
        var nodes = kept.Select(i => new Node(ids[raw[i].N], raw[i].Text, raw[i].Who.Length > 0 ? raw[i].Who : null, raw[i].To.Length == 2)).ToList(); var last = raw.Count == 0 ? 0 : raw.Max(s => s.N); var links = new List<Link>();
        foreach (var i in kept)
            for (var k = 0; k < raw[i].To.Length; k++)
            {
                var from = ids[raw[i].N]; var to = raw[i].To[k];
                if (!ids.TryGetValue(to, out var there)) { if (to > last && r.TryGetProperty("note", out _) is false) continue; there = 0; }      // pela metade: esse passo ainda vai chegar
                if (there != from) links.Add(new(from, there, raw[i].To.Length == 2 ? Lang.Pick(language, k == 0 ? "Sim" : "Não", k == 0 ? "Yes" : "No") : null));
            }
        if (r.TryGetProperty("note", out _)) Reconnect(nodes, links);
        return new(DiagramKind.Flow, title, nodes, links);
    }

    // Ao incluir um passo, o modelo às vezes pula o vizinho: 7 vai direto ao 10, e o 9, que também vai ao 10, fica solto. O caminho volta a passar por ele.
    private static void Reconnect(List<Node> nodes, List<Link> links)
    {
        foreach (var lost in nodes.Skip(1).Where(n => !n.Question && links.All(l => l.To != n.Id)))
            if (links.Find(l => l.From == lost.Id) is { } next && links.FindLastIndex(l => l.From < lost.Id && l.To == next.To && !nodes[l.From - 1].Question) is >= 0 and var i) links[i] = links[i] with { To = lost.Id };
    }

    private sealed class Parts { public readonly List<Node> All = []; public int Of(string name) { var plain = IntentRouter.Normalize(name); if (All.Find(n => IntentRouter.Normalize(n.Text) == plain) is { } old) return old.Id; All.Add(new(All.Count + 1, name)); return All.Count; } }

    private static Diagram Sequence(JsonElement r, string title)
    {
        var parts = new Parts(); var links = new List<Link>();
        foreach (var m in r.GetProperty("messages").EnumerateArray().Take(Diagram.Most)) if (Say(m, "from") is { Length: > 0 } a && Say(m, "to") is { Length: > 0 } b) links.Add(new(parts.Of(a), parts.Of(b), Say(m, "text"), m.GetProperty("reply").GetBoolean()));
        return new(DiagramKind.Sequence, title, parts.All, links);
    }

    private static Diagram Mind(JsonElement r, string title)
    {
        var nodes = new List<Node>();
        foreach (var b in r.GetProperty("branches").EnumerateArray())
        {
            if (Say(b, "text") is not { Length: > 0 } text || nodes.Count >= Diagram.Most) continue; nodes.Add(new(nodes.Count + 1, text)); var parent = nodes.Count;
            foreach (var i in b.GetProperty("items").EnumerateArray()) if (Diagram.Trim(LocalMind.Clean(i.GetString())) is { Length: > 0 } item && nodes.Count < Diagram.Most) nodes.Add(new(nodes.Count + 1, item, Parent: parent));
        }
        return new(DiagramKind.Mind, title, nodes, []);
    }

    private static Diagram Structure(JsonElement r, string title)
    {
        var parts = new Parts(); var links = new List<Link>();
        foreach (var l in r.GetProperty("links").EnumerateArray().Take(Diagram.Most))
            if (Say(l, "from") is { Length: > 0 } a && Say(l, "to") is { Length: > 0 } b && parts.Of(a) is var from && parts.Of(b) is var to && from != to && !links.Any(x => x.From == from && x.To == to)) links.Add(new(from, to, Say(l, "text") is { Length: > 0 } t ? char.ToLowerInvariant(t[0]) + t[1..] : null));
        return new(DiagramKind.Structure, title, parts.All, links);
    }
}
