using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FileCompressor.Core;

// One job per invocation, including any descendants. Closing it on an exceptional
// return also stops the tool before the engine removes the candidate directory.
internal static class ToolJob
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint WorkingSetMin, WorkingSetMax;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, IntPtr name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref Limits limits, int bytes);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    public static SafeFileHandle Attach(Process process, string tool)
    {
        const uint killOnClose = 0x2000, jobMemory = 0x200;
        var job = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero);
        var limits = new Limits
        {
            Basic = new BasicLimits { Flags = killOnClose | jobMemory },
            JobMemory = (nuint)Math.Clamp(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 4, 512L << 20,
                tool == "ffmpeg" ? 6L << 30 : 2L << 30)
        };
        if (!job.IsInvalid && SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<Limits>()) &&
            AssignProcessToJobObject(job, process.SafeHandle)) return job;
        int error = Marshal.GetLastWin32Error();
        job.Dispose();
        if (process.HasExited) return job;
        process.Kill(true);
        process.WaitForExit(10000);
        throw new Win32Exception(error);
    }
}
