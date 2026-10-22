using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MyProject.Video
{
    /// <summary>
    /// YETİM SÜREÇ ÖNLEMİ. Windows "Job Object": içine konan süreçler, job tutamacı kapanınca (uygulama kapanınca
    /// ya da çökünce) Windows tarafından öldürülür. Böylece uygulama çökse bile arkada ffmpeg kalıp dosyayı
    /// kilitlemez ve işlemciyi yemez. Tutamaç static alanda süreç ömrü boyunca açık tutulur.
    /// </summary>
    internal static class ChildProcessJob
    {
        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        private static readonly object Sync = new object();
        private static IntPtr _job;
        private static bool _initialized;

        /// <summary>Job kurulamadıysa ya da atama başarısız olduysa nedeni (başarılıysa null). Süreci durdurmaz.</summary>
        public static string LastError { get; private set; }

        /// <summary>Verilen süreci job'a ekler. Başarısızsa false döner ve LastError'a yazar; hata fırlatmaz.</summary>
        public static bool Assign(Process process)
        {
            try
            {
                lock (Sync)
                {
                    EnsureJob();
                    if (_job == IntPtr.Zero) return false;
                    if (!AssignProcessToJobObject(_job, process.Handle))
                    {
                        LastError = "AssignProcessToJobObject başarısız (Win32 hata " + Marshal.GetLastWin32Error() + ").";
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                // Süreç job'a konamadı diye çalışmayı durdurmayız; yalnız kaydederiz
                LastError = "Job Object ataması başarısız: " + ex.Message;
                return false;
            }
        }

        /// <summary>Test için: bu pid'li süreç bizim job'ın içinde mi?</summary>
        public static bool IsAssigned(int processId)
        {
            lock (Sync)
            {
                if (_job == IntPtr.Zero) return false;
                IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
                if (handle == IntPtr.Zero) return false;
                try
                {
                    bool inJob;
                    return IsProcessInJob(handle, _job, out inJob) && inJob;
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }

        private static void EnsureJob()
        {
            if (_initialized) return;
            _initialized = true;

            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero)
            {
                LastError = "CreateJobObject başarısız (Win32 hata " + Marshal.GetLastWin32Error() + ").";
                return;
            }

            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;

            int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
            IntPtr buffer = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.StructureToPtr(info, buffer, false);
                if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, buffer, (uint)length))
                {
                    LastError = "SetInformationJobObject başarısız (Win32 hata " + Marshal.GetLastWin32Error() + ").";
                    CloseHandle(job);
                    return;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }

            _job = job; // bilerek hiç kapatılmıyor: kapanma işini süreç ölünce Windows yapar
        }

        // x64/x86 düzeni için boyuta bağlı alanlar IntPtr/UIntPtr
        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr securityAttributes, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint infoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsProcessInJob(IntPtr process, IntPtr job, [MarshalAs(UnmanagedType.Bool)] out bool result);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
