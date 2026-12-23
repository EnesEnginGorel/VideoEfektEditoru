using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// K1-2 çekirdek efektler 2: impactframe (darbe karesi), rgbhit (renk kayması vuruşu), lightsweep (ışık süpürmesi geçişi).
    /// Kabul ölçütleri sayıyla ölçülür; "bilerek-boz:" satırları ölçümün kör olmadığını gösterir.
    /// Kanıt sayfaları: %TEMP%\EffectsSandbox\k1_2.
    /// </summary>
    internal static partial class Program
    {
        internal static readonly string[] K2Codes = { "impactframe", "rgbhit" };
        internal static readonly string[] K2Transitions = { "lightsweep" };

        private static void StepK2All()
        {
            K2Impact();
            K2RgbHit();
            K2Sweep();
            K2Golden();
            K2Speed();
        }

        private static string K2Dir()
        {
            string dir = Path.Combine(_work, "k1_2");
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ---------------------------------------------------------------- A. darbe karesi

        /// <summary>Kanallarından biri uçta olmayan (ne siyaha ne beyaza yakın) piksellerin yüzdesi.</summary>
        private static double K2MidPct(byte[] f)
        {
            int mid = 0;
            for (int i = 0; i < f.Length; i += 4)
            {
                for (int c = 0; c < 3; c++)
                    if (f[i + c] > 8 && f[i + c] < 247) { mid++; break; }
            }
            return 100.0 * mid / (f.Length / 4);
        }

        /// <summary>Kareyi iki renkten birine (her kanalda ±6) oturan piksellerin yüzdesi.</summary>
        private static double K2TwoColorPct(byte[] f, SKColor a, SKColor b)
        {
            Func<int, SKColor, bool> near = (o, c) => Math.Abs(f[o] - c.Blue) <= 6 && Math.Abs(f[o + 1] - c.Green) <= 6 && Math.Abs(f[o + 2] - c.Red) <= 6;
            int n = 0;
            for (int i = 0; i < f.Length; i += 4) if (near(i, a) || near(i, b)) n++;
            return 100.0 * n / (f.Length / 4);
        }

        private static void K2Impact()
        {
            Console.WriteLine("  -- K1-2 A darbe karesi");
            var d = Descriptor("impactframe");
            Check("K2 impactframe: kategori Darbe, ad 'Darbe karesi', Karakter (Siyah-beyaz|Ters renk|Çizgi|İki renk)",
                d.Meta.Category == "Darbe" && d.Meta.Name == "Darbe karesi" && d.Params.First(p => p.Name == "kind").Choices.SequenceEqual(new[] { "Siyah-beyaz", "Ters renk", "Çizgi", "İki renk" }));

            const int w = K1W, h = K1H;
            byte[] scene = K1Scene(w, h, false), scene2 = G52Scene(w, h, false);
            using (var fx = new K1Fx("impactframe"))
            {
                var diff = Enumerable.Range(0, 12).Select(f => MeanAbsDiffRgb(fx.Render(scene, w, h, f / 30.0), scene)).ToArray();
                int active = diff.Count(v => v > 0);
                Check("K2 impactframe: varsayılan süre " + active + " kare (≤ 3, ≥ 1)", active >= 1 && active <= 3);
                Check("K2 impactframe: tepe ilk karede (ortalama fark kare 0 = " + F(diff[0], "0.0") + ", en büyük " + F(diff.Max(), "0.0") + ")", diff[0] >= diff.Max() - 1e-9 && diff[0] > 20);
                Check("K2 impactframe: bitince (kare 3–11) görüntü girdiyle bayt bayt aynı",
                    Enumerable.Range(3, 9).All(f => fx.Render(scene, w, h, f / 30.0).SequenceEqual(scene)));
                Check("K2 impactframe: aynı girdi iki kez bayt bayt aynı", fx.Render(scene, w, h, 0).SequenceEqual(fx.Render(scene, w, h, 0)));
            }

            var mids = new List<double>();
            foreach (byte[] src in new[] { scene, scene2 })
                foreach (double rays in new[] { 0.0, 1.0 })
                    using (var fx = new K1Fx("impactframe", "\"rays\":" + F(rays)))
                    {
                        mids.Add(K2MidPct(fx.Render(src, w, h, 0)));
                        Console.WriteLine("    TABLO ara ton: " + (src == scene ? "figür sahnesi" : "bina sahnesi ") + " ışın " + F(rays) + " → %" + F(mids.Last(), "0.0"));
                    }
            Check("K2 impactframe: siyah-beyazda ara ton piksel %" + F(mids.Min(), "0.0") + "–%" + F(mids.Max(), "0.0") + " (≤ %8)", mids.Max() <= 8.0);
            Check("bilerek-boz: girdi karesi aynı ara ton ölçümünde KALIR (%" + F(K2MidPct(scene), "0") + ")", K2MidPct(scene) > 8.0);

            using (var fx = new K1Fx("impactframe", "\"kind\":3,\"colorA\":\"#102040\",\"colorB\":\"#F0C020\""))
            {
                double two = K2TwoColorPct(fx.Render(scene, w, h, 0), new SKColor(0x10, 0x20, 0x40), new SKColor(0xF0, 0xC0, 0x20));
                Check("K2 impactframe: İki renk seçilen iki renge oturur (%" + F(two, "0.0") + " ≥ 92)", two >= 92);
            }
            var modes = new List<byte[]>();
            for (int k = 0; k < 4; k++)
                using (var fx = new K1Fx("impactframe", "\"kind\":" + k)) modes.Add(fx.Render(scene, w, h, 0));
            Check("K2 impactframe: dört karakter birbirinden ve girdiden farklı",
                modes.Select(Sha).Distinct().Count() == 4 && modes.All(m => MeanAbsDiffRgb(m, scene) > 10));
            using (var plain = new K1Fx("impactframe"))
            using (var ray = new K1Fx("impactframe", "\"rays\":1"))
            {
                byte[] a = plain.Render(scene, w, h, 0), b = ray.Render(scene, w, h, 0);
                Check("K2 impactframe: ışın çizgileri görünür, merkez (yarıçap %25) temiz kalır",
                    MeanAbsDiffRgb(a, b) > 5 && K2CenterSame(a, b, w, h, (int)(0.25 * Math.Sqrt(w * w + h * h) / 2)));
            }
            // kanıt sayfası: girdi + karakterler (ışınsız | ışınlı), son satır: kare 3 (bitti)
            var cells = new List<byte[]>();
            var labels = new List<string>();
            string[] names = { "Siyah-beyaz", "Ters renk", "Çizgi", "İki renk" };
            for (int k = 0; k < 4; k++)
            {
                using (var fx = new K1Fx("impactframe", "\"kind\":" + k)) { cells.Add(fx.Render(scene, w, h, 0)); labels.Add(names[k]); }
                using (var fx = new K1Fx("impactframe", "\"kind\":" + k + ",\"rays\":0.7")) { cells.Add(fx.Render(scene, w, h, 0)); labels.Add(names[k] + " + ışın"); }
            }
            cells.Add(scene); labels.Add("girdi");
            using (var fx = new K1Fx("impactframe")) { cells.Add(fx.Render(scene, w, h, 3 / 30.0)); labels.Add("kare 3 (bitti)"); }
            K2Grid(Path.Combine(K2Dir(), "impactframe.png"), labels, cells, w, h);
        }

        private static bool K2CenterSame(byte[] a, byte[] b, int w, int h, int radius)
        {
            for (int y = h / 2 - radius; y <= h / 2 + radius; y++)
                for (int x = w / 2 - radius; x <= w / 2 + radius; x++)
                {
                    if ((x - w / 2) * (x - w / 2) + (y - h / 2) * (y - h / 2) > radius * radius) continue;
                    int o = (y * w + x) * 4;
                    if (a[o] != b[o] || a[o + 1] != b[o + 1] || a[o + 2] != b[o + 2]) return false;
                }
            return true;
        }

        /// <summary>İki sütunlu temas sayfası; hücre 480×270.</summary>
        private static void K2Grid(string path, List<string> labels, List<byte[]> cells, int w, int h)
        {
            const int cw = 480, ch = 270;
            int rows = (cells.Count + 1) / 2;
            using (var sheet = new SKBitmap(cw * 2 + 8, rows * (ch + 6)))
            using (var c = new SKCanvas(sheet))
            using (var font = new SKFont(SKTypeface.Default, 18))
            using (var p = new SKPaint { IsAntialias = true, Color = SKColors.White })
            using (var back = new SKPaint { Color = new SKColor(0, 0, 0, 190) })
            {
                c.Clear(new SKColor(120, 120, 130));
                for (int i = 0; i < cells.Count; i++)
                    using (var bmp = NewBitmap(w, h))
                    {
                        Marshal.Copy(cells[i], 0, bmp.GetPixels(), w * h * 4);
                        var dst = SKRect.Create((i % 2) * (cw + 8), (i / 2) * (ch + 6), cw, ch);
                        using (var img = SKImage.FromBitmap(bmp))
                            c.DrawImage(img, new SKRect(0, 0, w, h), dst, new SKSamplingOptions(SKCubicResampler.Mitchell), null);
                        c.DrawRect(dst.Left, dst.Top, font.MeasureText(labels[i]) + 12, 24, back);
                        c.DrawText(labels[i], dst.Left + 6, dst.Top + 18, font, p);
                    }
                SavePng(sheet, path);
            }
        }

        // ---------------------------------------------------------------- B. renk kayması vuruşu

        /// <summary>Gri zeminde x = lineX'te 5 px beyaz dikey çizgi.</summary>
        private static byte[] K2Line(int w, int h, int lineX)
        {
            return K1Image(w, h, (x, y) => Math.Abs(x - lineX) <= 2 ? SKColors.White : new SKColor(60, 60, 60));
        }

        /// <summary>Orta satırda çizginin verilen kanaldaki ağırlık merkezi − gerçek yeri (piksel).</summary>
        private static double K2Disp(byte[] f, int w, int h, int lineX, int channel)
        {
            double sum = 0, pos = 0;
            for (int x = Math.Max(0, lineX - 60); x < Math.Min(w, lineX + 60); x++)
            {
                double v = f[((h / 2) * w + x) * 4 + channel] - 60;
                if (v <= 2) continue;
                sum += v; pos += v * x;
            }
            return pos / sum - lineX;
        }

        private static void K2RgbHit()
        {
            Console.WriteLine("  -- K1-2 B renk kayması vuruşu");
            var d = Descriptor("rgbhit");
            Check("K2 rgbhit: kategori Darbe, ad 'Renk kayması (vuruş)', Kayma 0–1,5 (%)", d.Meta.Category == "Darbe" && d.Meta.Name == "Renk kayması (vuruş)" && d.Params.Any(p => p.Name == "shift"));
            const int w = 1280, h = 360;
            const int right = 1100, mid = 640;
            byte[] lr = K2Line(w, h, right), lm = K2Line(w, h, mid);
            using (var fx = new K1Fx("rgbhit"))
            {
                var disp = Enumerable.Range(0, 8).Select(f => Math.Abs(K2Disp(fx.Render(lr, w, h, f / 30.0), w, h, right, 2)) * 100.0 / w).ToArray();
                Console.WriteLine("    TABLO kırmızı kayması (genişliğin %'si, kare 0–7): " + string.Join(" ", disp.Select(v => F(v, "0.00"))));
                Check("K2 rgbhit: tepe ilk karede, genişliğin %" + F(disp[0], "0.00") + "'i (0,3–1,5)", disp[0] >= disp.Max() - 1e-9 && disp[0] >= 0.3 && disp[0] <= 1.5);
                Check("K2 rgbhit: ≤ 6 karede toparlanır (kare 6–11 girdiyle bayt bayt aynı)", Enumerable.Range(6, 6).All(f => fx.Render(lr, w, h, f / 30.0).SequenceEqual(lr)));
                byte[] o = fx.Render(lr, w, h, 0);
                double r = K2Disp(o, w, h, right, 2), g = K2Disp(o, w, h, right, 1), b = K2Disp(o, w, h, right, 0);
                Check("K2 rgbhit: kırmızı ve mavi zıt yöne, yeşil ters yönde küçük pay (R " + F(r, "0.0") + " / G " + F(g, "0.0") + " / B " + F(b, "0.0") + " px)",
                    r * b < 0 && r * g < 0 && Math.Abs(g) < Math.Abs(r) * 0.5 && Math.Abs(g) > 0.5);
                byte[] gray = K1Image(w, h, (x, y) => new SKColor(128, 128, 128));
                Check("K2 rgbhit: düz gri alanda renk kaçağı yok (tepe karede bayt bayt girdi)", fx.Render(gray, w, h, 0).SequenceEqual(gray));
                Check("bilerek-boz: çizgili görüntü aynı kontrolde KALIR (girdi ≠ çıktı)", !o.SequenceEqual(lr));
                Check("K2 rgbhit: aynı girdi iki kez bayt bayt aynı", o.SequenceEqual(fx.Render(lr, w, h, 0)));
            }
            using (var fx = new K1Fx("rgbhit", "\"radial\":1", GoldenSeed, 3000))
            {
                double edge = Math.Abs(K2Disp(fx.Render(lr, w, h, 0), w, h, right, 2)), center = Math.Abs(K2Disp(fx.Render(lm, w, h, 0), w, h, mid, 2));
                Check("K2 rgbhit: radyal payı 1 → merkez temiz (" + F(center, "0.0") + " px), kenar güçlü (" + F(edge, "0.0") + " px)", center < 0.6 && edge > 5);
            }
            byte[] scene = G52Scene(K1W, K1H, false);
            using (var zero = new K1Fx("rgbhit", "\"shift\":0", GoldenSeed, 3000))
                Check("K2 rgbhit: kayma 0 → bayt bayt girdi (zarf tepede)", zero.Render(scene, K1W, K1H, 0).SequenceEqual(scene) && zero.Render(scene, K1W, K1H, 0.1).SequenceEqual(scene));
            using (var fx = new K1Fx("rgbhit", "\"shift\":1.5", GoldenSeed, 3000))
            {
                byte[] flat = K1Image(K1W, K1H, (x, y) => new SKColor(90, 150, 200));
                Check("K2 rgbhit: ayna kenar — düz renkte kenarlar dahil bayt bayt aynı (siyah kenar yok)", fx.Render(flat, K1W, K1H, 0).SequenceEqual(flat));
            }

            // kanıt: eski rgbsplit | yeni, kare 0–6
            var times = new[] { 0, 1, 2, 3, 4, 6 };
            byte[] sc = K1Scene(K1W, K1H, false);
            var left = new List<byte[]>(); var rightCells = new List<byte[]>();
            using (var old = new K1Fx("rgbsplit"))
            using (var nw = new K1Fx("rgbhit"))
                foreach (int f in times) { left.Add(old.Render(sc, K1W, K1H, f / 30.0)); rightCells.Add(nw.Render(sc, K1W, K1H, f / 30.0)); }
            K1Sheet(Path.Combine(K2Dir(), "rgbhit.png"), "ESKİ rgbsplit", "YENİ rgbhit", times.Select(t => "kare " + t).ToArray(), left, rightCells, K1W, K1H);
        }

        // ---------------------------------------------------------------- C. ışık süpürmesi (geçiş)

        private static double K2Luma(byte[] f, int i) { return 0.0722 * f[i] + 0.7152 * f[i + 1] + 0.2126 * f[i + 2]; }

        /// <summary>Girdilerde beyaz olmayıp çıktıda beyaza yakın (parlaklık ≥ 230) olan piksellerin yüzdesi.</summary>
        private static double K2WhitePct(byte[] output, byte[] from, byte[] to)
        {
            int n = 0;
            for (int i = 0; i < output.Length; i += 4)
                if (K2Luma(output, i) >= 230 && K2Luma(from, i) < 230 && K2Luma(to, i) < 230) n++;
            return 100.0 * n / (output.Length / 4);
        }

        /// <summary>Orta satırda yan yana iki piksel arasındaki en büyük kanal farkı (sert dikiş ölçüsü).</summary>
        private static int K2MaxStep(byte[] f, int w, int h)
        {
            int worst = 0;
            for (int x = 1; x < w; x++)
                for (int c = 0; c < 3; c++)
                {
                    int o = ((h / 2) * w + x) * 4 + c;
                    worst = Math.Max(worst, Math.Abs(f[o] - f[o - 4]));
                }
            return worst;
        }

        private static void K2Sweep()
        {
            Console.WriteLine("  -- K1-2 C ışık süpürmesi");
            var be = MyProject.Effects.BuiltInTransitions.LoadAll().FirstOrDefault(e => e.Code == "lightsweep");
            Check("K2 lightsweep: yerleşik geçiş, ad 'Işık süpürmesi', yön seçilir (Sağa|Sola|Aşağı|Yukarı)",
                be != null && be.Descriptor.IsTransition && be.Descriptor.Meta.Name == "Işık süpürmesi" &&
                be.Descriptor.Params.First(p => p.Name == "dir").Choices.SequenceEqual(new[] { "Sağa", "Sola", "Aşağı", "Yukarı" }));

            const int w = K1W, h = K1H;
            byte[] a = G52Scene(w, h, false), b = G52Scene(w, h, true);
            Check("K2 lightsweep: uçlara yakın (0,01 / 0,99) çıkan/giren klibe çok yakın",
                MeanAbsDiffRgb(K1Transition("lightsweep", a, b, w, h, 0.01), a) < 3 && MeanAbsDiffRgb(K1Transition("lightsweep", a, b, w, h, 0.99), b) < 3);
            Check("K2 lightsweep: aynı girdi iki kez bayt bayt aynı", K1Transition("lightsweep", a, b, w, h, 0.45).SequenceEqual(K1Transition("lightsweep", a, b, w, h, 0.45)));
            Check("K2 lightsweep: dört yön birbirinden farklı", Enumerable.Range(0, 4).Select(k => Sha(K1Transition("lightsweep", a, b, w, h, 0.35, "\"dir\":" + k))).Distinct().Count() == 4);

            byte[] red = K1Image(w, h, (x, y) => new SKColor(170, 30, 40)), blue = K1Image(w, h, (x, y) => new SKColor(30, 50, 170));
            byte[] mid = K1Transition("lightsweep", red, blue, w, h, 0.5, "\"tilt\":0");
            bool intact = true;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double u = (x + 0.5) / w;
                    if (Math.Abs(u - 0.5) <= 0.201) continue;                       // bandın içi (yarı en 0,2)
                    int o = (y * w + x) * 4;
                    byte[] want = u < 0.5 ? blue : red;
                    intact &= mid[o] == want[o] && mid[o + 1] == want[o + 1] && mid[o + 2] == want[o + 2];
                }
            Check("K2 lightsweep: band dışında iki klip de bayt bayt bozulmamış (arkada giren, önde çıkan)", intact);
            int step = K2MaxStep(mid, w, h), hard = K2MaxStep(K1Image(w, h, (x, y) => x < w / 2 ? new SKColor(30, 50, 170) : new SKColor(170, 30, 40)), w, h);
            Check("K2 lightsweep: kesme bandın altında gizli (orta satırda en büyük komşu farkı " + step + " ≤ 24)", step <= 24);
            Check("bilerek-boz: ışıksız sert kesme aynı ölçümde KALIR (fark " + hard + ")", hard > 24);

            // flaş güvenliği: en geniş band, tam güç, dört yön, siyah / gri / gerçek sahne
            byte[] black = K1Image(w, h, (x, y) => SKColors.Black), gray = K1Image(w, h, (x, y) => new SKColor(150, 150, 150));
            double worstDefault = 0, worstMax = 0;
            foreach (byte[][] pair in new[] { new[] { black, black }, new[] { gray, gray }, new[] { a, b } })
                for (int k = 0; k <= 50; k++)
                {
                    worstDefault = Math.Max(worstDefault, K2WhitePct(K1Transition("lightsweep", pair[0], pair[1], w, h, k / 50.0), pair[0], pair[1]));
                    if (k % 5 != 0) continue;
                    foreach (int dir in new[] { 0, 1, 2, 3 })
                        worstMax = Math.Max(worstMax, K2WhitePct(K1Transition("lightsweep", pair[0], pair[1], w, h, k / 50.0, "\"width\":0.6,\"strength\":1,\"dir\":" + dir), pair[0], pair[1]));
                }
            Console.WriteLine("    TABLO tepe beyazlık alanı: varsayılan %" + F(worstDefault, "0.0") + ", en geniş ayar %" + F(worstMax, "0.0"));
            Check("K2 lightsweep: tepe beyazlık alanı ≤ %25 (varsayılan %" + F(worstDefault, "0.0") + ", en geniş %" + F(worstMax, "0.0") + ")", worstDefault > 1 && worstDefault <= 25 && worstMax <= 25);
            double dip = K2WhitePct(K1Transition("dipwhite", gray, gray, w, h, 0.5), gray, gray);
            Check("bilerek-boz: 'dipwhite' (flaşla geçiş) aynı beyazlık ölçümünde KALIR (%" + F(dip, "0") + ")", dip > 25);

            // kanıt: iki ayar, sekiz an
            var prs = new[] { 0.1, 0.25, 0.4, 0.5, 0.6, 0.75, 0.9 };
            byte[] sa = K1Scene(w, h, false), sb = K1Scene(w, h, true);
            K1Sheet(Path.Combine(K2Dir(), "lightsweep.png"), "varsayılan (Sağa, eğik)", "Aşağı, dar, eğimsiz",
                prs.Select(t => "%" + F(t * 100, "0")).ToArray(),
                prs.Select(t => K1Transition("lightsweep", sa, sb, w, h, t)).ToList(),
                prs.Select(t => K1Transition("lightsweep", sa, sb, w, h, t, "\"dir\":2,\"tilt\":0,\"width\":0.25")).ToList(), w, h);

            double ms = G52TransitionMs("lightsweep", G52Scene(1920, 1080, false), G52Scene(1920, 1080, true));
            Console.WriteLine("    TABLO lightsweep  " + F(ms, "0") + " ms");
            Check("K2 hız lightsweep ≤ 100 ms (strict kapı; ölçülen " + F(ms, "0") + ")", Environment.GetEnvironmentVariable("VFX_PERF_STRICT") != "1" || ms <= 100);
        }

        // ---------------------------------------------------------------- altın, hız

        private static byte[] K2GoldenFrameOf(string code)
        {
            byte[] a = G52Scene(GW, GH, false);
            if (K2Transitions.Contains(code)) return K1Transition(code, a, G52Scene(GW, GH, true), GW, GH, 0.45);
            using (var fx = new K1Fx(code, code == "impactframe" ? "\"rays\":0.6" : null)) return fx.Render(a, GW, GH, 0);
        }

        private static void K2Golden()
        {
            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden");
            foreach (string code in K2Codes.Concat(K2Transitions))
            {
                byte[] got = K2GoldenFrameOf(code);
                if (_updateGolden && (_goldenOnly == null || _goldenOnly.Contains(code)))
                {
                    Directory.CreateDirectory(runDir);
                    K1SaveRaw(got, GW, GH, Path.Combine(FindRepoRoot(), "tools", "EffectsSandbox", "golden", code + ".png"));
                    K1SaveRaw(got, GW, GH, Path.Combine(runDir, code + ".png"));
                }
                string gp = Path.Combine(runDir, code + ".png");
                if (!File.Exists(gp)) { Check("K2 " + code + ": altın kare yok", false, "--update-golden ile üretin"); continue; }
                double ratio = GoldenMatchRatio(LoadPngBytes(gp), got);
                Check("K2 " + code + ": altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= GoldenMinRatio);
            }
        }

        private static void K2Speed()
        {
            Console.WriteLine("  -- K1-2 hız (1080p, CPU, ms/kare: 3 turun en iyisi)");
            byte[] a = G52Scene(1920, 1080, false);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            var o = new byte[a.Length];
            var cases = new[]
            {
                new { Code = "impactframe", Prm = "\"kind\":0,\"rays\":0.7" },
                new { Code = "impactframe", Prm = "\"kind\":1,\"rays\":0.7" },
                new { Code = "impactframe", Prm = "\"kind\":3" },
                new { Code = "rgbhit", Prm = "\"shift\":1.5,\"radial\":0.5" },
            };
            foreach (var cs in cases)
            {
                double best = double.MaxValue;
                using (var fx = new K1Fx(cs.Code, cs.Prm, GoldenSeed, 3000))
                {
                    fx.Render(a, 1920, 1080, 0);
                    for (int rep = 0; rep < 3; rep++)
                    {
                        var sw = Stopwatch.StartNew();
                        for (int i = 0; i < 6; i++) { byte[] unused = fx.Render(a, 1920, 1080, i / 60.0); }
                        best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 6);
                    }
                }
                Console.WriteLine("    TABLO " + cs.Code.PadRight(12) + cs.Prm.PadRight(24) + F(best, "0") + " ms");
                Check("K2 hız " + cs.Code + " {" + cs.Prm + "} ≤ 100 ms (strict kapı; ölçülen " + F(best, "0") + ")", !strict || best <= 100);
            }
        }
    }
}
