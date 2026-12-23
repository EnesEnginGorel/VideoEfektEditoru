using System;
using System.Collections.Generic;
using MyProject.DAL;
using MyProject.Entities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.BLL
{
    /// <summary>Paketler: zamanlamalı preset grupları ve editör çekirdeğinin "placePack" komutuna köprü.</summary>
    public partial class PackService
    {
        private const int MaxOffsetMs = 600000;
        private const int MaxSeed = 16777215;

        private readonly PackRepository _packs = new PackRepository();
        private readonly EffectPresetRepository _presets = new EffectPresetRepository();
        private readonly EffectDefinitionRepository _effects = new EffectDefinitionRepository();
        private readonly AuditService _audit = new AuditService();

        public List<Pack> GetPacks(string search = null)
        {
            int userId = LibraryHelper.RequireUserId();
            List<Pack> packs = _packs.GetByUser(userId, search);
            foreach (Pack p in packs) WithCount(p);
            return packs;
        }

        /// <summary>Items dolu ve SortOrder sıralı.</summary>
        public DataResult<Pack> GetPack(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var pack = _packs.GetById(id);
            if (pack == null || pack.UserId != userId) return DataResult<Pack>.Fail(LibraryHelper.NotFound);
            pack.Items = _packs.GetItems(id);
            return DataResult<Pack>.Ok(WithCount(pack));
        }

        /// <summary>
        /// pack.PackId = 0 ise yeni paket, değilse kendi paketini günceller. Öğeler listedeki sırayla kaydedilir (SortOrder).
        /// Aralık dışı değer sıkıştırılmaz, hangi öğe/alan olduğu söylenerek reddedilir. Seed 0 ise rastgele bir tohum atanır
        /// ve KAYDEDİLİR (aynı paket her seferinde aynı deseni üretir).
        /// </summary>
        public DataResult<Pack> SavePack(Pack pack, List<PackItem> items)
        {
            int userId = LibraryHelper.RequireUserId();
            if (pack == null) return DataResult<Pack>.Fail("Paket bilgisi boş.");

            string name = (pack.Name ?? string.Empty).Trim();
            if (name.Length == 0) return DataResult<Pack>.Fail("Paket adı boş bırakılamaz.");
            if (name.Length > 100) return DataResult<Pack>.Fail("Paket adı en çok 100 karakter olabilir (şu an " + name.Length + ").");
            if (pack.Description != null && pack.Description.Length > 500)
                return DataResult<Pack>.Fail("Paket açıklaması en çok 500 karakter olabilir (şu an " + pack.Description.Length + ").");
            if (items == null || items.Count == 0)
                return DataResult<Pack>.Fail("Paket en az 1 öğe içermelidir. Önce bir preset ekleyin.");

            bool isUpdate = pack.PackId != 0;
            if (isUpdate)
            {
                var old = _packs.GetById(pack.PackId);
                if (old == null || old.UserId != userId) return DataResult<Pack>.Fail(LibraryHelper.NotFound);
                if (old.ContentJson != null)
                    return DataResult<Pack>.Fail("Bu paket zaman çizgisinde yapıldı; preset listesiyle düzenlenemez. Projeye bırakıp değiştirin ve aynı adla yeniden kaydedin.");
            }
            if (_packs.NameExists(userId, name, isUpdate ? pack.PackId : (int?)null))
                return DataResult<Pack>.Fail("'" + name + "' adlı bir paketiniz zaten var. Başka bir ad seçin.");

            // Öğe doğrulaması (hata mesajında öğe sırası 1'den başlar)
            var rng = new Random();
            var clean = new List<PackItem>();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                string where = "Öğe " + (i + 1);
                if (it == null) return DataResult<Pack>.Fail(where + ": boş.");

                var preset = _presets.GetById(it.EffectPresetId);
                if (preset == null || preset.UserId != userId)
                    return DataResult<Pack>.Fail(where + ": preset bulunamadı ya da erişim izniniz yok.");
                where += " (" + preset.Name + ")";

                if (it.OffsetMs < 0 || it.OffsetMs > MaxOffsetMs)
                    return DataResult<Pack>.Fail(where + ": OffsetMs = " + it.OffsetMs + " geçersiz; 0.." + MaxOffsetMs + " ms aralığında olmalı.");
                if (double.IsNaN(it.Intensity) || it.Intensity < 0 || it.Intensity > 4)
                    return DataResult<Pack>.Fail(where + ": Intensity = " + Inv(it.Intensity) + " geçersiz; 0..4 aralığında olmalı.");
                if (double.IsNaN(it.Mix) || it.Mix < 0 || it.Mix > 1)
                    return DataResult<Pack>.Fail(where + ": Mix = " + Inv(it.Mix) + " geçersiz; 0..1 aralığında olmalı.");
                if (it.Seed < 0 || it.Seed > MaxSeed)
                    return DataResult<Pack>.Fail(where + ": Seed = " + it.Seed + " geçersiz; 0 (otomatik) ya da 1.." + MaxSeed + " olmalı.");

                clean.Add(new PackItem
                {
                    EffectPresetId = it.EffectPresetId,
                    OffsetMs = it.OffsetMs,
                    SortOrder = i,
                    Intensity = it.Intensity,
                    Mix = it.Mix,
                    Seed = it.Seed == 0 ? rng.Next(1, MaxSeed + 1) : it.Seed
                });
            }

            try
            {
                int packId = pack.PackId;
                LibraryHelper.InTransaction(trans =>
                {
                    var row = new Pack { PackId = pack.PackId, UserId = userId, Name = name, Description = pack.Description, IsPublic = pack.IsPublic };
                    if (!isUpdate)
                    {
                        packId = _packs.Insert(row, trans);
                    }
                    else
                    {
                        if (_packs.Update(row, trans) == 0) throw new InvalidOperationException(LibraryHelper.NotFound);
                        _packs.DeleteItems(packId, userId, trans);
                    }
                    foreach (var it in clean)
                    {
                        it.PackId = packId;
                        _packs.InsertItem(it, trans);
                    }
                    _audit.Log(userId, isUpdate ? "PACK_UPDATED" : "PACK_CREATED",
                        LibraryHelper.Cut((isUpdate ? "Paket güncellendi: " : "Paket oluşturuldu: ") + name + " (ID: " + packId + ", " + clean.Count + " öğe)"), trans);
                });
                var saved = GetPack(packId);
                return saved.Success ? DataResult<Pack>.Ok(saved.Data, "Paket kaydedildi.") : saved;
            }
            catch (Exception ex)
            {
                return DataResult<Pack>.Fail("Paket kaydedilirken veritabanı hatası oluştu, hiçbir şey değişmedi: " + ex.Message);
            }
        }

        /// <summary>Paketi siler; öğeleri veritabanı CASCADE ile siler. Presetler silinmez.</summary>
        public Result DeletePack(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var pack = _packs.GetById(id);
            if (pack == null || pack.UserId != userId) return Result.Fail(LibraryHelper.NotFound);

            try
            {
                LibraryHelper.InTransaction(trans =>
                {
                    if (_packs.Delete(id, userId, trans) == 0) throw new InvalidOperationException(LibraryHelper.NotFound);
                    _audit.Log(userId, "PACK_DELETED", LibraryHelper.Cut("Paket silindi: " + pack.Name + " (ID: " + id + ")"), trans);
                });
                return Result.Ok("Paket silindi.");
            }
            catch (Exception ex)
            {
                return Result.Fail("Paket silinirken veritabanı hatası oluştu: " + ex.Message);
            }
        }

        /// <summary>
        /// Editör çekirdeğinin "placePack" komutuna verilecek argümanlar (atMs HARİÇ):
        /// {"sourcePackId":7,"items":[{"effect":"shake","offsetMs":0,"params":{..},"envelope":{..},"intensity":1.0,"mix":1.0,"seed":48211,"label":"Sert Shake"}]}
        /// effect: yerleşikse Code, kullanıcı efektiyse "user/" + Code.
        /// G89: zaman çizgisinden kaydedilen komboda "items" yerine "content" gelir; komut "placeCombo"dur: {"sourcePackId":7,"label":"Sert darbe","content":{…}}.
        /// </summary>
        public DataResult<string> GetPackPlacementJson(int id)
        {
            var packResult = GetPack(id);
            if (!packResult.Success) return DataResult<string>.Fail(packResult.Message);

            if (packResult.Data.ContentJson != null)
            {
                string error;
                JObject content = ComboContentRules.Read(packResult.Data.ContentJson, out error);
                if (content == null) return DataResult<string>.Fail("'" + packResult.Data.Name + "' paketi okunamadı. " + error);
                return DataResult<string>.Ok(new JObject { ["sourcePackId"] = id, ["label"] = packResult.Data.Name, ["content"] = content }.ToString(Formatting.None));
            }

            var effectCache = new Dictionary<int, EffectDefinition>();
            var arr = new JArray();
            foreach (var item in packResult.Data.Items)
            {
                var preset = _presets.GetById(item.EffectPresetId);
                if (preset == null) return DataResult<string>.Fail("Paketin '" + item.PresetName + "' presetine ulaşılamadı.");

                EffectDefinition effect;
                if (!effectCache.TryGetValue(preset.EffectDefinitionId, out effect))
                {
                    effect = _effects.GetById(preset.EffectDefinitionId);
                    effectCache[preset.EffectDefinitionId] = effect;
                }
                if (effect == null) return DataResult<string>.Fail("'" + preset.Name + "' presetinin efekti bulunamadı.");

                JObject values;
                try { values = JObject.Parse(preset.ParamValuesJson); }
                catch (JsonException ex) { return DataResult<string>.Fail("'" + preset.Name + "' presetinin değerleri okunamadı: " + ex.Message); }

                arr.Add(new JObject
                {
                    ["effect"] = effect.IsBuiltIn ? effect.Code : "user/" + effect.Code,
                    ["offsetMs"] = item.OffsetMs,
                    ["params"] = values["params"] != null ? values["params"].DeepClone() : new JObject(),
                    ["envelope"] = values["envelope"] != null ? values["envelope"].DeepClone() : new JObject(),
                    ["intensity"] = item.Intensity,
                    ["mix"] = item.Mix,
                    ["seed"] = item.Seed,
                    ["label"] = preset.Name
                });
            }

            var root = new JObject { ["sourcePackId"] = id, ["items"] = arr };
            return DataResult<string>.Ok(root.ToString(Formatting.None));
        }

        private static string Inv(double d)
        {
            return d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
