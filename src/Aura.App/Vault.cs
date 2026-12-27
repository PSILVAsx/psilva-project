using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Aura.App;

/// <summary>Gerenciador de Credenciais do Windows, cifrado para o usuário atual. O que foi lido fica na memória para não abrir o cofre a cada fala.</summary>
internal static partial class Vault
{
    private const int Generic = 1, LocalMachine = 2, NotFound = 1168;
    private static readonly Dictionary<string, (string User, string Secret)?> Known = []; private static readonly Lock Gate = new();

    public static (string User, string Secret)? Load(string target)
    {
        lock (Gate)
        {
            if (Known.TryGetValue(target, out var known)) return known;
            if (!CredRead(target, Generic, 0, out var p)) return Known[target] = null;
            try
            {
                var c = Marshal.PtrToStructure<Credential>(p); var bytes = new byte[c.BlobSize]; Marshal.Copy(c.Blob, bytes, 0, bytes.Length);
                return Known[target] = (Marshal.PtrToStringUni(c.UserName) ?? "", Encoding.UTF8.GetString(bytes));
            }
            finally { CredFree(p); }
        }
    }

    public static void Save(string target, string user, string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret); nint blob = Marshal.AllocHGlobal(bytes.Length), name = Marshal.StringToHGlobalUni(target), who = Marshal.StringToHGlobalUni(user);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var c = new Credential { Type = Generic, TargetName = name, UserName = who, Blob = blob, BlobSize = bytes.Length, Persist = LocalMachine };
            if (!CredWrite(in c, 0)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        finally { Marshal.FreeHGlobal(blob); Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(who); lock (Gate) Known.Remove(target); }
    }

    public static void Delete(string target)
    {
        if (!CredDelete(target, Generic, 0) && Marshal.GetLastPInvokeError() is var e and not NotFound) throw new Win32Exception(e);
        lock (Gate) Known.Remove(target);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential { public int Flags, Type; public nint TargetName, Comment; public long LastWritten; public int BlobSize; public nint Blob; public int Persist, AttributeCount; public nint Attributes, TargetAlias, UserName; }
    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredRead(string target, int type, int flags, out nint credential);
    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredWrite(in Credential credential, int flags);
    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredDelete(string target, int type, int flags);
    [LibraryImport("advapi32.dll")] private static partial void CredFree(nint credential);
}
