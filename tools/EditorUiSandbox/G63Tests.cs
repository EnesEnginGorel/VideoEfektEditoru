using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G63: "Arka planı kaldır" (renk anahtarı). GERÇEK fare yoluyla: klip seç → yazılı düğme → efekt eklendi + TEK geri alma adımı → Damlalık (önizlemeye WM_ tıklaması)
    /// → keyColor o pikselin rengi; Esc damlalığı iptal eder; "Otomatik renk" yeniden hesaplar. Ekran görüntüleri: screen_g63_{dark,light}.png ve maske görünümü
    /// screen_g63_mask_dark.png (%TEMP%\G63_png'ye de kopyalanır). Kilitli ekranda tık testleri BİLGİ ile atlanabilir (BM kilitsiz koşar).
    /// </summary>
    internal static partial class Program
    {
        private static bool G63Near(string hex, int r, int g, int b, int tol)
        {
            if (hex == null || hex.Length != 7) return false;
            int R = Convert.ToInt32(hex.Substring(1, 2), 16), G = Convert.ToInt32(hex.Substring(3, 2), 16), B = Convert.ToInt32(hex.Substring(5, 2), 16);
            return Math.Abs(R - r) <= tol && Math.Abs(G - g) <= tol && Math.Abs(B - b) <= tol;
        }

        private static string G63KeyColor(EditorForm form, string fxId)
        {
            EffectItem it = form.Session.Document.FindItem(fxId);
            JToken v;
            return it != null && it.Params.TryGetValue("keyColor", out v) ? (string)v : null;
        }

        private static void G63Shot(EditorForm form, string name, bool darkOnly = false)
        {
            string copy = Path.Combine(Path.GetTempPath(), "G63_png");
            Directory.CreateDirectory(copy);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                if (darkOnly && theme == MyProject.UI.ThemeKind.Light) continue;
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 350);
                string tn = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g63_" + (name.Length > 0 ? name + "_" : "") + tn + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü " + name + " " + tn + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
                try { File.Copy(png, Path.Combine(copy, Path.GetFileName(png)), true); } catch (IOException) { }
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();
        }

        /// <summary>Formun DrawToBitmap görüntüsünde önizleme yüzeyindeki (x01, y01) noktasının rengi (CPU yüzeyi; GL siyah çıkar).</summary>
        private static Color G63PreviewPixel(EditorForm form, double x01, double y01)
        {
            form.Preview.Surface.Refresh();
            Application.DoEvents();
            RectangleF ir = form.Preview.ImageRect;
            Rectangle region = PreviewRegion(form);
            using (var bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                int x = region.X + (int)(ir.Left + x01 * ir.Width), y = region.Y + (int)(ir.Top + y01 * ir.Height);
                return bmp.GetPixel(x, y);
            }
        }

        private static void RunG63Tests(Media m)
        {
            Section("G63) Arka planı kaldır: yazılı düğme, tek geri alma adımı, damlalık (gerçek fare), Esc, Otomatik renk, maske görünümü");
            string png = Path.Combine(_dir, "g63_yesil_perde.png");
            Ffmpeg("-f lavfi -i \"color=c=0x00B140:s=640x360,drawbox=x=220:y=110:w=200:h=140:color=0xDC1414:t=fill\" -frames:v 1 \"" + png + "\"");

            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                TopMost = true
            };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(m.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);

            EditorSession s = form.Session;
            PreviewView pv = form.Preview;
            LayerInspector li = form.LayerInspector;
            ItemInspector ii = form.Inspector;
            string baseClip = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            string baseTrack = s.Document.Tracks.First(t => t.Clips.Count > 0).Id;

            Execute(form, "addMedia", new JObject { ["path"] = png, ["width"] = 640, ["height"] = 360 });
            string imgMedia = s.Document.MediaPool.Last().Id;
            CommandResult add = s.Execute("addClip", new JObject { ["media"] = imgMedia, ["startMs"] = 0, ["durationMs"] = 3000 });
            string top = add.CreatedIds[0];
            Pump(() => false, 300);
            Check("üst katman: yeşil perdeli foto klibi eklendi (" + top + ")", add.Ok);

            form.Timeline.SelectById(top);
            Pump(() => li.Visible && li.ItemId == top, 2000);
            ClipItem Clip() { return s.Document.FindClip(top); }
            Check("klip seçilince LayerInspector 'Arka plan' kartı görünür; düğme YAZILI: 'Arka planı kaldır'",
                li.Visible && li.BackgroundSectionShown && li.RemoveBackgroundButton.Text == "Arka planı kaldır" && li.RemoveBackgroundButton.Visible, li.RemoveBackgroundButton.Text);
            Check("eski bölüm listesi değişmedi (Temel · Hız ve ses · Maske · Animasyon gibi): 'Arka plan' ayrı erişimcide", !li.VisibleSectionTitles.Contains("Arka plan"));
            Check("klibin efekti yok, bilgi satırı yönlendiriyor", Clip().Effects.Count == 0 && li.BackgroundInfoText != null && li.BackgroundInfoText.Contains("saydam"), li.BackgroundInfoText);

            // ---------------------------------------------------------------- 1) Arka planı kaldır: GERÇEK tık, TEK geri alma adımı
            string jsonBefore = s.Document.ToJson();
            int histBefore = s.History.Count;
            long revBefore = s.Revision;
            MessageClick(li.RemoveBackgroundButton);
            bool added = Pump(() => Clip().Effects.Count > 0, 20000);
            Pump(() => false, 300);
            if (!added) Console.WriteLine("   BİLGİ: düğme tıklaması efekt eklemedi (ekran kilitli olabilir); BM kilitsiz koşsun.");
            Check("'Arka planı kaldır' gerçek tık → klibe colorkey efekti eklendi", added && Clip().Effects.Count == 1 && Clip().Effects[0].Effect == "colorkey", Clip().Effects.Count + "");
            if (!added) { form.Close(); Application.DoEvents(); return; }
            string fx = Clip().Effects[0].Id;
            Check("anahtar rengi kenardan tahmin edildi: #00B140 (± 3/255): " + G63KeyColor(form, fx), G63Near(G63KeyColor(form, fx), 0x00, 0xB1, 0x40, 3));
            Check("klip efektinin süresi klibin süresi kadar (durationMs 3000 → zarf toplamı 3000)", Clip().Effects[0].Envelope.TotalMs == 3000 && Clip().Effects[0].StartMs == 0, Clip().Effects[0].Envelope.TotalMs + "");
            Check("TEK geri alma adımı (history +1, revision +1): addEffect + setParam tek Batch", s.History.Count == histBefore + 1 && s.Revision == revBefore + 1, (s.History.Count - histBefore) + "/" + (s.Revision - revBefore));
            Pump(() => ii.Visible && ii.ItemId == fx, 2000);
            Check("yeni efekt seçildi: ItemInspector açıldı (renk anahtarı kartı: Damlalık · Otomatik renk), klip katman denetçisi gizlendi",
                ii.Visible && ii.ItemId == fx && ii.KeyCardShown && !li.Visible && ii.EyedropperButton.Text == "Damlalık" && ii.AutoColorButton.Text == "Otomatik renk", ii.ItemId);
            Check("kart düğmeleri YAZILI (simge değil): Damlalık, Otomatik renk, ← Klip ayarlarına dön", ii.EyedropperButton.Visible && ii.AutoColorButton.Visible && ii.BackToClipButton.Text.Contains("Klip ayarlarına dön"));
            Check("Renk anahtarı parametreleri görünür (ParamPanel otomatik çizdi)", ii.ParamPanel != null && ii.TitleText.StartsWith(fx));

            // Ctrl+Z tamamen geri döndürür
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => Clip().Effects.Count == 0, 3000);
            Check("Ctrl+Z → efekt gitti, belge 'Arka planı kaldır' öncesiyle bayt bayt aynı", Clip().Effects.Count == 0 && s.Document.ToJson() == jsonBefore);
            Pump(() => li.Visible && li.ItemId == top, 2000);
            Check("geri almadan sonra klip katman denetçisi geri geldi, düğme yine 'Arka planı kaldır'", li.Visible && li.RemoveBackgroundButton.Text == "Arka planı kaldır");
            s.Redo();
            Pump(() => Clip().Effects.Count == 1, 3000);
            Pump(() => li.Visible && li.RemoveBackgroundButton.Text == "Arka plan kaldırıldı — ayarla", 2000);
            Check("yinele → efekt geri; düğme metni 'Arka plan kaldırıldı — ayarla'", Clip().Effects.Count == 1 && li.RemoveBackgroundButton.Text == "Arka plan kaldırıldı — ayarla", li.RemoveBackgroundButton.Text);

            // altında görüntü yoksa bilgi: alt iz gizlenir
            Execute(form, "setTrack", new JObject { ["id"] = baseTrack, ["hidden"] = true });
            Pump(() => false, 200);
            Check("alt iz gizliyken bilgi satırı: 'Altına video/foto koyun (Medya ekle) — saydam alan şu an siyah görünür'", li.BackgroundInfoText == LayerInspector.NothingBelowText, li.BackgroundInfoText);
            Execute(form, "setTrack", new JObject { ["id"] = baseTrack, ["hidden"] = false });
            Pump(() => false, 200);
            Check("bilerek-boz: alt iz görünürken o bilgi YOK", li.BackgroundInfoText != LayerInspector.NothingBelowText, li.BackgroundInfoText);

            // ikinci tık: yeni efekt EKLEMEZ, mevcut olanı açar
            int fxCount = Clip().Effects.Count;
            long revNow = s.Revision;
            MessageClick(li.RemoveBackgroundButton);
            Pump(() => ii.Visible && ii.ItemId == fx, 3000);
            Check("bilerek-boz: 'ayarla' tıkı İKİNCİ efekt eklemez (hâlâ 1), belge değişmez, mevcut renk anahtarı açılır", Clip().Effects.Count == fxCount && s.Revision == revNow && ii.Visible && ii.ItemId == fx && ii.KeyCardShown);

            // ---------------------------------------------------------------- 2) Damlalık: önizlemeye GERÇEK fare tıkı
            Func<string> tr = () => Clip().Transform.X + "|" + Clip().Transform.Y + "|" + Clip().Transform.Scale + "|" + Clip().Transform.RotationDeg;
            string transformBefore = tr();
            Execute(form, "setParam", new JObject { ["id"] = fx, ["name"] = "keyColor", ["value"] = "#FFFFFF" });
            Pump(() => false, 200);
            int picked = 0;
            Action<double, double> counter = (x, y) => picked++;
            pv.ColorPicked += counter;
            Check("damlalık kapalı: Damlalık düğmesi 'Damlalık', imleç normal", !pv.EyedropperMode && ii.EyedropperButton.Text == "Damlalık" && ii.KeyHintText == ItemInspector.KeyDefaultHint, ii.KeyHintText);

            // damlalık KAPALIYKEN önizleme tıkı eski davranış: renk seçilmez (gizmo/seçim yolu)
            RectangleF ir = pv.ImageRect;
            int ox = (int)(ir.Left + 0.5 * ir.Width), oy = (int)(ir.Top + 0.5 * ir.Height);
            MouseMsg(pv.Surface, 0x0201, MK_LBUTTON_, ox, oy);
            MouseMsg(pv.Surface, 0x0202, 0, ox, oy);
            Pump(() => false, 200);
            Check("damlalık kapalıyken önizleme tıkı renk SEÇMEZ (ColorPicked 0 kez), anahtar rengi #FFFFFF kaldı", picked == 0 && G63KeyColor(form, fx) == "#FFFFFF", picked + " / " + G63KeyColor(form, fx));
            // tık klibi seçti ve denetçi katman moduna döndü: efekti yeniden aç
            form.Timeline.SelectById(top);
            Pump(() => li.Visible && li.ItemId == top, 2000);
            MessageClick(li.RemoveBackgroundButton);
            Pump(() => ii.Visible && ii.ItemId == fx, 3000);

            MessageClick(ii.EyedropperButton);
            Pump(() => pv.EyedropperMode, 2000);
            Check("'Damlalık' gerçek tık → önizleme damlalık kipinde; düğme 'Damlalık açık — iptal: Esc'; ipucu 'Önizlemede zemine tıklayın'",
                pv.EyedropperMode && ii.EyedropperButton.Text == ItemInspector.EyedropperActiveText && ii.KeyHintText == "Önizlemede zemine tıklayın" && form.StatusText.Contains("zemine tıklayın"), ii.EyedropperButton.Text + " | " + ii.KeyHintText);
            int zx = (int)(ir.Left + 0.08 * ir.Width), zy = (int)(ir.Top + 0.10 * ir.Height);
            MouseMsg(pv.Surface, 0x0201, MK_LBUTTON_, zx, zy);
            MouseMsg(pv.Surface, 0x0202, 0, zx, zy);
            bool changed = Pump(() => G63KeyColor(form, fx) != "#FFFFFF", 20000);
            Pump(() => false, 200);
            Check("önizlemede zemine GERÇEK tık → keyColor o pikselin (efektsiz) rengi #00B140 (± 3): " + G63KeyColor(form, fx), changed && G63Near(G63KeyColor(form, fx), 0x00, 0xB1, 0x40, 3));
            Check("renk seçilince damlalık kapandı; tutamak/sürükleme tetiklenmedi (klip dönüşümü aynı, seçim aynı)", !pv.EyedropperMode && picked == 1 && tr() == transformBefore && form.Timeline.SelectedIds.Contains(top), picked + "");
            Check("düğme metni geri 'Damlalık'; durum çubuğu seçilen rengi söyler", ii.EyedropperButton.Text == "Damlalık" && form.StatusText.Contains(G63KeyColor(form, fx)), form.StatusText);

            // Esc iptal eder
            Execute(form, "setParam", new JObject { ["id"] = fx, ["name"] = "keyColor", ["value"] = "#336699" });
            Pump(() => false, 150);
            MessageClick(ii.EyedropperButton);
            Pump(() => pv.EyedropperMode, 2000);
            bool onAgain = pv.EyedropperMode;
            long revEsc = s.Revision;
            InvokeCmdKey(form, Keys.Escape);
            Pump(() => !pv.EyedropperMode, 1000);
            Check("Esc damlalığı iptal eder: kip kapandı, anahtar rengi DEĞİŞMEDİ (#336699), belge değişmedi",
                onAgain && !pv.EyedropperMode && G63KeyColor(form, fx) == "#336699" && s.Revision == revEsc && form.StatusText.Contains("iptal"), G63KeyColor(form, fx) + " | " + form.StatusText);
            // bilerek-boz: iptalden sonra önizleme tıkı renk seçmez
            MouseMsg(pv.Surface, 0x0201, MK_LBUTTON_, zx, zy);
            MouseMsg(pv.Surface, 0x0202, 0, zx, zy);
            Pump(() => false, 300);
            Check("bilerek-boz: iptalden sonra önizleme tıkı rengi DEĞİŞTİRMEZ (hâlâ #336699)", G63KeyColor(form, fx) == "#336699" && picked == 1, G63KeyColor(form, fx));
            pv.ColorPicked -= counter;
            // tık klibi/öğeyi seçmiş olabilir: efekti yeniden aç
            form.Timeline.SelectById(top);
            Pump(() => li.Visible && li.ItemId == top, 2000);
            MessageClick(li.RemoveBackgroundButton);
            Pump(() => ii.Visible && ii.ItemId == fx, 3000);

            // ---------------------------------------------------------------- 3) Otomatik renk
            long revAuto = s.Revision;
            MessageClick(ii.AutoColorButton);
            bool auto = Pump(() => G63Near(G63KeyColor(form, fx), 0x00, 0xB1, 0x40, 3), 20000);
            Pump(() => false, 200);
            Check("'Otomatik renk' gerçek tık → kenardan yeniden hesaplandı: #00B140 (± 3): " + G63KeyColor(form, fx), auto && s.Revision == revAuto + 1);
            Check("durum çubuğu bulunan rengi söyler (" + G63KeyColor(form, fx) + ")", form.StatusText.Contains(G63KeyColor(form, fx)), form.StatusText);

            // ---------------------------------------------------------------- 4) Klip ayarlarına dön
            MessageClick(ii.BackToClipButton);
            Pump(() => li.Visible && li.ItemId == top, 2000);
            Check("'← Klip ayarlarına dön' → katman denetçisi geri (klip hâlâ seçili)", li.Visible && !ii.Visible && form.Timeline.SelectedIds.Contains(top));
            MessageClick(li.RemoveBackgroundButton);
            Pump(() => ii.Visible && ii.ItemId == fx, 3000);

            // ---------------------------------------------------------------- 5) Görünümler ve ekran görüntüleri
            ii.ScrollToTop();
            Pump(() => false, 400);
            G63Shot(form, "");   // koyu + açık: denetçi (renk anahtarı kartı) + önizleme (zemin saydam, alttaki video görünür)

            Execute(form, "setParam", new JObject { ["id"] = fx, ["name"] = "view", ["value"] = "Maske" });
            Pump(() => false, 600);
            Color maskBg = G63PreviewPixel(form, 0.08, 0.10), maskObj = G63PreviewPixel(form, 0.5, 0.5);
            Check("Maske görünümü önizlemede: zemin SİYAH, nesne BEYAZ (" + maskBg.R + "/" + maskObj.R + ")", maskBg.R < 40 && maskBg.G < 40 && maskObj.R > 215 && maskObj.G > 215 && maskObj.B > 215);
            ii.ScrollToTop();
            G63Shot(form, "mask", true);
            Execute(form, "setParam", new JObject { ["id"] = fx, ["name"] = "view", ["value"] = "Önce" });
            Pump(() => false, 600);
            Color before = G63PreviewPixel(form, 0.08, 0.10);
            Check("'Önce' görünümü: zemin YEŞİL (anahtarsız kare: " + before.R + "," + before.G + "," + before.B + ")", before.G > 140 && before.R < 60 && before.B < 120);
            Execute(form, "setParam", new JObject { ["id"] = fx, ["name"] = "view", ["value"] = "Sonuç" });
            Pump(() => false, 600);
            Color result = G63PreviewPixel(form, 0.08, 0.10);
            Check("bilerek-boz: 'Sonuç' görünümünde zemin YEŞİL DEĞİL (anahtar zemini kaldırdı, alttaki video görünür)", !(result.G > 140 && result.R < 60 && result.B < 120), result.R + "," + result.G + "," + result.B);

            form.Close();
            Application.DoEvents();
        }
    }
}
