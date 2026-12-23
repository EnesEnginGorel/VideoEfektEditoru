using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Effects.Glsl;
using MyProject.UI.Controls;

namespace MyProject.UI.Effects
{
    /// <summary>
    /// "GLSL'den dönüştür" penceresi: solda GLSL / ShaderToy / ISF yapıştırılır, sağda dönüştürülmüş SkSL ve altta uyarı listesi görünür.
    /// Uyarı satırına tıklayınca soldaki kodda ilgili satır seçilir. Kaynak adresi ve lisans yazılırsa efektin üst bilgisine girer.
    /// Dönüştürme MyProject.Effects.Glsl.GlslConverter'ın işidir (burada iş mantığı yok); "Editöre aktar" ile sonuç Shader editörüne gider.
    /// </summary>
    public class GlslImportForm : Form
    {
        private const int ConvertDelayMs = 500;

        private readonly CodeEditorBox _input = new CodeEditorBox();
        private readonly CodeEditorBox _output = new CodeEditorBox();
        private readonly DataGridView _warnings = new DataGridView();
        private readonly RoundInputBox _codeBox = new RoundInputBox { PlaceholderText = UiText.T("glsl.codeHint"), AccessibleName = UiText.T("glsl.codeName") };
        private readonly RoundInputBox _nameBox = new RoundInputBox { PlaceholderText = UiText.T("glsl.nameHint"), AccessibleName = UiText.T("glsl.nameName") };
        private readonly RoundInputBox _sourceBox = new RoundInputBox { PlaceholderText = UiText.T("glsl.sourceHint"), AccessibleName = UiText.T("glsl.sourceName") };
        private readonly RoundInputBox _licenseBox = new RoundInputBox { PlaceholderText = UiText.T("glsl.licenseHint"), AccessibleName = UiText.T("glsl.licenseName") };
        private readonly RoundInputBox _authorBox = new RoundInputBox { PlaceholderText = UiText.T("glsl.authorHint"), AccessibleName = UiText.T("glsl.authorName") };
        private readonly Label _statusLabel = new Label();
        private readonly RoundButton _importButton = new RoundButton { Kind = ButtonKind.Primary };
        private readonly RoundButton _closeButton = new RoundButton { Kind = ButtonKind.Ghost };
        private readonly Timer _timer = new Timer { Interval = ConvertDelayMs };

        private GlslConversionResult _result;
        private readonly List<GlslWarning> _warningList = new List<GlslWarning>();

        public GlslImportForm()
        {
            Text = UiText.T("glsl.title");
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(UiTheme.SidePanelWidth * 4, UiTheme.Gap * 100);
            MinimumSize = new Size(UiTheme.SidePanelWidth * 3, UiTheme.Gap * 75);
            ShowInTaskbar = false;

            BuildLayout();

            _input.CodeChanged += (s, e) => { _timer.Stop(); _timer.Start(); };
            _timer.Tick += (s, e) => { _timer.Stop(); ConvertNow(); };
            foreach (RoundInputBox b in new[] { _codeBox, _nameBox, _sourceBox, _licenseBox, _authorBox })
                b.TextChanged += (s, e) => { _timer.Stop(); _timer.Start(); };
            _warnings.CellClick += (s, e) => { if (e.RowIndex >= 0) GoToWarning(e.RowIndex); };
            _warnings.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && _warnings.SelectedRows.Count > 0) { GoToWarning(_warnings.SelectedRows[0].Index); e.Handled = true; }
            };
            _importButton.Click += (s, e) => Accept();
            _closeButton.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            _output.InnerTextBox.ReadOnly = true;   // sağ taraf yalnız önizleme: düzenleme editörde yapılır
            UpdateState();
        }

        // ---------------------------------------------------------------- Dış kullanım / test

        /// <summary>Sol kutudaki GLSL / ShaderToy / ISF metni. Atamak dönüştürmeyi hemen çalıştırır.</summary>
        public string GlslText
        {
            get { return _input.Code; }
            set { _input.Code = value ?? ""; ConvertNow(); }
        }

        public string EffectCode { get { return _codeBox.Text; } set { _codeBox.Text = value ?? ""; } }
        public string EffectName { get { return _nameBox.Text; } set { _nameBox.Text = value ?? ""; } }
        public string SourceUrl { get { return _sourceBox.Text; } set { _sourceBox.Text = value ?? ""; } }
        public string License { get { return _licenseBox.Text; } set { _licenseBox.Text = value ?? ""; } }
        public string Author { get { return _authorBox.Text; } set { _authorBox.Text = value ?? ""; } }

        /// <summary>Son dönüştürme sonucu (henüz yoksa null).</summary>
        public GlslConversionResult Result { get { return _result; } }

        /// <summary>Sağdaki önizlemenin metni = dönüştürülmüş SkSL.</summary>
        public string OutputSksl { get { return _output.Code; } }

        /// <summary>Uyarı listesindeki satır sayısı.</summary>
        public int WarningRowCount { get { return _warnings.Rows.Count; } }

        /// <summary>"Editöre aktar" ile alınan SkSL (aktarılmadıysa null).</summary>
        public string ImportedSksl { get; private set; }

        /// <summary>Sol kutuda imlecin bulunduğu satır (uyarıya tıklayınca oraya gider).</summary>
        public int InputCaretLine { get { return _input.CaretLine; } }

        /// <summary>Sol kutuda seçili metin (uyarıya tıklayınca ilgili satır).</summary>
        public string InputSelectedText { get { return _input.InnerTextBox.SelectedText; } }

        public bool ImportEnabled { get { return _importButton.Enabled; } }

        public string StatusText { get { return _statusLabel.Text; } }

        /// <summary>Uyarı listesinin i. satırına gider (soldaki kodda o satırı seçer; satırı 0 olan uyarı hiçbir şey yapmaz).</summary>
        public void GoToWarning(int index)
        {
            if (index < 0 || index >= _warningList.Count) return;
            int line = _warningList[index].Line;
            if (line > 0) _input.GoToLine(line);
        }

        /// <summary>Bekleyen dönüştürmeyi beklemeden şimdi yapar.</summary>
        public void ConvertNow()
        {
            _timer.Stop();
            string text = _input.Code;
            if (string.IsNullOrWhiteSpace(text))
            {
                _result = null;
                _output.Code = "";
                _warningList.Clear();
                _warnings.Rows.Clear();
                UpdateState();
                return;
            }

            var opt = new GlslConvertOptions
            {
                Code = _codeBox.Text,
                Name = _nameBox.Text,
                Source = _sourceBox.Text,
                License = _licenseBox.Text,
                Author = _authorBox.Text
            };
            GlslConversionResult r;
            try
            {
                r = GlslConverter.Convert(text, opt);
            }
            catch (Exception ex)
            {
                _result = null;
                _output.Code = "";
                _warningList.Clear();
                _warnings.Rows.Clear();
                SetStatus(UiText.F("glsl.failed", ex.Message), true);
                _importButton.Enabled = false;
                return;
            }
            _result = r;
            _output.Code = r.Sksl;
            _output.HighlightNow();

            _warningList.Clear();
            _warningList.AddRange(r.Warnings);
            _warnings.Rows.Clear();
            foreach (GlslWarning w in _warningList)
            {
                int row = _warnings.Rows.Add(w.Line > 0 ? w.Line.ToString(CultureInfo.InvariantCulture) : "—", w.Code, w.Message + (string.IsNullOrEmpty(w.Hint) ? "" : "  → " + w.Hint));
                _warnings.Rows[row].Tag = w;
            }
            foreach (CompileError e in r.CompileErrors)
            {
                int src = r.SourceLineOf(e.Line);
                int row = _warnings.Rows.Add(src > 0 ? src.ToString(CultureInfo.InvariantCulture) : "—", "DERLEME", e.Message);
                _warningList.Add(new GlslWarning { Line = src, Code = "DERLEME", Message = e.Message });
            }
            UpdateState();
        }

        /// <summary>"Editöre aktar": dönüştürülmüş metni ImportedSksl'e koyar ve pencereyi kapatır (DialogResult.OK).</summary>
        public void Accept()
        {
            if (_result == null || string.IsNullOrEmpty(_result.Sksl)) return;
            ImportedSksl = _result.Sksl;
            DialogResult = DialogResult.OK;
            Close();
        }

        // ---------------------------------------------------------------- Durum

        private void UpdateState()
        {
            _importButton.Enabled = _result != null && !string.IsNullOrEmpty(_result.Sksl);
            if (_result == null) { SetStatus(UiText.T("glsl.paste"), false); return; }

            int warn = _result.Warnings.Count;
            string dialect = _result.DetectedDialect == "shadertoy" ? "ShaderToy" : _result.DetectedDialect == "isf" ? "ISF" : "GLSL";
            if (_result.Compiled)
                SetStatus(warn > 0 ? UiText.F("glsl.compiledWarnings", dialect, warn) : UiText.F("glsl.compiled", dialect), false);
            else
                SetStatus(UiText.F("glsl.notCompiled", dialect, _result.CompileErrors.Count > 0 ? _result.CompileErrors[0].ToString() : UiText.T("glsl.unknownError")), true);
        }

        private void SetStatus(string text, bool isError)
        {
            _statusLabel.Text = (text ?? "").Replace("\r", " ").Replace("\n", " ");
            _statusLabel.ForeColor = isError ? UiTheme.Danger : UiTheme.Text;
        }

        // ---------------------------------------------------------------- Yerleşim

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space2));   // alanlar
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));                         // başlıklar
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));                                       // iki kod kutusu
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ErrorListHeight));                   // uyarılar
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space2));    // düğmeler
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.RowHeight));                         // durum

            // Üst şerit: kod, ad, kaynak, lisans, yazar
            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = new Padding(0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16f));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16f));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
            AddField(fields, _codeBox, 0);
            AddField(fields, _nameBox, 1);
            AddField(fields, _sourceBox, 2);
            AddField(fields, _licenseBox, 3);
            AddField(fields, _authorBox, 4);
            root.Controls.Add(fields, 0, 0);

            // Başlıklar
            var heads = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            heads.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            heads.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            heads.Controls.Add(MakeHeading(UiText.T("glsl.inputCaption")), 0, 0);
            heads.Controls.Add(MakeHeading(UiText.T("glsl.outputCaption")), 1, 0);
            root.Controls.Add(heads, 0, 1);

            // İki kod kutusu
            var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            _input.Dock = DockStyle.Fill;
            _input.Margin = new Padding(0, 0, UiTheme.Space2, 0);
            _input.AccessibleName = UiText.T("glsl.inputName");
            _output.Dock = DockStyle.Fill;
            _output.Margin = new Padding(UiTheme.Space2, 0, 0, 0);
            _output.AccessibleName = UiText.T("glsl.outputName");
            middle.Controls.Add(_input, 0, 0);
            middle.Controls.Add(_output, 1, 0);
            root.Controls.Add(middle, 0, 2);

            // Uyarı listesi (ShaderEditorForm hata listesiyle aynı görünüm)
            _warnings.Dock = DockStyle.Fill;
            _warnings.ReadOnly = true;
            _warnings.AllowUserToAddRows = false;
            _warnings.AllowUserToDeleteRows = false;
            _warnings.AllowUserToResizeRows = false;
            _warnings.MultiSelect = false;
            _warnings.RowHeadersVisible = false;
            _warnings.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _warnings.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _warnings.AccessibleName = UiText.T("glsl.warnings");
            _warnings.Columns.Add("line", UiText.T("shader.line"));
            _warnings.Columns.Add("code", UiText.T("effects.code"));
            _warnings.Columns.Add("message", UiText.T("glsl.warningHint"));
            _warnings.Columns[0].Width = UiTheme.ButtonWidth / 2;
            _warnings.Columns[1].Width = UiTheme.ButtonWidth + UiTheme.Space5;
            _warnings.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            foreach (DataGridViewColumn c in _warnings.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            root.Controls.Add(_warnings, 0, 3);

            // Düğmeler
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0) };
            SetupButton(_importButton, UiText.T("glsl.toEditor"));
            SetupButton(_closeButton, UiText.T("export.close"));
            buttons.Controls.Add(_importButton);
            buttons.Controls.Add(_closeButton);
            root.Controls.Add(buttons, 0, 4);

            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.AutoEllipsis = true;
            root.Controls.Add(_statusLabel, 0, 5);

            Controls.Add(root);
        }

        private static void AddField(TableLayoutPanel table, RoundInputBox box, int column)
        {
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(column == 0 ? 0 : UiTheme.Space2, 0, 0, 0);
            table.Controls.Add(box, column, 0);
        }

        private static Label MakeHeading(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.MutedText };
        }

        private static void SetupButton(RoundButton b, string text)
        {
            b.Text = text;
            b.Width = UiTheme.ButtonWidth + UiTheme.Space5;
            b.Height = UiTheme.ControlHeight;
            b.AccessibleName = text;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
