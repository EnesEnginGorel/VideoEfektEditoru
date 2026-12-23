using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Beats;
using MyProject.UI.Theme;

namespace MyProject.UI.Editor.Shell
{
    /// <summary>Kartları iki (geniş panelde üç) sütunda dizen taşıyıcı.</summary>
    internal sealed class CardGrid : Panel
    {
        private readonly List<LibraryCard> _cards = new List<LibraryCard>();
        public IList<LibraryCard> Cards { get { return _cards; } }

        public void SetCards(IEnumerable<LibraryCard> cards)
        {
            foreach (LibraryCard c in _cards) { Controls.Remove(c); c.Dispose(); }
            _cards.Clear();
            foreach (LibraryCard c in cards) { _cards.Add(c); Controls.Add(c); }
            Arrange(Width);
        }

        private static int Columns(int width) { return width >= UiTheme.LibraryThreeColumnWidth ? 3 : 2; }

        public int HeightFor(int width)
        {
            if (_cards.Count == 0) return 0;
            int cols = Columns(width), w = (width - UiTheme.Space2 * (cols - 1)) / cols, rows = (_cards.Count + cols - 1) / cols;
            return rows * LibraryCard.HeightFor(w, false) + (rows - 1) * UiTheme.Space2;
        }

        private void Arrange(int width)
        {
            if (width <= 0) return;
            int cols = Columns(width), w = (width - UiTheme.Space2 * (cols - 1)) / cols, h = LibraryCard.HeightFor(w, false);
            for (int i = 0; i < _cards.Count; i++)
                _cards[i].SetBounds(i % cols * (w + UiTheme.Space2), i / cols * (h + UiTheme.Space2), w, h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(Width); }
    }

    /// <summary>Alt alta araç kartları (sayısı değişebilen liste).</summary>
    internal sealed class CardColumn : Panel
    {
        private const int Gap = UiTheme.Space1 + 2;
        private readonly List<ToolCard> _cards = new List<ToolCard>();
        public IList<ToolCard> Cards { get { return _cards; } }

        public void SetCards(IEnumerable<ToolCard> cards)
        {
            List<ToolCard> next = cards.ToList();
            foreach (ToolCard c in _cards)
            {
                Controls.Remove(c);
                ToolCard old = c;
                if (IsHandleCreated) BeginInvoke(new Action(old.Dispose)); else old.Dispose();   // kartın kendi tıkından geliyor olabilir
            }
            _cards.Clear();
            foreach (ToolCard c in next) { _cards.Add(c); Controls.Add(c); UiTheme.Apply(c); }
            Arrange();
        }

        public int HeightFor(int width) { return _cards.Count == 0 ? 0 : _cards.Count * (UiTheme.ToolCardHeight + Gap) - Gap; }
        private void Arrange() { for (int i = 0; i < _cards.Count; i++) _cards[i].SetBounds(0, i * (UiTheme.ToolCardHeight + Gap), Width, UiTheme.ToolCardHeight); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }
    }

    /// <summary>
    /// "Medya": dosya ekleme düğmesi, projedeki dosyalar ve hazır arka planlar (eski "Üretici ▾" menüsü). Kart çift tıkla ya da Enter ile eklenir;
    /// ne ekleneceğini form bilir (olaylar). Belge değişmez.
    /// </summary>
    public sealed class MediaPanel : Panel
    {
        private readonly StackPanel _stack = new StackPanel();
        private readonly ShellLabel _empty = new ShellLabel(UiText.T("shell.mediaEmpty"), false);
        private readonly ShellLabel _mediaTitle = new ShellLabel(UiText.T("shell.inProject"), true);
        private readonly CardGrid _media = new CardGrid(), _backgrounds = new CardGrid();
        private readonly System.Windows.Forms.Timer _retry = new System.Windows.Forms.Timer { Interval = 400 };   // zaman çizgisinin küçük resmi arka planda hazırlanır
        private ThumbnailRenderer _thumbs;
        private Func<MediaRef, Bitmap> _thumbOf;
        private EditorSession _session;
        private string _mediaKey = "\u0001";
        private readonly HashSet<string> _pending = new HashSet<string>(StringComparer.Ordinal);

        public event Action<string> MediaChosen;        // medya kimliği
        public event Action<string> BackgroundChosen;   // üretici kodu

        public MediaPanel(Control addButton)
        {
            addButton.Height = UiTheme.ControlHeight + UiTheme.Space3;
            _stack.Add(addButton);
            _stack.Add(_empty, null, UiTheme.Space3);
            _stack.Add(_mediaTitle, w => _media.Cards.Count == 0 ? 0 : _mediaTitle.HeightFor(w), UiTheme.Space1);
            _stack.Add(_media, _media.HeightFor, UiTheme.Space3);
            _stack.Add(new ShellLabel(UiText.T("shell.backgrounds"), true), null, UiTheme.Space1);
            _stack.Add(_backgrounds, _backgrounds.HeightFor);
            _stack.Add(new ShellLabel(UiText.T("shell.mediaHint"), false));
            Controls.Add(_stack);
            _retry.Tick += (s, e) => FillMediaThumbs();
        }

        public IList<LibraryCard> MediaCards { get { return _media.Cards; } }
        public IList<LibraryCard> BackgroundCards { get { return _backgrounds.Cards; } }

        public void Attach(EditorSession session, IEffectSource effects, ThumbnailRenderer thumbs, Func<MediaRef, Bitmap> thumbOf)
        {
            _session = session;
            _thumbs = thumbs;
            _thumbOf = thumbOf;
            _thumbs.Ready += OnThumbReady;
            _backgrounds.SetCards(GeneratorLibrary.AllCodes(effects).Select(code =>
            {
                var d = GeneratorLibrary.Resolve(effects, code);
                var card = NewCard("arkaplan|" + code, EffectText.Name(d), EffectText.Description(d));
                card.Subtitle = code;
                card.CardActivated += (s, e) => { var h = BackgroundChosen; if (h != null) h(code); };
                card.LoopNeeded += (s, e) => Request(card, true);
                return card;
            }));
            RefreshMedia();
            _stack.Arrange();
        }

        private static LibraryCard NewCard(string key, string title, string tip)
        {
            var card = new LibraryCard { Key = key, Signature = key, Title = title, AccessibleName = title, CategoryColor = Color.Empty, RequestedVersion = -1 };
            card.SetTip(tip);
            card.CardClicked += (s, e) => { foreach (LibraryCard c in card.Parent.Controls.OfType<LibraryCard>()) c.Selected = c == card; };
            return card;
        }

        /// <summary>Projedeki dosyalar değiştiyse kartları yeniden kurar (belge değişince çağrılır).</summary>
        public void RefreshMedia()
        {
            if (_session == null) return;
            List<MediaRef> pool = _session.Document.MediaPool.Where(m => !string.IsNullOrEmpty(m.Path)).ToList();
            string key = string.Join("|", pool.Select(m => m.Id + ":" + (m.SourcePath ?? m.Path)));
            if (key == _mediaKey) return;
            _mediaKey = key;
            _media.SetCards(pool.Select(m =>
            {
                string id = m.Id, name = Path.GetFileName(m.SourcePath ?? m.Path);
                LibraryCard card = NewCard("medya|" + id, name, name + "\n" + UiText.T("shell.mediaCardTip"));
                if (m.Kind == MediaRef.AudioKind) card.PlaceholderGlyph = "\uE8D6";
                card.CardActivated += (s, e) => { var h = MediaChosen; if (h != null) h(id); };
                return card;
            }));
            foreach (LibraryCard c in _media.Cards) UiTheme.Apply(c);
            _empty.Text = pool.Count == 0 ? UiText.T("shell.mediaEmpty") : "";
            _stack.Arrange();
            FillMediaThumbs();
        }

        private void FillMediaThumbs()
        {
            bool waiting = false;
            if (Visible && _thumbOf != null)
                foreach (LibraryCard c in _media.Cards.Where(x => !x.HasStill && x.PlaceholderGlyph == null))
                {
                    MediaRef m = _session.Document.FindMedia(c.Key.Substring("medya|".Length));
                    Bitmap b = m == null ? null : _thumbOf(m);
                    if (b != null) c.SetStill(new Bitmap(b)); else waiting = true;
                }
            _retry.Enabled = waiting;
        }

        private void Request(LibraryCard card, bool loop)
        {
            Size size = card.ThumbRect.Size;
            if (_thumbs == null || size.Width < 2) return;
            _thumbs.Request(new ThumbnailRequest { Key = card.Key, EffectRef = card.Subtitle, Loop = loop, Width = size.Width, Height = size.Height });
        }

        private void RequestStills()
        {
            if (!IsHandleCreated || !Visible) return;
            foreach (LibraryCard c in _backgrounds.Cards)
            {
                if (c.RequestedVersion == 0 && c.RequestedSize == c.ThumbRect.Size) continue;
                c.RequestedVersion = 0;
                c.RequestedSize = c.ThumbRect.Size;
                Request(c, false);
            }
        }

        private void OnThumbReady(object sender, ThumbnailResult r)
        {
            if (r.Key == null || !r.Key.StartsWith("arkaplan|", StringComparison.Ordinal)) return;
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() =>
                {
                    LibraryCard c = IsDisposed ? null : _backgrounds.Cards.FirstOrDefault(x => x.Key == r.Key);
                    if (c != null) c.ApplyResult(r);
                }));
            }
            catch (InvalidOperationException) { }   // form kapanıyor
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) { _stack.Arrange(); RequestStills(); FillMediaThumbs(); } }));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke(new Action(() => { if (!IsDisposed) { RequestStills(); FillMediaThumbs(); } }));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _retry.Dispose();
                if (_thumbs != null) { _thumbs.Ready -= OnThumbReady; _thumbs = null; }
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>"Yazı": boş yazı düğmesi, hazır stiller (stile tıkla = o stille yazı eklenir) ve altyazı dosyası.</summary>
    public sealed class TextPanel : Panel
    {
        private readonly StackPanel _stack = new StackPanel();
        private readonly TextStyleStrip _styles = new TextStyleStrip();
        private readonly RoundButton _srt = new RoundButton { Text = UiText.T("textInsp.srt"), Kind = ButtonKind.Secondary };
        private readonly ToggleSwitch _srtWords = new ToggleSwitch { Text = UiText.T("textInsp.srtWords"), Height = UiTheme.ControlHeight };
        private readonly ToolTip _tip = new ToolTip();

        public event Action<string> StyleChosen;
        public event EventHandler SrtRequested;

        public TextPanel(Control addButton)
        {
            addButton.Height = UiTheme.ControlHeight + UiTheme.Space3;
            _styles.StyleRequested += (s, e) => { var h = StyleChosen; if (h != null) h(e.StyleName); };
            _srt.AccessibleName = _srt.Text;
            _tip.SetToolTip(_srt, UiText.T("textInsp.srtTip"));
            _srt.Click += (s, e) => { var h = SrtRequested; if (h != null) h(this, EventArgs.Empty); };
            _stack.Add(addButton, null, UiTheme.Space3);
            _stack.Add(new ShellLabel(UiText.T("shell.textStyles"), true), null, 0);
            _stack.Add(new ShellLabel(UiText.T("shell.textStylesHint"), false));
            _stack.Add(_styles, _styles.HeightForWidth, UiTheme.Space3);
            _stack.Add(new ShellLabel(UiText.T("shell.subtitles"), true), null, UiTheme.Space1);
            _srtWords.AccessibleName = _srtWords.Text;
            _tip.SetToolTip(_srtWords, UiText.T("textInsp.srtWordsTip"));
            _stack.Add(_srt, null, UiTheme.Space1);
            _stack.Add(_srtWords);
            Controls.Add(_stack);
        }

        internal TextStyleStrip Styles { get { return _styles; } }
        public RoundButton SrtButton { get { return _srt; } }
        /// <summary>"Kelimelere de böl": alınan altyazılar karaoke için hazır gelir.</summary>
        public ToggleSwitch SrtWordsToggle { get { return _srtWords; } }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) { _stack.Arrange(); _styles.LoadThumbs(); } }));
        }

        protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>
    /// "Vuruş": eski "♪ Vuruşlar ▾" menüsünün her maddesi açıklamalı bir kart. Kart menü maddesini çalıştırır (iş ve kapalı olma nedeni
    /// BeatsToolbar'da kalır); madde kapalıysa kart da kapalıdır ve alt yazısı nedenini söyler.
    /// G97 §C: "Vuruşlara efekt koy" kartı ayar sayfasını (<see cref="BeatSetupView"/>) açar; en üstte bu projede konan gruplar durur.
    /// </summary>
    public sealed class BeatsPanel : Panel
    {
        private readonly StackPanel _stack = new StackPanel();
        private readonly List<KeyValuePair<ToolCard, ToolStripMenuItem>> _cards = new List<KeyValuePair<ToolCard, ToolStripMenuItem>>();
        private readonly Dictionary<ToolCard, string> _subtitles = new Dictionary<ToolCard, string>();
        private readonly BeatsToolbar _beats;
        private readonly Func<EditorSession> _session;
        private readonly IEffectSource _effects;
        private readonly BeatSetupView _setup;
        private readonly ToolCard _placeCard = new ToolCard(UiText.T("beats.placeCard"), UiText.T("beats.placeCardSub"));
        private readonly ShellLabel _madeTitle = new ShellLabel(UiText.T("beats.madeHere"), true), _hint = new ShellLabel(UiText.T("shell.beatsHint"), false);
        private readonly CardColumn _made = new CardColumn();
        private readonly TempoSection _tempo;
        private string _madeKey = "";
        private bool _setupOpen;

        /// <summary>Kullanıcı konmuş bir grubu seçti ya da yeni grup kondu.</summary>
        public event Action<string> GroupChosen;
        /// <summary>Zaman çizgisindeki sarı çizgiler değişmeli.</summary>
        public event EventHandler PlacesChanged;

        public BeatsPanel(BeatsToolbar beats, Func<EditorSession> session, IEffectSource effects, IEditorLibrary library)
        {
            _beats = beats;
            _session = session;
            _effects = effects;
            _setup = new BeatSetupView(beats, session, effects, library) { Dock = DockStyle.Fill, Visible = false };
            _setup.Closed += (s, e) => ShowSetup(false);
            _setup.Placed += id => { ShowSetup(false); Choose(id); };
            _setup.PlacesChanged += (s, e) => RaisePlaces();
            _placeCard.Click += (s, e) => ShowSetup(true);
            _tempo = new TempoSection(beats);
            _beats.Refreshed += (s, e) => { if (_setupOpen && Visible) _setup.RefreshPlan(); RefreshMade(); };
            _stack.Add(_madeTitle, w => _made.Cards.Count == 0 ? 0 : _madeTitle.HeightFor(w), UiTheme.Space1);
            _stack.Add(_made, w => _made.HeightFor(w), UiTheme.Space3);
            _stack.Add(_hint, null, UiTheme.Space2);
            _stack.Add(_tempo, _tempo.HeightFor, UiTheme.Space3);
            AddGroup(UiText.T("shell.beatsFind"), Tool(BeatsToolbar.FindBeatsText, UiText.T("shell.beatsFindSub")));
            AddGroup(UiText.T("shell.beatsPlace"), _placeCard,
                Tool(BeatsToolbar.PlaceText, UiText.T("shell.beatsPlaceSub")), Tool(BeatsToolbar.TransitionsText, UiText.T("shell.beatsTransitionsSub")),
                Tool(BeatsToolbar.HitText, UiText.T("shell.beatsHitSub")), Tool(BeatsToolbar.HitSettingsText, UiText.T("shell.beatsHitSettingsSub")));
            AddGroup(UiText.T("shell.beatsCut"),
                Tool(BeatsToolbar.AlignText, UiText.T("shell.beatsAlignSub")), Tool(BeatsToolbar.SnapCutsText, UiText.T("shell.beatsSnapSub")),
                Tool(BeatsToolbar.CutText, UiText.T("shell.beatsSilenceSub")), Tool(BeatsToolbar.SfxOnCutsText, UiText.T("shell.beatsSfxSub")),
                Tool(BeatsToolbar.CutReportText, UiText.T("shell.beatsReportSub")));
            Controls.Add(_stack);
            Controls.Add(_setup);
        }

        public BeatSetupView Setup { get { return _setup; } }
        public TempoSection Tempo { get { return _tempo; } }
        /// <summary>En üstteki durum satırı (bulunan tempo ya da ne yapılacağı).</summary>
        public string HintText { get { return _hint.Text; } }
        public ToolCard PlaceCard { get { return _placeCard; } }
        /// <summary>"Bu projede yaptıkların" kartları.</summary>
        public IList<ToolCard> MadeCards { get { return _made.Cards; } }
        public bool SetupOpen { get { return _setupOpen; } }
        /// <summary>Ayar sayfası ekrandayken konacak yerler; değilse null.</summary>
        public IList<long> PreviewPlaces { get { return _setupOpen && Visible ? _setup.Places : null; } }

        /// <summary>Ayar sayfasını açar / araç listesine döner. Ayarlar silinmez.</summary>
        public void ShowSetup(bool open)
        {
            _setupOpen = open;
            _setup.Visible = open;
            _stack.Visible = !open;
            if (open) { _setup.RefreshPlan(); _setup.Focus(); }
            RaisePlaces();
        }

        private void RaisePlaces() { var h = PlacesChanged; if (h != null) h(this, EventArgs.Empty); }
        private void Choose(string groupId) { var h = GroupChosen; if (h != null) h(groupId); }

        /// <summary>Projedeki vuruş grupları ve bulunan tempo; liste değişmediyse dokunmaz.</summary>
        private void RefreshMade()
        {
            ProjectDocument doc = _session().Document;
            var rows = BeatRecipe.Groups(doc).Select(g => new { g.Id, Title = BeatRecipe.Title(BeatRecipe.NameOf(_effects, g.Recipe.Args, g.Label), g.Recipe.Args), Count = BeatRecipe.PlacesOf(doc, g).Count }).ToList();
            string key = string.Join("|", rows.Select(r => r.Id + ":" + r.Title + ":" + r.Count));
            MyProject.Engine.Analysis.BeatGrid grid = _beats.Grid;
            bool tempoRows = _tempo.Sync();
            string hint = grid == null ? _beats.Tempo.HasOldAnalysis() ? UiText.T("beats.tempoOldAnalysis") : _beats.Tempo.Source() != null ? UiText.T("beats.tempoNoBeats") : UiText.T("shell.beatsHint")
                : grid.Source.Media.Tempo != null ? UiText.F("beats.tempoManual", UiText.Number(grid.Bpm, "0.#"), grid.Beats.Count)
                : UiText.F("beats.tempoLine", UiText.Number(grid.Bpm, "0.#"), grid.Beats.Count, grid.Confidence < MyProject.Video.Analysis.AudioAnalyzer.LowConfidence ? UiText.T("beats.trustLow") : grid.Confidence < 0.6 ? UiText.T("beats.trustMid") : UiText.T("beats.trustHigh"));
            if (key == _madeKey && hint == _hint.Text && !tempoRows) return;
            _hint.Text = hint;
            if (key != _madeKey)
            {
                _madeKey = key;
                _made.SetCards(rows.Select(r =>
                {
                    string id = r.Id;
                    var card = new ToolCard(r.Title, UiText.F("beats.madeSub", r.Count));
                    card.Click += (s, e) => Choose(id);
                    return card;
                }));
            }
            _stack.Arrange();
        }

        private ToolCard Tool(string text, string subtitle)
        {
            ToolStripMenuItem item = _beats.BeatsMenu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == text || i.Text.StartsWith(text, StringComparison.Ordinal));
            var card = new ToolCard(text, subtitle);
            card.Click += (s, e) => { _beats.UpdateCutItems(); if (item.Enabled) item.PerformClick(); };
            _cards.Add(new KeyValuePair<ToolCard, ToolStripMenuItem>(card, item));
            _subtitles[card] = subtitle;
            return card;
        }

        private void AddGroup(string title, params ToolCard[] cards)
        {
            _stack.Add(new ShellLabel(title, true), null, UiTheme.Space1);
            for (int i = 0; i < cards.Length; i++) _stack.Add(cards[i], null, i == cards.Length - 1 ? UiTheme.Space3 : UiTheme.Space1 + 2);
        }

        public ToolCard CardFor(string text) { return _cards.Select(p => p.Key).FirstOrDefault(c => c.Text == text); }

        /// <summary>Araçların açık/kapalı durumu (belge değişince).</summary>
        public void RefreshState(bool idle)
        {
            _beats.UpdateCutItems();
            foreach (var pair in _cards)
            {
                pair.Key.Enabled = idle && pair.Value.Enabled;
                pair.Key.Subtitle = pair.Value.Enabled ? _subtitles[pair.Key] : UiText.T("shell.needVideo");
            }
            _placeCard.Enabled = _made.Enabled = _setup.Enabled = _tempo.Enabled = idle;
            RefreshMade();
            if (_setupOpen) _setup.RefreshPlan();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            RaisePlaces();
            if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) _stack.Arrange(); }));
        }
    }

    /// <summary>
    /// Hiçbir şey seçili değilken sağ panel: "Ne yapalım?" adımları (yalnız boş projede), tuvalin arka plan rengi ve oran değişince kliplerin
    /// tuvale nasıl oturacağı. Belge değiştirmez; olayları form komuta çevirir.
    /// </summary>
    public sealed class ProjectPanel : Panel
    {
        private readonly StackPanel _stack = new StackPanel();
        private readonly ShellLabel _title = new ShellLabel(UiText.T("shell.project"), true), _sub = new ShellLabel("", false), _what = new ShellLabel(UiText.T("shell.whatNow"), true);
        private readonly ToolCard[] _steps;
        private readonly SwatchRow _swatches = new SwatchRow();
        private readonly ChipBar _fit = new ChipBar { MaxRows = 3 };
        private readonly ScrubSlider _blur = new ScrubSlider
        {
            Label = UiText.T("layer.motionBlur"), Description = UiText.T("shell.motionBlurTip"), Minimum = 0, Maximum = 100, IsInteger = true, Step = 5, Unit = "%", DefaultValue = 0,
            Stacked = true, Height = UiTheme.ScrubStackedHeight
        };
        private bool _empty = true;
        private bool _syncing;

        public event Action<int> StepChosen;            // 0 medya, 1 müzik, 2 efekt
        public event Action<string> BackgroundChosen;   // "#RRGGBB"
        public event Action<string> FitChosen;          // none | fill | fit
        public event Action<double> MotionBlurChanged;  // 0–1, sürüklerken canlı

        public ProjectPanel()
        {
            _steps = new[]
            {
                new ToolCard(UiText.T("shell.step1"), UiText.T("shell.step1Sub")), new ToolCard(UiText.T("shell.step2"), UiText.T("shell.step2Sub")),
                new ToolCard(UiText.T("shell.step3"), UiText.T("shell.step3Sub"))
            };
            _fit.AccessibleName = UiText.T("shell.fitLabel");
            _fit.SetChips(new[]
            {
                new KeyValuePair<string, string>("fit", UiText.T("shell.fitFit")), new KeyValuePair<string, string>("fill", UiText.T("shell.fitFill")),
                new KeyValuePair<string, string>("none", UiText.T("shell.fitKeep"))
            }, "none");
            _stack.Add(_title, null, 0);
            _stack.Add(_sub, null, UiTheme.Space3);
            _stack.Add(_what, w => _empty ? _what.HeightFor(w) : 0, UiTheme.Space1 + 2);
            for (int i = 0; i < _steps.Length; i++)
            {
                int step = i;
                _steps[i].Click += (s, e) => { var h = StepChosen; if (h != null) h(step); };
                _stack.Add(_steps[i], w => _empty ? UiTheme.ToolCardHeight : 0, i == _steps.Length - 1 ? UiTheme.Space4 : UiTheme.Space2);
            }
            _stack.Add(new ShellLabel(UiText.T("shell.canvas"), true), null, UiTheme.Space1);
            _stack.Add(new ShellLabel(UiText.T("shell.canvasColor"), false), null, UiTheme.Space1 + 2);
            _stack.Add(_swatches, w => UiTheme.ChipHeight + 4, UiTheme.Space3);
            _stack.Add(new ShellLabel(UiText.T("shell.fitLabel"), false), null, UiTheme.Space1 + 2);
            _stack.Add(_fit, w => _fit.Height, UiTheme.Space4);
            _stack.Add(new ShellLabel(UiText.T("shell.allItems"), true), null, UiTheme.Space1);
            _stack.Add(_blur, null, UiTheme.Space1);
            _stack.Add(new ShellLabel(UiText.T("shell.motionBlurHint"), false));
            _blur.ValueChanged += (s, e) => { var h = MotionBlurChanged; if (h != null && !_syncing) h(_blur.Value / 100.0); };
            _fit.SizeChanged += (s, e) => _stack.Arrange();
            _swatches.Chosen += c => { var h = BackgroundChosen; if (h != null) h(c); };
            _fit.SelectionChanged += (s, e) => { var h = FitChosen; if (h != null && !_syncing) h(_fit.Selected); };
            Controls.Add(_stack);
        }

        public ToolCard[] Steps { get { return _steps; } }
        public ChipBar FitChips { get { return _fit; } }
        /// <summary>Projenin varsayılan hareket bulanıklığı (yüzde).</summary>
        public ScrubSlider MotionBlurBox { get { return _blur; } }
        public SwatchRow Swatches { get { return _swatches; } }

        public void Sync(ProjectDocument doc, string fitMode)
        {
            bool empty = doc.Tracks.All(t => t.Items.Count == 0 && t.Clips.Count == 0 && t.Texts.Count == 0);
            _sub.Text = empty ? UiText.T("shell.projectEmptySub") : UiText.T("shell.projectSub");
            _swatches.Selected = doc.Canvas.Background;
            _syncing = true;
            try
            {
                _fit.Selected = fitMode;
                if (!_blur.IsDragging && !_blur.IsEditing) _blur.Value = (doc.Canvas.MotionBlur ?? 0) * 100;
            }
            finally { _syncing = false; }
            foreach (ToolCard c in _steps) c.Visible = empty;
            if (empty == _empty) return;
            _empty = empty;
            _stack.Arrange();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed) _stack.Arrange(); }));
        }
    }

    /// <summary>Hazır renk kutucukları (tek seçim). Belgedeki renk hazırlardan biri değilse başa o da eklenir: seçili renk hep görünür.</summary>
    public sealed class SwatchRow : Control, IThemeAware
    {
        private string _selected = "#000000";
        private int _hot = -1;
        public event Action<string> Chosen;

        public SwatchRow()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = UiText.T("shell.canvasColor");
        }

        public string Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; AccessibleDescription = value; Invalidate(); }
        }

        private List<string> Colors
        {
            get
            {
                var list = new List<string>(UiTheme.CanvasSwatches);
                if (!list.Any(c => string.Equals(c, _selected, StringComparison.OrdinalIgnoreCase))) list.Insert(0, _selected);
                return list;
            }
        }

        public Rectangle BoundsOf(int index) { int s = UiTheme.ChipHeight; return new Rectangle(2 + index * (s + UiTheme.Space2), 2, s, s); }
        public void ApplyTheme() { Invalidate(); }

        private int IndexAt(Point p) { for (int i = 0; i < Colors.Count; i++) if (BoundsOf(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = IndexAt(e.Location); if (i == _hot) return; _hot = i; Cursor = i < 0 ? Cursors.Default : Cursors.Hand; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = -1; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); int i = IndexAt(e.Location); if (e.Button == MouseButtons.Left && i >= 0) Choose(i); }

        private void Choose(int i)
        {
            List<string> all = Colors;
            if (i < 0 || i >= all.Count) return;
            var h = Chosen;
            if (h != null) h(all[i]);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Left && keyData != Keys.Right) return base.ProcessCmdKey(ref msg, keyData);
            Choose(Colors.FindIndex(c => string.Equals(c, _selected, StringComparison.OrdinalIgnoreCase)) + (keyData == Keys.Left ? -1 : 1));
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RoundRect.ParentBack(this));
            RoundRect.Smooth(g);
            List<string> all = Colors;
            for (int i = 0; i < all.Count; i++)
            {
                RectangleF r = BoundsOf(i);
                bool selected = string.Equals(all[i], _selected, StringComparison.OrdinalIgnoreCase);
                RoundRect.Fill(g, RoundRect.Inset(r, selected ? 3 : 1), UiTheme.RadiusSmall, UiTheme.Hex(all[i]));
                RoundRect.Stroke(g, RoundRect.Inset(r, selected ? 3 : 1), UiTheme.RadiusSmall, UiTheme.Border, 1f);
                if (selected) RoundRect.Stroke(g, RoundRect.Inset(r, 1), UiTheme.Radius, Focused && ShowFocusCues ? UiTheme.Text : UiTheme.Accent, UiTheme.FocusRingWidth);
                else if (i == _hot) RoundRect.Stroke(g, r, UiTheme.Radius, UiTheme.MutedText, 1f);
            }
        }
    }
}
