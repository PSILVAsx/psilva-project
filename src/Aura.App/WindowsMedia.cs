using System.Runtime.InteropServices;
using Aura.Core.Desktop;

namespace Aura.App;

/// <summary>
/// Controles de mídia do Windows (os mesmos do painel de volume). Chamados direto pela interface binária oficial:
/// o pacote que a embrulha para .NET somaria uns 25 MB ao aplicativo. As posições vêm dos metadados do SDK 26100.
/// </summary>
public sealed unsafe class WindowsMedia : IMediaControl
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
        _ = RoInitialize(1);
        const string name = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var text));
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(text, new Guid("2050c4ee-11a0-57de-aed7-c97c70338245"), out var factory));
            using var statics = new Com(factory); using var manager = Finish(statics.Get(6), cancellation);          // RequestAsync
            return manager?.Get(6);                                                                                  // GetCurrentSession
        }
        finally { _ = WindowsDeleteString(text); }
    }

    /// <summary>Espera a operação terminar e devolve o resultado (posição 8 de IAsyncOperation).</summary>
    private static Com? Finish(Com? operation, CancellationToken cancellation) { using (operation) return operation is not null && Wait(operation, cancellation) ? operation.Get(8) : null; }
    private static bool Wait(Com operation, CancellationToken cancellation)
    {
        using var info = operation.As(new("00000036-0000-0000-c000-000000000046"));                                  // IAsyncInfo
        for (var i = 0; i < 300; i++)
        {
            var status = info.Number(7); if (status != 0) return status == 1;                                        // 0 em andamento, 1 pronto
            cancellation.ThrowIfCancellationRequested(); Thread.Sleep(10);
        }
        return false;
    }

    /// <summary>Um objeto do Windows, com chamada por posição na tabela de métodos.</summary>
    private sealed class Com(nint pointer) : IDisposable
    {
        private void* Method(int slot) => (*(void***)pointer)[slot];
        public Com? Get(int slot) { nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(slot))(pointer, &r)); return r == 0 ? null : new(r); }
        public int Number(int slot) { var r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, int*, int>)Method(slot))(pointer, &r)); return r; }
        public bool Flag(int slot) { byte r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, byte*, int>)Method(slot))(pointer, &r)); return r != 0; }
        public string? Text(int slot)
        {
            nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(slot))(pointer, &r)); if (r == 0) return null;
            try { var p = WindowsGetStringRawBuffer(r, out var n); return Marshal.PtrToStringUni(p, (int)n); } finally { _ = WindowsDeleteString(r); }
        }
        public Com As(Guid kind) { Marshal.ThrowExceptionForHR(Marshal.QueryInterface(pointer, in kind, out var r)); return new(r); }
        public void Dispose() { if (pointer != 0) Marshal.Release(pointer); pointer = 0; }
    }

    [DllImport("combase.dll")] private static extern int RoInitialize(int kind);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, in Guid kind, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll")] private static extern nint WindowsGetStringRawBuffer(nint text, out uint length);
}
