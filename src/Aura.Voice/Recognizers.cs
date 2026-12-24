using System.Text.RegularExpressions;
using Aura.Core;
using SherpaOnnx;

namespace Aura.Voice;

/// <summary>Reconhecimento de fala local, um modelo compacto por idioma, carregado só quando preciso.</summary>
public sealed partial class Recognizers : IDisposable
{
    private readonly Dictionary<string, OnDemand<OfflineRecognizer>> _byLanguage = [];

    public Recognizers(ModelStore store, TimeSpan idle, int threads)
    {
        foreach (var (lang, pack) in new[] { (Lang.Portuguese, ModelStore.HearPortuguese), (Lang.English, ModelStore.HearEnglish) })
            if (store.IsInstalled(pack)) _byLanguage[lang] = new(() => Load(store.PathOf(pack), threads), idle);
        if (_byLanguage.Count == 0) throw new InvalidOperationException("Nenhum idioma instalado para reconhecer fala.");
    }

    public IReadOnlyCollection<string> Languages => _byLanguage.Keys;
    public bool AnyLoaded => _byLanguage.Values.Any(r => r.IsLoaded);
    public Task WarmAsync(string language) => _byLanguage.TryGetValue(language, out var r) ? r.WarmAsync() : Task.CompletedTask;

    public Task<string> TranscribeAsync(float[] audio, string language, CancellationToken cancellation) =>
        _byLanguage[language].UseAsync(recognizer =>
        {
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(AudioFormat.Rate, audio);
            recognizer.Decode(stream);
            return Correct(stream.Result.Text.Trim());
        }, cancellation);

    /// <summary>
    /// Escolhe o idioma pelo que faz sentido: tenta o da conversa e só recorre ao outro
    /// se o primeiro não virar um pedido conhecido. Sem modelo extra para detectar idioma.
    /// </summary>
    public async Task<(string Text, string Language)> TranscribeAnyAsync(float[] audio, string preferred, Func<string, string, bool> understands, CancellationToken cancellation)
    {
        if (!_byLanguage.ContainsKey(preferred)) preferred = _byLanguage.Keys.First();
        var first = await TranscribeAsync(audio, preferred, cancellation);
        if (_byLanguage.Count == 1 || understands(first, preferred)) return (first, preferred);
        var other = _byLanguage.Keys.First(l => l != preferred);
        var second = await TranscribeAsync(audio, other, cancellation);
        if (understands(second, other)) return (second, other);
        return Familiarity(second, other) > Familiarity(first, preferred) + 0.15 ? (second, other) : (first, preferred);
    }

    /// <summary>Proporção de palavras muito comuns do idioma: baixa quando o modelo ouviu outra língua.</summary>
    internal static double Familiarity(string text, string language)
    {
        var words = text.ToLowerInvariant().Split([' ', ',', '.', '?', '!'], StringSplitOptions.RemoveEmptyEntries);
        var common = language == Lang.English ? CommonEnglish : CommonPortuguese;
        return words.Length == 0 ? 0 : (double)words.Count(common.Contains) / words.Length;
    }
    private static readonly HashSet<string> CommonPortuguese = [.. "a o as os um uma de do da dos das no na nos nas em e é que qual quais como quando onde quem por para pra com sem não sim meu minha meus minhas eu você ele ela está tá estão foi tem ter houve algum alguma mais muito me se ao isso esse essa quanto quero pode fazer".Split(' ')];
    private static readonly HashSet<string> CommonEnglish = [.. "the a an of to in on is are was were be i you he she it we they my your what which who when where how why and or not no yes do does did can could will would have has any some this that with for from me show tell please much many".Split(' ')];

    // Termos técnicos que os modelos de fala ouvem de um jeito próprio.
    internal static string Correct(string text)
    {
        text = Windows().Replace(text, "Windows");
        text = Ssd().Replace(text, "SSD");
        return text;
    }
    [GeneratedRegex(@"\b(mundo ?os|mundo dos|mundoos|u[ií]ndo[uw]?s|vindo[uw]s|windo[uw]?s)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Windows();
    [GeneratedRegex(@"\b(esse|s)[ -](esse|s)[ -](dê|de|d)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Ssd();

    private static OfflineRecognizer Load(string folder, int threads)
    {
        var c = new OfflineRecognizerConfig();
        c.ModelConfig.Transducer.Encoder = Path.Combine(folder, "encoder.int8.onnx");
        c.ModelConfig.Transducer.Decoder = Path.Combine(folder, "decoder.int8.onnx");
        c.ModelConfig.Transducer.Joiner = Path.Combine(folder, "joiner.int8.onnx");
        c.ModelConfig.Tokens = Path.Combine(folder, "tokens.txt");
        c.ModelConfig.ModelType = "nemo_transducer"; c.ModelConfig.NumThreads = threads; c.ModelConfig.Debug = 0;
        return new OfflineRecognizer(c);
    }

    public void Dispose() { foreach (var r in _byLanguage.Values) r.Dispose(); }
}
