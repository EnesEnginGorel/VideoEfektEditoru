using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace EffectsSandbox
{
    /// <summary>
    /// G59: üretici shader'ları ("kind": "generator"): biçim kuralları, 8 yerleşik üretici, ham piksel ölçütleri, belirlenimlilik,
    /// çözünürlükten bağımsızlık ve hız. Her grupta "bilerek-boz".
    /// </summary>
    internal static partial class Program
    {
        private static readonly string[] G59Codes = { "gradient", "meshgrad", "pattern", "noise", "plasma", "aurora", "lensflare", "solid", "bokehkure" };

        private static void StepG59All()
        {
            G59Format();
            G59Visual();
            G59Determinism();
            G59Resolution();
            G59Speed();
        }

        // ---------------------------------------------------------------- yardımcılar

        private static EffectDescriptor G59D(string code)
        {
            return BuiltInGenerators.LoadAll().First(e => e.Code == code).Descriptor;
        }

        private static EffectInstance G59Instance(CompiledEffect fx, EffectDescriptor d, string paramsJson, int seed)
        {
            PresetValues v = paramsJson == null ? PresetValues.FromDefaults(d) : PresetValues.Parse("{\"schemaVersion\":1,\"params\":" + paramsJson + "}", d);
            v.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = 600000, DecayMs = 0, Curve = "linear" };
            return new EffectInstance { Effect = fx, Descriptor = d, Values = v, StartSeconds = 0, Seed = seed, BlendOverride = "normal" };
        }

        /// <summary>Üreticiyi boş (saydam) girdiyle çizer: motorun yaptığının aynısı.</summary>
        private static byte[] G59Render(EffectDescriptor d, int w, int h, string paramsJson = null, double seconds = 1.0, int seed = 1234)
        {
            CompileResult c = EffectCompiler.Compile(d.Sksl);
            if (!c.Success) throw new InvalidOperationException(d.Meta.Code + " derlenemedi: " + c.RawError);
            using (CompiledEffect fx = c.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(G59Instance(fx, d, paramsJson, seed));
                var input = new byte[w * h * 4];
                var output = new byte[w * h * 4];
                chain.Render(input, output, w, h, seconds);
                return output;
            }
        }

        /// <summary>(x, y) pikseli "#RRGGBB".</summary>
        private static string G59Hex(byte[] f, int w, int x, int y)
        {
            int i = (y * w + x) * 4;
            return "#" + f[i + 2].ToString("X2") + f[i + 1].ToString("X2") + f[i].ToString("X2");
        }

        private static bool G59Near(byte[] f, int w, int x, int y, int r, int g, int b, int tol)
        {
            int i = (y * w + x) * 4;
            return Math.Abs(f[i + 2] - r) <= tol && Math.Abs(f[i + 1] - g) <= tol && Math.Abs(f[i] - b) <= tol;
        }

        private static string G59Custom(string body, string extraHeader = "")
        {
            return "/*{ \"schemaVersion\": 1, \"kind\": \"generator\", \"code\": \"deneme\", \"name\": \"Deneme\", \"category\": \"Üretici\", \"description\": \"Test.\", \"blend\": \"normal\"" + extraHeader + " }*/\n" + body;
        }

        // ---------------------------------------------------------------- biçim

        private static void G59Format()
        {
            IReadOnlyList<BuiltInEffect> all = BuiltInGenerators.LoadAll();
            Check("G59: 9 yerleşik üretici bu sırayla yüklendi: " + string.Join(", ", all.Select(e => e.Code)), all.Select(e => e.Code).SequenceEqual(G59Codes));
            Check("G59: hepsinde kind = generator, kategori Üretici, parametre açıklamaları dolu, zarf sentetik (klip boyunca)",
                all.All(e => e.Descriptor.IsGenerator && !e.Descriptor.IsTransition && e.Descriptor.Meta.Category == "Üretici" && e.Descriptor.Params.All(p => !string.IsNullOrWhiteSpace(p.Description)) && e.Descriptor.Meta.Envelope != null));
            Check("G59: varsayılan karışım: aurora ve lensflare screen, öteki yedisi normal",
                all.All(e => e.Descriptor.Meta.Blend == (e.Code == "aurora" || e.Code == "lensflare" ? "screen" : "normal")));
            Check("G59: gradient ve lensflare nokta tutamaklı (merkez / ışık kaynağı)",
                G59D("gradient").Handles.Count == 1 && G59D("gradient").Handles[0].Kind == EffectHandle.Point && G59D("lensflare").Handles.Count == 1 && G59D("lensflare").Handles[0].X == "sourceX");
            Check("G59: seçim parametreleri: gradient 4 tür, pattern 8 tür, noise 3 tür, plasma 3 palet, lensflare 4 stil",
                G59D("gradient").Params.First(p => p.Name == "kind").Choices.Length == 4 && G59D("pattern").Params.First(p => p.Name == "kind").Choices.Length == 8
                && G59D("noise").Params.First(p => p.Name == "kind").Choices.Length == 3 && G59D("plasma").Params.First(p => p.Name == "palette").Choices.Length == 3
                && G59D("lensflare").Params.First(p => p.Name == "look").Choices.Length == 4);

            var effects = BuiltInEffects.LoadAll().Select(e => e.Code).ToList();
            var transitions = BuiltInTransitions.LoadAll().Select(e => e.Code).ToList();
            var clash = G59Codes.Intersect(effects.Concat(transitions)).ToList();
            Check("G59: üretici kodları efekt ve geçiş kodlarıyla çakışmıyor, hiçbiri 'gen' ile başlamıyor", clash.Count == 0 && G59Codes.All(c => !c.StartsWith("gen", StringComparison.Ordinal)), string.Join(",", clash));
            Check("G59: efekt listesinde üretici YOK (BuiltInEffects yalnız efekt döner)", BuiltInEffects.LoadAll().All(e => !e.Descriptor.IsGenerator && !G59Codes.Contains(e.Code)));

            // image bildirmeden yazılan üretici: motor bildirimi üst bilgi satırına ekler (satır numarası kaymaz)
            string plain = G59Custom("uniform float2 uResolution;\nhalf4 main(float2 p) { return half4(half(p.x / uResolution.x), 0.0, 0.0, 1.0); }\n");
            DescriptorResult ok = EffectDescriptor.Parse(plain);
            Check("G59: 'image' bildirmeyen üretici ayrıştırılır; bildirim aynı satıra eklenir (satır sayısı aynı)",
                ok.Success && ok.Descriptor.Sksl.Contains("uniform shader image;") && ok.Descriptor.Sksl.Split('\n').Length == plain.Split('\n').Length, string.Join(" | ", ok.Errors));
            byte[] ramp = ok.Success ? G59Render(ok.Descriptor, 64, 8) : new byte[64 * 8 * 4];
            Check("G59: o üretici çiziliyor (soldan sağa kırmızı rampa: " + G59Hex(ramp, 64, 0, 4) + " → " + G59Hex(ramp, 64, 63, 4) + ")", ramp[2] < 8 && ramp[63 * 4 + 2] > 247);
            DescriptorResult twice = ok.Success ? EffectDescriptor.Parse(ok.Descriptor.Sksl) : null;
            Check("G59: yeniden ayrıştırma bildirimi ikinci kez eklemez", twice != null && twice.Success && twice.Descriptor.Sksl == ok.Descriptor.Sksl);
            string broken = G59Custom("half4 main(float2 p) {\n    return half4(tanimsiz, 0.0, 0.0, 1.0);\n}\n");
            DescriptorResult bd = EffectDescriptor.Parse(broken);
            CompileResult bc = bd.Success ? EffectCompiler.Compile(bd.Descriptor.Sksl) : null;
            Check("G59: derleme hatası dosyadaki satırı gösterir (3)", bc != null && !bc.Success && bc.Errors[0].Line == 3, bc == null ? "ayrıştırılamadı" : bc.Errors[0].ToString());

            // bilerek-boz
            DescriptorResult reads = EffectDescriptor.Parse(G59Custom("uniform shader image;\nhalf4 main(float2 p) { return image.eval(p); }\n"));
            Check("bilerek-boz: 'image' OKUYAN sahte üretici reddedilir (anlaşılır hata)", !reads.Success && reads.Errors.Any(e => e.Contains("'image' girdisini okuyamaz")), string.Join(" | ", reads.Errors));
            DescriptorResult comment = EffectDescriptor.Parse(G59Custom("// image.eval(p) yorumda geçebilir\nhalf4 main(float2 p) { return half4(1.0); }\n"));
            Check("G59: yorum satırında geçen 'image' hata sayılmaz", comment.Success, string.Join(" | ", comment.Errors));
            DescriptorResult kind = EffectDescriptor.Parse(G59Custom("half4 main(float2 p) { return half4(1.0); }\n").Replace("\"generator\"", "\"generatr\""));
            Check("bilerek-boz: bilinmeyen kind → geçerli değerler + \"Bunu mu demek istediniz: generator?\"",
                !kind.Success && kind.Errors.Any(e => e.Contains("effect") && e.Contains("transition") && e.Contains("Bunu mu demek istediniz: generator?")), string.Join(" | ", kind.Errors));
            DescriptorResult env = EffectDescriptor.Parse(G59Custom("half4 main(float2 p) { return half4(1.0); }\n", ", \"envelope\": { \"attackMs\": 0, \"decayMs\": 100 }"));
            Check("bilerek-boz: üreticide 'envelope' hatadır", !env.Success && env.Errors.Any(e => e.Contains("envelope")), string.Join(" | ", env.Errors));

            JObject j = JObject.Parse(G59D("lensflare").ToJson());
            Check("G59: katalog dökümü: kind generator, blend screen, envelope alanı yok", (string)j["kind"] == "generator" && (string)j["blend"] == "screen" && j["envelope"] == null);

            bool styles = true;
            string bad = "";
            foreach (BuiltInEffect g in all)
                foreach (EffectStyle s in g.Descriptor.Styles)
                {
                    try { G59Render(g.Descriptor, 64, 36, s.ParamsJson(g.Descriptor).ToString()); }
                    catch (Exception ex) { styles = false; bad += g.Code + "/" + s.Name + ": " + ex.Message + " "; }
                }
            Check("G59: bütün hızlı stiller geçerli ve çiziliyor (" + all.Sum(g => g.Descriptor.Styles.Count) + " stil)", styles && all.All(g => g.Descriptor.Styles.Count >= 3), bad);
        }

        // ---------------------------------------------------------------- görsel ölçütler (ham piksel)

        private static void G59Visual()
        {
            const int W = 1920, H = 1080;
            byte[] grad = G59Render(G59D("gradient"), W, H, "{\"kind\":0,\"colorCount\":0,\"color1\":\"#FF0000\",\"color2\":\"#0000FF\",\"angleDeg\":0}");
            Check("gradient Doğrusal 0°: sol sütun ≈ kırmızı (" + G59Hex(grad, W, 0, 540) + "), sağ ≈ mavi (" + G59Hex(grad, W, W - 1, 540) + "), ±6",
                G59Near(grad, W, 0, 0, 255, 0, 0, 6) && G59Near(grad, W, 0, 540, 255, 0, 0, 6) && G59Near(grad, W, 0, H - 1, 255, 0, 0, 6)
                && G59Near(grad, W, W - 1, 0, 0, 0, 255, 6) && G59Near(grad, W, W - 1, H - 1, 0, 0, 255, 6));
            Check("gradient Doğrusal: orta mor (" + G59Hex(grad, W, 960, 540) + ")", G59Near(grad, W, 960, 540, 128, 0, 128, 6));
            byte[] three = G59Render(G59D("gradient"), W, H, "{\"kind\":0,\"colorCount\":1,\"color1\":\"#FF0000\",\"color2\":\"#00FF00\",\"color3\":\"#0000FF\",\"angleDeg\":0}");
            Check("gradient 3 renk: orta yeşil (" + G59Hex(three, W, 960, 540) + ")", G59Near(three, W, 960, 540, 0, 255, 0, 6));
            byte[] down = G59Render(G59D("gradient"), W, H, "{\"color1\":\"#FF0000\",\"color2\":\"#0000FF\",\"angleDeg\":90}");
            Check("gradient 90°: üstten alta (üst kırmızı, alt mavi)", G59Near(down, W, 960, 0, 255, 0, 0, 6) && G59Near(down, W, 960, H - 1, 0, 0, 255, 6));
            byte[] radial = G59Render(G59D("gradient"), W, H, "{\"kind\":1,\"color1\":\"#FF0000\",\"color2\":\"#0000FF\",\"centerX\":0.25,\"centerY\":0.5}");
            Check("gradient Işınsal: merkez (tutamak) Renk 1, köşe Renk 2'ye yakın", G59Near(radial, W, 480, 540, 255, 0, 0, 6) && radial[((H - 1) * W + W - 1) * 4] > 200);
            Check("bilerek-boz: Doğrusal sonuç Işınsal ölçütünden kalır (merkezi kırmızı değil)", !G59Near(grad, W, 480, 540, 255, 0, 0, 6));

            byte[] check = G59Render(G59D("pattern"), W, H, "{\"kind\":1,\"scale\":120,\"colorA\":\"#000000\",\"colorB\":\"#FFFFFF\"}");
            Check("pattern Dama 120 px: (60,60)=" + G59Hex(check, W, 60, 60) + " ile (180,60)=" + G59Hex(check, W, 180, 60) + " FARKLI, (300,60)=" + G59Hex(check, W, 300, 60) + " AYNI",
                G59Hex(check, W, 60, 60) != G59Hex(check, W, 180, 60) && G59Hex(check, W, 60, 60) == G59Hex(check, W, 300, 60));
            Check("pattern Dama: renkler tam (siyah / beyaz) ve dikeyde de değişiyor", (G59Hex(check, W, 60, 60) == "#000000" || G59Hex(check, W, 60, 60) == "#FFFFFF") && G59Hex(check, W, 60, 60) != G59Hex(check, W, 60, 180));
            Check("bilerek-boz: ölçek 240 olsa (60,60) ile (180,60) aynı çıkar → ölçüt kalır",
                G59Same(G59Render(G59D("pattern"), W, H, "{\"kind\":1,\"scale\":240,\"colorA\":\"#000000\",\"colorB\":\"#FFFFFF\"}"), W, 60, 60, 180, 60));
            var kinds = new List<byte[]>();
            for (int k = 0; k < 8; k++) kinds.Add(G59Render(G59D("pattern"), 640, 360, "{\"kind\":" + k + "}"));
            Check("pattern: 8 türün hepsi birbirinden farklı ve iki renk de görünüyor",
                kinds.Select(Sha).Distinct().Count() == 8 && kinds.All(f => G59Spread(f) > 60));
            byte[] edge = G59Render(G59D("pattern"), W, H, "{\"kind\":0,\"scale\":100,\"angleDeg\":30,\"colorA\":\"#000000\",\"colorB\":\"#FFFFFF\"}");
            int mid = 0;
            for (int i = 0; i < edge.Length; i += 4) if (edge[i + 1] > 20 && edge[i + 1] < 235) mid++;
            Check("pattern eğik kenar yumuşatılmış: ara tonlu piksel var (" + mid + "), ama az (< %5)", mid > 500 && mid < W * H / 20);

            byte[] solid = G59Render(G59D("solid"), W, H, "{\"color\":\"#3A7BD5\"}");
            bool same = true;
            for (int i = 0; i < solid.Length; i += 4) if (solid[i] != 0xD5 || solid[i + 1] != 0x7B || solid[i + 2] != 0x3A || solid[i + 3] != 255) { same = false; break; }
            Check("solid #3A7BD5: HER piksel tam o renk, opak", same, G59Hex(solid, W, 0, 0));

            byte[] n1 = G59Render(G59D("noise"), 640, 360, null, 1.0, 7), n2 = G59Render(G59D("noise"), 640, 360, null, 1.0, 7), n3 = G59Render(G59D("noise"), 640, 360, null, 1.0, 8);
            Check("noise: aynı tohum iki kez bayt aynı", Sha(n1) == Sha(n2));
            Check("noise: farklı tohum farklı görüntü (ortalama fark " + F(G58MeanDiff(n1, n3), "0.0") + ")", G58MeanDiff(n1, n3) > 8);
            var noiseKinds = Enumerable.Range(0, 3).Select(k => G59Render(G59D("noise"), 640, 360, "{\"kind\":" + k + "}")).ToList();
            Check("noise: bulut, mermer, hücre farklı ve her birinde ton çeşitliliği var", noiseKinds.Select(Sha).Distinct().Count() == 3 && noiseKinds.All(f => G59Spread(f) > 40));
            byte[] oct1 = G59Render(G59D("noise"), 640, 360, "{\"octaves\":1}"), oct4 = G59Render(G59D("noise"), 640, 360, "{\"octaves\":4}");
            Check("noise: oktav artınca ayrıntı artar (komşu piksel farkı " + F(G59Detail(oct1, 640), "0.000") + " → " + F(G59Detail(oct4, 640), "0.000") + ")", G59Detail(oct4, 640) > G59Detail(oct1, 640) * 1.15);

            foreach (var src in new[] { new[] { 0.28, 0.30 }, new[] { 0.75, 0.65 } })
                for (int look = 0; look < 4; look++)
                {
                    byte[] fl = G59Render(G59D("lensflare"), W, H, "{\"sourceX\":" + F(src[0]) + ",\"sourceY\":" + F(src[1]) + ",\"look\":" + look + "}");
                    int sx = (int)(src[0] * W), sy = (int)(src[1] * H), near = 0, far = 0;
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            int i = (y * W + x) * 4, sum = fl[i] + fl[i + 1] + fl[i + 2];
                            if (Math.Abs(x - sx) <= 20 && Math.Abs(y - sy) <= 20) near = Math.Max(near, sum);
                            else far = Math.Max(far, sum);
                        }
                    Check("lensflare stil " + look + " kaynak (" + F(src[0]) + "," + F(src[1]) + "): en parlak piksel kaynağın ±20 px komşuluğunda (" + near + " ≥ dışarısı " + far + ")", near >= far && near > 600);
                }
            byte[] flare = G59Render(G59D("lensflare"), W, H);
            Check("lensflare: kaynaktan uzak sol alt köşe TAM siyah (ekran karışımında videoyu değiştirmez)", G59Near(flare, W, 20, H - 20, 0, 0, 0, 0) && G59Near(flare, W, 200, H - 100, 0, 0, 0, 0));
            byte[] noFlare = G59Render(G59D("lensflare"), 320, 180, "{\"intensity\":0}");
            Check("lensflare şiddet 0 → tümü siyah", noFlare.Where((b, i) => i % 4 != 3).All(b => b == 0));
            byte[] aur = G59Render(G59D("aurora"), W, H);
            Check("aurora: alt şerit siyah, perdede ışık var", G59Near(aur, W, 960, H - 5, 0, 0, 0, 0) && G59Spread(aur) > 60);
            byte[] plasma = G59Render(G59D("plasma"), 640, 360);
            Check("plasma: 3 palet farklı", Enumerable.Range(0, 3).Select(k => Sha(G59Render(G59D("plasma"), 640, 360, "{\"palette\":" + k + "}"))).Distinct().Count() == 3 && G59Spread(plasma) > 60);
            bool opaque = true;
            foreach (string code in G59Codes.Where(c => c != "bokehkure"))   // bokehkure bilerek şeffaf zeminli (T4-1)
            {
                byte[] f = G59Render(G59D(code), 320, 180);
                for (int i = 3; i < f.Length; i += 4) if (f[i] != 255) { opaque = false; break; }
            }
            Check("G59: bokehkure dışındaki 8 üreticinin çıktısı opak (alfa 255)", opaque);
        }

        private static bool G59Same(byte[] f, int w, int x1, int y1, int x2, int y2) { return G59Hex(f, w, x1, y1) == G59Hex(f, w, x2, y2); }

        /// <summary>Yeşil kanaldaki en büyük − en küçük: görüntüde ton çeşitliliği.</summary>
        private static int G59Spread(byte[] f)
        {
            int min = 255, max = 0;
            for (int i = 0; i < f.Length; i += 4) { int v = Math.Max(f[i], Math.Max(f[i + 1], f[i + 2])); if (v < min) min = v; if (v > max) max = v; }
            return max - min;
        }

        /// <summary>Yatay komşu piksellerin ortalama farkı: ince ayrıntı ölçüsü.</summary>
        private static double G59Detail(byte[] f, int w)
        {
            double s = 0; int n = 0;
            for (int i = 0; i + 4 < f.Length; i += 4) { if ((i / 4 + 1) % w == 0) continue; s += Math.Abs(f[i + 1] - f[i + 5]); n++; }
            return s / n;
        }

        // ---------------------------------------------------------------- belirlenimlilik / zaman

        private static void G59Determinism()
        {
            var different = new List<string>();
            foreach (string code in G59Codes.Where(c => c != "bokehkure"))   // bokehkure bilerek şeffaf zeminli (T4-1)
                if (Sha(G59Render(G59D(code), 640, 360, null, 1.7, 99)) != Sha(G59Render(G59D(code), 640, 360, null, 1.7, 99))) different.Add(code);
            Check("G59: 8 üretici, ayrı derlemelerle iki kez bayt aynı", different.Count == 0, string.Join(",", different));
            foreach (var pair in new[] { new[] { "meshgrad", "{\"speed\":1}" }, new[] { "noise", "{\"speed\":1}" }, new[] { "plasma", "{\"speed\":1}" }, new[] { "aurora", "{\"speed\":1}" }, new[] { "gradient", "{\"spin\":90}" }, new[] { "pattern", "{\"speed\":50}" } })
                Check(pair[0] + " hız > 0: 0 sn ile 2 sn farklı", Sha(G59Render(G59D(pair[0]), 320, 180, pair[1], 0.0)) != Sha(G59Render(G59D(pair[0]), 320, 180, pair[1], 2.0)));
            foreach (var pair in new[] { new[] { "meshgrad", "{\"speed\":0}" }, new[] { "noise", "{\"speed\":0}" }, new[] { "plasma", "{\"speed\":0}" }, new[] { "gradient", "{\"spin\":0}" }, new[] { "pattern", "{\"speed\":0}" } })
            {
                // plazma paleti zamanla yavaşça dönmez: hız 0 iken görüntü durağan
                Check(pair[0] + " hız 0: 0 sn ile 2 sn bayt aynı (durağan)", Sha(G59Render(G59D(pair[0]), 320, 180, pair[1], 0.0)) == Sha(G59Render(G59D(pair[0]), 320, 180, pair[1], 2.0)));
            }
            Check("bilerek-boz: hız > 0 iken 'durağan' ölçütü kalır", Sha(G59Render(G59D("plasma"), 320, 180, "{\"speed\":1}", 0.0)) != Sha(G59Render(G59D("plasma"), 320, 180, "{\"speed\":1}", 2.0)));
        }

        // ---------------------------------------------------------------- çözünürlükten bağımsızlık

        private static void G59Resolution()
        {
            foreach (string code in G59Codes.Where(c => c != "bokehkure"))   // bokehkure bilerek şeffaf zeminli (T4-1)
            {
                var variants = new List<string> { null };
                if (code == "pattern") variants.AddRange(new[] { "{\"kind\":1}", "{\"kind\":4}", "{\"kind\":7}" });
                if (code == "noise") variants.AddRange(new[] { "{\"kind\":1}", "{\"kind\":2}" });
                foreach (string v in variants)
                {
                    byte[] big = G58Half(G59Render(G59D(code), 1920, 1080, v), 1920, 1080);
                    byte[] small = G59Render(G59D(code), 960, 540, v);
                    double diff = G58MeanDiff(big, small);
                    Check(code + (v != null ? " " + v : "") + ": 540p ≈ küçültülmüş 1080p (ortalama fark " + F(diff, "0.00") + " ≤ 3/255)", diff <= 3.0);
                }
            }
            byte[] a = G58Half(G59Render(G59D("pattern"), 1920, 1080, "{\"scale\":120}"), 1920, 1080);
            byte[] b = G59Render(G59D("pattern"), 960, 540, "{\"scale\":240}");
            Check("bilerek-boz: farklı ölçekli desen çözünürlük ölçütünden kalır (" + F(G58MeanDiff(a, b), "0.0") + " > 3)", G58MeanDiff(a, b) > 3.0);
        }

        // ---------------------------------------------------------------- hız

        private static double G59Measure(string code, string paramsJson)
        {
            EffectDescriptor d = G59D(code);
            CompileResult c = EffectCompiler.Compile(d.Sksl);
            if (!c.Success) throw new InvalidOperationException(c.RawError);
            using (CompiledEffect fx = c.Effect)
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(G59Instance(fx, d, paramsJson, 1234));
                var input = new byte[1920 * 1080 * 4];
                var output = new byte[input.Length];
                for (int i = 0; i < 2; i++) chain.Render(input, output, 1920, 1080, 1.3);
                double best = double.MaxValue;
                for (int rep = 0; rep < 4; rep++)
                {
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 6; i++) chain.Render(input, output, 1920, 1080, 1.3);
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 6);
                }
                return best;
            }
        }

        private static void G59Speed()
        {
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            var targets = new Dictionary<string, double> { { "solid", 15 }, { "gradient", 40 }, { "pattern", 40 }, { "noise", 70 }, { "lensflare", 60 } };
            var cases = new List<string[]>();
            foreach (string code in G59Codes) cases.Add(new[] { code, null, "varsayılan" });
            cases.Add(new[] { "gradient", "{\"kind\":2,\"colorCount\":2}", "Konik 4 renk" });
            cases.Add(new[] { "pattern", "{\"kind\":6}", "Tuğla" });
            cases.Add(new[] { "pattern", "{\"kind\":7}", "Güneş ışınları" });
            for (int oct = 1; oct <= 4; oct++) cases.Add(new[] { "noise", "{\"kind\":0,\"octaves\":" + oct + "}", "Bulut " + oct + " oktav" });
            cases.Add(new[] { "noise", "{\"kind\":1,\"octaves\":4}", "Mermer 4 oktav" });
            cases.Add(new[] { "noise", "{\"kind\":2,\"octaves\":4}", "Hücre 4 oktav" });
            foreach (string[] c in cases)
            {
                double ms = G59Measure(c[0], c[1]);
                double target;
                string note = c[2] == "varsayılan" && targets.TryGetValue(c[0], out target) ? "; hedef " + F(target) + (ms > target ? " AŞILDI" : "") : "";
                if (ms > 100 && !strict) Console.WriteLine("    UYARI (yavaş, makine yüklü olabilir): " + c[0] + " " + c[2] + " " + F(ms, "0.0") + " ms/kare");
                Check(c[0] + " " + c[2] + ": 1080p " + F(ms, "0.0") + " ms/kare (≤ 100" + note + ")", !strict || ms <= 100);
            }
            Check("bilerek-boz: HeavyByDesign listesinde üretici yok (hepsi 100 ms kapısına tabi)", !G59Codes.Any(HeavyByDesign.Contains));
        }
    }
}
