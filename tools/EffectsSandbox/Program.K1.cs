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
    /// K1-1 çekirdek efektler 1: hitshake (darbe sarsıntısı), zoomhit (yaylı zoom), whip_smooth / zoom_smooth / push_smooth.
    /// Kabul ölçütleri sayıyla ölçülür; "bilerek-boz:" satırları aynı ölçümü ESKİ efekte uygular ve ölçümün onu ayırt ettiğini gösterir.
    /// Temas sayfaları (eski | yeni, 8 kare): %TEMP%\EffectsSandbox\k1_1.
    /// </summary>
    internal static partial class Program
    {
        internal static readonly string[] K1Codes = { "hitshake", "zoomhit" };
        internal static readonly string[] K1Transitions = { "push_smooth", "whip_smooth", "zoom_smooth" };

        private static void StepK1All()
        {
            K1Format();
            K1Shake();
            K1Zoom();
            K1TransitionChecks();
            K1Ghosts();
            K1Golden();
            K1Speed();
            K1Sheets();
        }

        // ---------------------------------------------------------------- yardımcılar

        private static byte[] K1Image(int w, int h, Func<int, int, SKColor> pixel)
        {
            var b = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    SKColor c = pixel(x, y);
                    int o = (y * w + x) * 4;
                    b[o] = c.Blue; b[o + 1] = c.Green; b[o + 2] = c.Red; b[o + 3] = 255;
                }
            return b;
        }

        private static byte K1Byte(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }

        /// <summary>Tek efekt: verilen parametreler, isteğe bağlı zarf ezmesi, start = 0.</summary>
        private sealed class K1Fx : IDisposable
        {
            private readonly CompiledEffect _fx;
            private readonly EffectChain _chain = new EffectChain { Fps = 30 };

            public K1Fx(string code, string paramsJson = null, int seed = GoldenSeed, int holdMs = -1)
            {
                _fx = CompileOrThrow(code);
                EffectInstance i = Instance(_fx, code, 0.0, seed, paramsJson == null ? null : "{\"params\":{" + paramsJson + "}}");
                if (holdMs >= 0) i.Values.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = holdMs, DecayMs = 0, Curve = "linear" };   // uEnv = 1
                _chain.Items.Add(i);
            }

            public byte[] Render(byte[] input, int w, int h, double t)
            {
                var o = new byte[input.Length];
                _chain.Render(input, o, w, h, t);
                return o;
            }

            public void Dispose() { _chain.Dispose(); _fx.Dispose(); }
        }

        private static void K1Format()
        {
            foreach (string code in K1Codes)
            {
                EffectDescriptor d = Descriptor(code);
                Check("K1 " + code + ": yerleşik efekt, kategori Darbe, ad '" + d.Meta.Name + "'", d.Meta.Category == "Darbe" && !d.IsTransition);
            }
            foreach (string code in K1Transitions)
            {
                BuiltInEffect be = BuiltInTransitions.LoadAll().FirstOrDefault(e => e.Code == code);
                Check("K1 " + code + ": yerleşik geçiş, adı '(pürüzsüz)' ile ayrılıyor", be != null && be.Descriptor.IsTransition && be.Descriptor.Meta.Name.Contains("(pürüzsüz)"));
            }
            EffectDescriptor hs = Descriptor("hitshake");
            Check("K1 hitshake: Genlik, Dönme, Yakınlaşma, Sıklık, Bulanıklık, Karakter (Düzgün|Sinirli|Sıçrayan) + Hafif/Vuruş/Deprem",
                new[] { "amplitude", "rotation", "zoom", "frequency", "blur", "kind" }.All(n => hs.Params.Any(p => p.Name == n)) &&
                hs.Params.First(p => p.Name == "kind").Choices.SequenceEqual(new[] { "Düzgün", "Sinirli", "Sıçrayan" }) &&
                hs.Styles.Select(s => s.Name).SequenceEqual(new[] { "Hafif", "Vuruş", "Deprem" }));
        }

        // ---------------------------------------------------------------- A. sarsıntı

        private const int K1W = 640, K1H = 360;

        /// <summary>Konum rampası: kırmızı = yatay, yeşil = dikey (piksel başına 3 düzey). Merkez pikselin rengi "nereden okundu"yu söyler.</summary>
        private static byte[] K1Ramp()
        {
            return K1Image(K1W, K1H, (x, y) => new SKColor(K1Byte((x - K1W / 2) * 3 + 128), K1Byte((y - K1H / 2) * 3 + 128), 128));
        }

        /// <summary>t anında merkez pikselden okunan kayma (piksel). Dönme ve yakınlaşma merkezi oynatmaz: yalnız konum ölçülür.</summary>
        private static double[] K1Offset(K1Fx fx, byte[] ramp, double t)
        {
            byte[] f = fx.Render(ramp, K1W, K1H, t);
            int o = ((K1H / 2) * K1W + K1W / 2) * 4;
            return new[] { (f[o + 2] - 128) / 3.0, (f[o + 1] - 128) / 3.0 };
        }

        private static double K1Len(double[] v) { return Math.Sqrt(v[0] * v[0] + v[1] * v[1]); }

        /// <summary>hz ∈ [lo, hi] arasında en güçlü frekans ve gücü (ortalaması atılmış sinyalin ayrık Fourier dönüşümü).</summary>
        private static double[] K1Peak(double[] sig, double rate, double lo, double hi)
        {
            double mean = sig.Average(), bestHz = 0, best = 0;
            for (double hz = lo; hz <= hi + 1e-9; hz += 0.25)
            {
                double re = 0, im = 0;
                for (int i = 0; i < sig.Length; i++)
                {
                    double a = 2 * Math.PI * hz * i / rate;
                    re += (sig[i] - mean) * Math.Cos(a);
                    im += (sig[i] - mean) * Math.Sin(a);
                }
                double pw = re * re + im * im;
                if (pw > best) { best = pw; bestHz = hz; }
            }
            return new[] { bestHz, best };
        }

        private static void K1Shake()
        {
            Console.WriteLine("  -- K1-A darbe sarsıntısı");
            byte[] ramp = K1Ramp();
            const string still = "\"amplitude\":100,\"blur\":0";

            // tepe ilk karede + sönüm süresi (6 tohum × 3 karakter)
            var first = new List<double>(); var decays = new List<double>(); var worstLater = new List<double>();
            foreach (int seed in new[] { 1, 7, 42, 1234, 9001, 31415 })
                for (int kind = 0; kind < 3; kind++)
                {
                    string prm = still + ",\"kind\":" + kind;
                    using (var fx = new K1Fx("hitshake", prm, seed))
                    using (var hold = new K1Fx("hitshake", prm, seed, 3000))
                    {
                        double a0 = K1Len(K1Offset(fx, ramp, 0));
                        double later = 0;
                        for (int fr = 1; fr <= 18; fr++) later = Math.Max(later, K1Len(K1Offset(fx, ramp, fr / 30.0)));
                        first.Add(a0); worstLater.Add(later / Math.Max(a0, 1e-6));
                        // sönüm = zarflı kayma / zarfsız kayma; %10'un altına ilk indiği an
                        double at = -1;
                        for (int ms = 0; ms <= 800 && at < 0; ms += 5)
                        {
                            double full = K1Len(K1Offset(hold, ramp, ms / 1000.0));
                            if (full < 12) continue;   // uç noktalar arasında kayma küçükken oran gürültülü
                            if (K1Len(K1Offset(fx, ramp, ms / 1000.0)) / full <= 0.105) at = ms;
                        }
                        decays.Add(at);
                    }
                }
            Check("K1 hitshake: ilk karede (t = 0) kayma büyük: en az " + F(first.Min(), "0.0") + " px @360p (≥ 25; genlik 33 px)", first.Min() >= 25);
            Check("K1 hitshake: tepe ilk karede — sonraki karelerin en büyüğü / ilk kare = " + F(worstLater.Max(), "0.00") + " (≤ 1)", worstLater.Max() <= 1.0);
            Check("K1 hitshake: genliğin %10'una sönüm " + F(decays.Min(), "0") + "–" + F(decays.Max(), "0") + " ms (150–400)", decays.Min() >= 150 && decays.Max() <= 400);

            // bilerek-boz: eski 'shake' aynı ölçümde KALIR (t = 0'da zarf 0, sin(0) = 0)
            using (var old = new K1Fx("shake", "\"amplitude\":80"))
            {
                double a0 = K1Len(K1Offset(old, ramp, 0)), later = 0;
                for (int fr = 1; fr <= 18; fr++) later = Math.Max(later, K1Len(K1Offset(old, ramp, fr / 30.0)));
                Check("bilerek-boz: eski 'shake' 'tepe ilk karede' ölçümünde KALIR (ilk kare " + F(a0, "0.0") + " px, sonraki en büyük " + F(later, "0.0") + " px)", !(a0 >= later));
            }

            // spektrum: 4 sn, 120 Hz örnekleme, zarf sabit 1
            var fast = new List<double>(); var slow = new List<double>(); var ratio = new List<double>();
            foreach (int seed in new[] { 1, 42, 1234, 9001 })
                using (var fx = new K1Fx("hitshake", still, seed, 5000))
                {
                    var xs = new double[480]; var ys = new double[480];
                    for (int i = 0; i < 480; i++) { double[] o = K1Offset(fx, ramp, i / 120.0); xs[i] = o[0]; ys[i] = o[1]; }
                    foreach (double[] s in new[] { xs, ys })
                    {
                        double[] all = K1Peak(s, 120, 0.5, 40), low = K1Peak(s, 120, 1, 6);
                        fast.Add(all[0]); slow.Add(low[0]); ratio.Add(low[1] / all[1]);
                    }
                }
            Check("K1 hitshake: baskın frekans " + F(fast.Min(), "0.##") + "–" + F(fast.Max(), "0.##") + " Hz (10–20)", fast.Min() >= 10 && fast.Max() <= 20);
            Check("K1 hitshake: 1–6 Hz bandındaki ikincil tepe " + F(slow.Min(), "0.##") + "–" + F(slow.Max(), "0.##") + " Hz (2–4), gücü baskının en az %" + F(ratio.Min() * 100, "0") + "'i (≥ 5)",
                slow.Min() >= 2 && slow.Max() <= 4 && ratio.Min() >= 0.05);

            // kenar: rastgele taneli görüntü (hiç siyah yok, komşu pikseller farklı)
            byte[] noise = K1Image(K1W, K1H, (x, y) =>
            {
                uint h = unchecked((uint)(x * 374761393 + y * 668265263));
                h = unchecked((h ^ (h >> 13)) * 1274126177u);
                return new SKColor((byte)(60 + (h & 127)), (byte)(60 + ((h >> 8) & 127)), (byte)(60 + ((h >> 16) & 127)));
            });
            int minSeen = 255, run = 0;
            foreach (int seed in new[] { 1, 42, 1234, 9001 })
                using (var fx = new K1Fx("hitshake", "\"amplitude\":100,\"blur\":0,\"rotation\":8,\"zoom\":0", seed))
                    for (int fr = 0; fr < 8; fr++)
                    {
                        byte[] o = fx.Render(noise, K1W, K1H, fr / 30.0);
                        for (int i = 0; i < o.Length; i++) if ((i & 3) != 3 && o[i] < minSeen) minSeen = o[i];
                        run = Math.Max(run, K1EdgeRun(o, K1W, K1H));
                    }
            Check("K1 hitshake: kenarda siyah yok (en koyu kanal " + minSeen + " ≥ 55; görüntünün en koyusu 60)", minSeen >= 55);
            Check("K1 hitshake: kenarda uzayan leke yok (kenar şeridinde art arda aynı piksel en çok " + run + " ≤ 4)", run <= 4);
            using (var clampFx = new K1Fx("rotshake", "\"angleDeg\":8", GoldenSeed, 3000))
            {
                int worst = 0;
                for (int fr = 0; fr < 8; fr++) worst = Math.Max(worst, K1EdgeRun(clampFx.Render(noise, K1W, K1H, fr / 30.0 + 0.01), K1W, K1H));
                Check("bilerek-boz: kenarı sabitleyen (clamp) eski 'rotshake' leke ölçümünde KALIR (art arda " + worst + " aynı piksel)", worst > 4);
            }

            using (var a = new K1Fx("hitshake", null, 42))
            using (var b = new K1Fx("hitshake", null, 42))
            using (var c = new K1Fx("hitshake", null, 43))
            {
                byte[] scene = G52Scene(K1W, K1H, false);
                bool same = true, differ = false;
                for (int fr = 0; fr < 8; fr++)
                {
                    byte[] x = a.Render(scene, K1W, K1H, fr / 30.0);
                    same &= x.SequenceEqual(b.Render(scene, K1W, K1H, fr / 30.0));
                    differ |= !x.SequenceEqual(c.Render(scene, K1W, K1H, fr / 30.0));
                }
                Check("K1 hitshake: aynı tohum → bayt bayt aynı", same);
                Check("K1 hitshake: tohum değişince yol değişir", differ);
                Check("K1 hitshake: zarf bitince (t = 0,7 sn) kare aynen", a.Render(scene, K1W, K1H, 0.7).SequenceEqual(scene));
            }
        }

        /// <summary>Dört kenar şeridinde (16 px) kenara DİK yönde art arda bayt bayt aynı piksel sayısının en büyüğü.</summary>
        private static int K1EdgeRun(byte[] f, int w, int h)
        {
            const int band = 16;
            int worst = 1;
            Action<int, int> scan = (start, step) =>
            {
                int len = 1;
                for (int k = 1; k < band; k++)
                {
                    int p = start + k * step, q = start + (k - 1) * step;
                    len = f[p * 4] == f[q * 4] && f[p * 4 + 1] == f[q * 4 + 1] && f[p * 4 + 2] == f[q * 4 + 2] ? len + 1 : 1;
                    if (len > worst) worst = len;
                }
            };
            for (int y = 0; y < h; y++) { scan(y * w, 1); scan(y * w + w - 1, -1); }
            for (int x = 0; x < w; x++) { scan(x, w); scan((h - 1) * w + x, -w); }
            return worst;
        }

        // ---------------------------------------------------------------- B. yaylı zoom

        private const int ZW = 1280, ZH = 360, ZLine = 300;

        /// <summary>Merkezden 300 px sağda 5 px'lik beyaz dikey çizgi: çizginin çıktıdaki uzaklığı / 300 = ölçek.</summary>
        private static byte[] K1LineImage()
        {
            return K1Image(ZW, ZH, (x, y) => Math.Abs(x - (ZW / 2 + ZLine)) <= 2 ? SKColors.White : new SKColor(60, 60, 60));
        }

        private static double[] K1ScaleAndWidth(byte[] f)
        {
            double sum = 0, pos = 0; int width = 0;
            for (int x = ZW / 2 + 100; x < ZW; x++)
            {
                double v = f[((ZH / 2) * ZW + x) * 4 + 1] - 60;
                if (v <= 8) continue;
                sum += v; pos += v * (x + 0.5); width++;
            }
            return new[] { (pos / sum - ZW / 2) / (ZLine + 0.5), width };
        }

        private static void K1Zoom()
        {
            Console.WriteLine("  -- K1-B yaylı zoom");
            byte[] line = K1LineImage();
            var z = new double[30];
            using (var fx = new K1Fx("zoomhit", "\"blur\":0"))
                for (int i = 0; i < 30; i++) z[i] = K1ScaleAndWidth(fx.Render(line, ZW, ZH, i / 30.0))[0];
            Console.WriteLine("    ölçek (kare 0–17): " + string.Join(" ", z.Take(18).Select(v => F(v, "0.000"))));
            int peak = Array.IndexOf(z, z.Max());
            Check("K1 zoomhit: tepe " + F(z[peak], "0.000") + " (≈ 1,15), tepe karesi " + peak + " (2–4)", Math.Abs(z[peak] - 1.15) <= 0.01 && peak >= 2 && peak <= 4);
            Check("K1 zoomhit: bir aşma (1'in altına bir kez: en düşük " + F(z.Min(), "0.000") + "), sonra bir daha yükselmez", K1Overshoots(z, peak) == 1 && z.Min() < 0.99);
            using (var fx = new K1Fx("zoomhit"))
            {
                byte[] scene = G52Scene(K1W, K1H, false);
                Check("K1 zoomhit: son değer tam 1,0 (0,5–1,0 sn kareleri girdiyle bayt bayt aynı)", new[] { 0.5, 0.6, 0.8, 0.899, 1.0 }.All(t => fx.Render(scene, K1W, K1H, t).SequenceEqual(scene)));
            }
            using (var old = new K1Fx("zoompunch"))
            {
                var o = new double[30];
                for (int i = 0; i < 30; i++) o[i] = K1ScaleAndWidth(old.Render(line, ZW, ZH, i / 30.0))[0];
                Check("bilerek-boz: eski 'zoompunch' 'bir aşma' ölçümünde KALIR (aşma sayısı " + K1Overshoots(o, Array.IndexOf(o, o.Max())) + ")", K1Overshoots(o, Array.IndexOf(o, o.Max())) != 1);
            }

            // bulanıklık ∝ hız
            using (var sharp = new K1Fx("zoomhit", "\"blur\":0"))
            using (var soft = new K1Fx("zoomhit"))
            {
                var extra = new double[30];
                for (int i = 0; i < 30; i++)
                    extra[i] = K1ScaleAndWidth(soft.Render(line, ZW, ZH, i / 30.0))[1] - K1ScaleAndWidth(sharp.Render(line, ZW, ZH, i / 30.0))[1];
                Console.WriteLine("    bulanıklık izi fazlası (px, kare 0–17): " + string.Join(" ", extra.Take(18).Select(v => F(v, "0"))));
                Check("K1 zoomhit: hızlı karede (1) iz uzun (+" + F(extra[1], "0") + " px), yavaşlayan karede (3) daha kısa (+" + F(extra[3], "0") + " px)", extra[1] >= 10 && extra[1] > extra[3]);
                byte[] scene = G52Scene(K1W, K1H, false);
                Check("K1 zoomhit: hız 0 → bulanıklık 0 (t = 0 ve yay bittikten sonra bulanıklık açık = kapalı, bayt bayt)",
                    new[] { 0.0, 0.55, 0.7 }.All(t => soft.Render(scene, K1W, K1H, t).SequenceEqual(sharp.Render(scene, K1W, K1H, t))));
                Check("bilerek-boz: hareketli karede (t = 33 ms) bulanıklık açık ≠ kapalı (kontrol körleşmedi)", !soft.Render(scene, K1W, K1H, 1 / 30.0).SequenceEqual(sharp.Render(scene, K1W, K1H, 1 / 30.0)));
            }
        }

        /// <summary>Tepeden sonra 1'in iki yanına kaç kez "sefer" yapıldı: 1'den 0,005'ten çok uzaklaşan her yeni yön bir sayılır (ilk iniş hariç).</summary>
        private static int K1Overshoots(double[] z, int peak)
        {
            int side = 1, count = 0;
            for (int i = peak; i < z.Length; i++)
            {
                int s = z[i] > 1.005 ? 1 : z[i] < 0.995 ? -1 : 0;
                if (s != 0 && s != side) { side = s; count++; }
            }
            return count;
        }

        // ---------------------------------------------------------------- C. geçişler

        private static byte[] K1Transition(string code, byte[] from, byte[] to, int w, int h, double progress, string paramsJson = null)
        {
            BuiltInEffect be = BuiltInTransitions.LoadAll().First(e => e.Code == code);
            PresetValues v = PresetValues.FromDefaults(be.Descriptor);
            if (paramsJson != null)
                foreach (var p in Newtonsoft.Json.Linq.JObject.Parse("{" + paramsJson + "}").Properties()) v.Floats[p.Name] = (float)p.Value;
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + cr.RawError);
            using (CompiledEffect fx = cr.Effect)
            using (var rend = new TransitionRenderer())
            using (RenderTarget ta = RenderTarget.CreateCpu(w, h))
            using (RenderTarget tb = RenderTarget.CreateCpu(w, h))
            using (RenderTarget td = RenderTarget.CreateCpu(w, h))
            {
                var ti = new TransitionInstance { Effect = fx, Descriptor = be.Descriptor, Values = v, Seed = 3 };
                ta.WriteBytes(from);
                tb.WriteBytes(to);
                rend.Render(ti, ta, tb, td, progress, progress * 0.5, 0.5, 30);
                var o = new byte[w * h * 4];
                td.ReadBytes(o);
                return o;
            }
        }

        private static void K1TransitionChecks()
        {
            Console.WriteLine("  -- K1-C pürüzsüz geçişler: uçlar, sert kesme, kenar, belirlenimlilik");
            byte[] a = G52Scene(K1W, K1H, false), b = G52Scene(K1W, K1H, true);
            byte[] red = K1Image(K1W, K1H, (x, y) => new SKColor(200, 60, 60)), blue = K1Image(K1W, K1H, (x, y) => new SKColor(60, 60, 200));
            foreach (string code in K1Transitions)
            {
                Check("K1 " + code + ": uçlara yakın (0,01 / 0,99) çıkan/giren klibe çok yakın",
                    MeanAbsDiffRgb(K1Transition(code, a, b, K1W, K1H, 0.01), a) < 6 && MeanAbsDiffRgb(K1Transition(code, a, b, K1W, K1H, 0.99), b) < 6);
                Check("K1 " + code + ": aynı girdi iki kez bayt bayt aynı", K1Transition(code, a, b, K1W, K1H, 0.45).SequenceEqual(K1Transition(code, a, b, K1W, K1H, 0.45)));
                Check("K1 " + code + ": renk kayması kapatılabilir (0 ile 0,35 farklı)", !K1Transition(code, a, b, K1W, K1H, 0.45, "\"chroma\":0").SequenceEqual(K1Transition(code, a, b, K1W, K1H, 0.45)));
                int min = 255;
                foreach (double pr in new[] { 0.3, 0.45, 0.5, 0.55, 0.7 })
                {
                    byte[] o = K1Transition(code, red, blue, K1W, K1H, pr);
                    for (int i = 0; i < o.Length; i += 4) min = Math.Min(min, Math.Max(o[i], o[i + 2]));
                }
                Check("K1 " + code + ": hiçbir piksel siyah değil (en koyu pikselin en parlak kanalı " + min + " ≥ 55)", min >= 55);
            }
            foreach (string code in new[] { "whip_smooth", "zoom_smooth" })
            {
                byte[] before = K1Transition(code, red, blue, K1W, K1H, 0.499, "\"chroma\":0"), after = K1Transition(code, red, blue, K1W, K1H, 0.5, "\"chroma\":0");
                Check("K1 " + code + ": kesme serttir (0,499 = yalnız çıkan, 0,5 = yalnız giren; karışım yok)", before.SequenceEqual(red) && after.SequenceEqual(blue));
            }
        }

        // ---------- hayalet ölçümü ----------

        private const int HW = 1280, HH = 720;

        private static byte[] K1Gradient(int lineX, int half)
        {
            return K1Image(HW, HH, (x, y) => Math.Abs(x - lineX) <= half ? SKColors.White : new SKColor(K1Byte(40 + x * 80.0 / HW), K1Byte(40 + x * 80.0 / HW), K1Byte(40 + x * 80.0 / HW)));
        }

        /// <summary>Çizginin bulanıklık profili: (çizgili − çizgisiz) çıktı, orta satırdan ±rows satır ortalaması (yeşil kanal; yatay 5 px yumuşatma).</summary>
        private static double[] K1Profile(string code, int lineX, double progress, string prm, int rows, int half = 3)
        {
            byte[] plain = K1Gradient(-100, half), lined = K1Gradient(lineX, half);
            byte[] with = K1Transition(code, lined, plain, HW, HH, progress, prm), without = K1Transition(code, plain, plain, HW, HH, progress, prm);
            var raw = new double[HW];
            for (int x = 0; x < HW; x++)
            {
                for (int y = HH / 2 - rows; y <= HH / 2 + rows; y++) raw[x] += with[(y * HW + x) * 4 + 1] - without[(y * HW + x) * 4 + 1];
                raw[x] /= 2 * rows + 1;
            }
            var sm = new double[HW];
            for (int x = 2; x < HW - 2; x++) sm[x] = (raw[x - 2] + raw[x - 1] + raw[x] + raw[x + 1] + raw[x + 2]) / 5;
            return sm;
        }

        /// <summary>Yerel tepe sayısı: en büyüğün çeyreği kadar "iniş" ile birbirinden ayrılan tepeler (1 = tek kesintisiz iz).</summary>
        private static int K1Peaks(double[] p)
        {
            double max = p.Max(), need = max * 0.25, low = 0, high = 0;
            if (max < 1) return 0;
            int count = 0; bool rising = true;
            foreach (double v in p)
            {
                if (rising)
                {
                    if (v > high) high = v;
                    else if (high - v >= need) { count++; rising = false; low = v; }
                }
                else
                {
                    if (v < low) low = v;
                    else if (v - low >= need) { rising = true; high = v; }
                }
            }
            return count;
        }

        private static int K1Width(double[] p) { double max = p.Max(); return p.Count(v => v > max * 0.25); }

        private static void K1Ghosts()
        {
            Console.WriteLine("  -- K1-C hayalet ölçümü (1280×720, gri gradyan + ince dikey beyaz çizgi, kesmeden hemen önce)");
            var rows = new[]
            {
                new { Old = "whip", New = "whip_smooth", Line = HW / 2, Pr = 0.49, OldPrm = "\"shift\":0.1", NewPrm = "\"shift\":0.1,\"chroma\":0", Rows = 60, Half = 3 },
                new { Old = "zoomin", New = "zoom_smooth", Line = HW / 2 + 240, Pr = 0.49, OldPrm = (string)null, NewPrm = "\"chroma\":0", Rows = 8, Half = 1 },
            };
            foreach (var r in rows)
            {
                // eski zoomin'in ölçeği 1,25 (kesmede), yeninin 2,3: ikisi de kendi varsayılanıyla
                double[] o = K1Profile(r.Old, r.Line, r.Pr, r.OldPrm, r.Rows, r.Half), n = K1Profile(r.New, r.Line, r.Pr, r.NewPrm, r.Rows, r.Half);
                Console.WriteLine("    TABLO " + r.Old.PadRight(7) + " yerel tepe " + K1Peaks(o) + " (iz " + K1Width(o) + " px)   |   " + r.New.PadRight(12) + " yerel tepe " + K1Peaks(n) + " (iz " + K1Width(n) + " px)");
                Check("K1 " + r.New + ": bulanıklık profilinde tek tepe (hayalet kopya yok)", K1Peaks(n) == 1);
                Check("bilerek-boz: eski '" + r.Old + "' aynı ölçümde birden çok kopya verir (" + K1Peaks(o) + ")", K1Peaks(o) >= 2);
            }
            // push: eskisinde bulanıklık yok (tek keskin kopya) — ölçüm iz genişliğidir
            double[] po = K1Profile("push", HW / 4, 0.49, null, 60), pn = K1Profile("push_smooth", HW / 4, 0.49, "\"chroma\":0", 60);
            Console.WriteLine("    TABLO push    yerel tepe " + K1Peaks(po) + " (iz " + K1Width(po) + " px, bulanıklık yok)   |   push_smooth  yerel tepe " + K1Peaks(pn) + " (iz " + K1Width(pn) + " px)");
            Check("K1 push_smooth: tek tepe, iz eskisinden en az 20 kat geniş (hareket bulanıklığı var)", K1Peaks(pn) == 1 && K1Width(pn) >= 20 * K1Width(po));
        }

        // ---------------------------------------------------------------- altın, hız, temas sayfaları

        private static byte[] K1GoldenFrameOf(string code)
        {
            byte[] a = G52Scene(GW, GH, false);
            if (K1Transitions.Contains(code)) return K1Transition(code, a, G52Scene(GW, GH, true), GW, GH, 0.42);
            using (var fx = new K1Fx(code)) return fx.Render(a, GW, GH, code == "zoomhit" ? 1 / 30.0 : 0.1);
        }

        private static void K1Golden()
        {
            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden");
            foreach (string code in K1Codes.Concat(K1Transitions))
            {
                byte[] got = K1GoldenFrameOf(code);
                if (_updateGolden && (_goldenOnly == null || _goldenOnly.Contains(code)))
                {
                    string srcDir = Path.Combine(FindRepoRoot(), "tools", "EffectsSandbox", "golden");
                    Directory.CreateDirectory(runDir);
                    K1SaveRaw(got, GW, GH, Path.Combine(srcDir, code + ".png"));
                    K1SaveRaw(got, GW, GH, Path.Combine(runDir, code + ".png"));
                }
                string gp = Path.Combine(runDir, code + ".png");
                if (!File.Exists(gp)) { Check("K1 " + code + ": altın kare yok", false, "--update-golden ile üretin"); continue; }
                double ratio = GoldenMatchRatio(LoadPngBytes(gp), got);
                Check("K1 " + code + ": altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= GoldenMinRatio);
            }
        }

        private static void K1SaveRaw(byte[] f, int w, int h, string path)
        {
            using (var bmp = NewBitmap(w, h))
            {
                Marshal.Copy(f, 0, bmp.GetPixels(), f.Length);
                SavePng(bmp, path);
            }
        }

        private static void K1Speed()
        {
            Console.WriteLine("  -- K1 hız (1080p, CPU, ms/kare: 3 turun en iyisi, hareketli kareler)");
            byte[] a = G52Scene(1920, 1080, false), b = G52Scene(1920, 1080, true);
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            foreach (string code in new[] { "hitshake", "zoomhit", "shake", "zoompunch" })
            {
                double best = double.MaxValue;
                using (var fx = new K1Fx(code))
                {
                    var o = new byte[a.Length];
                    fx.Render(a, 1920, 1080, 0.05);
                    for (int rep = 0; rep < 3; rep++)
                    {
                        var sw = Stopwatch.StartNew();
                        for (int i = 1; i <= 6; i++) fx.Render(a, 1920, 1080, i / 60.0);
                        best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 6);
                    }
                }
                Console.WriteLine("    TABLO " + code.PadRight(12) + F(best, "0") + " ms");
                if (K1Codes.Contains(code)) Check("K1 hız " + code + " ≤ 250 ms (strict kapı; ölçülen " + F(best, "0") + ")", !strict || best <= 250);
            }
            foreach (string code in K1Transitions.Concat(new[] { "whip", "zoomin", "push" }))
            {
                double ms = G52TransitionMs(code, a, b);
                Console.WriteLine("    TABLO " + code.PadRight(12) + F(ms, "0") + " ms");
                if (K1Transitions.Contains(code)) Check("K1 hız " + code + " ≤ 250 ms (strict kapı; ölçülen " + F(ms, "0") + ")", !strict || ms <= 250);
            }
        }

        /// <summary>Gözle inceleme sahnesi: gökyüzü, tepeler, binalar ve koşan bir figür. second: akşam renkleri, figür solda.</summary>
        private static byte[] K1Scene(int w, int h, bool second)
        {
            using (var bmp = NewBitmap(w, h))
            {
                using (var c = new SKCanvas(bmp))
                using (var p = new SKPaint { IsAntialias = true })
                {
                    float k = h / 360f;
                    c.Scale(k, k);
                    using (var sky = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 260),
                        second ? new[] { new SKColor(40, 20, 70), new SKColor(240, 120, 70) } : new[] { new SKColor(40, 110, 210), new SKColor(190, 225, 250) }, null, SKShaderTileMode.Clamp))
                    { p.Shader = sky; c.DrawRect(0, 0, 640, 360, p); p.Shader = null; }
                    p.Color = second ? new SKColor(255, 200, 90) : new SKColor(255, 240, 170);
                    c.DrawCircle(second ? 160 : 520, 70, 30, p);
                    for (int i = 0; i < 9; i++)
                    {
                        float x = i * 74 - 10, top = 120 + (i * 53 % 90);
                        p.Color = second ? new SKColor((byte)(55 + i * 8), 40, 80) : new SKColor((byte)(90 + i * 9), (byte)(120 + i * 6), 150);
                        c.DrawRect(x, top, 56, 260 - top, p);
                        p.Color = second ? new SKColor(255, 210, 110) : new SKColor(230, 240, 255);
                        for (float wy = top + 10; wy < 245; wy += 22)
                            for (float wx = x + 8; wx < x + 48; wx += 16) c.DrawRect(wx, wy, 8, 12, p);
                    }
                    p.Color = second ? new SKColor(70, 45, 60) : new SKColor(70, 150, 80);
                    c.DrawRect(0, 258, 640, 102, p);
                    p.Color = new SKColor(235, 235, 235);
                    for (int i = 0; i < 8; i++) c.DrawRect(i * 90 + 10, 318, 45, 6, p);
                    // figür
                    float fx = second ? 210 : 330;
                    p.Color = new SKColor(20, 20, 30); p.StrokeWidth = 13; p.StrokeCap = SKStrokeCap.Round;
                    c.DrawLine(fx, 235, fx - 32, 275, p); c.DrawLine(fx - 32, 275, fx - 58, 270, p);     // arka bacak
                    c.DrawLine(fx, 235, fx + 28, 265, p); c.DrawLine(fx + 28, 265, fx + 24, 305, p);     // ön bacak
                    p.Color = second ? new SKColor(40, 160, 200) : new SKColor(220, 50, 50); p.StrokeWidth = 30;
                    c.DrawLine(fx, 232, fx + 14, 180, p);                                                 // gövde
                    p.Color = new SKColor(225, 170, 130); p.StrokeWidth = 9;
                    c.DrawLine(fx + 12, 188, fx - 22, 208, p); c.DrawLine(fx + 12, 188, fx + 48, 196, p); // kollar
                    c.DrawCircle(fx + 19, 154, 18, p);
                    p.Color = SKColors.White;
                    c.DrawCircle(fx + 78, 296, 14, p);                                                    // top
                    using (var font = new SKFont(SKTypeface.Default, 34)) c.DrawText(second ? "İKİNCİ KLİP" : "BİRİNCİ KLİP", 16, 44, font, p);
                }
                return ToBytes(bmp);
            }
        }

        private static void K1Sheets()
        {
            string dir = Path.Combine(_work, "k1_1");
            Directory.CreateDirectory(dir);
            const int w = 640, h = 360;
            byte[] a = K1Scene(w, h, false), b = K1Scene(w, h, true);

            foreach (var pair in new[] { new { Old = "shake", New = "hitshake", Times = new[] { 0, 1, 2, 3, 4, 6, 9, 14 } },
                                         new { Old = "zoompunch", New = "zoomhit", Times = new[] { 0, 1, 2, 3, 5, 7, 9, 14 } } })
            {
                var cells = new List<byte[]>[] { new List<byte[]>(), new List<byte[]>() };
                for (int s = 0; s < 2; s++)
                    using (var fx = new K1Fx(s == 0 ? pair.Old : pair.New))
                        foreach (int fr in pair.Times) cells[s].Add(fx.Render(a, w, h, fr / 30.0));
                K1Sheet(Path.Combine(dir, pair.New + ".png"), "ESKİ " + pair.Old, "YENİ " + pair.New, pair.Times.Select(t => "kare " + t).ToArray(), cells[0], cells[1], w, h);
            }
            var prs = new[] { 0.15, 0.3, 0.4, 0.47, 0.53, 0.6, 0.7, 0.85 };
            foreach (var pair in new[] { new { Old = "whip", New = "whip_smooth" }, new { Old = "zoomin", New = "zoom_smooth" }, new { Old = "push", New = "push_smooth" } })
            {
                // eski geçişin eğrisini motor uygular (inOutCubic/linear); yeniler eğriyi kendi içinde yapar
                string curve = BuiltInTransitions.LoadAll().First(e => e.Code == pair.Old).Sksl.Contains("\"curve\": \"inOutCubic\"") ? "cubic" : "linear";
                var old = prs.Select(t => K1Transition(pair.Old, a, b, w, h, curve == "cubic" ? (t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2) : t)).ToList();
                var nw = prs.Select(t => K1Transition(pair.New, a, b, w, h, t)).ToList();
                K1Sheet(Path.Combine(dir, pair.New + ".png"), "ESKİ " + pair.Old, "YENİ " + pair.New, prs.Select(t => "%" + F(t * 100, "0")).ToArray(), old, nw, w, h);
            }
            Console.WriteLine("    temas sayfaları: " + dir);
        }

        /// <summary>İki sütun (eski | yeni), her satır bir an. Hücre 400×225.</summary>
        private static void K1Sheet(string path, string leftTitle, string rightTitle, string[] labels, List<byte[]> left, List<byte[]> right, int w, int h)
        {
            const int cw = 400, ch = 225, head = 28;
            using (var sheet = new SKBitmap(cw * 2 + 8, head + labels.Length * (ch + 4)))
            using (var c = new SKCanvas(sheet))
            using (var font = new SKFont(SKTypeface.Default, 18))
            using (var p = new SKPaint { IsAntialias = true, Color = SKColors.White })
            {
                c.Clear(new SKColor(20, 20, 24));
                c.DrawText(leftTitle, 8, 20, font, p);
                c.DrawText(rightTitle, cw + 16, 20, font, p);
                for (int i = 0; i < labels.Length; i++)
                    for (int s = 0; s < 2; s++)
                        using (var bmp = NewBitmap(w, h))
                        {
                            Marshal.Copy((s == 0 ? left : right)[i], 0, bmp.GetPixels(), w * h * 4);
                            var dst = new SKRect(s * (cw + 8), head + i * (ch + 4), s * (cw + 8) + cw, head + i * (ch + 4) + ch);
                            using (var img = SKImage.FromBitmap(bmp))
                                c.DrawImage(img, new SKRect(0, 0, w, h), dst, new SKSamplingOptions(SKCubicResampler.Mitchell), null);
                            c.DrawRect(dst.Left, dst.Top, 70, 22, new SKPaint { Color = new SKColor(0, 0, 0, 170) });
                            c.DrawText(labels[i], dst.Left + 5, dst.Top + 17, font, p);
                        }
                SavePng(sheet, path);
            }
        }
    }
}
