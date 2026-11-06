using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    // G43 ek kontroller: rozet, soluk iz, yakınlaştırma, Esc, elmas ipucu, v1 görünümü, arka plan yükleme.
    internal static partial class Program
    {
        private static double DarkFraction(TimelineView tl, Rectangle region)
        {
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                int dark = 0, n = 0;
                for (int y = region.Top; y < region.Bottom; y++)
                    for (int x = region.Left; x < region.Right; x++)
                    {
                        Color c = bmp.GetPixel(x, y);
                        if (0.299 * c.R + 0.587 * c.G + 0.114 * c.B < 90) dark++;
                        n++;
                    }
                return dark / (double)Math.Max(1, n);
            }
        }

        private static double MeanLumaOf(TimelineView tl, Rectangle region)
        {
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                double sum = 0;
                int n = 0;
                for (int y = region.Top; y < region.Bottom; y += 2)
                    for (int x = region.Left; x < region.Right; x += 2)
                    {
                        Color c = bmp.GetPixel(x, y);
                        sum += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                        n++;
                    }
                return sum / Math.Max(1, n);
            }
        }

        private static string Fx2(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        private static void G43Extras(G43Project p, Media landscape)
        {
            Section("G43/10) Rozet, soluk iz, yakınlaştırma, Esc, ipucu, v1 görünümü, arka plan yükleme");
            TimelineView tl = p.Tl;
            G43Reset(p);

            // hız rozeti: "2×" köşede koyu hap → bölgenin koyu piksel oranı artar
            Rectangle r = tl.GetItemBounds("cl_2");
            double plain = DarkFraction(tl, new Rectangle(r.Right - 38, r.Top + 1, 34, 16));
            Must43(p.S.Execute("setClip", new JObject { ["id"] = "cl_2", ["speed"] = 2.0 }), "speed");
            Pump(() => false, 80);
            r = tl.GetItemBounds("cl_2");
            double badged = DarkFraction(tl, new Rectangle(r.Right - 38, r.Top + 1, 34, 16));
            Check("hız ≠ 1: köşede '2×' rozeti çiziliyor (koyu piksel oranı " + Fx2(plain) + " → " + Fx2(badged) + ")", badged > plain + 0.2);
            G43Reset(p);

            // sessiz iz soluk çizilir
            Rectangle a = tl.GetItemBounds("cl_4");
            Rectangle zone = new Rectangle(a.X + 30, a.Y + 4, 100, a.Height - 8);
            double lumaOn = MeanLumaOf(tl, zone);
            Must43(p.S.Execute("setTrack", new JObject { ["id"] = p.TrackAudio, ["muted"] = true }), "mute");
            Pump(() => false, 80);
            double lumaOff = MeanLumaOf(tl, zone);
            Check("sessiz iz soluk çiziliyor (ortalama parlaklık " + lumaOn.ToString("0.0", CultureInfo.InvariantCulture) + " → " + lumaOff.ToString("0.0", CultureInfo.InvariantCulture) + ")", Math.Abs(lumaOn - lumaOff) > 6);
            G43Reset(p);

            // yakınlaştırma: + / − tuşları, Sığdır
            tl.PixelsPerSecond = 100;
            TlKey(tl, Keys.Oemplus);
            Check("'+' tuşu yakınlaştırır (×1.25 → " + tl.PixelsPerSecond.ToString("0.##", CultureInfo.InvariantCulture) + ")", Math.Abs(tl.PixelsPerSecond - 125) < 0.01);
            TlKey(tl, Keys.OemMinus);
            Check("'−' tuşu uzaklaştırır (×0.8 → " + tl.PixelsPerSecond.ToString("0.##", CultureInfo.InvariantCulture) + ")", Math.Abs(tl.PixelsPerSecond - 100) < 0.01);
            tl.PixelsPerSecond = 500;
            tl.ScrollMs = 1500;
            p.Form.FitButton.PerformClick();
            Application.DoEvents();
            long end = Timeline.ProjectDurationMs(p.S.Document);
            Check("Sığdır: tüm proje (" + end + " ms) görünür alana sığdı: bitiş x " + tl.XAtMs(end) + " ≤ " + tl.ClientSize.Width + ", başa kaydırıldı (" + tl.ScrollMs + ")",
                tl.ScrollMs == 0 && tl.XAtMs(end) <= tl.ClientSize.Width && tl.XAtMs(end) > tl.ClientSize.Width / 2);
            tl.PixelsPerSecond = 100;
            tl.ScrollMs = 0;

            // Ctrl+A hepsini seçer
            TlKey(tl, Keys.A, true);
            Check("Ctrl+A: bütün öğeler seçildi (" + tl.SelectedIds.Count + " = 7)", tl.SelectedIds.Count == 7);
            tl.SelectById(null);

            // Esc sürüklemeyi iptal eder
            string before = p.S.Document.ToJson();
            r = tl.GetItemBounds("cl_4");
            TlDown(tl, r.X + 40, r.Y + r.Height / 2);
            TlMove(tl, r.X + 100, r.Y + r.Height / 2);
            TlKey(tl, Keys.Escape);
            TlUp(tl, r.X + 100, r.Y + r.Height / 2);
            Application.DoEvents();
            Check("Esc sürüklemeyi iptal etti (belge aynı)", p.S.Document.ToJson() == before);

            // elmas ipucu: yol adları + değer + eğri
            string tip = tl.DescribeKeyframe("cl_2", 600);
            Check("elmas ipucu yol adlarını, değeri ve eğriyi söyler ('" + tip.Replace("\n", " | ") + "')",
                tip.Contains("transform.x") && tip.Contains("0.7") && tip.Contains("smooth") && tip.Contains("transform.scale") && tip.Contains("1.2"));

            // v1'den yükseltilmiş eski tek videolu proje: eski görünüm (efekt satırı + video + ses bölümü)
            string v1 = "{\"schemaVersion\":1,\"fps\":\"30/1\",\"media\":{\"path\":" + Newtonsoft.Json.JsonConvert.ToString(landscape.Path) + ",\"durationMs\":" + landscape.DurationMs
                + ",\"width\":" + landscape.Width + ",\"height\":" + landscape.Height + "},"
                + "\"tracks\":[{\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[{\"id\":\"fx_1\",\"effect\":\"shake\",\"label\":null,\"startMs\":100,\"seed\":5,\"intensity\":1,\"mix\":1,\"params\":{},"
                + "\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"exp\"},\"sourcePackId\":null}]}],\"markers\":[],\"idCounters\":{\"fx\":1,\"mk\":0}}";
            ProjectLoadResult old = ProjectDocument.Parse(v1);
            Check("hazırlık: v1 belgesi şema 2'ye yükseltilerek açıldı", old.Success && old.Document.SchemaVersion == 2);
            p.S.ReplaceDocument(old.Document, "g43-v1");
            Pump(() => !tl.StripsLoading, 20000);
            Pump(() => false, 100);
            Rectangle fx = tl.GetItemBounds("fx_1");
            Rectangle vt = tl.VideoTrackBounds, at = tl.AudioTrackBounds;
            Check("v1 projesi: efekt satırı üstte, hemen altında küçük resim şeridi + ses bölümü (eski düzen; " + tl.RowCount + " satır)",
                tl.RowCount == 2 && tl.LaneCount == 1 && vt.Top >= fx.Bottom && at.Top == vt.Bottom);
            Check("v1 projesi: küçük resimler (" + tl.ThumbnailCount + ") ve dalga formu (" + tl.WaveformBucketCount + " kova) yüklendi", tl.ThumbnailCount > 0 && tl.WaveformBucketCount > 0);
            Rectangle clip1 = tl.GetItemBounds("cl_1");
            Check("v1 projesi: video klibi 0'dan medya süresine tek parça (x " + clip1.X + " = " + tl.XAtMs(0) + ")",
                clip1.X == tl.XAtMs(0) && Math.Abs(clip1.Width - (int)Math.Round(landscape.DurationMs * tl.PixelsPerSecond / 1000.0)) <= 1);
            G43Reset(p);

            // arka plan: yeni (önbelleksiz) bir video eklenirken UI donmaz, şerit arkada yüklenir
            string slow = Path.Combine(_dir, "g43_yeni.mp4");
            if (!File.Exists(slow))
                Ffmpeg("-f lavfi -i \"testsrc2=size=640x360:rate=30:duration=6\" -f lavfi -i \"sine=frequency=330:duration=6\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"" + slow + "\"");
            int next = p.S.Document.IdCounters["md"] + 1;
            var sw = Stopwatch.StartNew();
            Must43(p.S.Execute("addMedia", new JObject { ["path"] = slow, ["durationMs"] = 6000, ["width"] = 640, ["height"] = 360, ["hasAudio"] = true }), "yeni medya");
            Must43(p.S.Execute("addClip", new JObject { ["media"] = "md_" + next, ["startMs"] = 8000 }), "yeni klip");
            long blocked = sw.ElapsedMilliseconds;
            bool loadingNow = tl.StripsLoading;
            tl.Refresh();   // yüklenirken çizim hatasız
            Check("yeni video eklenirken UI " + blocked + " ms'de döndü (< 50) ve şeritler ARKA PLANDA yükleniyor", blocked < 50 && loadingNow);
            Check("şerit yüklemesi bitti (küçük resim + dalga formu)", Pump(() => !tl.StripsLoading, 30000));
            G43Reset(p);
        }
    }
}
