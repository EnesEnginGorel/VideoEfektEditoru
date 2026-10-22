using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.UI.Packs;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>Kütüphanedeki bir preset, editörün anlayacağı biçimde: efekt başvurusu + parametre + zarf.</summary>
    public sealed class PresetChoice
    {
        public int PresetId;
        public string Name;
        /// <summary>"shake" ya da "user/&lt;code&gt;".</summary>
        public string EffectRef;
        public JObject Params;
        public JObject Envelope;

        public override string ToString() { return Name + " · " + EffectRef; }
    }

    /// <summary>Kütüphanedeki bir paket (kart için özet): kaç öğe, ne kadar sürer.</summary>
    public sealed class PackChoice
    {
        public int PackId;
        public string Name;
        public int ItemCount;
        /// <summary>Paketin başından en geç biten öğenin bitişine kadar süre (ms).</summary>
        public long TotalMs;

        public override string ToString() { return Name; }
    }

    /// <summary>Editör ile kütüphane (veritabanı) arasındaki köprü. Formlar yalnız bunu bilir; sandbox sahte sürümünü verir.</summary>
    public interface IEditorLibrary
    {
        IList<PresetChoice> GetPresets();
        DataResult<EffectPreset> SaveItemAsPreset(EffectItem item, string name);
        IList<PackChoice> GetPacks();
        /// <summary>placePack komutunun argümanları, atMs HARİÇ (çağıran ekler): {"sourcePackId":..,"items":[..]}.</summary>
        DataResult<JObject> GetPackPlacement(int packId);
        /// <summary>"shake" ya da "user/&lt;code&gt;" başvurusunun efekt satırı (kodu/kimliği için); yoksa null.</summary>
        EffectDefinition FindEffect(string effectRef);
    }

    /// <summary>Gerçek köprü: BLL servisleriyle konuşur (UI'da SQL/DAL yok).</summary>
    public sealed class BllEditorLibrary : IEditorLibrary
    {
        private readonly EffectPresetService _presets = new EffectPresetService();
        private readonly EffectLibraryService _effects = new EffectLibraryService();
        private readonly PackService _packs = new PackService();

        public EffectDefinition FindEffect(string effectRef)
        {
            return _effects.GetEffects().FirstOrDefault(d => RefOf(d) == effectRef);
        }

        public IList<PackChoice> GetPacks()
        {
            var result = new List<PackChoice>();
            List<EffectPreset> allPresets = _presets.GetPresets();
            foreach (Pack p in _packs.GetPacks())
            {
                long total = 0;
                DataResult<Pack> full = _packs.GetPack(p.PackId);
                if (full.Success)
                {
                    var pairs = new List<KeyValuePair<int, string>>();
                    foreach (PackItem item in full.Data.Items)
                    {
                        EffectPreset preset = allPresets.FirstOrDefault(x => x.EffectPresetId == item.EffectPresetId);
                        pairs.Add(new KeyValuePair<int, string>(item.OffsetMs, preset != null ? preset.ParamValuesJson : null));
                    }
                    total = PackTiming.TotalMs(pairs);
                }
                result.Add(new PackChoice { PackId = p.PackId, Name = p.Name, ItemCount = p.ItemCount, TotalMs = total });
            }
            return result;
        }

        public DataResult<JObject> GetPackPlacement(int packId)
        {
            DataResult<string> json = _packs.GetPackPlacementJson(packId);
            if (!json.Success) return DataResult<JObject>.Fail(json.Message);
            try { return DataResult<JObject>.Ok(JObject.Parse(json.Data)); }
            catch (Exception ex) { return DataResult<JObject>.Fail("Paket yerleşimi okunamadı: " + ex.Message); }
        }

        public IList<PresetChoice> GetPresets()
        {
            var result = new List<PresetChoice>();
            List<EffectDefinition> defs = _effects.GetEffects();
            foreach (EffectPreset p in _presets.GetPresets())
            {
                EffectDefinition def = defs.FirstOrDefault(d => d.EffectDefinitionId == p.EffectDefinitionId);
                if (def == null) continue;
                JObject values;
                try { values = JObject.Parse(p.ParamValuesJson); }
                catch (Exception) { continue; } // bozuk satır editörü bozmasın
                result.Add(new PresetChoice
                {
                    PresetId = p.EffectPresetId,
                    Name = p.Name,
                    EffectRef = RefOf(def),
                    Params = values["params"] as JObject ?? new JObject(),
                    Envelope = values["envelope"] as JObject
                });
            }
            return result;
        }

        public DataResult<EffectPreset> SaveItemAsPreset(EffectItem item, string name)
        {
            if (item == null) return DataResult<EffectPreset>.Fail("Kaydedilecek efekt öğesi yok.");
            List<EffectDefinition> defs = _effects.GetEffects();
            EffectDefinition def = defs.FirstOrDefault(d => RefOf(d) == item.Effect);
            if (def == null)
                return DataResult<EffectPreset>.Fail("'" + item.Effect + "' efekti kütüphanede bulunamadı. Silinmiş bir kullanıcı efekti olabilir; yerleşik efektler: "
                    + string.Join(", ", defs.Where(d => d.UserId == null).Select(d => d.Code)) + ".");

            // Preset = efekt + parametre + zarf. Şiddet/karışım/tohum/başlangıç paket öğesinin alanıdır, presete girmez.
            var values = new JObject
            {
                ["schemaVersion"] = 1,
                ["params"] = (JObject)item.Params.DeepClone(),
                ["envelope"] = new JObject
                {
                    ["attackMs"] = item.Envelope.AttackMs,
                    ["holdMs"] = item.Envelope.HoldMs,
                    ["decayMs"] = item.Envelope.DecayMs,
                    ["curve"] = item.Envelope.Curve
                }
            };
            return _presets.SavePreset(new EffectPreset
            {
                Name = name,
                EffectDefinitionId = def.EffectDefinitionId,
                ParamValuesJson = values.ToString()
            });
        }

        /// <summary>Yerleşik efekt "shake"; kullanıcınınki "user/&lt;code&gt;".</summary>
        private static string RefOf(EffectDefinition d)
        {
            return d.UserId == null ? d.Code : "user/" + d.Code;
        }
    }
}
