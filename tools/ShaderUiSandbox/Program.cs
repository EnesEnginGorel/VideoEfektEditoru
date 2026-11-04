using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;
using MyProject.UI.Editor;
using MyProject.UI.Effects;
using MyProject.UI.Settings;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace ShaderUiSandbox
{
    /// <summary>
    /// Shader editörü (EffectTrial, vfxcli check-effect, ShaderEditorForm, EffectManagerForm, editöre bağlama) testi.
    /// Argümansız çalışır; test kullanıcısının verisini baştan ve sondan siler (kullanıcı IsActive = 0: bu hesapla giriş yapılamaz).
    /// Testler gerçek bir mesaj döngüsü (Application.Run) içinde çalışır: "await" sonrası devam UI iş parçacığında sürer.
    /// Çıktı klasörü: %TEMP%\ShaderUiSandbox.
    /// </summary>
    internal static class Program
    {
        private const string Email = "shaderui.sandbox@example.com";

        private static int _failed;
        private static int _total;
        private static string _dir;
        private static readonly bool PerfStrict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";

        private static void Check(string name, bool ok, string detail = null)
        {
            _total++;
            if (!ok) _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "\n         -> " + detail : ""));
        }

        [STAThread]
        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = new UTF8Encoding(false);
            // İşlenmemiş istisna modal pencere açıp check.ps1'i kilitlemesin: konsola yaz, çıkış kodu 1
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("KALDI  işlenmemiş istisna: " + e.ExceptionObject); Environment.Exit(1); };
            Application.EnableVisualStyles();

            // Bekçi: bir adım sessizce asılırsa (ör. modal pencere) check.ps1 sonsuza dek beklemesin
            var watchdog = new System.Threading.Timer(_ =>
            {
                Console.WriteLine("KALDI  zaman aşımı: ShaderUiSandbox 10 dakikada bitmedi (bir adım asılı kalmış olabilir)");
                Environment.Exit(1);
            }, null, TimeSpan.FromMinutes(10), System.Threading.Timeout.InfiniteTimeSpan);

            int exit = 1;
            using (var host = new Form { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) })
            {
                host.Shown += (s, e) => host.BeginInvoke(new Action(async () => { exit = await RunAllAsync(); host.Close(); }));
                Application.Run(host);
            }
            GC.KeepAlive(watchdog);
            return exit;
        }

        private static async Task<int> RunAllAsync()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ShaderUiSandbox");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            Directory.CreateDirectory(_dir);
            Console.WriteLine("Çalışma klasörü: " + _dir);
            // Koyu/açık tema PNG'leri için SetTheme çağrılır: gerçek kullanıcının settings.json'una dokunma
            UserSettings.PathOverride = Path.Combine(_dir, "settings.json");
            UiTheme.SetTheme(ThemeKind.Dark);

            try
            {
                RunEngineTests();
                GlslTests.RunConverter((n, ok, d) => Check(n, ok, d), _dir);                       // G33: GLSL dönüştürücü (DB'siz)
                await RunUiTestsAsync();
                await GlslTests.RunFormAsync((n, ok, d) => Check(n, ok, d), _dir, f => Offscreen(f), null);   // G33: GlslImportForm

                try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
                catch (Exception ex)
                {
                    Console.WriteLine("SQL Server'a bağlanılamadı (localhost, Windows kimlik doğrulaması): " + ex.Message);
                    return 1;
                }
                try
                {
                    Cleanup();
                    int user = EnsureUser(Email);
                    new EffectLibraryService().SyncBuiltIns();
                    CurrentSession.Start(user, Email, "ShaderUi", "Sandbox", "User");
                    await RunDbTestsAsync();
                }
                finally
                {
                    try { Cleanup(); CurrentSession.Clear(); }
                    catch (Exception ex) { _failed++; Console.WriteLine("KALDI  Temizlik: " + ex.Message); }
                }
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("KALDI  Beklenmeyen istisna: " + ex);
            }

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _total + ")"); return 0; }
            Console.WriteLine(_failed + " kontrol KALDI (" + _total + " içinden)");
            return 1;
        }

        // ---------------------------------------------------------------- Hazırlık / temizlik

        private static int EnsureUser(string email)
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", email) });
            if (id != null) return Convert.ToInt32(id);

            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", "User") });
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'ShaderUi', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", email),
                    new SqlParameter("@Hash", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", email) }));
        }

        /// <summary>Yalnız test kullanıcısının verisi: PackItems → Packs → Presets → kullanıcı efektleri (kullanıcının kendisi kalır).</summary>
        private static void Cleanup()
        {
            string users = "(SELECT UserId FROM Users WHERE Email = @A)";
            string[] sql =
            {
                "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN " + users + ");",
                "DELETE FROM Packs WHERE UserId IN " + users + ";",
                "DELETE FROM EffectPresets WHERE UserId IN " + users + ";",
                "DELETE FROM EffectDefinitions WHERE UserId IN " + users + ";"
            };
            foreach (string q in sql) DbConnectionFactory.ExecuteNonQuery(q, new[] { new SqlParameter("@A", Email) });
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static string BuiltIn(string code)
        {
            return BuiltInEffects.LoadAll().First(e => e.Code == code).Sksl;
        }

        private static string Template()
        {
            return EffectTemplates.NewEffectText(null);
        }

        /// <summary>Metindeki "needle" geçen satırın HEMEN ardına bir satır ekler; eklenen satırın 1 tabanlı numarasını döner.</summary>
        private static string InsertAfterLine(string text, string needle, string newLine, out int insertedLineNo)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            int idx = lines.FindIndex(l => l.Contains(needle));
            if (idx < 0) throw new InvalidOperationException("Şablonda '" + needle + "' satırı yok.");
            lines.Insert(idx + 1, newLine);
            insertedLineNo = idx + 2;
            return string.Join("\n", lines);
        }

        private static double Median(List<double> values)
        {
            var sorted = values.OrderBy(v => v).ToList();
            return sorted[sorted.Count / 2];
        }

        /// <summary>Tek efektin gerçek 1080p kare süresi (ms): 1 ısınma + 5 ölçüm, medyan; tahminle karşılaştırmak için.</summary>
        private static double RealMs1080p(string sksl)
        {
            DescriptorResult parsed = EffectDescriptor.Parse(sksl);
            CompileResult compiled = EffectCompiler.Compile(parsed.Descriptor.Sksl);
            if (!compiled.Success) throw new InvalidOperationException("derlenemedi: " + string.Join("; ", compiled.Errors));
            PresetValues values = PresetValues.FromDefaults(parsed.Descriptor);
            const int w = 1920, h = 1080;
            var input = new byte[w * h * 4];
            var output = new byte[input.Length];
            SampleFrame.Fill(input, w, h);
            var times = new List<double>();
            using (var chain = new EffectChain())
            {
                chain.Items.Add(new EffectInstance { Effect = compiled.Effect, Descriptor = parsed.Descriptor, Values = values, Seed = 1234 });
                double peak = values.Envelope.AttackMs / 1000.0;
                chain.Render(input, output, w, h, peak);
                var sw = new Stopwatch();
                for (int i = 0; i < 5; i++)
                {
                    sw.Restart();
                    chain.Render(input, output, w, h, peak);
                    sw.Stop();
                    times.Add(sw.Elapsed.TotalMilliseconds);
                }
            }
            compiled.Effect.Dispose();
            return Median(times);
        }

        private static string Inv(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        // ---------------------------------------------------------------- 1–7: Engine + vfxcli (DB'siz)

        private static void RunEngineTests()
        {
            // 1. SampleFrame
            var a = new byte[160 * 90 * 4];
            var b = new byte[a.Length];
            SampleFrame.Fill(a, 160, 90);
            SampleFrame.Fill(b, 160, 90);
            bool same = a.SequenceEqual(b);
            // (0,0): BGRA sırası → B=a[0], G=a[1], R=a[2]; tepe gökyüzü #1E3A6E (30,58,110) — ilk satır t≈0.008 ile hafif ısınmış
            bool corner = Math.Abs(a[2] - 30) <= 3 && Math.Abs(a[1] - 58) <= 3 && Math.Abs(a[0] - 110) <= 3;
            int fl = ((90 - 5) * 160 + 5) * 4;   // alt satırlardan biri: zemin, yeşil baskın
            bool ground = a[fl + 1] > a[fl + 2] && a[fl + 1] > a[fl];
            Check("1. SampleFrame 160x90: iki çağrı bayt bayt aynı, (0,0) ≈ #1E3A6E, zemin yeşil baskın", same && corner && ground,
                "aynı=" + same + " köşe RGB=" + a[2] + "," + a[1] + "," + a[0] + " zemin RGB=" + a[fl + 2] + "," + a[fl + 1] + "," + a[fl]);

            // 2. shake
            EffectTrialResult shake = EffectTrial.Check(BuiltIn("shake"));
            Check("2. Check(shake): Ok, Problems boş, Weight hafif/orta, Ms64 > 0, Estimated1080pMs > Ms128 > 0",
                shake.Ok && shake.Problems.Count == 0 && (shake.Weight == "hafif" || shake.Weight == "orta") && shake.Ms64 > 0 && shake.Estimated1080pMs > shake.Ms128 && shake.Ms128 > 0,
                "ok=" + shake.Ok + " weight=" + shake.Weight + " ms64=" + shake.Ms64 + " ms128=" + shake.Ms128 + " 1080p=" + shake.Estimated1080pMs);
            Console.WriteLine("         shake: Ms64=" + Inv(shake.Ms64) + " Ms128=" + Inv(shake.Ms128) + " tahmin1080p=" + Inv(shake.Estimated1080pMs) + " ms, 480p=" + Inv(shake.Estimated480pMs) + " ms, " + shake.Weight);
            Console.WriteLine("         " + shake.WeightText);

            // 3. Satır hatası (prelude kaydırması)
            int n;
            string broken = InsertAfterLine(Template(), "float a = amplitude", "    float x = undefinedThing;", out n);
            EffectTrialResult bad = EffectTrial.Check(broken);
            EffectProblem first = bad.Problems.FirstOrDefault();
            Check("3. Gövdeye `undefinedThing` eklenince: Ok=false, Kind=compile, Line = eklenen satır (" + n + ")",
                !bad.Ok && first != null && first.Kind == "compile" && first.Line == n,
                first == null ? "hata yok" : first.Kind + " satır " + first.Line + ": " + first.Message);

            // 4. Üst bilgi hatası
            string noCode = string.Join("\n", Template().Split('\n').Where(l => !l.Contains("\"code\"")));
            EffectTrialResult hdr = EffectTrial.Check(noCode);
            Check("4. Üst bilgide `code` yok: Kind=header, mesajda \"code\" geçer",
                !hdr.Ok && hdr.Problems[0].Kind == "header" && hdr.Problems[0].Message.Contains("code"),
                hdr.Problems.Count == 0 ? "hata yok" : hdr.Problems[0].ToString());

            // 5. Ağır efekt
            string heavy = Template()
                .Replace("benim_efektim", "agir_efekt")
                .Replace("    float dx = a * sin(p.y / uResolution.y * 40.0 + uTime * 20.0);    // her satır kendi yüksekliğine göre sağa ya da sola gider",
                    "    float dx = 0.0;\n    for (int i = 0; i < 400; i++) { dx += sin(p.y * 0.01 + float(i)) * cos(p.x * 0.01 - float(i * 3)); }\n    dx = dx * a * 0.1;");
            EffectTrialResult hv = EffectTrial.Check(heavy);
            EffectTrialResult inv = EffectTrial.Check(BuiltIn("invert"));
            Check("5a. 400 döngülü efekt: Weight ağır/çok ağır; tahmini invert'ün ≥ 5 katı",
                hv.Ok && (hv.Weight == "ağır" || hv.Weight == "çok ağır") && hv.Estimated1080pMs >= 5 * inv.Estimated1080pMs,
                "ok=" + hv.Ok + " " + hv.Weight + " tahmin=" + Inv(hv.Estimated1080pMs) + " invert=" + Inv(inv.Estimated1080pMs) + " " + string.Join("; ", hv.Problems.Select(p => p.ToString())));
            Console.WriteLine("         ağır efekt: Ms64=" + Inv(hv.Ms64) + " Ms128=" + Inv(hv.Ms128) + " tahmin1080p=" + Inv(hv.Estimated1080pMs) + " (" + hv.Weight + "); invert tahmin=" + Inv(inv.Estimated1080pMs));

            foreach (string code in new[] { "shake", "vignette", "blockglitch" })
            {
                EffectTrialResult t = EffectTrial.Check(BuiltIn(code));
                double real = RealMs1080p(BuiltIn(code));
                double ratio = real > 0 ? t.Estimated1080pMs / real : 0;
                bool within = ratio >= 0.5 && ratio <= 2.0;
                string line = code + ": tahmin 1080p=" + Inv(t.Estimated1080pMs) + " ms, gerçek 1080p=" + Inv(real) + " ms, oran=" + ratio.ToString("0.00", CultureInfo.InvariantCulture);
                if (PerfStrict) Check("5b. Tahmin/gerçek 0.5–2× (" + line + ")", within);
                else
                {
                    _total++;
                    Console.WriteLine((within ? "GEÇTİ  " : "UYARI  ") + "5b. Tahmin/gerçek 0.5–2× (" + line + ")" + (within ? "" : "  [VFX_PERF_STRICT=1 değil: kapı değil]"));
                }
            }

            // 6. RenderPreview
            EffectDescriptor invD = BuiltInEffects.LoadAll().First(e => e.Code == "invert").Descriptor;
            const int pw = 160, ph = 90;
            var p1 = new byte[pw * ph * 4];
            var p2 = new byte[p1.Length];
            var src = new byte[p1.Length];
            SampleFrame.Fill(src, pw, ph);
            string err1, err2;
            bool r1 = EffectTrial.RenderPreview(invD, null, invD.Meta.Envelope.AttackMs, p1, pw, ph, out err1);
            bool r2 = EffectTrial.RenderPreview(invD, null, invD.Meta.Envelope.AttackMs, p2, pw, ph, out err2);
            double diff = 0;
            for (int i = 0; i < p1.Length; i += 4)
                for (int c = 0; c < 3; c++) diff += Math.Abs(p1[i + c] - (255 - src[i + c]));
            diff /= (p1.Length / 4) * 3;
            Check("6. RenderPreview(invert, tepe anı) ≈ 255 − SampleFrame (ort. mutlak fark < 3) ve iki çağrı bayt bayt aynı",
                r1 && r2 && diff < 3 && p1.SequenceEqual(p2), "ok=" + r1 + "/" + r2 + " fark=" + diff + " " + err1 + err2);

            string errBad;
            bool rb = EffectTrial.RenderPreview(EffectDescriptor.Parse(broken).Descriptor, null, 40, p1, pw, ph, out errBad);
            Check("6b. Derlenmeyen efektin önizlemesi istisnasız false + satır numaralı Türkçe hata", !rb && errBad != null && errBad.Contains("Satır " + n), errBad);

            // 7. vfxcli check-effect
            string fx = Path.Combine(_dir, "cli");
            Directory.CreateDirectory(fx);
            string goodFile = Path.Combine(fx, "iyi.sksl"), badFile = Path.Combine(fx, "kotu.sksl");
            File.WriteAllText(goodFile, Template(), new UTF8Encoding(false));
            File.WriteAllText(badFile, broken, new UTF8Encoding(false));
            string o0, o1, o2;
            int c0 = RunCli("check-effect \"" + goodFile + "\"", out o0);
            int c1 = RunCli("check-effect \"" + badFile + "\"", out o1);
            int c2 = RunCli("check-effect \"" + Path.Combine(fx, "yok.sksl") + "\"", out o2);
            JObject j0 = TryJson(o0), j1 = TryJson(o1);
            Check("7a. vfxcli check-effect geçerli dosya: çıkış 0, ok:true, code/params/weight dolu",
                c0 == 0 && j0 != null && (bool)j0["ok"] && (string)j0["code"] == "benim_efektim" && ((JArray)j0["params"]).Count == 1 && j0["weight"] != null && j0["estimate1080pMs"] != null,
                "çıkış=" + c0 + " " + o0);
            Check("7b. hatalı dosya: çıkış 1, errors[0].line = " + n + ", code COMPILE_ERROR",
                c1 == 1 && j1 != null && !(bool)j1["ok"] && (int)j1["errors"][0]["line"] == n && (string)j1["errors"][0]["code"] == "COMPILE_ERROR",
                "çıkış=" + c1 + " " + o1);
            Check("7c. olmayan dosya: çıkış 2", c2 == 2, "çıkış=" + c2 + " " + o2);
            Console.WriteLine("         --- check-effect (geçerli) ---\n" + Indent(o0));
            Console.WriteLine("         --- check-effect (hatalı) ---\n" + Indent(o1));

            // Replace (kilitsiz anlık görüntü değişimi) UI tarafında da kullanılır; hızlı kontrol
            var d1 = EffectDescriptor.Parse(Template()).Descriptor;
            var d2 = EffectDescriptor.Parse(Template().Replace("benim_efektim", "ikinci")).Descriptor;
            var us = new UserEffectSource(new[] { d1 });
            us.Replace(new[] { d2 });
            Check("7d. UserEffectSource.Replace: yeni efekt çözülür, eskisi kalkar, Codes güncel",
                us.Resolve("user/ikinci") != null && us.Resolve("user/benim_efektim") == null && us.Codes.Count == 1 && us.Codes[0] == "user/ikinci");
        }

        private static string Indent(string s)
        {
            return "         " + (s ?? "").Replace("\r", "").Replace("\n", "\n         ");
        }

        private static JObject TryJson(string text)
        {
            try { return JObject.Parse(text); } catch (Exception) { return null; }
        }

        /// <summary>vfxcli.exe'yi (çıktı klasörüne kopyalanmış) gerçek süreç olarak çalıştırır; stdout'u döner, çıkış kodunu verir.</summary>
        private static int RunCli(string args, out string stdout)
        {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { };
                p.BeginErrorReadLine();
                stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        // ---------------------------------------------------------------- 8–9: ShaderEditorForm (DB'siz)

        private static T Offscreen<T>(T form) where T : Form
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-32000, -32000);
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            return form;
        }

        private static async Task RunUiTestsAsync()
        {
            // 8. ShaderEditorForm: şablon → derle → parametre + önizleme; bozulunca satır
            var form = Offscreen(new ShaderEditorForm());
            form.Confirm = t => true;
            form.Show();
            await form.CompileNowAsync();
            Check("8a. Şablon: Problems boş, ParamPanel 1 parametre, PreviewHasImage",
                form.Problems.Count == 0 && form.ParamPanel.FloatRowCount == 1 && form.PreviewHasImage,
                "hata=" + form.Problems.Count + " satır=" + form.ParamPanel.FloatRowCount + " önizleme=" + form.PreviewHasImage + " " + form.StatusText);
            Check("8a2. Ağırlık etiketi dolu", !string.IsNullOrEmpty(form.WeightLabelText) && form.WeightLabelText.Contains("ms/kare"), form.WeightLabelText);

            string good = form.Code;
            int n;
            form.Code = InsertAfterLine(good, "float a = amplitude", "    float x = undefinedThing;", out n);
            await form.CompileNowAsync();
            bool lineOk = form.Problems.Count > 0 && form.Problems[0].Line == n;
            form.GoToLine(n);
            Check("8b. Kod bozulunca Problems[0].Line = " + n + "; GoToLine(" + n + ") → CaretLine = " + n,
                lineOk && form.CaretLine == n, "satır=" + (form.Problems.Count > 0 ? form.Problems[0].Line : -1) + " imleç=" + form.CaretLine);

            // 8c. Sözdizimi renklendirme (G24)
            form.Code = good;
            await form.CompileNowAsync();
            TestSyntaxHighlight(form, good);

            // 8d. Ağırlık hapı türü ve hata listesi (DataGridView) satırları
            Check("8d. Derlenmiş şablon: hap türü hafif/orta, hata listesi boş", (form.WeightKind == "hafif" || form.WeightKind == "orta") && form.ErrorRowCount == 0, form.WeightKind + " / " + form.ErrorRowCount);

            // 9. PNG'ler (kendin bak): koyu + açık geçerli efekt, koyu hatalı efekt
            form.Code = good;
            await form.CompileNowAsync();
            UiTheme.SetTheme(ThemeKind.Dark);
            string pngOk = Path.Combine(_dir, "shader_editor_dark.png");
            Check("9a. shader_editor_dark.png (geçerli efekt, önizleme dolu, ağırlık hapı): " + pngOk, Capture(form, pngOk) && form.PreviewHasImage, pngOk);
            // G25: GERÇEK ekran görüntüsü (DrawToBitmap yerli kaydırma çubuğu/başlık çubuğunu yanlış çizebilir). Bilgi amaçlı, KALDI sayılmaz.
            string screenPng = Path.Combine(_dir, "screen_shader_dark.png");
            string how = SandboxShared.ScreenCapture.Capture(form, screenPng, Application.DoEvents);
            Console.WriteLine("   screen_shader_dark.png (" + how + "): kod kutusu dikey çubuk " + SandboxShared.ScreenCapture.Describe(screenPng, form, form.CodeBox.InnerTextBox, "right")
                + "; başlık çubuğu " + SandboxShared.ScreenCapture.Describe(screenPng, form, form, "title") + " -> " + screenPng);
            UiTheme.SetTheme(ThemeKind.Light);
            string pngLight = Path.Combine(_dir, "shader_editor_light.png");
            Check("9a2. shader_editor_light.png (aynı ekran açık temada): " + pngLight, Capture(form, pngLight) && form.PreviewHasImage, pngLight);
            UiTheme.SetTheme(ThemeKind.Dark);

            form.Code = InsertAfterLine(good, "float a = amplitude", "    float x = undefinedThing;", out n);
            await form.CompileNowAsync();
            string pngErr = Path.Combine(_dir, "shader_editor_error_dark.png");
            Check("9b. shader_editor_error_dark.png (hata listesi dolu, hap Danger): " + pngErr,
                Capture(form, pngErr) && form.Problems.Count > 0 && form.ErrorRowCount == form.Problems.Count && form.WeightKind == "hatalı", pngErr);

            // Kaydedilmemiş değişiklikle kapatma onayı
            string asked = null;
            form.Confirm = t => { asked = t; return false; };
            form.Close();
            bool stillOpen = !form.IsDisposed && form.Visible && asked != null;
            form.Confirm = t => true;
            form.Close();
            Check("9c. Kaydedilmemiş değişiklikle kapatırken onay sorulur (Hayır → açık kalır, Evet → kapanır)", stillOpen && form.IsDisposed, "sorulan=" + asked);

            // Kütüphanesiz (DB'siz) kurucu: yeni efekt düğmesi ve menü gizli
            using (var panel = new LibraryPanel())
            {
                panel.Attach(new BuiltInEffectSource(), null);
                bool raised = false;
                panel.NewEffectRequested += (s, e) => raised = true;
                Check("9d. Kütüphanesiz LibraryPanel: \"+ Yeni efekt…\" gizli, istek yok sayılır, menü yok",
                    !panel.NewEffectButtonVisible && !panel.RequestNewEffect() && !raised && panel.EffectMenuTextFor("shake") == null);
            }
        }

        private static bool Same(Color a, Color b) { return a.ToArgb() == b.ToArgb(); }
        private static string Hex(Color c) { return "#" + (c.ToArgb() & 0xFFFFFF).ToString("X6"); }

        /// <summary>Koşul doğru olana kadar (UI mesaj döngüsü işlerken) bekler; süre dolarsa false.</summary>
        private static async Task<bool> WaitFor(Func<bool> condition, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (!condition())
            {
                if (sw.ElapsedMilliseconds > timeoutMs) return false;
                await Task.Delay(30);
            }
            return true;
        }

        /// <summary>Metindeki ilk "needle"ın bulunduğu indeksi verir; yoksa testi anlaşılır biçimde patlatır.</summary>
        private static int At(string text, string needle)
        {
            int i = text.IndexOf(needle, StringComparison.Ordinal);
            if (i < 0) throw new InvalidOperationException("Şablonda '" + needle + "' yok.");
            return i;
        }

        /// <summary>
        /// Sözdizimi renklendirme (CodeEditorBox): renkler, metnin/imlecin/kaydırmanın bozulmaması, geri al yığını, 400 satır sınırı, tema geçişi.
        /// Renk okuma: kutudaki karakterin gerçek RichEdit rengi (ColorAt).
        /// </summary>
        private static void TestSyntaxHighlight(ShaderEditorForm form, string good)
        {
            UiTheme.SetTheme(ThemeKind.Dark);
            CodeEditorBox box = form.CodeBox;
            RichTextBox rtb = box.InnerTextBox;
            box.Code = good;
            string text = box.Code;
            bool applied = box.HighlightNow();
            Check("8c1. HighlightNow: kısa metin renklendirildi (" + Inv(box.LastHighlightMs) + " ms)", applied && box.LastHighlightApplied);

            int uniformAt = At(text, "uniform float amplitude");
            int markerAt = At(text, "// @label");
            int commentAt = At(text, "// Görsel");
            int numberAt = At(text, "40.0");
            int identAt = At(text, "float a = amplitude") + "float a = ".Length;
            Check("8c2. \"uniform\" sözcüğü Warning renginde", Same(box.ColorAt(uniformAt + 2), UiTheme.Warning), Hex(box.ColorAt(uniformAt + 2)) + " beklenen " + Hex(UiTheme.Warning));
            Check("8c3. \"// @label\" içindeki @label Accent, başındaki \"//\" MutedText",
                Same(box.ColorAt(markerAt + 4), UiTheme.Accent) && Same(box.ColorAt(markerAt), UiTheme.MutedText),
                Hex(box.ColorAt(markerAt + 4)) + " / " + Hex(box.ColorAt(markerAt)));
            Check("8c4. Yorum metni MutedText", Same(box.ColorAt(commentAt + 6), UiTheme.MutedText), Hex(box.ColorAt(commentAt + 6)));
            Check("8c5. Sayı (40.0) Success", Same(box.ColorAt(numberAt + 1), UiTheme.Success), Hex(box.ColorAt(numberAt + 1)));
            Check("8c6. Sıradan tanımlayıcı (amplitude) taban yazı rengi Text", Same(box.ColorAt(identAt + 2), UiTheme.Text), Hex(box.ColorAt(identAt + 2)));
            Check("8c7. Üst bilgi bloğu (/*{ ... }*/) MutedText", Same(box.ColorAt(At(text, "schemaVersion")), UiTheme.MutedText));

            // Metin, imleç ve seçim bozulmadı
            rtb.Select(At(text, "return image.eval") + 4, 0);
            int selStart = rtb.SelectionStart, line = box.CaretLine;
            box.HighlightNow();
            Check("8c8. Renklendirme sonrası metin, imleç konumu ve CaretLine aynı",
                box.Code == text && rtb.SelectionStart == selStart && rtb.SelectionLength == 0 && box.CaretLine == line,
                selStart + "/" + rtb.SelectionStart + " satır " + line + "/" + box.CaretLine);
            rtb.Select(uniformAt, 25);
            box.HighlightNow();
            Check("8c9. Seçili aralık (25 karakter) renklendirme sonrası aynı", rtb.SelectionStart == uniformAt && rtb.SelectionLength == 25, rtb.SelectionStart + "+" + rtb.SelectionLength);

            // Kaydırma konumu bozulmadı (uzun metin, sona kaydırılmış)
            var longLines = new List<string>();
            for (int i = 1; i <= 120; i++) longLines.Add("float v" + i + " = " + i + ".0;   // satır " + i);
            box.Code = string.Join("\n", longLines);
            rtb.Select(rtb.TextLength, 0);
            rtb.ScrollToCaret();
            Application.DoEvents();
            int firstBefore = rtb.GetCharIndexFromPosition(new Point(1, 1));
            box.HighlightNow();
            int firstAfter = rtb.GetCharIndexFromPosition(new Point(1, 1));
            Check("8c10. Kaydırma konumu aynı (ilk görünen karakter " + firstBefore + " → " + firstAfter + ", 0'dan farklı)", firstBefore > 0 && firstBefore == firstAfter);

            // Geri al: Ctrl+Z son KULLANICI düzenlemesini geri alır, renk değişimini değil
            box.Code = good;                  // Code atamak geri al yığınını temizler
            string before = box.Code;
            box.HighlightNow();               // renklendirme (yığına girmemeli)
            rtb.Select(rtb.TextLength, 0);
            rtb.SelectedText = "// kullanıcı satırı\n";              // kullanıcı düzenlemesi
            box.HighlightNow();               // yeni metni de boya
            bool canUndo = rtb.CanUndo;
            rtb.Undo();                       // Ctrl+Z ile aynı (EM_UNDO)
            Check("8c11. Ctrl+Z: TEK geri alma kullanıcının düzenlemesini siler (renk değişimi yığını kirletmedi)", canUndo && box.Code == before, "CanUndo=" + canUndo + " eşit=" + (box.Code == before));

            // 400+ satır: renklendirme atlanır, hızlıdır
            var big = new List<string>();
            for (int i = 0; i < 500; i++) big.Add("float x" + i + " = 1.0;   // @min satır");
            box.Code = string.Join("\n", big);
            bool bigApplied = box.HighlightNow();
            Check("8c12. 500 satırlık metin renklendirilmez (süre " + Inv(box.LastHighlightMs) + " ms < 50)", !bigApplied && box.LastHighlightMs < 50, "uygulandı=" + bigApplied + " " + Inv(box.LastHighlightMs));
            Check("8c13. Atlanan uzun metinde \"float\" taban rengi Text", Same(box.ColorAt(2), UiTheme.Text), Hex(box.ColorAt(2)));

            // Tema geçişi: renkler yeni temanın belirteçleriyle yeniden boyanır
            box.Code = good;
            box.HighlightNow();
            UiTheme.SetTheme(ThemeKind.Light);
            Check("8c14. Açık temaya geçince \"uniform\" açık temanın Warning'i (" + Hex(UiTheme.Warning) + ")", Same(box.ColorAt(uniformAt + 2), UiTheme.Warning), Hex(box.ColorAt(uniformAt + 2)));
            UiTheme.SetTheme(ThemeKind.Dark);
            Check("8c15. Koyuya dönünce \"uniform\" koyu temanın Warning'i", Same(box.ColorAt(uniformAt + 2), UiTheme.Warning), Hex(box.ColorAt(uniformAt + 2)));
            box.Code = good;
        }

        /// <summary>Formu ekrana çıkarmadan çizer, PNG yazar; istemci alanı tek renk değilse true.</summary>
        private static bool Capture(Form form, string path)
        {
            Application.DoEvents();
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(path, ImageFormat.Png);
                double sum = 0, sumSq = 0;
                int count = 0;
                for (int y = 0; y < bmp.Height; y += 3)
                    for (int x = 0; x < bmp.Width; x += 3)
                    {
                        Color c = bmp.GetPixel(x, y);
                        double g = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                        sum += g; sumSq += g * g; count++;
                    }
                double mean = sum / count;
                double std = Math.Sqrt(Math.Max(0, sumSq / count - mean * mean));
                Console.WriteLine("         " + Path.GetFileName(path) + " " + bmp.Width + "x" + bmp.Height + " std=" + std.ToString("F1", CultureInfo.InvariantCulture));
                return std > 5;
            }
        }

        // ---------------------------------------------------------------- 10–13: DB'li (gerçek BLL)

        private static void Ffmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-v error -y " + args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            var err = new StringBuilder();
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + "): " + err);
            }
        }

        private static List<EffectDefinition> MyEffects()
        {
            return new EffectLibraryService().GetEffects().Where(e => e.UserId.HasValue).ToList();
        }

        private static async Task RunDbTestsAsync()
        {
            var service = new EffectLibraryService();
            await GlslTests.RunSaveAsync((n, ok, d) => Check(n, ok, d), f => Offscreen(f));   // G33: dönüştürülmüş efekt Kaydet ile kütüphanede

            // 10. Kaydet → Efektlerim listesinde; aynı code ikinci kez → BLL hatası
            var mgr = Offscreen(new EffectManagerForm());
            string asked = null;
            mgr.Confirm = t => { asked = t; return true; };
            mgr.Show();
            mgr.ReloadList();
            int before = mgr.RowCount;

            ShaderEditorForm ed1 = mgr.OpenNewEditor();
            Offscreen(ed1);
            ed1.Confirm = t => true;
            await ed1.CompileNowAsync();
            DataResult<EffectDefinition> save1 = ed1.SaveNow();
            mgr.ReloadList();
            Check("10a. Yeni efekt SaveNow → Efektlerim listesinde (satır " + before + " → " + mgr.RowCount + "), başlık \"<ad> — user/<code>\"",
                save1.Success && mgr.RowCount == before + 1 && ed1.Text.Contains("user/benim_efektim"), save1.Message + " | başlık=" + ed1.Text);

            ShaderEditorForm ed2 = new ShaderEditorForm(Template(), null);   // aynı code
            Offscreen(ed2);
            ed2.Confirm = t => true;
            ed2.Show();
            await ed2.CompileNowAsync();
            DataResult<EffectDefinition> save2 = ed2.SaveNow();
            Check("10b. Aynı code ile ikinci yeni efekt: BLL hatası durum satırında ve hata listesinde (\"zaten var\")",
                !save2.Success && ed2.StatusText.Contains("zaten var") && ed2.Problems.Count > 0 && ed2.Problems[0].Message.Contains("zaten var"),
                save2.Message + " | durum=" + ed2.StatusText);
            ed2.Close();

            // Derleme hatası kaydı engeller
            int nn;
            ed1.Code = InsertAfterLine(ed1.Code, "float a = amplitude", "    float x = undefinedThing;", out nn);
            await ed1.CompileNowAsync();
            DataResult<EffectDefinition> blocked = ed1.SaveNow();
            Check("10c. Hatalı kodda Kaydet: kaydetmez, \"Önce hataları düzeltin (N hata)\"", !blocked.Success && ed1.StatusText.StartsWith("Önce hataları düzeltin"), ed1.StatusText);
            ed1.Code = save1.Data.SkslCode;
            await ed1.CompileNowAsync();
            ed1.Close();

            // 11. Yerleşikten kopyala
            ShaderEditorForm copy = mgr.OpenCopyEditor("shake");
            Offscreen(copy);
            copy.Confirm = t => true;
            bool codeOk = copy.Code.Contains("\"code\": \"shake_kopya\"") && copy.Code.Contains("(kopya)");
            await copy.CompileNowAsync();
            DataResult<EffectDefinition> copySave = copy.SaveNow();
            bool inLibrary = MyEffects().Any(e => e.Code == "shake_kopya");
            using (var panel = new LibraryPanel())
            {
                panel.Attach(EditorEffectSource.Create(), new BllEditorLibrary());
                bool listed = panel.VisibleTitles(LibraryPanel.TabEffects).Any(t => t.Contains("(kopya)")) && panel.VisibleGroups(LibraryPanel.TabEffects).Contains("Benim efektlerim");
                Check("11. Yerleşikten kopyala (shake): kod shake_kopya, kaydedilir, kütüphanede user/shake_kopya",
                    codeOk && copySave.Success && inLibrary && listed, "kod=" + codeOk + " kayıt=" + copySave.Message + " kütüphane=" + inLibrary + " listede=" + listed);
            }
            ShaderEditorForm copy2 = mgr.OpenCopyEditor("shake");
            Offscreen(copy2);
            copy2.Confirm = t => true;
            Check("11b. İkinci kopya: kod shake_kopya2", copy2.Code.Contains("\"code\": \"shake_kopya2\""));
            copy2.Close();
            copy.Close();

            mgr.ReloadList("SHAKE_KOPYA");
            Check("11c. Efektlerim araması büyük/küçük harf duyarsız (\"SHAKE_KOPYA\" → 1)", mgr.RowCount == 1, "satır=" + mgr.RowCount);
            mgr.ReloadList("");

            // 11d. Efektlerim ayrıntı kartı (G24): seçim → ≤ 3 sn içinde döngü kareleri + ağırlık etiketi; hızlı değişimde son seçim kazanır
            EffectDefinition shakeCopy = MyEffects().First(e => e.Code == "shake_kopya");
            EffectDefinition mineDef = MyEffects().First(e => e.Code == "benim_efektim");
            mgr.ReloadList();
            var detailTimer = Stopwatch.StartNew();
            mgr.SelectById(mineDef.EffectDefinitionId);
            mgr.SelectById(shakeCopy.EffectDefinitionId);   // art arda seçim: ilkinin sonucu atılmalı
            bool detailShown = await WaitFor(() => mgr.DetailFrameCount > 0 && mgr.DetailWeightKind != "ölçülüyor", 3000);
            detailTimer.Stop();
            int shakeParams = EffectDescriptor.Parse(shakeCopy.SkslCode).Descriptor.Params.Count;
            Check("11d. Efektlerim ayrıntı kartı: seçim sonrası " + detailTimer.ElapsedMilliseconds + " ms'de " + mgr.DetailFrameCount + " döngü karesi + \"" + mgr.DetailWeightText + "\"",
                detailShown && mgr.DetailFrameCount >= 6 && mgr.DetailMessage == null && mgr.DetailWeightText.Contains("ms/kare 1080p"),
                "kare=" + mgr.DetailFrameCount + " etiket=" + mgr.DetailWeightText + " mesaj=" + mgr.DetailMessage);
            Check("11e. Ayrıntı kartı son seçimi gösterir (ad, user/<kod>, parametre sayısı)",
                mgr.DetailName == shakeCopy.Name && mgr.DetailCode == "user/shake_kopya" && mgr.DetailParamCount == shakeParams,
                mgr.DetailName + " | " + mgr.DetailCode + " | " + mgr.DetailParamCount + " (beklenen " + shakeParams + ")");

            // 12. EditorForm: yeni efekt → kütüphanede → belgeye eklenir; kod değişince önizleme/render değişir
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=2\" -c:v libx264 -pix_fmt yuv420p \"" + Path.Combine(_dir, "klip.mp4") + "\"");
            var editor = Offscreen(new EditorForm());
            editor.Show();
            Application.DoEvents();
            editor.Library.RequestNewEffect();
            ShaderEditorForm se = editor.LastShaderEditor;
            Offscreen(se);
            se.Confirm = t => true;
            await se.CompileNowAsync();
            se.Code = se.Code.Replace("Benim efektim", "Editörden Efekt");
            await se.CompileNowAsync();
            DataResult<EffectDefinition> es = se.SaveNow();
            string newRef = se.EffectRef;
            bool inGroup = editor.Library.VisibleGroups(LibraryPanel.TabEffects).Contains("Benim efektlerim")
                && editor.Library.VisibleTitles(LibraryPanel.TabEffects).Contains("Editörden Efekt");

            CommandResult setMedia = editor.Session.Execute("setMedia", new JObject
            {
                ["path"] = Path.Combine(_dir, "klip.mp4"), ["fps"] = "30/1", ["durationMs"] = 2000, ["width"] = 320, ["height"] = 180
            });
            CommandResult add = es.Success ? editor.Session.Execute("addEffect", new JObject { ["effect"] = newRef, ["startMs"] = 0 }) : null;
            Check("12a. Editör: yeni efekt Saved → \"Benim efektlerim\" grubunda; Session addEffect user/<code> Ok",
                es.Success && inGroup && setMedia.Ok && add != null && add.Ok && editor.StatusText.Contains("Efekt kaydedildi"),
                es.Message + " | grup=" + inGroup + " | setMedia=" + setMedia.Ok + " | add=" + (add == null ? "—" : add.Ok.ToString()) + " | durum=" + editor.StatusText);

            string png1 = Path.Combine(_dir, "render1.png"), png2 = Path.Combine(_dir, "render2.png");
            RenderFrameResult rr1 = RenderService.RenderFrameToPng(editor.Session.Snapshot(), editor.EffectSource, 40, png1);
            se.Code = se.Code.Replace("float dx = a * sin(", "float dx = a * cos(");
            await se.CompileNowAsync();
            DataResult<EffectDefinition> es2 = se.SaveNow();
            RenderFrameResult rr2 = RenderService.RenderFrameToPng(editor.Session.Snapshot(), editor.EffectSource, 40, png2);
            bool differ = rr1.Ok && rr2.Ok && File.Exists(png1) && File.Exists(png2) && !File.ReadAllBytes(png1).SequenceEqual(File.ReadAllBytes(png2));
            Check("12b. Kod değiştirilip yeniden kaydedilince Renderer yeni kodu kullanır (iki PNG farklı)",
                es2.Success && differ, es2.Message + " | " + (rr1.Errors.Count > 0 ? rr1.Errors[0].Message : "") + (rr2.Errors.Count > 0 ? rr2.Errors[0].Message : "") + " fark=" + differ);
            se.Confirm = t => true;
            se.Close();
            editor.Close();

            // 13. Sil: preset bağlı efekt
            int effectId = es.Data.EffectDefinitionId;
            var preset = new EffectPresetService().SavePreset(new EffectPreset { Name = "SE Bağlı Preset", EffectDefinitionId = effectId, ParamValuesJson = "{\"schemaVersion\":1}" });
            mgr.ReloadList();
            mgr.SelectById(effectId);
            asked = null;
            Result del = mgr.DeleteSelected();
            bool effectGone = MyEffects().All(e => e.EffectDefinitionId != effectId);
            bool presetGone = new EffectPresetService().GetPresets().All(p => p.Name != "SE Bağlı Preset");
            Check("13. Sil: preset bağlı efekt → onay metni preset adını içerir; onayla → efekt ve preset gitti",
                preset.Success && del.Success && asked != null && asked.Contains("SE Bağlı Preset") && effectGone && presetGone,
                preset.Message + " | " + del.Message + " | sorulan=" + asked);

            // Efektlerim ekran görüntüsü
            mgr.ReloadList();
            mgr.SelectById(shakeCopy.EffectDefinitionId);
            bool mgrFrames = await WaitFor(() => mgr.DetailFrameCount > 0 && mgr.DetailWeightKind != "ölçülüyor", 3000);
            UiTheme.SetTheme(ThemeKind.Dark);
            string pngMgrDark = Path.Combine(_dir, "effect_manager_dark.png");
            Check("13b. effect_manager_dark.png (liste + ayrıntı kartı + döngü karesi): " + pngMgrDark, mgrFrames && Capture(mgr, pngMgrDark), pngMgrDark);
            UiTheme.SetTheme(ThemeKind.Light);
            string pngMgrLight = Path.Combine(_dir, "effect_manager_light.png");
            Check("13c. effect_manager_light.png: " + pngMgrLight, Capture(mgr, pngMgrLight), pngMgrLight);
            UiTheme.SetTheme(ThemeKind.Dark);
            mgr.Close();
        }
    }
}
