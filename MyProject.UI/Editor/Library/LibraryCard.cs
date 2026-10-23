using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>Paket kartındaki mini zaman şeridinin bir çubuğu: paket başından gecikme + süre + kategori rengi.</summary>
    public sealed class PackStripItem
    {
        public int OffsetMs;
        public int DurationMs;
        public Color Color;
    }

    /// <summary>
    /// Kütüphane paneli kartı. İki biçim: (1) efekt/preset kartı = 16:9 küçük resim + altında ad, sol üstte kategori noktası;
    /// fare üstüne gelince küçük resim ~1 sn'lik döngüde oynar (G14 PresetCard gibi). (2) paket kartı = ad + "3 öğe · 0.59 sn" + mini zaman şeridi.
    /// Kart iş mantığı ve render bilmez: kareleri (BGRA) LibraryPanel verir, kart yalnız çizer. Bitmap'lere UI iş parçacığında çevrilir.
    /// Sürükleme: sol tuşla eşik kadar çekince Data (TimelineDropData) ile DoDragDrop başlar; çift tık = CardActivated.
    /// </summary>
    public sealed class LibraryCard : Control, IThemeAware
    {
        private readonly ToolTip _tip = new ToolTip();
        private Timer _timer;

        private Bitmap _still;
        private string _error;
        private ThumbnailResult _loop;          // baytlar paneldeki sonuçla paylaşılır (kopya yok)
        private List<Bitmap> _loopBitmaps;      // yalnız fare üstündeyken kurulur, çıkınca bırakılır
        private int _frameIndex;
        private bool _hover;
        private bool _selected;
        private bool _pressed;
        private Point _downPoint;

        /// <summary>Fare üstüne gelindi ve döngü küçük resmi yok: panel bunu isteyip ApplyResult(Loop) ile verir.</summary>
        public event EventHandler LoopNeeded;
        public event EventHandler CardClicked;
        public event EventHandler CardActivated;
        /// <summary>Sağ tık: değer ekran koordinatı.</summary>
        public event EventHandler<Point> ContextRequested;

        public LibraryCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
        }

        /// <summary>Panel önbellek anahtarı: "efektler|shake", "presetler|3".</summary>
        public string Key { get; set; }
        /// <summary>İçerik imzası (ad + değerler + efekt kodu özeti): değişmediyse yeniden yüklemede kart ve küçük resmi korunur.</summary>
        public string Signature { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Tip { get; set; }
        public Color CategoryColor { get; set; }
        public TimelineDropData Data { get; set; }
        /// <summary>Paket kartı mı (küçük resim yok, mini zaman şeridi var)?</summary>
        public bool IsPack { get; set; }
        public IList<PackStripItem> StripItems { get; set; }

        /// <summary>Küçük resmin en son hangi kaynak sürümü ve boyutla istendiği (panelin "yeniden iste" denetimi için).</summary>
        public int RequestedVersion { get; set; }
        public Size RequestedSize { get; set; }

        public void ApplyTheme() { Invalidate(); }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); }
        }

        // ---------- test ve panel için ----------

        public bool HasStill { get { return _still != null; } }
        public bool HasError { get { return _error != null; } }
        public string ErrorText { get { return _error; } }
        public bool HasLoop { get { return _loop != null && _loop.Frames != null && _loop.Frames.Count > 0; } }
        public bool IsAnimating { get { return _timer != null && _timer.Enabled; } }
        public int ShownFrameIndex { get { return _frameIndex; } }

        /// <summary>Küçük resim dikdörtgeni (kart içinde, 16:9).</summary>
        public Rectangle ThumbRect
        {
            get
            {
                int pad = UiTheme.Space1;
                int w = Math.Max(1, Width - 2 * pad);
                return new Rectangle(pad, pad, w, Math.Max(1, w * 9 / 16));
            }
        }

        /// <summary>Verilen kart genişliği için kart yüksekliği (panel yerleşimi kullanır).</summary>
        public static int HeightFor(int cardWidth, bool isPack)
        {
            int pad = UiTheme.Space1;
            if (isPack) return UiTheme.Space3 * 2 + UiTheme.CardTextLineHeight * 2 + UiTheme.Space2 + UiTheme.MiniStripHeight;
            int thumbH = Math.Max(1, (cardWidth - 2 * pad) * 9 / 16);
            return pad + thumbH + UiTheme.Space1 + UiTheme.CardTextLineHeight + pad;
        }

        /// <summary>Fare üstüne gelmiş/çıkmış gibi davranır (testte gerçek fare yok).</summary>
        public void SimulateHover(bool on) { SetHover(on); }
        public void SimulateClick() { RaiseClicked(); }
        public void SimulateActivate() { RaiseClicked(); var h = CardActivated; if (h != null) h(this, EventArgs.Empty); }

        // ---------- sonuçları alma ----------

        public void ApplyResult(ThumbnailResult r)
        {
            if (r == null) return;
            if (r.Error != null)
            {
                if (r.Loop) return;   // döngü hatası durağan küçük resmi bozmaz
                DisposeStill();
                _error = r.Error;
                _tip.SetToolTip(this, r.Error);
                Invalidate();
                return;
            }
            if (r.Frames == null || r.Frames.Count == 0) return;
            if (r.Loop) SetLoop(r);
            else
            {
                DisposeStill();
                _error = null;
                _tip.SetToolTip(this, Tip);
                _still = ThumbBitmap.FromBgra(r.Frames[0], r.Width, r.Height);
                Invalidate();
            }
        }

        /// <summary>Döngü karelerini verir; fare hâlâ üstündeyse hemen oynamaya başlar.</summary>
        public void SetLoop(ThumbnailResult loop)
        {
            DisposeLoopBitmaps();
            _loop = loop;
            if (_hover) StartAnimation();
        }

        /// <summary>Eski döngüyü bırakır (kaynak değişti): kart yine durağan kareyi gösterir, sonraki üstüne gelişte yenisi istenir.</summary>
        public void DropLoop()
        {
            StopAnimation();
            DisposeLoopBitmaps();
            _loop = null;
            if (_hover && !IsPack) { var h = LoopNeeded; if (h != null) h(this, EventArgs.Empty); }
        }

        public void SetTip(string text)
        {
            Tip = text;
            if (_error == null) _tip.SetToolTip(this, text);
        }

        // ---------- fare ve klavye ----------

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); SetHover(true); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover(false); _pressed = false; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left) { _pressed = true; _downPoint = e.Location; RaiseClicked(); }
            else if (e.Button == MouseButtons.Right)
            {
                RaiseClicked();
                var h = ContextRequested;
                if (h != null) h(this, PointToScreen(e.Location));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_pressed || (e.Button & MouseButtons.Left) == 0 || Data == null) return;
            Size drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - _downPoint.X) < drag.Width && Math.Abs(e.Y - _downPoint.Y) < drag.Height) return;
            _pressed = false;   // bir basışta tek sürükleme
            var data = new DataObject();
            data.SetData(typeof(TimelineDropData), Data);
            DoDragDrop(data, DragDropEffects.Copy);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            var h = CardActivated;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return (keyData & Keys.KeyCode) == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter) { var h = CardActivated; if (h != null) h(this, EventArgs.Empty); e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        private void RaiseClicked()
        {
            var h = CardClicked;
            if (h != null) h(this, EventArgs.Empty);
        }

        // ---------- hareket ----------

        private void SetHover(bool on)
        {
            if (_hover == on) return;
            _hover = on;
            if (on)
            {
                if (!IsPack && _error == null)
                {
                    if (HasLoop) StartAnimation();
                    else { var h = LoopNeeded; if (h != null) h(this, EventArgs.Empty); }
                }
                Invalidate();
            }
            else
            {
                StopAnimation();
                DisposeLoopBitmaps();   // çıkınca bırak: kartlar yalnız durağan kareyi tutar
                Invalidate();
            }
        }

        private void StartAnimation()
        {
            if (!HasLoop) return;
            if (_loopBitmaps == null)
            {
                _loopBitmaps = new List<Bitmap>(_loop.Frames.Count);
                foreach (byte[] f in _loop.Frames) _loopBitmaps.Add(ThumbBitmap.FromBgra(f, _loop.Width, _loop.Height));
            }
            if (_timer == null)
            {
                _timer = new Timer();
                _timer.Tick += (s, e) => AdvanceFrame();
            }
            _frameIndex = 0;
            _timer.Interval = Math.Max(15, _loop.FrameIntervalMs > 0 ? _loop.FrameIntervalMs : UiTheme.LoopHoverFrameMs);
            _timer.Start();
            Invalidate();
        }

        private void StopAnimation()
        {
            if (_timer != null) _timer.Stop();
            _frameIndex = 0;
        }

        private void AdvanceFrame()
        {
            if (_loopBitmaps == null || _loopBitmaps.Count == 0) { _timer.Stop(); return; }
            _frameIndex = (_frameIndex + 1) % _loopBitmaps.Count;
            Invalidate(ThumbRect);
        }

        // ---------- çizim ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);

            var card = new RectangleF(0, 0, Width, Height);
            Color back = _hover ? UiTheme.SurfaceHover : UiTheme.SurfaceRaised;
            RoundRect.Fill(g, card, UiTheme.Radius, back);
            if (_selected) RoundRect.Stroke(g, card, UiTheme.Radius, UiTheme.Accent, UiTheme.SelectedCardBorderWidth);
            else RoundRect.Stroke(g, card, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);

            if (IsPack) PaintPack(g);
            else PaintEffect(g);

            if (Focused && ShowFocusCues) RoundRect.Stroke(g, RoundRect.Inset(card, UiTheme.SelectedCardBorderWidth), UiTheme.Radius, UiTheme.Accent, UiTheme.InputBorderWidth);
        }

        private void PaintEffect(Graphics g)
        {
            Rectangle thumb = ThumbRect;
            Bitmap shown = IsShowingLoop() ? _loopBitmaps[_frameIndex % _loopBitmaps.Count] : _still;
            using (GraphicsPath path = RoundRect.Path(thumb, UiTheme.RadiusSmall))
            {
                if (shown != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    using (var brush = new TextureBrush(shown))
                    {
                        brush.WrapMode = WrapMode.Clamp;
                        brush.TranslateTransform(thumb.X, thumb.Y);
                        brush.ScaleTransform((float)thumb.Width / shown.Width, (float)thumb.Height / shown.Height);
                        g.FillPath(brush, path);
                    }
                }
                else
                {
                    using (var b = new SolidBrush(UiTheme.InputBackground)) g.FillPath(b, path);
                    string text = _error != null ? ShortError(_error) : "…";
                    var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                    TextRenderer.DrawText(g, text, UiTheme.CaptionFont, Rectangle.Inflate(thumb, -UiTheme.Space1, -UiTheme.Space1),
                        _error != null ? UiTheme.Danger : UiTheme.MutedText, flags);
                }
            }

            // Sol üstte kategori noktası (halkası kart zemin rengi: videonun üstünde de seçilsin)
            int dot = UiTheme.CategoryDotSize;
            var dotRect = new RectangleF(thumb.X + UiTheme.Space1, thumb.Y + UiTheme.Space1, dot, dot);
            using (var ring = new SolidBrush(UiTheme.SurfaceRaised)) g.FillEllipse(ring, RectangleF.Inflate(dotRect, 1.5f, 1.5f));
            using (var fill = new SolidBrush(CategoryColor)) g.FillEllipse(fill, dotRect);

            var nameRect = new Rectangle(UiTheme.Space1 * 2, thumb.Bottom + UiTheme.Space1, Width - 4 * UiTheme.Space1, UiTheme.CardTextLineHeight);
            TextRenderer.DrawText(g, Title ?? string.Empty, UiTheme.BoldFont, nameRect, UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private void PaintPack(Graphics g)
        {
            int left = UiTheme.Space3, width = Width - 2 * UiTheme.Space3;
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            var nameRect = new Rectangle(left, UiTheme.Space3, width, UiTheme.CardTextLineHeight);
            var infoRect = new Rectangle(left, nameRect.Bottom, width, UiTheme.CardTextLineHeight);
            TextRenderer.DrawText(g, Title ?? string.Empty, UiTheme.BoldFont, nameRect, UiTheme.Text, flags);
            TextRenderer.DrawText(g, Subtitle ?? string.Empty, UiTheme.BodyFont, infoRect, UiTheme.MutedText, flags);

            if (StripItems == null || StripItems.Count == 0) return;
            var strip = new RectangleF(left, infoRect.Bottom + UiTheme.Space2, width, UiTheme.MiniStripHeight);
            RoundRect.Fill(g, strip, UiTheme.RadiusSmall / 2f, UiTheme.InputBackground);

            int total = 1;
            foreach (PackStripItem it in StripItems) total = Math.Max(total, it.OffsetMs + Math.Max(1, it.DurationMs));
            int lanes = Math.Min(StripItems.Count, 3);
            float laneH = strip.Height / lanes;
            for (int i = 0; i < StripItems.Count; i++)
            {
                PackStripItem it = StripItems[i];
                float x = strip.X + strip.Width * it.OffsetMs / total;
                float w = Math.Max(UiTheme.SmallGap, strip.Width * Math.Max(1, it.DurationMs) / total);
                if (x + w > strip.Right) w = strip.Right - x;
                var bar = new RectangleF(x, strip.Y + (i % lanes) * laneH + 1, Math.Max(1f, w), Math.Max(1f, laneH - 2));
                RoundRect.Fill(g, bar, Math.Min(UiTheme.RadiusSmall / 2f, bar.Height / 2f), it.Color);
            }
        }

        /// <summary>Küçük resim yerine kısa metin: hatanın ilk cümlesi (tamamı tooltip'te).</summary>
        private static string ShortError(string error)
        {
            int dot = error.IndexOf(". ", StringComparison.Ordinal);
            return dot > 0 ? error.Substring(0, dot + 1) : error;
        }

        private bool IsShowingLoop()
        {
            return _timer != null && _timer.Enabled && _loopBitmaps != null && _loopBitmaps.Count > 0;
        }

        // ---------- temizlik ----------

        private void DisposeStill()
        {
            if (_still != null) { _still.Dispose(); _still = null; }
        }

        private void DisposeLoopBitmaps()
        {
            if (_loopBitmaps == null) return;
            foreach (Bitmap b in _loopBitmaps) b.Dispose();
            _loopBitmaps = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); }
                _tip.Dispose();
                DisposeStill();
                DisposeLoopBitmaps();
                _loop = null;
            }
            base.Dispose(disposing);
        }
    }
}
