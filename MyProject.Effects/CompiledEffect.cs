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
    ///
    /// G58 — çok geçişli efekt ("// @pass" bölümleri): her geçişin KENDİ builder'ı vardır (geçiş başına tek builder, ömür boyu).
    /// Tek geçişli efektte aşağıdaki alanların hiçbiri kullanılmaz ve davranış eskisiyle aynıdır.
    /// Çok geçişlide Native/Build() SON geçişi (efektin çıktısını) gösterir; kullanıcı uniform'ları bildiren HER geçişe atanır.
    /// </summary>
    public sealed class CompiledEffect : IDisposable
    {
        private SKRuntimeShaderBuilder _builder;
        private SKShader _imageShader;   // Children["image"] için en son verilen shader; yenisi atanınca eskisi dispose edilir
        private readonly HashSet<string> _uniforms;
        private PassRuntime[] _passes;   // null = tek geçiş
        private readonly Dictionary<string, SKShader> _named = new Dictionary<string, SKShader>();   // G53: from / to çocukları
        private bool _disposed;

        /// <summary>Bir geçişin çalışma zamanı: efekt + tek builder + o anda bağlı çocuk shader'lar.</summary>
        private sealed class PassRuntime
        {
            public EffectPassSpec Spec;
            public SKRuntimeEffect Effect;
            public SKRuntimeShaderBuilder Builder;
            public HashSet<string> Uniforms;
            public HashSet<string> Children;
            public readonly Dictionary<string, SKShader> Bound = new Dictionary<string, SKShader>();
        }

        public SKRuntimeEffect Native { get; private set; }
        public IReadOnlyList<string> UniformNames { get; private set; }

        internal CompiledEffect(SKRuntimeEffect effect)
        {
            Native = effect;
            UniformNames = effect.Uniforms.ToList();
            _uniforms = new HashSet<string>(UniformNames);
            _builder = new SKRuntimeShaderBuilder(effect);
        }

        /// <summary>Çok geçişli efekt: specs[k] geçişinin derlenmiş efekti effects[k]'dir.</summary>
        internal CompiledEffect(IList<EffectPassSpec> specs, IList<SKRuntimeEffect> effects)
        {
            _passes = new PassRuntime[specs.Count];
            var all = new List<string>();
            for (int k = 0; k < specs.Count; k++)
            {
                var pr = new PassRuntime
                {
                    Spec = specs[k],
                    Effect = effects[k],
                    Uniforms = new HashSet<string>(effects[k].Uniforms),
                    Children = new HashSet<string>(effects[k].Children)
                };
                pr.Builder = new SKRuntimeShaderBuilder(effects[k]);
                _passes[k] = pr;
                foreach (string u in effects[k].Uniforms) if (!all.Contains(u)) all.Add(u);
            }
            Native = effects[effects.Count - 1];
            UniformNames = all;
            _uniforms = new HashSet<string>(all);
        }

        public bool HasUniform(string name) { return _uniforms.Contains(name); }

        /// <summary>true: "// @pass" bölümlerinden oluşan çok geçişli efekt.</summary>
        public bool IsMultiPass { get { return _passes != null; } }
        /// <summary>Geçiş sayısı (tek geçişli efekt = 1).</summary>
        public int PassCount { get { return _passes == null ? 1 : _passes.Length; } }
        /// <summary>k. geçişin tanımı (ad, ölçek, girdiler). Yalnız çok geçişli efektte.</summary>
        internal EffectPassSpec PassSpec(int k) { return _passes[k].Spec; }

        /// <summary>Shader bildirmediyse atlar (Skia bildirilmemiş uniform'a atamayı hata sayar).</summary>
        internal void SetFloat(string name, float value)
        {
            if (_passes != null)
            {
                foreach (PassRuntime pr in _passes) if (pr.Uniforms.Contains(name)) pr.Builder.Uniforms[name] = value;
                return;
            }
            if (_uniforms.Contains(name)) _builder.Uniforms[name] = value;
        }

        internal void SetFloats(string name, float[] value)
        {
            if (_passes != null)
            {
                foreach (PassRuntime pr in _passes) if (pr.Uniforms.Contains(name)) pr.Builder.Uniforms[name] = value;
                return;
            }
            if (_uniforms.Contains(name)) _builder.Uniforms[name] = value;
        }

        /// <summary>Yalnız k. geçişe uniform atar (her geçişin kendi uResolution / uPassScale değeri vardır).</summary>
        internal void SetPassFloat(int k, string name, float value)
        {
            if (_passes[k].Uniforms.Contains(name)) _passes[k].Builder.Uniforms[name] = value;
        }

        internal void SetPassFloats(int k, string name, float[] value)
        {
            if (_passes[k].Uniforms.Contains(name)) _passes[k].Builder.Uniforms[name] = value;
        }

        /// <summary>
        /// G53: tek geçişli shader'ın (geçiş dosyası) adlandırılmış çocuğunu (from / to) günceller; önceki shader burada dispose edilir.
        /// Boyutlar zaten aynı olduğundan (iki yüzey de karenin boyunda) ölçekleme yoktur: en yakın piksel, bayt bayt aynı okuma.
        /// Shader'ın bildirmediği çocuk sessizce atlanır.
        /// </summary>
        internal void SetNamedImage(string name, SKImage image)
        {
            if (_builder == null || !HasChild(name)) return;
            SKShader next = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            _builder.Children[name] = next;
            SKShader old;
            if (_named.TryGetValue(name, out old) && old != null) old.Dispose();
            _named[name] = next;
        }

        /// <summary>Tek geçişli shader bu adlı bir 'uniform shader' bildiriyor mu (geçiş: from, to)?</summary>
        public bool HasChild(string name)
        {
            if (Native == null) return false;
            foreach (string c in Native.Children) if (c == name) return true;
            return false;
        }

        /// <summary>image çocuğunu günceller; önceki shader burada dispose edilir.</summary>
        internal void SetImage(SKImage image)
        {
            SKShader next = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            _builder.Children["image"] = next;
            if (_imageShader != null) _imageShader.Dispose();
            _imageShader = next;
        }

        /// <summary>
        /// k. geçişin 'name' çocuğuna (image ya da girdi dokusu) bir görüntü bağlar. Görüntü (srcW x srcH) geçişin kendi çıktı
        /// boyutunda (passW x passH) OKUNUR gibi ölçeklenir: yazar hep kendi p'siyle okur (docs\EFEKT_YAZMA.md §14.2).
        /// Boyutlar aynıysa en yakın piksel (bayt bayt aynı), farklıysa doğrusal süzme (büyütürken yumuşak geçiş; küçültürken 2x2 ortalama).
        /// Geçişin bildirmediği çocuk atlanır.
        /// </summary>
        internal void BindPassChild(int k, string name, SKImage image, int srcW, int srcH, int passW, int passH)
        {
            PassRuntime pr = _passes[k];
            if (!pr.Children.Contains(name)) return;
            SKShader next;
            if (srcW == passW && srcH == passH)
                next = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            else
                next = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear),
                    SKMatrix.CreateScale((float)passW / srcW, (float)passH / srcH));
            pr.Builder.Children[name] = next;
            SKShader old;
            if (pr.Bound.TryGetValue(name, out old) && old != null) old.Dispose();
            pr.Bound[name] = next;
        }

        /// <summary>k. geçişin shader'ı; çağıran çizimden sonra dispose eder.</summary>
        internal SKShader BuildPass(int k)
        {
            return RuntimeBuild.Shader(_passes[k].Builder);
        }

        /// <summary>Çağıran, dönen shader'ı çizimden sonra dispose eder. Çok geçişlide SON geçiş (çocukları bağlanmış olmalı).</summary>
        internal SKShader Build()
        {
            if (_passes != null) return RuntimeBuild.Shader(_passes[_passes.Length - 1].Builder);
            return RuntimeBuild.Shader(_builder);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_passes != null)
            {
                foreach (PassRuntime pr in _passes)
                {
                    foreach (SKShader s in pr.Bound.Values) if (s != null) s.Dispose();
                    pr.Bound.Clear();
                    pr.Builder.Dispose();   // bağlı SKRuntimeEffect'i de yok eder → pr.Effect'i ayrıca dispose ETME
                }
                _passes = null;
                Native = null;
                return;
            }
            if (_builder == null) return;
            if (_imageShader != null) { _imageShader.Dispose(); _imageShader = null; }
            foreach (SKShader n in _named.Values) if (n != null) n.Dispose();
            _named.Clear();
            _builder.Dispose();   // bağlı SKRuntimeEffect'i de yok eder → Native'i ayrıca dispose ETME
            _builder = null;
            Native = null;
        }
    }
}
