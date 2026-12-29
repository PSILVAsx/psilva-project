using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Aura.Core.Documents;
using Aura.Core.Wealth;
using static Aura.App.WinRt;

namespace Aura.App;

/// <summary>
/// Lê texto em imagens com o leitor que já vem no Windows: não baixa nada e não ocupa espaço.
/// A imagem fica só na memória, pelo tempo da leitura, e só quando a pessoa pede.
/// </summary>
public sealed class WindowsEyes : IPictureReader
{
    private const string Engine = "Windows.Media.Ocr.OcrEngine"; private static readonly Guid Engines = new("5bffa85a-3384-3540-9940-699120d428a8");
    private static readonly Guid Stream = new("905a0fe1-bc53-11df-8c49-001e4fc686da");
    /// <summary>Leitores antigos recusam imagem com lado maior que isto.</summary>
    private const int Side = 2500;

    public bool Ready { get { try { return Task.Run(() => { using var statics = Factory(Engine, Engines); using var engine = statics.Get(10); return engine is not null; }).GetAwaiter().GetResult(); } catch (COMException) { return false; } } }

    public Task<string> ReadFileAsync(string path, CancellationToken cancellation) => Task.Run(() =>
    {
        try { using var picture = Image.FromFile(path); if ((long)picture.Width * picture.Height > 120_000_000) throw new InvalidDataException("A imagem é grande demais."); Turn(picture); return Read(picture, cancellation); }
        catch (Exception e) when (e is OutOfMemoryException or ArgumentException or ExternalException) { throw new InvalidDataException("A imagem está estragada ou o formato não é conhecido.", e); }
    }, cancellation);

    public async Task<string?> ReadCopiedAsync(CancellationToken cancellation)
    {
        using var picture = await Sta.RunAsync(() => { try { return Clipboard.ContainsImage() ? Clipboard.GetImage() : null; } catch (ExternalException) { return null; } });
        return picture is null ? null : await Task.Run(() => Read(picture, cancellation), cancellation);
    }

    public Task<(string Title, string Text, string Rows)?> ReadWindowAsync(CancellationToken cancellation) => Task.Run<(string, string, string)?>(() =>
    {
        if (Front() is not { } window) return null;
        // Só a janela da frente, e não a tela toda: o resto do que está aberto não é da conta desta pergunta.
        using var picture = new Bitmap(window.Width, window.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(picture)) { var dc = g.GetHdc(); try { PrintWindow(window.Handle, dc, 2); } finally { g.ReleaseHdc(dc); } }
        var pieces = new List<Piece>(); var text = Read(picture, cancellation, pieces); return (window.Title, text, Holdings.Rows(pieces));
    }, cancellation);

    public Task<(string Text, int Pages)> ReadPdfAsync(string path, int most, CancellationToken cancellation) => Task.Run(() =>
    {
        try
        {
            using var statics = Factory("Windows.Data.Pdf.PdfDocument", new("433a0b5f-c007-4788-90f2-08143d922599"));
            Marshal.ThrowExceptionForHR(CreateRandomAccessStreamOnFile(path, 0, Stream, out var opened)); using var file = new Com(opened);
            using var loading = statics.Get(8, file.Pointer)!; if (!Wait(loading, cancellation, 20)) throw new InvalidDataException("O Windows não abriu o PDF.");
            using var document = loading.Get(8)!; var pages = document.Number(7); var text = new StringBuilder();
            for (var i = 0; i < Math.Min(pages, most); i++)
            {
                cancellation.ThrowIfCancellationRequested(); using var page = document.At(6, (uint)i)!;
                using var options = Create("Windows.Data.Pdf.PdfPageRenderOptions", new("3c98056f-b7cf-4c29-9a04-52d90267f425")); options.Put(9, 1700);       // largura; a altura acompanha
                using var made = Create("Windows.Storage.Streams.InMemoryRandomAccessStream", Stream);
                using (var drawing = page.Get(7, made.Pointer, options.Pointer)!) if (!Wait(drawing, cancellation, 20)) continue;
                using var bytes = Bytes(made); using var picture = Image.FromStream(bytes); text.Append(Read(picture, cancellation)).Append('\n');
            }
            return (text.ToString(), pages);
        }
        catch (Exception e) when (e is COMException or ArgumentException) { throw new InvalidDataException("O PDF está protegido ou estragado.", e); }
    }, cancellation);

    private static unsafe MemoryStream Bytes(Com source)
    {
        Marshal.ThrowExceptionForHR(CreateStreamOverRandomAccessStream(source.Pointer, new("0000000c-0000-0000-c000-000000000046"), out var p));
        var stream = (System.Runtime.InteropServices.ComTypes.IStream)Marshal.GetObjectForIUnknown(p); Marshal.Release(p);
        try
        {
            stream.Seek(0, 0, 0); var all = new MemoryStream(); var piece = new byte[81920]; int n;
            do { stream.Read(piece, piece.Length, (nint)(&n)); all.Write(piece, 0, n); } while (n > 0);
            all.Position = 0; return all;
        }
        finally { Marshal.ReleaseComObject(stream); }
    }

    // Foto de celular vem deitada, com um aviso de como girar.
    private static void Turn(Image picture)
    {
        if (!picture.PropertyIdList.Contains(0x112)) return;
        var how = picture.GetPropertyItem(0x112)?.Value is { Length: > 0 } v ? v[0] : 1;
        if (how switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone } is not RotateFlipType.RotateNoneFlipNone and var turn) picture.RotateFlip(turn);
    }

    /// <summary>A tabela de uma imagem, com cada linha inteira. Usado também no autoteste.</summary>
    internal static string ReadRows(Image picture, CancellationToken cancellation) { var pieces = new List<Piece>(); _ = Read(picture, cancellation, pieces); return Holdings.Rows(pieces); }

    private static unsafe string Read(Image picture, CancellationToken cancellation, List<Piece>? pieces = null)
    {
        // Letra miúda de tela é lida bem melhor ampliada; foto enorme precisa encolher.
        var most = Math.Max(picture.Width, picture.Height); var scale = most > Side ? (double)Side / most : most < Side / 2 ? 2 : 1;
        int width = Math.Max(40, (int)(picture.Width * scale)), height = Math.Max(40, (int)(picture.Height * scale));
        using var ready = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(ready)) { g.Clear(Color.White); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(picture, 0, 0, (int)(picture.Width * scale), (int)(picture.Height * scale)); }

        using var statics = Factory(Engine, Engines); using var engine = statics.Get(10) ?? throw new InvalidDataException("Sem leitor de imagens para este idioma.");
        using var factory = Factory("Windows.Storage.Streams.Buffer", new("71af914d-c10f-484b-bc50-14bc623b3a27")); var size = (uint)(width * height * 4);
        using var buffer = factory.At(6, size)!; buffer.Put(8, size);
        using (var raw = buffer.As(new("905a0fef-bc53-11df-8c49-001e4fc686da")))                                       // IBufferByteAccess
        {
            var to = (byte*)raw.Address(3); var data = ready.LockBits(new(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { for (var y = 0; y < height; y++) System.Buffer.MemoryCopy((byte*)data.Scan0 + (long)y * data.Stride, to + (long)y * width * 4, width * 4, width * 4); } finally { ready.UnlockBits(data); }
        }
        using var bitmaps = Factory("Windows.Graphics.Imaging.SoftwareBitmap", new("df0385db-672f-4a9d-806e-c2442f343e86"));
        using var bitmap = bitmaps.Picture(9, buffer.Pointer, 87, width, height)!;                                      // 87: BGRA de 8 bits
        using var reading = engine.Get(6, bitmap.Pointer)!; if (!Wait(reading, cancellation, 30)) throw new InvalidDataException("O leitor do Windows não respondeu.");
        using var result = reading.Get(8)!; using var lines = result.Get(6)!; var text = new StringBuilder();
        for (var i = 0; i < lines.Number(7); i++) { using var line = lines.At(6, (uint)i)!; var said = line.Text(7) ?? ""; text.Append(said).Append('\n'); if (pieces is not null) Place(line, said, pieces); }
        return text.ToString();
    }

    // O leitor não dá o lugar da linha, só o de cada palavra: a caixa da linha é a que cobre todas.
    private static void Place(Com line, string said, List<Piece> pieces)
    {
        using var words = line.Get(6); if (words is null) return; float left = float.MaxValue, top = float.MaxValue, right = 0, bottom = 0;
        for (var i = 0; i < words.Number(7); i++) { using var word = words.At(6, (uint)i); if (word is null) continue; var (x, y, w, h) = word.Box(6); (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + w), Math.Max(bottom, y + h)); }
        if (right > left) pieces.Add(new(said, left, top, right - left, bottom - top));
    }

    /// <summary>A janela da frente que não é a AURA. Vale também caixa de mensagem: muitas vezes é ela que a pessoa quer entender.</summary>
    private static unsafe (nint Handle, string Title, int Width, int Height)? Front()
    {
        (nint, string, int, int)? found = null; var self = (uint)Environment.ProcessId;
        Each look = (h, data) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true; _ = GetWindowThreadProcessId(h, out var pid); if (pid == self) return true;
            var style = (long)GetWindowLongPtrW(h, -20); if ((style & 0x80) != 0 || (style & 0x08000000) != 0) return true;
            if (DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            var text = stackalloc char[256]; var title = new string(text, 0, GetWindowTextW(h, text, 256)).Trim(); if (title.Length == 0) return true;
            if (new string(text, 0, GetClassNameW(h, text, 256)) is "Progman" or "WorkerW" or "Shell_TrayWnd") return true;
            if (!GetWindowRect(h, out var r) || r.Right - r.Left < 60 || r.Bottom - r.Top < 40) return true;
            found = (h, title, r.Right - r.Left, r.Bottom - r.Top); return false;
        };
        EnumWindows(look, 0); GC.KeepAlive(look); return found;
    }

    private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool Each(nint h, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Each each, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint h, int index);
    [DllImport("user32.dll")] private static extern unsafe int GetWindowTextW(nint h, char* text, int most);
    [DllImport("user32.dll")] private static extern unsafe int GetClassNameW(nint h, char* text, int most);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint h, out Rect r);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint h, nint dc, uint how);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h, int what, out int value, int size);
    [DllImport("shcore.dll", CharSet = CharSet.Unicode)] private static extern int CreateRandomAccessStreamOnFile(string path, int mode, in Guid kind, out nint made);
    [DllImport("shcore.dll")] private static extern int CreateStreamOverRandomAccessStream(nint source, in Guid kind, out nint made);
}
