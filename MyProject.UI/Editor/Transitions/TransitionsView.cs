using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Settings;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G53: sol panelin UiText.T("trans.title") sekmesi. Her geçiş bir kart: A (kırmızı) → B (mavi) test karesiyle ilerleme 0,5 anının küçük resmi + ad.
    /// Fareyle üstüne gelince geçiş oynar. Karttan SÜRÜKLE: zaman çizgisinde iki klibin birleştiği yere bırakınca geçiş eklenir
    /// (TimelineDropData.Kind = Transition). İş mantığı yok: kodlar TransitionLibrary'den, küçük resimler kendi iş parçacığındaki çizici verir.
    /// </summary>
    public sealed class TransitionsView : UserControl
    {
        private const int ResizeDebounceMs = 120;

        private sealed class Host : SmoothScrollPanel
        {
            public Host() { SetStyle(ControlStyles.Selectable, true); TabStop = false; AutoScroll = false; }
        }

        private string _filter = "";
        private readonly RoundInputBox _search = new RoundInputBox { Glyph = IconGlyphs.Search, PlaceholderText = UiText.T("library.searchPlaceholder"), AccessibleName = UiText.T("library.search") };   // G98
        private readonly Host _host = new Host { Dock = DockStyle.Fill, AutoScroll = true };
        // Kartlar bu iç tuvalin üstünde SABİT konumlarda durur; kaydırma yalnız tuvali bir bütün olarak oynatır.
        // (Kartlar doğrudan kaydırılan panele konunca, yerleşim sürerken kaydırma konumu değişirse tek tek kartlar kayık kalabiliyordu.)
        private readonly Host _canvas = new Host { Location = Point.Empty };
        private readonly Label _hint = new Label
        {
            Dock = DockStyle.Top, ForeColor = UiTheme.MutedText, AutoSize = false, Height = UiTheme.RowHeight * 2, Padding = new Padding(UiTheme.SmallGap),
            Text = UiText.T("trans.hint")
        };
        private readonly List<LibraryCard> _cards = new List<LibraryCard>();
        private readonly Dictionary<string, LibraryCard> _byKey = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _titles = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Timer _resizeTimer = new Timer { Interval = ResizeDebounceMs };
        private TransitionThumbRenderer _thumbs;
        private bool _layouting;
        private string _selectedKey;
        // G81: favori varken "Favoriler" ve "Tüm geçişler" başlıkları; kartlarla aynı tuvalde durur
        private const string FavoritesGroup = "gecisler|*fav", RestGroup = "gecisler|*all";
        private readonly CategoryHeader _favoritesHeader = new CategoryHeader { Visible = false };
        private readonly CategoryHeader _restHeader = new CategoryHeader { Visible = false };

        public TransitionsView()
        {
            Dock = DockStyle.Fill;
            Visible = false;
            AccessibleName = UiText.T("trans.title");
            _host.Controls.Add(_canvas);
            Controls.Add(_host);
            Controls.Add(_hint);
            _search.Dock = DockStyle.Fill;
            var searchWrap = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight + UiTheme.Space2, Padding = new Padding(0, 0, 0, UiTheme.Space2) };
            searchWrap.Controls.Add(_search);
            Controls.Add(searchWrap);
            _search.TextChanged += (s, e) => { _filter = _search.Text; LayoutCards(); };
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
                    Title = EffectText.Name(d),
                    Subtitle = Describe(d),
                    Data = new TimelineDropData { Kind = TimelineDropKind.Transition, TransitionCode = code, Title = EffectText.Name(d) },
                    CategoryColor = UiTheme.CategoryColor(d.Meta.Category),
                    RequestedVersion = -1,
                    Visible = false,
                    AccessibleName = EffectText.Name(d)
                };
                card.SetTip(UiText.F("trans.cardTip", EffectText.Name(d), EffectText.Description(d)));
                card.CanFavorite = true;
                card.FavoriteToggled += (s, e) =>
                {
                    bool hadFocus = card.Focused;
                    Favorites.Toggle(key);
                    if (hadFocus && card.Visible) card.Focus();
                };
                card.CardClicked += (s, e) => Select(key);
                card.LoopNeeded += (s, e) => RequestLoop(card);
                _canvas.Controls.Add(card);
                _cards.Add(card);
                _byKey[key] = card;
                _titles[key] = EffectText.Name(d);
            }
            _favoritesHeader.ToggleRequested += (s, e) => ToggleGroup(FavoritesGroup);
            _restHeader.ToggleRequested += (s, e) => ToggleGroup(RestGroup);
            _canvas.Controls.Add(_favoritesHeader);
            _canvas.Controls.Add(_restHeader);
            Favorites.Changed += OnFavoritesChanged;
        }

        private void ToggleGroup(string group)
        {
            if (_filter.Trim().Length > 0) return;   // aramada her grup açıktır
            CollapsedGroups.Toggle(group);
            LayoutCards();
        }

        /// <summary>"Favoriler" ve "Tüm geçişler" başlıkları (favori yokken gizli; test).</summary>
        public CategoryHeader FavoritesHeader { get { return _favoritesHeader; } }
        public CategoryHeader RestHeader { get { return _restHeader; } }

        private void OnFavoritesChanged(object sender, EventArgs e) { LayoutCards(); }

        /// <summary>Favoriler grubundaki geçiş kodları (görünen sırayla; test).</summary>
        public IList<string> FavoriteCodes
        {
            get { return _cards.Where(c => c.Visible && c.Favorite).Select(c => c.Data.TransitionCode).ToList(); }
        }

        private static string Describe(EffectDescriptor d)
        {
            return d.Meta.Code + " · " + UiText.F("common.seconds", (d.Meta.DurationMs / 1000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>Görünen kartların kodları (arama süzgecinden sonra).</summary>
        public IList<string> VisibleCodes { get { return _cards.Where(c => c.Visible).Select(c => c.Data.TransitionCode).ToList(); } }

        /// <summary>Kodu olan kartın denetimi (test: gerçek fareyle sürüklemek için konum); yoksa null.</summary>
        public LibraryCard CardFor(string code) { return _cards.FirstOrDefault(c => c.Data != null && c.Data.TransitionCode == code); }

        /// <summary>Bütün geçişlerin adları (arama).</summary>
        public IList<string> Titles { get { return _cards.Select(c => c.Title).ToList(); } }

        /// <summary>Küçük resmi gelmiş kart sayısı.</summary>
        public int ThumbnailCount { get { return _cards.Count(c => c.HasStill); } }

        public void SetSearch(string text) { _search.Text = text ?? ""; }   // TextChanged süzmeyi çalıştırır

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
                _canvas.SuspendLayout();
                int pad = 0, gap = UiTheme.Space2;
                int usable = _host.Width - UiTheme.ScrollBarSize - UiTheme.Space1 - 2 * pad;
                if (usable > 0)
                {
                    int cols = _host.Width >= UiTheme.LibraryThreeColumnWidth ? 3 : 2;
                    int cardW = (usable - gap * (cols - 1)) / cols;
                    int cardH = LibraryCard.HeightFor(cardW, false);
                    string needle = LibraryPanel.Normalize(_filter.Trim());
                    HashSet<string> favorites = Favorites.Load();
                    var starred = new List<LibraryCard>();
                    var rest = new List<LibraryCard>();
                    foreach (LibraryCard c in _cards)
                    {
                        c.Favorite = favorites.Contains(c.Key);
                        bool match = needle.Length == 0 || LibraryPanel.Normalize(c.Title).Contains(needle) || LibraryPanel.Normalize(c.Subtitle).Contains(needle)
                            || LibraryPanel.Normalize(EffectText.SearchNames(TransitionLibrary.Resolve(c.Data.TransitionCode))).Contains(needle);
                        if (match) (c.Favorite ? starred : rest).Add(c);
                        else c.Visible = false;
                    }
                    int y = pad;
                    _favoritesHeader.Visible = starred.Count > 0;
                    _restHeader.Visible = starred.Count > 0 && rest.Count > 0;
                    _favoritesHeader.Text = UiText.T("library.favorites");
                    _restHeader.Text = UiText.T("library.allTransitions");
                    HashSet<string> collapsed = needle.Length > 0 ? new HashSet<string>() : CollapsedGroups.Load();
                    // Başlık yokken (favori yok) hiçbir kart katlı sayılmaz
                    _favoritesHeader.Collapsed = collapsed.Contains(FavoritesGroup);
                    _restHeader.Collapsed = starred.Count > 0 && collapsed.Contains(RestGroup);
                    foreach (var group in new[] { new { Header = _favoritesHeader, Cards = starred }, new { Header = _restHeader, Cards = rest } })
                    {
                        if (group.Header.Visible)
                        {
                            group.Header.SetBounds(pad, y, usable, UiTheme.RowHeight - UiTheme.Space1);
                            y += group.Header.Height + UiTheme.Space1;
                        }
                        bool closed = group.Header.Visible && group.Header.Collapsed;
                        // ızgara: n. kart → sütun n % cols, satır n / cols; konum tuvale göredir (kaydırmadan bağımsız)
                        for (int n = 0; n < group.Cards.Count; n++)
                        {
                            if (!closed) group.Cards[n].SetBounds(pad + (n % cols) * (cardW + gap), y + (n / cols) * (cardH + gap), cardW, cardH);
                            group.Cards[n].Visible = !closed;
                        }
                        if (!closed) y += (group.Cards.Count + cols - 1) / cols * (cardH + gap);
                    }
                    _canvas.SetBounds(_host.AutoScrollPosition.X, _host.AutoScrollPosition.Y, pad * 2 + usable, y + pad);
                }
                _canvas.ResumeLayout(false);
                _host.ResumeLayout(true);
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
                Favorites.Changed -= OnFavoritesChanged;
                _resizeTimer.Dispose();
                if (_thumbs != null) { _thumbs.Ready -= OnThumbReady; _thumbs.Dispose(); _thumbs = null; }
            }
            base.Dispose(disposing);
        }
    }
}
