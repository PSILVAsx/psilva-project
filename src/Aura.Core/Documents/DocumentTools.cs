using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Storage;
using Aura.Core.Tools;
using Aura.Core.Wealth;

namespace Aura.Core.Documents;

/// <summary>A área de transferência do Windows. Só é lida quando a pessoa pede.</summary>
public interface IClipboard
{
    string? Read();
    void Write(string text);
}

/// <summary>Lê o que está escrito em uma imagem, com o leitor que já vem no Windows. A imagem não é guardada nem sai do computador.</summary>
public interface IPictureReader
{
    /// <summary>Falso: o Windows não tem leitor para o idioma da pessoa.</summary>
    bool Ready { get; }
    Task<string> ReadFileAsync(string path, CancellationToken cancellation);
    /// <summary>Página escaneada é uma foto. Lê até <paramref name="most"/> páginas e diz quantas existem.</summary>
    Task<(string Text, int Pages)> ReadPdfAsync(string path, int most, CancellationToken cancellation);
    /// <summary>A imagem copiada (Win + Shift + S, por exemplo), ou nulo se não há uma.</summary>
    Task<string?> ReadCopiedAsync(CancellationToken cancellation);
    /// <summary>Uma única foto da janela que a pessoa está usando, só quando ela pede. Nulo se não há janela. Em Rows, o que estava na mesma altura vem na mesma linha.</summary>
    Task<(string Title, string Text, string Rows)?> ReadWindowAsync(CancellationToken cancellation);
}

/// <summary>Um texto lido, para o cérebro estudar antes de responder.</summary>
public sealed record Reading(string Title, string Text, bool Whole = true) { /** <summary>Veio de um e-mail ou de uma conversa.</summary> */ public bool Private { get; init; } /** <summary>Lido da janela aberta: é só a parte que aparece.</summary> */ public bool Visible { get; init; } /** <summary>As contas já vão prontas no texto.</summary> */ public bool Solved { get; init; } }

/// <summary>Ler um documento ou o que foi copiado, e copiar a última resposta. O texto não sai do computador nem fica guardado.</summary>
public sealed class DocumentTools(Func<FileQuery, int, CancellationToken, IReadOnlyList<FoundFile>> find, IClipboard clipboard, TimeProvider clock, IPictureReader? pictures = null)
{
    public const int MostScanned = 12;
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(30);
    private Reading? _open; private DateTimeOffset _at;
    private (string Title, DateTimeOffset At, Dictionary<string, Holding> Seen)? _wallet;

    /// <summary>O último lido, por meia hora: "e qual é o prazo?" é sobre ele.</summary>
    public Reading? Open { get { if (_open is not null && clock.GetUtcNow() - _at > Keep) _open = null; return _open; } }

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("document.read", "ler o conteúdo de um documento do computador (PDF, Word, planilha, apresentação, e-mail salvo, foto, print), do que a pessoa copiou ou do que está escrito na tela dela agora, para resumir, explicar ou responder sobre ele", Risk.ReadOnly)
        {
            Parameters = [new("from", "copied: o que ela copiou; screen: o que está escrito na tela, como um erro, um formulário, uma vaga ou a carteira de investimentos num site") { Allowed = ["file", "copied", "screen"] }, new("name", "palavra do nome do arquivo, só se a pessoa disse uma") { MaxLength = 80 }, new("kind", "tipo") { Allowed = ["pdf", "sheet", "slides", "document", "image"] }, new("when", "época") { Allowed = FileFinder.AllTimes }],
            Timeout = TimeSpan.FromSeconds(90),
        }, ReadAsync);

        yield return new DelegateTool(new("text.copy", "copiar a sua última resposta, para a pessoa colar em outro programa", Risk.Reversible), c => new(true, "")
        {
            WithLast = text => { clipboard.Write(text); return new(true, c.Say("Copiado. É só colar.", "Copied. Just paste it.")); },
        });
    }

    private static ToolResult NoReader(ToolContext c) => new(false, c.Say("O Windows deste computador não tem o leitor de imagens do seu idioma. Ele fica nas Configurações, em Hora e idioma, nas opções do idioma.", "This Windows has no text reader for your language. It's in Settings, Time and language, under your language's options."));

    private async Task<ToolResult> ReadAsync(ToolContext c, CancellationToken cancellation)
    {
        if (c.Text("from") == "screen")
        {
            if (pictures is not { Ready: true }) return NoReader(c);
            if (await pictures.ReadWindowAsync(cancellation) is not { } seen) return new(false, c.Say("Não há nenhuma janela aberta para eu ler.", "There's no open window for me to read."));
            if (Wallet(c, seen.Title, seen.Rows) is { } wallet) return wallet;
            return seen.Text.Count(char.IsLetterOrDigit) < 3 ? new(false, c.Say($"Olhei a janela {seen.Title}, mas não achei nada escrito.", $"I looked at the {seen.Title} window, but found nothing written.")) : Study(c, new(c.Say($"janela {seen.Title}", $"{seen.Title} window"), seen.Text) { Visible = true }, null);
        }
        string? name = c.Text("name"), kind = c.Text("kind"), when = c.Text("when"); var pointed = name is not null || kind is not null || when is not null;
        if (c.Text("from") == "copied" || !pointed && Open is null)
        {
            if (clipboard.Read() is { } copied && copied.Trim() is { Length: > 0 } text) return Study(c, new(c.Say("texto copiado", "copied text"), text.Length <= DocumentReader.MostLetters ? text : text[..DocumentReader.MostLetters], text.Length <= DocumentReader.MostLetters), null);
            if (pictures is { Ready: true } && await pictures.ReadCopiedAsync(cancellation) is { } image)
                return image.Count(char.IsLetterOrDigit) < 3 ? new(false, c.Say("A imagem copiada não tem nada escrito que eu consiga ler.", "The copied image has no text I can read.")) : Study(c, new(c.Say("imagem copiada", "copied image"), image), null);
            return new(false, c.Text("from") == "copied" ? c.Say("Não há nada copiado que eu consiga ler. Selecione o texto, aperte Control C e me peça de novo.", "There's nothing copied that I can read. Select it, press Control C and ask me again.")
                : c.Say("Qual documento? Diga uma palavra do nome dele, ou copie o texto e peça de novo.", "Which document? Tell me a word from its name, or copy the text and ask again."));
        }
        if (!pointed) return Study(c, Open!, null);

        var found = find(new(name, kind, when), 20, cancellation);
        if (found.Count == 0) return new(false, name is not null ? c.Say($"Não achei nenhum documento com o nome {name} nas suas pastas.", $"I found no document called {name} in your folders.") : c.Say("Não achei esse documento nas suas pastas.", "I couldn't find that document in your folders."));
        if (found.FirstOrDefault(f => !f.IsFolder && (DocumentReader.Can(f.Path) || DocumentReader.IsPicture(f.Path))) is not { } file)
            return new(false, c.Say($"Achei {found[0].Name}, mas esse tipo de arquivo eu não consigo ler. Leio PDF, Word, Excel, PowerPoint, e-mail salvo, texto e foto.", $"I found {found[0].Name}, but I can't read that kind of file. I read PDF, Word, Excel, PowerPoint, saved e-mail, text and photos."));
        try
        {
            var picture = DocumentReader.IsPicture(file.Path); if (picture && pictures is not { Ready: true }) return NoReader(c);
            var read = picture ? new(await pictures!.ReadFileAsync(file.Path, cancellation), true) : DocumentReader.Read(file.Path, cancellation);
            // PDF sem texto é papel escaneado: cada página é uma foto.
            if (!picture && Few(read) && Path.GetExtension(file.Path).Equals(".pdf", StringComparison.OrdinalIgnoreCase) && pictures is { Ready: true }) { var (text, pages) = await pictures.ReadPdfAsync(file.Path, MostScanned, cancellation); read = new(text, pages <= MostScanned); }
            if (picture ? read.Text.Count(char.IsLetterOrDigit) < 3 : Few(read)) return new(false, c.Say($"Abri {file.Name}, mas não achei nada escrito que eu consiga ler.", $"I opened {file.Name}, but found no text I can read."));
            return Study(c, new(Path.GetFileName(file.Path), read.Text, read.Whole), file);
        }
        catch (InvalidDataException) { return new(false, c.Say($"Achei {file.Name}, mas não consegui ler. O arquivo está protegido, estragado ou é grande demais.", $"I found {file.Name}, but couldn't read it. It's protected, damaged or too large.")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(false, c.Say($"Achei {file.Name}, mas o Windows não me deixou abrir.", $"I found {file.Name}, but Windows wouldn't let me open it.")); }
    }

    /// <summary>
    /// Uma carteira de investimentos na tela: a soma e os pesos saem do programa, e o cérebro só interpreta. Rolando a página e pedindo de novo na mesma janela,
    /// os ativos se juntam, sem contar nenhum duas vezes. Os valores são da pessoa: a fala não vai para a voz da internet.
    /// </summary>
    private ToolResult? Wallet(ToolContext c, string title, string rows)
    {
        var fresh = Holdings.Read(rows, out var unsure); var whole = Holdings.Whole(rows, fresh); if (whole is not null) (fresh, unsure) = (whole, []); if (fresh.Count < 2) return null; var now = clock.GetUtcNow();
        var seen = _wallet is { } old && old.Title == title && now - old.At < Keep ? old.Seen : new(StringComparer.Ordinal); foreach (var h in fresh) seen[h.Code] = h; _wallet = (title, now, seen);
        Holding[] all = [.. seen.Values.OrderByDescending(h => h.Value)]; var full = whole is not null && all.Length == whole.Count; string[] missing = [.. unsure.Where(u => !seen.ContainsKey(u))];
        var study = Study(c, new(c.Say($"janela {title}", $"{title} window"), Holdings.Solved(all, missing, full) + Holdings.Quiet(Holdings.Clean(rows))) { Visible = true, Private = true, Solved = true }, null);
        return new(true, Holdings.Speech(c, all, missing, full)) { Reading = study.Reading, Panel = Holdings.Panel(c, all) };
    }

    private static bool Few(DocumentText read) => read.Text.Count(char.IsLetterOrDigit) < 20;

    /// <summary>Um texto que veio de outra ferramenta, como um e-mail. Fica aberto igual a um documento.</summary>
    public ToolResult Study(ToolContext c, Reading reading) => Study(c, reading, null);

    private ToolResult Study(ToolContext c, Reading reading, FoundFile? file)
    {
        // Senha, cartão e chave de acesso nem chegam ao cérebro: a resposta é falada em voz alta.
        var safe = ReferenceEquals(reading, _open) ? reading : reading with { Text = string.Join('\n', reading.Text.Split('\n').Where(l => !Secrets.In(l))) };
        (_open, _at) = (safe, clock.GetUtcNow());
        var words = safe.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return new(true, c.Say($"Li {safe.Title}, mas para explicar o que está escrito eu preciso do meu cérebro local. Diga: baixa o cérebro.", $"I read {safe.Title}, but to explain it I need my local brain. Say: download the brain."))
        {
            Reading = safe,
            Panel = file is null ? null : new("document", c.Say("Documento", "Document"), [new RowsBlock([new(safe.Title, null, c.Say($"{words:N0} palavras, de {file.Modified.ToString("d 'de' MMMM 'de' yyyy", Lang.Culture(c.Language))}", $"{words:N0} words, from {file.Modified.ToString("MMMM d, yyyy", Lang.Culture(c.Language))}"))])]) { Source = c.Say("Lido no seu computador", "Read on your computer") },
        };
    }
}
