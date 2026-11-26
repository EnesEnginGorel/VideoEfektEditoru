using System;
using System.Diagnostics;
using System.Linq;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G63-b: renk anahtarı hızlandırması. (1) Görüntü DEĞİŞMEDİ: hızlandırmadan ÖNCEKİ colorkey.sksl'in (commit e6b3923) çıktı özetleri (SHA-256)
    /// aşağıda sabit; yeni shader bütün modlarda bayt bayt aynısını vermeli. (2) 1080p hız (yalnız VFX_PERF_STRICT=1 iken kapı: ≤ 50 ms; 40 hedefi EffectCompiler'da anahtar Y/CbCr ön-hesabı ister (BM kararı, D7)).
    /// </summary>
    internal static partial class Program
    {
        private const int G63bW = 640, G63bH = 360;

        /// <summary>Belirlenimli girdi (çizim kütüphanesi kullanmaz): sol çeyrek yeşil perde #00B140, kalanı bütün renkleri tarayan desen.</summary>
        private static byte[] G63bInput()
        {
            var f = new byte[G63bW * G63bH * 4];
            for (int y = 0; y < G63bH; y++)
                for (int x = 0; x < G63bW; x++)
                {
                    int i = (y * G63bW + x) * 4;
                    if (x < G63bW / 4) { f[i] = 0x40; f[i + 1] = 0xB1; f[i + 2] = 0x00; }
                    else { f[i] = (byte)((x * 7 + y * 3) % 256); f[i + 1] = (byte)(y * 255 / (G63bH - 1)); f[i + 2] = (byte)((x - G63bW / 4) * 255 / (G63bW - G63bW / 4 - 1)); }
                    f[i + 3] = 255;
                }
            return f;
        }

        // ad, parametreler, güç, eski shader'ın çıktısının SHA-256 özetinin ilk 24 hanesi
        private static readonly string[][] G63bCases =
        {
            new[] { "varsayılan (Otomatik, yeşil)", null, "1", "EC86021B0AB813678A0E9C6D" },
            new[] { "taşma 0", "\"spill\":0", "1", "8CE1A8FB29A5A0BD78AFD739" },
            new[] { "taşma 1", "\"spill\":1", "1", "2666592CD12AB6C5C785F0BC" },
            new[] { "renk modu", "\"mode\":1", "1", "EC86021B0AB813678A0E9C6D" },
            new[] { "parlaklık modu", "\"mode\":2", "1", "CB0935FD5B7CABE0CFA94CE2" },
            new[] { "gri anahtar", "\"keyColor\":\"#808080\"", "1", "702EC314B9F7BDC15BA0EEA9" },
            new[] { "siyah anahtar", "\"keyColor\":\"#000000\"", "1", "2BDBB5016EAC02A77B0889EF" },
            new[] { "mavi anahtar, taşma 1", "\"keyColor\":\"#0047BB\",\"spill\":1", "1", "440D91464B2595850DD61C25" },
            new[] { "kırmızı anahtar, taşma 1", "\"keyColor\":\"#C81E1E\",\"spill\":1", "1", "36A4879A8B44129DB9F8E056" },
            new[] { "soluk yeşil anahtar (gri/renk karışımı)", "\"keyColor\":\"#5A8C64\",\"tolerance\":0.1,\"softness\":0.4", "1", "096DF52F8C6792E3A8F1EEAA" },
            new[] { "ters çevir", "\"invert\":1", "1", "8FB461EFDFAFE5A206264DFA" },
            new[] { "maske görünümü", "\"view\":1", "1", "7FDD5B01F2BCD143D5EA8F10" },
            new[] { "önce görünümü", "\"view\":2", "1", "98E68E209CCF46AAFC0882EA" },
            new[] { "yarım güç", null, "0.5", "0D913F150CE9BD8E081FDC46" }
        };

        private static string G63bHash(byte[] input, string paramsJson, float intensity)
        {
            var output = new byte[input.Length];
            using (var fx = CompileOrThrow("colorkey"))
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(Instance(fx, "colorkey", 0.0, GoldenSeed, paramsJson == null ? null : "{\"params\":{" + paramsJson + "}}", intensity, 1f));
                chain.Render(input, output, G63bW, G63bH, 0.0);
            }
            return Sha(output).Substring(0, 24);
        }

        private static void StepG63bAll()
        {
            byte[] input = G63bInput();
            foreach (string[] c in G63bCases)
            {
                string got = G63bHash(input, c[1], float.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture));
                Check("G63-b görüntü aynı: " + c[0] + " → hızlandırmadan önceki çıktıyla bayt bayt aynı", got == c[3], got + " beklenen " + c[3]);
            }
            Check("bilerek-boz: toleransı 0,26 yapınca özet DEĞİŞİR (karşılaştırma körleşmedi)", G63bHash(input, "\"tolerance\":0.26", 1f) != G63bCases[0][3]);
            G63bSpeed();
        }

        private static void G63bSpeed()
        {
            // G63 hız ölçümüyle aynı kare: yeşil zemin + ortada kırmızı daire
            using (var bmp = G63Bitmap(new SKColor(0x00, 0xB1, 0x40), c =>
                { using (var p = new SKPaint { Color = new SKColor(220, 20, 20), IsAntialias = true }) c.DrawCircle(KW / 2f, KH / 2f, 300f, p); }))
            {
                byte[] frame = ToBytes(bmp);
                var output = new byte[frame.Length];
                Func<string, double> measure = prm =>
                {
                    using (var fx = CompileOrThrow("colorkey"))
                    using (var chain = new EffectChain { Fps = 30 })
                    {
                        chain.Items.Add(Instance(fx, "colorkey", 0.0, GoldenSeed, prm));
                        for (int i = 0; i < 3; i++) chain.Render(frame, output, KW, KH, 0.0);
                        double best = double.MaxValue;
                        for (int rep = 0; rep < 6; rep++)
                        {
                            var sw = Stopwatch.StartNew();
                            for (int i = 0; i < 10; i++) chain.Render(frame, output, KW, KH, 0.0);
                            best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 10);
                        }
                        return best;
                    }
                };
                double ms = measure(null);
                double noSpill = measure("{\"params\":{\"spill\":0}}");
                double allObject = measure("{\"params\":{\"keyColor\":\"#0047BB\"}}");   // mavi anahtar: karenin tamamı "nesne" (en kötü durum)
                Console.WriteLine("    colorkey 1080p: varsayılan " + F(ms, "0.0") + " ms · taşma 0 " + F(noSpill, "0.0") + " ms · karenin tamamı nesne " + F(allObject, "0.0") + " ms (G63'te hepsi ≈ 66 ms)");
                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                if (ms > 40 && !strict) Console.WriteLine("    UYARI: colorkey " + F(ms, "0.0") + " ms > 40 (hedef; makine yüklü olabilir)");
                Check("G63-b hız: colorkey 1080p " + F(ms, "0.0") + " ms/kare (strict kapı ≤ 50; strict değilse bilgi)", !strict || ms <= 50);
            }
        }
    }
}
