using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Packs;
using MyProject.UI.Settings;

namespace PackUiSandbox
{
    /// <summary>
    /// Paket ekranı (PackTiming, PackEditForm, PackManagerForm) testi. Argümansız çalışır; iki test kullanıcısının
    /// verisini baştan ve sondan siler. Kullanıcılar IsActive = 0 olduğundan bu hesaplarla giriş yapılamaz.
    /// </summary>
    internal static partial class Program
    {
        private const string EmailA = "packui.sandbox@example.com";
        private const string EmailB = "packui.sandbox.b@example.com";

        private const string ShakeJson = "{\"schemaVersion\":1,\"params\":{\"amplitude\":40},\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"exp\"}}";
        private const string FlashJson = "{\"schemaVersion\":1,\"envelope\":{\"attackMs\":33,\"holdMs\":0,\"decayMs\":250,\"curve\":\"exp\"}}";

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
            UserSettings.PathOverride = Path.Combine(Path.GetTempPath(), "PackUiSandbox_settings.json");

            try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
            catch (Exception ex)
            {
                Console.WriteLine("SQL Server'a bağlanılamadı (localhost, Windows kimlik doğrulaması): " + ex.Message);
                return 1;
            }

            try
            {
                Cleanup(EmailA, EmailB);
                int a = EnsureUser(EmailA);
                int b = EnsureUser(EmailB);
                new EffectLibraryService().SyncBuiltIns();
                CurrentSession.Start(a, EmailA, "PackUi", "Sandbox", "User");
                if (!Environment.GetCommandLineArgs().Contains("--g89")) { Run(a, b); TestLocalization(); TestEngineLocalization(); }   // G85, G87; "--g89" = yalnız G89
                TestComboLibrary(a);   // G89
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("KALDI  Beklenmeyen istisna: " + ex);
            }
            finally
            {
                try { Cleanup(EmailA, EmailB); CurrentSession.Clear(); }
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
                VALUES (@Email, 'PackUi', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", email),
                    new SqlParameter("@Hash", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;",
                new[] { new SqlParameter("@Email", email) }));
        }

        /// <summary>Yalnız verilen test kullanıcılarının verisi: PackItems → Packs → Presets (kullanıcıların kendisi kalır).</summary>
        private static void Cleanup(params string[] emails)
        {
            for (int i = 0; i < emails.Length; i++)
            {
                string[] sql =
                {
                    "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E));",
                    "DELETE FROM Packs WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E);",
                    "DELETE FROM EffectPresets WHERE UserId IN (SELECT UserId FROM Users WHERE Email = @E);"
                };
                foreach (string q in sql)
                    DbConnectionFactory.ExecuteNonQuery(q, new[] { new SqlParameter("@E", emails[i]) });
            }
        }

        private static int EffectId(string code)
        {
            return new EffectLibraryService().GetEffects().First(e => e.IsBuiltIn && e.Code == code).EffectDefinitionId;
        }

        private static EffectPreset MakePreset(string name, string effectCode, string json)
        {
            var r = new EffectPresetService().SavePreset(new EffectPreset
            {
                Name = name,
                EffectDefinitionId = EffectId(effectCode),
                ParamValuesJson = json
            });
            if (!r.Success) throw new InvalidOperationException("Hazırlık preseti kaydedilemedi: " + r.Message);
            return r.Data;
        }

        private static Pack FindPack(string name)
        {
            var p = new PackService().GetPacks().FirstOrDefault(x => x.Name == name);
            return p == null ? null : new PackService().GetPack(p.PackId).Data;
        }

        private static int Count(string sql, string param, int value)
        {
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar(sql, new[] { new SqlParameter(param, value) }));
        }

        private static string Seeds(Pack p)
        {
            return string.Join(",", p.Items.Select(i => i.Seed));
        }

        // ---------- Kontroller ----------

        private static void Run(int userA, int userB)
        {
            var shake = MakePreset("UI Sert Shake", "shake", ShakeJson);
            var flash = MakePreset("UI Flaş", "flash", FlashJson);
            MakePreset("UI Dalga", "wave", "{\"schemaVersion\":1}");
            string msg;

            // 1. PackTiming
            int e1 = PackTiming.EndMs(250, ShakeJson);
            int e2 = PackTiming.EndMs(100, "{\"schemaVersion\":1}");
            int total = PackTiming.TotalMs(new[]
            {
                new KeyValuePair<int, string>(0, ShakeJson),      // 340
                new KeyValuePair<int, string>(0, FlashJson),      // 283
                new KeyValuePair<int, string>(250, ShakeJson)     // 590
            });
            Check("1. PackTiming: 250+shake(40+0+300)=590; zarfsız=offset; TotalMs en büyük (590)",
                e1 == 590 && e2 == 100 && total == 590 && PackTiming.TotalMs(null) == 0, e1 + "/" + e2 + "/" + total);

            // 2. Yeni paket
            using (var form = new PackEditForm())
            {
                form.PackName = "UI Darbe";
                form.AddItem(shake.EffectPresetId, 0, 1, 1, 0);
                form.AddItem(flash.EffectPresetId, 0, 0.6, 1, 0);
                form.AddItem(shake.EffectPresetId, 250, 0.5, 0.8, 0);
                string totalText = form.TotalText;
                bool ok = form.TrySave(out msg);
                var saved = FindPack("UI Darbe");
                bool seeded = saved != null && saved.Items.All(i => i.Seed != 0);
                bool order = saved != null && string.Join(",", saved.Items.Select(i => i.SortOrder)) == "0,1,2";
                Check("2. Yeni paket \"UI Darbe\": TotalText 0.590 sn, TrySave true, 3 öğe, SortOrder 0,1,2, tohumlar atanmış",
                    totalText == "Kombo süresi: 0.590 sn" && ok && saved != null && saved.Items.Count == 3 && seeded && order,
                    totalText + " | " + msg);
            }

            // 3. Aynı ad
            using (var form = new PackEditForm())
            {
                form.PackName = "UI Darbe";
                form.AddItem(shake.EffectPresetId, 0, 1, 1, 0);
                bool ok = form.TrySave(out msg);
                Check("3. Aynı adla ikinci paket: false, mesajda \"zaten var\" (" + msg + ")", !ok && msg.Contains("zaten var"), msg);
            }

            // 4. Öğesiz
            using (var form = new PackEditForm())
            {
                form.PackName = "UI Boş";
                bool ok = form.TrySave(out msg);
                Check("4. Öğesiz paket: false, mesajda \"en az 1 öğe\" (" + msg + ")", !ok && msg.Contains("en az 1 öğe"), msg);
            }

            // 5. Aralık dışı şiddet
            int packsBefore = new PackService().GetPacks().Count;
            using (var form = new PackEditForm())
            {
                form.PackName = "UI Hatalı";
                form.AddItem(shake.EffectPresetId, 0, 5, 1, 0);
                bool ok = form.TrySave(out msg);
                Check("5. Şiddet 5: false, mesajda öğe ve alan adı; DB değişmedi (" + msg + ")",
                    !ok && msg.Contains("Öğe 1") && msg.Contains("Intensity")
                    && FindPack("UI Hatalı") == null && new PackService().GetPacks().Count == packsBefore, msg);
            }

            // 6. Düzenleme + Aşağı
            var before = FindPack("UI Darbe");
            using (var form = new PackEditForm(before))
            {
                bool three = form.ItemsGrid.Rows.Count == 3;
                form.SelectRow(0);
                form.MoveItem(0, 1);   // "Aşağı" düğmesinin yaptığı iş
                bool ok = form.TrySave(out msg);
                var after = FindPack("UI Darbe");
                bool reordered = after != null && after.Items.Count == 3
                    && after.Items[0].EffectPresetId == flash.EffectPresetId
                    && after.Items[1].OffsetMs == 0 && after.Items[2].OffsetMs == 250;
                string expectSeeds = string.Join(",", new[] { before.Items[1].Seed, before.Items[0].Seed, before.Items[2].Seed });
                Check("6. Düzenleme: 3 öğe açıldı, 1. öğe aşağı taşındı, sıra değişti, tohumlar korundu",
                    three && ok && reordered && Seeds(after) == expectSeeds && after.PackId == before.PackId,
                    msg + " | " + (after == null ? "null" : Seeds(after)) + " beklenen " + expectSeeds);
            }

            // 7. Yönetici formu: liste, arama, detay
            using (var mgr = new PackManagerForm())
            {
                mgr.ReloadList();
                int all = mgr.RowCount;
                mgr.ReloadList("darbe");
                int found = mgr.RowCount;
                mgr.SelectById(before.PackId);
                int detail = mgr.DetailRowCount;
                mgr.ReloadList("%");
                int percent = mgr.RowCount;
                Check("7. Liste: tümü=1, \"darbe\" → 1, detay 3 öğe, \"%\" → 0",
                    all == 1 && found == 1 && detail == 3 && percent == 0, all + "/" + found + "/" + detail + "/" + percent);
            }

            // 8. Kopyala
            var source = FindPack("UI Darbe");
            using (var form = new PackEditForm(PackManagerForm.BuildCopy(source)))
            {
                bool nameOk = form.PackName == "UI Darbe (kopya)";
                bool ok = form.TrySave(out msg);
                var copy = FindPack("UI Darbe (kopya)");
                Check("8. Kopya: \"UI Darbe (kopya)\", 3 öğe, tohumlar kaynakla aynı",
                    nameOk && ok && copy != null && copy.Items.Count == 3 && Seeds(copy) == Seeds(source),
                    msg + " | " + (copy == null ? "null" : Seeds(copy)) + " vs " + Seeds(source));
            }

            // 12. Ekran dışı PNG (2 paket, biri seçili)
            string dir = Path.Combine(Path.GetTempPath(), "PackUiSandbox");
            Directory.CreateDirectory(dir);
            using (var mgr = new PackManagerForm())
            {
                string path = Path.Combine(dir, "pack_list.png");
                Check("12a. pack_list.png (2 paket, biri seçili, detay dolu): " + path,
                    RenderToPng(mgr, path, () => { mgr.ReloadList(); mgr.SelectById(source.PackId); }) && mgr.RowCount == 2 && mgr.DetailRowCount == 3, path);
            }
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                string suffix = theme == ThemeKind.Dark ? "_dark" : "_light";
                using (var edit = new PackEditForm(FindPack("UI Darbe")))
                {
                    string path = Path.Combine(dir, "pack_edit" + suffix + ".png");
                    bool png = RenderToPng(edit, path, () => edit.SelectRow(1));
                    Check("12b. pack_edit" + suffix + ".png (3 öğeli, 2. satır seçili): " + path, png && edit.ItemsGrid.Rows.Count == 3, path);
                    Check("12c. Zaman şeridinde öğe sayısı kadar çubuk (" + edit.TimeStripBarCount + ") ve toplam süre 590 ms (" + edit.TimeStripTotalMs + ")",
                        edit.TimeStripBarCount == 3 && edit.TimeStripTotalMs == 590, edit.TotalText);
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);

            // 12d. Seçili öğe alanları (NumberBox) tabloyla iki yönlü eşlenir
            using (var edit = new PackEditForm(FindPack("UI Darbe")))
            {
                edit.SelectRow(2);   // shake, gecikme 250
                bool loaded = edit.OffsetBox.Enabled && edit.OffsetBox.Value == 250 && Math.Abs((double)edit.IntensityBox.Value - 0.5) < 1e-6;
                edit.OffsetBox.Value = 500;
                bool written = Convert.ToInt32(edit.ItemsGrid.Rows[2].Cells[2].Value) == 500;
                Check("12d. Seçili öğe: kutular tablodan doldu (gecikme 250, şiddet 0.5); kutu 500 → hücre 500, toplam " + edit.TotalText + ", şerit " + edit.TimeStripTotalMs + " ms",
                    loaded && written && edit.TimeStripTotalMs == 840 && edit.TotalText == "Kombo süresi: 0.840 sn", edit.TotalText);
            }

            // 9. Sil
            var toDelete = FindPack("UI Darbe (kopya)");
            int presetsBefore = new EffectPresetService().GetPresets().Count;
            using (var mgr = new PackManagerForm())
            {
                string asked = null;
                mgr.Confirm = t => { asked = t; return true; };
                mgr.ReloadList();
                mgr.SelectById(toDelete.PackId);
                var r = mgr.DeleteSelected();
                int packLeft = Count("SELECT COUNT(*) FROM Packs WHERE PackId = @P;", "@P", toDelete.PackId);
                int itemsLeft = Count("SELECT COUNT(*) FROM PackItems WHERE PackId = @P;", "@P", toDelete.PackId);
                Check("9. Sil: onay metni adı içerir, paket ve öğeleri gitti, presetler duruyor",
                    r.Success && asked != null && asked.Contains("UI Darbe (kopya)") && packLeft == 0 && itemsLeft == 0
                    && new EffectPresetService().GetPresets().Count == presetsBefore, asked + " | " + r.Message);
            }

            // 10. Başka kullanıcı
            CurrentSession.Clear();
            CurrentSession.Start(userB, EmailB, "PackUi", "SandboxB", "User");
            var bPreset = MakePreset("UI B Preset", "flash", FlashJson);
            var bPack = new PackService().SavePack(new Pack { Name = "UI B Paketi" },
                new List<PackItem> { new PackItem { EffectPresetId = bPreset.EffectPresetId } });
            if (!bPack.Success) throw new InvalidOperationException(bPack.Message);
            CurrentSession.Clear();
            CurrentSession.Start(userA, EmailA, "PackUi", "Sandbox", "User");
            using (var mgr = new PackManagerForm())
            {
                mgr.ReloadList("B Paketi");
                bool hidden = mgr.RowCount == 0;
                mgr.ReloadList("");
                hidden = hidden && mgr.RowCount == 1;
                using (var form = new PackEditForm(new Pack { PackId = bPack.Data.PackId }))
                {
                    string m2;
                    bool saved = form.TrySave(out m2);
                    Check("10. B'nin paketi A'nın listesinde yok; A, B'nin paketini açamaz (" + form.LoadError + ")",
                        hidden && !string.IsNullOrEmpty(form.LoadError) && !saved && !form.AddItemEnabled && form.ItemsGrid.Rows.Count == 0,
                        "gizli=" + hidden + " hata=" + form.LoadError);
                }
            }

            // 11. Presetsiz kullanıcı
            Cleanup(EmailB);
            CurrentSession.Clear();
            CurrentSession.Start(userB, EmailB, "PackUi", "SandboxB", "User");
            using (var form = new PackEditForm())
            {
                Check("11. Presetsiz kullanıcı: Öğe Ekle devre dışı + uyarı (" + form.StatusText + ")",
                    !form.AddItemEnabled && form.StatusText.Contains("Önce Presetlerim ekranından preset oluşturun."), form.StatusText);
            }
            CurrentSession.Clear();
            CurrentSession.Start(userA, EmailA, "PackUi", "Sandbox", "User");

            // 14. Dışa/içe aktarma düğmeleri (G27)
            RunExchangeUi(dir);

            // 13. Ana ekran düğmeleri
            using (var main = new UserMainForm())
            {
                string path = Path.Combine(dir, "main_buttons.png");
                bool png = RenderToPng(main, path, null);
                var texts = new List<string>();
                CollectButtons(main, texts);
                Check("13. UserMainForm: Presetlerim, Video Editörü, Kombolarım düğmeleri var; main_buttons.png: " + path,
                    png && texts.Contains("Presetlerim") && texts.Contains("Video Editörü") && texts.Contains("Kombolarım"),
                    string.Join(" | ", texts));
            }
        }

        private static void RunExchangeUi(string dir)
        {
            string file = Path.Combine(dir, "ui_darbe.pkt.json");
            if (File.Exists(file)) File.Delete(file);

            using (var mgr = new PackManagerForm())
            {
                PackImportReport shown = null;
                string error = null;
                string suggested = null;
                mgr.ChooseExportPath = name => { suggested = name; return file; };
                mgr.ShowImportReport = r => shown = r;
                mgr.ShowImportError = t => error = t;

                // Düğmeler: Dışa aktar Secondary, İçe aktar Ghost (ekranda tek Primary: "Yeni")
                mgr.ReloadList("bu-adda-paket-yok");
                bool noSelection = mgr.RowCount == 0 && !mgr.ExportButton.Enabled && mgr.ImportButton.Enabled;
                Check("14a. Düğmeler var: \"" + mgr.ExportButton.Text + "\" (Secondary), \"" + mgr.ImportButton.Text + "\" (Ghost); seçim yokken Dışa aktar devre dışı",
                    mgr.ExportButton.Text == "Dışa aktar…" && mgr.ExportButton.Kind == ButtonKind.Secondary
                    && mgr.ImportButton.Text == "İçe aktar…" && mgr.ImportButton.Kind == ButtonKind.Ghost && noSelection && mgr.AllowDrop,
                    "seçimsiz durum=" + noSelection);

                // Dışa aktar
                var source = FindPack("UI Darbe");
                mgr.ReloadList("");
                mgr.SelectById(source.PackId);
                bool enabled = mgr.ExportButton.Enabled;
                var exp = mgr.ExportSelected();
                string text = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : "";
                Check("14b. Seçimle Dışa aktar etkin; önerilen ad \"UI Darbe.pkt.json\"; dosya yazıldı (kind vfxpack, 3 öğe)",
                    enabled && exp.Success && suggested == "UI Darbe.pkt.json" && text.Contains("\"kind\": \"vfxpack\"")
                    && Newtonsoft.Json.Linq.JObject.Parse(text)["items"].Count() == 3, exp.Message + " | " + suggested);

                // İçe aktar: liste yenilenir, yeni paket seçilir, rapor gösterilir
                int before = mgr.RowCount;
                var imp = mgr.ImportFile(file);
                Check("14c. İçe aktar: \"UI Darbe (içe aktarıldı)\" eklendi ve seçildi, rapor gösterildi, durum satırı (" + mgr.StatusText + ")",
                    imp.Success && shown != null && shown.PackName == "UI Darbe (içe aktarıldı)" && mgr.RowCount == before + 1
                    && mgr.SelectedPackId == imp.Data.PackId && mgr.DetailRowCount == 3 && mgr.StatusText.Contains("içe aktarıldı")
                    && shown.Renames.Any(r => r.Kind == "paket"), imp.Message);

                // Bozuk dosya: hata gösterilir, liste değişmez
                string badFile = Path.Combine(dir, "bozuk.pkt.json");
                File.WriteAllText(badFile, "{ \"schemaVersion\": 1, \"kind\": \"vfxpak\" }", new UTF8Encoding(false));
                int rows = mgr.RowCount;
                var bad = mgr.ImportFile(badFile);
                Check("14d. Bozuk dosya: hata kutusu \"kind\" yolunu söylüyor, liste değişmedi",
                    !bad.Success && error != null && error.Contains("kind") && error.Contains("vfxpack") && mgr.RowCount == rows, error);

                // Rapor penceresi
                using (var rep = new PackImportReportForm(shown))
                {
                    string path = Path.Combine(dir, "screen_import_report.png");
                    Check("14e. Rapor penceresi metni paket adını ve yeniden adlandırmayı içerir; " + path,
                        RenderToPng(rep, path, null) && rep.ReportText.Contains("UI Darbe (içe aktarıldı)") && rep.ReportText.Contains("→"), rep.ReportText);
                }
            }

            // İki temada ekran görüntüsü (seçili paketle)
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                string suffix = theme == ThemeKind.Dark ? "dark" : "light";
                using (var mgr = new PackManagerForm())
                {
                    string path = Path.Combine(dir, "screen_pack_manager_" + suffix + ".png");
                    int id = FindPack("UI Darbe").PackId;
                    bool png = RenderToPng(mgr, path, () => { mgr.ReloadList(); mgr.SelectById(id); });
                    Check("14f. screen_pack_manager_" + suffix + ".png (Dışa/İçe aktar kart başlığında): " + path,
                        png && mgr.ExportButton.Visible && mgr.ExportButton.Enabled && mgr.ImportButton.Visible, path);
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }

        private static void CollectButtons(Control parent, List<string> texts)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Button) texts.Add(c.Text);
                CollectButtons(c, texts);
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
