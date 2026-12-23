using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MyProject.Effects;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G102: look (bütün videonun görünümü), impactframe'in yeni ayarları (yumuşaklık, üçüncü renk, rengi koruyan ters) ve dört küçük glitch.
    /// Göz kontrolü: G102_GORSEL=&lt;PNG klasörü&gt; verilirse o klasördeki kareler %TEMP%\EffectsSandbox\g102 altına yan yana işlenir (kapı değildir).
    /// </summary>
    internal static partial class Program
    {
        internal static readonly string[] G102Codes = { "look", "cellglitch", "tear", "ghosttrail", "lightsweepfx" };
        private const int G102W = 640, G102H = 360;
        private const string G102Neutral = "\"shadowTint\":0,\"lightTint\":0,\"contrast\":1,\"saturation\":1,\"gamma\":1,\"bloom\":0,\"sharpness\":0,\"chroma\":0,\"grain\":0,\"vignette\":0";

        // impactframe'in G102 ÖNCESİ shader'ıyla üretilmiş özetler (4 karakter × ışınsız/ışınlı × Güç 1 ve 0,5; 640x360)
        private const string G102ImpactBaseline = "517ACA991F468CE55B71280ABAE1EB53";

        private static void StepG102All()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("G102_GORSEL"))) { G102Visual(); return; }
            G102Format();
            G102Common();
            G102Look();
            G102Impact();
            G102Glitches();
            G102Golden();
            G102Sheets();
        }

        private static string G102Dir()
        {
            string dir = Path.Combine(_work, "g102");
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Tek efekt, tek kare. holdMs verilirse zarf düz tepe (uEnv = 1). sksl verilirse kaynak onunla değiştirilir (bilerek-boz).</summary>
        private static byte[] G102Render(string code, string prm, byte[] input, int w, int h, double t = 0.0, float intensity = 1f, int holdMs = 3000, int seed = GoldenSeed, string sksl = null)
        {
            EffectDescriptor d = Descriptor(code);
            CompileResult r = EffectCompiler.Compile(sksl ?? d.Sksl);
            if (!r.Success) throw new InvalidOperationException(code + " derlenemedi: " + r.RawError);
            using (CompiledEffect fx = r.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                EffectInstance i = Instance(fx, code, 0.0, seed, prm == null ? null : "{\"params\":{" + prm + "}}", intensity);
                if (holdMs >= 0) i.Values.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = holdMs, DecayMs = 0, Curve = "linear" };
                chain.Items.Add(i);
                var o = new byte[input.Length];
                chain.Render(input, o, w, h, t);
                return o;
            }
        }

        private static string G102StyleParams(EffectStyle st)
        {
            var o = new JObject();
            foreach (var f in st.Floats) o[f.Key] = f.Value;
            foreach (var c in st.Colors) o[c.Key] = c.Value;
            return o.ToString(Newtonsoft.Json.Formatting.None).Trim('{', '}');
        }

        private static int G102MaxDiff(byte[] a, byte[] b)
        {
            int m = 0;
            for (int i = 0; i < a.Length; i++) m = Math.Max(m, Math.Abs(a[i] - b[i]));
            return m;
        }

        /// <summary>Herhangi bir kanalı 'limit'ten çok değişen piksellerin yüzdesi.</summary>
        private static double G102Changed(byte[] a, byte[] b, int limit)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i += 4)
                if (Math.Abs(a[i] - b[i]) > limit || Math.Abs(a[i + 1] - b[i + 1]) > limit || Math.Abs(a[i + 2] - b[i + 2]) > limit) n++;
            return 100.0 * n / (a.Length / 4);
        }

        // ---------------------------------------------------------------- biçim + ortak sözleşme

        private static void G102Format()
        {
            Console.WriteLine("  -- G102 biçim");
            EffectDescriptor look = Descriptor("look");
            string[] need = { "shadowColor", "lightColor", "contrast", "saturation", "gamma", "bloom", "sharpness", "chroma", "grain", "vignette" };
            Check("G102 look: Renk, gölge/ışık rengi + kontrast, doygunluk, gama, parlama, keskinlik, renk ayrışması, gren, vinyet; en az 8 stil",
                look.Meta.Category == "Renk" && need.All(n => look.Params.Any(p => p.Name == n)) && look.Styles.Count >= 8, look.Styles.Count + " stil");
            foreach (string code in G102Codes.Skip(1))
            {
                EffectDescriptor d = Descriptor(code);
                Check("G102 " + code + ": varsayılan süre kısa (≤ 500 ms) ve 4 stil", d.Meta.Envelope.TotalMs <= 500 && d.Styles.Count == 4, d.Meta.Envelope.TotalMs + " ms");
            }
        }

        private static void G102Common()
        {
            Console.WriteLine("  -- G102 ortak: Güç 0, belirlenimlilik, 360p ↔ 1080p");
            byte[] scene = K1Scene(G102W, G102H, false);
            foreach (string code in G102Codes.Concat(new[] { "impactframe" }))
            {
                bool zero = true, env = true, same = true;
                foreach (string prm in new string[] { null }.Concat(Descriptor(code).Styles.Select(G102StyleParams)))
                {
                    zero &= G102Render(code, prm, scene, G102W, G102H, 0.1, 0f).SequenceEqual(scene);
                    // zarf 0 (Güç 1): uzun yükselişin ilk karesi
                    env &= G102EnvZero(code, prm, scene).SequenceEqual(scene);
                    same &= G102Render(code, prm, scene, G102W, G102H, 0.1).SequenceEqual(G102Render(code, prm, scene, G102W, G102H, 0.1));
                }
                Check("G102 " + code + ": Güç 0 → kare bayt bayt aynı (varsayılan + bütün stiller)", zero);
                Check("G102 " + code + ": zarf 0 → kare bayt bayt aynı", env);
                Check("G102 " + code + ": aynı girdi iki kez bayt bayt aynı", same);
            }
            foreach (string code in new[] { "look", "cellglitch", "tear" })
                Check("G102 " + code + ": tohum değişince desen değişir",
                    !G102Render(code, null, scene, G102W, G102H, 0.1, 1f, 3000, 1).SequenceEqual(G102Render(code, null, scene, G102W, G102H, 0.1, 1f, 3000, 2)));

            byte[] big = K1Scene(1920, 1080, false);
            foreach (string code in G102Codes)
            {
                string prm = code == "look" ? "\"grain\":0" : null;       // gren piksel boyutundadır: küçültmede ortalanıp kaybolur, ayrı ölçülür
                double d = G102ScaleDiff(code, prm, scene, big);
                Check("G102 " + code + ": 360p ↔ 1080p aynı görünür (ort. fark " + F(d, "0.00") + " ≤ 3)", d <= 3.0);
            }
            double bad = G102ScaleDiff("cellglitch", "\"amount\":0.5,\"shift\":120", scene, big, Resource("cellglitch").Replace("floor(p / cell)", "floor(p / 70.0)"));
            Check("bilerek-boz: hücre boyutu piksele gömülürse 360p ↔ 1080p ölçümü yakalar (" + F(bad, "0.00") + " > 3)", bad > 3.0);

            // (çok geçişli look'ta zarf 0 iken motor geçişleri hiç çalıştırmaz; ölçüm tek geçişli bir efektle sınanır)
            string broken = Resource("tear").Replace("float k = uEnv * uIntensity;", "float k = 1.0 + 0.0 * uEnv * uIntensity;");
            Check("bilerek-boz: tear zarfı yok sayarsa 'zarf 0' ölçümü yakalar", !G102EnvZero("tear", null, scene, broken).SequenceEqual(scene));
        }

        private static byte[] G102EnvZero(string code, string prm, byte[] input, string sksl = null)
        {
            using (CompiledEffect fx = EffectCompiler.Compile(sksl ?? Descriptor(code).Sksl).Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                EffectInstance i = Instance(fx, code, 0.0, GoldenSeed, prm == null ? null : "{\"params\":{" + prm + "}}");
                i.Values.Envelope = new EnvelopeSpec { AttackMs = 100, HoldMs = 100, DecayMs = 100, Curve = "linear" };
                chain.Items.Add(i);
                var o = new byte[input.Length];
                chain.Render(input, o, G102W, G102H, 0.0);
                return o;
            }
        }

        private static double G102ScaleDiff(string code, string prm, byte[] small, byte[] big, string sksl = null)
        {
            byte[] a = G102Render(code, prm, small, G102W, G102H, 0.1, 1f, 200, GoldenSeed, sksl);
            byte[] b = G102Render(code, prm, big, 1920, 1080, 0.1, 1f, 200, GoldenSeed, sksl);
            using (var full = NewBitmap(1920, 1080))
            {
                Marshal.Copy(b, 0, full.GetPixels(), b.Length);
                using (SKBitmap down = Downscale(full, G102W, G102H)) return MeanAbsDiffRgb(a, ToBytes(down));
            }
        }

        // ---------------------------------------------------------------- A. görünüm

        /// <summary>Soldan sağa siyahtan beyaza gri rampa.</summary>
        private static byte[] G102Ramp(int w, int h)
        {
            var f = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    f[i] = f[i + 1] = f[i + 2] = (byte)(x * 255 / (w - 1));
                    f[i + 3] = 255;
                }
            return f;
        }

        /// <summary>Parlaklığı lo..hi arasındaki piksellerde ortalama kırmızı − mavi (0..255 ölçeği).</summary>
        private static double G102RedBlue(byte[] f, double lo, double hi)
        {
            double sum = 0; int n = 0;
            for (int i = 0; i < f.Length; i += 4)
            {
                double l = G82Luma(f, i);
                if (l < lo || l > hi) continue;
                sum += f[i + 2] - f[i]; n++;
            }
            return n == 0 ? 0 : sum / n;
        }

        private static void G102Look()
        {
            Console.WriteLine("  -- G102-A görünüm");
            byte[] scene = K1Scene(G102W, G102H, false), scene2 = G52Scene(G102W, G102H, false), ramp = G102Ramp(G102W, G102H);
            int neutral = new[] { scene, scene2, ramp }.Max(s => G102MaxDiff(s, G102Render("look", G102Neutral, s, G102W, G102H, 0.1)));
            Check("G102 look: nötr ayarda görünür değişiklik yok (en büyük fark " + neutral + " ≤ 1)", neutral <= 1);
            Check("bilerek-boz: nötrden tek ayar ayrılınca (kontrast 1,1) ölçüm yakalar",
                G102MaxDiff(scene, G102Render("look", G102Neutral.Replace("\"contrast\":1,", "\"contrast\":1.1,"), scene, G102W, G102H, 0.1)) > 1);

            EffectDescriptor d = Descriptor("look");
            string ink = G102StyleParams(d.Styles.First(s => s.Name == "Mürekkep + kırmızı"));
            byte[] inked = G102Render("look", ink, ramp, G102W, G102H, 0.1);
            double light = G102RedBlue(inked, 0.7, 1), shadow = G102RedBlue(inked, 0.1, 0.3);
            Check("G102 look 'Mürekkep + kırmızı': gri rampada açık yerlerin kırmızı − mavi farkı " + F(light, "0.0") + " (lab 8,2 ± %25: 6,2–10,3), gölge soğuk (" + F(shadow, "0.0") + " < 0)",
                light >= 6.2 && light <= 10.3 && shadow < 0);
            Check("bilerek-boz: ışık boyası 0 → açık yerler lab aralığının dışında", G102RedBlue(G102Render("look", G102Neutral, ramp, G102W, G102H, 0.1), 0.7, 1) < 6.2);

            // Renk ayrışması ayrı ayar: 0'da saçak yok, büyüdükçe kırmızı/mavi kenarları ayrılır, kare merkezi temiz kalır
            Func<double, double> split = c => G102Changed(G102Render("look", G102Neutral, scene, G102W, G102H, 0.1),
                G102Render("look", G102Neutral.Replace("\"chroma\":0", "\"chroma\":" + F(c)), scene, G102W, G102H, 0.1), 0);
            double s1 = split(1.5), s8 = split(8);
            Check("G102 look: renk ayrışması tek başına artar (1,5 px → %" + F(s1, "0.0") + ", 8 px → %" + F(s8, "0.0") + " piksel değişir)", s8 > s1 * 1.5 && s1 > 0);

            // 8 stil birbirinden ayrılıyor mu
            List<byte[]> frames = d.Styles.Select(s => G102Render("look", G102StyleParams(s), scene2, G102W, G102H, 0.1)).ToList();
            double min = double.MaxValue; string pair = null;
            for (int a = 0; a < frames.Count; a++)
                for (int b = a + 1; b < frames.Count; b++)
                {
                    double m = MeanAbsDiffRgb(frames[a], frames[b]);
                    if (m < min) { min = m; pair = d.Styles[a].Name + " / " + d.Styles[b].Name; }
                }
            Check("G102 look: " + frames.Count + " stil birbirinden ayrı; en yakın çift " + pair + " (ort. fark " + F(min, "0.0") + " ≥ 4)", min >= 4);

            double mean0 = scene.Average(x => (double)x), grain = G102Render("look", G102Neutral.Replace("\"grain\":0", "\"grain\":0.1"), scene, G102W, G102H, 0.1).Average(x => (double)x);
            Check("G102 look: gren kareyi aydınlatıp karartmaz (ortalama " + F(mean0, "0.0") + " → " + F(grain, "0.0") + ")", Math.Abs(mean0 - grain) <= 1.5);
        }

        // ---------------------------------------------------------------- B. darbe karesi

        private static string G102ImpactHash()
        {
            byte[] scene = K1Scene(G102W, G102H, false);
            var sb = new StringBuilder();
            foreach (int kind in new[] { 0, 1, 2, 3 })
                foreach (string rays in new[] { "0", "0.7" })
                    foreach (float power in new[] { 1f, 0.5f })
                        sb.Append(Sha(G102Render("impactframe", "\"kind\":" + kind + ",\"rays\":" + rays, scene, G102W, G102H, 0.0, power)).Substring(0, 6));
            return Sha(Encoding.ASCII.GetBytes(sb.ToString())).Substring(0, 32);
        }

        private static void G102Impact()
        {
            Console.WriteLine("  -- G102-B darbe karesi");
            string now = G102ImpactHash();
            Check("G102 impactframe: yeni ayarların varsayılanında çıktı eskisiyle bayt bayt aynı (16 örnek)", now == G102ImpactBaseline, now);

            byte[] ramp = G102Ramp(G102W, G102H), scene = K1Scene(G102W, G102H, false);
            Func<string, int> tones = prm =>
            {
                byte[] f = G102Render("impactframe", prm, ramp, G102W, G102H);
                return Enumerable.Range(0, G102W).Select(x => f[(100 * G102W + x) * 4 + 1]).Distinct().Count();
            };
            int hard = tones("\"kind\":0"), soft = tones("\"kind\":0,\"softness\":0.1");
            Check("G102 impactframe: yumuşaklık ara ton açar (rampada " + hard + " → " + soft + " ton)", hard <= 6 && soft >= 20);

            EffectStyle hot = Descriptor("impactframe").Styles.First(s => s.Name == "Siyah + kırmızı + parlak");
            byte[] three = G102Render("impactframe", G102StyleParams(hot), ramp, G102W, G102H);
            Func<int, int[]> px = x => { int i = (100 * G102W + x) * 4; return new int[] { three[i + 2], three[i + 1], three[i] }; };
            int[] dark = px(40), mid = px(400), top = px(635);
            Check("G102 impactframe '" + hot.Name + "': koyu yer siyah, orta kırmızı, en parlak yer üçüncü renk", dark.Max() <= 12 && mid[0] > 180 && mid[1] < 40 && top[0] > mid[0] + 20,
                string.Join(",", dark) + " / " + string.Join(",", mid) + " / " + string.Join(",", top));

            // Ters renk sıcak palette: Tam negatif turkuaza döner, "Rengi koru" sıcak kalır
            var warm = new byte[ramp.Length];
            for (int i = 0; i < warm.Length; i += 4) { double v = ramp[i]; warm[i + 2] = (byte)v; warm[i + 1] = (byte)(v * 0.85); warm[i] = (byte)(v * 0.65); warm[i + 3] = 255; }
            double keep = G102RedBlue(G102Render("impactframe", "\"kind\":1,\"negMode\":1", warm, G102W, G102H), 0.05, 0.95);
            double full = G102RedBlue(G102Render("impactframe", "\"kind\":1", warm, G102W, G102H), 0.05, 0.95);
            Check("G102 impactframe: 'Rengi koru' sıcak palette sıcak kalır (kırmızı − mavi " + F(keep, "0") + " > 0)", keep > 5);
            Check("bilerek-boz: aynı ölçüm 'Tam negatif'te soğuğa döner (" + F(full, "0") + " < 0)", full < -5);
        }

        // ---------------------------------------------------------------- C. glitch'ler

        private static void G102Glitches()
        {
            Console.WriteLine("  -- G102-C dört glitch");
            byte[] scene = K1Scene(G102W, G102H, false);

            double cells = Enumerable.Range(0, 8).Average(s => G102Changed(scene, G102Render("cellglitch", null, scene, G102W, G102H, 0, 1f, 3000, 100 + s), 0));
            Check("G102 cellglitch: varsayılanda karenin küçük bölümü oynar (8 tohum ortalaması %" + F(cells, "0.0") + ", 1–15)", cells >= 1 && cells <= 15);

            byte[] torn = G102Render("tear", "\"line\":0", scene, G102W, G102H);
            var rows = Enumerable.Range(0, G102H).Where(y => Enumerable.Range(0, G102W * 4).Any(x => torn[y * G102W * 4 + x] != scene[y * G102W * 4 + x])).ToList();
            Check("G102 tear: yalnız TEK bant kayar (satır " + rows.First() + "–" + rows.Last() + ", yükseklik %" + F(100.0 * (rows.Last() - rows.First() + 1) / G102H, "0") + ")",
                rows.Count > 0 && rows.Last() - rows.First() + 1 <= 0.12 * G102H + 2);
            byte[] fixedTear = G102Render("tear", "\"place\":1,\"cy\":0.5,\"height\":0.2,\"line\":0", scene, G102W, G102H);
            var fr = Enumerable.Range(0, G102H).Where(y => Enumerable.Range(0, G102W * 4).Any(x => fixedTear[y * G102W * 4 + x] != scene[y * G102W * 4 + x])).ToList();
            Check("G102 tear: 'Sabit' yer verilen yükseklikte (satır " + fr.First() + "–" + fr.Last() + ")", Math.Abs(fr.First() - 0.4 * G102H) <= 3 && Math.Abs(fr.Last() - 0.6 * G102H) <= 3);

            byte[] ghost = G102Render("ghosttrail", null, scene, G102W, G102H);
            Check("G102 ghosttrail: yalnız aydınlatır, hiçbir piksel koyulmaz", Enumerable.Range(0, scene.Length).All(i => ghost[i] >= scene[i] - 1) && MeanAbsDiffRgb(ghost, scene) > 2);

            // ışık bandı: süre boyunca soldan sağa geçer, uçlarda kare dışındadır
            var black = new byte[scene.Length];
            for (int i = 3; i < black.Length; i += 4) black[i] = 255;
            var centers = new List<double>(); var totals = new List<double>();
            foreach (double pr in new[] { 0.0, 0.3, 0.5, 0.7, 0.99 })
            {
                byte[] f = G102Render("lightsweepfx", null, black, G102W, G102H, pr, 1f, 1000);
                double sx = 0, sum = 0;
                for (int x = 0; x < G102W; x++) { double v = f[(180 * G102W + x) * 4 + 1]; sx += v * x; sum += v; }
                centers.Add(sum > 0 ? sx / sum : -1); totals.Add(sum);
            }
            Check("G102 lightsweepfx: band soldan sağa ilerler (orta satırda x = " + F(centers[1], "0") + " → " + F(centers[2], "0") + " → " + F(centers[3], "0") + "), uçlarda kare dışında",
                centers[1] < centers[2] && centers[2] < centers[3] && totals[0] < totals[2] * 0.05 && totals[4] < totals[2] * 0.05);

            double all = G102Changed(scene, G102Stack(scene, G102W, G102H, 0.0), 40);
            Check("G102: üç glitch (hücre + yırtık + iz) birlikte varsayılanda, tepe karesinde belirgin değişen piksel %" + F(all, "0.0") + " (≤ 35: figür okunur)", all <= 35);
            Check("G102: üst üste zincir de bitince iz bırakmaz (0,6 sn: bayt bayt girdi)", G102Stack(scene, G102W, G102H, 0.6).SequenceEqual(scene));
        }

        private static byte[] G102Stack(byte[] input, int w, int h, double t)
        {
            string[] codes = { "cellglitch", "tear", "ghosttrail" };
            var fx = codes.Select(CompileOrThrow).ToList();
            try
            {
                using (var chain = new EffectChain { Fps = 30 })
                {
                    for (int i = 0; i < codes.Length; i++) chain.Items.Add(Instance(fx[i], codes[i], 0.0, GoldenSeed));
                    var o = new byte[input.Length];
                    chain.Render(input, o, w, h, t);
                    return o;
                }
            }
            finally { foreach (CompiledEffect f in fx) f.Dispose(); }
        }

        // ---------------------------------------------------------------- altın kare + hız

        private static void G102Golden()
        {
            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden");
            foreach (string code in G102Codes)
            {
                byte[] got = G102Render(code, null, G52Scene(GW, GH, false), GW, GH, 0.1, 1f, 200);
                if (_updateGolden && (_goldenOnly == null || _goldenOnly.Contains(code)))
                {
                    Directory.CreateDirectory(runDir);
                    K1SaveRaw(got, GW, GH, Path.Combine(FindRepoRoot(), "tools", "EffectsSandbox", "golden", code + ".png"));
                    K1SaveRaw(got, GW, GH, Path.Combine(runDir, code + ".png"));
                }
                string gp = Path.Combine(runDir, code + ".png");
                if (!File.Exists(gp)) { Check("G102 " + code + ": altın kare yok", false, "--update-golden ile üretin"); continue; }
                double ratio = GoldenMatchRatio(LoadPngBytes(gp), got);
                Check("G102 " + code + ": altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= GoldenMinRatio);
            }
        }

        private static void G102Speed()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("G102_VARYANT"))) { G102Variants(); return; }
            Console.WriteLine("  -- G102 hız (1080p, CPU, ms/kare: 5 turun en iyisi)");
            byte[] a = G52Scene(1920, 1080, false);
            var o = new byte[a.Length];
            var cases = G102Codes.Select(c => new[] { c, "" }).ToList();
            cases.Add(new[] { "look", G102StyleParams(Descriptor("look").Styles.First(s => s.Name == "Gece mavisi")) });   // gama ≠ 1: en pahalı yol
            foreach (EffectStyle s in Descriptor("impactframe").Styles.Skip(4)) cases.Add(new[] { "impactframe", G102StyleParams(s) });
            cases.Add(new[] { "impactframe", "\"kind\":0,\"rays\":0.7" });
            foreach (string[] cs in cases)
            {
                double best = double.MaxValue;
                using (var fx = CompileOrThrow(cs[0]))
                using (var chain = new EffectChain { Fps = 30 })
                {
                    EffectInstance i = Instance(fx, cs[0], 0.0, GoldenSeed, cs[1] == "" ? null : "{\"params\":{" + cs[1] + "}}");
                    i.Values.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = 1000, DecayMs = 0, Curve = "linear" };
                    chain.Items.Add(i);
                    chain.Render(a, o, 1920, 1080, 0);
                    for (int rep = 0; rep < 5; rep++)
                    {
                        var sw = Stopwatch.StartNew();
                        for (int f = 0; f < 5; f++) chain.Render(a, o, 1920, 1080, 0.4 + f / 30.0);
                        best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 5);
                    }
                }
                Console.WriteLine("    TABLO " + cs[0].PadRight(13) + F(best, "0").PadLeft(4) + " ms  " + (cs[1].Length > 60 ? cs[1].Substring(0, 60) + "…" : cs[1]));
                Check("G102 hız " + cs[0] + (cs[1] == "" ? "" : " (ayarlı)") + " ≤ 100 ms (strict kapı; ölçülen " + F(best, "0") + ")", !G58Strict || best <= 100);
            }
        }

        /// <summary>
        /// Geliştirme aracı (kapı değil): G102_VARYANT=&lt;klasör&gt; içindeki look*.sksl / impactframe*.sksl sürümlerini DÖNÜŞÜMLÜ ölçer.
        /// Sıra her turda döndüğü için makine yükü hepsine eşit biner; "hangi satır kaç ms" böyle bulunur.
        /// </summary>
        private static void G102Variants()
        {
            byte[] a = G52Scene(1920, 1080, false);
            var o = new byte[a.Length];
            string night = G102StyleParams(Descriptor("look").Styles.First(s => s.Name == "Gece mavisi"));
            var names = new List<string>(); var fxs = new List<CompiledEffect>(); var chains = new List<EffectChain>(); var best = new List<double>(); var cpu = new List<double>();
            foreach (string file in Directory.GetFiles(Environment.GetEnvironmentVariable("G102_VARYANT"), "*.sksl").OrderBy(f => f, StringComparer.Ordinal))
            {
                string code = Path.GetFileName(file).StartsWith("look", StringComparison.Ordinal) ? "look" : "impactframe";
                foreach (string prm in code == "look" ? new[] { null, night } : new[] { null, "\"kind\":0,\"rays\":0.7" })
                {
                    CompileResult r = EffectCompiler.Compile(File.ReadAllText(file));
                    if (!r.Success) throw new InvalidOperationException(file + ": " + r.RawError);
                    EffectInstance i = Instance(r.Effect, code, 0.0, GoldenSeed, prm == null ? null : "{\"params\":{" + prm + "}}");
                    i.Values.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = 1000, DecayMs = 0, Curve = "linear" };
                    var chain = new EffectChain { Fps = 30 };
                    chain.Items.Add(i);
                    chain.Render(a, o, 1920, 1080, 0);
                    names.Add(Path.GetFileNameWithoutExtension(file) + (prm == null ? "" : " (ayarlı)")); fxs.Add(r.Effect); chains.Add(chain); best.Add(double.MaxValue); cpu.Add(0);
                }
            }
            Process self = Process.GetCurrentProcess();
            var clock = Stopwatch.StartNew();
            int rounds = 0;
            for (; rounds < 30 && clock.Elapsed.TotalSeconds < 30; rounds++)      // en çok ~30 sn
                for (int v = 0; v < names.Count; v++)
                {
                    self.Refresh();
                    TimeSpan c0 = self.TotalProcessorTime;
                    var sw = Stopwatch.StartNew();
                    for (int f = 0; f < 2; f++) chains[v].Render(a, o, 1920, 1080, 0.4 + f / 30.0);
                    best[v] = Math.Min(best[v], sw.Elapsed.TotalMilliseconds / 2);
                    self.Refresh();
                    cpu[v] += (self.TotalProcessorTime - c0).TotalMilliseconds / 2;
                }
            for (int v = 0; v < names.Count; v++) Console.WriteLine("    VARYANT " + names[v].PadRight(34) + F(best[v], "0").PadLeft(4) + " ms   işlemci süresi " + F(cpu[v] / rounds, "0").PadLeft(4) + " ms");
            foreach (EffectChain c in chains) c.Dispose();
            foreach (CompiledEffect f in fxs) f.Dispose();
        }

        // ---------------------------------------------------------------- temas sayfaları

        private static void G102Sheets()
        {
            byte[] scene = G52Scene(G102W, G102H, false);
            EffectDescriptor look = Descriptor("look");
            var labels = new List<string> { "Efektsiz" };
            var cells = new List<byte[]> { scene };
            foreach (EffectStyle s in look.Styles) { labels.Add(s.Name); cells.Add(G102Render("look", G102StyleParams(s), scene, G102W, G102H, 0.1)); }
            K2Grid(Path.Combine(G102Dir(), "look_stiller.png"), labels, cells, G102W, G102H);

            labels = new List<string>(); cells = new List<byte[]>();
            foreach (string code in G102Codes.Skip(1))
                foreach (EffectStyle s in Descriptor(code).Styles) { labels.Add(code + " · " + s.Name); cells.Add(G102Render(code, G102StyleParams(s), scene, G102W, G102H, 0.1, 1f, 200)); }
            K2Grid(Path.Combine(G102Dir(), "glitchler.png"), labels, cells, G102W, G102H);
            Console.WriteLine("    temas sayfaları: " + G102Dir());
        }

        /// <summary>Göz kontrolü: G102_GORSEL klasöründeki her PNG, look'un 8 stili + darbe stilleri + glitch'lerle tam boy işlenip kaydedilir.</summary>
        private static void G102Visual()
        {
            string dir = Environment.GetEnvironmentVariable("G102_GORSEL");
            System.Threading.Tasks.Parallel.ForEach(Directory.GetFiles(dir, "*.png"), path =>
            {
                using (SKBitmap raw = SKBitmap.Decode(path))
                using (SKBitmap bmp = Downscale(raw, raw.Width, raw.Height))      // BGRA'ya çevir
                {
                    int w = bmp.Width, h = bmp.Height;
                    byte[] src = ToBytes(bmp);
                    string name = Path.GetFileNameWithoutExtension(path);
                    Action<string, byte[]> save = (tag, f) => K1SaveRaw(f, w, h, Path.Combine(G102Dir(), name + "__" + tag + ".png"));
                    int n = 0;
                    foreach (string code in new[] { "look", "impactframe" }.Concat(G102Codes.Skip(1)))
                        foreach (EffectStyle s in Descriptor(code).Styles)
                            save(code + "_" + (n++).ToString("00"), G102Render(code, G102StyleParams(s), src, w, h, code == "lightsweepfx" ? 0.45 : 0.0, 1f, 1000));
                    save("negatif_koru", G102Render("impactframe", "\"kind\":1,\"negMode\":1", src, w, h));
                    save("ucglitch", G102Stack(src, w, h, 0.0));
                }
            });
        }
    }
}
