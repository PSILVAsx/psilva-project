namespace Aura.Core.Desktop;

public sealed record VolumeState(int Percent, bool Muted);
/// <summary>Não há caixa de som, fone ou monitor com som ligado ao computador.</summary>
public sealed class NoSoundDeviceException(Exception? cause = null) : Exception("nenhum aparelho de som", cause);

/// <summary>Volume geral do Windows, no aparelho de som padrão.</summary>
public interface IVolumeControl
{
    VolumeState Read();
    void Set(int percent);
    void Mute(bool on);
}

public enum MediaAction { Play, Pause, Next, Previous }
public sealed record MediaState(bool Playing, string? Title, string? Artist);
/// <summary>O que estiver tocando, em qualquer programa que apareça nos controles de mídia do Windows.</summary>
public interface IMediaControl
{
    /// <summary>Null quando nenhum programa oferece controle de mídia.</summary>
    Task<MediaState?> ReadAsync(CancellationToken cancellation);
    Task<bool> DoAsync(MediaAction action, CancellationToken cancellation);
}

/// <param name="Id">Identificador dado pelo Windows. Nunca vem da fala.</param>
public sealed record ProgramEntry(string Name, string Id);
/// <summary>Os programas do menu Iniciar. É a única lista de onde a AURA abre programas.</summary>
public interface IProgramCatalog
{
    Task<IReadOnlyList<ProgramEntry>> ListAsync(CancellationToken cancellation);
    void Open(ProgramEntry program);
}

public enum WindowAction { Focus, Minimize, Maximize, Close }
public sealed record WindowEntry(nint Handle, string Title, string Program);
public interface IWindowControl
{
    /// <summary>Janelas visíveis, da frente para trás, sem a da própria AURA.</summary>
    IReadOnlyList<WindowEntry> List();
    /// <returns>false se a janela não existe mais ou não aceitou.</returns>
    bool Do(WindowEntry window, WindowAction action);
    void MinimizeAll();
}

/// <summary>Abre arquivos, pastas e páginas de configuração pelo Explorador, como um duplo clique.</summary>
public interface IOpener
{
    void OpenFile(string path);
    void OpenFolder(string path);
    void Reveal(string path);
    /// <param name="page">Uma das páginas de <see cref="SettingsPages"/>.</param>
    void OpenSettings(string page);
    /// <summary>No navegador padrão. O endereço já passou por <see cref="World.Rss.Safe"/>.</summary>
    void OpenPage(Uri page) { }
}

public sealed record PackageSummary(string Name, string Id);
public sealed record PackageDetails(string Name, string Id, string? Version, string? Publisher, string? InstallerHost);
/// <summary>WinGet, restrito ao repositório oficial. Recebe texto como argumento, nunca como linha de comando.</summary>
public interface IPackageManager
{
    bool Available { get; }
    Task<IReadOnlyList<PackageSummary>> SearchAsync(string name, CancellationToken cancellation);
    Task<PackageDetails?> DescribeAsync(string id, CancellationToken cancellation);
    Task<bool> IsInstalledAsync(string id, CancellationToken cancellation);
    Task<bool> InstallAsync(string id, CancellationToken cancellation);
}

/// <summary>A última lista mostrada, para "abre o segundo". Vale por dez minutos.</summary>
public sealed class Choices(TimeProvider clock)
{
    public sealed record Item(string Label, Func<Tools.ToolContext, Tools.ToolResult> Open, Func<Tools.ToolContext, Tools.ToolResult>? Reveal = null);
    private IReadOnlyList<Item> _items = [];
    private DateTimeOffset _at;
    /// <summary>Qual é "essa", quando ninguém diz a posição.</summary>
    public int Focus { get; private set; }
    public void Offer(IReadOnlyList<Item> items, int focus = 0) { _items = items; Focus = focus; _at = clock.GetUtcNow(); }
    public IReadOnlyList<Item> Current => clock.GetUtcNow() - _at < TimeSpan.FromMinutes(10) ? _items : [];
}
