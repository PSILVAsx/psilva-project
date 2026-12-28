using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Aura.Core.Desktop;
using NAudio.CoreAudioApi;

namespace Aura.App;

/// <summary>Volume geral, no aparelho de som padrão do momento.</summary>
public sealed class WindowsVolume : IVolumeControl
{
    public VolumeState Read() => With(v => new VolumeState((int)Math.Round(v.MasterVolumeLevelScalar * 100), v.Mute));
    public void Set(int percent) => With(v => v.MasterVolumeLevelScalar = Math.Clamp(percent, 0, 100) / 100f);
    public void Mute(bool on) => With(v => v.Mute = on);
    private static T With<T>(Func<AudioEndpointVolume, T> work)
    {
        try
        {
            using var devices = new MMDeviceEnumerator(); using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); using var volume = device.AudioEndpointVolume;
            return work(volume);
        }
        catch (COMException e) { throw new NoSoundDeviceException(e); }
    }
}

/// <summary>Programas do menu Iniciar, os clássicos e os da Loja, com os nomes que o Windows mostra.</summary>
public sealed class StartMenu : IProgramCatalog
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<ProgramEntry> _list = [];
    private long _read;

    /// <summary>O que já foi lido, sem esperar. Usado como dica para a escuta.</summary>
    public IReadOnlyList<ProgramEntry> Known => _list;

    public async Task<IReadOnlyList<ProgramEntry>> ListAsync(CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            if (_list.Count == 0 || Stopwatch.GetElapsedTime(_read) > Fresh) { _list = await Sta.RunAsync(Read).WaitAsync(cancellation); _read = Stopwatch.GetTimestamp(); }
            return _list;
        }
        finally { _gate.Release(); }
    }

    // O identificador vem da lista do Windows, e "shell:AppsFolder" só abre o que está nela.
    public void Open(ProgramEntry program) => Explorer.Start(@"shell:AppsFolder\" + program.Id);

    private static List<ProgramEntry> Read()
    {
        var item = typeof(IShellItem).GUID; var each = typeof(IEnumShellItems).GUID; var handler = new Guid("94f60519-2850-4924-aa5a-d15e84868039");      // BHID_EnumItems
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName("shell:AppsFolder", 0, in item, out var folder));
        folder.BindToHandler(0, in handler, in each, out var list);
        var found = new List<ProgramEntry>();
        while (list.Next(1, out var entry, out var got) == 0 && got == 1)
        {
            try { if (Text(entry, 0) is { Length: > 1 } name && Text(entry, 0x80018001) is { Length: > 0 } id && Useful(name, id)) found.Add(new(name, id)); }      // nome exibido; caminho relativo
            finally { Marshal.ReleaseComObject(entry); }
        }
        Marshal.ReleaseComObject(list); Marshal.ReleaseComObject(folder);
        return found;
    }
    // Fora: páginas da internet, manuais e desinstaladores que os instaladores deixam no menu.
    private static bool Useful(string name, string id) => !id.Contains("://", StringComparison.Ordinal) && !Junk.Any(j => name.Contains(j, StringComparison.OrdinalIgnoreCase)) && !Papers.Contains(Path.GetExtension(id));
    private static readonly string[] Junk = ["uninstall", "desinstal", "readme", "leia-me", "release notes"];
    private static readonly HashSet<string> Papers = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".chm", ".html", ".htm", ".url", ".pdf", ".rtf" };

    private static string? Text(IShellItem item, uint kind)
    {
        if (item.GetDisplayName(kind, out var pointer) != 0) return null;
        try { return Marshal.PtrToStringUni(pointer); } finally { Marshal.FreeCoTaskMem(pointer); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid kind, out IShellItem item);
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint context, in Guid handler, in Guid kind, out IEnumShellItems list);
        void GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
    }
    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems { [PreserveSig] int Next(uint count, out IShellItem item, out uint fetched); }
}

/// <summary>Abre coisas pelo Explorador, com a permissão comum do usuário.</summary>
public sealed class Explorer : IOpener
{
    public void OpenFile(string path) => Shell(path);
    public void OpenFolder(string path) => Start(path);
    public void Reveal(string path) => Start($"/select,\"{path}\"", raw: true);          // o caminho veio do disco, e nomes no Windows não têm aspas
    public void OpenSettings(string page) => Shell("ms-settings:" + (page == SettingsPages.Home ? "" : SettingsPages.All.Contains(page) ? page : throw new ArgumentException("Página fora da lista.", nameof(page))));

    public void OpenPage(Uri page) => Shell(Aura.Core.World.Rss.Safe(page.AbsoluteUri, [.. Aura.Core.World.Sites.Readable, .. Aura.Core.World.Sites.Video, .. Aura.Core.World.Sites.Work, .. Aura.Core.World.Sites.Meetings, .. Aura.Core.World.Sites.Mail])?.AbsoluteUri ?? throw new ArgumentException("Endereço fora da lista.", nameof(page)));

    internal static void Start(string argument, bool raw = false)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
        if (raw) info.Arguments = argument; else info.ArgumentList.Add(argument);
        using var _ = Process.Start(info);
    }
    private static void Shell(string target) { using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }

    public static IReadOnlyList<KnownFolder> PersonalFolders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return [.. new KnownFolder[]
        {
            new(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Área de Trabalho", "Desktop", "area de trabalho|desktop"),
            new(Downloads() ?? Path.Combine(profile, "Downloads"), "Downloads", "Downloads", "downloads|download"),
            new(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documentos", "Documents", "documentos|documents"),
            new(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Imagens", "Pictures", "imagens|fotos|pictures|photos"),
            new(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Músicas", "Music", "musicas|musica|music"),
            new(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Vídeos", "Videos", "videos"),
            new(Environment.GetEnvironmentVariable("OneDrive") ?? "", "OneDrive", "OneDrive", "onedrive|one drive"),
        }.Where(f => f.Path.Length > 0 && Directory.Exists(f.Path))];
    }
    private static string? Downloads()
    {
        if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
    }
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
}

/// <summary>Janelas de outros programas. Fechar é um pedido educado (WM_CLOSE): o programa ainda pode perguntar se quer salvar.</summary>
public sealed unsafe partial class WindowsWindows : IWindowControl
{
    private readonly uint _self = (uint)Environment.ProcessId;
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<WindowEntry> List()
    {
        var found = new List<WindowEntry>();
        EnumWindows((h, _) => { if (Describe(h) is { } w) found.Add(w); return true; }, 0);       // já vem da frente para trás
        return found;
    }

    private WindowEntry? Describe(nint h)
    {
        if (!IsWindowVisible(h) || GetWindow(h, 4) != 0) return null;                            // com dono: caixa de diálogo de outra janela
        var style = GetWindowLongPtrW(h, -20); if ((style & 0x80) != 0 || (style & 0x08000000) != 0) return null;          // ferramenta, ou que não recebe foco
        if (DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return null;   // de outra área de trabalho, ou app suspenso
        var text = stackalloc char[512]; var title = new string(text, 0, GetWindowTextW(h, text, 512)).Trim();
        _ = GetWindowThreadProcessId(h, out var pid); if (pid == _self || title.Length == 0) return null;
        if (new string(text, 0, GetClassNameW(h, text, 512)) is "Progman" or "WorkerW") return null;         // a própria área de trabalho
        var path = PathOf(pid); var file = path is null ? "" : Path.GetFileNameWithoutExtension(path);
        // Apps da Loja vivem dentro do ApplicationFrameHost; o nome deles é o título.
        return new(h, title, file.Length == 0 || file.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) ? title : NameOf(path!, file));
    }

    private string NameOf(string path, string file)
    {
        lock (_names)
        {
            if (_names.TryGetValue(path, out var known)) return known;
            string? name = null; try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); } catch (IOException) { }
            return _names[path] = string.IsNullOrEmpty(name) || name.Length > 40 ? file : name;
        }
    }
    internal static string? PathOf(uint pid)
    {
        var process = OpenProcess(0x1000, false, pid); if (process == 0) return null;             // só consulta
        try { var buffer = stackalloc char[1024]; var n = 1024; return QueryFullProcessImageNameW(process, 0, buffer, ref n) ? new(buffer, 0, n) : null; } finally { CloseHandle(process); }
    }

    public bool Do(WindowEntry window, WindowAction action)
    {
        var h = window.Handle;
        // O Windows recicla números de janela: confirma que ainda é o mesmo programa antes de mexer.
        if (!IsWindow(h) || Describe(h)?.Program != window.Program) return false;
        switch (action)
        {
            case WindowAction.Minimize: ShowWindowAsync(h, 6); return true;
            case WindowAction.Maximize: ShowWindowAsync(h, 3); Front(h); return true;
            case WindowAction.Close: return PostMessageW(h, 0x10, 0, 0);
            default: if (IsIconic(h)) ShowWindowAsync(h, 9); return Front(h);
        }
    }
    private static bool Front(nint h)
    {
        if (SetForegroundWindow(h) && GetForegroundWindow() == h) return true;
        // O Windows nem sempre cede o foco. Nada de tecla ou mouse simulado: pede a troca e, se ele recusar, põe a janela na frente sem o foco.
        SwitchToThisWindow(h, true); if (GetForegroundWindow() == h) return true;
        const uint still = 0x1 | 0x2 | 0x10;                                                       // sem mudar tamanho, lugar nem foco
        if ((GetWindowLongPtrW(h, -20) & 0x8) != 0) return SetWindowPos(h, -1, 0, 0, 0, 0, still);  // já era "sempre visível": continua sendo
        return SetWindowPos(h, -1, 0, 0, 0, 0, still) & SetWindowPos(h, -2, 0, 0, 0, 0, still);
    }
    public void MinimizeAll() { foreach (var w in List()) if (!IsIconic(w.Handle)) ShowWindowAsync(w.Handle, 6); }

    internal static string StateOf(nint h) => !IsWindow(h) ? "fechada" : IsIconic(h) ? "minimizada" : IsZoomed(h) ? "maximizada" : "normal";

    [UnmanagedFunctionPointer(CallingConvention.Winapi)] [return: MarshalAs(UnmanagedType.Bool)] private delegate bool Each(nint h, nint data);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumWindows(Each each, nint data);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindow(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(nint h);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsZoomed(nint h);
    [LibraryImport("user32.dll")] private static partial nint GetWindow(nint h, uint relation);
    [LibraryImport("user32.dll")] private static partial nint GetWindowLongPtrW(nint h, int index);
    [LibraryImport("user32.dll")] private static partial int GetWindowTextW(nint h, char* text, int most);
    [LibraryImport("user32.dll")] private static partial int GetClassNameW(nint h, char* text, int most);
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint h, out uint pid);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool ShowWindowAsync(nint h, int how);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetForegroundWindow(nint h);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PostMessageW(nint h, uint message, nint w, nint l);
    [LibraryImport("user32.dll")] private static partial void SwitchToThisWindow(nint h, [MarshalAs(UnmanagedType.Bool)] bool alt);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint h, nint after, int x, int y, int width, int height, uint flags);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint h, int attribute, out int value, int size);
    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool QueryFullProcessImageNameW(nint process, uint flags, char* name, ref int size);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
}

/// <summary>WinGet, só com o repositório "winget" da Microsoft. Cada texto é um argumento separado; não há interpretador de comandos no meio.</summary>
public sealed class WinGet : IPackageManager
{
    private static readonly string Program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
    private static readonly string[] Common = ["--source", "winget", "--accept-source-agreements", "--disable-interactivity"];
    public bool Available => File.Exists(Program);

    public async Task<IReadOnlyList<PackageSummary>> SearchAsync(string name, CancellationToken cancellation) =>
        WinGetOutput.Table((await RunAsync(["search", "--query", name, "--count", "20", .. Common], cancellation)).Text);
    public async Task<PackageDetails?> DescribeAsync(string id, CancellationToken cancellation) =>
        WinGetOutput.Details((await RunAsync(["show", "--id", Checked(id), "--exact", .. Common], cancellation)).Text, id);
    public async Task<bool> IsInstalledAsync(string id, CancellationToken cancellation) =>
        (await RunAsync(["list", "--id", Checked(id), "--exact", .. Common], cancellation)).Code == 0;
    public async Task<bool> InstallAsync(string id, CancellationToken cancellation)
    {
        var (code, text) = await RunAsync(["install", "--id", Checked(id), "--exact", "--silent", "--accept-package-agreements", .. Common], cancellation);
        if (code != 0) Log.Write($"WinGet não instalou {id} (código 0x{code:X8}): {text[Math.Max(0, text.Length - 400)..].ReplaceLineEndings(" ")}");
        return code == 0;
    }
    private static string Checked(string id) => WinGetOutput.IsId(id) ? id : throw new ArgumentException("Identificador fora do formato oficial.", nameof(id));

    private static async Task<(int Code, string Text)> RunAsync(string[] arguments, CancellationToken cancellation)
    {
        var info = new ProcessStartInfo(Program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("O WinGet não abriu.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None); _ = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try { await process.WaitForExitAsync(cancellation); }
        catch (OperationCanceledException) { try { process.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } throw; }
        return (process.ExitCode, await output);
    }
}

/// <summary>A área de transferência, lida ou escrita só quando a pessoa pede.</summary>
internal sealed class WindowsClipboard : Aura.Core.Documents.IClipboard
{
    public string? Read() => Sta.RunAsync(() => { try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch (System.Runtime.InteropServices.ExternalException) { return null; } }).GetAwaiter().GetResult();
    public void Write(string text) => Sta.RunAsync(() => { Clipboard.SetDataObject(text, true, 5, 100); return true; }).GetAwaiter().GetResult();
}

/// <summary>Partes do Windows que só funcionam em uma thread com "apartment" próprio.</summary>
internal static class Sta
{
    public static Task<T> RunAsync<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { done.SetResult(work()); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true, Name = "Aura STA" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        return done.Task;
    }
}
