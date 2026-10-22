namespace MyProject.Entities
{
    public class PackItem
    {
        public int PackItemId { get; set; }
        public int PackId { get; set; }
        public int EffectPresetId { get; set; }
        // Paket başlangıcından itibaren gecikme (tamsayı ms)
        public int OffsetMs { get; set; }
        public int SortOrder { get; set; }
        public double Intensity { get; set; } = 1;
        // Efektin opaklığı: 0 = hiç etkisiz, 1 = tam etkili
        public double Mix { get; set; } = 1;
        // Rastgelelik tohumu (aynı tohum = aynı desen)
        public int Seed { get; set; }

        // Ekran için salt-veri alanlar (DAL JOIN ile doldurur, tabloda yok)
        public string PresetName { get; set; } = string.Empty;
        public string EffectName { get; set; } = string.Empty;

        public override string ToString() => string.IsNullOrEmpty(PresetName) ? EffectName : PresetName;
    }
}
