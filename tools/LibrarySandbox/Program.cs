using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Effects;
using MyProject.Entities;
using MyProject.Helpers;
using Newtonsoft.Json.Linq;

namespace LibrarySandbox
{
    /// <summary>
    /// Efekt kütüphanesi (DAL + BLL) testi. Argümansız çalışır; iki test kullanıcısının verisini baştan ve sondan siler.
    /// Kullanıcılar IsActive = 0 olduğundan bu hesaplarla giriş yapılamaz.
    /// </summary>
    internal static class Program
    {
        private const string EmailA = "library.sandbox.a@example.com";
        private const string EmailB = "library.sandbox.b@example.com";

        private static int _failed;
        private static int _total;

        private static int _sabotageChecks;   // G39: adı "bilerek-boz:" ile başlayan kontroller

        private static void Check(string name, bool ok, string detail = null)
        {
            if (name.StartsWith("bilerek-boz:", StringComparison.Ordinal)) _sabotageChecks++;
            _total++;
            if (!ok) _failed++;
            Console.WriteLine((ok ? "GEÇTİ  " : "KALDI  ") + name + (!ok && detail != null ? "\n         -> " + detail : ""));
        }

        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            Console.OutputEncoding = new UTF8Encoding(false);

            try
            {
                DbConnectionFactory.ExecuteScalar("SELECT 1;");
            }
            catch (Exception ex)
            {
                Console.WriteLine("SQL Server'a bağlanılamadı (localhost, Windows kimlik doğrulaması): " + ex.Message);
                Console.WriteLine("SQL Server'ın çalıştığından ve SecureUserManagementDB + Database\\*.sql tablolarının kurulu olduğundan emin olun.");
                return 1;
            }

            try
            {
                Cleanup();
                int a = EnsureUser(EmailA);
                int b = EnsureUser(EmailB);
                bool only = Environment.GetCommandLineArgs().Contains("--g89");   // yalnız G89 (geliştirirken)
                if (!only) RunAll(a, b);
                G89Tests.Run(a, b, EmailA, EmailB, (n, ok, d) => Check(n, ok, d));   // G89: zaman çizgisinden kombo (sonda: kendi kullanıcı efektini bırakır)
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
            Console.WriteLine("bilerek-boz kontrolü: " + _sabotageChecks + " koştu");
            if (_failed == 0) { Console.WriteLine("TÜM KONTROLLER GEÇTİ (" + _total + ")"); return 0; }
            Console.WriteLine(_failed + " kontrol KALDI (" + _total + " içinden)");
            return 1;
        }

        // ---------- Hazırlık / temizlik ----------

        private static void RunAll(int a, int b)
        {
            Run(a, b);
            RunExchange(a, b);
            ProjectTests.Run(a, b, EmailA, EmailB, (n, ok, d) => Check(n, ok, d));   // G49: Projelerim
            G47Tests.Run(a, EmailA, (n, ok, d) => Check(n, ok, d));   // G47: Kütüphanem açılış/geçiş hızı
            RunPasswordFixes();   // G36-b: token yarışı, rol kimliği (kendi test kullanıcılarını kurar ve siler)
        }

        private static int EnsureUser(string email)
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;",
                new[] { new SqlParameter("@Email", email) });
            if (id != null) return Convert.ToInt32(id);

            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;",
                new[] { new SqlParameter("@R", "User") });
            string random = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'Library', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", email),
                    new SqlParameter("@Hash", random),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;",
                new[] { new SqlParameter("@Email", email) }));
        }

        /// <summary>Yalnız iki test kullanıcısının verisi: PackItems → Packs → Presets → Effects (kullanıcıların kendisi kalır).</summary>
        private static void Cleanup()
        {
            string users = "(SELECT UserId FROM Users WHERE Email IN (@A, @B))";
            string[] sql =
            {
                "DELETE FROM Projects WHERE UserId IN " + users + ";",
                "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN " + users + ");",
                "DELETE FROM Packs WHERE UserId IN " + users + ";",
                "DELETE FROM EffectPresets WHERE UserId IN " + users + ";",
                "DELETE FROM EffectDefinitions WHERE UserId IN " + users + ";"
            };
            foreach (string q in sql)
                DbConnectionFactory.ExecuteNonQuery(q, new[] { new SqlParameter("@A", EmailA), new SqlParameter("@B", EmailB) });
        }

        private static void LoginAs(int id, string email)
        {
            CurrentSession.Start(id, email, "Library", "Sandbox", "User");
        }

        private static string DalgaSksl(string code = "dalga", string mainBody = null)
        {
            return "/*{\n" +
                   "  \"schemaVersion\": 1,\n" +
                   "  \"code\": \"" + code + "\",\n" +
                   "  \"name\": \"Dalga\",\n" +
                   "  \"category\": \"Bozulma\",\n" +
                   "  \"description\": \"Görüntüyü yatayda dalgalandırır.\",\n" +
                   "  \"blend\": \"normal\",\n" +
                   "  \"envelope\": { \"attackMs\": 50, \"holdMs\": 0, \"decayMs\": 400, \"curve\": \"smooth\" }\n" +
                   "}*/\n" +
                   "// Dalga: her satırı sinüs kadar sağa-sola kaydırır (görsel: yatay dalgalanma).\n" +
                   "uniform shader image;\n" +
                   "uniform float uEnv;\n" +
                   "uniform float uIntensity;\n" +
                   "uniform float genlik;  // @label \"Genlik\" @min 0 @max 1 @default 0.5 @desc \"Dalga genişliği.\"\n" +
                   "half4 main(float2 p) {\n" +
                   (mainBody ?? "    return image.eval(p + float2(sin(p.y * 0.05) * genlik * 20.0 * uEnv * uIntensity, 0.0));\n") +
                   "}\n";
        }

        private static string Msg(Result r) { return r.Message; }

        // ---------- Testler ----------

        private static void Run(int a, int b)
        {
            var effectSvc = new EffectLibraryService();
            var presetSvc = new EffectPresetService();
            var packSvc = new PackService();
            object startObj = DbConnectionFactory.ExecuteScalar("SELECT SYSDATETIME();");
            DateTime start = Convert.ToDateTime(startObj);

            // 1. SyncBuiltIns
            Console.WriteLine("-- 1. SyncBuiltIns");
            var first = effectSvc.SyncBuiltIns();
            Check("1a SyncBuiltIns başarılı", first.Success, Msg(first));
            var second = effectSvc.SyncBuiltIns();
            Check("1b ikinci çağrı Data = 0", second.Success && second.Data == 0, "Data = " + second.Data + " " + second.Message);

            var builtInCount = BuiltInEffects.LoadAll().Count;
            foreach (string code in new[] { "shake", "flash", "rgbsplit" })
            {
                var row = new EffectDefinitionRepository().GetByCode(null, code);
                Check("1c '" + code + "' DB'de, IsBuiltIn, DescriptorJson dolu",
                    row != null && row.IsBuiltIn && row.UserId == null && !string.IsNullOrEmpty(row.DescriptorJson));
            }

            DbConnectionFactory.ExecuteNonQuery("UPDATE EffectDefinitions SET SkslCode = SkslCode + N' // bozuk' WHERE Code = @C AND UserId IS NULL;",
                new[] { new SqlParameter("@C", "shake") });
            var fixedSync = effectSvc.SyncBuiltIns();
            Check("1d bozulan yerleşik geri düzeltildi (Data = 1)", fixedSync.Success && fixedSync.Data == 1, "Data = " + fixedSync.Data);
            var shakeRow = new EffectDefinitionRepository().GetByCode(null, "shake");
            Check("1e shake SkslCode gömülü dosyayla aynı", shakeRow.SkslCode == BuiltInEffects.LoadAll().First(x => x.Code == "shake").Sksl);

            // 2. SaveUserEffect (A)
            Console.WriteLine("-- 2. SaveUserEffect");
            LoginAs(a, EmailA);
            var dalga = effectSvc.SaveUserEffect(null, DalgaSksl());
            Check("2a geçerli efekt 'dalga' oluştu", dalga.Success && dalga.Data != null && dalga.Data.Code == "dalga" && !dalga.Data.IsBuiltIn && dalga.Data.UserId == a, Msg(dalga));
            Check("2b DescriptorJson dolu", dalga.Success && !string.IsNullOrEmpty(dalga.Data.DescriptorJson));

            var noHeader = effectSvc.SaveUserEffect(null, "half4 main(float2 p) { return half4(1); }");
            Check("2c üst bilgisiz metin → mesajda 'üst bilgi'", !noHeader.Success && noHeader.Message.Contains("üst bilgi"), noHeader.Message);

            var broken = effectSvc.SaveUserEffect(null, DalgaSksl("dalga2", "    return image.eval(p + yokBoyleBirSey);\n"));
            Check("2d derleme hatalı metin → mesajda 'Satır'", !broken.Success && broken.Message.Contains("Satır"), broken.Message);

            var dup = effectSvc.SaveUserEffect(null, DalgaSksl());
            Check("2e aynı code ikinci kez → hata", !dup.Success && dup.Message.Contains("dalga"), dup.Message);

            var shakeId = new EffectDefinitionRepository().GetByCode(null, "shake").EffectDefinitionId;
            var upBuiltIn = effectSvc.SaveUserEffect(shakeId, DalgaSksl("shake"));
            Check("2f yerleşik shake güncellenemez", !upBuiltIn.Success && upBuiltIn.Message.Contains("Yerleşik"), upBuiltIn.Message);

            var upOwn = effectSvc.SaveUserEffect(dalga.Data.EffectDefinitionId, DalgaSksl());
            Check("2g kendi efektini güncelleme (aynı code) çalışır", upOwn.Success && upOwn.Data.UpdatedAt != null, Msg(upOwn));

            // 3. GetEffects
            Console.WriteLine("-- 3. GetEffects");
            var listA = effectSvc.GetEffects();
            Check("3a A: yerleşikler + dalga",
                listA.Count(e => e.IsBuiltIn) == builtInCount && listA.Any(e => e.Code == "dalga") && listA.Count == builtInCount + 1,
                string.Join(",", listA.Select(e => e.Code)));
            LoginAs(b, EmailB);
            var listB = effectSvc.GetEffects();
            Check("3b B: yalnız yerleşikler", listB.Count == builtInCount && listB.All(e => e.IsBuiltIn), string.Join(",", listB.Select(e => e.Code)));

            // 4. SavePreset
            Console.WriteLine("-- 4. SavePreset");
            LoginAs(a, EmailA);
            var sert = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Sert Shake", ParamValuesJson = "{\"params\":{\"amplitude\":40}}" });
            Check("4a 'Sert Shake' kaydedildi", sert.Success, Msg(sert));
            JObject stored = sert.Success ? JObject.Parse(sert.Data.ParamValuesJson) : new JObject();
            Check("4b normalleştirilmiş JSON: schemaVersion 1, amplitude 40, frequency 14, tam zarf",
                (int?)stored["schemaVersion"] == 1 && (double?)stored["params"]?["amplitude"] == 40 && (double?)stored["params"]?["frequency"] == 14
                && (int?)stored["envelope"]?["attackMs"] == 40 && (int?)stored["envelope"]?["decayMs"] == 300 && (string)stored["envelope"]?["curve"] == "exp",
                sert.Success ? sert.Data.ParamValuesJson : "");

            var clamp = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Aşırı", ParamValuesJson = "{\"params\":{\"amplitude\":120}}" });
            Check("4c amplitude 120 → kaydedildi, 80'e sıkıştı, mesajda uyarı",
                clamp.Success && (double)JObject.Parse(clamp.Data.ParamValuesJson)["params"]["amplitude"] == 80 && clamp.Message.Contains("amplitude"), Msg(clamp));

            var typo = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Yazım", ParamValuesJson = "{\"params\":{\"amplitud\":20}}" });
            Check("4d 'amplitud' → mesajda 'amplitude' önerisi", typo.Success && typo.Message.Contains("'amplitude'"), Msg(typo));

            var samePreset = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Sert Shake", ParamValuesJson = "{}" });
            Check("4e aynı ad → hata", !samePreset.Success && samePreset.Message.Contains("zaten var"), samePreset.Message);

            // G39 bilerek-boz: geçersiz preset JSON'u reddedilmeli (kayıt da oluşmamalı), geçerli olan kabul edilmeli
            var badJson = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Bozuk JSON", ParamValuesJson = "{\"params\":{\"amplitude\":" });
            Check("bilerek-boz: yarım (geçersiz) preset JSON'u reddedildi, kayıt yok", !badJson.Success && presetSvc.GetPresets("Bozuk JSON").Count == 0, Msg(badJson));
            var arrayJson = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Dizi JSON", ParamValuesJson = "[1,2]" });
            Check("bilerek-boz: nesne olmayan preset JSON'u ([1,2]) reddedildi, kayıt yok", !arrayJson.Success && presetSvc.GetPresets("Dizi JSON").Count == 0, Msg(arrayJson));
            Check("bilerek-boz: geçerli preset JSON'u ('Sert Shake') kabul edildi", sert.Success, Msg(sert));

            var su = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = dalga.Data.EffectDefinitionId, Name = "Su", ParamValuesJson = "{\"params\":{\"genlik\":0.8}}" });
            Check("4f dalga'dan 'Su' preseti oluştu", su.Success, Msg(su));

            LoginAs(b, EmailB);
            var peek = presetSvc.GetPreset(sert.Data.EffectPresetId);
            Check("4g B: A'nın presetini göremez", !peek.Success && peek.Message.Contains("bulunamadı ya da erişim"), peek.Message);
            var steal = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = dalga.Data.EffectDefinitionId, Name = "Çalıntı", ParamValuesJson = "{}" });
            Check("4h B: A'nın efektiyle preset yapamaz", !steal.Success, steal.Message);
            var overwrite = presetSvc.SavePreset(new EffectPreset { EffectPresetId = sert.Data.EffectPresetId, EffectDefinitionId = shakeId, Name = "Ele geçirildi", ParamValuesJson = "{}" });
            Check("4i B: A'nın presetini güncelleyemez", !overwrite.Success, overwrite.Message);
            var delOther = presetSvc.DeletePreset(sert.Data.EffectPresetId, true);
            Check("4j B: A'nın presetini silemez", !delOther.Success, delOther.Message);
            LoginAs(a, EmailA);
            Check("4k A'nın presetleri sağlam", presetSvc.GetPreset(sert.Data.EffectPresetId).Success);
            // G39 bilerek-boz: aynı kayıt, iki kullanıcı — sahibi okuyabilmeli, başkası okuyamamalı (4g ile eşli)
            Check("bilerek-boz: başka kullanıcı (B) A'nın presetine erişemedi", !peek.Success, peek.Message);
            Check("bilerek-boz: sahibi (A) aynı presete erişti", presetSvc.GetPreset(sert.Data.EffectPresetId).Success);

            // 5. SavePack
            Console.WriteLine("-- 5. SavePack");
            var flashId = new EffectDefinitionRepository().GetByCode(null, "flash").EffectDefinitionId;
            var flas = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = flashId, Name = "Flaş beyaz", ParamValuesJson = "{}" });
            Check("5a flash preseti oluştu", flas.Success, Msg(flas));

            var items = new List<PackItem>
            {
                new PackItem { EffectPresetId = sert.Data.EffectPresetId, OffsetMs = 0 },
                new PackItem { EffectPresetId = flas.Data.EffectPresetId, OffsetMs = 0 },
                new PackItem { EffectPresetId = sert.Data.EffectPresetId, OffsetMs = 250, Intensity = 0.5, Mix = 0.8 },
                new PackItem { EffectPresetId = su.Data.EffectPresetId, OffsetMs = 100, Seed = 777 }
            };
            var pack = packSvc.SavePack(new Pack { Name = "Darbe", Description = "Test paketi" }, items);
            Check("5b 'Darbe' paketi oluştu", pack.Success, Msg(pack));
            Check("5c 4 öğe, SortOrder 0..3, PresetName/EffectName dolu",
                pack.Success && pack.Data.Items.Count == 4 && pack.Data.Items.Select(i => i.SortOrder).SequenceEqual(new[] { 0, 1, 2, 3 })
                && pack.Data.Items.All(i => i.PresetName != "" && i.EffectName != ""));
            Check("5d Seed 0 olanlara 1..16777215 atandı, verilen 777 korundu",
                pack.Success && pack.Data.Items.Where((x, i) => i != 3).All(x => x.Seed >= 1 && x.Seed <= 16777215) && pack.Data.Items[3].Seed == 777,
                pack.Success ? string.Join(",", pack.Data.Items.Select(i => i.Seed)) : "");

            var badItems = new List<PackItem>
            {
                new PackItem { EffectPresetId = sert.Data.EffectPresetId },
                new PackItem { EffectPresetId = flas.Data.EffectPresetId, Intensity = 5 }
            };
            var bad = packSvc.SavePack(new Pack { Name = "Kötü" }, badItems);
            Check("5e Intensity 5 → hata, mesajda 'Öğe 2'", !bad.Success && bad.Message.Contains("Öğe 2") && bad.Message.Contains("Intensity"), bad.Message);
            Check("5f hatalı paket kaydedilmedi", packSvc.GetPacks().All(p => p.Name != "Kötü"));
            var empty = packSvc.SavePack(new Pack { Name = "Boş" }, new List<PackItem>());
            Check("5g öğesiz paket reddedilir", !empty.Success, empty.Message);
            Check("5h GetPacks ItemCount = 4", packSvc.GetPacks().Any(p => p.Name == "Darbe" && p.ItemCount == 4));

            // 6. GetPackPlacementJson
            Console.WriteLine("-- 6. GetPackPlacementJson");
            var json = packSvc.GetPackPlacementJson(pack.Data.PackId);
            Check("6a JSON üretildi", json.Success, Msg(json));
            if (json.Success)
            {
                Console.WriteLine(JObject.Parse(json.Data).ToString(Newtonsoft.Json.Formatting.Indented));
                var root = JObject.Parse(json.Data);
                var arr = (JArray)root["items"];
                Check("6b sourcePackId ve 4 öğe", (int)root["sourcePackId"] == pack.Data.PackId && arr.Count == 4);
                Check("6c effect sırası shake, flash, shake, user/dalga",
                    arr.Select(x => (string)x["effect"]).SequenceEqual(new[] { "shake", "flash", "shake", "user/dalga" }),
                    string.Join(",", arr.Select(x => (string)x["effect"])));
                Check("6d offsetMs 0/0/250/100", arr.Select(x => (int)x["offsetMs"]).SequenceEqual(new[] { 0, 0, 250, 100 }));
                Check("6e params ve envelope dolu", arr.All(x => x["params"] is JObject && x["envelope"] is JObject && ((JObject)x["envelope"]).Count == 4));
                Check("6f label = preset adları", arr.Select(x => (string)x["label"]).SequenceEqual(new[] { "Sert Shake", "Flaş beyaz", "Sert Shake", "Su" }));
                Check("6g intensity/mix/seed alanları var", arr.All(x => x["intensity"] != null && x["mix"] != null && (int)x["seed"] >= 1)
                    && (double)arr[2]["intensity"] == 0.5 && (double)arr[2]["mix"] == 0.8);
            }
            LoginAs(b, EmailB);
            var otherJson = packSvc.GetPackPlacementJson(pack.Data.PackId);
            Check("6h B: A'nın paketinin JSON'una erişemez", !otherJson.Success && otherJson.Message.Contains("bulunamadı ya da erişim"), otherJson.Message);
            Check("6i B: A'nın paketini silemez", !packSvc.DeletePack(pack.Data.PackId).Success);
            LoginAs(a, EmailA);

            // 7. DeletePreset
            Console.WriteLine("-- 7. DeletePreset");
            var delFail = presetSvc.DeletePreset(sert.Data.EffectPresetId, false);
            Check("7a kullanılan preset silinemez, mesajda 'Darbe'", !delFail.Success && delFail.Message.Contains("Darbe"), delFail.Message);
            var usage = presetSvc.GetPresetUsage(sert.Data.EffectPresetId);
            Check("7b GetPresetUsage → ['Darbe']", usage.Success && usage.Data.SequenceEqual(new[] { "Darbe" }));
            var delOk = presetSvc.DeletePreset(sert.Data.EffectPresetId, true);
            Check("7c removeFromPacks = true → silindi", delOk.Success, delOk.Message);
            var after = packSvc.GetPack(pack.Data.PackId);
            Check("7d Darbe 2 öğeye düştü", after.Success && after.Data.Items.Count == 2, after.Success ? after.Data.Items.Count.ToString() : after.Message);

            // 8. DeleteUserEffect
            Console.WriteLine("-- 8. DeleteUserEffect");
            var effUsage = effectSvc.GetEffectUsage(dalga.Data.EffectDefinitionId);
            Check("8a GetEffectUsage → ['Su']", effUsage.Success && effUsage.Data.SequenceEqual(new[] { "Su" }));
            var effFail = effectSvc.DeleteUserEffect(dalga.Data.EffectDefinitionId, false);
            Check("8b kullanılan efekt silinemez; mesajda 'Su' ve 'Darbe'", !effFail.Success && effFail.Message.Contains("Su") && effFail.Message.Contains("Darbe"), effFail.Message);
            Check("8c yerleşik efekt silinemez", !effectSvc.DeleteUserEffect(shakeId, true).Success);
            LoginAs(b, EmailB);
            Check("8d B: A'nın efektini silemez", !effectSvc.DeleteUserEffect(dalga.Data.EffectDefinitionId, true).Success);
            LoginAs(a, EmailA);
            var effOk = effectSvc.DeleteUserEffect(dalga.Data.EffectDefinitionId, true);
            Check("8e deleteDependents = true → silindi", effOk.Success, effOk.Message);
            Check("8f efekt ve Su preseti gitti", !effectSvc.GetEffect(dalga.Data.EffectDefinitionId).Success && !presetSvc.GetPreset(su.Data.EffectPresetId).Success);
            var after2 = packSvc.GetPack(pack.Data.PackId);
            Check("8g Darbe 1 öğeye düştü (flaş)", after2.Success && after2.Data.Items.Count == 1 && after2.Data.Items[0].PresetName == "Flaş beyaz");

            // 9. Audit
            Console.WriteLine("-- 9. Audit");
            foreach (string ev in new[] { "EFFECT_CREATED", "EFFECT_PRESET_CREATED", "PACK_CREATED", "EFFECT_PRESET_DELETED", "EFFECT_DELETED" })
            {
                object n = DbConnectionFactory.ExecuteScalar(
                    "SELECT COUNT(*) FROM AuditLogs WHERE UserId = @U AND EventType = @E AND CreatedAt >= @S;",
                    new[] { new SqlParameter("@U", a), new SqlParameter("@E", ev), new SqlParameter("@S", start) });
                Check("9 audit " + ev, Convert.ToInt32(n) >= 1);
            }

            // 10. SQL enjeksiyonu
            Console.WriteLine("-- 10. SQL enjeksiyonu");
            var inj = presetSvc.GetPresets("'; DROP TABLE Packs;--");
            Check("10a enjeksiyon metni → boş liste", inj.Count == 0);
            Check("10b Packs tablosu hâlâ var", DbConnectionFactory.ExecuteScalar("SELECT OBJECT_ID('Packs');") != DBNull.Value
                && DbConnectionFactory.ExecuteScalar("SELECT OBJECT_ID('Packs');") != null);
            Check("10c paket aramasında da güvenli", packSvc.GetPacks("'; DROP TABLE Packs;--").Count == 0);

            // 11. LIKE kaçışı
            Console.WriteLine("-- 11. LIKE kaçışı");
            var pct = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "100%_test", ParamValuesJson = "{}" });
            Check("11a '100%_test' preseti oluştu", pct.Success, Msg(pct));
            Check("11b GetPresets('100%') bulur", presetSvc.GetPresets("100%").Any(p => p.Name == "100%_test"));
            Check("11c GetPresets('100x') bulmaz", presetSvc.GetPresets("100x").Count == 0);
            Check("11d '%' tek başına başka preset getirmez (düz harf)", presetSvc.GetPresets("%").All(p => p.Name.Contains("%")));
            Check("11e '[' ile arama hata vermez", presetSvc.GetPresets("[a").Count == 0);

            // Oturumsuz çağrı
            CurrentSession.Clear();
            bool threw = false;
            try { effectSvc.GetEffects(); } catch (UnauthorizedAccessException) { threw = true; }
            Check("12 oturumsuz GetEffects → UnauthorizedAccessException", threw);
        }

        // ---------- 13. Paket dışa/içe aktarma (.pkt.json) ----------

        /// <summary>İki test kullanıcısının efekt/preset/paket/öğe satır sayıları: "yazım YOK" kontrolü için.</summary>
        private static string TableCounts()
        {
            string users = "(SELECT UserId FROM Users WHERE Email IN (@A, @B))";
            var parts = new List<string>();
            foreach (string q in new[]
            {
                "SELECT COUNT(*) FROM EffectDefinitions WHERE UserId IN " + users + ";",
                "SELECT COUNT(*) FROM EffectPresets WHERE UserId IN " + users + ";",
                "SELECT COUNT(*) FROM Packs WHERE UserId IN " + users + ";",
                "SELECT COUNT(*) FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId IN " + users + ");"
            })
                parts.Add(Convert.ToString(DbConnectionFactory.ExecuteScalar(q, new[] { new SqlParameter("@A", EmailA), new SqlParameter("@B", EmailB) })));
            return string.Join("/", parts);
        }

        /// <summary>Yerleştirme JSON'u, kimlik (sourcePackId) çıkarılmış hâliyle.</summary>
        private static JObject PlacementWithoutIds(PackService svc, int packId)
        {
            var r = svc.GetPackPlacementJson(packId);
            if (!r.Success) return new JObject { ["hata"] = r.Message };
            var o = JObject.Parse(r.Data);
            o.Remove("sourcePackId");
            return o;
        }

        private static List<string> IdLikeNames(JToken t)
        {
            var found = new List<string>();
            foreach (var p in t.SelectTokens("$..*").OfType<JToken>().Select(x => x.Parent).OfType<JProperty>())
                if (p.Name.EndsWith("Id", StringComparison.Ordinal) || p.Name.EndsWith("ID", StringComparison.Ordinal)) found.Add(p.Name);
            return found.Distinct().ToList();
        }

        private static string DocExample()
        {
            using (var s = typeof(Program).Assembly.GetManifestResourceStream("PAKET_BICIMI.md"))
            using (var r = new System.IO.StreamReader(s, Encoding.UTF8))
            {
                string md = r.ReadToEnd();
                int start = md.IndexOf("```json", StringComparison.Ordinal);
                int bodyStart = md.IndexOf('\n', start) + 1;
                int end = md.IndexOf("```", bodyStart, StringComparison.Ordinal);
                return md.Substring(bodyStart, end - bodyStart);
            }
        }

        private static void RunExchange(int a, int b)
        {
            Console.WriteLine("-- 13. Paket dışa/içe aktarma");
            var effectSvc = new EffectLibraryService();
            var presetSvc = new EffectPresetService();
            var packSvc = new PackService();
            var ex = new PackExchangeService();
            DateTime start = Convert.ToDateTime(DbConnectionFactory.ExecuteScalar("SELECT SYSDATETIME();"));
            var effects = new EffectDefinitionRepository();
            int shakeId = effects.GetByCode(null, "shake").EffectDefinitionId;
            int flashId = effects.GetByCode(null, "flash").EffectDefinitionId;

            // Hazırlık (A): yerleşik + 1 kullanıcı efektli preset içeren paket
            LoginAs(a, EmailA);
            var dalga = effectSvc.SaveUserEffect(null, DalgaSksl());
            var exShake = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = shakeId, Name = "Ex Shake", ParamValuesJson = "{\"params\":{\"amplitude\":30}}" });
            var exFlash = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = flashId, Name = "Ex Flaş", ParamValuesJson = "{\"params\":{\"color\":\"#ffe0a0\"}}" });
            var exDalga = presetSvc.SavePreset(new EffectPreset { EffectDefinitionId = dalga.Success ? dalga.Data.EffectDefinitionId : 0, Name = "Ex Dalga", ParamValuesJson = "{\"params\":{\"genlik\":0.3}}" });
            var exPack = packSvc.SavePack(new Pack { Name = "Ex Darbe", Description = "Dışa aktarma testi" }, new List<PackItem>
            {
                new PackItem { EffectPresetId = exShake.Data.EffectPresetId, OffsetMs = 0, Seed = 4242 },
                new PackItem { EffectPresetId = exFlash.Data.EffectPresetId, OffsetMs = 0, Intensity = 0.7 },
                new PackItem { EffectPresetId = exDalga.Data.EffectPresetId, OffsetMs = 100, Seed = 999 },
                new PackItem { EffectPresetId = exShake.Data.EffectPresetId, OffsetMs = 250, Intensity = 0.5, Mix = 0.8 }
            });
            Check("13a hazırlık: dalga efekti, 3 preset, 'Ex Darbe' (4 öğe)",
                dalga.Success && exShake.Success && exFlash.Success && exDalga.Success && exPack.Success,
                Msg(dalga) + " | " + Msg(exPack));
            int packA = exPack.Data.PackId;
            JObject placementA = PlacementWithoutIds(packSvc, packA);

            // Dışa aktarma
            var exported = ex.ExportPack(packA);
            Check("13b dışa aktarma başarılı", exported.Success, Msg(exported));
            JObject file = exported.Success ? JObject.Parse(exported.Data) : new JObject();
            var embedded = file["effects"] as JArray ?? new JArray();
            Check("13c kind vfxpack, schemaVersion 1, 4 öğe, yalnız user/dalga gömülü (yerleşikler gömülmez)",
                (string)file["kind"] == "vfxpack" && (int?)file["schemaVersion"] == 1 && (file["items"] as JArray)?.Count == 4
                && embedded.Count == 1 && (string)embedded[0]["code"] == "user/dalga" && ((string)embedded[0]["sksl"]).Contains("\"code\": \"dalga\""),
                exported.Success ? exported.Data.Substring(0, Math.Min(400, exported.Data.Length)) : "");
            var idNames = IdLikeNames(file);
            Check("13d dosyada kimlik (…Id) alanı yok", idNames.Count == 0, string.Join(",", idNames));
            Check("13e preset.durationMs = zarf toplamı (shake 40+0+300 = 340), seed korunmuş",
                (int?)file["items"]?[0]?["preset"]?["durationMs"] == 340 && (int?)file["items"]?[0]?["seed"] == 4242 && (int?)file["items"]?[2]?["seed"] == 999);

            LoginAs(b, EmailB);
            var steal = ex.ExportPack(packA);
            Check("13f B: A'nın paketini dışa aktaramaz", !steal.Success && steal.Message.Contains("bulunamadı ya da erişim"), steal.Message);

            // Aynı kullanıcıya geri içe aktarma: efekt ve presetler yeniden kullanılır, paket adı "(içe aktarıldı)"
            LoginAs(a, EmailA);
            string countsBefore = TableCounts();
            var back = ex.ImportPack(exported.Data);
            Check("13g A: geri içe aktarma başarılı, ad 'Ex Darbe (içe aktarıldı)'",
                back.Success && back.Data.PackName == "Ex Darbe (içe aktarıldı)", back.Message);
            Check("13h A: dalga yeniden kullanıldı, yeni efekt/preset yok",
                back.Success && back.Data.ReusedEffects.SequenceEqual(new[] { "user/dalga" }) && back.Data.AddedEffects.Count == 0
                && back.Data.AddedPresets.Count == 0 && back.Data.ReusedPresets.Count == 3, back.Message);
            JObject placementBack = back.Success ? PlacementWithoutIds(packSvc, back.Data.PackId) : new JObject();
            Check("13i A: iki paketin yerleştirme JSON'u Id'ler hariç aynı", JToken.DeepEquals(placementA, placementBack),
                placementA.ToString(Newtonsoft.Json.Formatting.None) + "\n         vs " + placementBack.ToString(Newtonsoft.Json.Formatting.None));
            var again = ex.ImportPack(exported.Data);
            Check("13j A: üçüncü kez → 'Ex Darbe (içe aktarıldı) (2)'", again.Success && again.Data.PackName == "Ex Darbe (içe aktarıldı) (2)", again.Message);
            Check("13k A: paket yeniden adlandırması raporda", again.Success && again.Data.Renames.Any(r => r.Kind == "paket" && r.From == "Ex Darbe" && r.To == "Ex Darbe (içe aktarıldı) (2)"));

            // Yazım sırasında istisna: transaction geri alınır (B'de efekt + preset + paket + öğe yazılırken 2. öğede hata)
            LoginAs(b, EmailB);
            countsBefore = TableCounts();
            int itemSteps = 0;
            var faulty = new PackExchangeService { BeforeWrite = step => { if (step == "item" && ++itemSteps == 2) throw new InvalidOperationException("enjekte edilmiş hata"); } };
            var injected = faulty.ImportPack(exported.Data);
            Check("13l yazımda istisna → başarısız, mesajda 'geri alındı'", !injected.Success && injected.Message.Contains("geri alındı"), injected.Message);
            Check("13m istisnadan sonra tablo sayıları değişmedi (" + countsBefore + ")", TableCounts() == countsBefore, TableCounts());
            Check("13n B'de yarım kalan dalga efekti yok", effects.GetByCode(b, "dalga") == null);

            // Başka kullanıcıya içe aktarma
            var toB = ex.ImportPack(exported.Data);
            Check("13o B: içe aktarma başarılı, ad 'Ex Darbe'", toB.Success && toB.Data.PackName == "Ex Darbe", toB.Message);
            var bDalga = effects.GetByCode(b, "dalga");
            Check("13p B: kullanıcı efekti 'dalga' B'de oluştu", bDalga != null && bDalga.UserId == b && toB.Success && toB.Data.AddedEffects.SequenceEqual(new[] { "user/dalga" }));
            JObject placementB = toB.Success ? PlacementWithoutIds(packSvc, toB.Data.PackId) : new JObject();
            Check("13q B: yerleştirme JSON'u A'nınkiyle Id'ler hariç aynı", JToken.DeepEquals(placementA, placementB),
                placementB.ToString(Newtonsoft.Json.Formatting.None));

            // Aynı code, farklı sksl → dalga_2 ve başvuru yeniden yazıldı
            var variant = JObject.Parse(exported.Data);
            variant["effects"][0]["sksl"] = ((string)variant["effects"][0]["sksl"]).Replace("* 20.0 *", "* 35.0 *");
            variant["pack"]["name"] = "Ex Darbe Güçlü";
            var v2 = ex.ImportPack(variant.ToString());
            var bDalga2 = effects.GetByCode(b, "dalga_2");
            Check("13r B: farklı sksl → 'user/dalga_2' eklendi, üst bilgideki code da dalga_2",
                v2.Success && v2.Data.AddedEffects.SequenceEqual(new[] { "user/dalga_2" }) && bDalga2 != null && bDalga2.SkslCode.Contains("\"code\": \"dalga_2\"")
                && v2.Data.Renames.Any(r => r.Kind == "efekt" && r.From == "user/dalga" && r.To == "user/dalga_2"), v2.Message);
            JObject placementV2 = v2.Success ? PlacementWithoutIds(packSvc, v2.Data.PackId) : new JObject();
            var v2Effects = (placementV2["items"] as JArray ?? new JArray()).Select(x => (string)x["effect"]).ToList();
            Check("13s B: yeni paketin dalga öğesi 'user/dalga_2'ye başvuruyor; preset 'Ex Dalga (2)'",
                v2Effects.SequenceEqual(new[] { "shake", "flash", "user/dalga_2", "shake" })
                && (string)placementV2["items"][2]["label"] == "Ex Dalga (2)"
                && v2.Data.Renames.Any(r => r.Kind == "preset" && r.From == "Ex Dalga" && r.To == "Ex Dalga (2)"),
                string.Join(",", v2Effects) + " | " + v2.Message);
            var v3 = ex.ImportPack(variant.ToString());
            Check("13t B: aynı varyant tekrar → dalga_2 yeniden kullanıldı (dalga_3 yok)",
                v3.Success && v3.Data.ReusedEffects.Contains("user/dalga_2") && effects.GetByCode(b, "dalga_3") == null, v3.Message);

            // Bozuk dosyalar: yazım YOK ve hata yolu doğru
            LoginAs(a, EmailA);
            var cases = new[]
            {
                new { Name = "yanlış kind", Path = "kind", Text = "'vfxpack'", Change = (Action<JObject>)(o => o["kind"] = "vfxpak") },
                new { Name = "schemaVersion 3", Path = "schemaVersion", Text = "desteklenmeyen", Change = (Action<JObject>)(o => o["schemaVersion"] = 3) },
                new { Name = "eksik pack.name", Path = "pack.name", Text = "eksik", Change = (Action<JObject>)(o => ((JObject)o["pack"]).Remove("name")) },
                new { Name = "eksik items[1].offsetMs", Path = "items[1].offsetMs", Text = "0..600000", Change = (Action<JObject>)(o => ((JObject)o["items"][1]).Remove("offsetMs")) },
                new { Name = "derlenmeyen sksl", Path = "effects[0].sksl", Text = "Satır", Change = (Action<JObject>)(o => o["effects"][0]["sksl"] = DalgaSksl("dalga", "    return image.eval(p + yokBoyleBirSey);\n")) },
                new { Name = "aralık dışı amplitude", Path = "items[0].preset.values.params.amplitude", Text = "0..80", Change = (Action<JObject>)(o => o["items"][0]["preset"]["values"]["params"]["amplitude"] = 500) },
                new { Name = "yazım hatalı parametre", Path = "items[0].preset.values.params.amplitud", Text = "'amplitude'", Change = (Action<JObject>)(o => ((JObject)o["items"][0]["preset"]["values"]["params"]).Add("amplitud", 10)) },
                new { Name = "aralık dışı intensity", Path = "items[3].intensity", Text = "0..4", Change = (Action<JObject>)(o => o["items"][3]["intensity"] = 9) },
                new { Name = "bilinmeyen efekt 'shak'", Path = "items[0].preset.effect", Text = "'shake'", Change = (Action<JObject>)(o => o["items"][0]["preset"]["effect"] = "shak") },
                new { Name = "gömülü olmayan user/yok_efekt", Path = "items[2].preset.effect", Text = "bulunamadı", Change = (Action<JObject>)(o => o["items"][2]["preset"]["effect"] = "user/yok_efekt") },
                new { Name = "2 MB'den büyük", Path = "", Text = "2 MB", Change = (Action<JObject>)(o => o["app"] = new string('x', PackExchangeService.MaxFileBytes)) }
            };
            countsBefore = TableCounts();
            foreach (var c in cases)
            {
                var o = JObject.Parse(exported.Data);
                c.Change(o);
                var r = ex.ImportPack(o.ToString());
                bool pathOk = r.Data != null && r.Data.Errors.Any(e => e.Path == c.Path && e.Message.Contains(c.Text));
                Check("13u bozuk dosya (" + c.Name + ") → reddedildi, hata yolu '" + c.Path + "', yazım yok",
                    !r.Success && pathOk && TableCounts() == countsBefore,
                    r.Message.Replace("\n", " ") + " | sayılar " + TableCounts() + " (önce " + countsBefore + ")");
            }
            var notJson = ex.ImportPack("{ \"schemaVersion\": 1, ");
            Check("13v bozuk JSON → satır bilgili hata", !notJson.Success && notJson.Message.Contains("satır"), notJson.Message);

            // Belgedeki örnek (docs\PAKET_BICIMI.md) gerçekten içe aktarılır
            var doc = ex.ImportPack(DocExample());
            Check("13w belgedeki örnek içe aktarıldı: 'Örnek Darbe', user/karartma eklendi, 3 preset (biri iki öğede)",
                doc.Success && doc.Data.PackName == "Örnek Darbe" && doc.Data.ItemCount == 4 && doc.Data.AddedEffects.SequenceEqual(new[] { "user/karartma" })
                && doc.Data.AddedPresets.Count == 3, doc.Message);
            if (doc.Success)
            {
                var docPlacement = PlacementWithoutIds(packSvc, doc.Data.PackId);
                Check("13x örnek paket: efektler shake, flash, user/karartma, shake; tohumlar dosyadaki gibi",
                    ((JArray)docPlacement["items"]).Select(x => (string)x["effect"]).SequenceEqual(new[] { "shake", "flash", "user/karartma", "shake" })
                    && ((JArray)docPlacement["items"]).Select(x => (int)x["seed"]).SequenceEqual(new[] { 48211, 1207, 9001, 77 }),
                    docPlacement.ToString(Newtonsoft.Json.Formatting.None));
            }

            // Hedef değerler: 10 öğeli paket dışa aktarma ≤ 200 ms, içe aktarma ≤ 1 sn (yalnız VFX_PERF_STRICT=1 iken kapı)
            var tenItems = new List<PackItem>();
            int[] presetIds = { exShake.Data.EffectPresetId, exFlash.Data.EffectPresetId, exDalga.Data.EffectPresetId };
            for (int i = 0; i < 10; i++) tenItems.Add(new PackItem { EffectPresetId = presetIds[i % 3], OffsetMs = i * 50, Seed = 100 + i });
            var ten = packSvc.SavePack(new Pack { Name = "Ex On Öğe" }, tenItems);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var tenJson = ex.ExportPack(ten.Data.PackId);
            long exportMs = sw.ElapsedMilliseconds;
            LoginAs(b, EmailB);
            var tenObj = JObject.Parse(tenJson.Data);
            tenObj["effects"][0]["sksl"] = ((string)tenObj["effects"][0]["sksl"]).Replace("* 20.0 *", "* 21.0 *");   // B'de derleme + yeni efekt yolu
            sw.Restart();
            var tenImport = ex.ImportPack(tenObj.ToString());
            long importMs = sw.ElapsedMilliseconds;
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Console.WriteLine("         10 öğe: dışa aktarma " + exportMs + " ms (hedef ≤ 200), içe aktarma " + importMs + " ms (hedef ≤ 1000)");
            Check("13y 10 öğeli paket dışa/içe aktarıldı" + (strict ? " ve hedef sürelerde" : " (süre kapısı yalnız VFX_PERF_STRICT=1)"),
                tenJson.Success && tenImport.Success && tenImport.Data.ItemCount == 10 && (!strict || (exportMs <= 200 && importMs <= 1000)),
                exportMs + " / " + importMs + " ms | " + tenImport.Message);

            // Audit
            foreach (var ev in new[] { new { U = a, E = "PACK_EXPORTED" }, new { U = a, E = "PACK_IMPORTED" }, new { U = b, E = "PACK_IMPORTED" } })
            {
                object n = DbConnectionFactory.ExecuteScalar(
                    "SELECT COUNT(*) FROM AuditLogs WHERE UserId = @U AND EventType = @E AND CreatedAt >= @S;",
                    new[] { new SqlParameter("@U", ev.U), new SqlParameter("@E", ev.E), new SqlParameter("@S", start) });
                Check("13z audit " + ev.E + (ev.U == a ? " (A)" : " (B)"), Convert.ToInt32(n) >= 1);
            }
            CurrentSession.Clear();
        }

        // ================================================================ G36-b: parola sıfırlama token yarışı, kendi rolünü düşürme

        private const string PwUserEmail = "password.sandbox.user@example.com";
        private const string PwAdminEmail = "password.sandbox.admin@example.com";

        private static void RunPasswordFixes()
        {
            Console.WriteLine("== G36-b: parola sıfırlama ve rol ==");
            DeletePwUsers();
            try
            {
                int userId = InsertPwUser(PwUserEmail, "User", true);    // sıfırlama aktif hesap ister
                int adminId = InsertPwUser(PwAdminEmail, "Admin", false); // pasif: giriş yapılamaz
                TestTokenRace(userId);
                TestOwnRole(adminId);
            }
            finally
            {
                CurrentSession.Clear();
                DeletePwUsers();   // token ve parola geçmişi ON DELETE CASCADE ile gider
                object left = DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM Users WHERE Email IN (@A, @B);",
                    new[] { new SqlParameter("@A", PwUserEmail), new SqlParameter("@B", PwAdminEmail) });
                Check("G36-b temizlik: test kullanıcıları silindi", Convert.ToInt32(left) == 0);
            }
        }

        private static void DeletePwUsers()
        {
            DbConnectionFactory.ExecuteNonQuery("DELETE FROM Users WHERE Email IN (@A, @B);",
                new[] { new SqlParameter("@A", PwUserEmail), new SqlParameter("@B", PwAdminEmail) });
        }

        private static int InsertPwUser(string email, string roleName, bool active)
        {
            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", roleName) });
            // Gerçek PBKDF2 özeti, kimsenin bilmediği rastgele parolayla (sıfırlama "eski parolayla aynı mı" kontrolü bunu doğrular)
            var hash = PasswordHasher.HashPassword("Rastgele!" + Guid.NewGuid().ToString("N"));
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'Parola', 'Sandbox', NULL, @Hash, @Salt, @Iter, @RoleId, @Active, 0, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", email),
                    new SqlParameter("@Hash", hash.Hash),
                    new SqlParameter("@Salt", hash.Salt),
                    new SqlParameter("@Iter", hash.Iterations),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId)),
                    new SqlParameter("@Active", active)
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", email) }));
        }

        private static string NewToken(int userId)
        {
            string raw = TokenGenerator.GenerateToken();
            new PasswordResetTokenRepository().CreateToken(userId, TokenGenerator.HashToken(raw), DateTime.Now.AddMinutes(15));
            return raw;
        }

        /// <summary>
        /// Aynı token'la iki iş parçacığı aynı anda sıfırlama yapar: tam olarak biri başarılı olmalı. Kaybeden, doğrulamayı
        /// birlikte geçtiyse "zaten kullanılmış" alır (işlem içi kilit); kazanan çok erken bitirdiyse token zaten geçersiz görünür.
        /// Yarış zamanlamaya bağlı olduğundan 3 tur denenir; "zaten kullanılmış" yolu en az bir turda görülmeli.
        /// </summary>
        private static void TestTokenRace(int userId)
        {
            bool allExactlyOne = true, sawAlreadyUsed = false;
            var details = new List<string>();
            string[] passwords = { "Yrs!0kQz#TmaWp", "Yrs!4kQz#TmbWp", "Yrs!8kQz#TmcWp" };   // politikaya uygun, her tur farklı (geçmiş kontrolü)
            for (int round = 0; round < 3; round++)
            {
                string raw = NewToken(userId);
                string password = passwords[round];
                var results = new Result[2];
                var barrier = new System.Threading.Barrier(2);
                var threads = new System.Threading.Thread[2];
                for (int t = 0; t < 2; t++)
                {
                    int slot = t;
                    threads[t] = new System.Threading.Thread(() =>
                    {
                        var svc = new PasswordResetService();
                        barrier.SignalAndWait();
                        try { results[slot] = svc.ResetPasswordWithToken(raw, password, password); }
                        catch (Exception ex) { results[slot] = Result.Fail("İSTİSNA: " + ex.Message); }
                    });
                    threads[t].Start();
                }
                foreach (var th in threads) th.Join();

                int ok = results.Count(r => r.Success);
                var loser = results.FirstOrDefault(r => !r.Success);
                if (ok != 1) allExactlyOne = false;
                if (loser != null && loser.Message == "Bu bağlantı zaten kullanılmış.") sawAlreadyUsed = true;
                details.Add("tur " + (round + 1) + ": başarılı " + ok + ", diğeri \"" + (loser == null ? "-" : loser.Message) + "\"");

                if (round == 0)
                {
                    // (b) Aynı token'ın sonradan ikinci kez kullanımı
                    var again = new PasswordResetService().ResetPasswordWithToken(raw, "Bsk!9vLq#Xr2Tz", "Bsk!9vLq#Xr2Tz");
                    Check("G36-b (b) kullanılmış token sıralı ikinci kullanımda reddedildi", !again.Success, again.Message);
                }
            }
            Console.WriteLine("         " + string.Join(" | ", details));
            Check("G36-b (a) aynı token'la eşzamanlı iki sıfırlama: her turda tam olarak biri başarılı", allExactlyOne, string.Join(" | ", details));
            Check("G36-b (a) kaybeden istek \"Bu bağlantı zaten kullanılmış.\" aldı (en az bir turda)", sawAlreadyUsed, string.Join(" | ", details));

            object open = DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM PasswordResetTokens WHERE UserId = @U AND UsedAt IS NULL;", new[] { new SqlParameter("@U", userId) });
            Check("G36-b açık (kullanılmamış) token kalmadı", Convert.ToInt32(open) == 0);
        }

        /// <summary>(c) Admin kendi rolünü düşüremez; Admin kimliği rol adından bulunur (sabit 1 varsayılmaz).</summary>
        private static void TestOwnRole(int adminId)
        {
            int adminRoleId = Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", "Admin") }));
            int userRoleId = Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", "User") }));
            CurrentSession.Start(adminId, PwAdminEmail, "Parola", "Sandbox", "Admin");
            var svc = new UserService();

            var toUser = svc.UpdateUserRole(adminId, userRoleId);
            Check("G36-b (c) kendi rolünü User'a (RoleId " + userRoleId + ") düşürme reddedildi", !toUser.Success && toUser.Message.Contains("Kendi yönetici"), toUser.Message);

            // Rol kimliğinden bağımsız: Admin'in kimliği dışındaki HER değer (1 değilse 1, 1 ise var olmayan 9999) reddedilir
            int other = adminRoleId == 1 ? 9999 : 1;
            var toOther = svc.UpdateUserRole(adminId, other);
            Check("G36-b (c) kendi rolünü RoleId " + other + " yapma reddedildi (Admin RoleId = " + adminRoleId + ", addan bulundu)", !toOther.Success && toOther.Message.Contains("Kendi yönetici"), toOther.Message);

            var keep = svc.UpdateUserRole(adminId, adminRoleId);
            object role = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Users WHERE UserId = @U;", new[] { new SqlParameter("@U", adminId) });
            Check("G36-b (c) kendi rolünü Admin bırakmak serbest, rol değişmedi", keep.Success && Convert.ToInt32(role) == adminRoleId, keep.Message);
            CurrentSession.Clear();
        }
    }
}
