using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace Aura.Voice;

/// <summary>Conta do serviço oficial de fala da Microsoft (Azure Speech). A chave vem do cofre do Windows, nunca de arquivo.</summary>
public sealed partial record SpeechAccount(string Key, string Region)
{
    /// <summary>A região vira parte do endereço: só letras minúsculas e números, para a chave nunca ir a outro lugar.</summary>
    public bool Valid => Area().IsMatch(Region) && Secret().IsMatch(Key);
    [GeneratedRegex(@"\A[a-z0-9]{3,30}\z")] private static partial Regex Area();
    [GeneratedRegex(@"\A[A-Za-z0-9]{20,200}\z")] private static partial Regex Secret();
    public override string ToString() => $"SpeechAccount({Region})";          // a chave não vai parar no registro
}

/// <summary>Letras enviadas no mês. Para antes do limite gratuito: custo zero é regra, não aviso.</summary>
public sealed class MonthlyQuota(string file, int limit, TimeProvider clock)
{
    private readonly Lock _gate = new();
    public bool TryUse(int letters)
    {
        lock (_gate)
        {
            string month = clock.GetUtcNow().ToString("yyyy-MM", CultureInfo.InvariantCulture); var used = 0;
            if (File.Exists(file) && File.ReadAllText(file).Split(' ') is [var m, var n] && m == month && !int.TryParse(n, out used)) return false;
            if (used + letters > limit) return false;
            File.WriteAllText(file, $"{month} {used + letters}"); return true;
        }
    }
}

/// <summary>
/// Voz pela internet. Envia só o texto da resposta; o microfone nunca passa por aqui.
/// Devolve nulo sempre que não puder falar logo, e quem chama usa a voz local.
/// </summary>
public sealed class OnlineVoice(HttpClient http, Func<SpeechAccount?> account, MonthlyQuota quota, TimeProvider clock, Action<string> log)
{
    public const int Rate = 24000, FreeLetters = 450_000;                      // a cota gratuita é de 500 mil
    private const string Name = "en-AU-WilliamMultilingualNeural";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4), Rest = TimeSpan.FromMinutes(2), LongRest = TimeSpan.FromHours(1);
    private DateTimeOffset _restUntil;

    public bool Configured => account() is { Valid: true };

    /// <summary>Volta a tentar já. Usado quando a pessoa troca a chave.</summary>
    public void Retry() => _restUntil = default;

    /// <summary>Abre a ligação com o serviço assim que ela é chamada: o aperto de mão seguro custava o começo da primeira frase. Não leva chave nem texto.</summary>
    public async Task WarmAsync()
    {
        if (clock.GetUtcNow() < _restUntil || account() is not { Valid: true } a) return;
        try { using var limit = new CancellationTokenSource(Patience); using var hello = new HttpRequestMessage(HttpMethod.Head, $"https://{a.Region}.tts.speech.microsoft.com/"); using var _ = await http.SendAsync(hello, limit.Token); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or ObjectDisposedException) { /* só adianta: quem fala tenta de novo e trata a falha */ }
    }

    public async Task<float[]?> SynthesizeAsync(string text, string language, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(text) || clock.GetUtcNow() < _restUntil || account() is not { Valid: true } a) return null;
        try
        {
            var body = Request(text, language);
            if (!quota.TryUse(text.Length + 100)) { Pause(LongRest, "limite gratuito do mês atingido"); return null; }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(Patience);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{a.Region}.tts.speech.microsoft.com/cognitiveservices/v1") { Content = new StringContent(body, Encoding.UTF8, "application/ssml+xml") };
            request.Headers.Add("Ocp-Apim-Subscription-Key", a.Key); request.Headers.Add("X-Microsoft-OutputFormat", "raw-24khz-16bit-mono-pcm"); request.Headers.Add("User-Agent", "Aura");
            using var response = await http.SendAsync(request, limit.Token);
            if (!response.IsSuccessStatusCode)
            {
                Pause(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests ? LongRest : Rest, $"resposta {(int)response.StatusCode}");
                return null;
            }
            var samples = MemoryMarshal.Cast<byte, short>(await response.Content.ReadAsByteArrayAsync(limit.Token));
            if (samples.Length == 0) { Pause(Rest, "veio sem som"); return null; }
            var sound = new float[samples.Length]; for (var i = 0; i < sound.Length; i++) sound[i] = samples[i] / 32768f;
            return Pauses.Tighten(sound, Rate);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { Pause(Rest, "demorou demais"); return null; }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException) { Pause(Rest, e.GetType().Name); return null; }
    }

    private void Pause(TimeSpan time, string why) { _restUntil = clock.GetUtcNow() + time; log($"Voz pela internet em pausa por {time.TotalMinutes:0} min: {why}. Usando a voz local."); }

    internal static string Request(string text, string language)
    {
        var culture = language == "en" ? "en-US" : "pt-BR";
        return $"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='{culture}'><voice name='{Name}'><lang xml:lang='{culture}'><prosody rate='+15%'>{SecurityElement.Escape(text)}</prosody></lang></voice></speak>";
    }
}

/// <summary>Encurta silêncios longos entre frases, para a fala soar corrida.</summary>
internal static class Pauses
{
    public static float[] Tighten(float[] x, int rate, double longest = .18)
    {
        int step = rate / 100, frames = (x.Length + step - 1) / step, half = (int)(longest * rate / 2); var loud = new double[frames];
        for (var i = 0; i < frames; i++) { var part = x.AsSpan(i * step, Math.Min(step, x.Length - i * step)); double sum = 0; foreach (var v in part) sum += v * v; loud[i] = Math.Sqrt(sum / part.Length); }
        if (frames == 0 || loud.Max() is not > 0) return x;
        var floor = loud.Max() * .012; var y = new List<float>(x.Length);
        for (int i = 0, j; i < frames; i = j)
        {
            for (j = i; j < frames && loud[j] < floor == loud[i] < floor;) j++;
            int start = i * step, end = Math.Min(j * step, x.Length);
            if (loud[i] >= floor || end - start <= 2 * half) { y.AddRange(x.AsSpan(start, end - start)); continue; }
            for (var k = 0; k < half; k++) y.Add(x[start + k] * (1 - (float)k / half));
            for (var k = 0; k < half; k++) y.Add(x[end - half + k] * ((float)k / half));
        }
        return [.. y];
    }
}
