using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>Kütüphane kartına çift tıklandı: oynatma kafasına eklenecek öğe.</summary>
    public sealed class LibraryActivateEventArgs : EventArgs
    {
        public TimelineDropData Data;
    }

    /// <summary>
    /// Sol kütüphane paneli: "Efektler", "Presetler", "Paketler" sekmeleri; her sekmede arama kutusu ve kartlar.
    /// Karta ÇİFT TIK = Activated olayı (form oynatma kafasına ekler); karttan SÜRÜKLE = zaman çizgisine bırakılacak
    /// TimelineDropData (ne bırakıldığı veri nesnesinde, nereye bırakıldığı zaman çizgisinde; ikisini form birleştirir).
    /// İş mantığı ve veritabanı yok: veriyi IEffectSource ve IEditorLibrary verir.
    /// </summary>
    public class LibraryPanel : UserControl
    {
        public const string TabEffects = "efektler";
        public const string TabPresets = "presetler";
        public const string TabPacks = "paketler";

        private const string UserGroup = "Benim efektlerim";
        private const string OtherGroup = "Diğer";
        private static readonly string[] GroupOrder = { "Darbe", "Renk", "Bozulma", "Doku", "Çerçeve" };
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
        }

        /// <summary>Bir sekmenin tüm parçaları.</summary>
        private sealed class Section
        {
            public string Key;
            public TabPage Page;
            public TextBox Search;
            public ListBox List;
            public Label Message;
            public List<Entry> All = new List<Entry>();
        }

        private readonly TabControl _tabs = new TabControl();
        private readonly Dictionary<string, Section> _sections = new Dictionary<string, Section>();
        private readonly ToolTip _tip = new ToolTip();

        private readonly Button _newEffectButton = new Button { Text = "+ Yeni efekt…", Dock = DockStyle.Top, Height = UiTheme.ButtonHeight, Visible = false };
        private readonly ContextMenuStrip _effectMenu = new ContextMenuStrip();
        private readonly ToolStripMenuItem _editMenuItem = new ToolStripMenuItem("Kodu düzenle…");
        private readonly ToolStripMenuItem _copyMenuItem = new ToolStripMenuItem("Kopyasını düzenle…");
        private string _menuEffectRef;

        private IEffectSource _effects;
        private IEditorLibrary _library;
        private int _downIndex = -1;
        private Point _downPoint;
        private int _tipIndex = -1;

        public LibraryPanel()
        {
            Padding = new Padding(UiTheme.SmallGap);
            _tabs.Dock = DockStyle.Fill;
            AddSection(TabEffects, "Efektler");
            AddSection(TabPresets, "Presetler");
            AddSection(TabPacks, "Paketler");
            Controls.Add(_tabs);

            // Efekt yazma: "+ Yeni efekt…" ve efekt kartı sağ tık menüsü. Panel DB bilmez; yalnız olay çıkarır, işi form yapar.
            _newEffectButton.Click += (s, e) => RequestNewEffect();
            _sections[TabEffects].Page.Controls.Add(_newEffectButton);   // son eklenen Top en üstte durur
            _effectMenu.Items.Add(_editMenuItem);
            _effectMenu.Items.Add(_copyMenuItem);
            _editMenuItem.Click += (s, e) => RequestEdit(_menuEffectRef);
            _copyMenuItem.Click += (s, e) => RequestCopy(_menuEffectRef);
        }

        /// <summary>"+ Yeni efekt…" düğmesine basıldı.</summary>
        public event EventHandler NewEffectRequested;

        /// <summary>Kullanıcı efekti kartında "Kodu düzenle…"; değer "user/&lt;code&gt;".</summary>
        public event EventHandler<string> EditEffectRequested;

        /// <summary>Yerleşik efekt kartında "Kopyasını düzenle…"; değer "shake" gibi yerleşik kod.</summary>
        public event EventHandler<string> CopyEffectRequested;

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

        /// <summary>Çift tık: karttaki öğeyi oynatma kafasına ekle.</summary>
        public event EventHandler<LibraryActivateEventArgs> Activated;

        public TabControl Tabs { get { return _tabs; } }

        public void Attach(IEffectSource effects, IEditorLibrary library)
        {
            _effects = effects;
            _library = library;
            Reload();
        }

        // ---------------------------------------------------------------- Veri

        /// <summary>Üç listeyi kaynaktan yeniden okur; arama metinleri korunur.</summary>
        public void Reload()
        {
            _newEffectButton.Visible = _library != null;
            LoadEffects();
            LoadPresets();
            LoadPacks();
            foreach (Section s in _sections.Values) ApplyFilter(s);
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
                string name = d != null ? d.Meta.Name : code;
                string category = d != null ? d.Meta.Category : null;
                bool isUser = code.StartsWith("user/", StringComparison.Ordinal);
                string group = isUser ? UserGroup : (GroupOrder.Contains(category) ? category : OtherGroup);
                List<Entry> list;
                if (!groups.TryGetValue(group, out list)) groups[group] = list = new List<Entry>();
                list.Add(new Entry
                {
                    Title = name,
                    Subtitle = code,
                    Tip = d != null && !string.IsNullOrEmpty(d.Meta.Description) ? d.Meta.Description : name,
                    Strip = UiTheme.CategoryColor(category),
                    Data = new TimelineDropData { Kind = TimelineDropKind.Effect, EffectRef = code, Title = name }
                });
            }
            foreach (string group in GroupOrder.Concat(new[] { OtherGroup, UserGroup }))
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
                    s.All.Add(new Entry
                    {
                        Title = p.Name,
                        Subtitle = effectName,
                        Tip = p.Name + " · " + effectName,
                        Strip = UiTheme.CategoryColor(d != null ? d.Meta.Category : null),
                        Data = new TimelineDropData { Kind = TimelineDropKind.Preset, PresetId = p.PresetId, EffectRef = p.EffectRef, Title = p.Name }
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
                    s.All.Add(new Entry
                    {
                        Title = p.Name,
                        Subtitle = info,
                        Tip = p.Name + " · " + info,
                        Strip = UiTheme.TimelinePackLine,
                        Data = new TimelineDropData { Kind = TimelineDropKind.Pack, PackId = p.PackId, Title = p.Name }
                    });
                }
                s.Message.Visible = s.All.Count == 0;
                s.Message.Text = "Henüz paket yok. Paketlerim ekranından oluşturabilirsiniz.";
            }
            catch (Exception ex)
            {
                s.Message.Visible = true;
                s.Message.Text = "Paketler yüklenemedi: " + ex.Message;
            }
        }

        private static void ShowClosed(Section s)
        {
            s.Message.Text = "Kütüphane bu modda kapalı";
            s.Message.Visible = true;
        }

        // ---------------------------------------------------------------- Arama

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
            var shown = new List<Entry>();
            Entry pendingHeader = null;
            foreach (Entry e in s.All)
            {
                if (e.IsHeader) { pendingHeader = e; continue; }
                if (needle.Length > 0 && !Normalize(e.Title).Contains(needle) && !Normalize(e.Subtitle).Contains(needle)) continue;
                if (pendingHeader != null) { shown.Add(pendingHeader); pendingHeader = null; }
                shown.Add(e);
            }
            s.List.BeginUpdate();
            s.List.Items.Clear();
            foreach (Entry e in shown) s.List.Items.Add(e);
            s.List.EndUpdate();
        }

        // ---------------------------------------------------------------- Test/tanı kancaları

        /// <summary>Sekmede görünen kartların başlıkları (grup başlıkları HARİÇ). Sekme: "efektler" | "presetler" | "paketler".</summary>
        public IList<string> VisibleTitles(string tab)
        {
            return Find(tab).List.Items.Cast<Entry>().Where(e => !e.IsHeader).Select(e => e.Title).ToList();
        }

        /// <summary>Sekmede görünen grup başlıkları (yalnız Efektler sekmesinde dolu).</summary>
        public IList<string> VisibleGroups(string tab)
        {
            return Find(tab).List.Items.Cast<Entry>().Where(e => e.IsHeader).Select(e => e.Title).ToList();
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

        public void SelectTab(string tab)
        {
            _tabs.SelectedTab = Find(tab).Page;
        }

        public string SelectedTabKey
        {
            get { return _sections.Values.First(s => s.Page == _tabs.SelectedTab).Key; }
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
                throw new ArgumentException("Bilinmeyen sekme: '" + tab + "'. Geçerli: efektler, presetler, paketler.");
            return s;
        }

        // ---------------------------------------------------------------- Kurulum ve etkileşim

        private void AddSection(string key, string title)
        {
            var s = new Section { Key = key, Page = new TabPage(title) };
            s.Search = new TextBox { Dock = DockStyle.Top };
            s.List = new ListBox
            {
                Dock = DockStyle.Fill,
                DrawMode = DrawMode.OwnerDrawVariable,
                IntegralHeight = false,
                BorderStyle = BorderStyle.None,
                BackColor = UiTheme.Surface
            };
            s.Message = new Label
            {
                Dock = DockStyle.Top,
                Height = UiTheme.RowHeight * 2,
                ForeColor = UiTheme.MutedText,
                Padding = new Padding(UiTheme.SmallGap),
                Visible = false
            };

            s.Search.TextChanged += (sender, e) => ApplyFilter(s);
            s.List.MeasureItem += (sender, e) =>
            {
                var entry = (Entry)s.List.Items[e.Index];
                e.ItemHeight = entry.IsHeader ? UiTheme.RowHeight : UiTheme.CardHeight;
            };
            s.List.DrawItem += (sender, e) => DrawEntry(s.List, e);
            s.List.MouseDown += (sender, e) =>
            {
                _downIndex = e.Button == MouseButtons.Left ? s.List.IndexFromPoint(e.Location) : -1;
                _downPoint = e.Location;
            };
            s.List.MouseMove += (sender, e) => OnListMouseMove(s, e);
            s.List.MouseUp += (sender, e) =>
            {
                _downIndex = -1;
                if (e.Button == MouseButtons.Right && s.Key == TabEffects) ShowEffectMenu(s, e.Location);
            };
            s.List.MouseDoubleClick += (sender, e) =>
            {
                int index = s.List.IndexFromPoint(e.Location);
                if (index < 0) return;
                var entry = (Entry)s.List.Items[index];
                if (!entry.IsHeader) RaiseActivated(entry);
            };

            // Dock sırası: Fill önce, Top'lar sonra (son eklenen en üstte)
            s.Page.Controls.Add(s.List);
            s.Page.Controls.Add(s.Message);
            s.Page.Controls.Add(s.Search);
            _tabs.TabPages.Add(s.Page);
            _sections[key] = s;
        }

        /// <summary>Sağ tıklanan efekt kartını seçer; kullanıcı efektiyse "Kodu düzenle…", yerleşikse "Kopyasını düzenle…" gösterir.</summary>
        private void ShowEffectMenu(Section s, Point where)
        {
            if (_library == null) return;
            int index = s.List.IndexFromPoint(where);
            if (index < 0) return;
            var entry = (Entry)s.List.Items[index];
            if (entry.IsHeader || entry.Data == null || entry.Data.EffectRef == null) return;
            s.List.SelectedIndex = index;
            _menuEffectRef = entry.Data.EffectRef;
            bool isUser = _menuEffectRef.StartsWith("user/", StringComparison.Ordinal);
            _editMenuItem.Visible = isUser;
            _copyMenuItem.Visible = !isUser;
            _effectMenu.Show(s.List, where);
        }

        private void OnListMouseMove(Section s, MouseEventArgs e)
        {
            int hover = s.List.IndexFromPoint(e.Location);
            if (hover != _tipIndex)
            {
                _tipIndex = hover;
                var hovered = hover >= 0 ? (Entry)s.List.Items[hover] : null;
                _tip.SetToolTip(s.List, hovered != null && !hovered.IsHeader ? hovered.Tip : "");
            }

            if (_downIndex < 0 || (e.Button & MouseButtons.Left) == 0) return;
            Size drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - _downPoint.X) < drag.Width && Math.Abs(e.Y - _downPoint.Y) < drag.Height) return;

            int index = _downIndex;
            _downIndex = -1;   // bir basışta tek sürükleme
            if (index >= s.List.Items.Count) return;
            var entry = (Entry)s.List.Items[index];
            if (entry.IsHeader) return;
            var data = new DataObject();
            data.SetData(typeof(TimelineDropData), entry.Data);
            s.List.DoDragDrop(data, DragDropEffects.Copy);
        }

        private void RaiseActivated(Entry entry)
        {
            var handler = Activated;
            if (handler != null) handler(this, new LibraryActivateEventArgs { Data = entry.Data });
        }

        private static void DrawEntry(ListBox list, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var entry = (Entry)list.Items[e.Index];
            Rectangle r = e.Bounds;
            using (var back = new SolidBrush(UiTheme.Surface)) e.Graphics.FillRectangle(back, r);

            if (entry.IsHeader)
            {
                TextRenderer.DrawText(e.Graphics, entry.Title, UiTheme.BoldFont, r, UiTheme.MutedText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }

            bool selected = (e.State & DrawItemState.Selected) != 0;
            Rectangle card = Rectangle.Inflate(r, -UiTheme.SmallGap / 2, -UiTheme.SmallGap / 2);
            using (var cardBrush = new SolidBrush(selected ? UiTheme.CardSelectedBackground : UiTheme.Background)) e.Graphics.FillRectangle(cardBrush, card);
            using (var strip = new SolidBrush(entry.Strip)) e.Graphics.FillRectangle(strip, new Rectangle(card.X, card.Y, UiTheme.CardStripWidth, card.Height));

            Color text = selected ? UiTheme.CardSelectedText : UiTheme.Text;
            Color muted = selected ? UiTheme.CardSelectedText : UiTheme.MutedText;
            int left = card.X + UiTheme.CardStripWidth + UiTheme.Gap;
            int half = card.Height / 2;
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(e.Graphics, entry.Title, UiTheme.BoldFont, new Rectangle(left, card.Y, card.Right - left, half), text, flags);
            TextRenderer.DrawText(e.Graphics, entry.Subtitle ?? "", UiTheme.BodyFont, new Rectangle(left, card.Y + half, card.Right - left, half), muted, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _tip.Dispose(); _effectMenu.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
