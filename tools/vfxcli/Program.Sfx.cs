using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VfxCli
{
    // G76: kodla ses efekti alt komutu. "sfx list" kataloğu yazar; "sfx render" bir sesi WAV'a yazar (öğrenci dinlesin). İş mantığı MyProject.Engine\Audio\Sfx'te.
    internal static partial class Program
    {
        private const string SfxUsage = "vfxcli sfx list  |  vfxcli sfx render <tür> --out x.wav [--seed N] [--param ad=değer ...]";

        private static int CmdSfx(string[] rest)
        {
            if (rest.Length == 0) throw new UsageException("'sfx' için alt komut gerekir: list ya da render.", "örnek: " + SfxUsage);
            string sub = rest[0];
            if (sub == "list")
            {
                if (rest.Length > 1) throw new UsageException("'sfx list' argüman almaz.", "örnek: vfxcli sfx list");
                Console.Out.WriteLine(CommandRegistry.ListSfxJson());
                return 0;
            }
            if (sub != "render")
                throw new UsageException("Bilinmeyen sfx alt komutu: '" + sub + "'.", Closest(sub, new[] { "list", "render" }) != null ? "bunu mu demek istediniz: '" + Closest(sub, new[] { "list", "render" }) + "'?" : "geçerli: list, render");

            string kind = null, outPath = null;
            int seed = 1;
            var prms = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 1; i < rest.Length; i++)
            {
                string t = rest[i];
                if (t == "--out" || t == "--seed" || t == "--param")
                {
                    if (i + 1 >= rest.Length) throw new UsageException(t + " bir değer bekliyor.", "örnek: " + SfxUsage);
                    string v = rest[++i];
                    if (t == "--out") outPath = v;
                    else if (t == "--seed")
                    {
                        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) || seed < 1)
                            throw new UsageException("--seed pozitif tamsayı olmalı, verilen '" + v + "'.", "örnek: --seed 7");
                    }
                    else
                    {
                        int eq = v.IndexOf('=');
                        double num;
                        if (eq <= 0 || !double.TryParse(v.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                            throw new UsageException("--param 'ad=değer' biçiminde olmalı, verilen '" + v + "'.", "örnek: --param pitch=-3 --param durationMs=1200 (ondalık için nokta)");
                        prms[v.Substring(0, eq)] = num;
                    }
                }
                else if (t.StartsWith("--", StringComparison.Ordinal))
                {
                    string near = Closest(t.Substring(2), new[] { "out", "seed", "param" });
                    throw new UsageException("Bilinmeyen seçenek: " + t + ".", near != null ? "bunu mu demek istediniz: '--" + near + "'?" : "geçerli: --out, --seed, --param");
                }
                else if (kind == null) kind = t;
                else throw new UsageException("Fazla argüman: '" + t + "'.", "örnek: " + SfxUsage);
            }
            if (kind == null) throw new UsageException("Ses efekti türü verilmedi.", "türler: " + string.Join(", ", SfxLibrary.Codes));
            if (outPath == null) throw new UsageException("Gerekli seçenek eksik: --out.", "örnek: " + SfxUsage);

            EngineError bad = SfxLibrary.Validate(kind, prms, null);
            if (bad != null)
            {
                WriteErrors(new List<EngineError> { bad });
                return 1;
            }
            float[] samples = SfxLibrary.Render(kind, prms, seed);
            string dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            SfxFiles.WriteWav(outPath, samples);

            var resolved = SfxLibrary.Resolve(kind, prms);
            var po = new JObject();
            foreach (KeyValuePair<string, double> kv in resolved) po[kv.Key] = kv.Value == Math.Floor(kv.Value) ? (JToken)new JValue((long)kv.Value) : new JValue(kv.Value);
            var o = new JObject
            {
                ["ok"] = true, ["kind"] = kind, ["seed"] = seed, ["path"] = Path.GetFullPath(outPath),
                ["durationMs"] = (long)resolved["durationMs"], ["frames"] = samples.Length / 2, ["sampleRate"] = SfxLibrary.SampleRate, ["params"] = po
            };
            Console.Out.WriteLine(o.ToString(Formatting.Indented));
            return 0;
        }
    }
}
