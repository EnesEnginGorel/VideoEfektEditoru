using System;

namespace MyProject.Entities
{
    public class EffectPreset
    {
        public int EffectPresetId { get; set; }
        public int UserId { get; set; }
        public int EffectDefinitionId { get; set; }
        public string Name { get; set; } = string.Empty;
        // {"schemaVersion":1,"params":{...},"envelope":{...}}
        public string ParamValuesJson { get; set; } = string.Empty;
        public bool IsPublic { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? UpdatedAt { get; set; }

        // Ekran için salt-veri alanlar (DAL JOIN ile doldurur, tabloda yok)
        public string EffectName { get; set; } = string.Empty;
        public string EffectCode { get; set; } = string.Empty;

        public override string ToString() => Name;
    }
}
