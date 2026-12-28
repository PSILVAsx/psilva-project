using Aura.Voice;

namespace Aura.App;

/// <summary>Guarda a chave da voz no cofre do Windows.</summary>
internal static class SpeechKey
{
    private const string Target = "Aura/VozMicrosoft";
    public static SpeechAccount? Load() => Vault.Load(Target) is { } k ? new(k.Secret, k.User) : null;
    public static void Save(SpeechAccount account) => Vault.Save(Target, account.Region, account.Key);
    public static void Delete() => Vault.Delete(Target);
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
