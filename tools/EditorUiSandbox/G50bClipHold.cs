using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>G50-b: (1) zarf çizgisi yuvarlak çubuktan taşmaz; (3) tutma eğrisi arayüzü (Tutma sonu + Tutma eğrisi).</summary>
    internal static partial class Program
    {
        private static void RunG50bTests(Media m)
        {
            string part = Environment.GetEnvironmentVariable("G50B_PART");   // hızlı yineleme: clip | hold | wheel (check.ps1 kurmaz)
            if (part == null || part == "clip") RunG50bClipTests(m);
            if (part == null || part == "hold") RunG50bHoldUiTests(m);
            if (part == null || part == "wheel") RunG50bWheelTests(m);
        }

        // ---------------------------------------------------------------- (1) Zarf çizgisi yuvarlak çubuktan taşmaz

        /// <summary>Çubuğun yuvarlak köşelerinin DIŞINDA kalan piksellerden şerit renginden farklı olanların sayısı.</summary>
        private static int CornerLeak(Bitmap bmp, Rectangle bar, float radius, Color lane, out int sampled)
        {
            int leak = 0;
            sampled = 0;
            int R = (int)Math.Ceiling(radius);
            for (int corner = 0; corner < 4; corner++)
            {
                bool right = corner % 2 == 1, bottom = corner >= 2;
                float cx = right ? bar.Right - radius : bar.Left + radius;
                float cy = bottom ? bar.Bottom - radius : bar.Top + radius;
                for (int dy = 0; dy < R; dy++)
                    for (int dx = 0; dx < R; dx++)
                    {
                        int x = right ? bar.Right - 1 - dx : bar.Left + dx;
                        int y = bottom ? bar.Bottom - 1 - dy : bar.Top + dy;
                        double dist = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
                        if (dist < radius + 0.75) continue;   // yay kenarının yumuşatma payı (merkezi yayın dışında kalan piksel)
                        sampled++;
                        Color c = bmp.GetPixel(x, y);
                        if (Math.Abs(c.R - lane.R) > 6 || Math.Abs(c.G - lane.G) > 6 || Math.Abs(c.B - lane.B) > 6) leak++;
                    }
            }
            return leak;
        }

        private static void RunG50bClipTests(Media m)
        {
            Section("G50-b/1) Zaman çizgisi: zarf çizgisi yuvarlak çubuk gövdesine kırpılır (köşeden taşmaz)");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            var form = NewOffscreenForm(new FakeLibrary());
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            // Görünür iki şerit (üçüncüsü video şeridinin altında kalır): üç eğri çifti sırayla denenir
            string[][] cases =
            {
                new[] { "outElastic", "exp" },
                new[] { "inBack", "outBack" },
                new[] { "exp", "exp" }
            };
            for (int i = 0; i < 2; i++)
                Execute(form, "addEffect", new JObject
                {
                    ["effect"] = "flash", ["startMs"] = 500,
                    ["envelope"] = new JObject { ["attackMs"] = 300, ["holdMs"] = 100, ["decayMs"] = 400, ["curve"] = cases[i][1], ["attackCurve"] = cases[i][0] }
                });
            form.Timeline.PixelsPerSecond = 100;
            form.Timeline.ScrollMs = 0;
            form.Tabs.SelectedIndex = 0;
            Application.DoEvents();
            Pump(() => false, 200);

            TimelineView tl = form.Timeline;
            for (int i = 0; i < cases.Length; i++)
            {
                int lane = i < 2 ? i + 1 : 2;   // üçüncü durum fx_2'nin eğrilerini değiştirerek denenir
                if (i == 2)
                {
                    Execute(form, "setItem", new JObject { ["id"] = "fx_2", ["envelope"] = new JObject { ["attackCurve"] = cases[2][0], ["curve"] = cases[2][1] } });
                    Application.DoEvents();
                    Pump(() => false, 150);
                }
                using (var bmp = new Bitmap(tl.Width, tl.Height))
                {
                    tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                    Rectangle r = tl.GetItemBounds("fx_" + lane);
                    Color laneColor = bmp.GetPixel(Math.Max(0, r.Left - 6), r.Top + 2);   // çubuğun hemen solundaki şerit rengi
                    int sampled;
                    int leak = CornerLeak(bmp, r, UiTheme.RadiusSmall, laneColor, out sampled);
                    Check("çubuk " + lane + " (yükseliş " + cases[i][0] + ", sönüm " + cases[i][1] + "): yuvarlak köşe dışındaki " + sampled + " pikselin hepsi şerit rengi (taşan " + leak + ")",
                        sampled > 0 && leak == 0);
                }
            }

            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                // bilerek-boz: AYNI çizgiyi kırpmadan çizen sürüm (G50-b öncesi) köşe kontrolünden DÜŞMELİ
                Rectangle br = tl.GetItemBounds("fx_1");
                using (var bad = new Bitmap(tl.Width, tl.Height))
                using (Graphics g = Graphics.FromImage(bad))
                {
                    Color laneColor = bmp.GetPixel(Math.Max(0, br.Left - 6), br.Top + 2);
                    g.Clear(laneColor);
                    RoundRect.Smooth(g);
                    RoundRect.Fill(g, br, UiTheme.RadiusSmall, Color.SteelBlue);
                    var spec = new EnvelopeSpec { AttackMs = 300, HoldMs = 100, DecayMs = 400, Curve = "exp", AttackCurve = "outElastic" };
                    var pts = new List<PointF>();
                    double curveH = br.Height * 0.7;
                    for (int x = br.Left; x <= br.Right; x += 2)
                        pts.Add(new PointF(x, (float)(br.Bottom - 2 - spec.Evaluate(Math.Min((x - br.Left) * 10.0, spec.TotalMs - 0.001)) * curveH)));
                    using (var pen = new Pen(Color.White)) g.DrawLines(pen, pts.ToArray());   // KIRPMA YOK
                    int sampledBad;
                    int leakBad = CornerLeak(bad, br, UiTheme.RadiusSmall, laneColor, out sampledBad);
                    Check("bilerek-boz: kırpmadan çizilen zarf çizgisi köşe kontrolünden DÜŞTÜ (taşan " + leakBad + " piksel)", leakBad > 0);
                }
            }

            // seçim çerçevesi çizginin ÜSTÜNDE: seçili çubuğun alt kenarında, çizginin tabanda olduğu yerde piksel çerçeve rengi (Accent) olmalı
            form.EffectList.SelectById("fx_2");
            Application.DoEvents();
            Pump(() => false, 150);
            using (var bmp = new Bitmap(tl.Width, tl.Height))
            {
                tl.DrawToBitmap(bmp, new Rectangle(0, 0, tl.Width, tl.Height));
                Rectangle r = tl.GetItemBounds("fx_2");
                string pngDir = Path.Combine(Path.GetTempPath(), "EditorUiSandbox");
                bmp.Save(Path.Combine(pngDir, "screen_g50b_timeline_" + UiTheme.Current + ".png"));
                if (Environment.GetEnvironmentVariable("G50B_DEBUG") == "1")
                {
                    Console.WriteLine("   [hata ayıklama] Accent=" + UiTheme.Accent + " çubuk=" + r + " TimelineBarText=" + UiTheme.TimelineBarText);
                    for (int dx = 4; dx <= 40; dx += 6)
                        Console.WriteLine("   [hata ayıklama] x=Right-" + dx + ": " + bmp.GetPixel(r.Right - dx, r.Bottom - 1) + " | " + bmp.GetPixel(r.Right - dx, r.Bottom - 2) + " | " + bmp.GetPixel(r.Right - dx, r.Bottom - 3));
                }
                Color px = bmp.GetPixel(r.Right - 8, r.Bottom - 2);   // sönüm sonu: çizgi tabanda (r.Bottom-2); çerçeve çizginin üstünde durmalı
                Color acc = UiTheme.Accent;
                Check("seçili çubuk: çerçeve çizginin ÜSTÜNDE (alt kenar pikseli Accent'e yakın: " + px.R + "," + px.G + "," + px.B + ")",
                    Math.Abs(px.R - acc.R) < 40 && Math.Abs(px.G - acc.G) < 40 && Math.Abs(px.B - acc.B) < 40);
            }

            form.Close();
            Application.DoEvents();
        }

        // ---------------------------------------------------------------- (3) Tutma eğrisi arayüzü

        private static void RunG50bHoldUiTests(Media m)
        {
            Section("G50-b/3) Inspector: 'Tutma sonu' + 'Tutma eğrisi' (yalnız seviye ≠ 1 iken etkin); komut ve geri alma");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            var form = NewOffscreenForm(new FakeLibrary());
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Execute(form, "addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 500, ["envelope"] = new JObject { ["attackMs"] = 100, ["holdMs"] = 600, ["decayMs"] = 300, ["curve"] = "exp" } });
            form.Tabs.SelectedIndex = 0;
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            Pump(() => false, 200);
            var panel = form.Inspector.ParamPanel;

            Check("'Tutma sonu' kaydırıcısı var, varsayılan 1, aralık 0–1,25", panel.HoldEndBox != null && panel.HoldEndBox.Value == 1.0 && panel.HoldEndBox.Minimum == 0 && panel.HoldEndBox.Maximum == 1.25);
            Check("'Tutma eğrisi' düğmesi seviye 1 iken PASİF", !panel.HoldCurveButton.Enabled);
            JObject env0 = (JObject)panel.GetValues()["envelope"];
            Check("paneldeki değer JSON'unda holdEndLevel / holdCurve YOK (varsayılan)", env0["holdEndLevel"] == null && env0["holdCurve"] == null);

            panel.HoldEndBox.Value = 0.5;
            Application.DoEvents();
            Pump(() => Item(form, "fx_1").Envelope.HoldEndLevel == 0.5, 1500);
            EnvelopeData e1 = Item(form, "fx_1").Envelope;
            Check("seviye 0,5 yapıldı → belgede holdEndLevel 0,5", e1.HoldEndLevel == 0.5);
            Check("'Tutma eğrisi' düğmesi artık ETKİN", panel.HoldCurveButton.Enabled);
            Check("grafik tutma sonu seviyesini biliyor (0,5): tutma tutamağı yükseliş tutamağından aşağıda",
                panel.Graph.HoldEndLevel == 0.5 && panel.Graph.HandleCenter(1).Y > panel.Graph.HandleCenter(0).Y);

            EasingPopup pop = panel.OpenHoldCurveGallery();
            Pump(() => false, 100);
            pop.Gallery.ChooseIndex(pop.Gallery.IndexOf("outQuad"));
            Application.DoEvents();
            Pump(() => Item(form, "fx_1").Envelope.HoldCurve == "outQuad", 1500);
            Check("galeriden outQuad seçildi → belgede holdCurve outQuad", Item(form, "fx_1").Envelope.HoldCurve == "outQuad");
            string docJson = form.Session.Snapshot().ToJson();
            Check("belge JSON'unda holdEndLevel 0,5 + holdCurve outQuad yazıldı", docJson.Contains("\"holdEndLevel\": 0.5") && docJson.Contains("\"holdCurve\": \"outQuad\""));

            // zaman çizgisi tutma sürüklemesi yeni alanları KAYBETMEZ
            EnvelopeData orig = Item(form, "fx_1").Envelope.Clone();
            JObject dragJson = TimelineView.EnvelopeJson(orig, orig.HoldMs + 40);
            Check("TimelineView.EnvelopeJson holdEndLevel + holdCurve taşır", (double)dragJson["holdEndLevel"] == 0.5 && (string)dragJson["holdCurve"] == "outQuad" && (int)dragJson["holdMs"] == orig.HoldMs + 40);
            Check("bilerek-boz: eski 4 alanlı EnvelopeJson holdEndLevel'i kaybeder (kontrolden DÜŞTÜ)", OldFourFieldEnvelopeJson(orig.AttackMs, orig.HoldMs + 40, orig.DecayMs, orig.Curve)["holdEndLevel"] == null);

            // Varsayılanlara dön: yeni alanlar da sıfırlanır
            form.Inspector.DefaultsButton.PerformClick();
            Application.DoEvents();
            EnvelopeData reset = Item(form, "fx_1").Envelope;
            Check("Varsayılanlara dön → holdEndLevel 1, holdCurve linear, düğme yeniden pasif",
                reset.HoldEndLevel == 1.0 && reset.HoldCurve == "linear" && !panel.HoldCurveButton.Enabled && panel.HoldEndBox.Value == 1.0);
            Check("bilerek-boz: varsayılan zarflı belge JSON'unda holdEndLevel YOK", !form.Session.Snapshot().ToJson().Contains("holdEndLevel"));

            form.Close();
            Application.DoEvents();
        }
    }
}
