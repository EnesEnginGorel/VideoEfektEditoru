using System;
using MyProject.Entities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.BLL
{
    // G89: zaman çizgisinden kaydedilen kombolar (Packs.ContentJson). Eski kombolar PackItems'ta kalır; ikisi aynı listede görünür.
    public partial class PackService
    {
        public const string DatabaseUpdateNeeded =
            "Kombo kaydetmek için veritabanı güncellenmeli: Database\\UpdateCombos_G89.sql bir kez çalıştırılmalı. Eski kombolarınız çalışmaya devam eder.";

        /// <summary>Veritabanında kombo içeriği sütunu var mı? Yoksa eski kombolar çalışır, yalnız yeni tür kombo kaydedilemez.</summary>
        public bool CanSaveCombos { get { return _packs.HasContentColumn; } }

        /// <summary>Oturumdaki kullanıcının bu adlı kombosu (yoksa null). Karşılaştırma veritabanı harmanlamasıyladır (büyük/küçük harf duyarsız).</summary>
        public Pack FindByName(string name)
        {
            int userId = LibraryHelper.RequireUserId();
            return WithCount(_packs.GetByName(userId, (name ?? string.Empty).Trim()));
        }

        /// <summary>
        /// Kombo içeriğini adıyla kaydeder. Ad doluysa: overwrite = true ise o kombonun İÇERİĞİ değişir (kimliği, açıklaması kalır), değilse hata.
        /// </summary>
        public DataResult<Pack> SaveCombo(string name, string contentJson, bool overwrite = false)
        {
            int userId = LibraryHelper.RequireUserId();
            string clean = (name ?? string.Empty).Trim();
            string bad = CheckName(clean);
            if (bad != null) return DataResult<Pack>.Fail(bad);
            string error;
            JObject content = ComboContentRules.Read(contentJson, out error);
            if (content == null) return DataResult<Pack>.Fail(error);
            if (!CanSaveCombos) return DataResult<Pack>.Fail(DatabaseUpdateNeeded);

            try
            {
                Pack old = _packs.GetByName(userId, clean);
                if (old != null && !overwrite) return DataResult<Pack>.Fail("'" + clean + "' adlı bir paketiniz zaten var. Başka bir ad seçin.");
                string text = content.ToString(Formatting.None);
                int count = ((JArray)content["items"]).Count;
                int packId = old != null ? old.PackId : 0;
                LibraryHelper.InTransaction(trans =>
                {
                    if (old == null) packId = _packs.Insert(new Pack { UserId = userId, Name = clean }, trans);
                    else _packs.DeleteItems(packId, userId, trans);   // eski tür kombonun üzerine yazıldı: tek içerik kaynağı ContentJson olur
                    if (_packs.UpdateContent(packId, userId, text, trans) == 0) throw new InvalidOperationException(LibraryHelper.NotFound);
                    _audit.Log(userId, old == null ? "PACK_CREATED" : "PACK_UPDATED",
                        LibraryHelper.Cut((old == null ? "Paket oluşturuldu: " : "Paket güncellendi: ") + clean + " (ID: " + packId + ", " + count + " öğe, zaman çizgisinden)"), trans);
                });
                DataResult<Pack> saved = GetPack(packId);
                return saved.Success ? DataResult<Pack>.Ok(saved.Data, "Paket kaydedildi.") : saved;
            }
            catch (Exception ex)
            {
                return DataResult<Pack>.Fail("Paket kaydedilirken veritabanı hatası oluştu, hiçbir şey değişmedi: " + ex.Message);
            }
        }

        public Result RenamePack(int id, string name)
        {
            int userId = LibraryHelper.RequireUserId();
            Pack pack = _packs.GetById(id);
            if (pack == null || pack.UserId != userId) return Result.Fail(LibraryHelper.NotFound);
            string clean = (name ?? string.Empty).Trim();
            string bad = CheckName(clean);
            if (bad != null) return Result.Fail(bad);
            if (clean == pack.Name) return Result.Ok("Paket adı aynı kaldı.");
            if (_packs.NameExists(userId, clean, id)) return Result.Fail("'" + clean + "' adlı bir paketiniz zaten var. Başka bir ad seçin.");
            try
            {
                LibraryHelper.InTransaction(trans =>
                {
                    if (_packs.Update(new Pack { PackId = id, UserId = userId, Name = clean, Description = pack.Description, IsPublic = pack.IsPublic }, trans) == 0)
                        throw new InvalidOperationException(LibraryHelper.NotFound);
                    _audit.Log(userId, "PACK_UPDATED", LibraryHelper.Cut("Paket yeniden adlandırıldı: " + pack.Name + " → " + clean + " (ID: " + id + ")"), trans);
                });
                return Result.Ok("Paketin adı değişti.");
            }
            catch (Exception ex)
            {
                return Result.Fail("Paketin adı değiştirilirken veritabanı hatası oluştu: " + ex.Message);
            }
        }

        /// <summary>Kombonun kopyası (iki tür de): "Ad (kopya)", doluysa "Ad (kopya 2)"… Tohumlar aynı kalır: kopya aynı görünür.</summary>
        public DataResult<Pack> CopyPack(int id, Func<string, int, string> copyName)
        {
            DataResult<Pack> source = GetPack(id);
            if (!source.Success) return source;
            int userId = LibraryHelper.RequireUserId();
            string name = null;
            for (int n = 1; name == null || _packs.NameExists(userId, name, null); n++)
            {
                string stem = source.Data.Name;
                do name = copyName(stem, n); while (name.Length > 100 && (stem = stem.Substring(0, stem.Length - 1)).Length > 0);
            }
            if (source.Data.ContentJson != null) return SaveCombo(name, source.Data.ContentJson);
            return SavePack(new Pack { Name = name, Description = source.Data.Description }, source.Data.Items);
        }

        private static string CheckName(string name)
        {
            if (name.Length == 0) return "Paket adı boş bırakılamaz.";
            return name.Length > 100 ? "Paket adı en çok 100 karakter olabilir (şu an " + name.Length + ")." : null;
        }

        private static Pack WithCount(Pack pack)
        {
            if (pack != null && pack.ContentJson != null) pack.ItemCount = ComboContentRules.ItemCount(pack.ContentJson);
            return pack;
        }
    }
}
