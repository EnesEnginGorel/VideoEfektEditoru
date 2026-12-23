using System;
using MyProject.Effects;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Maske şekli (rect / ellipse) için küçük SkSL: her piksel için "bölgenin ne kadarı içinde" (0..1) hesaplar.
    ///
    /// SDF (işaretli uzaklık) fikri: sd = pikselin şekil kenarına uzaklığı; NEGATİF = içeride, POZİTİF = dışarıda, 0 = tam kenar.
    ///   kapsama = 1 − smoothstep(−f, +f, sd)  → içerisi 1, dışarısı 0, kenarda f kadar yumuşak geçiş (feather).
    /// feather = 0 olsa bile en az 1 piksellik yumuşatma kalır (tırtıklı kenar olmasın). invert: 1 − kapsama.
    /// Koordinatlar "kutu yüksekliği" biriminde hesaplanır: daire (w=h değil, w'nin kutu genişliğine oranı) çarpıtılmaz.
    ///
    /// İki kullanım: (1) kapsama olarak (alfa) klibin katmanına DstIn ile uygulanır → klip yalnız bölgede görünür;
    /// (2) iki görüntüyü karıştırır: sonuç = mix(girdi, efektli, kapsama) → efekt yalnız bölgeye uygulanır.
    /// SkiaSharp 3.116.1 tuzağı: builder'ı dispose etmek bağlı SKRuntimeEffect'i de yok eder → bu sınıf ikisini ömür boyu tutar.
    /// </summary>
    internal sealed class MaskShaders : IDisposable
    {
        private const string Common = @"
uniform float3 uRow0;     // piksel → kutu pikseli dönüşümünün 1. satırı (ters matris)
uniform float3 uRow1;     // 2. satırı
uniform float2 uBox;      // kutunun piksel boyutu (efektte tuval, klipte klibin kendi kutusu)
uniform float4 uRect;     // merkez x, y ve boyut w, h (hepsi 0..1, kutuya oran)
uniform float uFeather;   // kenar yumuşaklığı (kutu yüksekliğine oran)
uniform float uEllipse;   // 1 = elips, 0 = dikdörtgen
uniform float uInvert;    // 1 = bölgenin DIŞI

float maskAt(float2 p) {
    float2 q = float2(dot(uRow0, float3(p, 1.0)), dot(uRow1, float3(p, 1.0)));
    float aspect = uBox.x / uBox.y;
    q = q / uBox.y;
    float2 c = float2(uRect.x * aspect, uRect.y);
    float2 hs = float2(uRect.z * aspect, uRect.w) * 0.5;
    float2 d = q - c;
    float sd;
    if (uEllipse > 0.5) {
        // elips: (merkeze uzaklık / yarıçap − 1) küçük yarıçapla çarpılır → kabaca piksel uzaklığı
        sd = (length(d / max(hs, float2(0.0001))) - 1.0) * min(hs.x, hs.y);
    } else {
        // dikdörtgen: kutunun dışına taşan kısmın uzunluğu (içeride negatif)
        float2 e = abs(d) - hs;
        sd = length(max(e, 0.0)) + min(max(e.x, e.y), 0.0);
    }
    float f = max(uFeather, 1.0 / uBox.y);
    float m = 1.0 - smoothstep(-f, f, sd);
    return uInvert > 0.5 ? 1.0 - m : m;
}";

        private const string CoverageMain = @"
half4 main(float2 p) {
    float m = maskAt(p);
    return half4(half(m), half(m), half(m), half(m));
}";

        private const string MixMain = @"
uniform shader origImg;
uniform shader fxImg;
half4 main(float2 p) {
    float m = maskAt(p);
    return mix(origImg.eval(p), fxImg.eval(p), half(m));
}";

        private SKRuntimeShaderBuilder _coverage;
        private SKRuntimeShaderBuilder _mix;
        private SKShader _origShader;
        private SKShader _fxShader;

        public MaskShaders()
        {
            _coverage = Create(Common + CoverageMain);
            _mix = Create(Common + MixMain);
        }

        private static SKRuntimeShaderBuilder Create(string sksl)
        {
            string error;
            SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(sksl, out error);
            if (effect == null) throw new InvalidOperationException("Maske shader'ı derlenemedi: " + error);
            return new SKRuntimeShaderBuilder(effect);
        }

        /// <summary>Maske parametreleri: shape, merkez/boyut, yumuşaklık, ters; inverse = piksel → kutu pikseli matrisi.</summary>
        public struct Params
        {
            public SKMatrix Inverse;
            public float BoxW, BoxH;
            public float X, Y, W, H, Feather;
            public bool Ellipse, Invert;
        }

        private static void SetCommon(SKRuntimeShaderBuilder b, Params p)
        {
            SKMatrix m = p.Inverse;
            b.Uniforms["uRow0"] = new float[] { m.ScaleX, m.SkewX, m.TransX };
            b.Uniforms["uRow1"] = new float[] { m.SkewY, m.ScaleY, m.TransY };
            b.Uniforms["uBox"] = new float[] { p.BoxW, p.BoxH };
            b.Uniforms["uRect"] = new float[] { p.X, p.Y, p.W, p.H };
            b.Uniforms["uFeather"] = p.Feather;
            b.Uniforms["uEllipse"] = p.Ellipse ? 1f : 0f;
            b.Uniforms["uInvert"] = p.Invert ? 1f : 0f;
        }

        /// <summary>layer'ın alfasını maske kapsamıyla çarpar (DstIn): bölge dışı şeffaflaşır.</summary>
        public void ApplyCoverage(RenderTarget layer, Params p)
        {
            SetCommon(_coverage, p);
            using (SKShader shader = RuntimeBuild.Shader(_coverage))
            using (var scope = layer.Draw())
            using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.DstIn })
            {
                scope.Canvas.DrawRect(new SKRect(0, 0, layer.Width, layer.Height), paint);
            }
        }

        /// <summary>dest = mix(orig, fx, maske). orig, fx, dest aynı boyutta ve üçü farklı bitmap olmalı.</summary>
        public void Mix(RenderTarget orig, RenderTarget fx, RenderTarget dest, Params p)
        {
            SetCommon(_mix, p);
            using (SKImage a = orig.Snapshot())
            using (SKImage b = fx.Snapshot())
            {
                // CompiledEffect.SetImage ile aynı kalıp: yeni çocuk atanır, eskisi ondan sonra dispose edilir
                SKShader sa = a.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
                SKShader sb = b.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
                _mix.Children["origImg"] = sa;
                _mix.Children["fxImg"] = sb;
                if (_origShader != null) _origShader.Dispose();
                if (_fxShader != null) _fxShader.Dispose();
                _origShader = sa;
                _fxShader = sb;
                using (SKShader shader = RuntimeBuild.Shader(_mix))
                using (var scope = dest.Draw())
                using (var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src })
                {
                    scope.Canvas.DrawRect(new SKRect(0, 0, dest.Width, dest.Height), paint);
                }
            }
        }

        /// <summary>Karıştırma çocuk shader'larını (önceki karelerin görüntülerine bağlı) bırakır; CPU'ya düşüşte çağrılır.</summary>
        public void ReleaseImages()
        {
            _mix.Children["origImg"] = null;
            _mix.Children["fxImg"] = null;
            if (_origShader != null) { _origShader.Dispose(); _origShader = null; }
            if (_fxShader != null) { _fxShader.Dispose(); _fxShader = null; }
        }

        public void Dispose()
        {
            if (_origShader != null) { _origShader.Dispose(); _origShader = null; }
            if (_fxShader != null) { _fxShader.Dispose(); _fxShader = null; }
            if (_coverage != null) { _coverage.Dispose(); _coverage = null; }
            if (_mix != null) { _mix.Dispose(); _mix = null; }
        }
    }
}
