using Aura.Core.Desktop;
using static Aura.App.WinRt;

namespace Aura.App;

/// <summary>
/// Controles de mídia do Windows (os mesmos do painel de volume). Chamados direto pela interface binária oficial:
/// o pacote que a embrulha para .NET somaria uns 25 MB ao aplicativo. As posições vêm dos metadados do SDK 26100.
/// </summary>
public sealed class WindowsMedia : IMediaControl
{
    public Task<MediaState?> ReadAsync(CancellationToken cancellation) => Task.Run(() =>
    {
        using var session = Current(cancellation); if (session is null) return null;
        // 9: GetPlaybackInfo; dela, 7: PlaybackStatus (4 é tocando). 7: TryGetMediaPropertiesAsync; dela, 6: Title e 9: Artist.
        int status; using (var info = session.Get(9)) status = info?.Number(7) ?? 0;
        using var about = Finish(session.Get(7), cancellation);
        return new MediaState(status == 4, about?.Text(6), about?.Text(9));
    }, cancellation);

    public Task<bool> DoAsync(MediaAction action, CancellationToken cancellation) => Task.Run(() =>
    {
        using var session = Current(cancellation); if (session is null) return false;
        using var operation = session.Get(action switch { MediaAction.Play => 10, MediaAction.Pause => 11, MediaAction.Next => 16, _ => 17 });
        return operation is not null && Wait(operation, cancellation) && operation.Flag(8);
    }, cancellation);

    private static Com? Current(CancellationToken cancellation)
    {
        using var statics = WinRt.Factory("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager", new("2050c4ee-11a0-57de-aed7-c97c70338245"));
        using var manager = Finish(statics.Get(6), cancellation);                                                    // RequestAsync
        return manager?.Get(6);                                                                                      // GetCurrentSession
    }
}
