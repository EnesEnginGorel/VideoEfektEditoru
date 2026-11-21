using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G51 efekt fabrikası: 14 yeni efekt (chromaradial, displace, kaleido, tunnel, hexmosaic, oldfilm, edges, thermal, riso, tiltshift, sharpen, rain, ledscreen, glitchslice).
    /// Her efekt için: biçim (stil, açıklama, zar, birim), uEnv = 0 → kare aynı, belirlenimlilik, çözünürlükten bağımsızlık, "gözle" sayısal ölçüm
    /// (kaleido simetrisi, thermal rampası, hexmosaic hücre içi tek renk …), hız. Her grupta "bilerek-boz".
    /// </summary>
    internal static partial class Program
    {
        internal static readonly string[] G51Codes =
        {
            "chromaradial", "displace", "kaleido", "tunnel", "hexmosaic", "oldfilm", "edges",
            "thermal", "riso", "tiltshift", "sharpen", "rain", "ledscreen", "glitchslice"
        };

        private static bool G51Strict { get { return Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1"; } }

        private static void StepG51All()
        {
            G51Format();
            G51Basics();
            G51Eyes();
            G51Resolution();
            G51Speed();
        }

        // ---------------------------------------------------------------- yardımcılar

        private const int SW = 640, SH = 360;   // sınama kare boyutu (1080p'nin 1/3'ü)

        /// <summary>Tek renkli kare (BGRA, opak).</summary>
        private static byte[] G51Flat(int w, int h, byte r, byte g, byte b)
        {
            var f = new byte[w * h * 4];
            for (int i = 0; i < f.Length; i += 4) { f[i] = b; f[i + 1] = g; f[i + 2] = r; f[i + 3] = 255; }
            return f;
        }

        /// <summary>Piksel başına bağımsız renkli "gürültü" karesi: yan yana iki piksel hemen hiç eşit değildir (hücre içi tek renk ölçümü için).</summary>
        private static byte[] G51Noise(int w, int h)
        {
            var f = new byte[w * h * 4];
            uint s = 12345;
            for (int i = 0; i < f.Length; i += 4)
            {
                s = s * 1664525u + 1013904223u;
                f[i] = (byte)(40 + ((s >> 8) % 180));
                s = s * 1664525u + 1013904223u;
                f[i + 1] = (byte)(40 + ((s >> 8) % 180));
                s = s * 1664525u + 1013904223u;
                f[i + 2] = (byte)(40 + ((s >> 8) % 180));
                f[i + 3] = 255;
            }
            return f;
        }

        private static int G51B(byte[] f, int w, int x, int y) { return f[(y * w + x) * 4]; }
        private static int G51Gc(byte[] f, int w, int x, int y) { return f[(y * w + x) * 4 + 1]; }
        private static int G51R(byte[] f, int w, int x, int y) { return f[(y * w + x) * 4 + 2]; }

        private static double G51Luma(byte[] f, int w, int x, int y)
        {
            int i = (y * w + x) * 4;
            return 0.2126 * f[i + 2] + 0.7152 * f[i + 1] + 0.0722 * f[i];
        }

        private static string G51Pre(string inner) { return "{\"params\":{" + inner + "}}"; }

        /// <summary>Efekti zarf tepesinde ya da verilen anda çizer (G58Render'ın kısası).</summary>
        private static byte[] G51Peak(string code, byte[] input, int w, int h, string preset = null, double? t = null)
        {
            return G58Render(code, w, h, input, preset, t);
        }

        /// <summary>Kareyi çalışma klasörüne PNG olarak yazar (bir ölçüm tutmayınca gözle bakmak için).</summary>
        private static void G51Dump(string name, byte[] f, int w, int h)
        {
            using (var bmp = NewBitmap(w, h))
            {
                System.Runtime.InteropServices.Marshal.Copy(f, 0, bmp.GetPixels(), f.Length);
                SavePng(bmp, System.IO.Path.Combine(_work, name + ".png"));
            }
        }

        /// <summary>Kareyi tamsayı katsayıyla küçült (n×n kutu ortalaması).</summary>
        private static byte[] G51Down(byte[] src, int w, int h, int n)
        {
            int w2 = w / n, h2 = h / n;
            var o = new byte[w2 * h2 * 4];
            for (int y = 0; y < h2; y++)
                for (int x = 0; x < w2; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int s = 0;
                        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) s += src[((y * n + j) * w + x * n + i) * 4 + c];
                        o[(y * w2 + x) * 4 + c] = (byte)((s + n * n / 2) / (n * n));
                    }
            return o;
        }

        // ---------------------------------------------------------------- 1. biçim

        /// <summary>Efekt biçim kurallarına (stil, açıklama, zar, gelişmiş) uyuyor mu? Uymuyorsa nedenini döndürür; uyuyorsa null.</summary>
        private static string G51FormatProblem(EffectDescriptor d, string[] pxParams)
        {
            if (d.Styles.Count < 2 || d.Styles.Count > 4) return "stil sayısı " + d.Styles.Count + " (2–4 olmalı)";
            foreach (var p in d.Params)
                if (string.IsNullOrWhiteSpace(p.Description)) return "'" + p.Name + "' parametresinde @desc yok";
            if (!d.Params.Any(p => p.HasDice)) return "hiçbir parametrede @dice yok";
            if (!d.Params.Any(p => p.Group == "advanced")) return "yan ayar yok (@group advanced)";
            foreach (string name in pxParams)
            {
                var p = d.Params.FirstOrDefault(x => x.Name == name);
                if (p == null) return "'" + name + "' parametresi yok";
                if (p.Unit != "px") return "'" + name + "' parametresi @unit px değil";
            }
            return null;
        }

        private static readonly Dictionary<string, string[]> G51PxParams = new Dictionary<string, string[]>
        {
            { "chromaradial", new[] { "strength" } }, { "displace", new[] { "cell", "amount" } }, { "kaleido", new string[0] }, { "tunnel", new string[0] },
            { "hexmosaic", new[] { "cell", "gap" } }, { "oldfilm", new string[0] }, { "edges", new[] { "width" } }, { "thermal", new string[0] },
            { "riso", new[] { "misreg" } }, { "tiltshift", new[] { "blur" } }, { "sharpen", new[] { "radius" } }, { "rain", new[] { "dropLen", "thickness" } },
            { "ledscreen", new[] { "cell" } }, { "glitchslice", new[] { "sliceHeight", "maxShift", "split" } },
        };

        private static readonly Dictionary<string, string> G51Category = new Dictionary<string, string>
        {
            { "chromaradial", "Bozulma" }, { "displace", "Bozulma" }, { "kaleido", "Bozulma" }, { "tunnel", "Bozulma" }, { "hexmosaic", "Doku" }, { "oldfilm", "Doku" },
            { "edges", "Stil" }, { "thermal", "Renk" }, { "riso", "Stil" }, { "tiltshift", "Bozulma" }, { "sharpen", "Renk" }, { "rain", "Doğa" }, { "ledscreen", "Doku" }, { "glitchslice", "Darbe" },
        };

        private static void G51Format()
        {
            var all = BuiltInEffects.LoadAll();
            Check("G51: 14 yeni efekt katalogda (BuiltInEffects) yüklendi", G51Codes.All(c => all.Any(e => e.Code == c)), string.Join(",", G51Codes.Where(c => !all.Any(e => e.Code == c))));
            foreach (string code in G51Codes)
            {
                var d = Descriptor(code);
                string problem = G51FormatProblem(d, G51PxParams[code]);
                Check("G51 " + code + ": biçim (2–4 stil, her parametrede @desc, @dice, @group advanced, piksel parametreleri @unit px)", problem == null, problem);
                Check("G51 " + code + ": kategori " + d.Meta.Category + " (beklenen " + G51Category[code] + ") ve listede", d.Meta.Category == G51Category[code] && EffectCategories.IsKnown(d.Meta.Category));
                var env = d.Meta.Envelope;
                bool pulse = code == "glitchslice";
                Check("G51 " + code + ": zarf " + (pulse ? "kısa darbe" : "sürekli") + " (" + env.AttackMs + "/" + env.HoldMs + "/" + env.DecayMs + " ms)",
                    pulse ? env.HoldMs <= 300 && env.DecayMs <= 400 : env.HoldMs >= 1000);
                var r = EffectCompiler.Compile(Resource(code));
                Check("G51 " + code + ": derlenir (" + (d.IsMultiPass ? d.Passes.Count + " geçiş" : "tek geçiş") + ")", r.Success, string.Join(" | ", r.Errors));
                if (r.Success) r.Effect.Dispose();
                // her stil gerçekten uygulanabilir parametreler içeriyor: ayrıştırma zaten doğrular; stil adları Türkçe ve eşsiz
                Check("G51 " + code + ": stil adları eşsiz", d.Styles.Select(s => s.Name.ToLowerInvariant()).Distinct().Count() == d.Styles.Count);
            }
            Check("G51 blend: yağmur 'screen' overlay, öteki 13 efekt 'normal'", Descriptor("rain").Meta.Blend == "screen" && G51Codes.Where(c => c != "rain").All(c => Descriptor(c).Meta.Blend == "normal"));
            Check("G51 çok geçişli: displace, oldfilm, edges, riso, tiltshift, sharpen, rain; tek geçişli: öteki 7",
                new[] { "displace", "oldfilm", "edges", "riso", "tiltshift", "sharpen", "rain" }.All(c => Descriptor(c).IsMultiPass) &&
                new[] { "chromaradial", "kaleido", "tunnel", "hexmosaic", "thermal", "ledscreen", "glitchslice" }.All(c => !Descriptor(c).IsMultiPass));
            // tutamaklar
            Check("G51 chromaradial/kaleido/tunnel: merkez tutamağı var", new[] { "chromaradial", "kaleido", "tunnel" }.All(c => Descriptor(c).Handles.Any(h => h.Kind == "point")));

            // bilerek-boz: biçim denetleyicisi kusurlu efekti yakalar (açıklamasız parametre, tek stil, zarsız)
            string noDesc = "/*{ \"schemaVersion\": 1, \"code\": \"deneme\", \"name\": \"D\", \"category\": \"Genel\", \"description\": \"T.\", \"blend\": \"normal\", \"envelope\": { \"attackMs\": 40, \"holdMs\": 100, \"decayMs\": 100, \"curve\": \"exp\" }," +
                           " \"styles\": [ { \"name\": \"Tek\", \"params\": { \"a\": 1 } } ] }*/\nuniform shader image;\nuniform float a;   // @label \"A\" @min 0 @max 2 @default 1\nhalf4 main(float2 p) { return image.eval(p); }\n";
            var bad = EffectDescriptor.Parse(noDesc);
            Check("bilerek-boz: açıklamasız parametreli, tek stilli, zarsız efekt biçim denetiminden DÜŞER", bad.Success && G51FormatProblem(bad.Descriptor, new string[0]) != null,
                bad.Success ? G51FormatProblem(bad.Descriptor, new string[0]) : string.Join(" | ", bad.Errors));
        }

        // ---------------------------------------------------------------- 2. temel: uEnv = 0, belirlenimlilik

        private static void G51Basics()
        {
            byte[] scene = ToBytes(GoldenImage(SW, SH));
            foreach (string code in G51Codes)
            {
                // uEnv = 0 (zarfın ilk anı): kare bayt bayt aynı (rain overlay'de siyah → screen kareyi değiştirmez)
                byte[] zero = G51Peak(code, scene, SW, SH, null, 0.0);
                Check("G51 " + code + ": uEnv = 0 → kare bayt bayt aynı", zero.SequenceEqual(scene));
                byte[] a = G51Peak(code, scene, SW, SH), b = G51Peak(code, scene, SW, SH);
                Check("G51 " + code + ": belirlenimlilik, iki koşu bayt bayt aynı", a.SequenceEqual(b));
                Check("bilerek-boz: G51 " + code + " tepe karesi girdiden FARKLI (efekt gerçekten çizdi)", !a.SequenceEqual(scene), "ortalama fark " + F(G58MeanDiff(a, scene), "0.00"));
            }
        }

        // ---------------------------------------------------------------- 3. gözle ölçüm

        private static void G51Eyes()
        {
            G51Chroma();
            G51Displace();
            G51KaleidoTunnel();
            G51Hex();
            G51OldFilm();
            G51Edges();
            G51Thermal();
            G51Riso();
            G51Tilt();
            G51Sharpen();
            G51Rain();
            G51Led();
            G51Glitch();
        }

        private static void G51Chroma()
        {
            // siyah zemin + sağ kenara yakın dikey beyaz çubuk (x 556..563) + merkezde beyaz disk
            var f = new byte[SW * SH * 4];
            for (int i = 3; i < f.Length; i += 4) f[i] = 255;
            for (int y = 0; y < SH; y++)
                for (int x = 0; x < SW; x++)
                {
                    bool bar = x >= 556 && x < 564;
                    double dx = x + 0.5 - SW / 2.0, dy = y + 0.5 - SH / 2.0;
                    bool disk = dx * dx + dy * dy < 20.0 * 20.0;
                    if (bar || disk) { int i = (y * SW + x) * 4; f[i] = f[i + 1] = f[i + 2] = 255; }
                }
            Func<byte[], Func<byte[], int, int, int, int>, int> peak = (o, chan) =>
            {
                int best = -1, bx = 0;
                for (int x = 520; x < 600; x++) { int v = chan(o, SW, x, SH / 2); if (v > best) { best = v; bx = x; } }
                // aynı tepe değerli ilk-son aralığın ortası (çubuk 8 piksel olduğundan düz tepe oluşur)
                int lo = bx, hi = bx;
                for (int x = 520; x < 600; x++) if (chan(o, SW, x, SH / 2) >= best - 3) { lo = Math.Min(lo == bx ? x : lo, x); hi = Math.Max(hi, x); }
                return (lo + hi) / 2;
            };
            byte[] o24 = G51Peak("chromaradial", f, SW, SH, G51Pre("\"strength\":24,\"edgeBias\":0"));
            int rx = peak(o24, G51R), bx2 = peak(o24, G51B), gx = peak(o24, G51Gc);
            Check("G51 chromaradial: sağ kenardaki beyaz çubukta mavi ve kırmızı kanal ayrışır (kırmızı x=" + rx + ", yeşil " + gx + ", mavi " + bx2 + "; mavi − kırmızı ≥ 5 px)", bx2 - rx >= 5 && Math.Abs(gx - (rx + bx2) / 2) <= 2);
            bool centerSame = true;
            for (int y = SH / 2 - 3; y <= SH / 2 + 3; y++) for (int x = SW / 2 - 3; x <= SW / 2 + 3; x++)
                    for (int c = 0; c < 3; c++) if (Math.Abs(o24[(y * SW + x) * 4 + c] - f[(y * SW + x) * 4 + c]) > 2) centerSame = false;
            Check("G51 chromaradial: merkez temiz (merkezdeki disk girdiyle aynı, fark ≤ 2)", centerSame);
            byte[] o0 = G51Peak("chromaradial", f, SW, SH, G51Pre("\"strength\":0"));
            int rx0 = peak(o0, G51R), bx0 = peak(o0, G51B);
            Check("bilerek-boz: chromaradial kayma 0 → kırmızı ve mavi çubuk AYNI yerde (" + rx0 + " = " + bx0 + "), ayrışma kriteri (≥ 5 px) sağlanmaz", bx0 - rx0 < 5 && o0.SequenceEqual(f));
            byte[] oc = G51Peak("chromaradial", f, SW, SH, G51Pre("\"strength\":24,\"edgeBias\":0,\"cx\":0.9,\"cy\":0.5"));
            int rxc = peak(oc, G51R), bxc = peak(oc, G51B);
            Check("chromaradial: merkez çubuğa taşınınca (cx=0.9) çubuktaki ayrışma küçülür (" + (bxc - rxc) + " < " + (bx2 - rx) + " px)", Math.Abs(bxc - rxc) < bx2 - rx);
        }

        private static void G51Displace()
        {
            byte[] scene = ToBytes(GoldenImage(SW, SH));
            byte[] o = G51Peak("displace", scene, SW, SH);
            double md = G58MeanDiff(o, scene);
            Check("G51 displace: varsayılan bükme görüntüyü kaydırır (ortalama fark " + F(md, "0.0") + " > 1.5)", md > 1.5);
            byte[] o0 = G51Peak("displace", scene, SW, SH, G51Pre("\"amount\":0"));
            Check("bilerek-boz: displace bükme 0 → kare bayt bayt aynı (kayma ölçüsü 0'da hiçbir şey kaydırmıyor)", o0.SequenceEqual(scene));
            byte[] t1 = G51Peak("displace", scene, SW, SH, null, 0.5), t2 = G51Peak("displace", scene, SW, SH, null, 1.5);
            double flowDiff = G58MeanDiff(t1, t2);
            Check("G51 displace: akış — iki farklı anda harita farklı (ortalama fark " + F(flowDiff, "0.0") + " > 0.5)", flowDiff > 0.5);
            byte[] f1 = G51Peak("displace", scene, SW, SH, G51Pre("\"flow\":0"), 0.5), f2 = G51Peak("displace", scene, SW, SH, G51Pre("\"flow\":0"), 1.5);
            Check("bilerek-boz: displace akış 0 → iki anda AYNI kare (harita donuk; zaman farkı kontrolü körleşmedi)", f1.SequenceEqual(f2) && !f1.SequenceEqual(scene));
            // yumuşaklık: yatay gradyan girdide kayma haritası pürüzsüzse çıkış da pürüzsüz — komşu piksel farkı küçük
            var grad = new byte[SW * SH * 4];
            for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++) { int i = (y * SW + x) * 4; byte v = (byte)(x * 255 / (SW - 1)); grad[i] = grad[i + 1] = grad[i + 2] = v; grad[i + 3] = 255; }
            byte[] og = G51Peak("displace", grad, SW, SH);
            int maxJump = 0;
            for (int y = 0; y < SH; y++) for (int x = 1; x < SW; x++) maxJump = Math.Max(maxJump, Math.Abs(G51Gc(og, SW, x, y) - G51Gc(og, SW, x - 1, y)));
            Check("G51 displace: harita pürüzsüz — gradyan girdide komşu pikseller arası en büyük sıçrama " + maxJump + " ≤ 12 (basamak/dikiş yok)", maxJump <= 12);
        }

        /// <summary>Yatay eksene (y → H−1−y) göre aynalı piksel çiftlerinin yüzde kaçı eşit (kanal farkı ≤ tol)? shift: ikinci pikselin x kayması (bilerek-boz).</summary>
        private static double G51MirrorMatch(byte[] f, int w, int h, int shift, int tol)
        {
            int ok = 0, n = 0;
            for (int y = 0; y < h / 2; y++)
                for (int x = 10; x < w - 10; x += 3)
                {
                    int i = (y * w + x) * 4, j = ((h - 1 - y) * w + x + shift) * 4;
                    n++;
                    if (Math.Abs(f[i] - f[j]) <= tol && Math.Abs(f[i + 1] - f[j + 1]) <= tol && Math.Abs(f[i + 2] - f[j + 2]) <= tol) ok++;
                }
            return 100.0 * ok / n;
        }

        private static void G51KaleidoTunnel()
        {
            byte[] scene = ToBytes(GoldenImage(SW, SH));
            byte[] nz = G51Noise(SW, SH);   // piksel başına bağımsız renk: simetri ölçümü en zor girdide yapılır
            // kaleido: dönüş 0 → yatay eksen (merkezden geçen) bir dilim sınırı; eksene göre aynalanan iki piksel eşit olmalı
            byte[] k = G51Peak("kaleido", nz, SW, SH, G51Pre("\"slices\":6,\"rotation\":0,\"spin\":0"));
            double sym = G51MirrorMatch(k, SW, SH, 0, 6);
            Check("G51 kaleido: açıyla aynalanan pikseller eşit (yatay eksene göre %" + F(sym, "0.0") + " ≥ %97)", sym >= 97.0);
            double symBad = G51MirrorMatch(k, SW, SH, 9, 6);
            Check("bilerek-boz: kaleido — aynalanan çiftin ikinci pikseli 9 px kaydırılırsa simetri testi KALDI (%" + F(symBad, "0.0") + " < %80)", symBad < 80.0);
            double symIn = G51MirrorMatch(nz, SW, SH, 0, 6);
            Check("bilerek-boz: kaleido — girdinin kendisi simetrik DEĞİL (%" + F(symIn, "0.0") + " < %80), yani simetriyi efekt kurdu", symIn < 80.0);
            byte[] k3 = G51Peak("kaleido", nz, SW, SH, G51Pre("\"slices\":3,\"rotation\":0,\"spin\":0"));
            Check("G51 kaleido: dilim sayısı değişince desen değişir (3 dilim ≠ 6 dilim)", G58MeanDiff(k, k3) > 3);
            byte[] kr = G51Peak("kaleido", nz, SW, SH, G51Pre("\"slices\":6,\"rotation\":30,\"spin\":0"));
            Check("G51 kaleido: dönüş açısı deseni döndürür (30° ≠ 0°)", G58MeanDiff(k, kr) > 3);

            // tunnel: sides = 2 → yatay eksene göre aynalı; merkez karanlık; ileri akış zamanla değişir
            byte[] tu = G51Peak("tunnel", nz, SW, SH, G51Pre("\"sides\":2"));
            double tsym = G51MirrorMatch(tu, SW, SH, 0, 6);
            Check("G51 tunnel: yatay eksene göre simetrik (%" + F(tsym, "0.0") + " ≥ %97)", tsym >= 97.0);
            Check("bilerek-boz: tunnel — kaydırılmış piksel çifti simetri testinden DÜŞER (%" + F(G51MirrorMatch(tu, SW, SH, 9, 6), "0.0") + " < %80)", G51MirrorMatch(tu, SW, SH, 9, 6) < 80.0);
            byte[] flat = G51Flat(SW, SH, 200, 200, 200);
            byte[] tf = G51Peak("tunnel", flat, SW, SH);
            double center = G51Luma(tf, SW, SW / 2, SH / 2), ring = G51Luma(tf, SW, SW / 2 + 200, SH / 2);
            Check("G51 tunnel: merkez karanlık (" + F(center, "0") + " < 70) ve halka parlak (" + F(ring, "0") + " ≥ 190)", center < 70 && ring >= 190);
            byte[] tf0 = G51Peak("tunnel", flat, SW, SH, G51Pre("\"fog\":0"));
            Check("bilerek-boz: tunnel sis 0 → merkez de parlak (" + F(G51Luma(tf0, SW, SW / 2, SH / 2), "0") + " ≥ 190); karanlık ölçümü körleşmedi", G51Luma(tf0, SW, SW / 2, SH / 2) >= 190);
            byte[] ta = G51Peak("tunnel", scene, SW, SH, null, 0.5), tb = G51Peak("tunnel", scene, SW, SH, null, 1.1);
            Check("G51 tunnel: ileri akış — iki anda desen farklı (ortalama fark " + F(G58MeanDiff(ta, tb), "0.0") + " > 2)", G58MeanDiff(ta, tb) > 2);
            byte[] sa = G51Peak("tunnel", scene, SW, SH, G51Pre("\"speed\":0"), 0.5), sb = G51Peak("tunnel", scene, SW, SH, G51Pre("\"speed\":0"), 1.1);
            Check("bilerek-boz: tunnel hız 0 → iki anda AYNI kare", sa.SequenceEqual(sb));
        }

        private static void G51Hex()
        {
            byte[] noise = G51Noise(SW, SH);
            string pre = G51Pre("\"cell\":90,\"gap\":0,\"variation\":0");   // 90 px (1080p) = 30 px bu karede
            byte[] o = G51Peak("hexmosaic", noise, SW, SH, pre);
            long same = 0, total = 0;
            for (int y = 0; y < SH; y++) for (int x = 1; x < SW; x++)
                {
                    int i = (y * SW + x) * 4, j = i - 4;
                    total++;
                    if (o[i] == o[j] && o[i + 1] == o[j + 1] && o[i + 2] == o[j + 2]) same++;
                }
            double fr = 100.0 * same / total, frIn = 0;
            { long s2 = 0; for (int y = 0; y < SH; y++) for (int x = 1; x < SW; x++) { int i = (y * SW + x) * 4, j = i - 4; if (noise[i] == noise[j] && noise[i + 1] == noise[j + 1] && noise[i + 2] == noise[j + 2]) s2++; } frIn = 100.0 * s2 / total; }
            Check("G51 hexmosaic: hücre içi tek renk — yan yana pikselin %" + F(fr, "0.0") + "'i eşit (≥ %90)", fr >= 90.0);
            Check("bilerek-boz: hexmosaic — girdi (gürültü) için aynı ölçüm %" + F(frIn, "0.0") + " < %10: ölçüm hücreyi gerçekten ayırt ediyor", frIn < 10.0);
            var colors = new HashSet<int>();
            for (int i = 0; i < o.Length; i += 4) colors.Add(o[i] | (o[i + 1] << 8) | (o[i + 2] << 16));
            // 30 px'lik (merkezler arası) altıgenler: alan = (√3/2)·30² ≈ 779 px² → 640×360 / 779 ≈ 296 hücre (+kenar hücreleri)
            Check("G51 hexmosaic: farklı renk sayısı " + colors.Count + " ≈ altıgen sayısı (200–420)", colors.Count >= 200 && colors.Count <= 420);
            // çizgi: gap 3 → hücre kenarlarında çizgi rengi (koyu), hücre içinde değil
            byte[] og = G51Peak("hexmosaic", G51Flat(SW, SH, 220, 220, 220), SW, SH, G51Pre("\"cell\":90,\"gap\":3,\"variation\":0,\"lineColor\":\"#000000\""));
            int darkPx = 0; for (int i = 0; i < og.Length; i += 4) if (og[i + 1] < 60) darkPx++;
            double darkPct = 100.0 * darkPx / (SW * SH);
            Check("G51 hexmosaic: çizgi (gap 3 px) hücre kenarlarını siyahla çizer (koyu piksel %" + F(darkPct, "0.0") + " ∈ [3, 25])", darkPct >= 3 && darkPct <= 25);
            byte[] og0 = G51Peak("hexmosaic", G51Flat(SW, SH, 220, 220, 220), SW, SH, G51Pre("\"cell\":90,\"gap\":0,\"variation\":0"));
            Check("bilerek-boz: hexmosaic çizgi 0 → düz renkte çıktı AYNI renk (koyu piksel yok)", og0.SequenceEqual(G51Flat(SW, SH, 220, 220, 220)));
        }

        private static void G51OldFilm()
        {
            byte[] gray = G51Flat(SW, SH, 128, 128, 128);
            byte[] o = G51Peak("oldfilm", gray, SW, SH, G51Pre("\"sepia\":1,\"dust\":0,\"scratches\":0,\"flicker\":0,\"vignette\":0"));
            int cr = G51R(o, SW, SW / 2, SH / 2), cg = G51Gc(o, SW, SW / 2, SH / 2), cb = G51B(o, SW, SW / 2, SH / 2);
            Check("G51 oldfilm: sepya — gri girdi kahverengiye döner (R " + cr + " > G " + cg + " > B " + cb + ", R − B ≥ 25)", cr > cg && cg > cb && cr - cb >= 25);
            byte[] ob = G51Peak("oldfilm", G51Flat(SW, SH, 30, 60, 200), SW, SH, G51Pre("\"sepia\":0,\"dust\":0,\"scratches\":0,\"flicker\":0,\"vignette\":0"));
            byte[] os = G51Peak("oldfilm", G51Flat(SW, SH, 30, 60, 200), SW, SH, G51Pre("\"sepia\":1,\"dust\":0,\"scratches\":0,\"flicker\":0,\"vignette\":0"));
            Check("bilerek-boz: oldfilm sepya 0 → mavi girdi mavi kalır (B > R), sepya 1 → sıcak (R > B)", G51B(ob, SW, 100, 100) > G51R(ob, SW, 100, 100) + 50 && G51R(os, SW, 100, 100) > G51B(os, SW, 100, 100));
            byte[] ov = G51Peak("oldfilm", gray, SW, SH, G51Pre("\"sepia\":0,\"dust\":0,\"scratches\":0,\"flicker\":0,\"vignette\":0.8"));
            double lc = G51Luma(ov, SW, SW / 2, SH / 2), le = G51Luma(ov, SW, 2, 2);
            Check("G51 oldfilm: köşe kararması — köşe (" + F(le, "0") + ") merkezden (" + F(lc, "0") + ") ≥ 30 koyu", lc - le >= 30);
            Check("bilerek-boz: oldfilm vinyet 0 → köşe = merkez (fark ≤ 2)", Math.Abs(G51Luma(o, SW, 2, 2) - G51Luma(o, SW, SW / 2, SH / 2)) <= 2);
            // çizik: dikey çizgi — orta satırda bir sütun belirgin açık
            string scr = G51Pre("\"sepia\":0,\"dust\":0,\"scratches\":1,\"flicker\":0,\"vignette\":0");
            byte[] osc = G51Peak("oldfilm", G51Flat(SW, SH, 100, 100, 100), SW, SH, scr);
            int mx = 0; var row = new List<int>(); for (int x = 0; x < SW; x++) { int v = G51Gc(osc, SW, x, SH / 2); row.Add(v); mx = Math.Max(mx, v); }
            row.Sort();
            Check("G51 oldfilm: dikey çizik — orta satırda açık sütun (en büyük " + mx + " − ortanca " + row[row.Count / 2] + " ≥ 25)", mx - row[row.Count / 2] >= 25);
            byte[] osc0 = G51Peak("oldfilm", G51Flat(SW, SH, 100, 100, 100), SW, SH, G51Pre("\"sepia\":0,\"dust\":0,\"scratches\":0,\"flicker\":0,\"vignette\":0"));
            Check("bilerek-boz: oldfilm çizik 0 → orta satır düz (aynı değer)", Enumerable.Range(0, SW).Select(x => G51Gc(osc0, SW, x, SH / 2)).Distinct().Count() == 1);
            // kare başına değişim: iki farklı karede toz/çizik/titreme farklı
            byte[] scene = ToBytes(GoldenImage(SW, SH));
            byte[] f1 = G51Peak("oldfilm", scene, SW, SH, null, 0.4), f2 = G51Peak("oldfilm", scene, SW, SH, null, 0.7);
            Check("G51 oldfilm: kare başına değişim — iki farklı karede çıktı farklı (ortalama fark " + F(G58MeanDiff(f1, f2), "0.00") + " > 0.05)", G58MeanDiff(f1, f2) > 0.05);
            // toz: toz 1 → bazı hücrelerde koyu/açık leke: düz griye göre sapan piksel sayısı toz 0'dan fazla
            string noScr = "\"sepia\":0,\"scratches\":0,\"flicker\":0,\"vignette\":0";
            byte[] d1 = G51Peak("oldfilm", gray, SW, SH, G51Pre(noScr + ",\"dust\":1")), d0 = G51Peak("oldfilm", gray, SW, SH, G51Pre(noScr + ",\"dust\":0"));
            int dev1 = 0, dev0 = 0;
            for (int i = 1; i < d1.Length; i += 4) { if (Math.Abs(d1[i] - 128) > 6) dev1++; if (Math.Abs(d0[i] - 128) > 6) dev0++; }
            Check("G51 oldfilm: toz lekeleri — toz 1'de sapan piksel " + dev1 + " > toz 0'da " + dev0 + " (= 0)", dev1 > 30 && dev0 == 0);
        }

        private static void G51Edges()
        {
            byte[] flat = G51Flat(SW, SH, 80, 160, 220);
            byte[] of = G51Peak("edges", flat, SW, SH);
            Check("G51 edges: düz renkte çıktı ≈ zemin (renk × 0.12): (" + G51R(of, SW, 100, 100) + "," + G51Gc(of, SW, 100, 100) + "," + G51B(of, SW, 100, 100) + ") ≈ (10,19,26) ± 2",
                Math.Abs(G51R(of, SW, 100, 100) - 10) <= 2 && Math.Abs(G51Gc(of, SW, 100, 100) - 19) <= 2 && Math.Abs(G51B(of, SW, 100, 100) - 26) <= 2);
            byte[] scene = G58Scene(SW, SH);   // siyah zemin + ortada beyaz disk (r = 40·h/1080 ≈ 13 px)
            byte[] o = G51Peak("edges", scene, SW, SH);
            int cx = SW / 2, cy = SH / 2;
            int rr = (int)Math.Round(40.0 * SH / 1080.0);
            int edgeG = 0; for (int x = cx + rr - 3; x <= cx + rr + 3; x++) edgeG = Math.Max(edgeG, G51Gc(o, SW, x, cy));
            int inner = G51Gc(o, SW, cx, cy), outer = G51Gc(o, SW, cx + 60, cy);
            Check("G51 edges: disk kenarı parlak çizgi (" + edgeG + " ≥ 150), iç (" + inner + " ≤ 50) ve dış (" + outer + " ≤ 10) koyu: neon kenar", edgeG >= 150 && inner <= 50 && outer <= 10);
            byte[] o0 = G51Peak("edges", scene, SW, SH, G51Pre("\"gain\":0"));
            int e0 = 0; for (int x = cx + rr - 3; x <= cx + rr + 3; x++) e0 = Math.Max(e0, G51Gc(o0, SW, x, cy));
            Check("bilerek-boz: edges çizgi gücü 0 → kenarda çizgi yok (en büyük " + e0 + " ≤ 50, iç " + G51Gc(o0, SW, cx, cy) + ")", e0 <= 50);
        }

        private static void G51Thermal()
        {
            byte[] black = G51Peak("thermal", G51Flat(SW, SH, 0, 0, 0), SW, SH);
            int r = G51R(black, SW, 50, 50), g = G51Gc(black, SW, 50, 50), b = G51B(black, SW, 50, 50);
            Check("G51 thermal: siyah → koyu mavi (R " + r + ", G " + g + ", B " + b + "; B ≥ 40, R,G ≤ 20)", b >= 40 && r <= 20 && g <= 20);
            byte[] white = G51Peak("thermal", G51Flat(SW, SH, 255, 255, 255), SW, SH);
            Check("G51 thermal: beyaz → beyaz (" + G51R(white, SW, 50, 50) + "," + G51Gc(white, SW, 50, 50) + "," + G51B(white, SW, 50, 50) + " ≥ 250)", G51R(white, SW, 50, 50) >= 250 && G51Gc(white, SW, 50, 50) >= 250 && G51B(white, SW, 50, 50) >= 250);
            byte[] mid = G51Peak("thermal", G51Flat(SW, SH, 128, 128, 128), SW, SH);
            Check("G51 thermal: orta gri → kırmızı-turuncu (R " + G51R(mid, SW, 50, 50) + " ≥ 200, B " + G51B(mid, SW, 50, 50) + " ≤ 80)", G51R(mid, SW, 50, 50) >= 200 && G51B(mid, SW, 50, 50) <= 80);
            // rampa tekdüze ilerler: parlaklık arttıkça "sıcaklık" (R+G) yükselir (siyah→beyaz taraması: mavi tepe hariç)
            int prev = -1; bool mono = true;
            for (int v = 0; v <= 255; v += 15)
            {
                byte[] f = G51Peak("thermal", G51Flat(64, 36, (byte)v, (byte)v, (byte)v), 64, 36);
                int heat = G51R(f, 64, 5, 5) + G51Gc(f, 64, 5, 5);
                if (heat < prev - 1) mono = false;
                prev = heat;
            }
            Check("G51 thermal: sıcaklık (R+G) parlaklıkla tekdüze artar", mono);
            byte[] ice = G51Peak("thermal", G51Flat(SW, SH, 255, 255, 255), SW, SH, G51Pre("\"palette\":2"));
            Check("bilerek-boz: thermal gece görüşü skalasında beyaz → B " + G51B(ice, SW, 50, 50) + " < 235 (termaldeki saf beyaz DEĞİL; skala seçimi etkili)", G51B(ice, SW, 50, 50) < 235);
        }

        private static void G51Riso()
        {
            byte[] white = G51Peak("riso", G51Flat(SW, SH, 255, 255, 255), SW, SH);
            Check("G51 riso: beyaz → kâğıt rengi #F3EEE0 (" + G51R(white, SW, 80, 80) + "," + G51Gc(white, SW, 80, 80) + "," + G51B(white, SW, 80, 80) + " ≈ 243,238,224 ± 3)",
                Math.Abs(G51R(white, SW, 80, 80) - 243) <= 3 && Math.Abs(G51Gc(white, SW, 80, 80) - 238) <= 3 && Math.Abs(G51B(white, SW, 80, 80) - 224) <= 3);
            byte[] black = G51Peak("riso", G51Flat(SW, SH, 0, 0, 0), SW, SH, G51Pre("\"grain\":0"));
            Check("G51 riso: siyah → iki mürekkep üst üste, koyu (parlaklık " + F(G51Luma(black, SW, 80, 80), "0") + " < 110)", G51Luma(black, SW, 80, 80) < 110);
            // kayık hizalama: beyaz zemin + siyah çubuk (x 300..340). B katmanı sola kayar: solda saf mavi şerit, sağda saf pembe şerit
            var f = G51Flat(SW, SH, 255, 255, 255);
            for (int y = 0; y < SH; y++) for (int x = 300; x < 340; x++) { int i = (y * SW + x) * 4; f[i] = f[i + 1] = f[i + 2] = 0; }
            string pre = G51Pre("\"misreg\":60,\"grain\":0");
            byte[] o = G51Peak("riso", f, SW, SH, pre);
            // misreg 60 px(1080p) → 20 px; kayma = 0.8 · 20 = 16 px sola: B bölgesi 284..324; A bölgesi 300..340
            int bluePx = G51B(o, SW, 292, 100) - G51R(o, SW, 292, 100), pinkPx = G51R(o, SW, 332, 100) - G51B(o, SW, 332, 100);
            Check("G51 riso: kayık hizalama — solda mavi şerit (B−R " + bluePx + " ≥ 50), sağda pembe şerit (R−B " + pinkPx + " ≥ 50)", bluePx >= 50 && pinkPx >= 50);
            byte[] o0 = G51Peak("riso", f, SW, SH, G51Pre("\"misreg\":0,\"grain\":0"));
            int blue0 = G51B(o0, SW, 292, 100) - G51R(o0, SW, 292, 100);
            Check("bilerek-boz: riso kayma 0 → aynı yerde mavi şerit yok (B−R " + blue0 + " < 50)", blue0 < 50);
            byte[] gr0 = G51Peak("riso", G51Flat(SW, SH, 120, 120, 120), SW, SH, G51Pre("\"grain\":0")), gr1 = G51Peak("riso", G51Flat(SW, SH, 120, 120, 120), SW, SH, G51Pre("\"grain\":1"));
            double sd0 = G51StdDev(gr0, SW, SH), sd1 = G51StdDev(gr1, SW, SH);
            Check("G51 riso: gren — gren 1'de gri girdinin çıktısı benekli (std " + F(sd1, "0.0") + " > " + F(sd0, "0.0") + " + 2); gren 0'da düz", sd1 > sd0 + 2 && sd0 < 0.5);
        }

        private static double G51StdDev(byte[] f, int w, int h)
        {
            double s = 0, s2 = 0; int n = w * h;
            for (int i = 1; i < f.Length; i += 4) { s += f[i]; s2 += (double)f[i] * f[i]; }
            double m = s / n; return Math.Sqrt(Math.Max(0, s2 / n - m * m));
        }

        private static void G51Tilt()
        {
            // 1 piksellik gri dikey çizgiler (40/220): bulanıklık genliği çok net ölçülür; gri olduğu için doygunluk etkilemez
            var f = new byte[SW * SH * 4];
            for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++) { int i = (y * SW + x) * 4; byte v = (byte)((x & 1) == 0 ? 40 : 220); f[i] = f[i + 1] = f[i + 2] = v; f[i + 3] = 255; }
            byte[] o = G51Peak("tiltshift", f, SW, SH);
            int focusY = (int)(0.55 * SH);
            Func<byte[], int, double> ampl = (img, y) =>
            {
                int mn = 255, mx = 0;
                for (int x = 200; x < 440; x++) { int v = G51Gc(img, SW, x, y); mn = Math.Min(mn, v); mx = Math.Max(mx, v); }
                return mx - mn;
            };
            double inBand = ampl(o, focusY), far = ampl(o, 5);
            Check("G51 tiltshift: odak bandında çizgiler net (genlik " + F(inBand, "0") + " ≥ 170), kenarda bulanık (genlik " + F(far, "0") + " ≤ 50)", inBand >= 170 && far <= 50);
            byte[] ob = G51Peak("tiltshift", f, SW, SH, G51Pre("\"band\":0.5"));
            Check("bilerek-boz: tiltshift band 0.5 (bütün kare odakta) → kenar da net (genlik " + F(ampl(ob, 5), "0") + " ≥ 170)", ampl(ob, 5) >= 170);
            // doygunluk: renkli girdide odak bandında renk canlanır
            byte[] col = G51Flat(SW, SH, 150, 110, 90);
            byte[] oc = G51Peak("tiltshift", col, SW, SH, G51Pre("\"boost\":0.8"));
            int sat0 = 150 - 90, sat1 = G51R(oc, SW, 100, focusY) - G51B(oc, SW, 100, focusY);
            Check("G51 tiltshift: doygunluk artar (R−B " + sat0 + " → " + sat1 + ")", sat1 > sat0 + 20);
            byte[] ocz = G51Peak("tiltshift", col, SW, SH, G51Pre("\"boost\":0"));
            Check("bilerek-boz: tiltshift doygunluk artışı 0 → renk aynı (R−B " + (G51R(ocz, SW, 100, focusY) - G51B(ocz, SW, 100, focusY)) + " = " + sat0 + " ± 2)", Math.Abs(G51R(ocz, SW, 100, focusY) - G51B(ocz, SW, 100, focusY) - sat0) <= 2);
        }

        private static void G51Sharpen()
        {
            var f = new byte[SW * SH * 4];
            for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++) { int i = (y * SW + x) * 4; byte v = (byte)(x < SW / 2 ? 100 : 160); f[i] = f[i + 1] = f[i + 2] = v; f[i + 3] = 255; }
            byte[] o = G51Peak("sharpen", f, SW, SH);
            int bright = 0, dark = 255;
            for (int x = SW / 2; x < SW / 2 + 6; x++) bright = Math.Max(bright, G51Gc(o, SW, x, 100));
            for (int x = SW / 2 - 6; x < SW / 2; x++) dark = Math.Min(dark, G51Gc(o, SW, x, 100));
            Check("G51 sharpen: kenarda aşma — parlak yan " + bright + " > 165, karanlık yan " + dark + " < 95", bright > 165 && dark < 95);
            Check("G51 sharpen: kenardan uzakta (50 px) değişim yok (" + G51Gc(o, SW, SW / 2 + 50, 100) + " = 160, " + G51Gc(o, SW, SW / 2 - 50, 100) + " = 100 ± 2)", Math.Abs(G51Gc(o, SW, SW / 2 + 50, 100) - 160) <= 2 && Math.Abs(G51Gc(o, SW, SW / 2 - 50, 100) - 100) <= 2);
            byte[] o0 = G51Peak("sharpen", f, SW, SH, G51Pre("\"amount\":0"));
            Check("bilerek-boz: sharpen miktar 0 → kenarda aşma yok, kare aynı", o0.SequenceEqual(f));
            byte[] flat = G51Flat(SW, SH, 77, 140, 210);
            Check("G51 sharpen: düz renk değişmez", G51Peak("sharpen", flat, SW, SH).SequenceEqual(flat));
        }

        private static void G51Rain()
        {
            byte[] black = G51Flat(SW, SH, 0, 0, 0);
            string vert = "\"slant\":0,\"count\":90,\"density\":0.8";
            byte[] o = G51Peak("rain", black, SW, SH, G51Pre(vert), 1.0);
            int lit = 0; for (int i = 1; i < o.Length; i += 4) if (o[i] > 8) lit++;
            double pct = 100.0 * lit / (SW * SH);
            Check("G51 rain: damlalar var — parlak piksel %" + F(pct, "0.00") + " ∈ [0.3, 25]", pct >= 0.3 && pct <= 25);
            // dikey tutarlılık: parlak pikselin altındaki piksel de parlak olmalı; 4 piksel yandaki çoğunlukla değil
            int up = 0, side = 0, n = 0;
            for (int y = 10; y < SH - 10; y += 2) for (int x = 10; x < SW - 10; x++)
                    if (o[(y * SW + x) * 4 + 1] > 8) { n++; if (o[((y + 1) * SW + x) * 4 + 1] > 4) up++; if (o[(y * SW + x + 5) * 4 + 1] > 4) side++; }
            double vp = 100.0 * up / Math.Max(1, n), sp = 100.0 * side / Math.Max(1, n);
            Check("G51 rain: çizgiler dikey — alt komşu parlak %" + F(vp, "0") + " ≥ 70, 5 px yan komşu parlak %" + F(sp, "0") + " ≤ 40", vp >= 70 && sp <= 40);
            byte[] o0 = G51Peak("rain", black, SW, SH, G51Pre("\"slant\":0,\"density\":0"), 1.0);
            Check("bilerek-boz: rain yoğunluk 0 → hiç damla yok (kare siyah)", o0.SequenceEqual(black));
            // eğim: slant 0.5 → çizgiler yana yatar: alt-sol/sağ komşu bağı; ölçü: yatay komşu bağlılığı dikeyden farklı yönde artar
            byte[] os = G51Peak("rain", black, SW, SH, G51Pre("\"slant\":0.6,\"count\":90,\"density\":0.8"), 1.0);
            int diagRight = 0, diagLeft = 0, m = 0;
            for (int y = 10; y < SH - 10; y += 2) for (int x = 10; x < SW - 10; x++)
                    if (os[(y * SW + x) * 4 + 1] > 8) { m++; if (os[((y + 4) * SW + x - 2) * 4 + 1] > 4) diagLeft++; if (os[((y + 4) * SW + x + 2) * 4 + 1] > 4) diagRight++; }
            Check("G51 rain: eğim 0.6 → çizgiler eğik (aşağı-sol komşu %" + F(100.0 * diagLeft / Math.Max(1, m), "0") + " > aşağı-sağ %" + F(100.0 * diagRight / Math.Max(1, m), "0") + ")", diagLeft > diagRight * 2);
            byte[] t1 = G51Peak("rain", black, SW, SH, G51Pre(vert), 1.0), t2 = G51Peak("rain", black, SW, SH, G51Pre(vert), 1.1);
            Check("G51 rain: damlalar zamanla düşer (iki anda kare farklı)", !t1.SequenceEqual(t2));
        }

        private static void G51Led()
        {
            byte[] noise = G51Noise(SW, SH);
            string pre = G51Pre("\"cell\":60,\"shape\":0,\"fill\":0.4,\"boost\":1.5");   // 60 px (1080p) = 20 px hücre
            byte[] o = G51Peak("ledscreen", noise, SW, SH, pre);
            // hücre (3,2): merkez (70, 50) → piksel (70,50) ya da (69/70, 49/50) LED içinde; köşe (60,40) siyah
            int cxp = 70, cyp = 50;
            int inLum = (int)G51Luma(o, SW, cxp, cyp), cornerLum = (int)G51Luma(o, SW, 61, 41);
            Check("G51 ledscreen: LED merkezi yanık (" + inLum + " > 60), hücre köşesi siyah (" + cornerLum + " ≤ 2)", inLum > 60 && cornerLum <= 2);
            // LED rengi, hücre merkezindeki girdi renginin boost'luş hali (merkez piksel tam hücre merkezine denk gelir: iki piksel ortası → soldaki alt/sağ üst fark ≤ 1 piksel)
            int refR = Math.Min(255, (int)Math.Round(G51R(noise, SW, cxp, cyp) * 1.5));
            int refR2 = Math.Min(255, (int)Math.Round(G51R(noise, SW, cxp - 1, cyp - 1) * 1.5));
            int gotR = G51R(o, SW, cxp, cyp);
            Check("G51 ledscreen: LED rengi = hücre merkezindeki girdi × 1.5 (" + gotR + " ≈ " + refR + " / " + refR2 + ")", Math.Abs(gotR - refR) <= 3 || Math.Abs(gotR - refR2) <= 3);
            int dark = 0; for (int i = 0; i < o.Length; i += 4) if (o[i] < 8 && o[i + 1] < 8 && o[i + 2] < 8) dark++;
            double dp = 100.0 * dark / (SW * SH);
            Check("G51 ledscreen: siyah aralık oranı %" + F(dp, "0.0") + " (yuvarlak LED için ≈ %50: [35, 65])", dp >= 35 && dp <= 65);
            byte[] sq = G51Peak("ledscreen", noise, SW, SH, G51Pre("\"cell\":60,\"shape\":1,\"fill\":0.5"));
            int dark2 = 0; for (int i = 0; i < sq.Length; i += 4) if (sq[i] < 8 && sq[i + 1] < 8 && sq[i + 2] < 8) dark2++;
            Check("bilerek-boz: ledscreen kare LED + büyüklük 0.5 → hücre dolu, siyah aralık %" + F(100.0 * dark2 / (SW * SH), "0.0") + " < %10", 100.0 * dark2 / (SW * SH) < 10);
            byte[] rgb = G51Peak("ledscreen", G51Flat(SW, SH, 255, 255, 255), SW, SH, G51Pre("\"cell\":60,\"shape\":2,\"fill\":0.45"));
            // RGB şerit: hücre (60..80, 40..60): şeritler x = 63.3 (R), 70 (G), 76.7 (B)
            bool strips = G51R(rgb, SW, 63, 50) > 150 && G51Gc(rgb, SW, 63, 50) < 40 && G51Gc(rgb, SW, 70, 50) > 150 && G51R(rgb, SW, 70, 50) < 40 && G51B(rgb, SW, 76, 50) > 150 && G51R(rgb, SW, 76, 50) < 40;
            Check("G51 ledscreen: RGB şerit — hücrede soldan sağa kırmızı, yeşil, mavi şerit", strips,
                "(63:" + G51R(rgb, SW, 63, 50) + "," + G51Gc(rgb, SW, 63, 50) + "," + G51B(rgb, SW, 63, 50) + ") (70:" + G51R(rgb, SW, 70, 50) + "," + G51Gc(rgb, SW, 70, 50) + "," + G51B(rgb, SW, 70, 50) + ") (76:" + G51R(rgb, SW, 76, 50) + "," + G51Gc(rgb, SW, 76, 50) + "," + G51B(rgb, SW, 76, 50) + ")");
        }

        /// <summary>Bir satırın çıktısı, girdi satırının dairesel kaydırılmışı mı? Varsa kaydırmayı (G kanalı) döndürür; yoksa int.MinValue.</summary>
        private static int G51RowShift(byte[] input, byte[] output, int w, int y, int range, int channel)
        {
            for (int s = -range; s <= range; s++)
            {
                bool ok = true;
                for (int x = 0; x < w && ok; x++)
                {
                    int sx = ((x + s) % w + w) % w;
                    if (output[(y * w + x) * 4 + channel] != input[(y * w + sx) * 4 + channel]) ok = false;
                }
                if (ok) return s;
            }
            return int.MinValue;
        }

        private static void G51Glitch()
        {
            byte[] noise = G51Noise(SW, SH);
            byte[] o = G51Peak("glitchslice", noise, SW, SH);
            int unchanged = 0, shifted = 0, other = 0, splitOk = 0;
            for (int y = 0; y < SH; y++)
            {
                bool same = true;
                for (int x = 0; x < SW && same; x++) if (o[(y * SW + x) * 4 + 1] != noise[(y * SW + x) * 4 + 1] || o[(y * SW + x) * 4] != noise[(y * SW + x) * 4]) same = false;
                if (same) { unchanged++; continue; }
                int sg = G51RowShift(noise, o, SW, y, 60, 1);
                if (sg != int.MinValue)
                {
                    shifted++;
                    int sr = G51RowShift(noise, o, SW, y, 70, 2), sb = G51RowShift(noise, o, SW, y, 70, 0);
                    if (sr != int.MinValue && sb != int.MinValue && sr - sb >= 4 && sr - sb <= 14) splitOk++;
                }
                else other++;
            }
            double un = 100.0 * unchanged / SH;
            Check("G51 glitchslice: dilimlerin kaymayanı %" + F(un, "0") + " ∈ [45, 80] (olasılık 0.4), kayanlar dairesel kayma (kayan satır " + shifted + ", açıklanamayan " + other + ")", un >= 45 && un <= 80 && shifted > 20 && other <= 2);
            Check("G51 glitchslice: kayan satırlarda kırmızı-mavi ayrışması (satırların " + splitOk + " / " + shifted + "'i, fark 4–14 px)", shifted > 0 && splitOk >= shifted * 0.9);
            // dilimler ince: ardışık değişen satır gruplarının uzunluğu (px) küçük; en uzun grup ≤ 3 dilim kalınlığı kadar değil de bir bütün olarak sınırlı
            int maxRun = 0, run = 0;
            for (int y = 0; y < SH; y++)
            {
                bool changed = false;
                for (int x = 0; x < SW; x += 7) if (o[(y * SW + x) * 4 + 1] != noise[(y * SW + x) * 4 + 1]) { changed = true; break; }
                run = changed ? run + 1 : 0; maxRun = Math.Max(maxRun, run);
            }
            Check("G51 glitchslice: şeritler ince (en uzun kesintisiz kayan bölge " + maxRun + " satır ≤ 24)", maxRun <= 24);
            byte[] o0 = G51Peak("glitchslice", noise, SW, SH, G51Pre("\"probability\":0"));
            Check("bilerek-boz: glitchslice olasılık 0 → hiçbir satır kaymaz (kare aynı; kayma ölçümü körleşmedi)", o0.SequenceEqual(noise));
            byte[] p1 = G51Peak("glitchslice", noise, SW, SH, null, 0.033), p2 = G51Peak("glitchslice", noise, SW, SH, null, 0.2);
            Check("G51 glitchslice: zarf — darbe tepesinde bozuk, sönümün sonunda (0.7 sn) kare aynı", !p1.SequenceEqual(noise) && G51Peak("glitchslice", noise, SW, SH, null, 0.7).SequenceEqual(noise) && p2 != null);
        }

        // ---------------------------------------------------------------- 4. çözünürlükten bağımsızlık

        private static void G51Resolution()
        {
            byte[] big = ToBytes(GoldenImage(1920, 1080));
            byte[] small = ToBytes(GoldenImage(SW, SH));
            foreach (string code in G51Codes)
            {
                byte[] a = G51Down(G51Peak(code, big, 1920, 1080), 1920, 1080, 3);
                byte[] b = G51Peak(code, small, SW, SH);
                double diff = G58MeanDiff(a, b);
                if (diff > 1.5) { G51Dump("g51_res_" + code + "_1080p_kucuk", a, SW, SH); G51Dump("g51_res_" + code + "_360p", b, SW, SH); }
                Check("G51 çözünürlük: " + code + " 360p ile 1080p (3× küçültülmüş) ortalama fark " + F(diff, "0.00") + " ≤ 3/255", diff <= 3.0);
            }
            {
                // bilerek-boz: piksel birimini hiç ölçeklemeyen (yanlış) bir okuma bu denetimde düşerdi: 360p'de bükmeyi 3 kat büyütünce fark belirgin büyür
                byte[] a = G51Down(G51Peak("displace", big, 1920, 1080), 1920, 1080, 3);
                double good = G58MeanDiff(a, G51Peak("displace", small, SW, SH));
                double bad = G58MeanDiff(a, G51Peak("displace", small, SW, SH, G51Pre("\"amount\":84,\"cell\":660")));
                Console.WriteLine("    bilgi: displace doğru fark " + F(good, "0.000") + ", bozuk (px birimleri 3 kat) fark " + F(bad, "0.000"));
                Check("bilerek-boz: displace — 360p'de px parametreleri 3 kat büyütülürse (ölçekleme bozuk gibi) fark " + F(bad, "0.00") + " > " + F(good, "0.00") + " + 1", bad > good + 1.0);
            }
        }

        // ---------------------------------------------------------------- 5. hız

        private static void G51Speed()
        {
            byte[] scene = ToBytes(GoldenImage(1920, 1080));
            var rows = new List<string>();
            foreach (string code in G51Codes)
            {
                double ms = G58Ms(code, scene, null, 1920, 1080);
                double limit = 100.0;
                if (ms > 60 && ms <= limit) Console.WriteLine("    UYARI (hedef 60 ms üstü): " + code + " 1080p " + F(ms, "0.0") + " ms/kare");
                if (ms > limit && !G51Strict) Console.WriteLine("    UYARI (yavaş, paralel yükte ölçüldü): " + code + " 1080p " + F(ms, "0.0") + " ms/kare (> " + F(limit) + ")");
                Check("G51 hız (paralel yükte): " + code + " 1080p " + F(ms, "0.0") + " ms/kare (kapı ≤ 100; hedef ≤ 60)", !G51Strict || ms <= limit);
                rows.Add(code + "=" + F(ms, "0.0"));
            }
            Console.WriteLine("    TABLO (ms/kare, 1080p, CPU, paralel yükte): " + string.Join(" · ", rows));
        }
    }
}
