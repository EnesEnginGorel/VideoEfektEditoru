using MyProject.Effects;
using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Sürüm yükseltme: Steps[k] = "k sürümünün JSON'unu k+1'e çeviren" işlev (indeks = kaynak sürüm; Steps[0] kullanılmaz).
    /// Parse önce yükseltir, sonra okur: eski dosyalar açılmaya devam eder. v3 gelince: CurrentSchemaVersion'ı 3 yap, Steps[2] ekle.
    /// </summary>
    public static class ProjectMigrations
    {
        public static readonly Func<JObject, JObject>[] Steps = { null, V1ToV2 };

        /// <summary>JSON'u güncel sürüme çıkarır. Sürüm eksik/yeni ise hata ekler ve null döner.</summary>
        internal static JObject Upgrade(JObject root, System.Collections.Generic.List<EngineError> errors)
        {
            JToken vt = root["schemaVersion"];
            if (vt == null || vt.Type == JTokenType.Null)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion, Msg.T("engine.project.theSchemaversionFieldIsMissing", "schemaVersion alanı eksik."),
                    Msg.T("engine.project.addSchemaversionAtTheTopOf", "dosyanın başına \"schemaVersion\": {0} ekleyin", ProjectDocument.CurrentSchemaVersion), "schemaVersion"));
                return null;
            }
            if (vt.Type != JTokenType.Integer)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion, Msg.T("engine.project.schemaversionMustBeAWholeNumber", "schemaVersion tamsayı olmalı, verilen {0}.", vt.ToString(Newtonsoft.Json.Formatting.None)),
                    Msg.T("engine.project.eGSchemaversion", "örn. \"schemaVersion\": {0}", ProjectDocument.CurrentSchemaVersion), "schemaVersion"));
                return null;
            }
            long v = (long)vt;
            if (v > ProjectDocument.CurrentSchemaVersion)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion,
                    Msg.T("engine.project.thisProjectWasSavedWithA", "Bu proje daha yeni bir sürümle kaydedilmiş (v{0}); bu sürüm v{1}'e kadar açabilir.", v, ProjectDocument.CurrentSchemaVersion),
                    Msg.T("engine.project.updateTheApplication", "uygulamayı güncelleyin"), "schemaVersion"));
                return null;
            }
            if (v < 1)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion, Msg.T("engine.project.schemaversionMustBe1OrHigher", "schemaVersion 1 ya da daha büyük olmalı, verilen {0}.", v), null, "schemaVersion"));
                return null;
            }
            while (v < ProjectDocument.CurrentSchemaVersion)
            {
                Func<JObject, JObject> step = (v < Steps.Length) ? Steps[v] : null;
                if (step == null)
                {
                    errors.Add(new EngineError(ErrorCodes.SchemaVersion, Msg.T("engine.project.noStepIsDefinedToUpgrade", "v{0} projesini yükseltecek adım tanımlı değil.", v), null, "schemaVersion"));
                    return null;
                }
                root = step(root);
                v++;
                root["schemaVersion"] = v;
            }
            return root;
        }

        /// <summary>
        /// v1 → v2: tek "media" nesnesi havuzun ilk öğesi (md_1) olur; listenin BAŞINA trk_v1 video izi ve medyayı baştan sona oynatan cl_1 klibi eklenir;
        /// effects iz(ler)i aynen ardından gelir. Tuval = medya boyutu (medya yoksa 1920x1080), kamera varsayılan.
        /// Bozuk alanlar düzeltilmez, olduğu gibi taşınır: Parse hatayı v2 yoluyla raporlar.
        /// </summary>
        private static JObject V1ToV2(JObject v1)
        {
            var v2 = new JObject();
            v2["schemaVersion"] = 2;
            v2["fps"] = v1["fps"] != null ? v1["fps"].DeepClone() : JValue.CreateNull();

            var mediaObj = v1["media"] as JObject;
            JToken width = mediaObj != null ? mediaObj["width"] : null;
            JToken height = mediaObj != null ? mediaObj["height"] : null;
            v2["canvas"] = new JObject
            {
                ["width"] = width != null && width.Type == JTokenType.Integer ? width.DeepClone() : new JValue(CanvasData.DefaultWidth),
                ["height"] = height != null && height.Type == JTokenType.Integer ? height.DeepClone() : new JValue(CanvasData.DefaultHeight),
                ["background"] = CanvasData.DefaultBackground
            };

            var media = new JArray();
            var tracks = new JArray();
            if (mediaObj != null)
            {
                var md = new JObject { ["id"] = "md_1", ["kind"] = "video" };
                foreach (string f in new[] { "path", "sourcePath", "durationMs", "width", "height" })
                    if (mediaObj[f] != null && mediaObj[f].Type != JTokenType.Null) md[f] = mediaObj[f].DeepClone();
                media.Add(md);   // hasAudio bilinmiyor: yazılmaz
                JToken dur = mediaObj["durationMs"];
                tracks.Add(new JObject
                {
                    ["id"] = "trk_v1",
                    ["kind"] = "video",
                    ["items"] = new JArray(new JObject
                    {
                        ["id"] = "cl_1",
                        ["media"] = "md_1",
                        ["startMs"] = 0,
                        ["inMs"] = 0,
                        ["outMs"] = dur != null ? dur.DeepClone() : JValue.CreateNull(),
                        ["speed"] = 1
                    })
                });
            }
            else if (v1["media"] != null && v1["media"].Type != JTokenType.Null)
                media = null;   // nesne değil: hatayı Parse versin
            v2["media"] = media != null ? (JToken)media : v1["media"].DeepClone();
            v2["camera"] = new JObject { ["x"] = 0.5, ["y"] = 0.5, ["zoom"] = 1, ["rotationDeg"] = 0, ["shake"] = new JObject { ["amp"] = 0, ["freq"] = 8, ["seed"] = 1 } };

            var oldTracks = v1["tracks"] as JArray;
            if (oldTracks != null) foreach (JToken t in oldTracks) tracks.Add(t.DeepClone());
            if (oldTracks != null || mediaObj != null) v2["tracks"] = tracks;
            else if (v1["tracks"] != null) v2["tracks"] = v1["tracks"].DeepClone();   // dizi değil ya da yok: hatayı Parse versin
            v2["groups"] = new JArray();
            v2["markers"] = v1["markers"] != null ? v1["markers"].DeepClone() : new JArray();

            var counters = v1["idCounters"] is JObject ? (JObject)v1["idCounters"].DeepClone() : new JObject();
            if (v1["idCounters"] != null && !(v1["idCounters"] is JObject)) v2["idCounters"] = v1["idCounters"].DeepClone();
            else
            {
                int one = mediaObj != null ? 1 : 0;
                counters["md"] = one;
                counters["cl"] = one;
                counters["tx"] = 0;
                counters["gr"] = 0;
                counters["trk"] = Math.Max(one, MaxTrackNumber(oldTracks));
                v2["idCounters"] = counters;
            }
            // v1'deki bilinmeyen alanlar taşınır (Parse uyarı versin)
            foreach (JProperty p in v1.Properties().Where(p => v2[p.Name] == null && p.Name != "media"))
                v2[p.Name] = p.Value.DeepClone();
            return v2;
        }

        private static int MaxTrackNumber(JArray tracks)
        {
            int max = 0;
            if (tracks == null) return max;
            var re = new Regex(@"^trk_[a-z]?(\d+)$");
            foreach (JToken t in tracks)
            {
                var id = t is JObject ? t["id"] as JValue : null;
                if (id == null || id.Type != JTokenType.String) continue;
                Match m = re.Match((string)id);
                int n;
                if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n)) max = Math.Max(max, n);
            }
            return max;
        }
    }
}
