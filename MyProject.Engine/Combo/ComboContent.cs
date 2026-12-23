using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine.Audio.Music;
using MyProject.Engine.Audio.Sfx;
using MyProject.Video;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Seçimden kombo çıkarmanın sonucu: içerik + dışarıda kalanların sayıları (pencere bunları sade dille söyler).</summary>
    public sealed class ComboExtract
    {
        /// <summary>Kombo içeriği; alınacak hiçbir şey yoksa null.</summary>
        public JObject Content { get; internal set; }
        public int IncludedCount { get; internal set; }
        /// <summary>Alınmayan video / fotoğraf / üretici klipleri.</summary>
        public int SkippedClips { get; internal set; }
        /// <summary>Alınmayan ses klipleri: müzik ve kullanıcının kendi ses dosyası.</summary>
        public int SkippedAudio { get; internal set; }
        public int SkippedTransitions { get; internal set; }
        /// <summary>Seçimin en erken alınan öğesinin proje anı (önizleme videonun bu anını gösterir).</summary>
        public long StartMs { get; internal set; }
        public int SkippedCount { get { return SkippedClips + SkippedAudio + SkippedTransitions; } }
    }

    /// <summary>Okunmuş kombo: her katmanı bir iz olan küçük proje belgesi (öğe zamanları komboya göreli).</summary>
    public sealed class ComboParseResult
    {
        public ProjectDocument Document { get; internal set; }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        public List<string> Warnings { get; } = new List<string>();
        public bool Ok { get { return Document != null && Errors.Count == 0; } }
    }

    /// <summary>
    /// G89 KOMBO İÇERİĞİ: seçimin tamamı tek JSON nesnesi. Biçimin tek tanımı docs\PAKET_BICIMI.md ("content").
    ///   {"schemaVersion":1,"durationMs":900,"lanes":[{"kind":"effects"},{"kind":"text"},{"kind":"audio"}],
    ///    "items":[{"type":"effect","lane":0,"startMs":0, …proje dosyasındaki efekt alanları…},{"type":"text",…},{"type":"sfx","synth":{…},…}]}
    /// Öğe alanları proje dosyasıyla (docs\PROJE_BICIMI.md) AYNIDIR; okuyucu da aynısıdır: içerik küçük bir proje belgesine çevrilip ProjectDocument.Parse'tan geçer.
    /// lanes = katman sırası, alttan üste: yazının efektin altında mı üstünde mi olduğu korunur.
    /// Bilinmeyen "type" uyarıyla atlanır: sonraki sürümlerin öğeleri (video yeri, geçiş) bu sürümde komboyu bozmaz.
    /// </summary>
    public static class ComboContent
    {
        public const int CurrentSchemaVersion = 1;
        public const int MaxItems = 200;
        public const string EffectType = "effect", TextType = "text", SfxType = "sfx";
        public static readonly string[] KnownTypes = { EffectType, TextType, SfxType };

        /// <summary>Medya kodla üretilmiş SES EFEKTİ mi (müzik değil): tarifi başka projede aynı sesi verir.</summary>
        public static bool IsSfx(MediaRef media)
        {
            return media != null && media.Synth != null && !MusicCatalog.IsStyle(media.Synth.Kind);
        }

        // ---------------------------------------------------------------- Seçim → içerik

        /// <summary>
        /// Seçili kimliklerden kombo içeriği çıkarır. Grup kimliği verilirse üyeleri alınır. Öğe sırası belgedeki sıradır (seçme sırası değil):
        /// efekt zincirinin sırası görüntüyü değiştirir. Belge değişmez.
        /// </summary>
        public static ComboExtract FromSelection(ProjectDocument doc, IEnumerable<string> ids)
        {
            var result = new ComboExtract();
            var wanted = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids ?? new string[0])
            {
                ItemGroup g = doc.FindGroup(id);
                if (g != null) wanted.UnionWith(g.Items); else if (id != null) wanted.Add(id);
            }
            var taken = new List<KeyValuePair<int, JObject>>();   // (iz sırası, öğe)
            var kinds = new Dictionary<int, string>();
            var tracks = (JArray)JObject.Parse(doc.ToJson())["tracks"];
            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track track = doc.Tracks[ti];
                result.SkippedTransitions += track.Transitions.Count(t => wanted.Contains(t.Id));
                foreach (JObject raw in ((JArray)tracks[ti]["items"]).OfType<JObject>())
                {
                    if (!wanted.Contains((string)raw["id"])) continue;
                    var item = (JObject)raw.DeepClone();
                    string type;
                    if (track.Kind == ProjectDocument.EffectsKind) type = EffectType;
                    else if (track.Kind == ProjectDocument.TextKind) type = TextType;
                    else if (track.Kind == ProjectDocument.AudioKind)
                    {
                        MediaRef media = doc.FindMedia((string)item["media"]);
                        if (!IsSfx(media)) { result.SkippedAudio++; continue; }
                        type = SfxType;
                        item["synth"] = media.Synth.ToJson();
                        item.Remove("media");
                    }
                    else { result.SkippedClips++; continue; }
                    item.Remove("id");
                    item.Remove("sourcePackId");
                    // Modülatörün "hangi medya" alanı bu projeye özeldir: kaldırılınca bırakılan projenin ilk sesi kullanılır
                    foreach (JObject m in (item["modulators"] as JArray ?? new JArray()).OfType<JObject>())
                        foreach (string source in new[] { ModulatorSpec.Beat, ModulatorSpec.Level })
                            if (m[source] is JObject) ((JObject)m[source]).Remove("media");
                    item.AddFirst(new JProperty("type", type));
                    taken.Add(new KeyValuePair<int, JObject>(ti, item));
                    kinds[ti] = track.Kind;
                }
            }
            if (taken.Count == 0) return result;

            result.IncludedCount = taken.Count;
            result.StartMs = taken.Min(t => (long)t.Value["startMs"]);
            List<int> laneTracks = kinds.Keys.OrderBy(i => i).ToList();
            var items = new JArray();
            foreach (KeyValuePair<int, JObject> t in taken)
            {
                t.Value["startMs"] = (long)t.Value["startMs"] - result.StartMs;
                t.Value.Property("type").AddAfterSelf(new JProperty("lane", laneTracks.IndexOf(t.Key)));
                items.Add(t.Value);
            }
            result.Content = new JObject
            {
                ["schemaVersion"] = CurrentSchemaVersion,
                ["durationMs"] = 0,
                ["lanes"] = new JArray(laneTracks.Select(i => new JObject { ["kind"] = kinds[i] })),
                ["items"] = items
            };
            ComboParseResult parsed = Parse(result.Content);
            if (parsed.Ok) result.Content["durationMs"] = DurationMs(parsed.Document);
            return result;
        }

        // ---------------------------------------------------------------- İçerik → belge

        public static ComboParseResult Parse(string json)
        {
            try
            {
                using (var sr = new System.IO.StringReader(json ?? ""))
                using (var jr = new JsonTextReader(sr) { DateParseHandling = DateParseHandling.None })
                {
                    var o = JToken.ReadFrom(jr) as JObject;
                    if (o != null) return Parse(o);
                }
            }
            catch (JsonReaderException) { }
            var bad = new ComboParseResult();
            bad.Errors.Add(new EngineError(ErrorCodes.InvalidJson, "Kombo içeriği geçerli bir JSON nesnesi değil.", "biçim: docs\\PAKET_BICIMI.md, \"content\"", "content"));
            return bad;
        }

        /// <summary>İçeriği doğrular ve küçük bir belgeye çevirir (kare hızı 1000/1: kare dizini = ms). Kaynak nesne değişmez.</summary>
        public static ComboParseResult Parse(JObject content)
        {
            var result = new ComboParseResult();
            Func<string, MessageText, MessageText, string, ComboParseResult> fail = (code, message, hint, path) =>
            {
                result.Errors.Add(new EngineError(code, message, hint, path));
                return result;
            };
            if (content == null) return fail(ErrorCodes.MissingArg, "Kombo içeriği yok.", "biçim: docs\\PAKET_BICIMI.md, \"content\"", "content");
            JToken version = content["schemaVersion"];
            if (version == null || version.Type != JTokenType.Integer || (long)version < 1)
                return fail(ErrorCodes.SchemaVersion, "'schemaVersion' eksik ya da tamsayı değil.", "geçerli: " + CurrentSchemaVersion, "content.schemaVersion");
            if ((long)version > CurrentSchemaVersion)
                return fail(ErrorCodes.SchemaVersion, Msg.T("engine.combo.newerVersion", "Bu kombo daha yeni bir sürümle yapılmış (sürüm {0}).", version.ToString()), Msg.T("engine.combo.newerVersionHint", "uygulamayı güncelleyin; bu sürüm en çok {0} okur", CurrentSchemaVersion), "content.schemaVersion");
            var lanes = content["lanes"] as JArray;
            var items = content["items"] as JArray;
            if (lanes == null || lanes.Count == 0) return fail(ErrorCodes.MissingArg, "'lanes' dizisi eksik ya da boş.", "ör. [{\"kind\":\"effects\"}]", "content.lanes");
            if (items == null || items.Count == 0) return fail(ErrorCodes.MissingArg, "Komboda hiç öğe yok.", "en az bir efekt, yazı ya da ses efekti gerekir", "content.items");
            if (items.Count > MaxItems) return fail(ErrorCodes.OutOfRange, "Komboda " + items.Count + " öğe var.", "en çok " + MaxItems + " öğe olabilir", "content.items");

            ProjectDocument shell = ProjectDocument.CreateEmpty(new FrameRate(1000, 1));
            shell.Tracks.Clear();
            for (int i = 0; i < lanes.Count; i++)
            {
                string kind = lanes[i] is JObject && lanes[i]["kind"] != null && lanes[i]["kind"].Type == JTokenType.String ? (string)lanes[i]["kind"] : null;
                if (Array.IndexOf(ProjectDocument.TrackKinds, kind) < 0)
                    return fail(ErrorCodes.InvalidValue, "Bilinmeyen katman türü: '" + kind + "'.", Suggest.Hint(kind ?? "", ProjectDocument.TrackKinds, "geçerli türler"), "content.lanes[" + i + "].kind");
                shell.Tracks.Add(new Track { Id = shell.NextTrackId(kind), Kind = kind });
            }
            // Belge en az bir efekt izi ister: yalnız yazıdan ya da sesten oluşan komboda boş bir iz eklenir. Sona eklenir ki "lane" sıraları kaymasın;
            // boş izi placeCombo zaten atar, projede yeni iz açılmaz.
            if (shell.Tracks.All(t => t.Kind != ProjectDocument.EffectsKind))
                shell.Tracks.Add(new Track { Id = shell.NextTrackId(ProjectDocument.EffectsKind), Kind = ProjectDocument.EffectsKind });
            JObject root = JObject.Parse(shell.ToJson());
            var media = (JArray)root["media"];
            var sourceOf = new Dictionary<string, string>(StringComparer.Ordinal);   // "tracks[0].items[1]" → "content.items[3]" (hata yolu)
            int fx = 0, tx = 0, cl = 0;
            for (int i = 0; i < items.Count; i++)
            {
                string path = "content.items[" + i + "]";
                var src = items[i] as JObject;
                if (src == null) return fail(ErrorCodes.BadType, "'" + path + "' nesne olmalı.", null, path);
                string type = src["type"] != null && src["type"].Type == JTokenType.String ? (string)src["type"] : null;
                if (type == null) return fail(ErrorCodes.MissingArg, "'" + path + ".type' eksik.", "geçerli türler: " + string.Join(", ", KnownTypes), path + ".type");
                if (Array.IndexOf(KnownTypes, type) < 0)
                {
                    result.Warnings.Add("'" + type + "' türündeki öğe bu sürümde desteklenmiyor; atlandı (" + path + ").");
                    continue;
                }
                JToken laneToken = src["lane"];
                long lane = laneToken != null && laneToken.Type == JTokenType.Integer ? (long)laneToken : -1;
                string need = type == EffectType ? ProjectDocument.EffectsKind : type == TextType ? ProjectDocument.TextKind : ProjectDocument.AudioKind;
                if (lane < 0 || lane >= lanes.Count || shell.Tracks[(int)lane].Kind != need)
                    return fail(ErrorCodes.InvalidValue, "'" + path + ".lane' \"" + need + "\" türünde bir katmanı göstermeli.", "0.." + (lanes.Count - 1) + " arası tamsayı", path + ".lane");

                var item = (JObject)src.DeepClone();
                item.Remove("type");
                item.Remove("lane");
                if (type == EffectType) item["id"] = "fx_" + ++fx;
                else if (type == TextType) item["id"] = "tx_" + ++tx;
                else
                {
                    JObject m = SfxMedia(src["synth"] as JObject, "md_" + ++cl, path + ".synth", result.Errors);
                    if (m == null) return result;
                    media.Add(m);
                    item.Remove("synth");
                    item["id"] = "cl_" + cl;
                    item["media"] = "md_" + cl;
                }
                var target = (JArray)root["tracks"][(int)lane]["items"];
                sourceOf["tracks[" + lane + "].items[" + target.Count + "]"] = path;
                target.Add(item);
            }
            if (sourceOf.Count == 0) return fail(ErrorCodes.InvalidValue, "Kombodaki hiçbir öğe bu sürümde desteklenmiyor.", "uygulamayı güncelleyin", "content.items");
            root.Remove("idCounters");   // sayaçlar okunan kimliklerden kurulur

            ProjectLoadResult loaded = ProjectDocument.Parse(root.ToString(Formatting.None));
            foreach (EngineError e in loaded.Errors)
            {
                string path = e.Path ?? "", message = e.Message ?? "";
                foreach (KeyValuePair<string, string> kv in sourceOf.OrderByDescending(k => k.Key.Length))
                {
                    message = message.Replace(kv.Key, kv.Value);
                    path = path.Replace(kv.Key, kv.Value);
                }
                result.Errors.Add(new EngineError(e.Code, message, e.Hint, path));
            }
            if (result.Errors.Count == 0) result.Document = loaded.Document;
            return result;
        }

        /// <summary>Ses tarifinden medya kaydı. Dosya burada üretilmez: yol önbellek yoludur, ses bırakılırken yazılır.</summary>
        private static JObject SfxMedia(JObject synth, string id, string path, List<EngineError> errors)
        {
            string kind = synth != null && synth["kind"] != null && synth["kind"].Type == JTokenType.String ? (string)synth["kind"] : null;
            var prms = new Dictionary<string, double>(StringComparer.Ordinal);
            var given = synth != null ? synth["params"] as JObject : null;
            if (given != null)
                foreach (JProperty p in given.Properties())
                    if (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) prms[p.Name] = Suggest.ToDouble(p.Value);
                    else { errors.Add(new EngineError(ErrorCodes.BadType, "'" + path + ".params." + p.Name + "' sayı olmalı.", null, path + ".params." + p.Name)); return null; }
            EngineError bad = SfxLibrary.Validate(kind ?? "", prms, path);
            if (bad != null) { errors.Add(bad); return null; }
            JToken st = synth["seed"];
            if (st == null || st.Type != JTokenType.Integer || (long)st < 0 || (long)st > SfxCommands.MaxSeed)
            {
                errors.Add(new EngineError(ErrorCodes.InvalidValue, "'" + path + ".seed' tamsayı olmalı.", "geçerli aralık 0.." + SfxCommands.MaxSeed, path + ".seed"));
                return null;
            }
            var spec = new SynthSpec { Kind = kind, Seed = (int)st, Params = SfxLibrary.Resolve(kind, prms) };
            return new JObject
            {
                ["id"] = id, ["path"] = SfxFiles.PathFor(kind, spec.Params, spec.Seed), ["kind"] = MediaRef.AudioKind,
                ["durationMs"] = (long)spec.Params["durationMs"], ["synth"] = spec.ToJson()
            };
        }

        // ---------------------------------------------------------------- Süre ve güçlü anlar

        /// <summary>
        /// Kombonun süresi. "Sona kadar" süren efekt bırakıldığı projenin sonunu izler: kendi süresi yoktur, sayılmaz
        /// (komboda yalnız öyle efekt varsa 1 sn'lik bir görüntü süresi verilir).
        /// </summary>
        public static long DurationMs(ProjectDocument combo)
        {
            long end = Timeline.ProjectDurationMs(combo);
            if (end > 0) return end;
            return combo.Tracks.SelectMany(t => t.Items).Select(e => e.StartMs).DefaultIfEmpty(0).Max() + 1000;
        }

        /// <summary>
        /// Durağan kart karesinin aday anları: her efektin zarfının tepesi (yükselişin bittiği an) ve her yazının yerleştiği an.
        /// Hangisinin seçileceğine çizici, karenin orijinalden ne kadar farklı ve hâlâ okunur olduğuna bakarak karar verir. En çok 8 an, artan sırada.
        /// </summary>
        public static IList<long> StrongMoments(ProjectDocument combo)
        {
            long last = Math.Max(0, DurationMs(combo) - 1);
            var moments = new SortedSet<long>();
            foreach (Track t in combo.Tracks)
            {
                foreach (EffectItem e in t.Items)
                {
                    moments.Add(Math.Min(last, e.StartMs + e.Envelope.AttackMs));
                    // Sönümün üçte biri: flaş gibi efektlerde tepe bembeyazdır, biraz sonrası hem güçlü hem okunur
                    moments.Add(Math.Min(last, e.StartMs + e.Envelope.AttackMs + e.Envelope.HoldMs / 2 + e.Envelope.DecayMs / 3));
                }
                foreach (TextItem x in t.Texts) moments.Add(Math.Min(last, x.StartMs + Math.Min(600, x.DurationMs / 2)));
            }
            if (moments.Count == 0) moments.Add(0);
            List<long> all = moments.ToList();
            const int most = 8;
            return all.Count <= most ? all : Enumerable.Range(0, most).Select(i => all[i * (all.Count - 1) / (most - 1)]).ToList();
        }
    }
}
