using System;
using System.Runtime.InteropServices;

namespace MyProject.UI.Theme
{
    /// <summary>
    /// Windows'un kendi çizdiği parçaları (başlık çubuğu, kaydırma çubukları) koyu/açık yapan P/Invoke'lar.
    /// Desteklemeyen Windows'ta sessizce false döner, asla istisna fırlatmaz (PowerThrottling kalıbı).
    /// </summary>
    internal static class NativeTheme
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;        // Win10 20H1+ / Win11
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;    // eski Win10 sürümleri

        /// <summary>Son başarısız çağrının nedeni (başarılıysa null).</summary>
        public static string LastError { get; private set; }

        /// <summary>Pencere başlık çubuğunu koyu (true) ya da açık (false) yapar. Başarılıysa true.</summary>
        public static bool SetDarkTitleBar(IntPtr hwnd, bool dark)
        {
            try
            {
                int on = dark ? 1 : 0;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
                if (hr != 0) hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
                if (hr != 0) { LastError = "DwmSetWindowAttribute başarısız (HRESULT 0x" + hr.ToString("X8") + ")."; return false; }
                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException || ex is DllNotFoundException)
            {
                LastError = "Bu Windows sürümü DwmSetWindowAttribute desteklemiyor.";
                return false;
            }
        }

        /// <summary>
        /// Kaydırma çubuğu / açılır liste gibi sistem parçalarının görünümünü seçer: koyuda "DarkMode_Explorer", açıkta "Explorer".
        /// Başarılıysa true.
        /// </summary>
        public static bool SetScrollTheme(IntPtr hwnd, bool dark)
        {
            return SetWindowThemeSafe(hwnd, dark ? "DarkMode_Explorer" : "Explorer");
        }

        /// <summary>Açılır kutunun (ComboBox) kendi teması: koyuda "DarkMode_CFD", açıkta "CFD".</summary>
        public static bool SetComboTheme(IntPtr hwnd, bool dark)
        {
            return SetWindowThemeSafe(hwnd, dark ? "DarkMode_CFD" : "CFD");
        }

        private static bool SetWindowThemeSafe(IntPtr hwnd, string subAppName)
        {
            try
            {
                int hr = SetWindowTheme(hwnd, subAppName, null);
                if (hr != 0) { LastError = "SetWindowTheme başarısız (HRESULT 0x" + hr.ToString("X8") + ")."; return false; }
                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException || ex is DllNotFoundException)
            {
                LastError = "Bu Windows sürümü SetWindowTheme desteklemiyor.";
                return false;
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);
    }
}
