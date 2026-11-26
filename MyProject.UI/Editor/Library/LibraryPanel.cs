using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI.Controls;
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
    /// Sol kütüphane paneli: "Efektler", "Presetler", "Paketler" sekmeleri (SegmentedTabs); her sekmede arama kutusu ve kart ızgarası.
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

        private const string UserGroup = "Benim efektlerim";
        private const int ResizeDebounceMs = 120;
        private static readonly string[] TabKeys = { TabEffects, TabPresets, TabPacks, TabTransitions };
        private static readonly CultureInfo Turkish = new CultureInfo("tr-TR");

        /// <summary>Listedeki bir satır: grup başlığı ya da kart.</summary>
        private sealed class Entry
        {
            public bool IsHeader;
            public string Title;
            public string Subtitle;
            public string Tip;
            public Color Strip;
            public TimelineDropData Data;
            public string Key;
            public string Signature;
            public string EffectRef;
            public JObject Values;          // presetin {"params","envelope"} değerleri; efekt kartında null (varsayılanlar)
            public bool IsPack;
            public IList<PackStripItem> StripItems;
            public LibraryCard Card;
            public Label Header;            // yalnız grup başlığı girdisinde
        }

        /// <summary>Bir sekmenin tüm parçaları.</summary>
        private sealed class Section
        {
            public string Key;
            public Panel Page;
            public RoundInputBox Search;
            public Panel Host;
            public Label Message;
            public List<Entry> All = new List<Entry>();
            public List<Entry> Shown = new List<Entry>();
            public Dictionary<string, LibraryCard> Cards = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
            public List<Label> Headers = new List<Label>();
        }

        /// <summary>Kartların durduğu kaydırma alanı: Panel odak alamaz, tekerlek de odaktaki denetime gider; bu alan odak alabilir (Tab'a girmez).</summary>
        private sealed class ScrollHost : Panel
        {
            public ScrollHost()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = false;
            }
        }

        private readonly SegmentedTabs _tabs = new SegmentedTabs();
        private readonly TransitionsView _transitions = new TransitionsView();   // G53
        private readonly Dictionary<string, Section> _sections = new Dictionary<string, Section>();
        private readonly Dictionary<string, LibraryCard> _cardByKey = new Dictionary<string, LibraryCard>(StringComparer.Ordinal);
        private readonly RoundButton _newEffectButton = new RoundButton { Text = "+ Yeni efekt…", Kind = ButtonKind.Secondary, Dock = DockStyle.Fill, Visible = false };
        private Panel _newEffectWrap;
        private readonly ContextMenuStrip _effectMenu = new ContextMenuStrip();
        private readonly ToolStripMenuItem _editMenuItem = new ToolStripMenuItem("Kodu düzenle…");
        private readonly ToolStripMenuItem _copyMenuItem = new ToolStripMenuItem("Kopyasını düzenle…");
        private readonly Timer _resizeTimer = new Timer { Interval = ResizeDebounceMs };
        private string _menuEffectRef;
        private bool _layouting;
        private string _selectedKey;

        private IEffectSource _effects;
        private IEditorLibrary _library;

        // Küçük resimler
        private ThumbnailRenderer _thumbs;
        private ThumbnailSource _source;
        private bool _sourceBroken;
        private int _sourceVersion;
        private int _stillRequests;
        private int _sourceFailures;

        public LibraryPanel()
        {
            BackColor = UiTheme.Surface;
            Padding = new Padding(UiTheme.Space1, UiTheme.Space2, UiTheme.Space1, UiTheme.Space2);

            AddSection(TabEffects);
            AddSection(TabPresets);
            AddSection(TabPacks);

            // Efekt yazma: "+ Yeni efekt…" ve efekt kartı sağ tık menüsü. Panel DB bilmez; yalnız olay çıkarır, işi form yapar.
            _newEffectButton.AccessibleName = "Yeni efekt";
            _newEffectButton.Click += (s, e) => RequestNewEffect();
            _newEffectWrap = Wrap(_newEffectButton, UiTheme.ControlHeight, UiTheme.Space2);
            _newEffectWrap.Visible = false;
            var effectsPage = _sections[TabEffects].Page;
            effectsPage.Controls.Add(_newEffectWrap);   // Search'ten sonra eklenir → Dock sırasında en üstte

            _effectMenu.Items.Add(_editMenuItem);
            _effectMenu.Items.Add(_copyMenuItem);
            ThemeToolStripRenderer.Style(_effectMenu);
            _editMenuItem.Click += (s, e) => RequestEdit(_menuEffectRef);
            _copyMenuItem.Click += (s, e) => RequestCopy(_menuEffectRef);

            _tabs.Dock = DockStyle.Top;
            _tabs.Height = UiTheme.ControlHeight + 2 * (UiTheme.FocusRingWidth + UiTheme.FocusRingGap);
            _tabs.AccessibleName = "Kütüphane sekmeleri";
            _tabs.Items.Add(UiTerms.EditorTabEffects);
            _tabs.Items.Add(UiTerms.EditorTabPresets);
            _tabs.Items.Add(UiTerms.EditorTabCombos);
            _tabs.Items.Add(UiTerms.EditorTabTransitions);   // G53
            Controls.Add(_transitions);
            var tabsWrap = Wrap(_tabs, _tabs.Height, UiTheme.Space2);
            Controls.Add(tabsWrap);
            tabsWrap.SendToBack();   // Dock sırası: Fill'ler önce, bu en üstte
            _tabs.SelectedIndexChanged += (s, e) => ShowSelectedSection();

            _resizeTimer.Tick += (s, e) => { _resizeTimer.Stop(); LayoutSelected(); EnsureThumbs(CurrentSection()); };
            ShowSelectedSection();
        }

        /// <summary>
        /// G47: dört sekme başlığının KIRPILMADAN sığdığı panel genişliği. Panel UiTheme.SidePanelWidth'te kalır (genişletmek 1280 px'te
        /// oynatma çubuğunun düğme yazılarını kırpıyordu); bunun yerine başlıklar kısadır (UiTerms.EditorTab*). Test bunu okur.
        /// </summary>
        public int PreferredWidth { get { return _tabs.PreferredWidth + Padding.Horizontal; } }

        /// <summary>"+ Yeni efekt…" düğmesine basıldı.</summary>
        public event EventHandler NewEffectRequested;

        /// <summary>Kullanıcı efekti kartında "Kodu düzenle…"; değer "user/&lt;code&gt;".</summary>
        public event EventHandler<string> EditEffectRequested;

        /// <summary>Yerleşik efekt kartında "Kopyasını düzenle…"; değer "shake" gibi yerleşik kod.</summary>
        public event EventHandler<string> CopyEffectRequested;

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

        /// <summary>"+ Yeni efekt…" düğmesi görünüyor mu? (Kütüphane yoksa gizli.)</summary>
        public bool NewEffectButtonVisible { get { return _newEffectButton.Visible; } }

        /// <summary>Efekt kartının sağ tık menüsünde çıkan başlık ("Kodu düzenle…" | "Kopyasını düzenle…"); menü yoksa null.</summary>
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
            _newEffectWrap.Visible = _library != null;
            LoadEffects();
            LoadPresets();
            LoadPacks();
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
                string name = d != null ? d.Meta.Name : code;
                string category = d != null ? d.Meta.Category : null;
                bool isUser = code.StartsWith("user/", StringComparison.Ordinal);
                string group = isUser ? UserGroup : EffectCategories.Normalize(category);
                List<Entry> list;
                if (!groups.TryGetValue(group, out list)) groups[group] = list = new List<Entry>();
                list.Add(new Entry
                {
                    Title = name,
                    Subtitle = code,
                    Tip = d != null && !string.IsNullOrEmpty(d.Meta.Description) ? d.Meta.Description : name,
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
                    string effectName = d != null ? d.Meta.Name : p.EffectRef;
                    var values = new JObject
                    {
                        ["params"] = p.Params != null ? p.Params.DeepClone() : new JObject()
                    };
                    if (p.Envelope != null) values["envelope"] = p.Envelope.DeepClone();
                    s.All.Add(new Entry
                    {
                        Title = p.Name,
                        Subtitle = effectName,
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
                s.Message.Text = "Henüz preset yok. Bir efekti seçip \"Preset olarak kaydet\" deyin.";
            }
            catch (Exception ex)
            {
                s.Message.Visible = true;
                s.Message.Text = "Presetler yüklenemedi: " + ex.Message;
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
                    string info = p.ItemCount + " öğe · " + (p.TotalMs / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " sn";
                    var strip = new List<PackStripItem>();
                    if (p.Items != null)
                        foreach (PackItemInfo it in p.Items)
                        {
                            EffectDescriptor d = _effects != null && it.EffectRef != null ? _effects.Resolve(it.EffectRef) : null;
                            strip.Add(new PackStripItem { OffsetMs = it.OffsetMs, DurationMs = it.DurationMs, Color = UiTheme.CategoryColor(d != null ? d.Meta.Category : null) });
                        }
                    s.All.Add(new Entry
                    {
                        Title = p.Name,
                        Subtitle = info,
                        Tip = p.Name + " · " + info,
                        Strip = UiTheme.TimelinePackLine,
                        Data = new TimelineDropData { Kind = TimelineDropKind.Pack, PackId = p.PackId, Title = p.Name },
                        Key = TabPacks + "|" + p.PackId.ToString(CultureInfo.InvariantCulture),
                        Signature = p.Name + "\u0001" + info + "\u0001" + string.Join(";", strip.Select(x => x.OffsetMs + "/" + x.DurationMs + "/" + x.Color.ToArgb())),
                        IsPack = true,
                        StripItems = strip
                    });
                }
                s.Message.Visible = s.All.Count == 0;
                s.Message.Text = UiTerms.EditorNoComboYet;
            }
            catch (Exception ex)
            {
                s.Message.Visible = true;
                s.Message.Text = UiTerms.CombosLoadFailed + ex.Message;
            }
        }

        private static void ShowClosed(Section s)
        {
            s.Message.Text = "Kütüphane bu modda kapalı";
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

            foreach (Label h in s.Headers) { s.Host.Controls.Remove(h); h.Dispose(); }
            s.Headers.Clear();
            foreach (Entry e in s.All)
            {
                if (!e.IsHeader) continue;
                var label = new Label
                {
                    Text = e.Title,
                    AutoSize = false,
                    Font = UiTheme.BoldFont,
                    ForeColor = UiTheme.MutedText,
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    Visible = false
                };
                s.Host.Controls.Add(label);
                s.Headers.Add(label);
                e.Header = label;
            }
            s.Host.ResumeLayout(false);
        }

        private LibraryCard CreateCard(Section s, Entry e)
        {
            var card = new LibraryCard
            {
                Key = e.Key,
                Signature = e.Signature,
                IsPack = e.IsPack,
                StripItems = e.StripItems,
                RequestedVersion = -1,
                Visible = false,
                AccessibleName = e.Title
            };
            card.CardClicked += (sender, args) => SelectCard(card.Key);
            card.CardActivated += (sender, args) => { var entry = FindEntry(card.Key); if (entry != null) RaiseActivated(entry); };
            card.ContextRequested += (sender, screen) => ShowEffectMenu(card, screen);
            card.LoopNeeded += (sender, args) => RequestLoop(card);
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
            s.Shown.Clear();
            Entry pendingHeader = null;
            foreach (Entry e in s.All)
            {
                if (e.IsHeader) { pendingHeader = e; continue; }
                if (needle.Length > 0 && !Normalize(e.Title).Contains(needle) && !Normalize(e.Subtitle).Contains(needle)) continue;
                if (pendingHeader != null) { s.Shown.Add(pendingHeader); pendingHeader = null; }
                s.Shown.Add(e);
            }
            LayoutSection(s);
            if (s == CurrentSection()) EnsureThumbs(s);
        }

        /// <summary>Seçili sekmenin bölümü; "Geçişler" sekmesinde (kendi görünümü var) null.</summary>
        private Section CurrentSection()
        {
            int i = Math.Max(0, _tabs.SelectedIndex);
            Section s;
            return _sections.TryGetValue(TabKeys[i], out s) ? s : null;
        }

        private void LayoutSelected()
        {
            Section current = CurrentSection();
            if (current != null) LayoutSection(current);
        }

        /// <summary>Görünen girdileri ızgaraya dizer: Efektler/Presetler 2 sütun (panel 480 px ve üstüyse 3), Paketler tek sütun.</summary>
        private void LayoutSection(Section s)
        {
            if (_layouting) return;
            Panel host = s.Host;
            if (host.Width <= 0 || s != CurrentSection()) return;
            _layouting = true;
            try
            {
                host.SuspendLayout();
                int pad = UiTheme.Space1, gap = UiTheme.Space1;
                int usable = host.Width - UiTheme.ScrollBarAllowance - 2 * pad;
                if (usable > 0)
                {
                    int cols = s.Key == TabPacks ? 1 : (host.Width >= UiTheme.LibraryThreeColumnWidth ? 3 : 2);
                    int cardW = (usable - gap * (cols - 1)) / cols;
                    int y0 = host.AutoScrollPosition.Y;     // kaydırılmışsa negatif: çocuk konumları buna göre
                    int y = y0 + pad;
                    int col = 0, rowH = 0;

                    foreach (LibraryCard c in s.Cards.Values) c.Visible = false;
                    foreach (Label h in s.Headers) h.Visible = false;

                    foreach (Entry e in s.Shown)
                    {
                        if (e.IsHeader)
                        {
                            if (col > 0) { y += rowH + gap; col = 0; rowH = 0; }
                            Label label = e.Header;
                            label.SetBounds(pad, y, usable, UiTheme.RowHeight - UiTheme.Space1);
                            label.Visible = true;
                            y += label.Height + UiTheme.Space1;
                        }
                        else
                        {
                            LibraryCard card = e.Card;
                            if (card == null) continue;
                            int h = LibraryCard.HeightFor(cardW, e.IsPack);
                            card.SetBounds(pad + col * (cardW + gap), y, cardW, h);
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
            return _sourceBroken ? null : _source;
        }

        /// <summary>Sekmenin görünen kartlarından kaynağı/boyutu eski kalanların durağan küçük resmini ister (eski resim yenisi gelene kadar görünür).</summary>
        private void EnsureThumbs(Section s)
        {
            if (_thumbs == null || s == null || !IsHandleCreated) return;
            foreach (Entry e in s.Shown)
            {
                if (e.IsHeader || e.IsPack || e.Card == null || !e.Card.Visible) continue;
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
                Key = card.Key, EffectRef = e.EffectRef, Values = e.Values, Loop = false,
                Width = size.Width, Height = size.Height, Source = SourceForRequest()
            });
        }

        private void RequestLoop(LibraryCard card)
        {
            Entry e = FindEntry(card.Key);
            if (_thumbs == null || e == null || e.IsPack) return;
            Size size = card.ThumbRect.Size;
            _thumbs.Request(new ThumbnailRequest
            {
                Key = card.Key, EffectRef = e.EffectRef, Values = e.Values, Loop = true,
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
        }

        // ---------------------------------------------------------------- Test/tanı kancaları

        /// <summary>Sekmede görünen kartların başlıkları (grup başlıkları HARİÇ). Sekme: "efektler" | "presetler" | "paketler".</summary>
        public IList<string> VisibleTitles(string tab)
        {
            return Find(tab).Shown.Where(e => !e.IsHeader).Select(e => e.Title).ToList();
        }

        /// <summary>Sekmede görünen grup başlıkları (yalnız Efektler sekmesinde dolu).</summary>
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
            if (tab != null && tab.ToLowerInvariant() == TabTransitions) { _tabs.SelectedIndex = Array.IndexOf(TabKeys, TabTransitions); return; }
            Find(tab);   // geçersizse açıklayıcı hata
            _tabs.SelectedIndex = Array.IndexOf(TabKeys, tab.ToLowerInvariant());
        }

        /// <summary>G53: "Geçişler" sekmesinin görünümü (kartlar, arama; testler sürükleme konumunu buradan alır).</summary>
        public TransitionsView Transitions { get { return _transitions; } }

        public string SelectedTabKey
        {
            get { return TabKeys[Math.Max(0, _tabs.SelectedIndex)]; }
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
            s.Search = new RoundInputBox { PlaceholderText = "Ara…", AccessibleName = "Ara" };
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
            s.Page.Controls.Add(Wrap(s.Search, UiTheme.ControlHeight, UiTheme.Space2));
            _sections[key] = s;   // Controls.Add yerleşimi tetikler (Resize olayları): önce kaydol
            Controls.Add(s.Page);
        }

        private void ShowSelectedSection()
        {
            Section current = CurrentSection();
            foreach (Section s in _sections.Values) s.Page.Visible = s == current;
            _transitions.Visible = current == null;   // G53: "Geçişler" sekmesi
            if (current == null) { PerformLayout(); return; }
            PerformLayout();
            current.Page.PerformLayout();
            LayoutSection(current);
            EnsureThumbs(current);
        }

        /// <summary>Sağ tıklanan efekt kartını seçer; kullanıcı efektiyse "Kodu düzenle…", yerleşikse "Kopyasını düzenle…" gösterir.</summary>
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
                if (_thumbs != null) { _thumbs.Ready -= OnThumbReady; _thumbs = null; }
                _resizeTimer.Dispose();
                _effectMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
