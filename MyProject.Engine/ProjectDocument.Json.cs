using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Video;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // JSON yazma/okuma. Alan sırası ve sayı biçimi sabittir: aynı belge → bayt bayt aynı JSON.
    public sealed partial class ProjectDocument
    {
        private static readonly Regex FxId = new Regex(@"^fx_(\d+)$", RegexOptions.Compiled);
        private static readonly Regex MkId = new Regex(@"^mk_(\d+)$", RegexOptions.Compiled);

        public string ToJson()
        {
            var root = new JObject();
            root["schemaVersion"] = SchemaVersion;
            root["fps"] = Fps;
            if (Media == null) root["media"] = JValue.CreateNull();
            else
                root["media"] = new JObject
                {
                    ["path"] = Media.Path,
                    ["sourcePath"] = Media.SourcePath == null ? JValue.CreateNull() : new JValue(Media.SourcePath),
                    ["durationMs"] = Media.DurationMs,
                    ["width"] = Media.Width,
                    ["height"] = Media.Height
                };

            var tracks = new JArray();
            foreach (Track t in Tracks)
            {
                var items = new JArray();
                foreach (EffectItem i in t.Items)
                {
                    var o = new JObject();
                    o["id"] = i.Id;
                    o["effect"] = i.Effect;
                    o["label"] = i.Label == null ? JValue.CreateNull() : new JValue(i.Label);
                    o["startMs"] = i.StartMs;
                    o["seed"] = i.Seed;
                    o["intensity"] = Suggest.NumToken(i.Intensity);
                    o["mix"] = Suggest.NumToken(i.Mix);
                    o["params"] = i.Params == null ? new JObject() : (JObject)i.Params.DeepClone();
                    o["envelope"] = new JObject
                    {
                        ["attackMs"] = i.Envelope.AttackMs,
                        ["holdMs"] = i.Envelope.HoldMs,
                        ["decayMs"] = i.Envelope.DecayMs,
                        ["curve"] = i.Envelope.Curve
                    };
                    o["sourcePackId"] = i.SourcePackId.HasValue ? new JValue(i.SourcePackId.Value) : JValue.CreateNull();
                    items.Add(o);
                }
                tracks.Add(new JObject { ["id"] = t.Id, ["kind"] = t.Kind, ["items"] = items });
            }
            root["tracks"] = tracks;

            var markers = new JArray();
            foreach (Marker m in Markers)
                markers.Add(new JObject
                {
                    ["id"] = m.Id,
                    ["atMs"] = m.AtMs,
                    ["label"] = m.Label == null ? JValue.CreateNull() : new JValue(m.Label)
                });
            root["markers"] = markers;

            // Sayaçlar: önce fx, mk; diğerleri (ileride) sıralı
            var counters = new JObject();
            foreach (string key in new[] { "fx", "mk" })
            {
                int n;
                IdCounters.TryGetValue(key, out n);
                counters[key] = n;
            }
            foreach (var kv in IdCounters.Where(k => k.Key != "fx" && k.Key != "mk").OrderBy(k => k.Key, StringComparer.Ordinal))
                counters[kv.Key] = kv.Value;
            root["idCounters"] = counters;

            return root.ToString(Formatting.Indented);
        }

        // ------------------------------------------------------------------ Okuma

        public static ProjectLoadResult Parse(string json)
        {
            var result = new ProjectLoadResult();
            JObject root;
            try
            {
                using (var sr = new StringReader(json ?? ""))
                using (var jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
                    root = JObject.Load(jr);
            }
            catch (JsonReaderException ex)
            {
                result.Errors.Add(new EngineError(ErrorCodes.InvalidJson,
                    "Proje geçerli JSON değil (satır " + ex.LineNumber + ", konum " + ex.LinePosition + "): " + ex.Message,
                    "virgül, tırnak ve parantezleri kontrol edin", "line " + ex.LineNumber + ", position " + ex.LinePosition));
                return result;
            }

            root = ProjectMigrations.Upgrade(root, result.Errors);
            if (root == null) return result;

            var doc = new ProjectDocument { SchemaVersion = ProjectDocument.CurrentSchemaVersion };
            var errs = result.Errors;

            var known = new HashSet<string> { "schemaVersion", "fps", "media", "tracks", "markers", "idCounters" };
            foreach (var p in root.Properties())
                if (!known.Contains(p.Name)) result.Warnings.Add("Bilinmeyen alan yok sayıldı: '" + p.Name + "'.");

            // fps
            string fpsText;
            if (ReadString(root, "fps", "fps", errs, true, out fpsText) && fpsText != null)
            {
                FrameRate rate;
                if (!FrameRate.TryParse(fpsText, out rate) || !rate.IsValid)
                    errs.Add(new EngineError(ErrorCodes.InvalidValue, "fps anlaşılamadı: \"" + fpsText + "\".", "örn. \"30/1\" ya da \"30000/1001\"", "fps"));
                else doc.Fps = rate.ToString();
            }

            // media
            JToken mediaToken = root["media"];
            if (mediaToken != null && mediaToken.Type != JTokenType.Null)
            {
                var mo = mediaToken as JObject;
                if (mo == null) errs.Add(new EngineError(ErrorCodes.BadType, "'media' nesne ya da null olmalı.", null, "media"));
                else
                {
                    var m = new MediaRef();
                    string path, sourcePath;
                    long dur, w, h;
                    if (ReadString(mo, "path", "media.path", errs, true, out path)) m.Path = path;
                    // İsteğe bağlı: eski dosyalarda yok → null (şema sürümü değişmez)
                    if (ReadString(mo, "sourcePath", "media.sourcePath", errs, false, out sourcePath)) m.SourcePath = string.IsNullOrEmpty(sourcePath) ? null : sourcePath;
                    if (ReadLong(mo, "durationMs", "media.durationMs", errs, true, 1, out dur)) m.DurationMs = dur;
                    if (ReadLong(mo, "width", "media.width", errs, true, 2, out w)) m.Width = (int)w;
                    if (ReadLong(mo, "height", "media.height", errs, true, 2, out h)) m.Height = (int)h;
                    doc.Media = m;
                }
            }

            // tracks
            var allIds = new HashSet<string>(StringComparer.Ordinal);
            var maxNumber = new Dictionary<string, int> { { "fx", 0 }, { "mk", 0 } };
            var tracksArr = root["tracks"] as JArray;
            if (tracksArr == null)
                errs.Add(new EngineError(root["tracks"] == null ? ErrorCodes.MissingArg : ErrorCodes.BadType, "'tracks' dizisi eksik ya da dizi değil.", "en az bir \"effects\" izi gerekir", "tracks"));
            else
            {
                for (int ti = 0; ti < tracksArr.Count; ti++)
                {
                    string tp = "tracks[" + ti + "]";
                    var to = tracksArr[ti] as JObject;
                    if (to == null) { errs.Add(new EngineError(ErrorCodes.BadType, "'" + tp + "' nesne olmalı.", null, tp)); continue; }
                    var track = new Track();
                    string tid, kind;
                    if (ReadString(to, "id", tp + ".id", errs, true, out tid)) { track.Id = tid; CheckUnique(allIds, tid, tp + ".id", errs); }
                    if (ReadString(to, "kind", tp + ".kind", errs, true, out kind))
                    {
                        track.Kind = kind;
                        if (kind != EffectsKind)
                            errs.Add(new EngineError(ErrorCodes.InvalidValue, "Bilinmeyen iz türü: '" + kind + "'.", "geçerli türler: " + EffectsKind, tp + ".kind"));
                    }
                    var itemsArr = to["items"] as JArray;
                    if (itemsArr == null)
                        errs.Add(new EngineError(ErrorCodes.MissingArg, "'" + tp + ".items' dizisi eksik.", null, tp + ".items"));
                    else
                        for (int ii = 0; ii < itemsArr.Count; ii++)
                        {
                            var item = ReadItem(itemsArr[ii], tp + ".items[" + ii + "]", errs, allIds, maxNumber);
                            if (item != null) track.Items.Add(item);
                        }
                    doc.Tracks.Add(track);
                }
                if (doc.Tracks.Count(t => t.Kind == EffectsKind) == 0 && errs.Count == 0)
                    errs.Add(new EngineError(ErrorCodes.InvalidValue, "Belgede \"effects\" türünde iz yok.", "tracks içine {\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[]} ekleyin", "tracks"));
            }

            // markers
            var markersArr = root["markers"] as JArray;
            if (root["markers"] != null && markersArr == null)
                errs.Add(new EngineError(ErrorCodes.BadType, "'markers' dizi olmalı.", null, "markers"));
            else if (markersArr != null)
                for (int mi = 0; mi < markersArr.Count; mi++)
                {
                    string mp = "markers[" + mi + "]";
                    var mo = markersArr[mi] as JObject;
                    if (mo == null) { errs.Add(new EngineError(ErrorCodes.BadType, "'" + mp + "' nesne olmalı.", null, mp)); continue; }
                    var marker = new Marker();
                    string id, label;
                    long at;
                    if (ReadString(mo, "id", mp + ".id", errs, true, out id))
                    {
                        marker.Id = id;
                        CheckId(id, MkId, "mk", mp + ".id", errs, allIds, maxNumber);
                    }
                    if (ReadLong(mo, "atMs", mp + ".atMs", errs, true, 0, out at)) marker.AtMs = at;
                    if (ReadString(mo, "label", mp + ".label", errs, false, out label)) marker.Label = label;
                    doc.Markers.Add(marker);
                }

            // idCounters: elle düzenlenmiş dosyada belgedeki en büyük numaradan küçükse yükselt
            var countersObj = root["idCounters"] as JObject;
            if (root["idCounters"] != null && countersObj == null)
                errs.Add(new EngineError(ErrorCodes.BadType, "'idCounters' nesne olmalı.", null, "idCounters"));
            foreach (string prefix in new[] { "fx", "mk" })
            {
                long n = 0;
                if (countersObj != null && countersObj[prefix] != null)
                    ReadLong(countersObj, prefix, "idCounters." + prefix, errs, false, 0, out n);
                doc.IdCounters[prefix] = (int)Math.Max(n, maxNumber[prefix]);
            }
            if (countersObj != null)
                foreach (var p in countersObj.Properties().Where(p => p.Name != "fx" && p.Name != "mk"))
                {
                    long n;
                    if (ReadLong(countersObj, p.Name, "idCounters." + p.Name, errs, false, 0, out n)) doc.IdCounters[p.Name] = (int)n;
                }

            if (errs.Count == 0) result.Document = doc;
            return result;
        }

        private static EffectItem ReadItem(JToken token, string path, List<EngineError> errs, HashSet<string> allIds, Dictionary<string, int> maxNumber)
        {
            var o = token as JObject;
            if (o == null) { errs.Add(new EngineError(ErrorCodes.BadType, "'" + path + "' nesne olmalı.", null, path)); return null; }
            int before = errs.Count;
            var item = new EffectItem();
            string id, effect, label;
            long start, seed, pack;
            double intensity, mix;

            if (ReadString(o, "id", path + ".id", errs, true, out id))
            {
                item.Id = id;
                CheckId(id, FxId, "fx", path + ".id", errs, allIds, maxNumber);
            }
            if (ReadString(o, "effect", path + ".effect", errs, true, out effect)) item.Effect = effect;
            if (ReadString(o, "label", path + ".label", errs, false, out label)) item.Label = label;
            if (ReadLong(o, "startMs", path + ".startMs", errs, true, 0, out start)) item.StartMs = start;
            if (ReadLong(o, "seed", path + ".seed", errs, false, 0, out seed)) item.Seed = (int)seed;
            if (ReadDouble(o, "intensity", path + ".intensity", errs, 0, 1e6, 1.0, out intensity)) item.Intensity = intensity;
            if (ReadDouble(o, "mix", path + ".mix", errs, 0, 1, 1.0, out mix)) item.Mix = mix;

            JToken pt = o["params"];
            if (pt == null || pt.Type == JTokenType.Null) item.Params = new JObject();
            else if (!(pt is JObject)) errs.Add(new EngineError(ErrorCodes.BadType, "'" + path + ".params' nesne olmalı.", null, path + ".params"));
            else
            {
                var np = new JObject();
                foreach (var prop in ((JObject)pt).Properties())
                {
                    JToken v = prop.Value;
                    // Sayıları normalle: 20 ve 20.0 aynı biçimde saklansın
                    if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float) np[prop.Name] = Suggest.NumToken(Suggest.ToDouble(v));
                    else if (v.Type == JTokenType.String) np[prop.Name] = new JValue((string)v);
                    else errs.Add(new EngineError(ErrorCodes.BadType, "'" + path + ".params." + prop.Name + "' sayı ya da metin olmalı.", null, path + ".params." + prop.Name));
                }
                item.Params = np;
            }

            var eo = o["envelope"] as JObject;
            if (eo == null)
                errs.Add(new EngineError(o["envelope"] == null ? ErrorCodes.MissingArg : ErrorCodes.BadType, "'" + path + ".envelope' eksik ya da nesne değil.",
                    "envelope her efekt öğesinde bulunmalı: {\"attackMs\":..,\"holdMs\":..,\"decayMs\":..,\"curve\":..}", path + ".envelope"));
            else
            {
                var env = new EnvelopeData();
                long a, h, d;
                string curve;
                if (ReadLong(eo, "attackMs", path + ".envelope.attackMs", errs, true, 0, out a)) env.AttackMs = (int)a;
                if (ReadLong(eo, "holdMs", path + ".envelope.holdMs", errs, true, 0, out h)) env.HoldMs = (int)h;
                if (ReadLong(eo, "decayMs", path + ".envelope.decayMs", errs, true, 0, out d)) env.DecayMs = (int)d;
                if (ReadString(eo, "curve", path + ".envelope.curve", errs, true, out curve)) env.Curve = curve;
                item.Envelope = env;
            }

            JToken sp = o["sourcePackId"];
            if (sp != null && sp.Type != JTokenType.Null)
            {
                if (ReadLong(o, "sourcePackId", path + ".sourcePackId", errs, false, 0, out pack)) item.SourcePackId = (int)pack;
            }
            return errs.Count == before ? item : null;
        }

        private static void CheckId(string id, Regex pattern, string prefix, string path, List<EngineError> errs, HashSet<string> allIds, Dictionary<string, int> maxNumber)
        {
            Match m = pattern.Match(id);
            if (!m.Success)
            {
                errs.Add(new EngineError(ErrorCodes.InvalidValue, "Kimlik '" + prefix + "_<sayı>' biçiminde olmalı, verilen '" + id + "'.", "örn. " + prefix + "_1", path));
                return;
            }
            CheckUnique(allIds, id, path, errs);
            int n;
            if (int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > maxNumber[prefix]) maxNumber[prefix] = n;
        }

        private static void CheckUnique(HashSet<string> ids, string id, string path, List<EngineError> errs)
        {
            if (!ids.Add(id))
                errs.Add(new EngineError(ErrorCodes.InvalidValue, "Kimlik '" + id + "' birden fazla yerde kullanılmış.", "her öğenin kimliği benzersiz olmalı", path));
        }

        // ---- Alan okuyucular: hatayı errs'e yazar, başarıyla okuduysa true ----

        private static bool ReadString(JObject o, string name, string path, List<EngineError> errs, bool required, out string value)
        {
            value = null;
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null)
            {
                if (required) { errs.Add(new EngineError(ErrorCodes.MissingArg, "'" + path + "' alanı eksik.", null, path)); return false; }
                return true;
            }
            if (t.Type != JTokenType.String)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, "'" + path + "' metin olmalı, verilen " + t.ToString(Formatting.None) + ".", null, path));
                return false;
            }
            value = (string)t;
            return true;
        }

        private static bool ReadLong(JObject o, string name, string path, List<EngineError> errs, bool required, long min, out long value)
        {
            value = 0;
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null)
            {
                if (required) { errs.Add(new EngineError(ErrorCodes.MissingArg, "'" + path + "' alanı eksik.", null, path)); return false; }
                return true;
            }
            if (t.Type != JTokenType.Integer)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, "'" + path + "' tamsayı olmalı, verilen " + t.ToString(Formatting.None) + ".", null, path));
                return false;
            }
            value = (long)t;
            if (value < min)
            {
                errs.Add(new EngineError(ErrorCodes.OutOfRange, "'" + path + "' en az " + min + " olmalı, verilen " + value + ".", "geçerli aralık " + min + " ve üstü", path));
                return false;
            }
            return true;
        }

        private static bool ReadDouble(JObject o, string name, string path, List<EngineError> errs, double min, double max, double fallback, out double value)
        {
            value = fallback;
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null) return true;
            if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, "'" + path + "' sayı olmalı, verilen " + t.ToString(Formatting.None) + ".", null, path));
                return false;
            }
            value = Suggest.ToDouble(t);
            if (value < min || value > max)
            {
                errs.Add(new EngineError(ErrorCodes.OutOfRange, "'" + path + "' " + Suggest.Num(min) + ".." + Suggest.Num(max) + " aralığında olmalı, verilen " + Suggest.Num(value) + ".",
                    "geçerli aralık " + Suggest.Num(min) + ".." + Suggest.Num(max), path));
                return false;
            }
            return true;
        }
    }
}
