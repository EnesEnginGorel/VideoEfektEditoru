using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace MyProject.Effects
{
    public sealed class BuiltInEffect
    {
        public string Code { get; set; }
        public string Sksl { get; set; }
        public EffectDescriptor Descriptor { get; set; }
    }

    /// <summary>Uygulamayla gelen (gömülü kaynak) efektler. _prelude.sksl bir efekt DEĞİLDİR.</summary>
    public static class BuiltInEffects
    {
        private const string ResourcePrefix = "MyProject.Effects.BuiltIn.";
        private static readonly object Gate = new object();
        private static IReadOnlyList<BuiltInEffect> _all;

        public static IReadOnlyList<BuiltInEffect> LoadAll()
        {
            if (_all != null) return _all;
            lock (Gate)
            {
                if (_all != null) return _all;
                var list = new List<BuiltInEffect>();
                var errors = new List<string>();
                var asm = typeof(BuiltInEffects).Assembly;
                foreach (string res in asm.GetManifestResourceNames().OrderBy(n => n, StringComparer.Ordinal))
                {
                    if (!res.StartsWith(ResourcePrefix) || !res.EndsWith(".sksl")) continue;
                    string file = res.Substring(ResourcePrefix.Length, res.Length - ResourcePrefix.Length - ".sksl".Length);
                    if (file == "_prelude") continue;
                    if (file.StartsWith("Transitions.", StringComparison.Ordinal)) continue;   // G53: geçişler efekt değildir (BuiltInTransitions)

                    string sksl = ReadResourceText(file + ".sksl");
                    var parsed = EffectDescriptor.Parse(sksl);
                    if (!parsed.Success)
                    {
                        errors.Add("Yerleşik efekt '" + file + ".sksl' ayrıştırılamadı:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", parsed.Errors));
                        continue;
                    }
                    if (parsed.Descriptor.Meta.Code != file)
                    {
                        errors.Add("Yerleşik efekt dosya adı ('" + file + "') ile üst bilgideki code ('" + parsed.Descriptor.Meta.Code + "') aynı olmalı.");
                        continue;
                    }
                    list.Add(new BuiltInEffect { Code = file, Sksl = sksl, Descriptor = parsed.Descriptor });
                }
                if (errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
                _all = list;
                return _all;
            }
        }

        /// <summary>Gömülü bir BuiltIn dosyasını UTF-8 olarak okur (örn. "shake.sksl").</summary>
        internal static string ReadResourceText(string fileName)
        {
            var asm = typeof(BuiltInEffects).Assembly;
            using (Stream s = asm.GetManifestResourceStream(ResourcePrefix + fileName))
            {
                if (s == null) throw new FileNotFoundException("Gömülü kaynak bulunamadı: " + ResourcePrefix + fileName);
                using (var r = new StreamReader(s, new UTF8Encoding(false), true))
                    return r.ReadToEnd();
            }
        }
    }
}
