using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MyProject.DAL;
using MyProject.Effects;
using MyProject.Entities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.BLL
{
    /// <summary>Doğrulamada bulunan tek bir sorun: JSON alan yolu + Türkçe açıklama (makinece okunur).</summary>
    public class PackImportIssue
    {
        /// <summary>Alan yolu, ör. "items[2].preset.values.params.amplitude"; dosyanın tamamı için boş.</summary>
        public string Path { get; set; }
        public string Message { get; set; }

        public override string ToString()
        {
            return string.IsNullOrEmpty(Path) ? Message : Path + ": " + Message;
        }
    }

    /// <summary>İçe aktarmada çakışma yüzünden değişen bir ad.</summary>
    public class PackImportRename
    {
        /// <summary>"efekt", "preset" ya da "paket".</summary>
        public string Kind { get; set; }
        public string From { get; set; }
        public string To { get; set; }

        public override string ToString()
        {
            return Kind + " '" + From + "' → '" + To + "'";
        }
    }

    /// <summary>İçe aktarmanın sonucu. Başarısızsa yalnız Errors dolu ve veritabanında hiçbir şey değişmemiştir.</summary>
    public class PackImportReport
    {
        public int PackId { get; set; }
        public string PackName { get; set; }
        public int ItemCount { get; set; }
        /// <summary>Yeni oluşturulan kullanıcı efektleri ("user/kod").</summary>
        public List<string> AddedEffects { get; } = new List<string>();
        /// <summary>Kullanıcıda birebir aynısı olduğu için yeniden kullanılan efektler.</summary>
        public List<string> ReusedEffects { get; } = new List<string>();
        public List<string> AddedPresets { get; } = new List<string>();
        public List<string> ReusedPresets { get; } = new List<string>();
        public List<PackImportRename> Renames { get; } = new List<PackImportRename>();
        public List<string> Warnings { get; } = new List<string>();
        public List<PackImportIssue> Errors { get; } = new List<PackImportIssue>();

        /// <summary>Kullanıcıya gösterilecek kısa özet (birden çok satır).</summary>
        public string Summary()
        {
            var sb = new StringBuilder();
            sb.Append("'").Append(PackName).Append("' paketi içe aktarıldı (").Append(ItemCount).Append(" öğe).");
            if (AddedEffects.Count > 0) sb.Append("\nYeni efekt: ").Append(string.Join(", ", AddedEffects));
            if (ReusedEffects.Count > 0) sb.Append("\nZaten vardı, kullanıldı: ").Append(string.Join(", ", ReusedEffects));
            if (AddedPresets.Count > 0) sb.Append("\nYeni preset: ").Append(string.Join(", ", AddedPresets));
            if (ReusedPresets.Count > 0) sb.Append("\nAynısı vardı, kullanılan preset: ").Append(string.Join(", ", ReusedPresets));
            if (Renames.Count > 0) sb.Append("\nYeniden adlandırılan: ").Append(string.Join("; ", Renames.Select(r => r.ToString())));
            if (Warnings.Count > 0) sb.Append("\nUyarılar:\n").Append(LibraryHelper.Bullets(Warnings));
            return sb.ToString();
        }
    }

    /// <summary>
    /// Paket dışa/içe aktarma (.pkt.json). Biçimin tek tanımı: docs\PAKET_BICIMI.md.
    /// Dosya kendi kendine yeter: presetler ve kullanıcı efektlerinin .sksl kodu içine gömülür; veritabanı kimlikleri (Id) dosyaya girmez,
    /// efektlere code ile başvurulur. İçe aktarma önce HER ŞEYİ doğrular, sonra tek transaction'da yazar: yarım içe aktarma olmaz.
    /// </summary>
    public class PackExchangeService
    {
        public const string FileKind = "vfxpack";
        public const string FileExtension = ".pkt.json";
        public const string AppName = "Video Efekt Editörü";
        /// <summary>1 = preset listesi ("items"); 2 = zaman çizgisinden kaydedilen kombo ("content", G89). Eski dosyalar aynen okunur.</summary>
        public const int SupportedSchemaVersion = 2;
        private const int ItemsSchemaVersion = 1, ContentSchemaVersion = 2;
        public const int MaxFileBytes = 2 * 1024 * 1024;
        public const int MaxItems = 200;

        private const int MaxOffsetMs = 600000;
        private const int MaxSeed = 16777215;
        private const int MaxShownErrors = 30;
        private const string UserPrefix = "user/";

        private static readonly Regex CodeRegex = new Regex(@"^[a-z][a-z0-9_]*$", RegexOptions.Compiled);
        private static readonly Regex HexColor = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        // Efekt dosyasının /*{ ... }*/ üst bilgisi (EffectDescriptor ile aynı kural)
        private static readonly Regex HeaderRegex = new Regex(@"\A\s*/\*\s*(\{.*?\})\s*\*/", RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly string[] RootFields = { "schemaVersion", "kind", "exportedAtUtc", "app", "pack", "items", "content", "effects" };
        private static readonly string[] PackFields = { "name", "description" };
        private static readonly string[] ItemFields = { "offsetMs", "sortOrder", "intensity", "mix", "seed", "preset" };
        private static readonly string[] PresetFields = { "name", "effect", "durationMs", "values" };
        private static readonly string[] EffectFields = { "code", "name", "sksl" };

        private readonly PackRepository _packs = new PackRepository();
        private readonly EffectPresetRepository _presets = new EffectPresetRepository();
        private readonly EffectDefinitionRepository _effects = new EffectDefinitionRepository();
        private readonly AuditService _audit = new AuditService();

        /// <summary>
        /// Yalnız test için: transaction içinde her yazımdan hemen önce adımın adıyla çağrılır ("effect", "preset", "pack", "item").
        /// İstisna fırlatırsa transaction geri alınır (yazım sırasında hata senaryosu).
        /// </summary>
        public Action<string> BeforeWrite { get; set; }

        /// <summary>Paket adından dosya adı: Windows'ta geçersiz karakterler '_' olur, sonuna .pkt.json eklenir.</summary>
        public static string SuggestedFileName(string packName)
        {
            string name = string.IsNullOrWhiteSpace(packName) ? "paket" : packName.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name + FileExtension;
        }

        // ================= Dışa aktarma =================

        /// <summary>Kendi paketini .pkt.json metnine çevirir (girintili JSON). Başkasının paketi "bulunamadı" döner.</summary>
        public DataResult<string> ExportPack(int packId)
        {
            int userId = LibraryHelper.RequireUserId();
            var pack = _packs.GetById(packId);
            if (pack == null || pack.UserId != userId) return DataResult<string>.Fail(LibraryHelper.NotFound);

            if (pack.ContentJson != null) return ExportContent(pack, userId);

            var presetCache = new Dictionary<int, EffectPreset>();
            var effectCache = new Dictionary<int, EffectDefinition>();
            var embedded = new List<EffectDefinition>();
            var items = new JArray();

            foreach (var item in _packs.GetItems(packId))
            {
                EffectPreset preset;
                if (!presetCache.TryGetValue(item.EffectPresetId, out preset))
                {
                    preset = _presets.GetById(item.EffectPresetId);
                    presetCache[item.EffectPresetId] = preset;
                }
                if (preset == null || preset.UserId != userId)
                    return DataResult<string>.Fail("Paketin '" + item.PresetName + "' presetine ulaşılamadı.");

                EffectDefinition effect;
                if (!effectCache.TryGetValue(preset.EffectDefinitionId, out effect))
                {
                    effect = _effects.GetById(preset.EffectDefinitionId);
                    effectCache[preset.EffectDefinitionId] = effect;
                    // Kullanıcı efekti dosyaya gömülür; yerleşik efekt yalnız code ile anılır (her kurulumda zaten var)
                    if (effect != null && !effect.IsBuiltIn) embedded.Add(effect);
                }
                if (effect == null || !(effect.IsBuiltIn || effect.UserId == userId))
                    return DataResult<string>.Fail("'" + preset.Name + "' presetinin efekti bulunamadı.");

                JObject values;
                try { values = JObject.Parse(preset.ParamValuesJson); }
                catch (JsonException ex) { return DataResult<string>.Fail("'" + preset.Name + "' presetinin değerleri okunamadı: " + ex.Message); }

                items.Add(new JObject
                {
                    ["offsetMs"] = item.OffsetMs,
                    ["sortOrder"] = item.SortOrder,
                    ["intensity"] = item.Intensity,
                    ["mix"] = item.Mix,
                    ["seed"] = item.Seed,
                    ["preset"] = new JObject
                    {
                        ["name"] = preset.Name,
                        ["effect"] = effect.IsBuiltIn ? effect.Code : UserPrefix + effect.Code,
                        ["durationMs"] = EnvelopeTotalMs(values),
                        ["values"] = values
                    }
                });
            }

            var effects = new JArray();
            foreach (var e in embedded)
                effects.Add(new JObject { ["code"] = UserPrefix + e.Code, ["name"] = e.Name, ["sksl"] = e.SkslCode });

            var root = new JObject
            {
                ["schemaVersion"] = ItemsSchemaVersion,   // eski uygulamalar da okusun: preset listesi biçimi hiç değişmedi
                ["kind"] = FileKind,
                ["exportedAtUtc"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["app"] = AppName,
                ["pack"] = new JObject { ["name"] = pack.Name, ["description"] = pack.Description ?? string.Empty },
                ["items"] = items,
                ["effects"] = effects
            };

            _audit.Log(userId, "PACK_EXPORTED", LibraryHelper.Cut("Paket dışa aktarıldı: " + pack.Name + " (ID: " + packId + ", " + items.Count + " öğe, " + embedded.Count + " gömülü efekt)"));
            return DataResult<string>.Ok(root.ToString(Formatting.Indented), "'" + pack.Name + "' paketi dışa aktarıldı.");
        }

        /// <summary>G89: zaman çizgisinden kaydedilen kombo: içerik olduğu gibi, kullandığı kullanıcı efektlerinin kodu gömülü.</summary>
        private DataResult<string> ExportContent(Pack pack, int userId)
        {
            string error;
            JObject content = ComboContentRules.Read(pack.ContentJson, out error);
            if (content == null) return DataResult<string>.Fail("'" + pack.Name + "' paketi okunamadı. " + error);
            var effects = new JArray();
            foreach (string code in ComboContentRules.EffectItems(content).Select(i => (string)i["effect"]).Where(c => c.StartsWith(UserPrefix, StringComparison.Ordinal)).Distinct())
            {
                EffectDefinition e = _effects.GetByCode(userId, code.Substring(UserPrefix.Length));
                if (e == null) return DataResult<string>.Fail("Paket dışa aktarılamadı: kullandığı '" + code + "' efekti silinmiş.");
                effects.Add(new JObject { ["code"] = code, ["name"] = e.Name, ["sksl"] = e.SkslCode });
            }
            var root = new JObject
            {
                ["schemaVersion"] = ContentSchemaVersion,
                ["kind"] = FileKind,
                ["exportedAtUtc"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["app"] = AppName,
                ["pack"] = new JObject { ["name"] = pack.Name, ["description"] = pack.Description ?? string.Empty },
                ["content"] = content,
                ["effects"] = effects
            };
            _audit.Log(userId, "PACK_EXPORTED", LibraryHelper.Cut("Paket dışa aktarıldı: " + pack.Name + " (ID: " + pack.PackId + ", " + ((JArray)content["items"]).Count + " öğe, " + effects.Count + " gömülü efekt)"));
            return DataResult<string>.Ok(root.ToString(Formatting.Indented), "'" + pack.Name + "' paketi dışa aktarıldı.");
        }

        /// <summary>ExportPack + dosyaya yazma (BOM'suz UTF-8).</summary>
        public Result ExportPackToFile(int packId, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return Result.Fail("Dosya yolu boş.");
            var r = ExportPack(packId);
            if (!r.Success) return Result.Fail(r.Message);
            try
            {
                File.WriteAllText(path, r.Data, new UTF8Encoding(false));
                return Result.Ok("Paket dışa aktarıldı: " + path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                return Result.Fail("Dosya yazılamadı (" + path + "): " + ex.Message);
            }
        }

        // ================= İçe aktarma =================

        /// <summary>Dosyayı okur (önce boyut sınırı) ve ImportPack'e verir.</summary>
        public DataResult<PackImportReport> ImportPackFromFile(string path)
        {
            LibraryHelper.RequireUserId();
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return DataResult<PackImportReport>.Fail("Dosya bulunamadı: " + path);
                if (info.Length > MaxFileBytes)
                    return DataResult<PackImportReport>.Fail("Dosya çok büyük: " + SizeText(info.Length) + "; paket dosyası en çok 2 MB olabilir.");
                return ImportPack(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                return DataResult<PackImportReport>.Fail("Dosya okunamadı (" + path + "): " + ex.Message);
            }
        }

        /// <summary>
        /// .pkt.json metnini oturumdaki kullanıcıya yeni paket olarak ekler. Önce tamamı doğrulanır (efektler derlenir);
        /// tek hata bile varsa hiçbir şey yazılmaz ve Data.Errors alan yollarıyla dolar. Yazım tek transaction'dır.
        /// Çakışmalar: aynı code + aynı sksl → mevcut efekt; aynı code farklı sksl → "kod_2" (başvurular yeniden yazılır);
        /// aynı adlı preset birebir aynıysa yeniden kullanılır, değilse "Ad (2)"; paket adı varsa "Ad (içe aktarıldı)".
        /// </summary>
        public DataResult<PackImportReport> ImportPack(string json)
        {
            int userId = LibraryHelper.RequireUserId();
            var report = new PackImportReport();

            ImportPlan plan;
            try
            {
                plan = Validate(json, userId, report);
            }
            catch (Exception ex)
            {
                // Doğrulama sırasında veritabanı okunamadı vb.: yazım hiç başlamadı
                report.Errors.Add(new PackImportIssue { Path = "", Message = "Doğrulama tamamlanamadı: " + ex.Message });
                plan = null;
            }
            if (plan == null || report.Errors.Count > 0) return Failed(report);

            try
            {
                Write(plan, userId, report);
            }
            catch (Exception ex)
            {
                var failed = new PackImportReport();
                failed.Errors.Add(new PackImportIssue { Path = "", Message = "Yazım sırasında hata, işlem geri alındı: " + ex.Message });
                return new DataResult<PackImportReport>(false, failed,
                    "Paket içe aktarılırken veritabanı hatası oluştu; işlem geri alındı, hiçbir şey değişmedi: " + ex.Message);
            }
            return DataResult<PackImportReport>.Ok(report, report.Summary());
        }

        private static DataResult<PackImportReport> Failed(PackImportReport report)
        {
            var lines = report.Errors.Take(MaxShownErrors).Select(e => e.ToString()).ToList();
            if (report.Errors.Count > MaxShownErrors) lines.Add("… ve " + (report.Errors.Count - MaxShownErrors) + " hata daha.");
            return new DataResult<PackImportReport>(false, report,
                "Paket içe aktarılamadı, hiçbir şey yazılmadı (" + report.Errors.Count + " hata):\n" + LibraryHelper.Bullets(lines));
        }

        // ---------- Plan (doğrulanmış, yazılmaya hazır içerik) ----------

        private sealed class EffectPlan
        {
            public string Path;               // effects[i]
            public string FileCode;           // dosyadaki kod ("user/" olmadan)
            public string FinalCode;          // yazılacak kod (çakışmada kod_2)
            public EffectDescriptor Descriptor; // FinalCode'a göre üst bilgisi yeniden yazılmış
            public int Id;                    // mevcut efekt yeniden kullanılıyorsa ya da yazıldıktan sonra
            public bool IsNew;
        }

        /// <summary>Bir öğenin başvurduğu efekt: yerleşik, kullanıcının mevcut efekti ya da dosyada gömülü olan.</summary>
        private sealed class EffectTarget
        {
            public string FinalRef;           // "shake" ya da "user/dalga_2"
            public EffectDescriptor Descriptor;
            public int ExistingId;            // 0 = bu içe aktarmada yazılacak (Plan.Id yazımdan sonra dolar)
            public EffectPlan Plan;
            public int EffectId { get { return Plan != null ? Plan.Id : ExistingId; } }
        }

        private sealed class PresetPlan
        {
            public string Path;
            public string OriginalName;
            public string Name;
            public EffectTarget Effect;
            public string ValuesJson;         // normalleştirilmiş (PresetValues.ToJson)
            public string Key;                // dosya içinde aynı presetleri birleştirmek için
            public int Id;
            public bool IsNew;
        }

        private sealed class ItemPlan
        {
            public int Index;
            public PresetPlan Preset;
            public int OffsetMs;
            public int SortOrder;
            public double Intensity;
            public double Mix;
            public int Seed;
        }

        private sealed class ImportPlan
        {
            public string PackName;
            public string OriginalPackName;
            public string Description;
            public JObject Content;           // G89: doluysa Items/Presets boştur
            public List<EffectPlan> Effects = new List<EffectPlan>();
            public List<PresetPlan> Presets = new List<PresetPlan>();
            public List<ItemPlan> Items = new List<ItemPlan>();
        }

        // ---------- Doğrulama ----------

        private ImportPlan Validate(string json, int userId, PackImportReport report)
        {
            var errors = report.Errors;
            Action<string, string> err = (path, msg) => errors.Add(new PackImportIssue { Path = path, Message = msg });

            if (string.IsNullOrWhiteSpace(json)) { err("", "Dosya boş. Paket dosyası { \"schemaVersion\": 1, \"kind\": \"vfxpack\", ... } biçiminde bir JSON nesnesidir (docs\\PAKET_BICIMI.md)."); return null; }
            int bytes = Encoding.UTF8.GetByteCount(json);
            if (bytes > MaxFileBytes) { err("", "Dosya çok büyük: " + SizeText(bytes) + "; paket dosyası en çok 2 MB olabilir."); return null; }

            JObject root;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json.TrimStart('﻿'))) { DateParseHandling = DateParseHandling.None })
                {
                    root = JToken.ReadFrom(reader) as JObject;
                }
            }
            catch (JsonReaderException ex)
            {
                err("", "JSON geçersiz (satır " + ex.LineNumber + ", sütun " + ex.LinePosition + "): " + ex.Message);
                return null;
            }
            if (root == null) { err("", "Paket dosyası bir JSON nesnesi olmalı: { \"schemaVersion\": 1, \"kind\": \"vfxpack\", ... }."); return null; }

            // 1. Kimlik: yanlış türde dosyada başka alanlara bakmak gürültü üretir
            JToken sv = root["schemaVersion"];
            if (sv == null) err("schemaVersion", "eksik; 1 ya da 2 olmalı.");
            else if (sv.Type != JTokenType.Integer) err("schemaVersion", "tamsayı olmalı (1 ya da 2), bulunan: " + Show(sv) + ".");
            else if (sv.Value<long>() > SupportedSchemaVersion) err("schemaVersion", sv.Value<long>() + " desteklenmeyen sürüm; bu uygulama en çok " + SupportedSchemaVersion + " okur.");
            else if (sv.Value<long>() < 1) err("schemaVersion", "en az 1 olmalı.");

            JToken kind = root["kind"];
            if (kind == null) err("kind", "eksik; \"" + FileKind + "\" olmalı.");
            else if (kind.Type != JTokenType.String || kind.Value<string>() != FileKind)
                err("kind", Show(kind) + " geçersiz; \"" + FileKind + "\" olmalı." + DidYouMean(kind.Type == JTokenType.String ? kind.Value<string>() : null, new[] { FileKind }));
            if (errors.Count > 0) return null;

            WarnUnknown(root, "", RootFields, report);

            var plan = new ImportPlan();

            // 2. Paket bilgisi
            var packObj = root["pack"] as JObject;
            if (packObj == null) err("pack", root["pack"] == null ? "eksik; { \"name\": \"...\", \"description\": \"...\" } olmalı." : "nesne olmalı: { \"name\": \"...\", \"description\": \"...\" }.");
            else
            {
                WarnUnknown(packObj, "pack", PackFields, report);
                plan.OriginalPackName = RequiredText(packObj, "name", "pack.name", 100, errors);
                plan.Description = OptionalText(packObj, "description", "pack.description", 500, errors);
                if (plan.Description != null && plan.Description.Trim().Length == 0) plan.Description = null;
            }

            // 3. Gömülü efektler (her biri ayrıştırılır VE derlenir)
            var embedded = new Dictionary<string, EffectPlan>(StringComparer.Ordinal);
            JToken effectsTok = root["effects"];
            if (effectsTok != null && effectsTok.Type != JTokenType.Null)
            {
                var arr = effectsTok as JArray;
                if (arr == null) err("effects", "dizi olmalı: [ { \"code\": \"user/kod\", \"name\": \"...\", \"sksl\": \"...\" } ].");
                else for (int i = 0; i < arr.Count; i++) ValidateEffect(arr[i], "effects[" + i + "]", embedded, plan, errors, report);
            }

            // Çakışma çözümü yalnız geçerli efektler için (kullanıcının mevcut efektleriyle karşılaştırılır)
            var reservedCodes = new HashSet<string>(embedded.Keys, StringComparer.Ordinal);
            foreach (var ep in plan.Effects) ResolveEffectCode(ep, userId, reservedCodes, report);

            // 4. Öğeler
            var builtIns = _effects.GetBuiltIns().ToDictionary(e => e.Code, StringComparer.Ordinal);
            var userEffects = _effects.GetVisibleTo(userId).Where(e => !e.IsBuiltIn).ToDictionary(e => e.Code, StringComparer.Ordinal);
            var targets = new Dictionary<string, EffectTarget>(StringComparer.Ordinal);
            var presetsByKey = new Dictionary<string, PresetPlan>(StringComparer.Ordinal);

            JToken itemsTok = root["items"];
            var items = itemsTok as JArray;
            if (root["content"] != null)
            {
                if (itemsTok != null) err("items", "\"content\" varken \"items\" verilmez; dosyada ikisinden yalnız biri olur.");
                else if (sv.Value<long>() < ContentSchemaVersion) err("schemaVersion", "\"content\" taşıyan dosyada " + ContentSchemaVersion + " olmalı.");
                else ValidateContent(root["content"], plan, embedded, builtIns, userEffects, targets, report);
            }
            else if (items == null) err("items", itemsTok == null ? "eksik; en az 1 öğe içeren dizi olmalı." : "dizi olmalı.");
            else if (items.Count == 0) err("items", "boş; paket en az 1 öğe içermelidir.");
            else if (items.Count > MaxItems) err("items", items.Count + " öğe var; en çok " + MaxItems + " olabilir.");
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var ip = ValidateItem(items[i], i, embedded, builtIns, userEffects, targets, report);
                    if (ip == null) continue;
                    PresetPlan same;
                    if (presetsByKey.TryGetValue(ip.Preset.Key, out same)) ip.Preset = same;   // aynı preset birden çok öğede: tek kayıt
                    else { presetsByKey[ip.Preset.Key] = ip.Preset; plan.Presets.Add(ip.Preset); }
                    plan.Items.Add(ip);
                }
            }

            foreach (var ep in plan.Effects)
                if (!targets.Values.Any(t => t.Plan == ep))
                    report.Warnings.Add(ep.Path + ": 'user/" + ep.FileCode + "' hiçbir öğede kullanılmıyor; yine de kütüphanenize eklenir.");

            if (errors.Count > 0) return null;

            // 5. Ad çakışmaları (presetler, paket)
            ResolvePresetNames(plan, userId, report);
            plan.PackName = ResolvePackName(plan.OriginalPackName, userId);
            if (plan.PackName != plan.OriginalPackName)
                report.Renames.Add(new PackImportRename { Kind = "paket", From = plan.OriginalPackName, To = plan.PackName });
            return plan;
        }

        /// <summary>
        /// G89 "content": iskelet denetlenir; her efekt başvurusu çözülür (gömülü / kullanıcının / yerleşik), sabit ve keyframe'li ayarlar aralıkta olmalı.
        /// Yeniden adlandırılan gömülü efektin (dalga → dalga_2) başvurusu içerikte de değişir. Dosyadaki nesneye dokunulmaz, kopyası yazılır.
        /// </summary>
        private void ValidateContent(JToken token, ImportPlan plan, Dictionary<string, EffectPlan> embedded, Dictionary<string, EffectDefinition> builtIns,
                                     Dictionary<string, EffectDefinition> userEffects, Dictionary<string, EffectTarget> targets, PackImportReport report)
        {
            var source = token as JObject;
            if (source == null) { report.Errors.Add(new PackImportIssue { Path = "content", Message = "nesne olmalı: { \"schemaVersion\": 1, \"lanes\": [...], \"items\": [...] }." }); return; }
            foreach (var e in ComboContentRules.Check(source)) report.Errors.Add(new PackImportIssue { Path = "content." + e.Key, Message = e.Value });
            if (!_packs.HasContentColumn) report.Errors.Add(new PackImportIssue { Path = "", Message = PackService.DatabaseUpdateNeeded });
            if (report.Errors.Count > 0) return;

            var content = (JObject)source.DeepClone();
            var items = (JArray)content["items"];
            for (int i = 0; i < items.Count; i++)
            {
                var item = (JObject)items[i];
                string path = "content.items[" + i + "]", type = (string)item["type"];
                if (type != "effect")
                {
                    if (type != "text" && type != "sfx") report.Warnings.Add(path + ".type: \"" + type + "\" bu sürümde bilinmiyor; bırakılırken atlanır.");
                    continue;
                }
                if (item["effect"] == null || item["effect"].Type != JTokenType.String) { report.Errors.Add(new PackImportIssue { Path = path + ".effect", Message = "eksik; efekt kodu olmalı (ör. \"shake\")." }); continue; }
                EffectTarget t = ResolveEffect((string)item["effect"], path + ".effect", embedded, builtIns, userEffects, targets, report.Errors);
                if (t == null) continue;
                item["effect"] = t.FinalRef;
                var prms = item["params"] as JObject;
                if (prms == null) continue;
                foreach (JProperty p in prms.Properties())
                {
                    var keys = p.Value is JObject ? p.Value["keys"] as JArray : null;
                    if (keys == null) { CheckParams(new JObject { [p.Name] = p.Value }, path + ".params", t.Descriptor, report.Errors); continue; }
                    for (int k = 0; k < keys.Count; k++)
                    {
                        int before = report.Errors.Count;
                        CheckParams(new JObject { [p.Name] = keys[k] is JObject ? keys[k]["v"] : keys[k] }, path + ".params", t.Descriptor, report.Errors);
                        if (report.Errors.Count > before) { report.Errors[before].Path += ".keys[" + k + "].v"; break; }
                    }
                }
            }
            plan.Content = content;
        }

        private static void ValidateEffect(JToken tok, string path, Dictionary<string, EffectPlan> embedded, ImportPlan plan,
                                           List<PackImportIssue> errors, PackImportReport report)
        {
            Action<string, string> err = (p, msg) => errors.Add(new PackImportIssue { Path = p, Message = msg });
            var o = tok as JObject;
            if (o == null) { err(path, "nesne olmalı: { \"code\": \"user/kod\", \"name\": \"...\", \"sksl\": \"...\" }."); return; }
            WarnUnknown(o, path, EffectFields, report);

            string code = RequiredText(o, "code", path + ".code", 200, errors);
            string sksl = null;
            JToken skslTok = o["sksl"];
            if (skslTok == null || skslTok.Type == JTokenType.Null) err(path + ".sksl", "eksik; efekt dosyasının tamamı (üst bilgi dahil) metin olarak verilmeli.");
            else if (skslTok.Type != JTokenType.String) err(path + ".sksl", "metin olmalı.");
            else sksl = skslTok.Value<string>();
            if (code == null || sksl == null) return;

            if (!code.StartsWith(UserPrefix, StringComparison.Ordinal))
            {
                err(path + ".code", "\"" + code + "\" geçersiz; gömülü efekt kodu \"user/\" ile başlamalı (ör. \"user/" + code.ToLowerInvariant() + "\"). Yerleşik efektler dosyaya gömülmez.");
                return;
            }
            string bare = code.Substring(UserPrefix.Length);
            if (!CodeRegex.IsMatch(bare) || bare.Length > 60)
            {
                err(path + ".code", "\"" + code + "\" geçersiz; \"user/\" sonrası küçük harfle başlamalı, yalnız a-z, 0-9 ve _ içermeli, en çok 60 karakter.");
                return;
            }
            if (embedded.ContainsKey(bare)) { err(path + ".code", "\"" + code + "\" dosyada iki kez gömülmüş; her efekt bir kez yer almalı."); return; }

            var parsed = EffectDescriptor.Parse(sksl);
            if (!parsed.Success)
            {
                foreach (string e in parsed.Errors) err(path + ".sksl", e);
                return;
            }
            var meta = parsed.Descriptor.Meta;
            if (meta.Code != bare)
            {
                err(path + ".code", "\"" + code + "\" ile efektin üst bilgisindeki code (\"" + meta.Code + "\") aynı olmalı: \"user/" + meta.Code + "\" yazın ya da üst bilgiyi düzeltin.");
                return;
            }
            string lengthError = CheckLength("name", meta.Name, 100) ?? CheckLength("category", meta.Category, 40) ?? CheckLength("description", meta.Description, 500);
            if (lengthError != null) { err(path + ".sksl", lengthError); return; }

            var compiled = EffectCompiler.Compile(sksl);
            if (!compiled.Success)
            {
                foreach (var e in compiled.Errors) err(path + ".sksl", "derlenemedi: " + e);
                if (compiled.Errors.Count == 0) err(path + ".sksl", "derlenemedi: " + compiled.RawError);
                return;
            }
            compiled.Effect.Dispose();

            var ep = new EffectPlan { Path = path, FileCode = bare, FinalCode = bare, Descriptor = parsed.Descriptor };
            embedded[bare] = ep;
            plan.Effects.Add(ep);
        }

        /// <summary>
        /// Aynı code + aynı metin → mevcut efekt; aynı code farklı metin → kod_2, kod_3… (o adda birebir aynısı varsa o kullanılır).
        /// Yeni kodda üst bilgideki "code" da yeniden yazılır ki efekt editörde açılıp kaydedilebilsin.
        /// </summary>
        private void ResolveEffectCode(EffectPlan ep, int userId, HashSet<string> reservedCodes, PackImportReport report)
        {
            string text = ep.Descriptor.Sksl;
            var existing = _effects.GetByCode(userId, ep.FileCode);
            if (existing == null) { ep.IsNew = true; report.AddedEffects.Add(UserPrefix + ep.FileCode); return; }
            if (SameSksl(existing.SkslCode, text)) { ep.Id = existing.EffectDefinitionId; report.ReusedEffects.Add(UserPrefix + ep.FileCode); return; }

            for (int n = 2; ; n++)
            {
                string suffix = "_" + n;
                string candidate = ep.FileCode.Length + suffix.Length <= 60 ? ep.FileCode + suffix : ep.FileCode.Substring(0, 60 - suffix.Length) + suffix;
                if (reservedCodes.Contains(candidate)) continue;   // dosyadaki başka bir efektin kodu
                string rewritten = RewriteHeaderCode(text, ep.FileCode, candidate);
                var other = _effects.GetByCode(userId, candidate);
                if (other != null && !SameSksl(other.SkslCode, rewritten)) continue;

                var parsed = EffectDescriptor.Parse(rewritten);
                if (!parsed.Success || parsed.Descriptor.Meta.Code != candidate)
                    throw new InvalidOperationException(ep.Path + ": üst bilgideki code '" + candidate + "' olarak yeniden yazılamadı.");
                reservedCodes.Add(candidate);
                ep.FinalCode = candidate;
                ep.Descriptor = parsed.Descriptor;
                report.Renames.Add(new PackImportRename { Kind = "efekt", From = UserPrefix + ep.FileCode, To = UserPrefix + candidate });
                if (other != null) { ep.Id = other.EffectDefinitionId; report.ReusedEffects.Add(UserPrefix + candidate); }
                else { ep.IsNew = true; report.AddedEffects.Add(UserPrefix + candidate); }
                return;
            }
        }

        private ItemPlan ValidateItem(JToken tok, int index, Dictionary<string, EffectPlan> embedded, Dictionary<string, EffectDefinition> builtIns,
                                      Dictionary<string, EffectDefinition> userEffects, Dictionary<string, EffectTarget> targets, PackImportReport report)
        {
            var errors = report.Errors;
            int before = errors.Count;
            Action<string, string> err = (p, msg) => errors.Add(new PackImportIssue { Path = p, Message = msg });
            string path = "items[" + index + "]";

            var o = tok as JObject;
            if (o == null) { err(path, "nesne olmalı: { \"offsetMs\": 0, \"preset\": { ... } }."); return null; }
            WarnUnknown(o, path, ItemFields, report);

            var ip = new ItemPlan { Index = index };
            ip.OffsetMs = RequiredInt(o, "offsetMs", path + ".offsetMs", 0, MaxOffsetMs, errors);
            ip.SortOrder = OptionalInt(o, "sortOrder", path + ".sortOrder", 0, int.MaxValue, index, errors);
            ip.Intensity = OptionalNumber(o, "intensity", path + ".intensity", 0, 4, 1, errors);
            ip.Mix = OptionalNumber(o, "mix", path + ".mix", 0, 1, 1, errors);
            ip.Seed = OptionalInt(o, "seed", path + ".seed", 0, MaxSeed, 0, errors);
            if (ip.Seed == 0 && errors.Count == before) report.Warnings.Add(path + ".seed: verilmedi (ya da 0); rastgele bir tohum atanacak.");

            string ppath = path + ".preset";
            var po = o["preset"] as JObject;
            if (po == null) { err(ppath, o["preset"] == null ? "eksik; { \"name\", \"effect\", \"values\" } içeren nesne olmalı." : "nesne olmalı."); return null; }
            WarnUnknown(po, ppath, PresetFields, report);

            string name = RequiredText(po, "name", ppath + ".name", 100, errors);
            string effectRef = RequiredText(po, "effect", ppath + ".effect", 200, errors);
            EffectTarget target = effectRef == null ? null : ResolveEffect(effectRef, ppath + ".effect", embedded, builtIns, userEffects, targets, errors);

            JToken valuesTok = po["values"];
            JObject values = null;
            if (valuesTok == null || valuesTok.Type == JTokenType.Null) values = new JObject();
            else if ((values = valuesTok as JObject) == null) err(ppath + ".values", "nesne olmalı: { \"params\": { ... }, \"envelope\": { ... } }.");

            if (target == null || values == null || name == null) return null;

            // Değerler: önce alan alan kesin kontrol (sessiz sıkıştırma YOK: aynı sonucu vermeyecek dosya reddedilir), sonra PresetValues
            string vpath = ppath + ".values";
            CheckParams(values["params"], vpath + ".params", target.Descriptor, errors);
            if (errors.Count > before) return null;

            var parsed = PresetValues.TryParse(values.ToString(Formatting.None), target.Descriptor);
            if (!parsed.Success)
            {
                foreach (string e in parsed.Errors) err(vpath, e);
                return null;
            }
            foreach (string w in parsed.Values.Warnings) report.Warnings.Add(vpath + ": " + w);

            JToken dur = po["durationMs"];
            if (dur != null && dur.Type != JTokenType.Null)
            {
                if (dur.Type != JTokenType.Integer) err(ppath + ".durationMs", "tamsayı milisaniye olmalı, bulunan: " + Show(dur) + ".");
                else if (dur.Value<long>() != parsed.Values.Envelope.TotalMs)
                    report.Warnings.Add(ppath + ".durationMs = " + dur.Value<long>() + " zarfın toplamıyla (attack+hold+decay = " + parsed.Values.Envelope.TotalMs + " ms) uyuşmuyor; bilgi alanıdır, zarf geçerlidir.");
            }
            if (errors.Count > before) return null;

            string valuesJson = parsed.Values.ToJson();
            ip.Preset = new PresetPlan
            {
                Path = ppath,
                OriginalName = name,
                Name = name,
                Effect = target,
                ValuesJson = valuesJson,
                Key = name.ToLowerInvariant() + "\n" + effectRef + "\n" + valuesJson
            };
            return ip;
        }

        private EffectTarget ResolveEffect(string effectRef, string path, Dictionary<string, EffectPlan> embedded, Dictionary<string, EffectDefinition> builtIns,
                                           Dictionary<string, EffectDefinition> userEffects, Dictionary<string, EffectTarget> targets, List<PackImportIssue> errors)
        {
            EffectTarget t;
            if (targets.TryGetValue(effectRef, out t)) return t;

            if (effectRef.StartsWith(UserPrefix, StringComparison.Ordinal))
            {
                string bare = effectRef.Substring(UserPrefix.Length);
                EffectPlan ep;
                EffectDefinition own;
                if (embedded.TryGetValue(bare, out ep))
                    t = new EffectTarget { FinalRef = UserPrefix + ep.FinalCode, Descriptor = ep.Descriptor, Plan = ep };
                else if (userEffects.TryGetValue(bare, out own))
                    t = FromDefinition(own, UserPrefix + own.Code, path, errors);
                else
                {
                    errors.Add(new PackImportIssue { Path = path, Message = "\"" + effectRef + "\" bulunamadı: dosyanın \"effects\" dizisinde gömülü değil ve kütüphanenizde de yok." + Suggest(effectRef, embedded, builtIns, userEffects) });
                    return null;
                }
            }
            else
            {
                EffectDefinition b;
                if (!builtIns.TryGetValue(effectRef, out b))
                {
                    string hint = embedded.ContainsKey(effectRef) || userEffects.ContainsKey(effectRef)
                        ? " Kullanıcı efektlerine \"user/" + effectRef + "\" diye başvurulur."
                        : Suggest(effectRef, embedded, builtIns, userEffects);
                    errors.Add(new PackImportIssue { Path = path, Message = "\"" + effectRef + "\" diye bir yerleşik efekt yok." + hint });
                    return null;
                }
                t = FromDefinition(b, b.Code, path, errors);
            }
            if (t != null) targets[effectRef] = t;
            return t;
        }

        private static EffectTarget FromDefinition(EffectDefinition e, string finalRef, string path, List<PackImportIssue> errors)
        {
            var parsed = EffectDescriptor.Parse(e.SkslCode);
            if (!parsed.Success)
            {
                errors.Add(new PackImportIssue { Path = path, Message = "'" + finalRef + "' efektinin kütüphanedeki dosyası geçersiz: " + string.Join(" ", parsed.Errors) });
                return null;
            }
            return new EffectTarget { FinalRef = finalRef, Descriptor = parsed.Descriptor, ExistingId = e.EffectDefinitionId };
        }

        /// <summary>params: bilinmeyen ad, yanlış tür, aralık dışı değer ve geçersiz renk HATA (öneriyle birlikte).</summary>
        private static void CheckParams(JToken token, string path, EffectDescriptor d, List<PackImportIssue> errors)
        {
            if (token == null || token.Type == JTokenType.Null) return;
            var po = token as JObject;
            if (po == null) { errors.Add(new PackImportIssue { Path = path, Message = "nesne olmalı: { \"ad\": değer, ... }." }); return; }

            var names = d.Params.Select(p => p.Name).ToList();
            foreach (var prop in po.Properties())
            {
                string ppath = path + "." + prop.Name;
                var p = d.Params.FirstOrDefault(q => q.Name == prop.Name);
                if (p == null)
                {
                    string guess = Closest(prop.Name, names);
                    errors.Add(new PackImportIssue
                    {
                        Path = ppath,
                        Message = "'" + d.Meta.Code + "' efektinde böyle bir parametre yok." +
                                  (guess != null ? " Bunu mu demek istediniz: '" + guess + "'?" :
                                   names.Count > 0 ? " Geçerli parametreler: " + string.Join(", ", names) + "." : " Bu efektin parametresi yok.")
                    });
                    continue;
                }

                JToken v = prop.Value;
                if (p.Type == "color")
                {
                    if (v.Type != JTokenType.String || !HexColor.IsMatch(v.Value<string>()))
                        errors.Add(new PackImportIssue { Path = ppath, Message = Show(v) + " geçerli bir renk değil; \"#RRGGBB\" biçiminde olmalı (ör. \"" + p.DefaultColor + "\")." });
                    continue;
                }
                if (v.Type != JTokenType.Integer && v.Type != JTokenType.Float)
                {
                    errors.Add(new PackImportIssue { Path = ppath, Message = "sayı bekleniyor (" + Num(p.Min) + ".." + Num(p.Max) + "), bulunan: " + Show(v) + "." });
                    continue;
                }
                double x = v.Value<double>();
                if (double.IsNaN(x) || double.IsInfinity(x) || x < p.Min || x > p.Max)
                    errors.Add(new PackImportIssue { Path = ppath, Message = Num(x) + " aralık dışında; geçerli aralık " + Num(p.Min) + ".." + Num(p.Max) + (string.IsNullOrEmpty(p.Unit) ? "" : " " + p.Unit) + "." });
            }
        }

        /// <summary>
        /// Aynı adlı preset kullanıcıda varsa: efekti ve değerleri birebir aynıysa o kullanılır, değilse "Ad (2)", "Ad (3)"…
        /// Adlar SQL harmanlaması gibi büyük/küçük harf duyarsız karşılaştırılır.
        /// </summary>
        private void ResolvePresetNames(ImportPlan plan, int userId, PackImportReport report)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pp in plan.Presets)
            {
                for (int n = 1; ; n++)
                {
                    string candidate = n == 1 ? pp.OriginalName : WithSuffix(pp.OriginalName, " (" + n + ")", 100);
                    if (taken.Contains(candidate)) continue;
                    var existing = _presets.GetByName(userId, candidate);
                    if (existing != null)
                    {
                        if (!IsSamePreset(existing, pp)) continue;
                        pp.Id = existing.EffectPresetId;
                        report.ReusedPresets.Add(existing.Name);
                    }
                    else
                    {
                        pp.IsNew = true;
                        report.AddedPresets.Add(candidate);
                    }
                    taken.Add(candidate);
                    pp.Name = existing != null ? existing.Name : candidate;
                    if (n > 1) report.Renames.Add(new PackImportRename { Kind = "preset", From = pp.OriginalName, To = pp.Name });
                    break;
                }
            }
        }

        private static bool IsSamePreset(EffectPreset existing, PresetPlan pp)
        {
            int effectId = pp.Effect.EffectId;   // bu içe aktarmada yeni yazılacak efektse 0: mevcut presetle aynı olamaz
            if (effectId == 0 || existing.EffectDefinitionId != effectId) return false;
            var parsed = PresetValues.TryParse(existing.ParamValuesJson, pp.Effect.Descriptor);
            return parsed.Success && parsed.Values.ToJson() == pp.ValuesJson;
        }

        private string ResolvePackName(string name, int userId)
        {
            if (!_packs.NameExists(userId, name, null)) return name;
            string imported = WithSuffix(name, " (içe aktarıldı)", 100);
            if (!_packs.NameExists(userId, imported, null)) return imported;
            for (int n = 2; ; n++)
            {
                string candidate = WithSuffix(name, " (içe aktarıldı) (" + n + ")", 100);
                if (!_packs.NameExists(userId, candidate, null)) return candidate;
            }
        }

        // ---------- Yazım (tek transaction) ----------

        private void Write(ImportPlan plan, int userId, PackImportReport report)
        {
            var rng = new Random();   // yalnız tohumsuz öğelere (render yolu değil; tohum kaydedilir)
            int packId = 0;
            var ordered = plan.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Index).ToList();
            int count = plan.Content != null ? ((JArray)plan.Content["items"]).Count : ordered.Count;

            LibraryHelper.InTransaction(trans =>
            {
                foreach (var ep in plan.Effects.Where(e => e.IsNew))
                {
                    Step("effect");
                    var meta = ep.Descriptor.Meta;
                    ep.Id = _effects.Insert(new EffectDefinition
                    {
                        UserId = userId,
                        Code = ep.FinalCode,
                        Name = meta.Name,
                        Category = meta.Category,
                        Description = meta.Description,
                        SkslCode = ep.Descriptor.Sksl,
                        DescriptorJson = ep.Descriptor.ToJson(),
                        IsBuiltIn = false,
                        SourceUrl = meta.Source,
                        License = meta.License
                    }, trans);
                }

                foreach (var pp in plan.Presets.Where(p => p.IsNew))
                {
                    Step("preset");
                    pp.Id = _presets.Insert(new EffectPreset
                    {
                        UserId = userId,
                        EffectDefinitionId = pp.Effect.EffectId,
                        Name = pp.Name,
                        ParamValuesJson = pp.ValuesJson,
                        IsPublic = false
                    }, trans);
                }

                Step("pack");
                packId = _packs.Insert(new Pack { UserId = userId, Name = plan.PackName, Description = plan.Description, IsPublic = false }, trans);
                if (plan.Content != null)
                {
                    Step("content");
                    _packs.UpdateContent(packId, userId, plan.Content.ToString(Formatting.None), trans);
                }

                for (int i = 0; i < ordered.Count; i++)
                {
                    Step("item");
                    var it = ordered[i];
                    _packs.InsertItem(new PackItem
                    {
                        PackId = packId,
                        EffectPresetId = it.Preset.Id,
                        OffsetMs = it.OffsetMs,
                        SortOrder = i,
                        Intensity = it.Intensity,
                        Mix = it.Mix,
                        Seed = it.Seed == 0 ? rng.Next(1, MaxSeed + 1) : it.Seed
                    }, trans);
                }

                _audit.Log(userId, "PACK_IMPORTED", LibraryHelper.Cut("Paket içe aktarıldı: " + plan.PackName + " (ID: " + packId + ", " + count + " öğe, yeni efekt: "
                    + report.AddedEffects.Count + ", yeni preset: " + report.AddedPresets.Count + ", yeniden adlandırma: " + report.Renames.Count + ")"), trans);
            });

            report.PackId = packId;
            report.PackName = plan.PackName;
            report.ItemCount = count;
        }

        private void Step(string name)
        {
            var hook = BeforeWrite;
            if (hook != null) hook(name);
        }

        // ---------- Küçük yardımcılar ----------

        private static void WarnUnknown(JObject o, string path, string[] known, PackImportReport report)
        {
            foreach (var prop in o.Properties())
            {
                if (known.Contains(prop.Name)) continue;
                string where = string.IsNullOrEmpty(path) ? prop.Name : path + "." + prop.Name;
                report.Warnings.Add(where + ": bilinmeyen alan yok sayıldı." + DidYouMean(prop.Name, known) + " Geçerli alanlar: " + string.Join(", ", known) + ".");
            }
        }

        private static string RequiredText(JObject o, string field, string path, int maxLength, List<PackImportIssue> errors)
        {
            JToken t = o[field];
            if (t == null || t.Type == JTokenType.Null) { errors.Add(new PackImportIssue { Path = path, Message = "eksik; boş olmayan metin olmalı." }); return null; }
            if (t.Type != JTokenType.String) { errors.Add(new PackImportIssue { Path = path, Message = "metin olmalı, bulunan: " + Show(t) + "." }); return null; }
            string s = t.Value<string>().Trim();
            if (s.Length == 0) { errors.Add(new PackImportIssue { Path = path, Message = "boş bırakılamaz." }); return null; }
            if (s.Length > maxLength) { errors.Add(new PackImportIssue { Path = path, Message = "en çok " + maxLength + " karakter olabilir (şu an " + s.Length + ")." }); return null; }
            return s;
        }

        private static string OptionalText(JObject o, string field, string path, int maxLength, List<PackImportIssue> errors)
        {
            JToken t = o[field];
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type != JTokenType.String) { errors.Add(new PackImportIssue { Path = path, Message = "metin olmalı, bulunan: " + Show(t) + "." }); return null; }
            string s = t.Value<string>();
            if (s.Length > maxLength) { errors.Add(new PackImportIssue { Path = path, Message = "en çok " + maxLength + " karakter olabilir (şu an " + s.Length + ")." }); return null; }
            return s;
        }

        private static int RequiredInt(JObject o, string field, string path, int min, int max, List<PackImportIssue> errors)
        {
            if (o[field] == null || o[field].Type == JTokenType.Null)
            {
                errors.Add(new PackImportIssue { Path = path, Message = "eksik; " + min + ".." + max + " aralığında tamsayı olmalı." });
                return 0;
            }
            return OptionalInt(o, field, path, min, max, 0, errors);
        }

        private static int OptionalInt(JObject o, string field, string path, int min, int max, int fallback, List<PackImportIssue> errors)
        {
            JToken t = o[field];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            if (t.Type != JTokenType.Integer)
            {
                errors.Add(new PackImportIssue { Path = path, Message = "tamsayı olmalı (" + min + ".." + max + "), bulunan: " + Show(t) + "." });
                return fallback;
            }
            long v = t.Value<long>();
            if (v < min || v > max)
            {
                errors.Add(new PackImportIssue { Path = path, Message = v + " aralık dışında; geçerli aralık " + min + ".." + max + "." });
                return fallback;
            }
            return (int)v;
        }

        private static double OptionalNumber(JObject o, string field, string path, double min, double max, double fallback, List<PackImportIssue> errors)
        {
            JToken t = o[field];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)
            {
                errors.Add(new PackImportIssue { Path = path, Message = "sayı olmalı (" + Num(min) + ".." + Num(max) + "), bulunan: " + Show(t) + "." });
                return fallback;
            }
            double v = t.Value<double>();
            if (double.IsNaN(v) || double.IsInfinity(v) || v < min || v > max)
            {
                errors.Add(new PackImportIssue { Path = path, Message = Num(v) + " aralık dışında; geçerli aralık " + Num(min) + ".." + Num(max) + "." });
                return fallback;
            }
            return v;
        }

        private static int EnvelopeTotalMs(JObject values)
        {
            var env = values["envelope"] as JObject;
            if (env == null) return 0;
            int total = 0;
            foreach (string f in new[] { "attackMs", "holdMs", "decayMs" })
                if (env[f] != null && env[f].Type == JTokenType.Integer) total += env[f].Value<int>();
            return total;
        }

        /// <summary>Satır sonları farklı (Windows \r\n / Unix \n) ama içeriği aynı iki efekt metni aynı sayılır.</summary>
        private static bool SameSksl(string a, string b)
        {
            return NormalizeNewlines(a) == NormalizeNewlines(b);
        }

        private static string NormalizeNewlines(string s)
        {
            return (s ?? string.Empty).TrimStart('﻿').Replace("\r\n", "\n").Replace("\r", "\n");
        }

        /// <summary>Üst bilgideki "code": "eski" değerini "yeni" yapar; dosyanın geri kalanına dokunmaz.</summary>
        private static string RewriteHeaderCode(string sksl, string oldCode, string newCode)
        {
            var m = HeaderRegex.Match(sksl);
            if (!m.Success) return sksl;
            var g = m.Groups[1];
            var codeField = new Regex("(\"code\"\\s*:\\s*\")" + Regex.Escape(oldCode) + "\"");
            string header = codeField.Replace(g.Value, "${1}" + newCode + "\"", 1);
            return sksl.Substring(0, g.Index) + header + sksl.Substring(g.Index + g.Length);
        }

        private static string WithSuffix(string name, string suffix, int maxLength)
        {
            if (name.Length + suffix.Length <= maxLength) return name + suffix;
            return name.Substring(0, maxLength - suffix.Length).TrimEnd() + suffix;
        }

        private static string CheckLength(string field, string value, int max)
        {
            if (value != null && value.Length > max)
                return "üst bilgideki '" + field + "' en çok " + max + " karakter olabilir (şu an " + value.Length + ").";
            return null;
        }

        private static string Suggest(string effectRef, Dictionary<string, EffectPlan> embedded, Dictionary<string, EffectDefinition> builtIns,
                                      Dictionary<string, EffectDefinition> userEffects)
        {
            var candidates = new List<string>(builtIns.Keys);
            candidates.AddRange(embedded.Keys.Select(k => UserPrefix + k));
            candidates.AddRange(userEffects.Keys.Select(k => UserPrefix + k));
            string guess = Closest(effectRef, candidates);
            if (guess == null && effectRef.StartsWith(UserPrefix, StringComparison.Ordinal))
            {
                // "user/shake" gibi: önek olmadan yerleşik bir efektin adı olabilir
                string bare = effectRef.Substring(UserPrefix.Length);
                guess = Closest(bare, builtIns.Keys);
            }
            return guess != null ? " Bunu mu demek istediniz: '" + guess + "'?" : " Yerleşik efekt kodları: " + string.Join(", ", builtIns.Keys.OrderBy(k => k, StringComparer.Ordinal)) + ".";
        }

        private static string DidYouMean(string value, IEnumerable<string> candidates)
        {
            string guess = value == null ? null : Closest(value, candidates);
            return guess != null && guess != value ? " Bunu mu demek istediniz: '" + guess + "'?" : "";
        }

        /// <summary>Düzenleme uzaklığı (Levenshtein) en küçük aday; çok uzaksa null.</summary>
        private static string Closest(string name, IEnumerable<string> candidates)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string a = name.ToLowerInvariant();
            string best = null;
            int bestDist = int.MaxValue;
            foreach (string c in candidates)
            {
                int d = Distance(a, c.ToLowerInvariant());
                if (d < bestDist) { bestDist = d; best = c; }
            }
            int limit = Math.Max(2, a.Length / 3);
            return bestDist <= limit ? best : null;
        }

        private static int Distance(string a, string b)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }

        private static string Show(JToken t)
        {
            string s = t.ToString(Formatting.None);
            return s.Length <= 60 ? s : s.Substring(0, 57) + "...";
        }

        private static string Num(double d)
        {
            return d.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string SizeText(long bytes)
        {
            return (bytes / (1024.0 * 1024.0)).ToString("0.00", CultureInfo.InvariantCulture) + " MB";
        }
    }
}
