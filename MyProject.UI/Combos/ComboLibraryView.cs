using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Packs;
using MyProject.UI.Settings;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Combos
{
    /// <summary>
    /// G89 Kütüphanem › Kombolar: tablo yerine canlı kart ızgarası (editördeki kartın büyüğü). Kartta "…" (ya da sağ tık): ad değiştir, kopyala, dışa aktar, sil;
    /// eski preset listesi kombosunda ayrıca "Gelişmiş düzenle…" (PackEditForm). Kural ve doğrulama PackService'te; görünüm yalnız çağırır ve sonucu yazar.
    /// </summary>
    public class ComboLibraryView : UserControl
    {
        private const int SearchDelayMs = 300;

        private readonly PackService _service = new PackService();
        private readonly PackExchangeService _exchange = new PackExchangeService();
        private readonly IEffectSource _effects = EditorEffectSource.Create();
        private readonly ThumbnailRenderer _thumbs;
        private readonly Label _count = new Label();
        private readonly RoundButton _import = new RoundButton { Kind = ButtonKind.Secondary, Name = "comboImport" };
        private readonly SmoothScrollPanel _grid = new SmoothScrollPanel { Dock = DockStyle.Fill };   // kaydırırken iz bırakmaz (G88)
        private readonly Panel _empty = new Panel { Dock = DockStyle.Fill, Visible = false };
        private readonly Label _emptyText = new Label();
        private readonly RoundButton _openEditor = new RoundButton { Kind = ButtonKind.Primary, Name = "comboOpenEditor" };
        private readonly RoundInputBox _rename = new RoundInputBox { Visible = false, MaxLength = 100, Name = "comboRename" };
        private readonly Dictionary<int, LibraryCard> _cards = new Dictionary<int, LibraryCard>();
        private readonly Dictionary<int, JObject> _contents = new Dictionary<int, JObject>();
        private List<Pack> _items = new List<Pack>();
        private string _search = "";
        private int _selectedId, _renamingId;
        private bool _layouting;

        public ComboLibraryView()
        {
            Dock = DockStyle.Fill;
            Confirm = text => MessageBox.Show(this, text, UiText.T("common.confirmTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            ChooseExportPath = name => PackFileDialogs.AskExportPath(this, name);
            ChooseImportPath = () => PackFileDialogs.AskImportPath(this);
            ShowImportReport = report => { using (var dlg = new PackImportReportForm(report)) dlg.ShowDialog(this); };
            ShowImportError = text => MessageBox.Show(this, UiTerms.Localize(text), UiText.T("packs.importFailedTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            EditAdvanced = pack => { using (var dlg = new PackEditForm(pack)) return dlg.ShowDialog(this) == DialogResult.OK; };

            _thumbs = new ThumbnailRenderer(_effects);
            _thumbs.Ready += OnThumbReady;

            // Üst şerit: solda kaç kombo olduğu, sağda İçe aktar. "Yeni" yok: kombo zaman çizgisinde yapılır.
            var head = new Panel { Dock = DockStyle.Top, Height = UiTheme.ControlHeight + UiTheme.Space3, Padding = new Padding(UiTheme.Space1, 0, 0, UiTheme.Space3) };
            _count.Dock = DockStyle.Fill;
            _count.TextAlign = ContentAlignment.MiddleLeft;
            _count.ForeColor = UiTheme.MutedText;
            _count.UseMnemonic = false;
            _import.Dock = DockStyle.Right;
            _import.Text = UiText.T("packs.import");
            _import.Width = UiTheme.ButtonWidth;
            _import.Click += (s, e) => ImportWithDialog();
            head.Controls.Add(_count);
            head.Controls.Add(_import);

            _emptyText.TextAlign = ContentAlignment.BottomCenter;
            _emptyText.ForeColor = UiTheme.MutedText;
            _emptyText.UseMnemonic = false;
            _openEditor.Text = UiText.T("combo.openEditor");
            _openEditor.Click += (s, e) => { var h = OpenEditorRequested; if (h != null) h(this, EventArgs.Empty); };
            _empty.Controls.Add(_emptyText);
            _empty.Controls.Add(_openEditor);
            _empty.Resize += (s, e) => LayoutEmpty();

            _grid.Controls.Add(_rename);
            _grid.Resize += (s, e) => LayoutCards();
            _rename.InnerTextBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndRename(true); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndRename(false); }
            };
            _rename.InnerTextBox.LostFocus += (s, e) => { if (_renamingId != 0) EndRename(true); };

            Controls.Add(_grid);
            Controls.Add(_empty);
            Controls.Add(head);

            // .pkt.json dosyasını buraya bırakmak = içe aktar
            AllowDrop = true;
            DragEnter += (s, e) => e.Effect = PackFileDialogs.DroppedPackFile(e.Data) != null ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) =>
            {
                string path = PackFileDialogs.DroppedPackFile(e.Data);
                if (path != null) BeginInvoke(new Action(() => ImportFile(path)));
            };
            Favorites.Changed += OnFavoritesChanged;
            Load += (s, e) => ReloadList();
        }

        // ---------------------------------------------------------------- Testte değiştirilebilen sorular

        public Func<string, bool> Confirm { get; set; }
        public Func<string, string> ChooseExportPath { get; set; }
        public Func<string> ChooseImportPath { get; set; }
        public Action<PackImportReport> ShowImportReport { get; set; }
        public Action<string> ShowImportError { get; set; }
        /// <summary>Eski tür kombonun ayrıntılı düzenleme penceresi; kaydedildiyse true.</summary>
        public Func<Pack, bool> EditAdvanced { get; set; }

        /// <summary>Kartların zemini: açık editördeki videonun karesi (yoksa null = örnek kare).</summary>
        public Func<ThumbnailSource> SourceProvider { get; set; }

        /// <summary>Son işlemin sonucu (pencere alt satırında gösterir).</summary>
        public event Action<string> StatusChanged;
        /// <summary>Boş durumdaki "Editörü aç".</summary>
        public event EventHandler OpenEditorRequested;
        /// <summary>Liste yenilendi (kart sayısı değişmiş olabilir).</summary>
        public event EventHandler ListChanged;
        /// <summary>İçe aktarma aramayı kaldırdı: pencerenin arama kutusu da boşalsın.</summary>
        public event EventHandler SearchCleared;
        /// <summary>Karta çift tık: editörde kullan.</summary>
        public event EventHandler UseRequested;

        public string StatusText { get; private set; }
        public int RowCount { get { return _items.Count; } }
        public int SelectedPackId { get { return _selectedId; } }
        public string SelectedPackName { get { Pack p = Selected(); return p == null ? null : p.Name; } }
        public RoundButton ImportButton { get { return _import; } }
        public RoundButton OpenEditorButton { get { return _openEditor; } }
        public RoundInputBox RenameBox { get { return _rename; } }
        public bool EmptyVisible { get { return _empty.Visible; } }
        public LibraryCard CardOf(int packId) { LibraryCard c; return _cards.TryGetValue(packId, out c) ? c : null; }

        // ---------------------------------------------------------------- Liste

        public void ReloadList(string search = null)
        {
            if (search != null) _search = search.Trim();
            CancelRename();
            _items = _service.GetPacks(_search);
            if (_items.All(p => p.PackId != _selectedId)) _selectedId = 0;

            _grid.SuspendLayout();
            var keep = new HashSet<int>(_items.Select(p => p.PackId));
            foreach (int id in _cards.Keys.Where(k => !keep.Contains(k)).ToList()) RemoveCard(id);
            foreach (Pack p in _items)
            {
                JObject content = ContentOf(p);
                string signature = p.Name + "\u0001" + (content == null ? "" : content.ToString(Newtonsoft.Json.Formatting.None));
                LibraryCard card;
                if (_cards.TryGetValue(p.PackId, out card) && card.Signature == signature) continue;
                if (card != null) RemoveCard(p.PackId);
                _contents[p.PackId] = content;
                AddCard(p, content, signature);
            }
            _grid.ResumeLayout(false);
            Sync();
            LayoutCards();
            var h = ListChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Kartın çizileceği içerik: yeni komboda kayıtlı içerik; eski preset listesinde bellekte kurulan eşdeğeri (veri değişmez).</summary>
        private JObject ContentOf(Pack p)
        {
            try
            {
                if (p.ContentJson != null) return JObject.Parse(p.ContentJson);
                DataResult<string> placement = _service.GetPackPlacementJson(p.PackId);
                return placement.Success ? ComboChips.FromPlacement(JObject.Parse(placement.Data), _effects) : null;
            }
            catch (Newtonsoft.Json.JsonException) { return null; }   // bozuk satır: kart adıyla görünür
        }

        private void AddCard(Pack p, JObject content, string signature)
        {
            IList<ComboChip> chips = ComboChips.Of(content, _effects);
            int id = p.PackId;
            var card = new LibraryCard
            {
                Key = KeyOf(id), Signature = signature, Title = p.Name, Subtitle = ComboChips.Line(chips), Chips = chips, IsPack = true, CanFavorite = true, HasMenu = true,
                RequestedVersion = -1, AccessibleName = p.Name,
                Data = new TimelineDropData { Kind = TimelineDropKind.Pack, PackId = id, Title = p.Name }
            };
            card.SetTip(p.Name + (chips.Count > 0 ? "\n" + ComboChips.Line(chips) : ""));
            card.CardClicked += (s, e) => SelectById(id);
            card.CardActivated += (s, e) => { SelectById(id); var h = UseRequested; if (h != null) h(this, EventArgs.Empty); };
            card.ContextRequested += (s, screen) => { SelectById(id); ShowMenu(screen); };
            card.FavoriteToggled += (s, e) => Favorites.Toggle(card.Key);
            card.LoopNeeded += (s, e) => Request(card, true);
            card.LoopAbandoned += (s, e) => _thumbs.CancelLoop(card.Key);
            card.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F2) { BeginRename(id); e.Handled = true; }
                else if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; }
            };
            _cards[id] = card;
            _grid.Controls.Add(card);
        }

        /// <summary>Editördeki kartla aynı favori anahtarı: yıldız iki yerde de aynıdır.</summary>
        private static string KeyOf(int packId) { return LibraryPanel.TabPacks + "|" + packId.ToString(CultureInfo.InvariantCulture); }

        private void RemoveCard(int id)
        {
            LibraryCard card = _cards[id];
            _cards.Remove(id);
            _contents.Remove(id);
            _grid.Controls.Remove(card);
            card.Dispose();
        }

        private void Sync()
        {
            bool none = _items.Count == 0;
            _count.Text = none ? "" : UiText.F("combo.count", _items.Count);
            _emptyText.Text = _search.Length > 0 ? UiText.F("combo.noMatch", _search) : UiText.T("combo.empty");
            _openEditor.Visible = _search.Length == 0;
            _empty.Visible = none;
            _grid.Visible = !none;
            LayoutEmpty();
        }

        private void OnFavoritesChanged(object sender, EventArgs e) { LayoutCards(); }

        private Pack Selected() { return _items.FirstOrDefault(p => p.PackId == _selectedId); }

        public void SelectById(int packId)
        {
            if (!_cards.ContainsKey(packId)) return;
            _selectedId = packId;
            foreach (KeyValuePair<int, LibraryCard> kv in _cards) kv.Value.Selected = kv.Key == packId;
        }

        // ---------------------------------------------------------------- Yerleşim

        private void LayoutEmpty()
        {
            int w = Math.Min(_empty.Width, UiTheme.ComboPreviewWidth), y = Math.Max(0, _empty.Height / 2 - UiTheme.ControlHeight * 2);
            _emptyText.SetBounds((_empty.Width - w) / 2, y, w, UiTheme.ControlHeight + UiTheme.Space5);
            int bw = Math.Max(UiTheme.ButtonWidth, TextRenderer.MeasureText(_openEditor.Text, UiTheme.BoldFont).Width + UiTheme.Space5 * 2);
            _openEditor.SetBounds((_empty.Width - bw) / 2, _emptyText.Bottom + UiTheme.Space4, bw, UiTheme.ControlHeight);
        }

        /// <summary>Izgara: sığdığı kadar sütun, kartlar kalan genişliği paylaşır; favoriler başta.</summary>
        private void LayoutCards()
        {
            if (_layouting || IsDisposed || _cards.Count == 0 || _grid.Width <= 0) return;
            _layouting = true;
            try
            {
                int gap = UiTheme.Space3, pad = UiTheme.Space1;
                int usable = _grid.Width - UiTheme.ScrollBarAllowance - 2 * pad;
                int cols = Math.Max(1, (usable + gap) / (UiTheme.ComboCardWidth + gap));
                int cardW = Math.Max(1, (usable - gap * (cols - 1)) / cols), cardH = LibraryCard.HeightFor(cardW, true);
                HashSet<string> favorites = Favorites.Load();
                int y0 = _grid.AutoScrollPosition.Y + pad, i = 0;
                _grid.SuspendLayout();
                foreach (Pack p in _items.OrderBy(x => favorites.Contains(KeyOf(x.PackId)) ? 0 : 1))   // kararlı sıralama: gruplar içinde ad sırası
                {
                    LibraryCard card = _cards[p.PackId];
                    card.Favorite = favorites.Contains(card.Key);
                    card.SetBounds(pad + i % cols * (cardW + gap), y0 + i / cols * (cardH + gap), cardW, cardH);
                    card.TabIndex = i++;
                }
                _grid.AutoScrollMinSize = new Size(0, pad * 2 + (i + cols - 1) / cols * (cardH + gap));
                _grid.ResumeLayout(true);   // yerleşim koşmazsa kaydırma çubuğu önceki (dar) boyuttan kalıyor
            }
            finally { _layouting = false; }
            EnsureThumbs();
        }

        // ---------------------------------------------------------------- Küçük resimler

        private ThumbnailSource _source;
        private int _sourceVersion;

        /// <summary>Sekme gösterilince: açık editördeki video değiştiyse kartlar yeni kareyle çizilir.</summary>
        public void RefreshSource()
        {
            ThumbnailSource next = SourceProvider == null ? null : SourceProvider();
            bool same = next == null ? _source == null : _source != null && next.VideoPath == _source.VideoPath && next.AtMs == _source.AtMs;
            if (same) return;
            _source = next;
            _sourceVersion++;
            foreach (LibraryCard c in _cards.Values) c.DropLoop();
            EnsureThumbs();
        }

        private void EnsureThumbs()
        {
            // Görünmeyen panelden iş istenmez: sonuç kartlara ulaşamazdı (tutamak yok)
            if (!IsHandleCreated || !Visible) return;
            foreach (LibraryCard c in _cards.Values)
                if (c.RequestedVersion != _sourceVersion || c.RequestedSize != c.ThumbRect.Size) Request(c, false);
        }

        private void Request(LibraryCard card, bool loop)
        {
            JObject content;
            if (!_contents.TryGetValue(card.Data.PackId, out content) || content == null) return;
            Size size = card.ThumbRect.Size;
            if (!loop) { card.RequestedVersion = _sourceVersion; card.RequestedSize = size; }
            _thumbs.Request(new ThumbnailRequest { Key = card.Key, Combo = content, Loop = loop, Width = size.Width, Height = size.Height, Source = _source });
        }

        private void OnThumbReady(object sender, ThumbnailResult r)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => ApplyThumb(r))); }
            catch (InvalidOperationException) { }   // pencere kapanıyor
        }

        private void ApplyThumb(ThumbnailResult r)
        {
            LibraryCard card = IsDisposed ? null : _cards.Values.FirstOrDefault(c => c.Key == r.Key);
            if (card == null) return;
            if (r.SourceFailed && _source != null)
            {
                _source = null;   // video karesi okunamadı: örnek kare
                foreach (LibraryCard c in _cards.Values) c.RequestedVersion = -1;
                EnsureThumbs();
                return;
            }
            if (r.SourceFailed) return;
            card.ApplyResult(r);
            // Büyük kartların döngüsü ağırdır: yalnız son bakılan kartınki bellekte kalır
            if (r.Loop && r.Error == null) foreach (LibraryCard c in _cards.Values) if (c != card && c.HasLoop) c.DropLoop();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !IsDisposed) { RefreshSource(); EnsureThumbs(); }
        }

        // ---------------------------------------------------------------- Kart menüsü

        /// <summary>Şu an açık kart menüsü (test gerçek tıklamayı ona gönderir; kapalıysa null).</summary>
        public ContextMenuStrip OpenMenu { get; private set; }

        private void ShowMenu(Point screen)
        {
            Pack p = Selected();
            if (p == null) return;
            var menu = new ContextMenuStrip();
            ThemeToolStripRenderer.Style(menu);
            AddItem(menu, "combo.menuRename", "F2", () => BeginRename(p.PackId));
            AddItem(menu, "combo.menuCopy", null, () => CopySelected());
            AddItem(menu, "combo.menuExport", null, () => ExportSelected());
            if (p.ContentJson == null) AddItem(menu, "combo.menuAdvanced", null, () => EditSelectedAdvanced());
            menu.Items.Add(new ToolStripSeparator());
            AddItem(menu, "combo.menuDelete", "Del", () => DeleteSelected());
            menu.Closed += (s, e) => { if (OpenMenu == menu) OpenMenu = null; BeginInvoke(new Action(menu.Dispose)); };
            OpenMenu = menu;
            menu.Show(screen);
        }

        private static void AddItem(ContextMenuStrip menu, string textKey, string keys, Action click)
        {
            var item = new ToolStripMenuItem(MenuText(textKey)) { Name = textKey, ShortcutKeyDisplayString = keys };
            item.Click += (s, e) => click();
            menu.Items.Add(item);
        }

        // Anahtarlar düz yazılır: dil testi kaynak dosyaları tarayarak kullanılmayan anahtarı bulur
        private static string MenuText(string key)
        {
            switch (key)
            {
                case "combo.menuRename": return UiText.T("combo.menuRename");
                case "combo.menuCopy": return UiText.T("combo.menuCopy");
                case "combo.menuExport": return UiText.T("combo.menuExport");
                case "combo.menuAdvanced": return UiText.T("combo.menuAdvanced");
                default: return UiText.T("combo.menuDelete");
            }
        }

        // ---------------------------------------------------------------- Eylemler

        /// <summary>Kartın adının yerine yazı kutusu açar. Enter / dışarı tık = kaydet, Esc = vazgeç.</summary>
        public void BeginRename(int packId)
        {
            LibraryCard card = CardOf(packId);
            if (card == null) return;
            SelectById(packId);
            _grid.ScrollControlIntoView(card);
            _renamingId = packId;
            _rename.Text = card.Title;
            _rename.SetBounds(card.Left + UiTheme.Space1, card.Top + card.ThumbRect.Bottom + UiTheme.Space1, card.Width - 2 * UiTheme.Space1, UiTheme.ControlHeight);
            _rename.Visible = true;
            _rename.BringToFront();
            _rename.Focus();
            _rename.SelectAll();
        }

        private void CancelRename()
        {
            _renamingId = 0;
            _rename.Visible = false;
        }

        private void EndRename(bool save)
        {
            int id = _renamingId;
            if (id == 0) return;
            string name = (_rename.Text ?? "").Trim();
            CancelRename();   // önce kapat: odak kaybı ikinci kez çağırmasın
            LibraryCard card = CardOf(id);
            if (card != null) card.Focus();
            if (!save || card == null || name == card.Title) return;
            Result r = _service.RenamePack(id, name);
            Say(r.Success ? UiText.F("combo.renamed", name) : UiTerms.Localize(r.Message));
            if (r.Success) { ReloadList(); SelectById(id); }
        }

        public Result CopySelected()
        {
            Pack p = Selected();
            if (p == null) return Say(Result.Fail(UiTerms.PickComboFirst));
            DataResult<Pack> r = _service.CopyPack(p.PackId, (name, n) => n == 1 ? UiText.F("packs.copyName", name) : UiText.F("packs.copyName", name) + " " + n);
            if (!r.Success) return Say(r);
            ReloadList();
            SelectById(r.Data.PackId);
            CardOf(r.Data.PackId)?.Highlight();
            Say(UiText.F("combo.copied", r.Data.Name));
            return r;
        }

        public Result ExportSelected()
        {
            Pack p = Selected();
            if (p == null) return Say(Result.Fail(UiTerms.PickComboToExport));
            string path = ChooseExportPath(PackExchangeService.SuggestedFileName(p.Name));
            if (string.IsNullOrEmpty(path)) return Result.Fail(UiText.T("packs.exportCancelled"));
            return Say(_exchange.ExportPackToFile(p.PackId, path));
        }

        public DataResult<PackImportReport> ImportWithDialog()
        {
            string path = ChooseImportPath();
            return string.IsNullOrEmpty(path) ? null : ImportFile(path);
        }

        public DataResult<PackImportReport> ImportFile(string path)
        {
            DataResult<PackImportReport> r = _exchange.ImportPackFromFile(path);
            if (!r.Success) { Say(UiTerms.Localize(r.Message)); ShowImportError(r.Message); return r; }
            if (r.Data.AddedEffects.Count > 0) EditorEffectSource.ReloadUserEffects();   // dosyayla gelen efekt kartta hemen çizilsin
            bool searching = _search.Length > 0;
            ReloadList("");
            if (searching) { var h = SearchCleared; if (h != null) h(this, EventArgs.Empty); }
            SelectById(r.Data.PackId);
            CardOf(r.Data.PackId)?.Highlight();
            Say(UiText.F("packs.imported", r.Data.PackName, r.Data.ItemCount, r.Data.Renames.Count > 0 ? UiText.F("packs.importedRenames", r.Data.Renames.Count) : ""));
            ShowImportReport(r.Data);
            return r;
        }

        /// <summary>Yalnız eski tür kombo: preset listesi penceresi.</summary>
        public void EditSelectedAdvanced()
        {
            Pack p = Selected();
            if (p == null || p.ContentJson != null || !EditAdvanced(p)) return;
            ReloadList();
            SelectById(p.PackId);
            Say(UiTerms.ComboSaved);
        }

        public Result DeleteSelected()
        {
            Pack p = Selected();
            if (p == null) return Say(Result.Fail(UiTerms.PickComboFirst));
            if (!Confirm(UiText.F("combo.confirmDelete", p.Name))) return Result.Fail(UiText.T("presets.deleteCancelled"));
            Result r = _service.DeletePack(p.PackId);
            Say(r.Success ? UiText.F("combo.deleted", p.Name) : UiTerms.Localize(r.Message));
            ReloadList();
            return r;
        }

        private Result Say(Result r)
        {
            Say(UiTerms.Localize(r.Message));
            return r;
        }

        private void Say(string text)
        {
            StatusText = (text ?? "").Replace("\r", " ").Replace("\n", " ");
            var h = StatusChanged;
            if (h != null) h(StatusText);
        }

        /// <summary>Pencere kapanırken: bekleyen çizimler bırakılır.</summary>
        public void Shutdown() { _thumbs.CancelPending(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Favorites.Changed -= OnFavoritesChanged;
                _thumbs.Ready -= OnThumbReady;
                _thumbs.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
