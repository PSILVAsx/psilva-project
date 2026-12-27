using Aura.Core.Display;

namespace Aura.Core.Tools;

/// <summary>Uma parte da AURA no disco.</summary>
public sealed record DiskPart(string Portuguese, string English, string Place)
{
    /// <summary>Uma pasta de dentro que é contada à parte: os dados podem morar na pasta do programa.</summary>
    public string? Except { get; init; }
    public long Bytes => SpaceTools.SizeOf(Place) - (Except is { } e && Path.GetFullPath(e).StartsWith(Path.GetFullPath(Place) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? SpaceTools.SizeOf(e) : 0);
}

/// <summary>Quanto ela mesma ocupa no disco, e a limpeza do que sobrou de versões anteriores.</summary>
public static class SpaceTools
{
    public static ITool Create(IReadOnlyList<DiskPart> parts, Func<long> tidy) => new DelegateTool(new("aura.space", "dizer quanto espaço em disco a própria AURA ocupa e limpar as sobras dela", Risk.Reversible) { Timeout = TimeSpan.FromSeconds(30) }, c =>
    {
        var freed = tidy(); var sizes = parts.Select(p => (Name: c.Say(p.Portuguese, p.English), p.Bytes)).Where(p => p.Bytes > 0).OrderByDescending(p => p.Bytes).ToArray(); var all = sizes.Sum(p => p.Bytes);
        var extra = freed >= 1_000_000 ? c.Say($" Acabei de limpar {Size(freed, "pt")} de sobras.", $" I just cleaned up {Size(freed, "en")} of leftovers.") : "";
        return new(true, c.Say($"Eu ocupo {Size(all, "pt", spoken: true)}{(sizes.Length > 0 ? $", e a maior parte é {sizes[0].Name.ToLowerInvariant()}" : "")}.", $"I take up {Size(all, "en", spoken: true)}{(sizes.Length > 0 ? $", mostly {sizes[0].Name.ToLowerInvariant()}" : "")}.") + extra)
        { Panel = new("space", c.Say("Meu espaço no disco", "My disk space"), [new RowsBlock([.. sizes.Select(s => new Row(s.Name, Size(s.Bytes, c.Language)))])]) };
    });

    /// <summary>Como medir um arquivo. No Windows, conta o espaço de verdade, já com a compressão do disco.</summary>
    public static Func<string, long> Measure { get; set; } = f => new FileInfo(f).Length;
    public static long SizeOf(string folder)
    {
        try { return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).Sum(f => Measure(f.FullName)) : File.Exists(folder) ? Measure(folder) : 0; }
        catch (IOException) { return 0; }                       // um arquivo sumiu no meio da conta
    }

    internal static string Size(long bytes, string language, bool spoken = false)
    {
        var big = bytes >= 1_000_000_000; var n = (big ? bytes / 1e9 : bytes / 1e6).ToString(big ? "0.0" : "0", Lang.Culture(language));
        return n + (spoken ? big ? " gigabytes" : " megabytes" : big ? " GB" : " MB");
    }

    /// <summary>O navegador da tela guarda cópias que pode refazer. Pequenas, aceleram a abertura; acima do limite, só ocupam espaço.</summary>
    public static long TrimBrowser(string folder, long most = 100_000_000)
    {
        if (!Directory.Exists(folder) || SizeOf(folder) <= most) return 0; var freed = 0L;
        foreach (var d in new DirectoryInfo(folder).EnumerateDirectories("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).Where(d => Remade.Contains(d.Name)).ToArray())
        {
            if (!d.Exists) continue; var size = SizeOf(d.FullName);
            try { d.Delete(true); freed += size; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* em uso */ }
        }
        return freed;
    }
    private static readonly HashSet<string> Remade = new(StringComparer.OrdinalIgnoreCase) { "Cache", "Code Cache", "GPUCache", "GrShaderCache", "GraphiteDawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "ShaderCache", "component_crx_cache", "extensions_crx_cache", "Crashpad" };
}
