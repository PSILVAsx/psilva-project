namespace Aura.Core.Care;

/// <param name="Id">temp, browser ou reports.</param>
/// <param name="Folder">Pasta raiz: nada fora dela é tocado.</param>
/// <param name="Age">Só o que está parado há mais tempo que isto.</param>
/// <param name="BusyIf">Programa dono da pasta: se estiver aberto, ela fica como está.</param>
public sealed record JunkPlace(string Id, string Name, string Folder, TimeSpan Age, string? BusyIf = null);
public sealed record JunkFile(string Path, long Bytes, DateTime Changed);
public sealed record Junk(JunkPlace Place, IReadOnlyList<JunkFile> Files) { public long Bytes { get; } = Files.Sum(f => f.Bytes); }

/// <summary>
/// Acha e apaga o que o próprio computador cria de novo se precisar. Só entra em pastas de uma lista fechada, nunca segue
/// atalhos de pasta (eles poderiam levar aos documentos da pessoa) e só apaga exatamente o que foi mostrado antes do "sim".
/// </summary>
public static class JunkSweeper
{
    private const int Most = 200_000;
    private static readonly EnumerationOptions Inside = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

    public static IReadOnlyList<Junk> Find(IEnumerable<JunkPlace> places, DateTime nowUtc, CancellationToken cancellation)
    {
        var all = new List<Junk>();
        foreach (var place in places)
        {
            var root = new DirectoryInfo(place.Folder); if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue; var files = new List<JunkFile>();
            foreach (var f in root.EnumerateFiles("*", Inside))
            {
                cancellation.ThrowIfCancellationRequested(); if (files.Count >= Most) break;
                try { var changed = f.LastWriteTimeUtc > f.CreationTimeUtc ? f.LastWriteTimeUtc : f.CreationTimeUtc; if (nowUtc - changed > place.Age) files.Add(new(f.FullName, f.Length, f.LastWriteTimeUtc)); } catch (IOException) { }
            }
            if (files.Count > 0) all.Add(new(place, files));
        }
        return all;
    }

    /// <returns>Quanto saiu e quantos arquivos ficaram por estarem em uso ou terem mudado.</returns>
    public static (long Freed, int Kept) Delete(IEnumerable<Junk> junk, CancellationToken cancellation)
    {
        long freed = 0; var kept = 0;
        foreach (var group in junk)
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(group.Place.Folder)) + Path.DirectorySeparatorChar;
            foreach (var f in group.Files)
            {
                cancellation.ThrowIfCancellationRequested();
                try
                {
                    var now = new FileInfo(f.Path); if (!now.Exists) continue;
                    // Mudou desde a pergunta, saiu da pasta ou virou atalho: não é mais o que foi autorizado.
                    if (!Path.GetFullPath(f.Path).StartsWith(root, StringComparison.OrdinalIgnoreCase) || now.LastWriteTimeUtc != f.Changed || now.Length != f.Bytes || Linked(now, root)) { kept++; continue; }
                    if (now.IsReadOnly) now.IsReadOnly = false; now.Delete(); freed += f.Bytes;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { kept++; }
            }
            foreach (var d in group.Files.Select(f => Path.GetDirectoryName(f.Path)!).Distinct().OrderByDescending(d => d.Length))
                for (var at = d; at.Length > root.Length; at = Path.GetDirectoryName(at)!)
                    try { Directory.Delete(at, recursive: false); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { break; }          // só pasta vazia
        }
        return (freed, kept);
    }

    private static bool Linked(FileInfo file, string root)
    {
        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        for (var d = file.Directory; d is not null && d.FullName.Length >= root.Length - 1; d = d.Parent) if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        return false;
    }
}
