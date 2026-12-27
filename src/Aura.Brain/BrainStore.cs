using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;

namespace Aura.Brain;

/// <summary>Um arquivo do cérebro: origem oficial, tamanho e impressão digital conferida antes de usar.</summary>
public sealed record BrainPart(string File, string Url, string Sha256, long Bytes);

/// <summary>Guarda o motor e o modelo em disco. O download continua de onde parou.</summary>
/// <param name="replaced">Modelos de versões anteriores: ainda servem até a pessoa trocar, e saem do disco quando o novo chega.</param>
public sealed class BrainStore(string folder, BrainPart engine, BrainPart model, HttpClient? http = null, IReadOnlyList<string>? replaced = null)
{
    public const string Program = "llama-server.exe";
    private const long Spare = 5_000_000_000;                                   // o Windows precisa de folga em disco
    private string Engine => Path.Combine(folder, "motor-" + engine.Sha256[..8]);
    /// <summary>O motor em uso, que nunca muda depois de extraído.</summary>
    public string EngineFolder => Engine;
    public string ProgramPath => Path.Combine(Engine, Program);
    private string Newest => Path.Combine(folder, model.File);
    private string? Older => (replaced ?? []).Select(f => Path.Combine(folder, f)).FirstOrDefault(File.Exists);
    public string ModelPath => File.Exists(Newest) ? Newest : Older ?? Newest;
    /// <summary>Pensa com um modelo antigo, e há um menor que faz o mesmo.</summary>
    public bool Outdated => !File.Exists(Newest) && Older is not null;
    /// <summary>O que o modelo antigo ocupa a mais do que o novo.</summary>
    public long Savings => Older is { } old ? new FileInfo(old).Length - model.Bytes : 0;
    public bool Installed => File.Exists(ProgramPath) && File.Exists(ModelPath);
    public long Bytes => engine.Bytes + model.Bytes;
    /// <summary>De 0 a 1 durante o download; nulo quando não está baixando.</summary>
    public double? Progress { get; private set; }

    public bool HasRoom()
    {
        Directory.CreateDirectory(folder); var partial = new FileInfo(Newest + ".parcial");
        return new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace > Bytes - (partial.Exists ? partial.Length : 0) + Spare;
    }

    public async Task InstallAsync(CancellationToken cancellation)
    {
        Directory.CreateDirectory(folder); Progress = 0;
        try
        {
            if (!File.Exists(ProgramPath))
            {
                var zip = Path.Combine(folder, engine.File); await FetchAsync(engine, zip, 0, cancellation);
                try { Unpack(zip); } finally { File.Delete(zip); }
            }
            if (!File.Exists(Newest)) await FetchAsync(model, Newest, engine.Bytes, cancellation);
        }
        finally { Progress = null; }
    }

    private async Task FetchAsync(BrainPart part, string target, long before, CancellationToken cancellation)
    {
        var partial = target + ".parcial"; using var own = http is null ? new HttpClient { Timeout = Timeout.InfiniteTimeSpan } : null; var client = http ?? own!;
        await using (var output = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1 << 17))
        {
            if (output.Length > part.Bytes) output.SetLength(0);
            output.Seek(0, SeekOrigin.End);
            for (var failures = 0; output.Length < part.Bytes;)
            {
                var start = output.Length;
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, part.Url); if (start > 0) request.Headers.Range = new RangeHeaderValue(start, null);
                    using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation); response.EnsureSuccessStatusCode();
                    if (start > 0 && response.StatusCode != HttpStatusCode.PartialContent) output.SetLength(0);      // o servidor recomeçou do zero
                    await using var input = await response.Content.ReadAsStreamAsync(cancellation); var buffer = new byte[1 << 17];
                    while (true)
                    {
                        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellation); stall.CancelAfter(TimeSpan.FromSeconds(60));
                        var n = await input.ReadAsync(buffer, stall.Token); if (n == 0) break;
                        if (output.Length + n > part.Bytes) throw new InvalidDataException("O arquivo do cérebro veio maior que o esperado.");
                        await output.WriteAsync(buffer.AsMemory(0, n), cancellation); Progress = (double)(before + output.Length) / Bytes;
                    }
                }
                catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !cancellation.IsCancellationRequested)
                { if (output.Length > start) failures = 0; if (++failures > 5) throw new IOException("A internet caiu durante o download do cérebro.", e); await Task.Delay(TimeSpan.FromSeconds(failures * 2), cancellation); continue; }
                if (output.Length == start && ++failures > 5) throw new IOException("O servidor não mandou o arquivo do cérebro.");
            }
        }
        string hash; await using (var check = File.OpenRead(partial)) hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(check, cancellation));
        if (hash != part.Sha256) { File.Delete(partial); throw new InvalidDataException("O arquivo do cérebro chegou diferente do esperado e foi descartado."); }
        File.Move(partial, target, true);
    }

    // Só o programa do motor e as bibliotecas dele, sempre direto na pasta: o pacote não escreve em outro lugar.
    private void Unpack(string zip)
    {
        var staging = Engine + ".novo"; if (Directory.Exists(staging)) Directory.Delete(staging, true); Directory.CreateDirectory(staging);
        using (var archive = ZipFile.OpenRead(zip))
            foreach (var entry in archive.Entries.Where(e => e.Name.Length > 0 && !Useless(e.Name, Avx2.IsSupported, Avx512F.IsSupported) && (e.Name == Program || Path.GetExtension(e.Name).Equals(".dll", StringComparison.OrdinalIgnoreCase))))
                entry.ExtractToFile(Path.Combine(staging, Path.GetFileName(entry.Name)), true);
        if (!File.Exists(Path.Combine(staging, Program))) throw new InvalidDataException("O pacote do motor veio incompleto.");
        if (Directory.Exists(Engine)) Directory.Delete(Engine, true);
        Directory.Move(staging, Engine);
    }

    /// <summary>
    /// O pacote traz ferramentas de linha de comando e uma versão para cada família de processador.
    /// Fica a deste computador, e a mais simples de reserva.
    /// </summary>
    internal static bool Useless(string file, bool avx2, bool avx512)
    {
        var name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
        if (name.StartsWith("llama-", StringComparison.Ordinal) && name.EndsWith("-impl", StringComparison.Ordinal)) return name != "llama-server-impl";
        if (name == "ggml-rpc") return true;
        if (!name.StartsWith("ggml-cpu-", StringComparison.Ordinal)) return false;
        return name["ggml-cpu-".Length..] switch
        {
            "skylakex" or "cannonlake" or "cascadelake" or "icelake" or "cooperlake" or "zen4" or "sapphirerapids" => !avx512,
            "sse42" or "sandybridge" or "ivybridge" or "piledriver" => avx2,
            _ => false,
        };
    }

    /// <summary>Tira do disco o que ficou de versões anteriores e de downloads interrompidos. Só mexe em arquivos que esta classe cria.</summary>
    /// <returns>Quantos bytes voltaram a ficar livres.</returns>
    public long Tidy()
    {
        if (!Directory.Exists(folder) || Progress is not null) return 0; var freed = 0L;
        void Drop(FileInfo f) { try { var n = f.Length; f.Delete(); freed += n; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* em uso: fica para a próxima vez */ } }
        foreach (var old in new DirectoryInfo(folder).GetDirectories("motor-*").Where(d => d.FullName != Path.GetFullPath(Engine) && (File.Exists(ProgramPath) || d.Name.EndsWith(".novo", StringComparison.Ordinal))))
        { foreach (var f in old.GetFiles("*", SearchOption.AllDirectories)) Drop(f); try { old.Delete(true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        if (File.Exists(ProgramPath)) foreach (var f in new DirectoryInfo(Engine).GetFiles("*.dll").Where(f => Useless(f.Name, Avx2.IsSupported, Avx512F.IsSupported))) Drop(f);
        if (File.Exists(Newest)) foreach (var f in (replaced ?? []).Append(model.File).SelectMany(n => new[] { n == model.File ? null : n, n + ".parcial" }).OfType<string>().Select(n => new FileInfo(Path.Combine(folder, n))).Where(f => f.Exists)) Drop(f);
        return freed;
    }

    /// <summary>Apaga só o que esta classe criou.</summary>
    public void Remove()
    {
        foreach (var file in new[] { model.File, engine.File }.Concat(replaced ?? []).SelectMany(n => new[] { n, n + ".parcial" })) File.Delete(Path.Combine(folder, file));
        foreach (var old in Directory.Exists(folder) ? Directory.GetDirectories(folder, "motor-*") : []) Directory.Delete(old, true);
    }
}
