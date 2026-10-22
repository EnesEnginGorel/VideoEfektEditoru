using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Efekt kodundan efekt tanımına (EffectDescriptor) ulaşma yolu. Engine DB bilmez; kaynak dışarıdan verilir.</summary>
    public interface IEffectSource
    {
        /// <summary>Bulunamazsa null.</summary>
        EffectDescriptor Resolve(string effectRef);
        IReadOnlyList<string> Codes { get; }
    }

    /// <summary>Uygulamayla gelen efektler: "shake", "flash", "rgbsplit".</summary>
    public sealed class BuiltInEffectSource : IEffectSource
    {
        private readonly Dictionary<string, EffectDescriptor> _byCode = new Dictionary<string, EffectDescriptor>(StringComparer.Ordinal);
        private readonly List<string> _codes = new List<string>();

        public BuiltInEffectSource()
        {
            foreach (BuiltInEffect e in BuiltInEffects.LoadAll())
            {
                _byCode[e.Code] = e.Descriptor;
                _codes.Add(e.Code);
            }
        }

        public EffectDescriptor Resolve(string effectRef)
        {
            EffectDescriptor d;
            return effectRef != null && _byCode.TryGetValue(effectRef, out d) ? d : null;
        }

        public IReadOnlyList<string> Codes { get { return _codes; } }
    }

    /// <summary>Kullanıcının kendi efektleri (ileride BLL verir): kodları "user/&lt;code&gt;".</summary>
    public sealed class UserEffectSource : IEffectSource
    {
        /// <summary>Değişmez anlık görüntü: sözlük + kod listesi birlikte değişir. Okuyan tek referansı alır, yarım durum görmez.</summary>
        private sealed class Snapshot
        {
            public readonly Dictionary<string, EffectDescriptor> ByCode = new Dictionary<string, EffectDescriptor>(StringComparer.Ordinal);
            public readonly List<string> Codes = new List<string>();

            public Snapshot(IEnumerable<EffectDescriptor> descriptors)
            {
                foreach (EffectDescriptor d in descriptors)
                {
                    string code = "user/" + d.Meta.Code;
                    if (ByCode.ContainsKey(code)) continue;
                    ByCode[code] = d;
                    Codes.Add(code);
                }
            }
        }

        private volatile Snapshot _snapshot;

        public UserEffectSource(IEnumerable<EffectDescriptor> descriptors)
        {
            _snapshot = new Snapshot(descriptors);
        }

        /// <summary>
        /// Efekt listesini yenisiyle değiştirir (kullanıcı yeni efekt kaydedince ya da kodunu değiştirince).
        /// Yeni anlık görüntü yanda kurulur, TEK referans atamasıyla yürürlüğe girer: önizleme iş parçacığı Resolve'u aynı anda
        /// çağırsa bile kilit gerekmez ve eski ya da yeni listeyi bütün olarak görür, yarım listeyi görmez.
        /// </summary>
        public void Replace(IEnumerable<EffectDescriptor> descriptors)
        {
            if (descriptors == null) throw new ArgumentNullException("descriptors");
            _snapshot = new Snapshot(descriptors);
        }

        public EffectDescriptor Resolve(string effectRef)
        {
            EffectDescriptor d;
            return effectRef != null && _snapshot.ByCode.TryGetValue(effectRef, out d) ? d : null;
        }

        public IReadOnlyList<string> Codes { get { return _snapshot.Codes; } }
    }

    /// <summary>Kaynakları sırayla arar (önce yerleşik, sonra kullanıcı gibi).</summary>
    public sealed class CompositeEffectSource : IEffectSource
    {
        private readonly IEffectSource[] _sources;

        public CompositeEffectSource(params IEffectSource[] sources)
        {
            _sources = sources ?? new IEffectSource[0];
        }

        public EffectDescriptor Resolve(string effectRef)
        {
            foreach (IEffectSource s in _sources)
            {
                EffectDescriptor d = s.Resolve(effectRef);
                if (d != null) return d;
            }
            return null;
        }

        public IReadOnlyList<string> Codes
        {
            get { return _sources.SelectMany(s => s.Codes).Distinct(StringComparer.Ordinal).ToList(); }
        }
    }

    public static class EffectCatalog
    {
        /// <summary>LLM'in "hangi efektler var?" sorusu: her efektin EffectDescriptor.ToJson()'u tek JSON dizisinde.</summary>
        public static string ToJson(IEffectSource source)
        {
            var arr = new JArray();
            foreach (string code in source.Codes)
            {
                EffectDescriptor d = source.Resolve(code);
                if (d == null) continue;
                var o = JObject.Parse(d.ToJson());
                // Belgedeki 'effect' alanında kullanılacak kod (kullanıcı efektlerinde "user/..." öneki)
                o["code"] = code;
                arr.Add(o);
            }
            return arr.ToString(Formatting.Indented);
        }
    }
}
