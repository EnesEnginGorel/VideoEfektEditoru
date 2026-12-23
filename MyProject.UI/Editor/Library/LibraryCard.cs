using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MyProject.Engine.Render;
using MyProject.UI.Combos;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Kütüphane paneli kartı: 16:9 küçük resim + altında ad, sol üstte kategori noktası; fare üstüne gelince küçük resim döngüde oynar.
    /// Kombo kartı (IsPack, G89) aynı dildedir: durağan kare kombonun en güçlü anı, döngü kombonun tamamı (en çok 3 sn), adın altında içindekiler çipleri.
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
        private bool _favorite;
        private bool _overStar;
        private bool _starPressed;              // bu basış yıldızdaydı: çift tık öğeyi EKLEMESİN

        /// <summary>G81: yıldıza tıklandı ya da Shift+F: panel favoriyi değiştirir.</summary>
        public event EventHandler FavoriteToggled;

        /// <summary>Fare üstüne gelindi ve döngü küçük resmi yok: panel bunu isteyip ApplyResult(Loop) ile verir.</summary>
        public event EventHandler LoopNeeded;
        /// <summary>G89: fare kombo kartından çıktı; çizilmekte olan döngüye gerek kalmadı.</summary>
        public event EventHandler LoopAbandoned;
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
        /// <summary>Kombo kartı mı (adın altında içindekiler çipleri var)?</summary>
        public bool IsPack { get; set; }
        /// <summary>G89: kombonun içindekiler (kartta en çok 3 çip, fazlası "+n").</summary>
        public IList<ComboChip> Chips { get; set; }
        /// <summary>G89: ad satırının sağında "…" düğmesi (Kütüphanem › Kombolar); tıklayınca sağ tık menüsü açılır.</summary>
        public bool HasMenu { get; set; }
        private bool _overMenu;

        public Rectangle MenuRect
        {
            get
            {
                int side = UiTheme.IconButtonSmallSize;
                return new Rectangle(ThumbRect.Right - side, ThumbRect.Bottom + UiTheme.Space1, side, side);
            }
        }

        /// <summary>Son çizimde tam görünen çip sayısı (test).</summary>
        public int ShownChipCount { get; private set; }

        /// <summary>Küçük resmin en son hangi kaynak sürümü ve boyutla istendiği (panelin "yeniden iste" denetimi için).</summary>
        public int RequestedVersion { get; set; }
        public Size RequestedSize { get; set; }

        public void ApplyTheme() { Invalidate(); }

        /// <summary>G81: kartta ★ var mı (efekt, preset ve geçiş kartları; G89'dan beri kombo kartları).</summary>
        public bool CanFavorite { get; set; }

        public bool Favorite
        {
            get { return _favorite; }
            set { if (_favorite == value) return; _favorite = value; if (_overStar) ShowTip(); Invalidate(); }
        }

        /// <summary>Yıldız: küçük resmin sağ üst köşesinde, en az 24 px'lik kare.</summary>
        public Rectangle StarRect
        {
            get
            {
                Rectangle thumb = ThumbRect;
                int side = UiTheme.IconButtonSmallSize;
                return new Rectangle(thumb.Right - side - UiTheme.Space1 / 2, thumb.Y + UiTheme.Space1 / 2, side, side);
            }
        }

        /// <summary>Yıldız şu an çiziliyor ve tıklanabilir mi: favoriyse hep; değilse fare ya da odak kartın üstündeyken.</summary>
        public bool StarVisible { get { return CanFavorite && (_favorite || _hover || (Focused && ShowFocusCues)); } }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); }
        }

        // ---------- test ve panel için ----------

        public bool HasStill { get { return _still != null; } }
        /// <summary>Durağan resim (kartın; bırakılmaz).</summary>
        internal Bitmap Still { get { return _still; } }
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
            int thumbH = Math.Max(1, (cardWidth - 2 * pad) * 9 / 16);
            return pad + thumbH + UiTheme.Space1 + UiTheme.CardTextLineHeight + pad + (isPack ? ComboChips.ChipHeight + UiTheme.Space1 * 2 : 0);
        }

        private const TextFormatFlags TwoLines = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        /// <summary>Ad bu kart genişliğinde tek satıra sığmıyor mu? Dar panelde kart bir satır uzar, ad kesilmez.</summary>
        public bool NeedsTwoLines(int cardWidth)
        {
            int w = cardWidth - 2 * UiTheme.Space1 - (HasMenu ? UiTheme.IconButtonSmallSize : 0);
            return !IsPack && FitText.Width(Title, UiTheme.CaptionFont) > w;
        }

        /// <summary>Ad satırının yeri; kart uzunsa iki satır.</summary>
        public Rectangle NameRect
        {
            get
            {
                Rectangle thumb = ThumbRect;
                int extra = IsPack ? 0 : Math.Max(0, Height - HeightFor(Width, false));
                return new Rectangle(thumb.Left, thumb.Bottom + UiTheme.Space1, thumb.Width - (HasMenu ? UiTheme.IconButtonSmallSize : 0), UiTheme.CardTextLineHeight + extra);
            }
        }

        /// <summary>Fare üstüne gelmiş/çıkmış gibi davranır (testte gerçek fare yok).</summary>
        public void SimulateHover(bool on) { SetHover(on); }
        public void SimulateClick() { RaiseClicked(); }
        public void SimulateActivate() { RaiseClicked(); var h = CardActivated; if (h != null) h(this, EventArgs.Empty); }

        // ---------- sonuçları alma ----------

        /// <summary>G98: hazır resmi doğrudan verir (projedeki medya kartı; resim artık kartındır).</summary>
        public void SetStill(Bitmap image)
        {
            if (_still != null) _still.Dispose();
            _still = image;
            _error = null;
            Invalidate();
        }

        /// <summary>Resmi olmayan kartın ortasındaki simge (ses dosyası); boşsa resim beklenir.</summary>
        public string PlaceholderGlyph { get; set; }

        public void ApplyResult(ThumbnailResult r)
        {
            if (r == null) return;
            if (r.Error != null)
            {
                if (r.Loop) return;   // döngü hatası durağan küçük resmi bozmaz
                DisposeStill();
                _error = r.Error;
                ShowTip();
                Invalidate();
                return;
            }
            if (r.Frames == null || r.Frames.Count == 0) return;
            if (r.Loop) SetLoop(r);
            else
            {
                DisposeStill();
                _error = null;
                ShowTip();
                _still = ThumbBitmap.FromBgra(r.Frames[0], r.Width, r.Height);
                Invalidate();
            }
        }

        /// <summary>Döngü karelerini verir; fare hâlâ üstündeyse hemen oynamaya başlar.</summary>
        public void SetLoop(ThumbnailResult loop)
        {
            if (_loop != null && _loop.Partial && IsShowingLoop() && loop.Frames.Count >= _loopBitmaps.Count)
            {
                // Döngünün başı zaten oynuyor: kalan kareler eklenir, oynatma baştan başlamaz
                for (int i = _loopBitmaps.Count; i < loop.Frames.Count; i++) _loopBitmaps.Add(ThumbBitmap.FromBgra(loop.Frames[i], loop.Width, loop.Height));
                _loop = loop;
                return;
            }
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
            if (_hover) { var h = LoopNeeded; if (h != null) h(this, EventArgs.Empty); }
        }

        public void SetTip(string text)
        {
            Tip = text;
            ShowTip();
        }

        /// <summary>Kartın ipucu: yıldızın üstünde yıldızın ne yapacağı, başka yerde hata ya da açıklama.</summary>
        private void ShowTip()
        {
            // Anahtarlar düz yazılır: dil testi kaynak dosyaları tarayarak kullanılmayan anahtarı bulur
            string text = !_overStar ? (_error ?? TipWithTitle)
                : (_favorite ? UiText.T("library.favoriteRemove") : UiText.T("library.favoriteAdd"));
            if (_tip.GetToolTip(this) != text) _tip.SetToolTip(this, text);
        }

        /// <summary>İpucunun başında adın tamamı durur (kartta kısalmış olabilir).</summary>
        private string TipWithTitle { get { return string.IsNullOrEmpty(Title) || (Tip != null && Tip.StartsWith(Title, StringComparison.Ordinal)) ? Tip : string.IsNullOrEmpty(Tip) ? Title : Title + "\n" + Tip; } }

        /// <summary>Şu an gösterilecek ipucu (test).</summary>
        public string ToolTipText { get { return _tip.GetToolTip(this); } }

        // ---------- fare ve klavye ----------

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); SetHover(true); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover(false); _pressed = false; SetOverStar(false); SetOverMenu(false); }

        private void SetOverStar(bool on)
        {
            if (_overStar == on) return;
            _overStar = on;
            Cursor = on ? Cursors.Hand : Cursors.Default;
            ShowTip();
            Invalidate(StarRect);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            _starPressed = e.Button == MouseButtons.Left && CanFavorite && StarRect.Contains(e.Location);
            if (_starPressed) { RaiseFavorite(); return; }
            if (e.Button == MouseButtons.Left && HasMenu && MenuRect.Contains(e.Location))
            {
                _starPressed = true;   // çift tık öğeyi EKLEMESİN
                RaiseContext(new Point(MenuRect.Left, MenuRect.Bottom));
                return;
            }
            if (e.Button == MouseButtons.Left) { _pressed = true; _downPoint = e.Location; RaiseClicked(); }
            else if (e.Button == MouseButtons.Right)
            {
                RaiseClicked();
                RaiseContext(e.Location);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetOverStar(CanFavorite && StarRect.Contains(e.Location));
            SetOverMenu(HasMenu && MenuRect.Contains(e.Location));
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
            if (_starPressed) return;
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
            if (HasMenu && (e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift)) { RaiseClicked(); RaiseContext(new Point(MenuRect.Left, MenuRect.Bottom)); e.Handled = true; }
            if (e.KeyCode == Keys.Enter) { var h = CardActivated; if (h != null) h(this, EventArgs.Empty); e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        /// <summary>Shift+F: odaktaki kartı favorile (düz F tam ekrandır, ona dokunulmaz).</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Shift | Keys.F) && CanFavorite) { RaiseFavorite(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void RaiseContext(Point at)
        {
            var h = ContextRequested;
            if (h != null) h(this, PointToScreen(at));
        }

        private void SetOverMenu(bool on)
        {
            if (_overMenu == on) return;
            _overMenu = on;
            Invalidate();
        }

        private void RaiseFavorite()
        {
            var h = FavoriteToggled;
            if (h != null) h(this, EventArgs.Empty);
        }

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
                if (_error == null)
                {
                    if (HasLoop) StartAnimation();
                    if (!HasLoop || _loop.Partial) { var h = LoopNeeded; if (h != null) h(this, EventArgs.Empty); }
                }
                Invalidate();
            }
            else
            {
                StopAnimation();
                DisposeLoopBitmaps();   // çıkınca bırak: kartlar yalnız durağan kareyi tutar
                if (!HasLoop || _loop.Partial) { var h = LoopAbandoned; if (h != null) h(this, EventArgs.Empty); }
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
            if (_loop.Partial && _frameIndex == _loopBitmaps.Count - 1) return;   // gerisi çiziliyor: son karede bekle, başa sarma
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
            Color back = _hover ? UiTheme.SurfaceHover : RoundRect.ParentBack(this);
            RoundRect.Fill(g, card, UiTheme.Radius, back);
            if (_selected) RoundRect.Stroke(g, card, UiTheme.Radius, UiTheme.Accent, UiTheme.SelectedCardBorderWidth);
            // G98: seçili olmayan kartta çerçeve yok; resim ve ad yeter (kalabalık görünmesin)

            PaintEffect(g);
            if (IsPack)
            {
                int y = ThumbRect.Bottom + UiTheme.Space1 * 2 + UiTheme.CardTextLineHeight;
                ShownChipCount = ComboChips.DrawLine(g, new Rectangle(UiTheme.Space1 * 2, y, Width - 4 * UiTheme.Space1, ComboChips.ChipHeight), Chips, 3, back);
            }
            double glow = HighlightStrength;
            if (glow > 0) RoundRect.Stroke(g, card, UiTheme.Radius, UiTheme.Blend(UiTheme.Border, UiTheme.Accent, glow), UiTheme.SelectedCardBorderWidth + UiTheme.FocusRingWidth);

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
                    if (PlaceholderGlyph != null)
                        TextRenderer.DrawText(g, PlaceholderGlyph, UiTheme.IconFont(UiTheme.HomeIconSize), thumb, UiTheme.MutedText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    else TextRenderer.DrawText(g, text, UiTheme.CaptionFont, Rectangle.Inflate(thumb, -UiTheme.Space1, -UiTheme.Space1),
                        _error != null ? UiTheme.Danger : UiTheme.MutedText, flags);
                }
            }

            // Sağ üstte yıldız: dolu = favori. Videonun üstünde okunsun diye altında kart renginde bir zemin var.
            if (StarVisible)
            {
                Rectangle star = StarRect;
                RoundRect.Fill(g, star, UiTheme.RadiusSmall, _overStar ? UiTheme.SurfaceHover : UiTheme.SurfaceRaised);
                TextRenderer.DrawText(g, _favorite ? "★" : "☆", UiTheme.BoldFont, star, _favorite ? UiTheme.Accent : UiTheme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            if (HasMenu)
            {
                Rectangle m = MenuRect;
                if (_overMenu) RoundRect.Fill(g, m, UiTheme.RadiusSmall, UiTheme.Blend(UiTheme.SurfaceHover, UiTheme.Text, 0.12));
                float r = UiTheme.Space1 / 2f + 0.25f;   // üç nokta: her yazı tipinde aynı görünsün diye çizilir
                using (var b = new SolidBrush(_overMenu || _hover ? UiTheme.Text : UiTheme.MutedText))
                    for (int i = -1; i <= 1; i++) g.FillEllipse(b, m.X + m.Width / 2f + i * (UiTheme.Space1 + 1) - r / 2, m.Y + m.Height / 2f - r / 2, r, r);
            }
            Rectangle nameRect = NameRect;
            if (nameRect.Height > UiTheme.CardTextLineHeight)
                TextRenderer.DrawText(g, Title, UiTheme.BodyFont, nameRect, UiTheme.Text, TwoLines);
            else FitText.Draw(g, Title, nameRect, UiTheme.Text);
        }

        // ---------- vurgu (yeni kaydedilen kombo) ----------

        private Timer _highlightTimer;
        private int _highlightStart;

        /// <summary>Kartın çerçevesini kısa süre vurgular (yeni kaydedildi: "işte burada").</summary>
        public void Highlight()
        {
            _highlightStart = Environment.TickCount;
            if (_highlightTimer == null)
            {
                _highlightTimer = new Timer { Interval = UiTheme.LoopHoverFrameMs };
                _highlightTimer.Tick += (s, e) => { if (HighlightStrength <= 0) _highlightTimer.Stop(); Invalidate(); };
            }
            _highlightTimer.Start();
            Invalidate();
        }

        /// <summary>1 = yeni başladı … 0 = vurgu yok. İlk yarıda tam, sonra yumuşakça söner.</summary>
        public double HighlightStrength
        {
            get
            {
                if (_highlightTimer == null || !_highlightTimer.Enabled) return 0;
                double t = unchecked(Environment.TickCount - _highlightStart) / (double)UiTheme.ComboHighlightMs;
                return t >= 1 ? 0 : t < 0.5 ? 1 : (1 - t) * 2;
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
                if (_highlightTimer != null) { _highlightTimer.Stop(); _highlightTimer.Dispose(); }
                _tip.Dispose();
                DisposeStill();
                DisposeLoopBitmaps();
                _loop = null;
            }
            base.Dispose(disposing);
        }
    }
}
