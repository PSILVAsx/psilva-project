using System.Formats.Tar;
using System.Security.Cryptography;
using ICSharpCode.SharpZipLib.BZip2;

namespace Aura.Voice;

/// <summary>Um pacote baixável: origem oficial, tamanho e impressão digital conferida antes de usar.</summary>
public sealed record ModelPack(string Id, string Purpose, string Url, string Sha256, long DownloadBytes, IReadOnlyList<string> Files);

/// <summary>
/// Guarda os modelos em disco. Extrai só os arquivos usados e apaga o pacote baixado,
/// para ocupar o mínimo. Idiomas novos são novos itens deste catálogo.
/// </summary>
public sealed class ModelStore(string folder, HttpClient? http = null)
{
    private const string Releases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/";
    private static readonly string[] Transducer = ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];

    public static readonly ModelPack HearPortuguese = new("ouvir-pt", "Entender português", Releases + "asr-models/sherpa-onnx-nemo-transducer-stt_pt_fastconformer_hybrid_large_pc-int8.tar.bz2",
        "870714949ac14c5a81a14e9f87f3e5e1bc81b127e23daff40c935de690a91bd2", 106541116, Transducer);
    public static readonly ModelPack HearEnglish = new("ouvir-en", "Entender inglês", Releases + "asr-models/sherpa-onnx-nemo-parakeet_tdt_transducer_110m-en-36000-int8.tar.bz2",
        "f628312e9fdf8686374cb01a69425c41732529d540860311f16f37cbc32cfe9b", 108035095, Transducer);
    public static readonly ModelPack Voice = new("voz-3", "Falar português e inglês", Releases + "tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2",
        "82fa96f91c4ef8abaae3a14a3f4153facf88bed821d1f7331cec2700f432c427", 128774318, ["duration_predictor.int8.onnx", "text_encoder.int8.onnx", "vector_estimator.int8.onnx", "vocoder.int8.onnx", "tts.json", "unicode_indexer.bin", "voice.bin"]);

    public string PathOf(ModelPack pack) => Path.Combine(folder, pack.Id);
    public bool IsInstalled(ModelPack pack) => pack.Files.All(f => File.Exists(Path.Combine(PathOf(pack), f)));

    /// <param name="progress">Fração concluída, de 0 a 1.</param>
    public async Task InstallAsync(ModelPack pack, Action<double>? progress, CancellationToken cancellation)
    {
        if (IsInstalled(pack)) return;
        Directory.CreateDirectory(folder);
        string archive = Path.Combine(folder, pack.Id + ".parcial"), staging = PathOf(pack) + ".novo";
        try
        {
            await DownloadAsync(pack, archive, progress, cancellation);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            await Task.Run(() => Extract(pack, archive, staging, cancellation), cancellation);
            if (Directory.Exists(PathOf(pack))) Directory.Delete(PathOf(pack), true);
            Directory.Move(staging, PathOf(pack));      // só aparece como instalado quando está completo
        }
        finally
        {
            File.Delete(archive);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private async Task DownloadAsync(ModelPack pack, string archive, Action<double>? progress, CancellationToken cancellation)
    {
        using var own = http is null ? new HttpClient { Timeout = Timeout.InfiniteTimeSpan } : null;
        using var response = await (http ?? own!).GetAsync(pack.Url, HttpCompletionOption.ResponseHeadersRead, cancellation);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var input = await response.Content.ReadAsStreamAsync(cancellation);
        await using (var output = File.Create(archive))
        {
            var buffer = new byte[1 << 17]; long total = 0; int n;
            while ((n = await input.ReadAsync(buffer, cancellation)) > 0)
            {
                hash.AppendData(buffer, 0, n); await output.WriteAsync(buffer.AsMemory(0, n), cancellation);
                progress?.Invoke(Math.Min(1, (double)(total += n) / pack.DownloadBytes));
            }
        }
        if (!Convert.ToHexStringLower(hash.GetHashAndReset()).Equals(pack.Sha256, StringComparison.Ordinal))
            throw new InvalidDataException($"O pacote '{pack.Purpose}' chegou diferente do esperado e foi descartado.");
    }

    private static void Extract(ModelPack pack, string archive, string target, CancellationToken cancellation)
    {
        using var unzip = new BZip2InputStream(File.OpenRead(archive));
        using var tar = new TarReader(unzip);
        while (tar.GetNextEntry() is { } entry)
        {
            cancellation.ThrowIfCancellationRequested();
            // Usa só o nome final e só arquivos do catálogo: um pacote não escreve fora da pasta dele.
            var name = Path.GetFileName(entry.Name);
            if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && pack.Files.Contains(name) && !entry.Name.Contains("test_wavs", StringComparison.Ordinal))
                entry.ExtractToFile(Path.Combine(target, name), overwrite: true);
        }
        if (!pack.Files.All(f => File.Exists(Path.Combine(target, f)))) throw new InvalidDataException($"O pacote '{pack.Purpose}' veio incompleto.");
    }

    /// <summary>Apaga pacotes que versões anteriores usavam. Só nomes desta lista.</summary>
    public void RemoveReplaced()
    {
        foreach (var old in new[] { "voz" })
            try { if (Directory.Exists(Path.Combine(folder, old))) Directory.Delete(Path.Combine(folder, old), true); } catch (IOException) { /* fica para a próxima vez */ }
    }

    public long InstalledBytes => Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
}
