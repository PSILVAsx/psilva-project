using System.Text.RegularExpressions;
using Aura.Core.Intents;

namespace Aura.Core.Care;

/// <param name="Code">Nome do registro no Windows: é por ele, e não por um comando, que o WinGet desinstala.</param>
/// <param name="LastUse">Nulo: o Windows não guardou quando foi aberto. Não quer dizer que nunca foi.</param>
public sealed record InstalledProgram(string Name, string Code, string? Publisher, double SizeMb, DateTime? Installed, DateTime? LastUse);
/// <param name="Signed">Tem assinatura digital válida de um fabricante. Nulo: não deu para conferir.</param>
public sealed record RunningProgram(string Name, string Path, bool? Signed, bool StartsWithWindows);
public sealed record SecurityState(string? Antivirus, bool? Active, int? DefinitionsAgeDays);

/// <summary>O que o cuidado com o computador precisa do Windows.</summary>
public interface ICaretaker
{
    IReadOnlyList<JunkPlace> Places();
    /// <summary>Se um programa com este nome de processo está aberto.</summary>
    bool Running(string process);
    (long Bytes, long Items)? Bin();
    bool EmptyBin();
    Task<IReadOnlyList<InstalledProgram>> ProgramsAsync(CancellationToken cancellation);
    Task<bool> UninstallAsync(InstalledProgram program, CancellationToken cancellation);
    /// <summary>O que abre junto com o Windows.</summary>
    IReadOnlyList<string> Startup();
    Task<SecurityState> SecurityAsync(CancellationToken cancellation);
    Task<IReadOnlyList<RunningProgram>> RunningAsync(CancellationToken cancellation);
    /// <summary>Pergunta ao antivírus do Windows sobre um arquivo. true: é uma ameaça. Nulo: não respondeu.</summary>
    Task<bool?> IsThreatAsync(string path, CancellationToken cancellation);
    /// <summary>Verificação rápida do Windows Defender no computador todo. true: achou ameaça. Nulo: não rodou.</summary>
    Task<bool?> QuickScanAsync(CancellationToken cancellation);
}

public static partial class Judgement
{
    /// <summary>Peças de que o Windows, os jogos ou a própria AURA dependem. Remover quebra outra coisa, então ela não remove.</summary>
    public static bool Needed(InstalledProgram p) => Parts().IsMatch(IntentRouter.Normalize(p.Name));
    [GeneratedRegex(@"\b(?:redistributable|runtime|webview2?|driver|drivers|chipset|firmware|bios|windows|directx|net (?:framework|sdk|host|desktop)|visual c|physx|update helper|defender|antivirus|security|aura|app installer|winget|vulkan)\b")] private static partial Regex Parts();

    public enum Doubt { None, Unsigned, Temporary, Impostor }
    private static readonly string[] SystemNames = ["svchost", "lsass", "csrss", "winlogon", "services", "smss", "explorer", "taskhostw", "dwm", "spoolsv", "wininit", "runtimebroker", "conhost"];

    /// <summary>Sinal de atenção, e não acusação: quem diz se é ameaça é o antivírus.</summary>
    public static Doubt Of(RunningProgram p, string windows, IReadOnlyList<string> temporary)
    {
        bool In(string folder) => folder.Length > 0 && p.Path.StartsWith(folder.TrimEnd('\\', '/') + (folder.Contains('/') ? '/' : '\\'), StringComparison.OrdinalIgnoreCase);
        if (In(windows)) return Doubt.None;
        if (SystemNames.Contains(p.Name, StringComparer.OrdinalIgnoreCase)) return Doubt.Impostor;
        if (p.Signed != false) return Doubt.None;
        return temporary.Any(In) ? Doubt.Temporary : p.StartsWithWindows ? Doubt.Unsigned : Doubt.None;
    }
}
