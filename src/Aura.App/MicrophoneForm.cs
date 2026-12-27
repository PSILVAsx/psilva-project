namespace Aura.App;

/// <summary>Abre todos os microfones ao mesmo tempo e mostra qual se mexe quando a pessoa fala. O som não é guardado nem sai daqui.</summary>
internal sealed class MicrophoneForm : Form
{
    private readonly CancellationTokenSource _stop = new();
    private readonly List<(string Id, WasapiMicrophone Microphone, Bar Bar, Label Note, Button Use)> _all = [];
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 80 };
    public string? Chosen { get; private set; }

    public MicrophoneForm(string current)
    {
        var night = Color.FromArgb(9, 14, 32); Text = "AURA: testar microfones"; Icon = AuraIcon.Create(32); BackColor = night; ForeColor = Color.FromArgb(233, 240, 255); Font = new("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var page = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new(20), BackColor = night }; Controls.Add(page);
        void Wide(Control c) { page.Controls.Add(c); page.SetColumnSpan(c, 2); }
        Label Line(string text, float size, Color color) => new() { Text = text, AutoSize = true, MaximumSize = new(560, 0), Font = new("Segoe UI", size), ForeColor = color, Margin = new(3, 3, 3, 10) };
        var soft = Color.FromArgb(143, 162, 201); Wide(Line("Fale alguma coisa", 15, ForeColor)); Wide(Line("A barra que se mexer é a do seu microfone. Clique em Usar este ao lado dela.", 10, soft));
        IReadOnlyList<(string Id, string Name)> found = []; try { found = WasapiMicrophone.Devices(); } catch (Exception e) { Log.Write("Microfones não listados: " + e.Message); }
        foreach (var (id, name) in found)
        {
            var box = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Margin = new(0, 0, 12, 12) }; var bar = new Bar { Width = 420, Height = 14, Margin = new(3, 4, 3, 2) }; var note = Line("abrindo...", 9, soft); note.Margin = new(3, 0, 3, 0);
            box.Controls.Add(new Label { Text = name + (id == current ? "  (em uso)" : ""), AutoSize = true, MaximumSize = new(420, 0) }); box.Controls.Add(bar); box.Controls.Add(note);
            var use = new Button { Text = "Usar este", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(23, 73, 140), Padding = new(8, 3, 8, 3), Anchor = AnchorStyles.Left }; use.Click += (_, _) => { Chosen = id; DialogResult = DialogResult.OK; };
            page.Controls.Add(box); page.Controls.Add(use); var microphone = new WasapiMicrophone { Device = id }; microphone.Heard += v => bar.Level = v; _all.Add((id, microphone, bar, note, use));
        }
        if (found.Count == 0) Wide(Line("O Windows não mostra nenhum microfone ligado.", 11, Color.FromArgb(255, 185, 92)));
        Wide(Line("Nenhuma barra se mexe? O Windows pode estar bloqueando. Ligue \"Permitir que aplicativos da área de trabalho acessem o microfone\".", 10, soft));
        var privacy = new Button { Text = "Abrir a permissão do Windows", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new(8, 3, 8, 3) };
        privacy.Click += (_, _) => { using var _p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true }); }; Wide(privacy);
        foreach (var x in _all) _ = ListenAsync(x.Microphone, x.Bar, x.Note);
        _clock.Tick += (_, _) => { foreach (var x in _all) x.Bar.Invalidate(); }; _clock.Start();
        FormClosed += (_, _) => { _clock.Dispose(); _stop.Cancel(); foreach (var x in _all) x.Microphone.Dispose(); };
    }

    private async Task ListenAsync(WasapiMicrophone microphone, Bar bar, Label note)
    {
        try
        {
            var zero = 0;
            while (true)
            {
                var frame = await microphone.ReadAsync(_stop.Token); zero = Voice.AudioFormat.Rms(frame) == 0 ? zero + 1 : 0;
                note.Text = bar.Most > .45 ? "ouvindo você" : zero > 25 ? "ligado, mas só manda silêncio" : "ligado";
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (!IsDisposed) { note.Text = e.Message; note.ForeColor = Color.FromArgb(255, 185, 92); }
        catch (Exception) { /* fechou no meio */ }
    }

    private sealed class Bar : Control
    {
        private double _level;
        public Bar() => DoubleBuffered = true;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public double Level { get => _level; set { _level = Math.Max(value, _level * .8); Most = Math.Max(Most * .995, value); } }
        public double Most { get; private set; }
        protected override void OnPaint(PaintEventArgs e)
        {
            using var rail = new SolidBrush(Color.FromArgb(28, 40, 74)); using var full = new SolidBrush(Most > .45 ? Color.FromArgb(111, 227, 180) : Color.FromArgb(88, 180, 255)); using var mark = new SolidBrush(Color.White);
            e.Graphics.FillRectangle(rail, ClientRectangle); e.Graphics.FillRectangle(full, 0, 0, (int)(Width * _level), Height); if (Most > .02) e.Graphics.FillRectangle(mark, Math.Min(Width - 2, (int)(Width * Most)), 0, 2, Height);
        }
    }
}
