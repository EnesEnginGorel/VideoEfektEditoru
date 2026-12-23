using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;
using Newtonsoft.Json.Linq;

namespace LibrarySandbox
{
    /// <summary>G89: kombo içeriği (Packs.ContentJson): kaydet, üzerine yaz, ad değiştir, kopyala, sil, sahiplik, audit, dışa/içe aktarma, sütunsuz veritabanı.</summary>
    internal static class G89Tests
    {
        private const string Sksl = "/*{\n  \"schemaVersion\": 1,\n  \"code\": \"g89karart\",\n  \"name\": \"G89 Karart\",\n  \"category\": \"Renk\",\n  \"description\": \"Karartır.\",\n  \"blend\": \"normal\",\n"
            + "  \"envelope\": { \"attackMs\": 30, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }\n}*/\nuniform shader image;\nuniform float uEnv;\nuniform float uIntensity;\n"
            + "uniform float amount;  // @label \"Miktar\" @min 0 @max 1 @default 0.6\n\nhalf4 main(float2 p) {\n    half4 c = image.eval(p);\n    return half4(c.rgb * (1.0 - amount * uEnv * uIntensity), c.a);\n}\n";

        private static string Content(string effect = "shake", string prms = "\"amplitude\":{\"keys\":[{\"tMs\":0,\"v\":10},{\"tMs\":200,\"v\":60}]}")
        {
            return "{\"schemaVersion\":1,\"durationMs\":700,\"lanes\":[{\"kind\":\"effects\"},{\"kind\":\"text\"},{\"kind\":\"audio\"}],\"items\":["
                + "{\"type\":\"effect\",\"lane\":0,\"effect\":\"" + effect + "\",\"startMs\":0,\"seed\":5,\"intensity\":1,\"mix\":1,\"params\":{" + prms + "},\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"exp\"}},"
                + "{\"type\":\"text\",\"lane\":1,\"text\":\"İŞTE ığüşöç\",\"startMs\":100,\"durationMs\":600,\"transform\":{\"x\":0.5,\"y\":0.5},\"style\":{}},"
                + "{\"type\":\"sfx\",\"lane\":2,\"startMs\":50,\"inMs\":0,\"outMs\":400,\"synth\":{\"kind\":\"impact\",\"params\":{\"durationMs\":400},\"seed\":9}}]}";
        }

        private static JObject Body(string json) { JObject o = JObject.Parse(json); o.Remove("sourcePackId"); o.Remove("label"); return o; }

        public static void Run(int a, int b, string emailA, string emailB, CheckFn check)
        {
            Console.WriteLine("-- G89. Zaman çizgisinden kombo");
            var packs = new PackService();
            var exchange = new PackExchangeService();
            CurrentSession.Start(a, emailA, "Library", "Sandbox", "User");
            FieldInfo probe = typeof(PackRepository).GetField("_contentColumnProbe", BindingFlags.NonPublic | BindingFlags.Static);
            FieldInfo seen = typeof(PackRepository).GetField("_contentColumnSeen", BindingFlags.NonPublic | BindingFlags.Static);
            object realProbe = probe.GetValue(null);
            try
            {
                // 1) Sütun yokmuş gibi (script koşulmadan): liste ve eski kombo çalışır, kaydetme anlaşılır ileti verir
                probe.SetValue(null, (Func<bool>)(() => false));
                seen.SetValue(null, false);
                int shake = new EffectDefinitionRepository().GetByCode(null, "shake").EffectDefinitionId;
                var preset = new EffectPresetService().SavePreset(new EffectPreset { EffectDefinitionId = shake, Name = "G89 Shake", ParamValuesJson = "{\"params\":{\"amplitude\":30}}" });
                var old = packs.SavePack(new Pack { Name = "G89 Eski" }, new List<PackItem> { new PackItem { EffectPresetId = preset.Data.EffectPresetId, OffsetMs = 120, Seed = 7 } });
                check("G89 sütunsuz veritabanı: liste okunur, eski kombo kaydedilir ve yerleştirme JSON'u (items) aynen gelir", old.Success && packs.GetPacks().Any(p => p.Name == "G89 Eski" && p.ItemCount == 1)
                    && JObject.Parse(packs.GetPackPlacementJson(old.Data.PackId).Data)["items"] != null, old.Message);
                var noColumn = packs.SaveCombo("G89 Yeni", Content());
                check("G89 sütunsuz veritabanı: yeni kombo kaydı çökmez, \"veritabanı güncellenmeli\" der", !packs.CanSaveCombos && !noColumn.Success && noColumn.Message.Contains("veritabanı güncellenmeli") && packs.FindByName("G89 Yeni") == null, noColumn.Message);
                probe.SetValue(null, realProbe);
                seen.SetValue(null, false);
                if (!packs.CanSaveCombos) { check("G89 Packs.ContentJson sütunu var (Database\\UpdateCombos_G89.sql koşulmuş)", false); return; }

                // 2) Kaydet / üzerine yaz
                var saved = packs.SaveCombo("  G89 Sert darbe  ", Content());
                check("G89 kaydet: ad kırpılır, 3 öğe, içerik Türkçe harflerle aynen döner", saved.Success && saved.Data.Name == "G89 Sert darbe" && saved.Data.ItemCount == 3
                    && JToken.DeepEquals(JObject.Parse(saved.Data.ContentJson), JObject.Parse(Content())), saved.Message);
                int id = saved.Data.PackId;
                JObject place = JObject.Parse(packs.GetPackPlacementJson(id).Data);
                check("G89 yerleştirme: content + label + sourcePackId, items yok", place["content"] != null && place["items"] == null && (string)place["label"] == "G89 Sert darbe" && (int)place["sourcePackId"] == id);
                var clash = packs.SaveCombo("g89 sert DARBE", Content());
                check("G89 dolu ad: üzerine yazma istenmeden reddedilir", !clash.Success && clash.Message.Contains("zaten var"), clash.Message);
                var over = packs.SaveCombo("G89 Sert darbe", Content("flash", "\"strength\":0.5"), true);
                check("G89 üzerine yaz: aynı kimlik, yeni içerik", over.Success && over.Data.PackId == id && over.Data.ContentJson.Contains("flash"), over.Message);
                var overOld = packs.SaveCombo("G89 Eski", Content(), true);
                check("G89 eski tür kombonun üzerine (onayla) yazılır: içerik tek kaynaktan, eski öğe satırı kalmaz", overOld.Success && overOld.Data.PackId == old.Data.PackId && overOld.Data.Items.Count == 0 && overOld.Data.ContentJson != null, overOld.Message);
                var editNew = packs.SavePack(new Pack { PackId = id, Name = "x" }, new List<PackItem> { new PackItem { EffectPresetId = preset.Data.EffectPresetId } });
                check("G89 yeni tür kombo eski preset listesiyle düzenlenemez (içerik korunur)", !editNew.Success && packs.GetPack(id).Data.ContentJson != null, editNew.Message);
                foreach (string bad in new[] { "", "{", "[]", "{\"schemaVersion\":2}", Content().Replace("\"lane\":2", "\"lane\":9"), Content().Replace("\"startMs\":100", "\"startMs\":-1"), "{\"schemaVersion\":1,\"lanes\":[{\"kind\":\"effects\"}],\"items\":[]}" })
                {
                    var r = packs.SaveCombo("G89 Bozuk", bad);
                    if (r.Success || packs.FindByName("G89 Bozuk") != null) check("bilerek-boz: G89 bozuk içerik reddedilir: " + bad, false, r.Message);
                }
                check("bilerek-boz: G89 bozuk içeriğin 7 biçimi de reddedildi, hiçbiri yazılmadı", packs.FindByName("G89 Bozuk") == null);

                // 3) Ad değiştir / kopyala / sahiplik / audit
                check("G89 ad değiştir + dolu ada değiştirme reddi", packs.RenamePack(id, "G89 Darbe").Success && !packs.RenamePack(id, "G89 Eski").Success && packs.GetPack(id).Data.Name == "G89 Darbe");
                Func<string, int, string> name = (n, i) => n + (i == 1 ? " (kopya)" : " (kopya " + i + ")");
                var c1 = packs.CopyPack(id, name);
                var c2 = packs.CopyPack(id, name);
                check("G89 kopyala: iki kopya, içerik aynı", c1.Success && c2.Success && c2.Data.Name == "G89 Darbe (kopya 2)" && c1.Data.ContentJson == packs.GetPack(id).Data.ContentJson, c1.Message + " " + c2.Message);
                CurrentSession.Start(b, emailB, "Library", "Sandbox", "User");
                check("G89 başka kullanıcı: okuyamaz, adlandıramaz, kopyalayamaz, silemez, dışa aktaramaz", !packs.GetPack(id).Success && !packs.GetPackPlacementJson(id).Success && !packs.RenamePack(id, "x").Success
                    && !packs.CopyPack(id, name).Success && !packs.DeletePack(id).Success && !exchange.ExportPack(id).Success && packs.FindByName("G89 Darbe") == null);
                CurrentSession.Start(a, emailA, "Library", "Sandbox", "User");
                int audits = Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM AuditLogs WHERE UserId = @U AND Description LIKE N'%zaman çizgisinden%';", new[] { new System.Data.SqlClient.SqlParameter("@U", a) }));
                check("G89 audit: kaydet, üzerine yaz ve kopya kayıtlı", audits >= 5, "sayı " + audits);

                // 4) Dışa/içe aktarma: kullanıcı efekti gömülür, çakışmada başvuru yeniden yazılır
                var lib = new EffectLibraryService();
                var mine = lib.SaveUserEffect(null, Sksl);
                var withUser = packs.SaveCombo("G89 Efektli", Content("user/g89karart", "\"amount\":{\"keys\":[{\"tMs\":0,\"v\":0.1},{\"tMs\":200,\"v\":0.9}]}"));
                var file = exchange.ExportPack(withUser.Data.PackId);
                JObject json = JObject.Parse(file.Data);
                check("G89 dışa aktar: schemaVersion 2, content, gömülü efekt, items yok", mine.Success && file.Success && (int)json["schemaVersion"] == 2 && json["items"] == null && ((JArray)json["effects"]).Count == 1
                    && JToken.DeepEquals(json["content"], JObject.Parse(withUser.Data.ContentJson)), file.Message);
                CurrentSession.Start(b, emailB, "Library", "Sandbox", "User");
                lib.SaveUserEffect(null, Sksl.Replace("Karartır.", "Başka."));   // B'de aynı kodlu FARKLI efekt var
                var imported = exchange.ImportPack(file.Data);
                string text = imported.Success ? packs.GetPack(imported.Data.PackId).Data.ContentJson : "";
                check("G89 içe aktar (başka kullanıcı): 3 öğe, efekt g89karart_2 oldu ve içerik ona başvuruyor", imported.Success && imported.Data.ItemCount == 3 && text.Contains("user/g89karart_2")
                    && JToken.DeepEquals(Body("{\"c\":" + text.Replace("g89karart_2", "g89karart") + "}"), Body("{\"c\":" + withUser.Data.ContentJson + "}")), imported.Message);
                Action<string, string, Action<JObject>> broken = (label, path, change) =>
                {
                    JObject o = JObject.Parse(file.Data);
                    change(o);
                    var r = exchange.ImportPack(o.ToString());
                    check("bilerek-boz: G89 içe aktarma, " + label + " → " + path, !r.Success && r.Data.Errors.Any(e => e.Path == path), r.Message);
                };
                broken("aralık dışı keyframe", "content.items[0].params.amount.keys[1].v", o => o["content"]["items"][0]["params"]["amount"]["keys"][1]["v"] = 5);
                broken("bilinmeyen efekt", "content.items[0].effect", o => o["content"]["items"][0]["effect"] = "shak");
                broken("hem items hem content", "items", o => o["items"] = new JArray());
                broken("schemaVersion 1 + content", "schemaVersion", o => o["schemaVersion"] = 1);
                exchange.BeforeWrite = step => { if (step == "content") throw new InvalidOperationException("deneme"); };
                int before = packs.GetPacks().Count;
                bool failed = !exchange.ImportPack(file.Data).Success;
                exchange.BeforeWrite = null;
                check("G89 içerik yazılırken hata: her şey geri alınır (yarım kombo yok)", failed && packs.GetPacks().Count == before);
                check("G89 sil", packs.DeletePack(imported.Data.PackId).Success && !packs.GetPack(imported.Data.PackId).Success);
            }
            finally
            {
                probe.SetValue(null, realProbe);
                seen.SetValue(null, false);
                CurrentSession.Clear();
            }
        }
    }
}
