using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor.Beats
{
    /// <summary>"Seçili efekti her vuruşa koy…" iletişiminin seçimi.</summary>
    public sealed class PlaceOnBeatsChoice
    {
        /// <summary>1, 2 ya da 4.</summary>
        public int Every { get; set; }
        /// <summary>true: yalnız güçlü vuruşlar (güç ≥ <see cref="StrongThreshold"/>).</summary>
        public bool StrongOnly { get; set; }
        /// <summary>true: yalnız seçili kliplerin kapladığı aralık; false: tüm proje.</summary>
        public bool SelectedRangeOnly { get; set; }

        public const double StrongThreshold = 0.6;
    }

    /// <summary>
    /// Küçük iletişim kutuları (temalı; renk/yazı/boşluk yalnız UiTheme'den; iş mantığı yok: seçimi toplar, sayıyı çağıranın verdiği işlevden gösterir).
    /// </summary>
    public static class BeatDialogs
    {
        /// <summary>
        /// "Her kaç vuruşa" + "yalnız güçlüler" + aralık. countFor(every, strongOnly, selectedRangeOnly) kaç efekt konacağını döner (canlı özet); 400'ü aşarsa Koy kapanır.
        /// İptal → null.
        /// </summary>
        public static PlaceOnBeatsChoice AskPlace(IWin32Window owner, string effectName, bool canUseRange, Func<int, bool, bool, int> countFor, int maxCount)
        {
            using (Form dlg = NewDialog(owner, "Her vuruşa efekt koy"))
            {
                var title = new Label { Text = "'" + effectName + "' efekti müziğin vuruşlarına kopyalanır.", Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft };
                var every = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Hangi vuruşlar" };
                every.Items.Add("Her vuruş");
                every.Items.Add("Her 2. vuruş");
                every.Items.Add("Her 4. (ölçü başı)");
                every.SelectedIndex = 1;
                var strong = new ToggleSwitch { Text = "Yalnız güçlü vuruşlar (güç ≥ 0,6)", Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Yalnız güçlüler" };
                var range = new SegmentedTabs { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, AccessibleName = "Aralık", Enabled = canUseRange };
                range.Items.Add("Tüm proje");
                range.Items.Add("Seçili klipler");
                range.SelectedIndex = 0;
                var summary = new Label { Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var ok = new RoundButton { Text = "Koy", Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Vuruşlara koy" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;

                Func<int> everyValue = () => every.SelectedIndex == 0 ? 1 : every.SelectedIndex == 1 ? 2 : 4;
                Action refresh = () =>
                {
                    int n = countFor(everyValue(), strong.Checked, range.SelectedIndex == 1);
                    bool tooMany = n > maxCount;
                    summary.Text = n == 0 ? "Bu seçimde vuruş yok." : "≈ " + n + " efekt konacak" + (tooMany ? " — en çok " + maxCount + "; 'Her 2.' ya da 'Her 4.' deneyin." : ".");
                    summary.ForeColor = n == 0 || tooMany ? UiTheme.Danger : UiTheme.MutedText;
                    ok.Enabled = n > 0 && !tooMany;
                };
                every.SelectedIndexChanged += (s, e) => refresh();
                range.SelectedIndexChanged += (s, e) => refresh();
                strong.CheckedChanged += (s, e) => refresh();

                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth * 2, UiTheme.ControlHeight * 8 + UiTheme.Space4 * 4);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                dlg.Controls.Add(summary);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(range);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(strong);
                dlg.Controls.Add(Gap());
                dlg.Controls.Add(every);
                dlg.Controls.Add(title);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                refresh();
                if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                return new PlaceOnBeatsChoice { Every = everyValue(), StrongOnly = strong.Checked, SelectedRangeOnly = range.SelectedIndex == 1 };
            }
        }

        /// <summary>"Sessiz yerleri kes" onayı: dryRun listesi gösterilir; Kes → true. Enter varsayılan olarak KESMEZ (silme işlemi).</summary>
        public static bool ConfirmCut(IWin32Window owner, IList<string> lines, string summary)
        {
            using (Form dlg = NewDialog(owner, "Sessiz yerleri kes"))
            {
                var head = new Label { Text = summary, Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft };
                var list = new Label
                {
                    Text = string.Join("\n", lines), Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft, AutoSize = false,
                    ForeColor = UiTheme.MutedText, AccessibleName = "Kesilecek aralıklar"
                };
                var cut = new RoundButton { Text = "Kes", Kind = ButtonKind.Danger, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right, AccessibleName = "Sessizlikleri kes" };
                var cancel = new RoundButton { Text = "Vazgeç", Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                cut.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(cut);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth * 2, UiTheme.ControlHeight * 10 + UiTheme.Space4 * 3);
                dlg.Controls.Add(list);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                dlg.Controls.Add(head);
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                return dlg.ShowDialog(owner) == DialogResult.OK;
            }
        }

        private static Panel Gap() { return new Panel { Dock = DockStyle.Top, Height = UiTheme.Space2 }; }

        private static Form NewDialog(IWin32Window owner, string title)
        {
            var dlg = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                Padding = new Padding(UiTheme.Space4)
            };
            UiTheme.Apply(dlg);
            return dlg;
        }
    }
}
