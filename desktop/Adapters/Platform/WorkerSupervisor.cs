using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

/// <summary>
/// Attach an owned child before sending any request. Closing this scope ends the entire job.
/// Supervision restricts resources and lifetime only. It does not grant trust or sandbox I/O.
/// </summary>
public sealed class WorkerSupervisor : IDisposable
{
    readonly SafeFileHandle job;
    WorkerSupervisor(SafeFileHandle job) => this.job = job;

    public static WorkerSupervisor Attach(Process child, long memoryLimit, uint maxProcesses = 1)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new ReadFailure("platform_unverified");
        if (maxProcesses is <1 or >2 || memoryLimit <= 0 || child.Id == Environment.ProcessId)
            throw new ReadFailure("invalid_input");
        const uint KillOnClose = 0x2000, ProcessLimit = 0x8, PrivateMemory = 0x100, JobMemory = 0x200;
        var limits = new ExtendedLimits
        {
            Basic = new() { Flags = KillOnClose | ProcessLimit | (maxProcesses==1?PrivateMemory:JobMemory), ActiveProcesses = maxProcesses },
            ProcessMemory = maxProcesses==1 ? checked((nuint)memoryLimit) : 0,
            JobMemory = maxProcesses==1 ? 0 : checked((nuint)memoryLimit)
        };
        var handle = CreateJobObjectW(IntPtr.Zero, null);
        try
        {
            if (handle.IsInvalid || !SetInformationJobObject(handle, 9, ref limits, Marshal.SizeOf<ExtendedLimits>()) ||
                !AssignProcessToJobObject(handle, child.SafeHandle))
                throw new ReadFailure("supervision_unavailable");
            return new(handle);
        }
        catch
        {
            handle.Dispose();
            // If assignment itself fails the caller still owns the child and must reap it.
            throw;
        }
    }

    public void Dispose() => job.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern SafeFileHandle CreateJobObjectW(IntPtr security, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimits value, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
