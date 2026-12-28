namespace Aura.Core.Storage;

/// <summary>
/// Onde ficam os modelos, o cérebro e as memórias. Com o programa em outro disco, ficam ao lado dele, na pasta "dados":
/// quem põe a AURA no D: não quer encher o C:.
/// </summary>
public static class DataPlace
{
    public const string Name = "dados";
    // Só a memória do navegador da tela: ela se refaz sozinha.
    private const string Screen = "tela";

    /// <param name="saved">A pasta já escolhida antes, se houver. Vale para qualquer cópia do programa.</param>
    /// <param name="beside">A pasta do programa.</param>
    /// <param name="usual">A pasta de sempre, no perfil do Windows.</param>
    /// <param name="ownDisk">Se o programa está em um disco fixo que não é o do Windows.</param>
    public static string Choose(string? saved, string beside, string usual, bool ownDisk) => saved is { Length: > 0 } ? saved : ownDisk ? Path.Combine(beside, Name) : usual;

    /// <summary>
    /// A pasta escolhida ainda vale? Se ela sumiu porque a pessoa mudou o programa de lugar, os dados foram junto e estão ao lado dele.
    /// Nulo: a escolha não vale mais, e decide-se como na primeira vez.
    /// </summary>
    public static string? Still(string? saved, string beside)
    {
        if (saved is not { Length: > 0 } || Directory.Exists(saved)) return saved;
        var moved = Path.Combine(beside, Name); return Directory.Exists(moved) && Size(moved) > 0 ? moved : null;
    }

    /// <summary>Bytes que mudariam de lugar.</summary>
    public static long Size(string from) => Files(from).Sum(f => f.Length);

    /// <summary>
    /// Copia tudo, confere o tamanho de cada arquivo e só então apaga a origem. Se algo falhar no meio, a origem fica intacta.
    /// Recusa um destino que já tenha dados, para nunca escrever por cima de memórias.
    /// </summary>
    public static void Move(string from, string to, CancellationToken cancellation = default)
    {
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(from)), target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(to));
        if ((target + Path.DirectorySeparatorChar).StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || (source + Path.DirectorySeparatorChar).StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Uma pasta está dentro da outra.");
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) throw new IOException("A pasta de destino já tem arquivos.");
        var partial = target + ".mudando"; if (Directory.Exists(partial)) Directory.Delete(partial, true);
        Directory.CreateDirectory(partial); var files = Files(source).ToArray();
        try
        {
            foreach (var f in files)
            {
                cancellation.ThrowIfCancellationRequested(); var copy = Path.Combine(partial, Path.GetRelativePath(source, f.FullName)); Directory.CreateDirectory(Path.GetDirectoryName(copy)!); f.CopyTo(copy);
                if (new FileInfo(copy).Length != f.Length) throw new IOException($"A cópia de {f.Name} saiu incompleta.");
            }
            if (Directory.Exists(target)) Directory.Delete(target); Directory.Move(partial, target);
        }
        catch { try { Directory.Delete(partial, true); } catch (IOException) { /* sobra só a cópia incompleta */ } throw; }
        // A mudança já valeu. O que não der para apagar agora fica para trás, sem uso.
        try { Directory.Delete(source, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static IEnumerable<FileInfo> Files(string from) => !Directory.Exists(from) ? [] : new DirectoryInfo(from).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => Path.GetRelativePath(from, f.FullName).Split(Path.DirectorySeparatorChar)[0] != Screen);
}
