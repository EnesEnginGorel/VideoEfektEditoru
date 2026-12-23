using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Audio.Sfx;
using MyProject.UI.Controls;
using MyProject.UI.Editor.Sfx;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>
    /// T2b: kesme araçlarının ortak penceresi: ayarlar, ardından "uygulanırsa ne olacak" özeti, onay. Ayar değiştikçe özet ARKA PLANDA
    /// yeniden hesaplanır; hesap bitene kadar (ya da yapılacak bir şey yoksa) onay düğmesi kapalıdır. İş mantığı yok: özet
    /// <see cref="CutPreviewPlanner"/>'dan, komut çağırandan.
    /// </summary>
    public abstract class CutDialog : Form
    {
        private const int MaxWarningLines = 3;
        private readonly Label _summary = new Label { Name = "cutSummary", Dock = DockStyle.Top, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.TopLeft };
        private readonly Label _warnings = new Label { Name = "cutWarnings", Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.TopLeft };
        private readonly RoundButton _ok = new RoundButton { Name = "cutOk", Kind = ButtonKind.Primary, Dock = DockStyle.Right, Enabled = false };
        private readonly RoundButton _cancel = new RoundButton { Name = "cutCancel", Kind = ButtonKind.Secondary, Dock = DockStyle.Right };
        private readonly Panel _bar = new Panel { Dock = DockStyle.Bottom };
        private int _version;

        /// <summary>Son hesaplanan özet (henüz yoksa ya da hesap sürüyorsa null).</summary>
        public CutCommandPreview Preview { get; private set; }

        /// <summary>Test için: özet hesabı sürüyor mu.</summary>
        public bool Computing { get { return Preview == null; } }

        protected CutDialog(string title, string okText)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Padding = new Padding(UiTheme.Space4);
            _summary.Height = UiTheme.RowHeight * 3;   // motorun hata cümlesi uzun olabiliyor
            _ok.Text = okText;
            _ok.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _cancel.Text = UiText.T("common.cancel");
            _cancel.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _ok.Click += (s, e) => DialogResult = DialogResult.OK;
            _cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            _bar.Height = UiTheme.ControlHeight;
            _bar.Controls.Add(_ok);
            _bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
            _bar.Controls.Add(_cancel);
            CancelButton = _cancel;
        }

        protected Panel Bar { get { return _bar; } }

        /// <summary>Üstte duran düz yazı; rows = ayrılan satır sayısı (sarılan cümle için 2-3).</summary>
        protected static Label Line(string text, int rows)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = UiTheme.RowHeight * rows, AutoSize = false, TextAlign = ContentAlignment.TopLeft };
        }

        protected static Panel Gap() { return new Panel { Dock = DockStyle.Top, Height = UiTheme.Space2 }; }

        /// <summary>Parçaları yukarıdan aşağıya dizer; altına özet, uyarılar ve düğme şeridi gelir; pencere yüksekliğini hesaplar.</summary>
        protected void Build(params Control[] rows)
        {
            Controls.Add(_warnings);   // Fill: önce eklenir, kalan yeri alır
            Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
            Controls.Add(_bar);
            Controls.Add(_summary);    // Dock=Top: son eklenen en üstte durur
            Controls.Add(Gap());
            foreach (Control c in rows.Reverse()) Controls.Add(c);
            int height = Padding.Vertical + UiTheme.RowHeight * 2;   // uyarı satırlarının yeri
            foreach (Control c in Controls)
                if (c.Dock == DockStyle.Top || c.Dock == DockStyle.Bottom) height += c.Height;
            ClientSize = new Size(UiTheme.SidePanelWidth + UiTheme.SidePanelWidth / 2, height);
            UiTheme.Apply(this);
            _warnings.ForeColor = UiTheme.MutedText;
        }

        /// <summary>Ayarlar değişti: özeti yeniden hesapla.</summary>
        protected async void Recompute()
        {
            int mine = ++_version;
            Preview = null;
            _ok.Enabled = false;
            _summary.ForeColor = UiTheme.MutedText;
            _summary.Text = UiText.T("beats.computing");
            _warnings.Text = "";
            Func<CutCommandPreview> compute = Prepare();
            CutCommandPreview p;
            try { p = await Task.Run(compute); }
            catch (Exception ex) { p = new CutCommandPreview { Error = new EngineError("PREVIEW_FAILED", ex.Message, null, null) }; }
            if (mine != _version || IsDisposed) return;
            Preview = p;
            Show(p);
        }

        /// <summary>Ayarları ARAYÜZ iş parçacığında okur; dönen işlev arka planda çalışır.</summary>
        protected abstract Func<CutCommandPreview> Prepare();

        /// <summary>Özet cümlesi ve onayın açık olup olmayacağı.</summary>
        protected abstract bool Describe(CutCommandPreview p, out string summary);

        protected virtual void Show(CutCommandPreview p)
        {
            string summary;
            bool can = false;
            // analiz yoksa motorun komut satırı ipucu yerine pencerenin kendi düğmesini söyleriz
            if (p.NeedsAnalysis) summary = EngineText.Message(p.Error) + " " + UiText.T("beats.analyzeHint");
            else if (p.Error != null) summary = p.Error.Hint == AnalysisAccess.AnalyzeHint ? EngineText.Message(p.Error) : EngineText.Line(p.Error);
            else can = Describe(p, out summary);
            _summary.Text = summary;
            _summary.ForeColor = can ? UiTheme.Text : UiTheme.Danger;
            var lines = p.Warnings.Take(MaxWarningLines).ToList();
            if (p.Warnings.Count > MaxWarningLines) lines.Add(UiText.F("beats.moreWarnings", p.Warnings.Count - MaxWarningLines));
            _warnings.Text = string.Join("\n", lines);
            _ok.Enabled = can;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Recompute();
        }
    }

    /// <summary>"Kesmelere ses koy…": tür + her kaç kesmede.</summary>
    public sealed class SfxOnCutsDialog : CutDialog
    {
        private readonly RoundComboBox _kind = new RoundComboBox { Name = "cutKind", Dock = DockStyle.Top };
        private readonly SegmentedTabs _every = new SegmentedTabs { Name = "cutEvery", Dock = DockStyle.Top };
        private readonly ProjectDocument _document;
        private readonly long? _from, _to;

        /// <param name="scope">Kapsamı anlatan cümle (tüm proje / seçili kliplerin aralığı).</param>
        public SfxOnCutsDialog(ProjectDocument document, string scope, long? fromMs, long? toMs)
            : base(UiText.T("beats.sfxTitle"), UiText.T("beats.sfxOk"))
        {
            _document = document;
            _from = fromMs;
            _to = toMs;
            _kind.Height = UiTheme.ControlHeight;
            _kind.AccessibleName = UiText.T("beats.sfxKind");
            foreach (SfxKind k in SfxLibrary.Kinds) _kind.Items.Add(SfxText.Name(k.Code));
            string last = SfxMemory.LastKind ?? "whoosh";
            _kind.SelectedIndex = Math.Max(0, SfxLibrary.Kinds.ToList().FindIndex(k => k.Code == last));
            _every.Height = UiTheme.ControlHeight;
            _every.Items.Add(UiText.T("beats.everyCut"));
            _every.Items.Add(UiText.T("beats.everySecondCut"));
            _every.SelectedIndex = 0;
            Build(Line(UiText.T("beats.sfxIntro"), 2), Line(scope, 1), Line(UiText.T("beats.sfxKind"), 1), _kind, Gap(), _every);
            _kind.SelectedIndexChanged += (s, e) => Recompute();
            _every.SelectedIndexChanged += (s, e) => Recompute();
        }

        public string Kind { get { return SfxLibrary.Kinds[Math.Max(0, _kind.SelectedIndex)].Code; } }

        /// <summary>placeSfxOnCuts argümanları (deneme ve gerçek komut aynısını kullanır).</summary>
        public JObject Args
        {
            get
            {
                var a = new JObject { ["kind"] = Kind, ["on"] = "cuts" };
                if (_every.SelectedIndex == 1) a["every"] = 2;
                if (_from.HasValue) a["fromMs"] = _from.Value;
                if (_to.HasValue) a["toMs"] = _to.Value;
                return a;
            }
        }

        protected override Func<CutCommandPreview> Prepare()
        {
            ProjectDocument copy = _document.Clone();
            JObject args = Args;
            return () => CutPreviewPlanner.SfxOnCuts(copy, args);
        }

        protected override bool Describe(CutCommandPreview p, out string summary)
        {
            summary = p.Sounds == 0 ? UiText.T("beats.sfxNone") : UiText.F("beats.sfxSummary", p.Sounds, SfxText.Name(Kind));
            return p.Sounds > 0;
        }
    }

    /// <summary>"Kesmeleri vuruşa hizala…": en çok kaydırma; analiz yoksa "Müziği analiz et".</summary>
    public sealed class SnapCutsDialog : CutDialog
    {
        /// <summary>Motorun snapCutsToBeats varsayılanı.</summary>
        public const int DefaultMaxShiftMs = 120;

        private readonly ScrubSlider _shift = new ScrubSlider { Name = "cutShift", Dock = DockStyle.Top, IsInteger = true, Step = 10 };
        private readonly RoundButton _analyze = new RoundButton { Name = "cutAnalyze", Kind = ButtonKind.Secondary, Dock = DockStyle.Left, Visible = false };
        private readonly ProjectDocument _document;
        private readonly string[] _ids;

        /// <summary>true: pencere "Müziği analiz et" ile kapandı.</summary>
        public bool AnalyzeRequested { get; private set; }

        public SnapCutsDialog(ProjectDocument document, string scope, IEnumerable<string> ids)
            : base(UiText.T("beats.snapTitle"), UiText.T("beats.snapOk"))
        {
            _document = document;
            _ids = ids == null ? null : ids.ToArray();
            JToken schema = CommandRegistry.All.First(c => c.Name == "snapCutsToBeats").ArgsSchema["properties"]["maxShiftMs"];
            _shift.Height = UiTheme.ScrubHeight;
            _shift.Label = UiText.T("beats.maxShift");
            _shift.Description = UiText.T("beats.maxShiftHelp");
            _shift.Minimum = (double)schema["minimum"];
            _shift.Maximum = (double)schema["maximum"];
            _shift.SoftMaximum = 500;
            _shift.Value = DefaultMaxShiftMs;
            _shift.DefaultValue = DefaultMaxShiftMs;
            _analyze.Text = UiText.T("beats.analyze");
            _analyze.Size = new Size(UiTheme.ButtonWidth * 3 / 2, UiTheme.ControlHeight);
            _analyze.Click += (s, e) => { AnalyzeRequested = true; DialogResult = DialogResult.Cancel; };
            Bar.Controls.Add(_analyze);
            Build(Line(UiText.T("beats.snapIntro"), 3), Line(scope, 1), _shift);
            _shift.ValueCommitted += (s, e) => Recompute();
        }

        public JObject Args
        {
            get
            {
                var a = new JObject { ["maxShiftMs"] = (long)_shift.Value };
                if (_ids != null) a["ids"] = new JArray(_ids);
                return a;
            }
        }

        protected override Func<CutCommandPreview> Prepare()
        {
            ProjectDocument copy = _document.Clone();
            JObject args = Args;
            return () => CutPreviewPlanner.SnapToBeats(copy, args);
        }

        protected override void Show(CutCommandPreview p)
        {
            base.Show(p);
            _analyze.Visible = p.NeedsAnalysis;
        }

        protected override bool Describe(CutCommandPreview p, out string summary)
        {
            if (p.Cuts == 0) summary = UiText.T("beats.snapNoCuts");
            else if (p.Moved == 0 && p.Skipped == 0) summary = UiText.T("beats.snapAlready");
            else if (p.Skipped == 0) summary = UiText.F("beats.snapSummary", p.Cuts, p.Moved, p.MaxShiftMs);
            else summary = UiText.F("beats.snapSummarySkipped", p.Cuts, p.Moved, p.MaxShiftMs, p.Skipped);
            return p.Moved > 0;
        }
    }
}
