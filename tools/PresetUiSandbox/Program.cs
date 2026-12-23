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
using System.Threading;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace PresetUiSandbox
{
    /// <summary>
    /// Preset ekranı (ParamPanel, PresetEditForm, PresetManagerForm) testi. Argümansız çalışır; iki test kullanıcısının
    /// verisini baştan ve sondan siler. Kullanıcılar IsActive = 0 olduğundan bu hesaplarla giriş yapılamaz.
    /// </summary>
    internal static partial class Program
    {
        private const string EmailA = "presetui.sandbox@example.com";
        private const string EmailB = "presetui.sandbox.b@example.com";

        private static int _failed;
        private static int _total;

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
            // Açık tema PNG'si için tema değiştirilir; kullanıcının gerçek settings.json'una dokunma
            UserSettings.PathOverride = Path.Combine(Path.GetTempPath(), "PresetUiSandbox_settings.json");

            try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
            catch (Exception ex)
            {
                Console.WriteLine("SQL Server'a bağlanılamadı (localhost, Windows kimlik doğrulaması): " + ex.Message);
                return 1;
            }

            try
            {
                Cleanup();
                int a = EnsureUser(EmailA);
                int b = EnsureUser(EmailB);
                new EffectLibraryService().SyncBuiltIns();
                CurrentSession.Start(a, EmailA, "PresetUi", "Sandbox", "User");
                Run(a, b);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("KALDI  Beklenmeyen istisna: " + ex);
            }
            finally
            {
                try { Cleanup(); CurrentSession.Clear(); }
                catch (Exception ex) { _failed++; Console.WriteLine("KALDI  Temizlik: " + ex.Message); }
            }

            Console.WriteLine();
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _total + ")"); return 0; }
            Console.WriteLine(_failed + " kontrol KALDI (" + _total + " içinden)");
            return 1;
        }

        // ---------- Hazırlık / temizlik ----------

        private static int EnsureUser(string email)
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;",
                new[] { new SqlParameter("@Email", email) });
            if (id != null) return Convert.ToInt32(id);

            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;",
                new[] { new SqlParameter("@R", "User") });
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'PresetUi', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", email),
                    new SqlParameter("@Hash", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;",
                new[] { new SqlParameter("@Email", email) }));
        }

        /// <summary>Yalnız iki test kullanıcısının verisi: PackItems → Packs → Presets → kullanıcı efektleri (kullanıcıların kendisi kalır).</summary>
        private static void Cleanup()
        {
            string users = "(SELECT UserId FROM Users WHERE Email IN (@A, @B))";
            string[] sql =
            {
                "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN " + users + ");",
                "DELETE FROM Packs WHERE UserId IN " + users + ";",
                "DELETE FROM EffectPresets WHERE UserId IN " + users + ";",
                "DELETE FROM EffectDefinitions WHERE UserId IN " + users + ";"
            };
            foreach (string q in sql)
                DbConnectionFactory.ExecuteNonQuery(q, new[] { new SqlParameter("@A", EmailA), new SqlParameter("@B", EmailB) });
        }

        private static EffectDescriptor DescriptorOf(string code)
        {
            return BuiltInEffects.LoadAll().First(e => e.Code == code).Descriptor;
        }

        private static int EffectId(string code)
        {
            return new EffectLibraryService().GetEffects().First(e => e.IsBuiltIn && e.Code == code).EffectDefinitionId;
        }

        private static EffectPreset FindByName(int userId, string name)
        {
            return new EffectPresetService().GetPresets().FirstOrDefault(p => p.Name == name);
        }

        private static EffectPreset MakePreset(string name, string effectCode, string json = null)
        {
            var r = new EffectPresetService().SavePreset(new EffectPreset
            {
                Name = name,
                EffectDefinitionId = EffectId(effectCode),
                ParamValuesJson = json ?? "{\"schemaVersion\":1}"
            });
            if (!r.Success) throw new InvalidOperationException("Hazırlık preseti kaydedilemedi: " + r.Message);
            return r.Data;
        }

        private static double ParamOf(string json, string param)
        {
            return (double)JObject.Parse(json)["params"][param];
        }

        // ---------- Kontroller ----------

        private static void Run(int userA, int userB)
        {
            var shake = DescriptorOf("shake");
            var flash = DescriptorOf("flash");

            // 1. Varsayılanlar
            using (var panel = new ParamPanel())
            {
                panel.Bind(shake, null);
                var v = panel.GetValues();
                var env = v["envelope"];
                Check("1. ParamPanel shake: 2 float satırı, varsayılanlar 12/14, zarf 40/0/300/exp",
                    panel.FloatRowCount == 2 && panel.ColorRowCount == 0
                    && (double)v["params"]["amplitude"] == 12 && (double)v["params"]["frequency"] == 14
                    && (int)env["attackMs"] == 40 && (int)env["holdMs"] == 0 && (int)env["decayMs"] == 300 && (string)env["curve"] == "exp",
                    v.ToString());
            }

            // 2. Renk
            using (var panel = new ParamPanel())
            {
                panel.Bind(flash, JObject.Parse("{\"params\":{\"color\":\"#FFE0A0\"}}"));
                var v = panel.GetValues();
                Check("2. ParamPanel flash: renk satırı, color #FFE0A0, strength 0.85",
                    panel.ColorRowCount == 1 && (string)v["params"]["color"] == "#FFE0A0" && Math.Abs((double)v["params"]["strength"] - 0.85) < 1e-6,
                    v.ToString());
            }

            // 3. NumericUpDown → ValuesChanged, GetValues, ResetToDefaults
            using (var panel = new ParamPanel())
            {
                panel.Bind(shake, null);
                int fired = 0;
                panel.ValuesChanged += (s, e) => fired++;
                panel.GetNumeric("amplitude").Value = 30;
                bool changed = fired > 0 && (double)panel.GetValues()["params"]["amplitude"] == 30;
                panel.ResetToDefaults();
                Check("3. Sayı kutusu 30 → ValuesChanged + GetValues 30; ResetToDefaults → 12",
                    changed && (double)panel.GetValues()["params"]["amplitude"] == 12,
                    "fired=" + fired + " " + panel.GetValues());
            }

            RunPanelChecks(shake);
            RunG50Checks(shake);
            RunG50bChecks(shake);
            RunG57Checks();

            // 4. Türkçe kültür
            var oldCulture = Thread.CurrentThread.CurrentCulture;
            var oldUi = Thread.CurrentThread.CurrentUICulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentUICulture = new CultureInfo("tr-TR");
                using (var panel = new ParamPanel())
                {
                    panel.Bind(flash, null);
                    string json = panel.GetValues().ToString();
                    using (var panel2 = new ParamPanel())
                    {
                        panel2.Bind(flash, JObject.Parse(json));
                        Check("4. tr-TR: JSON'da \"0.85\" (virgül yok), geri Bind aynı değer",
                            json.Contains("0.85") && !json.Contains("0,85")
                            && Math.Abs((double)panel2.GetValues()["params"]["strength"] - 0.85) < 1e-6, json);
                    }
                }
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = oldCulture;
                Thread.CurrentThread.CurrentUICulture = oldUi;
            }

            // 5. Yeni preset kaydı
            string msg;
            using (var form = new PresetEditForm())
            {
                form.SelectEffectByCode("shake");
                form.PresetName = "UI Sert Shake";
                form.Panel.GetNumeric("amplitude").Value = 40;
                bool ok = form.TrySave(out msg);
                var saved = FindByName(userA, "UI Sert Shake");
                Check("5. Yeni preset: TrySave true, DB'de amplitude 40",
                    ok && saved != null && Math.Abs(ParamOf(saved.ParamValuesJson, "amplitude") - 40) < 1e-6, msg);
            }

            // 6. Aynı ad
            using (var form = new PresetEditForm())
            {
                form.SelectEffectByCode("shake");
                form.PresetName = "UI Sert Shake";
                bool ok = form.TrySave(out msg);
                Check("6. Aynı adla ikinci kayıt: TrySave false, mesajda \"zaten var\"", !ok && msg.Contains("zaten var"), msg);
            }

            // 7. Düzenleme
            var existing = FindByName(userA, "UI Sert Shake");
            using (var form = new PresetEditForm(existing))
            {
                bool locked = !form.EffectBox.Enabled;
                form.Panel.GetNumeric("amplitude").Value = 50;
                bool ok = form.TrySave(out msg);
                var after = FindByName(userA, "UI Sert Shake");
                Check("7. Düzenleme: efekt kilitli, amplitude 50 kaydedildi",
                    locked && ok && after != null && after.EffectPresetId == existing.EffectPresetId
                    && Math.Abs(ParamOf(after.ParamValuesJson, "amplitude") - 50) < 1e-6, msg);
            }

            // 8. Liste ve arama
            MakePreset("UI Flaş Sıcak", "flash", "{\"schemaVersion\":1,\"params\":{\"color\":\"#FFE0A0\"}}");
            MakePreset("UI Dalga", "wave");
            int expected = new EffectPresetService().GetPresets().Count;
            using (var mgr = new PresetManagerForm())
            {
                mgr.ReloadList();
                bool all = mgr.RowCount == expected && expected == 3;
                mgr.ReloadList("sert");
                bool sert = mgr.RowCount == 1;
                mgr.ReloadList("%");
                bool percent = mgr.RowCount == 0;
                Check("8. Liste: tümü = " + expected + ", \"sert\" → 1, \"%\" → 0",
                    all && sert && percent, "tümü=" + all + " sert=" + sert + " yüzde=" + percent);
            }

            // 9. Silme
            MakePreset("UI Silinecek", "invert");
            using (var mgr = new PresetManagerForm())
            {
                string asked = null;
                mgr.Confirm = t => { asked = t; return true; };
                mgr.ReloadList();
                mgr.SelectById(FindByName(userA, "UI Silinecek").EffectPresetId);
                var r = mgr.DeleteSelected();
                Check("9a. Kullanılmayan preset silindi (onay metni adı içerir)",
                    r.Success && FindByName(userA, "UI Silinecek") == null && asked != null && asked.Contains("UI Silinecek"), r.Message);

                var packed = MakePreset("UI Paketli", "invert");
                var pack = new PackService().SavePack(new Pack { Name = "UI Paketi" },
                    new List<PackItem> { new PackItem { EffectPresetId = packed.EffectPresetId, OffsetMs = 0 } });
                if (!pack.Success) throw new InvalidOperationException(pack.Message);

                asked = null;
                mgr.ReloadList();
                mgr.SelectById(packed.EffectPresetId);
                var r2 = mgr.DeleteSelected();
                object items = DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM PackItems WHERE PackId = @P;",
                    new[] { new SqlParameter("@P", pack.Data.PackId) });
                object packLeft = DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM Packs WHERE PackId = @P;",
                    new[] { new SqlParameter("@P", pack.Data.PackId) });
                Check("9b. Pakette kullanılan preset: onay metni paket adını içerir; silinince preset+öğe gider, paket kalır",
                    r2.Success && asked != null && asked.Contains("UI Paketi") && FindByName(userA, "UI Paketli") == null
                    && Convert.ToInt32(items) == 0 && Convert.ToInt32(packLeft) == 1, asked + " | " + r2.Message);
            }

            // 11. Başka kullanıcının preseti görünmez (PNG'den önce: liste 3 presetle kalsın)
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO EffectPresets (UserId, EffectDefinitionId, Name, ParamValuesJson) VALUES (@U, @E, @N, @J);",
                new[] {
                    new SqlParameter("@U", userB), new SqlParameter("@E", EffectId("shake")),
                    new SqlParameter("@N", "UI Başkasının Sert"), new SqlParameter("@J", "{\"schemaVersion\":1}")
                });
            using (var mgr = new PresetManagerForm())
            {
                mgr.ReloadList("Başkasının");
                bool hiddenBySearch = mgr.RowCount == 0;
                mgr.ReloadList("");
                Check("11. Başka kullanıcının preseti listede görünmez", hiddenBySearch && mgr.RowCount == 3, "satır=" + mgr.RowCount);
            }

            // 10. Ekran dışı PNG
            string dir = Path.Combine(Path.GetTempPath(), "PresetUiSandbox");
            Directory.CreateDirectory(dir);
            using (var mgr = new PresetManagerForm())
            {
                string path = Path.Combine(dir, "preset_list.png");
                Check("10a. preset_list.png (3 preset): " + path, RenderToPng(mgr, path, () => mgr.ReloadList()), path);
            }
            var flashPreset = FindByName(userA, "UI Flaş Sıcak");
            // 10b. İki temada düzenleme formu (flash: kaydırıcı + renk satırı + zarf kartı)
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                using (var edit = new PresetEditForm(flashPreset))
                {
                    string path = Path.Combine(dir, "preset_edit" + ThemeSuffix(theme) + ".png");
                    Check("10b. preset_edit" + ThemeSuffix(theme) + ".png (flash, renk satırlı): " + path, RenderToPng(edit, path, () => Pump(() => false, 300)), path);

                    if (theme == ThemeKind.Dark)
                    {
                        // 12. Geniş düzen: PresetEditForm'daki kaydırma alanı (G38 ScrubSlider) tam satır genişliğinde (≥ 250 px); kare TrackBar/NumericUpDown kalmadı
                        var sliders = new List<ScrubSlider>();
                        var legacy = new List<Control>();
                        CollectSliders(edit, sliders, legacy);
                        int minSlider = int.MaxValue;
                        foreach (var t in sliders) minSlider = Math.Min(minSlider, t.Width);
                        Check("12. PresetEditForm: ScrubSlider genişliği ≥ 250 px: " + (sliders.Count == 0 ? "kaydırıcı yok" : minSlider + " px")
                            + "; TrackBar/NumericUpDown sayısı " + legacy.Count,
                            sliders.Count > 0 && minSlider >= 250 && legacy.Count == 0);
                    }
                    edit.Close();
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);

            RunThumbnailChecks();
            RunCardChecks(userA);
        }

        // ---------- G14: küçük resimler (ThumbnailRenderer + SampleFrame) ----------

        /// <summary>ThumbnailRenderer'ı sonuçları toplayarak sarar; Ready olayının geldiği iş parçacığı adını da kaydeder.</summary>
        private sealed class ThumbHarness : IDisposable
        {
            public readonly ThumbnailRenderer Renderer;
            private readonly object _lock = new object();
            private readonly List<ThumbnailResult> _results = new List<ThumbnailResult>();
            private readonly List<string> _threadNames = new List<string>();
            private int _counter;

            public ThumbHarness()
            {
                Renderer = new ThumbnailRenderer(new BuiltInEffectSource());
                Renderer.Ready += (s, r) =>
                {
                    lock (_lock) { _results.Add(r); _threadNames.Add(Thread.CurrentThread.Name); }
                };
            }

            public int CountFor(string key)
            {
                lock (_lock) return _results.Count(r => r.Key == key);
            }

            public ThumbnailResult Last(string key)
            {
                lock (_lock) return _results.LastOrDefault(r => r.Key == key);
            }

            public List<string> ThreadNames { get { lock (_lock) return new List<string>(_threadNames); } }

            public bool WaitFor(string key, int countAtLeast, int timeoutMs = 15000)
            {
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    if (CountFor(key) >= countAtLeast) return true;
                    Thread.Sleep(2);
                }
                return false;
            }

            /// <summary>İsteği verir, sonucunu bekler. Her çağrı kendi anahtarını kullanır.</summary>
            public ThumbnailResult Render(string effectRef, JObject values, bool loop, int w = 160, int h = 90)
            {
                string key = "t" + (++_counter);
                Renderer.Request(new ThumbnailRequest { Key = key, EffectRef = effectRef, Values = values, Loop = loop, Width = w, Height = h });
                return WaitFor(key, 1) ? Last(key) : null;
            }

            public void Dispose() { Renderer.Dispose(); }
        }

        private static byte[] Sample(int w, int h)
        {
            var b = new byte[w * h * 4];
            SampleFrame.Fill(b, w, h);
            return b;
        }

        /// <summary>İki karenin B,G,R kanallarındaki ortalama mutlak farkı (alfa sayılmaz).</summary>
        private static double MeanAbsDiff(byte[] a, byte[] b)
        {
            double sum = 0; long n = 0;
            for (int i = 0; i < a.Length; i += 4)
                for (int c = 0; c < 3; c++) { sum += Math.Abs(a[i + c] - b[i + c]); n++; }
            return sum / n;
        }

        private static double MeanAbsDiffToInverse(byte[] frame, byte[] sample)
        {
            double sum = 0; long n = 0;
            for (int i = 0; i < frame.Length; i += 4)
                for (int c = 0; c < 3; c++) { sum += Math.Abs(frame[i + c] - (255 - sample[i + c])); n++; }
            return sum / n;
        }

        private static double MeanBrightness(byte[] f)
        {
            double sum = 0; long n = 0;
            for (int i = 0; i < f.Length; i += 4) { sum += (f[i] + f[i + 1] + f[i + 2]) / 3.0; n++; }
            return sum / n;
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            return a != null && b != null && a.Length == b.Length && a.SequenceEqual(b);
        }

        private static void RunThumbnailChecks()
        {
            const int W = 160, H = 90;

            // a. SampleFrame belirlenimli; (0,0) piksel ≈ #1E3A6E
            byte[] s1 = Sample(W, H), s2 = Sample(W, H);
            Check("13a. SampleFrame 160x90 iki kez bayt bayt aynı; (0,0) ≈ #1E3A6E (±3)",
                SameBytes(s1, s2) && Math.Abs(s1[2] - 0x1E) <= 3 && Math.Abs(s1[1] - 0x3A) <= 3 && Math.Abs(s1[0] - 0x6E) <= 3 && s1[3] == 255,
                "R=" + s1[2] + " G=" + s1[1] + " B=" + s1[0]);

            using (var t = new ThumbHarness())
            {
                // b. invert ≈ 255 − örnek; flash belirgin parlak
                var inv = t.Render("invert", null, false);
                var fl = t.Render("flash", null, false);
                bool invOk = inv != null && inv.Error == null && inv.Frames.Count == 1;
                bool flOk = fl != null && fl.Error == null && fl.Frames.Count == 1;
                double dInv = invOk ? MeanAbsDiffToInverse(inv.Frames[0], s1) : 999;
                double dFlash = flOk ? MeanBrightness(fl.Frames[0]) - MeanBrightness(s1) : 0;
                Check("13b. invert durağanı ≈ 255 − örnek (ort. fark " + dInv.ToString("F2", CultureInfo.InvariantCulture) + " < 3); flash parlaklık farkı "
                    + dFlash.ToString("F1", CultureInfo.InvariantCulture) + " > 30",
                    invOk && flOk && dInv < 3 && dFlash > 30, (inv != null ? inv.Error : "yok") + " | " + (fl != null ? fl.Error : "yok"));

                // c. belirlenimlilik
                bool det = true;
                string why = "";
                foreach (string code in new[] { "shake", "filmgrain" })
                {
                    var r1 = t.Render(code, null, false);
                    var r2 = t.Render(code, null, false);
                    var l1 = t.Render(code, null, true);
                    var l2 = t.Render(code, null, true);
                    bool same = r1 != null && r2 != null && r1.Error == null && SameBytes(r1.Frames[0], r2.Frames[0]);
                    for (int i = 0; same && l1 != null && l2 != null && i < l1.Frames.Count; i++) same = SameBytes(l1.Frames[i], l2.Frames[i]);
                    if (!same) { det = false; why += code + " "; }
                }
                Check("13c. Aynı istek iki kez → bayt bayt aynı (shake + filmgrain, durağan ve döngü)", det, why);

                // d. shake döngüsü
                EnvelopeSpec env = DescriptorOf("shake").Meta.Envelope;
                long length = Math.Min(env.AttackMs + env.HoldMs + env.DecayMs + 300, 2000);
                int expectedFrames = Math.Max(6, (int)Math.Round(length * 15 / 1000.0, MidpointRounding.AwayFromZero));
                var loop = t.Render("shake", null, true);
                var still = t.Render("shake", null, false);
                bool dOk = loop != null && still != null && loop.Error == null && still.Error == null;
                bool count = dOk && loop.Frames.Count == expectedFrames && loop.FrameIntervalMs == 67;
                bool firstDiffers = dOk && MeanAbsDiff(loop.Frames[0], still.Frames[0]) > 0.5;
                double lastDiff = dOk ? MeanAbsDiff(loop.Frames[loop.Frames.Count - 1], s1) : 999;
                Check("13d. shake döngüsü: " + expectedFrames + " kare, aralık 67 ms; ilk kare ≠ tepe karesi; son kare ≈ örnek (fark " + lastDiff.ToString("F2", CultureInfo.InvariantCulture) + ")",
                    count && firstDiffers && lastDiff < 1,
                    dOk ? "kare=" + loop.Frames.Count + " aralık=" + loop.FrameIntervalMs : "sonuç yok");

                // h. Ready iş parçacığı (13e'den önce, aynı harness'ta çalışan istekler üzerinden)
                List<string> names = t.ThreadNames;
                Check("13h. Ready olayı 'ThumbnailRender' iş parçacığında (UI iş parçacığında değil); " + names.Count + " olayın hepsi",
                    names.Count > 0 && names.All(n => n == "ThumbnailRender") && Thread.CurrentThread.Name != "ThumbnailRender");
            }

            // e. son kazanır (taze çizici: ilk istek derleme yüzünden yavaş, kalanlar birleşir)
            // Referanslar ayrı çizicide (belirlenimli): amplitude 20 beklenen, amplitude 1 bilerek-bozuk (bayat) sonuç.
            ThumbnailResult reference, staleRef;
            using (var tr = new ThumbHarness())
            {
                reference = tr.Render("shake", JObject.Parse("{\"params\":{\"amplitude\":20},\"envelope\":{}}"), false);
                staleRef = tr.Render("shake", JObject.Parse("{\"params\":{\"amplitude\":1},\"envelope\":{}}"), false);
            }
            Check("bilerek-boz (13e): bayat sonuç (amplitude 1) referans (amplitude 20) ile EŞLEŞMEZ → koşul bekleme bunu 'bitti' saymaz",
                reference != null && staleRef != null && reference.Error == null && staleRef.Error == null
                && !SameBytes(staleRef.Frames[0], reference.Frames[0]) && SameBytes(reference.Frames[0], reference.Frames[0]));
            using (var t = new ThumbHarness())
            {
                for (int i = 1; i <= 20; i++)
                {
                    t.Renderer.Request(new ThumbnailRequest
                    {
                        Key = "same", EffectRef = "shake", Loop = false, Width = W, Height = H,
                        Values = JObject.Parse("{\"params\":{\"amplitude\":" + i + "},\"envelope\":{}}")
                    });
                }
                // Sabit bekleme yok: son istek (amplitude 20) çizilip Ready gelene dek yokla (≤ 5 sn).
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 5000)
                {
                    var cur = t.Last("same");
                    if (cur != null && reference != null && cur.Error == null && cur.Frames.Count > 0 && SameBytes(cur.Frames[0], reference.Frames[0])) break;
                    Thread.Sleep(5);
                }
                int arrived = t.CountFor("same");
                var lastResult = t.Last("same");
                Check("13e. Aynı Key ile 20 istek → Ready " + arrived + " kez (≤ 3); sonuncusu en son değerle (amplitude 20) çizilmiş",
                    arrived >= 1 && arrived <= 3 && lastResult != null && reference != null && lastResult.Error == null
                    && SameBytes(lastResult.Frames[0], reference.Frames[0]),
                    "Ready=" + arrived);
            }

            // f. hata sızmaz, iş parçacığı yaşar
            using (var t = new ThumbHarness())
            {
                var bad = t.Render("yok_boyle", null, false);
                var good = t.Render("invert", null, false);
                Check("13f. Bilinmeyen efekt: Frames boş, Error \"bilinmeyen\" içerir; ardından geçerli istek çizildi",
                    bad != null && bad.Frames.Count == 0 && bad.Error != null && bad.Error.Contains("bilinmeyen")
                    && good != null && good.Error == null && good.Frames.Count == 1,
                    bad != null ? bad.Error : "sonuç yok");
                var badParam = t.Render("shake", JObject.Parse("{\"params\":{\"amplitude\":99999}}"), false);
                Check("13f2. Aralık dışı parametre: Error dolu, Frames boş, istisna sızmadı",
                    badParam != null && badParam.Frames.Count == 0 && !string.IsNullOrEmpty(badParam.Error), badParam != null ? badParam.Error : "sonuç yok");
            }

            // g. Dispose
            {
                var t = new ThumbHarness();
                t.Render("invert", null, false);
                var sw = Stopwatch.StartNew();
                t.Dispose();
                long ms = sw.ElapsedMilliseconds;
                bool noThrow = true;
                try { t.Renderer.Request(new ThumbnailRequest { Key = "x", EffectRef = "invert", Width = W, Height = H }); }
                catch (Exception) { noThrow = false; }
                Check("13g. Dispose " + ms + " ms (≤ 1000); iş parçacığı durdu; sonra Request istisna fırlatmaz",
                    ms <= 1000 && t.Renderer.IsStopped && noThrow);
            }

            // i. hız
            using (var t = new ThumbHarness())
            {
                var codes = BuiltInEffects.LoadAll().Select(e => e.Code).ToList();
                var sw = Stopwatch.StartNew();
                bool all = true;
                foreach (string code in codes)
                {
                    var r = t.Render(code, null, false);
                    if (r == null || r.Error != null) { all = false; Console.WriteLine("         " + code + ": " + (r == null ? "sonuç yok" : r.Error)); }
                }
                long total = sw.ElapsedMilliseconds;
                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                Console.WriteLine("         " + codes.Count + " yerleşik efektin durağan küçük resmi: " + total + " ms (ilk derlemeler dahil)");
                Check("13i. " + codes.Count + " yerleşik efektin durağanı hatasız; toplam " + total + " ms" + (strict ? " (< 1500, kapı)" : " (bilgi; kapı VFX_PERF_STRICT=1)"),
                    all && (!strict || total < 1500));
            }
        }

        // ---------- G14: kart ızgarası ve canlı önizleme (gerçek DB) ----------

        /// <summary>Mesaj döngüsünü döndürerek koşul sağlanana ya da süre dolana kadar bekler.</summary>
        private static bool Pump(Func<bool> condition, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Application.DoEvents();
                if (condition()) return true;
                Thread.Sleep(10);
            }
            Application.DoEvents();
            return condition();
        }

        /// <summary>Formu görünmez ama gerçekten gösterir (mesaj döngüsü ve tutamaç olsun).</summary>
        private static void ShowHidden(Form form)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Show();
            IntPtr handle = form.Handle;
            form.PerformLayout();
            Application.DoEvents();
        }

        private static void RunCardChecks(int userA)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PresetUiSandbox");
            Directory.CreateDirectory(dir);

            // j. 3 preset → 3 kart; arama; tüm kartlarda durağan küçük resim
            using (var mgr = new PresetManagerForm())
            {
                ShowHidden(mgr);
                bool three = mgr.RowCount == 3;
                var sw = Stopwatch.StartNew();
                bool stills = Pump(() => mgr.Cards.All(c => c.HasStill), 5000);
                long stillMs = sw.ElapsedMilliseconds;
                mgr.ReloadList("sert");
                bool one = mgr.RowCount == 1;
                mgr.ReloadList("");
                bool back = mgr.RowCount == 3 && Pump(() => mgr.Cards.All(c => c.HasStill), 5000);
                Check("13j. 3 preset → 3 kart; \"sert\" → 1 kart; tüm kartlarda küçük resim (" + stillMs + " ms)",
                    three && stills && one && back, "kart=" + mgr.RowCount + " resim=" + stills);

                // k. fare üstüne gelince oynar, çıkınca durur
                PresetCard card = mgr.Cards[0];
                card.SimulateHover(true);
                bool animating = Pump(() => card.IsAnimating && card.ShownFrameIndex > 0, 3000);
                int shown = card.ShownFrameIndex;
                card.SimulateHover(false);
                bool stopped = !card.IsAnimating && card.ShownFrameIndex == 0 && card.HasStill;
                Check("13k. Fare üstünde döngü oynar (kare " + shown + "'e ilerledi); fare çıkınca durur ve durağana döner",
                    animating && stopped, "oynuyor=" + animating + " durdu=" + stopped);

                // l. seçim + sil + çift tık + klavye
                var cards = mgr.Cards;
                cards[1].SimulateClick();
                bool selected = cards[1].Selected && !cards[0].Selected;
                Func<string, bool> oldConfirm = mgr.Confirm;
                mgr.Confirm = t => false;
                var cancelled = mgr.DeleteSelected();
                bool noDelete = !cancelled.Success && mgr.RowCount == 3;
                mgr.Confirm = oldConfirm;

                string opened = null;
                mgr.RunEditDialog = dlg => { opened = dlg.PresetName; return DialogResult.Cancel; };
                cards[2].SimulateDoubleClick();
                bool dbl = opened != null && opened == cards[2].PresetName && cards[2].Selected;

                var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                keyDown.Invoke(cards[2], new object[] { new KeyEventArgs(Keys.Left) });
                bool arrow = cards[1].Selected && !cards[2].Selected;
                opened = null;
                keyDown.Invoke(cards[1], new object[] { new KeyEventArgs(Keys.Enter) });
                bool enter = opened != null && opened == cards[1].PresetName;
                Check("13l. Tek tık seçer; silme iptalinde kart kalır; çift tık ve Enter düzenlemeyi açar; ← seçimi gezdirir",
                    selected && noDelete && dbl && arrow && enter,
                    "seç=" + selected + " iptal=" + noDelete + " çift=" + dbl + " ok=" + arrow + " enter=" + enter);
            }

            // m. PresetEditForm canlı önizleme
            var existing = FindByName(userA, "UI Sert Shake");
            using (var edit = new PresetEditForm(existing))
            {
                ShowHidden(edit);
                bool first = Pump(() => edit.PreviewHasFrames, 3000);
                int baseline = edit.PreviewRequestCount;
                edit.Panel.GetNumeric("amplitude").Value = 10;
                bool requested = Pump(() => edit.PreviewRequestCount > baseline, 1000) && edit.PreviewHasFrames;
                Pump(() => false, 500);   // bekleyen istek bitsin
                int before = edit.PreviewRequestCount;
                for (int i = 0; i < 10; i++) edit.Panel.GetNumeric("amplitude").Value = 20 + i;   // 10 hızlı değişiklik
                Pump(() => false, 1200);
                int burst = edit.PreviewRequestCount - before;
                Check("13m. Canlı önizleme: ilk döngü geldi; değer değişince istek arttı; 10 hızlı değişiklik → " + burst + " istek (≤ 3)",
                    first && requested && burst >= 1 && burst <= 3 && edit.PreviewHasFrames,
                    "ilk=" + first + " istek=" + requested + " patlama=" + burst);
            }

            // n. PNG'ler: ≥ 6 kart, biri seçili, biri hata kartı
            MakePreset("UI Mono", "mono");
            MakePreset("UI Vinyet", "vignette");
            MakePreset("UI Çok Uzun Bir Preset Adı Kesilip Üç Nokta Almalı", "pixelate");
            int broken = Convert.ToInt32(DbConnectionFactory.ExecuteScalar(
                "INSERT INTO EffectDefinitions (UserId, Code, Name, Category, SkslCode, IsBuiltIn, IsPublic) OUTPUT INSERTED.EffectDefinitionId VALUES (@U, 'uibozuk', N'UI Bozuk Efekt', N'Genel', N'bozuk dosya', 0, 0);",
                new[] { new SqlParameter("@U", userA) }));
            DbConnectionFactory.ExecuteNonQuery(
                "INSERT INTO EffectPresets (UserId, EffectDefinitionId, Name, ParamValuesJson) VALUES (@U, @E, N'UI Bozuk Efektli', N'{\"schemaVersion\":1}');",
                new[] { new SqlParameter("@U", userA), new SqlParameter("@E", broken) });

            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                using (var mgr = new PresetManagerForm())
                {
                    mgr.ClientSize = new Size(960, 640);
                    string path = Path.Combine(dir, "preset_cards" + ThemeSuffix(theme) + ".png");
                    bool rendered = RenderToPng(mgr, path, () =>
                    {
                        Pump(() => mgr.RowCount >= 7 && mgr.Cards.All(c => c.HasStill || c.HasError), 8000);
                        mgr.SelectById(FindByName(userA, "UI Flaş Sıcak").EffectPresetId);
                        Application.DoEvents();
                    });
                    int errorCards = mgr.Cards.Count(c => c.HasError);
                    int selectedCards = mgr.Cards.Count(c => c.Selected);
                    Check("13n. preset_cards" + ThemeSuffix(theme) + ".png: " + mgr.RowCount + " kart (≥ 6), " + selectedCards + " seçili, " + errorCards + " hata kartı: " + path,
                        rendered && mgr.RowCount >= 6 && selectedCards == 1 && errorCards == 1, path);
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);
            using (var edit = new PresetEditForm(FindByName(userA, "UI Flaş Sıcak")))
            {
                string path = Path.Combine(dir, "preset_edit_preview.png");
                bool rendered = RenderToPng(edit, path, () =>
                {
                    Pump(() => edit.PreviewHasFrames, 5000);
                    // Döngünün ilk karesi efektsizdir: efekt görünen bir kareye gelinceye kadar bekle (PNG efekti göstersin)
                    Pump(() => edit.PreviewFrameIndex >= 1, 2000);
                });
                Check("13n2. preset_edit_preview.png (önizleme dolu): " + path, rendered && edit.PreviewHasFrames, path);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Kontrole gerçek farenin gönderdiği mesajı yollar (WndProc → OnMouseDown/Move/Up zincirinin tamamı).</summary>
        private static void SendMouse(Control c, int msg, int keys, int x, int y)
        {
            SendMessage(c.Handle, msg, (IntPtr)keys, (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF)));
        }

        private static string ThemeSuffix(ThemeKind theme) { return theme == ThemeKind.Dark ? "_dark" : "_light"; }

        /// <summary>Formdaki tüm ScrubSlider'ları toplar; kare TrackBar / NumericUpDown varsa onları legacy listesine koyar.</summary>
        private static void CollectSliders(Control parent, List<ScrubSlider> sliders, List<Control> legacy)
        {
            foreach (Control c in parent.Controls)
            {
                var s = c as ScrubSlider;
                if (s != null) sliders.Add(s);
                if (c is TrackBar || c is NumericUpDown) legacy.Add(c);
                CollectSliders(c, sliders, legacy);
            }
        }

        // ---------- G22: ParamPanel (kit) + zarf grafiği ----------

        private static void RunPanelChecks(EffectDescriptor shake)
        {
            // a. Birim tekrarı: "Genlik (px)" → etiket "Genlik", birim yalnız NumberBox'ta
            using (var panel = new ParamPanel())
            {
                panel.Bind(shake, null);
                string l1 = panel.GetLabelText("amplitude"), l2 = panel.GetLabelText("frequency");
                Check("14a. 'Genlik (px)' → etiket '" + l1 + "', NumberBox.Unit '" + panel.GetNumeric("amplitude").Unit + "'; 'Frekans (Hz)' → '" + l2 + "' + '" + panel.GetNumeric("frequency").Unit + "'",
                    l1 == "Genlik" && panel.GetNumeric("amplitude").Unit == "px" && l2 == "Frekans" && panel.GetNumeric("frequency").Unit == "Hz");
            }
            int repeated = 0, rows = 0;
            foreach (var e in BuiltInEffects.LoadAll())
            {
                using (var panel = new ParamPanel())
                {
                    panel.Bind(e.Descriptor, null);
                    foreach (var p in e.Descriptor.Params)
                    {
                        rows++;
                        string text = panel.GetLabelText(p.Name);
                        // Etikette hâlâ " (px)" / " (Hz)" gibi birim parantezi varsa, ya da birim sayı kutusunda yoksa: tekrar
                        if (text == null || text.EndsWith(")", StringComparison.Ordinal)) repeated++;
                        else if (p.Type != "color" && !string.IsNullOrEmpty(p.Unit) && panel.GetNumeric(p.Name).Unit != p.Unit) repeated++;
                    }
                }
            }
            Check("14a2. " + BuiltInEffects.LoadAll().Count() + " yerleşik efektin " + rows + " parametresinde etiket sonunda birim parantezi yok, @unit sayı kutusunda", repeated == 0, "sorunlu satır: " + repeated);

            // b. EnvelopeGraph: çizilen eğri = EnvelopeSpec.Evaluate (motorun fonksiyonu)
            bool allSame = true;
            string why = "";
            foreach (string curve in new[] { "exp", "linear", "smooth", "bounce" })
            {
                var graph = new EnvelopeGraph { Width = UiTheme.SidePanelWidth };
                graph.SetEnvelope(40, 0, 300, curve);
                PointF[] pts = graph.CurvePoints;
                List<double> times = graph.SampleTimes();
                var spec = new EnvelopeSpec { AttackMs = 40, HoldMs = 0, DecayMs = 300, Curve = curve };
                bool same = pts.Length >= 64 && pts.Length == times.Count;
                for (int i = 0; same && i < pts.Length; i++)
                    same = Math.Abs(graph.ValueAtPixelY(pts[i].Y) - spec.Evaluate(times[i])) < 1e-4;
                if (!same) { allSame = false; why += curve + " "; }
                graph.Dispose();
            }
            Check("14b. EnvelopeGraph: dört eğri için her çizim noktası EnvelopeSpec.Evaluate ile aynı (≥ 64 nokta)", allSame, why);

            var g = new EnvelopeGraph { Width = UiTheme.SidePanelWidth };
            g.SetEnvelope(40, 0, 300, "exp");
            PointF[] p2 = g.CurvePoints;
            float attackX = g.ToPixel(40, 0).X;
            PointF atAttack = p2.First(pt => Math.Abs(pt.X - attackX) < 0.01f);
            double yAttack = g.ValueAtPixelY(atAttack.Y), yStart = g.ValueAtPixelY(p2[0].Y), yEnd = g.ValueAtPixelY(p2[p2.Length - 1].Y);
            Check("14b2. attack 40/hold 0/decay 300 exp: x=attack'ta y≈1 (" + yAttack.ToString("F3", CultureInfo.InvariantCulture) + "), x=0'da ≈0 ("
                + yStart.ToString("F3", CultureInfo.InvariantCulture) + "), son noktada ≈0 (" + yEnd.ToString("F3", CultureInfo.InvariantCulture) + "); yükseklik " + g.Height,
                Math.Abs(yAttack - 1) <= 0.03 && Math.Abs(yStart) <= 0.03 && Math.Abs(yEnd) <= 0.03 && g.Height == UiTheme.EnvelopeGraphHeight);
            g.Dispose();

            // Zarf kutuları grafiği günceller: decay 300 → 600 olunca toplam süre 640
            using (var panel = new ParamPanel())
            {
                panel.Bind(shake, null);
                panel.DecayBox.Value = 600;
                Check("14b3. Sönüm kutusu 600 → grafik toplam süresi 640 ms (decay " + panel.Graph.DecayMs + ", curve " + panel.Graph.Curve + ")",
                    panel.Graph.DecayMs == 600 && panel.Graph.AttackMs == 40 && (int)panel.GetValues()["envelope"]["decayMs"] == 600);
                panel.CurveTabs.SelectedIndex = 3;
                Check("14b4. Eğri sekmesi 'bounce' → GetValues ve grafik aynı", (string)panel.GetValues()["envelope"]["curve"] == "bounce" && panel.Graph.Curve == "bounce");
            }

            // c. G38 ScrubSlider: her sayı parametresi TEK satır (kutu + kaydırıcı aynı nesne); sağ tık "Varsayılana dön" @default'u getirir
            using (var panel = new ParamPanel())
            {
                panel.Bind(shake, null);
                int fired = 0;
                panel.ValuesChanged += (s, e) => fired++;
                var slider = panel.GetSlider("amplitude");
                slider.Value = 40;
                bool followed = ReferenceEquals(slider, panel.GetNumeric("amplitude")) && panel.GetNumeric("amplitude").Value == 40 && fired > 0
                    && (double)panel.GetValues()["params"]["amplitude"] == 40;
                ToolStripItem reset = slider.ScrubMenu.Items[0];
                reset.PerformClick();
                Check("14c. Satır = tek ScrubSlider (40 → ValuesChanged, GetValues 40); sağ tık '" + reset.Text + "' → @default 12 (" + slider.Value + ")",
                    followed && reset.Text == "Varsayılana dön" && slider.Value == 12);
                Check("14c2. Preset ekranında Göster düğmesi yok (önizleme oynatıcısı yok), satır iki satırlı, 40 px",
                    panel.GetSweepButton("amplitude") == null && slider.Height == UiTheme.ScrubStackedHeight);
            }

            // d. G38 zarf: tutamak sürükleme → satırlar ve GetValues izler, bırakınca tek ValueCommitted
            using (var f = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Width = 500, Height = 600 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                f.Show();
                panel.Bind(shake, null);
                Pump(() => false, 100);
                EnvelopeGraph graph = panel.Graph;
                int commits = 0, changes = 0;
                graph.ValueCommitted += (s, e) => commits++;
                panel.ValuesChanged += (s, e) => changes++;
                PointF h = graph.HandleCenter(EnvelopeGraph.DecayHandle);
                SendMouse(graph, 0x0201, 1, (int)h.X, (int)h.Y);          // sol bas (sönüm sonu tutamağı)
                for (int i = 1; i <= 5; i++) SendMouse(graph, 0x0200, 1, (int)h.X + i * 10, (int)h.Y);
                SendMouse(graph, 0x0202, 0, (int)h.X + 50, (int)h.Y);     // bırak
                int decay = (int)panel.GetValues()["envelope"]["decayMs"];
                Check("14d. zarf tutamağı +50 px sürüklendi → sönüm 300'den büyüdü (" + decay + "), sönüm satırı aynı (" + panel.DecayBox.Value + "), "
                    + changes + " canlı değişim, TAM 1 ValueCommitted (" + commits + ")",
                    decay > 300 && panel.DecayBox.Value == decay && changes >= 1 && commits == 1);
                f.Close();
            }
        }

        /// <summary>Formu ekrana çıkarmadan çizer, PNG yazar. Form boyutunda ve boş değilse (std sapma &gt; 5) true.</summary>
        private static bool RenderToPng(Form form, string path, Action afterHandle)
        {
            // Görünmez (Opacity 0) ama gerçekten gösterilir: gösterilmemiş formda alt kontroller çizilmez
            form.StartPosition = FormStartPosition.Manual;
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Show();
            IntPtr handle = form.Handle;
            form.PerformLayout();
            if (afterHandle != null) afterHandle();
            Application.DoEvents();

            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(path, ImageFormat.Png);

                // Yalnız istemci alanının (başlık çubuğu hariç) gri tonlu piksellerinin standart sapması: tek renkse ~0, içerik varsa büyük
                Rectangle client = form.RectangleToScreen(form.ClientRectangle);
                int offX = client.X - form.Left, offY = client.Y - form.Top;
                double sum = 0, sumSq = 0;
                int n = 0;
                for (int y = offY; y < offY + form.ClientSize.Height; y += 2)
                    for (int x = offX; x < offX + form.ClientSize.Width; x += 2)
                    {
                        Color c = bmp.GetPixel(x, y);
                        double g = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                        sum += g; sumSq += g * g; n++;
                    }
                double mean = sum / n;
                double std = Math.Sqrt(Math.Max(0, sumSq / n - mean * mean));
                Console.WriteLine("         " + Path.GetFileName(path) + " " + bmp.Width + "x" + bmp.Height + " std=" + std.ToString("F1", CultureInfo.InvariantCulture));
                return File.Exists(path) && handle != IntPtr.Zero && std > 5;
            }
        }
    }
}
