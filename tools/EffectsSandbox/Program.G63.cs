using System;
using System.Diagnostics;
using System.Linq;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G63 renk anahtarı (colorkey): sentetik 1920×1080 kareler. Yeşil/mavi perde, SİYAH ve BEYAZ zemin, taşma bastırma, ters çevirme, maske görünümü,
    /// premultiplied geçerliliği, uEnv = 0 kimliği, 1080p hız. Her grupta "bilerek-boz:".
    /// </summary>
    internal static partial class Program
    {
        private const int KW = 1920, KH = 1080;

        private static void StepG63All()
        {
            G63Format();
            G63Screens();
            G63BlackWhite();
            G63SpillInvertMask();
            G63Speed();
        }

        // ---------------------------------------------------------------- yardımcılar

        /// <summary>colorkey'i verilen parametrelerle çizer (zarf tepesi; şiddet 1) → BGRA PREMULTIPLIED bayt dizisi (alfa korunur).</summary>
        private static byte[] G63Key(byte[] input, string paramsJson, float intensity = 1f)
        {
            var output = new byte[input.Length];
            using (var fx = CompileOrThrow("colorkey"))
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(Instance(fx, "colorkey", 0.0, GoldenSeed, paramsJson == null ? null : "{\"params\":{" + paramsJson + "}}", intensity, 1f));
                chain.Render(input, output, KW, KH, 0.0);
            }
            return output;
        }

        private static SKBitmap G63Bitmap(SKColor background, Action<SKCanvas> draw)
        {
            var bmp = NewBitmap(KW, KH);
            using (var c = new SKCanvas(bmp))
            {
                c.Clear(background);
                draw(c);
            }
            return bmp;
        }

        private static byte G63A(byte[] f, int x, int y) { return f[(y * KW + x) * 4 + 3]; }

        /// <summary>y satırında [x0, x1) aralığında "yarı saydam" (3..252) piksel sayısı = kenar geçişi genişliği.</summary>
        private static int G63EdgeWidth(byte[] f, int y, int x0, int x1)
        {
            int n = 0;
            for (int x = x0; x < x1; x++) { int a = G63A(f, x, y); if (a >= 3 && a <= 252) n++; }
            return n;
        }

        /// <summary>Premultiplied kare geçerli mi: hiçbir kanal alfadan büyük olamaz (Skia'nın beklediği biçim).</summary>
        private static bool G63PremulValid(byte[] f)
        {
            for (int i = 0; i < f.Length; i += 4)
                if (f[i] > f[i + 3] + 1 || f[i + 1] > f[i + 3] + 1 || f[i + 2] > f[i + 3] + 1) return false;
            return true;
        }

        /// <summary>Kenarı "ramp" piksel boyunca YUMUŞAYAN daire (kamera kenarı gibi): r0 içinde nesne, r0+ramp dışında zemin, arası doğrusal karışım.</summary>
        private static byte[] G63SoftCircle(SKColor bg, SKColor fg, double r0, double ramp)
        {
            var f = new byte[KW * KH * 4];
            for (int y = 0; y < KH; y++)
                for (int x = 0; x < KW; x++)
                {
                    double d = Math.Sqrt((x - KW / 2.0) * (x - KW / 2.0) + (y - KH / 2.0) * (y - KH / 2.0));
                    double t = Math.Max(0.0, Math.Min(1.0, (d - r0) / ramp));   // 0 = nesne, 1 = zemin
                    int i = (y * KW + x) * 4;
                    f[i] = (byte)Math.Round(fg.Blue + (bg.Blue - fg.Blue) * t);
                    f[i + 1] = (byte)Math.Round(fg.Green + (bg.Green - fg.Green) * t);
                    f[i + 2] = (byte)Math.Round(fg.Red + (bg.Red - fg.Red) * t);
                    f[i + 3] = 255;
                }
            return f;
        }

        private static byte[] G63Flat(byte r, byte g, byte b)
        {
            var f = new byte[KW * KH * 4];
            for (int i = 0; i < f.Length; i += 4) { f[i] = b; f[i + 1] = g; f[i + 2] = r; f[i + 3] = 255; }
            return f;
        }

        // ---------------------------------------------------------------- 1. biçim

        private static void G63Format()
        {
            Console.WriteLine("  -- G63 biçim");
            var all = BuiltInEffects.LoadAll();
            Check("G63: colorkey katalogda", all.Any(e => e.Code == "colorkey"));
            var d = Descriptor("colorkey");
            Check("G63 colorkey: kategori Renk, blend normal, ad Türkçe", d.Meta.Category == "Renk" && d.Meta.Blend == "normal" && d.Meta.Name.Contains("Arka Planı Kaldır"), d.Meta.Category + "/" + d.Meta.Blend);
            Check("G63 colorkey: zarf 0/60000/0 (klip boyunca tam güç)", d.Meta.Envelope.AttackMs == 0 && d.Meta.Envelope.HoldMs == 60000 && d.Meta.Envelope.DecayMs == 0);
            string[] names = { "keyColor", "tolerance", "softness", "spill", "mode", "invert", "view" };
            Check("G63 colorkey: 7 parametre (anahtar rengi, tolerans, yumuşaklık, taşma, ayırma, ters, görünüm)", names.All(n => d.Params.Any(p => p.Name == n)), string.Join(",", d.Params.Select(p => p.Name)));
            Check("G63 colorkey: her parametrede @desc", d.Params.All(p => !string.IsNullOrWhiteSpace(p.Description)));
            var key = d.Params.First(p => p.Name == "keyColor");
            Check("G63 colorkey: varsayılan anahtar yeşil perde #00B140", key.Type == "color" && string.Equals(key.DefaultColor, "#00B140", StringComparison.OrdinalIgnoreCase), key.DefaultColor);
            var mode = d.Params.First(p => p.Name == "mode");
            Check("G63 colorkey: Ayırma seçenekleri Otomatik·Renk·Parlaklık, varsayılan Otomatik", mode.Choices != null && string.Join("|", mode.Choices) == "Otomatik|Renk|Parlaklık" && mode.Default == 0);
            Check("G63 colorkey: Görünüm Sonuç·Maske·Önce; Ters çevir Hayır·Evet", string.Join("|", d.Params.First(p => p.Name == "view").Choices) == "Sonuç|Maske|Önce" && string.Join("|", d.Params.First(p => p.Name == "invert").Choices) == "Hayır|Evet");
            var r = EffectCompiler.Compile(Resource("colorkey"));
            Check("G63 colorkey: derlenir (tek geçiş)", r.Success && !d.IsMultiPass, string.Join(" | ", r.Errors));
            if (r.Success) r.Effect.Dispose();
            Check("bilerek-boz: 'tolerans' adlı olmayan parametre yok", !d.Params.Any(p => p.Name == "tolerans"));
        }

        // ---------------------------------------------------------------- 2. yeşil ve mavi perde

        private static void G63Screens()
        {
            Console.WriteLine("  -- G63 yeşil / mavi perde");
            // (a) yeşil #00B140 zemin + ortada kırmızı daire (kenar yumuşatmalı çizim)
            using (var bmp = G63Bitmap(new SKColor(0x00, 0xB1, 0x40), c =>
                { using (var p = new SKPaint { Color = new SKColor(220, 20, 20), IsAntialias = true }) c.DrawCircle(KW / 2f, KH / 2f, 300f, p); }))
            {
                byte[] input = ToBytes(bmp);
                byte[] o = G63Key(input, null);
                Check("G63 (a) yeşil perde: zemin alfa ≤ 2 (köşe, kenar ortası)", G63A(o, 5, 5) <= 2 && G63A(o, KW - 5, KH - 5) <= 2 && G63A(o, 100, KH / 2) <= 2, G63A(o, 5, 5) + "");
                Check("G63 (a) kırmızı daire içi alfa = 255", G63A(o, KW / 2, KH / 2) == 255 && G63A(o, KW / 2 + 200, KH / 2) == 255 && G63A(o, KW / 2, KH / 2 - 250) == 255);
                Check("G63 (a) çıktı geçerli premultiplied (kanal ≤ alfa)", G63PremulValid(o));
                // premul'un sonucu: şeffaf piksel siyah-saydam (0,0,0,0) olmalı ki altındaki katman temiz görünsün
                int i0 = (5 * KW + 5) * 4;
                Check("G63 (a) saydam pikselin rengi sıfır (halesiz): " + o[i0] + "," + o[i0 + 1] + "," + o[i0 + 2], o[i0] <= 2 && o[i0 + 1] <= 2 && o[i0 + 2] <= 2);
                // bilerek-boz: anahtar rengi YANLIŞ (mavi) → yeşil zemin silinmemeli
                byte[] wrong = G63Key(input, "\"keyColor\":\"#0047BB\"");
                Check("bilerek-boz: yanlış anahtar rengi (mavi) yeşil zemini SİLEMEZ (alfa 255)", G63A(wrong, 5, 5) == 255 && G63A(wrong, 100, KH / 2) == 255, G63A(wrong, 5, 5) + "");
                // tolerans etkisi: açık yeşil (90,170,90) nesne varsayılan toleransta KALIR, tolerans 0.6'da zemin sayılıp silinir
                byte[] pale = G63Flat(90, 170, 90);
                Check("G63 (a) açık yeşil nesne varsayılan toleransta (0.25) kalır (alfa 255)", G63Key(pale, null)[3] == 255);
                byte[] wide = G63Key(pale, "\"tolerance\":0.6");
                Check("bilerek-boz: tolerans 0.6'da aynı açık yeşil silinir (alfa ≤ 2): tolerans gerçekten çalışıyor", wide[3] <= 2, wide[3] + "");
                G51Dump("g63_green_key", G63OnGray(o), KW, KH);
            }
            // (a-2) kenar geçişi: 60 px'lik yumuşak kenarlı daire (gerçek kamera kenarı gibi); geçiş genişliği Kenar yumuşaklığı'na bağlıdır
            {
                byte[] soft = G63SoftCircle(new SKColor(0x00, 0xB1, 0x40), new SKColor(220, 20, 20), 280, 60);
                int w0 = G63EdgeWidth(G63Key(soft, "\"softness\":0"), KH / 2, KW / 2 + 260, KW / 2 + 360);
                int w10 = G63EdgeWidth(G63Key(soft, null), KH / 2, KW / 2 + 260, KW / 2 + 360);
                int w30 = G63EdgeWidth(G63Key(soft, "\"softness\":0.3"), KH / 2, KW / 2 + 260, KW / 2 + 360);
                Check("G63 (a) kenar geçişi softness 0.10'da 1–6 piksel (" + w10 + ")", w10 >= 1 && w10 <= 6, w10 + " px");
                Check("bilerek-boz: softness 0 → sert kenar (≤ 1 piksel), 0.30 → daha geniş geçiş (" + w0 + " < " + w10 + " < " + w30 + ")", w0 <= 1 && w30 > w10 && w10 > w0, w0 + "/" + w10 + "/" + w30);
            }
            // (b) mavi #0047BB zemin + sarı kare
            using (var bmp = G63Bitmap(new SKColor(0x00, 0x47, 0xBB), c =>
                { using (var p = new SKPaint { Color = new SKColor(250, 220, 20), IsAntialias = false }) c.DrawRect(new SKRect(760, 340, 1160, 740), p); }))
            {
                byte[] o = G63Key(ToBytes(bmp), "\"keyColor\":\"#0047BB\"");
                Check("G63 (b) mavi perde: zemin alfa ≤ 2, sarı kare içi 255", G63A(o, 10, 10) <= 2 && G63A(o, KW - 10, KH - 10) <= 2 && G63A(o, 960, 540) == 255 && G63A(o, 800, 400) == 255, G63A(o, 10, 10) + "/" + G63A(o, KW - 10, KH - 10) + "/" + G63A(o, 960, 540) + "/" + G63A(o, 800, 400));
                Check("G63 (b) çıktı geçerli premultiplied", G63PremulValid(o));
            }
        }

        /// <summary>Premultiplied kareyi gri (128) zemine koyup opak kare yapar (PNG'de saydamlığı gözle görmek için).</summary>
        private static byte[] G63OnGray(byte[] premul)
        {
            var o = new byte[premul.Length];
            for (int i = 0; i < premul.Length; i += 4)
            {
                int a = premul[i + 3];
                for (int c = 0; c < 3; c++) o[i + c] = (byte)Math.Min(255, premul[i + c] + (128 * (255 - a) + 127) / 255);
                o[i + 3] = 255;
            }
            return o;
        }

        // ---------------------------------------------------------------- 3. siyah ve beyaz zemin

        private static void G63BlackWhite()
        {
            Console.WriteLine("  -- G63 siyah / beyaz zemin (parlaklık)");
            // (c) SİYAH zemin + gri-beyaz şerit (yazı benzeri; Y ≈ 0.5)
            using (var bmp = G63Bitmap(SKColors.Black, c =>
                { using (var p = new SKPaint { Color = new SKColor(128, 128, 128), IsAntialias = false }) c.DrawRect(new SKRect(560, 480, 1360, 600), p); }))
            {
                byte[] input = ToBytes(bmp);
                byte[] o = G63Key(input, "\"keyColor\":\"#000000\"");
                Check("G63 (c) SİYAH zemin (Otomatik): zemin alfa ≤ 2, şerit alfa 255", G63A(o, 20, 20) <= 2 && G63A(o, KW - 20, KH - 20) <= 2 && G63A(o, 960, 540) == 255, G63A(o, 20, 20) + "/" + G63A(o, KW - 20, KH - 20) + "/" + G63A(o, 960, 540));
                Check("G63 (c) çıktı geçerli premultiplied", G63PremulValid(o));
                byte[] colorMode = G63Key(input, "\"keyColor\":\"#000000\",\"mode\":1");
                Check("bilerek-boz: aynı siyah karede mode = Renk → şerit ile zemin AYRILAMAZ (şerit alfası da ≤ 2)", G63A(colorMode, 960, 540) <= 2 && G63A(colorMode, 20, 20) <= 2, G63A(colorMode, 960, 540) + "");
                byte[] lumaMode = G63Key(input, "\"keyColor\":\"#000000\",\"mode\":2");
                Check("G63 (c) mode = Parlaklık da ayırır (şerit 255, zemin ≤ 2)", G63A(lumaMode, 960, 540) == 255 && G63A(lumaMode, 20, 20) <= 2);
            }
            // (d) BEYAZ zemin + koyu nesne
            using (var bmp = G63Bitmap(SKColors.White, c =>
                { using (var p = new SKPaint { Color = new SKColor(40, 40, 40), IsAntialias = false }) c.DrawCircle(KW / 2f, KH / 2f, 250f, p); }))
            {
                byte[] input = ToBytes(bmp);
                byte[] o = G63Key(input, "\"keyColor\":\"#FFFFFF\"");
                Check("G63 (d) BEYAZ zemin (Otomatik): zemin alfa ≤ 2, koyu nesne alfa 255", G63A(o, 20, 20) <= 2 && G63A(o, KW - 20, 20) <= 2 && G63A(o, 960, 540) == 255, G63A(o, 20, 20) + "/" + G63A(o, 960, 540));
                byte[] colorMode = G63Key(input, "\"keyColor\":\"#FFFFFF\",\"mode\":1");
                Check("bilerek-boz: beyaz zeminde mode = Renk → koyu nesne silinir/ayrılamaz (nesne alfası ≤ 2)", G63A(colorMode, 960, 540) <= 2, G63A(colorMode, 960, 540) + "");
            }
        }

        // ---------------------------------------------------------------- 4. taşma, ters çevirme, maske, uEnv

        private static void G63SpillInvertMask()
        {
            Console.WriteLine("  -- G63 taşma bastırma / ters çevir / maske / zarf");
            // (e) kenar pikseli: nesne rengi (20,20,20)'nin %70'i + yeşil zeminin %30'u = (14, 67, 33) → yeşil baskın
            byte[] edge = new byte[KW * KH * 4];
            for (int i = 0; i < edge.Length; i += 4) { edge[i] = 33; edge[i + 1] = 67; edge[i + 2] = 14; edge[i + 3] = 255; }
            byte[] s1 = G63Key(edge, "\"spill\":1");
            int a1 = s1[3], g1 = s1[1], rb1 = Math.Max(s1[0], s1[2]);
            Check("G63 (e) taşma 1: G ≤ max(R,B) + 8 (G=" + g1 + ", max(R,B)=" + rb1 + ", alfa " + a1 + ")", a1 == 255 && g1 <= rb1 + 8, g1 + " vs " + rb1);
            byte[] s0 = G63Key(edge, "\"spill\":0");
            Check("bilerek-boz: taşma 0 → bastırma YOK (G = 67 kalır, max(R,B)+8'i aşar)", s0[1] >= 66 && s0[1] > Math.Max(s0[0], s0[2]) + 8, "G=" + s0[1]);
            byte[] sHalf = G63Key(edge, "\"spill\":0.5");
            Check("G63 (e) taşma 0.5: yarı yolda (67 ile 33 arası)", sHalf[1] < 67 && sHalf[1] > 33, "G=" + sHalf[1]);
            // kırmızı nesne yeşil taşmadan etkilenmez (baskın kanal G; kırmızıda G zaten küçük)
            byte[] red = new byte[KW * KH * 4];
            for (int i = 0; i < red.Length; i += 4) { red[i] = 20; red[i + 1] = 20; red[i + 2] = 220; red[i + 3] = 255; }
            byte[] sr = G63Key(red, "\"spill\":1");
            Check("G63 (e) kırmızı nesne taşma 1'de değişmez", Math.Abs(sr[2] - 220) <= 1 && Math.Abs(sr[1] - 20) <= 1 && sr[3] == 255);

            // (f) ters çevirme + maske görünümü
            using (var bmp = G63Bitmap(new SKColor(0x00, 0xB1, 0x40), c =>
                { using (var p = new SKPaint { Color = new SKColor(220, 20, 20), IsAntialias = false }) c.DrawCircle(KW / 2f, KH / 2f, 300f, p); }))
            {
                byte[] input = ToBytes(bmp);
                byte[] normal = G63Key(input, null);
                byte[] inv = G63Key(input, "\"invert\":1");
                Check("G63 (f) ters çevir: zemin 255, daire ≤ 2 (alfa tersine)", G63A(inv, 5, 5) == 255 && G63A(inv, KW / 2, KH / 2) <= 2 && G63A(normal, 5, 5) + G63A(inv, 5, 5) >= 253 && G63A(normal, 5, 5) + G63A(inv, 5, 5) <= 257);
                byte[] mask = G63Key(input, "\"view\":1");
                bool opaque = true, gray = true;
                for (int i = 0; i < mask.Length; i += 4)
                {
                    if (mask[i + 3] != 255) { opaque = false; break; }
                    if (Math.Abs(mask[i] - mask[i + 1]) > 1 || Math.Abs(mask[i + 1] - mask[i + 2]) > 1) { gray = false; break; }
                }
                Check("G63 (f) Maske görünümü: tamamen opak gri tonlar (beyaz = kalır)", opaque && gray && mask[(540 * KW + 960) * 4] >= 254 && mask[(5 * KW + 5) * 4] <= 2);
                byte[] before = G63Key(input, "\"view\":2");
                Check("G63 (f) Önce görünümü: girdi kare aynen", before.SequenceEqual(input));
                Check("bilerek-boz: Maske görünümü sonuçtan FARKLI (aynı kareyi vermemeli)", !mask.SequenceEqual(normal) && !mask.SequenceEqual(input));
                G51Dump("g63_mask_view", mask, KW, KH);
            }
            // zarf/şiddet 0 → kare aynen kalır (premultiplied opak girdi: bayt bayt aynı)
            using (var bmp = G63Bitmap(new SKColor(0x00, 0xB1, 0x40), c =>
                { using (var p = new SKPaint { Color = new SKColor(220, 20, 20), IsAntialias = true }) c.DrawCircle(KW / 2f, KH / 2f, 300f, p); }))
            {
                byte[] input = ToBytes(bmp);
                byte[] zero = G63Key(input, null, 0f);
                Check("G63 uIntensity = 0 → kare bayt bayt aynı (uEnv = 0 kimliği)", zero.SequenceEqual(input));
                byte[] full = G63Key(input, null, 1f);
                Check("bilerek-boz: şiddet 1'de kare DEĞİŞİR (zemin silinir)", !full.SequenceEqual(input));
                // belirlenimlilik
                byte[] again = G63Key(input, null, 1f);
                Check("G63 belirlenimli: iki çalıştırma bayt bayt aynı", full.SequenceEqual(again));
            }
        }

        // ---------------------------------------------------------------- 5. hız

        /// <summary>Aynı anda ölçülen referans efekt (tint: tek eval + birkaç işlem): makine yüklüyse bu da yükselir, colorkey'in gerçek maliyeti oranla okunur.</summary>
        private static double G63RefMs(byte[] input, byte[] output)
        {
            using (var fx = CompileOrThrow("tint"))
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(Instance(fx, "tint", 0.0, GoldenSeed));
                double t = Descriptor("tint").Meta.Envelope.AttackMs / 1000.0;
                for (int i = 0; i < 3; i++) chain.Render(input, output, KW, KH, t);
                double ms = double.MaxValue;
                for (int rep = 0; rep < 5; rep++)
                {
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 15; i++) chain.Render(input, output, KW, KH, t);
                    ms = Math.Min(ms, sw.Elapsed.TotalMilliseconds / 15);
                }
                return ms;
            }
        }

        private static void G63Speed()
        {
            Console.WriteLine("  -- G63 hız (1080p CPU)");
            using (var bmp = G63Bitmap(new SKColor(0x00, 0xB1, 0x40), c =>
                { using (var p = new SKPaint { Color = new SKColor(220, 20, 20), IsAntialias = true }) c.DrawCircle(KW / 2f, KH / 2f, 300f, p); }))
            {
                byte[] input = ToBytes(bmp);
                byte[] output = new byte[input.Length];
                using (var fx = CompileOrThrow("colorkey"))
                using (var chain = new EffectChain { Fps = 30 })
                {
                    chain.Items.Add(Instance(fx, "colorkey", 0.0, GoldenSeed));
                    for (int i = 0; i < 3; i++) chain.Render(input, output, KW, KH, 0.0);
                    double ms = double.MaxValue;
                    for (int rep = 0; rep < 5; rep++)
                    {
                        var sw = Stopwatch.StartNew();
                        for (int i = 0; i < 15; i++) chain.Render(input, output, KW, KH, 0.0);
                        ms = Math.Min(ms, sw.Elapsed.TotalMilliseconds / 15);
                    }
                    bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                    double refMs = G63RefMs(input, output);
                    Console.WriteLine("    referans: tint 1080p " + F(refMs, "0.00") + " ms/kare (aynı anda ölçüldü; yük karşılaştırması için)");
                    Console.WriteLine("    colorkey 1080p " + F(ms, "0.00") + " ms/kare (hedef ≤ 30, kapı 100; paralel yükte ölçüldüyse BM strict yeniden ölçer)");
                    Check("G63 colorkey: 1080p " + F(ms, "0.00") + " ms/kare (strict kapı ≤ 100; HeavyByDesign'a eklenmedi)", !strict || ms <= 100);
                    Check("bilerek-boz: HeavyByDesign listesinde colorkey YOK", !HeavyByDesign.Contains("colorkey"));
                }
            }
        }
    }
}
