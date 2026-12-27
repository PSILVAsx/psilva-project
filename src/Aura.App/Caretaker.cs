using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Aura.Core.Care;
using Microsoft.Win32;

namespace Aura.App;

/// <summary>O lado Windows do cuidado com o computador. Nada aqui recebe texto livre nem monta linha de comando.</summary>
public sealed partial class Caretaker : ICaretaker
{
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string WinGetPath = Path.Combine(Local, @"Microsoft\WindowsApps\winget.exe"), Defender = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");

    // Lista fechada. De propósito ficam de fora: Downloads, documentos, cookies, senhas e o cache da placa de vídeo, que os jogos usam.
    public IReadOnlyList<JunkPlace> Places()
    {
        var two = TimeSpan.FromDays(2); // Se alguém apontou a pasta temporária para outro lugar, ela pode ter coisa que importa: fica de fora.
        var temp = Path.GetFullPath(Path.GetTempPath()); var places = new List<JunkPlace>(); if (temp.StartsWith(Path.Combine(Local, "Temp") + "\\", StringComparison.OrdinalIgnoreCase)) places.Add(new("temp", "temporários antigos", temp, two));
        places.Add(new("reports", "relatórios de erro", Path.Combine(Local, "CrashDumps"), two));
        foreach (var f in new[] { "ReportArchive", "ReportQueue" }) places.Add(new("reports", "relatórios de erro", Path.Combine(Local, @"Microsoft\Windows\WER", f), two));
        foreach (var (name, process, folder) in new[] { ("cache do Chrome", "chrome", @"Google\Chrome\User Data"), ("cache do Edge", "msedge", @"Microsoft\Edge\User Data"), ("cache do Brave", "brave", @"BraveSoftware\Brave-Browser\User Data") })
            foreach (var profile in Folders(Path.Combine(Local, folder)).Where(p => Path.GetFileName(p) is "Default" || Path.GetFileName(p).StartsWith("Profile ", StringComparison.Ordinal)))
                foreach (var cache in new[] { @"Cache\Cache_Data", "Code Cache", "GPUCache" }) places.Add(new("browser", name, Path.Combine(profile, cache), TimeSpan.Zero, process));
        places.AddRange(Folders(Path.Combine(Local, @"Mozilla\Firefox\Profiles")).Select(p => new JunkPlace("browser", "cache do Firefox", Path.Combine(p, "cache2"), TimeSpan.Zero, "firefox")));
        return places;
    }
    private static string[] Folders(string path) { try { return Directory.Exists(path) ? Directory.GetDirectories(path) : []; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    public bool Running(string process) { var all = Process.GetProcessesByName(process); foreach (var p in all) p.Dispose(); return all.Length > 0; }

    // ---- Lixeira
    public (long Bytes, long Items)? Bin() { var i = new BinInfo { Length = Marshal.SizeOf<BinInfo>() }; return SHQueryRecycleBinW(null, ref i) == 0 ? (i.Bytes, i.Items) : null; }
    public bool EmptyBin() => SHEmptyRecycleBinW(0, null, 7) == 0;                        // sem perguntar de novo, sem janela, sem som: a pergunta já foi feita por voz

    // ---- Programas instalados
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private static IEnumerable<(RegistryHive Hive, RegistryView View)> Hives => [(RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Registry64)];

    public Task<IReadOnlyList<InstalledProgram>> ProgramsAsync(CancellationToken cancellation) => Task.Run(() => Installed(), cancellation);
    private static IReadOnlyList<InstalledProgram> Installed()
    {
        var used = Opened(); var all = new List<InstalledProgram>();
        foreach (var (hive, view) in Hives)
        {
            using var root = RegistryKey.OpenBaseKey(hive, view); using var list = root.OpenSubKey(Uninstall); if (list is null) continue;
            foreach (var code in list.GetSubKeyNames())
                try
                {
                    using var k = list.OpenSubKey(code); if (k?.GetValue("DisplayName") is not string { Length: > 1 } name || k.GetValue("SystemComponent") is 1 || k.GetValue("ParentKeyName") is not null || k.GetValue("ReleaseType") is "Security Update" or "Update Rollup" or "Hotfix") continue;
                    var place = (k.GetValue("InstallLocation") as string)?.Trim('"', ' ').TrimEnd('\\'); var size = k.GetValue("EstimatedSize") is int kb ? (uint)kb / 1024.0 : 0;
                    all.Add(new(name.Trim(), code, (k.GetValue("Publisher") as string)?.Trim() is { Length: > 0 } by ? by : null, size, DateTime.TryParseExact(k.GetValue("InstallDate") as string, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var on) ? on : null, LastUse(name, place, used)));
                }
                catch (System.Security.SecurityException) { }
        }
        return [.. all.GroupBy(p => p.Name).Select(g => g.MaxBy(p => p.SizeMb)!)];
    }

    /// <summary>O que o próprio Windows anota ao abrir programas pelo menu, pela barra ou pela área de trabalho.</summary>
    private static List<(string Path, DateTime At)> Opened()
    {
        var all = new List<(string, DateTime)>(); using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"); if (root is null) return all;
        foreach (var id in root.GetSubKeyNames())
        {
            using var count = root.OpenSubKey(id + @"\Count"); if (count is null) continue;
            foreach (var value in count.GetValueNames())
                if (count.GetValue(value) is byte[] { Length: >= 68 } data && BitConverter.ToInt64(data, 60) is > 0 and < 2650467743990000000 and var at) all.Add((new string([.. value.Select(Turn)]), DateTime.FromFileTime(at)));
        }
        return all;
        static char Turn(char c) => char.IsAsciiLetterLower(c) ? (char)((c - 'a' + 13) % 26 + 'a') : char.IsAsciiLetterUpper(c) ? (char)((c - 'A' + 13) % 26 + 'A') : c;
    }
    private static DateTime? LastUse(string name, string? place, List<(string Path, DateTime At)> opened)
    {
        // A pasta Arquivos de Programas aparece como um código entre chaves; o último nome da pasta basta para reconhecer.
        var folder = place is { Length: > 3 } ? "\\" + Path.GetFileName(place) + "\\" : null; if (folder?.Length < 5) folder = null; var hits = opened.Where(o => folder is not null && o.Path.Contains(folder, StringComparison.OrdinalIgnoreCase) || Path.GetFileNameWithoutExtension(o.Path) is { Length: > 3 } file && name.StartsWith(file, StringComparison.OrdinalIgnoreCase)).ToList();
        return hits.Count == 0 ? null : hits.Max(o => o.At);
    }

    public async Task<bool> UninstallAsync(InstalledProgram program, CancellationToken cancellation)
    {
        if (!File.Exists(WinGetPath)) { Log.Write("Sem WinGet para desinstalar."); return false; }
        // O código veio do registro do Windows e vai como um argumento só; quem executa o desinstalador é o WinGet.
        var (code, text) = await RunAsync(WinGetPath, ["uninstall", "--product-code", program.Code, "--exact", "--silent", "--accept-source-agreements", "--disable-interactivity"], cancellation);
        if (code != 0) Log.Write($"WinGet não desinstalou {program.Name} (código 0x{code:X8}): {text[Math.Max(0, text.Length - 400)..].ReplaceLineEndings(" ")}");
        for (var i = 0; i < 10; i++) { if (!Installed().Any(p => p.Code == program.Code)) return true; if (code != 0) return false; await Task.Delay(1000, cancellation); }
        return false;
    }

    // ---- O que abre com o Windows
    public IReadOnlyList<string> Startup() => [.. StartupPaths().Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase)];
    private static List<(string Name, string? Path)> StartupPaths()
    {
        var all = new List<(string, string?)>(); const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        foreach (var (hive, view) in Hives)
        {
            using var root = RegistryKey.OpenBaseKey(hive, view); using var k = root.OpenSubKey(run); using var off = root.OpenSubKey(approved + (view == RegistryView.Registry32 ? "Run32" : "Run")); if (k is null) continue;
            foreach (var name in k.GetValueNames().Where(n => n.Length > 0)) if (off?.GetValue(name) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0) all.Add((name, Executable(k.GetValue(name) as string)));
        }
        foreach (var folder in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
            try { if (Environment.GetFolderPath(folder) is { Length: > 0 } f && Directory.Exists(f)) all.AddRange(Directory.GetFiles(f, "*.lnk").Select(l => (Path.GetFileNameWithoutExtension(l), Shortcut.Target(l)))!); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException) { }
        return all;
    }
    private static string? Executable(string? command)
    {
        if (command is null) return null; var s = Environment.ExpandEnvironmentVariables(command).Trim(); if (s.StartsWith('"')) return s.IndexOf('"', 1) is > 1 and var end ? s[1..end] : null;
        return s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) is > 0 and var at ? s[..(at + 4)] : null;
    }

    // ---- Segurança
    public Task<SecurityState> SecurityAsync(CancellationToken cancellation) => Task.Run(() =>
    {
        string? name = null; bool? active = null; int? age = null;
        try
        {
            using var other = new ManagementObjectSearcher(@"\\.\root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
            // O estado é um número em que o segundo byte diz se a proteção está ligada.
            foreach (var item in other.Get()) using (item) { var on = ((Convert.ToInt32(item["productState"]) >> 12) & 0xF) == 1; if (active != true) { name = item["displayName"] as string; active = on; } }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { }
        try
        {
            using var own = new ManagementObjectSearcher(@"\\.\root\Microsoft\Windows\Defender", "SELECT RealTimeProtectionEnabled, AntivirusSignatureAge FROM MSFT_MpComputerStatus");
            foreach (var item in own.Get()) using (item) if (name is null || name.Contains("Defender", StringComparison.OrdinalIgnoreCase)) { name ??= "Windows Defender"; active = item["RealTimeProtectionEnabled"] as bool? ?? active; age = item["AntivirusSignatureAge"] is { } a && Convert.ToInt64(a) is >= 0 and < 10_000 and var days ? (int)days : null; }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { }
        return new SecurityState(name, active, age);
    }, cancellation);

    public Task<IReadOnlyList<RunningProgram>> RunningAsync(CancellationToken cancellation) => Task.Run<IReadOnlyList<RunningProgram>>(() =>
    {
        var starts = StartupPaths().Select(s => s.Path).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase); var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows); var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var all = new List<RunningProgram>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                cancellation.ThrowIfCancellationRequested();
                if (p.Id is 0 or 4 || WindowsWindows.PathOf((uint)p.Id) is not { } path || path.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase) || path.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) || !paths.Add(path)) continue;
                all.Add(new(Path.GetFileNameWithoutExtension(path), path, Signed(path), starts.Contains(path)));
            }
        return all;
    }, cancellation);

    // Só pergunta: "DisableRemediation" impede que o antivírus apague algo sem a pessoa decidir.
    public async Task<bool?> IsThreatAsync(string path, CancellationToken cancellation) => File.Exists(Defender) && File.Exists(path) ? Verdict(await RunAsync(Defender, ["-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation"], cancellation)) : null;
    public async Task<bool?> QuickScanAsync(CancellationToken cancellation) => File.Exists(Defender) ? Verdict(await RunAsync(Defender, ["-Scan", "-ScanType", "1"], cancellation)) : null;
    // 0 é limpo; 2 é ameaça, mas também erro: só vale quando o texto confirma.
    private static bool? Verdict((int Code, string Text) r) => r.Code == 0 ? false : r.Code == 2 && r.Text.Contains("threat", StringComparison.OrdinalIgnoreCase) && !r.Text.Contains("failed", StringComparison.OrdinalIgnoreCase) ? true : null;

    private static async Task<(int Code, string Text)> RunAsync(string program, string[] arguments, CancellationToken cancellation)
    {
        var info = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 }; foreach (var a in arguments) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Não abriu: " + program); process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None); _ = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try { await process.WaitForExitAsync(cancellation); }
        catch (OperationCanceledException) { try { process.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } throw; }
        return (process.ExitCode, await output);
    }

    /// <summary>Pergunta ao Windows se a assinatura digital do arquivo é válida, sem janela e sem internet.</summary>
    internal static bool? Signed(string path)
    {
        var name = Marshal.StringToHGlobalUni(path); var file = Marshal.AllocHGlobal(Marshal.SizeOf<TrustFile>()); var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        try
        {
            Marshal.StructureToPtr(new TrustFile { Size = (uint)Marshal.SizeOf<TrustFile>(), Path = name }, file, false);
            var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), Interface = 2, Union = 1, File = file, State = 1, Flags = 0x1000 | 0x10 }; var result = WinVerifyTrust(-1, ref action, ref data);
            data.State = 2; _ = WinVerifyTrust(-1, ref action, ref data);
            return result == 0 ? true : result == unchecked((int)0x800B0100) || result == unchecked((int)0x80096010) ? false : null;                // sem assinatura, ou arquivo alterado depois de assinado
        }
        finally { Marshal.FreeHGlobal(file); Marshal.FreeHGlobal(name); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct BinInfo { public int Length; public long Bytes, Items; }
    [StructLayout(LayoutKind.Sequential)] private struct TrustFile { public uint Size; public nint Path, Handle, Subject; }
    [StructLayout(LayoutKind.Sequential)] private struct TrustData { public uint Size; public nint Policy, Sip; public uint Interface, Revocation, Union; public nint File; public uint State; public nint StateData, Url; public uint Flags, Context; public nint Settings; }
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SHQueryRecycleBinW(string? root, ref BinInfo info);
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SHEmptyRecycleBinW(nint window, string? root, uint flags);
    [LibraryImport("wintrust.dll")] private static partial int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);
}
