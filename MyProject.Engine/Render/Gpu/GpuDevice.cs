using System;
using System.Runtime.InteropServices;
using System.Threading;
using MyProject.Effects;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>Çizim arka ucu isteği. Kütüphanenin varsayılanı Cpu'dur (sandbox, vfxcli, MCP, küçük resim: belirlenimli, bayt aynı).</summary>
    public enum RenderBackend
    {
        /// <summary>Skia raster, tek iş parçacığı. Altın kareler ve kanonik çıktı bununla üretilir.</summary>
        Cpu,
        /// <summary>GPU iste; olmazsa ya da bir adımda başarısız olursa CPU'ya düşer (çökme/siyah kare yok).</summary>
        Gpu,
        /// <summary>Arayüzün seçimi: GPU varsa GPU, yoksa CPU. VFX_GPU=off ise CPU.</summary>
        Auto
    }

    /// <summary>
    /// Ekran dışı OpenGL bağlamı + Skia GRContext. Engine System.Windows.Forms'a ve OpenTK'ya BAŞVURMAZ (katman kuralı): gizli bir pencere
    /// ve wgl doğrudan P/Invoke ile açılır. SkiaSharp'ın GRGlInterface.Create()'i bağlam o anki iş parçacığında "current" iken
    /// opengl32/wglGetProcAddress ile işlevleri kendisi bulur.
    ///
    /// GL bağlamı İŞ PARÇACIĞINA bağlıdır: bağlamı oluşturan, MakeCurrent yapan, GPU'ya çizen ve Dispose eden AYNI iş parçacığıdır
    /// (PreviewPlayer'da "PreviewRender", dışa aktarmada dışa aktarma iş parçacığı). Başka iş parçacığından kullanım InvalidOperationException verir.
    ///
    /// Hata = düşüş: bağlam kurulamazsa TryCreate null döner (neden reason'da), çizim sırasında bir hata olursa Fail() çağrılır ve
    /// IsUsable false olur; çağıranlar (Renderer, Compositor) o kareyi CPU'da yeniden çizer ve oturumun geri kalanı CPU'da sürer.
    /// </summary>
    public sealed class GpuDevice : IDisposable, IGpuTargets
    {
        private readonly int _ownerThread;
        private IntPtr _hwnd, _hdc, _hglrc;
        private GRContext _context;
        private volatile bool _failed;
        private volatile bool _disposed;
        private string _failReason;

        public string Vendor { get; private set; }
        public string Renderer { get; private set; }
        public string Version { get; private set; }

        private GpuDevice(int ownerThread)
        {
            _ownerThread = ownerThread;
        }

        /// <summary>Ortam değişkeni: "off" = Auto yine de CPU; "fail" = bağlam kurarken bilerek hata (düşüş testi için).</summary>
        public const string EnvVar = "VFX_GPU";

        /// <summary>
        /// Çağıran iş parçacığında bağlam kurar. Başarısızsa null döner ve reason nedeni söyler (günlüğe de yazılmıştır).
        /// requested Cpu ise hiç denemez. VFX_GPU=off iken yalnız Auto CPU'da kalır (Gpu açıkça istenirse yine de dener).
        /// </summary>
        public static GpuDevice TryCreate(RenderBackend requested, out string reason)
        {
            reason = null;
            if (requested == RenderBackend.Cpu) { reason = "CPU seçildi"; return null; }
            string env = (Environment.GetEnvironmentVariable(EnvVar) ?? "").Trim().ToLowerInvariant();
            if (env == "off" && requested == RenderBackend.Auto)
            {
                reason = "VFX_GPU=off";
                RenderLog.Write(null, null, null, "CPU", reason);
                return null;
            }

            var dev = new GpuDevice(Thread.CurrentThread.ManagedThreadId);
            try
            {
                if (env == "fail") throw new GpuException("VFX_GPU=fail (test kancası: bağlam bilerek açılmadı)");
                dev.Create();
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                dev.Cleanup();
                RenderLog.Write(dev.Vendor, dev.Renderer, dev.Version, "CPU", "GPU yok: " + reason);
                return null;
            }
            RenderLog.Write(dev.Vendor, dev.Renderer, dev.Version, "GPU", null);
            return dev;
        }

        private void Create()
        {
            // 1x1 gizli pencere: yalnız bir cihaz bağlamı (DC) vermek için. "STATIC" sistem sınıfıdır; kendi pencere sınıfı/mesaj döngüsü gerekmez.
            _hwnd = NativeMethods.CreateWindowEx(0, "STATIC", "vfxgl", 0x80000000 /* WS_POPUP */, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero) throw new GpuException("Gizli GL penceresi açılamadı (hata " + Marshal.GetLastWin32Error() + ").");
            _hdc = NativeMethods.GetDC(_hwnd);
            if (_hdc == IntPtr.Zero) throw new GpuException("Gizli pencerenin cihaz bağlamı alınamadı.");

            var pfd = new NativeMethods.PIXELFORMATDESCRIPTOR
            {
                nSize = (ushort)Marshal.SizeOf(typeof(NativeMethods.PIXELFORMATDESCRIPTOR)),
                nVersion = 1,
                dwFlags = 0x00000004 /* DRAW_TO_WINDOW */ | 0x00000020 /* SUPPORT_OPENGL */,
                iPixelType = 0 /* RGBA */,
                cColorBits = 32,
                cAlphaBits = 8,
                cDepthBits = 24,
                cStencilBits = 8,
                iLayerType = 0
            };
            int format = NativeMethods.ChoosePixelFormat(_hdc, ref pfd);
            if (format == 0) throw new GpuException("Uygun piksel biçimi bulunamadı (ChoosePixelFormat).");
            if (!NativeMethods.SetPixelFormat(_hdc, format, ref pfd)) throw new GpuException("Piksel biçimi ayarlanamadı (SetPixelFormat).");

            _hglrc = NativeMethods.wglCreateContext(_hdc);
            if (_hglrc == IntPtr.Zero) throw new GpuException("OpenGL bağlamı oluşturulamadı (wglCreateContext; sürücü OpenGL sunmuyor olabilir).");
            if (!NativeMethods.wglMakeCurrent(_hdc, _hglrc)) throw new GpuException("OpenGL bağlamı etkinleştirilemedi (wglMakeCurrent).");

            Vendor = GlString(0x1F00);
            Renderer = GlString(0x1F01);
            Version = GlString(0x1F02);

            GRGlInterface iface = GRGlInterface.Create();
            if (iface == null) throw new GpuException("GRGlInterface oluşturulamadı (OpenGL işlevleri bulunamadı).");
            using (iface)
            {
                _context = GRContext.CreateGl(iface);
            }
            if (_context == null) throw new GpuException("GRContext oluşturulamadı (Skia bu sürücüyü kabul etmedi).");
        }

        private static string GlString(int name)
        {
            IntPtr p = NativeMethods.glGetString(name);
            return p == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(p);
        }

        public int OwnerThread { get { return _ownerThread; } }
        public GRContext Context { get { return _context; } }
        public bool IsFailed { get { return _failed; } }
        public string FailReason { get { return _failReason; } }

        public bool IsUsable { get { return !_failed && !_disposed && _context != null && !_context.IsAbandoned; } }

        /// <summary>"GPU: Intel(R) UHD Graphics" ya da "CPU (GPU düştü: …)". Arayüzde ve sonuçlarda gösterilir.</summary>
        public string Describe()
        {
            if (_disposed) return "CPU (GPU bağlamı kapatıldı)";
            if (_failed) return "CPU (GPU düştü: " + _failReason + ")";
            return "GPU: " + Renderer;
        }

        private void CheckThread()
        {
            if (Thread.CurrentThread.ManagedThreadId != _ownerThread)
                throw new GpuThreadException("GPU cihazına yalnız onu yaratan iş parçacığından erişilir (iş parçacığı " + _ownerThread
                    + " yarattı, " + Thread.CurrentThread.ManagedThreadId + " kullanmaya çalıştı): GL bağlamı iş parçacığına bağlıdır.");
        }

        public RenderTarget CreateTarget(int width, int height)
        {
            CheckThread();
            if (!IsUsable) throw new GpuException("GPU kullanılamıyor" + (_failed ? " (" + _failReason + ")" : " (bağlam kapatıldı)") + ".");
            return RenderTarget.CreateGpu(this, _context, width, height);
        }

        /// <summary>GPU'yu bırakır: günlüğe nedeni yazar; bundan sonra IsUsable false (çağıranlar CPU'ya döner).</summary>
        public void Fail(string reason, Exception cause)
        {
            if (_failed) return;
            _failed = true;
            _failReason = reason ?? (cause != null ? cause.Message : "bilinmeyen hata");
            RenderLog.Write(Vendor, Renderer, Version, "CPU", "GPU düştü: " + _failReason);
        }

        /// <summary>Bekleyen GPU işini bitirir (ölçüm ve indirme eşitlemesi).</summary>
        public void Flush()
        {
            CheckThread();
            if (IsUsable) _context.Flush(true, true);
        }

        /// <summary>Skia'nın GPU önbelleğini boşaltır (bellek testleri).</summary>
        public void PurgeResources()
        {
            CheckThread();
            if (IsUsable) _context.PurgeResources();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Cleanup();
        }

        private void Cleanup()
        {
            bool onOwner = Thread.CurrentThread.ManagedThreadId == _ownerThread;
            if (_context != null)
            {
                // Bağlam artık kullanılmayacak: önce "terk edildi" işaretle (Skia GL çağrısı yapmadan kaynakları bırakır; elde kalan doku/yüzeyler güvenle dispose edilir)
                try { _context.AbandonContext(false); } catch (Exception) { }
                try { _context.Dispose(); } catch (Exception) { }
                _context = null;
            }
            if (onOwner && _hglrc != IntPtr.Zero)
            {
                NativeMethods.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                NativeMethods.wglDeleteContext(_hglrc);
            }
            _hglrc = IntPtr.Zero;
            if (_hdc != IntPtr.Zero && _hwnd != IntPtr.Zero) NativeMethods.ReleaseDC(_hwnd, _hdc);
            _hdc = IntPtr.Zero;
            if (_hwnd != IntPtr.Zero) NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        private static class NativeMethods
        {
            [StructLayout(LayoutKind.Sequential)]
            internal struct PIXELFORMATDESCRIPTOR
            {
                public ushort nSize, nVersion;
                public uint dwFlags;
                public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift,
                    cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits, cStencilBits, cAuxBuffers, iLayerType, bReserved;
                public uint dwLayerMask, dwVisibleMask, dwDamageMask;
            }

            [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
            internal static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, uint style, int x, int y, int w, int h,
                IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
            [DllImport("user32.dll")] internal static extern bool DestroyWindow(IntPtr hwnd);
            [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr hwnd);
            [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
            [DllImport("gdi32.dll")] internal static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR pfd);
            [DllImport("gdi32.dll")] internal static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR pfd);
            [DllImport("opengl32.dll")] internal static extern IntPtr wglCreateContext(IntPtr hdc);
            [DllImport("opengl32.dll")] internal static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
            [DllImport("opengl32.dll")] internal static extern bool wglDeleteContext(IntPtr hglrc);
            [DllImport("opengl32.dll")] internal static extern IntPtr glGetString(int name);
        }
    }
}
