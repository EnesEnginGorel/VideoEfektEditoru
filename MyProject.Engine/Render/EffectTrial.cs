using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Render
{
    /// <summary>Efekt denemesinde bulunan tek bir sorun: hangi satır, hangi aşama, ne yanlış.</summary>
    public sealed class EffectProblem
    {
        /// <summary>Kullanıcının dosyasındaki 1 tabanlı satır; 0 = satıra bağlanamadı.</summary>
        public int Line { get; set; }
        /// <summary>"header" (üst bilgi/parametre ayrıştırma) ya da "compile" (SkSL derleme).</summary>
        public string Kind { get; set; }
        public string Message { get; set; }
        public override string ToString() { return Line > 0 ? "Satır " + Line + ": " + Message : Message; }
    }

    /// <summary>Bir efekt dosyasının denemesinin sonucu: hatalar + (derlendiyse) ne kadar ağır olduğu.</summary>
    public sealed class EffectTrialResult
    {
        public bool Ok { get { return Problems.Count == 0; } }
        public List<EffectProblem> Problems { get; } = new List<EffectProblem>();
        /// <summary>Üst bilgi ayrıştırıldıysa efektin tanımı (parametreler, zarf); yoksa null.</summary>
        public EffectDescriptor Descriptor { get; set; }
        public double Ms64 { get; set; }
        public double Ms128 { get; set; }
        public double Estimated1080pMs { get; set; }
        public double Estimated480pMs { get; set; }
        /// <summary>"hafif" | "orta" | "ağır" | "çok ağır"; ölçülemediyse (hata) boş.</summary>
        public string Weight { get; set; } = "";
        public string WeightText { get; set; } = "";
        /// <summary>G58: efektin geçiş sayısı (tek geçişli efekt = 1; çok geçişli "// @pass" bölümleri sayısı).</summary>
        public int PassCount { get; set; } = 1;
        /// <summary>G76: "effect" (varsayılan), "transition" ya da "generator". Geçiş/üreticide ağırlık ölçülmez.</summary>
        public string Kind { get; set; } = "effect";
        /// <summary>G76: geçiş/üretici dosyasında açıklayıcı not (hata değildir); aksi halde null.</summary>
        public string Note { get; set; }
        /// <summary>G80: hata olmayan uyarılar (etkisiz ya da büyük bölümü ölü parametre aralığı).</summary>
        public List<string> Warnings { get; } = new List<string>();
    }

    /// <summary>
    /// Kullanıcının yazdığı efekti dener: ayrıştırır, derler ve ne kadar ağır olduğunu ölçer; önizleme karesi çizer.
    /// UI bilmez (konsoldan da çağrılır). Skia nesneleri her çağrının İÇİNDE kurulur ve bırakılır; hiçbiri çağrıdan dışarı
    /// çıkmadığı için hangi iş parçacığından çağrılırsa çağrılsın güvenlidir.
    /// </summary>
    public static class EffectTrial
    {
        /// <summary>Ağırlık eşikleri: tek efektin 1080p'de kare başına ms'si.</summary>
        private const double LightMaxMs = 40.0;
        private const double MediumMaxMs = 120.0;
        /// <summary>64x64'te bu kadar ms'yi aşan efekt "çok ağır": 1080p'de dakikalar sürer, daha fazla ölçülmez.</summary>
        private const double TooHeavyMs64 = 250.0;
        private const int Warmups = 1;
        private const int Samples = 5;
        private const int PreviewSeed = 1234;

        private static readonly Regex LinePrefix = new Regex(@"^Satır\s+(\d+):\s*(.*)$", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly CultureInfo Turkish = new CultureInfo("tr-TR");

        /// <summary>İstisna fırlatmaz: tüm hatalar sonuçtaki Problems listesindedir.</summary>
        public static EffectTrialResult Check(string sksl)
        {
            var result = new EffectTrialResult();

            // (a) üst bilgi + parametreler
            DescriptorResult parsed = EffectDescriptor.Parse(sksl);
            if (!parsed.Success)
            {
                foreach (string e in parsed.Errors)
                {
                    Match m = LinePrefix.Match(e);
                    if (m.Success) result.Problems.Add(new EffectProblem { Line = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Kind = "header", Message = m.Groups[2].Value });
                    else result.Problems.Add(new EffectProblem { Line = 0, Kind = "header", Message = e });
                }
                return result;
            }
            result.Descriptor = parsed.Descriptor;
            result.PassCount = parsed.Descriptor.IsMultiPass ? parsed.Descriptor.Passes.Count : 1;

            // (b) SkSL derlemesi (hata satırları prelude kaydırması düzeltilmiş, kullanıcının dosyasındaki satırlardır)
            CompileResult compiled = EffectCompiler.Compile(parsed.Descriptor.Sksl);
            if (!compiled.Success)
            {
                foreach (CompileError e in compiled.Errors)
                    result.Problems.Add(new EffectProblem { Line = e.Line, Kind = "compile", Message = e.Message });
                return result;
            }

            // G76: geçiş ve üretici dosyaları efekt gibi (tek "image" girdisiyle) ölçülemez; ölçmeye kalkınca Skia "Variable was not found for name 'image'"
            // diye yığın izi atıyordu. Ayrıştırma ve derleme geçti: bunu söyleyip ağırlık ölçümünü atla.
            if (parsed.Descriptor.IsTransition || parsed.Descriptor.IsGenerator)
            {
                SweepParams(result, compiled.Effect);   // G80
                compiled.Effect.Dispose();
                result.Kind = parsed.Descriptor.IsTransition ? "transition" : "generator";
                result.Note = parsed.Descriptor.IsTransition
                    ? "Bu bir GEÇİŞ dosyası (iki kaynaklı: from/to): ayrıştırma ve derleme geçti. Ağırlık ölçümü yalnız efektler için yapılır; geçişi görmek için "
                        + "iki klip arasına ekleyip 'vfxcli frame' kullanın (geçiş listesi: vfxcli catalog --transitions)."
                    : "Bu bir ÜRETİCİ dosyası (girdisiz, formülle çizilir): ayrıştırma ve derleme geçti. Ağırlık ölçümü yalnız efektler için yapılır; üreticiyi görmek için "
                        + "addGenerator ekleyip 'vfxcli frame' kullanın (üretici listesi: vfxcli catalog --generators).";
                return result;
            }

            // (c) ağırlık
            try
            {
                MeasureWeight(result, compiled.Effect);
                if (result.Weight != "çok ağır") SweepParams(result, compiled.Effect);   // G80 (çok ağır efekt taranmaz: dakikalar sürerdi)
            }
            finally
            {
                compiled.Effect.Dispose();
            }
            return result;
        }

        // ---------------------------------------------------------------- G80: parametre taraması

        private static void SweepParams(EffectTrialResult r, CompiledEffect effect)
        {
            try
            {
                bool timedOut;
                foreach (ParamSweepResult problem in ParamSweeper.FindProblems(r.Descriptor, effect, 1280, 720, TimeSpan.FromSeconds(10), out timedOut))
                    r.Warnings.Add(ShowIf.SweepWarning(problem));
            }
            catch (Exception ex) { r.Warnings.Add("Parametre taraması yapılamadı: " + ex.Message); }   // uyarı üretimi denemeyi düşürmesin
        }

        // ---------------------------------------------------------------- Ağırlık ölçümü

        private static void MeasureWeight(EffectTrialResult r, CompiledEffect effect)
        {
            EffectDescriptor d = r.Descriptor;
            PresetValues values = PresetValues.FromDefaults(d);
            // Zarf sıfır uzunluktaysa efekt hiç etkin olmaz ve ölçüm boşa çıkar: ölçüm kopyasına sönüm ekle
            if (values.Envelope.TotalMs <= 0) values.Envelope.DecayMs = 100;
            double peakSeconds = values.Envelope.AttackMs / 1000.0;   // zarf tepesi: uEnv = 1

            using (var chain = new EffectChain())
            {
                chain.Items.Add(NewInstance(effect, d, values));

                // 64x64: önce hızlı eleme
                r.Ms64 = MedianMs(chain, 64, 64, peakSeconds);
                if (r.Ms64 > TooHeavyMs64)
                {
                    r.Ms128 = 0;
                    // 64x64'ten ham ölçek (alt sınır): 1080p, 64x64'ün ~506 katı piksel
                    r.Estimated1080pMs = r.Ms64 * (1920.0 * 1080.0) / (64.0 * 64.0);
                    r.Estimated480pMs = r.Ms64 * (854.0 * 480.0) / (64.0 * 64.0);
                    r.Weight = "çok ağır";
                    r.WeightText = "Efekt çok ağır: 64x64'lük küçücük karede bile " + FormatMs(r.Ms64) + " ms sürüyor (1080p'de dakikalar alır). "
                        + "Önizleme kapatıldı; döngü sayısını ya da örnekleme sayısını azaltın.";
                    return;
                }

                // 128x128: iki boyuttan eğim al
                r.Ms128 = MedianMs(chain, 128, 128, peakSeconds);
                double pixels64 = 64.0 * 64.0, pixels128 = 128.0 * 128.0;
                // Eğim = piksel başına ek maliyet. Sabit ek yük (çizim kurulumu, kopyalama) iki ölçümde de var; farkı alınca ayıklanır.
                double slope = (r.Ms128 - r.Ms64) / (pixels128 - pixels64);
                if (slope <= 0) slope = r.Ms128 / pixels128;   // ölçüm gürültüsü: sabit yükü yok sayan kaba oran
                r.Estimated1080pMs = r.Ms64 + slope * (1920.0 * 1080.0 - pixels64);
                r.Estimated480pMs = r.Ms64 + slope * (854.0 * 480.0 - pixels64);
            }

            if (r.Estimated1080pMs <= LightMaxMs) r.Weight = "hafif";
            else if (r.Estimated1080pMs <= MediumMaxMs) r.Weight = "orta";
            else r.Weight = "ağır";

            // 10 sn'lik 30 fps klip = 300 kare
            double exportSeconds = r.Estimated1080pMs * 300.0 / 1000.0;
            r.WeightText = "Tahmini 1080p: " + FormatMs(r.Estimated1080pMs) + " ms/kare (480p önizleme ≈ " + FormatMs(r.Estimated480pMs)
                + " ms). 10 sn'lik 30 fps klip ≈ " + exportSeconds.ToString("0", Turkish) + " sn'de dışa aktarılır."
                + (r.PassCount > 1 ? " Çok geçişli efekt (" + r.PassCount + " geçiş): ölçüm bütün geçişleri kapsar." : "");
        }

        private static EffectInstance NewInstance(CompiledEffect effect, EffectDescriptor d, PresetValues values)
        {
            return new EffectInstance
            {
                Effect = effect,
                Descriptor = d,
                Values = values,
                StartSeconds = 0,
                Intensity = 1f,
                Mix = 1f,
                Seed = PreviewSeed
            };
        }

        /// <summary>1 ısınma + 5 ölçüm; medyan ms. Tamponlar çağrı başında bir kez ayrılır (döngüde new byte[] yok).</summary>
        private static double MedianMs(EffectChain chain, int width, int height, double seconds)
        {
            var input = new byte[width * height * 4];
            var output = new byte[input.Length];
            SampleFrame.Fill(input, width, height);

            for (int i = 0; i < Warmups; i++) chain.Render(input, output, width, height, seconds);

            var times = new double[Samples];
            var sw = new Stopwatch();
            for (int i = 0; i < Samples; i++)
            {
                sw.Restart();
                chain.Render(input, output, width, height, seconds);
                sw.Stop();
                times[i] = sw.Elapsed.TotalMilliseconds;
            }
            Array.Sort(times);
            return times[Samples / 2];
        }

        private static string FormatMs(double ms)
        {
            // 10 ms ve üstü tam sayı, altı tek ondalık (virgüllü): "85", "4,5"
            return ms >= 10 ? ms.ToString("0", Turkish) : ms.ToString("0.0", Turkish);
        }

        // ---------------------------------------------------------------- Önizleme

        /// <summary>
        /// Efektin tek karesini örnek kare (SampleFrame) üzerinde çizer. presetValues = {"params":{...},"envelope":{...}} (null → varsayılanlar).
        /// Efekt 0 ms'de başlar; atMs anındaki kare çizilir. Belirlenimli (tohum sabit). Hata → false + Türkçe, satır numaralı error; istisna yok.
        /// </summary>
        public static bool RenderPreview(EffectDescriptor d, JObject presetValues, long atMs, byte[] bgraOut, int width, int height, out string error)
        {
            error = null;
            if (d == null) { error = "Efekt tanımı yok."; return false; }
            if (bgraOut == null || width <= 0 || height <= 0 || bgraOut.Length < (long)width * height * 4)
            {
                error = "Çıktı tamponu en az " + width + "x" + height + "x4 bayt olmalı.";
                return false;
            }

            PresetParseResult parsed = PresetValues.TryParse(presetValues != null ? presetValues.ToString() : null, d);
            if (!parsed.Success)
            {
                error = "Parametreler geçersiz: " + string.Join("; ", parsed.Errors);
                return false;
            }

            CompileResult compiled = EffectCompiler.Compile(d.Sksl);
            if (!compiled.Success)
            {
                var lines = new List<string>();
                foreach (CompileError e in compiled.Errors) lines.Add(e.ToString());
                error = "Efekt derlenemedi: " + string.Join("; ", lines);
                return false;
            }

            try
            {
                var input = new byte[width * height * 4];
                SampleFrame.Fill(input, width, height);
                using (var chain = new EffectChain())
                {
                    chain.Items.Add(NewInstance(compiled.Effect, d, parsed.Values));
                    chain.Render(input, bgraOut, width, height, atMs / 1000.0);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "Önizleme çizilemedi: " + ex.Message;
                return false;
            }
            finally
            {
                compiled.Effect.Dispose();
            }
        }
    }
}
