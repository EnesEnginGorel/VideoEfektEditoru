using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MyProject.Effects;

namespace MyProject.Engine.Render
{
    /// <summary>Önbellekteki bir kayıt: derlenmiş efekt ya da (derlenemediyse) satır numaralı hata metni.</summary>
    public sealed class CachedEffect
    {
        public CompiledEffect Effect { get; internal set; }
        /// <summary>Derleme hatasıysa "Satır 12: ..." metni; başarılıysa null.</summary>
        public string ErrorText { get; internal set; }
    }

    /// <summary>
    /// Derlenmiş efekt önbelleği. Shader derlemek pahalıdır (onlarca ms); aynı efekti her karede/her belge değişiminde
    /// yeniden derlemek önizlemeyi kasar. Anahtar = efekt başvurusu + SkSL metninin SHA-256'sı: kullanıcı efektin kodunu
    /// değiştirirse özet değişir ve yeni sürüm derlenir.
    ///
    /// Önbellek, içindeki CompiledEffect'lerin SAHİBİDİR (Dispose'ta hepsi bırakılır). CompiledEffect içindeki
    /// SKRuntimeShaderBuilder'ı erken dispose etmek SkiaSharp 3.116.1'de çökertir (CLAUDE.md), bu yüzden önbellek yaşarken
    /// hiçbir efekt dispose edilmez. Derleme HATASI da saklanır: bozuk efekt her karede yeniden derlenmez.
    /// Yalnız tek (render) iş parçacığından kullanılır.
    /// </summary>
    public sealed class EffectCache : IDisposable
    {
        private readonly Dictionary<string, CachedEffect> _entries = new Dictionary<string, CachedEffect>(StringComparer.Ordinal);
        private bool _disposed;

        /// <summary>Gerçek derleme sayısı (tanı/test için).</summary>
        public int CompileCount { get; private set; }

        public CachedEffect Get(string effectRef, EffectDescriptor descriptor)
        {
            if (_disposed) throw new ObjectDisposedException("EffectCache");
            string key = effectRef + "|" + Hash(descriptor.Sksl);
            CachedEffect entry;
            if (_entries.TryGetValue(key, out entry)) return entry;

            CompileCount++;
            CompileResult r = EffectCompiler.Compile(descriptor.Sksl);
            entry = new CachedEffect();
            if (r.Success) entry.Effect = r.Effect;
            else
            {
                var lines = new List<string>();
                foreach (CompileError e in r.Errors) lines.Add(e.ToString());
                entry.ErrorText = string.Join("; ", lines);
            }
            _entries[key] = entry;
            return entry;
        }

        // Aynı metin nesnesi için özet bir kez hesaplanır (50 öğeli belgede her Prepare'de SHA-256'yı yinelemeyelim);
        // efektin metni değişirse yeni bir string nesnesi gelir, dolayısıyla yeni özet hesaplanır.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, string> _hashes =
            new System.Runtime.CompilerServices.ConditionalWeakTable<string, string>();

        private string Hash(string text)
        {
            if (text == null) return Sha("");
            string h;
            if (_hashes.TryGetValue(text, out h)) return h;
            h = Sha(text);
            _hashes.Add(text, h);
            return h;
        }

        private static string Sha(string text)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (CachedEffect e in _entries.Values)
                if (e.Effect != null) e.Effect.Dispose();
            _entries.Clear();
        }
    }
}
