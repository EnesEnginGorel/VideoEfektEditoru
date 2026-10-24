using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Editor.Project
{
    /// <summary>"Kaydedilmemiş değişiklikler" sorusunun yanıtı.</summary>
    public enum SaveChangesAnswer
    {
        Save,
        Discard,
        Cancel
    }

    /// <summary>
    /// ProjectController'ın kullanıcıya sorduğu her şey. Üretimde <see cref="ProjectDialogs"/> (gerçek pencereler);
    /// testte sahte bir uygulama verilir (gerçek MessageBox/dosya seçici testte açılmasın).
    /// </summary>
    public interface IProjectDialogs
    {
        /// <summary>Kaydet / Kaydetme / İptal.</summary>
        SaveChangesAnswer AskSaveChanges(string projectName);

        /// <summary>Belge kirliyken dosya dışarıda değişti: true = dosyadaki sürümü yükle, false = benimkini koru.</summary>
        bool AskLoadExternal(string projectName);

        /// <summary>Açılacak .vfxproj; vazgeçilirse null.</summary>
        string PickOpenPath(string initialDirectory);

        /// <summary>Kaydedilecek .vfxproj yolu; vazgeçilirse null.</summary>
        string PickSavePath(string defaultName, string initialDirectory);

        /// <summary>Projenin videosu bulunamadı: kullanıcıya "videoyu bul…" seçicisi; vazgeçilirse null.</summary>
        string PickVideo(string missingName, string initialDirectory);

        /// <summary>Engelleyici hata (ör. proje açılamadı: hata listesi).</summary>
        void ShowError(string title, string message);
    }

    /// <summary>Gerçek pencereler: temalı soru kutusu, Windows dosya seçicileri, hata için MessageBox.</summary>
    public sealed class ProjectDialogs : IProjectDialogs
    {
        private const string AppTitle = "Video Efekt Editörü";
        private const string ProjectFilter = "Video efekt projesi (*.vfxproj)|*.vfxproj|Tüm dosyalar|*.*";
        private readonly IWin32Window _owner;

        public ProjectDialogs(IWin32Window owner)
        {
            _owner = owner;
        }

        public SaveChangesAnswer AskSaveChanges(string projectName)
        {
            int choice = Ask("Kaydedilmemiş değişiklikler",
                "'" + projectName + "' projesinde kaydedilmemiş değişiklikler var. Kapatmadan önce kaydedilsin mi?",
                "Kaydet", "Kaydetme", "İptal");
            return choice == 0 ? SaveChangesAnswer.Save : choice == 1 ? SaveChangesAnswer.Discard : SaveChangesAnswer.Cancel;
        }

        public bool AskLoadExternal(string projectName)
        {
            int choice = Ask("Proje dosyası dışarıda değişti",
                "'" + projectName + "' dosyası başka bir program tarafından değiştirildi, ama sizin de kaydedilmemiş değişiklikleriniz var.\n"
                + "Dosyadaki sürümü yüklerseniz kendi değişikliklerinize Ctrl+Z ile dönebilirsiniz.",
                "Dosyadaki sürümü yükle", "Benimkini koru", null);
            return choice == 0;
        }

        public string PickOpenPath(string initialDirectory)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Proje Aç";
                dlg.Filter = ProjectFilter;
                if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory)) dlg.InitialDirectory = initialDirectory;
                return dlg.ShowDialog(_owner) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        public string PickSavePath(string defaultName, string initialDirectory)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Projeyi Farklı Kaydet";
                dlg.Filter = ProjectFilter;
                dlg.DefaultExt = "vfxproj";
                dlg.AddExtension = true;
                dlg.OverwritePrompt = true;
                dlg.FileName = defaultName;
                if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory)) dlg.InitialDirectory = initialDirectory;
                return dlg.ShowDialog(_owner) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        public string PickVideo(string missingName, string initialDirectory)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Videoyu bul: " + missingName;
                dlg.Filter = "Video dosyaları|*.mp4;*.mov;*.mkv;*.avi|Tüm dosyalar|*.*";
                if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory)) dlg.InitialDirectory = initialDirectory;
                return dlg.ShowDialog(_owner) == DialogResult.OK ? dlg.FileName : null;
            }
        }

        public void ShowError(string title, string message)
        {
            MessageBox.Show(_owner, message, title ?? AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        /// <summary>
        /// Küçük temalı soru penceresi: ileti + 2–3 düğme (ilki birincil). Dönüş: basılan düğmenin sırası; pencere kapatılırsa son düğme
        /// (İptal / "Benimkini koru" — güvenli seçenek).
        /// </summary>
        private int Ask(string title, string message, string first, string second, string third)
        {
            string[] labels = third == null ? new[] { first, second } : new[] { first, second, third };
            using (var dlg = new Form())
            {
                UiTheme.Apply(dlg);
                dlg.Text = title;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = _owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.Padding = new Padding(UiTheme.Space4);

                int buttonsWidth = 0;
                var buttons = new RoundButton[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    int w = Math.Max(UiTheme.ButtonWidth, TextRenderer.MeasureText(labels[i], UiTheme.BodyFont).Width + 2 * UiTheme.Space4);
                    buttons[i] = new RoundButton
                    {
                        Text = labels[i],
                        Kind = i == 0 ? ButtonKind.Primary : ButtonKind.Secondary,
                        Dock = DockStyle.Right,
                        Width = w,
                        Tag = i
                    };
                    buttonsWidth += w + UiTheme.Space2;
                }
                int width = Math.Max(UiTheme.SidePanelWidth + UiTheme.SidePanelWidth / 2, buttonsWidth + 2 * UiTheme.Space4);
                var text = new Label { Text = message, Dock = DockStyle.Fill, AutoSize = false };
                Size measured = TextRenderer.MeasureText(message, UiTheme.BodyFont, new Size(width - 2 * UiTheme.Space4, 0), TextFormatFlags.WordBreak);
                dlg.ClientSize = new Size(width, measured.Height + UiTheme.ControlHeight + UiTheme.Space4 * 3);

                int result = labels.Length - 1;
                var bar = new Panel { Dock = DockStyle.Bottom, Height = UiTheme.ControlHeight };
                // Dock = Right: son eklenen önce yerleşir (en sağa) → soldan sağa ekleme sırasıyla okunur: Kaydet · Kaydetme · İptal
                for (int i = 0; i < buttons.Length; i++)
                {
                    RoundButton b = buttons[i];
                    b.Click += (s, e) => { result = (int)((Control)s).Tag; dlg.DialogResult = DialogResult.OK; };
                    bar.Controls.Add(b);
                    if (i < buttons.Length - 1) bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = UiTheme.Space2 });
                }
                dlg.Controls.Add(text);
                dlg.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = UiTheme.Space4 });   // ileti ile düğmeler arası
                dlg.Controls.Add(bar);
                dlg.AcceptButton = buttons[0];
                dlg.CancelButton = buttons[buttons.Length - 1];
                UiTheme.Apply(dlg);
                return dlg.ShowDialog(_owner) == DialogResult.OK ? result : labels.Length - 1;
            }
        }
    }
}
