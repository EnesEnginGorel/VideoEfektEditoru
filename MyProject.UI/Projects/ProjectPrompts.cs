using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Entities;
using MyProject.UI.Controls;

namespace MyProject.UI.Projects
{
    /// <summary>Silme sorusunun yanıtı.</summary>
    public enum DeleteChoice
    {
        Cancel,
        /// <summary>Yalnız Projelerim'den kaldır; dosya yerinde kalır.</summary>
        ListOnly,
        /// <summary>Dosyayı da Geri Dönüşüm Kutusu'na gönder.</summary>
        WithFile
    }

    /// <summary>Projelerim ve editörün kullanıcıya sorduğu iki küçük soru (temalı; testte sahte verilir).</summary>
    public static class ProjectPrompts
    {
        /// <summary>Tek satır metin sorar (yeniden adlandırma). İptal → null.</summary>
        public static string AskText(IWin32Window owner, string title, string label, string initial, int maxLength)
        {
            using (var dlg = NewDialog(owner, title))
            {
                var text = new Label { Text = label, Dock = DockStyle.Top, Height = UiTheme.ControlHeight, TextAlign = ContentAlignment.MiddleLeft };
                var box = new RoundInputBox { Dock = DockStyle.Top, Text = initial ?? string.Empty, MaxLength = maxLength, AccessibleName = label };
                var ok = new RoundButton { Text = UiText.T("common.ok"), Kind = ButtonKind.Primary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                var cancel = new RoundButton { Text = UiText.T("common.cancel"), Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                ok.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(ok);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth + UiTheme.SidePanelWidth / 2,
                    UiTheme.ControlHeight * 2 + UiTheme.ControlHeight + UiTheme.Space4 * 3);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                dlg.Controls.Add(box);
                dlg.Controls.Add(text);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                UiTheme.Apply(dlg);
                dlg.Shown += (s, e) => { box.Focus(); };
                return dlg.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
            }
        }

        /// <summary>"Projeyi sil" sorusu: onay kutusuyla dosyanın da Geri Dönüşüm Kutusu'na gönderilip gönderilmeyeceği.</summary>
        public static DeleteChoice AskDelete(IWin32Window owner, UserProject project, bool fileExists)
        {
            using (var dlg = NewDialog(owner, "Projeyi sil"))
            {
                var text = new Label
                {
                    Text = UiText.F("projects.confirmRemove", project.Name),
                    Dock = DockStyle.Top, Height = UiTheme.ControlHeight * 2, TextAlign = ContentAlignment.TopLeft
                };
                var withFile = new ToggleSwitch
                {
                    Text = UiText.T("projects.alsoRecycle"),
                    Dock = DockStyle.Top, Height = UiTheme.ControlHeight, Enabled = fileExists, Checked = false
                };
                var delete = new RoundButton { Text = UiText.T("common.delete"), Kind = ButtonKind.Danger, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                var cancel = new RoundButton { Text = UiText.T("common.cancel"), Kind = ButtonKind.Secondary, Width = UiTheme.ButtonWidth, Height = UiTheme.ControlHeight, Dock = DockStyle.Right };
                delete.Click += (s, e) => dlg.DialogResult = DialogResult.OK;
                cancel.Click += (s, e) => dlg.DialogResult = DialogResult.Cancel;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                bar.Controls.Add(delete);
                bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                bar.Controls.Add(cancel);
                dlg.ClientSize = new Size(UiTheme.SidePanelWidth + UiTheme.SidePanelWidth / 2,
                    UiTheme.ControlHeight * 4 + UiTheme.Space4 * 3);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });
                dlg.Controls.Add(bar);
                dlg.Controls.Add(withFile);
                dlg.Controls.Add(text);
                dlg.CancelButton = cancel;   // Enter varsayılan olarak SİLMEZ: tehlikeli işlem yanlışlıkla onaylanmasın
                UiTheme.Apply(dlg);
                if (dlg.ShowDialog(owner) != DialogResult.OK) return DeleteChoice.Cancel;
                return withFile.Checked ? DeleteChoice.WithFile : DeleteChoice.ListOnly;
            }
        }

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
