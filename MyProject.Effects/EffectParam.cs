namespace MyProject.Effects
{
    /// <summary>Efektin kullanıcı parametresi (uniform satırındaki // @ işaretlerinden okunur).</summary>
    public sealed class EffectParam
    {
        public string Name { get; set; }
        public string Label { get; set; }
        /// <summary>"float" | "color"</summary>
        public string Type { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public double Default { get; set; }
        /// <summary>Yalnız color için "#RRGGBB".</summary>
        public string DefaultColor { get; set; }
        /// <summary>"px" (1080p pikseli; motor kare yüksekliği/1080 ile çarpar) ya da null.</summary>
        public string Unit { get; set; }
        public string Description { get; set; }
    }
}
