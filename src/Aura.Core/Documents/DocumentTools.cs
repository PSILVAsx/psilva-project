using Aura.Core.Desktop;
using Aura.Core.Display;
using Aura.Core.Storage;
using Aura.Core.Tools;

namespace Aura.Core.Documents;

/// <summary>A área de transferência do Windows. Só é lida quando a pessoa pede.</summary>
public interface IClipboard
{
    string? Read();
    void Write(string text);
}

/// <summary>Um texto lido, para o cérebro estudar antes de responder.</summary>
public sealed record Reading(string Title, string Text, bool Whole = true);

/// <summary>Ler um documento ou o que foi copiado, e copiar a última resposta. O texto não sai do computador nem fica guardado.</summary>
public sealed class DocumentTools(Func<FileQuery, int, CancellationToken, IReadOnlyList<FoundFile>> find, IClipboard clipboard, TimeProvider clock)
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(30);
    private Reading? _open; private DateTimeOffset _at;

    /// <summary>O último lido, por meia hora: "e qual é o prazo?" é sobre ele.</summary>
    public Reading? Open { get { if (_open is not null && clock.GetUtcNow() - _at > Keep) _open = null; return _open; } }

    public IEnumerable<ITool> Create()
    {
        yield return new DelegateTool(new("document.read", "ler o conteúdo de um documento do computador (PDF, Word, planilha, apresentação, texto) ou do texto que a pessoa copiou, para resumir, explicar ou responder sobre ele", Risk.ReadOnly)
        {
            Parameters = [new("from", "copied se é o texto que ela copiou") { Allowed = ["file", "copied"] }, new("name", "palavra do nome do arquivo, só se a pessoa disse uma") { MaxLength = 80 }, new("kind", "tipo") { Allowed = ["pdf", "sheet", "slides", "document"] }, new("when", "época") { Allowed = FileFinder.AllTimes }],
            Timeout = TimeSpan.FromSeconds(60),
        }, (c, ct) => Task.FromResult(Read(c, ct)));

        yield return new DelegateTool(new("text.copy", "copiar a sua última resposta, para a pessoa colar em outro programa", Risk.Reversible), c => new(true, "")
        {
            WithLast = text => { clipboard.Write(text); return new(true, c.Say("Copiado. É só colar.", "Copied. Just paste it.")); },
        });
    }

    private ToolResult Read(ToolContext c, CancellationToken cancellation)
    {
        string? name = c.Text("name"), kind = c.Text("kind"), when = c.Text("when"); var pointed = name is not null || kind is not null || when is not null;
        if (c.Text("from") == "copied" || !pointed && Open is null)
        {
            if (clipboard.Read() is { } copied && copied.Trim() is { Length: > 0 } text) return Study(c, new(c.Say("texto copiado", "copied text"), text.Length <= DocumentReader.MostLetters ? text : text[..DocumentReader.MostLetters], text.Length <= DocumentReader.MostLetters), null);
            return new(false, c.Text("from") == "copied" ? c.Say("Não há texto copiado. Selecione o texto, aperte Control C e me peça de novo.", "There's no copied text. Select it, press Control C and ask me again.")
                : c.Say("Qual documento? Diga uma palavra do nome dele, ou copie o texto e peça de novo.", "Which document? Tell me a word from its name, or copy the text and ask again."));
        }
        if (!pointed) return Study(c, Open!, null);

        var found = find(new(name, kind, when), 20, cancellation);
        if (found.Count == 0) return new(false, name is not null ? c.Say($"Não achei nenhum documento com o nome {name} nas suas pastas.", $"I found no document called {name} in your folders.") : c.Say("Não achei esse documento nas suas pastas.", "I couldn't find that document in your folders."));
        if (found.FirstOrDefault(f => !f.IsFolder && DocumentReader.Can(f.Path)) is not { } file)
            return new(false, c.Say($"Achei {found[0].Name}, mas esse tipo de arquivo eu não consigo ler. Leio PDF, Word, Excel, PowerPoint e texto.", $"I found {found[0].Name}, but I can't read that kind of file. I read PDF, Word, Excel, PowerPoint and text."));
        try
        {
            var read = DocumentReader.Read(file.Path, cancellation);
            if (read.Text.Count(char.IsLetterOrDigit) < 20) return new(false, c.Say($"Abri {file.Name}, mas não há texto nele. Deve ser uma imagem escaneada, e isso eu ainda não leio.", $"I opened {file.Name}, but there's no text in it. It's probably a scanned image, which I can't read yet."));
            return Study(c, new(Path.GetFileName(file.Path), read.Text, read.Whole), file);
        }
        catch (InvalidDataException) { return new(false, c.Say($"Achei {file.Name}, mas não consegui ler. O arquivo está protegido, estragado ou é grande demais.", $"I found {file.Name}, but couldn't read it. It's protected, damaged or too large.")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(false, c.Say($"Achei {file.Name}, mas o Windows não me deixou abrir.", $"I found {file.Name}, but Windows wouldn't let me open it.")); }
    }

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
