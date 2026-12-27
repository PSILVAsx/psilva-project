using Aura.Core.Storage;
using Microsoft.Win32;

namespace Aura.App;

/// <summary>A pasta de dados. A escolha fica no registro do usuário, para valer também depois de atualizar o programa.</summary>
internal static class DataFolder
{
    private const string Key = @"Software\Aura", Value = "Dados";
    public static string Usual { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aura");
    private static string? _current;
    /// <summary>Sem <see cref="Settle"/> (verificação automática), a pasta de sempre.</summary>
    public static string Current => _current ?? Usual;

    /// <summary>Roda uma vez, antes de tudo. Falso: não dá para continuar.</summary>
    public static bool Settle()
    {
        var saved = Saved; var beside = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory); var wanted = DataPlace.Choose(saved, beside, Usual, OwnDisk(beside));
        if (saved is not null && !Directory.Exists(saved) && !Directory.Exists(Path.GetPathRoot(saved)))
        {
            // Abrir vazia faria parecer que as memórias sumiram.
            MessageBox.Show($"Os dados da AURA ficam em {saved}, e esse disco não está disponível agora. Ligue o disco e abra de novo.", "AURA", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false;
        }
        try
        {
            var used = Directory.Exists(wanted) && Directory.EnumerateFileSystemEntries(wanted).Any();
            if (saved is null && wanted != Usual && !used && DataPlace.Size(Usual) > 0 && !Bring(wanted)) Saved = saved = wanted = Usual;
            Directory.CreateDirectory(wanted); _current = wanted; if (wanted != Usual || saved is not null) Saved = wanted;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _current = Usual; Log.Write($"Pasta de dados {wanted} não serviu: {e.Message}");
            MessageBox.Show($"Não consegui usar {wanted}.\n\n{e.Message}\n\nPor enquanto os dados ficam em {Usual}.", "AURA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return true;
    }

    /// <summary>Já há dados no disco do Windows: pergunta e leva tudo. Falso: a pessoa preferiu deixar lá.</summary>
    private static bool Bring(string to)
    {
        var size = DataPlace.Size(Usual); var move = new TaskDialogButton($"Mover para {Path.GetPathRoot(to)}"); var stay = new TaskDialogButton("Deixar onde está");
        if (TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "AURA", Heading = $"Guardar tudo em {to}?", Icon = TaskDialogIcon.Information, Buttons = { move, stay }, DefaultButton = move,
            Text = $"A escuta, a voz, o cérebro e as memórias estão em {Usual} ({Math.Max(1, size / 1_000_000)} MB). Eu copio, confiro e só depois apago de lá.",
        }) != move) return false;
        Exception? failed = null; var wait = new TaskDialogButton("Movendo...") { Enabled = false };
        var page = new TaskDialogPage { Caption = "AURA", Heading = "Movendo os dados", Text = "Pode levar alguns minutos se o cérebro já foi baixado.", Buttons = { wait }, ProgressBar = new TaskDialogProgressBar(TaskDialogProgressBarState.Marquee) };
        page.Created += async (_, _) => { try { await Task.Run(() => DataPlace.Move(Usual, to)); } catch (Exception e) { failed = e; } page.BoundDialog?.Close(); };
        TaskDialog.ShowDialog(page); if (failed is not null) throw failed is IOException or UnauthorizedAccessException ? failed : new IOException(failed.Message, failed); return true;
    }

    private static bool OwnDisk(string folder)
    {
        var root = Path.GetPathRoot(folder); if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        return !root.Equals(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase) && new DriveInfo(root).DriveType == DriveType.Fixed;
    }
    private static string? Saved
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Value) as string; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Key); k.SetValue(Value, value!); }
    }
}
