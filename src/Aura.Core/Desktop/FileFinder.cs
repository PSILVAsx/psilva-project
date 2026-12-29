namespace Aura.Core.Desktop;

public sealed record FoundFile(string Path, bool IsFolder, DateTime Modified, long Bytes)
{
    public string Name => IsFolder ? System.IO.Path.GetFileName(Path) : System.IO.Path.GetFileNameWithoutExtension(Path);
}

public sealed record FileQuery(string? Name, string? Kind, string? When);

/// <summary>
/// Procura pelo nome, tipo e data nas pastas pessoais. Lê só nomes e datas; o conteúdo é com DocumentReader, e só do arquivo pedido.
/// Não mantém índice, para não gastar disco nem processador em segundo plano.
/// </summary>
public sealed class FileFinder(IReadOnlyList<string> roots, TimeProvider clock)
{
    private const int MostEntries = 400_000;
    public static readonly string[] AllKinds = ["folder", "sheet", "slides", "pdf", "image", "video", "audio", "zip", "document"];
    public static readonly string[] AllTimes = ["today", "yesterday", "week", "lastweek", "month", "lastmonth", "recent", "old"];

    private static readonly Dictionary<string, HashSet<string>> Extensions = new()
    {
        ["sheet"] = Set("xlsx xls xlsm ods csv"), ["slides"] = Set("pptx ppt ppsx odp"), ["pdf"] = Set("pdf"), ["image"] = Set("jpg jpeg png gif webp bmp heic tif tiff svg"),
        ["video"] = Set("mp4 mkv mov avi webm wmv m4v"), ["audio"] = Set("mp3 wav flac m4a ogg opus wma aac"), ["zip"] = Set("zip rar 7z"), ["document"] = Set("docx doc odt rtf txt md pdf"),
    };
    /// <summary>Tipos que só mostram conteúdo. Qualquer outro (programa, script, documento com macro) nunca é aberto por voz.</summary>
    private static readonly HashSet<string> SafeToOpen = [.. Extensions.Where(k => k.Key != "zip").SelectMany(k => k.Value).Except(["xlsm", "svg"])];

    public static bool CanOpen(string path) => SafeToOpen.Contains(Extension(path));
    public static string? KindOf(string path) => Extensions.FirstOrDefault(k => k.Key != "document" && k.Value.Contains(Extension(path))).Key ?? (Extensions["document"].Contains(Extension(path)) ? "document" : null);

    public IReadOnlyList<FoundFile> Find(FileQuery query, int most, CancellationToken cancellation)
    {
        var words = query.Name is null ? [] : Meaningful(query.Name); var (from, to) = Range(query.When);
        var wanted = query.Kind is not null and not "folder" ? Extensions.GetValueOrDefault(query.Kind) : null;
        var found = new List<(FoundFile File, double Score)>(); var seen = 0;
        var pending = new Queue<string>(roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase));
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);        // a Área de Trabalho pode estar dentro do OneDrive
        while (pending.TryDequeue(out var folder) && seen < MostEntries)
        {
            if (!visited.Add(folder)) continue;
            cancellation.ThrowIfCancellationRequested();
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
            {
                seen++; var isFolder = entry is DirectoryInfo;
                if (isFolder && entry.LinkTarget is null && !Noise.Contains(entry.Name)) pending.Enqueue(entry.FullName);
                if (query.Kind == "folder" ? !isFolder : isFolder || (wanted is not null && !wanted.Contains(Extension(entry.Name)))) continue;
                var modified = entry.LastWriteTime; if (modified < from || modified >= to) continue;
                var score = words.Length == 0 ? 1 : Match(words, isFolder ? entry.Name : Path.GetFileNameWithoutExtension(entry.Name));
                if (score > 0) found.Add((new(entry.FullName, isFolder, modified, entry is FileInfo f ? f.Length : 0), score));
            }
        }
        var ordered = query.When == "old" ? found.OrderBy(f => f.File.Modified) : query.When is not null || words.Length == 0 ? found.OrderByDescending(f => f.File.Modified) : found.OrderByDescending(f => Math.Round(f.Score, 1)).ThenByDescending(f => f.File.Modified);
        return [.. ordered.Take(most).Select(f => f.File)];
    }

    /// <summary>Cada palavra pedida precisa aparecer no nome, mesmo que escrita de um jeito parecido.</summary>
    private static double Match(string[] wanted, string name)
    {
        var have = Meaningful(System.Text.RegularExpressions.Regex.Replace(name, @"(?<=[a-zà-ú])(?=[A-Z0-9])|(?<=\d)(?=[A-Za-z])", " "));
        if (have.Length == 0) return 0;
        double total = 0;
        foreach (var w in wanted)
        {
            var best = have.Max(h => h == w ? 1 : h.StartsWith(w, StringComparison.Ordinal) && w.Length >= 3 ? .95 : NameMatcher.Similarity(w, h) is >= .8 and var s ? s * .9 : 0);
            if (best == 0) return 0;
            total += best;
        }
        return total / wanted.Length - Math.Min(.1, .01 * Math.Max(0, have.Length - wanted.Length));
    }
    private static readonly HashSet<string> Small = ["de", "do", "da", "dos", "das", "o", "a", "os", "as", "e", "em", "no", "na", "the", "of", "and"];
    private static string[] Meaningful(string text) { var all = Intents.IntentRouter.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries); var kept = all.Where(w => !Small.Contains(w)).ToArray(); return kept.Length > 0 ? kept : all; }

    internal (DateTime From, DateTime To) Range(string? when)
    {
        var today = clock.GetLocalNow().Date; var monday = today.AddDays(-((int)today.DayOfWeek + 6) % 7); var first = new DateTime(today.Year, today.Month, 1);
        return when switch
        {
            "today" => (today, DateTime.MaxValue), "yesterday" => (today.AddDays(-1), today), "week" => (monday, DateTime.MaxValue), "lastweek" => (monday.AddDays(-7), monday),
            "month" => (first, DateTime.MaxValue), "lastmonth" => (first.AddMonths(-1), first), "old" => (DateTime.MinValue, today.AddYears(-1)), _ => (DateTime.MinValue, DateTime.MaxValue),
        };
    }

    private static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase) { "node_modules", ".git", "bin", "obj", "__pycache__", ".venv", "venv", "$RECYCLE.BIN", "AppData" };
    private static string Extension(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
    private static HashSet<string> Set(string list) => [.. list.Split(' ')];
}
