using System.Globalization;
using MyProject.Engine.Render;

namespace MyProject.UI.Effects
{
    /// <summary>Efekt denemesinin (EffectTrial) sonucunu ağırlık hapının metnine çevirir; Shader editörü ve Efektlerim aynı metni kullanır.</summary>
    internal static class WeightText
    {
        private static CultureInfo Turkish { get { return UiText.Culture; } }   // ekranda ondalık ayracı dile göre: "4,5" / "4.5"

        /// <summary>Hapın türü: "hafif" | "orta" | "ağır" | "çok ağır" | "hatalı".</summary>
        public static string Kind(EffectTrialResult trial)
        {
            return trial.Ok ? trial.Weight : "hatalı";
        }

        /// <summary>Hapın metni: "hafif · ~12 ms/kare 1080p", "hatalı · 2 hata", "çok ağır · önizleme kapalı".</summary>
        public static string For(EffectTrialResult trial)
        {
            if (!trial.Ok) return UiText.F("effects.weightError", trial.Problems.Count);
            if (trial.Weight == "çok ağır") return UiText.T("effects.weightTooHeavy");
            return UiText.F("effects.weightEstimate", Name(trial.Weight), FormatMs(trial.Estimated1080pMs));
        }

        /// <summary>Motorun ağırlık sözcüğünü ekran diline çevirir (Kind kimlik olarak Türkçe kalır: hap rengi ona bakar).</summary>
        private static string Name(string weight)
        {
            if (weight == "hafif") return UiText.T("effects.weightLight");
            if (weight == "orta") return UiText.T("effects.weightMedium");
            if (weight == "ağır") return UiText.T("effects.weightHeavy");
            return weight;
        }

        /// <summary>10 ms ve üstü tam sayı, altı tek ondalık (virgüllü): "85", "4,5".</summary>
        private static string FormatMs(double ms)
        {
            return ms >= 10 ? ms.ToString("0", Turkish) : ms.ToString("0.0", Turkish);
        }
    }
}
