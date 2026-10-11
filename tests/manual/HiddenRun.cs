// Runs a child on a private desktop without switching the interactive desktop.
// Mechanical basis: the previously vetted CreateDesktop/CreateProcess runner.
// Hardened command-line quoting and job lifetime prevent orphaned test children.
// HiddenRun.exe <timeoutSec> <stdout file> <stderr file> <exe> [args...]
// Child exit code is preserved; timeout is 124, setup/wait failure is 2.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class HiddenRun
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [StructLayout(LayoutKind.Sequential)]
    struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr lpSecurityDescriptor; public bool bInheritHandle; }
    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr sa);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, int flags, IntPtr env, string dir,
                                    ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFile(string name, uint access, uint share, ref SECURITY_ATTRIBUTES sa, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr job, int informationClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION information, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateJobObject(IntPtr job, uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint ResumeThread(IntPtr thread);

    const uint GENERIC_ALL = 0x10000000, GENERIC_WRITE = 0x40000000, GENERIC_READ = 0x80000000;
    const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, CREATE_ALWAYS = 2, OPEN_EXISTING = 3, FILE_ATTRIBUTE_NORMAL = 0x80;
    const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000, WAIT_TIMEOUT = 258;
    const int STARTF_USESTDHANDLES = 0x100, CREATE_NO_WINDOW = 0x08000000, CREATE_SUSPENDED = 4;
    static readonly IntPtr INVALID = new IntPtr(-1);

    static Exception Win32(string operation)
    {
        return new Exception(operation + ": " + Marshal.GetLastWin32Error());
    }

    static IntPtr Open(string path, bool write)
    {
        var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)), bInheritHandle = true };
        var h = CreateFile(path, write ? GENERIC_WRITE : GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, ref sa,
                          write ? CREATE_ALWAYS : OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
        if (h == INVALID) throw Win32("CreateFile " + path);
        return h;
    }

    // Windows argv quoting, including embedded quotes and trailing backslashes.
    static string Quote(string arg)
    {
        var quoted = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"') quoted.Append('\\', slashes * 2 + 1).Append(c);
            else quoted.Append('\\', slashes).Append(c);
            slashes = 0;
        }
        return quoted.Append('\\', slashes * 2).Append('"').ToString();
    }

    static int Main(string[] args)
    {
        int timeout;
        if (args.Length < 4 || !int.TryParse(args[0], out timeout) || timeout < 1 || timeout > 86400)
        {
            Console.Error.WriteLine("usage: HiddenRun <timeoutSec 1..86400> <stdout> <stderr> <exe> [args]");
            return 2;
        }
        IntPtr desk = IntPtr.Zero, job = IntPtr.Zero, outH = IntPtr.Zero, errH = IntPtr.Zero, inH = IntPtr.Zero;
        PROCESS_INFORMATION pi = new PROCESS_INFORMATION();
        bool assigned = false;
        try
        {
            string exe = Path.GetFullPath(args[3]);
            if (!File.Exists(exe)) throw new Exception("Executable missing: " + exe);
            var cmd = new StringBuilder(Quote(exe));
            for (int i = 4; i < args.Length; i++) cmd.Append(' ').Append(Quote(args[i]));
            string name = "MacroTouchTests" + Guid.NewGuid().ToString("N");
            desk = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, GENERIC_ALL, IntPtr.Zero);
            if (desk == IntPtr.Zero) throw Win32("CreateDesktop");
            job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) throw Win32("CreateJobObject");
            var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION))))
                throw Win32("SetInformationJobObject");
            outH = Open(Path.GetFullPath(args[1]), true);
            errH = Open(Path.GetFullPath(args[2]), true);
            inH = Open("NUL", false);
            var si = new STARTUPINFO();
            si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
            si.lpDesktop = "WinSta0\\" + name;
            si.dwFlags = STARTF_USESTDHANDLES;
            si.hStdInput = inH; si.hStdOutput = outH; si.hStdError = errH;
            if (!CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, true, CREATE_NO_WINDOW | CREATE_SUSPENDED,
                               IntPtr.Zero, Path.GetDirectoryName(exe), ref si, out pi))
                throw Win32("CreateProcess");
            if (!AssignProcessToJobObject(job, pi.hProcess)) throw Win32("AssignProcessToJobObject");
            assigned = true;
            if (ResumeThread(pi.hThread) == 0xffffffff) throw Win32("ResumeThread");
            Console.WriteLine("process " + pi.dwProcessId + " on isolated desktop " + name);
            uint wait = WaitForSingleObject(pi.hProcess, (uint)timeout * 1000u);
            if (wait == WAIT_TIMEOUT)
            {
                if (!TerminateJobObject(job, 124)) throw Win32("TerminateJobObject");
                WaitForSingleObject(pi.hProcess, 10000);
                Console.Error.WriteLine("TIMEOUT after " + timeout + " seconds; test process tree terminated.");
                return 124;
            }
            if (wait != 0) throw Win32("WaitForSingleObject");
            uint exitCode;
            if (!GetExitCodeProcess(pi.hProcess, out exitCode)) throw Win32("GetExitCodeProcess");
            Console.WriteLine("child exit code: " + exitCode);
            return unchecked((int)exitCode);
        }
        catch (Exception ex) { Console.Error.WriteLine("SETUP/WAIT ERROR: " + ex.Message); return 2; }
        finally
        {
            // A failed assignment leaves a suspended process outside the job.
            if (!assigned && pi.hProcess != IntPtr.Zero) TerminateProcess(pi.hProcess, 2);
            // KILL_ON_JOB_CLOSE kills descendants even if the parent already
            // exited. No process can retain test hooks after this runner ends.
            if (job != IntPtr.Zero) CloseHandle(job);
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            if (outH != IntPtr.Zero && outH != INVALID) CloseHandle(outH);
            if (errH != IntPtr.Zero && errH != INVALID) CloseHandle(errH);
            if (inH != IntPtr.Zero && inH != INVALID) CloseHandle(inH);
            if (desk != IntPtr.Zero) CloseDesktop(desk);
        }
    }
}
