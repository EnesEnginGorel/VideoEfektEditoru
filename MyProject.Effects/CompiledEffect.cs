using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace MyProject.Effects
{
    /// <summary>
    /// Derlenmiş shader. İçinde TEK bir SKRuntimeShaderBuilder yaşar ve ömür boyu yeniden kullanılır.
    ///
    /// SkiaSharp 3.116.1 tuzağı: builder'ı dispose etmek bağlı SKRuntimeEffect'i de yok eder; efekt sonra kullanılırsa
    /// süreç AccessViolationException ile çöker (yakalanamaz). Bu yüzden builder yalnız burada, efektle birlikte dispose edilir;
    /// kare başına yalnız Build() çıktısı dispose edilir.
    /// </summary>
    public sealed class CompiledEffect : IDisposable
    {
        private SKRuntimeShaderBuilder _builder;
        private SKShader _imageShader;   // Children["image"] için en son verilen shader; yenisi atanınca eskisi dispose edilir
        private readonly HashSet<string> _uniforms;

        public SKRuntimeEffect Native { get; private set; }
        public IReadOnlyList<string> UniformNames { get; private set; }

        internal CompiledEffect(SKRuntimeEffect effect)
        {
            Native = effect;
            UniformNames = effect.Uniforms.ToList();
            _uniforms = new HashSet<string>(UniformNames);
            _builder = new SKRuntimeShaderBuilder(effect);
        }

        public bool HasUniform(string name) { return _uniforms.Contains(name); }

        /// <summary>Shader bildirmediyse atlar (Skia bildirilmemiş uniform'a atamayı hata sayar).</summary>
        internal void SetFloat(string name, float value)
        {
            if (_uniforms.Contains(name)) _builder.Uniforms[name] = value;
        }

        internal void SetFloats(string name, float[] value)
        {
            if (_uniforms.Contains(name)) _builder.Uniforms[name] = value;
        }

        /// <summary>image çocuğunu günceller; önceki shader burada dispose edilir.</summary>
        internal void SetImage(SKImage image)
        {
            SKShader next = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            _builder.Children["image"] = next;
            if (_imageShader != null) _imageShader.Dispose();
            _imageShader = next;
        }

        /// <summary>Çağıran, dönen shader'ı çizimden sonra dispose eder.</summary>
        internal SKShader Build()
        {
            return _builder.Build();
        }

        public void Dispose()
        {
            if (_builder == null) return;
            if (_imageShader != null) { _imageShader.Dispose(); _imageShader = null; }
            _builder.Dispose();   // bağlı SKRuntimeEffect'i de yok eder → Native'i ayrıca dispose ETME
            _builder = null;
            Native = null;
        }
    }
}
