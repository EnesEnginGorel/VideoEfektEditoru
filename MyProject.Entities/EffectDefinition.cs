using System;

namespace MyProject.Entities
{
    public class EffectDefinition
    {
        public int EffectDefinitionId { get; set; }
        // null ise sistemin yerleşik efekti, dolu ise kullanıcının kendi yazdığı efekt
        public int? UserId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = "Genel";
        public string Description { get; set; }
        // Efekt dosyasının tamamı (asıl kaynak)
        public string SkslCode { get; set; } = string.Empty;
        // SkslCode'dan türetilmiş önbellek (parametre listesi + zarf)
        public string DescriptorJson { get; set; }
        public bool IsBuiltIn { get; set; }
        public bool IsPublic { get; set; }
        public string SourceUrl { get; set; }
        public string License { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? UpdatedAt { get; set; }

        public override string ToString() => Name;
    }
}
