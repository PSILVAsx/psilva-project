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
        var before = Saved; var beside = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory); var saved = DataPlace.Still(before, beside);
        if (saved is null && before is { Length: > 0 } && !Directory.Exists(Path.GetPathRoot(before)))
        {
            // Abrir vazia faria parecer que as memórias sumiram.
            MessageBox.Show($"Os dados da AURA ficam em {before}, e esse disco não está disponível agora. Ligue o disco e abra de novo.", "AURA", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false;
        }
        var wanted = DataPlace.Choose(saved, beside, Usual, OwnDisk(beside));
        try
        {
            var used = Directory.Exists(wanted) && Directory.EnumerateFileSystemEntries(wanted).Any();
            var bring = saved is null && wanted != Usual && !used && DataPlace.Size(Usual) > 0;
            if (bring && !Ask(wanted)) { Saved = saved = wanted = Usual; bring = false; }
            if (wanted != Usual) Unlock(Directory.Exists(wanted) && used ? wanted : Path.GetDirectoryName(wanted)!, beside);
            if (bring) Bring(wanted);
            Directory.CreateDirectory(wanted); _current = wanted; if (wanted != Usual || saved is not null) Saved = wanted;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _current = Usual; Log.Write($"Pasta de dados {wanted} não serviu: {e.Message}");
            MessageBox.Show($"Não consegui usar {wanted}.\n\n{e.Message}\n\nPor enquanto os dados ficam em {Usual}.", "AURA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return true;
    }

    /// <summary>Uma pasta criada como administrador não aceita gravação de quem a usa. Pede ao Windows, com a janela dele, para liberar só esta.</summary>
    private static void Unlock(string folder, string beside)
    {
        if (CanWrite(folder)) return;
        // Só a pasta do próprio programa, nunca a raiz de um disco.
        if (!(folder + "\\").StartsWith(beside + "\\", StringComparison.OrdinalIgnoreCase) || Path.GetPathRoot(beside) is not { } root || beside.Length <= root.Length) throw new UnauthorizedAccessException($"O Windows não deixa gravar em {folder}.");
        var allow = new TaskDialogButton("Liberar a pasta") { ShowShieldIcon = true };
        if (TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "AURA", Heading = $"Posso liberar {beside}?", Icon = TaskDialogIcon.Information, Buttons = { allow, TaskDialogButton.Cancel }, DefaultButton = allow,
            Text = "Essa pasta foi criada como administrador, e por isso não consigo gravar nela. O Windows vai pedir a sua permissão. A liberação vale só para essa pasta e só para o seu usuário.",
        }) != allow) throw new UnauthorizedAccessException("A pasta não foi liberada.");
        Grant(beside); if (!CanWrite(folder)) throw new UnauthorizedAccessException("O Windows não liberou a pasta.");
    }
    internal static void Grant(string folder)
    {
        using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "icacls.exe"), $"\"{folder}\" /grant *{me.User!.Value}:(OI)(CI)M /C /Q") { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
            if (p is null || !p.WaitForExit(60_000)) throw new IOException("O Windows não terminou de liberar a pasta.");
        }
        catch (System.ComponentModel.Win32Exception) { throw new UnauthorizedAccessException("A permissão não foi dada."); }
    }
    internal static bool CanWrite(string folder)
    {
        try { var probe = Path.Combine(folder, $".aura-{Guid.NewGuid():N}"); Directory.CreateDirectory(probe); File.WriteAllText(Path.Combine(probe, "x"), ""); Directory.Delete(probe, true); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Já há dados no disco do Windows: pergunta antes de levar. Falso: a pessoa preferiu deixar lá.</summary>
    private static bool Ask(string to)
    {
        var size = DataPlace.Size(Usual); var move = new TaskDialogButton($"Mover para {Path.GetPathRoot(to)}"); var stay = new TaskDialogButton("Deixar onde está");
        return TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "AURA", Heading = $"Guardar tudo em {to}?", Icon = TaskDialogIcon.Information, Buttons = { move, stay }, DefaultButton = move,
            Text = $"A escuta, a voz, o cérebro e as memórias estão em {Usual} ({Math.Max(1, size / 1_000_000)} MB). Eu copio, confiro e só depois apago de lá.",
        }) == move;
    }
    private static void Bring(string to)
    {
        Exception? failed = null; var wait = new TaskDialogButton("Movendo...") { Enabled = false };
        var page = new TaskDialogPage { Caption = "AURA", Heading = "Movendo os dados", Text = "Pode levar alguns minutos se o cérebro já foi baixado.", Buttons = { wait }, ProgressBar = new TaskDialogProgressBar(TaskDialogProgressBarState.Marquee) };
        page.Created += async (_, _) => { try { await Task.Run(() => DataPlace.Move(Usual, to)); } catch (Exception e) { failed = e; } page.BoundDialog?.Close(); };
        TaskDialog.ShowDialog(page); if (failed is not null) throw failed is IOException or UnauthorizedAccessException ? failed : new IOException(failed.Message, failed);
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
