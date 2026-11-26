namespace MyProject.Effects
{
    /// <summary>Efekt dosyasının /*{ ... }*/ üst bilgisi.</summary>
    public sealed class EffectMeta
    {
        /// <summary>G53: "kind" değeri: geçiş dosyası. Yoksa (null) dosya klasik efekttir.</summary>
        public const string TransitionKind = "transition";
        /// <summary>G53: geçişin varsayılan ilerleme eğrisi (yavaş başlar, ortada hızlanır, yavaş biter).</summary>
        public const string DefaultTransitionCurve = "inOutCubic";
        /// <summary>G59: "kind" değeri: üretici dosyası (girdisiz, kendi görüntüsünü formülle çizen katman). docs\EFEKT_YAZMA.md §17.</summary>
        public const string GeneratorKind = "generator";

        public int SchemaVersion { get; set; } = 1;
        public string Code { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Description { get; set; }
        public string Blend { get; set; } = "normal";
        public string Source { get; set; }
        public string License { get; set; }
        public EnvelopeSpec Envelope { get; set; }
        /// <summary>G53: null = klasik efekt; "transition" = iki girdili (from, to) klip arası geçiş. docs\EFEKT_YAZMA.md §15.</summary>
        public string Kind { get; set; }
        /// <summary>G53: yalnız geçişte: varsayılan süre (ms).</summary>
        public int DurationMs { get; set; }
        /// <summary>G53: yalnız geçişte: ilerlemeye (0→1) motorun uyguladığı eğri (Easing adı ya da cubic-bezier).</summary>
        public string TransitionCurve { get; set; } = DefaultTransitionCurve;
    }
}
