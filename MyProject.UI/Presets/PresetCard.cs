using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Engine.Render;
using MyProject.UI.Controls;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Presetlerim ekranındaki tek kart: üstte küçük resim, altında preset adı ve efekt adı.
    /// Fare üstüne gelince küçük resim ~1 sn'lik döngüde oynar (CapCut/Premiere efekt tarayıcısı gibi), çıkınca durağana döner.
    /// Kart iş mantığı ve render bilmez: kareleri (BGRA) form verir, kart yalnız çizer. Bitmap'lere UI iş parçacığında çevrilir.
    /// </summary>
    public class PresetCard : UserControl
    {
        private readonly Timer _timer = new Timer();
        private readonly ToolTip _tip = new ToolTip();

        private Bitmap _still;
        private string _error;
        private ThumbnailResult _loop;          // baytlar form önbelleğiyle paylaşılır (kopya yok)
        private List<Bitmap> _loopBitmaps;      // yalnız fare üstündeyken kurulur, çıkınca bırakılır
        private int _frameIndex;
        private bool _hover;
        private bool _selected;

        /// <summary>Fare üstüne gelindi ve döngü küçük resmi yok: form bunu isteyip SetLoop ile verir.</summary>
        public event EventHandler LoopNeeded;
        /// <summary>Tek tık (seç).</summary>
        public event EventHandler CardClicked;
        /// <summary>Çift tık (düzenle).</summary>
        public event EventHandler CardDoubleClicked;

        public PresetCard(int presetId, string presetName, string effectName)
        {
            PresetId = presetId;
            PresetName = presetName ?? string.Empty;
            EffectName = effectName ?? string.Empty;

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
            TabStop = true;
            Font = UiTheme.BodyFont;
            Size = new Size(UiTheme.ThumbWidth + 2 * UiTheme.Space2,
                UiTheme.Space2 + UiTheme.ThumbHeight + 2 * UiTheme.CardTextLineHeight + UiTheme.Space2);
            Margin = new Padding(UiTheme.SmallGap);
            _timer.Tick += (s, e) => AdvanceFrame();
        }

        public int PresetId { get; private set; }
        public string PresetName { get; private set; }
        public string EffectName { get; private set; }
        /// <summary>Form önbellek anahtarı (presetId + içerik özeti): gelen sonuç bu karta mı ait?</summary>
        public string CacheKey { get; set; }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); }
        }

        // ---------- test ve form için ----------

        public bool HasStill { get { return _still != null; } }
        public bool HasError { get { return _error != null; } }
        public string ErrorText { get { return _error; } }
        public bool HasLoop { get { return _loop != null && _loop.Frames != null && _loop.Frames.Count > 0; } }
        public bool IsAnimating { get { return _timer.Enabled; } }
        public int ShownFrameIndex { get { return _frameIndex; } }

        /// <summary>Fare üstüne gelmiş/çıkmış gibi davranır (testte gerçek fare yok).</summary>
        public void SimulateHover(bool on) { SetHover(on); }
        public void SimulateClick() { OnCardClicked(); }
        public void SimulateDoubleClick() { OnCardClicked(); var h = CardDoubleClicked; if (h != null) h(this, EventArgs.Empty); }

        // ---------- sonuçları alma ----------

        /// <summary>Durağan sonuç ya da hata. Sonuç Loop ise döngü sonucu olarak alınır.</summary>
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
                _tip.SetToolTip(this, null);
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

        /// <summary>Önbellekten atılan döngüyü bırakır (kart yine durağan kareyi gösterir).</summary>
        public void DropLoop()
        {
            StopAnimation();
            DisposeLoopBitmaps();
            _loop = null;
        }

        // ---------- fare ve klavye ----------

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); SetHover(true); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover(false); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            OnCardClicked();
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            var h = CardDoubleClicked;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Ok tuşları, Enter ve Delete kartın KeyDown olayına gelsin (form onları işler); yoksa diyalog gezintisi yutar.</summary>
        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Enter: case Keys.Delete:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        private void OnCardClicked()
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
                if (_error != null) return;
                if (HasLoop) StartAnimation();
                else
                {
                    var h = LoopNeeded;
                    if (h != null) h(this, EventArgs.Empty);
                }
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
            _frameIndex = 0;
            _timer.Interval = Math.Max(15, _loop.FrameIntervalMs);
            _timer.Start();
            Invalidate();
        }

        private void StopAnimation()
        {
            _timer.Stop();
            _frameIndex = 0;
        }

        private void AdvanceFrame()
        {
            if (_loopBitmaps == null || _loopBitmaps.Count == 0) { _timer.Stop(); return; }
            _frameIndex = (_frameIndex + 1) % _loopBitmaps.Count;
            Invalidate();
        }

        // ---------- çizim ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));          // köşelerin dışı ebeveyn rengi: "kare leke" kalmaz
            RoundRect.Smooth(g);

            // Yuvarlak kart gövdesi: seçili kartın VURGUSU kenarda (Accent, 2 px); zemin hep aynı, küçük resim okunsun
            var body = new RectangleF(0, 0, Width, Height);
            RoundRect.Fill(g, body, UiTheme.Radius, UiTheme.Surface);
            if (_selected) RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Accent, UiTheme.SelectedCardBorderWidth);
            else if (Focused) RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Accent, UiTheme.InputBorderWidth);
            else RoundRect.Stroke(g, body, UiTheme.Radius, UiTheme.Border, UiTheme.InputBorderWidth);

            var thumb = new Rectangle(UiTheme.Space2, UiTheme.Space2, UiTheme.ThumbWidth, UiTheme.ThumbHeight);
            Bitmap shown = null;
            if (IsShowingLoop()) shown = _loopBitmaps[_frameIndex % _loopBitmaps.Count];
            else shown = _still;

            if (shown != null)
            {
                // 1:1 (160x90 küçük resim ezilmez, ölçeklenmez); yalnız köşeler yuvarlanır
                ThumbBitmap.DrawRounded(g, shown, thumb, UiTheme.RadiusSmall);
            }
            else
            {
                RoundRect.Fill(g, thumb, UiTheme.RadiusSmall, UiTheme.PreviewBackground);
                string text = _error != null ? ShortError(_error) : "…";
                var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis;
                var inner = Rectangle.Inflate(thumb, -UiTheme.SmallGap, -UiTheme.SmallGap);
                TextRenderer.DrawText(g, text, UiTheme.BodyFont, inner, _error != null ? UiTheme.Danger : UiTheme.MutedText, flags);
            }

            int lineLeft = UiTheme.Space2;
            int lineWidth = UiTheme.ThumbWidth;
            var nameRect = new Rectangle(lineLeft, thumb.Bottom + UiTheme.SmallGap / 2, lineWidth, UiTheme.CardTextLineHeight);
            var effectRect = new Rectangle(lineLeft, nameRect.Bottom, lineWidth, UiTheme.CardTextLineHeight);
            var lineFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, PresetName, UiTheme.BoldFont, nameRect, UiTheme.Text, lineFlags);
            TextRenderer.DrawText(g, EffectName, UiTheme.BodyFont, effectRect, UiTheme.MutedText, lineFlags);
        }

        /// <summary>Küçük resim yerine kısa metin: hatanın ilk cümlesi (tamamı tooltip'te).</summary>
        private static string ShortError(string error)
        {
            int dot = error.IndexOf(". ", StringComparison.Ordinal);
            return dot > 0 ? error.Substring(0, dot + 1) : error;
        }

        private bool IsShowingLoop()
        {
            return _timer.Enabled && _loopBitmaps != null && _loopBitmaps.Count > 0;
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
                _timer.Stop();
                _timer.Dispose();
                _tip.Dispose();
                DisposeStill();
                DisposeLoopBitmaps();
                _loop = null;
            }
            base.Dispose(disposing);
        }
    }
}
