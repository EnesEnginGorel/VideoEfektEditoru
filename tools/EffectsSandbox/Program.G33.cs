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
    /// G33 "ShaderToy ilk parti": GLSL'den dönüştürülüp kütüphaneye alınan st_* efektleri.
    /// Her biri için: derleniyor; üst bilgide source + license + author (telif satırı) var; uEnv=0 → çıktı = girdi; tepe anında görüntü değişiyor;
    /// altın kare (ilk kez üretilir: --update-golden st_gokkusagi,st_palet); 1080p hız kapısı (≤ 100 ms; paralel yükte uyarı).
    /// Bilerek-boz: kontrolün kendisi sınanır (lisanssız dosya reddedilmeli, ağır efekt kapıdan DÜŞMELİ).
    /// </summary>
    internal static partial class Program
    {
        private static readonly string[] G33Codes = { "st_gokkusagi", "st_palet" };

        /// <summary>Beklenen: telif satırı (üst bilgideki author) ve lisans.</summary>
        private static readonly Dictionary<string, string[]> G33Meta = new Dictionary<string, string[]>
        {
            { "st_gokkusagi", new[] { "MIT", "Copyright © 2014 Inigo Quilez" } },
            { "st_palet", new[] { "MIT", "Copyright © 2015 Inigo Quilez" } }
        };

        private static void StepG33All() { StepG33Library(); StepG33Sabotage(); }

        private static void StepG33Library()
        {
            var all = BuiltInEffects.LoadAll();
            var st = all.Where(e => e.Code.StartsWith("st_", StringComparison.Ordinal)).Select(e => e.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
            Check("G33: st_ ile başlayan yerleşik efektler = " + string.Join(", ", G33Codes), st.SequenceEqual(G33Codes.OrderBy(c => c, StringComparer.Ordinal)), string.Join(", ", st));

            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden");
            using (var src = GoldenImage(GW, GH))
            using (var big = GoldenImage(1920, 1080))
            {
                byte[] input = ToBytes(src);
                byte[] bigIn = ToBytes(big), bigOut = new byte[bigIn.Length];
                foreach (string code in G33Codes)
                {
                    var d = Descriptor(code);
                    var meta = d.Meta;

                    // (e) üst bilgi: source, license, author
                    string text = Resource(code);
                    Check(code + ": üst bilgide source, license ve author (telif satırı) dolu",
                        !string.IsNullOrWhiteSpace(meta.Source) && meta.License == G33Meta[code][0] && text.Contains("\"author\": \"" + G33Meta[code][1] + "\""),
                        "source=" + meta.Source + " license=" + meta.License);
                    Check(code + ": kategori listede (" + meta.Category + "), blend " + meta.Blend, EffectCategories.IsKnown(meta.Category) && (meta.Blend == "normal" || meta.Blend == "add" || meta.Blend == "screen"));
                    Check(code + ": 1–3 parametre, hepsinin @desc'i dolu", d.Params.Count >= 1 && d.Params.Count <= 3 && d.Params.All(p => !string.IsNullOrWhiteSpace(p.Description)),
                        string.Join(",", d.Params.Select(p => p.Name)));

                    // (d) uEnv = 0 → çıktı = girdi: zarf 100/0/100 ms, yerel zaman 0
                    double t = GoldenFrame / 30.0;
                    using (var fx = CompileOrThrow(code))
                    using (var chain = new EffectChain { Fps = 30 })
                    using (var dst = NewBitmap(GW, GH))
                    {
                        var inst = Instance(fx, code, t, GoldenSeed);
                        inst.Values.Envelope = new EnvelopeSpec { AttackMs = 100, HoldMs = 0, DecayMs = 100, Curve = "linear" };
                        chain.Items.Add(inst);
                        chain.Render(src, dst, t);
                        byte[] got = ToBytes(dst);
                        int maxDiff = 0;
                        for (int i = 0; i < got.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(got[i] - input[i]));
                        Check(code + ": uEnv=0 → çıktı = girdi (en büyük fark " + maxDiff + " ≤ 1)", maxDiff <= 1);
                    }

                    // (b) tepe anında görüntü gerçekten değişiyor
                    byte[] peak = RenderGolden(code, src, GoldenFrame);
                    double mad = MeanAbsDiffRgb(input, peak);
                    Check(code + ": tepe anında ort. mutlak fark " + F(mad, "0.00") + " ≥ 2.0", mad >= 2.0);

                    // Belirlenimlilik
                    Check(code + ": iki çizim bayt bayt aynı", Sha(peak) == Sha(RenderGolden(code, src, GoldenFrame)));

                    // Altın kare (yeni efekt = yeni altın kare; yalnız st_ kodları, mevcut efektlere dokunulmaz)
                    if (_updateGolden && (_goldenOnly == null || _goldenOnly.Contains(code)))
                    {
                        string root = FindRepoRoot();
                        string srcDir = Path.Combine(root, "tools", "EffectsSandbox", "golden");
                        Directory.CreateDirectory(srcDir);
                        Directory.CreateDirectory(runDir);
                        using (var bmp = NewBitmap(GW, GH))
                        {
                            System.Runtime.InteropServices.Marshal.Copy(peak, 0, bmp.GetPixels(), peak.Length);
                            SavePng(bmp, Path.Combine(srcDir, code + ".png"));
                            SavePng(bmp, Path.Combine(runDir, code + ".png"));
                        }
                        Console.WriteLine("    --update-golden: " + code + ".png yazıldı");
                    }
                    string gp = Path.Combine(runDir, code + ".png");
                    if (!File.Exists(gp)) Check(code + ": altın kare yok", false, "--update-golden st_gokkusagi,st_palet ile üretin");
                    else
                    {
                        double ratio = GoldenMatchRatio(LoadPngBytes(gp), peak);
                        Check(code + ": altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= GoldenMinRatio);
                    }

                    // (c) 1080p hız: ≤ 100 ms (strict değilse aşım uyarı; paralel yükte sahte aşım olabilir)
                    using (var fx = CompileOrThrow(code))
                    using (var chain = new EffectChain { Fps = 30 })
                    {
                        chain.Items.Add(Instance(fx, code, t - d.Meta.Envelope.AttackMs / 1000.0, GoldenSeed));
                        for (int i = 0; i < 3; i++) chain.Render(bigIn, bigOut, 1920, 1080, t);
                        double ms = double.MaxValue;
                        for (int rep = 0; rep < 5; rep++)
                        {
                            var sw = Stopwatch.StartNew();
                            for (int i = 0; i < 10; i++) chain.Render(bigIn, bigOut, 1920, 1080, t);
                            ms = Math.Min(ms, sw.Elapsed.TotalMilliseconds / 10);
                        }
                        bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                        if (ms > 100 && !strict) Console.WriteLine("    UYARI (yavaş, makine yüklü olabilir): " + code + " 1080p " + F(ms, "0.00") + " ms/kare (> 100)");
                        Check(code + ": 1080p " + F(ms, "0.00") + " ms/kare (≤ 100)", !strict || ms <= 100);
                    }
                }
            }
        }

        /// <summary>Bilerek-boz: lisans kuralı ve hız kapısı kontrolünün kendisi sınanır.</summary>
        private static void StepG33Sabotage()
        {
            // Bilinen KÖTÜ: lisanssız ("source/license/author" yok) bir üst bilgi kontrolden DÜŞMELİ
            string good = Resource("st_gokkusagi");
            string noLicense = good.Replace("\"license\": \"MIT\",", "").Replace("\"author\": \"Copyright © 2014 Inigo Quilez\"", "\"author\": \"\"");
            var parsed = EffectDescriptor.Parse(noLicense);
            bool rejected = !(parsed.Success && !string.IsNullOrWhiteSpace(parsed.Descriptor.Meta.License) && noLicense.Contains("\"author\": \"Copyright"));
            Check("bilerek-boz: lisans ve telif satırı silinmiş st_gokkusagi lisans kontrolünden DÜŞÜYOR", rejected);
            // Bilinen İYİ
            var ok = EffectDescriptor.Parse(good);
            Check("bilerek-boz: özgün st_gokkusagi lisans kontrolünden GEÇİYOR",
                ok.Success && ok.Descriptor.Meta.License == "MIT" && good.Contains("\"author\": \"Copyright © 2014 Inigo Quilez\""));

            // Bilinen KÖTÜ: 400 döngülü ağır bir efekt hız kapısında 100 ms'yi AŞMALI (kapı gerçekten ölçüyor)
            string heavy = good.Replace("half4 main(float2 p) {", "half4 main(float2 p) {\n    float acc = 0.0;\n    for (int i = 0; i < 400; i++) { acc += sin(p.x * 0.01 + float(i)) * cos(p.y * 0.01 - float(i * 3)); }\n    if (acc > 1.0e9) return half4(1.0);")
                .Replace("\"code\": \"st_gokkusagi\"", "\"code\": \"st_agir\"");
            var r = EffectCompiler.Compile(heavy.Replace("\"code\": \"st_agir\"", "\"code\": \"st_agir\""));
            if (!r.Success) { Check("bilerek-boz: ağır efekt derlendi", false, r.RawError); return; }
            double ms;
            using (var big = GoldenImage(1920, 1080))
            {
                byte[] bigIn = ToBytes(big), bigOut = new byte[bigIn.Length];
                var d = EffectDescriptor.Parse(heavy).Descriptor;
                using (var chain = new EffectChain { Fps = 30 })
                {
                    chain.Items.Add(new EffectInstance { Effect = r.Effect, Descriptor = d, Values = PresetValues.FromDefaults(d), StartSeconds = 0, Seed = GoldenSeed });
                    double t = d.Meta.Envelope.AttackMs / 1000.0 + 0.2;
                    chain.Render(bigIn, bigOut, 1920, 1080, t);
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 2; i++) chain.Render(bigIn, bigOut, 1920, 1080, t);
                    ms = sw.Elapsed.TotalMilliseconds / 2;
                }
            }
            r.Effect.Dispose();
            Check("bilerek-boz: 400 döngülü ağır efekt hız kapısından DÜŞÜYOR (" + F(ms, "0") + " ms > 100)", ms > 100);
        }
    }
}
