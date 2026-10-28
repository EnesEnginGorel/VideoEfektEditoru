using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Önizleme alanı: PreviewPlayer'ın son bitmiş karesini çizer, en-boy oranını koruyup ortalar, kalan alan UiTheme.PreviewBackground.
    /// İş mantığı yok. Kare başına yeni tampon/bitmap ayrılmaz; yalnız kare boyutu değişince bir kez.
    /// Borderless = tam ekran: kenar boşluğu ve yuvarlak köşe yok, bütün alan siyah zemin. Aynı oynatıcıya iki görünüm bağlanabilir
    /// (editör + tam ekran): ikisi de aynı FrameReady'yi dinler, ikinci oynatıcı açılmaz.
    /// </summary>
    public class PreviewView : UserControl
    {
        private readonly SKControl _surface = new SKControl();
        private PreviewPlayer _player;
        private byte[] _buffer;
        private SKBitmap _bitmap;
        private int _pending;
        private long _shownFrame = -1;
        private int _paintCount;

        public PreviewView()
        {
            _surface.Dock = DockStyle.Fill;
            _surface.PaintSurface += OnPaintSurface;
            _surface.DoubleClick += (s, e) => { var h = SurfaceDoubleClick; if (h != null) h(this, EventArgs.Empty); };
            Controls.Add(_surface);
        }

        /// <summary>Görüntüye çift tıklandı (editör: tam ekrana geç; tam ekran: çık).</summary>
        public event EventHandler SurfaceDoubleClick;

        /// <summary>Tam ekran çizimi: kenar boşluğu/yuvarlak köşe yok, zemin her yerde PreviewBackground.</summary>
        public bool Borderless { get; set; }

        /// <summary>Şu anki boyutta karenin çizileceği dikdörtgen (yüzey pikseli; kare yoksa boş). Test/tanı için.</summary>
        public RectangleF ImageRect
        {
            get
            {
                if (_bitmap == null) return RectangleF.Empty;
                SKRect r = FitRect(Area(_surface.Width, _surface.Height), _bitmap.Width, _bitmap.Height);
                return new RectangleF(r.Left, r.Top, r.Width, r.Height);
            }
        }

        /// <summary>Ekrana çizilmek üzere alınan en son karenin numarası (-1: hiç kare yok). Sandbox/tanı için.</summary>
        public long ShownFrame { get { return Interlocked.Read(ref _shownFrame); } }

        /// <summary>Kaç kez çizildiği (tanı).</summary>
        public int PaintCount { get { return _paintCount; } }

        /// <summary>Çizim yüzeyi (sandbox'ın DrawToBitmap bölgesini bulması için).</summary>
        public Control Surface { get { return _surface; } }

        public void Attach(PreviewPlayer player)
        {
            if (_player != null) _player.FrameReady -= OnFrameReady;
            _player = player;
            if (_player != null) _player.FrameReady += OnFrameReady;
            if (_player != null && IsHandleCreated) BeginInvoke(new Action(Pull));   // dururken açılan görünüm de son kareyi hemen göstersin
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_player != null) BeginInvoke(new Action(Pull));
        }

        // Render iş parçacığından çağrılır: UI'ya geçmeden önce olayları birleştirir (UI yetişemezse kareler birikmesin)
        private void OnFrameReady(object sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref _pending, 1) == 1) return;
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(Pull));
                else Interlocked.Exchange(ref _pending, 0);
            }
            catch (InvalidOperationException) { Interlocked.Exchange(ref _pending, 0); } // ObjectDisposedException dahil
        }

        private void Pull()
        {
            Interlocked.Exchange(ref _pending, 0);
            if (_player == null || IsDisposed) return;
            int w = _player.Width, h = _player.Height;
            if (w <= 0 || h <= 0) return;

            int bytes = w * h * 4;
            if (_buffer == null || _buffer.Length != bytes) _buffer = new byte[bytes];
            if (_bitmap == null || _bitmap.Width != w || _bitmap.Height != h)
            {
                if (_bitmap != null) _bitmap.Dispose();
                _bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            }

            long frame;
            if (!_player.TryCopyLatestFrame(_buffer, out frame)) return;

            int rowBytes = w * 4;
            IntPtr dst = _bitmap.GetPixels();
            if (_bitmap.RowBytes == rowBytes) Marshal.Copy(_buffer, 0, dst, bytes);
            else
                for (int y = 0; y < h; y++) Marshal.Copy(_buffer, y * rowBytes, dst + y * _bitmap.RowBytes, rowBytes);

            Interlocked.Exchange(ref _shownFrame, frame);
            _surface.Invalidate();
        }

        private void OnPaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            Interlocked.Increment(ref _paintCount);
            SKCanvas canvas = e.Surface.Canvas;
            // Dış zemin ebeveynin rengi; içinde RadiusLarge köşeli siyah önizleme alanı yüzer
            Color outer = RoundRect.ParentBack(this);
            canvas.Clear(new SKColor(outer.R, outer.G, outer.B, outer.A));

            SKRect area = Area(e.Info.Width, e.Info.Height);
            float radius = Borderless ? 0 : UiTheme.RadiusLarge;
            using (var rounded = new SKRoundRect(area, radius, radius))
            {
                canvas.Save();
                canvas.ClipRoundRect(rounded, SKClipOperation.Intersect, true);
                Color bg = UiTheme.PreviewBackground;
                canvas.Clear(new SKColor(bg.R, bg.G, bg.B, bg.A));
                if (_bitmap != null)
                {
                    using (var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium })
                        canvas.DrawBitmap(_bitmap, FitRect(area, _bitmap.Width, _bitmap.Height), paint);
                }
                canvas.Restore();
            }
        }

        /// <summary>Çizim alanı: editörde kenardan Space2 içeride, tam ekranda bütün yüzey.</summary>
        private SKRect Area(int width, int height)
        {
            float pad = Borderless ? 0 : UiTheme.Space2;
            return new SKRect(pad, pad, Math.Max(pad + 1, width - pad), Math.Max(pad + 1, height - pad));
        }

        /// <summary>Oranı koruyarak alana sığdır ve ortala (kalan zemin siyah): dikey video ortada, yanlar boş.</summary>
        private static SKRect FitRect(SKRect area, int imageWidth, int imageHeight)
        {
            float scale = Math.Min(area.Width / imageWidth, area.Height / imageHeight);
            float dw = imageWidth * scale, dh = imageHeight * scale;
            float left = area.Left + (area.Width - dw) / 2f, top = area.Top + (area.Height - dh) / 2f;
            return new SKRect(left, top, left + dw, top + dh);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_player != null) _player.FrameReady -= OnFrameReady;
                _player = null;
                if (_bitmap != null) { _bitmap.Dispose(); _bitmap = null; }
            }
            base.Dispose(disposing);
        }
    }
}
