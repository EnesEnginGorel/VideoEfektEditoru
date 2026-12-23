using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G98 Aşama 3–4 (G97): "Medya" ile ekleme, "Değiştir…", vuruş paneli ve sonucu, Ctrl+K. "--g98-34 [bölüm]" = yalnız bu dosya, kendi masaüstünde (tam koşuda 4. parça);
    /// tıklamalar gerçek pencere iletileridir.
    /// </summary>
    internal static partial class Program
    {
        private const string G9834Arg = "--g98-34";

        private static void RunG9834Tests(string only)
        {
            UiText.SetLanguage(UiLanguage.Turkish);
            // Bir bölüm modal pencerede asılı kalırsa koşu beklemesin
            Action<string, Action> part = (name, run) =>
            {
                if (only != "hepsi" && only != name) return;
                using (new System.Threading.Timer(_ => { Console.WriteLine("KALDI  bölüm 90 saniyede bitmedi: " + name); Environment.Exit(1); }, null, 90000, System.Threading.Timeout.Infinite)) run();
            };
            part("ekle", G9834Append);
            part("degistir", G9834Replace);
            part("vurus", G9834Beats);
            part("arama", G9834Search);
        }

        private static byte[] G9834Frame(ProjectDocument doc, long ms, string name)
        {
            string png = Path.Combine(_dir, name + ".png");
            RenderFrameResult r = RenderService.RenderFrameToPng(doc, Effects, ms, png);
            if (!r.Ok) Check("kare " + name + " çizildi", false, r.Errors[0].Message);
            return File.ReadAllBytes(png);
        }

        private static string G9834Png(string name)
        {
            string png = Path.Combine(_dir, name + ".png");
            using (var bmp = new Bitmap(320, 180))
            {
                using (Graphics g = Graphics.FromImage(bmp)) g.Clear(Color.SeaGreen);
                bmp.Save(png);
            }
            return png;
        }

        /// <summary>"Medya" bölümündeki düğmeye gerçek tık; dosya penceresinin yerine files döner.</summary>
        private static void G9834AddByButton(TestEditorForm form, params string[] files)
        {
            form.PickFilesOverride = filter => files;
            if (form.CurrentSection != EditorForm.SectionMedia) G98Tap(form.RailButtonFor(EditorForm.SectionMedia));
            long rev = form.Session.Revision;
            G98Tap(form.AddMediaButton);
            Pump(() => form.Session.Revision >= rev + files.Length && !form.IsImporting, 30000);
            Pump(() => false, 150);
            form.PickFilesOverride = null;
        }

        private static void G9834Append()
        {
            Section("G97-A 'Medya' ana videonun SONUNA ekler (gerçek tık)");
            Media first = MakeMedia("ilk", "testsrc2=size=640x360:rate=30:duration=4", false);
            MakeMedia("Sahil", "smptebars=size=640x360:rate=30:duration=2", false);
            string beach = Path.Combine(_dir, "Sahil.mp4");
            File.Copy(Path.Combine(_dir, "Sahil_src.mp4"), beach, true);
            string photo = G9834Png("Foto"), wav = Path.Combine(_dir, "tik.wav");
            G46Wav(wav, G46Clicks(120, 3));
            TestEditorForm form = G46NewForm(first);
            EditorSession s = form.Session;
            form.Player.Seek(60);
            Pump(() => form.Transport.PlayheadMs == 2000, 3000);
            form.Timeline.PixelsPerSecond = 400;   // sona eklenen görünmesin ki kaydırdığı sınansın
            string before = s.Document.ToJson();
            int layers = s.Document.Tracks.Count(t => t.Kind == ProjectDocument.VideoKind);
            byte[] was = G9834Frame(s.Document, 2000, "once");

            G9834AddByButton(form, beach);
            Track main = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind);
            ClipItem added = main.Clips.Last();
            Check("oynatma kafası ilk videonun ortasında (2 sn) → ikinci video aynı katmanda, ilkinin bitişinde (4000 ms)", main.Clips.Count == 2 && added.StartMs == 4000, string.Join(",", main.Clips.Select(c => c.StartMs)));
            Check("yeni katman açılmadı", s.Document.Tracks.Count(t => t.Kind == ProjectDocument.VideoKind) == layers);
            Check("ilk videonun karesi bayt bayt aynı", was.SequenceEqual(G9834Frame(s.Document, 2000, "sonra")));
            Check("eklenen klip seçili ve görünür alanda", form.Timeline.SelectedIds.SequenceEqual(new[] { added.Id }) && form.Timeline.XAtMs(4000) >= form.Timeline.ContentLeft && form.Timeline.XAtMs(4000) < form.Timeline.Width);
            Check("durum yazısı ne olduğunu ve öteki yolu söyler", form.StatusFullText == "Sahil, ana videonun sonuna eklendi. Üst üste koymak için yukarı sürükle.", form.StatusFullText);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            Check("TEK geri al", s.Document.ToJson() == before);

            G9834AddByButton(form, photo, wav, beach);
            main = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind);
            ClipItem sound = s.Document.Tracks.First(t => t.Kind == ProjectDocument.AudioKind).Clips.Single();
            Check("foto + ses + video birlikte: foto 4 sn'de, video fotonun bitişinde (7 sn), ses oynatma kafasında (2 sn)",
                string.Join(",", main.Clips.Select(c => c.StartMs)) == "0,4000,7000" && sound.StartMs == 2000, string.Join(",", main.Clips.Select(c => c.StartMs)) + " / " + sound.StartMs);
            for (int i = 0; i < 3; i++) InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);

            s.Execute("setTrack", new JObject { ["id"] = main.Id, ["locked"] = true });
            string locked = s.Document.ToJson();
            form.PickFilesOverride = f => new[] { photo };
            G98Tap(form.AddMediaButton);
            Pump(() => form.StatusIsError, 2000);
            form.PickFilesOverride = null;
            Check("ana katman kilitli → eklenmedi, nedeni ve çözümü yazıyor", s.Document.ToJson() == locked && form.StatusIsError && form.StatusFullText.Contains("kilit"), form.StatusFullText);
            s.Undo();

            Section("G97-B pencereye bırakmak da ekler, var olan videoyu değiştirmez");
            string path = s.Document.Media.Path;
            var drop = new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { beach }), 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
            typeof(EditorForm).GetMethod("OnDragDrop", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(form, new object[] { drop });
            Pump(() => s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.Count == 2, 30000);
            Check("bırakılan video sona eklendi, ana video aynı dosya", s.Document.Media.Path == path && s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[1].StartMs == 4000);
            form.Close();
            form.Dispose();

            TestEditorForm empty = G98Empty();
            G9834AddByButton(empty, photo);
            G9834AddByButton(empty, beach);
            main = empty.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind);
            Check("fotoğrafla başlayan projeye ilk video: fotonun sonunda, aynı katmanda", string.Join(",", main.Clips.Select(c => c.StartMs)) == "0,3000", string.Join(",", main.Clips.Select(c => c.StartMs)));
            empty.Close();
            empty.Dispose();
        }

        /// <summary>Klibe gerçek sağ tık → menüde "Değiştir…"e gerçek tık; dosya penceresinin yerine file döner.</summary>
        private static void G9834ReplaceByMenu(TestEditorForm form, string clip, string file)
        {
            form.PickFilesOverride = filter => new[] { file };
            form.Timeline.FitToProject();
            Pump(() => false, 60);
            Rectangle r = form.Timeline.GetItemBounds(clip);
            G71RightClick(form.Timeline, r.X + r.Width / 2, r.Y + r.Height / 2);
            Pump(() => form.Timeline.OpenMenu != null && form.Timeline.OpenMenu.Visible, 1500);
            long rev = form.Session.Revision;
            Check("sağ tık menüsünde '" + TimelineView.ReplaceText + "' var ve açık", form.Timeline.OpenMenu != null && form.Timeline.OpenMenu.Items.Cast<ToolStripItem>().Any(i => i.Text == TimelineView.ReplaceText && i.Enabled));
            if (form.Timeline.OpenMenu != null) G59ClickMenuItem(form.Timeline.OpenMenu, TimelineView.ReplaceText);
            Pump(() => form.Session.Revision != rev || form.StatusIsError, 30000);
            Pump(() => !form.IsImporting, 2000);
            Pump(() => false, 100);
            form.PickFilesOverride = null;
        }

        private static List<ClipItem> G9834Main(TestEditorForm form) { return form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).ToList(); }

        private static void G9834Replace()
        {
            Section("G97-B 'Değiştir…': bölünmüş klip, kısa video, kayıp video (gerçek sağ tık)");
            Media first = MakeMedia("asil", "testsrc2=size=640x360:rate=30:duration=4", false);
            string longer = Path.Combine(_dir, "Uzun.mp4"), shorter = Path.Combine(_dir, "Kisa.mp4");
            Ffmpeg("-f lavfi -i \"smptebars=size=640x360:rate=30:duration=6\" -c:v libx264 -pix_fmt yuv420p \"" + longer + "\"");
            Ffmpeg("-f lavfi -i \"color=c=red:size=640x360:rate=30:duration=1\" -c:v libx264 -pix_fmt yuv420p \"" + shorter + "\"");
            TestEditorForm form = G46NewForm(first);
            EditorSession s = form.Session;
            Check("proje menüsünde 'Video Aç…' kalmadı", !form.ProjectMenu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text.Contains("Video")));

            string left = G9834Main(form)[0].Id;
            Must(s.Execute("splitAt", new JObject { ["id"] = left, ["atMs"] = 2000 }));
            string right = G9834Main(form)[1].Id;
            Must(s.Execute("addTransition", new JObject { ["transition"] = "fade", ["fromClip"] = left, ["toClip"] = right, ["durationMs"] = 400 }));
            Must(s.Execute("setTransform", new JObject { ["id"] = right, ["scale"] = 0.8, ["rotationDeg"] = 10 }));
            Must(s.Execute("setKeyframe", new JObject { ["id"] = right, ["path"] = "transform.opacity", ["tMs"] = 500, ["v"] = 0.5 }));
            Must(s.Execute("addEffect", new JObject { ["clip"] = right, ["effect"] = "vignette", ["startMs"] = 0 }));
            Must(s.Execute("addEffect", new JObject { ["clip"] = right, ["effect"] = "flash", ["startMs"] = 1500 }));
            Must(s.Execute("setClip", new JObject { ["id"] = right, ["fadeInMs"] = 1500, ["fadeOutMs"] = 300 }));
            string before = s.Document.ToJson();
            byte[] leftFrame = G9834Frame(s.Document, 1000, "sol_once");

            G9834ReplaceByMenu(form, right, longer);
            List<ClipItem> clips = G9834Main(form);
            MediaRef used = s.Document.FindMedia(clips[1].Media);
            Check("yalnız seçili parça değişti, yeri ve süresi aynı (2000–4000)", clips.Count == 2 && clips[0].Media == s.Document.Media.Id && used.SourcePath == longer && clips[1].StartMs == 2000 && Timeline.ClipEndMs(clips[1]) == 4000, used.SourcePath);
            Check("yeni video başından oynar", clips[1].InMs == 0 && clips[1].OutMs == 2000);
            Check("G109 klip aynı klip: kimliği değişmedi", clips[1].Id == right, right + " → " + clips[1].Id);
            Check("ölçek, dönme, keyframe, iki klip efekti ve geçiş duruyor", clips[1].Transform.Scale == 0.8 && clips[1].Transform.RotationDeg == 10 && clips[1].Animations.ContainsKey("transform.opacity") && clips[1].Effects.Count == 2
                && s.Document.Tracks.SelectMany(t => t.Transitions).Single().ToClip == clips[1].Id);
            Check("öteki parçanın karesi bayt bayt aynı", leftFrame.SequenceEqual(G9834Frame(s.Document, 1000, "sol_sonra")));
            Check("değişen klip seçili, ileti dosyayı söylüyor", form.Timeline.SelectedIds.SequenceEqual(new[] { clips[1].Id }) && form.StatusFullText.Contains("Uzun.mp4") && !form.StatusIsError, form.StatusFullText);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            Check("TEK geri al", s.Document.ToJson() == before);

            G9834ReplaceByMenu(form, right, shorter);
            clips = G9834Main(form);
            Check("kısa video (1 sn): klip 2 sn yerine 1 sn, dışarıda kalan efekt gitti", clips[1].StartMs == 2000 && Timeline.ClipLengthMs(clips[1]) == 1000 && clips[1].Effects.Count == 1, Timeline.ClipLengthMs(clips[1]) + " ms / " + clips[1].Effects.Count);
            Check("1,5 sn'lik ses solması da 1 sn'ye iner, kısa olan aynı kalır", clips[1].FadeInMs == 1000 && clips[1].FadeOutMs == 300, clips[1].FadeInMs + " / " + clips[1].FadeOutMs);
            Check("ileti kısaldığını söylüyor, hata kodu yok", form.StatusFullText.Contains("2 sn yerine 1 sn") && !form.StatusFullText.Contains("OUT_OF_RANGE") && !form.StatusIsError, form.StatusFullText);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            G9834ReplaceByMenu(form, right, G9834Png("Resim"));
            clips = G9834Main(form);
            Check("video yerine görsel: süre aynı", clips[1].IsImage && Timeline.ClipLengthMs(clips[1]) == 2000);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 100);
            string wav = Path.Combine(_dir, "ses.wav");
            G46Wav(wav, G46Clicks(120, 1));
            string same = s.Document.ToJson();
            G9834ReplaceByMenu(form, right, wav);
            Check("görüntü klibine ses konamaz: belge aynı, nedeni yazıyor", s.Document.ToJson() == same && form.StatusIsError && form.StatusFullText.Contains("ses.wav"), form.StatusFullText);
            form.Close();
            form.Dispose();

            // Kayıp video: iki parça da aynı dosyayı kullanıyor; dosya artık yok, kullanıcı daha kısasını gösteriyor
            ProjectDocument lost = ProjectDocument.Parse(before).Document;
            lost.Media.Path = Path.Combine(_dir, "yok", "kopya.mp4");
            lost.Media.SourcePath = Path.Combine(_dir, "yok", "Tatil.mp4");
            string project = Path.Combine(_dir, "kayip.vfxproj");
            ProjectFile.Save(project, lost);
            TestEditorForm f2 = G98Empty();
            FakeProjectDialogs dialogs = DialogsOf(f2);
            f2.Project.OpenPathAsync(project, true);
            Pump(() => dialogs.PickVideoCount == 1 && f2.StatusIsError, 10000);
            Check("kayıp videonun iletisi yeni yolu gösteriyor", f2.StatusFullText.Contains("Tatil.mp4") && f2.StatusFullText.Contains("sağ tıkla") && f2.StatusFullText.Contains("Değiştir…"), f2.StatusFullText);
            G9834ReplaceByMenu(f2, G9834Main(f2)[1].Id, Path.Combine(_dir, "asil_src.mp4"));
            clips = G9834Main(f2);
            Check("aynı uzunlukta dosya gösterildi: iki parça da bağlandı, aralıkları aynı", clips.All(c => c.Media == f2.Session.Document.Media.Id) && File.Exists(f2.Session.Document.Media.Path) && clips[1].InMs == 2000 && clips[1].OutMs == 4000, f2.StatusFullText);
            Check("önizleme yeniden oynuyor", Pump(() => f2.Player.FramesRendered > 0, 5000));
            f2.Session.Undo();
            G9834ReplaceByMenu(f2, G9834Main(f2)[1].Id, shorter);
            clips = G9834Main(f2);
            Check("daha kısa dosya gösterildi: iki parça da sığacak kadar kısaldı, belge geçerli", clips.All(c => c.OutMs <= 1000) && ProjectDocument.Parse(f2.Session.Document.ToJson()).Success && f2.StatusFullText.Contains("kısaldı"), f2.StatusFullText);
            f2.Session.Undo();
            Check("tek geri al", G9834Main(f2)[1].InMs == 2000);
            f2.Close();
            f2.Dispose();

            // Kayıp olan ana video değil, üst katmandaki ikinci video: onu kullanan bütün klipler birlikte bağlanır
            string gone = Path.Combine(_dir, "Kayip.mp4");
            File.Copy(longer, gone, true);
            TestEditorForm f3 = G46NewForm(first);
            EditorSession s3 = f3.Session;
            Must(s3.Execute("addMedia", new JObject { ["path"] = gone, ["durationMs"] = 6000, ["width"] = 640, ["height"] = 360 }));
            string one = s3.Execute("addClip", new JObject { ["media"] = "md_2", ["startMs"] = 0, ["inMs"] = 500, ["outMs"] = 1500 }).CreatedIds.Last(), two = null;
            Must(s3.Execute("splitAt", new JObject { ["id"] = one, ["atMs"] = 400 }));
            two = s3.Document.Tracks.SelectMany(t => t.Clips).Last(c => c.Media == "md_2").Id;
            string group = s3.Execute("groupItems", new JObject { ["ids"] = new JArray(one, two), ["label"] = "ikili" }).CreatedIds.LastOrDefault() ?? s3.Document.Groups.Single().Id;
            File.Delete(gone);
            before = s3.Document.ToJson();
            int steps = s3.History.Count;
            G9834ReplaceByMenu(f3, two, longer);
            ClipItem c1 = s3.Document.FindClip(one), c2 = s3.Document.FindClip(two);
            Check("G109 kayıp ikinci video: iki parça da aynı kimlikle bağlandı, aralıkları aynı", c1 != null && c2 != null && c1.Media == c2.Media && c1.Media != "md_2" && c1.InMs == 500 && c1.OutMs == 900 && c2.InMs == 900 && c2.OutMs == 1500, f3.StatusFullText);
            Check("G109 grup da aynı grup, sağ tıklanan klip seçili, tek adım", s3.Document.Groups.Single().Id == group && s3.Document.Groups[0].Items.SequenceEqual(new[] { one, two }) && f3.Timeline.SelectedIds.Contains(two) && s3.History.Count == steps + 1, string.Join(",", f3.Timeline.SelectedIds));
            Check("G109 tek geri al", s3.Undo() && s3.Document.ToJson() == before);
            f3.Close();
            f3.Dispose();
        }
    }
}
