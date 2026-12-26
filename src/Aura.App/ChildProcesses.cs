using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Aura.App;

/// <summary>Amarra processos auxiliares ao aplicativo: se ele fechar ou cair, o Windows encerra os dois e a placa de vídeo fica livre.</summary>
internal static partial class ChildProcesses
{
    private const int ExtendedLimits = 9; private const uint KillOnClose = 0x2000;
    private static readonly nint Job = Create();

    public static void Adopt(Process process)
    {
        if (!AssignProcessToJobObject(Job, process.Handle)) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    private static nint Create()
    {
        var job = CreateJobObject(0, null); var limits = new Limits { Flags = KillOnClose };
        if (job == 0 || !SetInformationJobObject(job, ExtendedLimits, in limits, Marshal.SizeOf<Limits>())) throw new Win32Exception(Marshal.GetLastPInvokeError());
        return job;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime; public uint Flags; public nuint MinimumSet, MaximumSet; public uint ActiveProcesses; public nuint Affinity; public uint Priority, Scheduling;
        public ulong Reads, Writes, Others, ReadBytes, WriteBytes, OtherBytes; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }
    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] private static partial nint CreateJobObject(nint security, string? name);
    [LibraryImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetInformationJobObject(nint job, int kind, in Limits limits, int size);
    [LibraryImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool AssignProcessToJobObject(nint job, nint process);
}
