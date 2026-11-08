namespace MyProject.Effects
{
    /// <summary>Zincirdeki bir efektin bir kullanımı: hangi efekt, hangi ayarlarla, ne zaman başlıyor.</summary>
    public sealed class EffectInstance
    {
        public CompiledEffect Effect { get; set; }
        public EffectDescriptor Descriptor { get; set; }
        public PresetValues Values { get; set; }
        /// <summary>Efektin başladığı an (saniye, videonun zaman ekseninde).</summary>
        public double StartSeconds { get; set; }
        /// <summary>Şiddet çarpanı (uIntensity).</summary>
        public float Intensity { get; set; } = 1f;
        /// <summary>0..1: efekt çıktısı girdinin üstüne bu opaklıkla bindirilir (shader bilmez; motor yapar).</summary>
        public float Mix { get; set; } = 1f;
        /// <summary>uSeed. Kalıcı atama üst katmanın (Engine) işidir; burada yalnız kullanılır.</summary>
        public int Seed { get; set; }

        /// <summary>
        /// G57-B: kullanıcının seçtiği karışım modu (normal, screen, add, multiply, overlay, softlight, darken, lighten). null = efektin üst bilgisindeki sabit mod
        /// (eski çıktı bayt bayt aynı). Işık modları (add/screen) LİNEER uzayda, ötekiler Skia modlarıyla karışır.
        /// </summary>
        public string BlendOverride { get; set; }

        /// <summary>Aktif: 0 &lt;= (t - Start)*1000 &lt; zarfın toplam süresi.</summary>
        public bool IsActiveAt(double timeSeconds)
        {
            double ms = (timeSeconds - StartSeconds) * 1000.0;
            return ms >= 0 && ms < Values.Envelope.TotalMs;
        }
    }
}
