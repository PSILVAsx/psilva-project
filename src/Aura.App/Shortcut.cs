using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Aura.App;

/// <summary>
/// Atalho "AURA" no menu Iniciar, com Ctrl + Alt + A. Quem vigia a tecla é o próprio Windows,
/// então ela funciona com a AURA desativada, sem nenhum programa rodando.
/// </summary>
internal static class Shortcut
{
    public const string Keys = "Ctrl + Alt + A";
    private const short CtrlAltA = 0x0600 | 'A';
    public static string File { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AURA.lnk");

    /// <summary>Cria ou corrige, se a pasta do aplicativo mudou.</summary>
    public static void Ensure(string file, string program)
    {
        if (Target(file) == program) return;
        var link = (IShellLink)new ShellLink();
        try { link.SetPath(program); link.SetWorkingDirectory(Path.GetDirectoryName(program)!); link.SetDescription("AURA, assistente pessoal"); link.SetHotkey(CtrlAltA); ((IPersistFile)link).Save(file, true); }
        finally { Marshal.ReleaseComObject(link); }
    }

    public static string? Target(string file)
    {
        if (!System.IO.File.Exists(file)) return null;
        var link = (IShellLink)new ShellLink();
        try { ((IPersistFile)link).Load(file, 0); link.GetHotkey(out var key); var path = new char[1024]; link.GetPath(path, path.Length, 0, 0); return key == CtrlAltA ? new string(path).TrimEnd('\0').Split('\0')[0] : null; }
        catch (COMException) { return null; }
        finally { Marshal.ReleaseComObject(link); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink;
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] file, int size, nint data, uint flags);
        void GetIDList(out nint list); void SetIDList(nint list);
        void GetDescription(nint text, int size); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory(nint text, int size); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetArguments(nint text, int size); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetHotkey(out short key); void SetHotkey(short key);
        void GetShowCmd(out int show); void SetShowCmd(int show);
        void GetIconLocation(nint text, int size, out int index); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(nint window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
