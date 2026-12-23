using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G95: "layer" verilmeyen placeOnBeats bayt bayt eskisi gibi mi? Taban (G95_baseline.txt) G95'ten ÖNCEKİ motorla alındı:
    //   $env:G95_DUMP="dosya.txt"; dotnet run --no-build --project tools\EngineSandbox
    // Her durum için komut çıktısı (JSON), geçmiş satırı ve belgenin SHA-256 özeti yazılır.
    internal static partial class Program
    {
        /// <summary>12 sn, 120 BPM (24 vuruş: 0, 500, … 11500) sahte müzikli videosuz proje. Ses klibi cl_1, effects izi trk_1.</summary>
        private static EditorSession G95Session(long projectMs = 12000, long periodMs = 500, string name = "g95")
        {
            string clip;
            return G46Session(projectMs, G46FakeAudio(name, projectMs + 100, 0.9, 0, periodMs), projectMs, out clip);
        }

        private static IEnumerable<KeyValuePair<string, string>> G95LegacyCases()
        {
            Func<string, string, KeyValuePair<string, string>> c = (name, json) => new KeyValuePair<string, string>(name, json);
            yield return c("her vuruş", "[{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\"}}]");
            foreach (int every in new[] { 1, 2, 4 })
                yield return c("every " + every, "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"shake\",\"every\":" + every + "}}");
            yield return c("accentsOnly", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"accentsOnly\":true}}");
            yield return c("minStrength", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"minStrength\":0.6}}");
            yield return c("aralık + ofset", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"fromMs\":2000,\"toMs\":8000,\"offsetMs\":120}}");
            yield return c("güce göre + ayarlar", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"shake\",\"every\":2,\"intensityByStrength\":true,\"intensity\":1.5,\"mix\":0.7,\"label\":\"S\",\"params\":{\"amplitude\":40},\"envelope\":{\"decayMs\":300}}}");
            yield return c("preset", "{\"command\":\"placeOnBeats\",\"args\":{\"preset\":{\"effect\":\"shake\",\"params\":{\"amplitude\":30},\"seed\":7,\"label\":\"P\"},\"every\":4,\"params\":{\"amplitude\":35}}}");
            yield return c("preset klibe", "{\"command\":\"placeOnBeats\",\"args\":{\"preset\":{\"effect\":\"shake\",\"clip\":\"cl_9\"},\"every\":4}}");
            yield return c("paket", "{\"command\":\"placeOnBeats\",\"args\":{\"pack\":{\"label\":\"K\",\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":60,\"seed\":5}]},\"every\":4,\"intensityByStrength\":true}}");
            yield return c("paket sonu taşar", "{\"command\":\"placeOnBeats\",\"args\":{\"pack\":{\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":900}]}}}");
            yield return c("ofset sonu taşar", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"offsetMs\":1200}}");
            yield return c("dolu yerler", "[{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"every\":4}},{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\"}}]");
            yield return c("iki kez", "[{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"every\":2}},{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"every\":2}}]");
            yield return c("sona kadar", "{\"command\":\"placeOnBeats\",\"args\":{\"preset\":{\"effect\":\"mono\",\"untilEnd\":true},\"every\":4}}");
            yield return c("vuruş yok", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"minStrength\":0.99}}");
            yield return c("kilitli iz", "[{\"command\":\"setTrack\",\"args\":{\"id\":\"trk_1\",\"locked\":true}},{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\"}}]");
            yield return c("güven düşük", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"minConfidence\":0.95}}");
            yield return c("mod yok", "{\"command\":\"placeOnBeats\",\"args\":{\"every\":2}}");
            yield return c("iki mod", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"preset\":{\"effect\":\"shake\"}}}");
            yield return c("every 3", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"every\":3}}");
            yield return c("ters aralık", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"fromMs\":5000,\"toMs\":1000}}");
            yield return c("bilinmeyen efekt", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flashh\"}}");
            yield return c("bilinmeyen parametre", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"params\":{\"yok\":1}}}");
            yield return c("bilinmeyen medya", "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"media\":\"md_7\"}}");
        }

        private static string G95LegacyDump()
        {
            _g46Dir = Path.Combine(_outDir, "G95L");
            Directory.CreateDirectory(_g46Dir);
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, string> one in G95LegacyCases()) G95DumpCase(sb, one.Key, G95Session(), one.Value);
            G95DumpCase(sb, "çok fazla vuruş", G95Session(250000, 500, "g95_uzun"), "{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\"}}");
            return sb.ToString();
        }

        private static void G95DumpCase(StringBuilder sb, string name, EditorSession s, string json)
        {
            CommandResult r = s.Execute(json);
            string folder = _g46Dir.Replace("\\", "\\\\");
            string doc = s.Document.ToJson().Replace(folder, "<klasör>").Replace("\r", "");
            string hash;
            using (SHA256 sha = SHA256.Create()) hash = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(doc)).Take(12).Select(b => b.ToString("x2")));
            sb.Append("### ").Append(name).Append('\n').Append(JObject.Parse(r.ToJson()).ToString(Newtonsoft.Json.Formatting.None).Replace(folder, "<klasör>")).Append('\n');
            sb.Append("geçmiş: ").Append(string.Join(" | ", s.History.Select(h => h.Label))).Append('\n');
            sb.Append("belge: ").Append(hash).Append(" · ").Append(s.Document.AllItems().Count()).Append(" efekt · ").Append(s.Document.Groups.Count).Append(" grup\n");
        }
    }
}
