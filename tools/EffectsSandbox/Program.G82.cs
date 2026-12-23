using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G82-E3: glow beyaz yüzde / beyaz alanda kareyi sütlü yapıyor mu, "Büyük alanları koru" bunu kesiyor mu?
    /// Üç 1080p sahne: (1) koyu zeminde 40 px lamba, (2) karenin %35'i açık ten/beyaz + orta gri, (3) %60 beyaz gökyüzü + koyu ön plan.
    /// Gölge bölgesi parlak alandan 1,5 yarıçap uzakta 100 px'lik şerittir; parlaklık artışı ve Michelson kontrastı orada ölçülür.
    /// </summary>
    internal static partial class Program
    {
        private const int G82W = 1920, G82H = 1080;
        private const string G82Keep = "keepAreas";

        private static byte[] G82Scene(int scene, int w, int h)
        {
            float k = h / 1080f;
            using (var bmp = NewBitmap(w, h))
            {
                using (var c = new SKCanvas(bmp))
                using (var p = new SKPaint { IsAntialias = false })
                {
                    if (scene == 1)
                    {
                        c.Clear(new SKColor(20, 20, 22));
                        p.IsAntialias = true;
                        p.Color = new SKColor(255, 250, 235);
                        c.DrawCircle(w / 2f, h / 2f, 20 * k, p);
                    }
                    else if (scene == 2)
                    {
                        G82Checker(c, p, 0, 0, w, h, 40 * k, 102, 140);
                        p.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h),
                            new[] { new SKColor(242, 240, 236), new SKColor(232, 212, 198) }, null, SKShaderTileMode.Clamp);
                        c.DrawRect(0, 0, 0.35f * w, h, p);
                        p.Shader.Dispose();
                        p.Shader = null;
                    }
                    else
                    {
                        G82Checker(c, p, 0, 0, w, h, 40 * k, 20, 46);
                        p.Color = new SKColor(237, 242, 250);
                        c.DrawRect(0, 0, w, 0.6f * h, p);
                    }
                }
                return ToBytes(bmp);
            }
        }

        private static void G82Checker(SKCanvas c, SKPaint p, float x0, float y0, int w, int h, float cell, byte a, byte b)
        {
            for (int j = 0; j * cell < h; j++)
                for (int i = 0; i * cell < w; i++)
                {
                    byte v = (i + j) % 2 == 0 ? a : b;
                    p.Color = new SKColor(v, v, v);
                    c.DrawRect(x0 + i * cell, y0 + j * cell, cell, cell, p);
                }
        }

        private static double G82Luma(byte[] f, int i) { return (0.0722 * f[i] + 0.7152 * f[i + 1] + 0.2126 * f[i + 2]) / 255.0; }

        /// <summary>Gölge şeridinin ortalama parlaklık artışı ve kontrast kaybı (0..1).</summary>
        private static void G82Shadow(int scene, double radius, byte[] before, byte[] after, out double rise, out double loss)
        {
            double gap = 1.5 * radius;
            double sum = 0; int n = 0;
            double[] lightB = { 0, 0 }, lightA = { 0, 0 };
            int[] count = { 0, 0 };
            for (int y = 0; y < G82H; y++)
                for (int x = 0; x < G82W; x++)
                {
                    double dist = scene == 2 ? x - 0.35 * G82W : scene == 3 ? y - 0.6 * G82H
                        : Math.Sqrt((x - G82W / 2.0) * (x - G82W / 2.0) + (y - G82H / 2.0) * (y - G82H / 2.0)) - 20;
                    if (dist < gap || dist >= gap + 100) continue;
                    int i = (y * G82W + x) * 4;
                    double b = G82Luma(before, i), a = G82Luma(after, i);
                    sum += a - b; n++;
                    int cls = scene == 1 ? 0 : (x / 40 + y / 40) % 2;
                    lightB[cls] += b; lightA[cls] += a; count[cls]++;
                }
            rise = sum / n;
            loss = 0;
            if (scene == 1) return;   // lamba sahnesinin zemini düz: kontrast yok
            double cb = G82Michelson(lightB[0] / count[0], lightB[1] / count[1]), ca = G82Michelson(lightA[0] / count[0], lightA[1] / count[1]);
            loss = 1 - ca / cb;
        }

        private static double G82Michelson(double a, double b) { return Math.Abs(a - b) / (a + b); }

        /// <summary>Lamba halesi: diskin dışındaki (22..250 px) toplam parlaklık artışı.</summary>
        private static double G82Halo(byte[] before, byte[] after)
        {
            double sum = 0;
            for (int y = G82H / 2 - 260; y < G82H / 2 + 260; y++)
                for (int x = G82W / 2 - 260; x < G82W / 2 + 260; x++)
                {
                    double d = Math.Sqrt((x - G82W / 2.0) * (x - G82W / 2.0) + (y - G82H / 2.0) * (y - G82H / 2.0));
                    if (d < 22 || d > 250) continue;
                    int i = (y * G82W + x) * 4;
                    sum += Math.Max(0, G82Luma(after, i) - G82Luma(before, i));
                }
            return sum;
        }

        /// <summary>Varsayılan + 4 hazır stil. keep null = parametre verilmez.</summary>
        private static List<KeyValuePair<string, string>> G82Presets(double? keep)
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (EffectStyle st in new EffectStyle[] { null }.Concat(Descriptor("glow").Styles))
            {
                var pars = new JObject();
                if (st != null)
                {
                    foreach (var f in st.Floats) pars[f.Key] = f.Value;
                    foreach (var c in st.Colors) pars[c.Key] = c.Value;
                }
                if (keep.HasValue) pars[G82Keep] = keep.Value;
                list.Add(new KeyValuePair<string, string>(st == null ? "Varsayılan" : st.Name, new JObject { ["params"] = pars }.ToString()));
            }
            return list;
        }

        private static double G82Radius(string presetJson)
        {
            JToken r = JObject.Parse(presetJson)["params"]["radius"];
            return r == null ? 32 : (double)r;
        }

        private static bool G82Milky(double rise, double loss) { return rise > 0.06 || loss > 0.15; }

        private static void G82SavePair(string name, byte[] left, byte[] right)
        {
            using (var pair = NewBitmap(960, 270))
            {
                using (var c = new SKCanvas(pair))
                {
                    byte[][] frames = { left, right };
                    for (int i = 0; i < 2; i++)
                        using (var full = NewBitmap(G82W, G82H))
                        {
                            System.Runtime.InteropServices.Marshal.Copy(frames[i], 0, full.GetPixels(), frames[i].Length);
                            using (var small = Downscale(full, 480, 270))
                                c.DrawBitmap(small, i * 480, 0);
                        }
                    using (var line = new SKPaint { Color = SKColors.Red }) c.DrawRect(479, 0, 2, 270, line);
                }
                SavePng(pair, Path.Combine(_work, name));
            }
        }

        private static void StepG82Glow()
        {
            bool hasKeep = Descriptor("glow").Params.Any(p => p.Name == G82Keep);
            var scenes = new[] { 1, 2, 3 }.Select(s => G82Scene(s, G82W, G82H)).ToArray();
            var keeps = hasKeep ? new[] { 0.0, 1.0 } : new[] { 0.0 };
            var rise = new Dictionary<string, double>();
            var loss = new Dictionary<string, double>();
            var halo = new Dictionary<string, double>();
            List<KeyValuePair<string, string>> plain = G82Presets(null);
            foreach (double keep in keeps)
            {
                List<KeyValuePair<string, string>> presets = G82Presets(hasKeep ? keep : (double?)null);
                for (int p = 0; p < presets.Count; p++)
                    for (int s = 0; s < 3; s++)
                    {
                        byte[] after = G58Render("glow", G82W, G82H, scenes[s], presets[p].Value);
                        double r, l;
                        G82Shadow(s + 1, G82Radius(presets[p].Value), scenes[s], after, out r, out l);
                        string key = keep + "|" + p + "|" + (s + 1);
                        rise[key] = r; loss[key] = l;
                        if (s == 0) halo[keep + "|" + p] = G82Halo(scenes[0], after);
                        Console.WriteLine("  ÖLÇÜM koru=" + F(keep) + " " + presets[p].Key.PadRight(14) + " sahne " + (s + 1) + ": gölge artışı " + F(r, "0.000") + ", kontrast kaybı %" + F(l * 100, "0.0") +
                                          (s == 0 ? ", lamba halesi " + F(halo[keep + "|" + p], "0") : G82Milky(r, l) ? "  SÜTLÜ" : ""));
                        if (keep == 0.0) Console.WriteLine("  HASH " + p + "/" + (s + 1) + " " + Sha(after).Substring(0, 16));
                    }
            }

            // Varsayılan (0) eski shader'la aynı kalmalı: eski shader'dan kaydedilmiş altın kare
            byte[] small = G58Render("glow", 320, 180, G82Scene(2, 320, 180));
            using (var bmp = NewBitmap(320, 180))
            {
                System.Runtime.InteropServices.Marshal.Copy(small, 0, bmp.GetPixels(), small.Length);
                SavePng(bmp, Path.Combine(_work, "g82_glow_altin.png"));
            }
            string golden = Path.Combine(FindRepoRoot(), "tools", "EffectsSandbox", "golden", "g82_glow.png");
            Check("G82 glow: varsayılan ayarda altın kare bayt bayt aynı (eski shader'dan)", File.Exists(golden) && LoadPngBytes(golden).SequenceEqual(small));

            Check("G82 glow: 'Büyük alanları koru' parametresi var, varsayılanı 0", hasKeep && Descriptor("glow").Params.First(p => p.Name == G82Keep).Default == 0);
            if (!hasKeep) return;

            Check("G82 glow: 0 verilmesi = parametre verilmemesi (bayt bayt)",
                G82Presets(0.0).Select((x, p) => G58Render("glow", G82W, G82H, scenes[1], x.Value).SequenceEqual(G58Render("glow", G82W, G82H, scenes[1], plain[p].Value))).All(ok => ok));
            var names = plain.Select(x => x.Key).ToList();
            bool milkyBefore = Enumerable.Range(0, names.Count).Any(p => G82Milky(rise["0|" + p + "|2"], loss["0|" + p + "|2"]) || G82Milky(rise["0|" + p + "|3"], loss["0|" + p + "|3"]));
            Check("bilerek-boz: koru=0 iken 'sütlü' ölçütü en az bir ayarda yakalar (ölçüt kör değil)", milkyBefore);
            for (int p = 0; p < names.Count; p++)
            {
                Check("G82 glow " + names[p] + ": koru=1 iken sahne 2 ve 3 sütlü değil",
                    !G82Milky(rise["1|" + p + "|2"], loss["1|" + p + "|2"]) && !G82Milky(rise["1|" + p + "|3"], loss["1|" + p + "|3"]));
                double ratio = halo["1|" + p] / halo["0|" + p];
                Check("G82 glow " + names[p] + ": koru=1 iken lamba halesinin en az %85'i kalır", ratio >= 0.85, "%" + F(ratio * 100, "0.0"));
            }

            for (int s = 0; s < 3; s++)
                G82SavePair("g82_glow_sahne" + (s + 1) + ".png", G58Render("glow", G82W, G82H, scenes[s], G82Presets(0.0)[0].Value), G58Render("glow", G82W, G82H, scenes[s], G82Presets(1.0)[0].Value));

            // en sütlü stil de yan yana (öğrencinin karar vermesi için)
            for (int s = 1; s < 3; s++)
                G82SavePair("g82_glow_ruya_sahne" + (s + 1) + ".png", G58Render("glow", G82W, G82H, scenes[s], G82Presets(0.0)[1].Value), G58Render("glow", G82W, G82H, scenes[s], G82Presets(1.0)[1].Value));

            // Hız: aynı zincirde ısınmış kare süresi, koru 0 ↔ 1 (dönüşümlü, en iyi 8'de)
            double[] best = { double.MaxValue, double.MaxValue };
            var output = new byte[G82W * G82H * 4];
            using (var fx = CompileOrThrow("glow"))
            using (var off = new EffectChain { Fps = 30 })
            using (var on = new EffectChain { Fps = 30 })
            {
                off.Items.Add(Instance(fx, "glow", 0.0, GoldenSeed, G82Presets(0.0)[0].Value));
                on.Items.Add(Instance(fx, "glow", 0.0, GoldenSeed, G82Presets(1.0)[0].Value));
                double t = Descriptor("glow").Meta.Envelope.AttackMs / 1000.0;
                for (int i = 0; i < 9; i++)
                    for (int m = 0; m < 2; m++)
                    {
                        var watch = Stopwatch.StartNew();
                        (m == 0 ? off : on).Render(scenes[1], output, G82W, G82H, t);
                        if (i > 0) best[m] = Math.Min(best[m], watch.Elapsed.TotalMilliseconds);
                    }
            }
            Console.WriteLine("  HIZ koru=0: " + F(best[0], "0.0") + " ms, koru=1: " + F(best[1], "0.0") + " ms");
            if (G58Strict) Check("G82 glow: koru=1 CPU süresi artışı ≤ %20", best[1] <= best[0] * 1.2, F(best[0], "0.0") + " → " + F(best[1], "0.0"));
        }
    }
}
