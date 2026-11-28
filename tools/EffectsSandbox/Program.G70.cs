using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G70 "Güç" üst sınırı: üst bilgideki "intensityMax" ÖLÇÜMLE doğru mu? Her yerleşik efekt ve üretici, aynı girdi + varsayılan
    /// parametreler + uEnv = 1 (zarf düz tepe) ile farklı Güç değerlerinde çizilir ve çıktılar bayt bayt karşılaştırılır:
    ///   intensityMax = 1  → Güç 1 ile Güç 2 AYNI olmalı (1'in üstü hiçbir şey eklemiyor);
    ///   intensityMax yok  → Güç 1 ile Güç 2 FARKLI olmalı (aynıysa "intensityMax eksik");
    ///   1 &lt; M &lt; 4      → Güç M ile Güç 4 AYNI, Güç 1 ile Güç M FARKLI olmalı.
    /// Bir efekt belli bir anda hiç iz bırakmayabilir (ör. parazit o karede tutmadı): bu yüzden birkaç an ve iki görüntü denenir.
    /// Geçişlerin Güç'ü yoktur (uIntensity bildirmezler, denetçide kaydırıcı çıkmaz): ölçüm dışıdır.
    /// </summary>
    internal static partial class Program
    {
        private const int G70W = 320, G70H = 180;

        private static void StepG70All()
        {
            G70Format();
            G70Measure();
        }

        // ---------------------------------------------------------------- biçim

        private static void G70Format()
        {
            Console.WriteLine("  -- G70 biçim: üst bilgide intensityMax");
            Func<string, DescriptorResult> parse = extra => EffectDescriptor.Parse(
                "/*{ \"schemaVersion\": 1, \"code\": \"deneme\", \"name\": \"Deneme\", \"category\": \"Renk\", \"description\": \"Test.\", \"blend\": \"normal\", \"envelope\": { \"attackMs\": 0, \"holdMs\": 100, \"decayMs\": 0, \"curve\": \"linear\" }" + extra + " }*/\n" +
                "uniform shader image;\nuniform float uEnv;\nuniform float uIntensity;\nhalf4 main(float2 p) { return image.eval(p) * half(1.0 - 0.1 * uEnv * uIntensity); }");
            DescriptorResult none = parse("");
            Check("G70: intensityMax yoksa 4 ve döküm JSON'unda alan yok", none.Success && none.Descriptor.IntensityMax == 4 && !none.Descriptor.ToJson().Contains("intensityMax"), string.Join(" | ", none.Errors));
            DescriptorResult one = parse(", \"intensityMax\": 1");
            Check("G70: intensityMax 1 okunur ve dökümde görünür", one.Success && one.Descriptor.IntensityMax == 1 && (int)Newtonsoft.Json.Linq.JObject.Parse(one.Descriptor.ToJson())["intensityMax"] == 1, string.Join(" | ", one.Errors));
            DescriptorResult frac = parse(", \"intensityMax\": 1.25");
            Check("G70: ondalık intensityMax (1,25) okunur", frac.Success && frac.Descriptor.IntensityMax == 1.25, string.Join(" | ", frac.Errors));
            foreach (string bad in new[] { "0.5", "5", "\"bir\"", "true" })
            {
                DescriptorResult r = parse(", \"intensityMax\": " + bad);
                Check("bilerek-boz: intensityMax " + bad + " → anlaşılır hata (aralık 1..4)", !r.Success && r.Errors.Any(e => e.Contains("intensityMax") && e.Contains("1..4")), string.Join(" | ", r.Errors));
            }
        }

        // ---------------------------------------------------------------- ölçüm

        /// <summary>Bir efektin ölçüm takımı: derlenmiş shader + denenecek girdiler ve anlar.</summary>
        private sealed class G70Probe : IDisposable
        {
            private readonly EffectDescriptor _d;
            private readonly CompiledEffect _fx;
            private readonly EffectChain _chain = new EffectChain { Fps = 30 };
            private readonly List<byte[]> _inputs;
            private readonly byte[] _a = new byte[G70W * G70H * 4], _b = new byte[G70W * G70H * 4];
            private static readonly double[] Fractions = { 0.0, 0.07, 0.21, 0.43, 0.66, 0.9 };

            public G70Probe(EffectDescriptor d, List<byte[]> inputs)
            {
                _d = d;
                CompileResult c = EffectCompiler.Compile(d.Sksl);
                if (!c.Success) throw new InvalidOperationException(d.Meta.Code + " derlenemedi: " + c.RawError);
                _fx = c.Effect;
                _inputs = d.IsGenerator ? new List<byte[]> { new byte[G70W * G70H * 4] } : inputs;
            }

            private void Render(byte[] input, byte[] output, int totalMs, double seconds, float intensity)
            {
                PresetValues v = PresetValues.FromDefaults(_d);
                v.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = totalMs, DecayMs = 0, Curve = "linear" };   // uEnv = 1 her anda
                _chain.Items.Clear();
                _chain.Items.Add(new EffectInstance { Effect = _fx, Descriptor = _d, Values = v, StartSeconds = 0, Seed = GoldenSeed, Intensity = intensity, BlendOverride = _d.IsGenerator ? "normal" : null });
                _chain.Render(input, output, G70W, G70H, seconds);
            }

            /// <summary>İki Güç değeri HER girdide ve HER anda bayt bayt aynı kareyi mi veriyor?</summary>
            public bool Same(float first, float second)
            {
                // iki süre: efektin kendi toplam süresi (uProgress'e bakan efektler) ve 3 sn (zamana bağlı efektler)
                foreach (int total in new[] { Math.Max(100, _d.Meta.Envelope.TotalMs), 3000 })
                    foreach (double f in Fractions)
                        foreach (byte[] input in _inputs)
                        {
                            double t = total * f / 1000.0;
                            Render(input, _a, total, t, first);
                            Render(input, _b, total, t, second);
                            if (!_a.SequenceEqual(_b)) return false;
                        }
                return true;
            }

            public void Dispose() { _chain.Dispose(); _fx.Dispose(); }
        }

        /// <summary>Tanımdaki intensityMax ölçümle tutuyor mu? Tutuyorsa null, tutmuyorsa neyin yanlış olduğu.</summary>
        private static string G70Problem(G70Probe probe, string code, double max)
        {
            if (max >= EffectDescriptor.DefaultIntensityMax)
                return probe.Same(1f, 2f) ? "intensityMax eksik: " + code + " (Güç 1 ile 2 bayt bayt aynı)" : null;
            if (max <= 1)
                return probe.Same(1f, 2f) && probe.Same(1f, 4f) ? null : "intensityMax fazla dar: " + code + " 1 yazıyor ama Güç 2 ya da 4 farklı bir kare veriyor";
            if (!probe.Same((float)max, 4f)) return "intensityMax fazla dar: " + code + " " + F(max) + " yazıyor ama Güç 4 farklı bir kare veriyor";
            return probe.Same(1f, (float)max) ? "intensityMax fazla geniş: " + code + " " + F(max) + " yazıyor ama Güç 1 ile aynı (1 olmalı)" : null;
        }

        private static void G70Measure()
        {
            Console.WriteLine("  -- G70 ölçüm: Güç 1 ↔ 2 (varsayılan parametreler, uEnv = 1, " + G70W + "x" + G70H + ")");
            var inputs = new List<byte[]>();
            using (var a = GoldenImage(G70W, G70H)) inputs.Add(ToBytes(a));
            using (var b = DrawTestImage(G70W, G70H)) inputs.Add(ToBytes(b));

            List<BuiltInEffect> all = BuiltInEffects.LoadAll().Concat(BuiltInGenerators.LoadAll()).ToList();
            var capped = new SortedDictionary<double, List<string>>();
            var saturating = new List<string>();   // bilgi: alanı olmayan ama 4'ten önce doyan efektler
            var problems = new List<string>();
            foreach (BuiltInEffect e in all)
            {
                using (var probe = new G70Probe(e.Descriptor, inputs))
                {
                    double max = e.Descriptor.IntensityMax;
                    string problem = G70Problem(probe, e.Code, max);
                    if (problem != null) problems.Add(problem);
                    if (max < EffectDescriptor.DefaultIntensityMax)
                    {
                        List<string> list;
                        if (!capped.TryGetValue(max, out list)) capped[max] = list = new List<string>();
                        list.Add(e.Code);
                    }
                    else if (problem == null)
                        foreach (float v in new[] { 1.25f, 1.5f, 2f })
                            if (probe.Same(v, 4f)) { saturating.Add(e.Code + " (≈ " + F(v) + ")"); break; }
                }
            }
            foreach (var kv in capped) Console.WriteLine("    intensityMax " + F(kv.Key) + " (" + kv.Value.Count + "): " + string.Join(", ", kv.Value));
            if (saturating.Count > 0) Console.WriteLine("    BİLGİ  alanı olmayıp varsayılan ayarlarda 4'ten önce doyan: " + string.Join(", ", saturating));
            var transitions = BuiltInTransitions.LoadAll();
            Console.WriteLine("    ölçüm dışı (geçiş; Güç'ü yok): " + string.Join(", ", transitions.Select(t => t.Code)));
            foreach (string p in problems) Console.WriteLine("    " + p);

            Check("G70: " + all.Count + " yerleşik efekt + üreticide intensityMax ölçümle tutuyor (yanlış: " + problems.Count + ")", problems.Count == 0, string.Join(" | ", problems));
            Check("G70: ölçüm dışı kalan geçişlerin hiçbiri uIntensity bildirmiyor", transitions.All(t => !t.Sksl.Contains("uniform float uIntensity")));

            // bilerek-boz: Güç'ü 1'in üstünde de işleyen bir efekte sahte "intensityMax": 1 yazılırsa ölçüm bunu yakalamalı
            BuiltInEffect shake = all.First(e => e.Code == "shake"), vignette = all.First(e => e.Code == "mono");
            using (var probe = new G70Probe(shake.Descriptor, inputs))
            {
                string fake = G70Problem(probe, "shake", 1);
                Check("bilerek-boz: shake'e sahte intensityMax 1 → ölçüm KALDI verir", fake != null, fake);
            }
            using (var probe = new G70Probe(vignette.Descriptor, inputs))
            {
                string missing = G70Problem(probe, "mono", EffectDescriptor.DefaultIntensityMax);
                Check("bilerek-boz: doyan bir efektten (mono) alan silinirse 'intensityMax eksik: mono' denir", missing != null && missing.StartsWith("intensityMax eksik: mono"), missing);
                Check("G70: aynı efekt doğru tanımla (1) geçer", G70Problem(probe, "mono", 1) == null);
            }
        }
    }
}
