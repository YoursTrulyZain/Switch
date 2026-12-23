using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Switch;

// Keep each player and its helpers together, even if mpv exits before yt-dlp.
// Closing the last handle also reaps children if Switch itself crashes.
sealed class PlayerJob : IDisposable
{
    [DllImport("kernel32.dll", EntryPoint="CreateJobObjectW")]
    static extern SafeFileHandle CreateJobObject(IntPtr security,IntPtr name);
    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref ExtendedLimits limits,int size);
    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeProcessHandle process);

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits {
        public long processTime,jobTime;
        public uint flags;
        public UIntPtr minWorkingSet,maxWorkingSet;
        public uint activeProcesses;
        public UIntPtr affinity;
        public uint priority,scheduling;
        public ulong reads,writes,other,readBytes,writeBytes,otherBytes;
        public UIntPtr processLimit,jobLimit,peakProcess,peakJob;
    }
    readonly SafeFileHandle job=CreateJobObject(IntPtr.Zero,IntPtr.Zero);
    readonly bool configured;
    public PlayerJob(){
        var limits=new ExtendedLimits{flags=0x2000}; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        configured=!job.IsInvalid && SetInformationJobObject(job,9,ref limits,Marshal.SizeOf<ExtendedLimits>());
    }
    public bool Attach(Process p)=>configured && AssignProcessToJobObject(job,p.SafeHandle);
    public void Dispose()=>job.Dispose();
}
