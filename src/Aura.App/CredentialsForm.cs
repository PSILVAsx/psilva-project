using Aura.Brain;

namespace Aura.App;

/// <summary>As credenciais de um provedor: cadastro, situação, consumo e como elas se revezam. A chave entra uma vez e nunca mais aparece na tela.</summary>
internal sealed class CredentialsForm : Form
{
    private readonly Switchboard _board; private readonly string _id; private readonly CancellationTokenSource _closing = new(); private bool _filling;
    private readonly DataGridView _grid = Table(); private readonly Label _status = new() { AutoSize = true, MaximumSize = new(980, 0), Margin = new(3, 6, 3, 4) };
    private readonly Label _orgs = new() { AutoSize = true, MaximumSize = new(980, 0), Margin = new(3, 6, 3, 2) };
    private readonly ComboBox _how = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 }; private readonly System.Windows.Forms.Timer _tick = new() { Interval = 2000 };

    public CredentialsForm(Switchboard board, string id)
    {
        (_board, _id) = (board, id); Text = "Chaves: " + Provider.Name; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(1180, 470); MinimumSize = new(760, 360); StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "on", HeaderText = "Ligada" });
        foreach (var (name, title) in new[] { ("label", "Nome"), ("org", "Organização"), ("project", "Projeto"), ("state", "Situação"), ("today", "Pedidos hoje"), ("total", "Total"), ("tokens", "Tokens"), ("fails", "Erros"), ("time", "Tempo médio"), ("last", "Último uso"), ("checked", "Conferida"), ("added", "Cadastro") })
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = title, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.CurrentCell is DataGridViewCheckBoxCell && _grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.CellValueChanged += (_, e) => { if (!_filling && e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "on" && Chosen is { } k) Change(k with { Enabled = _grid.Rows[e.RowIndex].Cells["on"].Value is true }); };
        _how.Items.AddRange(["Rodízio: uma de cada vez", "A menos usada hoje", "A mais rápida", "Sempre a primeira; as outras, se ela falhar"]); _how.SelectedIndex = (int)Provider.Strategy;
        _how.SelectedIndexChanged += (_, _) => { if (!_filling) Keep(Provider with { Strategy = (KeyStrategy)_how.SelectedIndex }); };
        var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill }; top.Controls.Add(new Label { Text = "Como as chaves se revezam", AutoSize = true, Margin = new(3, 7, 3, 3) }); top.Controls.Add(_how);
        var note = new Label { AutoSize = true, MaximumSize = new(1120, 0), Margin = new(3, 6, 3, 6), Text = "Revezam-se as chaves da mesma organização, dividindo o limite dela. Chave de outra organização fica de reserva e entra se as atuais forem recusadas; limite esgotado não troca de organização." };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true }; foreach (var (text, act) in new (string, Action)[] { ("Adicionar...", () => _ = EditAsync(null)), ("Editar...", () => { if (Chosen is { } k) _ = EditAsync(k); }), ("Testar", () => _ = TestAsync()), ("Conferir todas", () => _ = TryAsync(async () => { await _board.WatchAsync(_closing.Token); Measure(); Say("Todas conferidas."); })), ("Subir", Raise), ("Priorizar organização", First), ("Remover", Remove), ("Fechar", Close) }) { var b = new Button { Text = text, AutoSize = true }; b.Click += (_, _) => act(); buttons.Controls.Add(b); }
        Controls.Add(Stack(1, top, _grid, _orgs, note, _status, buttons)); Look.Apply(this); Look.Wrap(this, _orgs, note, _status); Fill(); _tick.Tick += (_, _) => Measure(); _tick.Start();
    }

    internal static DataGridView Table() => new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells };
    internal static TableLayoutPanel Stack(int tall, params Control[] rows)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(14), ColumnCount = 1, RowCount = rows.Length }; for (var i = 0; i < rows.Length; i++) { t.RowStyles.Add(i == tall ? new(SizeType.Percent, 100) : new(SizeType.AutoSize)); t.Controls.Add(rows[i]); } return t;
    }

    private Provider Provider => _board.Plan.Providers.First(p => p.Id == _id);
    private Credential? Chosen => _grid.CurrentRow?.Tag is string id ? Provider.Keys.FirstOrDefault(k => k.Id == id) : null;
    private void Say(string text) => _status.Text = text;
    private bool Keep(Provider p) { try { _board.Save(_board.Plan.With(p)); Say("Guardado."); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Não consegui gravar a configuração. " + e.Message); return false; } }
    private void Change(Credential k) { if (Keep(Provider with { Keys = [.. Provider.Keys.Select(x => x.Id == k.Id ? k : x)] })) Measure(); }

    private void Fill(string? select = null)
    {
        select ??= _grid.CurrentRow?.Tag as string; _filling = true;
        try { _grid.Rows.Clear(); foreach (var k in Provider.Keys) { var row = _grid.Rows[_grid.Rows.Add(k.Enabled, k.Label, k.Organization, k.Project)]; row.Tag = k.Id; row.Cells["label"].ToolTipText = "Identificador: " + k.Id; row.Cells["added"].Value = k.Added == default ? "" : $"{k.Added.ToLocalTime():dd/MM/yyyy}"; if (k.Id == select) _grid.CurrentCell = row.Cells["label"]; } }
        finally { _filling = false; }
        Measure(); if (Provider.Keys.Count == 0) Say("Nenhuma chave. Clique em Adicionar.");
    }

    private void Measure()
    {
        var all = _board.Credentials(Provider).ToDictionary(k => k.Key.Id); var orgs = _board.Organizations(Provider);
        var lines = string.Join("\n", orgs.Select((o, i) => $"{i + 1}. {(o.Name.Length == 0 ? "Sem organização" : o.Name)}: {o.Describe()}; {o.Accepted} de {o.Keys} chaves aceitas; hoje {o.Today.Asked} pedidos, {o.Today.Failed + o.Today.Limited} erros, {o.Today.TokensIn + o.Today.TokensOut:N0} tokens."));
        if (orgs.Count > 1) lines += $"\nSoma: {orgs.Sum(o => o.Today.Asked)} pedidos hoje, {orgs.Sum(o => o.Today.TokensIn + o.Today.TokensOut):N0} tokens."; if (_orgs.Text != lines) _orgs.Text = lines; _orgs.ForeColor = orgs.Any(o => o.Full >= OrganizationStatus.Near) ? Look.Warn : Look.Calm;
        foreach (DataGridViewRow row in _grid.Rows)
            if (row.Tag is string id && all.TryGetValue(id, out var k))
            {
                foreach (var (name, value) in new[] { ("state", k.State), ("today", $"{k.Today.Asked}"), ("total", $"{k.Total.Asked}"), ("tokens", $"{k.Total.TokensIn + k.Total.TokensOut:N0}"), ("fails", $"{k.Total.Failed + k.Total.Limited}"), ("time", k.Total.Answered == 0 ? "" : $"{k.Total.Latency:0.0} s"), ("last", k.Total.LastUsed is { } at ? $"{at.ToLocalTime():dd/MM HH:mm}" : ""), ("checked", k.Checked is { } seen ? $"{seen.ToLocalTime():HH:mm}" : "") }) if (row.Cells[name].Value as string != value) row.Cells[name].Value = value;
                row.Cells["state"].ToolTipText = k.Quota.Length > 0 ? "Limite da organização: " + k.Quota : "O limite aparece depois da primeira resposta.";
            }
    }

    private async Task EditAsync(Credential? old)
    {
        var p = Provider; using var ask = new ProvidersForm.AskForm(old is null ? "Nova chave: " + p.Name : "Editar: " + old.Label, p.Notice + "\nUse só uma chave que seja sua ou que você tenha autorização para usar. Informe a organização certa: é ela que diz quais chaves dividem o mesmo limite." + (old is null ? "" : "\nDeixe a chave em branco para manter a atual."), p.KeysPage,
            ("Nome", old?.Label ?? $"chave {p.Keys.Count + 1}", false), ("Organização", old?.Organization ?? p.Keys.FirstOrDefault()?.Organization ?? "", false), ("Projeto, se houver", old?.Project ?? "", false), ("Chave", "", true));
        if (ask.ShowDialog(this) != DialogResult.OK) return; var (label, org, project, secret) = (ask.Values[0], ask.Values[1], ask.Values[2], ask.Values[3]);
        if (secret.Length > 0 ? secret.Length < 8 || secret.Any(char.IsWhiteSpace) : old is null) { Say("Confira a chave: ela parece incompleta."); return; }
        if (secret.Length > 0 && p.Keys.Any(k => k.Id != old?.Id && ProviderKeys.Load(p.Id, k.Id) == secret)) { Say("Essa chave já está cadastrada."); return; }
        var key = (old ?? new Credential(Guid.NewGuid().ToString("n")[..8], "") { Added = DateTimeOffset.Now }) with { Label = label.Length > 0 ? label : "chave", Organization = org, Project = project };
        await TryAsync(async () =>
        {
            if (secret.Length > 0) { if (await _board.ModelsAsync(p, secret, _closing.Token) is null) { Say($"{p.Name} não aceitou a chave."); return; } ProviderKeys.Save(p.Id, key, secret); }
            var now = Provider; if (Keep(now with { Keys = old is null ? [.. now.Keys, key] : [.. now.Keys.Select(k => k.Id == key.Id ? key : k)], Enabled = now.Enabled || old is null && now.Models.Count > 0 })) Say("Guardado. A chave está no cofre do Windows."); else if (old is null) ProviderKeys.Delete(p.Id, key.Id); Fill(key.Id);
        });
    }

    private async Task TestAsync()
    {
        if (Chosen is not { } k) return; if (ProviderKeys.Load(_id, k.Id) is not { } secret) { Say("Esta chave não está mais no cofre. Edite e cole de novo."); return; }
        await TryAsync(async () => Say(await _board.ModelsAsync(Provider, secret, _closing.Token) is { } m ? $"{k.Label}: aceita, enxerga {m.Count} modelos." : $"{k.Label}: recusada pelo serviço."));
    }
    /// <summary>Leva todas as chaves da organização escolhida para o começo: ela passa a ser a usada.</summary>
    private void First()
    {
        if (Chosen is not { } k) return; bool Same(Credential x) => x.Organization.Trim().Equals(k.Organization.Trim(), StringComparison.OrdinalIgnoreCase); if (Keep(Provider with { Keys = [.. Provider.Keys.Where(Same), .. Provider.Keys.Where(x => !Same(x))] })) Fill(k.Id);
    }
    private void Raise()
    {
        if (Chosen is not { } k) return; var all = Provider.Keys.ToList(); var i = all.IndexOf(k); if (i < 1) return; (all[i - 1], all[i]) = (all[i], all[i - 1]); if (Keep(Provider with { Keys = all })) Fill(k.Id);
    }
    private void Remove()
    {
        if (Chosen is not { } k || MessageBox.Show(this, $"Remover a chave {k.Label} deste computador?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try { ProviderKeys.Delete(_id, k.Id); if (Keep(Provider with { Keys = [.. Provider.Keys.Where(x => x.Id != k.Id)] })) Say("Chave removida deste computador."); } catch (System.ComponentModel.Win32Exception e) { Say("O Windows não deixou remover. " + e.Message); }
        Fill();
    }

    private async Task TryAsync(Func<Task> work)
    {
        Say("Conferindo..."); UseWaitCursor = true;
        try { await work(); }
        catch (Exception e) when (e is HttpRequestException or System.Text.Json.JsonException) { if (!IsDisposed) Say("O serviço não respondeu como esperado. Confira a internet."); }
        catch (OperationCanceledException) { if (!IsDisposed) Say("O serviço demorou demais."); }
        catch (System.ComponentModel.Win32Exception e) { Say("O Windows não deixou guardar a chave. " + e.Message); }
        finally { if (!IsDisposed) UseWaitCursor = false; }
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { _tick.Dispose(); _closing.Cancel(); base.OnFormClosed(e); }
}

/// <summary>Os últimos pedidos aos provedores, ao vivo. Só números: a pergunta e a resposta nunca são gravadas.</summary>
internal sealed class HistoryForm : Form
{
    public HistoryForm(Switchboard board)
    {
        Text = "Histórico dos provedores"; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(860, 460); MinimumSize = new(640, 340); StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        var grid = CredentialsForm.Table(); grid.ReadOnly = true; foreach (var t in new[] { "Quando", "Provedor", "Chave", "Modelo", "Resultado", "Tempo", "Tokens" }) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = t, SortMode = DataGridViewColumnSortMode.NotSortable });
        var only = new CheckBox { Text = "Só os erros", AutoSize = true }; var empty = new Label { AutoSize = true, Margin = new(3, 6, 3, 4) }; Event? newest = null; var first = true;
        void Fill(bool force)
        {
            var all = board.History(); if (!force && !first && Equals(all.FirstOrDefault(), newest)) return; (first, newest) = (false, all.FirstOrDefault()); grid.Rows.Clear(); var shown = all.Where(e => !only.Checked || e.Result != "respondeu").Take(300).ToArray();
            foreach (var e in shown) grid.Rows.Add($"{e.At.ToLocalTime():dd/MM HH:mm:ss}", e.Provider, e.Key, e.Model, e.Result, $"{e.Seconds:0.0} s", $"{e.Tokens:N0}"); empty.Text = shown.Length == 0 ? only.Checked ? "Nenhum erro." : "Nenhum pedido ainda." : $"{shown.Length} pedidos.";
        }
        only.CheckedChanged += (_, _) => Fill(true); Controls.Add(CredentialsForm.Stack(1, only, grid, empty)); Look.Apply(this); Fill(true); var tick = new System.Windows.Forms.Timer { Interval = 2000 }; tick.Tick += (_, _) => Fill(false); tick.Start(); FormClosed += (_, _) => tick.Dispose();
    }
}
