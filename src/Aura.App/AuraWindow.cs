using System.Runtime.InteropServices;
using Aura.Core.Display;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Aura.App;

/// <summary>
/// A janela do rosto. Só desenha: mostra a pasta local "ui", não navega para lugar nenhum
/// e da página só aceita "pronta" e os botões de uma lista fechada (<see cref="Buttons"/>).
/// </summary>
public sealed partial class AuraWindow : Form, IDisplay, IShell
{
    private const string Host = "aura.local";
    private WebView2 _web = Screen_(); private string _ui = ""; private int _falls;
    private static WebView2 Screen_() => new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(1, 2, 6) };
    // O último de cada um: se a tela cair, volta como estava.
    private readonly Dictionary<Type, string> _latest = [];
    private readonly Queue<string> _early = new();
    private readonly System.Windows.Forms.Timer _autoHide = new() { Interval = 6000 };
    private bool _ready, _closing, _peek;
    private static readonly string[] Buttons = ["talk", "mic", "day", "news", "pc", "menu", "test", "quit"], Views = ["full", "window", "compact"];
    private readonly bool _remember; private int[]? _windowAt, _popupAt;
    private string _mode, _shown;

    /// <param name="saved">De onde vem e onde fica guardado o tamanho. Nulo na verificação automática.</param>
    public AuraWindow(bool startHidden, Settings? saved = null)
    {
        Text = "AURA"; Icon = AuraIcon.Create(32); BackColor = Color.FromArgb(1, 2, 6); FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        Controls.Add(_web);
        _remember = saved is not null; _shown = saved is null ? "full" : Views.Contains(saved.View) ? saved.View : "window"; (_windowAt, _popupAt) = (saved?.WindowAt, saved?.PopupAt);
        _mode = startHidden ? "hidden" : _shown;
        _autoHide.Tick += (_, _) => { _autoHide.Stop(); if (_peek) Apply("hidden"); };
        _ = Handle;                                // cria a janela já, mesmo escondida, para receber mensagens de outras threads
    }

    public event Action? Hidden;
    /// <summary>Um botão da tela, da lista fechada.</summary>
    public event Action<string>? Pressed;
    /// <summary>Ela está à vista: ouvir "talvez" o nome já vale.</summary>
    public bool OnScreen => _mode != "hidden" && !_peek && !_minimized;
    private volatile bool _minimized;
    protected override void OnResize(EventArgs e) { base.OnResize(e); _minimized = WindowState == FormWindowState.Minimized; }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); Remember(); }
    public bool IsReady => _ready;
    protected override bool ShowWithoutActivation => _peek;      // aparecer no canto não rouba o foco do jogo
    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(value && _mode != "hidden");

    public async Task LoadAsync(string uiFolder)
    {
        _ui = uiFolder;
        var options = new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection,Translate --disable-background-networking --disable-extensions --disk-cache-size=33554432");
        var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.Folder, "tela"), options);
        await _web.EnsureCoreWebView2Async(environment);
        var core = _web.CoreWebView2; var s = core.Settings;
        s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.IsZoomControlEnabled = s.IsStatusBarEnabled = s.AreBrowserAcceleratorKeysEnabled = s.AreHostObjectsAllowed = s.IsPasswordAutosaveEnabled = s.IsGeneralAutofillEnabled = false;
        s.IsNonClientRegionSupportEnabled = true;       // arrastar o pop-up pelo rosto
        core.SetVirtualHostNameToFolderMapping(Host, uiFolder, CoreWebView2HostResourceAccessKind.Deny);
        core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith($"https://{Host}/", StringComparison.Ordinal);
        core.FrameNavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith("https://www.youtube-nocookie.com/embed/", StringComparison.Ordinal) && e.Uri != "about:blank";
        // O tocador do YouTube tem um atalho para o site: com um clique da pessoa, ele abre no navegador dela.
        core.NewWindowRequested += (_, e) => { e.Handled = true; if (e.IsUserInitiated && Aura.Core.World.Rss.Safe(e.Uri, Aura.Core.World.Sites.Video) is { } page) try { new Explorer().OpenPage(page); } catch (Exception x) when (x is System.ComponentModel.Win32Exception or ArgumentException) { Log.Write("Página não abriu: " + x.Message); } };
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.WebMessageReceived += (_, e) =>
        {
            if (e.WebMessageAsJson.Contains("\"ready\"", StringComparison.Ordinal)) { _ready = true; Flush(); foreach (var m in _latest.Values) core.PostWebMessageAsJson(m); return; }
            string? what; try { using var j = System.Text.Json.JsonDocument.Parse(e.WebMessageAsJson); what = j.RootElement.GetProperty("press").GetString(); } catch (Exception x) when (x is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { return; }
            BeginInvoke(() => Press(what ?? ""));          // fora do aviso do navegador: um menu ou janela aberto aqui dentro travaria a tela
        };
        core.ProcessFailed += (_, e) =>
        {
            Log.Write("A tela caiu: " + e.ProcessFailedKind); if (_closing) return;
            // Placa de vídeo e auxiliares o próprio navegador reabre; recarregar por eles só apagaria a tela.
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) { _ready = false; BeginInvoke(() => _ = ReviveAsync()); }
            else if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) { _ready = false; BeginInvoke(core.Reload); }
        };
        core.Navigate($"https://{Host}/index.html");
        Apply(_mode);
    }
    /// <summary>O navegador inteiro fechou: esse controle não volta mais, então entra um novo no lugar.</summary>
    private async Task ReviveAsync()
    {
        if (++_falls > 5) { Log.Write("A tela caiu vezes demais; fico só com a voz."); return; }
        try { Controls.Remove(_web); _web.Dispose(); _web = Screen_(); Controls.Add(_web); await Task.Delay(500); await LoadAsync(_ui); }
        catch (Exception e) { Log.Write("A tela não voltou: " + e.Message); }
    }
    public Task<string> AskAsync(string script) => _web.CoreWebView2.ExecuteScriptAsync(script);
    public async Task CaptureAsync(string file) { await using var f = File.Create(file); await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f); }

    // ---- IDisplay: pode ser chamado de qualquer thread
    public void Send(UiMessage message)
    {
        if (IsDisposed || _closing) return;
        if (message is LevelMessage or EarMessage && (!_ready || _mode == "hidden")) return;       // animação sem plateia não gasta nada
        var json = message.ToJson();
        BeginInvoke(() =>
        {
            if (message is ModeMessage or ControlsMessage or CaptionsMessage or StateMessage) _latest[message.GetType()] = json;
            // Com a tela suspensa, guarda e entrega quando ela voltar.
            if (_ready && !_web.CoreWebView2.IsSuspended) _web.CoreWebView2.PostWebMessageAsJson(json);
            else { if (_early.Count >= 60) _early.Dequeue(); _early.Enqueue(json); }
            if (message is StateMessage { State: Core.Assistant.AssistantState.Standby } && _peek) { _autoHide.Stop(); _autoHide.Start(); }
        });
    }

    // ---- IShell
    public void SetMode(string mode) => BeginInvoke(() => { _peek = false; Apply(mode); });

    /// <summary>Chamada pelo nome com a janela escondida: aparece pequena no canto e some sozinha.</summary>
    public void Peek() => BeginInvoke(() =>
    {
        _autoHide.Stop();
        if (_mode != "hidden") return;
        _peek = true; Apply("compact");
    });
    public void Open() => BeginInvoke(() => { _peek = false; Apply("show"); Activate(); });

    private void Press(string what)
    {
        if (_peek) { _peek = false; _autoHide.Stop(); }                // mexeu no pop-up: ele fica
        if (what == "hidden" || Views.Contains(what)) { Apply(what); if (what != "hidden") Activate(); }
        else if (what == "minimize") WindowState = FormWindowState.Minimized;
        else if (Buttons.Contains(what)) Pressed?.Invoke(what);
    }

    /// <summary>Guarda onde a pessoa deixou a janela.</summary>
    private void Remember()
    {
        if (_peek || WindowState != FormWindowState.Normal) return;
        if (_mode == "window") _windowAt = [Left, Top, Width, Height]; else if (_mode == "compact") _popupAt = [Left, Top];
        if (_remember) try { Settings.Change(s => s with { View = _shown, WindowAt = _windowAt, PopupAt = _popupAt }); } catch (IOException e) { Log.Write("O lugar da janela não foi guardado: " + e.Message); }
    }
    /// <summary>O monitor de antes pode não existir mais.</summary>
    private static bool Visible_(Rectangle r) => Screen.AllScreens.Any(s => { var i = Rectangle.Intersect(s.WorkingArea, r); return i.Width >= 120 && i.Height >= 80; });

    private void Apply(string mode)
    {
        if (mode == "show") mode = _shown;
        _mode = mode;
        var screen = Screen.FromPoint(Cursor.Position);
        if (mode == "hidden")
        {
            Hide(); _peek = false; Hidden?.Invoke();
            if (_web.CoreWebView2 is { } hidden) { _web.Visible = false; _ = SuspendAsync(hidden); }       // libera CPU, GPU e memória da tela
            return;
        }
        if (_web.CoreWebView2 is { IsSuspended: true } asleep) { asleep.Resume(); asleep.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; Flush(); }
        _web.Visible = true;
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        MinimumSize = Size.Empty; Region = null; TopMost = mode == "compact"; int S(int v) => (int)(v * DeviceDpi / 96.0); var area = screen.WorkingArea;
        FormBorderStyle = mode == "window" ? FormBorderStyle.Sizable : FormBorderStyle.None;
        if (mode == "compact")
        {
            int w = S(320), h = S(400); var at = new Rectangle(area.Right - w - 24, area.Bottom - h - 24, w, h);
            if (!_peek && _popupAt is [var x, var y] && Visible_(new(x, y, w, h))) at.Location = new(x, y);
            Bounds = at; Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, w, h, S(44), S(44)));
        }
        else if (mode == "window")
        {
            // Barra de título do próprio Windows: minimizar, maximizar, encerrar, encostar nos cantos.
            int on = 1, night = 0x0D0503; _ = DwmSetWindowAttribute(Handle, 20, ref on, 4); _ = DwmSetWindowAttribute(Handle, 35, ref night, 4);
            int w = Math.Min(S(1180), area.Width * 85 / 100), h = Math.Min(S(760), area.Height * 85 / 100); var at = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
            if (_windowAt is [var x, var y, var ww, var hh] && Visible_(new(x, y, ww, hh))) at = new(x, y, ww, hh);
            MinimumSize = new(S(380), S(420)); Bounds = at;
        }
        else Bounds = screen.Bounds;
        Show(); if (!_peek) { _shown = mode; Remember(); }
        Send(new ModeMessage(mode));
    }
    private void Flush() { while (_ready && _early.TryDequeue(out var m)) _web.CoreWebView2.PostWebMessageAsJson(m); }
    private static async Task SuspendAsync(CoreWebView2 core) { try { core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; await core.TrySuspendAsync(); } catch (Exception e) when (e is COMException or InvalidOperationException) { Log.Write("Tela não suspendeu: " + e.Message); } }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // O X e Alt+F4 encerram de verdade. Para continuar ouvindo há o botão de segundo plano.
        if (e.CloseReason == CloseReason.UserClosing && !_closing) { e.Cancel = true; if (_peek) Apply("hidden"); else Pressed?.Invoke("quit"); }
        base.OnFormClosing(e);
    }
    public void Quit() { _closing = true; Close(); }

    [LibraryImport("dwmapi.dll")] private static partial int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
    [LibraryImport("gdi32.dll")] private static partial nint CreateRoundRectRgn(int a, int b, int c, int d, int w, int h);
}

/// <summary>Ícone desenhado em código: um núcleo azul. Sem arquivo extra.</summary>
public static partial class AuraIcon
{
    public static Icon Create(int size, bool muted = false)
    {
        using var image = new Bitmap(size, size); using var g = Graphics.FromImage(image);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var color = muted ? Color.FromArgb(120, 125, 140) : Color.FromArgb(70, 160, 255);
        for (var i = 6; i >= 1; i--) { var r = size * .5f * i / 6; using var b = new SolidBrush(Color.FromArgb(i == 1 ? 255 : 46, i <= 2 ? Color.White : color)); g.FillEllipse(b, size / 2f - r, size / 2f - r, r * 2, r * 2); }
        using var pen = new Pen(color, Math.Max(1, size / 14f)); g.DrawEllipse(pen, size * .12f, size * .12f, size * .76f, size * .76f);
        var handle = image.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); } finally { DestroyIcon(handle); }
    }
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DestroyIcon(nint handle);
}
