using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Editor;

namespace EditorUiSandbox
{
    /// <summary>
    /// README'nin editör görüntüleri: "--g98-goruntu &lt;klasör&gt; vitrin". Açılacak proje VITRIN_PROJE ortam değişkeninden gelir
    /// (tools\demo\sahneler\kurgu.mjs'in ürettiği tanitim.vfxproj). Ayrı masaüstünde koşar, fareye dokunmaz.
    /// </summary>
    internal static partial class Program
    {
        private static void VitrinShots(string dir)
        {
            string source = Environment.GetEnvironmentVariable("VITRIN_PROJE");
            Check("VITRIN_PROJE bir proje dosyası gösteriyor", source != null && File.Exists(source), source);
            if (source == null || !File.Exists(source)) return;
            Directory.CreateDirectory(dir);
            string copy = Path.Combine(_dir, "Neon demo.vfxproj");   // asıl proje değişmesin
            File.Copy(source, copy, true);
            foreach (UiLanguage language in new[] { UiLanguage.Turkish, UiLanguage.English })
            {
                UiText.SetLanguage(language);
                UiTheme.SetTheme(ThemeKind.Dark);
                var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
                DialogsOf(form);
                form.Show();
                Pump(() => false, 200);
                Task<bool> open = form.Project.OpenPathAsync(copy);
                Pump(() => open.IsCompleted, 30000);
                Check("tanıtım projesi açıldı", open.IsCompleted && open.Result);
                ProjectDocument d = form.Session.Document;
                Func<string, string> effect = code => d.AllItems().First(i => i.Effect == code).Id;
                Track video = d.Tracks.First(t => t.Kind == ProjectDocument.VideoKind);
                if (language == UiLanguage.English)
                {
                    VitrinShot(form, dir, "editor_en", 85, effect("shockring"));
                }
                else
                {
                    VitrinShot(form, dir, "editor_koyu", 214, effect("glow"));
                    UiTheme.SetTheme(ThemeKind.Light);
                    VitrinShot(form, dir, "editor_acik", 24, video.Clips[0].Id);
                    UiTheme.SetTheme(ThemeKind.Dark);
                    form.Beats.FindBeatsAsync();
                    Pump(() => !form.Beats.Busy, 40000);
                    form.Timeline.SelectById(null);
                    form.ShowSection(EditorForm.SectionBeats);
                    form.BeatsPanel.ShowSetup(true);
                    G98Tap(form.BeatsPanel.Setup.PlaceButton);
                    Pump(() => false, 300);
                    VitrinShot(form, dir, "vurus", 145, null);
                }
                form.Close();
                form.Dispose();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }

        /// <summary>1920×1080 görüntü; select null ise seçim olduğu gibi kalır.</summary>
        private static void VitrinShot(TestEditorForm form, string dir, string name, int frame, string select)
        {
            // "Proje açıldı: C:\\Users\\…" iletisi kişisel klasör yolu gösterir: herkese açık görüntüye girmesin
            typeof(EditorForm).GetMethod("ShowStatus", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { "", false });
            G96SetClient(form, new Size(1920, 1080));
            form.Timeline.FitToProject();
            form.Player.Seek(frame);
            if (select != null) { form.Timeline.Focus(); form.Timeline.SelectById(select); }
            Pump(() => !form.Timeline.StripsLoading, 8000);
            Pump(() => false, 3500);   // önizleme ve efekt kartları yeni kareyi çizsin
            G96Save(form, Path.Combine(dir, name + ".png"));
        }
    }
}
