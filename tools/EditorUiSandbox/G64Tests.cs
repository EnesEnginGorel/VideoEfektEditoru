using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Editor.Project;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G64: Geçmiş sekmesi + komut kutusu, önce/sonra perdesi, efekt maliyet rozeti, otomatik kayıt doğrulaması (C34).
    /// Tıklama/sürükleme GERÇEK fare mesajlarıyla (WM_LBUTTONDOWN/MOUSEMOVE/UP) gider; satır tıkı, perde çizgisi, "Çalıştır", sekme hapı.
    /// Ekran görüntüleri 1280×800 pencerede: screen_g64_*.png (koyu + açık).
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Üç bağımsız değişkenli Check: başarısızlıkta ayrıntı da yazılır.</summary>
        private static void Check(string name, bool ok, string detail)
        {
            Check(name + (ok || detail == null ? "" : "  -> " + detail), ok);
        }

        private const int G64_VK_RETURN = 0x0D, G64_VK_UP = 0x26, G64_VK_DOWN = 0x28;

        private static Control G64Find(Control root, string accessibleName)
        {
            if (root.AccessibleName == accessibleName) return root;
            foreach (Control c in root.Controls)
            {
                Control f = G64Find(c, accessibleName);
                if (f != null) return f;
            }
            return null;
        }

        private static void G64Key(Control target, int vk)
        {
            SendMessage(target.Handle, 0x0100, (IntPtr)vk, IntPtr.Zero);
            SendMessage(target.Handle, 0x0101, (IntPtr)vk, IntPtr.Zero);
            Application.DoEvents();
        }

        /// <summary>Kontrolün istemci noktasına gerçek fare tıkı (bas + bırak).</summary>
        private static void G64Click(Control c, int x, int y)
        {
            MouseMsg(c, 0x0201, MK_LBUTTON_, x, y);
            MouseMsg(c, 0x0202, 0, x, y);
            Application.DoEvents();
        }

        /// <summary>Önizleme bölgesinin ham pikselleri (BGRA, DrawToBitmap): perde karşılaştırması için.</summary>
        private static byte[] G64Region(EditorForm form, out Size size, out Rectangle region)
        {
            form.Preview.Surface.Refresh();
            Application.DoEvents();
            using (var bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                region = PreviewRegion(form);
                region.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
                size = region.Size;
                BitmapData d = bmp.LockBits(region, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var bytes = new byte[d.Stride * region.Height];
                    System.Runtime.InteropServices.Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
                    // stride'ı satır genişliğine indir
                    var packed = new byte[region.Width * 4 * region.Height];
                    for (int y = 0; y < region.Height; y++) Buffer.BlockCopy(bytes, y * d.Stride, packed, y * region.Width * 4, region.Width * 4);
                    return packed;
                }
                finally { bmp.UnlockBits(d); }
            }
        }

        /// <summary>Bölgede, [x0,x1) × [y0,y1) alanında iki görüntünün en büyük kanal farkı (0–255).</summary>
        private static int G64MaxDiff(byte[] a, byte[] b, int width, int x0, int x1, int y0, int y1)
        {
            int max = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int o = (y * width + x) * 4;
                    for (int k = 0; k < 3; k++) max = Math.Max(max, Math.Abs(a[o + k] - b[o + k]));
                }
            return max;
        }

        private static void G64Shot(EditorForm form, string name, bool darkOnly = false)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                if (darkOnly && theme == MyProject.UI.ThemeKind.Light) continue;
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 300);
                string tn = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g64_" + name + "_" + tn + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü " + name + " " + tn + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();
        }

        private const string G64FlashRed =
            "{\"command\":\"addEffect\",\"args\":{\"effect\":\"flash\",\"startMs\":0,\"params\":{\"strength\":0.7,\"color\":\"#FF2020\"},"
            + "\"envelope\":{\"attackMs\":33,\"holdMs\":3000,\"decayMs\":250,\"curve\":\"linear\"}}}";

        private static void RunG64Tests(Media m)
        {
            Section("G64) Geçmiş sekmesi + komut kutusu, önce/sonra perdesi, efekt rozeti, otomatik kayıt");
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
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
            HistoryPanel hp = form.HistoryPanel;
            HistoryListView list = hp.List;
            CommandBox box = hp.Box;

            // ---------------------------------------------------------------- 1) Sekme yazılı ve gerçek tıkla açılır
            // G98: sekme hapları yok; geçmişi üst çubuktaki ok açar
            Check("sağ kartın 3 sayfası var, üçüncüsü Geçmiş", form.Tabs.TabPages.Count == 3 && form.Tabs.TabPages[2].Text == "Geçmiş");
            G64Click(form.HistoryButton, form.HistoryButton.Width / 2, form.HistoryButton.Height / 2);
            Check("geçmiş okuna GERÇEK fare tıkı → Geçmiş sayfası açıldı", form.Tabs.SelectedIndex == 2 && hp.Visible && list.Visible);
            Check("açıklama satırı: 'Her düğme bir komuttur — yapay zekâ da aynı komutları kullanır.'", hp.Caption.Text == "Her düğme bir komuttur — yapay zekâ da aynı komutları kullanır." && hp.Caption.Visible);
            Check("açıklama MutedText renginde", hp.Caption.ForeColor == MyProject.UI.UiTheme.MutedText);
            Check("başlangıçta liste Engine geçmişiyle aynı sayıda satır (+ başlangıç satırı)", list.RowCount == s.History.Count + 1, list.RowCount + " / " + s.History.Count);

            // ---------------------------------------------------------------- 2) Komutlar listeye düşer, en alta kayar
            int baseRows = list.RowCount;
            string jsonBase = s.Document.ToJson();
            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"shake\",\"startMs\":500}"));
            Execute(form, "addMarker", JObject.Parse("{\"atMs\":1500}"));
            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":1000}"));
            string jsonAfter3 = s.Document.ToJson();
            Check("3 komut → 3 yeni satır", list.RowCount == baseRows + 3, list.RowCount + "");
            Check("son satırlar: addEffect · shake…, addMarker…, addEffect · flash…", list.RowCommand(list.RowCount - 3) == "addEffect" && list.RowSummary(list.RowCount - 3).StartsWith("shake")
                && list.RowCommand(list.RowCount - 2) == "addMarker" && list.RowSummary(list.RowCount - 1).StartsWith("flash"));
            Check("şu anki konum = son satır ve liste ona kaydı (görünür)", list.CurrentRow == list.RowCount - 1 && list.RowRect(list.CurrentRow).Bottom <= list.Height + 1 && list.RowRect(list.CurrentRow).Top >= 0);

            // ---------------------------------------------------------------- 3) Satıra GERÇEK fare tıkı → JumpTo
            int events = 0;
            string lastReason = null;
            EventHandler<DocumentChangedEventArgs> counter = (o, e) => { events++; lastReason = e.Reason; };
            s.Changed += counter;
            int target = list.RowCount - 3;           // shake eklenmiş hal (2 adım gerisi... 3 komuttan ilkinden SONRAKİ konum)
            Rectangle rr = list.RowRect(target);
            G64Click(list, 20, rr.Top + rr.Height / 2);
            Pump(() => false, 100);
            s.Changed -= counter;
            Check("satıra gerçek tık → JumpTo: konum o satır (" + s.HistoryPosition + "), Changed TAM 1 kez 'jump'", s.HistoryPosition == target && events == 1 && lastReason == "jump", s.HistoryPosition + "/" + events + "/" + lastReason);
            Check("belgede yalnız shake var (marker ve flash geri alındı)", s.Document.EffectsTrack.Items.Count == 1 && s.Document.Markers.Count == 0);
            Check("sonraki satırlar soluk (yinelenebilir), şu anki satır vurgulu", list.RowIsRedoable(list.RowCount - 1) && list.RowIsRedoable(list.RowCount - 2) && !list.RowIsRedoable(target) && list.CurrentRow == target);
            Rectangle startRect = list.RowRect(0);
            G64Click(list, 20, startRect.Top + startRect.Height / 2);
            Check("'başlangıç' satırına tık → tüm adımlar geri (konum 0, geri alınacak adım yok)", s.HistoryPosition == 0 && !s.CanUndo && s.CanRedo);
            G64Click(list, 20, list.RowRect(list.RowCount - 1).Top + 5);
            Check("son satıra tık → hepsi geri geldi, belge 3 komut sonrası ile bayt bayt aynı", s.Document.ToJson() == jsonAfter3 && !s.CanRedo);

            // bilerek-boz: satırların altındaki boş alana tık JumpTo yapmaz
            list.Reload();
            long revBefore = s.Revision;
            int emptyY = Math.Min(list.Height - 2, list.RowRect(list.RowCount - 1).Bottom + 4);
            if (emptyY < list.Height - 1)
            {
                G64Click(list, 20, emptyY);
                Check("bilerek-boz: satır olmayan yere tık hiçbir şey yapmaz (revision aynı)", s.Revision == revBefore);
            }
            else
                Check("bilerek-boz: HitRow satır dışı noktada -1 döner", list.HitRow(new Point(20, -5)) == -1 && list.HitRow(new Point(list.Width + 50, 5)) == -1);

            // ---------------------------------------------------------------- 4) 200 satırda çizim ≤ 16 ms
            for (int i = 0; i < 210; i++) s.Execute("addMarker", JObject.Parse("{\"atMs\":" + (2000 + i) + "}"));
            Application.DoEvents();
            Check("geçmiş 200 adımda kırpıldı → 201 satır (başlangıç dahil)", list.RowCount == 201, list.RowCount + "");
            double best = double.MaxValue;
            for (int i = 0; i < 8; i++) { list.Invalidate(); list.Update(); best = Math.Min(best, list.LastPaintMs); }
            string perfText = "geçmiş listesi 200 satırda çizim " + best.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms (en iyi 8, paralel yükte olabilir)";
            if (strict) Check(perfText + " ≤ 16 ms", best <= 16);
            else Console.WriteLine("  " + (best <= 16 ? "BİLGİ" : "UYARI") + "  " + perfText + " — VFX_PERF_STRICT=1 değil, kapı değil");
            Check("çizim bütçe sınırında (≤ 50 ms) — kaba kapı", best <= 50, best + "");

            // ---------------------------------------------------------------- 5) Komut kutusu
            // temiz oturum: belgeyi başlangıç videosuna döndür (geçmiş kalır ama liste kısa olsun diye yeni proje yok; bu bölüm sayısal)
            int rowsBeforeRun = s.History.Count;
            box.Input.Text = "addMarker {\"atMs\":3321,\"label\":\"kutu\"}";
            G64Key(box.Input.InnerTextBox, G64_VK_RETURN);
            Check("Enter → komut çalıştı: yeşil '✓ addMarker → mk_…' (" + box.ResultText + ")", box.ResultIsError == false && box.ResultText.StartsWith("✓ addMarker → mk_"));
            Check("sonuç yeşil (Success belirteci)", box.ResultLabel.ForeColor == MyProject.UI.UiTheme.Success);
            Check("geçmişe 1 satır eklendi (kırpma nedeniyle sayı aynı kalabilir): son satır addMarker · 3,321 sn'de", s.History.Count >= rowsBeforeRun && s.History[s.History.Count - 1].Label == "addMarker · 3,321 sn'de", s.History[s.History.Count - 1].Label);
            Check("başarıdan sonra kutu temizlendi", box.Input.Text == "");

            // bilerek-boz: yanlış komut adı
            string jsonBeforeBad = s.Document.ToJson();
            long revBad = s.Revision;
            box.Input.Text = "spltAt {\"id\":\"cl_1\",\"atMs\":1000}";
            G64Key(box.Input.InnerTextBox, G64_VK_RETURN);
            Check("bilerek-boz: 'spltAt' → kırmızı hata + 'bunu mu demek istediniz: 'splitAt'' (" + box.ResultText + ")",
                box.ResultIsError == true && box.ResultText.Contains("spltAt") && box.ResultText.Contains("bunu mu demek istediniz: 'splitAt'") && box.ResultLabel.ForeColor == MyProject.UI.UiTheme.Danger);
            Check("bilerek-boz: hata sonrası belge ve revision DEĞİŞMEDİ, metin düzeltilsin diye kutuda kaldı", s.Document.ToJson() == jsonBeforeBad && s.Revision == revBad && box.Input.Text.StartsWith("spltAt"));

            // Çalıştır düğmesine gerçek tık
            box.Input.Text = "addMarker {\"atMs\":3400}";
            int historyBeforeClick = s.Document.Markers.Count;
            int clicks = CountClicks(box.RunButton);
            Check("'Çalıştır' düğmesi yazılı ve gerçek tık TAM 1 kez çalışır (marker +1)", box.RunButton.Text == "Çalıştır" && clicks == 1 && s.Document.Markers.Count == historyBeforeClick + 1, clicks + "");

            // Ctrl+Z geri alır
            int mk = s.Document.Markers.Count;
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("Ctrl+Z kutudan çalışan komutu geri alır (normal geçmiş adımı)", s.Document.Markers.Count == mk - 1 && s.History[s.History.Count - 1].IsRedoable);

            // JSON ve Batch (G65 takma adı) kutudan
            box.Input.Text = "{\"command\":\"addMarker\",\"args\":{\"atMs\":3500}}";
            box.Run();
            Check("tam JSON komutu çalışır", box.ResultIsError == false && box.ResultText.StartsWith("✓ addMarker"));
            box.Input.Text = "[{\"command\":\"addMarker\",\"as\":\"a\",\"args\":{\"atMs\":3600}},{\"command\":\"addMarker\",\"args\":{\"atMs\":3700}}]";
            box.Run();
            Check("JSON dizisi = Batch (takma adlı): '✓ batch → mk_…, mk_…'", box.ResultIsError == false && box.ResultText.StartsWith("✓ batch → mk_"), box.ResultText);
            Check("Batch tek adım: son satır 'batch · 2 komut'", s.History[s.History.Count - 1].Label.StartsWith("batch · 2 komut"));

            // Yukarı / aşağı ok: son komutlar
            box.Input.Text = "";
            G64Key(box.Input.InnerTextBox, G64_VK_UP);
            string up1 = box.Input.Text;
            G64Key(box.Input.InnerTextBox, G64_VK_UP);
            string up2 = box.Input.Text;
            G64Key(box.Input.InnerTextBox, G64_VK_DOWN);
            string down1 = box.Input.Text;
            G64Key(box.Input.InnerTextBox, G64_VK_DOWN);
            string down2 = box.Input.Text;
            Check("Yukarı → son komut (Batch), Yukarı → bir öncekisi, Aşağı → geri, Aşağı → boş satır", up1.StartsWith("[{") && up2.StartsWith("{\"command\"") && down1 == up1 && down2 == "", up1.Substring(0, Math.Min(12, up1.Length)) + " | " + up2.Substring(0, Math.Min(12, up2.Length)));
            for (int i = 0; i < 25; i++) { box.Input.Text = "addMarker {\"atMs\":" + (3000 + i) + "}"; box.Run(); }
            Check("son komut listesi 20 ile sınırlı (" + box.Recall.Count + ")", box.Recall.Count == 20);
            box.Input.Text = "";

            // Tab tamamlama
            box.Input.Text = "spl";
            Check("'spl' yazılınca öneriler: splitAt, splitWords (en çok 5, CommandRegistry adları)", box.Suggestions.Contains("splitAt") && box.Suggestions.Contains("splitWords") && box.Suggestions.Count <= 5 && box.SuggestionText.Contains("Tab"));
            bool tabHandled = box.HandleKey(Keys.Tab);
            string accepted = box.Input.Text;
            Check("Tab ilk öneriyi kabul eder (" + accepted + ")", tabHandled && box.Suggestions.Contains(accepted) && accepted.StartsWith("spl"));
            box.Input.Text = "zzzzqqq";
            Check("bilerek-boz: eşleşmeyen yazıda öneri yok, Tab tüketilmez", box.Suggestions.Count == 0 && !box.HandleKey(Keys.Tab));
            box.Input.Text = "";

            // ---------------------------------------------------------------- 6) Perde (önce/sonra)
            Section("G64) Önce/Sonra perdesi");
            // temiz bir sahne: belge sıfırdan, tek kırmızı flaş (kareler çok farklı olsun)
            s.ResetDocument(MakeDoc(m), "g64-perde");   // temiz belge: yalnız video (geçmiş silinir)
            CommandResult red = s.Execute(G64FlashRed);
            Check("kırmızı flaş eklendi", red.Ok, string.Join("; ", red.Errors.Select(e => e.ToString())));
            form.Player.Seek(30);
            Pump(() => form.Preview.ShownFrame == 30, 4000);
            Pump(() => false, 200);
            PreviewView pv = form.Preview;
            EditStripButton cb = form.CompareButton;
            Check("'Önce/Sonra' düğmesi görünür (G98: oynatma satırında simge, adı ipucunda ve erişilebilir adda), ikincil (birincil düğme sayısı artmadı)", cb.Visible && cb.AccessibleName.Contains("nce") && cb.AccessibleName.Contains("onra") && cb.Kind != ButtonKind.Primary && cb.Right <= form.ClientSize.Width);
            Check("perde başta kapalı", !pv.CompareVisible && !cb.Checked && !form.Player.BeforeFrameEnabled);

            Size sz; Rectangle reg;
            byte[] offBefore = G64Region(form, out sz, out reg);

            // efektli ve efektsiz referans kareleri oynatıcıdan al
            byte[] withFx = new byte[form.Player.Width * form.Player.Height * 4];
            long fi;
            form.Player.TryCopyLatestFrame(withFx, out fi);

            G64Click(cb, cb.Width / 2, cb.Height / 2);
            Check("düğmeye GERÇEK tık → perde açıldı (Checked), oynatıcı efektsiz kare üretiyor", pv.CompareVisible && cb.Checked && form.Player.BeforeFrameEnabled);
            Check("duraklatılmış karede efektsiz kare üretildi ve aynı kareye ait", Pump(() => pv.CompareHasBeforeFrame, 3000));
            Check("varsayılan çizgi konumu 0,5", Math.Abs(pv.ComparePosition - 0.5) < 1e-9);

            var before = new byte[withFx.Length];
            long bf;
            bool gotBefore = form.Player.TryCopyLatestBeforeFrame(before, out bf);
            byte[] afterAgain = new byte[withFx.Length];
            form.Player.TryCopyLatestFrame(afterAgain, out fi);
            Check("efektli kare perde açılınca DEĞİŞMEDİ (bayt bayt aynı)", afterAgain.SequenceEqual(withFx));
            Check("efektsiz ve efektli kareler gerçekten farklı (kırmızı flaş)", gotBefore && !before.SequenceEqual(withFx));

            // efektsiz kare = efekt silinmiş belgenin render'ı (bayt bayt)
            string fxId = s.Document.EffectsTrack.Items[0].Id;
            s.Execute("removeItem", JObject.Parse("{\"id\":\"" + fxId + "\"}"));
            Pump(() => false, 200);
            form.Player.Seek(31); Pump(() => form.Preview.ShownFrame == 31, 3000);
            form.Player.Seek(30); Pump(() => form.Preview.ShownFrame == 30, 3000);
            var noFx = new byte[withFx.Length];
            form.Player.TryCopyLatestFrame(noFx, out fi);
            Check("perdenin 'Önce' karesi, efekti silinmiş belgenin render'ı ile BAYT BAYT aynı", before.SequenceEqual(noFx));
            s.Undo();   // efekt geri
            Pump(() => false, 300);
            form.Player.Seek(31); Pump(() => form.Preview.ShownFrame == 31, 3000);
            form.Player.Seek(30); Pump(() => form.Preview.ShownFrame == 30 && pv.CompareHasBeforeFrame, 3000);

            // çizgi 0,3: sol efektsiz, sağ efektli; referanslar çizgi 1,0 (hepsi efektsiz) ve 0,0 (hepsi efektli)
            pv.ComparePosition = 1.0; Pump(() => false, 120);
            byte[] allBefore = G64Region(form, out sz, out reg);
            pv.ComparePosition = 0.0; Pump(() => false, 120);
            byte[] allAfter = G64Region(form, out sz, out reg);
            pv.ComparePosition = 0.3; Pump(() => false, 120);
            byte[] mix = G64Region(form, out sz, out reg);
            RectangleF ir = pv.ImageRect;
            int w = sz.Width;
            int lineX = (int)Math.Round(pv.CompareLineX);
            int guard = MyProject.UI.UiTheme.CompareHandleRadius + 4;
            int yTop = (int)ir.Top + 60, yBot = (int)ir.Bottom - 6;   // üstteki etiketlerin altından
            int leftDiff = G64MaxDiff(mix, allBefore, w, (int)ir.Left + 2, lineX - guard, yTop, yBot);
            int rightDiff = G64MaxDiff(mix, allAfter, w, lineX + guard, (int)ir.Right - 2, yTop, yBot);
            Console.WriteLine("  BİLGİ  çizgi 0,3: sol bölge fark " + leftDiff + "/255, sağ bölge fark " + rightDiff + "/255 (çizgi x=" + lineX + ", görüntü " + ir.Left + ".." + ir.Right + ")");
            Check("çizgi 0,3: x < 0,3·W bölgesi EFEKTSİZ render ile piksel eşit (± 1/255)", leftDiff <= 1, leftDiff + "");
            Check("çizgi 0,3: x > 0,3·W bölgesi EFEKTLİ render ile piksel eşit (± 1/255)", rightDiff <= 1, rightDiff + "");
            int crossDiff = G64MaxDiff(allBefore, allAfter, w, (int)ir.Left + 2, (int)ir.Right - 2, yTop, yBot);
            Check("bilerek-boz: sol bölge EFEKTLİ görüntüyle EŞLEŞMEZ (fark " + G64MaxDiff(mix, allAfter, w, (int)ir.Left + 2, lineX - guard, yTop, yBot) + " > 1), referanslar birbirinden farklı (" + crossDiff + ")",
                G64MaxDiff(mix, allAfter, w, (int)ir.Left + 2, lineX - guard, yTop, yBot) > 1 && crossDiff > 8);

            // gerçek fareyle sürükle
            long revDrag = s.Revision;
            Control sfc = pv.Surface;
            float lx = pv.CompareLineX;
            int cy = (int)((ir.Top + ir.Bottom) / 2);
            double target70 = ir.Left + 0.7 * ir.Width;
            MouseMsg(sfc, 0x0201, MK_LBUTTON_, (int)Math.Round(lx), cy);
            var seen = new List<double>();
            for (int i = 1; i <= 8; i++)
            {
                int x = (int)Math.Round(lx + (target70 - lx) * i / 8.0);
                MouseMsg(sfc, 0x0200, MK_LBUTTON_, x, cy);
                seen.Add(pv.ComparePosition);   // her hareket mesajından hemen sonra konum güncel (≤ 1 kare gecikme)
            }
            MouseMsg(sfc, 0x0202, 0, (int)Math.Round(target70), cy);
            Application.DoEvents();
            Check("gerçek fare: çizgi sürüklendi → konum ≈ 0,7 (" + Inv(pv.ComparePosition) + ")", Math.Abs(pv.ComparePosition - 0.7) < 0.02);
            Check("sürükleme sırasında konum her fare hareketinde güncellendi (artan: " + string.Join(",", seen.Select(Inv)) + ")", seen.Zip(seen.Skip(1), (a, b) => b > a).All(x => x));
            Check("sürükleme belgeye komut göndermedi (tuval tutamakları devre dışı)", s.Revision == revDrag);

            // bilerek-boz: çizgiden uzağa tık çizgiyi oynatmaz
            double posNow = pv.ComparePosition;
            string jsonBeforeFar = s.Document.ToJson();
            int farX = (int)Math.Round(ir.Left + 0.15 * ir.Width);
            MouseMsg(sfc, 0x0201, MK_LBUTTON_, farX, cy);
            MouseMsg(sfc, 0x0200, MK_LBUTTON_, farX + 30, cy);
            MouseMsg(sfc, 0x0202, 0, farX + 30, cy);
            Application.DoEvents();
            Check("bilerek-boz: çizgiden uzağa tık/sürükle çizgiyi oynatmadı (klibi tuvalde sürükledi: perde tuval tutamaklarını çizgi dışında bozmaz)", Math.Abs(pv.ComparePosition - posNow) < 1e-9 && s.Document.ToJson() != jsonBeforeFar);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 150);
            Check("tuval sürüklemesi TEK Ctrl+Z ile geri alındı (belge bayt bayt ilk hâl)", s.Document.ToJson() == jsonBeforeFar);

            // dışa aktarma etkilenmiyor: aynı belge perde açık/kapalı → aynı PNG
            string png1 = Path.Combine(_dir, "g64_export_on.png"), png2 = Path.Combine(_dir, "g64_export_off.png");
            MyProject.Engine.Render.RenderService.RenderFrameToPng(s.Snapshot(), Effects, 1000, png1);
            pv.CompareVisible = false; cb.Checked = false;
            Pump(() => false, 200);
            MyProject.Engine.Render.RenderService.RenderFrameToPng(s.Snapshot(), Effects, 1000, png2);
            Check("dışa aktarma/PNG perde açıkken de kapalıyken de bayt bayt aynı (bayrak yalnız önizleme)", Sha(png1) == Sha(png2));

            // perde kapalı → önizleme bayt bayt eski
            Check("perde kapandı: oynatıcı efektsiz kare üretmeyi bıraktı", !form.Player.BeforeFrameEnabled && !pv.CompareHasBeforeFrame);
            form.Player.Seek(31); Pump(() => form.Preview.ShownFrame == 31, 3000);
            form.Player.Seek(30); Pump(() => form.Preview.ShownFrame == 30, 3000);
            form.Timeline.ClearSelection();   // uzak tık klibi seçmişti: tutamaklar çizimi değiştirir
            Pump(() => false, 150);
            byte[] offAfter = G64Region(form, out sz, out reg);
            bool sameOff = offAfter.Length == offBefore.Length && offAfter.SequenceEqual(offBefore);
            Check("perde kapalı → önizleme perde açılmadan önceki görüntüyle BAYT BAYT aynı", sameOff);

            // oynatırken perde: kare hızı etkisi (BİLGİ)
            foreach (bool veil in new[] { false, true })
            {
                pv.CompareVisible = veil; cb.Checked = veil;
                form.Player.Seek(0); Pump(() => form.Preview.ShownFrame == 0, 3000);
                int r0 = form.Player.FramesRendered, d0 = form.Player.FramesDropped;
                var sw = Stopwatch.StartNew();
                form.Player.Play();
                Pump(() => form.Player.IsPlaying, 3000);
                sw.Restart();
                Pump(() => sw.ElapsedMilliseconds > 1500 || !form.Player.IsPlaying, 4000);
                form.Player.Pause();
                Pump(() => !form.Player.IsPlaying, 1000);
                int rendered = form.Player.FramesRendered - r0, dropped = form.Player.FramesDropped - d0;
                Console.WriteLine("  BİLGİ  oynatma (CPU, paralel yükte olabilir), perde " + (veil ? "AÇIK" : "kapalı") + ": " + rendered + " kare çizildi, " + dropped + " kare düştü (" + sw.ElapsedMilliseconds + " ms)");
                Check("oynatma perde " + (veil ? "açıkken" : "kapalıyken") + " çalıştı (kare çizildi)", rendered > 5);
            }
            pv.CompareVisible = false; cb.Checked = false;

            // ---------------------------------------------------------------- Ekran görüntüleri: geçmiş + perde
            // geçmiş: ~14 satırlık temiz bir görünüm
            s.ResetDocument(MakeDoc(m), "g64-shot");
            string[] script =
            {
                "addEffect {\"effect\":\"shake\",\"startMs\":500}",
                "addEffect {\"effect\":\"flash\",\"startMs\":1200}",
                "setParam {\"id\":\"fx_1\",\"name\":\"amplitude\",\"value\":40}",
                "addMarker {\"atMs\":2000,\"label\":\"vurus\"}",
                "[{\"command\":\"addMarker\",\"args\":{\"atMs\":2500}},{\"command\":\"addEffect\",\"args\":{\"effect\":\"flash\",\"startMs\":2500}}]",
                "addEffect {\"effect\":\"rgbsplit\",\"startMs\":3000}",
                "setItem {\"id\":\"fx_4\",\"intensity\":0.6}",
                "addMarker {\"atMs\":3500}",
            };
            foreach (string line in script)
            {
                CommandResult cr = s.ExecuteLine(line);
                if (!cr.Ok) Console.WriteLine("  BİLGİ  ekran görüntüsü betiği: '" + line + "' → " + cr.Errors[0].Message);
                Tick64();
            }
            form.Tabs.SelectedIndex = 2;
            s.JumpTo(s.History.Count - 4);          // geri alınanlar soluk görünsün
            box.Input.Text = "addEffect {\"effect\":\"shake\",\"startMs\":4000}";
            box.Run();
            box.Input.Text = "spltAt {\"id\":\"cl_1\",\"atMs\":2000}";
            box.Run();                              // kırmızı hata satırı
            box.Input.Text = "spl";
            Pump(() => false, 200);
            G64Shot(form, "gecmis");

            // perde: kırmızı flaşlı sahne, çizgi 0,4
            form.Tabs.SelectedIndex = 0;
            s.ResetDocument(MakeDoc(m), "g64-shot2");
            s.Execute(G64FlashRed);
            form.Player.Seek(30);
            Pump(() => form.Preview.ShownFrame == 30, 4000);
            pv.CompareVisible = true; cb.Checked = true;
            pv.ComparePosition = 0.4;
            Pump(() => pv.CompareHasBeforeFrame, 3000);
            Pump(() => false, 200);
            G64Shot(form, "perde");
            pv.CompareVisible = false; cb.Checked = false;

            RunG64Badge(form, m);   // rozet (aşağıda)

            form.Close();
            Application.DoEvents();
            Check("form kapandı, oynatıcı iş parçacığı bitti", Wait(() => form.Player.IsStopped, 3000));

            RunG64Autosave(m);
        }

        private static void Tick64() { Application.DoEvents(); System.Threading.Thread.Sleep(15); }

        // ---------------------------------------------------------------- Efekt maliyet rozeti

        private static void RunG64Badge(TestEditorForm form, Media m)
        {
            Section("G64) Efekt maliyet rozeti (liste + denetçi)");
            EditorSession s = form.Session;
            MyProject.UI.Editor.EffectCost.ClearCache();
            s.ResetDocument(MakeDoc(m), "g64-rozet");
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 200);

            // UI iş parçacığı ölçüm sırasında kilitlenmez
            var swCall = Stopwatch.StartNew();
            CommandResult r1 = s.Execute("addEffect", JObject.Parse("{\"effect\":\"shake\",\"startMs\":500}"));
            CommandResult r2 = s.Execute("addEffect", JObject.Parse("{\"effect\":\"zoomblur\",\"startMs\":800}"));
            swCall.Stop();
            Check("iki efekt eklendi", r1.Ok && r2.Ok);
            Check("komut + liste yenileme + ölçümü BAŞLATMA " + swCall.ElapsedMilliseconds + " ms sürdü (< 50 ms: ölçüm arka planda)", swCall.ElapsedMilliseconds < 50, swCall.ElapsedMilliseconds + " ms");
            EffectListView el = form.EffectList;
            double early;
            Check("ölçüm sürerken rozet henüz yok (ya da ölçüm çok hızlı bitti)", MyProject.UI.Editor.EffectCost.AnyPending || el.TryGetRowCost(0, out early));

            long maxStall = 0;
            var swWait = Stopwatch.StartNew();
            long last = swWait.ElapsedMilliseconds;
            while (MyProject.UI.Editor.EffectCost.AnyPending && swWait.ElapsedMilliseconds < 60000)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(5);
                long now = swWait.ElapsedMilliseconds;
                maxStall = Math.Max(maxStall, now - last - 5);
                last = now;
            }
            Pump(() => false, 200);
            Check("ölçüm sırasında UI döngüsünün en uzun duraklaması " + maxStall + " ms (< 50 ms)", maxStall < 50, maxStall + " ms");

            double shakeMs, zoomMs;
            Check("shake ölçüldü", el.TryGetRowCost(0, out shakeMs));
            Check("zoomblur ölçüldü", el.TryGetRowCost(1, out zoomMs));
            el.TryGetRowCost(0, out shakeMs); el.TryGetRowCost(1, out zoomMs);
            Console.WriteLine("  BİLGİ  1080p tahmini (paralel yükte olabilir): shake " + Inv(shakeMs) + " ms, zoomblur " + Inv(zoomMs) + " ms");
            Check("shake (ucuz) YEŞİL: < 30 ms ve renk UiTheme.CostFast (" + Inv(shakeMs) + " ms)", shakeMs < MyProject.UI.UiTheme.CostFastMs && MyProject.UI.Editor.CostBadge.ColorOf(shakeMs) == MyProject.UI.UiTheme.CostFast);
            Check("zoomblur (HeavyByDesign) yeşil DEĞİL: sarı ya da kırmızı (" + Inv(zoomMs) + " ms)", zoomMs >= MyProject.UI.UiTheme.CostFastMs && MyProject.UI.Editor.CostBadge.ColorOf(zoomMs) != MyProject.UI.UiTheme.CostFast);
            Check("zoomblur, shake'ten daha ağır", zoomMs > shakeMs);
            // G98 Aşama 2: "≈ N ms" yazısı kalktı; yalnız gerçekten ağır efektte "Ağır efekt" rozeti çıkar (ölçüm yüke göre değiştiği için beklenen, ölçülen değerden bulunur)
            foreach (int i in new[] { 0, 1 })
            {
                double cost = i == 0 ? shakeMs : zoomMs;
                Rectangle b = el.RowBadgeRect(i);
                bool heavy = cost >= MyProject.UI.UiTheme.CostMediumMs;
                Check("satır " + i + " (" + Inv(cost) + " ms): rozet " + (heavy ? "satırın sağında ve sığıyor" : "YOK"),
                    heavy ? b.Width > 20 && b.Right <= el.ListControl.ClientSize.Width && b.Left > el.ListControl.ClientSize.Width / 3 : b.IsEmpty);
            }
            Check("eşik: 99 ms ağır değil, 100 ms ağır; yazı 'Ağır efekt', ipucunda ms ve ne yapılacağı",
                !MyProject.UI.Editor.CostBadge.IsHeavy(99) && MyProject.UI.Editor.CostBadge.IsHeavy(100) && MyProject.UI.Editor.CostBadge.Text == "Ağır efekt"
                && MyProject.UI.Editor.CostBadge.Tooltip(153).Contains("153 ms") && MyProject.UI.Editor.CostBadge.Tooltip(153).Contains("kısa süre kullan"));

            // önbellek: yeniden çizim/yenileme yeni ölçüm başlatmaz
            el.RefreshList();
            Check("önbellek: liste yenilenince yeni ölçüm BAŞLAMADI, değerler aynı", !MyProject.UI.Editor.EffectCost.AnyPending && el.TryGetRowCost(0, out shakeMs));

            // denetçi başlığında rozet
            string fxId = s.Document.EffectsTrack.Items[1].Id;
            el.SelectById(fxId);
            form.Tabs.SelectedIndex = 0;
            Pump(() => form.Inspector.HeaderCostMs >= 0, 3000);
            Check("efekt denetçisi başlığı da aynı kuralla (" + Inv(form.Inspector.HeaderCostMs) + " ms) ve listedekiyle aynı değer", form.Inspector.HeaderBadgeRect.IsEmpty == !MyProject.UI.Editor.CostBadge.IsHeavy(zoomMs) && Math.Abs(form.Inspector.HeaderCostMs - zoomMs) < 1e-9);

            // bilerek-boz
            double nothing;
            Check("bilerek-boz: bilinmeyen efekt koduna rozet verilmez", !MyProject.UI.Editor.EffectCost.TryGet(Effects, "yok_boyle_efekt", out nothing));
            Check("bilerek-boz: eşik renkleri 5 ms yeşil, 50 ms sarı, 150 ms kırmızı; 150 ms 'yeşil' sanılmaz",
                MyProject.UI.Editor.CostBadge.ColorOf(5) == MyProject.UI.UiTheme.CostFast && MyProject.UI.Editor.CostBadge.ColorOf(50) == MyProject.UI.UiTheme.CostMedium
                && MyProject.UI.Editor.CostBadge.ColorOf(150) == MyProject.UI.UiTheme.CostSlow && MyProject.UI.Editor.CostBadge.ColorOf(150) != MyProject.UI.UiTheme.CostFast);
            Check("renkler üç AYRI belirteç (yeşil/sarı/kırmızı)", MyProject.UI.UiTheme.CostFast != MyProject.UI.UiTheme.CostMedium && MyProject.UI.UiTheme.CostMedium != MyProject.UI.UiTheme.CostSlow);

            G64Shot(form, "rozet_param", true);
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 200);
            G64Shot(form, "rozet", true);
        }

        // ---------------------------------------------------------------- C34: otomatik kayıt + kurtarma (yeni kod yok, yalnız doğrulama)

        private static void RunG64Autosave(Media m)
        {
            Section("G64) C34 doğrulama: değişiklik → aralık → otomatik kayıt dosyası → 'çökmüş' kapanış → açılışta kurtarma teklifi");
            if (Directory.Exists(ProjectController.AutosaveDirectory))
                foreach (string f in Directory.GetFiles(ProjectController.AutosaveDirectory, "*.vfxproj")) File.Delete(f);

            var a = NewOffscreenForm(null);
            DialogsOf(a);
            Task open = a.OpenVideoAsync(m.Path);
            Done(open);
            a.Project.AutosaveIntervalMs = 200;
            Execute(a, "addMarker", JObject.Parse("{\"atMs\":777,\"label\":\"cokus\"}"));
            string path = a.Project.AutosavePath;
            Check("değişiklik + aralık geçti → otomatik kayıt dosyası var (" + Path.GetFileName(path) + ")", Pump(() => File.Exists(path), 4000));
            string docJson = a.Session.Document.ToJson();
            Pump(() => false, 400);
            ProjectLoadResult saved = ProjectFile.Load(path);
            Check("dosyadaki belge, editördeki kaydedilmemiş belgeyle aynı", saved.Success && saved.Document.ToJson() == docJson);

            // 'Çökme': editör ne Kaydet'e ne de temiz kapanışa (OnClosing/Dispose) uğramadı; süreç ölmüş gibi pencere ve oturum hiç dokunulmadan kalır.
            // İkinci bir editör açılışta kurtarma teklifini görmeli (ilk editör hâlâ bellekte olsa da: kendi dosyasını teklif etmez, ötekinin dosyasını eder).
            var b = NewOffscreenForm(null);
            DialogsOf(b);
            Check("yeniden açılışta kurtarma teklifi görünür (sormadan açmaz)", Pump(() => b.RecoveryOffer != null, 4000) && b.Session.Document.Media == null);
            Check("teklif edilen dosya otomatik kayıt dosyası", b.RecoveryOffer != null && string.Equals(b.RecoveryOffer.Path, path, StringComparison.OrdinalIgnoreCase));
            Task rec = b.AnswerRecoveryAsync(EditorForm.RecoveryAnswer.Open);
            Done(rec);
            Check("'Aç' → kaydedilmemiş iş geri geldi (işaret 'cokus')", b.Session.Document.Markers.Any(mk => mk.Label == "cokus") && b.Session.DescribeProject() == a.Session.DescribeProject());

            // bilerek-boz: hiç değişiklik yapılmamış editör kurtarma dosyası bırakmaz
            var c = NewOffscreenForm(null);
            DialogsOf(c);
            Pump(() => false, 600);
            Check("bilerek-boz: temiz editör (değişiklik yok) otomatik kayıt dosyası YAZMADI", !File.Exists(c.Project.AutosavePath));

            a.Project.DeleteAutosave();
            a.Close(); b.Close(); c.Close();
            foreach (string f in Directory.GetFiles(ProjectController.AutosaveDirectory, "*.vfxproj")) File.Delete(f);
        }
    }
}
