using System.Diagnostics;
using System.Runtime.InteropServices;
using Aura.Core.Tools;

namespace Aura.App;

/// <summary>
/// Compressão do próprio Windows para arquivos que são muito lidos e nunca mudam (a mesma do "CompactOS").
/// O arquivo continua igual para quem lê; só ocupa menos no disco. Desfazer: compact /u /exe.
/// Só mexe em arquivos do programa e do motor do cérebro; o modelo fica de fora porque já é comprimido.
/// </summary>
internal static class Compactor
{
    private static readonly HashSet<string> Worth = new(StringComparer.OrdinalIgnoreCase) { ".dll", ".exe", ".js", ".mjs", ".css", ".html", ".json", ".txt", ".nome" };

    /// <summary>O que o Windows respondeu da última vez, para o registro.</summary>
    public static string Said { get; private set; } = "";

    /// <summary>Quanto o arquivo ocupa de verdade.</summary>
    public static long OnDisk(string file)
    {
        Marshal.SetLastSystemError(0); var low = GetCompressedFileSizeW(@"\\?\" + Path.GetFullPath(file), out var high);
        return low == uint.MaxValue && Marshal.GetLastPInvokeError() != 0 ? new FileInfo(file).Length : ((long)high << 32) | low;
    }

    /// <summary>Uma vez por versão, com prioridade baixa. Se o disco não aceitar, fica tudo como estava.</summary>
    /// <returns>Quantos bytes voltaram a ficar livres.</returns>
    public static long Run(string mark, CancellationToken cancellation, params string[] folders)
    {
        var data = Path.GetFullPath(Path.GetDirectoryName(mark)!) + Path.DirectorySeparatorChar; var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        // Os dados podem morar dentro da pasta do programa; deles, só entra o que foi pedido pelo nome.
        var files = folders.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*", options).Where(f => d.StartsWith(data, StringComparison.OrdinalIgnoreCase) || !Path.GetFullPath(f).StartsWith(data, StringComparison.OrdinalIgnoreCase)))
            .Select(f => new FileInfo(f)).Where(f => f.Length >= 8192 && Worth.Contains(f.Extension)).OrderBy(f => f.FullName, StringComparer.Ordinal).ToArray();
        var now = string.Join('\n', files.Select(f => $"{f.Name} {f.Length} {f.LastWriteTimeUtc.Ticks}")); if (files.Length == 0 || File.Exists(mark) && File.ReadAllText(mark) == now) return 0;
        long Size() => files.Sum(f => OnDisk(f.FullName)); var before = Size();
        foreach (var some in files.Chunk(40))
        {
            cancellation.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "compact.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "/c", "/i", "/a", "/f", "/exe:lzx" }.Concat(some.Select(f => f.FullName))) start.ArgumentList.Add(a);
            using var p = Process.Start(start)!; try { p.PriorityClass = ProcessPriorityClass.Idle; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            var said = p.StandardOutput.ReadToEndAsync(CancellationToken.None); var wrong = p.StandardError.ReadToEndAsync(CancellationToken.None);
            if (!p.WaitForExit(120_000)) { p.Kill(true); return Math.Max(0, before - Size()); }
            var all = (said.GetAwaiter().GetResult() + " " + wrong.GetAwaiter().GetResult()).ReplaceLineEndings(" ").Trim(); Said = $"[{p.ExitCode}] {(all.Length > 900 ? all[..500] + " (…) " + all[^300..] : all)}";
        }
        File.WriteAllText(mark, now); return Math.Max(0, before - Size());
    }

    // Peças que versões anteriores traziam e esta não: quem extrai por cima fica com elas à toa.
    private static readonly string[] Dropped = ["clrgc", "clrgcexp", "clretwrc", "msquic", "System.Security.Cryptography.Pkcs", "System.Net.Mail", "System.Net.HttpListener", "Microsoft.Win32.Registry.AccessControl"];
    public static long RemoveDropped(string program)
    {
        var freed = 0L;
        foreach (var file in Dropped.Select(n => new FileInfo(Path.Combine(program, n + ".dll"))).Where(f => f.Exists)) try { var n = file.Length; file.Delete(); freed += n; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return freed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetCompressedFileSizeW(string file, out uint high);
}
