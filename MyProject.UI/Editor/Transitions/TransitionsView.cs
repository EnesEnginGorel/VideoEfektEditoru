using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G53: sol panelin "Geçişler" sekmesi. Her geçiş bir kart: A (kırmızı) → B (mavi) test karesiyle ilerleme 0,5 anının küçük resmi + ad.
    /// Fareyle üstüne gelince geçiş oynar. Karttan SÜRÜKLE: zaman çizgisinde iki klibin birleştiği yere bırakınca geçiş eklenir
    /// (TimelineDropData.Kind = Transition). İş mantığı yok: kodlar TransitionLibrary'den, küçük resimler kendi iş parçacığındaki çizici verir.
    /// </summary>
    public sealed class TransitionsView : UserControl
    {
        private const int ResizeDebounceMs = 120;

        private sealed class Host : Panel
        {
            public Host() { SetStyle(ControlStyles.Selectable, true); TabStop = false; }
        }

        private string _filter = "";   // arama kutusu yok (14 kart; eski testler "her sekmede 3 arama kutusu" bekler): süzgeç yalnız SetSearch ile
        private readonly Host _host = new Host { Dock = DockStyle.Fill, AutoScroll = true };
        private readonly Label _hint = new Label
        {
            Dock = DockStyle.Top, ForeColor = UiTheme.MutedText, AutoSize = false, Height = UiTheme.RowHeight * 2, Padding = new Padding(UiTheme.SmallGap),
            Text = "Bir geçişi zaman çizgisinde iki klibin birleştiği yere sürükleyip bırakın."
        };
        private readonly List<LibraryCard> _cards = new List<LibraryCard>();
        private readonly Dictionary<string, LibraryCard> _byKey = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _titles = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Timer _resizeTimer = new Timer { Interval = ResizeDebounceMs };
        private TransitionThumbRenderer _thumbs;
        private bool _layouting;
        private string _selectedKey;

        public TransitionsView()
        {
            BackColor = UiTheme.Surface;
            Dock = DockStyle.Fill;
            Visible = false;
            AccessibleName = "Geçişler";
            Controls.Add(_host);
            Controls.Add(_hint);
            _host.Resize += (s, e) => { LayoutCards(); _resizeTimer.Stop(); _resizeTimer.Start(); };
            _resizeTimer.Tick += (s, e) => { _resizeTimer.Stop(); EnsureThumbs(); };

            foreach (string code in TransitionLibrary.Codes)
            {
                EffectDescriptor d = TransitionLibrary.Resolve(code);
                string key = "gecis|" + code;
                var card = new LibraryCard
                {
                    Key = key,
                    Signature = key,
                    Title = d.Meta.Name,
                    Subtitle = Describe(d),
                    Data = new TimelineDropData { Kind = TimelineDropKind.Transition, TransitionCode = code, Title = d.Meta.Name },
                    CategoryColor = UiTheme.CategoryColor(d.Meta.Category),
                    RequestedVersion = -1,
                    Visible = false,
                    AccessibleName = d.Meta.Name
                };
                card.SetTip(d.Meta.Name + " · " + d.Meta.Description + " (zaman çizgisinde iki klibin birleştiği yere sürükleyin)");
                card.CardClicked += (s, e) => Select(key);
                card.LoopNeeded += (s, e) => RequestLoop(card);
                _host.Controls.Add(card);
                _cards.Add(card);
                _byKey[key] = card;
                _titles[key] = d.Meta.Name;
            }
        }

        private static string Describe(EffectDescriptor d)
        {
            return d.Meta.Code + " · " + (d.Meta.DurationMs / 1000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " sn";
        }

        /// <summary>Görünen kartların kodları (arama süzgecinden sonra).</summary>
        public IList<string> VisibleCodes { get { return _cards.Where(c => c.Visible).Select(c => c.Data.TransitionCode).ToList(); } }

        /// <summary>Kodu olan kartın denetimi (test: gerçek fareyle sürüklemek için konum); yoksa null.</summary>
        public LibraryCard CardFor(string code) { return _cards.FirstOrDefault(c => c.Data != null && c.Data.TransitionCode == code); }

        /// <summary>Küçük resmi gelmiş kart sayısı.</summary>
        public int ThumbnailCount { get { return _cards.Count(c => c.HasStill); } }

        public void SetSearch(string text) { _filter = text ?? ""; LayoutCards(); }

        private void Select(string key)
        {
            _selectedKey = key;
            foreach (LibraryCard c in _cards) c.Selected = c.Key == key;
        }

        // ---------------------------------------------------------------- Yerleşim

        private void LayoutCards()
        {
            if (_layouting || _host.Width <= 0) return;
            _layouting = true;
            try
            {
                _host.SuspendLayout();
                int pad = UiTheme.Space1, gap = UiTheme.Space1;
                int usable = _host.Width - UiTheme.ScrollBarAllowance - 2 * pad;
                if (usable > 0)
                {
                    int cols = _host.Width >= UiTheme.LibraryThreeColumnWidth ? 3 : 2;
                    int cardW = (usable - gap * (cols - 1)) / cols;
                    int y0 = _host.AutoScrollPosition.Y;
                    int y = y0 + pad;
                    int col = 0, rowH = 0;
                    string needle = LibraryPanel.Normalize(_filter.Trim());
                    foreach (LibraryCard c in _cards)
                    {
                        bool match = needle.Length == 0 || LibraryPanel.Normalize(c.Title).Contains(needle) || LibraryPanel.Normalize(c.Subtitle).Contains(needle);
                        c.Visible = false;
                        if (!match) continue;
                        int h = LibraryCard.HeightFor(cardW, false);
                        c.SetBounds(pad + col * (cardW + gap), y, cardW, h);
                        c.Visible = true;
                        rowH = Math.Max(rowH, h);
                        if (++col >= cols) { y += rowH + gap; col = 0; rowH = 0; }
                    }
                    if (col > 0) y += rowH + gap;
                    _host.AutoScrollMinSize = new Size(0, y - y0 + pad);
                }
                _host.ResumeLayout(false);
            }
            finally { _layouting = false; }
            EnsureThumbs();
        }

        // ---------------------------------------------------------------- Küçük resimler

        private void EnsureThumbs()
        {
            if (!IsHandleCreated || !Visible) return;
            if (_thumbs == null)
            {
                _thumbs = new TransitionThumbRenderer();
                _thumbs.Ready += OnThumbReady;
            }
            foreach (LibraryCard c in _cards)
            {
                if (!c.Visible) continue;
                Size size = c.ThumbRect.Size;
                if (c.RequestedVersion == 0 && c.RequestedSize == size) continue;
                c.RequestedVersion = 0;
                c.RequestedSize = size;
                _thumbs.RequestStill(c.Key, c.Data.TransitionCode, size.Width, size.Height);
            }
        }

        private void RequestLoop(LibraryCard card)
        {
            if (_thumbs == null) return;
            Size size = card.ThumbRect.Size;
            _thumbs.RequestLoop(card.Key, card.Data.TransitionCode, size.Width, size.Height);
        }

        private void OnThumbReady(object sender, ThumbnailResult result)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() =>
                {
                    LibraryCard card;
                    if (!IsDisposed && _byKey.TryGetValue(result.Key ?? "", out card)) card.ApplyResult(result);
                }));
            }
            catch (InvalidOperationException) { }   // kapanıyor
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) BeginInvoke(new Action(() => { if (!IsDisposed) LayoutCards(); }));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke(new Action(() => { if (!IsDisposed && Visible) LayoutCards(); }));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _resizeTimer.Dispose();
                if (_thumbs != null) { _thumbs.Ready -= OnThumbReady; _thumbs.Dispose(); _thumbs = null; }
            }
            base.Dispose(disposing);
        }
    }
}
