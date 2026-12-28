using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Aura.Core.Documents;

/// <summary>Formatos que são texto com marcação em volta: página salva, e-mail e RTF. Nada é executado nem buscado na internet.</summary>
internal static partial class MoreFormats
{
    // Tudo com tempo limite: um arquivo feito para travar o leitor só dá erro.
    private const int Patience = 3000;
    [GeneratedRegex(@"<!--.*?(?:-->|$)|<(script|style|head|noscript|template|svg)\b[^>]*>.*?(?:</\1\s*>|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline, Patience)] private static partial Regex Unseen();
    [GeneratedRegex(@"</?(?:p|div|br|li|ul|ol|tr|h[1-6]|table|section|article|header|footer|blockquote|pre|hr|title)\b[^>]*>", RegexOptions.IgnoreCase, Patience)] private static partial Regex Breaks();
    [GeneratedRegex(@"</t[dh]\s*>", RegexOptions.IgnoreCase, Patience)] private static partial Regex Cells();
    [GeneratedRegex(@"<[^>]{0,20000}>", RegexOptions.None, Patience)] private static partial Regex Tags();
    [GeneratedRegex(@"\s+", RegexOptions.None, Patience)] private static partial Regex Spaces();
    public static string Html(string s) => WebUtility.HtmlDecode(Tags().Replace(Cells().Replace(Breaks().Replace(Spaces().Replace(Unseen().Replace(s, " "), " "), "\n"), " | "), ""));

    /// <summary>Um arquivo de texto, com a codificação que ele diz ter ou a que parece ter.</summary>
    public static string Decode(ReadOnlySpan<byte> bytes, string? charset = null, bool whole = true)
    {
        if (charset is not null && !charset.Equals("utf-8", StringComparison.OrdinalIgnoreCase)) return charset.ToLowerInvariant() is "utf-16" or "utf-16le" ? Encoding.Unicode.GetString(bytes) : Western(bytes);
        if (bytes.Length >= 2 && (bytes[0], bytes[1]) is (0xFF, 0xFE)) return Encoding.Unicode.GetString(bytes[2..]);
        if (bytes.Length >= 2 && (bytes[0], bytes[1]) is (0xFE, 0xFF)) return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        // Cortado no limite, o último caractere pode ter ficado pela metade.
        if (!whole) for (var i = 0; i < 4 && bytes.Length > 0 && bytes[^1] >= 0x80; i++) bytes = bytes[..^1];
        try { return new UTF8Encoding(false, true).GetString(bytes); } catch (DecoderFallbackException) { return Western(bytes); }
    }
    // Windows-1252: igual ao Latin-1, menos as aspas curvas, os travessões e o euro.
    private const string High = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008dŽ\u008f\u0090‘’“”•–—˜™š›œ\u009džŸ";
    private static char Western(int b) => b is >= 0x80 and < 0xA0 ? High[b - 0x80] : (char)b;
    private static string Western(ReadOnlySpan<byte> bytes) { var s = new StringBuilder(bytes.Length); foreach (var b in bytes) s.Append(Western(b)); return s.ToString(); }

    /// <summary>Livro digital: páginas em um zip, na ordem que o próprio livro diz.</summary>
    public static IEnumerable<string> Epub(ZipArchive zip)
    {
        string Read(ZipArchiveEntry e) { using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return Decode(m.GetBuffer().AsSpan(0, (int)m.Length)); }
        var package = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("O livro não tem índice.");
        var text = Read(package); var root = package.FullName[..(package.FullName.LastIndexOf('/') + 1)]; var pages = new Dictionary<string, string>();
        foreach (Match m in Items().Matches(text)) if (Attribute(m.Value, "id") is { } id && Attribute(m.Value, "href") is { } href) pages[id] = root + Uri.UnescapeDataString(href);
        foreach (Match m in Order().Matches(text)) if (Attribute(m.Value, "idref") is { } id && pages.TryGetValue(id, out var page) && zip.GetEntry(page) is { } entry) yield return Html(Read(entry));
    }
    [GeneratedRegex(@"<(?:\w+:)?item\s[^>]*>", RegexOptions.None, Patience)] private static partial Regex Items();
    [GeneratedRegex(@"<(?:\w+:)?itemref\s[^>]*>", RegexOptions.None, Patience)] private static partial Regex Order();
    private static string? Attribute(string tag, string name) => Regex.Match(tag, $@"\s{name}\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(Patience)) is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;

    /// <summary>E-mail salvo (.eml): de quem, para quem, quando, o texto e só o nome dos anexos.</summary>
    public static string Mail(byte[] file)
    {
        var s = new StringBuilder(); var (head, body) = Split(Encoding.Latin1.GetString(file));
        foreach (var (key, label) in new[] { ("from", "De"), ("to", "Para"), ("cc", "Cópia"), ("date", "Data"), ("subject", "Assunto") }) if (head.TryGetValue(key, out var v)) s.Append(label).Append(": ").Append(Words(v)).Append('\n');
        var attached = new List<string>(); if (Part(head, body, attached, 0) is { } text) s.Append(text);
        if (attached.Count > 0) s.Append("\nAnexos: ").Append(string.Join(", ", attached));
        return s.ToString();
    }

    private static (Dictionary<string, string> Head, string Body) Split(string raw)
    {
        raw = raw.Replace("\r\n", "\n"); var end = raw.IndexOf("\n\n", StringComparison.Ordinal); var top = raw.StartsWith('\n') ? "" : end < 0 ? raw : raw[..end]; var head = new Dictionary<string, string>();
        foreach (var line in top.Replace("\n ", " ").Replace("\n\t", " ").Split('\n')) if (line.IndexOf(':') is > 0 and var i) head.TryAdd(line[..i].Trim().ToLowerInvariant(), line[(i + 1)..].Trim());
        return (head, raw.StartsWith('\n') ? raw[1..] : end < 0 ? "" : raw[(end + 2)..]);
    }

    private static string? Part(Dictionary<string, string> head, string body, List<string> attached, int depth)
    {
        var type = head.GetValueOrDefault("content-type", "text/plain"); var kind = type.Split(';')[0].Trim().ToLowerInvariant();
        var name = Field(head.GetValueOrDefault("content-disposition", ""), "filename") ?? Field(type, "name");
        if (name is not null || head.GetValueOrDefault("content-disposition", "").StartsWith("attachment", StringComparison.OrdinalIgnoreCase)) { attached.Add(Words(name ?? "sem nome")); return null; }
        if (kind.StartsWith("multipart/", StringComparison.Ordinal) && depth < 6 && Field(type, "boundary") is { Length: > 0 } mark)
        {
            var parts = ("\n" + body).Split("\n--" + mark).Skip(1).TakeWhile(p => !p.StartsWith("--", StringComparison.Ordinal)).Select(p => Split(p[(p.IndexOf('\n') + 1)..])).ToArray();
            // "alternative" é a mesma mensagem em dois formatos: basta a mais simples.
            if (kind == "multipart/alternative" && Array.FindIndex(parts, p => p.Head.GetValueOrDefault("content-type", "text/plain").StartsWith("text/plain", StringComparison.OrdinalIgnoreCase)) is >= 0 and var i && Part(parts[i].Head, parts[i].Body, attached, depth + 1) is { } plain && plain.Trim().Length > 0) return plain;
            return string.Join('\n', parts.Select(p => Part(p.Head, p.Body, attached, depth + 1)).OfType<string>());
        }
        if (!kind.StartsWith("text/", StringComparison.Ordinal)) return null;
        var bytes = head.GetValueOrDefault("content-transfer-encoding", "").Trim().ToLowerInvariant() switch { "base64" => Base64(body), "quoted-printable" => Quoted(body, false), _ => Encoding.Latin1.GetBytes(body) };
        var text = Decode(bytes, Field(type, "charset")); return kind == "text/html" ? Html(text) : text;
    }

    private static string? Field(string header, string name) => Regex.Match(header, $@"(?:^|[;\s]){name}\s*=\s*(?:""([^""]*)""|([^;\s]+))", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(Patience)) is { Success: true } m ? m.Groups[1].Value + m.Groups[2].Value : null;
    private static byte[] Base64(string s) { try { return Convert.FromBase64String(Spaces().Replace(s, "")); } catch (FormatException) { return []; } }
    private static byte[] Quoted(string s, bool header)
    {
        using var m = new MemoryStream(s.Length);
        for (var i = 0; i < s.Length; i++)
            if (s[i] == '=' && i + 1 < s.Length && s[i + 1] == '\n') i++;
            else if (s[i] == '=' && i + 2 < s.Length && byte.TryParse(s.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var b)) { m.WriteByte(b); i += 2; }
            else m.WriteByte(header && s[i] == '_' ? (byte)' ' : (byte)s[i]);
        return m.ToArray();
    }
    /// <summary>Acentos em cabeçalho vêm escritos como "=?utf-8?Q?reuni=C3=A3o?=".</summary>
    private static string Words(string s) => Encoded().Replace(Between().Replace(s, "?==?"), m => Decode(m.Groups[2].Value.Equals("b", StringComparison.OrdinalIgnoreCase) ? Base64(m.Groups[3].Value) : Quoted(m.Groups[3].Value, true), m.Groups[1].Value));
    [GeneratedRegex(@"=\?([^?\s]+)\?([bq])\?([^?]*)\?=", RegexOptions.IgnoreCase, Patience)] private static partial Regex Encoded();
    [GeneratedRegex(@"\?=\s+=\?", RegexOptions.None, Patience)] private static partial Regex Between();

    /// <summary>RTF: só o texto. Fontes, cores, imagens e objetos embutidos ficam de fora.</summary>
    public static string Rtf(string s)
    {
        var made = new StringBuilder(); var groups = new Stack<(bool Skip, int Unicode)>(); var skip = false; var unicode = 1; var pass = 0;
        void Put(char c) { if (pass > 0) pass--; else if (!skip) made.Append(c); }
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '{') { groups.Push((skip, unicode)); pass = 0; }
            else if (c == '}') { if (groups.Count > 0) (skip, unicode) = groups.Pop(); pass = 0; }
            else if (c is '\r' or '\n') { }
            else if (c != '\\' || i + 1 >= s.Length) Put(c);
            else if (!char.IsAsciiLetter(s[++i]))
            {
                if (s[i] == '\'' && i + 2 < s.Length && byte.TryParse(s.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var b)) { Put(Western(b)); i += 2; }
                else if (s[i] == '*') skip = true; else if (s[i] == '~') Put(' '); else if (s[i] is '\\' or '{' or '}') Put(s[i]); else if (s[i] is '\r' or '\n') Put('\n');
            }
            else
            {
                var from = i; while (i < s.Length && char.IsAsciiLetter(s[i])) i++; var word = s[from..i]; from = i; if (i < s.Length && s[i] == '-') i++; while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
                var has = int.TryParse(s.AsSpan(from, i - from), out var n); if (i >= s.Length || s[i] != ' ') i--;       // o espaço depois do comando faz parte dele
                switch (word)
                {
                    case "par" or "line" or "row" or "sect" or "page": Put('\n'); break;
                    case "tab": Put(' '); break;
                    case "cell": if (!skip) made.Append(" | "); break;
                    case "u" when has: pass = 0; Put((char)(ushort)n); pass = unicode; break;
                    case "uc" when has: unicode = Math.Clamp(n, 0, 8); break;
                    case "bin" when has: i += Math.Clamp(n, 0, s.Length); break;
                    case "endash" or "emdash": Put('-'); break;
                    case "lquote" or "rquote": Put('\''); break;
                    case "ldblquote" or "rdblquote": Put('"'); break;
                    case "bullet": Put('•'); break;
                    case "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict" or "object" or "header" or "footer" or "headerl" or "headerr" or "footerl" or "footerr": skip = true; break;
                }
            }
        }
        return made.ToString();
    }
}
