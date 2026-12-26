using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Aura.Brain;

/// <summary>Um arquivo do cérebro: origem oficial, tamanho e impressão digital conferida antes de usar.</summary>
public sealed record BrainPart(string File, string Url, string Sha256, long Bytes);

/// <summary>Guarda o motor e o modelo em disco. O download continua de onde parou.</summary>
public sealed class BrainStore(string folder, BrainPart engine, BrainPart model, HttpClient? http = null)
{
    public const string Program = "llama-server.exe";
    public string Folder => folder;
    private const long Spare = 5_000_000_000;                                   // o Windows precisa de folga em disco
    private string Engine => Path.Combine(folder, "motor-" + engine.Sha256[..8]);
    public string ProgramPath => Path.Combine(Engine, Program);
    public string ModelPath => Path.Combine(folder, model.File);
    public bool Installed => File.Exists(ProgramPath) && File.Exists(ModelPath);
    public long Bytes => engine.Bytes + model.Bytes;
    /// <summary>De 0 a 1 durante o download; nulo quando não está baixando.</summary>
    public double? Progress { get; private set; }

    public bool HasRoom()
    {
        Directory.CreateDirectory(folder); var partial = new FileInfo(ModelPath + ".parcial");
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
            if (!File.Exists(ModelPath)) await FetchAsync(model, ModelPath, engine.Bytes, cancellation);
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
            foreach (var entry in archive.Entries.Where(e => e.Name.Length > 0 && (e.Name == Program || Path.GetExtension(e.Name).Equals(".dll", StringComparison.OrdinalIgnoreCase))))
                entry.ExtractToFile(Path.Combine(staging, Path.GetFileName(entry.Name)), true);
        if (!File.Exists(Path.Combine(staging, Program))) throw new InvalidDataException("O pacote do motor veio incompleto.");
        if (Directory.Exists(Engine)) Directory.Delete(Engine, true);
        Directory.Move(staging, Engine);
    }

    /// <summary>Apaga só o que esta classe criou.</summary>
    public void Remove()
    {
        foreach (var file in new[] { ModelPath, ModelPath + ".parcial", Path.Combine(folder, engine.File), Path.Combine(folder, engine.File + ".parcial") }) File.Delete(file);
        foreach (var state in Directory.Exists(folder) ? Directory.GetFiles(folder, "inicio-*.bin*") : []) File.Delete(state);
        foreach (var old in Directory.Exists(folder) ? Directory.GetDirectories(folder, "motor-*") : []) Directory.Delete(old, true);
    }
}
