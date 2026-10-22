using System;
using System.Collections.Generic;
using System.Data.SqlClient;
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
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace PresetUiSandbox
{
    /// <summary>
    /// Preset ekranı (ParamPanel, PresetEditForm, PresetManagerForm) testi. Argümansız çalışır; iki test kullanıcısının
    /// verisini baştan ve sondan siler. Kullanıcılar IsActive = 0 olduğundan bu hesaplarla giriş yapılamaz.
    /// </summary>
    internal static class Program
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

        /// <summary>Yalnız iki test kullanıcısının verisi: PackItems → Packs → Presets (kullanıcıların kendisi kalır).</summary>
        private static void Cleanup()
        {
            string users = "(SELECT UserId FROM Users WHERE Email IN (@A, @B))";
            string[] sql =
            {
                "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN " + users + ");",
                "DELETE FROM Packs WHERE UserId IN " + users + ";",
                "DELETE FROM EffectPresets WHERE UserId IN " + users + ";"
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
            using (var edit = new PresetEditForm(flashPreset))
            {
                string path = Path.Combine(dir, "preset_edit.png");
                Check("10b. preset_edit.png (flash, renk satırlı): " + path, RenderToPng(edit, path, null), path);

                // 12. Geniş düzen değişmedi: PresetEditForm'daki kaydırıcı tek satır düzeninde, ≥ 250 px
                var tracks = new List<TrackBar>();
                CollectTrackBars(edit, tracks);
                int minTrack = int.MaxValue;
                foreach (var t in tracks) minTrack = Math.Min(minTrack, t.Width);
                Check("12. PresetEditForm: TrackBar genişliği ≥ 250 px (tek satır düzeni): " + (tracks.Count == 0 ? "kaydırıcı yok" : minTrack + " px"),
                    tracks.Count > 0 && minTrack >= 250);
                edit.Close();
            }
        }

        private static void CollectTrackBars(Control parent, List<TrackBar> into)
        {
            foreach (Control c in parent.Controls)
            {
                var t = c as TrackBar;
                if (t != null) into.Add(t);
                CollectTrackBars(c, into);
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
