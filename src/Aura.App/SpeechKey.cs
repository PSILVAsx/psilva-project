using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Aura.Voice;

namespace Aura.App;

/// <summary>Guarda a chave da voz no Gerenciador de Credenciais do Windows, cifrada para o usuário atual.</summary>
internal static partial class SpeechKey
{
    private const string Target = "Aura/VozMicrosoft"; private const int Generic = 1, LocalMachine = 2, NotFound = 1168;
    private static SpeechAccount? _known; private static bool _read; private static readonly Lock Gate = new();

    public static SpeechAccount? Load()
    {
        lock (Gate)
        {
            if (_read) return _known;
            _read = true; _known = null;
            if (!CredRead(Target, Generic, 0, out var p)) return null;
            try
            {
                var c = Marshal.PtrToStructure<Credential>(p); var bytes = new byte[c.BlobSize]; Marshal.Copy(c.Blob, bytes, 0, bytes.Length);
                return _known = new(Encoding.UTF8.GetString(bytes), Marshal.PtrToStringUni(c.UserName) ?? "");
            }
            finally { CredFree(p); }
        }
    }

    public static void Save(SpeechAccount account)
    {
        var bytes = Encoding.UTF8.GetBytes(account.Key); nint blob = Marshal.AllocHGlobal(bytes.Length), target = Marshal.StringToHGlobalUni(Target), user = Marshal.StringToHGlobalUni(account.Region);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var c = new Credential { Type = Generic, TargetName = target, UserName = user, Blob = blob, BlobSize = bytes.Length, Persist = LocalMachine };
            if (!CredWrite(in c, 0)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        finally { Marshal.FreeHGlobal(blob); Marshal.FreeHGlobal(target); Marshal.FreeHGlobal(user); lock (Gate) _read = false; }
    }

    public static void Delete()
    {
        if (!CredDelete(Target, Generic, 0) && Marshal.GetLastPInvokeError() is var e and not NotFound) throw new Win32Exception(e);
        lock (Gate) _read = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential { public int Flags, Type; public nint TargetName, Comment; public long LastWritten; public int BlobSize; public nint Blob; public int Persist, AttributeCount; public nint Attributes, TargetAlias, UserName; }
    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredRead(string target, int type, int flags, out nint credential);
    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredWrite(in Credential credential, int flags);
    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredDelete(string target, int type, int flags);
    [LibraryImport("advapi32.dll")] private static partial void CredFree(nint credential);
}

/// <summary>Janela para colar a chave uma única vez. Chave não se dita em voz alta.</summary>
internal sealed class SpeechKeyForm : Form
{
    private readonly TextBox _key = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill }, _region = new() { Dock = DockStyle.Fill, PlaceholderText = "brazilsouth" };
    public SpeechAccount Account => new(_key.Text.Trim(), _region.Text.Trim().ToLowerInvariant());

    public SpeechKeyForm()
    {
        Text = "Voz William"; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(460, 250); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; TopMost = true;
        var save = new Button { Text = "Ativar", AutoSize = true }; var remove = new Button { Text = "Remover chave", AutoSize = true, DialogResult = DialogResult.Abort, Enabled = SpeechKey.Load() is not null }; var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) => { if (Account.Valid) DialogResult = DialogResult.OK; else MessageBox.Show(this, "Confira a chave e a região. As duas aparecem na página do recurso de Fala, em \"Chaves e ponto de extremidade\".", Text); };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true }; buttons.Controls.AddRange([cancel, save, remove]);
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(14), ColumnCount = 1 };
        foreach (var c in new Control[] { Note("O texto das respostas passa a ir para a Microsoft virar voz. O som do microfone não vai. Use um recurso do plano gratuito F0."), Note("Chave"), _key, Note("Região"), _region, buttons }) table.Controls.Add(c);
        Controls.Add(table); AcceptButton = save; CancelButton = cancel;
        static Label Note(string t) => new() { Text = t, AutoSize = true, MaximumSize = new(430, 0), Margin = new(3, 6, 3, 2) };
    }
}
