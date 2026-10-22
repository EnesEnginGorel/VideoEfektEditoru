using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Effects
{
    /// <summary>Efekt kaydedildi: editör kütüphanesi bunu duyunca kullanıcı efektlerini yeniden okur.</summary>
    public sealed class EffectSavedEventArgs : EventArgs
    {
        /// <summary>"user/&lt;code&gt;" — belgenin 'effect' alanında kullanılan başvuru.</summary>
        public string EffectRef { get; set; }
        public int EffectId { get; set; }
    }

    /// <summary>
    /// Kullanıcının kendi SkSL efektini yazdığı ekran: kod kutusu → Derle → satır numaralı hatalar → şemadan oluşan kaydırıcılar →
    /// örnek karede canlı önizleme → "ne kadar ağır" uyarısı → Kaydet. Deneme ve ölçüm Engine'de (EffectTrial), kayıt BLL'de;
    /// form yalnız çağırır ve sonucu gösterir. Derleme ve önizleme arka planda çalışır, "en sonuncu kazanır" (en fazla 1 bekleyen).
    /// </summary>
    public class ShaderEditorForm : Form
    {
        private const int AutoCompileDelayMs = 800;
        private const string BaseTitle = "Shader editörü";

        private readonly EffectLibraryService _library = new EffectLibraryService();
        private readonly CodeEditorBox _code = new CodeEditorBox();
        private readonly ParamPanel _params = new ParamPanel();
        private readonly PictureBox _previewBox = new PictureBox();
        private readonly Label _previewMessage = new Label();
        private readonly TrackBar _timeSlider = new TrackBar();
        private readonly Label _timeLabel = new Label();
        private readonly ListView _errors = new ListView();
        private readonly Label _weightLabel = new Label();
        private readonly Label _statusLabel = new Label();
        private readonly Button _compileButton = new Button();
        private readonly Button _saveButton = new Button();
        private readonly Button _closeButton = new Button();
        private readonly Timer _autoTimer = new Timer { Interval = AutoCompileDelayMs };

        private readonly Bitmap _previewBitmap = new Bitmap(UiTheme.ShaderPreviewWidth, UiTheme.ShaderPreviewHeight, PixelFormat.Format32bppPArgb);
        private readonly byte[] _previewBuffer = new byte[UiTheme.ShaderPreviewWidth * UiTheme.ShaderPreviewHeight * 4];

        private readonly List<EffectProblem> _problems = new List<EffectProblem>();
        private int? _effectId;
        private string _savedCode;
        private string _savedRef;

        // Derleme döngüsü: bir deneme sürerken yeni istek gelirse bayrak kalkar, döngü bitince EN SON metinle bir kez daha çalışır
        private bool _compileRequested;
        private Task _compileLoop;
        private EffectTrialResult _lastTrial;
        private string _lastCompiledCode;
        private string _lastEnvelopeKey;

        // Önizleme döngüsü: aynı kural
        private bool _previewRequested;
        private Task _previewLoop;
        private EffectDescriptor _descriptor;
        private bool _tooHeavy;

        public ShaderEditorForm() : this(EffectTemplates.NewEffectText(null), null)
        {
        }

        /// <summary>code: efekt dosyasının metni; effectId doluysa kayıt o efekti günceller, boşsa yeni efekt ekler.</summary>
        public ShaderEditorForm(string code, int? effectId)
        {
            _effectId = effectId;
            Text = BaseTitle;
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(UiTheme.SidePanelWidth * 4, UiTheme.Gap * 100);
            MinimumSize = new Size(UiTheme.SidePanelWidth * 3, UiTheme.Gap * 75);
            Confirm = text => MessageBox.Show(this, text, "Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

            BuildLayout();

            _code.Code = code ?? "";
            _savedCode = _code.Code;   // açılıştaki metin: ondan farklı her şey "kaydedilmemiş değişiklik"
            _code.CodeChanged += (s, e) => { _autoTimer.Stop(); _autoTimer.Start(); UpdateTitle(); };
            _autoTimer.Tick += async (s, e) => { _autoTimer.Stop(); await CompileNowAsync(); };
            _params.ValuesChanged += (s, e) => { UpdateTimeSlider(false); RequestPreview(); };
            _timeSlider.ValueChanged += (s, e) => { UpdateTimeLabel(); RequestPreview(); };
            _compileButton.Click += async (s, e) => await CompileNowAsync();
            _saveButton.Click += (s, e) => SaveNow();
            _closeButton.Click += (s, e) => Close();
            _errors.DoubleClick += (s, e) => GoToSelectedProblem();
            _errors.Resize += (s, e) => FitMessageColumn();
            Load += async (s, e) => await CompileNowAsync();
            UpdateTitle();
        }

        // ---------------------------------------------------------------- Test/dış kullanım için

        /// <summary>Kapatırken "kaydedilmemiş değişiklik" sorusu. Varsayılan MessageBox; testte değiştirilebilir.</summary>
        public Func<string, bool> Confirm { get; set; }

        /// <summary>Kaydetme başarılı olunca (yeni efekt de, güncelleme de).</summary>
        public event EventHandler<EffectSavedEventArgs> Saved;

        public string Code
        {
            get { return _code.Code; }
            set { _code.Code = value ?? ""; }
        }

        /// <summary>Kaydedilmiş efektin kimliği (henüz kaydedilmediyse null).</summary>
        public int? EffectId { get { return _effectId; } }

        /// <summary>Kaydedilmişse "user/&lt;code&gt;", değilse null.</summary>
        public string EffectRef { get { return _savedRef; } }

        public IList<EffectProblem> Problems { get { return _problems; } }

        public string WeightLabelText { get { return _weightLabel.Text; } }

        public string StatusText { get { return _statusLabel.Text; } }

        /// <summary>Önizleme kutusunda en az bir kez efektli örnek kare çizildi.</summary>
        public bool PreviewHasImage { get; private set; }

        /// <summary>Önizleme yerine görünen metin (görünmüyorsa null).</summary>
        public string PreviewMessageText { get { return _previewMessage.Visible ? _previewMessage.Text : null; } }

        public ParamPanel ParamPanel { get { return _params; } }

        public int CaretLine { get { return _code.CaretLine; } }

        /// <summary>Kaydedilmemiş değişiklik var mı?</summary>
        public bool IsDirty { get { return _code.Code != _savedCode; } }

        public void GoToLine(int line)
        {
            _code.GoToLine(line);
        }

        // ---------------------------------------------------------------- Derleme (arka plan, en sonuncu kazanır)

        /// <summary>
        /// Metni arka planda dener (EffectTrial.Check) ve sonucu ekrana uygular. Bir deneme sürüyorsa yenisi sıraya girer
        /// (en fazla 1 bekleyen, hep en son metinle); dönen görev, en son deneme VE önizlemesi bitince tamamlanır.
        /// </summary>
        public Task CompileNowAsync()
        {
            _autoTimer.Stop();
            _compileRequested = true;
            if (_compileLoop == null || _compileLoop.IsCompleted) _compileLoop = CompileLoopAsync();
            return _compileLoop;
        }

        private async Task CompileLoopAsync()
        {
            while (_compileRequested)
            {
                _compileRequested = false;
                string text = _code.Code;
                SetStatus("Derleniyor…", false);
                EffectTrialResult trial = await Task.Run(() => EffectTrial.Check(text));
                if (IsDisposed) return;
                ApplyTrial(text, trial);
                await RequestPreview();
            }
        }

        private void ApplyTrial(string text, EffectTrialResult trial)
        {
            _lastTrial = trial;
            _lastCompiledCode = text;

            _problems.Clear();
            _problems.AddRange(trial.Problems);
            FillErrorList();

            if (!trial.Ok)
            {
                _weightLabel.Text = "hatalı · " + trial.Problems.Count + " hata";
                _weightLabel.ForeColor = UiTheme.Danger;
                SetStatus("Derlenemedi: " + trial.Problems.Count + " hata. " + trial.Problems[0], true);
                return;
            }

            ApplyDescriptor(trial.Descriptor);
            _tooHeavy = trial.Weight == "çok ağır";
            _weightLabel.Text = _tooHeavy ? "çok ağır · önizleme kapalı" : trial.Weight + " · ~" + FormatMs(trial.Estimated1080pMs) + " ms/kare 1080p";
            _weightLabel.ForeColor = trial.Weight == "hafif" ? UiTheme.Text : (trial.Weight == "orta" ? UiTheme.Accent : UiTheme.Danger);
            SetStatus("Derlendi. " + trial.WeightText, _tooHeavy);
        }

        /// <summary>Parametre panelini efektin yeni şemasıyla kurar; aynı adlı ve aynı türdeki parametrelerin değerleri korunur.</summary>
        private void ApplyDescriptor(EffectDescriptor d)
        {
            JObject previous = _descriptor != null ? _params.GetValues() : null;
            string envelopeKey = EnvelopeKey(d.Meta.Envelope);
            bool keepEnvelope = previous != null && envelopeKey == _lastEnvelopeKey;

            JObject carry = null;
            if (previous != null)
            {
                carry = new JObject();
                var ps = new JObject();
                JObject old = previous["params"] as JObject;
                if (old != null)
                {
                    foreach (EffectParam p in d.Params)
                    {
                        JToken v = old[p.Name];
                        if (v == null) continue;
                        bool typeOk = p.Type == "color" ? v.Type == JTokenType.String : (v.Type == JTokenType.Integer || v.Type == JTokenType.Float);
                        if (typeOk) ps[p.Name] = v;
                    }
                }
                carry["params"] = ps;
                if (keepEnvelope && previous["envelope"] != null) carry["envelope"] = previous["envelope"];
            }

            _descriptor = d;
            _lastEnvelopeKey = envelopeKey;
            _params.Bind(d, carry);
            UpdateTimeSlider(!keepEnvelope);
        }

        private static string EnvelopeKey(EnvelopeSpec e)
        {
            return e.AttackMs + "/" + e.HoldMs + "/" + e.DecayMs + "/" + e.Curve;
        }

        // ---------------------------------------------------------------- Önizleme (arka plan, en sonuncu kazanır)

        private Task RequestPreview()
        {
            _previewRequested = true;
            if (_previewLoop == null || _previewLoop.IsCompleted) _previewLoop = PreviewLoopAsync();
            return _previewLoop;
        }

        private async Task PreviewLoopAsync()
        {
            while (_previewRequested)
            {
                _previewRequested = false;
                if (_descriptor == null) continue;
                if (_tooHeavy)
                {
                    PreviewHasImage = false;
                    _previewMessage.Text = "Efekt çok ağır; önizleme kapalı";
                    _previewMessage.Visible = true;
                    continue;
                }

                EffectDescriptor d = _descriptor;
                JObject values = _params.GetValues();
                long at = _timeSlider.Value;
                string error = null;
                bool ok = await Task.Run(() => EffectTrial.RenderPreview(d, values, at, _previewBuffer, UiTheme.ShaderPreviewWidth, UiTheme.ShaderPreviewHeight, out error));
                if (IsDisposed) return;

                if (ok)
                {
                    CopyToBitmap();
                    _previewBox.Invalidate();
                    _previewMessage.Visible = false;
                    PreviewHasImage = true;
                }
                else
                {
                    SetStatus("Önizleme çizilemedi: " + error, true);
                }
            }
        }

        private void CopyToBitmap()
        {
            BitmapData data = _previewBitmap.LockBits(new Rectangle(0, 0, _previewBitmap.Width, _previewBitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes = _previewBitmap.Width * 4;
                for (int y = 0; y < _previewBitmap.Height; y++)
                    Marshal.Copy(_previewBuffer, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
            }
            finally
            {
                _previewBitmap.UnlockBits(data);
            }
        }

        /// <summary>Zaman kaydırıcısının aralığı = zarfın toplam süresi; resetToPeak ise kaydırıcı zarfın tepe anına (attackMs) gelir.</summary>
        private void UpdateTimeSlider(bool resetToPeak)
        {
            JObject env = _params.GetValues()["envelope"] as JObject;
            int attack = env != null && env["attackMs"] != null ? (int)env["attackMs"] : 0;
            int total = attack + (env != null && env["holdMs"] != null ? (int)env["holdMs"] : 0) + (env != null && env["decayMs"] != null ? (int)env["decayMs"] : 0);
            _timeSlider.Maximum = Math.Max(1, total);
            _timeSlider.TickFrequency = Math.Max(1, _timeSlider.Maximum / 10);
            _timeSlider.Value = Math.Min(_timeSlider.Maximum, resetToPeak ? attack : _timeSlider.Value);
            UpdateTimeLabel();
        }

        private void UpdateTimeLabel()
        {
            _timeLabel.Text = "Zaman: " + _timeSlider.Value + " / " + _timeSlider.Maximum + " ms";
        }

        // ---------------------------------------------------------------- Kaydet

        /// <summary>
        /// Efekti BLL ile kaydeder. Son derleme (metin değişmediyse) hatalıysa kaydetmez. Başarıda başlık "&lt;ad&gt; — user/&lt;code&gt;" olur
        /// ve Saved olayı çıkar; BLL hatası durum satırına ve hata listesine (satır numarası ayrıştırılarak) yazılır.
        /// </summary>
        public DataResult<EffectDefinition> SaveNow()
        {
            if (_lastTrial != null && !_lastTrial.Ok && _lastCompiledCode == _code.Code)
            {
                string msg = "Önce hataları düzeltin (" + _lastTrial.Problems.Count + " hata).";
                SetStatus(msg, true);
                return DataResult<EffectDefinition>.Fail(msg);
            }

            DataResult<EffectDefinition> result;
            try
            {
                result = _library.SaveUserEffect(_effectId, _code.Code);
            }
            catch (Exception ex)
            {
                result = DataResult<EffectDefinition>.Fail("Efekt kaydedilemedi: " + ex.Message);
            }

            if (!result.Success)
            {
                ShowSaveFailure(result.Message);
                return result;
            }

            EffectDefinition saved = result.Data;
            _effectId = saved.EffectDefinitionId;
            _savedCode = _code.Code;
            _savedRef = "user/" + saved.Code;
            UpdateTitle();
            SetStatus("Efekt kaydedildi: " + _savedRef, false);

            var handler = Saved;
            if (handler != null) handler(this, new EffectSavedEventArgs { EffectRef = _savedRef, EffectId = saved.EffectDefinitionId });
            return result;
        }

        private static readonly Regex BulletLine = new Regex(@"^\s*•\s*(?:Satır\s+(\d+):\s*)?(.*)$", RegexOptions.Compiled);

        /// <summary>BLL mesajı "Efekt derlenemedi:\n• Satır 5: ..." biçimindedir: satırlar listeye, ilk satır durum çubuğuna.</summary>
        private void ShowSaveFailure(string message)
        {
            string kind = message.StartsWith("Efekt derlenemedi", StringComparison.Ordinal) ? "compile"
                : (message.StartsWith("Efekt dosyası geçersiz", StringComparison.Ordinal) ? "header" : "save");
            _problems.Clear();
            foreach (string raw in message.Replace("\r", "").Split('\n'))
            {
                Match m = BulletLine.Match(raw);
                if (!m.Success) continue;
                int line = m.Groups[1].Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
                _problems.Add(new EffectProblem { Line = line, Kind = kind, Message = m.Groups[2].Value });
            }
            if (_problems.Count == 0) _problems.Add(new EffectProblem { Line = 0, Kind = "save", Message = message.Replace("\r", " ").Replace("\n", " ") });
            FillErrorList();
            SetStatus(message, true);
        }

        // ---------------------------------------------------------------- Yerleşim

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Gap) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ButtonHeight + UiTheme.Gap));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ErrorListHeight));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));

            // Araç şeridi: düğmeler solda, ağırlık etiketi sağda
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true };
            SetupButton(_compileButton, "Derle (F5)");
            SetupButton(_saveButton, "Kaydet (Ctrl+S)");
            SetupButton(_closeButton, "Kapat");
            buttons.Controls.Add(_compileButton);
            buttons.Controls.Add(_saveButton);
            buttons.Controls.Add(_closeButton);
            _weightLabel.Dock = DockStyle.Fill;
            _weightLabel.TextAlign = ContentAlignment.MiddleRight;
            _weightLabel.Font = UiTheme.BoldFont;
            _weightLabel.AutoEllipsis = true;
            bar.Controls.Add(buttons, 0, 0);
            bar.Controls.Add(_weightLabel, 1, 0);
            root.Controls.Add(bar, 0, 0);

            // Orta: sol kod kutusu | sağ önizleme + zaman + parametreler
            var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.SidePanelWidth + UiTheme.LabelWidth));
            _code.Dock = DockStyle.Fill;
            middle.Controls.Add(_code, 0, 0);
            middle.Controls.Add(BuildRightPanel(), 1, 0);
            root.Controls.Add(middle, 0, 1);

            // Hata listesi
            _errors.Dock = DockStyle.Fill;
            _errors.View = View.Details;
            _errors.FullRowSelect = true;
            _errors.GridLines = true;
            _errors.MultiSelect = false;
            _errors.HideSelection = false;
            _errors.BackColor = UiTheme.Surface;
            _errors.Columns.Add("Satır", UiTheme.ButtonWidth / 2);
            _errors.Columns.Add("Tür", UiTheme.ButtonWidth);
            _errors.Columns.Add("Mesaj", UiTheme.SidePanelWidth * 2);
            root.Controls.Add(_errors, 0, 2);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 3);

            Controls.Add(root);
        }

        private Control BuildRightPanel()
        {
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Gap, 0, 0, 0) };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ShaderPreviewHeight + UiTheme.Gap));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ButtonHeight + UiTheme.SmallGap));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            _previewBox.Size = new Size(UiTheme.ShaderPreviewWidth, UiTheme.ShaderPreviewHeight);
            _previewBox.Image = _previewBitmap;
            _previewBox.SizeMode = PictureBoxSizeMode.Normal;
            _previewBox.BackColor = UiTheme.PreviewBackground;
            _previewMessage.Text = "";
            _previewMessage.Dock = DockStyle.Fill;
            _previewMessage.TextAlign = ContentAlignment.MiddleCenter;
            _previewMessage.ForeColor = UiTheme.CardSelectedText;
            _previewMessage.BackColor = UiTheme.PreviewBackground;
            _previewMessage.Visible = false;
            _previewBox.Controls.Add(_previewMessage);
            var previewHost = new Panel { Dock = DockStyle.Fill };
            previewHost.Controls.Add(_previewBox);
            right.Controls.Add(previewHost, 0, 0);

            _timeLabel.Dock = DockStyle.Fill;
            _timeLabel.TextAlign = ContentAlignment.MiddleLeft;
            right.Controls.Add(_timeLabel, 0, 1);

            _timeSlider.Dock = DockStyle.Fill;
            _timeSlider.Minimum = 0;
            _timeSlider.Maximum = 1;
            right.Controls.Add(_timeSlider, 0, 2);

            _params.Dock = DockStyle.Fill;
            right.Controls.Add(_params, 0, 3);
            return right;
        }

        private static void SetupButton(Button b, string text)
        {
            b.Text = text;
            b.Width = UiTheme.ButtonWidth + UiTheme.Gap * 2;
            b.Height = UiTheme.ButtonHeight;
        }

        private void FillErrorList()
        {
            _errors.BeginUpdate();
            _errors.Items.Clear();
            foreach (EffectProblem p in _problems)
            {
                var item = new ListViewItem(p.Line > 0 ? p.Line.ToString(CultureInfo.InvariantCulture) : "—");
                item.SubItems.Add(KindText(p.Kind));
                item.SubItems.Add(p.Message);
                item.Tag = p;
                _errors.Items.Add(item);
            }
            _errors.EndUpdate();
            FitMessageColumn();
        }

        /// <summary>Son sütun (Mesaj) kalan genişliği doldurur; uzun mesaj kesilmesin diye listenin sonuna kadar uzanır.</summary>
        private void FitMessageColumn()
        {
            if (_errors.Columns.Count < 3) return;
            int used = _errors.Columns[0].Width + _errors.Columns[1].Width;
            _errors.Columns[2].Width = Math.Max(UiTheme.SidePanelWidth, _errors.ClientSize.Width - used);
        }

        private static string KindText(string kind)
        {
            switch (kind)
            {
                case "header": return "Üst bilgi";
                case "compile": return "Derleme";
                default: return "Kayıt";
            }
        }

        private void GoToSelectedProblem()
        {
            if (_errors.SelectedItems.Count == 0) return;
            var p = _errors.SelectedItems[0].Tag as EffectProblem;
            if (p != null && p.Line > 0) _code.GoToLine(p.Line);
        }

        private void SetStatus(string text, bool isError)
        {
            _statusLabel.Text = (text ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            _statusLabel.ForeColor = isError ? UiTheme.Danger : UiTheme.Text;
        }

        private void UpdateTitle()
        {
            string title;
            if (_savedRef != null) title = (_lastTrial != null && _lastTrial.Descriptor != null ? _lastTrial.Descriptor.Meta.Name : BaseTitle) + " — " + _savedRef;
            else title = BaseTitle;
            Text = IsDirty && _savedRef != null ? title + " *" : title;
        }

        private static string FormatMs(double ms)
        {
            var turkish = new CultureInfo("tr-TR");
            return ms >= 10 ? ms.ToString("0", turkish) : ms.ToString("0.0", turkish);
        }

        // ---------------------------------------------------------------- Klavye ve kapanış

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5) { var ignored = CompileNowAsync(); return true; }
            if (keyData == (Keys.Control | Keys.S)) { SaveNow(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            if (IsDirty && Confirm != null && !Confirm("Kaydedilmemiş değişiklikler var. Yine de kapatılsın mı?"))
            {
                e.Cancel = true;
                return;
            }
            _autoTimer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _autoTimer.Dispose();
                _previewBox.Image = null;
                _previewBitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
