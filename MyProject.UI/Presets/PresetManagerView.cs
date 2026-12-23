using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Presets
{
    /// <summary>
    /// Kullanıcının presetlerini (G47: arayüzde "Ayarlar") kart ızgarası olarak listeler/arar; ekle, düzenle, kopyala, sil. Tüm kural ve doğrulama
    /// EffectPresetService'te; form yalnız çağırır ve sonucu durum satırında gösterir.
    /// Küçük resimler ThumbnailRenderer'ın kendi iş parçacığında çizilir; form bitmiş baytları alıp kartlara verir.
    /// </summary>
    public class PresetManagerView : UserControl
    {
        private const int SearchDelayMs = 300;
        /// <summary>Döngü (hareketli) küçük resimlerden bellekte tutulacak en son kullanılan preset sayısı.</summary>
        private const int MaxLoopsInCache = 8;

        private readonly EffectPresetService _service = new EffectPresetService();
        private readonly RoundInputBox _searchBox = new RoundInputBox();
        private readonly Label _searchLabel = new Label();
        private readonly FlowLayoutPanel _flow = new SmoothFlowPanel();
        private readonly Label _emptyLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private List<EffectPreset> _items = new List<EffectPreset>();
        private bool _settingSearch;

        // Küçük resimler: render iş parçacığı sonuçları kuyruğa koyar, UI iş parçacığı boşaltır
        private readonly ThumbnailRenderer _thumbs;
        private readonly ConcurrentQueue<ThumbnailResult> _arrived = new ConcurrentQueue<ThumbnailResult>();
        private readonly Dictionary<string, ThumbnailResult> _stills = new Dictionary<string, ThumbnailResult>(StringComparer.Ordinal);
        private readonly Dictionary<string, ThumbnailResult> _loops = new Dictionary<string, ThumbnailResult>(StringComparer.Ordinal);
        private readonly List<string> _loopOrder = new List<string>();   // en eski başta (LRU)
        private Dictionary<int, string> _effectRefById = new Dictionary<int, string>();
        private int _selectedId;

        /// <summary>Silme onayı sorusu. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Func<string, bool> Confirm { get; set; }

        /// <summary>Düzenleme/yeni/kopya diyaloğunu açar. Varsayılan ShowDialog; testte değiştirilebilir (diyalog açılmasın).</summary>
        public Func<PresetEditForm, DialogResult> RunEditDialog { get; set; }

        public PresetManagerView()
        {
            Dock = DockStyle.Fill;
            Confirm = text => MessageBox.Show(this, text, UiText.T("common.confirmTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            RunEditDialog = dlg => dlg.ShowDialog(this);

            BuildLayout();

            _thumbs = new ThumbnailRenderer(EditorEffectSource.Create());
            _thumbs.Ready += OnThumbnailReady;   // render iş parçacığında tetiklenir
            HandleCreated += (s, e) => DrainArrived();

            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); ReloadList(); };
            _searchBox.TextChanged += (s, e) =>
            {
                if (_settingSearch) return;
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            Load += (s, e) => ReloadList();
        }

        /// <summary>Kütüphanem penceresi kendi arama kutusunu kullanır: bu görünümün arama satırı gizlenir (ReloadList(metin) yine süzer).</summary>
        public void UseExternalSearch() { _searchBox.Visible = false; _searchLabel.Visible = false; }

        /// <summary>Seçili presetin kimliği (yoksa 0). "Editörde kullan" bunu okur.</summary>
        public int SelectedPresetId { get { return _selectedId; } }

        /// <summary>Seçili presetin adı (yoksa null).</summary>
        public string SelectedPresetName { get { var p = SelectedPreset(); return p == null ? null : p.Name; } }

        /// <summary>Listedeki kart sayısı.</summary>
        public int RowCount { get { return _flow.Controls.Count; } }

        /// <summary>Kartlar, listedeki sırayla (test ve dış kullanım için).</summary>
        public IList<PresetCard> Cards
        {
            get
            {
                var list = new List<PresetCard>();
                foreach (Control c in _flow.Controls) { var card = c as PresetCard; if (card != null) list.Add(card); }
                return list;
            }
        }

        /// <summary>Listeyi yeniden okur. search verilirse arama kutusu da o metne ayarlanır.</summary>
        public void ReloadList(string search = null)
        {
            if (search != null)
            {
                _settingSearch = true;
                _searchBox.Text = search;
                _settingSearch = false;
            }
            int keepId = _selectedId;
            _items = _service.GetPresets(_searchBox.Text);
            LoadEffectRefs();

            _flow.SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in _flow.Controls) old.Add(c);
            _flow.Controls.Clear();
            foreach (Control c in old) c.Dispose();   // kartlar Bitmap ve Timer'larını bırakır

            _selectedId = 0;
            foreach (var p in _items)
            {
                var card = new PresetCard(p.EffectPresetId, p.Name, EffectText.NameByCode(p.EffectCode, p.EffectName));
                card.CacheKey = CacheKeyOf(p);
                card.CardClicked += (s, e) => SelectCard((PresetCard)s);
                card.CardDoubleClicked += (s, e) => { SelectCard((PresetCard)s); EditSelected(); };
                card.LoopNeeded += (s, e) => OnLoopNeeded((PresetCard)s);
                card.KeyDown += OnCardKeyDown;
                _flow.Controls.Add(card);

                ThumbnailResult cached;
                if (_stills.TryGetValue(card.CacheKey, out cached)) card.ApplyResult(cached);
                else _thumbs.Request(MakeRequest(p, card.CacheKey, false, UiTheme.ThumbWidth, UiTheme.ThumbHeight));
            }
            _flow.ResumeLayout(true);

            _emptyLabel.Visible = _items.Count == 0 && string.IsNullOrWhiteSpace(_searchBox.Text);
            if (keepId != 0) SelectById(keepId);
        }

        public void SelectById(int presetId)
        {
            foreach (PresetCard card in Cards)
            {
                if (card.PresetId == presetId) { SelectCard(card); return; }
            }
        }

        /// <summary>Silme onay metni: kombolarda kullanılıyorsa kombo adları da sayılır.</summary>
        public static string BuildDeleteConfirmText(string presetName, IList<string> packNames)
        {
            string text = UiText.F("presets.confirmDelete", presetName);
            if (packNames != null && packNames.Count > 0)
                text += "\n\n" + UiTerms.RemovedFromCombos + string.Join(", ", packNames);
            return text;
        }

        /// <summary>Seçili presetin silme akışı (onay → servis). Sonuç durum satırına yazılır.</summary>
        public Result DeleteSelected()
        {
            var p = SelectedPreset();
            if (p == null) return Result.Fail(UiText.T("presets.pickFirstDelete"));

            var usage = _service.GetPresetUsage(p.EffectPresetId);
            if (!usage.Success) { SetStatus(usage.Message); return Result.Fail(usage.Message); }

            if (!Confirm(BuildDeleteConfirmText(p.Name, usage.Data)))
                return Result.Fail(UiText.T("presets.deleteCancelled"));

            var result = _service.DeletePreset(p.EffectPresetId, usage.Data.Count > 0);
            SetStatus(result.Message);
            ReloadList();
            return result;
        }

        // ---------- yerleşim ----------

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));

            // Üst şerit: arama kutusu + Yeni (tek birincil) · Düzenle · Kopyala · Sil (tehlike) · Yenile
            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            _searchBox.Width = UiTheme.LabelWidth * 2;
            _searchBox.Margin = new Padding(0, 0, UiTheme.Space3, 0);
            _searchBox.AccessibleName = UiText.T("presets.searchName");
            _searchLabel.Text = UiText.T("presets.searchLabel"); _searchLabel.AutoSize = false; _searchLabel.Width = UiTheme.ButtonWidth / 2; _searchLabel.Height = UiTheme.ControlHeight;
            _searchLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft; _searchLabel.ForeColor = UiTheme.MutedText;
            top.Controls.Add(_searchLabel);
            top.Controls.Add(_searchBox);
            top.Controls.Add(MakeButton(UiText.T("presets.new"), ButtonKind.Primary, (s, e) => AddNew()));
            top.Controls.Add(MakeButton(UiText.T("presets.edit"), ButtonKind.Secondary, (s, e) => EditSelected()));
            top.Controls.Add(MakeButton(UiText.T("presets.copy"), ButtonKind.Secondary, (s, e) => CopySelected()));
            top.Controls.Add(MakeButton(UiText.T("common.delete"), ButtonKind.Danger, (s, e) => DeleteSelected()));
            top.Controls.Add(MakeButton(UiText.T("presets.refresh"), ButtonKind.Ghost, (s, e) => Refresh_Click()));
            root.Controls.Add(top, 0, 0);

            // Kart ızgarası: kartlar soldan sağa dizilir, satır dolunca alta akar; sığmayınca dikey kaydırma.
            // Izgara form zemininde durur (kendi rengi yok): Surface zeminli kartlar zeminden ayrılır.
            _flow.Dock = DockStyle.Fill;
            _flow.AutoScroll = true;
            _flow.WrapContents = true;
            _flow.FlowDirection = FlowDirection.LeftToRight;

            _emptyLabel.Text = UiText.T("presets.empty");
            _emptyLabel.Dock = DockStyle.Top;
            _emptyLabel.Height = UiTheme.ControlHeight * 2;
            _emptyLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.Visible = false;

            // Docking sırası: Fill (ızgara) önce eklenir, Top (boş metin) sonra → metin üstte, ızgara kalanı doldurur
            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(_flow);
            host.Controls.Add(_emptyLabel);
            root.Controls.Add(host, 0, 1);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.ForeColor = UiTheme.MutedText;
            _statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 2);

            Controls.Add(root);
        }

        private static RoundButton MakeButton(string text, ButtonKind kind, EventHandler onClick)
        {
            var b = new RoundButton { Text = text, Kind = kind, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Margin = new Padding(0, 0, UiTheme.Space2, 0) };
            b.Click += onClick;
            return b;
        }

        // ---------- seçim ve klavye ----------

        private void SelectCard(PresetCard card)
        {
            foreach (PresetCard c in Cards) c.Selected = ReferenceEquals(c, card);
            _selectedId = card != null ? card.PresetId : 0;
            if (card != null) _flow.ScrollControlIntoView(card);
        }

        private int SelectedId() { return _selectedId; }

        private EffectPreset SelectedPreset()
        {
            int id = SelectedId();
            foreach (var p in _items) if (p.EffectPresetId == id) return p;
            return null;
        }

        /// <summary>Ok tuşları kartlar arasında gezer, Enter düzenler, Delete siler.</summary>
        private void OnCardKeyDown(object sender, KeyEventArgs e)
        {
            IList<PresetCard> cards = Cards;
            int index = cards.IndexOf((PresetCard)sender);
            if (index < 0) return;

            int columns = ColumnCount(cards);
            int target = index;
            switch (e.KeyCode)
            {
                case Keys.Left: target = index - 1; break;
                case Keys.Right: target = index + 1; break;
                case Keys.Up: target = index - columns; break;
                case Keys.Down: target = index + columns; break;
                case Keys.Enter: EditSelected(); e.Handled = true; return;
                case Keys.Delete: DeleteSelected(); e.Handled = true; return;
                default: return;
            }
            e.Handled = true;
            if (target < 0 || target >= cards.Count) return;
            SelectCard(cards[target]);
            cards[target].Focus();
        }

        /// <summary>İlk satırdaki kart sayısı (aynı Top değerine sahip kartlar).</summary>
        private static int ColumnCount(IList<PresetCard> cards)
        {
            if (cards.Count == 0) return 1;
            int n = 0;
            foreach (PresetCard c in cards) if (c.Top == cards[0].Top) n++;
            return Math.Max(1, n);
        }

        // ---------- küçük resimler ----------

        private void LoadEffectRefs()
        {
            // Efekt başvurusu: yerleşik "shake", kullanıcının efekti "user/<code>" (EditorLibraryBridge ile aynı kural). Bir kez okunur.
            var map = new Dictionary<int, string>();
            try
            {
                foreach (var d in new EffectLibraryService().GetEffects())
                    map[d.EffectDefinitionId] = d.UserId == null ? d.Code : "user/" + d.Code;
            }
            catch (Exception) { /* efekt listesi okunamadı: kartlar hata gösterir */ }
            _effectRefById = map;
        }

        private string EffectRefOf(EffectPreset p)
        {
            string r;
            return _effectRefById.TryGetValue(p.EffectDefinitionId, out r) ? r : p.EffectCode;
        }

        private static string CacheKeyOf(EffectPreset p)
        {
            string json = p.ParamValuesJson ?? string.Empty;
            return p.EffectPresetId + "|" + p.EffectDefinitionId + "|" + json.Length + "|" + json.GetHashCode();
        }

        private ThumbnailRequest MakeRequest(EffectPreset p, string key, bool loop, int width, int height)
        {
            JObject values = null;
            try { values = JObject.Parse(p.ParamValuesJson); }
            catch (Exception) { values = null; }
            return new ThumbnailRequest { Key = key, EffectRef = EffectRefOf(p), Values = values, Loop = loop, Width = width, Height = height };
        }

        /// <summary>RENDER iş parçacığında çağrılır: sonucu kuyruğa koyar, UI iş parçacığına BeginInvoke ile haber verir.</summary>
        private void OnThumbnailReady(object sender, ThumbnailResult r)
        {
            _arrived.Enqueue(r);
            try
            {
                if (IsDisposed || !IsHandleCreated) return;   // sonuçlar kuyrukta kalır; tutamaç oluşunca boşaltılır
                BeginInvoke(new Action(DrainArrived));
            }
            catch (InvalidOperationException) { /* form kapanıyor ya da kapanmış (ObjectDisposedException da buradan geçer) */ }
        }

        private void DrainArrived()
        {
            if (IsDisposed) return;
            ThumbnailResult r;
            while (_arrived.TryDequeue(out r)) ApplyThumbnail(r);
        }

        private void ApplyThumbnail(ThumbnailResult r)
        {
            if (r.Loop)
            {
                if (r.Error != null) return;
                StoreLoop(r);
            }
            else
            {
                _stills[r.Key] = r;
            }
            foreach (PresetCard card in Cards)
                if (card.CacheKey == r.Key) card.ApplyResult(r);
        }

        private void StoreLoop(ThumbnailResult r)
        {
            _loops[r.Key] = r;
            TouchLoop(r.Key);
            while (_loopOrder.Count > MaxLoopsInCache)
            {
                string oldest = _loopOrder[0];
                _loopOrder.RemoveAt(0);
                _loops.Remove(oldest);
                foreach (PresetCard card in Cards) if (card.CacheKey == oldest) card.DropLoop();
            }
        }

        private void TouchLoop(string key)
        {
            _loopOrder.Remove(key);
            _loopOrder.Add(key);
        }

        private void OnLoopNeeded(PresetCard card)
        {
            ThumbnailResult cached;
            if (_loops.TryGetValue(card.CacheKey, out cached))
            {
                TouchLoop(card.CacheKey);
                card.SetLoop(cached);
                return;
            }
            foreach (var p in _items)
            {
                if (p.EffectPresetId != card.PresetId) continue;
                _thumbs.Request(MakeRequest(p, card.CacheKey, true, UiTheme.ThumbWidth, UiTheme.ThumbHeight));
                return;
            }
        }

        /// <summary>"Yenile": önbelleği boşaltır, tüm küçük resimler yeniden çizilir.</summary>
        private void Refresh_Click()
        {
            _thumbs.CancelPending();
            _stills.Clear();
            _loops.Clear();
            _loopOrder.Clear();
            ReloadList();
        }

        // ---------- eylemler ----------

        private void SetStatus(string text)
        {
            _statusLabel.Text = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        private void AddNew()
        {
            using (var dlg = new PresetEditForm())
            {
                if (RunEditDialog(dlg) == DialogResult.OK && dlg.SavedPreset != null)
                {
                    SetStatus(UiText.T("presets.saved"));
                    ReloadList();
                    SelectById(dlg.SavedPreset.EffectPresetId);
                }
            }
        }

        private void EditSelected()
        {
            var p = SelectedPreset();
            if (p == null) { SetStatus(UiText.T("presets.pickFirstDelete")); return; }
            using (var dlg = new PresetEditForm(p))
            {
                if (RunEditDialog(dlg) == DialogResult.OK)
                {
                    SetStatus(UiText.T("presets.saved"));
                    ReloadList();
                    SelectById(p.EffectPresetId);
                }
            }
        }

        private void CopySelected()
        {
            var p = SelectedPreset();
            if (p == null) { SetStatus(UiText.T("presets.pickFirstDelete")); return; }
            var copy = new EffectPreset
            {
                EffectPresetId = 0,
                Name = UiText.F("presets.copyName", p.Name),
                EffectDefinitionId = p.EffectDefinitionId,
                ParamValuesJson = p.ParamValuesJson
            };
            using (var dlg = new PresetEditForm(copy))
            {
                if (RunEditDialog(dlg) == DialogResult.OK && dlg.SavedPreset != null)
                {
                    SetStatus(UiText.T("presets.copySaved"));
                    ReloadList();
                    SelectById(dlg.SavedPreset.EffectPresetId);
                }
            }
        }

        /// <summary>Kabuk form kapanırken çağrılır: küçük resim iş parçacığına bekleyenleri bırakmasını söyler.</summary>
        public void Shutdown() { _thumbs.CancelPending(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _searchTimer.Dispose();
                _thumbs.Ready -= OnThumbnailReady;
                _thumbs.Dispose();   // render iş parçacığı ≤ 1 sn'de durur
            }
            base.Dispose(disposing);
        }
    }
}
