using System.Diagnostics;
using System.Text.Json;
using Aura.Core.Calendars;
using Aura.Core.Work;

namespace Aura.App;

/// <summary>As chaves do Trello e do Jira no cofre do Windows.</summary>
internal static class WorkKeys
{
    private const string TrelloTarget = "Aura/Trello", JiraTarget = "Aura/Jira";
    public static TrelloAccount? Trello() => Vault.Load(TrelloTarget) is { } k ? new(k.User, k.Secret) : null;
    public static JiraAccount? Jira() { try { return Vault.Load(JiraTarget) is { } k && JsonSerializer.Deserialize<string?[]>(k.User) is [{ } site, { } email, var cloud, var me] ? new(site, email, k.Secret, cloud, me) : null; } catch (JsonException) { return null; } }
    public static void Save(TrelloAccount a) => Vault.Save(TrelloTarget, a.Key, a.Token);
    public static void Save(JiraAccount a) => Vault.Save(JiraTarget, JsonSerializer.Serialize(new[] { a.Site, a.Email, a.Cloud, a.Me }), a.Token);
    public static void Delete(string service) => Vault.Delete(service switch { "jira" => JiraTarget, "trello" => TrelloTarget, "google" or "outlook" => CalendarTarget + service, _ => throw new ArgumentException("Serviço fora da lista.", nameof(service)) });

    private const string CalendarTarget = "Aura/Agenda/";
    public static IReadOnlyList<CalendarAccount> Calendars() => [.. new[] { "google", "outlook" }.Select(s => Vault.Load(CalendarTarget + s) is { } k ? CalendarAccount.Of(k.Secret) : null).OfType<CalendarAccount>()];
    public static void Save(CalendarAccount a) => Vault.Save(CalendarTarget + a.Service, a.Service, a.Address.AbsoluteUri);
}

/// <summary>Janela para colar a chave de um serviço. Testa com o próprio serviço antes de guardar.</summary>
internal abstract class ConnectForm : Form
{
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new(470, 0), Margin = new(3, 10, 3, 4) }; private readonly Button _save = new() { Text = "Conectar", AutoSize = true }; private readonly CancellationTokenSource _closing = new();

    protected void Build(string title, string service, bool connected, params Control[] rows)
    {
        Text = title; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; TopMost = true;
        var remove = new Button { Text = "Remover chave", AutoSize = true, Enabled = connected }; var cancel = new Button { Text = "Fechar", AutoSize = true, DialogResult = DialogResult.Cancel };
        remove.Click += (_, _) => { try { WorkKeys.Delete(service); remove.Enabled = false; _status.Text = "Chave removida deste computador."; } catch (System.ComponentModel.Win32Exception e) { _status.Text = "O Windows não deixou remover. " + e.Message; } };
        _save.Click += async (_, _) => await TryAsync();
        remove.Visible = service is "trello" or "jira";                                             // a agenda se desconecta por voz, dizendo qual
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill }; buttons.Controls.AddRange([cancel, _save, remove]);
        var table = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(14), ColumnCount = 1 }; foreach (var r in rows) table.Controls.Add(r); table.Controls.Add(_status); table.Controls.Add(buttons);
        Controls.Add(table); AcceptButton = _save; CancelButton = cancel;
    }

    /// <summary>Devolve o nome da conta, ou lança o motivo.</summary>
    protected abstract Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation);

    private async Task TryAsync()
    {
        _save.Enabled = false; _status.Text = "Conferindo...";
        try
        {
            using var web = new WorkWeb(new HttpClientHandler { AllowAutoRedirect = false }); var name = await ConnectAsync(web, _closing.Token);
            if (IsDisposed || _closing.IsCancellationRequested) return; _status.Text = $"Conectado como {name}. Pode fechar."; ActiveControl = CancelButton as Control;
        }
        catch (FormatException e) { _status.Text = e.Message; }
        catch (WorkException e) { _status.Text = e.Trouble switch { WorkTrouble.Denied => "O serviço não aceitou a chave. Confira se copiou inteira.", WorkTrouble.Offline => "O serviço não respondeu. Confira a internet e tente de novo.", WorkTrouble.Missing => "Endereço não encontrado. Confira o que foi digitado.", _ => "O serviço recusou o pedido. Tente de novo em instantes." }; }
        catch (System.ComponentModel.Win32Exception e) { _status.Text = "O Windows não deixou guardar a chave. " + e.Message; }
        catch (OperationCanceledException) { }
        finally { if (!IsDisposed) _save.Enabled = true; }
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { _closing.Cancel(); base.OnFormClosed(e); }

    protected static Label Note(string t) => new() { Text = t, AutoSize = true, MaximumSize = new(470, 0), Margin = new(3, 6, 3, 2) };
    protected static TextBox Box(bool secret = false, string hint = "") => new() { Width = 470, UseSystemPasswordChar = secret, PlaceholderText = hint };
    protected static LinkLabel Page(string text, Func<string?> address)
    {
        var l = new LinkLabel { Text = text, AutoSize = true, MaximumSize = new(470, 0), Margin = new(3, 6, 3, 2) };
        l.LinkClicked += (_, _) => { if (address() is { } a) try { Process.Start(new ProcessStartInfo(a) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception e) { Log.Write("Página não abriu: " + e.Message); } }; return l;
    }
}

internal sealed class TrelloForm : ConnectForm
{
    private readonly TextBox _key = Box(), _token = Box(secret: true);
    public TrelloForm()
    {
        Build("Conectar o Trello", "trello", WorkKeys.Trello() is not null,
            Note("A chave fica no cofre do Windows, só neste computador, e só é enviada ao Trello. A AURA pede confirmação antes de criar ou mover um cartão."),
            Page("1. Abrir a página do Trello, criar um Power-Up e copiar a chave de API", () => "https://trello.com/power-ups/admin"), Note("Chave de API"), _key,
            Page("2. Com a chave preenchida, clique aqui, autorize e copie o token", () => _key.Text.Trim() is { Length: 32 } k && k.All(char.IsAsciiHexDigit) ? $"https://trello.com/1/authorize?expiration=never&scope=read,write&response_type=token&name=AURA&key={k}" : null), Note("Token"), _token);
    }
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        var a = new TrelloAccount(_key.Text.Trim().ToLowerInvariant(), _token.Text.Trim()); if (!a.Valid) throw new FormatException("Confira os dois campos. A chave tem 32 letras e números; o token é bem mais longo.");
        var name = await Trello.CheckAsync(web, a, cancellation); cancellation.ThrowIfCancellationRequested(); WorkKeys.Save(a); return name;
    }
}

internal sealed class JiraForm : ConnectForm
{
    private readonly TextBox _site = Box(hint: "suaempresa.atlassian.net"), _email = Box(hint: "o e-mail da sua conta"), _token = Box(secret: true);
    public JiraForm()
    {
        var known = WorkKeys.Jira(); if (known is not null) { _site.Text = known.Site; _email.Text = known.Email; }
        Build("Conectar o Jira", "jira", known is not null,
            Note("Funciona com o Jira na nuvem (endereço terminado em atlassian.net). A chave fica no cofre do Windows, só neste computador, e só é enviada à Atlassian. Se for o Jira da empresa, confira se ela permite."),
            Note("Endereço do seu Jira"), _site, Note("E-mail"), _email,
            Page("Abrir a página da Atlassian e criar um token de API", () => "https://id.atlassian.com/manage-profile/security/api-tokens"), Note("Token"), _token);
    }
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        var site = JiraAccount.SiteOf(_site.Text) ?? throw new FormatException("O endereço precisa terminar em atlassian.net."); var a = new JiraAccount(site, _email.Text.Trim(), _token.Text.Trim()); if (!a.Valid) throw new FormatException("Confira o e-mail e o token.");
        var (account, name) = await Jira.CheckAsync(web, a, cancellation); cancellation.ThrowIfCancellationRequested(); WorkKeys.Save(account); return name;
    }
}

/// <summary>A agenda não pede senha: cada serviço dá um endereço secreto, só de leitura, que é colado aqui.</summary>
internal sealed class CalendarForm : ConnectForm
{
    private readonly TextBox _address = Box(secret: true, hint: "https://...  terminado em .ics");
    public CalendarForm()
    {
        var known = WorkKeys.Calendars();
        Build("Conectar a agenda", "google", false,
            Note((known.Count == 0 ? "" : $"Já conectada: {string.Join(" e ", known.Select(a => a.Name))}. ") + "O endereço secreto só permite ler a agenda. Ele fica no cofre do Windows, só neste computador. Quem tiver esse endereço vê a sua agenda: não mande para ninguém."),
            Page("Google: abrir as configurações. Escolha a sua agenda à esquerda, desça até \"Integrar agenda\" e copie o \"Endereço secreto no formato iCal\"", () => "https://calendar.google.com/calendar/u/0/r/settings"),
            Page("Outlook pessoal e Teams: abrir as configurações. Em \"Publicar um calendário\", escolha a agenda e \"Pode ver todos os detalhes\", publique e copie o link ICS", () => "https://outlook.live.com/calendar/0/options/calendar/SharedCalendars"),
            Page("Outlook e Teams da empresa: abrir as configurações. Os passos são os mesmos; se a opção não aparecer, a empresa bloqueou", () => "https://outlook.office.com/calendar/options/calendar/SharedCalendars"),
            Note("Cole aqui o endereço. Para ligar as duas agendas, faça uma de cada vez."), _address);
    }
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        var a = CalendarAccount.Of(_address.Text) ?? throw new FormatException("Esse não parece o endereço da agenda. Ele começa com https:// e termina em .ics, do Google ou do Outlook.");
        using var reader = new CalendarReader(new HttpClientHandler { AllowAutoRedirect = false }, TimeProvider.System); var today = DateTime.Today; var found = await reader.ReadAsync(a, today, today.AddDays(7), cancellation);
        cancellation.ThrowIfCancellationRequested(); WorkKeys.Save(a); _address.Clear(); return $"{a.Name}, com {found.Count} compromissos nos próximos sete dias";
    }
}
