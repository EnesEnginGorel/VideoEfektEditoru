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
            RunG78b(input, W, H);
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

        // ---------------------------------------------------------------- G78-b: gerçek dünya lehçeleri
        // Girdilerin HEPSİ bu proje için elle yazıldı.

        private const string Web2Head = "#version 300 es\nprecision highp float;\nuniform vec2 uResolution;\nuniform float uTime;\nlayout(location = 0) out vec4 fragColor;\n";

        private static GlslConversionResult Conv(string source, string code) { return GlslConverter.Convert(source, Opt(code)); }

        private static byte[] Draw(GlslConversionResult r, byte[] input, int w, int h, double t)
        {
            return r.Compiled ? Render(r.Sksl, input, w, h, t) : new byte[input.Length];
        }

        private static int[] At(byte[] frame, int w, int x, int y)
        {
            int i = (y * w + x) * 4;
            return new[] { (int)frame[i + 2], (int)frame[i + 1], (int)frame[i] };
        }

        private static double Deviation(byte[] frame)
        {
            double sum = 0, sum2 = 0;
            int n = 0;
            for (int i = 0; i + 3 < frame.Length; i += 4)
            {
                double v = (frame[i] + frame[i + 1] + frame[i + 2]) / 3.0;
                sum += v; sum2 += v * v; n++;
            }
            double mean = sum / n;
            return Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
        }

        private static void RunG78b(byte[] input, int W, int H)
        {
            const double Peak = 0.030 + 0.2;

            // ---- 1) "tek başına WebGL2": motor uniform'ları bağlanır
            GlslConversionResult a = Conv(Web2Head + "void main() { vec2 q = gl_FragCoord.xy / uResolution; fragColor = vec4(q.x, fract(uTime), q.y, 1.0); }", "g78b_web2");
            byte[] a1 = Draw(a, input, W, H, Peak), a2 = Draw(a, input, W, H, Peak + 0.2);
            int[] ac = CentreRgb(a1, W, H);
            Check("G78b-1: uResolution / uTime motora bağlanır → derlenir, RENAMED yok, uResolution'a bölme sıfıra bölme DEĞİL (R=" + ac[0] + " ≈ 128, B=" + ac[2] + " ≈ 128)",
                a.Compiled && !a.Warnings.Any(w => w.Code == "RENAMED") && Math.Abs(ac[0] - 128) <= 3 && Math.Abs(ac[2] - 128) <= 3, Names(a) + "\n" + a.Sksl);
            Check("G78b-1: uTime ilerleyince kare değişir (G " + ac[1] + " → " + CentreRgb(a2, W, H)[1] + ")", a.Compiled && CentreRgb(a2, W, H)[1] - ac[1] > 30);
            byte[] broken = a.Compiled ? Render(a.Sksl.Replace("/ uResolution;", "/ float2(100000.0);"), input, W, H, Peak) : a1;
            Check("bilerek-boz: çözünürlük bağlanmasa (başka değer) piksel testi bunu yakalar", Math.Abs(CentreRgb(broken, W, H)[0] - 128) > 3);

            GlslConversionResult al = Conv("uniform vec3 u_resolution;\nuniform float u_time;\nuniform int uFrame;\nuniform vec2 u_mouse;\nvoid main() { gl_FragColor = vec4(gl_FragCoord.x / u_resolution.x, u_time, float(uFrame), 1.0) + vec4(u_mouse, 0.0, 0.0); }", "g78b_alias");
            Check("G78b-1: u_resolution (vec3), u_time, uFrame (int), u_mouse → derlenir, yalnız IMOUSE uyarısı",
                al.Compiled && al.Warnings.Any(w => w.Code == "IMOUSE") && !al.Warnings.Any(w => w.Code == "RENAMED" || w.Code == "UNIFORM_UNKNOWN"), Names(al) + "\n" + al.Sksl);

            GlslConversionResult wrong = Conv("uniform vec4 uTime;\nvoid main() { gl_FragColor = vec4(uTime.rgb, 1.0); }", "g78b_wrong");
            Check("G78b-1: tipi uymayan uniform (vec4 uTime) BAĞLANMAZ: yeniden adlandırılır + uyarı",
                wrong.Warnings.Any(w => w.Code == "RENAMED") && wrong.Sksl.Contains("float4(uTime_glsl.rgb"), Names(wrong) + "\n" + wrong.Sksl);

            GlslConversionResult unk = Conv("uniform float uZoom;\nuniform float uOffset;\nuniform vec3 uColor;\nuniform int uSteps;\nvoid main() { float s = 0.0; for (int i = 0; i < uSteps; i++) { s += 0.0625; } gl_FragColor = vec4(uColor.r * 0.5 / uZoom, s, 0.25 + uOffset, 1.0); }", "g78b_unknown");
            DescriptorResult unkD = EffectDescriptor.Parse(unk.Sksl);
            int[] uc = CentreRgb(Draw(unk, input, W, H, Peak), W, H);
            Check("G78b-1: tanınmayan float → kaydırıcı (varsayılan 1, kaydırma 0), renk adlı vec3 → renk parametresi, döngü sınırı int → sabit 8 (rgb " + Rgb(uc) + " ≈ 128,128,64)",
                unk.Compiled && unkD.Success && unkD.Descriptor.Params.Count == 3 && Near(uc[0], 0.5) && Near(uc[1], 0.5) && Near(uc[2], 0.25), Names(unk) + "\n" + unk.Sksl);

            GlslConversionResult init = Conv("uniform float uGain = 0.5;\nuniform vec2 uResolution, uMouse;\nvoid main() { gl_FragColor = vec4(uGain, uMouse.x, 0.0, 1.0); }", "g78b_init");
            Check("G78b-1: başlangıç değerli uniform sabit olur; tek satırda iki uniform bağlanır; bozuk '%' girdisi istisna atmaz",
                init.Compiled && Near(CentreRgb(Draw(init, input, W, H, Peak), W, H)[0], 0.5) && !Conv("void main() { int a = % ; a %= ; }", "g78b_bad").Compiled, Names(init) + "\n" + init.Sksl);

            GlslConversionResult vary = Conv("in vec2 v_uv;\nvoid main() { gl_FragColor = vec4(v_uv, 0.0, 1.0); }", "g78b_vary");
            byte[] vf = Draw(vary, input, W, H, Peak);
            Check("G78b-1: 'in vec2 v_uv' normalize koordinata bağlanır, y YUKARI (üst G=" + At(vf, W, W / 2, 1)[1] + ", alt G=" + At(vf, W, W / 2, H - 2)[1] + ")",
                vary.Compiled && At(vf, W, W / 2, 1)[1] > 240 && At(vf, W, W / 2, H - 2)[1] < 15 && !vary.Warnings.Any(w => w.Code == "VARYING"), Names(vary) + "\n" + vary.Sksl);
            GlslConversionResult normal = Conv("in vec3 vNormal;\nvoid main() { gl_FragColor = vec4(vNormal, 1.0); }", "g78b_vary2");
            Check("G78b-1: başka varying (vNormal) eskisi gibi VARYING uyarısı verir", !normal.Compiled && normal.Warnings.Any(w => w.Code == "VARYING"), Names(normal));

            // ---- 2) uint / PCG hash → float hash
            const string pcg =
@"uniform vec2 uResolution;
const uint MULT = 1664525u;
uvec2 pcg2d(uvec2 v) {
    v = v * MULT + 1013904223u;
    v.x += v.y * MULT;
    v ^= v >> 16u;
    return v;
}
vec2 hash22(vec2 p) {
    uvec2 q = pcg2d(uvec2(p));
    return vec2(q) * (1.0 / float(0xffffffffu));
}
float hashU(uint n) {
    n = (n << 13u) ^ n;
    return float(n & 0x7fffffffu) / float(0x7fffffff);
}
void main() {
    vec2 h = hash22(gl_FragCoord.xy);
    float k = hashU(uint(gl_FragCoord.x) + 40u * uint(gl_FragCoord.y));
    gl_FragColor = vec4(h.x, h.y, k, 1.0);
}";
            GlslConversionResult pc = Conv(pcg, "g78b_pcg");
            var noiseIn = new byte[40 * 25 * 4];
            SampleFrame.Fill(noiseIn, 40, 25);
            byte[] p1 = Draw(pc, noiseIn, 40, 25, Peak), p2 = Draw(pc, noiseIn, 40, 25, Peak);
            var means = new double[3];
            for (int i = 0; i < 1000; i++) for (int c = 0; c < 3; c++) means[c] += p1[i * 4 + c] / 255.0 / 1000.0;
            Check("G78b-2: PCG + uint parametreli hash değiştirilir → derlenir; HASH_SUBSTITUTE 2 kez, UINT/INT_OP yok, pcg2d kalktı",
                pc.Compiled && pc.Warnings.Count(w => w.Code == "HASH_SUBSTITUTE") == 2 && !pc.Warnings.Any(w => w.Code == "UINT" || w.Code == "INT_OP")
                && !pc.Sksl.Contains("pcg2d(") && !pc.Sksl.Contains("MULT ="), Names(pc) + "\n" + pc.Sksl);
            Check("G78b-2: belirlenimli (iki kez aynı) ve 1000 örnekte kanal ortalamaları 0,45–0,55: " + string.Join(" ", means.Select(m => m.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))),
                pc.Compiled && p1.SequenceEqual(p2) && means.All(m => m > 0.45 && m < 0.55) && Deviation(p1) > 20);
            Check("G78b-2: değiştirilen fonksiyonlardan sonraki satırlar kaymaz (satır eşlemesi)",
                pc.OutputLineOf(LineOf(pcg, "vec2 h = hash22")) > 0 && pc.Sksl.Split('\n')[pc.OutputLineOf(LineOf(pcg, "vec2 h = hash22")) - 1].Contains("hash22("), pc.Sksl);
            GlslConversionResult mixed = Conv("uint pcg(uint v) { return v * 747796405u + 2891336453u; }\nvoid main() { uint h = pcg(uint(gl_FragCoord.x)); gl_FragColor = vec4(float(h) / 4294967295.0); }", "g78b_mixed");
            Check("G78b-2: uint hash görüntü mantığında doğrudan kullanılıyorsa DOKUNULMAZ (UINT uyarısı, değiştirme yok)",
                !mixed.Compiled && mixed.Warnings.Any(w => w.Code == "UINT") && !mixed.Warnings.Any(w => w.Code == "HASH_SUBSTITUTE") && mixed.Sksl.Contains("pcg("), Names(mixed));

            // ---- 3) tamsayı %
            const string modSrc =
@"void main() {
    int a = 7 + 8 % 3 * 2;
    int b = 23;
    b %= 4 + 1;
    ivec2 c = ivec2(9, 14) % ivec2(4, 5);
    int d = (a + 2) % (b + 2) % 4;
    int e[3];
    e[1] = 17;
    int f = e[1] % int(5.0) + c.y % 3;
    gl_FragColor = vec4(float(a) / 20.0, float(b * 10 + c.x + c.y * 3) / 100.0, float(d * 10 + f) / 40.0, 1.0);
}";
            GlslConversionResult md = Conv(modSrc, "g78b_mod");
            int[] mc = CentreRgb(Draw(md, input, W, H, Peak), W, H);
            int ra = 7 + 8 % 3 * 2, rb = 23 % (4 + 1), rd = (ra + 2) % (rb + 2) % 4, rf = 17 % 5 + (14 % 5) % 3;
            Check("G78b-3: '%', '%=', ivec2 %, zincir ve öncelik C#'la aynı (a=" + ra + " → R " + mc[0] + "; rgb " + Rgb(mc) + ")",
                md.Compiled && ra == 11 && Near(mc[0], ra / 20.0, 2) && Near(mc[1], (rb * 10 + 9 % 4 + (14 % 5) * 3) / 100.0, 2) && Near(mc[2], (rd * 10 + rf) / 40.0, 2)
                && md.Warnings.Any(w => w.Code == "INT_MOD") && !md.Warnings.Any(w => w.Code == "INT_OP"), Names(md) + "\n" + md.Sksl);
            Check("bilerek-boz: yanlış öncelik (7 + 8) % 3 * 2 = 0 verirdi; test 11 bekliyor", (7 + 8) % 3 * 2 != ra && !Near(mc[0], ((7 + 8) % 3 * 2) / 20.0, 2));

            // ---- 4) fwidth / dFdx
            const string fw = "void main() { float x = gl_FragCoord.x / iResolution.y; float w = fwidth(x); vec2 g = fwidth(vec2(x)); float v = smoothstep(0.8 - w, 0.8 + g.y, x); gl_FragColor = vec4(v); }";
            GlslConversionResult f4 = Conv(fw, "g78b_fwidth");
            var big = new byte[320 * 180 * 4];
            SampleFrame.Fill(big, 320, 180);
            byte[] ff = Draw(f4, big, 320, 180, Peak);
            int edge = 0;
            for (int x = 0; x < 320; x++) { int v = At(ff, 320, x, 90)[0]; if (v > 5 && v < 250) edge++; }
            Check("G78b-4: fwidth (float ve vec2) derlenir, DERIVATIVE_APPROX uyarısı, kenar geçişi " + edge + " px (1–4)",
                f4.Compiled && f4.Warnings.Any(w => w.Code == "DERIVATIVE_APPROX" && w.Line == 1) && edge >= 1 && edge <= 4 && At(ff, 320, 10, 90)[0] == 0 && At(ff, 320, 310, 90)[0] == 255, Names(f4) + "\n" + f4.Sksl);
            GlslConversionResult dx = Conv("void main() { vec2 uv = gl_FragCoord.xy / iResolution.y; float aa = length(dFdx(uv)) + length(dFdy(uv)); gl_FragColor = vec4(aa * 30.0); }", "g78b_dfdx");
            Check("G78b-4: saf koordinat türevi dFdx/dFdy(uv) yaklaşık çevrilir", dx.Compiled && dx.Warnings.Any(w => w.Code == "DERIVATIVE_APPROX"), Names(dx));
            GlslConversionResult dxBad = Conv("void main() { vec2 uv = gl_FragCoord.xy / iResolution.y; float s = sin(uv.x * 40.0); gl_FragColor = vec4(dFdx(s)); }", "g78b_dfdx2");
            Check("G78b-4: koordinat olmayan dFdx(s) çevrilmez (yanlış görüntü üretilmez): DERIVATIVE uyarısı", !dxBad.Compiled && dxBad.Warnings.Any(w => w.Code == "DERIVATIVE"), Names(dxBad));

            // ---- 5) matris fonksiyonları + dizi kurucusu
            const string mats =
@"void main() {
    mat2 m = mat2(2.0, 1.0, 1.0, 1.0);
    mat3 n = mat3(2.0, 0.0, 1.0, 1.0, 1.0, 0.0, 0.0, 1.0, 3.0);
    mat2 i2 = inverse(m) * m;
    mat3 i3 = inverse(n) * n;
    float err = abs(i2[0][0] - 1.0) + abs(i2[1][0]) + abs(i2[0][1]) + abs(i2[1][1] - 1.0);
    for (int c = 0; c < 3; c++) for (int r = 0; r < 3; r++) err += abs(i3[c][r] - (c == r ? 1.0 : 0.0));
    mat3 t = transpose(n);
    float ok = abs(t[0][1] - n[1][0]) + abs(t[2][0] - n[0][2]) + abs(determinant(m) - 1.0) + abs(determinant(n) - 7.0);
    mat2 o = outerProduct(vec2(1.0, 2.0), vec2(3.0, 4.0));
    ok += abs(o[1][0] - 4.0) + abs(o[0][1] - 6.0);
    gl_FragColor = vec4(err <= 0.001 ? 1.0 : 0.0, ok <= 0.001 ? 1.0 : 0.0, round(0.4) + tanh(0.0), 1.0);
}";
            GlslConversionResult mt = Conv(mats, "g78b_mats");
            int[] tc = CentreRgb(Draw(mt, input, W, H, Peak), W, H);
            Check("G78b-5: inverse(m)·m ≈ birim (≤ 1e-3), transpose/determinant/outerProduct doğru, round/tanh yardımcısı dosyaya eklenir (rgb " + Rgb(tc) + ")",
                mt.Compiled && tc[0] == 255 && tc[1] == 255 && tc[2] == 0 && !mt.Warnings.Any(w => w.Code == "UNSUPPORTED_FUNC"), Names(mt) + "\n" + mt.Sksl);

            const string arr =
@"void main() {
    float a[3] = float[](0.1, 0.2, 0.3);
    const float[2] b = float[2](0.25,
        0.5);
    vec2 c[] = vec2[2](vec2(0.0, 0.1), vec2(0.2, 0.3));
    float s = 0.0;
    for (int i = 0; i < 3; i++) s += a[i];
    gl_FragColor = vec4(s, b[0] + b[1], c[1].x + c[1].y, 1.0);
}";
            GlslConversionResult ar = Conv(arr, "g78b_array");
            int[] arc = CentreRgb(Draw(ar, input, W, H, Peak), W, H);
            Check("G78b-5: yerel dizi kurucusu (üç yazım biçimi) açılır, değerler doğru (rgb " + Rgb(arc) + " ≈ 153,191,128), satır eşlemesi korunur",
                ar.Compiled && Near(arc[0], 0.6) && Near(arc[1], 0.75) && Near(arc[2], 0.5) && !ar.Warnings.Any(w => w.Code == "ARRAY_CTOR")
                && ar.Sksl.Split('\n')[ar.OutputLineOf(LineOf(arr, "float s = 0.0")) - 1].Contains("float s"), Names(ar) + "\n" + ar.Sksl);
            GlslConversionResult garr = Conv("const float K[2] = float[](1.0, 2.0);\nvoid main() { gl_FragColor = vec4(K[0]); }", "g78b_garray");
            Check("G78b-5: global const dizi çevrilemez → ARRAY_CTOR, ipucu 'fonksiyonun İÇİNE taşıyın'",
                !garr.Compiled && garr.Warnings.Any(w => w.Code == "ARRAY_CTOR" && w.Hint.Contains("İÇİNE")), Names(garr));

            RunG78bSamples();
        }

        /// <summary>Kalıpları BİRLİKTE kullanan altı örnek: elle düzeltmesiz derlenmeli ve dolu bir kare vermeli.</summary>
        private static void RunG78bSamples()
        {
            var samples = new[]
            {
                new[] { "SDF halka + fwidth", Web2Head +
@"in vec2 vUv;
void main() {
    vec2 q = (vUv - 0.5) * vec2(uResolution.x / uResolution.y, 1.0);
    float d = abs(length(q) - 0.3 - 0.02 * sin(uTime * 3.0)) - 0.05;
    float w = fwidth(d);
    float ring = 1.0 - smoothstep(-w, w, d);
    fragColor = vec4(mix(vec3(0.05, 0.1, 0.2), vec3(1.0, 0.6, 0.2), ring), 1.0);
}" },
                new[] { "PCG gürültülü duman", Web2Head +
@"uniform float uDensity;
uvec2 pcg2d(uvec2 v) {
    v = v * 1664525u + 1013904223u;
    v.x += v.y * 1664525u;
    v.y += v.x * 1664525u;
    return v ^ (v >> 16u);
}
float hash21(vec2 p) { return float(pcg2d(uvec2(ivec2(p))).x) * (1.0 / 4294967295.0); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), u.x), mix(hash21(i + vec2(0.0, 1.0)), hash21(i + 1.0), u.x), u.y);
}
void main() {
    vec2 q = gl_FragCoord.xy / uResolution.y * 4.0;
    float s = 0.0, a = 0.5;
    for (int i = 0; i < 4; i++) { s += a * vnoise(q + vec2(0.0, -uTime)); q *= 2.0; a *= 0.5; }
    fragColor = vec4(vec3(s * uDensity), 1.0);
}" },
                new[] { "% ile dama", Web2Head +
@"void main() {
    ivec2 cell = ivec2(gl_FragCoord.xy / (uResolution.y / 8.0));
    int k = (cell.x + cell.y + int(uTime * 2.0)) % 2;
    int hue = (cell.x * 3 + cell.y) % 5;
    vec3 col = k == 0 ? vec3(0.1) : vec3(float(hue) / 4.0, 0.5, 1.0 - float(hue) / 4.0);
    fragColor = vec4(col, 1.0);
}" },
                new[] { "vUv gradyan", Web2Head +
@"in vec2 vUv;
uniform vec3 uColorA;
uniform vec3 uColorB;
void main() {
    float stops[3] = float[](0.0, 0.5, 1.0);
    float t = smoothstep(stops[0], stops[2], vUv.x + 0.15 * sin(vUv.y * 9.0 + uTime));
    fragColor = vec4(mix(uColorA, uColorB, t), 1.0);
}" },
                new[] { "inverse(mat2) döndürme", Web2Head +
@"mat2 rot(float a) { return mat2(cos(a), sin(a), -sin(a), cos(a)); }
void main() {
    vec2 q = (2.0 * gl_FragCoord.xy - uResolution) / uResolution.y;
    mat2 m = rot(0.6 + uTime * 0.5) * mat2(1.0, 0.0, 0.4, 1.0);
    q = inverse(m) * q;
    q = transpose(rot(0.2)) * q * abs(determinant(m));
    vec2 g = step(0.5, fract(q * 4.0));
    fragColor = vec4(g.x, g.y, 0.4, 1.0);
}" },
                new[] { "92 adımlı ışın yürüyüşü", Web2Head +
@"float map(vec3 p) { return min(length(p - vec3(0.0, 0.0, 0.0)) - 1.0, p.y + 1.0); }
vec3 normalAt(vec3 p) {
    vec2 e = vec2(0.002, 0.0);
    return normalize(vec3(map(p + e.xyy) - map(p - e.xyy), map(p + e.yxy) - map(p - e.yxy), map(p + e.yyx) - map(p - e.yyx)));
}
void main() {
    vec2 q = (2.0 * gl_FragCoord.xy - uResolution) / uResolution.y;
    vec3 ro = vec3(0.0, 0.3, -3.0), rd = normalize(vec3(q, 1.6));
    float t = 0.0;
    int i = 0;
    while (i < 92) {
        float d = map(ro + rd * t);
        if (d < 0.001 || t > 20.0) break;
        t += d;
        i++;
    }
    vec3 col = vec3(0.1, 0.15, 0.3);
    if (t < 20.0) col = vec3(0.9, 0.8, 0.6) * max(0.1, dot(normalAt(ro + rd * t), normalize(vec3(0.6, 0.7, -0.4))));
    fragColor = vec4(col, 1.0);
}" }
            };

            var small = new byte[320 * 180 * 4];
            SampleFrame.Fill(small, 320, 180);
            var full = new byte[1920 * 1080 * 4];
            SampleFrame.Fill(full, 1920, 1080);
            int index = 0;
            foreach (string[] s in samples)
            {
                GlslConversionResult r = Conv(s[1], "g78b_ornek" + (++index));
                double dev = 0;
                long ms = -1;
                if (r.Compiled)
                {
                    dev = Deviation(Render(r.Sksl, small, 320, 180, 0.030 + 0.2));
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    Render(r.Sksl, full, 1920, 1080, 0.030 + 0.2);
                    ms = watch.ElapsedMilliseconds;
                }
                Console.WriteLine("         BİLGİ G78b örnek '" + s[0] + "': 1080p CPU " + ms + " ms/kare (derleme dahil), 320x180 sapma " + dev.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                Check("G78b-6 '" + s[0] + "': elle düzeltmesiz çeviri → derleme → 320x180 kare dolu (tek renk değil)", r.Compiled && dev > 8, Names(r) + "\n" + r.Sksl);
            }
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
