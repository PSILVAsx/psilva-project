using System.Runtime.InteropServices;

namespace Aura.App;

/// <summary>
/// Recursos modernos do Windows chamados pela interface binária oficial, sem o pacote de 25 MB que os embrulha para .NET.
/// As posições vêm dos metadados do SDK 26100.
/// </summary>
internal static unsafe class WinRt
{
    /// <summary>Espera a operação terminar e devolve o resultado (posição 8 de IAsyncOperation).</summary>
    public static Com? Finish(Com? operation, CancellationToken cancellation) { using (operation) return operation is not null && Wait(operation, cancellation) ? operation.Get(8) : null; }
    public static bool Wait(Com operation, CancellationToken cancellation, int seconds = 3)
    {
        using var info = operation.As(new("00000036-0000-0000-c000-000000000046"));                                  // IAsyncInfo
        for (var i = 0; i < seconds * 100; i++)
        {
            var status = info.Number(7); if (status != 0) return status == 1;                                        // 0 em andamento, 1 pronto
            cancellation.ThrowIfCancellationRequested(); Thread.Sleep(10);
        }
        return false;
    }

    /// <summary>A porta de entrada de uma classe do Windows.</summary>
    public static Com Factory(string name, Guid kind)
    {
        _ = RoInitialize(1); Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var text));
        try { Marshal.ThrowExceptionForHR(RoGetActivationFactory(text, kind, out var factory)); return new(factory); } finally { _ = WindowsDeleteString(text); }
    }
    public static Com Create(string name, Guid kind)
    {
        _ = RoInitialize(1); Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var text));
        try { Marshal.ThrowExceptionForHR(RoActivateInstance(text, out var made)); using var any = new Com(made); return any.As(kind); } finally { _ = WindowsDeleteString(text); }
    }

    /// <summary>Um objeto do Windows, com chamada por posição na tabela de métodos.</summary>
    internal sealed class Com(nint pointer) : IDisposable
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
        public (float X, float Y, float Width, float Height) Box(int slot) { var r = stackalloc float[4]; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, float*, int>)Method(slot))(pointer, r)); return (r[0], r[1], r[2], r[3]); }
        public nint Pointer => pointer;
        public Com? Get(int slot, nint a) { nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Method(slot))(pointer, a, &r)); return r == 0 ? null : new(r); }
        public Com? Get(int slot, nint a, nint b) { nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Method(slot))(pointer, a, b, &r)); return r == 0 ? null : new(r); }
        public Com? At(int slot, uint index) { nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Method(slot))(pointer, index, &r)); return r == 0 ? null : new(r); }
        public Com? Picture(int slot, nint buffer, int format, int width, int height) { nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int, int, int, nint*, int>)Method(slot))(pointer, buffer, format, width, height, &r)); return r == 0 ? null : new(r); }
        public nint Address(int slot) { nint r = 0; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Method(slot))(pointer, &r)); return r; }
        public void Put(int slot, uint value) => Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, uint, int>)Method(slot))(pointer, value));
        public Com As(Guid kind) { Marshal.ThrowExceptionForHR(Marshal.QueryInterface(pointer, in kind, out var r)); return new(r); }
        public void Dispose() { if (pointer != 0) Marshal.Release(pointer); pointer = 0; }
    }

    [DllImport("combase.dll")] private static extern int RoInitialize(int kind);
    [DllImport("combase.dll")] private static extern int RoActivateInstance(nint name, out nint made);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, in Guid kind, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll")] private static extern nint WindowsGetStringRawBuffer(nint text, out uint length);
}
