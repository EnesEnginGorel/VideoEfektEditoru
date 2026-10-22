namespace MyProject.Effects
{
    /// <summary>Efekt dosyasının /*{ ... }*/ üst bilgisi.</summary>
    public sealed class EffectMeta
    {
        public int SchemaVersion { get; set; } = 1;
        public string Code { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public string Blend { get; set; } = "normal";
        public string Source { get; set; }
        public string License { get; set; }
        public EnvelopeSpec Envelope { get; set; }
    }
}
