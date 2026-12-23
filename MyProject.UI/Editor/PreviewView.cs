using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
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
    ///
    /// Çizim yüzeyi: oynatıcı CPU'daysa SKControl (eskisi AYNEN). Oynatıcı GPU'daysa (ilk kare gelince anlaşılır) SKGLControl:
    /// gelen 480p kare dokuya yüklenir ve ekrana GPU'da ölçeklenerek çizilir (tam ekranda CPU ölçeklemesi pahalı olurdu).
    /// SKGLControl kurulamazsa ya da hata verirse SKControl'de kalınır.
    /// </summary>
    public class PreviewView : UserControl
    {
        private Control _surface;                 // o an gösterilen yüzey: SKControl ya da SKGLControl
        private readonly SKControl _cpuSurface = new SKControl();
        private SKGLControl _glSurface;
        private bool _glFailed;
        private PreviewPlayer _player;
        private byte[] _buffer;
        private SKBitmap _bitmap;
        private int _pending;
        private long _shownFrame = -1;
        private int _paintCount;
        private GizmoController _gizmo;   // G57-B: tuvalde tut-sürükle (yok = eski davranış: yalnız görüntü)
        // G64: önce/sonra perdesi. Kapalıyken bu alanların hiçbiri çizimi ya da fareyi etkilemez (önizleme eskisi gibi).
        private bool _compareVisible;
        private double _comparePos = 0.5;
        private bool _compareDrag;
        private byte[] _beforeBuffer;
        private SKBitmap _beforeBitmap;
        private bool _beforeValid;

        // G46: güvenli alan katmanı (yalnız önizleme; dışa aktarmaya girmez). null = kapalı: çizim eskisi gibi, bayt bayt aynı.
        private double[] _safeArea;   // x, y, genişlik, yükseklik (kare oranı, 0-1)

        /// <summary>Güvenli alan dikdörtgeni (x, y, w, h; hepsi 0-1, görüntüye oran). null = katman kapalı.</summary>
        public double[] SafeArea
        {
            get { return _safeArea; }
            set
            {
                if (value != null && value.Length != 4) throw new ArgumentException("SafeArea 4 sayı olmalı: x, y, genişlik, yükseklik.");
                if (value == null && _safeArea == null) return;   // kapalıyken her belge değişiminde yeniden çizdirme
                _safeArea = value == null ? null : (double[])value.Clone();
                if (!IsDisposed && _surface != null) _surface.Invalidate();
            }
        }

        /// <summary>
        /// Güvenli alan katmanı: alanın DIŞINDA kalan (arayüzün örteceği) bölgeler hafifçe karartılır, sınırı kesik çizgiyle gösterilir.
        /// Kesik çizgi koyu kenar + açık çizgi olarak iki kez çizilir: açık da koyu da görüntüde seçilsin.
        /// </summary>
        private void DrawSafeAreaOverlay(SKCanvas canvas, SKRect dest)
        {
            double[] r = _safeArea;
            float sx = dest.Left + (float)r[0] * dest.Width, sy = dest.Top + (float)r[1] * dest.Height;
            var safe = new SKRect(sx, sy, sx + (float)r[2] * dest.Width, sy + (float)r[3] * dest.Height);
            Color shade = UiTheme.WithOpacity(UiTheme.PreviewBackground, 0.45);
            Color line = UiTheme.GizmoHandleFill;
            Color edge = UiTheme.WithOpacity(UiTheme.PreviewBackground, 0.7);
            using (var p = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill, Color = new SKColor(shade.R, shade.G, shade.B, shade.A) })
            {
                // dört kenar bandı (üst, alt, sol, sağ); safe dikdörtgeni içeride kalır
                if (safe.Top > dest.Top) canvas.DrawRect(new SKRect(dest.Left, dest.Top, dest.Right, safe.Top), p);
                if (safe.Bottom < dest.Bottom) canvas.DrawRect(new SKRect(dest.Left, safe.Bottom, dest.Right, dest.Bottom), p);
                if (safe.Left > dest.Left) canvas.DrawRect(new SKRect(dest.Left, safe.Top, safe.Left, safe.Bottom), p);
                if (safe.Right < dest.Right) canvas.DrawRect(new SKRect(safe.Right, safe.Top, dest.Right, safe.Bottom), p);
            }
            float dash = UiTheme.Space2;
            using (var effect = SKPathEffect.CreateDash(new[] { dash, dash }, 0))
            using (var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, PathEffect = effect })
            {
                p.StrokeWidth = UiTheme.CompareLineWidth + 2;
                p.Color = new SKColor(edge.R, edge.G, edge.B, edge.A);
                canvas.DrawRect(safe, p);
                p.StrokeWidth = UiTheme.CompareLineWidth;
                p.Color = new SKColor(line.R, line.G, line.B, line.A);
                canvas.DrawRect(safe, p);
            }
        }

        public PreviewView()
        {
            _surface = _cpuSurface;
            _cpuSurface.Dock = DockStyle.Fill;
            _cpuSurface.PaintSurface += OnPaintSurface;
            _cpuSurface.DoubleClick += OnSurfaceDoubleClick;
            HookMouse(_cpuSurface);
            Controls.Add(_cpuSurface);
        }

        // ---------------------------------------------------------------- G57-B: tutamaklar ve seçme

        /// <summary>Tut-sürükle denetleyicisini bağlar (null = kaldırır). Fare olayları ona iletilir; değişince yeniden çizilir.</summary>
        public void AttachGizmo(GizmoController gizmo)
        {
            if (_gizmo != null) _gizmo.Changed -= OnGizmoChanged;
            _gizmo = gizmo;
            if (_gizmo != null) _gizmo.Changed += OnGizmoChanged;
        }

        public GizmoController Gizmo { get { return _gizmo; } }

        private void OnGizmoChanged(object s, EventArgs e)
        {
            if (!IsDisposed) _surface.Invalidate();
        }

        // ---------------------------------------------------------------- G64: önce/sonra perdesi

        /// <summary>
        /// Perde açık mı. Açıkken oynatıcıdan efektsiz kare de istenir; çizgiden SOLDA efektsiz, SAĞDA efektli kare görünür.
        /// Yalnız önizleme: dışa aktarma etkilenmez.
        /// </summary>
        public bool CompareVisible
        {
            get { return _compareVisible; }
            set
            {
                if (_compareVisible == value) return;
                _compareVisible = value;
                _compareDrag = false;
                _beforeValid = false;
                if (_player != null) _player.SetBeforeFrameEnabled(value);
                if (!IsDisposed) _surface.Invalidate();
            }
        }

        /// <summary>Çizginin konumu: görüntünün solundan sağına 0–1 (varsayılan 0,5).</summary>
        public double ComparePosition
        {
            get { return _comparePos; }
            set
            {
                double v = Math.Max(0.0, Math.Min(1.0, value));
                if (v == _comparePos) return;
                _comparePos = v;
                if (!IsDisposed) _surface.Invalidate();
                var h = ComparePositionChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public event EventHandler ComparePositionChanged;

        /// <summary>Efektsiz kare şu an çizilebiliyor mu (oynatma yavaşlayınca perde yalnız çizgi olarak kalır).</summary>
        public bool CompareHasBeforeFrame { get { return _beforeValid; } }

        /// <summary>Çizginin yüzey pikselindeki x'i (görüntü yoksa NaN). Test/tanı için.</summary>
        public float CompareLineX
        {
            get
            {
                RectangleF r = ImageRect;
                return r.Width < 2 ? float.NaN : r.Left + (float)_comparePos * r.Width;
            }
        }

        private bool OnCompareLine(Point p)
        {
            if (!_compareVisible || Borderless) return false;
            RectangleF r = ImageRect;
            if (r.Width < 2) return false;
            float x = r.Left + (float)_comparePos * r.Width;
            return Math.Abs(p.X - x) <= UiTheme.CompareGrabPx && p.Y >= r.Top && p.Y <= r.Bottom;
        }

        private void MoveCompareTo(Point p)
        {
            RectangleF r = ImageRect;
            if (r.Width < 2) return;
            ComparePosition = (p.X - r.Left) / r.Width;
        }

        /// <summary>Çizgi, tutamak ve "Önce"/"Sonra" etiketleri (görüntünün üstüne, köşe kırpmasının dışına).</summary>
        private void DrawCompareOverlay(SKCanvas canvas, SKRect dest)
        {
            float x = dest.Left + (float)_comparePos * dest.Width;
            Color line = UiTheme.GizmoHandleFill;
            Color shade = UiTheme.WithOpacity(UiTheme.PreviewBackground, 0.55);
            using (var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke })
            {
                p.StrokeWidth = UiTheme.CompareLineWidth + 2;
                p.Color = new SKColor(shade.R, shade.G, shade.B, shade.A);
                canvas.DrawLine(x, dest.Top, x, dest.Bottom, p);   // koyu kenar: açık görüntüde de seçilsin
                p.StrokeWidth = UiTheme.CompareLineWidth;
                p.Color = new SKColor(line.R, line.G, line.B, line.A);
                canvas.DrawLine(x, dest.Top, x, dest.Bottom, p);
            }
            float cy = (dest.Top + dest.Bottom) / 2f, rad = UiTheme.CompareHandleRadius;
            Color accent = UiTheme.Accent;
            using (var p = new SKPaint { IsAntialias = true })
            {
                p.Color = new SKColor(line.R, line.G, line.B, line.A);
                canvas.DrawCircle(x, cy, rad, p);
                p.Style = SKPaintStyle.Stroke;
                p.StrokeWidth = UiTheme.CompareLineWidth;
                p.Color = new SKColor(accent.R, accent.G, accent.B, accent.A);
                canvas.DrawCircle(x, cy, rad, p);
                // iki yöne bakan küçük üçgen: sağa-sola sürükle
                p.Style = SKPaintStyle.Fill;
                float a = rad * 0.4f;
                using (var path = new SKPath())
                {
                    path.MoveTo(x - 2, cy); path.LineTo(x - 2 - a, cy - a); path.LineTo(x - 2 - a, cy + a); path.Close();
                    path.MoveTo(x + 2, cy); path.LineTo(x + 2 + a, cy - a); path.LineTo(x + 2 + a, cy + a); path.Close();
                    canvas.DrawPath(path, p);
                }
            }
            DrawCompareLabel(canvas, UiText.T("editor.before"), dest, x, true);
            DrawCompareLabel(canvas, UiText.T("editor.after"), dest, x, false);
        }

        private static void DrawCompareLabel(SKCanvas canvas, string text, SKRect dest, float lineX, bool leftOfLine)
        {
            Color back = UiTheme.WithOpacity(UiTheme.PreviewBackground, 0.6);
            Color fore = UiTheme.GizmoHandleFill;
            using (var tf = SKTypeface.FromFamilyName(UiTheme.BodyFont.Name, SKFontStyle.Bold))
            using (var p = new SKPaint { IsAntialias = true, Typeface = tf, TextSize = UiTheme.BodyFont.SizeInPoints * 96f / 72f })
            {
                float tw = p.MeasureText(text), pad = UiTheme.CompareLabelPad;
                float w = tw + 2 * pad, h = p.TextSize + pad;
                float top = dest.Top + UiTheme.Space2;
                float left = leftOfLine ? lineX - UiTheme.Space2 - w : lineX + UiTheme.Space2;
                // sığmıyorsa (çizgi kenara yakın) etiketi çizme
                if (left < dest.Left + 2 || left + w > dest.Right - 2) return;
                using (var bp = new SKPaint { IsAntialias = true, Color = new SKColor(back.R, back.G, back.B, back.A) })
                    canvas.DrawRoundRect(new SKRect(left, top, left + w, top + h), UiTheme.RadiusSmall, UiTheme.RadiusSmall, bp);
                p.Color = new SKColor(fore.R, fore.G, fore.B, fore.A);
                canvas.DrawText(text, left + pad, top + h - pad * 0.75f, p);
            }
        }

        private void HookMouse(Control c)
        {
            c.MouseDown += OnSurfaceMouseDown;
            c.MouseMove += OnSurfaceMouseMove;
            c.MouseUp += OnSurfaceMouseUp;
        }

        /// <summary>Yüzey noktası → tuval pikseli ve (tuval piksel / görünüm piksel) oranı. Görüntü yoksa false.</summary>
        private bool ToCanvas(Point p, out PointD canvas, out double scale)
        {
            canvas = default(PointD);
            scale = 1;
            if (_bitmap == null || _gizmo == null) return false;
            RectangleF r = ImageRect;
            if (r.Width < 2) return false;
            CanvasData cd = _canvasProvider != null ? _canvasProvider() : null;
            if (cd == null) return false;
            scale = cd.Width / (double)r.Width;
            canvas = new PointD((p.X - r.Left) * scale, (p.Y - r.Top) * scale);
            return true;
        }

        private bool _leftDown;
        private Func<CanvasData> _canvasProvider;
        /// <summary>Belgenin tuval boyutunu veren işlev (EditorForm verir; Engine'i doğrudan tutmayız).</summary>
        public void SetCanvasProvider(Func<CanvasData> provider) { _canvasProvider = provider; }

        private static GizmoModifiers ModsNow()
        {
            Keys m = Control.ModifierKeys;
            GizmoModifiers r = GizmoModifiers.None;
            if ((m & Keys.Shift) != 0) r |= GizmoModifiers.Shift;
            if ((m & Keys.Alt) != 0) r |= GizmoModifiers.Alt;
            if ((m & Keys.Control) != 0) r |= GizmoModifiers.Ctrl;
            return r;
        }

        // ---------------------------------------------------------------- G63: damlalık (renk seçme kipi)

        private bool _eyedropper;
        private bool _eyedropperSwallowUp;

        /// <summary>
        /// Damlalık kipi (renk anahtarı için zemin rengi seçme). Açıkken imleç artıdır; önizlemede SOL tık gizmo'ya gitmez, tıklanan nokta
        /// <see cref="ColorPicked"/> olayıyla (x01, y01: görüntünün sol üstü 0,0; sağ altı 1,1) bildirilir ve kip kapanır. Kapalıyken önizleme eskisi AYNEN davranır.
        /// </summary>
        public bool EyedropperMode
        {
            get { return _eyedropper; }
            set
            {
                if (_eyedropper == value) return;
                _eyedropper = value;
                _eyedropperSwallowUp = false;
                if (!IsDisposed && _surface != null) _surface.Cursor = value ? Cursors.Cross : Cursors.Default;
                var h = EyedropperModeChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>Damlalık açıkken önizlemede tıklandı: (x01, y01) görüntüye oranla konum.</summary>
        public event Action<double, double> ColorPicked;
        /// <summary>Damlalık kipi açıldı ya da kapandı (renk seçildi, Esc, başka yerden kapatıldı).</summary>
        public event EventHandler EyedropperModeChanged;

        /// <summary>Damlalık açıksa kapatır (renk DEĞİŞMEZ) ve true döner; açık değilse false (Esc zinciri sürer).</summary>
        public bool CancelEyedropper()
        {
            if (!_eyedropper) return false;
            EyedropperMode = false;
            return true;
        }

        private void OnSurfaceMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.Clicks != 1) return;
            _surface.Focus();   // oklar (1 px kaydır) önizleme odaktayken çalışır
            if (_eyedropper)
            {
                // damlalık: tıklama yalnız renk seçer (tutamaklar/perde çizgisi çalışmaz)
                RectangleF ir = ImageRect;
                if (ir.Width < 2 || e.X < ir.Left || e.X > ir.Right || e.Y < ir.Top || e.Y > ir.Bottom) return;   // görüntü dışı: kip açık kalır
                double x01 = (e.X - ir.Left) / ir.Width, y01 = (e.Y - ir.Top) / ir.Height;
                _eyedropperSwallowUp = true;
                EyedropperMode = false;
                _eyedropperSwallowUp = true;   // kip kapanırken sıfırlanır; bırakma olayı gizmo'ya gitmesin
                var picked = ColorPicked;
                if (picked != null) picked(x01, y01);
                return;
            }
            if (OnCompareLine(e.Location))
            {
                // G64: perde çizgisi tutuldu: tuval tutamakları devre dışı, çizgi fareyi izler
                _compareDrag = true;
                ((Control)sender).Capture = true;
                MoveCompareTo(e.Location);
                return;
            }
            PointD canvas; double scale;
            if (!ToCanvas(e.Location, out canvas, out scale)) return;
            _leftDown = true;
            if (_gizmo.MouseDown(canvas, ModsNow(), scale)) ((Control)sender).Capture = true;
        }

        private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
        {
            if (_eyedropper) { ((Control)sender).Cursor = Cursors.Cross; return; }   // G63: damlalık imleci
            if (_compareDrag) { MoveCompareTo(e.Location); return; }
            if (OnCompareLine(e.Location)) { ((Control)sender).Cursor = Cursors.SizeWE; return; }
            PointD canvas; double scale;
            if (!ToCanvas(e.Location, out canvas, out scale)) return;
            GizmoCursor c = _gizmo.MouseMove(canvas, ModsNow(), scale, _leftDown);   // e.Button gerçek fare durumundan gelir; basılı bilgisini kendimiz tutarız
            ((Control)sender).Cursor = GizmoController.CursorOf(c);
        }

        private void OnSurfaceMouseUp(object sender, MouseEventArgs e)
        {
            if (_eyedropperSwallowUp) { _eyedropperSwallowUp = false; return; }   // G63: damlalık tıklamasının bırakması gizmo'ya gitmez
            if (_compareDrag)
            {
                _compareDrag = false;
                ((Control)sender).Capture = false;
                return;
            }
            _leftDown = false;
            if (_gizmo == null) return;
            _gizmo.MouseUp();
            ((Control)sender).Capture = false;
        }

        private void OnSurfaceDoubleClick(object s, EventArgs e)
        {
            var h = SurfaceDoubleClick;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Yüzey GPU (SKGLControl) mu? Test/tanı için.</summary>
        public bool IsGlSurface { get { return ReferenceEquals(_surface, _glSurface) && _glSurface != null; } }

        /// <summary>Son çizimin süresi (ms): yükleme + ölçekli çizim. Tanı/ölçüm için.</summary>
        public double LastPaintMs { get; private set; }

        private Point? _probe;
        /// <summary>Test kancası: GL yüzeyi PrintWindow/DrawToBitmap'te siyah çıkar; bir sonraki çizimde (x, y) pikseli GL'den geri okunur.</summary>
        public void RequestProbe(int x, int y) { _probe = new Point(x, y); _surface.Invalidate(); }
        /// <summary>RequestProbe'un sonucu (çizim olmadıysa null).</summary>
        public SKColor? ProbeResult { get; private set; }
        /// <summary>Önceki ProbeResult değerini siler.</summary>
        public void ClearProbe() { ProbeResult = null; }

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

            if (_player.IsGpu && !_glFailed && _glSurface == null) TrySwitchToGl();
            if (IsGlSurface) _bitmap.NotifyPixelsChanged();   // GPU doku önbelleği eski kareyi tutmasın

            // G64: perde açıksa aynı karenin efektsiz halini de al (başka kareye aitse ya da yoksa perde yalnız çizgi olarak kalır)
            _beforeValid = false;
            if (_compareVisible)
            {
                if (_beforeBuffer == null || _beforeBuffer.Length != bytes) _beforeBuffer = new byte[bytes];
                if (_beforeBitmap == null || _beforeBitmap.Width != w || _beforeBitmap.Height != h)
                {
                    if (_beforeBitmap != null) _beforeBitmap.Dispose();
                    _beforeBitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
                }
                long beforeFrame;
                if (_player.TryCopyLatestBeforeFrame(_beforeBuffer, out beforeFrame) && beforeFrame == frame)
                {
                    IntPtr bdst = _beforeBitmap.GetPixels();
                    if (_beforeBitmap.RowBytes == rowBytes) Marshal.Copy(_beforeBuffer, 0, bdst, bytes);
                    else
                        for (int y = 0; y < h; y++) Marshal.Copy(_beforeBuffer, y * rowBytes, bdst + y * _beforeBitmap.RowBytes, rowBytes);
                    if (IsGlSurface) _beforeBitmap.NotifyPixelsChanged();
                    _beforeValid = true;
                }
            }

            Interlocked.Exchange(ref _shownFrame, frame);
            _surface.Invalidate();
        }

        /// <summary>Oynatıcı GPU'da: yüzeyi SKGLControl ile değiştirir. Herhangi bir hata olursa SKControl'de kalır (bir daha denenmez).</summary>
        private void TrySwitchToGl()
        {
            SKGLControl gl = null;
            try
            {
                gl = new SKGLControl { Dock = DockStyle.Fill };
                gl.PaintSurface += OnPaintGlSurface;
                gl.DoubleClick += OnSurfaceDoubleClick;
                HookMouse(gl);
                SuspendLayout();
                Controls.Add(gl);
                Controls.Remove(_cpuSurface);
                ResumeLayout(true);
                _glSurface = gl;
                _surface = gl;
                _cpuSurface.Dispose();
            }
            catch (Exception)
            {
                _glFailed = true;
                if (gl != null)
                {
                    try { Controls.Remove(gl); gl.Dispose(); } catch (Exception) { }
                }
                _glSurface = null;
                if (!Controls.Contains(_cpuSurface) && !_cpuSurface.IsDisposed) Controls.Add(_cpuSurface);
                _surface = _cpuSurface;
            }
        }

        private void OnPaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            Interlocked.Increment(ref _paintCount);
            var sw = Stopwatch.StartNew();
            DrawContent(e.Surface.Canvas, e.Info.Width, e.Info.Height);
            LastPaintMs = sw.Elapsed.TotalMilliseconds;
        }

        private void OnPaintGlSurface(object sender, SKPaintGLSurfaceEventArgs e)
        {
            Interlocked.Increment(ref _paintCount);
            var sw = Stopwatch.StartNew();
            DrawContent(e.Surface.Canvas, e.BackendRenderTarget.Width, e.BackendRenderTarget.Height);
            Point? probe = _probe;
            if (probe.HasValue)
            {
                // GL'den geri oku: PrintWindow bu yüzeyi göremez, ekrana gerçekten çizilen pikseli böyle doğrularız
                _probe = null;
                var px = new byte[4];
                var info = new SKImageInfo(1, 1, SKColorType.Bgra8888, SKAlphaType.Premul);
                GCHandle h = GCHandle.Alloc(px, GCHandleType.Pinned);
                try
                {
                    ProbeResult = e.Surface.ReadPixels(info, h.AddrOfPinnedObject(), 4, probe.Value.X, probe.Value.Y)
                        ? (SKColor?)new SKColor(px[2], px[1], px[0], px[3]) : null;
                }
                finally { h.Free(); }
            }
            e.Surface.Canvas.Flush();
            LastPaintMs = sw.Elapsed.TotalMilliseconds;
        }

        private void DrawContent(SKCanvas canvas, int surfaceWidth, int surfaceHeight)
        {
            // Dış zemin panelin rengi; yuvarlak köşe ve siyah zemin TUVALİN kendisindedir (G98 Aşama 2): dikey projede iki yanda siyah şerit kalmaz.
            // Videonun kendi siyah bandı karenin içindedir, ona dokunulmaz.
            Color outer = RoundRect.ParentBack(this);
            canvas.Clear(new SKColor(outer.R, outer.G, outer.B, outer.A));

            SKRect area = Area(surfaceWidth, surfaceHeight);
            float radius = Borderless ? 0 : UiTheme.RadiusLarge;
            SKRect frame = _bitmap != null && !Borderless ? FitRect(area, _bitmap.Width, _bitmap.Height) : area;
            using (var rounded = new SKRoundRect(frame, radius, radius))
            {
                canvas.Save();
                canvas.ClipRoundRect(rounded, SKClipOperation.Intersect, true);
                Color bg = UiTheme.PreviewBackground;
                canvas.Clear(new SKColor(bg.R, bg.G, bg.B, bg.A));
                if (_bitmap != null)
                {
                    using (var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium })
                    {
                        SKRect dest = FitRect(area, _bitmap.Width, _bitmap.Height);
                        canvas.DrawBitmap(_bitmap, dest, paint);
                        if (_compareVisible && _beforeValid && _beforeBitmap != null)
                        {
                            // G64: çizginin solu efektsiz kare (aynı hedef dikdörtgen, yalnız kırpma farklı → pikseller birebir)
                            float cx = dest.Left + (float)_comparePos * dest.Width;
                            canvas.Save();
                            canvas.ClipRect(new SKRect(dest.Left, dest.Top, cx, dest.Bottom));
                            canvas.DrawBitmap(_beforeBitmap, dest, paint);
                            canvas.Restore();
                        }
                    }
                }
                canvas.Restore();
            }
            if (_safeArea != null && !Borderless && _bitmap != null) DrawSafeAreaOverlay(canvas, FitRect(area, _bitmap.Width, _bitmap.Height));   // G46
            if (_compareVisible && !Borderless && _bitmap != null) DrawCompareOverlay(canvas, FitRect(area, _bitmap.Width, _bitmap.Height));
            if (_gizmo != null && !Borderless && _bitmap != null) _gizmo.Draw(canvas, FitRect(area, _bitmap.Width, _bitmap.Height));   // G57-B: tutamaklar aynı PaintSurface'te (GL'de de görünür), köşe yuvarlatma kırpmasının dışında
        }

        /// <summary>Çizim alanı: editörde kenardan Space2 içeride, tam ekranda bütün yüzey.</summary>
        private SKRect Area(int width, int height)
        {
            float pad = Borderless ? 0 : UiTheme.Space2;
            return new SKRect(pad, pad, Math.Max(pad + 1, width - pad), Math.Max(pad + 1, height - pad));
        }

        /// <summary>Oranı koruyarak alana sığdır ve ortala: dikey video ortada, yanlar boş.</summary>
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
                if (_beforeBitmap != null) { _beforeBitmap.Dispose(); _beforeBitmap = null; }
                if (_glSurface != null && !_glSurface.IsDisposed) _glSurface.Dispose();
                if (!_cpuSurface.IsDisposed) _cpuSurface.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
