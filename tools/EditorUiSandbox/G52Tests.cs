using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G52: "Geçişler" sekmesi shaders.com geçişleriyle (25 kart): kartlar düzenli ızgara (sütun x'leri ve satır y'leri eşit; "Silme" dahil), kaydırınca da bozulmaz,
    /// her kartta ad TEK kez (küçük resmin üstünde ad şeridi yok), karta GERÇEK fare mesajıyla tık + sc_ geçişini kesmeye bırakma → geçiş eklenir.
    /// Ekran görüntüleri screen_g52_transitions_{dark,light}.png (+ %TEMP%\G52_png). Karttan DoDragDrop modal döngü ister; bırakma (G53 gibi) zaman çizgisine doğrudan verilir.
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Kart dikdörtgenleri düzenli ızgara mı (ekleme sırasıyla soldan sağa, yukarıdan aşağı)? Değilse nedeni; düzenliyse null.</summary>
        private static string G52GridProblem(IList<Rectangle> cards)
        {
            if (cards.Count < 2) return "kart sayısı " + cards.Count;
            int cols = cards.Count(r => r.Y == cards[0].Y);
            if (cols < 2) return "ilk satırda " + cols + " kart (en az 2 sütun bekleniyor)";
            int stepX = cards[1].X - cards[0].X;
            int stepY = cards.Count > cols ? cards[cols].Y - cards[0].Y : cards[0].Height;
            for (int i = 0; i < cards.Count; i++)
            {
                var want = new Rectangle(cards[0].X + (i % cols) * stepX, cards[0].Y + (i / cols) * stepY, cards[0].Width, cards[0].Height);
                if (cards[i] != want) return i + ". kart " + cards[i] + ", ızgarada beklenen " + want;
            }
            if (stepY < cards[0].Height || stepX < cards[0].Width) return "kartlar üst üste biniyor";
            return null;
        }

        /// <summary>Kartın küçük resminin alt şeridinde koyu "ad bandı" var mı? Beyaz bir küçük resimde (Flaşla geçiş) alt bölgenin koyu piksel oranına bakılır.</summary>
        private static double G52DarkShareAtThumbBottom(Bitmap card, Rectangle thumb)
        {
            int dark = 0, n = 0;
            int top = thumb.Bottom - thumb.Height / 5, bottom = thumb.Bottom - 4;
            for (int y = top; y < bottom; y++)
                for (int x = thumb.X + 6; x < thumb.Right - 6; x++)
                {
                    Color c = card.GetPixel(x, y);
                    n++;
                    if (c.R + c.G + c.B < 450) dark++;
                }
            return n == 0 ? 1.0 : (double)dark / n;
        }

        /// <summary>Oynatma kafasını ms'ye taşır ve önizlemenin sol üst köşe pikseli (zemin) beklenen renge dönene dek bekler; son okunan rengi döner.</summary>
        private static Color G52CornerAt(EditorForm form, long ms, Func<Color, bool> wanted)
        {
            MyProject.Video.FrameRate rate;
            MyProject.Video.FrameRate.TryParse(form.Session.Document.Fps, out rate);
            form.Player.Seek(ms * rate.Num / (1000L * rate.Den));
            Color c = Color.Empty;
            Pump(() => false, 400);
            Pump(() => { c = G63PreviewPixel(form, 0.04, 0.05); return wanted(c); }, 8000);
            return c;
        }

        /// <summary>G63-b: "Arka planı kaldır" 60 sn'den uzun klipte klip sonuna kadar sürer, klip uzatılınca izler (gerçek fare).</summary>
        private static void RunG52BackgroundTests(Media video)
        {
            Section("G63-b) Arka planı kaldır: 90 sn'lik klipte klip sonuna kadar, 120 sn'ye uzatınca izler, tek Geri Al (gerçek fare)");
            string png = Path.Combine(_dir, "g52_yesil_perde.png");
            Ffmpeg("-f lavfi -i \"color=c=0x00B140:s=640x360,drawbox=x=220:y=110:w=200:h=140:color=0xDC1414:t=fill\" -frames:v 1 \"" + png + "\"");
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);

            EditorSession s = form.Session;
            LayerInspector li = form.LayerInspector;
            Execute(form, "setCanvas", new JObject { ["background"] = "#FF00FF" });   // 89. saniyede alttaki video bitmiştir: saydam yer macenta görünür
            Execute(form, "addMedia", new JObject { ["path"] = png, ["width"] = 640, ["height"] = 360 });
            CommandResult add = s.Execute("addClip", new JObject { ["media"] = s.Document.MediaPool.Last().Id, ["startMs"] = 0, ["durationMs"] = 90000 });
            string top = add.CreatedIds[0];
            Func<ClipItem> clip = () => s.Document.FindClip(top);
            form.Timeline.SelectById(top);
            Pump(() => li.Visible && li.ItemId == top, 2000);
            Func<Color, bool> magenta = c => c.R > 200 && c.B > 200 && c.G < 60;
            Func<Color, bool> green = c => c.G > 140 && c.R < 60 && c.B < 120;
            Color at89 = G52CornerAt(form, 89000, green);
            Check("başlangıç: 90 sn'lik yeşil perde klibi, 89. saniyede zemin YEŞİL (" + at89.R + "," + at89.G + "," + at89.B + ")", add.Ok && green(at89));
            form.Player.Seek(0);
            Pump(() => false, 400);

            string jsonBefore = s.Document.ToJson();
            int histBefore = s.History.Count;
            MessageClick(li.RemoveBackgroundButton);
            bool added = Pump(() => clip().Effects.Count > 0, 20000);
            Pump(() => false, 300);
            Check("'Arka planı kaldır' gerçek tık → renk anahtarı eklendi, tek geri alma adımı", added && clip().Effects[0].Effect == "colorkey" && s.History.Count == histBefore + 1, clip().Effects.Count + "");
            if (!added) { form.Close(); Application.DoEvents(); return; }
            string fx = clip().Effects[0].Id;
            Check("efekt klip sonuna kadar: untilEnd, zarf toplamı 90000 (60 sn sınırı yok)", clip().Effects[0].UntilEnd && clip().Effects[0].Envelope.TotalMs == 90000, clip().Effects[0].Envelope.TotalMs + "");
            Check("'60 sn' notu hiçbir yerde yok (durum çubuğu, katman denetçisi, renk anahtarı ipucu)",
                !((form.StatusText ?? "") + "|" + li.BackgroundInfoText + "|" + form.Inspector.KeyHintText).Contains("60 sn"), form.StatusText + " | " + form.Inspector.KeyHintText);
            at89 = G52CornerAt(form, 89000, magenta);
            Check("89. saniyede zemin SAYDAM (tuval macentası görünüyor: " + at89.R + "," + at89.G + "," + at89.B + ")", magenta(at89));

            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => clip().Effects.Count == 0, 3000);
            Check("Ctrl+Z TEK adımda geri: efekt yok, belge öncekiyle bayt bayt aynı", clip().Effects.Count == 0 && s.Document.ToJson() == jsonBefore);
            s.Redo();
            Pump(() => clip().Effects.Count == 1, 3000);

            // ---- kopyala/yapıştır ve çoğalt: 60 sn'den uzun klip efektiyle hata yok
            form.Player.Seek(0);
            Pump(() => false, 200);
            form.Timeline.SelectById(top);
            int clipCount = s.Document.Tracks.Sum(t => t.Clips.Count);
            long revPaste = s.Revision;
            bool pasted = form.Timeline.CopySelection() && form.Timeline.PasteAtPlayhead();
            Pump(() => false, 200);
            ClipItem copy = s.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.Id != top && c.Effects != null && c.Effects.Any(e => e.Effect == "colorkey"));
            Check("90 sn'lik arka planı kaldırılmış klip kopyala/yapıştır → hata yok", pasted && copy != null && s.Document.Tracks.Sum(t => t.Clips.Count) == clipCount + 1, form.StatusText);
            Check("kopyanın efekti de untilEnd ve kopya klibin sonuna kadar (90000)", copy != null && copy.Effects[0].UntilEnd && copy.Effects[0].Envelope.TotalMs == 90000, copy == null ? "yok" : copy.Effects[0].Envelope.TotalMs + "");
            if (copy != null)
            {
                string copyId = copy.Id;
                Execute(form, "trimClip", new JObject { ["id"] = copyId, ["durationMs"] = 100000 });
                Check("kopya klip uzatılınca kopyanın efekti izler (100000)", s.Document.FindClip(copyId).Effects[0].Envelope.TotalMs == 100000, s.Document.FindClip(copyId).Effects[0].Envelope.TotalMs + "");
                s.Undo();
            }
            if (s.Revision != revPaste) s.Undo();   // yapıştırma tek geri alma adımı
            Pump(() => false, 200);
            form.Timeline.SelectById(top);
            bool dup = form.Timeline.DuplicateSelection();
            Pump(() => false, 200);
            Check("aynı klibi çoğalt (Ctrl+D) → hata yok; özgünün efekti aynen (çoğaltma klip efektlerini eskisi gibi kopyalamaz)",
                dup && s.Document.Tracks.Sum(t => t.Clips.Count) == clipCount + 1 && clip().Effects[0].UntilEnd && clip().Effects[0].Envelope.TotalMs == 90000, form.StatusText);
            s.Undo();
            Pump(() => false, 200);

            Execute(form, "trimClip", new JObject { ["id"] = top, ["durationMs"] = 120000 });
            Check("klip 120 sn'ye uzatılınca efekt de 120000'de biter", clip().Effects[0].Envelope.TotalMs == 120000, clip().Effects[0].Envelope.TotalMs + "");
            Color at119 = G52CornerAt(form, 119000, magenta);
            Check("119. saniyede de zemin SAYDAM (" + at119.R + "," + at119.G + "," + at119.B + ")", magenta(at119));

            Execute(form, "setItem", new JObject { ["id"] = fx, ["durationMs"] = 60000 });   // eski davranış: efekt 60 sn'de biter
            at119 = G52CornerAt(form, 119000, green);
            Check("bilerek-boz: efekt 60 sn'de bitirilirse 119. saniyede zemin yine YEŞİL (saydamlık denetimi bunu yakalar: " + at119.R + "," + at119.G + "," + at119.B + ")", green(at119) && !magenta(at119));

            form.Close();
            Application.DoEvents();

            // ---- effects izindeki "sona kadar" efekt: kopyala/yapıştır ve çoğalt (yalnız foto klibi olan proje: efekt başlangıcı video süresine bağlı değil)
            var form2 = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
            DialogsOf(form2);
            form2.Show();
            form2.ClientSize = new Size(1280, 800);
            Pump(() => false, 300);
            EditorSession s2 = form2.Session;
            Execute(form2, "addMedia", new JObject { ["path"] = png, ["width"] = 640, ["height"] = 360 });
            Execute(form2, "addClip", new JObject { ["media"] = s2.Document.MediaPool.Last().Id, ["startMs"] = 0, ["durationMs"] = 90000 });
            CommandResult vg = s2.Execute("addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0, ["untilEnd"] = true });
            Pump(() => false, 300);
            Func<List<EffectItem>> trackFx = () => s2.Document.AllItems().ToList();   // G96: dolu yere yapışan kopya yeni efekt katmanındadır
            form2.Timeline.SelectById(vg.Ok ? vg.CreatedIds[0] : null);
            bool pasted2 = form2.Timeline.CopySelection() && form2.Timeline.PasteAtPlayhead();
            Pump(() => false, 200);
            Check("effects izi: 90 sn'lik 'sona kadar' efekt kopyala/yapıştır → hata yok, kopya da untilEnd ve proje sonuna kadar",
                vg.Ok && pasted2 && trackFx().Count == 2 && trackFx().All(e => e.UntilEnd && e.StartMs + e.Envelope.TotalMs == 90000), string.Join(" ", trackFx().Select(e => e.Id + ":" + e.UntilEnd + ":" + e.Envelope.TotalMs)) + " " + form2.StatusText);
            if (pasted2) s2.Undo();
            form2.Timeline.SelectById(vg.Ok ? vg.CreatedIds[0] : null);
            bool dup2 = form2.Timeline.DuplicateSelection();
            Pump(() => false, 200);
            Check("effects izi: çoğalt (Ctrl+D) → hata yok, kopya da untilEnd", dup2 && trackFx().Count == 2 && trackFx().All(e => e.UntilEnd), form2.StatusText);
            CommandResult oldWay = s2.Execute("addEffect", new JObject { ["effect"] = "vignette", ["startMs"] = 0, ["envelope"] = new JObject { ["holdMs"] = 89000 } });
            Check("bilerek-boz: eski kopyalama biçimi (89000 ms'lik holdMs) hata verir; 'hata yok' denetimi bunu yakalar", !oldWay.Ok, oldWay.Ok ? "kabul edildi" : "");
            form2.Close();
            Application.DoEvents();
        }

        private static void RunG52Tests(Media video)
        {
            RunG52BackgroundTests(video);
            Section("G52) Geçiş kartları: düzenli ızgara, ad tek kez, shaders.com geçişi ekleme");
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);
            EditorSession s = form.Session;
            TimelineView tl = form.Timeline;
            int total = TransitionLibrary.Codes.Count;

            form.Library.SelectTab(LibraryPanel.TabTransitions);
            TransitionsView tv = form.Library.Transitions;
            bool thumbs = Pump(() => tv.ThumbnailCount >= total, 60000);
            Pump(() => false, 400);
            Check("Geçişler sekmesinde " + total + " kart (≥ 23: 14 eski + yeni sc_), hepsinin küçük resmi geldi", total >= 23 && tv.VisibleCodes.Count == total && thumbs, tv.VisibleCodes.Count + " kart, " + tv.ThumbnailCount + " resim");
            Check("sc_ geçişleri sekmede: " + tv.VisibleCodes.Count(c => c.StartsWith("sc_")), tv.VisibleCodes.Count(c => c.StartsWith("sc_")) >= 9);

            List<LibraryCard> cards = TransitionLibrary.Codes.Select(c => tv.CardFor(c)).ToList();
            Func<List<Rectangle>> rects = () => cards.Select(c => c.Bounds).ToList();
            string problem = G52GridProblem(rects());
            Check("kartlar düzenli ızgara: aynı sütun x'leri, aynı satır y'leri, eşit boy ('Silme' dahil)", problem == null, problem);
            Check("kartların hepsi aynı kapta (konumlar karşılaştırılabilir) ve 'Silme' kartı satırındaki komşusuyla aynı y'de",
                cards.Select(c => c.Parent).Distinct().Count() == 1 && cards.Any(c => c != tv.CardFor("wipe") && c.Top == tv.CardFor("wipe").Top), tv.CardFor("wipe").Bounds.ToString());
            var shifted = rects();
            shifted[5] = new Rectangle(shifted[5].X, shifted[5].Y + 44, shifted[5].Width, shifted[5].Height);
            Check("bilerek-boz: bir kart 44 px kaydırılırsa ızgara denetimi YAKALAR", G52GridProblem(shifted) != null, G52GridProblem(shifted));

            // ---- ad tek kez: erişilebilir ad + kart etiketi = geçiş adı; küçük resmin üstünde ikinci bir ad bandı yok
            bool names = TransitionLibrary.Codes.All(c => { var k = tv.CardFor(c); string n = TransitionLibrary.Resolve(c).Meta.Name; return k.Title == n && k.AccessibleName == n; });
            Check("her kartta ad kart etiketi ve erişilebilir ad olarak geçişin adı", names);
            LibraryCard white = tv.CardFor("dipwhite");
            using (var bmp = new Bitmap(white.Width, white.Height, PixelFormat.Format32bppArgb))
            {
                white.DrawToBitmap(bmp, new Rectangle(0, 0, white.Width, white.Height));
                double share = G52DarkShareAtThumbBottom(bmp, white.ThumbRect);
                Check("'Flaşla geçiş' kartında küçük resmin alt şeridi beyaz kaldı: resim üstünde ad bandı yok (koyu piksel %" + (share * 100).ToString("0.0") + " < %5)", share < 0.05);
                using (var g = Graphics.FromImage(bmp))
                using (var band = new SolidBrush(MyProject.UI.UiTheme.ThumbLabelBand))
                    g.FillRectangle(band, white.ThumbRect.X, white.ThumbRect.Bottom - white.ThumbRect.Height / 4, white.ThumbRect.Width, white.ThumbRect.Height / 4);
                Check("bilerek-boz: resmin üstüne ad bandı çizilirse ölçüm YAKALAR (koyu piksel ≥ %50)", G52DarkShareAtThumbBottom(bmp, white.ThumbRect) >= 0.5);
            }

            // ---- ekran görüntüleri (koyu + açık)
            string pngDir = Path.Combine(Path.GetTempPath(), "G52_png");
            Directory.CreateDirectory(pngDir);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 500);
                string tn = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g52_transitions_" + tn + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü screen_g52_transitions_" + tn + ".png yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
                try { File.Copy(png, Path.Combine(pngDir, Path.GetFileName(png)), true); } catch (IOException) { }
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();

            // ---- kaydırma: en alta in, ızgara bozulmaz, son kart görünür alanda
            ScrollableControl host = tv.Controls.OfType<ScrollableControl>().First(c => c.AutoScroll);
            LibraryCard last = cards[cards.Count - 1];
            Func<Rectangle> inHost = () => host.RectangleToClient(last.RectangleToScreen(last.ClientRectangle));
            bool outBefore = inHost().Top >= host.ClientSize.Height;
            host.AutoScrollPosition = new Point(0, 100000);
            Pump(() => false, 400);
            Check("25 kart kaydırılıyor: son kart önce görünmüyordu, en alta inince görünür alanda", outBefore && inHost().Top >= 0 && inHost().Bottom <= host.ClientSize.Height + 1, inHost() + " / " + host.ClientSize);
            Check("kaydırılmışken de ızgara düzenli", G52GridProblem(rects()) == null, G52GridProblem(rects()));
            string bottomPng = Path.Combine(pngDir, "screen_g52_transitions_bottom_dark.png");
            Console.WriteLine("   PNG: " + bottomPng + " — " + SandboxShared.ScreenCapture.Capture(form, bottomPng, Application.DoEvents));
            // kaydırılmışken yerleşim yeniden yapılırsa (arama yaz-sil) yine düzenli
            tv.SetSearch("silme");
            Pump(() => false, 150);
            tv.SetSearch("");
            Pump(() => false, 200);
            Check("kaydırılmışken arama yazıp silince ızgara yine düzenli", tv.VisibleCodes.Count == total && G52GridProblem(rects()) == null, G52GridProblem(rects()));

            // ---- sc_ geçişine tık + kesmeye bırakma
            var clip = s.Document.Tracks.SelectMany(t => t.Clips).First();
            Execute(form, "splitAt", new JObject { ["id"] = clip.Id, ["atMs"] = 1000 });
            tl.FitToProject();
            Pump(() => false, 300);
            LibraryCard card = tv.CardFor("sc_sayfa");
            host.ScrollControlIntoView(card);
            Pump(() => false, 300);
            Point center = new Point(card.Width / 2, card.Height / 2);
            G53Mouse(card, 0x0201, 0x0202, center);
            Pump(() => false, 200);
            Check("'Sayfa Kıvırma' kartına gerçek fare mesajıyla tık → kart seçili, ötekiler değil", card.Selected && cards.Count(c => c.Selected) == 1);
            Point cut = tl.GetCutPoint(clip.Id);
            Check("kesme noktası var", !cut.IsEmpty);
            G53Drop(tl, card.Data, new Point(cut.X + 140, cut.Y));
            Check("bilerek-boz: kesmeden uzağa bırakma geçiş EKLEMEZ", !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            G53Drop(tl, card.Data, cut);
            Pump(() => false, 300);
            TransitionItem tr = s.Document.Tracks.SelectMany(t => t.Transitions).FirstOrDefault();
            Check("sc_sayfa kartının verisi kesmeye bırakılınca iki klip arasına eklendi", tr != null && tr.Transition == "sc_sayfa" && tr.FromClip == clip.Id, tr == null ? "yok" : tr.Transition);
            s.Undo();
            Pump(() => false, 200);
            Check("Geri Al tek adımda geçişi kaldırır", !s.Document.Tracks.Any(t => t.Transitions.Count > 0));
            Console.WriteLine("  BİLGİ  karttan sürükleme modal fare döngüsü ister; bırakma zaman çizgisine doğrudan verildi (G53 ile aynı yöntem).");

            form.Close();
            Application.DoEvents();
        }
    }
}
