using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    // G69 · "Çizgi roman" yazısının piksel ölçümü (kontur 8 px, dolgu #FFD400, beyaz hale, eğim, titreme), radialburst bileşiği,
    // gerçek videoda darbe karesi kare şeridi (%TEMP%\G69_png). Altın kareler: golden\g69_*.png.
    internal static partial class Program
    {
        private static void T_G69_Hit()
        {
            Section("G69) 'Çizgi roman' yazısı: ölçüm (1080p)");
            G69_ComicMeasure();
            Section("G69) titreme, eğim, altın kareler");
            G69_ShakeAndGoldens();
            Section("G69) darbe karesi: gerçek video, kare şeridi, hız");
            G69_HitStrip();
        }

        /// <summary>1920×1080 gri tuvalde yazı, "Çizgi roman" hazır stiliyle (ölçek 1; stil ezmeleri verilebilir). 1000 ms: giriş ve titreme bitmiş.</summary>
        private static byte[] G69Plain(string stylePatch, long ms = 1000, string text = "I")
        {
            EditorSession s = G44New(1920, 1080, "#808080");
            string id = G44Text(s, text, 0, 2000, null, "{\"x\":0.5,\"y\":0.5}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"comic\"}");
            if (stylePatch != null) Cmd(s, "setTextStyle", "{\"id\":\"" + id + "\",\"style\":" + stylePatch + "}");
            return G44Render(s, 1920, 1080, ms);
        }

        /// <summary>
        /// Satır kesiti: gri (128) → beyaz hale (255) → siyah kontur (0) → sarı dolgu (yeşil 212) → kontur → hale → gri. Soldan okur;
        /// sınırlar iki düzeyin ortasından geçişte, alt piksel doğrulukla. halo/stroke = yatay genişlik (px); fillX = dolgunun sol sınırı.
        /// </summary>
        private static bool G69Cross(byte[] f, int y, out double halo, out double stroke, out double fillX, out int fillMid)
        {
            const int w = 1920;
            halo = stroke = fillX = -1; fillMid = -1;
            Func<int, double> v = x => f[(y * w + x) * 4 + 1];
            Func<int, double, double> cross = (x, level) => (x - 1) + (level - v(x - 1)) / (v(x) - v(x - 1));
            int xx = 1;
            while (xx < w - 1 && v(xx) <= 191.5) xx++;                 // gri → beyaz
            if (xx >= w - 1) return false;
            double haloStart = cross(xx, 191.5);
            while (xx < w - 1 && v(xx) >= 127.5) xx++;                 // beyaz → siyah
            if (xx >= w - 1) return false;
            double strokeStart = cross(xx, 127.5);
            while (xx < w - 1 && v(xx) < 106) xx++;                    // siyah → sarı
            if (xx >= w - 1) return false;
            fillX = cross(xx, 106);
            int end = xx;
            while (end < w - 1 && v(end) >= 106) end++;
            fillMid = (xx + end) / 2;
            halo = strokeStart - haloStart;
            stroke = fillX - strokeStart;
            return true;
        }

        private static void G69_ComicMeasure()
        {
            byte[] f = G69Plain(null);
            G44SavePng(Path.Combine(_dir, "g69_comic_I.png"), f, 1920, 1080);
            double halo, stroke, fillX; int mid;
            bool ok = G69Cross(f, 540, out halo, out stroke, out fillX, out mid);
            // −8° eğik dikey gövdeyi yatay kesmek genişliği 1/cos8° = %1 büyütür: kontura dik genişlik
            double cos = Math.Cos(8 * Math.PI / 180);
            Check("G69 kesit okundu (hale → kontur → dolgu)", ok);
            if (!ok) return;
            Check("G69 siyah kontur 1080p'de 8 px ±1 (ölçülen " + Inv(stroke * cos) + ")", Math.Abs(stroke * cos - 8) <= 1);
            Check("G69 dışta beyaz hale 7 px ±1 (ölçülen " + Inv(halo * cos) + ")", Math.Abs(halo * cos - 7) <= 1);
            int i = (540 * 1920 + mid) * 4;
            Check("G69 dolgu rengi #FFD400 ±3 (ölçülen R" + f[i + 2] + " G" + f[i + 1] + " B" + f[i] + ")", Math.Abs(f[i + 2] - 0xFF) <= 3 && Math.Abs(f[i + 1] - 0xD4) <= 3 && Math.Abs(f[i] - 0) <= 3);

            byte[] thick = G69Plain("{\"stroke\":{\"widthPx\":14}}");
            bool ok2 = G69Cross(thick, 540, out halo, out stroke, out fillX, out mid);
            Check("bilerek-boz: 14 px konturlu stil '8 px ±1' denetiminden geçemez (ölçülen " + Inv(stroke * cos) + ")", ok2 && Math.Abs(stroke * cos - 8) > 1);
            byte[] noHalo = G69Plain("{\"halo\":null}");
            Check("bilerek-boz: halesiz stilde beyaz piksel yok (gri → doğrudan siyah)", !Enumerable.Range(0, 1920).Any(x => noHalo[(540 * 1920 + x) * 4 + 1] > 220));

            // eğim: dolgunun sol kenarı yukarıda sağa doğru kayar (saat yönünün tersi = −8°)
            double h1, s1, top, bottom; int m1;
            G69Cross(f, 500, out h1, out s1, out top, out m1);
            G69Cross(f, 580, out h1, out s1, out bottom, out m1);
            double slope = (bottom - top) / 80.0, angle = Math.Atan(slope) * 180 / Math.PI;
            // −8° (saat yönünün tersi): harfin tepesi sola yatar → alt satırda kenar daha SAĞDA
            Check("G69 yazı −8° eğik (kenar eğimi " + Inv(angle) + "°, 8 ±1)", Math.Abs(angle - 8) <= 1);
            byte[] flat = G69Plain("{\"tiltDeg\":0}");
            G69Cross(flat, 500, out h1, out s1, out top, out m1);
            G69Cross(flat, 580, out h1, out s1, out bottom, out m1);
            Check("bilerek-boz: eğimsiz stilde kenar dik (fark ≤ 0,5 px)", Math.Abs(bottom - top) <= 0.5);
        }

        private static void G69_ShakeAndGoldens()
        {
            // giriş 220 ms; 30 fps karelerinde 233 ms ve 267 ms titreme kareleri, 300 ms'den sonra yerinde
            byte[] settled = G69Plain(null, 600), s1 = G69Plain(null, 233), s2 = G69Plain(null, 267), after = G69Plain(null, 300), again = G69Plain(null, 233);
            Check("G69 titreme: 233 ms ve 267 ms kareleri yerine oturmuş kareden ve birbirinden farklı", !Same(s1, settled) && !Same(s2, settled) && !Same(s1, s2));
            Check("G69 titreme belirlenimli (aynı an bayt bayt aynı)", Same(s1, again));
            Check("G69 300 ms'de yazı yerinde (600 ms ile aynı)", Same(after, settled));
            byte[] pop233 = G69Plain("{\"in\":{\"kind\":\"pop\",\"ms\":220}}", 233);
            Check("bilerek-boz: 'pop' girişinde 233 ms karesi yerinde (titreme yok)", Same(pop233, G69Plain("{\"in\":{\"kind\":\"pop\",\"ms\":220}}", 600)));

            EditorSession s = G44New(960, 540, "#24406A");
            string id = G44Text(s, "pow!", 0, 2000, null, "{\"x\":0.5,\"y\":0.5}");
            Cmd(s, "applyTextStyle", "{\"id\":\"" + id + "\",\"style\":\"comic\"}");
            G44Golden("g69_comic", G44Render(s, 960, 540, 600), 960, 540);

            EditorSession b = G44New(960, 540, "#24406A");
            Cmd(b, "addEffect", "{\"effect\":\"radialburst\",\"startMs\":0,\"seed\":1234,\"envelope\":{\"attackMs\":0,\"holdMs\":1000,\"decayMs\":0}}");
            byte[] burst = G44Render(b, 960, 540, 500);
            G44Golden("g69_radialburst", burst, 960, 540);
            Cmd(b, "setParam", "{\"id\":\"fx_1\",\"name\":\"mode\",\"value\":\"Halftone\"}");
            byte[] dots = G44Render(b, 960, 540, 500);
            G44Golden("g69_radialburst_nokta", dots, 960, 540);
            Check("bilerek-boz: halftone karesi çizgi karesiyle aynı olamaz", !Same(burst, dots));
        }

        private static void G69_HitStrip()
        {
            Media m = MakeMedia("g69_vurus", "testsrc2=size=1280x720:rate=30:duration=4", false);
            var s = new EditorSession(MakeDoc(m), Effects, null, 7);
            string clipId = s.Document.Tracks.SelectMany(t => t.Clips).Select(c => c.Id).FirstOrDefault();
            if (clipId == null)
            {
                // setMedia'lı belgede video klibi yoksa havuza ekleyip zaman çizgisine koy
                string md = s.Execute("addMedia", new JObject { ["path"] = m.Path, ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height }).CreatedIds[0];
                clipId = s.Execute("addClip", new JObject { ["media"] = md, ["startMs"] = 0 }).CreatedIds[0];
            }
            CommandResult r = s.Execute("hitFrame", new JObject { ["atMs"] = 1500 });
            Check("G69 gerçek videoda hitFrame Ok", r.Ok, r.Ok ? null : r.Errors[0].ToString());
            if (!r.Ok) return;
            string dir = Path.Combine(Path.GetTempPath(), "G69_png");
            Directory.CreateDirectory(dir);
            long[] at = { 1467, 1500, 1533, 1567, 1600, 1667, 1733, 1767, 1800, 1867, 1900, 2000 };
            string sheet = Path.Combine(dir, "g69_darbe_serit.png");
            ContactSheetResult cs = RenderService.RenderContactSheet(s.Snapshot(), Effects, at, sheet, 4, 270);
            Check("G69 kare şeridi yazıldı (" + sheet + ")", cs.Errors.Count == 0 && File.Exists(sheet), string.Join("; ", cs.Errors));

            const int w = 1280, h = 720;
            using (var comp = new Compositor(Effects))
            {
                RenderPrepareResult p = comp.Prepare(s.Snapshot(), w, h);
                Check("G69 darbe karesi belgesi hazırlanıyor", p.Errors.Count == 0, string.Join("; ", p.Errors));
                var a = new byte[w * h * 4];
                var b = new byte[w * h * 4];
                comp.RenderFrame(a, 52);
                comp.RenderFrame(b, 52);
                Check("G69 darbe karesi belirlenimli (aynı kare iki kez bayt bayt aynı)", Same(a, b));
                comp.RenderFrame(b, 40);
                Check("G69 darbe anındaki kare darbe öncesinden belirgin farklı (ortalama " + Inv(Mad(a, b)) + " > 8)", Mad(a, b) > 8);
            }
            using (var comp = new Compositor(Effects))
            {
                comp.Prepare(s.Snapshot(), 1920, 1080);
                var buf = new byte[1920 * 1080 * 4];
                for (int i = 0; i < 3; i++) comp.RenderFrame(buf, 50);
                double best = double.MaxValue;
                for (int rep = 0; rep < 4; rep++)
                {
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 6; i++) comp.RenderFrame(buf, 47 + i);
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 6);
                }
                // 4 efekt + yazı üst üste: tek efekt kapısı (100 ms) buraya uygulanmaz; yalnız ölçülür
                Console.WriteLine("   BİLGİ: darbe karesi bileşiği (posterize + zoompunch + radialburst + flash + yazı) 1080p CPU " + Inv(best) + " ms/kare (paralel yükte olabilir)");
                Check("G69 darbe karesi bileşiği ölçüldü (strict değil; ≤ 250 ms kaba kapı)", best <= 250, Inv(best) + " ms");
            }
        }
    }
}
