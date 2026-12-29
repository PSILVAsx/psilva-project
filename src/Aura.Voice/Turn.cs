using System.Text.RegularExpressions;
using Aura.Core;

namespace Aura.Voice;

/// <summary>
/// Quanto silêncio esperar antes de aceitar que a pessoa terminou. Um tempo só para tudo fazia esperar à toa depois de "abre o navegador"
/// e cortava quem parava para pensar em "marca uma reunião com a". O texto já transcrito diz em qual dos casos está.
/// </summary>
internal static partial class Turn
{
    public static double Wait(string text, string language, bool known, EarsOptions options)
    {
        var said = text.Trim(); if (said.Length == 0) return options.EndOfSpeech;
        if (Hanging(said, language)) return options.Hesitating;
        return known || Question().IsMatch(said) && said.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4 ? options.ClearEnd : options.EndOfSpeech;
    }

    /// <summary>Parou em uma palavra que pede outra depois: "lembra de comprar o".</summary>
    internal static bool Hanging(string text, string language) => (language == Lang.English ? English() : Portuguese()).IsMatch(text);

    [GeneratedRegex(@"(?:^|\s)(?:e|ou|de|do|da|dos|das|em|no|na|nos|nas|o|a|os|as|à|às|um|uma|uns|umas|com|sem|para|pra|pro|por|pelo|pela|que|se|mas|porque|quando|meu|minha|meus|minhas|seu|sua|ao|aos|entre|sobre|então|tipo|é que)[,.… ]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Portuguese();
    [GeneratedRegex(@"(?:^|\s)(?:and|or|the|an?|of|to|with|without|for|from|my|your|because|but|if|between|about|than|like)[,.… ]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex English();
    [GeneratedRegex(@"\?$|^(?:(?:e|então|aura|and|so)[, ]+)*(?:o que|como|qual|quais|quando|onde|quem|por ?que|what|how|which|when|where|who|why)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Question();
}
