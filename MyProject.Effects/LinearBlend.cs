using System;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// Işık efektlerinin (blend add / screen) karışımını LİNEER ışık uzayında yapan küçük SkSL BLENDER'ları (Skia'nın Plus/Screen modunun yerine geçer).
    ///
    /// Neden lineer? Videodaki sayılar (0..1) "gamma kodlu"dur: ekran/göz ışığı kabaca c^2,2 ile gösterir. Gerçek ışık miktarı ise
    /// lineer değerdir ve ışıklar lineer uzayda toplanır; kodlu sayıları doğrudan toplamak orta tonları patlatır:
    ///   0,5 gri gerçekte ~0,21–0,25 ışıktır. İki tane 0,5 gri ışık = 0,25 + 0,25 = 0,5 ışık → ekranda ~0,70 (yumuşak parıltı).
    ///   Kodlu sayıları doğrudan toplarsak 0,5 + 0,5 = 1,0 olurdu: sert beyaz patlama.
    /// Adımlar: ikisini lineere aç → topla ya da screen yap → geri kodla.
    ///
    /// Eğri olarak sRGB'nin kare/karekök yaklaşımı kullanılır: lineer = kodlu², kodlu = √lineer (gerçek sRGB ~üs 2,2; orta tonlarda sapma ≤ 0,02).
    /// Neden tam sRGB değil? Ölçüldü (RenderSandbox 24): tam formül 1080p'de +55 ms, 3. derece polinom + √ zinciri +30 ms, kare/karekök ~10 ms.
    /// Ayrıca ² ve √ birbirinin TAM tersidir: ışık 0 iken kare bayt bayt aynı kalır (siyah ışık kareyi değiştirmez).
    ///
    /// Neden blender? İlk deneme ışığı ayrı yüzeye çizip iki görüntüyü okuyan bir shader'la karıştırıyordu: her image.eval ~15 ms.
    /// Blender (src = ışık efektinin rengi, dst = kare) hiçbir görüntü okumaz; yalnız aritmetik yapar.
    ///
    /// SkiaSharp 3.116.1 tuzağı: builder'ı dispose etmek bağlı SKRuntimeEffect'i de yok eder; bu sınıf builder'ları ömür boyu tutar,
    /// kare başına yalnız Build() çıktısı (SKBlender) dispose edilir.
    /// </summary>
    public sealed class LinearBlend : IDisposable
    {
        // src = ışık efektinin rengi (siyah zeminde ışık), dst = altta kalan kare; ikisi de kodlu, kare opak.
        // Op sayısı süreyi belirler (ölçüldü: ~1 ms / vektör işlemi, 1080p): bu yüzden en az işlem.
        //  - uMix karekökle (uMixRoot) ışığa çarpılır: (s·√mix)² = s²·mix, böylece kareleme ve mix tek adımda
        //  - src/dst için clamp yok: efekt çıktısı ve 8 bit kare zaten 0..1; taşan değeri depolama adımı kırpar
        private const string AddSksl = @"
uniform float uMixRoot;    // √(ışığın gücü): (s·√mix)² = s²·mix
half4 main(half4 src, half4 dst) {
    float3 s = float3(src.rgb) * uMixRoot;
    float3 d = float3(dst.rgb);
    return half4(half3(sqrt(d * d + s * s)), dst.a);   // lineer ışıklar toplanır (kodlu²), √ ile geri kodlanır; >1 depolamada kırpılır
}";

        // Mix = 1 (en sık durum): çarpma da yok, 4 işlem
        private const string AddFullSksl = @"
half4 main(half4 src, half4 dst) {
    float3 s = float3(src.rgb);
    float3 d = float3(dst.rgb);
    return half4(half3(sqrt(d * d + s * s)), dst.a);
}";

        private const string ScreenSksl = @"
uniform float uMixRoot;
half4 main(half4 src, half4 dst) {
    float3 s = float3(src.rgb) * uMixRoot;
    float3 d = float3(dst.rgb);
    return half4(half3(sqrt(1.0 - (1.0 - d * d) * (1.0 - s * s))), dst.a);   // screen: asla 1'i aşmaz
}";

        private SKRuntimeBlenderBuilder _add;
        private SKRuntimeBlenderBuilder _addFull;
        private SKRuntimeBlenderBuilder _screen;

        private static SKRuntimeBlenderBuilder Create(string sksl)
        {
            string error;
            SKRuntimeEffect effect = SKRuntimeEffect.CreateBlender(sksl, out error);
            if (effect == null) throw new InvalidOperationException("Lineer karışım blender'ı derlenemedi: " + error);
            return new SKRuntimeBlenderBuilder(effect);
        }

        /// <summary>Çağıran, dönen blender'ı çizimden sonra dispose eder.</summary>
        public SKBlender Build(bool screen, float mix)
        {
            SKRuntimeBlenderBuilder b;
            if (!screen && mix >= 1f) return RuntimeBuild.Blender(_addFull ?? (_addFull = Create(AddFullSksl)));
            if (screen) b = _screen ?? (_screen = Create(ScreenSksl));
            else b = _add ?? (_add = Create(AddSksl));
            b.Uniforms["uMixRoot"] = (float)Math.Sqrt(Math.Min(1f, Math.Max(0f, mix)));
            return RuntimeBuild.Blender(b);
        }

        public void Dispose()
        {
            if (_addFull != null) { _addFull.Dispose(); _addFull = null; }
            if (_add != null) { _add.Dispose(); _add = null; }   // bağlı SKRuntimeEffect'i de yok eder
            if (_screen != null) { _screen.Dispose(); _screen = null; }
        }
    }
}
