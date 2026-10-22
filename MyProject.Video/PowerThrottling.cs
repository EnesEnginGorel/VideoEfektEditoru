using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MyProject.Video
{
    /// <summary>
    /// WINDOWS GÜÇ KISMASINDAN (EcoQoS / "Power Throttling") ÇIKMA.
    /// Windows 11, penceresi olmayan ya da arka plandaki yoğun bir süreci birkaç saniye sonra "verimlilik moduna"
    /// alıp işlemci hızını düşürür. Gözle fark: aynı 1080p efekt karesi 21 ms yerine 159 ms sürer (~7 kat yavaş;
    /// ölçüm kaydı B-006). Hız ölçümleri titrer, dışa aktarma kullanıcı başka pencereye geçince yavaşlar.
    /// Çözüm: sürecin "yürütme hızı kısılsın" bayrağını resmî API ile kapatmak.
    /// Desteklemeyen Windows'ta sessizce false döner, asla istisna fırlatmaz.
    /// </summary>
    public static class PowerThrottling
    {
        private const int ProcessPowerThrottling = 4;
        private const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
        private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 1;

        /// <summary>Son başarısız çağrının nedeni (başarılıysa null).</summary>
        public static string LastError { get; private set; }

        /// <summary>Bu sürecin yürütme hızı kısmasını kapatır. Başarılıysa true.</summary>
        public static bool DisableForCurrentProcess()
        {
            try
            {
                using (Process me = Process.GetCurrentProcess())
                {
                    return Disable(me.Handle);
                }
            }
            catch (Exception ex)
            {
                LastError = "Güç kısması kapatılamadı: " + ex.Message;
                return false;
            }
        }

        /// <summary>Verilen çocuk sürecin (ffmpeg) yürütme hızı kısmasını kapatır. Başarılıysa true.</summary>
        public static bool DisableFor(Process process)
        {
            try
            {
                return Disable(process.Handle);
            }
            catch (Exception ex)
            {
                LastError = "Güç kısması kapatılamadı: " + ex.Message;
                return false;
            }
        }

        private static bool Disable(IntPtr handle)
        {
            try
            {
                // ControlMask = "bu bayrağı ben yönetiyorum", StateMask = 0 → kısma KAPALI
                var state = new PROCESS_POWER_THROTTLING_STATE
                {
                    Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                    ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                    StateMask = 0
                };
                if (!SetProcessInformation(handle, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE))))
                {
                    LastError = "SetProcessInformation başarısız (Win32 hata " + Marshal.GetLastWin32Error() + ").";
                    return false;
                }
                LastError = null;
                return true;
            }
            catch (EntryPointNotFoundException)
            {
                LastError = "Bu Windows sürümü SetProcessInformation desteklemiyor.";
                return false;
            }
            catch (DllNotFoundException)
            {
                LastError = "kernel32.dll bulunamadı.";
                return false;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_POWER_THROTTLING_STATE
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PROCESS_POWER_THROTTLING_STATE info, uint infoSize);
    }
}
