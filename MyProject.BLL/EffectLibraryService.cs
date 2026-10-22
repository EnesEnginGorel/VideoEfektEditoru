using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.DAL;
using MyProject.Effects;
using MyProject.Entities;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Efekt tanımları: uygulamayla gelen yerleşik efektlerin veritabanına eşitlenmesi ve kullanıcı efektleri.
    /// Efekt dosyası biçimi: docs\EFEKT_YAZMA.md. Sahiplik hem burada hem SQL'de (WHERE UserId) kontrol edilir.
    /// </summary>
    public class EffectLibraryService
    {
        private readonly EffectDefinitionRepository _effects = new EffectDefinitionRepository();
        private readonly EffectPresetRepository _presets = new EffectPresetRepository();
        private readonly PackRepository _packs = new PackRepository();
        private readonly AuditService _audit = new AuditService();

        /// <summary>
        /// Yerleşik efektleri (gömülü .sksl dosyaları) veritabanıyla eşitler. Oturum gerekmez (uygulama açılışında çalışır).
        /// Yalnız DEĞİŞEN satırlar yazılır. Dosyadan kalkmış efektin satırı silinmez: presetler ona bağlı olabilir.
        /// Data = eklenen + güncellenen efekt sayısı.
        /// </summary>
        public DataResult<int> SyncBuiltIns()
        {
            try
            {
                var builtIns = BuiltInEffects.LoadAll();
                int changed = 0;

                LibraryHelper.InTransaction(trans =>
                {
                    foreach (var b in builtIns)
                    {
                        var meta = b.Descriptor.Meta;
                        string json = b.Descriptor.ToJson();
                        var row = _effects.GetByCode(null, b.Code, trans);

                        if (row == null)
                        {
                            _effects.Insert(new EffectDefinition
                            {
                                UserId = null,
                                Code = b.Code,
                                Name = meta.Name,
                                Category = meta.Category,
                                Description = meta.Description,
                                SkslCode = b.Sksl,
                                DescriptorJson = json,
                                IsBuiltIn = true,
                                SourceUrl = meta.Source,
                                License = meta.License
                            }, trans);
                            changed++;
                        }
                        else if (row.Name != meta.Name || row.Category != meta.Category || row.Description != meta.Description
                                 || row.SkslCode != b.Sksl || row.DescriptorJson != json
                                 || row.SourceUrl != meta.Source || row.License != meta.License || !row.IsBuiltIn)
                        {
                            row.Name = meta.Name;
                            row.Category = meta.Category;
                            row.Description = meta.Description;
                            row.SkslCode = b.Sksl;
                            row.DescriptorJson = json;
                            row.SourceUrl = meta.Source;
                            row.License = meta.License;
                            _effects.Update(row, trans);
                            changed++;
                        }
                    }

                    if (changed > 0)
                        _audit.Log(null, "BUILTIN_EFFECTS_SYNCED", "Yerleşik efektler eşitlendi: " + changed + " efekt eklendi/güncellendi.", trans);
                });

                return DataResult<int>.Ok(changed, changed == 0 ? "Yerleşik efektler güncel." : changed + " yerleşik efekt eşitlendi.");
            }
            catch (Exception ex)
            {
                return DataResult<int>.Fail("Yerleşik efektler veritabanıyla eşitlenemedi: " + ex.Message);
            }
        }

        /// <summary>Yerleşik efektler + oturumdaki kullanıcının efektleri (Category, Name sıralı).</summary>
        public List<EffectDefinition> GetEffects()
        {
            int userId = LibraryHelper.RequireUserId();
            return _effects.GetVisibleTo(userId);
        }

        public DataResult<EffectDefinition> GetEffect(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var e = _effects.GetById(id);
            if (e == null || !IsVisible(e, userId))
                return DataResult<EffectDefinition>.Fail(LibraryHelper.NotFound);
            return DataResult<EffectDefinition>.Ok(e);
        }

        /// <summary>
        /// Kullanıcı efektini ekler (id null) ya da kendi efektini günceller. Dosya hem ayrıştırılır hem derlenir;
        /// tüm hatalar satır satır mesajda döner. Name/Category/Description/Code üst bilgiden alınır.
        /// </summary>
        public DataResult<EffectDefinition> SaveUserEffect(int? id, string sksl)
        {
            int userId = LibraryHelper.RequireUserId();

            // 1. Düzenlenecek kayıt: yerleşik değiştirilemez, başkasının kaydı görünmez
            EffectDefinition existing = null;
            if (id.HasValue)
            {
                existing = _effects.GetById(id.Value);
                if (existing != null && existing.IsBuiltIn)
                    return DataResult<EffectDefinition>.Fail("Yerleşik efektler değiştirilemez. Kendi sürümünüzü yazmak için farklı bir 'code' ile yeni efekt olarak kaydedin.");
                if (existing == null || existing.UserId != userId)
                    return DataResult<EffectDefinition>.Fail(LibraryHelper.NotFound);
            }

            // 2. Üst bilgi + parametreler
            if (string.IsNullOrWhiteSpace(sksl))
                return DataResult<EffectDefinition>.Fail("Efekt metni boş. Dosya /*{ ... }*/ üst bilgisiyle başlamalı (docs\\EFEKT_YAZMA.md).");
            var parsed = EffectDescriptor.Parse(sksl);
            if (!parsed.Success)
                return DataResult<EffectDefinition>.Fail("Efekt dosyası geçersiz:\n" + LibraryHelper.Bullets(parsed.Errors));
            var meta = parsed.Descriptor.Meta;

            // 3. Sütun uzunlukları (SQL sessizce kesmez, hata verir: önce dostça söyle)
            string lengthError = CheckLength("code", meta.Code, 60) ?? CheckLength("name", meta.Name, 100)
                                 ?? CheckLength("category", meta.Category, 40) ?? CheckLength("description", meta.Description, 500);
            if (lengthError != null) return DataResult<EffectDefinition>.Fail(lengthError);

            // 4. Aynı kullanıcıda aynı code (kendisi hariç)
            var sameCode = _effects.GetByCode(userId, meta.Code);
            if (sameCode != null && (!id.HasValue || sameCode.EffectDefinitionId != id.Value))
                return DataResult<EffectDefinition>.Fail("'" + meta.Code + "' kodlu bir efektiniz zaten var. Üst bilgideki \"code\" değerini değiştirin ya da var olanı güncelleyin.");

            // 5. Gerçek derleme (SkSL hataları "Satır N: ..." olarak gelir)
            var compiled = EffectCompiler.Compile(sksl);
            if (!compiled.Success)
                return DataResult<EffectDefinition>.Fail("Efekt derlenemedi:\n" + LibraryHelper.Bullets(compiled.Errors.Select(e => e.ToString())));
            compiled.Effect.Dispose();

            // 6. Yaz
            var row = existing ?? new EffectDefinition { UserId = userId, IsBuiltIn = false };
            row.Code = meta.Code;
            row.Name = meta.Name;
            row.Category = meta.Category;
            row.Description = meta.Description;
            row.SkslCode = parsed.Descriptor.Sksl;
            row.DescriptorJson = parsed.Descriptor.ToJson();
            row.SourceUrl = meta.Source;
            row.License = meta.License;

            try
            {
                int savedId;
                if (existing == null)
                {
                    savedId = _effects.Insert(row);
                    _audit.Log(userId, "EFFECT_CREATED", LibraryHelper.Cut("Efekt oluşturuldu: " + row.Code + " (ID: " + savedId + ")"));
                }
                else
                {
                    if (_effects.Update(row) == 0) return DataResult<EffectDefinition>.Fail(LibraryHelper.NotFound);
                    savedId = existing.EffectDefinitionId;
                    _audit.Log(userId, "EFFECT_UPDATED", LibraryHelper.Cut("Efekt güncellendi: " + row.Code + " (ID: " + savedId + ")"));
                }
                return DataResult<EffectDefinition>.Ok(_effects.GetById(savedId), "Efekt kaydedildi.");
            }
            catch (Exception ex)
            {
                return DataResult<EffectDefinition>.Fail("Efekt kaydedilirken veritabanı hatası oluştu: " + ex.Message);
            }
        }

        /// <summary>Bu efektten üretilmiş (kullanıcının kendi) presetlerin adları.</summary>
        public DataResult<List<string>> GetEffectUsage(int id)
        {
            int userId = LibraryHelper.RequireUserId();
            var e = _effects.GetById(id);
            if (e == null || !IsVisible(e, userId))
                return DataResult<List<string>>.Fail(LibraryHelper.NotFound);
            return DataResult<List<string>>.Ok(_effects.GetPresetNamesUsing(id, userId));
        }

        /// <summary>
        /// Kullanıcı efektini siler. Presetleri varsa deleteDependents=false iken hata verir (preset + paket adlarıyla);
        /// true iken TEK transaction'da sırayla: paket öğeleri → presetler → efekt. Yerleşik efekt silinemez.
        /// </summary>
        public Result DeleteUserEffect(int id, bool deleteDependents)
        {
            int userId = LibraryHelper.RequireUserId();
            var e = _effects.GetById(id);
            if (e != null && e.IsBuiltIn)
                return Result.Fail("Yerleşik efektler silinemez.");
            if (e == null || e.UserId != userId)
                return Result.Fail(LibraryHelper.NotFound);

            var presetIds = _presets.GetIdsByEffect(id, userId);
            var presetNames = _effects.GetPresetNamesUsing(id, userId);
            if (presetIds.Count > 0 && !deleteDependents)
            {
                var packNames = new List<string>();
                foreach (int pid in presetIds)
                    foreach (string n in _presets.GetPackNamesUsing(pid))
                        if (!packNames.Contains(n)) packNames.Add(n);

                string msg = "'" + e.Name + "' efekti silinemez: " + presetIds.Count + " preset bu efekti kullanıyor (" + string.Join(", ", presetNames) + ").";
                if (packNames.Count > 0) msg += " Bu presetler şu paketlerde yer alıyor: " + string.Join(", ", packNames) + ".";
                msg += " Bağlı presetlerle birlikte silmek için onaylayın.";
                return Result.Fail(msg);
            }

            try
            {
                LibraryHelper.InTransaction(trans =>
                {
                    foreach (int pid in presetIds)
                    {
                        _packs.DeleteItemsByPreset(pid, userId, trans);
                        _presets.Delete(pid, userId, trans);
                    }
                    if (_effects.Delete(id, userId, trans) == 0)
                        throw new InvalidOperationException(LibraryHelper.NotFound);
                    _audit.Log(userId, "EFFECT_DELETED",
                        LibraryHelper.Cut("Efekt silindi: " + e.Code + " (ID: " + id + "), birlikte silinen preset: " + presetIds.Count), trans);
                });
                return Result.Ok("Efekt silindi.");
            }
            catch (Exception ex)
            {
                return Result.Fail("Efekt silinirken veritabanı hatası oluştu, hiçbir şey silinmedi: " + ex.Message);
            }
        }

        private static bool IsVisible(EffectDefinition e, int userId)
        {
            return e.IsBuiltIn || e.UserId == userId;
        }

        private static string CheckLength(string field, string value, int max)
        {
            if (value != null && value.Length > max)
                return "Üst bilgideki '" + field + "' en çok " + max + " karakter olabilir (şu an " + value.Length + ").";
            return null;
        }
    }
}
