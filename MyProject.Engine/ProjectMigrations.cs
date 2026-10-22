using System;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Sürüm yükseltme: Steps[k] = "k sürümünün JSON'unu k+1'e çeviren" işlev (indeks = kaynak sürüm).
    /// Şimdilik tek sürüm var (v1), liste boş. İleride v2 çıkınca: CurrentSchemaVersion'ı 2 yap, Steps[1] ekle;
    /// böylece eski v1 dosyaları açılmaya devam eder (Parse önce yükseltir, sonra okur).
    /// </summary>
    public static class ProjectMigrations
    {
        public static readonly Func<JObject, JObject>[] Steps = new Func<JObject, JObject>[0];

        /// <summary>JSON'u güncel sürüme çıkarır. Sürüm eksik/yeni ise hata ekler ve null döner.</summary>
        internal static JObject Upgrade(JObject root, System.Collections.Generic.List<EngineError> errors)
        {
            JToken vt = root["schemaVersion"];
            if (vt == null || vt.Type == JTokenType.Null)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion, "schemaVersion alanı eksik.",
                    "dosyanın başına \"schemaVersion\": " + ProjectDocument.CurrentSchemaVersion + " ekleyin", "schemaVersion"));
                return null;
            }
            if (vt.Type != JTokenType.Integer)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion, "schemaVersion tamsayı olmalı, verilen " + vt.ToString(Newtonsoft.Json.Formatting.None) + ".",
                    "örn. \"schemaVersion\": " + ProjectDocument.CurrentSchemaVersion, "schemaVersion"));
                return null;
            }
            long v = (long)vt;
            if (v > ProjectDocument.CurrentSchemaVersion)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion,
                    "Bu proje daha yeni bir sürümle kaydedilmiş (v" + v + "); bu sürüm v" + ProjectDocument.CurrentSchemaVersion + "'e kadar açabilir.",
                    "uygulamayı güncelleyin", "schemaVersion"));
                return null;
            }
            if (v < 1)
            {
                errors.Add(new EngineError(ErrorCodes.SchemaVersion, "schemaVersion 1 ya da daha büyük olmalı, verilen " + v + ".", null, "schemaVersion"));
                return null;
            }
            while (v < ProjectDocument.CurrentSchemaVersion)
            {
                Func<JObject, JObject> step = (v < Steps.Length) ? Steps[v] : null;
                if (step == null)
                {
                    errors.Add(new EngineError(ErrorCodes.SchemaVersion, "v" + v + " projesini yükseltecek adım tanımlı değil.", null, "schemaVersion"));
                    return null;
                }
                root = step(root);
                v++;
                root["schemaVersion"] = v;
            }
            return root;
        }
    }
}
