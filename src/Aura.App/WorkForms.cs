using System.Diagnostics;
using System.Text.Json;
using Aura.Core.Calendars;
using Aura.Core.Mail;
using Aura.Core.Studio;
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
    public static void Delete(string service) => Vault.Delete(service switch { "cameras" => CamerasTarget, "obs" => ObsTarget, "gmail" => GmailTarget, "microsoft" => MicrosoftTarget, "jira" => JiraTarget, "trello" => TrelloTarget, "google" or "outlook" => CalendarTarget + service, _ => throw new ArgumentException("Serviço fora da lista.", nameof(service)) });

    private const string CamerasTarget = "Aura/Cameras";
    public static string? Cameras() => Vault.Load(CamerasTarget)?.Secret;
    public static void SaveCameras(string key) => Vault.Save(CamerasTarget, "YouTube", key);

    private const string ObsTarget = "Aura/OBS";
    public static ObsKey? Obs() => Vault.Load(ObsTarget) is { } k && int.TryParse(k.User, out var port) ? new(k.Secret, port) : null;
    public static void Save(ObsKey a) => Vault.Save(ObsTarget, a.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), a.Password);

    private const string GmailTarget = "Aura/Gmail";
    public static GmailKey? Gmail() => Vault.Load(GmailTarget) is { } k ? new(k.User, k.Secret) : null;
    public static void Save(GmailKey a) => Vault.Save(GmailTarget, a.Address, a.Password);

    private const string MicrosoftTarget = "Aura/Microsoft"; private const int Piece = 1200, Pieces = 8;
    public static MicrosoftKey? Microsoft()
    {
        if (Vault.Load(MicrosoftTarget) is not { } k) return null;
        // Cada credencial do Windows guarda até 2560 bytes, e a chave da Microsoft pode passar disso: ela fica em pedaços.
        try
        {
            if (JsonSerializer.Deserialize<string[]>(k.User) is not [var client, var tenant, var name, var chats, var count] || !int.TryParse(count, out var n) || n is < 1 or > Pieces) return null;
            var rest = Enumerable.Range(1, n - 1).Select(i => Vault.Load($"{MicrosoftTarget}/{i}")?.Secret).ToArray(); return rest.Contains(null) ? null : new(client, tenant, name, chats == "1", k.Secret + string.Concat(rest));
        }
        catch (JsonException) { return null; }
    }
    public static void Save(MicrosoftKey a)
    {
        var parts = a.Refresh.Chunk(Piece).Select(p => new string(p)).ToArray(); if (parts.Length is 0 or > Pieces) throw new System.ComponentModel.Win32Exception("A chave da Microsoft veio grande demais.");
        for (var i = 1; i < parts.Length; i++) Vault.Save($"{MicrosoftTarget}/{i}", "Aura", parts[i]);
        Vault.Save(MicrosoftTarget, JsonSerializer.Serialize(new[] { a.Client, a.Tenant, a.Name, a.Chats ? "1" : "0", parts.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) }), parts[0]);
        for (var i = parts.Length; i < Pieces; i++) Vault.Delete($"{MicrosoftTarget}/{i}");
    }
    public static void DeleteMicrosoft() { Vault.Delete(MicrosoftTarget); for (var i = 1; i < Pieces; i++) Vault.Delete($"{MicrosoftTarget}/{i}"); }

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
        remove.Click += (_, _) => { try { if (service == "microsoft") WorkKeys.DeleteMicrosoft(); else WorkKeys.Delete(service); remove.Enabled = false; _status.Text = "Chave removida deste computador."; } catch (System.ComponentModel.Win32Exception e) { _status.Text = "O Windows não deixou remover. " + e.Message; } };
        _save.Click += async (_, _) => await TryAsync();
        remove.Visible = service is "trello" or "jira" or "obs" or "cameras";                                             // a agenda se desconecta por voz, dizendo qual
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
        catch (WorkException e) { _status.Text = e.Detail.StartsWith("aprovação", StringComparison.Ordinal) ? "A empresa não liberou, ou a entrada foi cancelada. Se apareceu \"precisa de aprovação do administrador\", peça ao TI. " + e.Detail[9..].Trim() : e.Detail == "tempo" ? "A entrada não terminou em cinco minutos. Clique em Conectar para tentar de novo." : e.Trouble switch { WorkTrouble.Denied => "O serviço não aceitou a chave. Confira se copiou inteira.", WorkTrouble.Offline => "O serviço não respondeu. Confira a internet e tente de novo.", WorkTrouble.Missing => "Endereço não encontrado. Confira o que foi digitado.", _ => "O serviço recusou o pedido. Tente de novo em instantes." }; }
        catch (System.ComponentModel.Win32Exception e) { _status.Text = "O Windows não deixou guardar a chave. " + e.Message; }
        catch (OperationCanceledException) { }
        finally { if (!IsDisposed) _save.Enabled = true; }
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { _closing.Cancel(); base.OnFormClosed(e); }

    protected void Tell(string text) => _status.Text = text;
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

/// <summary>A conta da empresa. A senha é digitada na página da Microsoft, no navegador; aqui só entram os dois códigos do cadastro.</summary>
internal sealed class MicrosoftForm : ConnectForm
{
    private readonly TextBox _client = Box(hint: "ID do aplicativo (cliente)"), _tenant = Box(hint: "ID do diretório (locatário)"); private readonly CheckBox _chats = new() { Text = "Ler também as conversas do Teams (costuma exigir aprovação do TI)", AutoSize = true, Margin = new(3, 8, 3, 2) };
    public MicrosoftForm()
    {
        var known = WorkKeys.Microsoft(); if (known is not null) { _client.Text = known.Client; _tenant.Text = known.Tenant; _chats.Checked = known.Chats; }
        Build("Conectar a conta da empresa", "microsoft", known is not null,
            Note((known is null ? "" : $"Já conectada como {known.Name}. ") + "Você entra pela página da Microsoft; a AURA não vê a sua senha. Ela só pede para ler e-mails e agenda. Se a empresa tiver regras sobre isso, combine antes com o TI."),
            Page("1. Só na primeira vez: abrir a página da Microsoft e escolher \"Novo registro\". Nome: AURA. Tipo: só esta organização. Em URI de redirecionamento, escolha \"Cliente público/nativo\" e escreva http://localhost", () => "https://entra.microsoft.com/#view/Microsoft_AAD_RegisteredApps/ApplicationsListBlade"),
            Note("2. Na página que abrir depois do registro, copie os dois códigos para cá."), _client, _tenant, _chats,
            Note("3. Clique em Conectar e entre com a conta da empresa no navegador. Se aparecer \"precisa de aprovação do administrador\", o TI tem de liberar."));
    }
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        using var door = new MicrosoftSignIn(new HttpClientHandler { AllowAutoRedirect = false });
        var (access, key) = await door.EnterAsync(_client.Text.Trim(), _tenant.Text.Trim(), _chats.Checked, page => { TopMost = false; Tell("Entre com a conta da empresa na página que abriu no navegador. Espero até cinco minutos."); Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }, cancellation);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false }; var name = await MicrosoftAccount.CheckAsync(handler, access, cancellation); cancellation.ThrowIfCancellationRequested(); WorkKeys.Save(key with { Name = name }); return name;
    }
}

/// <summary>O OBS cria a senha sozinho; aqui ela só é colada. Nada sai deste computador.</summary>
internal sealed class ObsForm : ConnectForm
{
    private readonly TextBox _password = Box(secret: true, hint: "senha do servidor"), _port = Box(hint: "4455");
    public ObsForm()
    {
        var known = WorkKeys.Obs(); _port.Text = (known?.Port ?? ObsLink.Port).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Build("Conectar o OBS", "obs", known is not null,
            Note((known is null ? "" : "Já conectado. ") + "A AURA usa o controle remoto que já vem no OBS 28 ou mais novo. A conversa fica só neste computador, e a senha vai para o cofre do Windows."),
            Note("1. Abra o OBS. No menu Ferramentas, escolha \"Configurações do servidor WebSocket\"."),
            Note("2. Marque \"Ativar servidor WebSocket\" e clique em Aplicar."),
            Note("3. Clique em \"Mostrar informações de conexão\", copie a senha e cole aqui."), _password, Note("Porta (só mude se for diferente no OBS)"), _port);
    }
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        var key = ObsKey.Of(_password.Text, _port.Text);
        try { await using var obs = await ObsLink.OpenAsync(key.Password, key.Port, cancellation); cancellation.ThrowIfCancellationRequested(); WorkKeys.Save(key); _password.Clear(); return $"OBS {obs.Version}"; }
        catch (ObsException e) { throw new FormatException(e.Trouble == ObsTrouble.Password ? "O OBS não aceitou essa senha. Copie de novo em \"Mostrar informações de conexão\"." : "Não achei o OBS. Confira se ele está aberto e com o servidor WebSocket ativado."); }
    }
}

/// <summary>A chave gratuita da busca do YouTube, para as câmeras públicas do mapa.</summary>
internal sealed class CamerasForm : ConnectForm
{
    private readonly TextBox _key = Box(secret: true, hint: "começa com AIza");
    public CamerasForm() => Build("Conectar as câmeras", "cameras", WorkKeys.Cameras() is not null,
        Note("Mostra na tela câmeras que os próprios donos transmitem no YouTube. É gratuito: 100 buscas por dia. A chave fica no cofre do Windows e só é enviada ao Google. Não ative faturamento: não precisa de cartão."),
        Page("1. Abrir o Google Cloud, criar um projeto e ativar a \"YouTube Data API v3\"", () => "https://console.cloud.google.com/apis/library/youtube.googleapis.com"),
        Page("2. Em Credenciais, escolher \"Criar credenciais\" e \"Chave de API\". Restrinja a chave a essa API e copie", () => "https://console.cloud.google.com/apis/credentials"), Note("Chave"), _key,
        Page("Ao usar as câmeras valem os Termos do YouTube", () => "https://www.youtube.com/t/terms"), Page("e a Política de Privacidade do Google", () => "https://policies.google.com/privacy"));
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        var key = _key.Text.Trim(); if (!Aura.Core.World.LiveCameras.Valid(key)) throw new FormatException("Confira a chave: ela começa com AIza e tem cerca de 39 letras.");
        using var cameras = new Aura.Core.World.LiveCameras(new HttpClientHandler { AllowAutoRedirect = false }, () => key, TimeProvider.System);
        try { await cameras.CheckAsync(key, cancellation); }
        catch (Aura.Core.World.CameraException e) { throw new FormatException(e.Trouble switch { Aura.Core.World.CameraTrouble.Limit => "A chave vale, mas as buscas de hoje acabaram. Tente amanhã.", Aura.Core.World.CameraTrouble.Offline => "O YouTube não respondeu. Confira a internet e tente de novo.", _ => "O Google não aceitou a chave. Confira se copiou inteira e se a YouTube Data API v3 está ativada; pode levar alguns minutos." }); }
        cancellation.ThrowIfCancellationRequested(); WorkKeys.SaveCameras(key); _key.Clear(); return "YouTube";
    }
}

internal sealed class GmailForm : ConnectForm
{
    private readonly TextBox _address = Box(hint: "seu.nome@gmail.com"), _password = Box(secret: true, hint: "senha de app, 16 letras");
    public GmailForm()
    {
        var known = WorkKeys.Gmail(); if (known is not null) _address.Text = known.Address;
        Build("Conectar o Gmail", "gmail", known is not null,
            Note((known is null ? "" : $"Já conectado como {known.Address}. ") + "Use uma senha de app, que o Google cria só para a AURA. Nunca a senha da sua conta. Ela fica no cofre do Windows, e a AURA só lê."),
            Page("1. Ligar a verificação em duas etapas, se ainda não estiver ligada", () => "https://myaccount.google.com/signinoptions/two-step-verification"),
            Page("2. Criar a senha de app, com o nome AURA, e copiar as 16 letras", () => "https://myaccount.google.com/apppasswords"),
            Note("3. Preencha aqui e clique em Conectar."), _address, _password);
    }
    protected override async Task<string> ConnectAsync(WorkWeb web, CancellationToken cancellation)
    {
        var key = GmailKey.Of(_address.Text, _password.Text); await new GmailBox(() => key, TimeProvider.System).CheckAsync(key, cancellation); cancellation.ThrowIfCancellationRequested(); WorkKeys.Save(key); _password.Clear(); return key.Address;
    }
}
