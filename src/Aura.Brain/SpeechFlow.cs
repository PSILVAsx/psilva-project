using System.Text;
using System.Threading.Channels;
using Aura.Core.Assistant;
using Aura.Core.Display;

namespace Aura.Brain;

/// <summary>Tira as frases prontas de uma resposta em JSON que ainda está sendo escrita.</summary>
internal sealed class SpeechFlow(TimeProvider? clock = null) : ISpeechFlow
{
    private readonly Channel<string> _sentences = Channel.CreateUnbounded<string>(); private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<Panel?> _panel = new(TaskCreationOptions.RunContinuationsAsynchronously); private readonly CancellationTokenSource _stop = new(); private int _taken;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System; private (long At, int Letters)? _pace;

    public CancellationToken Token => _stop.Token;
    public Task Started => _started.Task;
    public Task<Panel?> Panel => _panel.Task;
    public void Cancel() => _stop.Cancel();

    /// <summary>Já saiu alguma frase da resposta. O aviso de que vai pensar não conta.</summary>
    public bool Answering => _taken > 0;
    public bool Opened { get; private set; }
    /// <summary>A resposta pode começar pela primeira parte da frase, até a vírgula. Fica desligado onde a frase inteira ainda pode ser recusada, como numa conta.</summary>
    public bool Quick { get; set; }

    /// <summary>Uma frase solta, antes da resposta: o que ela vai verificar, escrito na hora para este pedido.</summary>
    public void Open(string text) { if (Opened || Answering) return; Opened = true; _sentences.Writer.TryWrite(text); _started.TrySetResult(); }
    /// <summary>Já avisou que ia pensar e a resposta não veio pelo caminho de sempre: diz assim mesmo, em vez de ficar muda.</summary>
    public void Close(string text) { if (!Opened || Answering || text.Length == 0) return; _sentences.Writer.TryWrite(text); }

    /// <param name="json">Tudo o que o modelo escreveu até agora.</param>
    public void Feed(string json)
    {
        var (speech, closed) = Speech(json); if (_taken > speech.Length) return;
        var end = closed ? speech.Length : LastSentence(speech, _taken); if (!closed && end == 0) end = FirstPart(speech);
        if (end > _taken && LocalMind.Clean(speech[_taken..end]) is { Length: > 0 } text) { _sentences.Writer.TryWrite(text); _started.TrySetResult(); }
        _taken = Math.Max(_taken, end);
        if (closed) _sentences.Writer.TryComplete();
    }

    public void Finish(Panel? panel) { _sentences.Writer.TryComplete(); _panel.TrySetResult(panel); }

    public async Task<string?> NextAsync(CancellationToken cancellation)
    {
        if (!await _sentences.Reader.WaitToReadAsync(cancellation)) return null;
        var ready = new StringBuilder(); while (_sentences.Reader.TryRead(out var s)) ready.Append(ready.Length > 0 ? " " : "").Append(s);
        return ready.ToString();
    }

    // Um pedaço de 40 letras leva uns 2,5 s para ser falado. Só vale começar por ele se ela escreve bem mais depressa do que fala; no processador, a frase pararia no meio.
    private const int Part = 40, LettersPerSecond = 45;
    private int FirstPart(string speech)
    {
        if (!Quick || Opened || speech.Length == 0) return 0; var now = _clock.GetTimestamp(); _pace ??= (now, speech.Length);
        for (var i = Part; i < speech.Length - 1; i++)
        {
            if (speech[i] != ',' || speech[i + 1] != ' ') continue; var seconds = _clock.GetElapsedTime(_pace.Value.At, now).TotalSeconds;
            return seconds > 0 && (speech.Length - _pace.Value.Letters) / seconds >= LettersPerSecond && !LocalMind.Hedges(speech[..i]) ? i + 1 : 0;
        }
        return 0;
    }

    // Fim de frase é pontuação seguida de espaço: "2.5" e "R$ 1.000" não cortam no meio.
    private static int LastSentence(string s, int from)
    {
        for (var i = s.Length - 1; i > from; i--) if (s[i] == ' ' && s[i - 1] is ('.' or '!' or '?') && i - from >= 12) return i;
        return from;
    }

    /// <summary>As frases já inteiras da fala: um número pela metade ("vinte e") ainda não diz nada.</summary>
    internal static string Ready(string json) { var (speech, closed) = Speech(json); return closed ? speech : speech[..LastSentence(speech, 0)]; }

    /// <summary>O formato limita o tamanho da fala, e uma resposta longa parava no meio da frase: vai só até a última inteira. Tira também a chave que às vezes sobra no fim.</summary>
    internal static string Whole(string speech)
    {
        var text = speech.TrimEnd(); if (text.Length > 2 && (text[^1] is '}' or ']') && (text[^2] is '.' or '!' or '?')) text = text[..^1];
        return text.Length < 480 || text[^1] is '.' or '!' or '?' or '…' or '"' or ')' ? text : LastSentence(text, 0) is > 0 and var end ? text[..end] : text;
    }

    /// <returns>Onde começa a última frase, quando ela já foi dita igual antes; senão, 0.</returns>
    private static int Again(string text)
    {
        var from = text.Length - 2; while (from > 0 && !(text[from] == ' ' && text[from - 1] is '.' or '!' or '?')) from--;
        return from > 0 && text.Length - from - 1 >= 20 && text.IndexOf(text[(from + 1)..], StringComparison.Ordinal) < from ? from : 0;
    }

    /// <summary>O campo "speech" até onde já foi escrito, só quando a escolha foi responder.</summary>
    internal static (string Text, bool Closed) Speech(string json)
    {
        var plain = json.IndexOf("\"answer\"", StringComparison.Ordinal); if (plain is < 0 or > 40) return ("", false);
        var at = json.IndexOf("\"speech\"", plain, StringComparison.Ordinal); if (at < 0) return ("", false);
        at = json.IndexOf('"', at + 8); if (at < 0) return ("", false);
        var text = new StringBuilder();
        for (var i = at + 1; i < json.Length; i++)
        {
            if (json[i] == '"') return (Whole(text.ToString()), true);
            // A mesma frase outra vez é o começo de uma repetição sem fim: a fala acaba na primeira.
            if (json[i] == ' ' && text.Length > 0 && text[^1] is '.' or '!' or '?' && Again(text.ToString()) is > 0 and var end) return (text.ToString(0, end).TrimEnd(), true);
            if (json[i] != '\\') { text.Append(json[i]); continue; }
            if (++i >= json.Length) break;
            if (json[i] == 'u') { if (i + 4 >= json.Length || !ushort.TryParse(json.AsSpan(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out var code)) break; text.Append((char)code); i += 4; }
            else text.Append(json[i] switch { 'n' or 'r' or 't' => ' ', 'b' or 'f' => ' ', var c => c });
        }
        return (text.ToString(), false);
    }
}
