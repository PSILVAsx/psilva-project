using System.Text.RegularExpressions;

namespace Aura.Core.Desktop;

/// <summary>Páginas das Configurações do Windows que podem ser abertas. Lista fechada: a fala só escolhe um item dela.</summary>
public static class SettingsPages
{
    private static readonly (string Page, string Words)[] Map =
    [
        ("sound", "som|audio|volume|sound"), ("bluetooth", "bluetooth|blutufe|blutuf"), ("network-status", "internet|rede|network"), ("network-wifi", "wi ?fi"), ("display", "tela|monitor|resolucao|video|display|screen"),
        ("windowsupdate", "atualizac\\w+|windows update|updates?"), ("startupapps", "inicializacao|startup"), ("appsfeatures", "aplicativos|programas|apps"), ("storagesense", "armazenamento|disco|storage"), ("privacy-microphone", "microfone|microphone"),
        ("powersleep", "energia|bateria|suspensao|power|sleep|battery"), ("notifications", "notificac\\w+|notifications?"), ("personalization-background", "papel de parede|fundo|wallpaper|background"), ("personalization", "aparencia|tema|cores|personaliz\\w+|theme"),
        ("mousetouchpad", "mouse"), ("printers", "impressoras?|printers?"), ("dateandtime", "data|hora|date|time"), ("regionlanguage", "idioma|lingua|regiao|language|region"), ("privacy", "privacidade|privacy"), ("gaming-gamemode", "jogos?|gam\\w+"),
    ];
    public const string Home = "home";
    public static IReadOnlyList<string> All { get; } = [Home, .. Map.Select(m => m.Page)];
    public static string Find(string words) => Map.FirstOrDefault(m => Regex.IsMatch(words, $@"\b(?:{m.Words})\b", RegexOptions.CultureInvariant)).Page ?? Home;
}
