using System.Globalization;
using System.Text.RegularExpressions;
using Aura.Core;

namespace Aura.Voice;

/// <summary>Prepara o texto para ser lido em voz alta: números por extenso e siglas soletradas em português.</summary>
internal static partial class Pronunciation
{
    private static readonly (Regex Pattern, string Say)[] Portuguese =
    [
        // Nomes de programas que saíam errados quando lidos como escritos.
        (W(@"\bVLC\b"), "vê éle cê"), (W(@"\bOBS\b"), "ó bê ésse"), (W(@"\bSteam\b"), "Istím"), (W(@"\bNotepad\b"), "Nôutpéd"), (W(@"\bPowerPoint\b"), "Páuer Póint"), (W(@"\bVisual Studio Code\b"), "Vísual Stúdio Côud"), (W(@"\bWinGet\b"), "Uin Guét"),
        (W(@"\bWindows\b"), "Uíndous"), (W(@"\bPawnIO\b"), "Pón Ái Ôu"), (W(@"\bSSDs\b"), "ésse ésse dês"), (W(@"\bSSD\b"), "ésse ésse dê"), (W(@"\bHD\b"), "agá dê"),
        (W(@"\bCPU\b"), "cê pê ú"), (W(@"\bGPU\b"), "gê pê ú"), (W(@"\bRAM\b"), "rã"), (W(@"\bSMART\b"), "ismárt"), (W(@"\bXMP\b"), "xis ême pê"), (W(@"\bdriver(s?)\b"), "dráiver$1"), (W(@"\bbackup\b"), "becápe"),
        (W(@"(?<=\d) ?°C\b"), " graus"), (W(@"(?<=\d) ?%"), " por cento"), (W(@"(?<=\d) ?GB\b"), " gigabytes"), (W(@"\.exe\b"), ""),
    ];
    private static readonly (Regex Pattern, string Say)[] English =
        [(W(@"(?<=\d) ?°C\b"), " degrees"), (W(@"(?<=\d) ?%"), " percent"), (W(@"(?<=\d) ?GB\b"), " gigabytes"), (W(@"\.exe\b"), "")];

    public static string Prepare(string text, string language)
    {
        foreach (var (pattern, say) in language == Lang.English ? English : Portuguese) text = pattern.Replace(text, say);
        if (language == Lang.English) return text;
        text = DateAndTime().Replace(text, m => $"dia {m.Groups["d"].Value} de {Lang.Culture(Lang.Portuguese).DateTimeFormat.GetMonthName(int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture))}, {Clock(m.Groups["h"].Value, m.Groups["min"].Value)}");
        text = Feminine().Replace(text, m => Agree(Spell(m.Groups["n"].Value)) + " " + m.Groups["what"].Value);
        return Number().Replace(text, m => Spell(m.Value));
    }

    private static string Clock(string hour, string minute)
    {
        int h = int.Parse(hour, CultureInfo.InvariantCulture), min = int.Parse(minute, CultureInfo.InvariantCulture);
        return (h == 1 ? "à uma" : "às " + Agree(Words(h))) + (min == 0 ? "" : " e " + Words(min));
    }
    // "duas vezes", "vinte e uma horas": o número concorda com a palavra.
    private static string Agree(string words) => TrailingOne().Replace(words, m => m.Value == "um" ? "uma" : "duas");

    private static string Spell(string number)
    {
        var parts = number.Replace(".", "").Split(',');
        if (parts[0].Length > 9) return number;
        var text = Words(long.Parse(parts[0], CultureInfo.InvariantCulture));
        return parts.Length == 1 ? text : $"{text} vírgula {string.Join(' ', parts[1].TakeWhile(c => c == '0').Select(_ => "zero"))} {(parts[1].TrimStart('0') is { Length: > 0 } r ? Words(long.Parse(r[..Math.Min(9, r.Length)], CultureInfo.InvariantCulture)) : "")}".Replace("  ", " ").Trim();
    }

    private static readonly string[] Units = ["zero", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze", "catorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove"];
    private static readonly string[] Tens = ["", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa"];
    private static readonly string[] Hundreds = ["", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos"];

    internal static string Words(long n) => n switch
    {
        < 20 => Units[n],
        < 100 => Tens[n / 10] + (n % 10 == 0 ? "" : " e " + Units[n % 10]),
        100 => "cem",
        < 1000 => Hundreds[n / 100] + (n % 100 == 0 ? "" : " e " + Words(n % 100)),
        < 1_000_000 => (n / 1000 == 1 ? "mil" : Words(n / 1000) + " mil") + Join(n % 1000),
        _ => Words(n / 1_000_000) + (n / 1_000_000 == 1 ? " milhão" : " milhões") + Join(n % 1_000_000),
    };
    private static string Join(long rest) => rest == 0 ? "" : (rest < 100 || rest % 100 == 0 ? " e " : " ") + Words(rest);

    private static Regex W(string p) => new(p, RegexOptions.CultureInvariant);
    [GeneratedRegex(@"(em )?\b(?<d>\d{1,2})/(?<m>0?[1-9]|1[0-2]) (?<h>\d{1,2}):(?<min>\d{2})\b", RegexOptions.CultureInvariant)] private static partial Regex DateAndTime();
    [GeneratedRegex(@"(?<![\d,])(?<n>\d+(\.\d{3})*) (?<what>vez(es)?|horas?|ventoinhas?|notícias?|mensagens|mensagem|pessoas?|ações|cotas?)\b", RegexOptions.CultureInvariant)] private static partial Regex Feminine();
    [GeneratedRegex(@"\b(um|dois)$", RegexOptions.CultureInvariant)] private static partial Regex TrailingOne();
    [GeneratedRegex(@"\d+(\.\d{3})*(,\d+)?")] private static partial Regex Number();
}
