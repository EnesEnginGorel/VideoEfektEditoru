using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.Video;

namespace EditorUiSandbox
{
    /// <summary>
    /// G83: medya eklemede PNG dizisi sorusu ("dizi mi, tek resim mi?") ve dizinin zaman çizgisine konması.
    /// Ekleme akışı AddMediaFilesAsync'ten geçer (dosya seçici ve sürükle-bırak da onu çağırır); penceredeki düğmelere fare mesajı yollanır.
    /// </summary>
    internal static partial class Program
    {
        private static string G83Sequence(string dir, int count)
        {
            Directory.CreateDirectory(dir);
            for (int i = 1; i <= count; i++)
                using (var bmp = new Bitmap(320, 180))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    using (var brush = new SolidBrush(Color.FromArgb(128, 255, 0, 0)))
                        g.FillRectangle(brush, 20 + i * 8, 40, 80, 80);
                    bmp.Save(Path.Combine(dir, "kare_" + i.ToString("0000") + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            return dir;
        }

        private static void G83Add(EditorForm form, params string[] files)
        {
            Task add = form.AddMediaFilesAsync(files, 0, null);
            Pump(() => add.IsCompleted, 60000);
            if (add.IsFaulted) throw add.Exception;
            Pump(() => false, 100);
        }

        private static void RunG83Tests(Media video)
        {
            Section("G83) PNG dizisi ekleme (soru penceresi + zaman çizgisi)");
            string dir = G83Sequence(Path.Combine(_dir, "g83_dizi"), 30);
            string[] frames = Directory.GetFiles(dir).OrderBy(f => f, StringComparer.Ordinal).ToArray();
            string single = Path.Combine(_dir, "g83_tek.png");
            File.Copy(frames[0], single, true);

            TestEditorForm form = G46NewForm(video);
            int asked = 0;
            SequenceChoice answer = new SequenceChoice { AsSequence = true, Fps = new FrameRate(30, 1) };
            form.SequenceAnswer = s => { asked++; return answer; };

            // Dizinin üç karesi birlikte seçildi: bir kez sorulur, dizi bir kez eklenir
            int media = form.Session.Document.MediaPool.Count, clips = form.Session.Document.Tracks.Sum(t => t.Clips.Count);
            G83Add(form, frames[2], frames[3], frames[4]);
            ProjectDocument doc = form.Session.Document;
            MediaRef added = doc.MediaPool.Last();
            Check("G83 'Dizi olarak': 3 kare seçildi → 1 kez soruldu, 1 şeffaf video medyası (30/1, 1000 ms) + 1 klip",
                asked == 1 && doc.MediaPool.Count == media + 1 && doc.Tracks.Sum(t => t.Clips.Count) == clips + 1 && added.Kind == MediaRef.VideoKind && added.HasAlpha
                && added.SequenceFps == "30/1" && added.DurationMs == 1000 && added.SourcePath == frames[0],
                asked + " soru, " + (doc.MediaPool.Count - media) + " medya, " + added.Kind + " " + added.SequenceFps + " " + added.DurationMs);
            SavePng(form, Path.Combine(_dir, "g83_editor_dizi_klibi.png"));

            asked = 0;
            answer = new SequenceChoice { AsSequence = false };
            media = doc.MediaPool.Count;
            G83Add(form, frames[5]);
            doc = form.Session.Document;
            Check("G83 'Tek resim': görüntü medyası eklenir", asked == 1 && doc.MediaPool.Count == media + 1 && doc.MediaPool.Last().Kind == MediaRef.ImageKind && doc.MediaPool.Last().Path == frames[5]);

            asked = 0;
            answer = null;
            media = doc.MediaPool.Count;
            G83Add(form, frames[1], frames[2]);
            Check("G83 'İptal': hiçbir şey eklenmez, ikinci kare için tekrar sorulmaz", asked == 1 && form.Session.Document.MediaPool.Count == media);

            asked = 0;
            media = form.Session.Document.MediaPool.Count;
            G83Add(form, single);
            Check("G83 dizi olmayan PNG sorulmadan eklenir", asked == 0 && form.Session.Document.MediaPool.Count == media + 1);
            form.Close();
            Application.DoEvents();

            // Boş editörde dizi ana video olur
            var empty = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
            DialogsOf(empty);
            empty.Show();
            Pump(() => false, 200);
            empty.SequenceAnswer = s => new SequenceChoice { AsSequence = true, Fps = new FrameRate(12, 1) };
            G83Add(empty, frames[0]);
            MediaRef main = empty.Session.Document.Media;
            Check("G83 boş editöre dizi: ana video olur (şeffaf, 12/1, 320x180)", main != null && main.HasAlpha && main.SequenceFps == "12/1" && main.Width == 320 && main.Height == 180,
                main == null ? "ana medya yok" : main.SequenceFps + " " + main.Width + "x" + main.Height);
            Pump(() => empty.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);
            SavePng(empty, Path.Combine(_dir, "g83_editor_dizi_ana_video.png"));
            empty.Close();
            Application.DoEvents();

            G83Dialog(PngSequence.Detect(frames[0]));
        }

        private static IEnumerable<Control> G83All(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (Control inner in G83All(c)) yield return inner;
            }
        }

        // Gerçek pencere: düğmeye fare mesajı yollanır, dönen cevap denetlenir
        private static SequenceChoice G83Ask(PngSequenceInfo sequence, string button, decimal? fps, string png)
        {
            Exception failure = null;
            using (var timer = new System.Windows.Forms.Timer { Interval = 250 })
            {
                timer.Tick += (s, e) =>
                {
                    SequenceImportDialog dlg = Application.OpenForms.OfType<SequenceImportDialog>().FirstOrDefault();
                    if (dlg == null) return;
                    timer.Stop();
                    try
                    {
                        if (fps.HasValue) G83All(dlg).OfType<NumberBox>().Single().Value = fps.Value;
                        if (png != null)
                        {
                            string text = string.Join(" ", G83All(dlg).OfType<Label>().Select(l => l.Text));
                            Check("G83 pencere metni: kare sayısı ve aralık yazar", text.Contains("30 karelik bir PNG dizisinin parçası (kare_0001–kare_0030)") && text.Contains("tek resim olarak mı?"), text);
                            using (var bmp = new Bitmap(dlg.Width, dlg.Height))
                            {
                                dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                                bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                            }
                            bool clipped = G83All(dlg).Any(c => c.Visible && !c.Parent.ClientRectangle.Contains(c.Bounds));
                            Check("G83 pencerede hiçbir kontrol kesilmiyor", !clipped);
                        }
                        if (button == null) { dlg.Close(); return; }
                        RoundButton b = G83All(dlg).OfType<RoundButton>().Single(x => x.Text == button);
                        G64Click(b, b.Width / 2, b.Height / 2);
                    }
                    catch (Exception ex) { failure = ex; dlg.Close(); }
                };
                timer.Start();
                SequenceChoice choice = SequenceImportDialog.Ask(null, sequence);
                if (failure != null) throw failure;
                return choice;
            }
        }

        private static void G83Dialog(PngSequenceInfo sequence)
        {
            SequenceChoice c = G83Ask(sequence, "Dizi olarak ekle", null, Path.Combine(_dir, "g83_dizi_penceresi.png"));
            Check("G83 'Dizi olarak ekle' tıklanınca: dizi, varsayılan 30 fps", c != null && c.AsSequence && c.Fps.ToString() == "30/1", c == null ? "null" : c.Fps.ToString());
            c = G83Ask(sequence, "Dizi olarak ekle", 24m, null);
            Check("G83 fps kutusuna 24 yazılınca 24/1 döner", c != null && c.AsSequence && c.Fps.ToString() == "24/1", c == null ? "null" : c.Fps.ToString());
            c = G83Ask(sequence, "Dizi olarak ekle", 29.97m, null);
            Check("G83 fps kutusuna 29,97 yazılınca NTSC kesri 30000/1001 döner", c != null && c.AsSequence && c.Fps.ToString() == "30000/1001", c == null ? "null" : c.Fps.ToString());
            c = G83Ask(sequence, "Tek resim", null, null);
            Check("G83 'Tek resim' tıklanınca tek resim", c != null && !c.AsSequence);
            c = G83Ask(sequence, "İptal", null, null);
            Check("G83 'İptal' tıklanınca cevap yok", c == null);
            c = G83Ask(sequence, null, null, null);
            Check("G83 pencere çarpıdan kapatılınca cevap yok", c == null);
        }
    }
}
