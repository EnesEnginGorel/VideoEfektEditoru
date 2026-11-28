using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G69 radyal patlama (radialburst): biçim, gözle ölçüm (dilim ortası parlak / arası koyu), tohum, Güç 0–2, biçimler, dönme, saydamlık,
    /// çözünürlük, 1080p hız ve temas sayfası (%TEMP%\G69_png). Her grupta "bilerek-boz:".
    /// </summary>
    internal static partial class Program
    {
        private const int BurstN = 24;

        private static void StepG69All()
        {
            G69Format();
            G69Geometry();
            G69Intensity();
            G69Modes();
            G69Speed();
            G69Sheet();
        }

        // ---------------------------------------------------------------- yardımcılar

        /// <summary>radialburst'ü verilen anda çizer. t = 0,15 sn: zarfın tutma kısmı (uEnv = 1).</summary>
        private static byte[] G69Render(byte[] input, int w, int h, string paramsJson = null, double t = 0.15, int seed = GoldenSeed, float intensity = 1f)
        {
            var output = new byte[input.Length];
            using (var fx = CompileOrThrow("radialburst"))
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(Instance(fx, "radialburst", 0.0, seed, paramsJson == null ? null : "{\"params\":{" + paramsJson + "}}", intensity, 1f));
                chain.Render(input, output, w, h, t);
            }
            return output;
        }

        /// <summary>Merkezden "turn" turu (0 = sağ, artı = saat yönü) yönünde, rn × yarım köşegen uzaklıktaki pikselin parlaklığı.</summary>
        private static double G69LumaAt(byte[] f, int w, int h, double turn, double rn)
        {
            double r = rn * 0.5 * Math.Sqrt((double)w * w + (double)h * h);
            int x = (int)Math.Floor(w / 2.0 + r * Math.Cos(turn * 2 * Math.PI));
            int y = (int)Math.Floor(h / 2.0 + r * Math.Sin(turn * 2 * Math.PI));
            return G51Luma(f, w, x, y);
        }

        /// <summary>Her dilim ortasında rn yarıçapındaki en KÜÇÜK parlaklık.</summary>
        private static double G69MinCenter(byte[] f, int w, int h, double rn)
        {
            double min = 255;
            for (int k = 0; k < BurstN; k++) min = Math.Min(min, G69LumaAt(f, w, h, (k + 0.5) / BurstN, rn));
            return min;
        }

        /// <summary>Dilim sınırlarında (iki ışının arasında) rn yarıçapındaki en BÜYÜK parlaklık.</summary>
        private static double G69MaxGap(byte[] f, int w, int h, double rn)
        {
            double max = 0;
            for (int k = 0; k < BurstN; k++) max = Math.Max(max, G69LumaAt(f, w, h, (double)k / BurstN, rn));
            return max;
        }

        /// <summary>Her dilimin ışın ucu: dilim ortasında parlaklığı ≥ 100 olan en uzak yarıçap (yarım köşegen oranı).</summary>
        private static double[] G69Tips(byte[] f, int w, int h)
        {
            var tips = new double[BurstN];
            for (int k = 0; k < BurstN; k++)
                for (double rn = 0.30; rn <= 0.700; rn += 0.002)
                    if (G69LumaAt(f, w, h, (k + 0.5) / BurstN, rn) >= 100) tips[k] = rn;
            return tips;
        }

        private static double G69Coverage(byte[] f)
        {
            long lit = 0;
            for (int i = 0; i < f.Length; i += 4) if (f[i + 1] > 100) lit++;
            return (double)lit / (f.Length / 4);
        }

        // ---------------------------------------------------------------- 1. biçim

        private static void G69Format()
        {
            Console.WriteLine("  -- G69 biçim");
            var all = BuiltInEffects.LoadAll();
            Check("G69: radialburst katalogda", all.Any(e => e.Code == "radialburst"));
            var d = Descriptor("radialburst");
            Check("G69: ad 'Radyal Patlama', kategori Darbe, blend normal", d.Meta.Name == "Radyal Patlama" && d.Meta.Category == "Darbe" && d.Meta.Blend == "normal", d.Meta.Name + "/" + d.Meta.Category + "/" + d.Meta.Blend);
            string[] names = { "mode", "count", "inner", "thickness", "spin", "cx", "cy", "dotSize", "color" };
            Check("G69: 9 parametre (biçim, dilim, iç boşluk, kalınlık, renk, dönme, merkez, nokta aralığı)", d.Params.Select(p => p.Name).SequenceEqual(names), string.Join(",", d.Params.Select(p => p.Name)));
            Check("G69: her parametrede @desc", d.Params.All(p => !string.IsNullOrWhiteSpace(p.Description)));
            var mode = d.Params.First(p => p.Name == "mode");
            Check("G69: Biçim seçenekleri Çizgi · Dolu dilim · Halftone, varsayılan Çizgi", mode.Choices != null && string.Join("|", mode.Choices) == "Çizgi|Dolu dilim|Halftone" && mode.Default == 0);
            var count = d.Params.First(p => p.Name == "count");
            Check("G69: Dilim sayısı tamsayı 8..64, varsayılan 24", count.IsInt && count.Min == 8 && count.Max == 64 && count.Default == 24);
            Check("G69: merkez tutamağı (cx, cy) ve ≥ 3 hazır stil", d.Handles.Any(h => h.Kind == "point" && h.X == "cx" && h.Y == "cy") && d.Styles.Count >= 3, d.Styles.Count + "");
            Check("G69: dotSize @unit px, renk varsayılanı beyaz", d.Params.First(p => p.Name == "dotSize").Unit == "px" && d.Params.First(p => p.Name == "color").DefaultColor == "#FFFFFF");
            var r = EffectCompiler.Compile(Resource("radialburst"));
            Check("G69: derlenir (2 geçiş: yarı boyutta ışın haritası + boyama)", r.Success && d.IsMultiPass && d.Passes.Count == 2, string.Join(" | ", r.Errors));
            if (r.Success) r.Effect.Dispose();
            Check("bilerek-boz: yanlış parametre adı 'dilim' tanımda yok", !d.Params.Any(p => p.Name == "dilim"));
        }

        // ---------------------------------------------------------------- 2. gözle ölçüm: dilimler, tohum, zarf

        private static void G69Geometry()
        {
            Console.WriteLine("  -- G69 geometri (N = 24, Çizgi, merkez 0,5; 0,5)");
            const int s = 1080;                                  // kare tuval: 0,6 × yarım köşegen her yönde karenin içinde
            byte[] black = G51Flat(s, s, 0, 0, 0);
            byte[] o = G69Render(black, s, s);
            G51Dump("g69_line_1080", o, s, s);
            double min60 = G69MinCenter(o, s, s, 0.60), min66 = G69MinCenter(o, s, s, 0.66), gap60 = G69MaxGap(o, s, s, 0.60), gap66 = G69MaxGap(o, s, s, 0.66);
            Check("G69: 0,6 ve 0,66 yarıçapta 24 dilim ortasının HEPSİ parlak (en koyusu " + F(Math.Min(min60, min66), "0") + " ≥ 200)", min60 >= 200 && min66 >= 200);
            Check("G69: aynı yarıçaplarda dilim araları koyu (en parlağı " + F(Math.Max(gap60, gap66), "0") + " ≤ 40, siyah girdi)", gap60 <= 40 && gap66 <= 40);
            Check("G69: iç boşluk (0,1 yarıçap) tamamen siyah", G69MinCenter(o, s, s, 0.10) == 0 && G69MaxGap(o, s, s, 0.10) == 0);
            Check("bilerek-boz: dilim ARASI pikselleri '≥ 200' denetiminden geçemez", !(G69MaxGap(o, s, s, 0.60) >= 200));

            // geniş (16:9) tuvalde de aynı kural (çerçeve içinde kalan yarıçapta)
            byte[] wide = G69Render(G51Flat(1920, 1080, 0, 0, 0), 1920, 1080);
            double wMin = 255, wMax = 0;
            for (int k = 0; k < BurstN; k++)
            {
                wMin = Math.Min(wMin, G69LumaAt(wide, 1920, 1080, (k + 0.5) / BurstN, 0.47));
                wMax = Math.Max(wMax, G69LumaAt(wide, 1920, 1080, (double)k / BurstN, 0.47));
            }
            Check("G69: 1920×1080'de de ortalar ≥ 200 (" + F(wMin, "0") + "), aralar ≤ 40 (" + F(wMax, "0") + ")", wMin >= 200 && wMax <= 40);

            // zarf: uEnv ≈ 0,5 (t = 17,6 ms) iken uçlar daha kısa; tohum boyları değiştirir
            const double half = 0.0176;
            double[] tipsA = G69Tips(G69Render(black, s, s, null, half, 1234), s, s);
            double[] tipsB = G69Tips(G69Render(black, s, s, null, half, 99), s, s);
            double[] tipsSmall = G69Tips(G69Render(black, s, s, null, 0.0116, 1234), s, s);   // uEnv ≈ 0,35
            Check("G69: zarfla uzar: uEnv 0,35'te her uç görünür ve uEnv 0,5'tekinden kısa", Enumerable.Range(0, BurstN).All(k => tipsSmall[k] > 0.3 && tipsSmall[k] < tipsA[k]),
                F(tipsSmall.Average(), "0.000") + " < " + F(tipsA.Average(), "0.000"));
            Check("G69: dilim boyları birbirinden farklı (en kısa " + F(tipsA.Min(), "0.000") + ", en uzun " + F(tipsA.Max(), "0.000") + ")", tipsA.Max() - tipsA.Min() > 0.08);
            int differ = Enumerable.Range(0, BurstN).Count(k => Math.Abs(tipsA[k] - tipsB[k]) > 0.01);
            Check("G69: tohum değişince dilim boyları değişir (" + differ + "/24 dilim farklı, ≥ 16)", differ >= 16, differ + "");
            byte[] a1 = G69Render(black, s, s, null, 0.15, 1234), a2 = G69Render(black, s, s, null, 0.15, 1234), a3 = G69Render(black, s, s, null, 0.15, 99);
            Check("G69: aynı tohum bayt bayt aynı", a1.SequenceEqual(a2));
            Check("bilerek-boz: farklı tohum 'bayt bayt aynı' denetiminden geçemez", !a1.SequenceEqual(a3));

            // dönme: spin 0 iken tutmadaki iki an aynı; spin ≠ 0 iken farklı
            Check("G69: dönme 0 → tutmadaki iki an aynı; dönme 90 → farklı",
                G69Render(black, s, s, null, 0.10).SequenceEqual(G69Render(black, s, s, null, 0.20)) &&
                !G69Render(black, s, s, "\"spin\":90", 0.10).SequenceEqual(G69Render(black, s, s, "\"spin\":90", 0.20)));
            // dilim sayısı ve merkez gerçekten etkiler
            Check("G69: dilim sayısı 8 ≠ 64; merkez 0,2 ≠ 0,5", !G69Render(black, s, s, "\"count\":8").SequenceEqual(G69Render(black, s, s, "\"count\":64")) && !G69Render(black, s, s, "\"cx\":0.2").SequenceEqual(a1));
            // 8..64 arasında dikiş yok: açı turu tamamlanırken (±180°) dilim ortası yine parlak
            double seam = G69LumaAt(G69Render(black, s, s, "\"count\":25", 0.15), s, s, 0.5, 0.60);
            Check("G69: tek sayıda dilimde 180° dikişi (dilim ortası) parlak (" + F(seam, "0") + " ≥ 200)", seam >= 200);
        }

        // ---------------------------------------------------------------- 3. Güç ve kimlik

        private static void G69Intensity()
        {
            Console.WriteLine("  -- G69 Güç 0–2, uEnv = 0, saydamlık");
            const int w = 960, h = 540;
            byte[] scene = ToBytes(GoldenImage(w, h)), black = G51Flat(w, h, 0, 0, 0);
            Check("G69: uEnv = 0 (ilk an) → kare bayt bayt aynı", G69Render(scene, w, h, null, 0.0).SequenceEqual(scene));
            Check("G69: Güç 0 → kare bayt bayt aynı", G69Render(scene, w, h, null, 0.15, GoldenSeed, 0f).SequenceEqual(scene));
            byte[] i05 = G69Render(black, w, h, null, 0.15, GoldenSeed, 0.5f), i1 = G69Render(black, w, h), i2 = G69Render(black, w, h, null, 0.15, GoldenSeed, 2f);
            // Güç ≤ 1: her piksel Güç ile orantılı (doyma yok): 0,5 karesi = 1 karesinin yarısı (±3)
            int worst = 0;
            for (int i = 0; i < i1.Length; i += 4) worst = Math.Max(worst, Math.Abs(2 * i05[i + 1] - i1[i + 1]));
            Check("G69: Güç ≤ 1'de doyma yok: Güç 0,5 pikselleri Güç 1'in yarısı (en büyük sapma " + worst + " ≤ 3)", worst <= 3);
            double d12 = MeanAbsDiffRgb(i1, i2), dScene = MeanAbsDiffRgb(G69Render(scene, w, h), G69Render(scene, w, h, null, 0.15, GoldenSeed, 2f));
            Check("G69: Güç 2 ile 1 arasında görünür fark (siyah " + F(d12, "0.0") + ", sahne " + F(dScene, "0.0") + " ≥ 4)", d12 >= 4 && dScene >= 4);
            Check("G69: Güç 2 daha çok alan boyar (daha uzun/kalın): " + F(G69Coverage(i1), "0.000") + " → " + F(G69Coverage(i2), "0.000"), G69Coverage(i2) > G69Coverage(i1) * 1.25);
            Check("G69: Güç 2'de de dilim araları açık kalır (kare tamamen dolmaz)", G69Coverage(i2) < 0.75, F(G69Coverage(i2), "0.000"));
            Check("bilerek-boz: Güç 1 ile Güç 1 'görünür fark ≥ 4' denetiminden geçemez", !(MeanAbsDiffRgb(i1, G69Render(black, w, h)) >= 4));

            // siyah renk (manga odak çizgisi): beyaz zeminde koyu çizgi
            byte[] white = G51Flat(w, h, 255, 255, 255);
            byte[] manga = G69Render(white, w, h, "\"color\":\"#000000\"");
            double mCenter = G69LumaAt(manga, w, h, 0.5 / BurstN, 0.55), mGap = G69LumaAt(manga, w, h, 0, 0.55);
            Check("G69: siyah renk beyaz zeminde koyu çizgi (" + F(mCenter, "0") + " ≤ 60), arası beyaz (" + F(mGap, "0") + ")", mCenter <= 60 && mGap >= 250);

            // saydam girdi (arka planı kaldırılmış klip): çıktı geçerli premultiplied, ışın saydam yerin üstüne boyanır
            byte[] clear = new byte[w * h * 4];
            byte[] over = G69Render(clear, w, h);
            Check("G69: saydam girdide geçerli premultiplied; ışın opaklaşır, ara saydam kalır", G63PremulValid(over) && over.Where((b, i) => i % 4 == 3).Any(b => b > 200) && over.Where((b, i) => i % 4 == 3).Any(b => b == 0));
        }

        // ---------------------------------------------------------------- 4. biçimler ve çözünürlük

        private static void G69Modes()
        {
            Console.WriteLine("  -- G69 biçimler");
            const int w = 960, h = 540;
            byte[] black = G51Flat(w, h, 0, 0, 0);
            byte[] line = G69Render(black, w, h), fill = G69Render(black, w, h, "\"mode\":1"), dots = G69Render(black, w, h, "\"mode\":2");
            Check("G69: Dolu dilim çizgiden daha çok alan boyar (" + F(G69Coverage(line), "0.000") + " < " + F(G69Coverage(fill), "0.000") + ")", G69Coverage(fill) > G69Coverage(line) * 1.1);
            Check("G69: Halftone farklı bir desen (ortalama fark çizgiden " + F(MeanAbsDiffRgb(line, dots), "0.0") + ", doludan " + F(MeanAbsDiffRgb(fill, dots), "0.0") + " ≥ 4)", MeanAbsDiffRgb(line, dots) >= 4 && MeanAbsDiffRgb(fill, dots) >= 4);
            // nokta deseni: yatay bir satırda yanık/sönük geçişleri çizgi biçimine göre çok daha sık
            Func<byte[], int> edges = f =>
            {
                int n = 0;
                for (int y = 20; y < h; y += 40) for (int x = 1; x < w; x++) if ((G51Gc(f, w, x, y) > 100) != (G51Gc(f, w, x - 1, y) > 100)) n++;
                return n;
            };
            Check("G69: Halftone'da satır boyunca geçiş sayısı çizgininkinden ≥ 2 kat (" + edges(line) + " → " + edges(dots) + ")", edges(dots) >= 2 * edges(line));
            Check("G69: nokta aralığı büyüyünce desen değişir", !dots.SequenceEqual(G69Render(black, w, h, "\"mode\":2,\"dotSize\":40")));
            // çözünürlükten bağımsızlık: 1080p küçültülünce 540p ile aynı görünür
            foreach (int m in new[] { 0, 1, 2 })
            {
                byte[] small = G69Render(black, w, h, "\"mode\":" + m + ",\"dotSize\":36");
                byte[] big = G51Down(G69Render(G51Flat(1920, 1080, 0, 0, 0), 1920, 1080, "\"mode\":" + m + ",\"dotSize\":36"), 1920, 1080, 2);
                double md = MeanAbsDiffRgb(small, big);
                Check("G69: biçim " + m + " çözünürlükten bağımsız (540p ↔ küçültülmüş 1080p ortalama fark " + F(md, "0.0") + " ≤ 12)", md <= 12);
            }
        }

        // ---------------------------------------------------------------- 5. hız

        private static double G69Ms(string preset, int reps = 5)
        {
            byte[] input = ToBytes(GoldenImage(1920, 1080));
            byte[] output = new byte[input.Length];
            using (var fx = CompileOrThrow("radialburst"))
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(Instance(fx, "radialburst", 0.0, GoldenSeed, preset));
                for (int i = 0; i < 3; i++) chain.Render(input, output, 1920, 1080, 0.15);
                double best = double.MaxValue;
                for (int rep = 0; rep < reps; rep++)
                {
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 12; i++) chain.Render(input, output, 1920, 1080, 0.15);
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 12);
                }
                return best;
            }
        }

        private static void G69Speed()
        {
            Console.WriteLine("  -- G69 hız (1080p CPU)");
            string[] names = { "Çizgi", "Dolu dilim", "Halftone" };
            for (int m = 0; m < 3; m++)
            {
                double ms = G69Ms("{\"params\":{\"mode\":" + m + ",\"count\":64}}");
                Check("G69 hız " + names[m] + " 1080p " + F(ms, "0.0") + " ms/kare (strict kapı ≤ 100; hedef ≤ 40)", !G51Strict || ms <= 100);
            }
        }

        // ---------------------------------------------------------------- 6. temas sayfası

        private static void G69Sheet()
        {
            string dir = Path.Combine(Path.GetTempPath(), "G69_png");
            Directory.CreateDirectory(dir);
            const int w = 480, h = 270;
            byte[] scene = G52Scene(w, h, false);
            var frames = new List<byte[]> { scene };
            var labels = new List<string> { "girdi" };
            foreach (var style in Descriptor("radialburst").Styles)
            {
                var d = Descriptor("radialburst");
                var output = new byte[scene.Length];
                using (var fx = CompileOrThrow("radialburst"))
                using (var chain = new EffectChain { Fps = 30 })
                {
                    var preset = new Newtonsoft.Json.Linq.JObject { ["params"] = style.ParamsJson(d) };
                    chain.Items.Add(Instance(fx, "radialburst", 0.0, GoldenSeed, preset.ToString()));
                    chain.Render(scene, output, w, h, 0.15);
                }
                frames.Add(output);
                labels.Add(style.Name);
            }
            // zarf şeridi: ışınların dışa uzayışı ve geri çekilişi
            foreach (double t in new[] { 0.01, 0.03, 0.06, 0.34, 0.45 })
            {
                frames.Add(G69Render(scene, w, h, null, t));
                labels.Add("t = " + F(t * 1000, "0") + " ms");
            }
            string path = Path.Combine(dir, "g69_radialburst_sheet.png");
            G52Sheet(path, frames, labels, w, h, 5);
            Check("G69: temas sayfası yazıldı (" + path + ")", File.Exists(path));
            // tam boyutta halftone (nokta deseni gözle bakılsın)
            using (var full = NewBitmap(1920, 1080))
            {
                byte[] f = G69Render(G52Scene(1920, 1080, false), 1920, 1080, "\"mode\":2,\"count\":16,\"thickness\":0.7,\"dotSize\":24");
                System.Runtime.InteropServices.Marshal.Copy(f, 0, full.GetPixels(), f.Length);
                SavePng(full, Path.Combine(dir, "g69_halftone_1080.png"));
            }
        }
    }
}
