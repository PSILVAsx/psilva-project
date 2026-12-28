using System.Text.RegularExpressions;

namespace Aura.Core.Desktop;

/// <summary>
/// Lê o texto do winget. Os rótulos mudam com o idioma do Windows, então a leitura é pela posição:
/// a ordem das colunas e dos campos é sempre a mesma.
/// </summary>
public static partial class WinGetOutput
{
    /// <summary>Formato oficial de identificador. Qualquer coisa fora dele é descartada antes de virar argumento.</summary>
    public static bool IsId(string id) => Id().IsMatch(id);

    public static IReadOnlyList<PackageSummary> Table(string text)
    {
        var lines = Lines(text); var rule = lines.FindIndex(l => l.Length > 10 && l.All(c => c == '-'));
        if (rule < 1) return [];
        // Onde cada título começa, começa a coluna. As duas primeiras são sempre nome e identificador.
        var starts = Column().Matches(lines[rule - 1]).Select(m => m.Index).ToArray();
        if (starts.Length < 2) return [];
        var found = new List<PackageSummary>();
        foreach (var line in lines.Skip(rule + 1))
        {
            if (line.Length <= starts[1]) continue;
            var name = line[starts[0]..starts[1]].Trim(); var id = (starts.Length > 2 && line.Length > starts[2] ? line[starts[1]..starts[2]] : line[starts[1]..]).Trim();
            if (name.Length > 0 && IsId(id)) found.Add(new(name.TrimEnd('…'), id));        // identificador cortado com "…" não passa
        }
        return found;
    }

    public static PackageDetails? Details(string text, string id)
    {
        var lines = Lines(text);
        // "Found VLC media player [VideoLAN.VLC]" / "Encontrado VLC media player [VideoLAN.VLC]"
        var head = lines.FindIndex(l => l.TrimEnd().EndsWith($"[{id}]", StringComparison.OrdinalIgnoreCase));
        if (head < 0) return null;
        var title = lines[head][..lines[head].LastIndexOf('[')].Trim(); var name = title.IndexOf(' ') is > 0 and var space ? title[(space + 1)..] : title;
        var fields = lines.Skip(head + 1).Where(l => l.Length > 0 && !char.IsWhiteSpace(l[0])).Select(l => Field().Match(l)).Where(m => m.Success).Select(m => (Key: m.Groups[1].Value, Value: m.Groups[2].Value.Trim())).ToList();
        var version = fields.Count > 0 ? fields[0].Value : null;
        var publisher = fields.Count > 1 && !fields[1].Value.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? fields[1].Value : null;
        // Só os campos do instalador são recuados; entre eles, o único endereço é o do instalador.
        var url = lines.Skip(head + 1).Where(l => l.Length > 0 && char.IsWhiteSpace(l[0])).Select(l => Field().Match(l.Trim())).FirstOrDefault(m => m.Success && m.Groups[2].Value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))?.Groups[2].Value;
        return new(name, id, Blank(version), Blank(publisher), Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    // A barra de progresso reescreve a mesma linha com \r; vale o que ficou por último.
    private static List<string> Lines(string text) => [.. text.Replace("\r\n", "\n").Split('\n').Select(l => l[(l.LastIndexOf('\r') + 1)..].TrimEnd())];

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{1,127}$")] private static partial Regex Id();
    [GeneratedRegex(@"\S+")] private static partial Regex Column();
    [GeneratedRegex(@"^([^:]{2,60}):\s*(.*)$")] private static partial Regex Field();
}
