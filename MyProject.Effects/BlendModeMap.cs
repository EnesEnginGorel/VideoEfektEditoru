using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// Karışım modu adı → Skia modu (G57-B). Ad kümesi: normal, screen, add, multiply, overlay, softlight, darken, lighten.
    /// Gözle: add = alt + üst (parlar) · screen = 1−(1−a)(1−ü) (aydınlatır, 1'i aşmaz) · multiply = a·ü (karartır) ·
    /// overlay = koyuda çarp, açıkta ekran (kontrast) · softlight = overlay'in yumuşağı · darken/lighten = kanal başına küçük/büyük.
    /// add ve screen, ışık efektlerinde (ve katman karışımında) LinearBlend ile LİNEER uzayda yapılır; bu eşleme yalnız lineer kapalıyken
    /// ve ötekiler için kullanılır.
    /// </summary>
    public static class BlendModeMap
    {
        public static SKBlendMode Skia(string blend)
        {
            switch (blend)
            {
                case "add": return SKBlendMode.Plus;
                case "screen": return SKBlendMode.Screen;
                case "multiply": return SKBlendMode.Multiply;
                case "overlay": return SKBlendMode.Overlay;
                case "softlight": return SKBlendMode.SoftLight;
                case "darken": return SKBlendMode.Darken;
                case "lighten": return SKBlendMode.Lighten;
                default: return SKBlendMode.SrcOver;
            }
        }
    }
}
