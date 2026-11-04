using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using MyProject.Effects;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G41: ışık efektleri v2 (flaş, ışık sızıntısı, şok halkası, kıvılcım, strobe).
    /// Işık modeli: şiddet (lineer toplam) → yumuşak tavan g/(1+0.5g) → sıcaklık rampası (koyu kırmızı → turuncu → sarı → BEYAZ) → lineer karışım.
    /// Kontroller: önce/sonra şeridi, sıcaklık rampası (çekirdek beyaz, dış kenar ton renginde), yumuşak tavan (düz kesilmiş alan yok),
    /// eski preset JSON'larının açılması, kıvılcım tohumu; her grupta "bilerek-boz".
    /// </summary>
    internal static partial class Program
    {
        private static readonly string[] G41Codes = { "flash", "lightleak", "shockring", "sparks", "strobe" };

        // BİLEREK BOZUK (eski model): ışığın rengi TEK TON × gri; beyaza hiç varmaz, tavan da yok.
        private const string OldStyleRingSksl = @"/*{
  ""schemaVersion"": 1, ""code"": ""oldring"", ""name"": ""Eski halka"", ""category"": ""Işık"", ""description"": ""test"", ""blend"": ""add"",
  ""envelope"": { ""attackMs"": 30, ""holdMs"": 0, ""decayMs"": 500, ""curve"": ""exp"" }
}*/
uniform shader image;
uniform float2 uResolution;
uniform float uProgress;
uniform float uEnv;
uniform half3 color;   // @color @label ""Renk"" @default #FF8A3D @desc ""x""
half4 main(float2 p) {
    float d = length(p - 0.5 * uResolution);
    float r = 0.6 * min(uResolution.x, uResolution.y) * pow(max(uProgress, 0.0), 0.6);
    float k = (d - r) / max(18.0 * uResolution.y / 1080.0, 0.5);
    float glow = exp(-k * k);
    return half4(half3(float3(color) * glow * uEnv), 1.0);
}";

        // BİLEREK BOZUK (tavansız): ışık düz 1.0 → her yer 255'e kesilir
        private const string NoCeilingSksl = @"/*{
  ""schemaVersion"": 1, ""code"": ""noceil"", ""name"": ""Tavansız"", ""category"": ""Işık"", ""description"": ""test"", ""blend"": ""add"",
  ""envelope"": { ""attackMs"": 30, ""holdMs"": 0, ""decayMs"": 500, ""curve"": ""exp"" }
}*/
uniform shader image;
uniform float uEnv;
half4 main(float2 p) { return half4(half3(min(1.0, uEnv * 4.0)), 1.0); }";

        private static byte[] RenderSkslAt(string sksl, SKBitmap src, double start, double t, string presetJson = null)
        {
            var parsed = EffectDescriptor.Parse(sksl);
            var comp = EffectCompiler.Compile(sksl);
            if (!parsed.Success || !comp.Success) throw new InvalidOperationException("test efekti derlenemedi: " + comp.RawError);
            try
            {
                using (var chain = new EffectChain { Fps = 30 })
                using (var dst = NewBitmap(src.Width, src.Height))
                {
                    chain.Items.Add(new EffectInstance
                    {
                        Effect = comp.Effect, Descriptor = parsed.Descriptor,
                        Values = presetJson == null ? PresetValues.FromDefaults(parsed.Descriptor) : PresetValues.Parse(presetJson, parsed.Descriptor),
                        StartSeconds = start, Seed = GoldenSeed, Intensity = 1, Mix = 1
                    });
                    chain.Render(src, dst, t);
                    return ToBytes(dst);
                }
            }
            finally { comp.Effect.Dispose(); }
        }

        private static byte[] RenderCodeAt(string code, SKBitmap src, double start, double t, string presetJson)
        {
            using (var fx = CompileOrThrow(code))
            using (var chain = new EffectChain { Fps = 30 })
            using (var dst = NewBitmap(src.Width, src.Height))
            {
                chain.Items.Add(Instance(fx, code, start, GoldenSeed, presetJson));
                chain.Render(src, dst, t);
                return ToBytes(dst);
            }
        }

        /// <summary>
        /// Sıcaklık rampası ölçütü: ortadan sağa tek satırda en parlak piksel (çekirdek) BEYAZA yakın (en küçük kanal ≥ 225), dış kenar
        /// (parlaklığın ~%35'ine indiği yer) ana tonda (kırmızı baskın: R ≥ 1,8·G ve R ≥ 3·B).
        /// </summary>
        private static bool RampOk(byte[] frame, int w, int h, out string info)
        {
            int y = h / 2, bestX = -1, bestLum = -1;
            for (int x = w / 2; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int lum = frame[i] + frame[i + 1] + frame[i + 2];   // kanal TOPLAMI: tek kanal 255'te doyunca plato başı yanlış seçilmesin
                if (lum > bestLum) { bestLum = lum; bestX = x; }
            }
            int ci = (y * w + bestX) * 4;
            int coreMin = Math.Min(frame[ci], Math.Min(frame[ci + 1], frame[ci + 2]));
            int coreMax = Math.Max(frame[ci], Math.Max(frame[ci + 1], frame[ci + 2]));
            int edgeX = -1;
            for (int x = bestX; x < w; x++)
            {
                int i = (y * w + x) * 4;
                if (Math.Max(frame[i], Math.Max(frame[i + 1], frame[i + 2])) <= coreMax * 0.35) { edgeX = x; break; }
            }
            if (edgeX < 0) { info = "dış kenar bulunamadı"; return false; }
            int ei = (y * w + edgeX) * 4;
            int b = frame[ei], g = frame[ei + 1], r = frame[ei + 2];   // Bgra8888
            info = "çekirdek en küçük kanal " + coreMin + " (≥ 225), dış kenar R,G,B = " + r + "," + g + "," + b + " (R ≥ 1,8·G ve R ≥ 3·B)";
            return coreMin >= 225 && r >= 1.8 * g && r >= 3.0 * b;
        }

        private static double SaturatedPct(byte[] frame)
        {
            long sat = 0, n = frame.Length / 4;
            for (int i = 0; i < frame.Length; i += 4)
                if (frame[i] >= 253 && frame[i + 1] >= 253 && frame[i + 2] >= 253) sat++;
            return 100.0 * sat / n;
        }

        private static void StepG41Light()
        {
            double t = GoldenFrame / 30.0;

            // ---------- 1) önce/sonra şeridi ----------
            using (var golden = GoldenImage(GW, GH))
            {
                string onceDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden", "g41_once");
                const int labelH = 18;
                using (var sheet = NewBitmap(2 * GW, G41Codes.Length * (GH + labelH)))
                using (var sc = new SKCanvas(sheet))
                using (var font = new SKFont(SKTypeface.Default, 13))
                using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
                {
                    sc.Clear(new SKColor(20, 20, 20));
                    int made = 0;
                    for (int i = 0; i < G41Codes.Length; i++)
                    {
                        string code = G41Codes[i];
                        string op = Path.Combine(onceDir, code + ".png");
                        if (!File.Exists(op)) { Check("G41 önce karesi var: " + code, false, op); continue; }
                        byte[] once = LoadPngBytes(op), sonra = RenderGolden(code, golden, GoldenFrame);
                        foreach (var item in new[] { Tuple.Create("once", once, 0), Tuple.Create("sonra", sonra, 1) })
                        {
                            using (var tile = NewBitmap(GW, GH))
                            {
                                Marshal.Copy(item.Item2, 0, tile.GetPixels(), item.Item2.Length);
                                SavePng(tile, Path.Combine(_work, "g41_" + item.Item1 + "_" + code + ".png"));
                                float x = item.Item3 * GW, y = i * (GH + labelH);
                                using (var img = SKImage.FromBitmap(tile)) sc.DrawImage(img, x, y);
                                sc.DrawText(code + (item.Item3 == 0 ? " (önce)" : " (sonra)"), x + 6, y + GH + 13, font, white);
                            }
                        }
                        made++;
                    }
                    string path = Path.Combine(_work, "g41_once_sonra.png");
                    SavePng(sheet, path);
                    Check("g41_once_sonra.png yazıldı (" + made + "/5 efekt)", File.Exists(path) && made == G41Codes.Length);
                    Console.WriteLine("    g41_once_sonra.png: " + path);
                }
            }

            // ---------- 2) sıcaklık rampası ----------
            const int RW = 1280, RH = 720;
            using (var black = FlatImage(RW, RH, 0))
            {
                const string orange = "{\"params\":{\"color\":\"#FF8A3D\"}}";
                double peakStart = t - Descriptor("shockring").Meta.Envelope.AttackMs / 1000.0;
                string info;
                bool ok = RampOk(RenderCodeAt("shockring", black, peakStart, t, orange), RW, RH, out info);
                Check("sıcaklık rampası (shockring, turuncu ton): " + info, ok);
                bool badOk = RampOk(RenderSkslAt(OldStyleRingSksl, black, 0.0, 0.03 + 0.0, null), RW, RH, out info);
                Check("bilerek-boz: eski tek-ton×gri model rampa kontrolünden DÜŞER (" + info + ")", !badOk);
            }

            // ---------- 3) yumuşak tavan: düz kesilmiş (255,255,255) geniş alan yok ----------
            using (var gray = FlatImage(GW, GH, 128))
            using (var dark = FlatImage(GW, GH, 24))
            {
                foreach (string code in G41Codes)
                {
                    var d = Descriptor(code);
                    double ps = t - d.Meta.Envelope.AttackMs / 1000.0;
                    double a = SaturatedPct(RenderAt(code, gray, ps, t)), b = SaturatedPct(RenderAt(code, dark, ps, t));
                    Check(code + ": tepe anında düz beyaza kesilmiş alan gri karede %" + F(a, "0.00") + ", koyu karede %" + F(b, "0.00") + " (her ikisi ≤ %30)", a <= 30 && b <= 30);
                }
                double badPct = SaturatedPct(RenderSkslAt(NoCeilingSksl, gray, 0.0, 0.03));
                Check("bilerek-boz: tavansız (düz 1.0 ışık) sürüm düz-beyaz kontrolünden DÜŞER (%" + F(badPct, "0.0") + " > %30)", badPct > 30);
            }

            // ---------- 4) eski preset JSON'ları açılıyor ve çiziyor ----------
            var oldPresets = new Dictionary<string, string>
            {
                { "flash", "{\"params\":{\"strength\":0.85,\"color\":\"#FFE0A0\"}}" },
                { "strobe", "{\"params\":{\"rate\":12,\"strength\":0.6}}" },                        // 'color' yok: varsayılan beyaz
                { "lightleak", "{\"params\":{\"speed\":0.15,\"strength\":0.9,\"color\":\"#FF8A3D\",\"color2\":\"#FFD36B\"}}" },
                { "shockring", "{\"params\":{\"cx\":0.3,\"cy\":0.6,\"rMax\":0.6,\"width\":18,\"color\":\"#BFE6FF\"}}" },
                { "sparks", "{\"params\":{\"cx\":0.5,\"cy\":0.5,\"speed\":1.2,\"gravity\":0.6,\"size\":5,\"color\":\"#FFC04A\"}}" }
            };
            using (var src = GoldenImage(GW, GH))
            {
                foreach (var kv in oldPresets)
                {
                    bool okp = true; string why = "";
                    try
                    {
                        var d = Descriptor(kv.Key);
                        PresetValues.Parse(kv.Value, d);
                        double ps = t - d.Meta.Envelope.AttackMs / 1000.0;
                        byte[] o = RenderCodeAt(kv.Key, src, ps, t, kv.Value);
                        okp = o.Length == GW * GH * 4;
                    }
                    catch (Exception ex) { okp = false; why = ex.Message; }
                    Check(kv.Key + ": eski (v1) preset JSON açılıyor ve çiziyor", okp, why);
                }
            }

            // ---------- 5) kıvılcım tohumu ----------
            using (var dark = FlatImage(GW, GH, 0))
            {
                double ps = 0.02, tt = 0.25;   // yerel zaman 0.23 sn: kıvılcımlar merkezden uzaklaşmış
                string a1 = Sha(RenderCodeAtSeed("sparks", dark, ps, tt, 1234)), a2 = Sha(RenderCodeAtSeed("sparks", dark, ps, tt, 1234)), b1 = Sha(RenderCodeAtSeed("sparks", dark, ps, tt, 77));
                Check("sparks: aynı tohum → bayt bayt aynı kıvılcımlar, başka tohum → başka desen", a1 == a2 && a1 != b1);
            }

            // ---------- 6) kıvılcım hızı (bilgi): kapı Step14'te (yerel 20 ms); burada ilerleyen zamanlar ----------
            using (var big = FlatImage(1920, 1080, 24))
            {
                var d = Descriptor("sparks");
                foreach (double local in new[] { 0.02, 0.3, 0.6 })
                {
                    using (var fx = CompileOrThrow("sparks"))
                    using (var chain = new EffectChain { Fps = 30 })
                    using (var dst = NewBitmap(1920, 1080))
                    {
                        chain.Items.Add(Instance(fx, "sparks", t - local, GoldenSeed));
                        for (int i = 0; i < 2; i++) chain.Render(big, dst, t);
                        double best = double.MaxValue;
                        for (int rep = 0; rep < 3; rep++)
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            for (int i = 0; i < 5; i++) chain.Render(big, dst, t);
                            best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 5);
                        }
                        Console.WriteLine("    bilgi: sparks 1080p yerel zaman " + F(local) + " sn: " + F(best, "0.0") + " ms/kare (yük altında olabilir)");
                    }
                }
            }
        }

        private static byte[] RenderCodeAtSeed(string code, SKBitmap src, double start, double t, int seed)
        {
            using (var fx = CompileOrThrow(code))
            using (var chain = new EffectChain { Fps = 30 })
            using (var dst = NewBitmap(src.Width, src.Height))
            {
                chain.Items.Add(Instance(fx, code, start, seed));
                chain.Render(src, dst, t);
                return ToBytes(dst);
            }
        }
    }
}
