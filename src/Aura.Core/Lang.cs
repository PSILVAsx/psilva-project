using System.Globalization;

namespace Aura.Core;

/// <summary>Idioma de uma fala. A AURA responde no idioma em que foi chamada.</summary>
public static class Lang
{
    public const string Portuguese = "pt", English = "en";

    public static string Pick(string lang, string pt, string en) => lang == English ? en : pt;
    public static CultureInfo Culture(string lang) => CultureInfo.GetCultureInfo(lang == English ? "en-US" : "pt-BR");
}
