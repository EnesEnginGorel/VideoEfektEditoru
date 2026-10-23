using System.Globalization;
using MyProject.Engine.Render;

namespace MyProject.UI.Effects
{
    /// <summary>Efekt denemesinin (EffectTrial) sonucunu ağırlık hapının metnine çevirir; Shader editörü ve Efektlerim aynı metni kullanır.</summary>
    internal static class WeightText
    {
        private static readonly CultureInfo Turkish = new CultureInfo("tr-TR");   // ekranda ondalık virgül: "4,5"

        /// <summary>Hapın türü: "hafif" | "orta" | "ağır" | "çok ağır" | "hatalı".</summary>
        public static string Kind(EffectTrialResult trial)
        {
            return trial.Ok ? trial.Weight : "hatalı";
        }

        /// <summary>Hapın metni: "hafif · ~12 ms/kare 1080p", "hatalı · 2 hata", "çok ağır · önizleme kapalı".</summary>
        public static string For(EffectTrialResult trial)
        {
            if (!trial.Ok) return "hatalı · " + trial.Problems.Count + " hata";
            if (trial.Weight == "çok ağır") return "çok ağır · önizleme kapalı";
            return trial.Weight + " · ~" + FormatMs(trial.Estimated1080pMs) + " ms/kare 1080p";
        }

        /// <summary>10 ms ve üstü tam sayı, altı tek ondalık (virgüllü): "85", "4,5".</summary>
        private static string FormatMs(double ms)
        {
            return ms >= 10 ? ms.ToString("0", Turkish) : ms.ToString("0.0", Turkish);
        }
    }
}
