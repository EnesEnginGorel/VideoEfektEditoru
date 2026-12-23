using System;
using System.Reflection;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// SKRuntimeShaderBuilder.Build() / SKRuntimeBlenderBuilder.Build() yerine kullanılan GÜVENLİ kurucu (G89 çökmesi).
    ///
    /// SkiaSharp 3.116.1 hatası: Build(), uniform değerlerinin geçici bir kopyasını (SKData) çıkarır, Skia'ya yalnız ham adresini verir ve
    /// nesneyi canlı tutmaz. Çöp toplayıcı tam o anda çalışırsa kopya Skia onu alamadan silinir → silinmiş bellek kullanılır → yığın bozulur
    /// (0xC0000374 / AccessViolationException, yakalanamaz). Çökme çoğu zaman masum bir sonraki çizimde (DrawImage) görünür.
    /// Düzeltme: kopyayı biz çıkarırız ve native çağrı bitene kadar biz tutarız (using + GC.KeepAlive).
    ///
    /// SKData alan aşırı yüklemeler SkiaSharp'ta private olduğu için yansımayla bir kez bağlanır (kare başına maliyeti yok).
    /// SkiaSharp sürümü değişip imza kaybolursa sessizce hatalı yola dönülmez: açık hata verilir.
    /// </summary>
    public static class RuntimeBuild
    {
        private unsafe delegate SKShader MakeShader(SKRuntimeEffect effect, SKData uniforms, SKObject[] children, SKMatrix* localMatrix);
        private delegate SKBlender MakeBlender(SKRuntimeEffect effect, SKData uniforms, SKObject[] children);

        private static readonly MakeShader _shader = (MakeShader)Bind("ToShader", typeof(MakeShader), typeof(SKData), typeof(SKObject[]), typeof(SKMatrix).MakePointerType());
        private static readonly MakeBlender _blender = (MakeBlender)Bind("ToBlender", typeof(MakeBlender), typeof(SKData), typeof(SKObject[]));

        private static Delegate Bind(string name, Type type, params Type[] args)
        {
            MethodInfo m = typeof(SKRuntimeEffect).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, args, null);
            if (m == null)
                throw new MissingMethodException("SkiaSharp sürümü değişmiş: SKRuntimeEffect." + name + "(SKData, …) bulunamadı. Beklenen sürüm 3.116.1; "
                    + "yeni sürüm uniform verisini canlı tutuyorsa RuntimeBuild yerine Build() kullanılabilir.");
            return Delegate.CreateDelegate(type, m);
        }

        /// <summary>Çağıran, dönen shader'ı çizimden sonra dispose eder.</summary>
        public static unsafe SKShader Shader(SKRuntimeShaderBuilder b)
        {
            SKObject[] children = b.Children.ToArray();
            using (SKData uniforms = b.Uniforms.ToData())   // using: kopya native çağrı bitene kadar yaşar (Skia kendi referansını alır)
            {
                SKShader shader = _shader(b.Effect, uniforms, children, null);
                GC.KeepAlive(children);
                GC.KeepAlive(b);
                return shader;
            }
        }

        /// <summary>Çağıran, dönen blender'ı çizimden sonra dispose eder.</summary>
        public static SKBlender Blender(SKRuntimeBlenderBuilder b)
        {
            SKObject[] children = b.Children.ToArray();
            using (SKData uniforms = b.Uniforms.ToData())
            {
                SKBlender blender = _blender(b.Effect, uniforms, children);
                GC.KeepAlive(children);
                GC.KeepAlive(b);
                return blender;
            }
        }
    }
}
