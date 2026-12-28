using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Aura.Core.Documents;

/// <param name="Whole">Falso: o documento é maior que o limite e o fim ficou de fora.</param>
public sealed record DocumentText(string Text, bool Whole);

/// <summary>
/// Tira só o texto de um documento. Não abre o programa dele, não roda macro, não segue link e não grava nada.
/// O arquivo pode ter vindo de qualquer lugar: tudo aqui tem limite de tamanho.
/// </summary>
public static partial class DocumentReader
{
    public const int MostLetters = 400_000; private const long MostBytes = 80_000_000, MostUnpacked = 200_000_000;
    private static readonly HashSet<string> Kinds = ["pdf", "docx", "pptx", "xlsx", "odt", "odp", "ods", "txt", "md", "csv", "rtf", "htm", "html", "epub", "eml", "log", "json", "xml", "yaml", "yml", "tsv", "srt", "vtt", "ics"];
    private static readonly HashSet<string> Pictures = ["png", "jpg", "jpeg", "bmp", "gif", "tif", "tiff"];
    private static string Kind(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
    public static bool Can(string path) => Kinds.Contains(Kind(path));
    public static bool IsPicture(string path) => Pictures.Contains(Kind(path));

    /// <exception cref="InvalidDataException">Arquivo grande demais, estragado ou protegido por senha.</exception>
    public static DocumentText Read(string path, CancellationToken cancellation)
    {
        if (new FileInfo(path).Length > MostBytes) throw new InvalidDataException("O arquivo é grande demais.");
        var text = new Limited(cancellation);
        try
        {
            // Aberto só para leitura e sem travar: ele pode estar aberto no Word.
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            switch (Kind(path))
            {
                case "pdf": Pdf(file, text); break;
                case "docx": Zip(file, z => Paragraphs(z, "word/document.xml", text, "p", "t")); break;
                case "pptx": Zip(file, z => { foreach (var (name, n) in Numbered(z, "ppt/slides/slide")) { text.Line($"[Slide {n}]"); Paragraphs(z, name, text, "p", "t"); } }); break;
                case "xlsx": Zip(file, z => Sheets(z, text)); break;
                case "odt" or "odp" or "ods": Zip(file, z => Paragraphs(z, "content.xml", text, "p", null)); break;
                case "epub": Zip(file, z => { foreach (var page in MoreFormats.Epub(z)) text.Line(page); }); break;
                case "eml": text.Line(MoreFormats.Mail(Bytes(file))); break;
                case "htm" or "html": text.Line(MoreFormats.Html(MoreFormats.Decode(Bytes(file)))); break;
                case "rtf": text.Line(MoreFormats.Rtf(System.Text.Encoding.Latin1.GetString(Bytes(file)))); break;
                default: Plain(file, text); break;
            }
        }
        catch (Limited.FullException) { return new(Tidy(text.ToString()), false); }
        catch (Exception e) when (e is not (OperationCanceledException or InvalidDataException or IOException or UnauthorizedAccessException)) { throw new InvalidDataException("O arquivo está estragado ou protegido.", e); }
        return new(Tidy(text.ToString()), true);
    }

    private static string Tidy(string s) => Gaps().Replace(Blanks().Replace(s, " "), "\n").Trim();
    [GeneratedRegex(@"[ \t\u00A0\u200B]+")] private static partial Regex Blanks();
    [GeneratedRegex(@"\s*\n\s*")] private static partial Regex Gaps();

    private static void Pdf(Stream file, Limited text)
    {
        using var document = PdfDocument.Open(file);
        foreach (var page in document.GetPages()) text.Line(ContentOrderTextExtractor.GetText(page));
    }

    private static byte[] Bytes(Stream file) { var all = new byte[file.Length]; file.ReadExactly(all); return all; }

    private static void Plain(Stream file, Limited text)
    {
        var bytes = new byte[Math.Min(file.Length, MostLetters * 3L)]; var n = file.ReadAtLeast(bytes, bytes.Length, false);
        text.Line(MoreFormats.Decode(bytes.AsSpan(0, n), whole: n == file.Length)); if (n < file.Length) throw new Limited.FullException();
    }

    private static void Zip(Stream file, Action<ZipArchive> read)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        if (zip.Entries.Where(e => e.Name.EndsWith("ml", StringComparison.OrdinalIgnoreCase)).Sum(e => e.Length) > MostUnpacked) throw new InvalidDataException("O arquivo é grande demais.");
        read(zip);
    }

    private static IEnumerable<(string Name, int Number)> Numbered(ZipArchive zip, string start) => zip.Entries.Where(e => e.FullName.StartsWith(start, StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal))
        .Select(e => (e.FullName, Number: int.TryParse(e.FullName[start.Length..^4], out var n) ? n : 0)).Where(e => e.Number > 0).OrderBy(e => e.Number);

    // DTD proibido e nada buscado fora: um XML não consegue puxar outro arquivo nem se multiplicar.
    private static XmlReader Xml(Stream s) => XmlReader.Create(s, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true, MaxCharactersInDocument = MostUnpacked });

    /// <param name="run">O elemento que guarda o texto; nulo: qualquer texto dentro do parágrafo.</param>
    private static void Paragraphs(ZipArchive zip, string part, Limited text, string paragraph, string? run)
    {
        using var stream = (zip.GetEntry(part) ?? throw new InvalidDataException("O arquivo não tem o conteúdo esperado.")).Open(); using var x = Xml(stream); var inside = run is null; var depth = 0;
        while (x.Read())
            switch (x.NodeType)
            {
                case XmlNodeType.Element when x.LocalName == paragraph || x.LocalName == "h": if (!x.IsEmptyElement) depth++; break;
                case XmlNodeType.Element when x.LocalName == run: inside = !x.IsEmptyElement; break;
                case XmlNodeType.Element when x.LocalName is "tab" or "s": text.Add(" "); break;
                case XmlNodeType.Element when x.LocalName is "br" or "line-break": text.Line(""); break;
                case XmlNodeType.EndElement when x.LocalName == run: inside = false; break;
                case XmlNodeType.EndElement when x.LocalName == paragraph || x.LocalName == "h": depth--; text.Line(""); break;
                case XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace when inside && depth > 0: text.Add(x.Value); break;
            }
    }

    // Uma linha da planilha vira uma linha de texto. O valor é o último calculado pelo Excel; fórmula nenhuma é executada.
    private static void Sheets(ZipArchive zip, Limited text)
    {
        var shared = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is { } strings)
        {
            using var s = strings.Open(); using var x = Xml(s); var now = new StringBuilder(); var inside = false;
            while (x.Read())
                if (x.LocalName == "si" && x.NodeType == XmlNodeType.EndElement) { shared.Add(now.ToString()); now.Clear(); }
                else if (x.LocalName == "t") inside = x.NodeType == XmlNodeType.Element && !x.IsEmptyElement;
                else if (inside && x.HasValue) now.Append(x.Value);
        }
        var dates = Dates(zip); var titles = Titles(zip);
        foreach (var (name, n) in Numbered(zip, "xl/worksheets/sheet"))
        {
            text.Line($"[Planilha {titles.GetValueOrDefault(name, n.ToString())}]"); var date = false; using var s = zip.GetEntry(name)!.Open(); using var x = Xml(s); var row = new List<string>(); string? type = null; var value = false;
            while (x.Read())
                if (x.LocalName == "row" && x.NodeType == XmlNodeType.EndElement) { if (row.Count > 0) text.Line(string.Join(" | ", row)); row.Clear(); }
                else if (x.LocalName == "c" && x.NodeType == XmlNodeType.Element) (type, date) = (x.GetAttribute("t"), int.TryParse(x.GetAttribute("s"), out var style) && dates.Contains(style));
                else if (x.LocalName is "v" or "t") value = x.NodeType == XmlNodeType.Element && !x.IsEmptyElement;
                else if (value && x.NodeType == XmlNodeType.Text) row.Add(type == "s" && int.TryParse(x.Value, out var i) && i >= 0 && i < shared.Count ? shared[i] : date && (type is null or "n") && double.TryParse(x.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var day) && day is > 0 and < 2_900_000 ? DateTime.FromOADate(day).ToString(day % 1 == 0 ? "dd/MM/yyyy" : day < 1 ? "HH:mm" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : x.Value);
        }
    }

    /// <summary>No Excel, data é um número com aparência de data: quem diz isso é o estilo da célula.</summary>
    private static HashSet<int> Dates(ZipArchive zip)
    {
        var found = new HashSet<int>(); if (zip.GetEntry("xl/styles.xml") is not { } entry) return found;
        using var s = entry.Open(); using var x = Xml(s); var custom = new HashSet<int>(); var inside = false; var n = 0;
        while (x.Read())
            if (x.LocalName == "cellXfs") inside = x.NodeType == XmlNodeType.Element;
            else if (x.NodeType != XmlNodeType.Element) continue;
            else if (x.LocalName == "numFmt" && int.TryParse(x.GetAttribute("numFmtId"), out var id) && DateLike().IsMatch(Quoted().Replace(x.GetAttribute("formatCode") ?? "", ""))) custom.Add(id);
            else if (inside && x.LocalName == "xf") { if (int.TryParse(x.GetAttribute("numFmtId"), out var used) && (used is >= 14 and <= 22 || custom.Contains(used))) found.Add(n); n++; }
        return found;
    }
    [GeneratedRegex("[dyh]", RegexOptions.IgnoreCase)] private static partial Regex DateLike();
    [GeneratedRegex("\"[^\"]*\"|\\[[^\\]]*\\]|\\\\.")] private static partial Regex Quoted();

    private static Dictionary<string, string> Titles(ZipArchive zip)
    {
        var files = new Dictionary<string, string>(); var titles = new Dictionary<string, string>();
        if (zip.GetEntry("xl/_rels/workbook.xml.rels") is not { } rels || zip.GetEntry("xl/workbook.xml") is not { } book) return titles;
        using (var s = rels.Open()) using (var x = Xml(s)) while (x.Read()) if (x.LocalName == "Relationship" && x.GetAttribute("Id") is { } id && x.GetAttribute("Target") is { } to) files[id] = to.StartsWith('/') ? to[1..] : "xl/" + to;
        using (var s = book.Open()) using (var x = Xml(s)) while (x.Read()) if (x.LocalName == "sheet" && x.GetAttribute("name") is { } name && x.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships") is { } id && files.TryGetValue(id, out var file)) titles[file] = name;
        return titles;
    }

    private sealed class Limited(CancellationToken cancellation)
    {
        public sealed class FullException : Exception;
        private readonly StringBuilder _s = new();
        public void Add(string part) { cancellation.ThrowIfCancellationRequested(); var room = MostLetters - _s.Length; _s.Append(part.Length <= room ? part : part[..room]); if (part.Length > room) throw new FullException(); }
        public void Line(string part) { Add(part); Add("\n"); }
        public override string ToString() => _s.ToString();
    }
}
