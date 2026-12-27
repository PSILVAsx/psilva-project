using System.Text.RegularExpressions;
using Aura.Core.World;

namespace Aura.Core.Mail;

/// <summary>E-mail em HTML vira texto com as linhas no lugar: sem elas, uma senha em qualquer ponto apagaria o e-mail inteiro.</summary>
internal static partial class MailText
{
    public static string FromHtml(string html, int most = 60_000)
    {
        var lines = Breaks().Split(Inline().Replace(Hidden().Replace(html, " "), "")).Select(l => Rss.Plain(l, 8000)); var text = string.Join('\n', lines); text = Empty().Replace(text, "\n\n").Trim();
        return text.Length <= most ? text : text[..most];
    }
    [GeneratedRegex(@"<(script|style|head|title)\b.*?</\1\s*>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Hidden();
    [GeneratedRegex(@"</?(?:b|i|u|em|strong|span|a|font|small|mark)(?:\s[^>]{0,2000})?>", RegexOptions.IgnoreCase)] private static partial Regex Inline();
    [GeneratedRegex(@"<(?:br|/p|/div|/tr|/li|/h[1-6]|/table|hr)\b[^>]{0,2000}>", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)] private static partial Regex Breaks();
    [GeneratedRegex(@"\n\s*\n\s*")] private static partial Regex Empty();
}
