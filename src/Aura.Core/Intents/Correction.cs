using System.Text.RegularExpressions;

namespace Aura.Core.Intents;

/// <summary>"Não, eu queria o volume no máximo": a pessoa corrige o que acabou de ser feito. Daqui sai a chance de aprender.</summary>
public static partial class Correction
{
    /// <summary>O que ela queria de verdade, ou nulo se a frase não corrige nada.</summary>
    public static string? In(string said) => Fix().Match(said.Trim()) is { Success: true } m && m.Groups["y"].Value.Trim() is { Length: > 2 } y && !Refusal().IsMatch(y) ? y : null;

    /// <summary>
    /// Vale a pena oferecer para aprender: as duas frases se entendem sozinhas, fora desta conversa.
    /// "Não, o outro" só faz sentido agora.
    /// </summary>
    public static bool Teaches(string said, string meant, string tool) =>
        Learnable.Any(t => tool == t || t[^1] == '.' && tool.StartsWith(t, StringComparison.Ordinal)) && Alone(said) && Alone(meant) && In(said) is null && IntentRouter.Normalize(said) != IntentRouter.Normalize(meant);
    private static bool Alone(string s) => IntentRouter.Normalize(s) is var n && n.Length is >= 4 and <= 80 && n.Split(' ').Length is >= 2 and <= 10 && !Pointing().IsMatch(n) && !Answer().IsMatch(n);

    // Só o que mostra ou se desfaz. Fechar, instalar, apagar, guardar e mexer em quadro não viram atalho por engano.
    private static readonly string[] Learnable = ["programs.open", "folders.open", "files.find", "settings.open", "windows.focus", "windows.list", "windows.desktop", "windows.minimize", "windows.maximize", "media.", "volume.", "system.overview", "system.temperature", "system.processes", "system.disks", "system.incidents", "system.diagnose", "news.today", "weather.now", "map.show", "map.near", "map.route", "ui.", "work.show", "work.advise", "day.brief", "project.summary", "reminder.list", "document.read", "clock.now", "world.time"];

    // Depois do "não" precisa de pausa ou de "eu": "não quero sair" e "não era para abrir" são recusas, não correções.
    [GeneratedRegex(@"^(?:aura\W+)?(?:(?:(?:não|nao|no|nope|errado|wrong)(?:[,.;!]+\s*|\s+(?=eu\s|i\s)))*(?:(?:não|nao) (?:era|foi|é|e) (?:isso|esse|essa)(?: que eu (?:pedi|queria|quis|falei|disse))?[,.;!]*\s*|nada disso[,.;!]*\s*|(?:that's )?not what i (?:meant|said|asked)(?: for)?[,.;!]*\s*)?)(?<!^)(?:(?:mas |e |but )?(?:(?:eu )?(?:queria|quero|quis|pedi|falei|disse|(?:es)?tava falando)|era|é|i (?:wanted|meant|said|asked)(?: for)?)\s+)(?:(?:dizer|falar|que (?:você|voce|vc)|pra (?:você|voce|vc)|para (?:você|voce)|pra|para|que era|é|que|you to|for you to|to)\s+)*(?<y>.+?)[.!]*$|^(?:aura\W+)?(?:eu )?(?:quis|queria) dizer\s+(?:(?:que|para|pra)\s+)?(?<y>.+?)[.!]*$|^(?:aura\W+)?i meant\s+(?<y>.+?)[.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fix();
    [GeneratedRegex(@"^(?:nada|isso|so isso|só isso|nothing|that)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Refusal();
    [GeneratedRegex("^(?:sim|nao|yes|no)\\b", RegexOptions.CultureInvariant)] private static partial Regex Answer();
    [GeneratedRegex(@"\b(?:isso|isto|esse|essa|este|esta|esses|essas|aquele|aquela|aquilo|ele|ela|eles|elas|outro|outra|primeiro|segundo|terceiro|ultimo|ultima|mesmo|mesma|de novo|this|that|it|other|first|second|last|again)\b", RegexOptions.CultureInvariant)] private static partial Regex Pointing();
}
