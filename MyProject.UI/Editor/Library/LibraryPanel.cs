using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Combos;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Shell;
using MyProject.UI.Settings;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>Kütüphane kartına çift tıklandı: oynatma kafasına eklenecek öğe.</summary>
    public sealed class LibraryActivateEventArgs : EventArgs
    {
        public TimelineDropData Data;
    }

    /// <summary>
    /// Sol kütüphane paneli: "Efektler", "Presetler", "Paketler", "Geçişler" bölümleri; her bölümde arama kutusu ve kart ızgarası. G98: bölümü sol
    /// şerit seçer (SelectTab); efekt ve preset AYNI bölümdür, kategoriler ve "Ayarlarım" çiplerle süzülür.
    /// Efekt/preset kartları 16:9 küçük resimlidir ve efekt, AÇIK VİDEONUN karesi üzerinde gösterilir (video yoksa örnek kare):
    /// kareyi form SetThumbnailSource ile verir, küçük resimleri tek ThumbnailRenderer çizer (panel Skia'yı ve DB'yi bilmez).
    /// Karta ÇİFT TIK = Activated olayı (form oynatma kafasına ekler); karttan SÜRÜKLE = zaman çizgisine bırakılacak TimelineDropData.
    /// İş mantığı ve veritabanı yok: veriyi IEffectSource ve IEditorLibrary verir.
    /// </summary>
    public class LibraryPanel : UserControl
    {
        public const string TabEffects = "efektler";
        public const string TabPresets = "presetler";
        public const string TabPacks = "paketler";
        /// <summary>G53: "Geçişler" sekmesi (kendi TransitionsView'ı; arama + kart ızgarası orada).</summary>
        public const string TabTransitions = "gecisler";

        private const string UserGroup = "Benim efektlerim";   // grup ANAHTARI (katlama durumu); ekrandaki ad library.myEffects
        private const int ResizeDebounceMs = 120;
        private static readonly string[] TabKeys = { TabEffects, TabPresets, TabPacks, TabTransitions };
        private static readonly CultureInfo Turkish = new CultureInfo("tr-TR");

        /// <summary>Listedeki bir satır: grup başlığı ya da kart.</summary>
        private sealed class Entry
        {
            public bool IsHeader;
            public string Title;
            public string Subtitle;
            public string SearchText;   // görünen ada ek arama metni (efektin iki dildeki adı)
            public string Tip;
            public Color Strip;
            public TimelineDropData Data;
            public string Key;
            public string Signature;
            public string EffectRef;
            public JObject Values;          // presetin {"params","envelope"} değerleri; efekt kartında null (varsayılanlar)
            public bool IsPack;
            public JObject Combo;           // G89: kombo içeriği (kart bununla çizilir); okunamadıysa null
            public IList<ComboChip> Chips;
            public LibraryCard Card;
            public CategoryHeader Header;   // yalnız grup başlığı girdisinde
            public string Group;            // yalnız grup başlığı girdisinde: katlama durumunun anahtarı ("efektler|Darbe")
        }

        /// <summary>Bir sekmenin tüm parçaları.</summary>
        private sealed class Section
        {
            public string Key;
            public Panel Page;
            public RoundInputBox Search;
            public Panel Host;
            public Label Message;
            public ChipBar Chips;          // G98: Efekt bölümünün süzgeci (efektler ve presetler sayfasında aynı çipler); ötekilerde null
            public List<Entry> All = new List<Entry>();
            public List<Entry> Shown = new List<Entry>();
            public Dictionary<string, LibraryCard> Cards = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
            public List<CategoryHeader> Headers = new List<CategoryHeader>();
            // G81: favori varken listenin başında "Favoriler" (preset sekmesinde ardından "Tüm ayarlar") başlığı
            public Entry FavoritesHeader;
            public Entry RestHeader;
        }

        /// <summary>Kartların durduğu kaydırma alanı: Panel odak alamaz, tekerlek de odaktaki denetime gider; bu alan odak alabilir (Tab'a girmez). Kaydırırken iz bırakmaz.</summary>
        private sealed class ScrollHost : SmoothScrollPanel
        {
            public ScrollHost()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = false;
            }
        }

        private int _tab;                     // seçili bölüm (TabKeys sırası)
        private const string ChipAll = "*all", ChipFavorites = "*fav", ChipPresets = "*presets", ChipMine = "*mine";
        private string _chip = ChipAll;       // efektler sayfasında gösterilen süzgeç: bu dört anahtardan biri ya da kategori adı
        private bool _chipSync;
        private readonly RoundButton _projectEffects = new RoundButton { Text = UiText.T("shell.projectEffects"), Kind = ButtonKind.Ghost };
        private readonly TransitionsView _transitions = new TransitionsView();   // G53
        private readonly Dictionary<string, Section> _sections = new Dictionary<string, Section>();
        private readonly Dictionary<string, LibraryCard> _cardByKey = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
        private readonly RoundButton _newEffectButton = new RoundButton { Text = UiText.T("library.newEffectButton"), Kind = ButtonKind.Ghost, Visible = false };
        private Panel _newEffectWrap;
        // G89: Kombo sekmesinin düğmesi (sağ tıktaki "Kombo olarak kaydet…" ile aynı iş). Seçim yokken kapalıdır; nedeni ipucunda (kapalı düğme ipucu gösteremez, sarmalayıcısı gösterir).
        private readonly RoundButton _newComboButton = new RoundButton { Text = UiText.T("combo.newFromSelection"), Kind = ButtonKind.Secondary, Enabled = false };
        private readonly ToolTip _newComboTip = new ToolTip();
        private Panel _newComboWrap;
        private readonly List<string> _recentComboLoops = new List<string>();
        private const int KeptComboLoops = 6;   // bellekte döngüsü duran kombo kartı (3 sn'lik döngü ~2-9 MB)
        private readonly ContextMenuStrip _effectMenu = new ContextMenuStrip();
        private readonly ToolStripMenuItem _editMenuItem = new ToolStripMenuItem(UiText.T("library.editCode"));
        private readonly ToolStripMenuItem _copyMenuItem = new ToolStripMenuItem(UiText.T("library.editCopy"));
        private readonly Timer _resizeTimer = new Timer { Interval = ResizeDebounceMs };
        private string _menuEffectRef;
        private bool _layouting;
        private string _selectedKey;

        private IEffectSource _effects;
        private IEditorLibrary _library;

        // Küçük resimler
        private ThumbnailRenderer _thumbs;
        private ThumbnailSource _source;
        private bool _sourceTooDark;
        private bool _sourceBroken;
        private int _sourceVersion;
        private int _stillRequests;
        private int _sourceFailures;

        public LibraryPanel()
        {

            AddSection(TabEffects);
            AddSection(TabPresets);
            AddSection(TabPacks);
            Favorites.Changed += OnFavoritesChanged;

            // Efekt yazma: UiText.T("library.newEffectButton") ve efekt kartı sağ tık menüsü. Panel DB bilmez; yalnız olay çıkarır, işi form yapar.
            _newEffectButton.AccessibleName = UiText.T("library.newEffect");
            _newEffectButton.Click += (s, e) => RequestNewEffect();
            // G98: panelin altındaki sakin satır: yeni efekt yazmak ve projede duran efektlerin listesi (eski "Liste" sekmesi)
            _projectEffects.AccessibleName = _projectEffects.Text;
            _projectEffects.Click += (s, e) => { var h = ProjectEffectsRequested; if (h != null) h(this, EventArgs.Empty); };
            _newEffectWrap = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight + UiTheme.Space1 };
            _newEffectWrap.Controls.Add(_newEffectButton);
            _newEffectWrap.Controls.Add(_projectEffects);
            _newEffectWrap.Resize += (s, e) => LayoutFooter();
            Controls.Add(_newEffectWrap);

            _newComboButton.AccessibleName = UiText.T("combo.newFromSelection");
            _newComboButton.Click += (s, e) => { var h = SaveComboRequested; if (h != null) h(this, EventArgs.Empty); };
            _newComboWrap = Wrap(_newComboButton, UiTheme.ControlHeight, UiTheme.Space2);
            _newComboTip.SetToolTip(_newComboWrap, UiText.T("combo.selectFirst"));
            _sections[TabPacks].Page.Controls.Add(_newComboWrap);

            _effectMenu.Items.Add(_editMenuItem);
            _effectMenu.Items.Add(_copyMenuItem);
            ThemeToolStripRenderer.Style(_effectMenu);
            _editMenuItem.Click += (s, e) => RequestEdit(_menuEffectRef);
            _copyMenuItem.Click += (s, e) => RequestCopy(_menuEffectRef);

            Controls.Add(_transitions);   // G53
            _newEffectWrap.SendToBack();   // Dock sırası: Fill'ler önce, alt satır sonra

            _resizeTimer.Tick += (s, e) => { _resizeTimer.Stop(); LayoutSelected(); EnsureThumbs(CurrentSection()); };
            ShowSelectedSection();
        }

        /// <summary>G98: "Projedeki efektler" bağlantısı (belgedeki efektlerin sıralı listesi).</summary>
        public event EventHandler ProjectEffectsRequested;
        public RoundButton ProjectEffectsButton { get { return _projectEffects; } }
        public RoundButton NewEffectButton { get { return _newEffectButton; } }

        private void LayoutFooter()
        {
            int w = _newEffectWrap.Width, h = UiTheme.ControlHeight, y = _newEffectWrap.Height - h;
            // iki yazı da kesilmesin: genişlik metinlerin oranında bölünür
            int a = _library == null ? 0 : TextRenderer.MeasureText(_newEffectButton.Text, UiTheme.BodyFont).Width, b = TextRenderer.MeasureText(_projectEffects.Text, UiTheme.BodyFont).Width;
            int first = a == 0 ? 0 : w * a / (a + b);
            _newEffectButton.SetBounds(0, y, first, h);
            _projectEffects.SetBounds(first, y, w - first, h);
        }

        /// <summary>G98: Efekt bölümünün çipleri (görünen sayfanınki; test/tanı).</summary>
        public ChipBar Chips { get { Section s = CurrentSection(); return s == null ? null : s.Chips; } }

        /// <summary>Çip seçimi: "Ayarlarım" presetler sayfasını açar, ötekiler efekt listesini süzer.</summary>
        private void OnChip(string key)
        {
            if (_chipSync || key == null) return;
            if (key == ChipPresets) { SelectTab(TabPresets); return; }
            _chip = key;
            SelectTab(TabEffects);
            SyncChips();
            ApplyFilter(_sections[TabEffects]);
        }

        /// <summary>Efekt bölümünü verilen süzgeçle açar (aramadan): bütün efektler ya da yalnız favoriler.</summary>
        public void ShowEffects(bool favoritesOnly) { OnChip(favoritesOnly ? ChipFavorites : ChipAll); }

        private void SyncChips()
        {
            _chipSync = true;
            try
            {
                _sections[TabEffects].Chips.Selected = _chip;
                _sections[TabPresets].Chips.Selected = ChipPresets;
            }
            finally { _chipSync = false; }
        }

        private void FillChips()
        {
            var chips = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(ChipAll, UiText.T("shell.chipAll")), new KeyValuePair<string, string>(ChipFavorites, UiText.T("shell.chipFavorites")),
                new KeyValuePair<string, string>(ChipPresets, UiText.T("shell.chipPresets")), new KeyValuePair<string, string>(ChipMine, UiText.T("shell.chipMine"))
            };
            IEnumerable<string> categories = _sections[TabEffects].All.Where(e => e.IsHeader && e.Title != UserGroup).Select(e => e.Title);
            chips.InsertRange(2, categories.Select(c => new KeyValuePair<string, string>(c, GroupText(c))));
            if (!chips.Any(c => c.Key == _chip)) _chip = ChipAll;
            _chipSync = true;
            try
            {
                foreach (string page in new[] { TabEffects, TabPresets })
                {
                    ChipBar bar = _sections[page].Chips;
                    if (!bar.ChipKeys.SequenceEqual(chips.Select(c => c.Key))) bar.SetChips(chips, page == TabPresets ? ChipPresets : _chip);
                }
            }
            finally { _chipSync = false; }
        }

        /// <summary>Kısa pencerede çipler tek satıra iner ("Daha ▾"), kartlara yer kalır.</summary>
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            int rows = Height < UiTheme.SidePanelWidth ? 1 : 2;
            foreach (Section s in _sections.Values) if (s.Chips != null) s.Chips.MaxRows = rows;
        }

        /// <summary>UiText.T("library.newEffectButton") düğmesine basıldı.</summary>
        public event EventHandler NewEffectRequested;

        /// <summary>Kullanıcı efekti kartında UiText.T("library.editCode"); değer "user/&lt;code&gt;".</summary>
        public event EventHandler<string> EditEffectRequested;

        /// <summary>Yerleşik efekt kartında UiText.T("library.editCopy"); değer "shake" gibi yerleşik kod.</summary>
        public event EventHandler<string> CopyEffectRequested;

        /// <summary>G89: Kombo sekmesindeki "+ Seçimden kombo yap" düğmesi.</summary>
        public event EventHandler SaveComboRequested;

        /// <summary>G89: zaman çizgisinde komboya girebilecek bir seçim var mı? Yoksa düğme kapanır ve ipucu ne yapılacağını söyler.</summary>
        public bool CanSaveCombo
        {
            get { return _newComboButton.Enabled; }
            set { _newComboButton.Enabled = value; _newComboTip.SetToolTip(_newComboWrap, value ? null : UiText.T("combo.selectFirst")); }
        }

        /// <summary>Kapalı düğmenin nedeni (test).</summary>
        public string NewComboTip { get { return _newComboTip.GetToolTip(_newComboWrap); } }

        public RoundButton NewComboButton { get { return _newComboButton; } }

        /// <summary>G89: yeni kaydedilen komboyu gösterir: Kombo sekmesi açılır, arama temizlenir, kart görünür yere kaydırılır ve kısa süre vurgulanır.</summary>
        public bool RevealCombo(int packId)
        {
            Section s = _sections[TabPacks];
            SelectTab(TabPacks);
            s.Search.Text = "";
            string key = TabPacks + "|" + packId.ToString(CultureInfo.InvariantCulture);
            LibraryCard card;
            if (!s.Cards.TryGetValue(key, out card)) return false;
            SelectCard(key);
            s.Host.ScrollControlIntoView(card);
            card.Highlight();
            return true;
        }

        /// <summary>Çift tık: karttaki öğeyi oynatma kafasına ekle.</summary>
        public event EventHandler<LibraryActivateEventArgs> Activated;

        /// <summary>Düğme/menüyle aynı yol (test kancası). Kütüphane yoksa (DB'siz kurucu) hiçbir şey yapmaz ve false döner.</summary>
        public bool RequestNewEffect()
        {
            if (_library == null) return false;
            var handler = NewEffectRequested;
            if (handler != null) handler(this, EventArgs.Empty);
            return handler != null;
        }

        public bool RequestEdit(string effectRef)
        {
            if (_library == null || effectRef == null) return false;
            var handler = EditEffectRequested;
            if (handler != null) handler(this, effectRef);
            return handler != null;
        }

        public bool RequestCopy(string effectRef)
        {
            if (_library == null || effectRef == null) return false;
            var handler = CopyEffectRequested;
            if (handler != null) handler(this, effectRef);
            return handler != null;
        }

        /// <summary>UiText.T("library.newEffectButton") düğmesi görünüyor mu? (Kütüphane yoksa gizli.)</summary>
        public bool NewEffectButtonVisible { get { return _newEffectButton.Visible; } }

        /// <summary>Efekt kartının sağ tık menüsünde çıkan başlık (UiText.T("library.editCode") | UiText.T("library.editCopy")); menü yoksa null.</summary>
        public string EffectMenuTextFor(string effectRef)
        {
            if (_library == null || effectRef == null) return null;
            return effectRef.StartsWith("user/", StringComparison.Ordinal) ? _editMenuItem.Text : _copyMenuItem.Text;
        }

        /// <summary>
        /// Efekt kaynağı, kütüphane ve (isteğe bağlı) küçük resim çizicisi. Çizici formundur: panel onu bırakmaz.
        /// Çizici verilmezse kartlarda küçük resim yoktur.
        /// </summary>
        public void Attach(IEffectSource effects, IEditorLibrary library, ThumbnailRenderer thumbnails = null)
        {
            _effects = effects;
            _library = library;
            if (!ReferenceEquals(_thumbs, thumbnails))
            {
                if (_thumbs != null) _thumbs.Ready -= OnThumbReady;
                _thumbs = thumbnails;
                if (_thumbs != null) _thumbs.Ready += OnThumbReady;
            }
            Reload();
        }

        // ---------------------------------------------------------------- Veri

        /// <summary>Üç listeyi kaynaktan yeniden okur; arama metinleri korunur. Değişmeyen kartlar (ve küçük resimleri) korunur.</summary>
        public void Reload()
        {
            _newEffectButton.Visible = _library != null;
            LayoutFooter();
            _newComboWrap.Visible = _library != null;
            LoadEffects();
            LoadPresets();
            LoadPacks();
            FillChips();
            foreach (Section s in _sections.Values) { SyncCards(s); ApplyFilter(s); }
        }

        private void LoadEffects()
        {
            Section s = _sections[TabEffects];
            s.All.Clear();
            if (_effects == null) return;

            // grup adı → kartlar (kodların kaynak sırası korunur)
            var groups = new Dictionary<string, List<Entry>>();
            foreach (string code in _effects.Codes)
            {
                EffectDescriptor d = _effects.Resolve(code);
                if (d != null && d.IsGenerator) continue;   // G59-b: kullanıcı üreticisi efekt kartı olmaz (üstteki "Üretici ▾" menüsünde)
                string name = d != null ? EffectText.Name(d) : code;
                string category = d != null ? d.Meta.Category : null;
                bool isUser = code.StartsWith("user/", StringComparison.Ordinal);
                string group = isUser ? UserGroup : EffectCategories.Normalize(category);
                List<Entry> list;
                if (!groups.TryGetValue(group, out list)) groups[group] = list = new List<Entry>();
                list.Add(new Entry
                {
                    Title = name,
                    Subtitle = code,
                    Tip = d != null && !string.IsNullOrEmpty(d.Meta.Description) ? EffectText.Description(d) : name,
                    SearchText = d != null ? EffectText.SearchNames(d) : null,
                    Strip = UiTheme.CategoryColor(category),
                    Data = new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = code, Title = name },
                    Key = TabEffects + "|" + code,
                    // Kullanıcı efektinin kodu değişince küçük resim de yenilensin: imzaya SkSL metni girer
                    Signature = name + "\u0001" + code + "\u0001" + (isUser && d != null ? d.Sksl : ""),
                    EffectRef = code
                });
            }
            // Grup sırası tek kaynaktan (EffectCategories, "Genel" sonda); "Benim efektlerim" en sonda
            foreach (string group in EffectCategories.All.Concat(new[] { UserGroup }))
            {
                List<Entry> list;
                if (!groups.TryGetValue(group, out list)) continue;
                s.All.Add(new Entry { IsHeader = true, Title = group });
                s.All.AddRange(list);
            }
        }

        private void LoadPresets()
        {
            Section s = _sections[TabPresets];
            s.All.Clear();
            if (_library == null) { ShowClosed(s); return; }
            try
            {
                foreach (PresetChoice p in _library.GetPresets())
                {
                    EffectDescriptor d = _effects != null ? _effects.Resolve(p.EffectRef) : null;
                    string effectName = d != null ? EffectText.Name(d) : p.EffectRef;
                    var values = new JObject
                    {
                        ["params"] = p.Params != null ? p.Params.DeepClone() : new JObject()
                    };
                    if (p.Envelope != null) values["envelope"] = p.Envelope.DeepClone();
                    s.All.Add(new Entry
                    {
                        Title = p.Name,
                        Subtitle = effectName,
                        SearchText = d != null ? EffectText.SearchNames(d) : null,
                        Tip = p.Name + " · " + effectName,
                        Strip = UiTheme.CategoryColor(d != null ? d.Meta.Category : null),
                        Data = new TimelineDropData { Kind = TimelineDropKind.Preset, PresetId = p.PresetId, EffectRef = p.EffectRef, Title = p.Name },
                        Key = TabPresets + "|" + p.PresetId.ToString(CultureInfo.InvariantCulture),
                        Signature = p.Name + "\u0001" + p.EffectRef + "\u0001" + values.ToString(Newtonsoft.Json.Formatting.None) + "\u0001" + (d != null && p.EffectRef.StartsWith("user/", StringComparison.Ordinal) ? d.Sksl : ""),
                        EffectRef = p.EffectRef,
                        Values = values
                    });
                }
                s.Message.Visible = s.All.Count == 0;
                s.Message.Text = UiText.T("library.noPresets");
            }
            catch (Exception ex)
            {
                s.Message.Visible = true;
                s.Message.Text = UiText.F("fxList.presetsFailed", ex.Message);
            }
        }

        private void LoadPacks()
        {
            Section s = _sections[TabPacks];
            s.All.Clear();
            if (_library == null) { ShowClosed(s); return; }
            try
            {
                foreach (PackChoice p in _library.GetPacks())
                {
                    JObject content = p.Content;
                    if (content == null)
                    {
                        // Eski tür kombo (preset listesi): kart için aynı içerik biçimi bellekte kurulur, veri değişmez
                        DataResult<JObject> placement = _library.GetPackPlacement(p.PackId);
                        content = placement.Success ? ComboChips.FromPlacement(placement.Data, _effects) : null;
                    }
                    IList<ComboChip> chips = ComboChips.Of(content, _effects);
                    s.All.Add(new Entry
                    {
                        Title = p.Name,
                        Subtitle = ComboChips.Line(chips),
                        Tip = p.Name + (chips.Count > 0 ? "\n" + ComboChips.Line(chips) : ""),
                        Strip = UiTheme.TimelinePackLine,
                        Data = new TimelineDropData { Kind = TimelineDropKind.Pack, PackId = p.PackId, Title = p.Name },
                        Key = TabPacks + "|" + p.PackId.ToString(CultureInfo.InvariantCulture),
                        Signature = p.Name + "\u0001" + (content == null ? "" : content.ToString(Newtonsoft.Json.Formatting.None)) + "\u0001" + ComboChips.Line(chips),
                        IsPack = true,
                        Combo = content,
                        Chips = chips
                    });
                }
                s.Message.Visible = s.All.Count == 0;
                s.Message.Text = UiText.T("combo.empty");
            }
            catch (Exception ex)
            {
                s.Message.Visible = true;
                s.Message.Text = UiTerms.CombosLoadFailed + ex.Message;
            }
        }

        private static void ShowClosed(Section s)
        {
            s.Message.Text = UiText.T("library.closed");
            s.Message.Visible = true;
        }

        /// <summary>Girdilere karşılık kartları kurar: imzası değişmeyen kart aynen kalır (küçük resmi de), yeni olan kurulur, artan atılır.</summary>
        private void SyncCards(Section s)
        {
            var next = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
            s.Host.SuspendLayout();
            foreach (Entry e in s.All)
            {
                if (e.IsHeader) continue;
                LibraryCard card;
                if (s.Cards.TryGetValue(e.Key, out card) && card.Signature == e.Signature)
                {
                    s.Cards.Remove(e.Key);
                }
                else
                {
                    if (card != null) { s.Cards.Remove(e.Key); RemoveCard(card); }
                    card = CreateCard(s, e);
                    s.Host.Controls.Add(card);
                }
                card.Title = e.Title;
                card.Subtitle = e.Subtitle;
                card.Data = e.Data;
                card.SetTip(e.Tip);
                card.CategoryColor = e.Strip;
                card.Selected = e.Key == _selectedKey;
                e.Card = card;
                next[e.Key] = card;
                _cardByKey[e.Key] = card;
            }
            foreach (LibraryCard old in s.Cards.Values) RemoveCard(old);
            s.Cards = next;

            foreach (CategoryHeader h in s.Headers) { s.Host.Controls.Remove(h); h.Dispose(); }
            s.Headers.Clear();
            foreach (Entry e in s.All)
                if (e.IsHeader) { e.Group = s.Key + "|" + e.Title; CreateHeader(s, e); }
            s.FavoritesHeader = s.RestHeader = null;
            {
                // Anahtarlar dile bağlı değil: "*fav" / "*all"
                CreateHeader(s, s.FavoritesHeader = new Entry { IsHeader = true, Title = UiText.T("library.favorites"), Group = s.Key + "|*fav" });
                if (s.Key != TabEffects)
                    CreateHeader(s, s.RestHeader = new Entry { IsHeader = true, Title = s.Key == TabPacks ? UiText.T("combo.allCombos") : UiText.T("library.allPresets"), Group = s.Key + "|*all" });
            }
            s.Host.ResumeLayout(false);
        }

        private void CreateHeader(Section s, Entry e)
        {
            var header = new CategoryHeader { Text = GroupText(e.Title), Visible = false };
            header.ToggleRequested += (sender, args) => ToggleGroup(s, e.Group);
            s.Host.Controls.Add(header);
            s.Headers.Add(header);
            e.Header = header;
        }

        /// <summary>Grup başlığının EKRANDAKİ adı. Entry.Title (katlama anahtarı) her dilde aynı kalır; yalnız yazı çevrilir.</summary>
        private static string GroupText(string group)
        {
            return group == UserGroup ? UiText.T("library.myEffects") : EffectText.Category(group);
        }

        private void ToggleGroup(Section s, string group)
        {
            if (s.Search.Text.Trim().Length > 0) return;   // aramada her grup açıktır; kayıtlı durum değişmez
            CollapsedGroups.Toggle(group);
            ApplyFilter(s);
        }

        private LibraryCard CreateCard(Section s, Entry e)
        {
            var card = new LibraryCard
            {
                Key = e.Key,
                Signature = e.Signature,
                IsPack = e.IsPack,
                Chips = e.Chips,
                RequestedVersion = -1,
                Visible = false,
                AccessibleName = e.Title,
                CanFavorite = true
            };
            card.FavoriteToggled += (sender, args) => ToggleFavorite(card);
            card.CardClicked += (sender, args) => SelectCard(card.Key);
            card.CardActivated += (sender, args) => { var entry = FindEntry(card.Key); if (entry != null) RaiseActivated(entry); };
            card.ContextRequested += (sender, screen) => ShowEffectMenu(card, screen);
            card.LoopNeeded += (sender, args) => RequestLoop(card);
            card.LoopAbandoned += (sender, args) => { if (card.IsPack && _thumbs != null) _thumbs.CancelLoop(card.Key); };
            // Fare kartların üstündeyken tekerlek ızgarayı kaydırsın: odak yazı kutusunda değilse kaydırma alanına alınır
            card.MouseEnter += (sender, args) =>
            {
                Form form = FindForm();
                if (form != null && form.ActiveControl is TextBoxBase) return;
                s.Host.Focus();
            };
            return card;
        }

        private void RemoveCard(LibraryCard card)
        {
            _cardByKey.Remove(card.Key);
            card.Parent?.Controls.Remove(card);
            card.Dispose();
        }

        private Entry FindEntry(string key)
        {
            foreach (Section s in _sections.Values)
                foreach (Entry e in s.All)
                    if (!e.IsHeader && e.Key == key) return e;
            return null;
        }

        private void SelectCard(string key)
        {
            _selectedKey = key;
            foreach (LibraryCard c in _cardByKey.Values) c.Selected = c.Key == key;
        }

        // ---------------------------------------------------------------- Arama ve yerleşim

        /// <summary>
        /// Büyük/küçük harf ve Türkçe karakter duyarsız karşılaştırma için metni sadeleştirir. tr-TR küçültme "I"→"ı", "İ"→"i" yapar
        /// (ToLowerInvariant "I"→"i" yapardı ve "ISIK" ile "ışık" eşleşmezdi); sonra ı,ş,ğ,ü,ö,ç ASCII karşılığına çevrilir.
        /// </summary>
        public static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            char[] chars = text.ToLower(Turkish).ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                switch (chars[i])
                {
                    case 'ı': chars[i] = 'i'; break;
                    case 'ş': chars[i] = 's'; break;
                    case 'ğ': chars[i] = 'g'; break;
                    case 'ü': chars[i] = 'u'; break;
                    case 'ö': chars[i] = 'o'; break;
                    case 'ç': chars[i] = 'c'; break;
                }
            }
            return new string(chars);
        }

        private void ApplyFilter(Section s)
        {
            string needle = Normalize(s.Search.Text.Trim());
            bool chips = s.Key == TabEffects;
            if (chips && needle.Length > 0 && _chip != ChipAll) { _chip = ChipAll; SyncChips(); }   // arama her zaman bütün efektlerde
            string only = chips && _chip != ChipAll ? _chip : null;
            s.Shown.Clear();
            HashSet<string> favorites = Favorites.Load();

            // Favoriler en üstte kendi grubunda (kart taşınır, kopyalanmaz); dosyada kalmış silinmiş kodların kartı olmadığı için görünmez
            var starred = new List<Entry>();
            var rest = new List<Entry>();
            string group = null;
            foreach (Entry e in s.All)
            {
                if (e.IsHeader) { group = e.Title; if (only == null) rest.Add(e); continue; }
                bool isFavorite = favorites.Contains(e.Key);
                if (e.Card != null) e.Card.Favorite = isFavorite;
                if (needle.Length > 0 && !Normalize(e.Title).Contains(needle) && !Normalize(e.Subtitle).Contains(needle)
                    && !Normalize(e.SearchText).Contains(needle)) continue;
                if (only != null)   // tek çip seçili: başlıksız düz liste (favoriler belgedeki sırayla)
                {
                    if (only == ChipFavorites ? isFavorite : group == (only == ChipMine ? UserGroup : only)) rest.Add(e);
                    continue;
                }
                (isFavorite ? starred : rest).Add(e);
            }
            if (starred.Count > 0 && s.FavoritesHeader != null)
            {
                s.Shown.Add(s.FavoritesHeader);
                s.Shown.AddRange(starred);
                if (s.RestHeader != null) rest.Insert(0, s.RestHeader);
            }
            Entry pendingHeader = null;
            foreach (Entry e in rest)
            {
                if (e.IsHeader) { pendingHeader = e; continue; }
                if (pendingHeader != null) { s.Shown.Add(pendingHeader); pendingHeader = null; }
                s.Shown.Add(e);
            }

            // Katlanmış grupların kartları listeden çıkar; arama yazılıyken her grup açık sayılır (kayıtlı durum durur)
            HashSet<string> collapsed = needle.Length > 0 ? new HashSet<string>() : CollapsedGroups.Load();
            bool hidden = false;
            for (int i = 0; i < s.Shown.Count; i++)
            {
                Entry e = s.Shown[i];
                if (e.IsHeader)
                {
                    hidden = collapsed.Contains(e.Group);
                    if (e.Header != null) e.Header.Collapsed = hidden;
                }
                else if (hidden) s.Shown.RemoveAt(i--);
            }
            if (chips)
            {
                bool none = s.Shown.Count == 0;
                s.Message.Visible = none;
                if (none) s.Message.Text = needle.Length > 0 ? UiText.T("shell.noMatch") : only == ChipFavorites ? UiText.T("shell.noFavorites") : UiText.T("shell.noMine");
            }
            LayoutSection(s);
            if (s == CurrentSection()) EnsureThumbs(s);
        }

        // ---------------------------------------------------------------- Favoriler (G81)

        private void ToggleFavorite(LibraryCard card)
        {
            bool hadFocus = card.Focused;
            Favorites.Toggle(card.Key);      // Changed → OnFavoritesChanged listeleri yeniden dizer
            if (hadFocus && card.Visible) card.Focus();
        }

        private void OnFavoritesChanged(object sender, EventArgs e)
        {
            foreach (Section s in _sections.Values) ApplyFilter(s);
        }

        /// <summary>Seçili sekmenin bölümü; "Geçişler" sekmesinde (kendi görünümü var) null.</summary>
        private Section CurrentSection()
        {
            Section s;
            return _sections.TryGetValue(TabKeys[_tab], out s) ? s : null;
        }

        private void LayoutSelected()
        {
            Section current = CurrentSection();
            if (current != null) LayoutSection(current);
        }

        /// <summary>Görünen girdileri ızgaraya dizer: 2 sütun (panel 480 px ve üstüyse 3).</summary>
        private void LayoutSection(Section s)
        {
            if (_layouting) return;
            Panel host = s.Host;
            if (host.Width <= 0 || s != CurrentSection()) return;
            _layouting = true;
            try
            {
                host.SuspendLayout();
                int pad = 0, gap = UiTheme.Space2;
                int usable = host.Width - UiTheme.ScrollBarSize - UiTheme.Space1 - 2 * pad;
                if (usable > 0)
                {
                    int cols = host.Width >= UiTheme.LibraryThreeColumnWidth ? 3 : 2;
                    int cardW = (usable - gap * (cols - 1)) / cols;
                    int y0 = host.AutoScrollPosition.Y;     // kaydırılmışsa negatif: çocuk konumları buna göre
                    int y = y0 + pad;
                    int col = 0, rowH = 0;

                    // Yalnız listede olmayanlar gizlenir: odaktaki kart/başlık bir an bile gizlenirse odağını kaybeder
                    var shown = new HashSet<Control>(s.Shown.Select(e => e.IsHeader ? (Control)e.Header : e.Card));
                    foreach (LibraryCard c in s.Cards.Values) if (!shown.Contains(c)) c.Visible = false;
                    foreach (CategoryHeader h in s.Headers) if (!shown.Contains(h)) h.Visible = false;

                    int order = 0;   // Tab sırası ekrandaki sırayla aynı
                    int extra = 0, at = -1;
                    foreach (Entry e in s.Shown)
                    {
                        at++;
                        if (e.IsHeader)
                        {
                            if (col > 0) { y += rowH + gap; col = 0; rowH = 0; }
                            CategoryHeader header = e.Header;
                            header.SetBounds(pad, y, usable, UiTheme.RowHeight - UiTheme.Space1);
                            header.TabIndex = order++;
                            header.Visible = true;
                            y += header.Height + UiTheme.Space1;
                        }
                        else
                        {
                            LibraryCard card = e.Card;
                            if (card == null) continue;
                            // Dar panelde adı tek satıra sığmayan kart varsa yalnız o sıra bir satır uzar
                            if (col == 0) extra = s.Shown.Skip(at).Take(cols).TakeWhile(x => !x.IsHeader).Any(x => x.Card != null && x.Card.NeedsTwoLines(cardW)) ? UiTheme.CardTextLineHeight : 0;
                            int h = LibraryCard.HeightFor(cardW, e.IsPack) + (e.IsPack ? 0 : extra);
                            card.SetBounds(pad + col * (cardW + gap), y, cardW, h);
                            card.TabIndex = order++;
                            card.Visible = true;
                            rowH = Math.Max(rowH, h);
                            if (++col >= cols) { y += rowH + gap; col = 0; rowH = 0; }
                        }
                    }
                    if (col > 0) y += rowH + gap;
                    host.AutoScrollMinSize = new Size(0, y - y0 + pad);
                }
                host.ResumeLayout(false);
            }
            finally { _layouting = false; }
        }

        // ---------------------------------------------------------------- Küçük resimler

        /// <summary>Küçük resim kaynağı (açık videonun karesi) ya da null (video yok → örnek kare). Değişince görünen kartlar yeniden istenir.</summary>
        public void SetThumbnailSource(ThumbnailSource source)
        {
            _source = source;
            _sourceBroken = false;
            _sourceVersion++;
            foreach (LibraryCard c in _cardByKey.Values) c.DropLoop();   // eski kaynaklı döngüler geçersiz
            EnsureThumbs(CurrentSection());
        }

        /// <summary>
        /// G98: videonun karesi çok karanlıksa kartlar örnek kareyle çizilir (siyah üstünde bütün efektler aynı görünür). Kaynak anı değişmez.
        /// </summary>
        public bool SourceTooDark
        {
            get { return _sourceTooDark; }
            set
            {
                if (_sourceTooDark == value) return;
                _sourceTooDark = value;
                foreach (LibraryCard c in _cardByKey.Values) { c.DropLoop(); c.RequestedVersion = -1; }
                EnsureThumbs(CurrentSection());
            }
        }

        /// <summary>Şimdiki küçük resim kaynağı (video yoksa null). Test/tanı için.</summary>
        public ThumbnailSource ThumbnailSourceNow { get { return _source; } }

        /// <summary>Kaynak kaç kez ayarlandı. Test/tanı için.</summary>
        public int ThumbSourceVersion { get { return _sourceVersion; } }

        /// <summary>Şimdiye kadar istenen durağan küçük resim sayısı. Test/tanı için.</summary>
        public int StillRequestCount { get { return _stillRequests; } }

        /// <summary>Kaynak kare okunamadığı için örnek kareye düşülen sayı. Test/tanı için.</summary>
        public int SourceFailureCount { get { return _sourceFailures; } }

        private ThumbnailSource SourceForRequest()
        {
            return _sourceBroken || _sourceTooDark ? null : _source;
        }

        /// <summary>Sekmenin görünen kartlarından kaynağı/boyutu eski kalanların durağan küçük resmini ister (eski resim yenisi gelene kadar görünür).</summary>
        private void EnsureThumbs(Section s)
        {
            if (_thumbs == null || s == null || !IsHandleCreated) return;
            foreach (Entry e in s.Shown)
            {
                if (e.IsHeader || e.Card == null || !e.Card.Visible || e.IsPack && e.Combo == null) continue;
                Size size = e.Card.ThumbRect.Size;
                if (e.Card.RequestedVersion == _sourceVersion && e.Card.RequestedSize == size) continue;
                RequestStill(e, e.Card, size);
            }
        }

        private void RequestStill(Entry e, LibraryCard card, Size size)
        {
            card.RequestedVersion = _sourceVersion;
            card.RequestedSize = size;
            _stillRequests++;
            _thumbs.Request(new ThumbnailRequest
            {
                Key = card.Key, EffectRef = e.EffectRef, Values = e.Values, Combo = e.Combo ?? StrongStill(e), Loop = false,
                Width = size.Width, Height = size.Height, Source = SourceForRequest()
            });
        }

        /// <summary>
        /// G98: yerleşik efektin durağan resmi, efektin EN BELİRGİN anında ve biraz güçlü çizilir; kartlar birbirinden ayırt edilsin diye.
        /// (Zarfın tepe anında sallanma/kayma gibi efektler tesadüfen sıfıra yakın olabiliyor, kart düz videoya benziyordu.)
        /// Tek efektlik kombo isteğidir: en belirgin kareyi motor seçer. Kullanıcı efekti ve ön ayar kendi değerleriyle, eskisi gibi çizilir.
        /// </summary>
        private JObject StrongStill(Entry e)
        {
            if (e.IsPack || e.Values != null || string.IsNullOrEmpty(e.EffectRef) || e.EffectRef.StartsWith("user/", StringComparison.Ordinal)) return null;
            var item = new JObject { ["effect"] = e.EffectRef, ["intensity"] = UiTheme.ThumbEffectIntensity };
            // Piksel ayarları 1080p'ye göredir: 100 px genişlikteki kartta 10 px'lik kayma yarım piksele iner ve görünmez. Kartta büyütülür.
            EffectDescriptor d = _effects == null ? null : _effects.Resolve(e.EffectRef);
            if (d != null)
            {
                var px = new JObject();
                foreach (EffectParam p in d.Params.Where(x => x.Unit == "px" && x.Default != 0))
                    px[p.Name] = Math.Max(p.Min, Math.Min(p.Max, p.Default * UiTheme.ThumbPixelBoost));
                item["params"] = px;
            }
            return ComboChips.FromPlacement(new JObject { ["items"] = new JArray(item) }, _effects);
        }

        private void RequestLoop(LibraryCard card)
        {
            Entry e = FindEntry(card.Key);
            if (_thumbs == null || e == null || e.IsPack && e.Combo == null) return;
            Size size = card.ThumbRect.Size;
            _thumbs.Request(new ThumbnailRequest
            {
                Key = card.Key, EffectRef = e.EffectRef, Values = e.Values, Combo = e.Combo, Loop = true,
                Width = size.Width, Height = size.Height, Source = SourceForRequest()
            });
        }

        // Render iş parçacığından gelir: UI'ya BeginInvoke ile geçer
        private void OnThumbReady(object sender, ThumbnailResult result)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => HandleThumb(result)));
            }
            catch (InvalidOperationException) { }   // form kapanıyor
        }

        private void HandleThumb(ThumbnailResult r)
        {
            if (IsDisposed) return;
            LibraryCard card;
            if (!_cardByKey.TryGetValue(r.Key ?? "", out card)) return;   // kart artık yok

            if (r.Error != null && r.SourceFailed && !_sourceBroken)
            {
                // Videonun karesi okunamadı: kartlar örnek kareye düşer (hata yazısı değil görüntü kalsın)
                _sourceBroken = true;
                _sourceFailures++;
                foreach (LibraryCard c in _cardByKey.Values) c.RequestedVersion = -1;
                EnsureThumbs(CurrentSection());
                if (r.Loop) RequestLoop(card);
                return;
            }
            if (r.Error != null && r.SourceFailed) return;   // zaten örnek kareye düşüldü; gecikmiş eski hata
            card.ApplyResult(r);
            if (card.IsPack && r.Loop && r.Error == null && !r.Partial) KeepComboLoop(card.Key);
        }

        /// <summary>Kombo döngüleri büyüktür: yalnız en son bakılan birkaç kartınki bellekte kalır (öteki karta yeniden gelinince yeniden çizilir).</summary>
        private void KeepComboLoop(string key)
        {
            _recentComboLoops.Remove(key);
            _recentComboLoops.Add(key);
            while (_recentComboLoops.Count > KeptComboLoops)
            {
                LibraryCard old;
                if (_cardByKey.TryGetValue(_recentComboLoops[0], out old)) old.DropLoop();
                _recentComboLoops.RemoveAt(0);
            }
        }

        /// <summary>Aramada çıkan kütüphane öğesi (efekt, preset ya da kombo).</summary>
        public sealed class SearchItem { public string Title, Extra; public TimelineDropData Data; }

        public IEnumerable<SearchItem> SearchItems()
        {
            return _sections.Values.SelectMany(s => s.All).Where(e => !e.IsHeader).Select(e => new SearchItem { Title = e.Title, Extra = e.Subtitle + " " + e.SearchText, Data = e.Data });
        }

        // ---------------------------------------------------------------- Test/tanı kancaları

        /// <summary>Sekmede görünen kartların başlıkları (grup başlıkları HARİÇ). Sekme: "efektler" | "presetler" | "paketler".</summary>
        public IList<string> VisibleTitles(string tab)
        {
            return Find(tab).Shown.Where(e => !e.IsHeader).Select(e => e.Title).ToList();
        }

        /// <summary>Sekmede başlığı olan grup başlığı denetimi (test: tıklamak ve katlı mı bakmak için); listede yoksa null.</summary>
        public CategoryHeader HeaderFor(string tab, string title)
        {
            Entry e = Find(tab).Shown.FirstOrDefault(x => x.IsHeader && x.Title == title);
            return e == null ? null : e.Header;
        }

        /// <summary>Sekmede görünen grup başlıkları (Efektler: kategoriler; favori varsa "Favoriler").</summary>
        public IList<string> VisibleGroups(string tab)
        {
            return Find(tab).Shown.Where(e => e.IsHeader).Select(e => e.Title).ToList();
        }

        public void SetSearch(string tab, string text)
        {
            Find(tab).Search.Text = text ?? "";   // TextChanged süzmeyi çalıştırır
        }

        /// <summary>Başlığı olan kartın sürükleme verisi (yoksa null).</summary>
        public TimelineDropData DataFor(string title)
        {
            foreach (Section s in _sections.Values)
                foreach (Entry e in s.All)
                    if (!e.IsHeader && e.Title == title) return e.Data;
            return null;
        }

        /// <summary>Çift tıkla aynı yol: sekmede başlığı olan karta "etkinleştir" der.</summary>
        public bool ActivateTitle(string tab, string title)
        {
            Entry e = Find(tab).All.FirstOrDefault(x => !x.IsHeader && x.Title == title);
            if (e == null) return false;
            RaiseActivated(e);
            return true;
        }

        /// <summary>Sekmede başlığı olan kartın denetimi (küçük resim durumu, hover döngüsü için); yoksa null.</summary>
        /// <summary>Efektin kart resmi (kartın; bırakılmaz); henüz hazır değilse null.</summary>
        internal Bitmap EffectStill(string code)
        {
            foreach (Section s in _sections.Values)
                foreach (LibraryCard c in s.Cards.Values)
                    if (c.HasStill && c.Data != null && c.Data.Kind == TimelineDropKind.Effect && c.Data.EffectRef == code) return c.Still;
            return null;
        }

        public LibraryCard CardFor(string tab, string title)
        {
            Entry e = Find(tab).All.FirstOrDefault(x => !x.IsHeader && x.Title == title);
            return e == null ? null : e.Card;
        }

        /// <summary>Sekmede küçük resmi gelmiş (durağan) kart sayısı.</summary>
        public int ThumbnailCount(string tab)
        {
            return Find(tab).Cards.Values.Count(c => c.HasStill);
        }

        public void SelectTab(string tab)
        {
            string key = tab == null ? null : tab.ToLowerInvariant();
            if (key != TabTransitions) Find(tab);   // geçersizse açıklayıcı hata
            int index = Array.IndexOf(TabKeys, key);
            if (index == _tab) return;
            _tab = index;
            ShowSelectedSection();
            var h = SelectedTabChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Bölüm değişti (sol şerit seçili düğmesini eşler).</summary>
        public event EventHandler SelectedTabChanged;

        /// <summary>G53: "Geçişler" sekmesinin görünümü (kartlar, arama; testler sürükleme konumunu buradan alır).</summary>
        public TransitionsView Transitions { get { return _transitions; } }

        public string SelectedTabKey
        {
            get { return TabKeys[_tab]; }
        }

        /// <summary>Sekmenin "kapalı/boş" mesajı (görünmüyorsa null).</summary>
        public string MessageText(string tab)
        {
            Section s = Find(tab);
            return s.Message.Visible ? s.Message.Text : null;
        }

        private Section Find(string tab)
        {
            Section s;
            if (tab == null || !_sections.TryGetValue(tab.ToLowerInvariant(), out s))
                throw new ArgumentException("Bilinmeyen sekme: '" + tab + "'. Geçerli: " + string.Join(", ", TabKeys) + ".");
            return s;
        }

        // ---------------------------------------------------------------- Kurulum ve etkileşim

        /// <summary>Bir denetimi, altında boşluk bırakan bir sarmalayıcıya koyar (Dock'lanan denetimlerde Margin yok sayılır).</summary>
        private static Panel Wrap(Control c, int height, int bottomGap)
        {
            var wrap = new Panel { Dock = DockStyle.Top, Height = height + bottomGap, Padding = new Padding(0, 0, 0, bottomGap) };
            c.Dock = DockStyle.Fill;
            wrap.Controls.Add(c);
            return wrap;
        }

        private void AddSection(string key)
        {
            var s = new Section { Key = key };
            s.Page = new Panel { Dock = DockStyle.Fill, Visible = false };
            s.Search = new RoundInputBox { Glyph = IconGlyphs.Search, PlaceholderText = UiText.T("library.searchPlaceholder"), AccessibleName = UiText.T("library.search") };
            s.Host = new ScrollHost { Dock = DockStyle.Fill, AutoScroll = true };
            s.Message = new Label
            {
                Dock = DockStyle.Top,
                Height = UiTheme.RowHeight * 2,
                ForeColor = UiTheme.MutedText,
                Padding = new Padding(UiTheme.SmallGap),
                Visible = false
            };

            s.Search.TextChanged += (sender, e) => ApplyFilter(s);
            s.Host.Resize += (sender, e) => { if (s == CurrentSection()) { LayoutSection(s); _resizeTimer.Stop(); _resizeTimer.Start(); } };

            // Dock sırası: Fill önce, Top'lar sonra (son eklenen en üstte)
            s.Page.Controls.Add(s.Host);
            s.Page.Controls.Add(s.Message);
            if (key != TabPacks)
            {
                s.Chips = new ChipBar { AccessibleName = UiText.T("shell.chips") };
                var chipWrap = Wrap(s.Chips, UiTheme.ChipHeight, UiTheme.Space2);
                s.Chips.Dock = DockStyle.Top;
                s.Chips.SizeChanged += (sender, e) => chipWrap.Height = s.Chips.Height + UiTheme.Space2;
                s.Chips.SelectionChanged += (sender, e) => { string chip = s.Chips.Selected; if (!_chipSync) BeginInvoke(new Action(() => { SyncChips(); OnChip(chip); })); };
                s.Page.Controls.Add(chipWrap);
            }
            s.Page.Controls.Add(Wrap(s.Search, UiTheme.ControlHeight, UiTheme.Space2));
            _sections[key] = s;   // Controls.Add yerleşimi tetikler (Resize olayları): önce kaydol
            Controls.Add(s.Page);
        }

        private void ShowSelectedSection()
        {
            Section current = CurrentSection();
            foreach (Section s in _sections.Values) s.Page.Visible = s == current;
            _transitions.Visible = current == null;   // G53: "Geçişler" sekmesi
            _newEffectWrap.Visible = current != null && current.Chips != null;
            if (current == null) { PerformLayout(); return; }
            PerformLayout();
            current.Page.PerformLayout();
            LayoutSection(current);
            EnsureThumbs(current);
        }

        /// <summary>Sağ tıklanan efekt kartını seçer; kullanıcı efektiyse UiText.T("library.editCode"), yerleşikse UiText.T("library.editCopy") gösterir.</summary>
        private void ShowEffectMenu(LibraryCard card, Point screen)
        {
            if (_library == null || !card.Key.StartsWith(TabEffects + "|", StringComparison.Ordinal)) return;
            Entry entry = FindEntry(card.Key);
            if (entry == null || entry.Data == null || entry.Data.EffectRef == null) return;
            _menuEffectRef = entry.Data.EffectRef;
            bool isUser = _menuEffectRef.StartsWith("user/", StringComparison.Ordinal);
            _editMenuItem.Visible = isUser;
            _copyMenuItem.Visible = !isUser;
            _effectMenu.Show(screen);
        }

        private void RaiseActivated(Entry entry)
        {
            var handler = Activated;
            if (handler != null) handler(this, new LibraryActivateEventArgs { Data = entry.Data });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke(new Action(() => { if (!IsDisposed) { LayoutSelected(); EnsureThumbs(CurrentSection()); } }));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Favorites.Changed -= OnFavoritesChanged;
                if (_thumbs != null) { _thumbs.Ready -= OnThumbReady; _thumbs = null; }
                _resizeTimer.Dispose();
                _effectMenu.Dispose();
                _newComboTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
