using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Presets;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// Efektlerim (G47: UserControl): kullanıcının kendi yazdığı efektler (liste, ara, yeni, düzenle, yerleşikten kopyala, sil). Kural ve doğrulama
    /// EffectLibraryService'te; form yalnız çağırır ve sonucu durum satırında gösterir. Kod yazma ekranı ShaderEditorForm'dur.
    /// Sağdaki ayrıntı kartı seçili efektin döngü önizlemesini (ThumbnailRenderer, kendi iş parçacığı), bilgilerini ve ağırlığını (EffectTrial,
    /// arka planda) gösterir; seçim hızlı değişirse yalnız SON istek kazanır.
    /// </summary>
    public class EffectManagerView : UserControl
    {
        private const int SearchDelayMs = 300;
        private static string NoPreviewText => UiText.T("effects.pickToPreview");

        private readonly EffectLibraryService _service = new EffectLibraryService();
        private readonly RoundInputBox _searchBox = new RoundInputBox { PlaceholderText = UiText.T("library.searchPlaceholder"), AccessibleName = UiText.T("effects.searchName") };
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _emptyLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly Timer _searchTimer = new Timer { Interval = SearchDelayMs };
        private List<EffectDefinition> _all = new List<EffectDefinition>();
        private List<EffectDefinition> _items = new List<EffectDefinition>();
        private bool _settingSearch;
        private bool _loadingList;

        // Ayrıntı kartı
        private readonly CardPanel _detail = new CardPanel { HeaderText = UiText.T("effects.selected") };
        private readonly RoundImageBox _detailPreview = new RoundImageBox { AccessibleName = UiText.T("effects.loopPreviewName") };
        private readonly Label _detailName = new Label();
        private readonly Label _detailCode = new Label();
        private readonly Label _detailInfo = new Label();
        private readonly Label _detailDescription = new Label();
        private readonly WeightPill _detailWeight = new WeightPill { AlignLeft = true };
        private readonly Timer _loopTimer = new Timer { Interval = UiTheme.LoopPreviewMs };
        private readonly List<Bitmap> _loopFrames = new List<Bitmap>();
        private int _loopIndex;
        private ThumbnailRenderer _thumbs;
        private int _detailSeq;            // her seçimde artar: eski sonuçlar (ağırlık, kareler) bununla elenir
        private int _detailParamCount;

        /// <summary>Silme onayı sorusu. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Func<string, bool> Confirm { get; set; }

        /// <summary>"Yerleşikten kopyala…" için yerleşik efekt kodunu seçtiren pencere. Varsayılan liste penceresi; testte değiştirilebilir.</summary>
        public Func<IList<EffectDefinition>, string> PickBuiltIn { get; set; }

        public EffectManagerView()
        {
            Dock = DockStyle.Fill;
            Confirm = text => MessageBox.Show(this, text, UiText.T("common.confirmTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            PickBuiltIn = ShowBuiltInPicker;

            BuildLayout();
            _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); ReloadList(); };
            _searchBox.TextChanged += (s, e) =>
            {
                if (_settingSearch) return;
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            _grid.SelectionChanged += (s, e) => { if (!_loadingList) ShowDetail(); };
            _loopTimer.Tick += (s, e) => NextLoopFrame();
            Load += (s, e) => ReloadList();
            ShowDetail();
        }

        /// <summary>Kütüphanem penceresi kendi arama kutusunu kullanır: bu görünümün kutusu gizlenir (ReloadList(metin) yine süzer).</summary>
        public void UseExternalSearch() { _searchBox.Visible = false; }

        /// <summary>Seçili efektin başvurusu ("user/&lt;code&gt;"); seçim yoksa null. "Editörde kullan" bunu okur.</summary>
        public string SelectedEffectRef
        {
            get { var e = SelectedEffect(); return e == null ? null : "user/" + e.Code; }
        }

        /// <summary>Seçili efektin adı (yoksa null).</summary>
        public string SelectedEffectName
        {
            get { var e = SelectedEffect(); return e == null ? null : e.Name; }
        }

        /// <summary>Listedeki satır sayısı.</summary>
        public int RowCount { get { return _grid.Rows.Count; } }

        public string StatusText { get { return _statusLabel.Text; } }

        // ---- Ayrıntı kartının durumu (test ve dış kullanım)

        /// <summary>Ayrıntı kartındaki efekt adı (seçim yoksa boş).</summary>
        public string DetailName { get { return _detailName.Text; } }

        /// <summary>"user/&lt;code&gt;" (seçim yoksa boş).</summary>
        public string DetailCode { get { return _detailCode.Text; } }

        public int DetailParamCount { get { return _detailParamCount; } }

        /// <summary>Ağırlık hapının metni: "hafif · ~15 ms/kare 1080p", ölçülürken "ölçülüyor…".</summary>
        public string DetailWeightText { get { return _detailWeight.Label; } }

        /// <summary>Hapın türü: hafif / orta / ağır / çok ağır / hatalı / ölçülüyor.</summary>
        public string DetailWeightKind { get { return _detailWeight.Weight; } }

        /// <summary>Döngü önizlemesinin kare sayısı (henüz gelmediyse 0).</summary>
        public int DetailFrameCount { get { return _loopFrames.Count; } }

        /// <summary>Önizleme yerine görünen mesaj (görünmüyorsa null).</summary>
        public string DetailMessage { get { return _detailPreview.Message.Length > 0 ? _detailPreview.Message : null; } }

        /// <summary>Listeyi yeniden okur. search verilirse arama kutusu da o metne ayarlanır.</summary>
        public void ReloadList(string search = null)
        {
            if (search != null)
            {
                _settingSearch = true;
                _searchBox.Text = search;
                _settingSearch = false;
            }
            int keepId = SelectedId();

            int? me = CurrentSession.UserId;
            _all = _service.GetEffects().Where(e => e.UserId.HasValue && e.UserId == me).ToList();
            string needle = LibraryPanel.Normalize(_searchBox.Text.Trim());
            _items = _all.Where(e => needle.Length == 0
                || LibraryPanel.Normalize(e.Name).Contains(needle)
                || LibraryPanel.Normalize("user/" + e.Code).Contains(needle)
                || LibraryPanel.Normalize(e.Category).Contains(needle)
                || LibraryPanel.Normalize(EffectText.Category(e.Category)).Contains(needle)).ToList();

            _loadingList = true;   // satırlar silinip eklenirken seçim olayları ayrıntıyı titretmesin
            try
            {
                _grid.Rows.Clear();
                foreach (var e in _items)
                {
                    var when = e.UpdatedAt ?? e.CreatedAt;
                    int row = _grid.Rows.Add(e.Name, "user/" + e.Code, EffectText.Category(e.Category), when.ToString("g"));
                    _grid.Rows[row].Tag = e.EffectDefinitionId;
                }
                _emptyLabel.Visible = _all.Count == 0;
                if (keepId != 0) SelectById(keepId);
            }
            finally
            {
                _loadingList = false;
            }
            ShowDetail(keepId != 0 && SelectedId() == keepId);   // aynı efekt seçili kaldıysa ayrıntı yeniden çizilmez
        }

        public void SelectById(int effectId)
        {
            foreach (DataGridViewRow r in _grid.Rows)
            {
                if ((int)r.Tag == effectId)
                {
                    _grid.ClearSelection();
                    r.Selected = true;
                    if (r.Cells.Count > 0) _grid.CurrentCell = r.Cells[0];
                    return;
                }
            }
        }

        /// <summary>Silme onay metni: efekte bağlı preset varsa adları sayılır ve onlar da silinir.</summary>
        public static string BuildDeleteConfirmText(string effectName, IList<string> presetNames)
        {
            string text = UiText.F("presets.confirmDelete", effectName);
            if (presetNames != null && presetNames.Count > 0)
                text += " " + UiText.F("effects.alsoDeletesPresets", presetNames.Count, string.Join(", ", presetNames));
            return text;
        }

        /// <summary>Seçili efektin silme akışı (onay → servis). Sonuç durum satırına yazılır.</summary>
        public Result DeleteSelected()
        {
            var e = SelectedEffect();
            if (e == null) return Result.Fail(UiText.T("effects.pickFirst"));

            var usage = _service.GetEffectUsage(e.EffectDefinitionId);
            if (!usage.Success) { SetStatus(usage.Message); return Result.Fail(usage.Message); }

            if (!Confirm(BuildDeleteConfirmText(e.Name, usage.Data)))
                return Result.Fail(UiText.T("presets.deleteCancelled"));

            var result = _service.DeleteUserEffect(e.EffectDefinitionId, usage.Data.Count > 0);
            SetStatus(result.Message);
            if (result.Success) EditorEffectSource.ReloadUserEffects();
            ReloadList();
            return result;
        }

        // ---------------------------------------------------------------- Shader editörünü açan eylemler

        /// <summary>Boş şablonla yeni efekt editörü (kod "benim_efektim", varsa _2, _3…).</summary>
        public ShaderEditorForm OpenNewEditor()
        {
            IEnumerable<string> taken = _all.Select(x => x.Code);
            return ShowEditor(new ShaderEditorForm(EffectTemplates.NewEffectText(taken), null));
        }

        /// <summary>Seçili efektin kodunu düzenler; seçim yoksa null.</summary>
        public ShaderEditorForm OpenEditEditor()
        {
            var e = SelectedEffect();
            if (e == null) { SetStatus(UiText.T("effects.pickFirst")); return null; }
            var fresh = _service.GetEffect(e.EffectDefinitionId);
            if (!fresh.Success) { SetStatus(fresh.Message); return null; }
            return ShowEditor(new ShaderEditorForm(fresh.Data.SkslCode, fresh.Data.EffectDefinitionId));
        }

        /// <summary>Yerleşik efektin kopyasını yeni efekt olarak açar: yalnız code ("&lt;kod&gt;_kopya") ve name ("&lt;ad&gt; (kopya)") değişir.</summary>
        public ShaderEditorForm OpenCopyEditor(string builtInCode)
        {
            var source = _service.GetEffects().FirstOrDefault(x => x.IsBuiltIn && x.Code == builtInCode);
            if (source == null) { SetStatus(UiText.F("effects.builtInMissing", builtInCode)); return null; }
            string text = EffectTemplates.CopyText(source.SkslCode, _all.Select(x => x.Code));
            return ShowEditor(new ShaderEditorForm(text, null));
        }

        private ShaderEditorForm ShowEditor(ShaderEditorForm editor)
        {
            editor.Saved += (s, e) =>
            {
                SetStatus(UiText.F("effects.saved", e.EffectRef));
                EditorEffectSource.ReloadUserEffects();   // ayrıntı önizlemesi kaydedilen yeni kodla çizilsin
                ReloadList();
                SelectById(e.EffectId);
                ShowDetail(false);                        // aynı satır seçili kaldıysa da kod değişmiş olabilir: yeniden çiz
            };
            editor.Show(this);
            return editor;
        }

        private void CopyFromBuiltIn()
        {
            var builtIns = _service.GetEffects().Where(x => x.IsBuiltIn).ToList();
            string code = PickBuiltIn(builtIns);
            if (code != null) OpenCopyEditor(code);
        }

        private string ShowBuiltInPicker(IList<EffectDefinition> builtIns)
        {
            using (var dlg = new Form())
            {
                dlg.Text = UiText.T("effects.pickBuiltInTitle");
                UiTheme.Apply(dlg);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth, UiTheme.SidePanelWidth + UiTheme.ControlHeight * 2);

                var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None };
                foreach (var b in builtIns) list.Items.Add(new BuiltInItem { Definition = b });
                if (list.Items.Count > 0) list.SelectedIndex = 0;
                list.DoubleClick += (s, e) => { if (list.SelectedItem != null) dlg.DialogResult = DialogResult.OK; };

                var ok = new RoundButton { Text = UiText.T("presets.copy"), Kind = ButtonKind.Primary, DialogResult = DialogResult.OK, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight };
                var cancel = new RoundButton { Text = UiText.T("common.cancel"), Kind = ButtonKind.Secondary, DialogResult = DialogResult.Cancel, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight };
                var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight + UiTheme.Space2 * 2, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(UiTheme.Space2) };
                bottom.Controls.Add(cancel);
                bottom.Controls.Add(ok);
                dlg.Controls.Add(list);
                dlg.Controls.Add(bottom);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                var chosen = list.SelectedItem as BuiltInItem;
                return chosen != null ? chosen.Definition.Code : null;
            }
        }

        private sealed class BuiltInItem
        {
            public EffectDefinition Definition;
            public override string ToString() { return EffectText.NameByCode(Definition.Code, Definition.Name) + " (" + Definition.Code + ")"; }
        }

        // ---------------------------------------------------------------- Ayrıntı kartı

        /// <summary>
        /// Seçili efektin ayrıntı kartını kurar: bilgiler hemen, ağırlık ve döngü önizlemesi arka planda.
        /// refresh false ise ve aynı efekt zaten gösteriliyorsa hiçbir şey yapmaz (liste yenilenince boşuna yeniden çizmesin).
        /// </summary>
        private void ShowDetail(bool keepCurrent = false)
        {
            if (keepCurrent) return;
            int seq = ++_detailSeq;
            ClearLoop();
            if (_thumbs != null) _thumbs.CancelPending();

            EffectDefinition e = SelectedEffect();
            if (e == null)
            {
                _detailName.Text = string.Empty;
                _detailCode.Text = string.Empty;
                _detailInfo.Text = string.Empty;
                _detailDescription.Text = string.Empty;
                _detailParamCount = 0;
                _detailWeight.SetWeight(string.Empty, string.Empty);
                _detailPreview.Message = NoPreviewText;
                return;
            }

            DescriptorResult parsed = EffectDescriptor.Parse(e.SkslCode);
            _detailParamCount = parsed.Success ? parsed.Descriptor.Params.Count : 0;
            _detailName.Text = e.Name;
            _detailCode.Text = "user/" + e.Code;
            _detailInfo.Text = EffectText.Category(e.Category) + " · " + UiText.F("effects.paramCount", _detailParamCount);
            _detailDescription.Text = string.IsNullOrWhiteSpace(e.Description) ? UiText.T("effects.noDescription") : e.Description;
            _detailWeight.SetWeight("ölçülüyor", UiText.T("effects.measuring"));
            _detailPreview.Message = UiText.T("effects.preparingPreview");

            string sksl = e.SkslCode;
            string effectRef = "user/" + e.Code;
            var ignored = MeasureAndPreviewAsync(seq, sksl, effectRef);
        }

        /// <summary>Ağırlığı arka planda ölçer; çok ağır değilse döngü önizlemesini ister. Aradan başka efekt seçildiyse sonucu atar.</summary>
        private async Task MeasureAndPreviewAsync(int seq, string sksl, string effectRef)
        {
            EffectTrialResult trial = await Task.Run(() => EffectTrial.Check(sksl));
            if (IsDisposed || seq != _detailSeq) return;

            _detailWeight.SetWeight(WeightText.Kind(trial), WeightText.For(trial));
            if (!trial.Ok)
            {
                _detailPreview.Message = UiText.F("effects.cannotCompile", trial.Problems[0]);
                return;
            }
            if (trial.Weight == "çok ağır")
            {
                _detailPreview.Message = UiText.T("effects.tooHeavy");
                return;
            }
            RequestLoop(seq, effectRef);
        }

        private void RequestLoop(int seq, string effectRef)
        {
            if (_thumbs == null)
            {
                _thumbs = new ThumbnailRenderer(EditorEffectSource.Create());
                _thumbs.Ready += OnThumbReady;   // render iş parçacığında tetiklenir
            }
            _thumbs.Request(new ThumbnailRequest
            {
                Key = seq.ToString(),
                EffectRef = effectRef,
                Values = null,                   // varsayılan değerler
                Loop = true,
                Width = UiTheme.ShaderPreviewWidth,
                Height = UiTheme.ShaderPreviewHeight
            });
        }

        private void OnThumbReady(object sender, ThumbnailResult r)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(() => ApplyLoop(r)));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }   // pencere tam bu sırada kapandı
        }

        private void ApplyLoop(ThumbnailResult r)
        {
            if (IsDisposed || r.Key != _detailSeq.ToString()) return;   // eski seçimin sonucu
            if (r.Error != null) { _detailPreview.Message = r.Error; return; }

            var fresh = new List<Bitmap>();
            foreach (byte[] f in r.Frames) fresh.Add(ThumbBitmap.FromBgra(f, r.Width, r.Height));
            ClearLoop();
            _loopFrames.AddRange(fresh);
            _loopIndex = 0;
            _detailPreview.Message = null;
            if (_loopFrames.Count > 0) _detailPreview.Image = _loopFrames[0];
            _loopTimer.Interval = r.FrameIntervalMs > 0 ? r.FrameIntervalMs : UiTheme.LoopPreviewMs;
            UpdateLoopTimer();
        }

        private void NextLoopFrame()
        {
            if (_loopFrames.Count == 0) return;
            _loopIndex = (_loopIndex + 1) % _loopFrames.Count;
            _detailPreview.Image = _loopFrames[_loopIndex];
        }

        /// <summary>Döngü yalnız birden çok kare varken ve pencere görünürken oynar.</summary>
        private void UpdateLoopTimer()
        {
            _loopTimer.Enabled = _loopFrames.Count > 1 && Visible;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateLoopTimer();
        }

        private void ClearLoop()
        {
            _loopTimer.Stop();
            _detailPreview.Image = null;
            foreach (Bitmap b in _loopFrames) b.Dispose();
            _loopFrames.Clear();
        }

        // ---------------------------------------------------------------- Yerleşim

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));

            // Üst şerit: arama kutusu + Yeni (tek birincil) · Düzenle · Yerleşikten kopyala… · Sil (tehlike) · Yenile (hayalet)
            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0) };
            _searchBox.Width = UiTheme.LabelWidth * 2;
            top.Controls.Add(_searchBox);
            top.Controls.Add(MakeButton(UiText.T("presets.new"), ButtonKind.Primary, UiTheme.ButtonWidth, (s, e) => OpenNewEditor()));
            top.Controls.Add(MakeButton(UiText.T("presets.edit"), ButtonKind.Secondary, UiTheme.ButtonWidth, (s, e) => OpenEditEditor()));
            top.Controls.Add(MakeButton(UiText.T("effects.copyBuiltIn"), ButtonKind.Secondary, UiTheme.ButtonWidth + UiTheme.LabelWidth / 2, (s, e) => CopyFromBuiltIn()));
            top.Controls.Add(MakeButton(UiText.T("common.delete"), ButtonKind.Danger, UiTheme.ButtonWidth, (s, e) => DeleteSelected()));
            top.Controls.Add(MakeButton(UiText.T("presets.refresh"), ButtonKind.Ghost, UiTheme.ButtonWidth, (s, e) => ReloadList()));
            root.Controls.Add(top, 0, 0);

            // Orta: solda liste, sağda ayrıntı kartı
            var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            // Kart sütunu = önizleme (320) + kartın iç boşlukları (2 x Space3) + listeyle arasındaki boşluk (Space3)
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.ShaderPreviewWidth + 3 * UiTheme.Space3));

            _grid.Dock = DockStyle.Fill;
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.MultiSelect = false;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.AccessibleName = UiText.T("effects.list");
            _grid.Columns.Add("name", UiText.T("packs.name"));
            _grid.Columns.Add("code", UiText.T("effects.code"));
            _grid.Columns.Add("category", UiText.T("effects.category"));
            _grid.Columns.Add("when", UiText.T("packs.updated"));
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OpenEditEditor(); };

            _emptyLabel.Text = UiText.T("effects.empty");
            _emptyLabel.Dock = DockStyle.Top;
            _emptyLabel.Height = _grid.ColumnHeadersHeight + UiTheme.RowHeight;
            _emptyLabel.Padding = new Padding(0, _grid.ColumnHeadersHeight, 0, 0);   // sütun başlıklarının altında dursun
            _emptyLabel.TextAlign = ContentAlignment.MiddleLeft;
            _emptyLabel.ForeColor = UiTheme.MutedText;
            _emptyLabel.BackColor = UiTheme.Surface;
            _emptyLabel.Visible = false;
            _grid.Controls.Add(_emptyLabel);
            middle.Controls.Add(_grid, 0, 0);

            BuildDetailCard();
            _detail.Dock = DockStyle.Fill;
            _detail.Margin = new Padding(UiTheme.Space3, 0, 0, 0);
            middle.Controls.Add(_detail, 1, 0);
            root.Controls.Add(middle, 0, 1);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 2);

            Controls.Add(root);
        }

        private void BuildDetailCard()
        {
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new Padding(0) };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ShaderPreviewHeight + UiTheme.Space3));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space1));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _detailPreview.Size = new Size(UiTheme.ShaderPreviewWidth, UiTheme.ShaderPreviewHeight);
            _detailPreview.Message = NoPreviewText;
            var previewHost = new Panel { Dock = DockStyle.Fill };
            previewHost.Controls.Add(_detailPreview);
            body.Controls.Add(previewHost, 0, 0);

            _detailName.Dock = DockStyle.Fill;
            _detailName.Font = UiTheme.HeaderFont;
            _detailName.TextAlign = ContentAlignment.MiddleLeft;
            _detailName.AutoEllipsis = true;
            body.Controls.Add(_detailName, 0, 1);

            _detailCode.Dock = DockStyle.Fill;
            _detailCode.Font = UiTheme.MonoFont;
            _detailCode.ForeColor = UiTheme.MutedText;
            _detailCode.TextAlign = ContentAlignment.MiddleLeft;
            _detailCode.AutoEllipsis = true;
            body.Controls.Add(_detailCode, 0, 2);

            _detailInfo.Dock = DockStyle.Fill;
            _detailInfo.ForeColor = UiTheme.MutedText;
            _detailInfo.TextAlign = ContentAlignment.MiddleLeft;
            _detailInfo.AutoEllipsis = true;
            body.Controls.Add(_detailInfo, 0, 3);

            _detailWeight.Dock = DockStyle.Fill;
            body.Controls.Add(_detailWeight, 0, 4);

            _detailDescription.Dock = DockStyle.Fill;
            _detailDescription.TextAlign = ContentAlignment.TopLeft;
            body.Controls.Add(_detailDescription, 0, 5);

            _detail.Controls.Add(body);
        }

        private static RoundButton MakeButton(string text, ButtonKind kind, int width, EventHandler onClick)
        {
            var b = new RoundButton { Text = text, Kind = kind, Width = width, Height = UiTheme.ControlHeight, AccessibleName = text };
            b.Click += onClick;
            return b;
        }

        // ---------------------------------------------------------------- Yardımcılar

        private int SelectedId()
        {
            if (_grid.SelectedRows.Count == 0) return 0;
            return (int)_grid.SelectedRows[0].Tag;
        }

        private EffectDefinition SelectedEffect()
        {
            int id = SelectedId();
            foreach (var e in _items) if (e.EffectDefinitionId == id) return e;
            return null;
        }

        private void SetStatus(string text)
        {
            _statusLabel.Text = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        /// <summary>Render iş parçacığını durdurur ve uçuştaki sonuçları atar (form kapanınca ve Dispose'da).</summary>
        private void StopThumbs()
        {
            _detailSeq++;
            if (_thumbs != null)
            {
                _thumbs.Ready -= OnThumbReady;
                _thumbs.Dispose();                         // render iş parçacığı ≤ 1 sn'de durur
                _thumbs = null;
            }
        }

        /// <summary>Kabuk form kapanınca çağrılır: döngü durur, render iş parçacığı hemen durdurulur (Dispose gecikebilir).</summary>
        public void Shutdown()
        {
            _loopTimer.Stop();
            StopThumbs();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _searchTimer.Dispose();
                _loopTimer.Dispose();
                StopThumbs();
                foreach (Bitmap b in _loopFrames) b.Dispose();
                _loopFrames.Clear();
            }
            base.Dispose(disposing);
        }
    }
}
