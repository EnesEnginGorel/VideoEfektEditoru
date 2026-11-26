using System;
using System.Collections.Generic;
using System.Linq;

namespace MyProject.Effects
{
    /// <summary>
    /// G53: uygulamayla gelen (gömülü kaynak) klip arası geçişler: BuiltIn\Transitions\&lt;code&gt;.sksl.
    /// Efekt listesinden AYRIDIR: <see cref="BuiltInEffects.LoadAll"/> bu klasörü atlar; geçişler yalnız buradan gelir.
    /// </summary>
    public static class BuiltInTransitions
    {
        private const string ResourcePrefix = "MyProject.Effects.BuiltIn.Transitions.";
        private static readonly object Gate = new object();
        private static IReadOnlyList<BuiltInEffect> _all;

        /// <summary>Listede görünme sırası (öğrenci önce sakin olanları görür); listede olmayan dosya alfabetik sona eklenir.</summary>
        private static readonly string[] Order =
        {
            "fade", "dipblack", "dipwhite", "push", "slide", "wipe", "circle", "zoomin", "zoomout", "spin", "whip", "glitch", "paint", "shatter",
            // G52: shaders.com'dan taşınanlar (docs\LISANSLAR.md) — eski sıra aynı kalsın diye sona eklenir
            "sc_kapi", "sc_jaluzi", "sc_dilim", "sc_saat", "sc_halka", "sc_elmas", "sc_dama", "sc_blok", "sc_cubuk", "sc_gurultu", "sc_sayfa"
        };

        public static IReadOnlyList<BuiltInEffect> LoadAll()
        {
            if (_all != null) return _all;
            lock (Gate)
            {
                if (_all != null) return _all;
                var list = new List<BuiltInEffect>();
                var errors = new List<string>();
                var asm = typeof(BuiltInTransitions).Assembly;
                foreach (string res in asm.GetManifestResourceNames().OrderBy(n => n, StringComparer.Ordinal))
                {
                    if (!res.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !res.EndsWith(".sksl", StringComparison.Ordinal)) continue;
                    string file = res.Substring(ResourcePrefix.Length, res.Length - ResourcePrefix.Length - ".sksl".Length);
                    string sksl = BuiltInEffects.ReadResourceText("Transitions." + file + ".sksl");
                    DescriptorResult parsed = EffectDescriptor.Parse(sksl);
                    if (!parsed.Success)
                    {
                        errors.Add("Yerleşik geçiş '" + file + ".sksl' ayrıştırılamadı:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", parsed.Errors));
                        continue;
                    }
                    if (!parsed.Descriptor.IsTransition)
                    {
                        errors.Add("Yerleşik geçiş '" + file + ".sksl' üst bilgisinde \"kind\": \"transition\" yok.");
                        continue;
                    }
                    if (parsed.Descriptor.Meta.Code != file)
                    {
                        errors.Add("Yerleşik geçiş dosya adı ('" + file + "') ile üst bilgideki code ('" + parsed.Descriptor.Meta.Code + "') aynı olmalı.");
                        continue;
                    }
                    list.Add(new BuiltInEffect { Code = file, Sksl = sksl, Descriptor = parsed.Descriptor });
                }
                if (errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
                _all = list.OrderBy(e => { int i = Array.IndexOf(Order, e.Code); return i < 0 ? int.MaxValue : i; }).ThenBy(e => e.Code, StringComparer.Ordinal).ToList();
                return _all;
            }
        }
    }
}
