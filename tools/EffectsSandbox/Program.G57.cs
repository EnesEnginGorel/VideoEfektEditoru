using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MyProject.Effects;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EffectsSandbox
{
    /// <summary>
    /// G57-A: efekt biçimi v3 — @choice, @int, @group, @dice etiketleri; üst bilgide handles ve styles; sparks/lightleak/shockring/flash çeşitleri;
    /// 11 efektte yalnız üst bilgi (gövde aynı → eski çıktı bayt bayt aynı). Her grupta "bilerek-boz".
    /// </summary>
    internal static partial class Program
    {
        // ---- G57 öncesi (G41 sürümü) çıktı özetleri: efekt yerel zamanı = toplam süre × {0.12, 0.4, 0.7}, tohum {1234, 77}, 320x180 altın görüntü ----
        // (Gövdesi DEĞİŞMEMESİ gereken ya da varsayılanı eski görünümü vermesi gereken 15 efekt; SHA-256'nın ilk 12 hanesi.)
        private static readonly Dictionary<string, string> G57Baseline = new Dictionary<string, string>
        {
            { "lightleak", "36AE28577179 D8B7113C6486 ACBCA3B74568 5C71B311375A 1BF1E02ECD0A 5089BFF056A9" },
            { "shockring", "35B5204D9775 35B5204D9775 6123D8049B42 6123D8049B42 3BAC76CB978D 3BAC76CB978D" },
            { "flash", "10EB567AD319 10EB567AD319 53E7826CE9E9 53E7826CE9E9 8E05ED88A8A5 8E05ED88A8A5" },
            { "zoomblur", "731E9F434260 731E9F434260 9DD27377B636 9DD27377B636 FE87B3A40178 FE87B3A40178" },
            { "swirl", "767B50623F94 767B50623F94 23674B91AD36 23674B91AD36 C75823E0EC36 C75823E0EC36" },
            { "bulge", "76CE3192D94D 76CE3192D94D 76CE3192D94D 76CE3192D94D C75F43C328C3 C75F43C328C3" },
            { "ripple", "EC415FE3E97C EC415FE3E97C 4067485D11FB 4067485D11FB 6DE11049B2DA 6DE11049B2DA" },
            { "zoompunch", "8DFB21AB84D4 8DFB21AB84D4 5751B75C646A 5751B75C646A 93AA765457C6 93AA765457C6" },
            { "squash", "9AAE0530586C 9AAE0530586C 88CEEB443228 88CEEB443228 6C48F25CD3E1 6C48F25CD3E1" },
            { "shake", "DCEA668ADA8B DCEA668ADA8B 435D62D8EDB0 435D62D8EDB0 3BAC76CB978D 3BAC76CB978D" },
            { "rgbsplit", "8AA850330190 8AA850330190 658324801EB5 658324801EB5 658324801EB5 658324801EB5" },
            { "vhs", "20B51375AE1C F340C525C540 E43787565ACD 4E764AC1B27F 5FF96AED39CB 795046F88C30" },
            { "colorgrade", "AA4E3A840E50 AA4E3A840E50 AA4E3A840E50 AA4E3A840E50 AA4E3A840E50 AA4E3A840E50" },
            { "blockglitch", "07FAEA4C7B9D 4C9C4202DACE 018D7562DF9E 557D6C68FFEF 431B129BF322 ED0CB097A406" },
            { "vignette", "17FF3B34FDB9 17FF3B34FDB9 17FF3B34FDB9 17FF3B34FDB9 17FF3B34FDB9 17FF3B34FDB9" },
        };

        private static readonly string[] G57HandlesOnly = { "zoomblur", "swirl", "bulge", "ripple", "zoompunch", "squash" };
        private static readonly string[] G57StylesOnly = { "shake", "rgbsplit", "vhs", "colorgrade", "blockglitch", "vignette" };
        private static readonly string[] G57Rich = { "sparks", "lightleak", "shockring", "flash" };
        private static readonly string[] G57AllCodes = G57Rich.Concat(G57HandlesOnly).Concat(G57StylesOnly).ToArray();
        private static bool G57Strict { get { return Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1"; } }

        private static void StepG57All()
        {
            G57Parser();
            G57Legacy();
            G57Catalog();
            G57Dice();
            G57Quantize();
            G57Looks();
            G57Parity();
            G57Speed();
        }

        // ---------------------------------------------------------------- yardımcılar

        private static string G57Source(string uniforms, string extraHeader = "")
        {
            return "/*{ \"schemaVersion\": 1, \"code\": \"deneme\", \"name\": \"Deneme\", \"category\": \"Genel\", \"description\": \"Test.\", \"blend\": \"normal\"," +
                   " \"envelope\": { \"attackMs\": 40, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }" + extraHeader + " }*/\n" +
                   "uniform shader image;\nuniform float2 uResolution;\n" + uniforms + "\nhalf4 main(float2 p) { return image.eval(p); }\n";
        }

        private static DescriptorResult G57Parse(string uniforms, string extraHeader = "")
        {
            return EffectDescriptor.Parse(G57Source(uniforms, extraHeader));
        }

        private static string G57Err(DescriptorResult r) { return string.Join(" | ", r.Errors); }

        /// <summary>Hata bekleyen kontrol: ayrıştırma BAŞARISIZ olmalı ve mesaj beklenen parçaları içermeli.</summary>
        private static void G57Rejects(string name, DescriptorResult r, params string[] mustContain)
        {
            bool ok = !r.Success && mustContain.All(m => G57Err(r).Contains(m));
            string all = G57Err(r);
            Check(name, ok, ok ? all.Substring(0, Math.Min(150, all.Length)) : (r.Success ? "KABUL EDİLDİ (reddetmeliydi)" : "eksik parça: " + string.Join(", ", mustContain.Where(m => !all.Contains(m))) + " ← " + all));
        }

        private static SKBitmap G57Render(string code, string presetJson, double localSec, int seed = 1234, float intensity = 1f, SKBitmap src = null, int w = GW, int h = GH)
        {
            SKBitmap own = src == null ? GoldenImage(w, h) : null;
            SKBitmap input = src ?? own;
            try
            {
                var dst = NewBitmap(input.Width, input.Height);
                using (var fx = CompileOrThrow(code))
                using (var chain = new EffectChain { Fps = 30 })
                {
                    chain.Items.Add(Instance(fx, code, 0.0, seed, presetJson, intensity));
                    chain.Render(input, dst, localSec);
                }
                return dst;
            }
            finally { if (own != null) own.Dispose(); }
        }

        private static string G57Style(EffectDescriptor d, EffectStyle s)
        {
            var o = new JObject { ["params"] = s.ParamsJson(d) };
            if (s.Envelope != null) o["envelope"] = (JObject)s.Envelope.DeepClone();
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static double G57Diff(SKBitmap a, SKBitmap b)
        {
            return MeanAbsDiffRgb(ToBytes(a), ToBytes(b));
        }

        // GÃ¶rsel kontroller 640x360'ta yapÄ±lÄ±r: @unit px parametreleri 1080p referanslÄ±dÄ±r (uScale = 360/1080), 320x180'de ince Ã§izgiler (kÄ±vÄ±lcÄ±m) kaybolur.
        private const int VW = 640, VH = 360;

        /// <summary>Efektin "tepe" anÄ± (yerel sn): yÃ¼kseliÅ + tutma/sÃ¶nÃ¼mÃ¼n %15'i. SÃ¶nÃ¼mlÃ¼ efektler henÃ¼z gÃ¼Ã§lÃ¼yken, parÃ§acÄ±klar yayÄ±lmÄ±Å.</summary>
        private static double G57Peak(string code)
        {
            var e = Descriptor(code).Meta.Envelope;
            double t = e.AttackMs / 1000.0 + 0.15 * (e.HoldMs + e.DecayMs) / 1000.0;
            return code == "sparks" ? Math.Max(t, 0.2) : t;   // parçacıklar yayılsın diye kıvılcım için en az 0,2 sn
        }

        /// <summary>Ä°ki gÃ¶rÃ¼ntÃ¼de toplam kanal farkÄ± > 30 olan piksel sayÄ±sÄ± ("gÃ¶rÃ¼nÃ¼r fark"; ince Ã§izgili efektlerde ortalama fark yanÄ±ltÄ±cÄ± kÃ¼Ã§Ã¼ktÃ¼r).</summary>
        private static long G57Lit(SKBitmap a, SKBitmap b)
        {
            byte[] x = ToBytes(a), y = ToBytes(b);
            long n = 0;
            for (int i = 0; i < x.Length; i += 4)
                if (Math.Abs(x[i] - y[i]) + Math.Abs(x[i + 1] - y[i + 1]) + Math.Abs(x[i + 2] - y[i + 2]) > 30) n++;
            return n;
        }

        private const long LitMin = 40;

        /// <summary>
        /// Görsel kontroller için sahne: KOYU lacivert→siyah gradyan + parlak daire + dama yaması + dikey çubuklar.
        /// Işık ekleyen (add/screen) efektler beyaza yakın zeminde görünmez; bu yüzden altın görüntü (parlak gökkuşağı) yerine koyu zemin kullanılır;
        /// bükme/titreme efektlerinin görünmesi için kenarlı şekiller de var.
        /// </summary>
        private static SKBitmap G57Scene(int w, int h)
        {
            var bmp = NewBitmap(w, h);
            using (var c = new SKCanvas(bmp))
            using (var sky = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h), new[] { new SKColor(30, 46, 100), new SKColor(14, 14, 22) }, null, SKShaderTileMode.Clamp) })
            using (var white = new SKPaint { Color = new SKColor(235, 235, 235), IsAntialias = true })
            using (var gray = new SKPaint { Color = new SKColor(120, 130, 150) })
            {
                c.DrawRect(0, 0, w, h, sky);
                c.DrawCircle(w * 0.5f, h * 0.45f, h * 0.13f, white);
                for (int i = 0; i < 8; i++) c.DrawRect(w * (0.08f + i * 0.04f), h * 0.1f, w * 0.015f, h * 0.25f, gray);
                for (int y = 0; y < 6; y++) for (int x = 0; x < 10; x++) if (((x + y) & 1) == 0) c.DrawRect(w * 0.62f + x * w * 0.03f, h * 0.68f + y * h * 0.05f, w * 0.03f, h * 0.05f, white);
            }
            return bmp;
        }

        // ---------------------------------------------------------------- 1. ayrıştırıcı

        private static void G57Parser()
        {
            Console.WriteLine("  -- G57-A.1 etiketler: @choice @int @group @dice");
            var good = G57Parse(
                "uniform float kind;   // @choice \"Kıvılcım|Konfeti|Yıldız\" @label \"Çeşit\" @default Konfeti @dice 0 2 @desc \"x\"\n" +
                "uniform float count;  // @int @label \"Adet\" @min 8 @max 64 @default 40 @group advanced @dice 16 48 @desc \"x\"\n" +
                "uniform float amount; // @label \"Miktar\" @min 0 @max 2 @default 1 @dice 0.5 1.5 @desc \"x\"");
            Check("İyi: @choice/@int/@group/@dice birlikte ayrıştırılır", good.Success, G57Err(good));
            if (good.Success)
            {
                var k = good.Descriptor.Params[0]; var c = good.Descriptor.Params[1]; var a = good.Descriptor.Params[2];
                Check("@choice: 3 seçenek, min 0, max 2, varsayılan 'Konfeti' = 1, zar 0..2",
                    k.Choices != null && k.Choices.Length == 3 && k.Min == 0 && k.Max == 2 && k.Default == 1 && k.HasDice && k.DiceMin == 0 && k.DiceMax == 2 && k.IsDiscrete);
                Check("@int: tamsayı, grup 'advanced', zar 16..48", c.IsInt && c.Group == "advanced" && c.HasDice && c.DiceMin == 16 && c.DiceMax == 48 && c.Default == 40);
                Check("Etiketsiz parametre: seçim yok, tamsayı değil, grup yok; yalnız zar var", a.Choices == null && !a.IsInt && a.Group == null && a.HasDice && !a.IsDiscrete);
            }

            // bilerek-boz: bilinen KÖTÜ girdiler reddedilmeli (her hata için bir tane)
            G57Rejects("bilerek-boz: @choice + @max çelişkisi reddedilir", G57Parse("uniform float kind; // @choice \"A|B|C\" @max 5 @desc \"x\""), "@choice ile @max çelişiyor", "2 olmalı");
            G57Rejects("bilerek-boz: @choice + @min çelişkisi reddedilir", G57Parse("uniform float kind; // @choice \"A|B\" @min 1 @desc \"x\""), "@choice ile @min çelişiyor");
            G57Rejects("bilerek-boz: @choice tek seçenekle reddedilir", G57Parse("uniform float kind; // @choice \"A\" @desc \"x\""), "en az iki seçenek");
            G57Rejects("bilerek-boz: @choice seçenek adı yinelenirse reddedilir", G57Parse("uniform float kind; // @choice \"A|a\" @desc \"x\""), "eşsiz");
            G57Rejects("bilerek-boz: @int'te kesirli varsayılan reddedilir", G57Parse("uniform float n; // @int @min 1 @max 10 @default 2.5 @desc \"x\""), "tamsayı olmalı");
            G57Rejects("bilerek-boz: @int'te kesirli @min reddedilir", G57Parse("uniform float n; // @int @min 0.5 @max 10 @desc \"x\""), "@min tamsayı olmalı");
            G57Rejects("bilerek-boz: @choice + @int birlikte reddedilir", G57Parse("uniform float n; // @choice \"A|B\" @int @desc \"x\""), "hem @choice hem @int");
            G57Rejects("bilerek-boz: renk parametresinde @choice reddedilir", G57Parse("uniform half3 c; // @color @choice \"A|B\" @desc \"x\""), "anlamsız");
            G57Rejects("bilerek-boz: @dice aralığı min/max dışına taşarsa reddedilir", G57Parse("uniform float a; // @min 0 @max 1 @dice 0.5 2 @desc \"x\""), "dışına taşıyor");
            G57Rejects("bilerek-boz: @dice tersse (en küçük > en büyük) reddedilir", G57Parse("uniform float a; // @min 0 @max 1 @dice 0.8 0.2 @desc \"x\""), "büyük olamaz");
            G57Rejects("bilerek-boz: @dice tek sayıyla reddedilir", G57Parse("uniform float a; // @min 0 @max 1 @dice 0.5 @desc \"x\""), "iki sayı");
            G57Rejects("bilerek-boz: @dice renkte reddedilir", G57Parse("uniform half3 c; // @color @dice 0 1 @desc \"x\""), "@dice desteklenmez");
            G57Rejects("bilerek-boz: @group bilinmeyen değerle reddedilir", G57Parse("uniform float a; // @group gelismis @desc \"x\""), "@group değeri", "advanced");
            G57Rejects("bilerek-boz: tamsayı @dice aralığında tamsayı yoksa reddedilir", G57Parse("uniform float a; // @int @min 0 @max 10 @dice 0.2 0.8 @desc \"x\""), "hiç tamsayı yok");
            G57Rejects("bilerek-boz: yazım hatalı etiket ('@choise') 'bunu mu demek istediniz' ile reddedilir", G57Parse("uniform float a; // @choise \"A|B\" @desc \"x\""), "bunu mu demek istediniz: '@choice'");

            Console.WriteLine("  -- G57-A.1 handles");
            const string pars = "uniform float cx; // @label \"X\" @desc \"x\"\nuniform float cy; // @label \"Y\" @desc \"x\"\nuniform float r; // @label \"R\" @desc \"x\"\nuniform float a; // @label \"A\" @max 360 @desc \"x\"\n" +
                                "uniform half3 col; // @color @desc \"x\"\nuniform float kind; // @choice \"A|B\" @desc \"x\"";
            var h = G57Parse(pars, ", \"handles\": [ { \"kind\": \"point\", \"x\": \"cx\", \"y\": \"cy\", \"label\": \"Kaynak\" }, { \"kind\": \"radius\", \"of\": \"cx,cy\", \"param\": \"r\" }, { \"kind\": \"angle\", \"of\": \"cx,cy\", \"param\": \"a\" } ]");
            Check("İyi: point + radius + angle tutamakları ayrıştırılır", h.Success && h.Descriptor.Handles.Count == 3 && h.Descriptor.Handles[0].Label == "Kaynak" && h.Descriptor.Handles[1].OfX == "cx" && h.Descriptor.Handles[2].Param == "a", G57Err(h));
            G57Rejects("bilerek-boz: bilinmeyen tutamak türü 'bunu mu demek istediniz' ile reddedilir", G57Parse(pars, ", \"handles\": [ { \"kind\": \"pont\", \"x\": \"cx\", \"y\": \"cy\" } ]"), "bilinmeyen tutamak türü", "bunu mu demek istediniz: 'point'", "point, radius, angle");
            G57Rejects("bilerek-boz: tutamağın andığı parametre yoksa reddedilir", G57Parse(pars, ", \"handles\": [ { \"kind\": \"point\", \"x\": \"cx\", \"y\": \"cz\" } ]"), "\"cz\"", "bunu mu demek istediniz");
            G57Rejects("bilerek-boz: tutamak renk parametresine bağlanırsa reddedilir", G57Parse(pars, ", \"handles\": [ { \"kind\": \"radius\", \"of\": \"cx,cy\", \"param\": \"col\" } ]"), "tutamağa bağlanamaz", "renk");
            G57Rejects("bilerek-boz: tutamak seçim parametresine bağlanırsa reddedilir", G57Parse(pars, ", \"handles\": [ { \"kind\": \"point\", \"x\": \"kind\", \"y\": \"cy\" } ]"), "tutamağa bağlanamaz", "seçim");
            G57Rejects("bilerek-boz: radius tutamağında 'of' eksikse reddedilir", G57Parse(pars, ", \"handles\": [ { \"kind\": \"radius\", \"param\": \"r\" } ]"), "'of' ister");
            G57Rejects("bilerek-boz: handles liste değilse reddedilir", G57Parse(pars, ", \"handles\": { \"kind\": \"point\" }"), "liste olmalı");

            Console.WriteLine("  -- G57-A.1 styles");
            const string spars = "uniform float amp; // @label \"A\" @min 0 @max 10 @default 5 @desc \"x\"\nuniform half3 col; // @color @desc \"x\"\n" +
                                 "uniform float kind; // @choice \"Kıvılcım|Konfeti\" @desc \"x\"\nuniform float n; // @int @min 1 @max 9 @default 3 @desc \"x\"";
            var s = G57Parse(spars, ", \"styles\": [ { \"name\": \"Güçlü\", \"params\": { \"amp\": 9, \"col\": \"#ff8800\", \"kind\": \"Konfeti\", \"n\": 7 }, \"envelope\": { \"decayMs\": 800 } } ]");
            Check("İyi: stil (sayı + renk + seçenek adı + tamsayı + kısmi zarf) ayrıştırılır", s.Success && s.Descriptor.Styles.Count == 1 &&
                  s.Descriptor.Styles[0].Floats["amp"] == 9 && s.Descriptor.Styles[0].Floats["kind"] == 1 && s.Descriptor.Styles[0].Colors["col"] == "#FF8800" && s.Descriptor.Styles[0].Envelope != null, G57Err(s));
            G57Rejects("bilerek-boz: stilde tanımsız parametre 'bunu mu demek istediniz' ile reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"ampp\": 3 } } ]"), "tanımsız parametre 'ampp'", "bunu mu demek istediniz: 'amp'");
            G57Rejects("bilerek-boz: stilde aralık dışı değer reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"amp\": 99 } } ]"), "aralık dışında", "0..10");
            G57Rejects("bilerek-boz: stilde tamsayı parametreye kesirli değer reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"n\": 2.5 } } ]"), "tamsayı olmalı");
            G57Rejects("bilerek-boz: stilde olmayan seçenek adı reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"kind\": \"Kar\" } } ]"), "bir seçenek değil", "Kıvılcım | Konfeti");
            G57Rejects("bilerek-boz: stilde geçersiz renk reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"col\": \"kirmizi\" } } ]"), "#RRGGBB");
            G57Rejects("bilerek-boz: aynı stil adı iki kez reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"amp\": 1 } }, { \"name\": \"x\", \"params\": { \"amp\": 2 } } ]"), "aynı ad iki kez");
            G57Rejects("bilerek-boz: stilde bilinmeyen zarf alanı reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"amp\": 1 }, \"envelope\": { \"decayy\": 5 } } ]"), "bilinmeyen zarf alanı");
            G57Rejects("bilerek-boz: stilde bozuk zarf eğrisi reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"X\", \"params\": { \"amp\": 1 }, \"envelope\": { \"curve\": \"outexpo\" } } ]"), "envelope.curve");
            G57Rejects("bilerek-boz: 8'den fazla stil reddedilir", G57Parse(spars, ", \"styles\": [" + string.Join(",", Enumerable.Range(0, 9).Select(i => "{ \"name\": \"S" + i + "\", \"params\": { \"amp\": 1 } }")) + "]"), "en çok 8");
            G57Rejects("bilerek-boz: boş stil (params ve envelope yok) reddedilir", G57Parse(spars, ", \"styles\": [ { \"name\": \"Boş\" } ]"), "hiçbir şeyi değiştirmiyor");
        }

        // ---------------------------------------------------------------- 2. eski davranış

        private static string G57Hashes(string code, string presetJson = null)
        {
            var d = Descriptor(code);
            var sb = new StringBuilder();
            using (var src = GoldenImage(GW, GH))
                foreach (double frac in new[] { 0.12, 0.4, 0.7 })
                    foreach (int seed in new[] { 1234, 77 })
                    {
                        using (var dst = G57Render(code, presetJson, d.Meta.Envelope.TotalMs / 1000.0 * frac, seed, 1f, src))
                            sb.Append(Sha(ToBytes(dst)).Substring(0, 12)).Append(' ');
                    }
            return sb.ToString().Trim();
        }

        private static void G57Legacy()
        {
            Console.WriteLine("  -- G57-A.2 eski davranış: varsayılan çıktı G41 sürümüyle BAYT BAYT aynı");
            foreach (var kv in G57Baseline)
            {
                string now = G57Hashes(kv.Key);
                Check(kv.Key + ": varsayılan ayarda çıktı G57 öncesiyle bayt bayt aynı (6 örnek: 3 zaman × 2 tohum)", now == kv.Value, now == kv.Value ? null : "beklenen " + kv.Value + " ← bulunan " + now);
            }

            // bilerek-boz: bir parametreyi varsayılandan ayırırsak karşılaştırma DÜŞMELİ (kontrol gerçekten bit yakalıyor)
            Check("bilerek-boz: lightleak 'Nokta' kaynağı seçilirse eski özetle EŞLEŞMEZ (kontrol bit yakalıyor)",
                G57Hashes("lightleak", "{\"params\":{\"origin\":1}}") != G57Baseline["lightleak"]);
            Check("bilerek-boz: flash 'Işınsal' seçilirse eski özetle EŞLEŞMEZ", G57Hashes("flash", "{\"params\":{\"shape\":1}}") != G57Baseline["flash"]);
            Check("bilerek-boz: shockring 'Çift' seçilirse eski özetle EŞLEŞMEZ", G57Hashes("shockring", "{\"params\":{\"kind\":1}}") != G57Baseline["shockring"]);

            // Eski preset JSON'u (yeni parametrelerden habersiz) hâlâ açılır ve varsayılan görünümü verir
            string oldPreset = "{\"schemaVersion\":1,\"params\":{\"speed\":0.15,\"strength\":0.9,\"color\":\"#FF8A3D\",\"color2\":\"#FFD36B\"},\"envelope\":{\"attackMs\":300,\"holdMs\":1200,\"decayMs\":800,\"curve\":\"smooth\"}}";
            var oldParse = PresetValues.TryParse(oldPreset, Descriptor("lightleak"));
            Check("Eski lightleak preset'i (4 parametre) açılır, uyarısız, varsayılan görünümle bayt bayt aynı", oldParse.Success && oldParse.Values.Warnings.Count == 0 &&
                  G57Hashes("lightleak", oldPreset) == G57Baseline["lightleak"]);
            Check("Eski 'sparks' preset'i (6 parametre) açılır", PresetValues.TryParse("{\"params\":{\"cx\":0.3,\"cy\":0.4,\"speed\":1.2,\"gravity\":0.6,\"size\":5,\"color\":\"#FFC04A\"}}", Descriptor("sparks")).Success);

            // Eski efektler (46 + st_*): yeni özelliği YOK, dökümleri değişmedi
            var changed = new HashSet<string>(G57AllCodes.Concat(G58Codes).Concat(G51Codes).Concat(new[] { "colorkey", "radialburst" }).Concat(K1Codes).Concat(K2Codes).Concat(G102Codes).Concat(T41Codes).Concat(new[] { "rimlight" }));   // G63: colorkey de yeni (@choice kullanır)   // G58: çok geçişli yeni efektler de "eski" sayılmaz
            int checkedCount = 0; var bad = new List<string>();
            foreach (var e in BuiltInEffects.LoadAll())
            {
                if (changed.Contains(e.Code) || e.Code.StartsWith("sc_", StringComparison.Ordinal)) continue;   // G52: sc_ efektleri de yeni
                checkedCount++;
                var d = e.Descriptor;
                string json = d.ToJson();
                if (d.Handles.Count > 0 || d.Styles.Count > 0 || d.Params.Any(p => p.Choices != null || p.IsInt || p.Group != null || p.HasDice) ||
                    json.Contains("\"handles\"") || json.Contains("\"styles\"") || json.Contains("\"choices\"") || json.Contains("\"isInt\"") || json.Contains("\"group\"") || json.Contains("\"dice\""))
                    bad.Add(e.Code);
            }
            Check("Dokunulmayan " + checkedCount + " yerleşik efekt: yeni özellik yok, ToJson dökümü yeni alan içermez", bad.Count == 0 && checkedCount >= 30, string.Join(",", bad));
            Check("bilerek-boz: v3 özellikli efektlerin ToJson dökümü yeni alanları İÇERİR (kontrol körleşmedi)", Descriptor("sparks").ToJson().Contains("\"choices\"") && Descriptor("sparks").ToJson().Contains("\"handles\"") && Descriptor("sparks").ToJson().Contains("\"styles\""));
        }

        // ---------------------------------------------------------------- 3. katalog

        private static void G57Catalog()
        {
            Console.WriteLine("  -- G57-A.3 tutamak ve stil sözleşmesi (16 efekt)");
            foreach (string code in G57HandlesOnly)
            {
                var d = Descriptor(code);
                Check(code + ": nokta tutamağı + 3 stil", d.Handles.Any(h => h.Kind == "point") && d.Styles.Count >= 3 && d.Styles.Count <= 6, "tutamak " + d.Handles.Count + ", stil " + d.Styles.Count);
            }
            foreach (string code in G57StylesOnly)
            {
                var d = Descriptor(code);
                Check(code + ": 3–4 stil, 'Gelişmiş' parametre var, zar aralığı var", d.Styles.Count >= 3 && d.Styles.Count <= 6 && d.Params.Any(p => p.Group == "advanced") && d.Params.Any(p => p.HasDice), "stil " + d.Styles.Count);
            }
            foreach (string code in G57Rich)
            {
                var d = Descriptor(code);
                Check(code + ": tutamak + ≥ 4 stil + çeşit/seçim parametresi", d.Handles.Count >= 1 && d.Styles.Count >= 4 && d.Params.Any(p => p.Choices != null), "tutamak " + d.Handles.Count + ", stil " + d.Styles.Count);
            }
            var sp = Descriptor("sparks");
            Check("sparks: 5 çeşit (Kıvılcım · Konfeti · Yıldız · Kar · Kor), Adet @int 8–64 varsayılan 48", sp.Params.First(p => p.Name == "kind").Choices.SequenceEqual(new[] { "Kıvılcım", "Konfeti", "Yıldız", "Kar", "Kor" }) &&
                  sp.Params.First(p => p.Name == "count").IsInt && sp.Params.First(p => p.Name == "count").Min == 8 && sp.Params.First(p => p.Name == "count").Max == 64 && sp.Params.First(p => p.Name == "count").Default == 48);
            Check("sparks: yön açı tutamağı + kaynak nokta tutamağı + 5 stil (adlar)", sp.Handles.Any(h => h.Kind == "angle" && h.Param == "dir") && sp.Handles.Any(h => h.Kind == "point") &&
                  new[] { "Kaynak ateşi", "Konfeti patlaması", "Kar yağışı", "Kor yükselişi", "Altın yağmur" }.All(n => sp.Styles.Any(s => s.Name == n)));
            Check("lightleak: Kaynak seçimi 'Otomatik (üst + sol)' ile başlar (= eski görünüm), Leke sayısı 1–4 @int, Hareket 3 seçenek",
                Descriptor("lightleak").Params.First(p => p.Name == "origin").Choices[0].StartsWith("Otomatik") && Descriptor("lightleak").Params.First(p => p.Name == "blobs").IsInt &&
                Descriptor("lightleak").Params.First(p => p.Name == "motion").Choices.Length == 3);
            Check("shockring: Çeşit Tek · Çift · Dalgalı; flash: Şekil Tam ekran · Işınsal · Yatay şerit",
                Descriptor("shockring").Params.First(p => p.Name == "kind").Choices.SequenceEqual(new[] { "Tek", "Çift", "Dalgalı" }) && Descriptor("flash").Params.First(p => p.Name == "shape").Choices.SequenceEqual(new[] { "Tam ekran", "Işınsal", "Yatay şerit" }));

            // ToJson: döküm geçerli JSON, yeni alanlar var
            var j = JObject.Parse(sp.ToJson());
            Check("sparks ToJson: params[kind].choices, params[count].isInt, handles[], styles[] (LLM bunlardan öğrenir)",
                j["params"].First(x => (string)x["name"] == "kind")["choices"] != null && (bool)j["params"].First(x => (string)x["name"] == "count")["isInt"] && ((JArray)j["handles"]).Count == 2 && ((JArray)j["styles"]).Count == 5);

            // Her stil: parametreleri geçerli, derleniyor, tepe karesi girdiden farklı
            Console.WriteLine("  -- G57-A.3 hızlı stiller: derleme + tepe karesi ≠ girdi + şerit (g57a_stiller.png)");
            var rows = G57AllCodes.Where(c => Descriptor(c).Styles.Count > 0).ToList();
            const int cw = 160, ch = 90, lab = 14;
            int maxCols = rows.Max(c => Descriptor(c).Styles.Count) + 2;
            using (var sheet = NewBitmap(maxCols * cw, rows.Count * (ch + lab)))
            using (var sc = new SKCanvas(sheet))
            using (var font = new SKFont(SKTypeface.Default, 11))
            using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
            using (var src = G57Scene(VW, VH))
            {
                sc.Clear(new SKColor(24, 24, 24));
                int stylesTotal = 0, stylesDifferent = 0; var same = new List<string>();
                for (int r = 0; r < rows.Count; r++)
                {
                    string code = rows[r]; var d = Descriptor(code);
                    double t = G57Peak(code);
                    var variants = new List<Tuple<string, string>> { Tuple.Create("girdi", (string)null), Tuple.Create("varsayılan", "{}") };
                    variants.AddRange(d.Styles.Select(s => Tuple.Create(s.Name, G57Style(d, s))));
                    for (int c = 0; c < variants.Count; c++)
                    {
                        using (var full = variants[c].Item2 == null ? null : G57Render(code, variants[c].Item2, t, 1234, 1f, src))
                        using (var tile = Downscale(full ?? src, cw, ch))
                        using (var img = SKImage.FromBitmap(tile))
                        {
                            sc.DrawImage(img, c * cw, r * (ch + lab));
                            if (c >= 2)
                            {
                                stylesTotal++;
                                if (G57Lit(src, full) >= LitMin) stylesDifferent++; else same.Add(code + "/" + variants[c].Item1);
                            }
                        }
                        sc.DrawText(code + ": " + variants[c].Item1, c * cw + 3, r * (ch + lab) + ch + 11, font, white);
                    }
                }
                SavePng(sheet, Path.Combine(_work, "g57a_stiller.png"));
                Check("Her hızlı stil derlenir ve tepe karesi girdiden farklı (" + stylesDifferent + "/" + stylesTotal + ") → g57a_stiller.png", stylesTotal >= 50 && stylesDifferent == stylesTotal, string.Join(", ", same));
            }
            // Stiller varsayılandan ayırt edilebilir
            int indist = 0, nStyles = 0;
            using (var src = G57Scene(VW, VH))
                foreach (string code in G57AllCodes)
                {
                    var d = Descriptor(code); double t = G57Peak(code);
                    using (var defImg = G57Render(code, "{}", t, 1234, 1f, src))
                        foreach (var s in d.Styles)
                        {
                            nStyles++;
                            using (var st = G57Render(code, G57Style(d, s), t, 1234, 1f, src)) if (G57Lit(defImg, st) < LitMin) indist++;
                        }
                }
            Check("Stiller varsayılandan ayırt edilebilir (en çok 4 stil varsayılanla aynı görünür — lightleak \"Klasik film\", shockring \"Klasik şok\" bilerek varsayılandır: " + indist + "/" + nStyles + ")", indist <= 4, indist.ToString());
            using (var src = G57Scene(VW, VH))
            using (var a = G57Render("shake", "{}", 0.08, 1234, 1f, src))
            using (var b = G57Render("shake", "{}", 0.08, 1234, 1f, src))
                Check("bilerek-boz: iki özdeş görüntü 'ayırt edilemez' sayılır (karşılaştırıcı sıfır farkı bulur)", G57Diff(a, b) < 0.02);
        }

        // ---------------------------------------------------------------- 4. zar

        private static void G57Dice()
        {
            Console.WriteLine("  -- G57-A.4 zar: belirlenimli, tohuma bağlı, aralıkta");
            int checkedEffects = 0, rangeBad = 0, repeatBad = 0, diffGood = 0;
            foreach (string code in G57AllCodes)
            {
                var d = Descriptor(code);
                if (!d.Params.Any(p => p.HasDice)) continue;
                checkedEffects++;
                var a = ParamDice.Roll(d, 12); var b = ParamDice.Roll(d, 12);
                if (!a.OrderBy(x => x.Key).SequenceEqual(b.OrderBy(x => x.Key))) repeatBad++;
                if (a.Count != d.Params.Count(p => p.HasDice)) repeatBad++;
                foreach (var kv in a)
                {
                    var p = d.Params.First(x => x.Name == kv.Key);
                    if (kv.Value < p.DiceMin - 1e-9 || kv.Value > p.DiceMax + 1e-9 || kv.Value < p.Min || kv.Value > p.Max || (p.IsDiscrete && kv.Value != Math.Floor(kv.Value))) rangeBad++;
                }
                // 20 farklı tohum: en az 10 ayrı sonuç
                var distinct = Enumerable.Range(1, 20).Select(s => string.Join(",", ParamDice.Roll(d, s).OrderBy(x => x.Key).Select(x => x.Value.ToString("0.###", CultureInfo.InvariantCulture)))).Distinct().Count();
                if (distinct >= 10) diffGood++;
            }
            Check("Zar: aynı tohum 2 kez → aynı değerler (" + checkedEffects + " efekt)", repeatBad == 0 && checkedEffects >= 10, repeatBad + " tutarsız");
            Check("Zar: değerler @dice aralığında, Min..Max içinde, tamsayı/seçim parametreleri tamsayı", rangeBad == 0, rangeBad + " aralık dışı");
            Check("Zar: farklı tohum → farklı değerler (20 tohumda ≥ 10 ayrı sonuç, " + diffGood + "/" + checkedEffects + " efekt)", diffGood == checkedEffects, diffGood + "/" + checkedEffects);

            // bilerek-boz: tohumu yok sayan zar "farklı tohum → farklı" kontrolünden DÜŞMELİ
            var sparks = Descriptor("sparks");
            Func<int, string> brokenRoll = seed => string.Join(",", sparks.Params.Where(p => p.HasDice).Select(p => ((p.DiceMin + p.DiceMax) / 2).ToString("0.###", CultureInfo.InvariantCulture)));
            Check("bilerek-boz: tohumu yok sayan zar, 20 tohumda 1 ayrı sonuç verir → kontrol onu yakalar", Enumerable.Range(1, 20).Select(brokenRoll).Distinct().Count() < 10);
            Check("Zar efekt tohumu: SeedFor 1..16777215 aralığında ve belirlenimli", Enumerable.Range(0, 200).All(i => ParamDice.SeedFor(i) >= 1 && ParamDice.SeedFor(i) <= 16777215) && ParamDice.SeedFor(5) == ParamDice.SeedFor(5) && ParamDice.SeedFor(5) != ParamDice.SeedFor(6));

            // Zarlı değerler gerçekten farklı görüntü verir (sparks, 3 tohum)
            using (var src = G57Scene(VW, VH))
            {
                var imgs = new List<SKBitmap>();
                var d = Descriptor("sparks");
                foreach (int seed in new[] { 1, 2, 3 })
                {
                    var rolled = ParamDice.Roll(d, seed);
                    var o = new JObject { ["params"] = new JObject(rolled.Select(kv => new JProperty(kv.Key, kv.Value))) };
                    imgs.Add(G57Render("sparks", o.ToString(), 0.12, ParamDice.SeedFor(seed), 1f, src));
                }
                Check("Zarlı sparks: 3 tohum → 3 farklı görüntü", G57Lit(imgs[0], imgs[1]) >= LitMin && G57Lit(imgs[1], imgs[2]) >= LitMin && G57Lit(imgs[0], imgs[2]) >= LitMin);
                foreach (var i in imgs) i.Dispose();
            }
        }

        // ---------------------------------------------------------------- 5. ayrık değerler (keyframe)

        private static void G57Quantize()
        {
            Console.WriteLine("  -- G57-A.5 @int / @choice ara değer: aşağı yuvarlanır (keyframe 'step' gibi)");
            using (var src = G57Scene(VW, VH))
            {
                Func<string, SKBitmap> count = v => G57Render("sparks", "{\"params\":{\"count\":" + v + ",\"kind\":1}}", 0.12, 1234, 1f, src);
                using (var c47 = count("47")) using (var c479 = count("47.9")) using (var c48 = count("48"))
                {
                    Check("Adet 47,9 → 47 gibi çizer (aşağı yuvarla), 48'den FARKLI", G57Diff(c47, c479) < 1e-9 && G57Diff(c479, c48) > 0);
                    Check("bilerek-boz: yuvarlamayan sürüm (47,9 ≈ 48 sanılırsa) bu kontrolde düşerdi: 47,9 ile 48 görüntüsü eşit DEĞİL", G57Diff(c479, c48) > 0);
                }
                Func<string, SKBitmap> kind = v => G57Render("sparks", "{\"params\":{\"kind\":" + v + "}}", 0.12, 1234, 1f, src);
                using (var k1 = kind("1")) using (var k19 = kind("1.9")) using (var k2 = kind("2"))
                    Check("Çeşit 1,9 → 1 (Konfeti) gibi çizer, 2 (Yıldız)'dan farklı", G57Diff(k1, k19) < 1e-9 && G57Lit(k19, k2) >= LitMin);
            }
            var d = Descriptor("sparks");
            Check("EffectParam.Quantize: 47,9 → 47, 48 → 48, ondalık parametrede olduğu gibi", d.Params.First(p => p.Name == "count").Quantize(47.9) == 47 && d.Params.First(p => p.Name == "count").Quantize(48.0) == 48 &&
                  d.Params.First(p => p.Name == "speed").Quantize(1.37) == 1.37);
        }

        /// <summary>BGRA tamponda üç kanalı da ≥ 235 olan (neredeyse beyaz) piksellerin oranı.</summary>
        private static double G57WhiteFraction(byte[] bgra)
        {
            int n = 0, total = bgra.Length / 4;
            for (int i = 0; i < bgra.Length; i += 4) if (bgra[i] >= 235 && bgra[i + 1] >= 235 && bgra[i + 2] >= 235) n++;
            return total == 0 ? 0 : (double)n / total;
        }

        // ---------------------------------------------------------------- 6. görünüm: çeşit şeridi, uEnv = 0

        private static void G57Looks()
        {
            Console.WriteLine("  -- G57-A.6 çeşitler: tepe karesi şeridi (g57a_cesitler.png) + uEnv = 0 → girdi");
            var cases = new List<Tuple<string, string, string, double>>();   // etiket, kod, ön ayar, zaman(sn)
            string[] kinds = { "Kıvılcım", "Konfeti", "Yıldız", "Kar", "Kor" };
            for (int i = 0; i < 5; i++)
                cases.Add(Tuple.Create("sparks: " + kinds[i], "sparks", "{\"params\":{\"kind\":" + i + ",\"count\":48" + (i >= 3 ? ",\"cy\":0.2,\"dir\":90,\"spread\":200,\"gravity\":0.4,\"speed\":2.4,\"color\":\"#EAF4FF\"" : "") + "}}", 0.2));
            string[] rings = { "Tek", "Çift", "Dalgalı" };
            for (int i = 0; i < 3; i++) cases.Add(Tuple.Create("shockring: " + rings[i], "shockring", "{\"params\":{\"kind\":" + i + "}}", 0.1));
            string[] shapes = { "Tam ekran", "Işınsal", "Yatay şerit" };
            for (int i = 0; i < 3; i++) cases.Add(Tuple.Create("flash: " + shapes[i], "flash", "{\"params\":{\"shape\":" + i + ",\"strength\":1}}", 0.05));
            string[] motions = { "Kay", "Sabit", "Nefes al" };
            for (int i = 0; i < 3; i++) cases.Add(Tuple.Create("lightleak: " + motions[i], "lightleak", "{\"params\":{\"motion\":" + i + ",\"origin\":1,\"sx\":0,\"sy\":0.4,\"blobs\":3}}", 0.9));
            cases.Add(Tuple.Create("lightleak: Otomatik 4 leke", "lightleak", "{\"params\":{\"blobs\":4}}", 1.1));

            const int cw = 240, ch = 135, lab = 15, cols = 4;
            int rows = (cases.Count + cols - 1) / cols;
            int bright = 0;
            using (var sheet = NewBitmap(cols * cw, rows * (ch + lab)))
            using (var sc = new SKCanvas(sheet))
            using (var font = new SKFont(SKTypeface.Default, 11))
            using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
            using (var src = G57Scene(VW, VH))
            {
                sc.Clear(new SKColor(24, 24, 24));
                for (int i = 0; i < cases.Count; i++)
                {
                    var cs = cases[i];
                    using (var full = G57Render(cs.Item2, cs.Item3, cs.Item4, 1234, 1f, src))
                    {
                        bool differs = G57Lit(src, full) >= LitMin;
                        if (differs) bright++;
                        else Console.WriteLine("    UYARI: tepe karesi girdiden farksız: " + cs.Item1);
                        using (var tile = Downscale(full, cw, ch)) using (var img = SKImage.FromBitmap(tile)) sc.DrawImage(img, (i % cols) * cw, (i / cols) * (ch + lab));
                    }
                    sc.DrawText(cs.Item1, (i % cols) * cw + 3, (i / cols) * (ch + lab) + ch + 11, font, white);
                }
                SavePng(sheet, Path.Combine(_work, "g57a_cesitler.png"));
            }
            Check("Her yeni çeşidin (" + cases.Count + ": sparks 5, shockring 3, flash 3, lightleak 4) tepe karesi girdiden farklı → g57a_cesitler.png", bright == cases.Count, bright + "/" + cases.Count);

            // lightleak Nokta kipi (Kay/Sabit/Nefes al) tepe anında "yanmamalı": neredeyse beyaz (üç kanal ≥ 235) piksel oranı küçük kalır
            using (var src = G57Scene(VW, VH))
            {
                double worstBurn = 0; string worstName = "";
                foreach (var cs in cases.Where(c => c.Item2 == "lightleak" && c.Item3.Contains("\"origin\":1")))
                    using (var full = G57Render(cs.Item2, cs.Item3, cs.Item4, 1234, 1f, src))
                    {
                        double f = G57WhiteFraction(ToBytes(full));
                        if (f > worstBurn) { worstBurn = f; worstName = cs.Item1; }
                    }
                Check("lightleak Nokta (Kay/Sabit/Nefes al) tepe karesinde neredeyse beyaz piksel en çok %" + F(worstBurn * 100, "0.0") + " (" + worstName + ") ≤ %12", worstBurn <= 0.12);
                var allWhite = new byte[VW * VH * 4];
                for (int i = 0; i < allWhite.Length; i++) allWhite[i] = 255;
                Check("bilerek-boz: 'yanık' ölçüsü tamamen beyaz kareyi %100 diye ölçer", G57WhiteFraction(allWhite) > 0.99);
            }

            // uIntensity = 0: hiç çeşit görüntüyü değiştirmemeli. Overlay efektlerde sonuç bayt bayt girdi.
            int bad = 0;
            using (var src = G57Scene(VW, VH))
            {
                var inB = ToBytes(src);
                foreach (var cs in cases)
                    using (var full = G57Render(cs.Item2, cs.Item3, cs.Item4, 1234, 0f, src))
                        if (!ToBytes(full).SequenceEqual(inB)) { bad++; Console.WriteLine("    şiddet 0 farkı: " + cs.Item1); }
                Check("Şiddet (uIntensity) 0 → bütün yeni çeşitlerde çıktı BAYT BAYT girdi (" + cases.Count + " durum)", bad == 0, bad + " farklı");
                using (var on = G57Render("sparks", cases[1].Item3, 0.2, 1234, 1f, src))
                    Check("bilerek-boz: etkin konfeti, 'girdiyle bayt bayt aynı' kontrolünden DÜŞER", !ToBytes(on).SequenceEqual(inB));
            }
            // Çeşitler birbirinden farklı görünür
            using (var src = G57Scene(VW, VH))
            {
                var imgs = Enumerable.Range(0, 5).Select(i => G57Render("sparks", "{\"params\":{\"kind\":" + i + "}}", 0.2, 1234, 1f, src)).ToList();
                bool allDifferent = true;
                for (int a = 0; a < 5; a++) for (int b = a + 1; b < 5; b++) if (G57Lit(imgs[a], imgs[b]) < 8) { allDifferent = false; Console.WriteLine("    benzer çeşit: " + a + " ~ " + b); }
                Check("sparks'ın 5 çeşidi birbirinden ayırt edilebilir", allDifferent);
                foreach (var i in imgs) i.Dispose();
            }
            // Yayılma/yön: dar huzme yalnız yönünde ışık verir
            using (var src = G57Scene(VW, VH))
            using (var right = G57Render("sparks", "{\"params\":{\"spread\":60,\"dir\":0,\"cx\":0.2,\"count\":16}}", 0.12, 1234, 1f, src))
            using (var left = G57Render("sparks", "{\"params\":{\"spread\":60,\"dir\":180,\"cx\":0.8,\"count\":16}}", 0.12, 1234, 1f, src))
            {
                long rightLit = G57LitColumns(right, src, VW * 25 / 100, VW), leftLit = G57LitColumns(right, src, 0, VW * 15 / 100);
                long leftBeamLit = G57LitColumns(left, src, 0, VW * 75 / 100), rightOfBeam = G57LitColumns(left, src, VW * 85 / 100, VW);
                Check("Yayılma 60° / Yön 0: ışık yalnız sağa saçılır (sağda " + rightLit + " piksel, solda " + leftLit + ")", rightLit > 60 && leftLit < rightLit / 20);
                Check("Yayılma 60° / Yön 180: ışık yalnız sola saçılır (solda " + leftBeamLit + " piksel, sağda " + rightOfBeam + ")", leftBeamLit > 60 && rightOfBeam < leftBeamLit / 20);
                Check("bilerek-boz: yönü yok sayan karşılaştırma ('sağ huzme' = 'sol huzme') başarısız olur", G57Lit(right, left) >= LitMin);
            }
        }

        /// <summary>[x0, x1) sütunlarında girdiden belirgin (toplam kanal farkı > 30) farklı piksel sayısı.</summary>
        private static long G57LitColumns(SKBitmap img, SKBitmap src, int x0, int x1)
        {
            byte[] a = ToBytes(img), b = ToBytes(src);
            long n = 0;
            for (int y = 0; y < img.Height; y++)
                for (int x = x0; x < x1 && x < img.Width; x++)
                {
                    int i = (y * img.Width + x) * 4;
                    if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 30) n++;
                }
            return n;
        }

        // ---------------------------------------------------------------- 7. çeşit sayıları ve hız

        private static void G57Parity()
        {
            // GPU/CPU paritesi RenderSandbox'ın işidir (Program.G57.cs, G54 tablosu): burada yalnız çeşit sayıları sabitlenir.
            Console.WriteLine("  -- G57-A.7 çeşit sayıları (RenderSandbox paritesi bunlara göre kurulur)");
            Check("Çeşit sayıları: sparks 5, shockring 3, flash 3, lightleak hareket 3 / kaynak 2", Descriptor("sparks").Params.First(p => p.Name == "kind").Choices.Length == 5 && Descriptor("shockring").Params.First(p => p.Name == "kind").Choices.Length == 3 &&
                  Descriptor("flash").Params.First(p => p.Name == "shape").Choices.Length == 3 && Descriptor("lightleak").Params.First(p => p.Name == "motion").Choices.Length == 3 && Descriptor("lightleak").Params.First(p => p.Name == "origin").Choices.Length == 2);
        }

        private static void G57Speed()
        {
            Console.WriteLine("  -- G57-A.8 hız tablosu (1080p, ms/kare, 3 ölçümün en iyisi; strict değilken aşım yalnız uyarıdır)");
            bool strict = G57Strict;
            using (var big = GoldenImage(1920, 1080))
            {
                byte[] input = ToBytes(big), output = new byte[input.Length];
                // sparks: 4 zaman × {varsayılan, 64 adet}. Zarf 1500 ms uzatılır ki 1,0 sn'de de etkin olsun (en kötü durum)
                string longEnv = "\"envelope\":{\"decayMs\":1500}";
                double worstDefault = 0, worst64 = 0;
                foreach (double t in new[] { 0.02, 0.3, 0.6, 1.0 })
                {
                    double a = G57Ms1080("sparks", "{" + longEnv + "}", t, input, output);
                    double b = G57Ms1080("sparks", "{\"params\":{\"count\":64}," + longEnv + "}", t, input, output);
                    worstDefault = Math.Max(worstDefault, a); worst64 = Math.Max(worst64, b);
                    Console.WriteLine("    sparks t=" + F(t) + " sn: varsayılan " + F(a, "0.0") + " ms · 64 adet " + F(b, "0.0") + " ms");
                }
                Check("sparks 1080p: 4 zamanın en kötüsü varsayılanda " + F(worstDefault, "0.0") + " ms (≤ 250; K-043: sparks ağır efekt, yeniden tasarım sonra)", !strict || worstDefault <= 250);
                Check("sparks 1080p: 64 adette 4 zamanın en kötüsü " + F(worst64, "0.0") + " ms (≤ 250)", !strict || worst64 <= 250);
                if (worstDefault > 250) Console.WriteLine("    UYARI (strict değil / makine yüklü olabilir): sparks varsayılan en kötü " + F(worstDefault, "0.0") + " ms > 250");
                for (int kind = 1; kind <= 4; kind++)
                {
                    double w = 0;
                    foreach (double t in new[] { 0.02, 0.3, 0.6, 1.0 }) w = Math.Max(w, G57Ms1080("sparks", "{\"params\":{\"count\":64,\"kind\":" + kind + "}," + longEnv + "}", t, input, output));
                    Console.WriteLine("    sparks çeşit " + kind + " (64 adet) en kötü: " + F(w, "0.0") + " ms");
                    Check("sparks çeşit " + kind + " 64 adet 1080p en kötü " + F(w, "0.0") + " ms (≤ 250)", !strict || w <= 250);
                }
                // diğer değişen efektler en pahalı seçenekte. Üçüncü değer = kapı (ms): efektin VARSAYILANI ve normal çeşitleri 100 kapısında kalır;
                // "AĞIR AYAR" diye adlananlar (lightleak 4 leke, Nokta kaynağı) kullanıcının bilerek seçtiği pahalı ayardır → 250 kapısı (önizleme yavaşlar, dışa aktarma etkilenmez).
                var heavy = new[]
                {
                    Tuple.Create("lightleak", "{}", 100, "varsayılan"),
                    Tuple.Create("lightleak", "{\"params\":{\"blobs\":3}}", 250, "AĞIR AYAR: 3 leke"),
                    Tuple.Create("lightleak", "{\"params\":{\"origin\":1,\"blobs\":4,\"motion\":2}}", 250, "AĞIR AYAR: Nokta + 4 leke"),
                    Tuple.Create("lightleak", "{\"params\":{\"blobs\":4}}", 250, "AĞIR AYAR: 4 leke"),
                    Tuple.Create("shockring", "{\"params\":{\"kind\":1}}", 100, "Çift"),
                    Tuple.Create("shockring", "{\"params\":{\"kind\":2}}", 100, "Dalgalı"),
                    Tuple.Create("flash", "{\"params\":{\"shape\":1}}", 100, "Işınsal"),
                    Tuple.Create("flash", "{\"params\":{\"shape\":2}}", 100, "Yatay şerit"),
                };
                foreach (var h in heavy)
                {
                    double ms = G57Ms1080(h.Item1, h.Item2, Descriptor(h.Item1).Meta.Envelope.TotalMs / 1000.0 * 0.3, input, output);
                    Console.WriteLine("    " + h.Item1 + " " + h.Item4 + " → " + F(ms, "0.0") + " ms");
                    Check(h.Item1 + " 1080p " + h.Item4 + ": " + F(ms, "0.0") + " ms (≤ " + h.Item3 + ")", !strict || ms <= h.Item3);
                }
                // bilerek-boz: ağır ayar kapısı (250) varsayılan kapısından (100) AYRI tutulur; biri ötekine karışırsa bu düşer
                Check("bilerek-boz: ağır ayar kapısı 250, varsayılan ve normal çeşit kapısı 100 (karışmaz)", heavy.Where(x => x.Item4.StartsWith("AĞIR")).All(x => x.Item3 == 250) && heavy.Where(x => !x.Item4.StartsWith("AĞIR")).All(x => x.Item3 == 100));
            }
        }

        /// <summary>1080p'de bir efektin ms/kare'si (en iyi 3 ölçüm × 5 kare ortalaması), efektin yerel zamanı localSec.</summary>
        private static double G57Ms1080(string code, string presetJson, double localSec, byte[] input, byte[] output)
        {
            using (var fx = CompileOrThrow(code))
            using (var chain = new EffectChain { Fps = 30 })
            {
                chain.Items.Add(Instance(fx, code, 0.0, GoldenSeed, presetJson));
                chain.Render(input, output, 1920, 1080, localSec);
                double best = double.MaxValue;
                for (int rep = 0; rep < 3; rep++)
                {
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 5; i++) chain.Render(input, output, 1920, 1080, localSec);
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 5);
                }
                return best;
            }
        }
    }
}
