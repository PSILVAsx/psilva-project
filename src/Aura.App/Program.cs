using Aura.Core;
using Aura.Core.Assistant;
using Aura.Core.Display;
using Aura.Core.Tools;
using Aura.Voice;

namespace Aura.App;

internal static class Program
{
    private const string OpenSignal = @"Local\Aura.Abrir";

    [STAThread]
    private static int Main(string[] args)
    {
        SpaceTools.Measure = Compactor.OnDisk;
        if (args.Contains("--selftest")) return SelfTest.Run(args);
        using var single = new Mutex(true, @"Local\Aura.Unica", out var first);
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, OpenSignal);
        if (!first) { open.Set(); return 0; }          // já está rodando: só traz a janela
        ApplicationConfiguration.Initialize(); Application.SetColorMode(SystemColorMode.Dark);      // menu e janelas pequenas no escuro, como ela
        Application.ThreadException += (_, e) => Log.Write("Falha na janela: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Falha geral: " + e.ExceptionObject);
        if (!DataFolder.Settle()) return 1;
        using var app = new AuraContext(args.Contains("--background"), open);
        Application.Run(app);
        return 0;
    }
}

/// <summary>Vida do aplicativo: ícone ao lado do relógio, janela do rosto e a conversa em segundo plano.</summary>
internal sealed class AuraContext : ApplicationContext, IShell
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Settings _settings = Settings.Load();
    private readonly NotifyIcon _tray;
    private readonly AuraWindow _window;
    private readonly RegisteredWaitHandle _openRequests;
    private Composition? _aura; private volatile bool _leaving;

    public AuraContext(bool background, WaitHandle open)
    {
        _window = new AuraWindow(background, _settings); _window.Pressed += Press;
        _tray = new NotifyIcon { Text = "AURA", Icon = AuraIcon.Create(32), Visible = true };
        _tray.DoubleClick += (_, _) => _window.Open();
        _openRequests = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => _window.BeginInvoke(() => { _window.Open(); if (_aura is not null && !_connecting && !_mute.Checked) _aura.Listener.Call(); }), null, -1, false);
        // Abrir de novo é o que ativa: volta a iniciar com o Windows, se antes era assim.
        if (_settings.RestoreStartup) { Startup.Enabled = true; Settings.Change(s => s with { RestoreStartup = false }); }
        _tray.ContextMenuStrip = Menu();
        try { Shortcut.Ensure(Shortcut.File, Environment.ProcessPath!); } catch (Exception e) { Log.Write("Atalho não foi criado: " + e.Message); }
        _ = StartAsync(background);
    }

    void IShell.SetMode(string mode) => _window.SetMode(mode);
    /// <summary>Fica na central de avisos do Windows: quem estava longe do computador vê depois.</summary>
    void IShell.Notify(string title, string text) => _window.BeginInvoke(() => _tray.ShowBalloonTip(10_000, title, text, ToolTipIcon.None));
    void IShell.Connect(string service) => _window.BeginInvoke(() => ConnectWork(service));
    void IShell.MuteMicrophone() => _window.BeginInvoke(() => _mute.Checked = true);
    void IShell.TurnOff() => _leaving = true;                 // fecha quando ela terminar de falar

    /// <summary>Fecha tudo e não volta com o Windows. Nada fica rodando; a tecla do atalho é do próprio Windows.</summary>
    private void Deactivate()
    {
        if (Startup.Enabled) { Startup.Enabled = false; Settings.Change(s => s with { RestoreStartup = true }); }
        ExitThread();
    }

    /// <summary>Botões da tela. As frases prontas passam pelo mesmo caminho e pelas mesmas permissões da voz.</summary>
    private void Press(string what)
    {
        switch (what)
        {
            case "quit": ExitThread(); break;
            case "menu": _tray.ContextMenuStrip!.Show(Cursor.Position); break;
            case "mic": _mute.Checked = !_mute.Checked; break;
            case "test": TestMicrophones(); break;
            case "talk": _mute.Checked = false; _aura?.Listener.Call(); break;
            case "day" or "news" or "pc" when !_connecting: _aura?.Listener.Call(Phrase(what)); break;
        }
    }
    internal static string Phrase(string button) => button switch { "day" => "resumo do dia", "news" => "notícias do dia", _ => "como está o computador" };

    /// <summary>Enquanto testa, a conversa solta o microfone.</summary>
    private void TestMicrophones()
    {
        if (_connecting) return; _connecting = true; if (_aura is not null) _aura.Microphone.Muted = true;
        try
        {
            using var form = new MicrophoneForm(_aura?.Microphone.Device ?? _settings.Microphone); if (form.ShowDialog() != DialogResult.OK || form.Chosen is not { } id) return;
            Settings.Change(s => s with { Microphone = id }); if (_aura is not null) _aura.Microphone.Device = id; _mute.Checked = false;
        }
        finally { if (_aura is not null) _aura.Microphone.Muted = _mute.Checked; _connecting = false; }
    }

    private readonly ToolStripMenuItem _mute = new("Desligar microfone") { CheckOnClick = true };
    private ToolStripMenuItem Microphones()
    {
        var pick = new ToolStripMenuItem("Escolher microfone"); pick.DropDownItems.Add("...");
        pick.DropDownOpening += (_, _) =>
        {
            pick.DropDownItems.Clear(); var now = _aura?.Microphone.Device ?? _settings.Microphone; IReadOnlyList<(string Id, string Name)> found = [];
            try { found = WasapiMicrophone.Devices(); } catch (Exception e) { Log.Write("Microfones não listados: " + e.Message); }
            foreach (var (id, name) in found.Prepend((Id: "", Name: "Automático, o padrão do Windows")))
                pick.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => { if (_aura is not null) _aura.Microphone.Device = id; Settings.Change(s => s with { Microphone = id }); }) { Checked = id == now });
        };
        return pick;
    }

    private ContextMenuStrip Menu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Falar agora", null, (_, _) => Press("talk"));
        menu.Items.Add("Abrir", null, (_, _) => _window.Open());
        menu.Items.Add("Tela cheia", null, (_, _) => _window.SetMode("full"));
        menu.Items.Add("Janela", null, (_, _) => _window.SetMode("window"));
        menu.Items.Add("Pop-up", null, (_, _) => _window.SetMode("compact"));
        menu.Items.Add("Deixar em segundo plano", null, (_, _) => _window.SetMode("hidden"));
        menu.Items.Add(new ToolStripSeparator());
        _mute.CheckedChanged += (_, _) => { if (_aura is not null) { _aura.Microphone.Muted = _mute.Checked; _window.Send(new ControlsMessage(_mute.Checked)); } _tray.Icon = AuraIcon.Create(32, _mute.Checked); };
        var startup = new ToolStripMenuItem("Iniciar com o Windows") { CheckOnClick = true, Checked = Startup.Enabled };
        startup.CheckedChanged += (_, _) => Startup.Enabled = startup.Checked;
        var william = new ToolStripMenuItem("Voz William...", null, (_, _) => ActivateWilliam()); var minds = new ToolStripMenuItem("Provedores de IA...", null, (_, _) => ConnectWork("providers"));
        var aloud = new ToolStripMenuItem("William também lê e-mails e agenda (o texto vai à internet)") { CheckOnClick = true, Checked = _settings.OnlineVoiceForPrivate };
        aloud.CheckedChanged += (_, _) => { Settings.Change(s => s with { OnlineVoiceForPrivate = aloud.Checked }); if (_aura is not null) _aura.Mouth.PrivateOnline = aloud.Checked; };
        menu.Items.AddRange([_mute, new ToolStripMenuItem("Testar microfones...", null, (_, _) => TestMicrophones()), Microphones(), startup, william, aloud, minds, new ToolStripMenuItem("Conectar a agenda...", null, (_, _) => ConnectWork("calendar")), new ToolStripMenuItem("Conectar o Gmail...", null, (_, _) => ConnectWork("gmail")), new ToolStripMenuItem("Conectar a conta da empresa...", null, (_, _) => ConnectWork("microsoft")), new ToolStripMenuItem("Conectar o OBS...", null, (_, _) => ConnectWork("obs")), new ToolStripMenuItem("Conectar o Trello...", null, (_, _) => ConnectWork("trello")), new ToolStripMenuItem("Conectar o Jira...", null, (_, _) => ConnectWork("jira")), new ToolStripSeparator()]);
        menu.Items.Add("Medir neste PC...", null, (_, _) => Measure());
        menu.Items.Add($"Desativar (volta com {Shortcut.Keys})", null, (_, _) => Deactivate());
        return menu;
    }

    /// <summary>Durante a medição a conversa não ouve, para ela não responder às frases do teste.</summary>
    private void Measure()
    {
        if (_connecting) return;
        if (_aura is not { } aura) { MessageBox.Show("A AURA ainda está abrindo. Tente de novo em instantes.", "AURA", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        _connecting = true; var muted = aura.Microphone.Muted; aura.Microphone.Muted = true;
        try { using var form = new ExamForm((tell, ct) => new Exam(aura, tell).RunAsync(listen: true, ct)); form.ShowDialog(); } finally { aura.Microphone.Muted = muted; _connecting = false; }
    }

    private bool _connecting;
    /// <summary>A chave só é guardada depois que o serviço a aceita.</summary>
    private void ConnectWork(string service)
    {
        if (_connecting || service == "providers" && _aura is null) return; _connecting = true;
        try { using Form form = service switch { "jira" => new JiraForm(), "calendar" => new CalendarForm(), "microsoft" => new MicrosoftForm(), "gmail" => new GmailForm(), "providers" => new ProvidersForm(_aura!.Far), "obs" => new ObsForm(), "cameras" => new CamerasForm(), _ => new TrelloForm() }; form.ShowDialog(); } finally { _connecting = false; }
    }

    /// <summary>Chave se cola, não se diz em voz alta.</summary>
    private void ActivateWilliam()
    {
        using var form = new SpeechKeyForm(); var answer = form.ShowDialog();
        if (answer is not (DialogResult.OK or DialogResult.Abort)) return;
        try
        {
            var voice = answer == DialogResult.OK ? VoiceStyle.William : 0;
            if (answer == DialogResult.OK) SpeechKey.Save(form.Account); else SpeechKey.Delete();
            Settings.Change(s => s with { Voice = voice });
            if (_aura is null) return;
            _aura.Online.Retry(); _aura.Mouth.Style = voice;
        }
        catch (Exception e) { Log.Write("Chave da voz não foi alterada: " + e.Message); MessageBox.Show("O Windows não deixou alterar a chave. " + e.Message, "AURA", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private async Task StartAsync(bool background)
    {
        try
        {
            Log.Write($"AURA {typeof(Program).Assembly.GetName().Version} em {WindowsVersion.Describe()}");
            if (await Task.Run(() => SpaceTools.TrimBrowser(Path.Combine(Settings.Folder, "tela")) + Composition.BrainFiles.Tidy() + Compactor.RemoveDropped(Composition.Resources)) is > 1_000_000 and var freed) Log.Write($"Espaço liberado: {freed / 1_000_000} MB");
            await _window.LoadAsync(Path.Combine(Composition.Resources, "ui"));
            _window.Send(new CaptionsMessage(_settings.Captions));
            if (!await InstallModelsAsync()) { ExitThread(); return; }
            Composition.Models.RemoveReplaced();
            var display = new WakeWatcher(_window, _settings.ShowOnWake, () => { if (_leaving) _window.BeginInvoke(Deactivate); });
            _aura = new Composition(_settings, display, this, () => _window.OnScreen); _aura.Microphone.Muted = _mute.Checked; _aura.Mouth.PrivateOnline = Settings.Load().OnlineVoiceForPrivate;
            var shown = 0.0; _aura.Microphone.Heard += v => { if (Math.Abs(v - shown) < .04) return; shown = v; _window.Send(new EarMessage(Math.Round(v, 2))); };
            if (!background)
            {
                _aura.Mouth.Play(Cue.Startup);
                display.Send(new StateMessage(AssistantState.Activating));
                await Task.Delay(1900, _stop.Token);
                var greeting = Composition.Greeting(_settings.UserName, DateTime.Now);
                display.Send(new StateMessage(AssistantState.Speaking));
                // Sem som ela ainda serve: a tela mostra o motivo, e o programa continua aberto.
                try { await _aura.Mouth.SpeakAsync(greeting, Lang.Portuguese, d => display.Send(new CaptionMessage("aura", greeting, (int)d.TotalMilliseconds)), _stop.Token); }
                catch (Exception e) when (e is not OperationCanceledException) { Log.Write("A saudação não tocou: " + e); display.Send(new CaptionMessage("notice", "Não consegui falar: " + e.Message)); }
            }
            _window.Send(new ControlsMessage(_mute.Checked));
            _ = Task.Run(() => _aura.Session.RunAsync(_stop.Token)); Log.Write("Pronta. Dados em " + Settings.Folder);
            // Sem pressa: só depois que tudo abriu, e só na primeira vez de cada versão.
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token); if (Composition.Compact(_stop.Token) is > 0 and var saved) Log.Write($"Programa compactado: menos {saved / 1_000_000} MB no disco"); }
                catch (OperationCanceledException) { }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Write("O programa não foi compactado: " + e.Message); }
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write("Não iniciou: " + e);
            MessageBox.Show($"A AURA não conseguiu iniciar.\n\n{e.Message}\n\nDetalhes em:\n{Log.Path}", "AURA", MessageBoxButtons.OK, MessageBoxIcon.Error);
            ExitThread();
        }
    }

    /// <summary>Só na primeira vez. Pergunta antes de baixar e diz quanto ocupa.</summary>
    private async Task<bool> InstallModelsAsync()
    {
        var missing = Composition.Packs.Where(p => !Composition.Models.IsInstalled(p)).ToList();
        if (missing.Count == 0) return true;
        var size = missing.Sum(p => p.DownloadBytes) / 1_000_000;
        var download = new TaskDialogButton("Baixar agora");
        var answer = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "AURA", Heading = "Falta baixar a escuta e a voz", Icon = TaskDialogIcon.Information, Buttons = { download, TaskDialogButton.Cancel },
            Text = $"São {size} MB, uma única vez, direto da página oficial do projeto sherpa-onnx no GitHub. Depois disso ela funciona sem internet:\n\n" + string.Join("\n", missing.Select(p => $"•  {p.Purpose}: {p.DownloadBytes / 1_000_000} MB")),
        });
        if (answer != download) return false;
        _window.Send(new StateMessage(AssistantState.Thinking));
        foreach (var pack in missing)
        {
            var shown = -1;
            await Task.Run(() => Composition.Models.InstallAsync(pack, f =>
            {
                var percent = (int)(f * 100); if (percent / 2 == shown / 2 && shown >= 0) return; shown = percent;
                _window.Send(new CaptionMessage("notice", $"{pack.Purpose}: {percent}%", 1)); _window.Send(new LevelMessage(f * .5));
            }, _stop.Token), _stop.Token);
        }
        _window.Send(new CaptionMessage("notice", ""));
        return true;
    }

    protected override void ExitThreadCore()
    {
        _stop.Cancel(); _openRequests.Unregister(null); _tray.Visible = false; _tray.Dispose();
        _window.Quit(); _aura?.Dispose();
        base.ExitThreadCore();
    }

    /// <summary>Repassa tudo à tela e, se ela estiver escondida, mostra o rosto quando alguém o chama.</summary>
    private sealed class WakeWatcher(AuraWindow window, bool show, Action rested) : IDisplay
    {
        public void Send(UiMessage message)
        {
            if (show && message is StateMessage { State: AssistantState.Activating }) window.Peek();
            window.Send(message);
            if (message is StateMessage { State: AssistantState.Standby }) rested();
        }
    }
}
