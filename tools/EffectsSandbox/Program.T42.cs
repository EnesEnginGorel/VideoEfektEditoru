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
    /// T4-2: streak ve bokehkure cilası, rimlight (Kenar ışığı), glow "yalnız küçük kaynaklar".
    /// Kanıt sayfaları: %TEMP%\EffectsSandbox\t4_2. T42_OLD_DIR verilirse (eski .sksl dosyaları) eski | yeni sayfaları da çizilir.
    /// </summary>
    internal static partial class Program
    {
        private static string T42Dir()
        {
            string dir = Path.Combine(_work, "t4_2");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void StepT42All()
        {
            T42Streak();
            T42Bokeh();
            T42Rim();
            T42Glow();
            T42Golden();
            T42Speed();
            T42Sheets();
        }

        private static string T42Params(EffectDescriptor d, EffectStyle s)
        {
            return s == null ? null : s.ParamsJson(d).ToString().Trim().TrimStart('{').TrimEnd('}');
        }

        /// <summary>Verilen metinden derlenen efekti (ya da üreticiyi) tek kare çizer.</summary>
        private static byte[] T42Render(string sksl, byte[] input, int w, int h, string paramsJson, double t)
        {
            EffectDescriptor d = EffectDescriptor.Parse(sksl).Descriptor;
            CompileResult c = EffectCompiler.Compile(sksl);
            if (!c.Success) throw new InvalidOperationException("derlenemedi: " + c.RawError);
            using (CompiledEffect fx = c.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(G59Instance(fx, d, paramsJson == null ? null : "{" + paramsJson + "}", 1234));
                var o = new byte[input.Length];
                chain.Render(input, o, w, h, t);
                return o;
            }
        }

        /// <summary>
        /// Tek küçük lambadan sağa ve sola giden satırdaki yerel tepe sayısı (kaynak kenarından uca; 2 basamaktan küçük titreşim sayılmaz)
        /// ve kaynak yanındaki / uzaktaki dikey kalınlık (satır farkının yarı tepe genişliği).
        /// </summary>
        private static int T42Bumps(byte[] input, byte[] output, int w, int row, int from, int to)
        {
            int dir = to > from ? 1 : -1, peaks = 0;
            int low = int.MaxValue;
            bool rising = false;
            int high = 0;
            for (int x = from; x != to; x += dir)
            {
                int o = (row * w + x) * 4;
                int v = output[o] - input[o] + output[o + 1] - input[o + 1] + output[o + 2] - input[o + 2];
                if (!rising)
                {
                    if (v < low) low = v;
                    else if (v > low + 6) { rising = true; high = v; }
                }
                else
                {
                    if (v > high) high = v;
                    else if (v < high - 6) { peaks++; rising = false; low = v; }
                }
            }
            return peaks + (rising ? 1 : 0);
        }

        private static int T42Thickness(byte[] input, byte[] output, int w, int x, int row)
        {
            var d = new int[121];
            for (int k = 0; k < d.Length; k++)
            {
                int o = ((row - 60 + k) * w + x) * 4;
                d[k] = Math.Max(0, output[o] - input[o] + output[o + 1] - input[o + 1] + output[o + 2] - input[o + 2]);
            }
            int max = d.Max();
            return max == 0 ? 0 : d.Count(v => v * 5 >= max);   // tepenin beşte birinden parlak satır sayısı
        }

        private static void T42Streak()
        {
            Console.WriteLine("  -- T4-2 A anamorfik çizgi");
            const int w = 1920, h = 1080, lx = 960, ly = 540;
            byte[] lamp = K1Image(w, h, (x, y) => (x - lx) * (x - lx) + (y - ly) * (y - ly) <= 100 ? SKColors.White : new SKColor(24, 24, 30));
            EffectDescriptor d = Descriptor("streak");
            foreach (EffectStyle s in new EffectStyle[] { null }.Concat(d.Styles))
            {
                string name = s == null ? "varsayılan" : s.Name;
                using (var fx = new K1Fx("streak", T42Params(d, s), GoldenSeed, 3000))
                {
                    byte[] o = fx.Render(lamp, w, h, 1.0);
                    int right = T42Bumps(lamp, o, w, ly, lx + 16, w - 1), left = T42Bumps(lamp, o, w, ly, lx - 16, 0);
                    int near = T42Thickness(lamp, o, w, lx + 40, ly), far = T42Thickness(lamp, o, w, lx + 200, ly);
                    Console.WriteLine("    TABLO " + name.PadRight(14) + " yerel tepe sağ " + right + " sol " + left + " · kalınlık kaynakta " + near + " px, 200 px ötede " + far + " px");
                    Check("T42 streak " + name + ": kaynaktan uca yerel tepe yok (sağ " + right + ", sol " + left + ")", right == 0 && left == 0);
                    Check("T42 streak " + name + ": uca doğru incelir (" + near + " → " + far + " px)", far > 0 && far < near);
                }
            }
            // koruma sökülünce ölçüm KALDI vermeli: ikinci aşama 6 yerine 14 adım atlarsa arada boşluk kalır → boncuk
            string sksl = BuiltInEffects.LoadAll().First(e => e.Code == "streak").Sksl;
            byte[] gappy = T41Variant(sksl, lamp, w, h, "float2(6.0 * float(k), 0.0)", "float2(14.0 * float(k), 0.0)");
            int bumps = T42Bumps(lamp, gappy, w, ly, lx + 16, w - 1);
            Check("bilerek-boz: streak yayma adımları arasında boşluk bırakılınca boncuk ölçümü tepe bulur (" + bumps + " > 0)", bumps > 0);
            byte[] day = K1Scene(w, h, false);
            using (var fx = new K1Fx("streak", null, GoldenSeed, 3000))
            {
                byte[] o = fx.Render(day, w, h, 1.0);
                int worst = 0;
                int at = 0;
                for (int i = 0; i < o.Length; i++) if (Math.Abs(o[i] - day[i]) > worst) { worst = Math.Abs(o[i] - day[i]); at = i / 4; }
                Console.WriteLine("    gündüz en büyük fark yeri: x " + at % w + ", y " + at / w);
                if (worst > 4) K2Grid(Path.Combine(T42Dir(), "gunduz_hata.png"), new List<string> { "girdi", "çıktı" }, new List<byte[]> { day, o }, w, h);
                Check("T42 streak: gündüz sahnesinde (yazı, yol çizgisi, pencere) varsayılan ayarla çizgi yok (en büyük fark " + worst + " ≤ 4)", worst <= 4);
            }
        }

        /// <summary>Katman düz beyazın üstüne konunca en koyu pikselin parlaklığı: düşükse diskler beyazda kirli leke gibi durur.</summary>
        private static double T42WhiteDirt(byte[] layer)
        {
            byte[] white = Enumerable.Repeat((byte)255, layer.Length).ToArray();
            byte[] o = T41Over(white, layer);
            double worst = 1;
            for (int i = 0; i < o.Length; i += 4) worst = Math.Min(worst, G82Luma(o, i));
            return worst;
        }

        private static void T42Bokeh()
        {
            Console.WriteLine("  -- T4-2 B bokeh cilası (640×360)");
            const int w = 640, h = 360;
            EffectDescriptor d = G59D("bokehkure");
            foreach (EffectStyle s in new EffectStyle[] { null }.Concat(d.Styles))
            {
                string name = s == null ? "varsayılan" : s.Name;
                string prm = s == null ? null : s.ParamsJson(d).ToString().Trim().TrimStart('{').TrimEnd('}');
                double dirt = T42WhiteDirt(T42Render(d.Sksl, new byte[w * h * 4], w, h, prm, 1.0));
                Check("T42 bokehkure " + name + ": beyaz yüzeyin üstünde kirli leke yok (en koyu piksel " + F(dirt, "0.00") + " ≥ 0.60)", dirt >= 0.6);
            }
            byte[] muddy = T42Render(d.Sksl.Replace("float3 c = mix(col, float3(1.0), 0.06 + 0.5 * ring);", "float3 c = col * 0.25;"), new byte[w * h * 4], w, h, null, 1.0);
            double bad = T42WhiteDirt(muddy);
            Check("bilerek-boz: bokehkure diskleri koyu renge boyanınca leke ölçümü düşer (" + F(bad, "0.00") + " < 0.60)", bad < 0.6);
        }

        /// <summary>Saydam zeminde opak gri daire (arka planı kaldırılmış figür gibi), önçarpımlı BGRA.</summary>
        private static byte[] T42Cutout(int w, int h)
        {
            var f = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    if ((x - w / 2) * (x - w / 2) + (y - h / 2) * (y - h / 2) <= h * h / 16) { f[i] = f[i + 1] = f[i + 2] = 90; f[i + 3] = 255; }
                }
            return f;
        }

        private static int T42Diff(byte[] a, byte[] b, int w, int x, int y)
        {
            int i = (y * w + x) * 4;
            return Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
        }

        private static int T42Worst(byte[] a, byte[] b)
        {
            int worst = 0;
            for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
            return worst;
        }

        private static void T42Rim()
        {
            Console.WriteLine("  -- T4-2 C kenar ışığı (1280×720)");
            const int w = 1280, h = 720, r = h / 4, cx = w / 2, cy = h / 2;
            EffectDescriptor d = Descriptor("rimlight");
            Check("T42 rimlight: yerleşik efekt 'Kenar ışığı', 3 hazır stil", d.Meta.Name == "Kenar ışığı" && d.Styles.Count == 3);
            string sksl = BuiltInEffects.LoadAll().First(e => e.Code == "rimlight").Sksl;
            byte[] disc = K1Image(w, h, (x, y) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r ? new SKColor(200, 200, 200) : new SKColor(30, 30, 34));
            byte[] flat = K1Image(w, h, (x, y) => new SKColor(128, 140, 150));
            byte[] ramp = K1Image(w, h, (x, y) => { byte v = (byte)(x * 255 / w); return new SKColor(v, v, v); });
            byte[] noise = K1Image(w, h, (x, y) => { int n = (int)(((uint)(x * 73856093) ^ (uint)(y * 19349663)) >> 7) % 41 - 20; byte v = (byte)(120 + n); return new SKColor(v, v, v); });
            byte[] cut = T42Cutout(w, h);
            using (var fx = new K1Fx("rimlight", "\"angleDeg\":0", GoldenSeed, 3000))
            {
                byte[] od = fx.Render(disc, w, h, 1.0), oc = fx.Render(cut, w, h, 1.0);
                int lit = T42Diff(disc, od, w, cx + r - 5, cy), dark = T42Diff(disc, od, w, cx - r + 5, cy);
                int litA = T42Diff(cut, oc, w, cx + r - 5, cy), darkA = T42Diff(cut, oc, w, cx - r + 5, cy);
                int fw = T42Worst(flat, fx.Render(flat, w, h, 1.0)), rw = T42Worst(ramp, fx.Render(ramp, w, h, 1.0)), nw = T42Worst(noise, fx.Render(noise, w, h, 1.0));
                Console.WriteLine("    TABLO opak daire: ışık yanı " + lit + ", karşı yan " + dark + " · saydam klip: ışık yanı " + litA + ", karşı yan " + darkA + " · düz " + fw + ", yumuşak geçiş " + rw + ", gürültü(±20) " + nw);
                Check("T42 rimlight: opak karede ışık yönündeki kenar ışır (" + lit + " ≥ 40), karşı kenar ışımaz (" + dark + " ≤ 3)", lit >= 40 && dark <= 3);
                Check("T42 rimlight: saydam klipte alfadan çalışır (" + litA + " ≥ 40; karşı kenar " + darkA + " ≤ 3)", litA >= 40 && darkA <= 3);
                Check("T42 rimlight: düz alan, yumuşak geçiş ve gürültüde ışık yok (" + fw + ", " + rw + ", " + nw + " ≤ 1)", fw <= 1 && rw <= 1 && nw <= 1);
                byte[] two = T42Cutout(w, h);                        // saydam figürün İÇİNDE açık | koyu sınır
                for (int y = cy - 60; y < cy + 60; y++)
                    for (int x = cx - 60; x < cx; x++) { int i = (y * w + x) * 4; two[i] = two[i + 1] = two[i + 2] = 230; }
                byte[] ot = fx.Render(two, w, h, 1.0);
                Check("T42 rimlight: saydam klipte figürün iç sınırı ışımaz (" + T42Diff(two, ot, w, cx - 5, cy) + " ≤ 3)", T42Diff(two, ot, w, cx - 5, cy) <= 3);
                bool alphaSame = true;
                for (int i = 3; i < cut.Length; i += 4) alphaSame &= cut[i] == oc[i];
                Check("T42 rimlight: alfa değişmez (saydam yer saydam kalır)", alphaSame);
                Check("T42 rimlight: aynı girdi iki kez bayt bayt aynı", od.SequenceEqual(fx.Render(disc, w, h, 1.0)));
            }
            int leak = T42Worst(noise, T41Variant(sksl, noise, w, h, "smoothstep(sens, sens + 0.12, (v.x - o.x) * side)", "clamp((v.x - o.x) * side * 8.0, 0.0, 1.0)"));
            Check("bilerek-boz: rimlight eşiği sökülünce gürültü de ışır (fark " + leak + " > 1)", leak > 1);
            using (var fx = new K1Fx("rimlight", "\"angleDeg\":0,\"kind\":1", GoldenSeed, 3000))
            {
                byte[] sil = K1Image(w, h, (x, y) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r ? new SKColor(20, 20, 20) : new SKColor(170, 190, 220));
                byte[] os = fx.Render(sil, w, h, 1.0);
                Check("T42 rimlight: 'Koyu figür' siluetin İÇ kenarını aydınlatır (" + T42Diff(sil, os, w, cx + r - 5, cy) + " ≥ 40, dışı " + T42Diff(sil, os, w, cx + r + 60, cy) + " ≤ 3)",
                    T42Diff(sil, os, w, cx + r - 5, cy) >= 40 && T42Diff(sil, os, w, cx + r + 60, cy) <= 3);
            }
            using (var fx = new K1Fx("rimlight", "\"intensity\":0", GoldenSeed, 3000))
                Check("T42 rimlight: şiddet 0 → kare bayt bayt aynı", fx.Render(disc, w, h, 1.0).SequenceEqual(disc));
        }

        /// <summary>Kaynağın merkezinden sağa 'gap' px ötedeki parıltı (yeşil kanalda artış).</summary>
        private static int T42Halo(byte[] input, byte[] output, int w, int x, int y)
        {
            int i = (y * w + x) * 4 + 1;
            return output[i] - input[i];
        }

        private static void T42Glow()
        {
            Console.WriteLine("  -- T4-2 D glow: yalnız küçük kaynaklar (1280×720)");
            const int w = 1280, h = 720;
            // küçük lamba (16 px), orta disk (çap 120 px) ve geniş tabela (300×200)
            byte[] scene = K1Image(w, h, (x, y) =>
                (x - 200) * (x - 200) + (y - 360) * (y - 360) <= 64 || (x - 520) * (x - 520) + (y - 360) * (y - 360) <= 3600 ||
                (x >= 850 && x < 1150 && y >= 260 && y < 460) ? SKColors.White : new SKColor(24, 24, 28));
            byte[] off, zero, on;
            using (var fx = new K1Fx("glow", null, GoldenSeed, 3000)) off = fx.Render(scene, w, h, 1.0);
            using (var fx = new K1Fx("glow", "\"smallSize\":0", GoldenSeed, 3000)) zero = fx.Render(scene, w, h, 1.0);
            using (var fx = new K1Fx("glow", "\"smallSize\":60", GoldenSeed, 3000)) on = fx.Render(scene, w, h, 1.0);
            int lampOff = T42Halo(scene, off, w, 216, 360), lampOn = T42Halo(scene, on, w, 216, 360);
            int discOff = T42Halo(scene, off, w, 590, 360), discOn = T42Halo(scene, on, w, 590, 360);
            int signOff = T42Halo(scene, off, w, 1160, 360), signOn = T42Halo(scene, on, w, 1160, 360);
            Console.WriteLine("    TABLO parıltı artışı (kapalı → 60 px): lamba 16 px " + lampOff + " → " + lampOn + " · disk 120 px " + discOff + " → " + discOn + " · tabela 300×200 " + signOff + " → " + signOn);
            Check("T42 glow: varsayılan (0) ile verilmemiş ayar bayt bayt aynı", off.SequenceEqual(zero));
            Check("T42 glow: küçük lamba süzgeç açıkken de parlar (" + lampOn + " ≥ " + lampOff + " × 0.7)", lampOn > 0 && lampOn >= lampOff * 0.7);
            Check("T42 glow: büyük disk ve geniş tabela süzgeçle parlamaz (" + discOn + ", " + signOn + " ≤ 3; kapalıyken " + discOff + ", " + signOff + ")", discOn <= 3 && signOn <= 3 && discOff > 10 && signOff > 10);
            // kapalıyken eski shader ile bayt bayt aynı: yeni satırlar sökülerek eski hali kurulur
            string sksl = BuiltInEffects.LoadAll().First(e => e.Code == "glow").Sksl.Replace("\r\n", "\n");
            byte[] old = T41Variant(sksl, scene, w, h, "w *= 1.0 - smoothstep(0.12, 0.35, float(area.eval(p).g));", "");
            byte[] oldDef = T42Render(sksl.Replace("if (smallSize > 0.0) {", "if (false) {"), scene, w, h, null, 1.0);
            byte[] newDef = T42Render(sksl, scene, w, h, null, 1.0);
            string oldDir = Environment.GetEnvironmentVariable("T42_OLD_DIR");
            if (!string.IsNullOrEmpty(oldDir))
                Check("T42 glow: kapalıyken BU SABAHKİ glow ile bayt bayt aynı (gerçek eski dosya)", newDef.SequenceEqual(T42Render(File.ReadAllText(Path.Combine(oldDir, "glow.sksl")), scene, w, h, null, 1.0)) &&
                    T42Render(sksl, scene, w, h, "\"keepAreas\":1", 1.0).SequenceEqual(T42Render(File.ReadAllText(Path.Combine(oldDir, "glow.sksl")), scene, w, h, "\"keepAreas\":1", 1.0)));
            Check("T42 glow: süzgeç kapalıyken boyut kodu görüntüye dokunmaz (bayt bayt)", newDef.SequenceEqual(oldDef));
            Check("bilerek-boz: glow boyut kıskacı sökülünce geniş tabela yine parlar", !on.SequenceEqual(old) && T42Halo(scene, T42Render(sksl.Replace("w *= 1.0 - smoothstep(0.12, 0.35, float(area.eval(p).g));", ""), scene, w, h, "\"smallSize\":60", 1.0), w, 1160, 360) > 10);
        }

        private static void T42Golden()
        {
            byte[] got;
            using (var fx = new K1Fx("rimlight", null, GoldenSeed, 3000)) got = fx.Render(T42Portrait(GW, GH, false, false), GW, GH, 0.5);
            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden"), gp = Path.Combine(runDir, "rimlight.png");
            if (_updateGolden && (_goldenOnly == null || _goldenOnly.Contains("rimlight")))
            {
                Directory.CreateDirectory(runDir);
                K1SaveRaw(got, GW, GH, Path.Combine(FindRepoRoot(), "tools", "EffectsSandbox", "golden", "rimlight.png"));
                K1SaveRaw(got, GW, GH, gp);
            }
            if (!File.Exists(gp)) { Check("T42 rimlight: altın kare yok", false, "--update-golden rimlight ile üretin"); return; }
            double ratio = GoldenMatchRatio(LoadPngBytes(gp), got);
            Check("T42 rimlight: altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= GoldenMinRatio);
        }

        /// <summary>1080p CPU, ms/kare (5 turun en iyisi). T42_OLD_DIR varsa eski shader da aynı koşuda ölçülür.</summary>
        private static double T42Ms(string sksl, byte[] input, string prm = null)
        {
            EffectDescriptor d = EffectDescriptor.Parse(sksl).Descriptor;
            CompileResult c = EffectCompiler.Compile(sksl);
            using (CompiledEffect fx = c.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(G59Instance(fx, d, prm == null ? null : "{" + prm + "}", 1234));
                var o = new byte[input.Length];
                chain.Render(input, o, 1920, 1080, 0.5);
                double best = double.MaxValue;
                for (int rep = 0; rep < 5; rep++)
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    for (int i = 0; i < 4; i++) chain.Render(input, o, 1920, 1080, 1.0 + i / 30.0);
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 4);
                }
                return best;
            }
        }

        private static void T42Speed()
        {
            string od = Environment.GetEnvironmentVariable("T42_OLD_DIR");
            string gl = BuiltInEffects.LoadAll().First(e => e.Code == "glow").Sksl;
            Console.WriteLine("    TABLO glow " + F(T42Ms(gl, G52Scene(1920, 1080, false)), "0") + " ms, süzgeç 60 px " + F(T42Ms(gl, G52Scene(1920, 1080, false), "\"smallSize\":60"), "0") + " ms" +
                (string.IsNullOrEmpty(od) ? "" : " (eski " + F(T42Ms(File.ReadAllText(Path.Combine(od, "glow.sksl")), G52Scene(1920, 1080, false)), "0") + ")"));

            double rms = T42Ms(BuiltInEffects.LoadAll().First(e => e.Code == "rimlight").Sksl, G52Scene(1920, 1080, false));
            Console.WriteLine("    TABLO rimlight " + F(rms, "0") + " ms");
            Check("T42 hız rimlight ≤ 100 ms (strict kapı; ölçülen " + F(rms, "0") + ")", Environment.GetEnvironmentVariable("VFX_PERF_STRICT") != "1" || rms <= 100);

            var bok = G59D("bokehkure");
            double bms = T42Ms(bok.Sksl, new byte[1920 * 1080 * 4]);
            Console.WriteLine("    TABLO bokehkure " + F(bms, "0") + " ms");
            Check("T42 hız bokehkure ≤ 100 ms (strict kapı; ölçülen " + F(bms, "0") + ")", Environment.GetEnvironmentVariable("VFX_PERF_STRICT") != "1" || bms <= 100);

            Console.WriteLine("  -- T4-2 hız (1080p, CPU, ms/kare: 5 turun en iyisi)");
            byte[] night = T41Night(1920, 1080);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            string oldDir = Environment.GetEnvironmentVariable("T42_OLD_DIR");
            double ms = T42Ms(BuiltInEffects.LoadAll().First(e => e.Code == "streak").Sksl, night);
            Console.WriteLine("    TABLO streak " + F(ms, "0") + " ms" + (string.IsNullOrEmpty(oldDir) ? "" : " (eski " + F(T42Ms(File.ReadAllText(Path.Combine(oldDir, "streak.sksl")), night), "0") + ")"));
            Check("T42 hız streak ≤ 100 ms (strict kapı; ölçülen " + F(ms, "0") + ")", !strict || ms <= 100);
        }

        private static void T42Sheets()
        {
            T42RimSheet();
            T42GlowSheet();
            string oldDir = Environment.GetEnvironmentVariable("T42_OLD_DIR");
            if (string.IsNullOrEmpty(oldDir)) return;
            const int w = 960, h = 540;
            byte[] night = T41Night(w, h), day = K1Scene(w, h, false);
            string newStreak = BuiltInEffects.LoadAll().First(e => e.Code == "streak").Sksl;
            string oldStreak = File.ReadAllText(Path.Combine(oldDir, "streak.sksl"));
            EffectDescriptor st = Descriptor("streak");
            var left = new List<byte[]>(); var right = new List<byte[]>(); var rows = new List<string>();
            foreach (EffectStyle s in new EffectStyle[] { null }.Concat(st.Styles))
            {
                string prm = T42Params(st, s);
                left.Add(T42Render(oldStreak, night, w, h, prm == null ? null : prm, 1.0));
                right.Add(T42Render(newStreak, night, w, h, prm, 1.0));
                rows.Add(s == null ? "varsayılan" : s.Name);
            }
            left.Add(T42Render(oldStreak, day, w, h, null, 1.0)); right.Add(T42Render(newStreak, day, w, h, null, 1.0)); rows.Add("gündüz");
            K1Sheet(Path.Combine(T42Dir(), "streak.png"), "ESKİ streak", "YENİ streak", rows.ToArray(), left, right, w, h);

            string oldBokeh = File.ReadAllText(Path.Combine(oldDir, "bokehkure.sksl"));
            EffectDescriptor bok = G59D("bokehkure");
            left.Clear(); right.Clear(); rows.Clear();
            byte[] empty = new byte[w * h * 4];
            byte[] white = K1Image(w, h, (x, y) => x < w / 2 ? new SKColor(245, 245, 245) : new SKColor(30, 40, 60));
            foreach (var cs in new[] { new { Name = "Altın akşam", Bg = night }, new { Name = "Şehir gecesi", Bg = night }, new { Name = "Pastel rüya", Bg = night },
                new { Name = "varsayılan", Bg = night }, new { Name = "varsayılan", Bg = day }, new { Name = "Altın akşam", Bg = white }, new { Name = "varsayılan", Bg = (byte[])null } })
            {
                EffectStyle s = bok.Styles.FirstOrDefault(x => x.Name == cs.Name);
                string prm = s == null ? null : s.ParamsJson(bok).ToString().Trim().TrimStart('{').TrimEnd('}');
                byte[] a = T42Render(oldBokeh, empty, w, h, prm, 1.0), b = T42Render(bok.Sksl, empty, w, h, prm, 1.0);
                left.Add(cs.Bg == null ? a : T41Over(cs.Bg, a));
                right.Add(cs.Bg == null ? b : T41Over(cs.Bg, b));
                rows.Add(cs.Name + (cs.Bg == day ? " · gündüz" : cs.Bg == white ? " · beyaz | koyu" : cs.Bg == null ? " · yalnız katman" : " · gece"));
            }
            K1Sheet(Path.Combine(T42Dir(), "bokehkure.png"), "ESKİ bokeh", "YENİ bokeh", rows.ToArray(), left, right, w, h);
            Console.WriteLine("    kanıt sayfaları: " + T42Dir());
        }

        /// <summary>Stüdyo karesi: koyu degrade zeminde omuz-baş figürü (açık tenli, koyu giysili).</summary>
        private static byte[] T42Portrait(int w, int h, bool cutout, bool silhouette)
        {
            using (var bmp = NewBitmap(w, h))
            {
                using (var c = new SKCanvas(bmp))
                using (var p = new SKPaint { IsAntialias = true })
                {
                    c.Clear(cutout ? SKColors.Transparent : (silhouette ? new SKColor(150, 170, 200) : new SKColor(22, 24, 34)));
                    c.Scale(h / 360f, h / 360f);
                    p.Color = silhouette ? new SKColor(14, 14, 18) : new SKColor(96, 82, 120);
                    c.DrawOval(320, 370, 150, 130, p);
                    p.Color = silhouette ? new SKColor(14, 14, 18) : new SKColor(196, 150, 122);
                    c.DrawRect(296, 190, 48, 60, p);
                    c.DrawOval(320, 140, 68, 82, p);
                    p.Color = silhouette ? new SKColor(14, 14, 18) : new SKColor(74, 48, 40);
                    c.DrawOval(320, 92, 74, 46, p);
                }
                return ToBytes(bmp);
            }
        }

        private static void T42GlowSheet()
        {
            const int w = 960, h = 540;
            var cells = new List<byte[]>(); var labels = new List<string>();
            foreach (var cs in new[] { new { Src = T41Night(w, h), Label = "gece" }, new { Src = K1Scene(w, h, false), Label = "gündüz" } })
            {
                cells.Add(cs.Src); labels.Add(cs.Label + " · girdi");
                foreach (int size in new[] { 0, 30, 60, 120 })
                {
                    using (var fx = new K1Fx("glow", "\"radius\":60,\"intensity\":1.5,\"smallSize\":" + size, GoldenSeed, 3000)) cells.Add(fx.Render(cs.Src, w, h, 1.0));
                    labels.Add(size == 0 ? "süzgeç kapalı" : "yalnız küçük " + size + " px");
                }
            }
            K2Grid(Path.Combine(T42Dir(), "glow.png"), labels, cells, w, h);
        }

        private static void T42RimSheet()
        {
            const int w = 960, h = 540;
            EffectDescriptor d = Descriptor("rimlight");
            byte[] studio = T42Portrait(w, h, false, false), sil = T42Portrait(w, h, false, true), cut = T42Portrait(w, h, true, false), day = K1Scene(w, h, false);
            var cells = new List<byte[]>(); var labels = new List<string>();
            foreach (var cs in new[] { new { Src = studio, Label = "stüdyo" }, new { Src = sil, Label = "siluet" }, new { Src = cut, Label = "saydam klip (zemin siyah)" }, new { Src = day, Label = "gündüz" } })
            {
                cells.Add(cs.Src); labels.Add(cs.Label + " · girdi");
                foreach (EffectStyle s in new EffectStyle[] { null }.Concat(d.Styles))
                {
                    string prm = T42Params(d, s);
                    if (cs.Src == sil) prm = (prm == null ? "" : prm + ",") + "\"kind\":1";
                    using (var fx = new K1Fx("rimlight", prm, GoldenSeed, 3000)) cells.Add(fx.Render(cs.Src, w, h, 1.0));
                    labels.Add(s == null ? "varsayılan" : s.Name);
                }
            }
            K2Grid(Path.Combine(T42Dir(), "rimlight.png"), labels, cells, w, h);
        }
    }
}
