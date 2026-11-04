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
