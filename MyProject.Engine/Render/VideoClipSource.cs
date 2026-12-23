using System;
using System.Runtime.InteropServices;
using MyProject.Effects;
using MyProject.Video;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Bir video klibinin kare kaynağı: kendi FrameReader'ı, tek ham kare tamponu (yeniden kullanılır) ve onun Skia bitmap'i.
    /// Sıralı ilerlemede okuyucu kare kare sürülür; az ileri atlamada aradaki kareler okunup atılır, geri/çok ileri atlamada
    /// okuyucu -ss ile yeniden açılır. Kare numaraları KAYNAĞIN kare ızgarasındadır (belge fps'inde): k. kare = k·Den/Num sn.
    /// Yalnız render iş parçacığından kullanılır.
    /// </summary>
    internal sealed class VideoClipSource : IDisposable
    {
        // Bu kadar kareden fazla ileri atlamada okuyucu yeniden başlatılır (daha azında aradaki kareler çözülüp atlanır)
        private const int MaxSkipForward = 30;

        private readonly FrameRate _fps;
        private IFrameSource _reader;
        private byte[] _buf;
        private long _next;            // okuyucunun vereceği sıradaki kare
        private long _startFrame;      // okuyucunun açıldığı kare
        private long _eofFrame = -1;   // akış bu karede bitti (kaynakta bu kareden ötesi yok); -1 = bilinmiyor
        private long _bufFrame = -1;   // tampondaki (ve Bitmap'teki) kare

        public string Path { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public SKBitmap Bitmap { get; private set; }
        /// <summary>Bitmap'in CPU RenderTarget sarmalayıcısı (bellek paylaşılır).</summary>
        public RenderTarget Target { get; private set; }
        /// <summary>Bitmap'e her yeni kare yazıldığında artar (GPU'ya yalnız değişince yüklemek için).</summary>
        public long Version { get; private set; }
        /// <summary>GPU yolunda karenin yüklendiği doku ve onun yüklendiği Version (Compositor yönetir).</summary>
        internal RenderTarget GpuTarget;
        internal long GpuVersion = -1;
        /// <summary>Bu klibin okumasında görülen ilk hata (yoksa null).</summary>
        public EngineError Error { get; private set; }
        /// <summary>Okuma bittiğinde ffmpeg kod çözme hatası bildirdiyse (kareler tam) uyarı.</summary>
        public EngineError Warning { get; private set; }
        /// <summary>Son kullanıldığı kare sayacı (Compositor, kullanılmayan okuyucuları kapatmak için).</summary>
        public long LastUsed { get; set; }
        public bool HasReader { get { return _reader != null; } }
        public int Restarts { get; private set; }

        private readonly IMediaBackend _media;

        public VideoClipSource(FrameRate fps) : this(fps, null)
        {
        }

        /// <param name="media">Kare okuyucu altyapısı; null = MediaBackends.Default (ffmpeg).</param>
        public VideoClipSource(FrameRate fps, IMediaBackend media)
        {
            _fps = fps;
            _media = media ?? MediaBackends.Default;
        }

        /// <summary>Yol ya da okuma boyutu değiştiyse tamponları yeniden kurar (eski kare geçersiz olur).</summary>
        public void Configure(string path, int width, int height)
        {
            if (Path == path && Width == width && Height == height && Bitmap != null) return;
            CloseReader();
            Path = path;
            Width = width;
            Height = height;
            int bytes = width * height * 4;
            if (_buf == null || _buf.Length != bytes) _buf = new byte[bytes];
            ReleaseGpu();
            if (Target != null) { Target.Dispose(); Target = null; }
            if (Bitmap != null) Bitmap.Dispose();
            Bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            Target = RenderTarget.Wrap(Bitmap);
            Version++;
            _bufFrame = -1;
            _eofFrame = -1;
            Error = null;
            Warning = null;
        }

        /// <summary>
        /// k. kareyi Bitmap'e hazırlar. Kaynak k'dan önce bitmişse son kare tutulur (donma); hiç kare yoksa false.
        /// mediaDurationMs: kesik dosya denetimi için (G39): akış beklenenden erken biterse hata.
        /// </summary>
        public bool Advance(long k, long mediaDurationMs)
        {
            if (_bufFrame == k) return true;
            if (_eofFrame >= 0 && k >= _eofFrame && _bufFrame == _eofFrame - 1) return true;   // sonu geçtik: son kare donar

            if (_reader == null || k < _next || k - _next > MaxSkipForward) Open(k);
            if (_reader == null) return _bufFrame >= 0;

            bool read = false;
            while (_next <= k)
            {
                if (!_reader.ReadFrame(_buf))
                {
                    HandleEnd(k, mediaDurationMs);
                    break;
                }
                _bufFrame = _next;
                _next++;
                read = true;
            }
            if (read) CopyToBitmap();
            return _bufFrame >= 0;
        }

        private void Open(long k)
        {
            CloseReader();
            try
            {
                // Çalışma kopyası "bt709" etiketli: ffprobe çalıştırmadan başlar
                _reader = _media.OpenReader(Path, Width, Height, _fps,TimeMap.MsOfFrame(_fps, k) / 1000.0, "bt709");
            }
            catch (Exception ex)
            {
                _reader = null;
                if (Error == null)
                    Error = new EngineError(ErrorCodes.MediaDecodeFailed, Msg.T("engine.render.couldNotOpenTheVideo", "Video açılamadı: {0}", ex.Message), VideoMessages.ReadHint, "media");
                return;
            }
            _startFrame = k;
            _next = k;
            _eofFrame = -1;
            Restarts++;
        }

        private void HandleEnd(long wanted, long mediaDurationMs)
        {
            _eofFrame = _next;
            FrameReadOutcome outcome = _reader.Finish(Math.Max(0, TimeMap.FrameAtMs(_fps, mediaDurationMs) - _startFrame));
            CloseReader();
            // Süre yuvarlaması: son 3 karenin eksikliği hata sayılmaz (G39: kesik dosya, belgede yazan süreden çok daha kısa olur)
            bool truncated = _eofFrame < TimeMap.FrameAtMs(_fps, mediaDurationMs) - 3;
            if (outcome.Failed || outcome.HasDecodeErrors || truncated)
            {
                if (outcome.Failed || truncated)
                {
                    if (Error == null)
                        Error = new EngineError(ErrorCodes.MediaDecodeFailed, outcome.Failed || outcome.HasDecodeErrors
                                ? Msg.T("engine.render.couldNotReadTheFrameBecause", "Kare okunamadı (kare {0}): {1}", wanted, outcome.Describe())
                                : Msg.T("engine.render.couldNotReadTheFrameTruncated", "Kare okunamadı (kare {0}): ffmpeg bu anda kare vermedi; video dosyası belgede yazan süreden ({1} ms) kısa, kesik olabilir.", wanted, mediaDurationMs),
                            VideoMessages.ReadHint, "media");
                }
                else if (Warning == null)
                    Warning = new EngineError(ErrorCodes.MediaDecodeWarning, outcome.Describe(),
                        Msg.T("engine.export.watchTheOutputToCheckIt", "çıktıyı izleyip kontrol edin; bozuk görünüyorsa {0}", VideoMessages.ReadHint), "media");
            }
        }

        /// <summary>GPU'ya yüklenmiş kopyayı bırakır (CPU'ya düşüşte ya da boyut değişince).</summary>
        internal void ReleaseGpu()
        {
            if (GpuTarget != null) { GpuTarget.Dispose(); GpuTarget = null; }
            GpuVersion = -1;
        }

        private void CopyToBitmap()
        {
            Version++;
            int rowBytes = Width * 4;
            IntPtr dst = Bitmap.GetPixels();
            if (Bitmap.RowBytes == rowBytes)
            {
                Marshal.Copy(_buf, 0, dst, rowBytes * Height);
                return;
            }
            for (int y = 0; y < Height; y++)
                Marshal.Copy(_buf, y * rowBytes, dst + y * Bitmap.RowBytes, rowBytes);
        }

        /// <summary>Okuyucuyu kapatır (tampon ve son kare kalır: duraklatılmış önizlemede parametre değişince yeniden kod çözülmez).</summary>
        public void CloseReader()
        {
            IFrameSource r = _reader;
            _reader = null;
            if (r != null) { try { r.Dispose(); } catch (Exception) { } }
        }

        public void Dispose()
        {
            CloseReader();
            ReleaseGpu();
            if (Target != null) { Target.Dispose(); Target = null; }
            if (Bitmap != null) { Bitmap.Dispose(); Bitmap = null; }
            _buf = null;
        }
    }
}
