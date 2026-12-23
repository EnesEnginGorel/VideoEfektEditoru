using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// T4-1: bokehkure (Bokeh küreleri), streak (Anamorfik çizgi), motionblur_smooth, zoomblur_smooth.
    /// Kabul ölçütleri sayıyla ölçülür; "bilerek-boz:" satırları ölçümün kör olmadığını gösterir.
    /// Kanıt sayfaları: %TEMP%\EffectsSandbox\t4_1.
    /// </summary>
    internal static partial class Program
    {
        internal static readonly string[] T41Codes = { "streak", "motionblur_smooth", "zoomblur_smooth" };

        private static void StepT41All()
        {
            T41Format();
            T41Bokeh();
            T41Streak();
            T41Blurs();
            T41Golden();
            T41Speed();
            T41Sheets();
        }

        private static string T41Dir()
        {
            string dir = Path.Combine(_work, "t4_1");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void T41Format()
        {
            var names = new Dictionary<string, string>
            {
                { "streak", "Anamorfik çizgi" }, { "motionblur_smooth", "Yön bulanıklığı (pürüzsüz)" }, { "zoomblur_smooth", "Yakınlaşma bulanıklığı (pürüzsüz)" },
            };
            foreach (var kv in names)
            {
                EffectDescriptor d = Descriptor(kv.Key);
                Check("T41 " + kv.Key + ": yerleşik efekt, ad '" + d.Meta.Name + "', 3 hazır stil", d.Meta.Name == kv.Value && d.Styles.Count == 3);
            }
            BuiltInEffect b = BuiltInGenerators.LoadAll().FirstOrDefault(e => e.Code == "bokehkure");
            Check("T41 bokehkure: yerleşik üretici 'Bokeh küreleri', 3 hazır stil", b != null && b.Descriptor.Meta.Name == "Bokeh küreleri" && b.Descriptor.Styles.Count == 3);
        }

        /// <summary>Shader metninde verilen (eski, yeni) çiftlerini değiştirip kareyi çizer: korumayı bilerek sökmek için.</summary>
        private static byte[] T41Variant(string sksl, byte[] input, int w, int h, params string[] swaps)
        {
            for (int i = 0; i < swaps.Length; i += 2)
            {
                if (!sksl.Contains(swaps[i])) throw new InvalidOperationException("bilerek-boz: shader satırı bulunamadı: " + swaps[i]);
                sksl = sksl.Replace(swaps[i], swaps[i + 1]);
            }
            EffectDescriptor d = EffectDescriptor.Parse(sksl).Descriptor;
            CompileResult c = EffectCompiler.Compile(sksl);
            if (!c.Success) throw new InvalidOperationException("bilerek-boz varyantı derlenemedi: " + c.RawError);
            using (CompiledEffect fx = c.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(G59Instance(fx, d, null, GoldenSeed));
                var output = new byte[input.Length];
                chain.Render(input, output, w, h, 1.0);
                return output;
            }
        }

        // ---------------------------------------------------------------- B. bokeh

        private static byte[] T41Bokeh(int w, int h, double t, string prm = null, int seed = 1234)
        {
            return G59Render(G59D("bokehkure"), w, h, prm, t, seed);
        }

        private static void T41Bokeh()
        {
            Console.WriteLine("  -- T4-1 B bokeh küreleri");
            const int w = 640, h = 360;
            byte[] f = T41Bokeh(w, h, 1.0);
            int clear = 0, premul = 0, white = 0;
            for (int i = 0; i < f.Length; i += 4)
            {
                if (f[i + 3] == 0) clear++;
                if (f[i] > f[i + 3] || f[i + 1] > f[i + 3] || f[i + 2] > f[i + 3]) premul++;
            }
            double clearPct = 400.0 * clear / f.Length;
            Check("T41 bokehkure: şeffaf zemin — tam saydam piksel %" + F(clearPct, "0") + " (≥ 20), önçarpımlı alfa bozan piksel " + premul, clearPct >= 20 && premul == 0);

            byte[] pile = T41Bokeh(w, h, 1.0, "{\"count\":80,\"intensity\":2,\"size\":220,\"colorA\":\"#FFFFFF\",\"colorB\":\"#FFFFFF\"}");
            for (int i = 0; i < pile.Length; i += 4) if (pile[i] >= 250 && pile[i + 1] >= 250 && pile[i + 2] >= 250) white++;
            double whitePct = 400.0 * white / pile.Length;
            Check("T41 bokehkure: en kalabalık + en parlak + beyaz ayarda bile düz beyaza yanan alan %" + F(whitePct, "0.0") + " (≤ 5)", whitePct <= 5);

            Check("T41 bokehkure: aynı tohum + zaman → bayt bayt aynı; tohum değişince düzen değişir",
                f.SequenceEqual(T41Bokeh(w, h, 1.0)) && !f.SequenceEqual(T41Bokeh(w, h, 1.0, null, 77)));

            byte[] next = T41Bokeh(w, h, 1.0 + 1.0 / 30.0);
            double step = MeanAbsDiffRgb(f, next), far = MeanAbsDiffRgb(f, T41Bokeh(w, h, 4.0));
            Check("T41 bokehkure: yavaş süzülür — komşu kare farkı " + F(step, "0.00") + " (< 2), 3 sn sonrası " + F(far, "0.0") + " (> 5)", step > 0 && step < 2 && far > 5);
            Check("T41 bokehkure: hız 0 + nefes 0 → kare zamanla değişmez",
                T41Bokeh(w, h, 0.5, "{\"speed\":0,\"breathe\":0}").SequenceEqual(T41Bokeh(w, h, 0.5, "{\"speed\":0,\"breathe\":0}")) &&
                MeanAbsDiffRgb(T41Bokeh(w, h, 0.5, "{\"speed\":0,\"breathe\":0}"), T41Bokeh(w, h, 3.5, "{\"speed\":0,\"breathe\":0}")) > 0.2);   // yalnız hafif salınım kalır
            byte[] dark = T41Bokeh(w, h, 1.0, "{\"intensity\":0}");
            Check("T41 bokehkure: parlaklık 0 → tamamen saydam", dark.All(v => v == 0));

            // koruma sökülünce ölçüm KALDI vermeli: alfa hep 1 → zemin artık saydam değil
            byte[] solid = T41Variant(G59D("bokehkure").Sksl, new byte[w * h * 4], w, h, "float alpha = min(acc.a, 0.92);", "float alpha = 1.0;");
            Check("bilerek-boz: bokehkure saydamlığı sökülünce saydam piksel kalmaz (şeffaf zemin ölçümü KALDI verirdi)", solid.Where((v, i) => i % 4 == 3).All(v => v != 0));
        }

        // ---------------------------------------------------------------- C. anamorfik çizgi

        private const int T41W = 1280, T41H = 720;

        /// <summary>Koyu gri zemin + verilen dikdörtgen beyaz.</summary>
        private static byte[] T41Rect(int x0, int y0, int rw, int rh)
        {
            return K1Image(T41W, T41H, (x, y) => x >= x0 && x < x0 + rw && y >= y0 && y < y0 + rh ? SKColors.White : new SKColor(30, 30, 34));
        }

        /// <summary>Kaynağın dışında (kutudan en az 12 px uzakta) çıktının girdiden en büyük kanal farkı ve yatayda ulaştığı en uzak nokta.</summary>
        private static int[] T41Outside(byte[] input, byte[] output, int x0, int y0, int rw, int rh)
        {
            int max = 0, reach = 0;
            for (int y = 0; y < T41H; y++)
                for (int x = 0; x < T41W; x++)
                {
                    if (x >= x0 - 12 && x < x0 + rw + 12 && y >= y0 - 12 && y < y0 + rh + 12) continue;
                    int o = (y * T41W + x) * 4;
                    int d = Math.Max(Math.Abs(output[o] - input[o]), Math.Max(Math.Abs(output[o + 1] - input[o + 1]), Math.Abs(output[o + 2] - input[o + 2])));
                    if (d > max) max = d;
                    if (d > 6) reach = Math.Max(reach, x < x0 ? x0 - x : x - (x0 + rw - 1));
                }
            return new[] { max, reach };
        }

        private static void T41Streak()
        {
            Console.WriteLine("  -- T4-1 C anamorfik çizgi");
            var small = new[] { 630, 354, 12, 12 };
            var wide = new[] { 340, 160, 600, 400 };
            byte[] dot = T41Rect(small[0], small[1], small[2], small[3]), wall = T41Rect(wide[0], wide[1], wide[2], wide[3]);
            using (var fx = new K1Fx("streak", null, GoldenSeed, 3000))
            {
                byte[] od = fx.Render(dot, T41W, T41H, 1.0), ow = fx.Render(wall, T41W, T41H, 1.0);
                int[] d = T41Outside(dot, od, small[0], small[1], small[2], small[3]), n = T41Outside(wall, ow, wide[0], wide[1], wide[2], wide[3]);
                Console.WriteLine("    TABLO küçük kaynak (12 px): çizgi en büyük fark " + d[0] + ", yatay erim " + d[1] + " px @720p   |   geniş beyaz (600×400): en büyük fark " + n[0] + ", erim " + n[1] + " px");
                Check("T41 streak: küçük parlak nokta yatay çizgi üretir (fark " + d[0] + " ≥ 25, erim " + d[1] + " ≥ 100 px)", d[0] >= 25 && d[1] >= 100);
                Check("T41 streak: geniş beyaz alan çizgi ÜRETMEZ (dışarıda en büyük fark " + n[0] + " ≤ 3)", n[0] <= 3);
                // çizgi yatay: kaynağın 60 px üstü değişmez, 100 px yanı değişir
                int up = ((small[1] - 60) * T41W + small[0] + 6) * 4, side = ((small[1] + 6) * T41W + small[0] + 112) * 4;
                Check("T41 streak: çizgi yataydır (yanda mavi artar, yukarıda değişmez)", od[side] > dot[side] + 8 && Math.Abs(od[up] - dot[up]) <= 2);
                Check("T41 streak: aynı girdi iki kez bayt bayt aynı", od.SequenceEqual(fx.Render(dot, T41W, T41H, 1.0)));
            }
            // koruma sökülünce ölçüm KALDI vermeli: 'geniş yüzey' ve 'çevreden parlak' kısıtları olmadan beyaz duvar da çizgi üretir
            byte[] bare = T41Variant(BuiltInEffects.LoadAll().First(e => e.Code == "streak").Sksl, wall, T41W, T41H,
                "w *= 1.0 - smoothstep(0.06, 0.22, around.x);", "", "w *= smoothstep(0.46, 0.66, l - around.y);", "", "w *= 1.0 - smoothstep(0.28, 0.42, around.y);", "");
            int bareMax = T41Outside(wall, bare, wide[0], wide[1], wide[2], wide[3])[0];
            Check("bilerek-boz: streak kaynak kısıtları sökülünce geniş beyaz alan da çizgi üretir (dışarıda fark " + bareMax + " > 3)", bareMax > 3);
            using (var fx = new K1Fx("streak", "\"lineLength\":120", GoldenSeed, 3000))
            {
                int[] d = T41Outside(dot, fx.Render(dot, T41W, T41H, 1.0), small[0], small[1], small[2], small[3]);
                Check("T41 streak: uzunluk ayarı çalışır (120 px → erim " + d[1] + " px @720p ≤ 100)", d[1] > 0 && d[1] <= 100);
            }
            using (var fx = new K1Fx("streak", "\"color\":\"#FF0000\"", GoldenSeed, 3000))
            {
                byte[] od = fx.Render(dot, T41W, T41H, 1.0);
                int side = ((small[1] + 6) * T41W + small[0] + 70) * 4;
                Check("T41 streak: renk ayarı çalışır (kırmızı: R farkı > B farkı)", od[side + 2] - dot[side + 2] > od[side] - dot[side] + 5);
            }
            using (var fx = new K1Fx("streak", "\"intensity\":0", GoldenSeed, 3000))
                Check("T41 streak: şiddet 0 → kare bayt bayt aynı", fx.Render(dot, T41W, T41H, 1.0).SequenceEqual(dot));
        }

        // ---------------------------------------------------------------- D. pürüzsüz bulanıklıklar

        private static byte[] T41Line(int lineX)
        {
            return K1Image(T41W, T41H, (x, y) => Math.Abs(x - lineX) <= 2 ? SKColors.White : new SKColor(40, 40, 40));
        }

        /// <summary>Orta satırın (±rows ortalaması) zemin üstü fazlalığı: bulanıklık profili.</summary>
        private static double[] T41Profile(byte[] f, int rows)
        {
            var raw = new double[T41W];
            for (int x = 0; x < T41W; x++)
            {
                for (int y = T41H / 2 - rows; y <= T41H / 2 + rows; y++) raw[x] += Math.Max(0, f[(y * T41W + x) * 4 + 1] - 40);
                raw[x] /= 2 * rows + 1;
            }
            var sm = new double[T41W];
            for (int x = 2; x < T41W - 2; x++) sm[x] = (raw[x - 2] + raw[x - 1] + raw[x] + raw[x + 1] + raw[x + 2]) / 5;
            return sm;
        }

        private static void T41Blurs()
        {
            Console.WriteLine("  -- T4-1 D pürüzsüz bulanıklıklar (1280×720, ince dikey çizgi, K1-1 yerel tepe ölçümü)");
            var cases = new[]
            {
                new { New = "motionblur_smooth", NewPrm = "\"blurLength\":300", Old = "motionblur", OldPrm = "\"blurLength\":200", Line = T41W / 2, Rows = 20 },
                new { New = "zoomblur_smooth", NewPrm = "\"strength\":0.4", Old = "zoomblur", OldPrm = "\"strength\":0.4", Line = T41W / 2 + 400, Rows = 3 },
            };
            foreach (var c in cases)
            {
                byte[] src = T41Line(c.Line);
                double[] n, o;
                using (var fx = new K1Fx(c.New, c.NewPrm, GoldenSeed, 3000)) n = T41Profile(fx.Render(src, T41W, T41H, 0.5), c.Rows);
                using (var fx = new K1Fx(c.Old, c.OldPrm, GoldenSeed, 3000)) o = T41Profile(fx.Render(src, T41W, T41H, 0.5), c.Rows);
                Console.WriteLine("    TABLO " + c.Old.PadRight(11) + " yerel tepe " + K1Peaks(o) + " (iz " + K1Width(o) + " px)   |   " + c.New.PadRight(18) + " yerel tepe " + K1Peaks(n) + " (iz " + K1Width(n) + " px)");
                Check("T41 " + c.New + ": tek tepe (hayalet kopya yok), iz " + K1Width(n) + " px (≥ 60)", K1Peaks(n) == 1 && K1Width(n) >= 60);
                Check("bilerek-boz: eski '" + c.Old + "' aynı ölçümde birden çok kopya verir (" + K1Peaks(o) + ")", K1Peaks(o) >= 2);
            }

            byte[] scene = G52Scene(K1W, K1H, false);
            foreach (string code in new[] { "motionblur_smooth", "zoomblur_smooth" })
            {
                string zero = code == "motionblur_smooth" ? "\"blurLength\":0" : "\"strength\":0";
                using (var fx = new K1Fx(code, zero, GoldenSeed, 3000))
                    Check("T41 " + code + ": uzunluk 0 → kare bayt bayt aynı", fx.Render(scene, K1W, K1H, 0.1).SequenceEqual(scene));
                using (var fx = new K1Fx(code, null, GoldenSeed, 3000))
                {
                    byte[] flat = K1Image(K1W, K1H, (x, y) => new SKColor(90, 150, 200));
                    byte[] o = fx.Render(flat, K1W, K1H, 0.1);
                    int worst = 0;
                    for (int i = 0; i < o.Length; i++) worst = Math.Max(worst, Math.Abs(o[i] - flat[i]));
                    Check("T41 " + code + ": düz renk kenarlar dahil aynı kalır (ayna kenar, siyah yok; en büyük fark " + worst + " ≤ 2)", worst <= 2);
                }
            }
            // lineer ışık: siyah-beyaz dikişin ortası, kodlu ortalamadan (127) parlak olmalı (≈ 180)
            byte[] half = K1Image(K1W, K1H, (x, y) => x < K1W / 2 ? SKColors.Black : SKColors.White);
            using (var fx = new K1Fx("motionblur_smooth", "\"blurLength\":600", GoldenSeed, 3000))
            {
                int mid = fx.Render(half, K1W, K1H, 0.1)[((K1H / 2) * K1W + K1W / 2) * 4 + 1];
                Check("T41 motionblur_smooth: lineer ışık — siyah/beyaz sınırının ortası " + mid + " (160–200; kodlu ortalama ≈ 127 olurdu)", mid >= 160 && mid <= 200);
            }
        }

        // ---------------------------------------------------------------- altın, hız, sayfalar

        private static byte[] T41GoldenFrameOf(string code)
        {
            if (code == "bokehkure") return T41Bokeh(GW, GH, 1.0);
            byte[] a = code == "streak" ? T41Night(GW, GH) : G52Scene(GW, GH, false);
            using (var fx = new K1Fx(code, null, GoldenSeed, 3000)) return fx.Render(a, GW, GH, 0.5);
        }

        private static void T41Golden()
        {
            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden");
            foreach (string code in T41Codes.Concat(new[] { "bokehkure" }))
            {
                byte[] got = T41GoldenFrameOf(code);
                if (_updateGolden && (_goldenOnly == null || _goldenOnly.Contains(code)))
                {
                    Directory.CreateDirectory(runDir);
                    K1SaveRaw(got, GW, GH, Path.Combine(FindRepoRoot(), "tools", "EffectsSandbox", "golden", code + ".png"));
                    K1SaveRaw(got, GW, GH, Path.Combine(runDir, code + ".png"));
                }
                string gp = Path.Combine(runDir, code + ".png");
                if (!File.Exists(gp)) { Check("T41 " + code + ": altın kare yok", false, "--update-golden ile üretin"); continue; }
                double ratio = GoldenMatchRatio(LoadPngBytes(gp), got);
                Check("T41 " + code + ": altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= GoldenMinRatio);
            }
        }

        private static void T41Speed()
        {
            Console.WriteLine("  -- T4-1 hız (1080p, CPU, ms/kare: 3 turun en iyisi)");
            byte[] a = G52Scene(1920, 1080, false), night = T41Night(1920, 1080);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            var o = new byte[a.Length];
            foreach (var cs in new[] { new { Code = "streak", Limit = 100 }, new { Code = "motionblur_smooth", Limit = 150 }, new { Code = "zoomblur_smooth", Limit = 150 }, new { Code = "bokehkure", Limit = 100 } })
            {
                double best = double.MaxValue;
                for (int rep = 0; rep < 3; rep++)
                {
                    Stopwatch sw;
                    if (cs.Code == "bokehkure")
                    {
                        CompileResult cr = EffectCompiler.Compile(G59D(cs.Code).Sksl);
                        using (CompiledEffect fx = cr.Effect)
                        using (var chain = new EffectChain { Fps = 30 })
                        {
                            chain.Items.Add(G59Instance(fx, G59D(cs.Code), null, 1234));
                            chain.Render(new byte[a.Length], o, 1920, 1080, 0);
                            sw = Stopwatch.StartNew();
                            for (int i = 1; i <= 6; i++) chain.Render(a, o, 1920, 1080, i / 6.0);
                        }
                    }
                    else
                    {
                        using (var fx = new K1Fx(cs.Code, null, GoldenSeed, 3000))
                        {
                            fx.Render(night, 1920, 1080, 0);
                            sw = Stopwatch.StartNew();
                            for (int i = 1; i <= 6; i++) { byte[] unused = fx.Render(cs.Code == "streak" ? night : a, 1920, 1080, i / 60.0); }
                        }
                    }
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 6);
                }
                Console.WriteLine("    TABLO " + cs.Code.PadRight(20) + F(best, "0") + " ms (sınır " + cs.Limit + ")");
                Check("T41 hız " + cs.Code + " ≤ " + cs.Limit + " ms (strict kapı; ölçülen " + F(best, "0") + ")", !strict || best <= cs.Limit);
            }
        }

        /// <summary>Gece sokağı: koyu gökyüzü, binalar, küçük lambalar ve farlar, bir de GENİŞ beyaz tabela (çizgi üretmemeli).</summary>
        private static byte[] T41Night(int w, int h)
        {
            using (var bmp = NewBitmap(w, h))
            {
                using (var c = new SKCanvas(bmp))
                using (var p = new SKPaint { IsAntialias = true })
                {
                    float k = h / 360f;
                    c.Scale(k, k);
                    using (var sky = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 300),
                        new[] { new SKColor(8, 10, 28), new SKColor(40, 30, 60) }, null, SKShaderTileMode.Clamp))
                    { p.Shader = sky; c.DrawRect(0, 0, 640, 360, p); p.Shader = null; }
                    for (int i = 0; i < 8; i++)
                    {
                        float x = i * 82 - 6, top = 110 + (i * 67 % 100);
                        p.Color = new SKColor((byte)(18 + i * 3), 18, (byte)(34 + i * 2));
                        c.DrawRect(x, top, 70, 290 - top, p);
                        p.Color = new SKColor(150, 120, 70);
                        for (float wy = top + 12; wy < 270; wy += 26) c.DrawRect(x + 12 + (i * 7) % 30, wy, 7, 9, p);
                    }
                    p.Color = new SKColor(28, 26, 32);
                    c.DrawRect(0, 290, 640, 70, p);
                    p.Color = new SKColor(245, 245, 240);
                    c.DrawRect(250, 40, 150, 85, p);                                   // geniş beyaz tabela
                    foreach (var lamp in new[] { new SKPoint(90, 150), new SKPoint(520, 118), new SKPoint(455, 215) })
                    {
                        p.Color = new SKColor(255, 244, 214);
                        c.DrawCircle(lamp, 5, p);                                      // küçük lamba
                    }
                    p.Color = SKColors.White;
                    c.DrawCircle(175, 305, 4, p); c.DrawCircle(215, 305, 4, p);        // farlar
                }
                return ToBytes(bmp);
            }
        }

        private static void T41Sheets()
        {
            const int w = 640, h = 360;
            byte[] night = T41Night(w, h), day = K1Scene(w, h, false), dusk = K1Scene(w, h, true);

            var cells = new List<byte[]>();
            var labels = new List<string>();
            EffectDescriptor bok = G59D("bokehkure");
            foreach (EffectStyle s in bok.Styles)
            {
                string prm = s.ParamsJson(bok).ToString();
                foreach (double t in new[] { 1.0, 3.0 })
                {
                    byte[] layer = G59Render(bok, w, h, prm, t);
                    cells.Add(T41Over(night, layer)); labels.Add(s.Name + " · " + F(t, "0") + " sn");
                }
            }
            byte[] def = T41Bokeh(w, h, 1.0);
            cells.Add(T41Over(day, def)); labels.Add("varsayılan, gündüz üstünde");
            cells.Add(def); labels.Add("varsayılan, yalnız katman (saydam = siyah)");
            K2Grid(Path.Combine(T41Dir(), "bokehkure.png"), labels, cells, w, h);

            cells.Clear(); labels.Clear();
            cells.Add(night); labels.Add("girdi");
            using (var fx = new K1Fx("streak", null, GoldenSeed, 3000)) { cells.Add(fx.Render(night, w, h, 1)); labels.Add("varsayılan"); }
            EffectDescriptor st = Descriptor("streak");
            foreach (EffectStyle s in st.Styles)
                using (var fx = new K1Fx("streak", s.ParamsJson(st).ToString().Trim().TrimStart('{').TrimEnd('}'), GoldenSeed, 3000)) { cells.Add(fx.Render(night, w, h, 1)); labels.Add(s.Name); }
            using (var fx = new K1Fx("streak", null, GoldenSeed, 3000)) { cells.Add(fx.Render(day, w, h, 1)); labels.Add("varsayılan, gündüz"); }
            K2Grid(Path.Combine(T41Dir(), "streak.png"), labels, cells, w, h);

            foreach (var pair in new[] { new { Old = "motionblur", New = "motionblur_smooth" }, new { Old = "zoomblur", New = "zoomblur_smooth" } })
            {
                EffectDescriptor d = Descriptor(pair.New);
                var left = new List<byte[]>(); var right = new List<byte[]>(); var rows = new List<string>();
                foreach (EffectStyle s in d.Styles)
                {
                    string prm = s.ParamsJson(d).ToString().Trim().TrimStart('{').TrimEnd('}');
                    // eski efektin aynı adlı parametreleri: motionblur açısı 'angle', uzunluk en çok 200
                    string oldPrm = pair.Old == "motionblur"
                        ? "\"blurLength\":" + F(Math.Min(200.0, (double)s.ParamsJson(d)["blurLength"])) + ",\"angle\":" + F((double)s.ParamsJson(d)["angleDeg"]) : prm;
                    foreach (byte[] src in new[] { dusk, night })
                    {
                        using (var fx = new K1Fx(pair.Old, oldPrm, GoldenSeed, 3000)) left.Add(fx.Render(src, w, h, 0.5));
                        using (var fx = new K1Fx(pair.New, prm, GoldenSeed, 3000)) right.Add(fx.Render(src, w, h, 0.5));
                        rows.Add(s.Name);
                    }
                }
                K1Sheet(Path.Combine(T41Dir(), pair.New + ".png"), "ESKİ " + pair.Old, "YENİ " + pair.New, rows.ToArray(), left, right, w, h);
            }
            Console.WriteLine("    kanıt sayfaları: " + T41Dir());
        }

        /// <summary>Önçarpımlı katmanı opak karenin üstüne koyar (motorun 'normal' bindirmesiyle aynı).</summary>
        private static byte[] T41Over(byte[] under, byte[] layer)
        {
            var o = new byte[under.Length];
            for (int i = 0; i < o.Length; i += 4)
            {
                int inv = 255 - layer[i + 3];
                for (int c = 0; c < 3; c++) o[i + c] = (byte)Math.Min(255, layer[i + c] + (under[i + c] * inv + 127) / 255);
                o[i + 3] = 255;
            }
            return o;
        }
    }
}
