using System;
using System.Collections.Generic;
using MyProject.DAL;
using MyProject.Effects;
using MyProject.Entities;

namespace MyProject.BLL
{
    /// <summary>Presetler: bir efektin ayarlanıp isim verilmiş hâli. Sahiplik hem serviste hem SQL'de kontrol edilir.</summary>
    public class EffectPresetService
    {
        private readonly EffectPresetRepository _presets = new EffectPresetRepository();
        private readonly EffectDefinitionRepository _effects = new EffectDefinitionRepository();
        private readonly PackRepository _packs = new PackRepository();
        private readonly AuditService _audit = new AuditService();

        public List<EffectPreset> GetPresets(string search = null)
        {
            int userId = LibraryHelper.RequireUserId();
            return _presets.GetByUser(userId, search);
        }

        public DataResult<EffectPreset> GetPreset(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _presets.GetById(id);
            if (p == null || p.UserId != userId)
                return DataResult<EffectPreset>.Fail(LibraryHelper.NotFound);
            return DataResult<EffectPreset>.Ok(p);
        }

        /// <summary>
        /// EffectPresetId = 0 ise yeni preset, değilse kendi presetini günceller. ParamValuesJson efektin tanımına göre
        /// doğrulanır; veritabanına NORMALLEŞTİRİLMİŞ hâli yazılır (eksikler varsayılanla dolar, değerler aralığa sıkışır).
        /// Uyarılar (sıkıştırılan değer, yazım önerisi) Message'a eklenir.
        /// </summary>
        public DataResult<EffectPreset> SavePreset(EffectPreset preset)
        {
            int userId = LibraryHelper.RequireUserId();
            if (preset == null) return DataResult<EffectPreset>.Fail("Preset bilgisi boş.");

            string name = (preset.Name ?? string.Empty).Trim();
            if (name.Length == 0) return DataResult<EffectPreset>.Fail("Preset adı boş bırakılamaz.");
            if (name.Length > 100) return DataResult<EffectPreset>.Fail("Preset adı en çok 100 karakter olabilir (şu an " + name.Length + ").");

            bool isUpdate = preset.EffectPresetId != 0;
            if (isUpdate)
            {
                var old = _presets.GetById(preset.EffectPresetId);
                if (old == null || old.UserId != userId) return DataResult<EffectPreset>.Fail(LibraryHelper.NotFound);
            }

            if (_presets.NameExists(userId, name, isUpdate ? preset.EffectPresetId : (int?)null))
                return DataResult<EffectPreset>.Fail("'" + name + "' adlı bir presetiniz zaten var. Başka bir ad seçin.");

            // Efekt: yerleşik ya da kendi efekti
            var effect = _effects.GetById(preset.EffectDefinitionId);
            if (effect == null || !(effect.IsBuiltIn || effect.UserId == userId))
                return DataResult<EffectPreset>.Fail("Efekt bulunamadı ya da erişim izniniz yok.");

            var descriptor = EffectDescriptor.Parse(effect.SkslCode);
            if (!descriptor.Success)
                return DataResult<EffectPreset>.Fail("'" + effect.Name + "' efektinin dosyası geçersiz:\n" + LibraryHelper.Bullets(descriptor.Errors));

            var values = PresetValues.TryParse(preset.ParamValuesJson, descriptor.Descriptor);
            if (!values.Success)
                return DataResult<EffectPreset>.Fail("Preset değerleri geçersiz:\n" + LibraryHelper.Bullets(values.Errors));

            var row = new EffectPreset
            {
                EffectPresetId = preset.EffectPresetId,
                UserId = userId,
                EffectDefinitionId = effect.EffectDefinitionId,
                Name = name,
                ParamValuesJson = values.Values.ToJson(),
                IsPublic = preset.IsPublic
            };

            try
            {
                int savedId;
                if (!isUpdate)
                {
                    savedId = _presets.Insert(row);
                    _audit.Log(userId, "EFFECT_PRESET_CREATED", LibraryHelper.Cut("Preset oluşturuldu: " + name + " (ID: " + savedId + ", efekt: " + effect.Code + ")"));
                }
                else
                {
                    if (_presets.Update(row) == 0) return DataResult<EffectPreset>.Fail(LibraryHelper.NotFound);
                    savedId = row.EffectPresetId;
                    _audit.Log(userId, "EFFECT_PRESET_UPDATED", LibraryHelper.Cut("Preset güncellendi: " + name + " (ID: " + savedId + ")"));
                }

                string message = "Preset kaydedildi.";
                if (values.Values.Warnings.Count > 0)
                    message += "\nUyarılar:\n" + LibraryHelper.Bullets(values.Values.Warnings);
                return DataResult<EffectPreset>.Ok(_presets.GetById(savedId), message);
            }
            catch (Exception ex)
            {
                return DataResult<EffectPreset>.Fail("Preset kaydedilirken veritabanı hatası oluştu: " + ex.Message);
            }
        }

        /// <summary>Bu presetin yer aldığı paketlerin adları.</summary>
        public DataResult<List<string>> GetPresetUsage(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _presets.GetById(id);
            if (p == null || p.UserId != userId) return DataResult<List<string>>.Fail(LibraryHelper.NotFound);
            return DataResult<List<string>>.Ok(_presets.GetPackNamesUsing(id));
        }

        /// <summary>Paketlerde kullanılıyorsa removeFromPacks=false iken hata verir; true iken önce paket öğeleri, sonra preset (tek transaction).</summary>
        public Result DeletePreset(int id, bool removeFromPacks)
        {
            int userId = LibraryHelper.RequireUserId();
            var p = _presets.GetById(id);
            if (p == null || p.UserId != userId) return Result.Fail(LibraryHelper.NotFound);

            var packNames = _presets.GetPackNamesUsing(id);
            if (packNames.Count > 0 && !removeFromPacks)
                return Result.Fail("'" + p.Name + "' preseti silinemez: şu paketlerde kullanılıyor: " + string.Join(", ", packNames) + ". Paketlerden çıkarıp silmek için onaylayın.");

            try
            {
                LibraryHelper.InTransaction(trans =>
                {
                    _packs.DeleteItemsByPreset(id, userId, trans);
                    if (_presets.Delete(id, userId, trans) == 0)
                        throw new InvalidOperationException(LibraryHelper.NotFound);
                    _audit.Log(userId, "EFFECT_PRESET_DELETED", LibraryHelper.Cut("Preset silindi: " + p.Name + " (ID: " + id + ")"), trans);
                });
                return Result.Ok("Preset silindi.");
            }
            catch (Exception ex)
            {
                return Result.Fail("Preset silinirken veritabanı hatası oluştu, hiçbir şey silinmedi: " + ex.Message);
            }
        }
    }
}
