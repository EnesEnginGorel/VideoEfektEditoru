using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Video;
using SkiaSharp;

namespace MyProject.UI.Editor
{
    /// <summary>Bir medyanın zaman çizgisi şeritleri: küçük resimler ve/veya dalga formu. Medya başına BİR kez, arka planda yüklenir.</summary>
    internal sealed class MediaStripEntry : IDisposable
    {
        public string Path;
        public string Kind;                 // MediaRef.VideoKind | AudioKind | ImageKind
        public List<Bitmap> Thumbs;         // video: aralıklı kareler; görüntü: tek küçük resim; ses: null
        public int ThumbIntervalMs;
        public Waveform Wave;               // video/ses; ses akışı yoksa Peaks boş
        public string Error;
        public bool Loading;
        public CancellationTokenSource Cts;
        public int Request;

        public void Dispose()
        {
            if (Cts != null) { Cts.Cancel(); Cts = null; }
            if (Thumbs != null) foreach (Bitmap b in Thumbs) b.Dispose();
            Thumbs = null;
            Wave = null;
        }
    }

    /// <summary>
    /// Zaman çizgisindeki bütün klipler için küçük resim şeridi + dalga formu önbelleği (anahtar: medya dosya yolu).
    /// İki video klibi aynı medyadansa şerit bir kez yüklenir. Yükleme ARKA PLANDA yapılır (ffmpeg / görüntü çözme), bitince UI iş
    /// parçacığına verilir: zaman çizgisi hiçbir zaman beklemez. OnPaint yalnız hazır Bitmap'leri çizer.
    /// </summary>
    internal sealed class ClipStripCache : IDisposable
    {
        public const int ThumbSourceHeightPx = 48;     // ffmpeg'e istenen küçük resim yüksekliği (MediaStrips önbellek adı buna göre)
        public const int ThumbIntervalMs = 500;        // 500 ms'de bir kare
        public const int WaveBucketsPerSecond = 100;   // saniyede 100 kovalık dalga formu

        private readonly Control _owner;
        private readonly Action _onChanged;
        private readonly Action<MediaStripEntry> _onLoaded;
        private readonly Dictionary<string, MediaStripEntry> _entries = new Dictionary<string, MediaStripEntry>(StringComparer.OrdinalIgnoreCase);
        private int _requestCounter;
        private bool _disposed;

        public ClipStripCache(Control owner, Action onChanged, Action<MediaStripEntry> onLoaded)
        {
            _owner = owner;
            _onChanged = onChanged;
            _onLoaded = onLoaded;
        }

        public bool AnyLoading
        {
            get
            {
                foreach (MediaStripEntry e in _entries.Values) if (e.Loading) return true;
                return false;
            }
        }

        public MediaStripEntry Find(string path)
        {
            MediaStripEntry e;
            return path != null && _entries.TryGetValue(path, out e) ? e : null;
        }

        /// <summary>
        /// Belgedeki medyalar için girdiyi hazırlar (yoksa arka planda yüklemeyi başlatır) ve belgede artık olmayanları atar.
        /// Tutamak yokken (BeginInvoke yapılamaz) çağrılırsa yeni yükleme BAŞLAMAZ; tutamak oluşunca yeniden çağrılır.
        /// </summary>
        public void Sync(ProjectDocument doc, int thumbHeight)
        {
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MediaRef m in doc.MediaPool) if (!string.IsNullOrEmpty(m.Path)) keep.Add(m.Path);
            var drop = new List<string>();
            foreach (string path in _entries.Keys) if (!keep.Contains(path)) drop.Add(path);
            foreach (string path in drop) { _entries[path].Dispose(); _entries.Remove(path); }

            if (!_owner.IsHandleCreated || _owner.IsDisposed) return;
            foreach (MediaRef m in doc.MediaPool)
            {
                if (string.IsNullOrEmpty(m.Path) || _entries.ContainsKey(m.Path)) continue;
                var entry = new MediaStripEntry { Path = m.Path, Kind = m.Kind };
                _entries[m.Path] = entry;
                if (!File.Exists(m.Path)) continue;   // dosya yok: şerit yok, hata da yok (video yok durumu)
                entry.Loading = true;
                entry.Cts = new CancellationTokenSource();
                entry.Request = ++_requestCounter;
                CancellationToken ct = entry.Cts.Token;
                string path = m.Path;
                string kind = m.Kind;
                bool tryWave = !(kind == MediaRef.VideoKind && m.HasAudio == false);
                int request = entry.Request;
                Task.Run(() => Load(path, kind, tryWave, thumbHeight, request, ct));
            }
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (MediaStripEntry e in _entries.Values) e.Dispose();
            _entries.Clear();
        }

        // ---------------------------------------------------------------- Arka plan

        /// <summary>ARKA PLAN iş parçacığı: sonucu UI'ya BeginInvoke ile verir; denetimin alanlarına dokunmaz.</summary>
        private void Load(string path, string kind, bool tryWave, int thumbHeight, int request, CancellationToken ct)
        {
            List<Bitmap> thumbs = null;
            int interval = 0;
            Waveform wave = null;
            string error = null;
            try
            {
                if (kind == MediaRef.ImageKind)
                {
                    thumbs = new List<Bitmap> { LoadImageThumb(path, thumbHeight) };
                }
                else
                {
                    if (kind == MediaRef.VideoKind)
                    {
                        ThumbnailStrip strip = MediaStrips.ExtractThumbnails(path, ThumbSourceHeightPx, ThumbIntervalMs, ct);
                        interval = strip.IntervalMs;
                        thumbs = new List<Bitmap>(strip.Frames.Count);
                        foreach (byte[] frame in strip.Frames) thumbs.Add(ToBitmap(frame, strip.Width, strip.Height, thumbHeight));
                    }
                    if (tryWave) wave = MediaStrips.ExtractWaveform(path, WaveBucketsPerSecond, ct);
                }
            }
            catch (OperationCanceledException) { DisposeAll(thumbs); return; }
            catch (Exception ex) { error = ex.Message; }
            if (ct.IsCancellationRequested) { DisposeAll(thumbs); return; }

            try
            {
                _owner.BeginInvoke(new Action(() => Loaded(path, request, thumbs, interval, wave, error)));
            }
            catch (InvalidOperationException) { DisposeAll(thumbs); }   // denetim kapandı (tutamak yok)
        }

        private void Loaded(string path, int request, List<Bitmap> thumbs, int interval, Waveform wave, string error)
        {
            MediaStripEntry e;
            // eski istek ya da girdi atılmış: yenisi kazanır
            if (_disposed || !_entries.TryGetValue(path, out e) || e.Request != request) { DisposeAll(thumbs); return; }
            e.Thumbs = thumbs;
            e.ThumbIntervalMs = interval;
            e.Wave = wave;
            e.Error = error;
            e.Loading = false;
            e.Cts = null;
            _onChanged();
            _onLoaded(e);
        }

        // ---------------------------------------------------------------- Görüntü / kare → Bitmap

        /// <summary>Görüntü dosyasını (png/jpg/webp/gif ilk kare/bmp) Skia ile çözer ve şerit yüksekliğine küçültür.</summary>
        private static Bitmap LoadImageThumb(string path, int targetHeight)
        {
            using (SKBitmap src = SKBitmap.Decode(path))
            {
                if (src == null || src.Width < 1 || src.Height < 1) throw new InvalidDataException(UiText.F("timeline.decodeFailed", path));
                int h = Math.Max(1, targetHeight);
                int w = Math.Max(1, (int)Math.Round((double)src.Width * h / src.Height));
                var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
                using (SKBitmap scaled = src.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)))
                {
                    if (scaled == null) throw new InvalidDataException(UiText.F("timeline.shrinkFailed", path));
                    var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    try
                    {
                        for (int y = 0; y < h; y++)
                            CopyRow(scaled.GetPixels() + y * scaled.RowBytes, data.Scan0 + y * data.Stride, w * 4);
                    }
                    finally { bmp.UnlockBits(data); }
                    return bmp;
                }
            }
        }

        private static void CopyRow(IntPtr from, IntPtr to, int bytes)
        {
            var buffer = new byte[bytes];
            Marshal.Copy(from, buffer, 0, bytes);
            Marshal.Copy(buffer, 0, to, bytes);
        }

        /// <summary>Ham BGRA kareyi BİR KEZ Bitmap'e çevirir ve iz yüksekliğine ölçekler (çizimde ölçekleme yok, hızlı DrawImage).</summary>
        internal static Bitmap ToBitmap(byte[] bgra, int width, int height, int targetHeight)
        {
            using (var raw = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
            {
                // BGRA bellek düzeni GDI+'nın 32 bpp düzeniyle aynı; alfa 255 olduğundan önçarpımlı = düz
                BitmapData data = raw.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(bgra, y * width * 4, data.Scan0 + y * data.Stride, width * 4);
                }
                finally { raw.UnlockBits(data); }

                int h = Math.Max(1, targetHeight);
                int w = Math.Max(1, (int)Math.Round((double)width * h / height));
                var scaled = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(scaled))
                using (var attrs = new ImageAttributes())
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    attrs.SetWrapMode(WrapMode.TileFlipXY);   // kenarda yarı saydam çizgi kalmasın
                    g.DrawImage(raw, new Rectangle(0, 0, w, h), 0, 0, width, height, GraphicsUnit.Pixel, attrs);
                }
                return scaled;
            }
        }

        private static void DisposeAll(List<Bitmap> bitmaps)
        {
            if (bitmaps == null) return;
            foreach (Bitmap b in bitmaps) b.Dispose();
        }
    }
}
