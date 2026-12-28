using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Aura.Core.Intents;

namespace Aura.Core.Desktop;

/// <summary>
/// Compara um nome falado com nomes escritos. O reconhecedor em português escreve "Spotify" como
/// "espotifai" e "Discord" como "discorde"; por isso a comparação é pelo som aproximado, não pela grafia.
/// </summary>
public static partial class NameMatcher
{
    public const double Enough = 0.77, Clear = 0.05;

    public sealed record Ranked<T>(T Item, double Score);

    /// <summary>Os candidatos parecidos o bastante, do melhor para o pior.</summary>
    /// <summary>"Navegador" é o que o programa faz, não o nome dele.</summary>
    public static readonly string[] Browsers = ["Google Chrome", "Mozilla Firefox", "Firefox", "Brave", "Opera", "Vivaldi", "Microsoft Edge"];
    public static bool Browser(string spoken) => Intents.IntentRouter.Normalize(spoken) is "navegador" or "navegador de internet" or "browser" or "web browser" or "internet";

    public static IReadOnlyList<Ranked<T>> Rank<T>(string spoken, IEnumerable<T> items, Func<T, string> name)
    {
        var said = Words(spoken); if (said.Length == 0) return [];
        return [.. items.Select(i => new Ranked<T>(i, Score(said, Words(name(i))))).Where(r => r.Score >= Enough).OrderByDescending(r => r.Score).ThenBy(r => name(r.Item).Length)];
    }

    /// <summary>De 0 a 1. Aceita só uma parte do nome ("chrome" para "Google Chrome"), com pequeno desconto.</summary>
    public static double Score(string spoken, string name) => Score(Words(spoken), Words(name));

    private static double Score(string[] said, string[] name)
    {
        // O fabricante sozinho não identifica nada: "Microsoft Edge" não pode virar "Microsoft Teams".
        said = Without(said, Vendors); name = Without(name, Vendors);
        if (said.Length == 0 || name.Length == 0) return 0;
        var whole = string.Concat(said); var best = Similarity(whole, string.Concat(name));
        // Qualquer trecho seguido do nome; o desconto cresce com o que ficou de fora.
        for (var start = 0; start < name.Length; start++)
            for (var end = start + 1; end <= name.Length; end++)
            {
                if (end - start == name.Length) continue;
                var part = string.Concat(name[start..end]);
                if (part.Length < 3) continue;
                var missing = name.Where((w, i) => (i < start || i >= end) && !Fillers.Contains(w)).Count();
                best = Math.Max(best, Similarity(whole, part) - 0.02 - 0.03 * Math.Min(4, missing));
            }
        return best;
    }

    private static readonly HashSet<string> Vendors = ["google", "microsoft", "adobe", "mozilla"], Fillers = ["studio", "app", "desktop", "launcher", "x64", "de", "do", "da"];
    private static string[] Without(string[] words, HashSet<string> drop) => words.Length > 1 ? [.. words.Where(w => !drop.Contains(w))] : words;
    private static string[] Words(string text) => [.. IntentRouter.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Spelled.GetValueOrDefault(w, w))];

    // Siglas e números como são ditos e ouvidos em português, levados à mesma forma dos dois lados.
    private static readonly Dictionary<string, string> Spelled = new(StringComparer.Ordinal)
    { ["7"] = "sete", ["obs"] = "ob", ["obe"] = "ob", ["vlc"] = "velice", ["velic"] = "velice", ["ceu"] = "excel", ["icel"] = "excel", ["tim"] = "steam", ["istim"] = "steam", ["whats"] = "whatsapp", ["zap"] = "whatsapp", ["insta"] = "instagram", ["vscode"] = "visualstudiocode" };

    internal static double Similarity(string a, string b)
    {
        if (a == b) return 1;
        string ka = Sound(a), kb = Sound(b);
        double written = Ratio(a, b), heard = ka == kb ? 0.98 : Ratio(ka, kb);
        return Math.Max(written, heard * 0.98);
    }

    private static double Ratio(string a, string b) => a.Length == 0 || b.Length == 0 ? 0 : 1 - (double)Distance(a, b) / Math.Max(a.Length, b.Length);

    private static int Distance(string a, string b)
    {
        var row = new int[b.Length + 1]; for (var j = 0; j <= b.Length; j++) row[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var corner = row[0]; row[0] = i;
            for (var j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }

    private static readonly ConcurrentDictionary<string, string> Keys = new();
    /// <summary>Chave de som: une grafias inglesas e portuguesas do mesmo som.</summary>
    internal static string Sound(string word)
    {
        if (Keys.Count > 20_000) Keys.Clear();
        return Keys.GetOrAdd(word, static w =>
        {
            foreach (var (pattern, to) in Sounds) w = pattern.Replace(w, to);
            var s = new StringBuilder(w.Length);
            foreach (var c in w) if (s.Length == 0 || s[^1] != c) s.Append(c);      // letras dobradas
            return s.ToString();
        });
    }

    // A ordem importa: dos sons de várias letras para os de uma só.
    private static readonly (Regex, string)[] Sounds =
    [
        (new("tion"), "xon"), (new("ph"), "f"), (new("ch(?=[rlaou])"), "k"), (new("[sc]h"), "x"), (new("th"), "t"), (new("ck"), "k"), (new("qu(?=[ei])"), "k"), (new("ght"), "t"),
        (new("dg(?=e)"), "j"), (new("g(?=[eiy])"), "j"), (new("c(?=[eiy])"), "s"), (new("[cq]"), "k"), (new("ee|ea(?=[^u])"), "i"), (new("oo"), "u"), (new("ai|ay|ei"), "e"),
        (new("w"), "u"), (new("y"), "i"), (new("z"), "s"), (new("h"), ""), (new("m(?=$|[^aeiou])"), "n"), (new("^s(?=[^aeiou])"), "es"), (new("(?<=[^aeiou])[ei]$"), ""), (new("[lu]$"), "u"),
    ];
}

/// <summary>Programas muito pedidos. Servem para a escuta acertar o nome; a existência e a origem são sempre conferidas depois.</summary>
public static class PopularPrograms
{
    public static readonly string[] Names =
    [
        "Google Chrome", "Firefox", "Brave", "Opera", "Microsoft Edge", "Spotify", "Discord", "WhatsApp", "Telegram", "Zoom", "Microsoft Teams", "Skype", "Slack",
        "Steam", "Epic Games", "GOG Galaxy", "Battle Net", "Minecraft", "Roblox", "Valorant", "League of Legends", "Fortnite", "GeForce Now",
        "Word", "Excel", "PowerPoint", "Outlook", "OneNote", "LibreOffice", "Notion", "Obsidian", "Adobe Reader", "Foxit Reader",
        "Photoshop", "Premiere", "GIMP", "Inkscape", "Krita", "Blender", "Canva", "CapCut", "DaVinci Resolve", "OBS Studio", "Audacity", "HandBrake", "VLC",
        "Visual Studio Code", "Visual Studio", "Git", "GitHub Desktop", "Python", "Docker Desktop", "PowerToys", "WinRAR", "Notepad", "Everything", "qBittorrent", "Google Drive", "Dropbox", "AnyDesk", "TeamViewer", "MSI Afterburner", "HWMonitor",
    ];
}
