using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>
    /// T5-2 "Kesim raporu…": motorun kesim–vuruş raporunu (CutReport JSON'u) tablo ve özet olarak gösterir; formda hesap yoktur.
    /// Satıra tıklayınca oynatma kafası o kesmeye gider. Alttaki "Kesmeleri vuruşa hizala…" var olan pencereyi açtırır.
    /// </summary>
    public sealed class CutReportDialog : Form
    {
        private const int VisibleRows = 8;
        private static int ContentWidth { get { return UiTheme.SidePanelWidth * 3 / 2; } }

        private readonly Label _summary = new Label { Name = "cutReportSummary", TextAlign = ContentAlignment.TopLeft };
        private readonly ListBox _rows = new ListBox { Name = "cutReportRows", DrawMode = DrawMode.OwnerDrawFixed, BorderStyle = BorderStyle.None, IntegralHeight = false };
        private readonly List<string[]> _cells = new List<string[]>();
        private readonly List<long> _times = new List<long>();
        private readonly List<bool> _off = new List<bool>();
        private readonly RoundButton _align = new RoundButton { Name = "cutReportAlign", Kind = ButtonKind.Secondary };
        private readonly RoundButton _close = new RoundButton { Name = "cutReportClose", Kind = ButtonKind.Primary };

        /// <summary>true: pencere "Kesmeleri vuruşa hizala…" ile kapandı.</summary>
        public bool AlignRequested { get; private set; }
        /// <summary>Test/tanı: tablo satırları ("kesme | vuruş | sapma").</summary>
        public IList<string> Rows { get { return _cells.Select(c => string.Join(" | ", c)).ToList(); } }
        public string SummaryText { get { return _summary.Text; } }

        public CutReportDialog(JObject report, Action<long> seek)
        {
            Text = UiText.T("cuts.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;

            long threshold = (long)report["thresholdMs"];
            foreach (JObject c in (JArray)report["cuts"])
            {
                long at = (long)c["atMs"], off = (long)c["deviationMs"];
                _times.Add(at);
                _off.Add(Math.Abs(off) > threshold);
                _cells.Add(new[]
                {
                    Sfx.SfxDialog.Seconds(at), Sfx.SfxDialog.Seconds((long)c["beatMs"]),
                    off == 0 ? UiText.T("cuts.exact") : off > 0 ? UiText.F("cuts.late", off) : UiText.F("cuts.early", -off)
                });
            }

            int pad = UiTheme.Space4, width = ContentWidth, y = pad;
            _summary.Text = Summary(report);
            _summary.SetBounds(pad, y, width, UiTheme.RowHeight * 2);
            y = _summary.Bottom + UiTheme.Space2;
            var header = new Label[3];
            string[] names = { UiText.T("cuts.colCut"), UiText.T("cuts.colBeat"), UiText.T("cuts.colOff") };
            for (int i = 0; i < 3; i++)
            {
                header[i] = new Label { Text = names[i], Font = UiTheme.BoldFont, TextAlign = ContentAlignment.MiddleLeft };
                header[i].SetBounds(pad + i * width / 3 + UiTheme.Space2, y, width / 3 - UiTheme.Space2, UiTheme.RowHeight);
                Controls.Add(header[i]);
            }
            y += UiTheme.RowHeight;
            _rows.ItemHeight = UiTheme.RowHeight;
            _rows.SetBounds(pad, y, width, UiTheme.RowHeight * VisibleRows);
            _rows.AccessibleName = UiText.T("cuts.title");
            foreach (string[] c in _cells) _rows.Items.Add(string.Join(" | ", c));
            _rows.DrawItem += DrawRow;
            _rows.SelectedIndexChanged += (s, e) => { if (_rows.SelectedIndex >= 0 && seek != null) seek(_times[_rows.SelectedIndex]); };
            y = _rows.Bottom + UiTheme.Space2;
            var hint = new Label { Text = UiText.T("cuts.hint"), TextAlign = ContentAlignment.MiddleLeft };
            hint.SetBounds(pad, y, width, UiTheme.RowHeight);
            y = hint.Bottom + pad;

            _align.Text = UiText.T("cuts.align");
            _close.Text = UiText.T("cuts.close");
            _align.SetBounds(pad, y, UiTheme.ButtonWidth * 2, UiTheme.ControlHeight);
            _close.SetBounds(pad + width - UiTheme.ButtonWidth, y, UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _align.Enabled = _cells.Count > 0;
            _align.Click += (s, e) => { AlignRequested = true; DialogResult = DialogResult.OK; };
            _close.Click += (s, e) => DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { _summary, _rows, hint, _align, _close });
            ClientSize = new Size(width + 2 * pad, y + UiTheme.ControlHeight + pad);
            AcceptButton = _close;
            CancelButton = _close;

            UiTheme.Apply(this);
            hint.ForeColor = UiTheme.MutedText;
            _rows.BackColor = UiTheme.Surface;
            _rows.ForeColor = UiTheme.Text;
        }

        /// <summary>Özet cümlesi: sayılar rapordan olduğu gibi alınır.</summary>
        private static string Summary(JObject r)
        {
            int count = (int)r["cutCount"], outside = (int)r["outsideMusic"];
            string text = count == 0
                ? UiText.T("cuts.none")
                : UiText.F("cuts.summary", count, (int)r["onBeatCount"], (long)r["thresholdMs"],
                    UiText.F("common.percent", UiText.Number((double)r["onBeatRatio"] * 100.0, "0")), UiText.Number((double)r["medianAbsMs"], "0"));
            return outside > 0 ? text + " " + UiText.F("cuts.outside", outside) : text;
        }

        private void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(selected ? UiTheme.Accent : UiTheme.Surface)) e.Graphics.FillRectangle(back, e.Bounds);
            string[] c = _cells[e.Index];
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            for (int i = 0; i < 3; i++)
            {
                Color color = selected ? UiTheme.AccentText : i == 2 && _off[e.Index] ? UiTheme.Danger : UiTheme.Text;
                var r = new Rectangle(e.Bounds.X + i * e.Bounds.Width / 3 + UiTheme.Space2, e.Bounds.Y, e.Bounds.Width / 3 - UiTheme.Space2, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, c[i], UiTheme.BodyFont, r, color, flags);
            }
        }
    }
}
