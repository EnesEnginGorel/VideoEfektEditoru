using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Effects.Glsl;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.UI;
using MyProject.UI.Effects;

namespace ShaderUiSandbox
{
    /// <summary>
    /// G33: GLSL / ShaderToy / ISF → SkSL dönüştürücü ve GlslImportForm testleri.
    /// Girdiler GlslSamples.cs'te (hepsi bu proje için elle yazıldı). Kontrol kaydı Program.Check'e delege edilir.
    /// </summary>
    internal static class GlslTests
    {
        private static Action<string, bool, string> _check;
        private static string _dir;

        private static void Check(string name, bool ok, string detail = null) { _check(name, ok, detail); }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>SkSL'i derleyip örnek karenin üstünde çizer (160x90, seed 1234). timeSeconds: zarf zamanı (0 = zarf kapalı).</summary>
        private static byte[] Render(string sksl, byte[] input, int w, int h, double timeSeconds)
        {
            DescriptorResult parsed = EffectDescriptor.Parse(sksl);
            if (!parsed.Success) throw new InvalidOperationException("üst bilgi: " + string.Join("; ", parsed.Errors));
            CompileResult compiled = EffectCompiler.Compile(parsed.Descriptor.Sksl);
            if (!compiled.Success) throw new InvalidOperationException("derlenemedi: " + string.Join("; ", compiled.Errors));
            var output = new byte[input.Length];
            using (var chain = new EffectChain())
            {
                chain.Items.Add(new EffectInstance { Effect = compiled.Effect, Descriptor = parsed.Descriptor, Values = PresetValues.FromDefaults(parsed.Descriptor), Seed = 1234 });
                chain.Render(input, output, w, h, timeSeconds);
            }
            compiled.Effect.Dispose();
            return output;
        }

        private static int MaxDiff(byte[] a, byte[] b)
        {
            int max = 0;
            for (int i = 0; i < a.Length; i++) max = Math.Max(max, Math.Abs(a[i] - b[i]));
            return max;
        }

        private static double MeanDiff(byte[] a, byte[] b)
        {
            double s = 0;
            for (int i = 0; i < a.Length; i++) s += Math.Abs(a[i] - b[i]);
            return s / a.Length;
        }

        private static int LineOf(string source, string needle)
        {
            string[] lines = source.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++) if (lines[i].Contains(needle)) return i + 1;
            return -1;
        }

        private static string Names(GlslConversionResult r)
        {
            return string.Join(" | ", r.Warnings.Select(w => w.Code + "@" + w.Line)) + (r.CompileErrors.Count > 0 ? " || " + string.Join(" ; ", r.CompileErrors) : "");
        }

        private static GlslConvertOptions Opt(string code)
        {
            return new GlslConvertOptions { Code = code, Name = "Test " + code, Source = "G33 test örneği (elle yazıldı)", License = "Proje içi" };
        }

        // ---------------------------------------------------------------- Dönüştürücü (DB'siz)

        public static void RunConverter(Action<string, bool, string> check, string workDir)
        {
            _check = check;
            _dir = workDir;
            const int W = 160, H = 90;
            var input = new byte[W * H * 4];
            SampleFrame.Fill(input, W, H);

            // --- Lexer
            string lexSrc = "vec2 a; // vec2 yorum\n\"vec2\" /* vec2 */ myvec2 vec2x\n#define X vec2(1.0)\nfloat f = 1.5e-3;";
            List<GlslToken> toks = GlslLexer.Tokenize(lexSrc);
            int exactVec2 = toks.Count(t => t.Kind == GlslTokenKind.Identifier && t.Text == "vec2");
            Check("G33 lexer 1: jetonlar art arda yazılınca girdi bayt bayt aynı çıkar (hiçbir karakter kaybolmaz)", GlslLexer.Join(toks) == lexSrc);
            Check("G33 lexer 2: yalnız KOD olarak yazılan tam 'vec2' sözcüğü Identifier (yorum, dizge, myvec2, vec2x, #define sayılmaz) → 1",
                exactVec2 == 1, "bulunan=" + exactVec2);

            string lexConv = "void mainImage(out vec4 o, in vec2 u) { vec2 myvec2 = u; // vec2 yorumda kalır\n    string_ = \"vec2\"; o = vec4(myvec2, 0.0, 1.0); }";
            GlslConversionResult lr = GlslConverter.Convert(lexConv.Replace("string_ = \"vec2\"; ", ""), Opt("lex_testi"));
            string lexOut = lr.Sksl;
            Check("G33 lexer 3: dönüşümde yorumdaki 'vec2' ve 'myvec2' DEĞİŞMEZ, gerçek tip float2 olur",
                lexOut.Contains("float2 myvec2") && lexOut.Contains("// vec2 yorumda kalır") && !lexOut.Contains("myfloat2"), lexOut);
            string naive = Regex.Replace(lexConv, "vec2", "float2");
            Check("bilerek-boz: ham metin değiştirme (regex) 'myvec2'yi 'myfloat2' yapıp BOZAR; lexer bozmaz",
                naive.Contains("myfloat2") && !lexOut.Contains("myfloat2"));

            // --- 8 örnek
            var results = new Dictionary<string, GlslConversionResult>();
            int compiledCount = 0;
            foreach (object[] s in GlslSamples.All)
            {
                string name = (string)s[0];
                string text = (string)s[1];
                bool expectCompile = (bool)s[2];
                GlslConversionResult r = GlslConverter.Convert(text, Opt("g33_" + (results.Count + 1)));
                results[name] = r;
                if (r.Compiled) compiledCount++;
                Check("G33 örnek '" + name + "': Compiled = " + expectCompile + " (lehçe " + r.DetectedDialect + ")", r.Compiled == expectCompile, Names(r) + "\n" + r.Sksl);
                if (!r.Compiled) Console.WriteLine("         " + Names(r));
            }
            Check("G33: 8 örnekten en az 6'sı derleniyor (" + compiledCount + "/8)", compiledCount >= 6);

            Check("G33 lehçe: renk döngüsü shadertoy, ISF parlaklık isf, #define PI shadertoy",
                results["ShaderToy renk döngüsü"].DetectedDialect == "shadertoy" && results["ISF parlaklık"].DetectedDialect == "isf" && results["#define PI"].DetectedDialect == "shadertoy");

            // ISF parametreleri: float + color → iki kullanıcı parametresi
            DescriptorResult isfParsed = EffectDescriptor.Parse(results["ISF parlaklık"].Sksl);
            Check("G33 ISF parlaklık: INPUTS float + color → 2 parametre (brightness float, tintColor renk)",
                isfParsed.Success && isfParsed.Descriptor.Params.Count == 2 && isfParsed.Descriptor.Params[0].Name == "brightness" && isfParsed.Descriptor.Params[1].Type == "color",
                isfParsed.Success ? string.Join(",", isfParsed.Descriptor.Params.Select(p => p.Name + ":" + p.Type)) : string.Join("; ", isfParsed.Errors));

            // #version / precision silindi, #define PI sabite döndü
            string defOut = results["#define PI"].Sksl;
            Check("G33 #define PI: '#version' ve 'precision' satırları silindi, 'const float PI = 3.14159;' oldu, yorumdaki vec2 kaldı",
                !defOut.Contains("#version") && !defOut.Contains("precision") && defOut.Contains("const float PI = 3.14159;") && defOut.Contains("(vec2 yorumda kalır)"), defOut);

            // Uyarı satırları girdinin satırıyla birebir
            string mouseSrc = GlslSamples.Mouse, texSrc = GlslSamples.TexelFetch;
            int mouseLine = LineOf(mouseSrc, "iMouse"), texLine = LineOf(texSrc, "texelFetch");
            GlslConversionResult mouseR = results["iMouse"], texR = results["texelFetch"];
            Check("G33 iMouse: IMOUSE uyarısı girdinin " + mouseLine + ". satırında", mouseR.Warnings.Any(w => w.Code == "IMOUSE" && w.Line == mouseLine), Names(mouseR));
            Check("G33 texelFetch: TEXELFETCH uyarısı girdinin " + texLine + ". satırında", texR.Warnings.Any(w => w.Code == "TEXELFETCH" && w.Line == texLine), Names(texR));
            bool allTurkish = results.Values.SelectMany(r => r.Warnings).All(w => !string.IsNullOrWhiteSpace(w.Message) && w.Code != null);
            Check("G33: bütün uyarılarda kod + Türkçe mesaj dolu", allTurkish);

            // Hatalı kaynak: mainImage yok → NO_ENTRY uyarısı, istisna yok
            GlslConversionResult noEntry = GlslConverter.Convert("float f(float x) { return x * 2.0; }", Opt("giris_yok"));
            Check("G33: giriş fonksiyonu olmayan metin istisnasız → NO_ENTRY uyarısı", noEntry.Warnings.Any(w => w.Code == "NO_ENTRY"), Names(noEntry));

            // Lisans/kaynak boşken uyarı; doluyken yok ve üst bilgide
            GlslConversionResult noLic = GlslConverter.Convert(GlslSamples.Vignette, new GlslConvertOptions { Code = "vin" });
            Check("G33: kaynak ve lisans boşken SOURCE_UNKNOWN + LICENSE_UNKNOWN uyarısı ('CC BY-NC-SA 3.0' ipucu)",
                noLic.Warnings.Any(w => w.Code == "SOURCE_UNKNOWN") && noLic.Warnings.Any(w => w.Code == "LICENSE_UNKNOWN" && w.Hint.Contains("CC BY-NC-SA")), Names(noLic));
            var full = Opt("vin2"); full.Author = "Copyright (c) 2024 Ayşe Örnek"; full.Category = "Renk";
            GlslConversionResult withLic = GlslConverter.Convert(GlslSamples.Vignette, full);
            Check("G33: kaynak + lisans + yazar doluyken uyarı yok; üst bilgide source/license/author, kategori Renk",
                !withLic.Warnings.Any(w => w.Code == "SOURCE_UNKNOWN" || w.Code == "LICENSE_UNKNOWN")
                && withLic.Sksl.Contains("\"license\": \"Proje içi\"") && withLic.Sksl.Contains("\"author\": \"Copyright (c) 2024 Ayşe Örnek\"") && withLic.Sksl.Contains("\"category\": \"Renk\"")
                && withLic.Compiled, withLic.Sksl.Substring(0, Math.Min(600, withLic.Sksl.Length)));

            // --- Davranış: uEnv = 0 → çıktı = girdi (derlenen bütün örnekler)
            foreach (var kv in results.Where(k => k.Value.Compiled))
            {
                byte[] off = Render(kv.Value.Sksl, input, W, H, 0.0);   // yerel zaman 0 → zarf 0 → uEnv = 0
                int md = MaxDiff(off, input);
                Check("G33 '" + kv.Key + "': uEnv=0 → çıktı = girdi (en büyük fark " + md + " ≤ 1)", md <= 1);
            }
            byte[] cyclePeak = Render(results["ShaderToy renk döngüsü"].Sksl, input, W, H, 0.030 + 0.2);
            double cycleMean = MeanDiff(cyclePeak, input);
            Check("bilerek-boz kontrolü için iyi hâl: renk döngüsü tepe anında girdiden FARKLI (ort. fark " + cycleMean.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " > 2)", cycleMean > 2);

            // --- y yönü testi: UV dalgası genlik 0 → çıktı = girdi (ters çevrilmişse büyük fark çıkar)
            string wave0 = GlslSamples.UvWave.Replace("const float amp = 0.015;", "const float amp = 0.0;");
            GlslConversionResult w0 = GlslConverter.Convert(wave0, Opt("dalga_sifir"));
            byte[] w0Out = Render(w0.Sksl, input, W, H, 0.030 + 0.2);
            int w0Diff = MaxDiff(w0Out, input);
            Check("G33 y yönü: UV dalgası genlik 0'da (zarf tepede) çıktı girdinin AYNISI (en büyük fark " + w0Diff + " ≤ 1)", w0Diff <= 1, Names(w0));

            // bilerek-boz: samplers'ta y çevirmesi kaldırılırsa görüntü ters çıkar → test KALMALI
            string flipped = w0.Sksl.Replace("float2(uv.x, 1.0 - uv.y)", "float2(uv.x, uv.y)");
            bool flippedDiffers = !ReferenceEquals(flipped, w0.Sksl) && flipped != w0.Sksl;
            byte[] flippedOut = Render(flipped, input, W, H, 0.030 + 0.2);
            Check("bilerek-boz: sampleUv'de y çevirmesi ('1.0 - uv.y') kaldırılınca görüntü ters çıkar; y yönü testi bunu YAKALAR (fark " + MaxDiff(flippedOut, input) + " > 8)",
                flippedDiffers && MaxDiff(flippedOut, input) > 8);

            // fragCoord tarafı: y çevirmesi (uResolution.y - p.y) kaldırılırsa da yakalanır
            string flipped2 = w0.Sksl.Replace("float2(p.x, uResolution.y - p.y)", "float2(p.x, p.y)");
            byte[] flipped2Out = Render(flipped2, input, W, H, 0.030 + 0.2);
            Check("bilerek-boz: fragCoord'da y çevirmesi kaldırılınca da ters görüntü yakalanır (fark " + MaxDiff(flipped2Out, input) + " > 8)",
                flipped2 != w0.Sksl && MaxDiff(flipped2Out, input) > 8);

            // fragCoord y yönü, dokusuz: ShaderToy'da y YUKARI → fragCoord.y/iResolution.y alt kenarda 0. Alt kenar kırmızı, üst kenar siyah.
            string grad = "void mainImage(out vec4 fragColor, in vec2 fragCoord) { fragColor = vec4(fragCoord.y / iResolution.y, 0.0, 0.0, 1.0); }";
            GlslConversionResult gr = GlslConverter.Convert(grad, Opt("degrade"));
            byte[] gOut = Render(gr.Sksl, input, W, H, 0.030 + 0.2);
            int top = ((2) * W + W / 2) * 4, bottom = ((H - 3) * W + W / 2) * 4;   // BGRA: kırmızı kanal = +2
            Check("G33 fragCoord y yönü: ShaderToy'da y yukarı → ÜST kenar kırmızı (" + gOut[top + 2] + "), ALT kenar siyah (" + gOut[bottom + 2] + ")",
                gr.Compiled && gOut[top + 2] > 220 && gOut[bottom + 2] < 35, Names(gr));

            // Karışım kipi: overlay sarmalayıcısı (blend add) siyah zeminde ışık verir, uEnv=0'da SİYAH
            var overlayOpt = Opt("isik"); overlayOpt.Blend = "add"; overlayOpt.Category = "Işık";
            GlslConversionResult ov = GlslConverter.Convert("void mainImage(out vec4 c, in vec2 u) { vec2 q = u / iResolution.xy - 0.5; c = vec4(vec3(0.6 / (1.0 + 40.0 * dot(q, q))), 1.0); }", overlayOpt);
            byte[] ovOff = Render(ov.Sksl, input, W, H, 0.0), ovOn = Render(ov.Sksl, input, W, H, 0.030 + 0.2);
            int centre = ((H / 2) * W + W / 2) * 4;
            Check("G33 overlay (blend add): derlenir, uEnv=0'da motor kareyi bindirince çıktı = girdi; tepede merkez parlar",
                ov.Compiled && MaxDiff(ovOff, input) <= 1 && ovOn[centre + 1] > input[centre + 1] + 20, Names(ov));

            RunG78(input, W, H);
        }

        // ---------------------------------------------------------------- G78: çevirici v2 (önişlemci, while, dış sayaç, doku → gürültü, anlaşılır hatalar)
        // Girdilerin HEPSİ bu proje için elle yazıldı (ShaderToy'daki başkalarının kodu depoya konmaz).

        /// <summary>Merkez pikselin (R,G,B) bayt değeri (kare BGRA).</summary>
        private static int[] CentreRgb(byte[] frame, int w, int h)
        {
            int i = ((h / 2) * w + w / 2) * 4;
            return new[] { (int)frame[i + 2], (int)frame[i + 1], (int)frame[i] };
        }

        private static bool Near(int a, double expected01, int tol = 3) { return Math.Abs(a - expected01 * 255.0) <= tol; }

        private static string Rgb(int[] c) { return c[0] + "," + c[1] + "," + c[2]; }

        private static void RunG78(byte[] input, int W, int H)
        {
            const double Peak = 0.030 + 0.2;   // zarf tepede (uEnv·uIntensity = 1)

            // ---- 1) Önişlemci: nesne / fonksiyon / çok satırlı deyim makrosu, iç içe makro, #ifdef iki kol, #if sayı, #undef
            const string pre =
@"#ifdef GL_ES
precision highp float;
#else
bu satir derlenseydi hata verirdi @@@
#endif
#define SCALE 0.4
#define TWICE(x) ((x) * 2.0)
#define MIX2(a, b) mix(a, b, 0.5)
#define BOTH(x) MIX2(TWICE(x), x)
#define ACCUM(v) \
    acc += v; \
    acc *= 0.5;
#define LEVEL 3
#if LEVEL > 2 && defined(GL_ES)
#define BASE 0.25
#elif LEVEL > 1
#define BASE 0.75
#else
#define BASE 0.9
#endif
#ifndef GL_ES
#define BRANCH_TAKEN 0.0
#else
#define BRANCH_TAKEN 1.0
#endif
#define GONE 5.0
#undef GONE
#ifdef GONE
#define BASE_X 99.0
#endif
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    float acc = BASE;
    ACCUM(SCALE)
    float t = BOTH(acc);
    fragColor = vec4(t, BRANCH_TAKEN, 0.0, 1.0);
}";
            GlslConversionResult pr = GlslConverter.Convert(pre, Opt("g78_pre"));
            int[] prc = pr.Compiled ? CentreRgb(Render(pr.Sksl, input, W, H, Peak), W, H) : new[] { -1, -1, -1 };
            // beklenen: acc=0.25 → +0.4 → ×0.5 = 0.325; t = mix(0.65, 0.325, 0.5) = 0.4875
            Check("G78 önişlemci: nesne/fonksiyon/çok satırlı deyim/iç içe makro + #ifdef GL_ES + #if/#elif sayı + #undef → derlenir, doğru kol seçilir (R=" + prc[0] + " ≈ 124, G=" + prc[1] + " = 255)",
                pr.Compiled && Near(prc[0], 0.4875) && prc[1] >= 252, Names(pr) + "\n" + pr.Sksl);
            Check("G78 önişlemci: seçilmeyen kol çıktıda yok, sayı makrosu const oldu, MACRO_*/PREPROCESSOR uyarısı yok",
                !pr.Sksl.Contains("@@@") && !pr.Sksl.Contains("#ifdef") && !pr.Sksl.Contains("BASE_X") && pr.Sksl.Contains("const float SCALE = 0.4;")
                && !pr.Warnings.Any(w => w.Code == "PREPROCESSOR" || w.Code == "MACRO_FUNCTION" || w.Code == "MACRO_EXPANDED"), Names(pr));
            int accLine = LineOf(pre, "float acc = BASE;");
            Check("G78 önişlemci: satır sayısı korunur (uyarı satırları girdiyle aynı): 'float acc' çıktıda girdinin " + accLine + ". satırından gelir",
                pr.OutputLineOf(accLine) > 0 && pr.Sksl.Split('\n')[pr.OutputLineOf(accLine) - 1].Contains("float acc"), Names(pr));
            GlslConversionResult sharp = GlslConverter.Convert("#define A 1\n#define A 2\nvoid mainImage(out vec4 f, in vec2 u) { f = vec4(A * 0.1); }", Opt("g78_pre2"));
            Check("G78 önişlemci: iki kez tanımlanan makro metin olarak açılır (son tanım geçerli, çift const yok) ve derlenir",
                sharp.Compiled && !sharp.Sksl.Contains("const int A"), Names(sharp) + "\n" + sharp.Sksl);
            GlslConversionResult concat = GlslConverter.Convert("#define GLUE(a, b) a ## b\nvoid mainImage(out vec4 f, in vec2 u) { f = vec4(0.5); }", Opt("g78_pre3"));
            Check("G78 önişlemci: ## birleştirme gerçekten çevrilemez → MACRO_FUNCTION uyarısı kalır", concat.Warnings.Any(w => w.Code == "MACRO_FUNCTION"), Names(concat));

            // ---- 2) while (sabit sınırlı ve sınırsız) + do-while: sonuç referans hesapla aynı
            const string loops =
@"void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    int i = 0;
    float s = 0.0;
    while (i < 5) { s += 0.05 * float(i); i++; }
    float x = 1.0;
    int n = 0;
    while (x > 0.1) { x *= 0.5; n++; }
    int k = 0;
    float b = 0.0;
    do { k += 2; b += 0.1; } while (k < 6);
    fragColor = vec4(s, float(n) / 10.0, b, 1.0);
}";
            GlslConversionResult lp = GlslConverter.Convert(loops, Opt("g78_loops"));
            int[] lpc = lp.Compiled ? CentreRgb(Render(lp.Sksl, input, W, H, Peak), W, H) : new[] { -1, -1, -1 };
            double refS = 0; for (int q = 0; q < 5; q++) refS += 0.05 * q;                    // referans: C# ile aynı hesap
            double refX = 1.0; int refN = 0; while (refX > 0.1) { refX *= 0.5; refN++; }
            int refK = 0; double refB = 0; do { refK += 2; refB += 0.1; } while (refK < 6);
            Check("G78 while/do-while: derlenir, sonuç referansla aynı (s " + lpc[0] + " ≈ " + (int)(refS * 255) + ", n/10 " + lpc[1] + " ≈ " + (int)(refN / 10.0 * 255) + ", b " + lpc[2] + " ≈ " + (int)(refB * 255) + ")",
                lp.Compiled && Near(lpc[0], refS) && Near(lpc[1], refN / 10.0) && Near(lpc[2], refB), Names(lp) + "\n" + lp.Sksl);
            Check("G78 while: sabit sınırlı (i < 5) sınırı bulur (uyarı yok), sınırsız (x > 0.1) WHILE_BOUNDED uyarısı verir; WHILE_LOOP kalmaz",
                lp.Warnings.Count(w => w.Code == "WHILE_BOUNDED") == 1 && !lp.Warnings.Any(w => w.Code == "WHILE_LOOP") && lp.Sksl.Contains("_w1 < 5"), Names(lp));

            // ---- 3) for'un dışında tanımlı sayaç: break'li ve break'siz örnek
            const string outer =
@"void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    int n;
    for (n = 0; n < 10; ++n) { if (n == 4) break; }
    int m;
    for (m = 0; m < 6; m++) { }
    fragColor = vec4(float(n) / 10.0, float(m) / 10.0, 0.0, 1.0);
}";
            GlslConversionResult ou = GlslConverter.Convert(outer, Opt("g78_outer"));
            int[] ouc = ou.Compiled ? CentreRgb(Render(ou.Sksl, input, W, H, Peak), W, H) : new[] { -1, -1, -1 };
            Check("G78 dış sayaç: break'li döngüden sonra n = 4 (R=" + ouc[0] + " ≈ 102), break'siz m = 6 (G=" + ouc[1] + " ≈ 153) — orijinalle aynı",
                ou.Compiled && Near(ouc[0], 0.4) && Near(ouc[1], 0.6), Names(ou) + "\n" + ou.Sksl);

            // ---- 4) iChannel1 (2B) + iChannel0 vec3 (3B) → gürültü; belirlenimli; aralıkta
            const string tex =
@"void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = fragCoord / iResolution.xy;
    vec4 a = texture(iChannel1, uv * 3.0);
    vec3 p = vec3(uv * 4.0, 0.5);
    vec4 b = texture(iChannel0, p);
    vec4 c = textureLod(iChannel2, uv, 0.0);
    vec4 d = texelFetch(iChannel3, ivec2(fragCoord), 0);
    fragColor = vec4((a.rgb + b.rgb + c.rgb + d.rgb) * 0.25, 1.0);
}";
            GlslConversionResult tx = GlslConverter.Convert(tex, Opt("g78_tex"));
            byte[] t1 = tx.Compiled ? Render(tx.Sksl, input, W, H, Peak) : new byte[0], t2 = tx.Compiled ? Render(tx.Sksl, input, W, H, Peak) : new byte[1];
            Check("G78 doku: iChannel1/2/3 (2B), iChannel0 vec3 (3B), textureLod, texelFetch → derlenir, TEXTURE_SUBSTITUTE uyarısı var, noiseTex2 + noiseTex3 kullanıldı",
                tx.Compiled && tx.Warnings.Count(w => w.Code == "TEXTURE_SUBSTITUTE") >= 4 && tx.Sksl.Contains("noiseTex2(") && tx.Sksl.Contains("noiseTex3(") && !tx.Sksl.Contains("sampleUv"),
                Names(tx) + "\n" + tx.Sksl);
            int sat = 0, total = 0;
            double sum = 0, sum2 = 0;
            for (int i = 0; i + 3 < t1.Length; i += 4) { int v = t1[i + 2]; sum += v; sum2 += v * v; total++; if (v == 0 || v == 255) sat++; }
            double mean = total > 0 ? sum / total : 0, sd = total > 0 ? Math.Sqrt(Math.Max(0, sum2 / total - mean * mean)) : 0;
            Check("G78 noiseTex2/3: belirlenimli (iki çalıştırma bayt bayt aynı), [0,1] içinde (doygun piksel " + sat + "/" + total + "), gerçekten gürültü (ortalama " + mean.ToString("0") + ", sapma " + sd.ToString("0.0") + " > 5)",
                t1.Length > 0 && t1.SequenceEqual(t2) && sat * 50 < total && sd > 5 && mean > 60 && mean < 200);

            // ---- 5) iMouse → uyarı + derlenir; samplerCube → CUBEMAP hatası, çeviri durur
            GlslConversionResult ms = GlslConverter.Convert("void mainImage(out vec4 f, in vec2 u) { vec2 m = iMouse.xy / iResolution.xy; f = vec4(m, 0.0, 1.0); }", Opt("g78_mouse"));
            Check("G78 iMouse: uyarı verir ve derlenir", ms.Compiled && ms.Warnings.Any(w => w.Code == "IMOUSE"), Names(ms));
            GlslConversionResult cube = GlslConverter.Convert("uniform samplerCube cm;\nvoid mainImage(out vec4 f, in vec2 u) { f = texture(cm, vec3(u, 1.0)); }", Opt("g78_cube"));
            Check("G78 samplerCube: CUBEMAP uyarısı + hatası, çıktı BOŞ (yarım çıktı yok), derlenmez",
                !cube.Compiled && string.IsNullOrEmpty(cube.Sksl) && cube.Warnings.Any(w => w.Code == "CUBEMAP") && cube.CompileErrors.Any(e => e.Message.Contains("CUBEMAP")), Names(cube));

            // ---- 6) "program is too large" → Türkçe mesaj
            const string big =
@"float h(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p); vec2 f = fract(p); return mix(mix(h(i), h(i + vec2(1.0, 0.0)), f.x), mix(h(i + vec2(0.0, 1.0)), h(i + vec2(1.0, 1.0)), f.x), f.y); }
float fbm(vec2 p) { float s = 0.0; float a = 0.5; for (int i = 0; i < 8; i++) { s += a * n(p); p *= 2.0; a *= 0.5; } return s; }
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = fragCoord / iResolution.xy;
    float acc = 0.0;
    for (int j = 0; j < 400; j++) { acc += fbm(uv * float(j + 1)) * 0.01; }
    fragColor = vec4(acc, acc, acc, 1.0);
}";
            GlslConversionResult bg = GlslConverter.Convert(big, Opt("g78_big"));
            Console.WriteLine("         BİLGİ G78 büyük program: Compiled=" + bg.Compiled + " | " + string.Join(" ; ", bg.CompileErrors.Select(e => e.ToString())));
            int bigLine = LineOf(big, "j < 400");
            Check("G78 'program is too large': Türkçe 'Shader çok büyük' mesajı + ipucu (döngü sınırı, raymarching) + en büyük döngünün satırı (" + bigLine + ")",
                !bg.Compiled && bg.CompileErrors.Count == 1 && bg.CompileErrors[0].Message.Contains("Shader çok büyük") && bg.CompileErrors[0].Message.Contains("raymarching")
                && bg.CompileErrors[0].Message.Contains("MAX_ITER"), Names(bg));
            if (!bg.Compiled && bg.CompileErrors.Count == 1)
            {
                int outLine = bg.CompileErrors[0].Line;
                Check("G78 'program is too large': hata satırı dönüştürülmüş dosyada o döngüyü gösterir (girdi satırı " + bigLine + ")", outLine > 0 && bg.SourceLineOf(outLine) == bigLine, "çıktı satırı " + outLine + " → girdi " + bg.SourceLineOf(outLine));
            }

            // ---- 7) uint hash → UINT + "hash fonksiyonu gibi görünüyor" ipucu
            const string uh =
@"uint scramble(uint v)
{
    v ^= v << 13u;
    v ^= v >> 17u;
    return v * 747796405u;
}
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    uint h = scramble(uint(fragCoord.x));
    fragColor = vec4(float(h & 255u) / 255.0, 0.0, 0.0, 1.0);
}";
            GlslConversionResult uhr = GlslConverter.Convert(uh, Opt("g78_uint"));
            Check("G78 uint hash: UINT uyarısı 'hash fonksiyonu gibi görünüyor' der, ipucu hash12/hash31 önerir; INT_OP de aynı ipucu",
                uhr.Warnings.Any(w => w.Code == "UINT" && w.Message.Contains("hash fonksiyonu gibi görünüyor") && w.Hint.Contains("hash12") && w.Hint.Contains("hash31"))
                && uhr.Warnings.Any(w => w.Code == "INT_OP" && w.Hint.Contains("hash31")) && !uhr.Compiled, Names(uhr));

            // ---- D) değiştirilen global: Skia derliyor mu ÖLÇ
            const string glob =
@"vec3 cam = vec3(0.0);
void setup() { cam = vec3(1.0, 0.5, 0.25); cam.x *= 0.5; }
void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    setup();
    fragColor = vec4(cam, 1.0);
}";
            GlslConversionResult gl = GlslConverter.Convert(glob, Opt("g78_glob"));
            Console.WriteLine("         BİLGİ G78 D (değiştirilen global): Compiled=" + gl.Compiled + " | " + Names(gl));
            int[] glc = gl.Compiled ? CentreRgb(Render(gl.Sksl, input, W, H, Peak), W, H) : new[] { -1, -1, -1 };
            Check("G78 D: değiştirilen global — Skia DERLER ve doğru çalıştırır (rgb " + Rgb(glc) + " ≈ 128,128,64) → yanıltıcı GLOBAL_WRITE uyarısı verilmez",
                gl.Compiled && Near(glc[0], 0.5) && Near(glc[1], 0.5) && Near(glc[2], 0.25) && !gl.Warnings.Any(w => w.Code == "GLOBAL_WRITE" || w.Code == "GLOBAL_ASSIGN"), Names(gl));
            // Derlenmeyen bir örnekte (başka sebep) uyarı kalır: global yazma + geçersiz kod
            GlslConversionResult glBad = GlslConverter.Convert(glob.Replace("fragColor = vec4(cam, 1.0);", "fragColor = vec4(cam, 1.0) @@@;"), Opt("g78_glob2"));
            Check("G78 D: derleme başka sebeple başarısızsa GLOBAL_WRITE uyarısı + 'yerel değişkene çevirip parametreyle geçirin' ipucu görünür",
                !glBad.Compiled && glBad.Warnings.Any(w => w.Code == "GLOBAL_WRITE" && w.Hint.Contains("Yerel değişkene çevirip parametreyle geçirin")), Names(glBad));
        }

        // ---------------------------------------------------------------- Form (DB'siz)

        public static async Task RunFormAsync(Action<string, bool, string> check, string workDir, Func<Form, Form> offscreen, object unused)
        {
            _check = check;
            _dir = workDir;

            var form = offscreen(new GlslImportForm());
            form.Show();
            Application.DoEvents();
            var f = (GlslImportForm)form;
            Check("G33 form 1: boşken 'Editöre aktar' kapalı", !f.ImportEnabled);

            f.EffectCode = "renk_dongusu";
            f.EffectName = "Renk döngüsü";
            f.SourceUrl = "G33 test örneği (elle yazıldı)";
            f.License = "Proje içi";
            f.GlslText = GlslSamples.Mouse;
            Check("G33 form 2: yapıştırınca dönüştürüldü (sağ taraf SkSL, derlendi) ve 'Editöre aktar' açık",
                f.Result != null && f.Result.Compiled && f.OutputSksl.Contains("half4 main(float2 p)") && f.ImportEnabled, f.StatusText);

            int mouseLine = LineOf(GlslSamples.Mouse, "iMouse");
            Check("G33 form 3: uyarı listesinde IMOUSE satırı var (liste " + f.WarningRowCount + " satır)", f.WarningRowCount >= 1 && f.Result.Warnings.Any(w => w.Code == "IMOUSE"));
            int idx = f.Result.Warnings.FindIndex(w => w.Code == "IMOUSE");
            f.GoToWarning(idx);
            Application.DoEvents();
            Check("G33 form 4: uyarıya tıklayınca soldaki kodda " + mouseLine + ". satır seçilir",
                f.InputCaretLine == mouseLine && f.InputSelectedText.Contains("iMouse"), "satır=" + f.InputCaretLine + " seçili=" + f.InputSelectedText);

            // PNG'ler: koyu + açık tema (GERÇEK ekran görüntüsü)
            f.GlslText = GlslSamples.ColorCycle + "\n" + "// iChannel1 örneği için aşağıdaki satırı ekleyin\n";
            f.GlslText = GlslSamples.TexelFetch;   // uyarılı bir örnek: listede satırlar görünsün
            UiTheme.SetTheme(ThemeKind.Dark);
            string darkPng = Path.Combine(_dir, "screen_g33_dark.png");
            string how = SandboxShared.ScreenCapture.Capture(f, darkPng, Application.DoEvents);
            Check("G33 form 5a: screen_g33_dark.png (" + how + "): " + darkPng, File.Exists(darkPng) && new FileInfo(darkPng).Length > 5000);
            UiTheme.SetTheme(ThemeKind.Light);
            string lightPng = Path.Combine(_dir, "screen_g33_light.png");
            SandboxShared.ScreenCapture.Capture(f, lightPng, Application.DoEvents);
            Check("G33 form 5b: screen_g33_light.png: " + lightPng, File.Exists(lightPng) && new FileInfo(lightPng).Length > 5000);
            UiTheme.SetTheme(ThemeKind.Dark);

            f.GlslText = GlslSamples.Mouse;
            f.Accept();
            Check("G33 form 6: 'Editöre aktar' → ImportedSksl dolu ve derlenen metin", f.ImportedSksl != null && f.ImportedSksl == f.Result.Sksl && f.DialogResult == DialogResult.OK);
            f.Dispose();

            // Editöre aktarma: kod kutusu dolar, derleme tetiklenir
            var ed = (ShaderEditorForm)offscreen(new ShaderEditorForm());
            ed.Confirm = t => true;
            ed.Show();
            await ed.CompileNowAsync();
            GlslConversionResult conv = GlslConverter.Convert(GlslSamples.Vignette, Opt("aktar_testi"));
            await ed.ApplyImportedCodeAsync(conv.Sksl);
            Check("G33 form 7: editöre aktarılan metin kod kutusunda, derlendi (hata yok) ve önizleme dolu",
                ed.Code == conv.Sksl && ed.Problems.Count == 0 && ed.PreviewHasImage, ed.StatusText);
            ed.Confirm = t => true;
            ed.Close();
        }

        // ---------------------------------------------------------------- Kayıt (DB'li)

        /// <summary>Dönüştürülmüş efekt editörde Kaydet ile kütüphaneye girer (gerçek BLL).</summary>
        public static async Task RunSaveAsync(Action<string, bool, string> check, Func<Form, Form> offscreen)
        {
            _check = check;
            var ed = (ShaderEditorForm)offscreen(new ShaderEditorForm());
            ed.Confirm = t => true;
            ed.Show();
            GlslConvertOptions o = Opt("g33_kayit");
            o.Name = "G33 kayıt testi";
            GlslConversionResult conv = GlslConverter.Convert(GlslSamples.UvWave, o);
            await ed.ApplyImportedCodeAsync(conv.Sksl);
            DataResult<EffectDefinition> saved = ed.SaveNow();
            bool inLibrary = new EffectLibraryService().GetEffects().Any(e => e.UserId.HasValue && e.Code == "g33_kayit");
            Check("G33 kayıt: dönüştürülmüş efekt Kaydet ile kütüphanede (user/g33_kayit); üst bilgideki source/license korunur",
                saved.Success && inLibrary && saved.Data.SkslCode.Contains("G33 test örneği") && saved.Data.SkslCode.Contains("Proje içi"), saved.Message);
            ed.Close();
        }
    }
}
