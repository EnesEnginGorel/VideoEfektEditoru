using System;
using System.Runtime.InteropServices;
using System.Threading;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>GPU yolunda bir adım başarısız oldu (yüzey/doku oluşmadı, okuma başarısız, shader GPU'da derlenmedi, bağlam kayıp). Çağıran CPU'ya düşer.</summary>
    public sealed class GpuException : Exception
    {
        public GpuException(string message) : base(message) { }
        public GpuException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>GPU nesnesine, onu yaratan iş parçacığı dışından erişildi. Programlama hatasıdır: CPU'ya düşüşle SAKLANMAZ, açıkça fırlar.</summary>
    public sealed class GpuThreadException : InvalidOperationException
    {
        public GpuThreadException(string message) : base(message) { }
    }

    /// <summary>
    /// GPU yüzey/doku kaynağı (Engine\Render\Gpu\GpuDevice uygular). Effects katmanı OpenGL'i bilmez; yalnız "hedef yarat" der.
    /// </summary>
    public interface IGpuTargets
    {
        /// <summary>false: bağlam kapatıldı ya da bir hata yüzünden bu oturumda GPU bırakıldı.</summary>
        bool IsUsable { get; }
        RenderTarget CreateTarget(int width, int height);
        /// <summary>Hata günlüğe yazılır ve cihaz kullanılamaz işaretlenir (oturumun geri kalanı CPU).</summary>
        void Fail(string reason, Exception cause);
    }

    /// <summary>
    /// Çizim hedefi: ya CPU belleğindeki bir SKBitmap (raster) ya da GPU'daki bir SKSurface. Efekt zinciri ve Compositor yalnız bunu bilir;
    /// "CPU mu GPU mu" farkı BURADA kalır: Snapshot / Draw / Clear / ReadBytes / WriteBytes. Böylece efekt ve karışım mantığı TEK kopyadır.
    ///
    /// GPU hedefi, onu yaratan iş parçacığına bağlıdır (GL bağlamı o iş parçacığında geçerlidir): başka iş parçacığından kullanım
    /// sessizce bozulmak yerine InvalidOperationException verir. CPU hedefinde bu denetim yok (eskisi gibi).
    /// </summary>
    public sealed class RenderTarget : IDisposable
    {
        private static int _gpuCreated;
        private static int _gpuLive;

        private readonly SKBitmap _bitmap;     // CPU
        private readonly bool _ownsBitmap;
        private SKSurface _surface;            // GPU
        private readonly GRContext _context;
        private readonly int _ownerThread;
        private readonly IGpuTargets _gpu;

        private RenderTarget(SKBitmap bitmap, bool owns)
        {
            _bitmap = bitmap;
            _ownsBitmap = owns;
            Width = bitmap.Width;
            Height = bitmap.Height;
        }

        private RenderTarget(IGpuTargets gpu, GRContext context, SKSurface surface, int width, int height)
        {
            _gpu = gpu;
            _context = context;
            _surface = surface;
            Width = width;
            Height = height;
            _ownerThread = Thread.CurrentThread.ManagedThreadId;
            Interlocked.Increment(ref _gpuCreated);
            Interlocked.Increment(ref _gpuLive);
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public bool IsGpu { get { return _surface != null || _gpu != null; } }

        /// <summary>Tanı: şimdiye kadar yaratılan / şu an yaşayan GPU yüzeyi sayısı (kare başına artmamalı).</summary>
        public static int GpuCreatedCount { get { return Volatile.Read(ref _gpuCreated); } }
        public static int GpuLiveCount { get { return Volatile.Read(ref _gpuLive); } }

        /// <summary>Yeni CPU hedefi (BGRA8888 Premul, kendi belleği).</summary>
        public static RenderTarget CreateCpu(int width, int height)
        {
            return new RenderTarget(new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul)), true);
        }

        /// <summary>Var olan bitmap'i sarar; bitmap'in sahibi DEĞİLDİR (Dispose bitmap'i bırakmaz).</summary>
        public static RenderTarget Wrap(SKBitmap bitmap)
        {
            if (bitmap == null) throw new ArgumentNullException("bitmap");
            return new RenderTarget(bitmap, false);
        }

        /// <summary>GPU hedefi: bağlamın GRContext'inde, çağıran iş parçacığına bağlı yüzey. Yüzey oluşmazsa GpuException.</summary>
        public static RenderTarget CreateGpu(IGpuTargets owner, GRContext context, int width, int height)
        {
            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            SKSurface surface = SKSurface.Create(context, false, info);
            if (surface == null) throw new GpuException("GPU yüzeyi oluşturulamadı (" + width + "x" + height + "): bellek ya da sürücü sınırı.");
            return new RenderTarget(owner, context, surface, width, height);
        }

        /// <summary>Aynı türde (CPU/GPU) yeni, boş hedef.</summary>
        public RenderTarget CreateSibling(int width, int height)
        {
            if (_gpu != null) return _gpu.CreateTarget(width, height);
            return CreateCpu(width, height);
        }

        /// <summary>CPU hedefinin bitmap'i (GPU hedefinde null).</summary>
        public SKBitmap Bitmap { get { return _bitmap; } }

        private void CheckThread()
        {
            if (_gpu != null && Thread.CurrentThread.ManagedThreadId != _ownerThread)
                throw new GpuThreadException("GPU yüzeyine yalnız onu yaratan iş parçacığından erişilir (iş parçacığı " + _ownerThread
                    + " yarattı, " + Thread.CurrentThread.ManagedThreadId + " kullanmaya çalıştı): GL bağlamı iş parçacığına bağlıdır.");
        }

        /// <summary>
        /// İçeriğin görüntüsü; çağıran dispose eder. CPU: bellek PAYLAŞILIR (kopya yok) → hedefe yeniden yazmadan ÖNCE dispose edilmeli.
        /// GPU: Skia kopya-yazma yapar (hedefe sonra yazılırsa görüntü eskisini korur).
        /// </summary>
        public SKImage Snapshot()
        {
            if (_surface != null)
            {
                CheckThread();
                SKImage image = _surface.Snapshot();
                if (image == null) throw new GpuException("GPU yüzeyinin görüntüsü alınamadı.");
                return image;
            }
            // Pixmap'i biz tutar ve biz bırakırız: FromPixels yalnız ham adresini kullanır, nesneyi canlı tutmaz.
            // (G89: önlem; 0xC0000374 / AccessViolation çökmesinin asıl nedeni ve düzeltmesi: RuntimeBuild.)
            using (SKPixmap pm = _bitmap.PeekPixels())
                return SKImage.FromPixels(pm);
        }

        /// <summary>Çizim kapsamı: using ile kullanılır. CPU'da yeni SKCanvas (dispose edilir), GPU'da yüzeyin tuvali (durumu geri sarılır).</summary>
        public CanvasScope Draw()
        {
            if (_surface != null)
            {
                CheckThread();
                return new CanvasScope(_surface.Canvas, false);
            }
            return new CanvasScope(new SKCanvas(_bitmap), true);
        }

        public void Clear(SKColor color)
        {
            if (_surface != null) { CheckThread(); _surface.Canvas.Clear(color); }
            else _bitmap.Erase(color);
        }

        /// <summary>Tüm içeriği BGRA8888 Premul bayt olarak dst'ye (en az Width*Height*4) yazar. GPU'da bu GPU→CPU indirmesidir.</summary>
        public void ReadBytes(byte[] dst)
        {
            int rowBytes = Width * 4;
            if (_surface != null)
            {
                CheckThread();
                var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                GCHandle h = GCHandle.Alloc(dst, GCHandleType.Pinned);
                try
                {
                    if (!_surface.ReadPixels(info, h.AddrOfPinnedObject(), rowBytes, 0, 0))
                        throw new GpuException("GPU yüzeyi okunamadı (ReadPixels başarısız).");
                }
                finally { h.Free(); }
                return;
            }
            IntPtr src = _bitmap.GetPixels();
            if (_bitmap.RowBytes == rowBytes) { Marshal.Copy(src, dst, 0, rowBytes * Height); return; }
            for (int y = 0; y < Height; y++) Marshal.Copy(src + y * _bitmap.RowBytes, dst, y * rowBytes, rowBytes);
        }

        /// <summary>Ham BGRA8888 Premul baytları hedefe yükler (GPU'da doku yüklemesi; yüzeyin dokusuna doğrudan yazar).</summary>
        public void WriteBytes(byte[] src)
        {
            int rowBytes = Width * 4;
            if (_surface != null)
            {
                CheckThread();
                var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                GCHandle h = GCHandle.Alloc(src, GCHandleType.Pinned);
                try
                {
                    using (var pm = new SKPixmap(info, h.AddrOfPinnedObject(), rowBytes))
                        UploadPixmap(pm);
                }
                finally { h.Free(); }
                return;
            }
            IntPtr dst = _bitmap.GetPixels();
            if (_bitmap.RowBytes == rowBytes) { Marshal.Copy(src, 0, dst, rowBytes * Height); return; }
            for (int y = 0; y < Height; y++) Marshal.Copy(src, y * rowBytes, dst + y * _bitmap.RowBytes, rowBytes);
        }

        /// <summary>Bir bitmap'in piksellerini hedefe yükler (aynı boyutta olmalı). CPU hedefinde bellek kopyası.</summary>
        public void WriteBitmap(SKBitmap source)
        {
            if (source.Width != Width || source.Height != Height)
                throw new ArgumentException("Boyut uyuşmuyor: " + source.Width + "x" + source.Height + " → " + Width + "x" + Height);
            if (_surface != null)
            {
                CheckThread();
                using (SKPixmap pm = source.PeekPixels())
                    UploadPixmap(pm);
                return;
            }
            using (var canvas = new SKCanvas(_bitmap))
            using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
            using (SKPixmap pm = source.PeekPixels())
            using (SKImage img = SKImage.FromPixels(pm))
                canvas.DrawImage(img, 0, 0, paint);
        }

        /// <summary>
        /// Pikselleri GPU dokusuna yükleyip yüzeye Src ile koyar. ToTextureImage yüklemeyi HEMEN yapar (bellek sonra serbest bırakılabilir);
        /// ham raster görüntüyü doğrudan çizmek yüklemeyi flush'a erteler ve sabitlenmiş belleğin ömrüne bağımlı olurdu.
        /// </summary>
        private void UploadPixmap(SKPixmap pm)
        {
            using (SKImage raster = SKImage.FromPixels(pm))
            using (SKImage tex = raster.ToTextureImage(_context))
            {
                if (tex == null) throw new GpuException("Kare GPU dokusuna yüklenemedi (ToTextureImage null).");
                using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
                    _surface.Canvas.DrawImage(tex, 0, 0, paint);
            }
        }

        /// <summary>GPU komutlarını bitirir (ölçüm ve indirme öncesi eşitleme için).</summary>
        public void Flush()
        {
            if (_surface != null) { CheckThread(); _surface.Flush(); }
        }

        public void Dispose()
        {
            if (_surface != null)
            {
                _surface.Dispose();
                _surface = null;
                Interlocked.Decrement(ref _gpuLive);
            }
            if (_bitmap != null && _ownsBitmap) _bitmap.Dispose();
        }

        /// <summary>Çizim kapsamı (using).</summary>
        public struct CanvasScope : IDisposable
        {
            private readonly bool _owns;
            private readonly int _saved;
            public readonly SKCanvas Canvas;

            internal CanvasScope(SKCanvas canvas, bool owns)
            {
                Canvas = canvas;
                _owns = owns;
                _saved = owns ? 0 : canvas.Save();
            }

            public void Dispose()
            {
                if (_owns) Canvas.Dispose();
                else Canvas.RestoreToCount(_saved);
            }
        }
    }
}
