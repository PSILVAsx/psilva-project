using Aura.Brain;

namespace Aura.App;

/// <summary>As chaves dos provedores de IA, cada uma em um lugar próprio do cofre do Windows.</summary>
internal static class ProviderKeys
{
    private static string Target(string provider, string key) => $"Aura/IA/{provider}/{key}";
    public static string? Load(string provider, string key) => Vault.Load(Target(provider, key))?.Secret;
    public static void Save(string provider, Credential key, string secret) => Vault.Save(Target(provider, key.Id), key.Label, secret);
    public static void Delete(string provider, string key) => Vault.Delete(Target(provider, key));
}

/// <summary>A administração dos provedores de IA: quem está ligado, em que ordem, com que chaves, e como cada um está indo.</summary>
internal sealed class ProvidersForm : Form
{
    private const string On = "on", Rank = "rank", Weight = "weight", Cap = "cap";
    private readonly Switchboard _board; private readonly CancellationTokenSource _closing = new(); private bool _filling;
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells };
    private readonly Label _note = new() { AutoSize = true, MaximumSize = new(900, 0), Margin = new(3, 8, 3, 4) }, _status = new() { AutoSize = true, MaximumSize = new(900, 0), Margin = new(3, 4, 3, 4) };
    private readonly CheckBox _all = new() { Text = "Usar provedores da internet nas perguntas difíceis", AutoSize = true };
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 3000 };

    public ProvidersForm(Switchboard board)
    {
        _board = board; Text = "Provedores de IA"; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(960, 470); MinimumSize = new(760, 380); StartPosition = FormStartPosition.CenterScreen; MinimizeBox = false;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = On, HeaderText = "Ligado" });
        foreach (var (name, title, open) in new[] { ("name", "Provedor", false), (Rank, "Prioridade", true), (Weight, "Peso", true), (Cap, "Teto por dia", true), ("keys", "Chaves", false), ("state", "Situação", false), ("asked", "Pedidos hoje", false), ("time", "Tempo médio", false), ("limits", "Limites", false), ("fails", "Erros", false), ("tokens", "Tokens", false) })
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = title, ReadOnly = !open, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.CurrentCell is DataGridViewCheckBoxCell && _grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.CellValueChanged += (_, e) => Edited(e.RowIndex, e.ColumnIndex); _grid.SelectionChanged += (_, _) => Explain();
        _all.CheckedChanged += (_, _) => { if (!_filling) Keep(_board.Plan with { Enabled = _all.Checked }); };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        foreach (var (text, act) in new (string, Action)[] { ("Adicionar chave...", () => _ = AddKeyAsync()), ("Remover chave...", RemoveKey), ("Modelos...", () => _ = PickModelsAsync()), ("Novo provedor...", AddProvider), ("Remover provedor", RemoveProvider), ("Fechar", Close) })
        { var b = new Button { Text = text, AutoSize = true }; b.Click += (_, _) => act(); buttons.Controls.Add(b); }
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(14), ColumnCount = 1, RowCount = 5 }; table.RowStyles.Add(new(SizeType.AutoSize)); table.RowStyles.Add(new(SizeType.Percent, 100)); for (var i = 0; i < 3; i++) table.RowStyles.Add(new(SizeType.AutoSize));
        table.Controls.Add(_all); table.Controls.Add(_grid); table.Controls.Add(_note); table.Controls.Add(_status); table.Controls.Add(buttons); Controls.Add(table);
        Fill(); _tick.Tick += (_, _) => Measure(); _tick.Start();
    }

    private Provider? Chosen => _grid.CurrentRow?.Tag is string id ? _board.Plan.Providers.FirstOrDefault(p => p.Id == id) : null;
    private void Say(string text) => _status.Text = text;

    private void Fill(string? select = null)
    {
        select ??= _grid.CurrentRow?.Tag as string; _filling = true;
        try
        {
            _all.Checked = _board.Plan.Enabled; _grid.Rows.Clear();
            foreach (var s in _board.Status()) { var p = s.Provider; var row = _grid.Rows[_grid.Rows.Add(p.Enabled, p.Name, p.Priority, p.Weight, p.DailyLimit)]; row.Tag = p.Id; if (p.Id == select) _grid.CurrentCell = row.Cells["name"]; }
        }
        finally { _filling = false; }
        Measure(); Explain();
    }

    /// <summary>Só as colunas medidas mudam sozinhas, para não atrapalhar quem está digitando.</summary>
    private void Measure()
    {
        var all = _board.Status().ToDictionary(s => s.Provider.Id);
        foreach (DataGridViewRow row in _grid.Rows)
            if (row.Tag is string id && all.TryGetValue(id, out var s))
                foreach (var (name, value) in new[] { ("keys", $"{s.Provider.Keys.Count}"), ("state", s.Describe()), ("asked", $"{s.Today.Asked}"), ("time", s.Today.Answered == 0 ? "" : $"{s.Today.Latency:0.0} s"), ("limits", $"{s.Today.Limited}"), ("fails", s.Today.LastTrouble.Length > 0 && s.Today.Failed > 0 ? $"{s.Today.Failed} ({s.Today.LastTrouble})" : $"{s.Today.Failed}"), ("tokens", $"{s.Today.TokensIn + s.Today.TokensOut:N0}") })
                    if (row.Cells[name].Value as string != value) row.Cells[name].Value = value;
        Explain();
    }

    private void Explain() => _note.Text = Chosen is not { } p ? "" : $"{p.Name}: {p.Notice}\nModelos, do preferido ao último: {(p.Models.Count == 0 ? "nenhum; clique em Modelos" : string.Join(", ", p.Models))}.\n{Keys(p)}A reserva entra se a chave em uso for recusada. Quando o limite acaba, a vez é do próximo provedor.";
    private string Keys(Provider p) => p.Keys.Count == 0 ? "" : "Chaves: " + string.Join("; ", _board.Credentials(p).Select(k => $"{k.Key.Label}, {k.State}, {k.Today.Asked} pedidos hoje")) + ".\n";

    private bool Keep(ProviderPlan plan)
    {
        try { _board.Save(plan); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Não consegui gravar a configuração. " + e.Message); return false; }
    }

    private void Edited(int row, int column)
    {
        if (_filling || row < 0 || _grid.Rows[row].Tag is not string id || _board.Plan.Providers.FirstOrDefault(p => p.Id == id) is not { } p) return;
        var name = _grid.Columns[column].Name; if (name is not (On or Rank or Weight or Cap)) return; var cell = _grid.Rows[row].Cells[column].Value;
        if (name == On) p = p with { Enabled = cell is true };
        else if (!int.TryParse(cell?.ToString(), out var n) || n < (name == Cap ? 0 : 1) || n > (name == Rank ? 9 : name == Weight ? 100 : 100_000)) { Say(name == Rank ? "A prioridade vai de 1 a 9." : name == Weight ? "O peso vai de 1 a 100." : "O teto vai de 0, sem teto, a 100000."); BeginInvoke(() => Fill()); return; }
        else p = name == Rank ? p with { Priority = n } : name == Weight ? p with { Weight = n } : p with { DailyLimit = n };
        if (Keep(_board.Plan.With(p))) Say("Guardado."); Measure();
    }

    private async Task AddKeyAsync()
    {
        if (Chosen is not { } p) return;
        using var ask = new AskForm("Nova chave: " + p.Name, p.Notice + "\nUse só uma chave que seja sua ou que você tenha autorização para usar.", p.KeysPage, ("Apelido", "principal", false), ("Chave", "", true));
        if (ask.ShowDialog(this) != DialogResult.OK) return; var (label, secret) = (ask.Values[0], ask.Values[1]); if (secret.Length < 8 || secret.Any(char.IsWhiteSpace)) { Say("Confira a chave: ela parece incompleta."); return; }
        await TryAsync(async () =>
        {
            if (await _board.ModelsAsync(p, secret, _closing.Token) is not { } models) { Say($"{p.Name} não aceitou a chave."); return; }
            var key = new Credential(Guid.NewGuid().ToString("n")[..8], label.Length > 0 ? label : "chave"); ProviderKeys.Save(p.Id, key, secret);
            var now = _board.Plan.Providers.FirstOrDefault(x => x.Id == p.Id) ?? p; now = now with { Keys = [.. now.Keys, key], Enabled = now.Models.Count > 0 || now.Enabled };
            if (!Keep(_board.Plan.With(now))) { ProviderKeys.Delete(p.Id, key.Id); return; }
            Fill(p.Id); if (now.Models.Count == 0) { Say("Chave guardada no cofre do Windows. Agora escolha os modelos."); PickModels(now, models); } else Say("Chave guardada no cofre do Windows. Provedor ligado.");
        });
    }

    private void RemoveKey()
    {
        if (Chosen is not { } p) return; if (p.Keys.Count == 0) { Say("Este provedor não tem chave."); return; }
        using var pick = new PickForm("Remover chaves: " + p.Name, "Marque as que devem sair deste computador.", [.. p.Keys.Select(k => k.Label)], [], order: false); if (pick.ShowDialog(this) != DialogResult.OK) return;
        try { foreach (var i in pick.Indexes) ProviderKeys.Delete(p.Id, p.Keys[i].Id); if (Keep(_board.Plan.With(p with { Keys = [.. p.Keys.Where((_, i) => !pick.Indexes.Contains(i))] }))) Say("Chave removida deste computador."); }
        catch (System.ComponentModel.Win32Exception e) { Say("O Windows não deixou remover. " + e.Message); }
        Fill(p.Id);
    }

    private async Task PickModelsAsync()
    {
        if (Chosen is not { } p) return; if (p.Keys.Select(k => ProviderKeys.Load(p.Id, k.Id)).FirstOrDefault(s => s is not null) is not { } secret) { Say("Primeiro adicione uma chave: é ela que mostra os modelos."); return; }
        await TryAsync(async () => { if (await _board.ModelsAsync(p, secret, _closing.Token) is { } models) { Say(""); PickModels(p, models); } else Say($"{p.Name} não aceitou a chave."); });
    }
    private void PickModels(Provider p, IReadOnlyList<string> models)
    {
        string[] all = [.. p.Models, .. models.Except(p.Models)]; if (all.Length == 0) { Say("O serviço não listou modelos."); return; }
        using var pick = new PickForm("Modelos: " + p.Name, "Marque até cinco, na ordem de preferência. Confira no serviço quais são gratuitos.", all, [.. p.Models], order: true); if (pick.ShowDialog(this) != DialogResult.OK) return;
        if (Keep(_board.Plan.With(p with { Models = [.. pick.Indexes.Take(5).Select(i => all[i])], Enabled = pick.Indexes.Count > 0 }))) Say("Modelos guardados."); Fill(p.Id);
    }

    private void AddProvider()
    {
        using var ask = new AskForm("Novo provedor", "Serve qualquer serviço que use o protocolo comum de conversa (chat/completions). Confira antes as regras de uso e o que ele faz com os dados.", "", ("Nome", "", false), ("Endereço, até antes de /chat/completions", "https://", false));
        if (ask.ShowDialog(this) != DialogResult.OK) return; var p = new Provider("p" + Guid.NewGuid().ToString("n")[..8], ask.Values[0], ask.Values[1]) { Priority = 3 };
        if (p.Name.Length == 0 || !p.Safe) { Say("Preencha o nome e um endereço público que comece com https://."); return; }
        if (_board.Plan.Providers.Any(x => new Uri(x.Address).Host.Equals(new Uri(p.Address).Host, StringComparison.OrdinalIgnoreCase))) { Say("Esse serviço já está na lista. Cada serviço tem um cadastro só; adicione a chave nele."); return; }
        if (Keep(_board.Plan.With(p))) { Fill(p.Id); Say("Provedor criado, desligado. Agora adicione a chave."); }
    }

    private void RemoveProvider()
    {
        if (Chosen is not { } p) return; if (ProviderPlan.Known.Any(k => k.Id == p.Id)) { Say("Este já vem com a AURA. Desligue-o ou remova a chave."); return; }
        if (MessageBox.Show(this, $"Remover {p.Name} e as chaves dele deste computador?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { foreach (var k in p.Keys) ProviderKeys.Delete(p.Id, k.Id); } catch (System.ComponentModel.Win32Exception e) { Say("O Windows não deixou remover a chave. " + e.Message); return; }
        if (Keep(_board.Plan with { Providers = [.. _board.Plan.Providers.Where(x => x.Id != p.Id)] })) Say("Provedor removido."); Fill();
    }

    private async Task TryAsync(Func<Task> work)
    {
        Say("Conferindo..."); UseWaitCursor = true;
        try { await work(); }
        catch (Exception e) when (e is HttpRequestException or System.Text.Json.JsonException) { Say("O serviço não respondeu como esperado. Confira a internet e o endereço."); }
        catch (OperationCanceledException) { if (!IsDisposed) Say("O serviço demorou demais."); }
        catch (FormatException e) { Say(e.Message); }
        catch (System.ComponentModel.Win32Exception e) { Say("O Windows não deixou guardar a chave. " + e.Message); }
        finally { if (!IsDisposed) UseWaitCursor = false; }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { _tick.Dispose(); _closing.Cancel(); base.OnFormClosed(e); }

    private abstract class SmallForm : Form
    {
        protected void Build(string title, string note, Control[] rows)
        {
            Text = title; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
            var ok = new Button { Text = "Continuar", AutoSize = true, DialogResult = DialogResult.OK }; var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel }; var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill }; buttons.Controls.AddRange([cancel, ok]);
            var table = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(14), ColumnCount = 1 }; table.Controls.Add(Line(note)); foreach (var r in rows) table.Controls.Add(r); table.Controls.Add(buttons); Controls.Add(table); AcceptButton = ok; CancelButton = cancel;
        }
        protected static Label Line(string t) => new() { Text = t, AutoSize = true, MaximumSize = new(470, 0), Margin = new(3, 6, 3, 2) };
    }

    private sealed class AskForm : SmallForm
    {
        private readonly TextBox[] _boxes; public string[] Values => [.. _boxes.Select(b => b.Text.Trim())];
        public AskForm(string title, string note, string page, params (string Label, string Text, bool Secret)[] fields)
        {
            _boxes = [.. fields.Select(f => new TextBox { Width = 470, Text = f.Text, UseSystemPasswordChar = f.Secret })]; var rows = new List<Control>();
            if (page.Length > 0) { var link = new LinkLabel { Text = "Abrir a página do serviço e criar a chave", AutoSize = true, Margin = new(3, 6, 3, 2) }; link.LinkClicked += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception e) { Log.Write("Página não abriu: " + e.Message); } }; rows.Add(link); }
            for (var i = 0; i < fields.Length; i++) { rows.Add(Line(fields[i].Label)); rows.Add(_boxes[i]); } Build(title, note, [.. rows]);
        }
    }

    private sealed class PickForm : SmallForm
    {
        private readonly List<int> _picked; public IReadOnlyList<int> Indexes => _picked;
        public PickForm(string title, string note, string[] items, string[] ticked, bool order)
        {
            _picked = [.. ticked.Select(t => Array.IndexOf(items, t)).Where(i => i >= 0)]; var list = new CheckedListBox { Width = 470, Height = 260, CheckOnClick = true, IntegralHeight = false }; foreach (var item in items) list.Items.Add(item, ticked.Contains(item));
            var shown = Line(""); void Show() => shown.Text = order && _picked.Count > 0 ? "Ordem: " + string.Join(", ", _picked.Select((i, n) => $"{n + 1}. {items[i]}")) : ""; Show();
            list.ItemCheck += (_, e) => { _picked.Remove(e.Index); if (e.NewValue == CheckState.Checked) _picked.Add(e.Index); Show(); }; Build(title, note, [list, shown]);
        }
    }
}
