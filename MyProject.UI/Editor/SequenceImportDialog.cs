using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MyProject.UI.Controls;
using MyProject.UI.Theme;
using MyProject.Video;

namespace MyProject.UI.Editor
{
    /// <summary>G83: "PNG dizisi mi, tek resim mi?" sorusunun cevabı.</summary>
    internal sealed class SequenceChoice
    {
        /// <summary>true = bütün dizi video olarak eklensin; false = yalnız seçilen resim.</summary>
        public bool AsSequence;
        /// <summary>Dizinin kare hızı (yalnız AsSequence).</summary>
        public FrameRate Fps;
    }

    /// <summary>
    /// G83: seçilen PNG bir dizinin parçasıysa sorulur. Dizi tespiti burada DEĞİL (MyProject.Video.PngSequence); pencere yalnız
    /// sorar ve cevabı verir. İptal = null (dosya eklenmez).
    /// </summary>
    internal sealed class SequenceImportDialog : Form
    {
        private readonly NumberBox _fps = new NumberBox();
        private readonly RoundButton _asSequence = new RoundButton { Text = UiText.T("sequence.asSequence"), Kind = ButtonKind.Primary, DialogResult = DialogResult.Yes };
        private readonly RoundButton _asImage = new RoundButton { Text = UiText.T("sequence.singleImage"), Kind = ButtonKind.Secondary, DialogResult = DialogResult.No };
        private readonly RoundButton _cancel = new RoundButton { Text = UiText.T("common.abort"), Kind = ButtonKind.Ghost, DialogResult = DialogResult.Cancel };

        public SequenceImportDialog(PngSequenceInfo sequence)
        {
            if (sequence == null) throw new ArgumentNullException("sequence");

            Text = "PNG dizisi";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            int textWidth = UiTheme.SidePanelWidth * 3 / 2;
            var table = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(UiTheme.Space3) };
            table.Controls.Add(new Label
            {
                AutoSize = true, MaximumSize = new Size(textWidth, 0), Margin = new Padding(0, 0, 0, UiTheme.Space3),
                Text = UiText.F("sequence.message", sequence.Count.ToString(CultureInfo.InvariantCulture), sequence.RangeText)
            });
            if (sequence.Warning != null)
                table.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(textWidth, 0), Margin = new Padding(0, 0, 0, UiTheme.Space3), Text = UiText.F("sequence.warning", sequence.Warning) });

            var fpsRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 0, 0, UiTheme.Space3) };
            fpsRow.Controls.Add(new Label { Text = UiText.T("sequence.fps"), AutoSize = false, Width = UiTheme.ButtonWidth * 3 / 2, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft });
            _fps.Minimum = 1;
            _fps.Maximum = 240;
            _fps.DecimalPlaces = 2;   // 29,97 yazılabilsin; üç basamak "30,000" gösterirdi (otuz bin gibi okunuyor)
            _fps.Value = MediaImporter.DefaultSequenceFps;
            _fps.Unit = "fps";
            fpsRow.Controls.Add(_fps);
            table.Controls.Add(fpsRow);

            var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            _asSequence.Size = new Size(UiTheme.ButtonWidth * 3 / 2, UiTheme.ControlHeight);
            _asImage.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            _cancel.Size = new Size(UiTheme.ButtonWidth, UiTheme.ControlHeight);
            buttons.Controls.AddRange(new Control[] { _asSequence, _asImage, _cancel });
            table.Controls.Add(buttons);
            Controls.Add(table);

            AcceptButton = _asSequence;
            CancelButton = _cancel;
            UiTheme.Apply(this);
        }

        /// <summary>Kutudaki kare hızı kesir olarak (30 → 30/1; 29,97 → 30000/1001; 23,98 → 24000/1001; 12,5 → 25/2).</summary>
        public FrameRate Fps
        {
            get
            {
                double value = (double)_fps.Value;
                FrameRate standard = FrameRate.NearestStandard(value);   // iki ondalıkla yazılan NTSC hızları tam kesrine oturur
                if (Math.Abs(standard.Value - value) < 0.005) return standard;
                return FrameRate.Parse(_fps.Value.ToString("0.##", CultureInfo.InvariantCulture));
            }
        }

        /// <summary>Pencereyi gösterir; İptal/kapatma = null.</summary>
        public static SequenceChoice Ask(IWin32Window owner, PngSequenceInfo sequence)
        {
            using (var dlg = new SequenceImportDialog(sequence))
            {
                DialogResult result = dlg.ShowDialog(owner);
                if (result == DialogResult.Yes) return new SequenceChoice { AsSequence = true, Fps = dlg.Fps };
                if (result == DialogResult.No) return new SequenceChoice { AsSequence = false };
                return null;
            }
        }
    }
}
