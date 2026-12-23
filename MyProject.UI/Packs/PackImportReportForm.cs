using System.Windows.Forms;
using MyProject.BLL;
using MyProject.UI.Controls;

namespace MyProject.UI.Packs
{
    /// <summary>
    /// İçe aktarma raporu: yeni paket, eklenen/yeniden kullanılan efekt ve presetler, yeniden adlandırmalar, uyarılar.
    /// Yalnız gösterir; metni PackImportReport.Summary() üretir.
    /// </summary>
    public class PackImportReportForm : Form
    {
        private readonly Label _text = new Label();

        public PackImportReportForm(PackImportReport report)
        {
            Text = UiText.T("packs.importReport");
            UiTheme.Apply(this);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new System.Drawing.Size(UiTheme.SidePanelWidth * 2, UiTheme.SidePanelWidth);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight + UiTheme.Space3 + UiTheme.Space2));

            _text.AutoSize = false;
            _text.Dock = DockStyle.Fill;
            _text.BackColor = UiTheme.SurfaceRaised;
            _text.ForeColor = UiTheme.Text;
            _text.Text = report == null ? string.Empty : UiTerms.Localize(report.Summary());
            var card = new CardPanel { HeaderText = UiTerms.ComboImported, Dock = DockStyle.Fill };
            card.Controls.Add(_text);
            root.Controls.Add(card, 0, 0);

            var ok = new RoundButton { Text = UiText.T("common.ok"), Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, DialogResult = DialogResult.OK, Margin = Padding.Empty };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, UiTheme.Space3, 0, 0) };
            bar.Controls.Add(ok);
            root.Controls.Add(bar, 0, 1);

            AcceptButton = ok;
            Controls.Add(root);
        }

        /// <summary>Gösterilen rapor metni (test için).</summary>
        public string ReportText { get { return _text.Text; } }
    }
}
