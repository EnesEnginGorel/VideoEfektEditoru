using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MyProject.Effects
{
    /// <summary>
    /// G59: uygulamayla gelen (gömülü kaynak) üreticiler: BuiltIn\Generators\&lt;code&gt;.sksl. Üretici = girdisi olmayan, görüntüyü formülle çizen shader.
    /// Efekt listesinden AYRIDIR: kaynak adı bilerek "MyProject.Effects.Generators." ile başlar (csproj'da LogicalName), böylece
    /// <see cref="BuiltInEffects.LoadAll"/> bunları görmez; üreticiler yalnız buradan gelir.
    /// </summary>
    public static class BuiltInGenerators
    {
        private const string ResourcePrefix = "MyProject.Effects.Generators.";
        private static readonly object Gate = new object();
        private static IReadOnlyList<BuiltInEffect> _all;

        /// <summary>Listede görünme sırası (arka plan olanlar önce, ışık katmanları sonda); listede olmayan dosya alfabetik sona eklenir.</summary>
        private static readonly string[] Order =
        {
            "gradient", "meshgrad", "pattern", "noise", "plasma", "aurora", "lensflare", "solid"
        };

        public static IReadOnlyList<BuiltInEffect> LoadAll()
        {
            if (_all != null) return _all;
            lock (Gate)
            {
                if (_all != null) return _all;
                var list = new List<BuiltInEffect>();
                var errors = new List<string>();
                var asm = typeof(BuiltInGenerators).Assembly;
                foreach (string res in asm.GetManifestResourceNames().OrderBy(n => n, StringComparer.Ordinal))
                {
                    if (!res.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !res.EndsWith(".sksl", StringComparison.Ordinal)) continue;
                    string file = res.Substring(ResourcePrefix.Length, res.Length - ResourcePrefix.Length - ".sksl".Length);
                    string sksl;
                    using (Stream s = asm.GetManifestResourceStream(res))
                    using (var r = new StreamReader(s, new UTF8Encoding(false), true))
                        sksl = r.ReadToEnd();
                    DescriptorResult parsed = EffectDescriptor.Parse(sksl);
                    if (!parsed.Success)
                    {
                        errors.Add("Yerleşik üretici '" + file + ".sksl' ayrıştırılamadı:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", parsed.Errors));
                        continue;
                    }
                    if (!parsed.Descriptor.IsGenerator)
                    {
                        errors.Add("Yerleşik üretici '" + file + ".sksl' üst bilgisinde \"kind\": \"generator\" yok.");
                        continue;
                    }
                    if (parsed.Descriptor.Meta.Code != file)
                    {
                        errors.Add("Yerleşik üretici dosya adı ('" + file + "') ile üst bilgideki code ('" + parsed.Descriptor.Meta.Code + "') aynı olmalı.");
                        continue;
                    }
                    list.Add(new BuiltInEffect { Code = file, Sksl = parsed.Descriptor.Sksl, Descriptor = parsed.Descriptor });
                }
                if (errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
                _all = list.OrderBy(e => { int i = Array.IndexOf(Order, e.Code); return i < 0 ? int.MaxValue : i; }).ThenBy(e => e.Code, StringComparer.Ordinal).ToList();
                return _all;
            }
        }
    }
}
