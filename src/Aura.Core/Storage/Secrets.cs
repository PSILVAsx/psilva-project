using System.Text.RegularExpressions;

namespace Aura.Core.Storage;

/// <summary>Reconhece senha, cartão, CPF e chave de acesso para nunca guardar. Na dúvida, recusa.</summary>
public static partial class Secrets
{
    public static bool In(string text)
    {
        if (Keys().IsMatch(text)) return true;
        if (Word().Match(text) is { Success: true } w && (Told().IsMatch(text[w.Index..]) || text.Any(char.IsDigit))) return true;
        return Digits().Matches(text).Select(m => string.Concat(m.Value.Where(char.IsDigit))).Any(d => d.Length is >= 13 and <= 19 && Luhn(d) || d.Length == 11 && Cpf(d));
    }

    private static bool Luhn(string d) => d.Reverse().Select((c, i) => (c - '0') * (i % 2 + 1)).Sum(n => n > 9 ? n - 9 : n) % 10 == 0;
    private static bool Cpf(string d)
    {
        if (d.Distinct().Count() == 1) return false;
        int Check(int n) => Enumerable.Range(0, n).Sum(i => (d[i] - '0') * (n + 1 - i)) * 10 % 11 % 10;
        return Check(9) == d[9] - '0' && Check(10) == d[10] - '0';
    }

    [GeneratedRegex(@"\b(senhas?|palavra[- ]passe|passwords?|passcode|pin|cvv|cvc|c[oó]digo de (seguran[cç]a|verifica[cç][aã]o|acesso)|chave (de|da) (api|acesso)|token|api key|secret key)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Word();
    [GeneratedRegex(@"[:=]|(?<!\w)(é|eh|e|is|são|sao|era|agora)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Told();
    [GeneratedRegex(@"\b(sk-[\w-]{8,}|gh[pousr]_\w{16,}|github_pat_\w+|AKIA[A-Z0-9]{12,}|AIza[\w-]{20,}|xox[abp]-[\w-]+|eyJ[\w-]{10,}\.[\w.-]+)|-----BEGIN", RegexOptions.CultureInvariant)] private static partial Regex Keys();
    [GeneratedRegex(@"\d(?:[ .\-/]?\d){10,18}")] private static partial Regex Digits();
}
