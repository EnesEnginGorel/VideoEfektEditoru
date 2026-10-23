using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using MyProject.Effects;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// MyProject.Effects için konsol testi. Argümansız çalışır, her kontrol için GEÇTİ/KALDI yazar,
    /// sonda "TÜM KONTROLLER GEÇTİ" (çıkış kodu 0) ya da kalanları listeler (çıkış kodu 1).
    /// İsteğe bağlı ilk argüman: test görüntüsü olarak kullanılacak bir PNG yolu.
    /// </summary>
    internal static class Program
    {
        private static string _work;
        private static int _passed;
        private static readonly List<string> Failed = new List<string>();
        private static string _customImage;
        private static bool _updateGolden;

        private const int W = 854, H = 480;

        private static int Main(string[] args)
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            try { Console.OutputEncoding = new UTF8Encoding(false); }
            catch (IOException) { }

            _updateGolden = args.Length > 0 && args[0] == "--update-golden";
            _customImage = args.Length > 0 && !_updateGolden ? args[0] : null;
            _work = Path.Combine(Path.GetTempPath(), "EffectsSandbox");
            if (Directory.Exists(_work)) Directory.Delete(_work, true);
            Directory.CreateDirectory(_work);
            Console.WriteLine("Çalışma klasörü: " + _work);

            var total = Stopwatch.StartNew();
            Step("1. Yerleşik efektler: derleme, uniform listesi, parametreler", Step1BuiltIns);
            Step("2. Ayrıştırıcı ve preset testleri", Step2Parser);
            Step("3. Zarf tablosu", Step3Envelope);
            Step("4. Hata satırı düzeltme", Step4Lines);
            Step("5. \"Darbe\" zinciri: 16 kare + kontak sayfası", Step5Chain);
            Step("6. Mix", Step6Mix);
            Step("7. Belirlenimlilik (SHA-256)", Step7Determinism);
            Step("8. Çözünürlükten bağımsızlık (480p ↔ 1080p)", Step8Resolution);
            Step("9. Dayanıklılık: 300 kare + dispose güvenliği", Step9Endurance);
            Step("10. Hız", Step10Speed);
            Step("11. Altın kareler (16 yerleşik efekt, 320x180, seed 1234, tepe anı, kare 10)", Step11Golden);
            Step("12. Ek kontroller: uIntensity=0, görünürlük, belirlenimlilik, parametre listesi", Step12Extras);
            Step("13. Kontak sayfası (16 efektin tepe karesi)", Step13Sheet);
            Step("14. 1080p hız (efekt başına ms/kare)", Step14Speed1080);
            total.Stop();

            Console.WriteLine();
            Console.WriteLine("Geçen: " + _passed + ", kalan: " + Failed.Count + " (" + total.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " sn)");
            if (Failed.Count == 0)
            {
                Console.WriteLine("TÜM KONTROLLER GEÇTİ");
                return 0;
            }
            Console.WriteLine("KALANLAR:");
            foreach (string f in Failed) Console.WriteLine("  - " + f);
            return 1;
        }

        // ---------- Yardımcılar ----------

        private static void Step(string title, Action body)
        {
            Console.WriteLine();
            Console.WriteLine("== " + title + " ==");
            try { body(); }
            catch (Exception ex) { Check(title + " (beklenmeyen istisna)", false, ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace); }
        }

        private static void Check(string name, bool ok, string detail = null)
        {
            if (ok) _passed++; else Failed.Add(name);
            Console.WriteLine((ok ? "  GEÇTİ  " : "  KALDI  ") + name + (string.IsNullOrEmpty(detail) ? "" : "  [" + detail + "]"));
        }

        private static string F(double v, string fmt = "0.####") { return v.ToString(fmt, CultureInfo.InvariantCulture); }

        private static string Resource(string code)
        {
            return BuiltInEffects.LoadAll().First(e => e.Code == code).Sksl;
        }

        private static EffectDescriptor Descriptor(string code)
        {
            return BuiltInEffects.LoadAll().First(e => e.Code == code).Descriptor;
        }

        private static CompiledEffect CompileOrThrow(string code)
        {
            var r = EffectCompiler.Compile(Resource(code));
            if (!r.Success) throw new InvalidOperationException(code + " derlenemedi: " + r.RawError);
            return r.Effect;
        }

        private static EffectInstance Instance(CompiledEffect fx, string code, double start, int seed, string presetJson = null, float intensity = 1f, float mix = 1f)
        {
            var d = Descriptor(code);
            return new EffectInstance
            {
                Effect = fx,
                Descriptor = d,
                Values = presetJson == null ? PresetValues.FromDefaults(d) : PresetValues.Parse(presetJson, d),
                StartSeconds = start,
                Seed = seed,
                Intensity = intensity,
                Mix = mix
            };
        }

        // Test görüntüsü: koyu lacivert→mor gradyan, yarı saydam dama, turuncu daire, "MathFX" yazısı. Öğeler W/854 ile ölçeklenir.
        private static SKBitmap DrawTestImage(int w, int h)
        {
            if (_customImage != null && File.Exists(_customImage))
            {
                using (var src = SKBitmap.Decode(_customImage))
                {
                    var fit = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
                    using (var c = new SKCanvas(fit))
                    using (var img = SKImage.FromBitmap(src))
                        c.DrawImage(img, new SKRect(0, 0, src.Width, src.Height), new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell), null);
                    return fit;
                }
            }

            float k = w / 854f;
            var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(bmp))
            {
                using (var p = new SKPaint())
                {
                    p.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h),
                        new[] { new SKColor(10, 14, 60), new SKColor(110, 40, 140) }, null, SKShaderTileMode.Clamp);
                    canvas.DrawRect(0, 0, w, h, p);
                }
                using (var p = new SKPaint { Color = new SKColor(220, 220, 220, 70) })
                {
                    float cell = 40f * k;
                    for (int j = 0; j * cell < h; j++)
                        for (int i = 0; i * cell < w; i++)
                            if ((i + j) % 2 == 0) canvas.DrawRect(i * cell, j * cell, cell, cell, p);
                }
                using (var p = new SKPaint { Color = new SKColor(0xFF, 0xA5, 0x00), IsAntialias = true })
                    canvas.DrawCircle(w / 2f, h / 2f, 90f * k, p);
                using (var font = new SKFont(SKTypeface.Default, 36f * k))
                using (var p = new SKPaint { Color = SKColors.White, IsAntialias = true })
                    canvas.DrawText("MathFX", 20f * k, 56f * k, font, p);
            }
            return bmp;
        }

        private static byte[] ToBytes(SKBitmap bmp)
        {
            var bytes = new byte[bmp.Width * bmp.Height * 4];
            IntPtr px = bmp.GetPixels();
            int row = bmp.Width * 4;
            for (int y = 0; y < bmp.Height; y++) Marshal.Copy(px + y * bmp.RowBytes, bytes, y * row, row);
            return bytes;
        }

        private static SKBitmap Downscale(SKBitmap src, int w, int h)
        {
            var dst = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var c = new SKCanvas(dst))
            using (var img = SKImage.FromBitmap(src))
                c.DrawImage(img, new SKRect(0, 0, src.Width, src.Height), new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell), null);
            return dst;
        }

        private static SKBitmap NewBitmap(int w, int h)
        {
            return new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        }

        private static double MeanAbsDiffRgb(byte[] a, byte[] b)
        {
            long sum = 0; long n = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if ((i & 3) == 3) continue;   // alfa kanalı hariç
                sum += Math.Abs(a[i] - b[i]); n++;
            }
            return (double)sum / n;
        }

        private static void SavePng(SKBitmap bmp, string path)
        {
            using (var img = SKImage.FromBitmap(bmp))
            using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
            using (var fs = File.Create(path))
                data.SaveTo(fs);
        }

        private static string Sha(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        private const string HeaderOk =
            "/*{ \"schemaVersion\": 1, \"code\": \"deneme\", \"name\": \"Deneme\", \"category\": \"Genel\", \"description\": \"Test.\", \"blend\": \"normal\"," +
            " \"envelope\": { \"attackMs\": 40, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" } }*/\n";

        // ---------- 1 ----------

        private static void Step1BuiltIns()
        {
            Console.WriteLine("  Prelude: " + EffectCompiler.PreludeLineCount + " satır, '\\n' ile bitiyor: " + EffectCompiler.Prelude.EndsWith("\n"));
            Check("Prelude satır sayısı dosyadan hesaplandı (31)", EffectCompiler.PreludeLineCount == 31, "satır=" + EffectCompiler.PreludeLineCount);

            var all = BuiltInEffects.LoadAll();
            Check("16 yerleşik efekt yüklendi (_prelude hariç)", all.Count == 16, string.Join(", ", all.Select(e => e.Code)));

            // G25: kategori listesi tek kaynak (EffectCategories)
            Check("EffectCategories.All sırası: Darbe, Renk, Bozulma, Doku, Çerçeve, Işık, Genel",
                string.Join(",", EffectCategories.All) == "Darbe,Renk,Bozulma,Doku,Çerçeve,Işık,Genel", string.Join(",", EffectCategories.All));
            Check("16 yerleşik efektin hepsinin kategorisi listede (IsKnown)", all.All(e => EffectCategories.IsKnown(e.Descriptor.Meta.Category)),
                string.Join(", ", all.Where(e => !EffectCategories.IsKnown(e.Descriptor.Meta.Category)).Select(e => e.Code + "=" + e.Descriptor.Meta.Category)));
            Check("Normalize(\"darbe\") = Darbe", EffectCategories.Normalize("darbe") == "Darbe");
            Check("Normalize(\"IŞIK\") = Işık (büyük harf + Türkçe)", EffectCategories.Normalize("IŞIK") == "Işık", EffectCategories.Normalize("IŞIK"));
            Check("Normalize(\"isik\") = Işık, Normalize(\"CERCEVE\") = Çerçeve (ASCII yazım)", EffectCategories.Normalize("isik") == "Işık" && EffectCategories.Normalize("CERCEVE") == "Çerçeve");
            Check("Normalize(\"xyz\") = Genel; null / boş / boşluk da Genel", EffectCategories.Normalize("xyz") == "Genel" && EffectCategories.Normalize(null) == "Genel"
                && EffectCategories.Normalize("") == "Genel" && EffectCategories.Normalize("  ") == "Genel");
            Check("IsKnown: xyz değil, Genel evet, null değil", !EffectCategories.IsKnown("xyz") && EffectCategories.IsKnown("Genel") && !EffectCategories.IsKnown(null));
            foreach (var e in all)
            {
                var r = EffectCompiler.Compile(e.Sksl);
                Check(e.Code + ": derlendi", r.Success, r.Success ? null : r.RawError);
                if (r.Success)
                {
                    Console.WriteLine("    uniform'lar: " + string.Join(", ", r.Effect.UniformNames));
                    r.Effect.Dispose();
                }
                foreach (var p in e.Descriptor.Params)
                {
                    Console.WriteLine("    param " + p.Name + ": " + p.Type + " [" + F(p.Min) + ".." + F(p.Max) + "] default=" +
                                      (p.Type == "color" ? p.DefaultColor : F(p.Default)) + " unit=" + (p.Unit ?? "-") + " label=\"" + p.Label + "\"");
                }
            }

            var shake = Descriptor("shake");
            Check("shake: 2 float, amplitude unit=px", shake.Params.Count == 2 && shake.Params.All(p => p.Type == "float") &&
                  shake.Params.First(p => p.Name == "amplitude").Unit == "px" && shake.Params.First(p => p.Name == "frequency").Unit == null);
            Check("shake: amplitude 0..80 default 12; frequency 1..40 default 14",
                  shake.Params[0].Min == 0 && shake.Params[0].Max == 80 && shake.Params[0].Default == 12 &&
                  shake.Params[1].Min == 1 && shake.Params[1].Max == 40 && shake.Params[1].Default == 14);

            var flash = Descriptor("flash");
            var fc = flash.Params.FirstOrDefault(p => p.Type == "color");
            Check("flash: 1 float + 1 color (#FFF2C0)", flash.Params.Count == 2 && flash.Params.Count(p => p.Type == "float") == 1 && fc != null && fc.DefaultColor == "#FFF2C0" && fc.Name == "color");

            var rgb = Descriptor("rgbsplit");
            Check("rgbsplit: 2 float, shift unit=px", rgb.Params.Count == 2 && rgb.Params.All(p => p.Type == "float") && rgb.Params.First(p => p.Name == "shift").Unit == "px");

            Check("Meta: shake zarfı 40/0/300 exp", shake.Meta.Envelope.AttackMs == 40 && shake.Meta.Envelope.HoldMs == 0 && shake.Meta.Envelope.DecayMs == 300 && shake.Meta.Envelope.Curve == "exp");

            // ToJson: katalog dökümü geçerli JSON ve beklenen alanlar
            var j = JObject.Parse(shake.ToJson());
            Check("ToJson: code=shake, 2 parametre, kod metni yok",
                  (string)j["code"] == "shake" && ((JArray)j["params"]).Count == 2 && !shake.ToJson().Contains("half4 main"));
            Console.WriteLine("    shake.ToJson():" + Environment.NewLine + "      " + shake.ToJson().Replace("\n", "\n      "));
        }

        // ---------- 2 ----------

        private static void Step2Parser()
        {
            // (a) @min/@max'sız float → 0..1
            var a = EffectDescriptor.Parse(HeaderOk + "uniform float foo;\nuniform float bar; // @label \"Çubuk\"\nhalf4 main(float2 p) { return half4(0); }\n");
            Check("(a) @min/@max'sız float → 0..1, default=0", a.Success && a.Descriptor.Params.Count == 2 && a.Descriptor.Params[0].Min == 0 && a.Descriptor.Params[0].Max == 1 && a.Descriptor.Params[0].Default == 0,
                  a.Success ? null : string.Join(" | ", a.Errors));
            Check("(a) @label \"Çubuk\" okundu (Türkçe karakter)", a.Success && a.Descriptor.Params[1].Label == "Çubuk");

            // (b) float2 → tip hatası
            var b = EffectDescriptor.Parse(HeaderOk + "uniform float2 pos; // @label \"Konum\"\n");
            Check("(b) float2 → tip hatası", !b.Success && b.Errors.Any(e => e.Contains("'pos'") && e.Contains("float2") && e.Contains("henüz desteklenmiyor")), string.Join(" | ", b.Errors));
            Check("(b) hata satır numarası içeriyor (Satır 2)", b.Errors.Any(e => e.StartsWith("Satır 2:")));

            // (c) @default 0,5 → hata (sessizce 0 olmamalı)
            var c = EffectDescriptor.Parse(HeaderOk + "uniform float k; // @min 0 @max 1 @default 0,5\n");
            Check("(c) \"@default 0,5\" → hata", !c.Success && c.Errors.Any(e => e.Contains("0,5") && e.Contains("NOKTA")), string.Join(" | ", c.Errors));

            // (d) üst bilgisiz dosya
            var d = EffectDescriptor.Parse("uniform float k;\nhalf4 main(float2 p) { return half4(0); }\n");
            Check("(d) üst bilgisiz → anlaşılır hata", !d.Success && d.Errors.Count == 1 && d.Errors[0].Contains("üst bilgisiyle başlamalı"), string.Join(" | ", d.Errors));

            // (e) code "Shake!"
            var eCode = EffectDescriptor.Parse(HeaderOk.Replace("\"deneme\"", "\"Shake!\"") + "uniform float k;\n");
            Check("(e) code \"Shake!\" → code hatası", !eCode.Success && eCode.Errors.Any(x => x.Contains("'code'") && x.Contains("Shake!")), string.Join(" | ", eCode.Errors));

            // (f) PresetValues: bilinmeyen parametre → öneri
            var shake = Descriptor("shake");
            var pv = PresetValues.Parse("{\"params\":{\"amplitud\":20}}", shake);
            Check("(f) 'amplitud' → Warnings'te 'amplitude' önerisi", pv.Warnings.Any(w => w.Contains("amplitud") && w.Contains("amplitude") && w.Contains("bunu mu demek istediniz")), string.Join(" | ", pv.Warnings));
            Check("(f) bilinmeyen parametre sessizce değer atamadı (amplitude default 12)", pv.Floats["amplitude"] == 12f);

            // Ek preset kuralları
            var pv2 = PresetValues.Parse("{\"params\":{\"amplitude\":500,\"frequency\":-3},\"envelope\":{\"decayMs\":500}}", shake);
            Check("Preset: değerler min..max'a sıkıştırılır (80 ve 1)", pv2.Floats["amplitude"] == 80f && pv2.Floats["frequency"] == 1f, pv2.Floats["amplitude"] + "," + pv2.Floats["frequency"]);
            Check("Preset: zarf eksik alanları efektin üst bilgisinden (40/0/500/exp)", pv2.Envelope.AttackMs == 40 && pv2.Envelope.DecayMs == 500 && pv2.Envelope.Curve == "exp");
            Check("Preset: üst bilgi nesnesi ortak değil (Clone)", !ReferenceEquals(pv2.Envelope, shake.Meta.Envelope) && shake.Meta.Envelope.DecayMs == 300);

            var flash = Descriptor("flash");
            var pv3 = PresetValues.Parse("{\"params\":{\"color\":\"#FFE0A0\"}}", flash);
            Check("Preset: renk okundu, strength default 0.85", pv3.Colors["color"] == "#FFE0A0" && Math.Abs(pv3.Floats["strength"] - 0.85f) < 1e-6);
            var pv4 = PresetValues.Parse("{\"params\":{\"color\":\"kırmızı\"}}", flash);
            Check("Preset: geçersiz renk → default + uyarı", pv4.Colors["color"] == "#FFF2C0" && pv4.Warnings.Count == 1, string.Join(" | ", pv4.Warnings));

            var anim = PresetValues.TryParse("{\"params\":{\"amplitude\":{\"keys\":[[0,1],[500,20]]}}}", shake);
            Check("Preset: animasyonlu değer → anlaşılır hata", !anim.Success && anim.Errors.Any(x => x.Contains("animasyonlu değer henüz desteklenmiyor")), string.Join(" | ", anim.Errors));
            bool threw = false;
            try { PresetValues.Parse("{\"params\":{\"amplitude\":{\"keys\":[]}}}", shake); } catch (EffectFormatException) { threw = true; }
            Check("Preset.Parse hata varsa EffectFormatException fırlatır", threw);

            var v2 = PresetValues.TryParse("{\"schemaVersion\":2}", shake);
            Check("Preset: schemaVersion 2 → desteklenmeyen sürüm", !v2.Success && v2.Errors.Any(x => x.Contains("desteklenmeyen sürüm")));
            var v1 = PresetValues.Parse("{\"params\":{}}", shake);
            Check("Preset: schemaVersion yoksa 1 sayılır", v1.Warnings.Count == 0);

            // Gidiş-dönüş
            var round = PresetValues.Parse(pv3.ToJson(), flash);
            Check("Preset: ToJson → Parse gidiş-dönüş eşit", round.Colors["color"] == "#FFE0A0" && Math.Abs(round.Floats["strength"] - 0.85f) < 1e-6 && round.Envelope.TotalMs == pv3.Envelope.TotalMs);

            // Dosya başlık sürümü
            var s2 = EffectDescriptor.Parse(HeaderOk.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2") + "uniform float k;\n");
            Check("Efekt: schemaVersion 2 → desteklenmeyen sürüm", !s2.Success && s2.Errors.Any(x => x.Contains("desteklenmeyen sürüm")));
            var bl = EffectDescriptor.Parse(HeaderOk.Replace("\"normal\"", "\"add\"") + "uniform float k;\n");
            Check("Efekt: blend \"add\" (henüz yok) → hata", !bl.Success && bl.Errors.Any(x => x.Contains("blend")));
            var typo = EffectDescriptor.Parse(HeaderOk + "uniform float k; // @mn 0 @max 5\n");
            Check("Efekt: @mn yazım hatası → '@min' önerisi", !typo.Success && typo.Errors.Any(x => x.Contains("@mn") && x.Contains("@min")), string.Join(" | ", typo.Errors));
            var bom = EffectDescriptor.Parse("﻿" + HeaderOk + "uniform float k;\n");
            Check("Efekt: UTF-8 BOM'lu dosya okunur", bom.Success);
            var std = EffectDescriptor.Parse(HeaderOk + "uniform shader image;\nuniform float uTime;\nuniform float2 uResolution;\nuniform float k; // @max 3\n");
            Check("Efekt: u+Büyük standart uniform'lar ve shader parametre sayılmaz", std.Success && std.Descriptor.Params.Count == 1 && std.Descriptor.Params[0].Max == 3);
        }

        // ---------- 3 ----------

        private static void Step3Envelope()
        {
            var env = new EnvelopeSpec { AttackMs = 40, HoldMs = 0, DecayMs = 300, Curve = "exp" };
            double[] ts = { 0, 20, 40, 190, 339, 340 };
            double[] expect = { 0, 0.75, 1, 0.0909, 0.0, 0 };
            for (int i = 0; i < ts.Length; i++)
            {
                double v = env.Evaluate(ts[i]);
                bool ok = ts[i] == 339 ? (v >= 0 && v < 0.002) : Math.Abs(v - expect[i]) < 0.001;
                Check("exp 40/0/300  t=" + ts[i] + " ms → " + F(v, "0.00000") + (ts[i] == 339 ? " (<0.002)" : " (beklenen " + F(expect[i]) + ")"), ok);
            }
            Check("t<0 → 0", env.Evaluate(-5) == 0);

            var lin = new EnvelopeSpec { AttackMs = 0, HoldMs = 0, DecayMs = 100, Curve = "linear" };
            var smo = new EnvelopeSpec { AttackMs = 0, HoldMs = 0, DecayMs = 100, Curve = "smooth" };
            var bou = new EnvelopeSpec { AttackMs = 0, HoldMs = 0, DecayMs = 300, Curve = "bounce" };
            Check("linear x=0.5 → 0.5", Math.Abs(lin.Evaluate(50) - 0.5) < 0.001, F(lin.Evaluate(50)));
            Check("smooth x=0.5 → 0.5", Math.Abs(smo.Evaluate(50) - 0.5) < 0.001, F(smo.Evaluate(50)));
            Check("bounce x=1/3 → 0.2075 (±0.001)", Math.Abs(bou.Evaluate(100) - 0.2075) < 0.001, F(bou.Evaluate(100)));
            Check("bounce x=0.5 → 0 (±0.001)", Math.Abs(bou.Evaluate(150)) < 0.001, F(bou.Evaluate(150)));

            var hold = new EnvelopeSpec { AttackMs = 40, HoldMs = 60, DecayMs = 350, Curve = "smooth" };
            Check("hold aralığında 1 (t=70 ms)", hold.Evaluate(70) == 1.0);
            Check("TotalMs = A+H+D", hold.TotalMs == 450);
            var unk = new EnvelopeSpec { AttackMs = 0, HoldMs = 0, DecayMs = 300, Curve = "nonsense" };
            Check("Bilinmeyen curve → exp gibi", Math.Abs(unk.Evaluate(150) - 0.0909) < 0.001);
            var cl = hold.Clone(); cl.DecayMs = 1;
            Check("Clone bağımsız kopya", hold.DecayMs == 350);
        }

        // ---------- 4 ----------

        private static void Step4Lines()
        {
            var r = EffectCompiler.Compile("uniform shader image;\nhalf4 main(float2 p) {\n  return undefinedVar;\n}\n");
            Console.WriteLine("    Ham Skia hatası: " + r.RawError.Trim().Replace("\n", " ⏎ "));
            Check("(a) küçük dosya: Success=false, Errors içinde Line == 3", !r.Success && r.Errors.Any(e => e.Line == 3), string.Join(" | ", r.Errors.Select(e => e.ToString())));

            string[] lines = Resource("shake").Replace("\r\n", "\n").Split('\n');
            Console.WriteLine("    shake.sksl 21. satır (özgün): " + lines[20].Trim());
            Check("shake.sksl 21. satırı main'in ilk satırı", lines[20].Contains("float a = amplitude"), lines[20]);
            lines[20] = "    float a = undefinedVar;";
            var r2 = EffectCompiler.Compile(string.Join("\n", lines));
            Check("(b) shake.sksl 21. satır bozuk → Errors içinde Line == 21", !r2.Success && r2.Errors.Any(e => e.Line == 21), string.Join(" | ", r2.Errors.Select(e => e.ToString())));

            // Üst bilgisi kodda kalmalı: aynı hata, satırlar kaymıyor. Ek: prelude sonu "\n" garantisi.
            var r3 = EffectCompiler.Compile("// yorum\nuniform shader image;\nhalf4 main(float2 p) { return image.eval(p); }\n");
            Check("Geçerli kod derlenir", r3.Success, r3.RawError);
            if (r3.Success) r3.Effect.Dispose();

            var r4 = EffectCompiler.Compile("/*{ \"a\": 1 }*/\nuniform shader image;\nhalf4 main(float2 p) { return image.eval(p) + 1; }\nint z = ;\n");
            Check("Birden çok hata satırı → hepsi listelenir, Line > 0", !r4.Success && r4.Errors.Count >= 1 && r4.Errors.All(e => e.Line > 0), string.Join(" | ", r4.Errors.Select(e => e.ToString())));
        }

        // ---------- 5 ----------

        private static List<EffectInstance> BuildDarbe(CompiledEffect shake, CompiledEffect flash, CompiledEffect rgb)
        {
            return new List<EffectInstance>
            {
                Instance(shake, "shake", 0.10, 1),
                Instance(flash, "flash", 0.10, 2, "{\"params\":{\"color\":\"#FFE0A0\"}}"),
                Instance(rgb, "rgbsplit", 0.10, 3),
                Instance(shake, "shake", 0.35, 7, "{\"params\":{\"amplitude\":20},\"envelope\":{\"curve\":\"bounce\"}}", 0.6f)
            };
        }

        private static void Step5Chain()
        {
            string dir = Path.Combine(_work, "darbe");
            Directory.CreateDirectory(dir);
            using (var shake = CompileOrThrow("shake"))
            using (var flash = CompileOrThrow("flash"))
            using (var rgb = CompileOrThrow("rgbsplit"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var src = DrawTestImage(W, H))
            using (var dst = NewBitmap(W, H))
            {
                chain.Items.AddRange(BuildDarbe(shake, flash, rgb));
                SavePng(src, Path.Combine(_work, "source.png"));

                const int cols = 4, rows = 4;
                int cw = W / 4, ch = H / 4;
                using (var sheet = NewBitmap(cw * cols, ch * rows))
                using (var sc = new SKCanvas(sheet))
                using (var font = new SKFont(SKTypeface.Default, 13))
                using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
                using (var black = new SKPaint { Color = SKColors.Black, IsAntialias = true })
                {
                    var diffs = new List<double>();
                    byte[] srcBytes = ToBytes(src);
                    for (int i = 0; i < 16; i++)
                    {
                        double t = i * 0.05;
                        chain.Render(src, dst, t);
                        SavePng(dst, Path.Combine(dir, "frame_" + i.ToString("00", CultureInfo.InvariantCulture) + ".png"));
                        diffs.Add(MeanAbsDiffRgb(srcBytes, ToBytes(dst)));

                        using (var img = SKImage.FromBitmap(dst))
                        {
                            var cell = new SKRect((i % cols) * cw, (i / cols) * ch, (i % cols) * cw + cw, (i / cols) * ch + ch);
                            sc.DrawImage(img, new SKRect(0, 0, W, H), cell, new SKSamplingOptions(SKCubicResampler.Mitchell), null);
                            string label = "t=" + t.ToString("0.00", CultureInfo.InvariantCulture);
                            sc.DrawText(label, cell.Left + 5, cell.Bottom - 5, font, black);       // gölge
                            sc.DrawText(label, cell.Left + 4, cell.Bottom - 6, font, white);
                        }
                    }
                    SavePng(sheet, Path.Combine(_work, "sheet.png"));
                    Console.WriteLine("    Kaynağa göre ort. mutlak fark (kare başına): " + string.Join(" ", diffs.Select(d => F(d, "0.0"))));
                    Check("t=0.00 ve 0.05: efekt yok (çıktı = girdi)", diffs[0] == 0 && diffs[1] == 0, F(diffs[0]) + ", " + F(diffs[1]));
                    Check("t=0.15 civarı en güçlü (fark t=0.10'dan ve 0.40'tan büyük)", diffs[3] > diffs[2] && diffs[3] > diffs[8], F(diffs[3], "0.0") + " vs " + F(diffs[8], "0.0"));
                    Check("t=0.40 civarı ikinci, daha hafif sarsıntı (0 < fark < t=0.15)", diffs[8] > 0 && diffs[8] < diffs[3], F(diffs[8], "0.0"));
                    Check("t=0.75: tamamen sakin (çıktı = girdi)", diffs[15] == 0, F(diffs[15]));
                    Check("16 kare + sheet.png yazıldı", File.Exists(Path.Combine(_work, "sheet.png")) && Directory.GetFiles(dir, "frame_*.png").Length == 16);
                }
                Console.WriteLine("    sheet.png: " + Path.Combine(_work, "sheet.png"));
            }
        }

        // ---------- 6 ----------

        private static void Step6Mix()
        {
            using (var flash = CompileOrThrow("flash"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var src = DrawTestImage(W, H))
            using (var dst = NewBitmap(W, H))
            {
                var inst = Instance(flash, "flash", 0.10, 1);
                chain.Items.Add(inst);
                byte[] input = ToBytes(src);

                inst.Mix = 0f;
                chain.Render(src, dst, 0.12);
                Check("Mix=0 → çıktı girdiyle bayt bayt aynı", Sha(ToBytes(dst)) == Sha(input));

                inst.Mix = 1f;
                chain.Render(src, dst, 0.12);
                byte[] full = ToBytes(dst);
                double dFull = MeanAbsDiffRgb(input, full);
                Check("Mix=1 → çıktı girdiden farklı", Sha(full) != Sha(input), "ort. fark " + F(dFull, "0.0"));

                inst.Mix = 0.5f;
                chain.Render(src, dst, 0.12);
                double dHalf = MeanAbsDiffRgb(input, ToBytes(dst));
                Check("Mix=0.5 → fark Mix=1'in yaklaşık yarısı", dHalf > 0 && Math.Abs(dHalf - dFull / 2) < dFull * 0.1, F(dHalf, "0.0") + " ≈ " + F(dFull / 2, "0.0"));
            }
        }

        // ---------- 7 ----------

        private static string[] RenderDarbeHashes()
        {
            var hashes = new string[16];
            using (var shake = CompileOrThrow("shake"))
            using (var flash = CompileOrThrow("flash"))
            using (var rgb = CompileOrThrow("rgbsplit"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var src = DrawTestImage(W, H))
            {
                chain.Items.AddRange(BuildDarbe(shake, flash, rgb));
                byte[] input = ToBytes(src);
                byte[] output = new byte[input.Length];
                for (int i = 0; i < 16; i++)
                {
                    chain.Render(input, output, W, H, i * 0.05);
                    hashes[i] = Sha(output);
                }
            }
            return hashes;
        }

        private static void Step7Determinism()
        {
            string[] a = RenderDarbeHashes();
            string[] b = RenderDarbeHashes();
            Check("İki ayrı zincir, 16 kare → SHA-256 özetleri aynı", a.SequenceEqual(b), "ilk özet " + a[3].Substring(0, 12) + "… / " + b[3].Substring(0, 12) + "…");
            Check("Farklı zamanlar farklı çıktı verir (özetler tek değil)", a.Distinct().Count() > 4, a.Distinct().Count() + " farklı özet");
        }

        // ---------- 8 ----------

        private static void Step8Resolution()
        {
            using (var shake = CompileOrThrow("shake"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var big = DrawTestImage(1920, 1080))
            using (var small = Downscale(big, W, H))
            using (var outBig = NewBitmap(1920, 1080))
            using (var outSmall = NewBitmap(W, H))
            {
                chain.Items.Add(Instance(shake, "shake", 0, 1));   // amplitude 12 (1080p pikseli)
                foreach (double t in new[] { 0.03, 0.05, 0.08 })
                {
                    chain.Render(small, outSmall, t);
                    chain.Render(big, outBig, t);
                    using (var reduced = Downscale(outBig, W, H))
                    {
                        double d = MeanAbsDiffRgb(ToBytes(outSmall), ToBytes(reduced));
                        Check("t=" + F(t, "0.00") + " sn: 480p sonucu ≈ 1080p sonucunun küçültülmüşü, fark " + F(d, "0.00") + " < 2.0", d < 2.0);
                    }
                }
                // Karşılaştırma için: ölçeksiz olsaydı ne olurdu (bilgi amaçlı, kontrol değil)
                var inst = (EffectInstance)chain.Items[0];
                Console.WriteLine("    (ölçeksiz amplitude kaynak: 12 px 1080p'de, " + F(12 * 480 / 1080.0, "0.00") + " px 480p'de)");
            }
        }

        // ---------- 9 ----------

        private static long PrivateMb()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            return Process.GetCurrentProcess().PrivateMemorySize64 / (1024 * 1024);
        }

        private static void Step9Endurance()
        {
            using (var shake = CompileOrThrow("shake"))
            using (var flash = CompileOrThrow("flash"))
            using (var rgb = CompileOrThrow("rgbsplit"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var src = DrawTestImage(W, H))
            using (var dst = NewBitmap(W, H))
            {
                chain.Items.Add(Instance(shake, "shake", 0.0, 1));
                chain.Items.Add(Instance(flash, "flash", 0.0, 2));
                chain.Items.Add(Instance(rgb, "rgbsplit", 0.0, 3));
                long m100 = 0, m300 = 0;
                for (int i = 1; i <= 300; i++)
                {
                    chain.Render(src, dst, (i % 12) * 0.03);   // hep aktif aralıkta kal
                    if (i == 100) m100 = PrivateMb();
                    if (i == 300) m300 = PrivateMb();
                }
                Check("300 kare, aynı CompiledEffect'lerle, çökme yok", true);
                Check("Bellek 100. ve 300. karede ±50 MB içinde", Math.Abs(m300 - m100) <= 50, m100 + " MB → " + m300 + " MB");
            }

            // Dispose güvenliği: çok sayıda derle-kullan-dispose; sonra başka bir efekt sorunsuz çalışmalı
            using (var src = DrawTestImage(W, H))
            using (var dst = NewBitmap(W, H))
            {
                for (int i = 0; i < 40; i++)
                {
                    var fx = CompileOrThrow("flash");
                    using (var chain = new EffectChain { Fps = 30 })
                    {
                        chain.Items.Add(Instance(fx, "flash", 0, 1));
                        chain.Render(src, dst, 0.05);
                    }
                    fx.Dispose();
                    fx.Dispose();   // ikinci dispose zararsız olmalı
                }
                using (var other = CompileOrThrow("shake"))
                using (var chain = new EffectChain { Fps = 30 })
                {
                    chain.Items.Add(Instance(other, "shake", 0, 1));
                    chain.Render(src, dst, 0.05);
                }
                Check("40 derle/çiz/dispose döngüsü + çift dispose + sonraki efekt: çökme yok", true);
            }

            // uEnv = 0 iken efekt görüntüyü değiştirmemeli (başlangıç anı)
            using (var shake = CompileOrThrow("shake"))
            using (var rgb = CompileOrThrow("rgbsplit"))
            using (var flash = CompileOrThrow("flash"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var src = DrawTestImage(W, H))
            using (var dst = NewBitmap(W, H))
            {
                chain.Items.Add(Instance(shake, "shake", 0.5, 1));
                chain.Items.Add(Instance(rgb, "rgbsplit", 0.5, 1));
                chain.Items.Add(Instance(flash, "flash", 0.5, 1));
                chain.Render(src, dst, 0.5);   // t = başlangıç → zarf 0
                Check("Efekt başladığı an (uEnv=0) çıktı = girdi", Sha(ToBytes(dst)) == Sha(ToBytes(src)));
            }
        }

        // ---------- 10 ----------

        private static void Step10Speed()
        {
            using (var shake = CompileOrThrow("shake"))
            using (var shake2 = CompileOrThrow("shake"))
            using (var flash = CompileOrThrow("flash"))
            using (var rgb = CompileOrThrow("rgbsplit"))
            using (var chain = new EffectChain { Fps = 30 })
            using (var src = DrawTestImage(W, H))
            {
                chain.Items.Add(Instance(shake, "shake", 0.10, 1));
                chain.Items.Add(Instance(flash, "flash", 0.10, 2));
                chain.Items.Add(Instance(rgb, "rgbsplit", 0.10, 3));
                chain.Items.Add(Instance(shake2, "shake", 0.10, 7, null, 0.6f));
                byte[] input = ToBytes(src);
                byte[] output = new byte[input.Length];

                for (int i = 0; i < 5; i++) chain.Render(input, output, W, H, 0.12);   // ısınma
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 60; i++) chain.Render(input, output, W, H, 0.12);
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds / 60.0;
                Console.WriteLine("    854x480, 4 efekt aktif, 60 kare: ortalama " + F(ms, "0.00") + " ms/kare (hedef < 33 ms)");
                Check("Hız ölçüldü (hedef < 33 ms/kare; aşılırsa yalnız raporlanır, hata sayılmaz)", true,
                      F(ms, "0.00") + " ms/kare" + (ms < 33 ? "" : " — HEDEFİ AŞTI"));

                // Darboğazı görmek için her efekt tek başına + boş zincir (yalnız bayt kopyası)
                var all = chain.Items.ToList();
                foreach (var one in new[] { all[0], all[1], all[2] })
                {
                    chain.Items.Clear();
                    chain.Items.Add(one);
                    for (int i = 0; i < 3; i++) chain.Render(input, output, W, H, 0.12);
                    sw.Restart();
                    for (int i = 0; i < 30; i++) chain.Render(input, output, W, H, 0.12);
                    Console.WriteLine("    tek başına " + one.Descriptor.Meta.Code + ": " + F(sw.Elapsed.TotalMilliseconds / 30, "0.00") + " ms/kare");
                }
                chain.Items.Clear();
                sw.Restart();
                for (int i = 0; i < 30; i++) chain.Render(input, output, W, H, 0.12);
                Console.WriteLine("    efektsiz (yalnız kopya): " + F(sw.Elapsed.TotalMilliseconds / 30, "0.00") + " ms/kare");
            }
        }

        // ---------- 11–14: 16 yerleşik efekt için altın kareler ve ek kontroller ----------

        private const int GW = 320, GH = 180, GoldenSeed = 1234, GoldenFrame = 10;

        private static readonly string[] AllCodes =
        {
            "shake", "flash", "rgbsplit", "zoompunch", "exposure", "colorgrade", "hueshift", "mono",
            "invert", "blockglitch", "scanline", "wave", "vignette", "pixelate", "filmgrain", "letterbox"
        };

        // Beklenen parametre adları (sırayla) — görev listesiyle birebir
        private static readonly Dictionary<string, string> ExpectedParams = new Dictionary<string, string>
        {
            { "shake", "amplitude,frequency" }, { "flash", "strength,color" }, { "rgbsplit", "shift,angle" },
            { "zoompunch", "scale,cx,cy" }, { "exposure", "gain" }, { "colorgrade", "brightness,contrast,saturation" },
            { "hueshift", "hueDegrees" }, { "mono", "sepia,tone" }, { "invert", "amount" },
            { "blockglitch", "stripHeight,maxShift,speed,probability,channelSplit" },
            { "scanline", "spacing,darkness,scroll" }, { "wave", "amplitude,wavelength,speed" },
            { "vignette", "strength,radius,softness" }, { "pixelate", "blockSize" }, { "filmgrain", "amount,size" },
            { "letterbox", "aspect,color" }
        };

        /// <summary>
        /// Altın test görüntüsü (belirlenimli, dosyasız): üst yarı yatay ton gradyanı, alt yarı gri rampa,
        /// ortada beyaz daire (r=30), sağ altta 10 px'lik siyah-beyaz dama. Ölçüler w/320 ile ölçeklenir.
        /// </summary>
        private static SKBitmap GoldenImage(int w, int h)
        {
            float k = w / 320f;
            var bmp = NewBitmap(w, h);
            int half = h / 2;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    SKColor c;
                    if (y < half) c = HueColor((double)x / (w - 1));   // soldan sağa kırmızıdan tekrar kırmızıya
                    else
                    {
                        byte g = (byte)Math.Round(255.0 * x / (w - 1));   // soldan sağa siyahtan beyaza
                        c = new SKColor(g, g, g);
                    }
                    bmp.SetPixel(x, y, c);
                }
            // Sağ alt: 10 px'lik dama (siyah-beyaz). Köşe: 80x50 px'lik alan.
            int cell = Math.Max(1, (int)Math.Round(10 * k));
            int cw = 8 * cell, ch = 5 * cell;
            for (int y = h - ch; y < h; y++)
                for (int x = w - cw; x < w; x++)
                {
                    bool white = (((x - (w - cw)) / cell) + ((y - (h - ch)) / cell)) % 2 == 0;
                    bmp.SetPixel(x, y, white ? SKColors.White : SKColors.Black);
                }
            using (var canvas = new SKCanvas(bmp))
            using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
                canvas.DrawCircle(w / 2f, h / 2f, 30f * k, paint);
            return bmp;
        }

        // Ton (0..1) → tam doygun renk. Tamsayı/ondalık aritmetiği; makineden bağımsız.
        private static SKColor HueColor(double h)
        {
            double x = h * 6.0;
            int i = (int)Math.Floor(x) % 6;
            double f = x - Math.Floor(x);
            double r, g, b;
            switch (i)
            {
                case 0: r = 1; g = f; b = 0; break;
                case 1: r = 1 - f; g = 1; b = 0; break;
                case 2: r = 0; g = 1; b = f; break;
                case 3: r = 0; g = 1 - f; b = 1; break;
                case 4: r = f; g = 0; b = 1; break;
                default: r = 1; g = 0; b = 1 - f; break;
            }
            return new SKColor((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
        }

        /// <summary>Tek efekti varsayılan parametrelerle, seed 1234, tepe anında (zaman = kare/30 sn; başlangıç = zaman − attack) çizer.</summary>
        private static byte[] RenderGolden(string code, SKBitmap src, int frame, float intensity = 1f)
        {
            var d = Descriptor(code);
            double t = frame / 30.0;
            double start = t - d.Meta.Envelope.AttackMs / 1000.0;
            using (var fx = CompileOrThrow(code))
            using (var chain = new EffectChain { Fps = 30 })
            using (var dst = NewBitmap(src.Width, src.Height))
            {
                chain.Items.Add(Instance(fx, code, start, GoldenSeed, null, intensity));
                chain.Render(src, dst, t);
                return ToBytes(dst);
            }
        }

        private static byte[] RenderGoldenAtFrame10Time(string code, SKBitmap src, double timeSec, int seed)
        {
            var d = Descriptor(code);
            double start = GoldenFrame / 30.0 - d.Meta.Envelope.AttackMs / 1000.0;
            using (var fx = CompileOrThrow(code))
            using (var chain = new EffectChain { Fps = 30 })
            using (var dst = NewBitmap(src.Width, src.Height))
            {
                chain.Items.Add(Instance(fx, code, start, seed));
                chain.Render(src, dst, timeSec);
                return ToBytes(dst);
            }
        }

        private static byte[] LoadPngBytes(string path)
        {
            using (var dec = SKBitmap.Decode(path))
            using (var bmp = NewBitmap(dec.Width, dec.Height))
            using (var c = new SKCanvas(bmp))
            using (var img = SKImage.FromBitmap(dec))
            using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
            {
                c.DrawImage(img, 0, 0, paint);
                return ToBytes(bmp);
            }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MyProject.sln"))) return dir.FullName;
                dir = dir.Parent;
            }
            return null;
        }

        private static void Step11Golden()
        {
            string runDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden");
            using (var src = GoldenImage(GW, GH))
            {
                SavePng(src, Path.Combine(_work, "golden_source.png"));
                if (_updateGolden)
                {
                    string root = FindRepoRoot();
                    if (root == null) { Check("--update-golden: depo kökü (MyProject.sln) bulunamadı", false); return; }
                    string srcDir = Path.Combine(root, "tools", "EffectsSandbox", "golden");
                    Directory.CreateDirectory(srcDir);
                    Directory.CreateDirectory(runDir);
                    foreach (string code in AllCodes)
                    {
                        byte[] bytes = RenderGolden(code, src, GoldenFrame);
                        using (var bmp = NewBitmap(GW, GH))
                        {
                            Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
                            SavePng(bmp, Path.Combine(srcDir, code + ".png"));
                            SavePng(bmp, Path.Combine(runDir, code + ".png"));   // yeniden derlemeden hemen karşılaştırılabilsin
                        }
                    }
                    Console.WriteLine("    --update-golden: 16 PNG yazıldı → " + srcDir);
                }

                foreach (string code in AllCodes)
                {
                    string gp = Path.Combine(runDir, code + ".png");
                    if (!File.Exists(gp)) { Check(code + ": altın kare yok", false, "--update-golden ile üretin"); continue; }
                    byte[] want = LoadPngBytes(gp);
                    byte[] got = RenderGolden(code, src, GoldenFrame);
                    if (want.Length != got.Length) { Check(code + ": altın kare boyutu uyuşmuyor", false); continue; }
                    long ok = 0, n = (long)GW * GH;
                    for (int i = 0; i < got.Length; i += 4)
                    {
                        bool same = true;
                        for (int c = 0; c < 4; c++) if (Math.Abs(got[i + c] - want[i + c]) > 2) { same = false; break; }
                        if (same) ok++;
                    }
                    double ratio = (double)ok / n;
                    Check(code + ": altın kareyle uyum " + F(ratio * 100, "0.00") + "% (≥ 99.9%)", ratio >= 0.999);
                }
            }
        }

        private static void Step12Extras()
        {
            using (var src = GoldenImage(GW, GH))
            {
                byte[] input = ToBytes(src);
                foreach (string code in AllCodes)
                {
                    // (a) uIntensity = 0 → çıktı = girdi (kanal başına ≤ 1)
                    byte[] zero = RenderGolden(code, src, GoldenFrame, 0f);
                    int maxDiff = 0;
                    for (int i = 0; i < zero.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(zero[i] - input[i]));
                    Check(code + ": uIntensity=0 → çıktı = girdi (en büyük fark " + maxDiff + " ≤ 1)", maxDiff <= 1);

                    // (b) tepe anında efekt gerçekten görünüyor
                    double mad = MeanAbsDiffRgb(input, RenderGolden(code, src, GoldenFrame));
                    Check(code + ": tepe anında ort. mutlak fark " + F(mad, "0.00") + " > 2.0", mad > 2.0);

                    // (d) parametre adları listeyle aynı (sırayla)
                    string names = string.Join(",", Descriptor(code).Params.Select(p => p.Name));
                    Check(code + ": parametreler [" + names + "]", names == ExpectedParams[code]);
                }

                // vinyet geometrisi (varsayılanlar, tepe anı): merkez kararmaz, köşe ≈ %20 parlaklık, sol-orta belirgin kararmış
                {
                    byte[] v = RenderGolden("vignette", src, GoldenFrame);
                    Func<int, int, double> ratio = (x, y) =>
                    {
                        int i = (y * GW + x) * 4;
                        int inMax = Math.Max(input[i], Math.Max(input[i + 1], input[i + 2]));
                        int outMax = Math.Max(v[i], Math.Max(v[i + 1], v[i + 2]));
                        return inMax == 0 ? 1.0 : (double)outMax / inMax;
                    };
                    int cxm = GW / 2, cym = GH / 2;
                    bool centerOk = true;
                    for (int y = 0; y < GH; y++)
                        for (int x = 0; x < GW; x++)
                        {
                            double nx = (x + 0.5 - cxm) / (GW / 2.0), ny = (y + 0.5 - cym) / (GH / 2.0);
                            double dd = Math.Sqrt(nx * nx * (GW / (double)GH) * (GW / (double)GH) + ny * ny) / Math.Sqrt((GW / (double)GH) * (GW / (double)GH) + 1);
                            if (dd < 0.3 && Math.Abs(v[(y * GW + x) * 4 + 2] - input[(y * GW + x) * 4 + 2]) > 1) centerOk = false;
                        }
                    double corner = ratio(0, 0), leftMid = ratio(0, 45);
                    Check("vignette: merkez (d<0.3) hiç kararmıyor", centerOk);
                    Check("vignette: köşe piksel parlaklığı " + F(corner, "0.00") + " ≈ 0.20 (±0.05)", Math.Abs(corner - 0.20) <= 0.05);
                    Check("vignette: sol-orta parlaklığı " + F(leftMid, "0.00") + " (0.20–0.60 arası)", leftMid >= 0.19 && leftMid <= 0.60);
                }

                // (c) filmgrain ve blockglitch: aynı kare + tohum → bayt bayt aynı; kare 10 ≠ kare 11
                foreach (string code in new[] { "filmgrain", "blockglitch" })
                {
                    byte[] a = RenderGoldenAtFrame10Time(code, src, 10 / 30.0, GoldenSeed);
                    byte[] b = RenderGoldenAtFrame10Time(code, src, 10 / 30.0, GoldenSeed);
                    // blockglitch deseni saniyede 'speed' (12) kez değişir (kare başına değil): 10. ve 11. karede aynı desen çıkar.
                    // Bu yüzden onun için desen sınırını aşan kare 12 ile karşılaştırılır (yerel zaman 0,033 sn → 0,100 sn).
                    int other = code == "blockglitch" ? 12 : 11;
                    byte[] cOther = RenderGoldenAtFrame10Time(code, src, other / 30.0, GoldenSeed);
                    Check(code + ": aynı kare + tohum → bayt bayt aynı", Sha(a) == Sha(b));
                    Check(code + ": kare 10 ≠ kare " + other, Sha(a) != Sha(cOther));
                }
            }
        }

        private static void Step13Sheet()
        {
            const int cols = 4;
            const int labelH = 18;
            using (var src = GoldenImage(GW, GH))
            using (var sheet = NewBitmap(cols * GW, 4 * (GH + labelH)))
            using (var sc = new SKCanvas(sheet))
            using (var font = new SKFont(SKTypeface.Default, 13))
            using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
            {
                sc.Clear(new SKColor(20, 20, 20));
                for (int i = 0; i < AllCodes.Length; i++)
                {
                    byte[] bytes = RenderGolden(AllCodes[i], src, GoldenFrame);
                    using (var tile = NewBitmap(GW, GH))
                    {
                        Marshal.Copy(bytes, 0, tile.GetPixels(), bytes.Length);
                        float x = (i % cols) * GW, y = (i / cols) * (GH + labelH);
                        using (var img = SKImage.FromBitmap(tile)) sc.DrawImage(img, x, y);
                        sc.DrawText(AllCodes[i], x + 6, y + GH + 13, font, white);
                    }
                }
                string path = Path.Combine(_work, "all_effects.png");
                SavePng(sheet, path);
                Check("all_effects.png yazıldı", File.Exists(path));
                Console.WriteLine("    all_effects.png: " + path);
            }
        }

        private static void Step14Speed1080()
        {
            using (var big = GoldenImage(1920, 1080))
            {
                byte[] input = ToBytes(big);
                byte[] output = new byte[input.Length];
                foreach (string code in AllCodes)
                {
                    var d = Descriptor(code);
                    double t = GoldenFrame / 30.0;
                    using (var fx = CompileOrThrow(code))
                    using (var chain = new EffectChain { Fps = 30 })
                    {
                        chain.Items.Add(Instance(fx, code, t - d.Meta.Envelope.AttackMs / 1000.0, GoldenSeed));
                        for (int i = 0; i < 3; i++) chain.Render(input, output, 1920, 1080, t);
                        // Başka süreçler CPU'yu paylaşabilir: 5 ölçümün en iyisi alınır (her biri 15 kare ortalaması)
                        double ms = double.MaxValue;
                        for (int rep = 0; rep < 5; rep++)
                        {
                            var sw = Stopwatch.StartNew();
                            for (int i = 0; i < 15; i++) chain.Render(input, output, 1920, 1080, t);
                            ms = Math.Min(ms, sw.Elapsed.TotalMilliseconds / 15);
                        }
                        if (ms > 50 && ms <= 100)
                            Console.WriteLine("    UYARI (yavaş): " + code + " 1080p " + F(ms, "0.00") + " ms/kare (50–100 ms arası; KALDI sayılmaz)");
                        // Hız yalnız VFX_PERF_STRICT=1 iken kapı; yoksa aşım uyarı olarak yazılır (makine yüklü olabilir)
                        bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                        if (ms > 100 && !strict)
                            Console.WriteLine("    UYARI (yavaş, makine yüklü olabilir): " + code + " 1080p " + F(ms, "0.00") + " ms/kare (> 100)");
                        Check(code + ": 1080p " + F(ms, "0.00") + " ms/kare (≤ 100)", !strict || ms <= 100);
                    }
                }
            }
        }
    }
}
