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

        private static void Check(string name, bool ok, string detail = null)
        {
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
    }
}
