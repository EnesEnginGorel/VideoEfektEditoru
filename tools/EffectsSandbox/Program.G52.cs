using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G52: shaders.com'dan taşınan efektler (sc_*) ve geçişler (BuiltIn\Transitions\sc_*): derleme + kaynak/lisans üst bilgisi, zarf/güç 0'da bayt aynı,
    /// geçiş uçları (ilerleme 0 = from, 1 = to), görünür değişiklik, belirlenimlilik, kod çakışması, 1080p hız, gözle bakmak için temas sayfaları.
    /// </summary>
    internal static partial class Program
    {
        internal static readonly string[] G52Codes =
        {
            "sc_solarize", "sc_tritone", "sc_vibrance", "sc_filmbaski",
            "sc_donmebulanik", "sc_bokeh", "sc_kanalbulanik", "sc_kademelibulanik", "sc_dagitma",
            "sc_oluklucam", "sc_camkaro", "sc_kurelestir", "sc_cubukkayma", "sc_egme", "sc_halkadondur", "sc_kutupsal", "sc_uzatma", "sc_perspektif", "sc_kosesabit",
            "sc_ascii", "sc_karatahta", "sc_sikistirma", "sc_konturlar", "sc_gravur", "sc_kagit", "sc_isilti", "sc_kabartmadoku", "sc_suluboya", "sc_yansima"
        };

        internal static readonly string[] G52Transitions =
        {
            "sc_kapi", "sc_jaluzi", "sc_dilim", "sc_saat", "sc_halka", "sc_elmas", "sc_dama", "sc_blok", "sc_cubuk", "sc_gurultu", "sc_sayfa"
        };

        private const string G52License = "MIT";
        private const string G52Author = "Copyright (c) 2026 Shader Effects Inc.";
        private const string G52SourceStart = "shaders.com (github.com/shader-effects-inc/shaders) packages/core/src/shaders/";

        private static void StepG52All()
        {
            G52Format();
            G52Effects();
            G52TransitionChecks();
            G52Speed();
            G52Sheets();
        }

        // ---------------------------------------------------------------- 1. biçim, lisans, kod çakışması

        /// <summary>Üst bilgi lisans kurallarına uyuyor mu? Uymuyorsa neden; uyuyorsa null.</summary>
        private static string G52LicenseProblem(string sksl)
        {
            DescriptorResult r = EffectDescriptor.Parse(sksl);
            if (!r.Success) return "ayrıştırılamadı: " + string.Join(" | ", r.Errors);
            EffectMeta m = r.Descriptor.Meta;
            if (string.IsNullOrWhiteSpace(m.Source) || !m.Source.StartsWith(G52SourceStart, StringComparison.Ordinal) || !m.Source.Contains("@1f71d11")) return "source eksik ya da yanlış: " + m.Source;
            if (m.License != G52License) return "license '" + m.License + "' (MIT olmalı)";
            if (!sksl.Contains("\"author\": \"" + G52Author + "\"")) return "author (telif satırı) eksik";
            return null;
        }

        /// <summary>Listede birden fazla geçen kodlar.</summary>
        private static List<string> G52Duplicates(IEnumerable<string> codes)
        {
            return codes.GroupBy(c => c, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        }

        private static void G52Format()
        {
            Console.WriteLine("  -- G52 biçim ve lisans");
            var effects = BuiltInEffects.LoadAll();
            var transitions = BuiltInTransitions.LoadAll();
            var scE = effects.Where(e => e.Code.StartsWith("sc_", StringComparison.Ordinal)).Select(e => e.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
            var scT = transitions.Where(e => e.Code.StartsWith("sc_", StringComparison.Ordinal)).Select(e => e.Code).OrderBy(c => c, StringComparer.Ordinal).ToList();
            Check("G52: sc_ efektleri listeyle aynı (" + scE.Count + " ≥ 28)", scE.SequenceEqual(G52Codes.OrderBy(c => c, StringComparer.Ordinal)) && scE.Count >= 28, string.Join(",", scE));
            Check("G52: sc_ geçişleri listeyle aynı (" + scT.Count + " ≥ 9)", scT.SequenceEqual(G52Transitions.OrderBy(c => c, StringComparer.Ordinal)) && scT.Count >= 9, string.Join(",", scT));
            Check("G52: yeni geçişler eski 14 geçişin SONUNDA (eski sıra aynı)",
                string.Join(",", transitions.Take(14).Select(e => e.Code)) == "fade,dipblack,dipwhite,push,slide,wipe,circle,zoomin,zoomout,spin,whip,glitch,paint,shatter" &&
                transitions.Skip(14).Take(G52Transitions.Length).Select(e => e.Code).SequenceEqual(G52Transitions), string.Join(",", transitions.Select(e => e.Code)));

            foreach (BuiltInEffect e in effects.Where(x => G52Codes.Contains(x.Code)).Concat(transitions.Where(x => G52Transitions.Contains(x.Code))))
            {
                string problem = G52LicenseProblem(e.Sksl);
                CompileResult r = EffectCompiler.Compile(e.Sksl);
                var d = e.Descriptor;
                bool isTransition = G52Transitions.Contains(e.Code);
                bool ok = problem == null && r.Success && d.Params.All(p => !string.IsNullOrWhiteSpace(p.Description)) && d.IsTransition == isTransition &&
                          (isTransition ? d.Meta.Category == "Geçiş" : EffectCategories.IsKnown(d.Meta.Category) && d.Meta.Category != EffectCategories.General);
                Check("G52 " + e.Code + ": derlenir; source/license/author dolu; kategori " + d.Meta.Category + "; her parametrede @desc", ok, problem ?? string.Join(" | ", r.Errors));
                if (r.Success) r.Effect.Dispose();
            }
            // bilerek-boz: lisansı boş sahte üst bilgi kural kontrolünden DÜŞER, gerçek dosya GEÇER
            string real = Resource("sc_solarize");
            string fake = real.Replace("\"license\": \"MIT\"", "\"license\": \"\"");
            Check("bilerek-boz: lisansı boş üst bilgi G52 lisans kontrolünden DÜŞER, gerçeği GEÇER", fake != real && G52LicenseProblem(fake) != null && G52LicenseProblem(real) == null, G52LicenseProblem(fake));

            var all = effects.Select(e => e.Code).Concat(transitions.Select(e => e.Code)).ToList();
            var dup = G52Duplicates(all);
            Check("G52: kod çakışması yok (efekt ∪ geçiş " + all.Count + " kod eşsiz)", dup.Count == 0, string.Join(",", dup));
            Check("bilerek-boz: listeye var olan bir kod ikinci kez eklenirse çakışma denetimi YAKALAR", G52Duplicates(all.Concat(new[] { "sc_blok" })).SequenceEqual(new[] { "sc_blok" }));
        }

        // ---------------------------------------------------------------- 2. efektler: güç 0, görünürlük, belirlenimlilik

        private static void G52Effects()
        {
            Console.WriteLine("  -- G52 efektler");
            byte[] scene = ToBytes(GoldenImage(SW, SH));
            foreach (string code in G52Codes)
            {
                // zarfın ilk anı (uEnv = 0) ve Güç 0 → kare bayt bayt aynı
                byte[] env0 = G51Peak(code, scene, SW, SH, null, 0.0);
                byte[] int0;
                using (var fx = CompileOrThrow(code))
                using (var chain = new EffectChain { Fps = 30 })
                {
                    chain.Items.Add(Instance(fx, code, 0.0, GoldenSeed, null, 0f));
                    int0 = new byte[scene.Length];
                    chain.Render(scene, int0, SW, SH, Descriptor(code).Meta.Envelope.AttackMs / 1000.0);
                }
                Check("G52 " + code + ": zarf 0 ve Güç 0'da kare girdiye bayt bayt aynı", env0.SequenceEqual(scene) && int0.SequenceEqual(scene),
                    "zarf " + F(G58MeanDiff(env0, scene), "0.000") + ", güç " + F(G58MeanDiff(int0, scene), "0.000"));
                byte[] a = G51Peak(code, scene, SW, SH), b = G51Peak(code, scene, SW, SH);
                double md = G58MeanDiff(a, scene);
                Check("G52 " + code + ": varsayılan ayarda görünür değişiklik (ortalama fark " + F(md, "0.0") + " > 2)", md > 2.0);
                Check("G52 " + code + ": aynı tohum iki kez bayt bayt aynı", a.SequenceEqual(b));
            }
            Check("bilerek-boz: etkisiz (aynen geçiren) bir çıktı 'görünür değişiklik' kapısından geçemez", !(G58MeanDiff(scene, scene) > 2.0));
        }

        // ---------------------------------------------------------------- 3. geçişler

        /// <summary>from + to → progress'te bir kare (CPU).</summary>
        private static byte[] G52Transition(string code, byte[] from, byte[] to, int w, int h, double progress, int seed = 3)
        {
            BuiltInEffect be = BuiltInTransitions.LoadAll().First(e => e.Code == code);
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + cr.RawError);
            using (CompiledEffect fx = cr.Effect)
            using (var rend = new TransitionRenderer())
            using (RenderTarget ta = RenderTarget.CreateCpu(w, h))
            using (RenderTarget tb = RenderTarget.CreateCpu(w, h))
            using (RenderTarget td = RenderTarget.CreateCpu(w, h))
            {
                var ti = new TransitionInstance { Effect = fx, Descriptor = be.Descriptor, Values = PresetValues.FromDefaults(be.Descriptor), Seed = seed };
                ta.WriteBytes(from);
                tb.WriteBytes(to);
                rend.Render(ti, ta, tb, td, progress, progress * 0.5, 0.5, 30);
                var o = new byte[w * h * 4];
                td.ReadBytes(o);
                return o;
            }
        }

        private static int G52MaxDiff(byte[] a, byte[] b)
        {
            int m = 0;
            for (int i = 0; i < a.Length; i++) m = Math.Max(m, Math.Abs(a[i] - b[i]));
            return m;
        }

        private static void G52TransitionChecks()
        {
            Console.WriteLine("  -- G52 geçişler");
            byte[] from = ToBytes(GoldenImage(SW, SH));
            byte[] to = G51Noise(SW, SH);
            foreach (string code in G52Transitions)
            {
                byte[] p0 = G52Transition(code, from, to, SW, SH, 0.0), p1 = G52Transition(code, from, to, SW, SH, 1.0);
                Check("G52 " + code + ": ilerleme 0 = from, 1 = to (bayt bayt)", p0.SequenceEqual(from) && p1.SequenceEqual(to));
                // shader'ın kendisi de uçlarda doğru: motorun kopyalama kuralı devreye girmeden (0,000001 ve 0,999999) en çok 1/255 fark
                int e0 = G52MaxDiff(G52Transition(code, from, to, SW, SH, 0.000001), from), e1 = G52MaxDiff(G52Transition(code, from, to, SW, SH, 0.999999), to);
                Check("G52 " + code + ": shader uçlarda da from/to verir (0,000001 → fark " + e0 + ", 0,999999 → fark " + e1 + "; ≤ 1)", e0 <= 1 && e1 <= 1);
                byte[] mid = G52Transition(code, from, to, SW, SH, 0.5), mid2 = G52Transition(code, from, to, SW, SH, 0.5);
                double df = G58MeanDiff(mid, from), dt = G58MeanDiff(mid, to);
                Check("G52 " + code + ": ilerleme 0,5'te from'dan da to'dan da görünür farklı (" + F(df, "0.0") + " / " + F(dt, "0.0") + " > 2)", df > 2 && dt > 2);
                Check("G52 " + code + ": aynı tohum iki kez bayt bayt aynı", mid.SequenceEqual(mid2));
            }
            Check("G52: tohumlu geçişlerde farklı tohum farklı desen (sc_blok)", !G52Transition("sc_blok", from, to, SW, SH, 0.5, 3).SequenceEqual(G52Transition("sc_blok", from, to, SW, SH, 0.5, 4)));
            Check("bilerek-boz: ilerleme 0,3 karesi uç kontrolünü (≤ 1) geçemez", G52MaxDiff(G52Transition("sc_kapi", from, to, SW, SH, 0.3), from) > 1);
        }

        // ---------------------------------------------------------------- 4. hız

        private static void G52Speed()
        {
            Console.WriteLine("  -- G52 hız (1080p CPU)");
            byte[] scene = ToBytes(GoldenImage(1920, 1080));
            var rows = new List<string>();
            foreach (string code in G52Codes)
            {
                double ms = G58Ms(code, scene, null, 1920, 1080);
                double limit = HeavyByDesign.Contains(code) ? 250 : 100;
                if (ms > limit && !G51Strict) Console.WriteLine("    UYARI (yavaş, makine yüklü olabilir): " + code + " 1080p " + F(ms, "0.0") + " ms/kare (> " + F(limit) + ")");
                Check("G52 hız " + code + " 1080p " + F(ms, "0.0") + " ms/kare (strict kapı ≤ " + F(limit) + ")", !G51Strict || ms <= limit);
                rows.Add(code + "=" + F(ms, "0.0"));
            }
            byte[] other = G51Noise(1920, 1080);
            foreach (string code in G52Transitions)
            {
                double ms = G52TransitionMs(code, scene, other);
                if (ms > 100 && !G51Strict) Console.WriteLine("    UYARI (yavaş, makine yüklü olabilir): " + code + " 1080p " + F(ms, "0.0") + " ms/kare (> 100)");
                Check("G52 hız " + code + " (geçiş) 1080p " + F(ms, "0.0") + " ms/kare (strict kapı ≤ 100)", !G51Strict || ms <= 100);
                rows.Add(code + "=" + F(ms, "0.0"));
            }
            Console.WriteLine("    TABLO (ms/kare, 1080p, CPU): " + string.Join(" · ", rows));
            Check("G52: HeavyByDesign'a giren G52 efekti en çok 5 (yalnız bulanıklık)", G52Codes.Count(HeavyByDesign.Contains) <= 5, string.Join(",", G52Codes.Where(HeavyByDesign.Contains)));
        }

        /// <summary>Geçişin kare başına süresi (ms): yüzeyler bir kez kurulur, yalnız çizim ölçülür; en iyi 4 turun ortalaması.</summary>
        private static double G52TransitionMs(string code, byte[] from, byte[] to)
        {
            const int w = 1920, h = 1080;
            BuiltInEffect be = BuiltInTransitions.LoadAll().First(e => e.Code == code);
            CompileResult cr = EffectCompiler.Compile(be.Sksl);
            if (!cr.Success) throw new InvalidOperationException(code + " derlenemedi: " + cr.RawError);
            using (CompiledEffect fx = cr.Effect)
            using (var rend = new TransitionRenderer())
            using (RenderTarget ta = RenderTarget.CreateCpu(w, h))
            using (RenderTarget tb = RenderTarget.CreateCpu(w, h))
            using (RenderTarget td = RenderTarget.CreateCpu(w, h))
            {
                var ti = new TransitionInstance { Effect = fx, Descriptor = be.Descriptor, Values = PresetValues.FromDefaults(be.Descriptor), Seed = 3 };
                ta.WriteBytes(from);
                tb.WriteBytes(to);
                rend.Render(ti, ta, tb, td, 0.5, 0.25, 0.5, 30);   // ısınma
                double best = double.MaxValue;
                for (int rep = 0; rep < 4; rep++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 6; i++) rend.Render(ti, ta, tb, td, 0.3 + i * 0.08, 0.2, 0.5, 30);
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 6);
                }
                return best;
            }
        }

        // ---------------------------------------------------------------- 5. temas sayfaları (gözle inceleme)

        /// <summary>Gözle bakmak için "fotoğraf gibi" sınama sahnesi: gökyüzü, güneş, tepe, renkli binalar, büyük yazı. second: gece renkleri.</summary>
        private static byte[] G52Scene(int w, int h, bool second)
        {
            float k = h / 540f;
            using (var bmp = NewBitmap(w, h))
            {
                using (var c = new SKCanvas(bmp))
                {
                    var top = second ? new SKColor(10, 20, 50) : new SKColor(40, 90, 190);
                    var bottom = second ? new SKColor(120, 40, 110) : new SKColor(240, 180, 120);
                    using (var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), new[] { top, bottom }, null, SKShaderTileMode.Clamp) })
                        c.DrawRect(0, 0, w, h, p);
                    using (var p = new SKPaint { Color = second ? new SKColor(230, 240, 255) : new SKColor(255, 240, 170), IsAntialias = true })
                        c.DrawCircle(w * (second ? 0.25f : 0.72f), h * 0.28f, 55 * k, p);
                    using (var p = new SKPaint { Color = second ? new SKColor(30, 60, 70) : new SKColor(50, 120, 60), IsAntialias = true })
                        c.DrawOval(w * 0.2f, h * 0.95f, w * 0.45f, h * 0.35f, p);
                    using (var p = new SKPaint { Color = second ? new SKColor(15, 40, 45) : new SKColor(30, 85, 45), IsAntialias = true })
                        c.DrawOval(w * 0.85f, h * 1.0f, w * 0.4f, h * 0.3f, p);
                    var colors = new[] { new SKColor(200, 60, 50), new SKColor(240, 200, 60), new SKColor(60, 160, 200), new SKColor(230, 230, 230) };
                    for (int i = 0; i < 4; i++)
                        using (var p = new SKPaint { Color = colors[(i + (second ? 2 : 0)) % 4], IsAntialias = true })
                        using (var window = new SKPaint { Color = new SKColor(20, 20, 30) })
                        {
                            c.DrawRect(w * (0.12f + i * 0.13f), h * (0.55f - (i % 2) * 0.1f), w * 0.09f, h * 0.3f, p);
                            for (int j = 0; j < 4; j++) c.DrawRect(w * (0.135f + i * 0.13f), h * (0.58f - (i % 2) * 0.1f) + j * 30 * k, w * 0.025f, 16 * k, window);
                        }
                    using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true })
                    using (var font = new SKFont(SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold), 110 * k))
                        c.DrawText(second ? "SAHNE B" : "SAHNE A", w * 0.05f, h * 0.22f, font, p);
                }
                return ToBytes(bmp);
            }
        }

        /// <summary>Hücreli temas sayfası: her hücrede kare + altında "kod · Türkçe ad".</summary>
        private static void G52Sheet(string path, IList<byte[]> frames, IList<string> labels, int w, int h, int cols)
        {
            const int labelH = 24, gap = 6;
            int rows = (frames.Count + cols - 1) / cols;
            using (var sheet = NewBitmap(cols * w + (cols - 1) * gap, rows * (h + labelH) + (rows - 1) * gap))
            using (var sc = new SKCanvas(sheet))
            using (var font = new SKFont(SKTypeface.FromFamilyName("Segoe UI"), 15))
            using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
            {
                sc.Clear(new SKColor(20, 20, 20));
                for (int i = 0; i < frames.Count; i++)
                {
                    float x = (i % cols) * (w + gap), y = (i / cols) * (h + labelH + gap);
                    using (var tile = NewBitmap(w, h))
                    {
                        System.Runtime.InteropServices.Marshal.Copy(frames[i], 0, tile.GetPixels(), frames[i].Length);
                        using (var img = SKImage.FromBitmap(tile)) sc.DrawImage(img, x, y);
                    }
                    sc.DrawText(labels[i], x + 4, y + h + 17, font, white);
                }
                SavePng(sheet, path);
            }
        }

        private static void G52Sheets()
        {
            string dir = Path.Combine(Path.GetTempPath(), "G52_png");
            Directory.CreateDirectory(dir);
            const int w = 480, h = 270;
            byte[] a = G52Scene(w, h, false), b = G52Scene(w, h, true);

            var frames = new List<byte[]> { a };
            var labels = new List<string> { "girdi (efektsiz)" };
            foreach (string code in G52Codes)
            {
                var d = Descriptor(code);
                frames.Add(G51Peak(code, a, w, h, null, d.Meta.Envelope.AttackMs / 1000.0 + 0.4));
                labels.Add(code + " · " + d.Meta.Name);
            }
            string effectsPath = Path.Combine(dir, "g52_effects_sheet.png");
            G52Sheet(effectsPath, frames, labels, w, h, 5);

            var tFrames = new List<byte[]> { a, b };
            var tLabels = new List<string> { "çıkan klip (from)", "giren klip (to)" };
            foreach (string code in G52Transitions)
            {
                tFrames.Add(G52Transition(code, a, b, w, h, 0.5));
                tLabels.Add(code + " · " + BuiltInTransitions.LoadAll().First(e => e.Code == code).Descriptor.Meta.Name + " (%50)");
            }
            string trPath = Path.Combine(dir, "g52_transitions_sheet.png");
            G52Sheet(trPath, tFrames, tLabels, w, h, 4);

            Check("G52: temas sayfaları yazıldı", File.Exists(effectsPath) && File.Exists(trPath));
            Console.WriteLine("    " + effectsPath);
            Console.WriteLine("    " + trPath);
        }
    }
}
