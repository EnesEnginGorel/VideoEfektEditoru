using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Effects;
using MyProject.Video;
using MyProject.Video.Analysis;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // JSON yazma/okuma (şema 2). Alan sırası ve sayı biçimi sabittir: aynı belge → bayt bayt aynı JSON.
    // Keyframe'li sayı alanı JSON'da sayı yerine {"keys":[{"tMs":..,"v":..,"ease":..}]} olarak yazılır; okurken taban değer = ilk anahtarın v'si.
    public sealed partial class ProjectDocument
    {
        private static readonly Regex HexColor = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        private static readonly Regex TrackId = new Regex(@"^trk_[a-z]?(\d+)$", RegexOptions.Compiled);
        private static readonly Dictionary<string, Regex> IdPatterns = CounterPrefixes.Where(p => p != "trk")
            .ToDictionary(p => p, p => new Regex("^" + p + @"_(\d+)$", RegexOptions.Compiled));

        public string ToJson()
        {
            var root = new JObject();
            root["schemaVersion"] = SchemaVersion;
            root["fps"] = Fps;
            var canvasObj = new JObject { ["width"] = Canvas.Width, ["height"] = Canvas.Height, ["background"] = Canvas.Background };
            if (Canvas.DurationMs.HasValue) canvasObj["durationMs"] = Canvas.DurationMs.Value;   // yalnız videosuz projede; eski projeler bayt bayt aynı
            AddMotionBlur(canvasObj, Canvas.MotionBlur);
            root["canvas"] = canvasObj;
            if (Platform != null) root["platform"] = Platform;   // G46: yalnız setPlatform verilince; eski projeler bayt bayt aynı

            var media = new JArray();
            foreach (MediaRef m in MediaPool)
            {
                var o = new JObject { ["id"] = m.Id, ["kind"] = m.Kind, ["path"] = m.Path };
                if (m.SourcePath != null) o["sourcePath"] = m.SourcePath;
                if (m.HasDuration) o["durationMs"] = m.DurationMs;
                if (m.HasSize) { o["width"] = m.Width; o["height"] = m.Height; }
                if (m.HasAudio.HasValue) o["hasAudio"] = m.HasAudio.Value;
                if (m.HasAlpha) o["hasAlpha"] = true;   // G83: yalnız şeffaf medyada
                if (m.SequenceFps != null) o["sequence"] = new JObject { ["fps"] = m.SequenceFps };   // G83: yalnız PNG dizisinde
                if (m.Synth != null) o["synth"] = m.Synth.ToJson();   // G76: yalnız kodla üretilen seste
                if (m.Tempo != null) o["tempo"] = new JObject { ["bpm"] = m.Tempo.Bpm, ["firstBeatMs"] = m.Tempo.FirstBeatMs };   // G99: yalnız elle verildiyse
                media.Add(o);
            }
            root["media"] = media;
            var cameraObj = new JObject
            {
                ["x"] = Anim(Camera, "x", Camera.X),
                ["y"] = Anim(Camera, "y", Camera.Y),
                ["zoom"] = Anim(Camera, "zoom", Camera.Zoom),
                ["rotationDeg"] = Anim(Camera, "rotationDeg", Camera.RotationDeg),
                ["shake"] = new JObject
                {
                    ["amp"] = Anim(Camera, "shake.amp", Camera.Shake.Amp),
                    ["freq"] = Anim(Camera, "shake.freq", Camera.Shake.Freq),
                    ["seed"] = Camera.Shake.Seed
                }
            };
            AddMotionBlur(cameraObj, Camera.MotionBlur);
            AddModulators(cameraObj, Camera);   // G60: yalnız doluysa
            root["camera"] = cameraObj;

            var tracks = new JArray();
            foreach (Track t in Tracks)
            {
                var items = new JArray();
                foreach (EffectItem i in t.Items) items.Add(EffectJson(i));
                foreach (ClipItem c in t.Clips) items.Add(ClipJson(c));
                foreach (TextItem x in t.Texts) items.Add(TextJson(x));
                var tj = new JObject { ["id"] = t.Id, ["kind"] = t.Kind };
                // G42: iz ses ayarları yalnız varsayılandan farklıysa yazılır (eski belge aç-kaydet bayt bayt aynı)
                if (t.Volume != 1.0) tj["volume"] = t.Volume;
                if (t.Muted) tj["muted"] = true;
                if (t.Solo) tj["solo"] = true;
                if (t.Locked) tj["locked"] = true;   // G43-c: yalnız true iken (eski belge bayt bayt aynı)
                if (t.Hidden) tj["hidden"] = true;
                tj["items"] = items;
                if (t.Transitions.Count > 0)   // G53: yalnız geçiş varsa (geçişsiz proje bayt bayt aynı)
                {
                    var trs = new JArray();
                    foreach (TransitionItem tr in t.Transitions)
                        trs.Add(new JObject
                        {
                            ["id"] = tr.Id, ["transition"] = tr.Transition, ["fromClip"] = tr.FromClip, ["toClip"] = tr.ToClip,
                            ["durationMs"] = tr.DurationMs, ["params"] = tr.Params == null ? new JObject() : tr.Params.DeepClone(), ["align"] = tr.Align
                        });
                    tj["transitions"] = trs;
                }
                tracks.Add(tj);
            }
            root["tracks"] = tracks;

            var groups = new JArray();
            foreach (ItemGroup g in Groups)
            {
                var gj = new JObject
                {
                    ["id"] = g.Id,
                    ["label"] = g.Label == null ? JValue.CreateNull() : new JValue(g.Label),
                    ["items"] = new JArray(g.Items),
                    ["sourcePackId"] = g.SourcePackId.HasValue ? new JValue(g.SourcePackId.Value) : JValue.CreateNull()
                };
                if (g.Recipe != null) gj["recipe"] = g.Recipe.ToJson();   // G95: yalnız varsa (eski projeler bayt bayt aynı)
                groups.Add(gj);
            }
            root["groups"] = groups;

            var markers = new JArray();
            foreach (Marker m in Markers)
                markers.Add(new JObject
                {
                    ["id"] = m.Id,
                    ["atMs"] = m.AtMs,
                    ["label"] = m.Label == null ? JValue.CreateNull() : new JValue(m.Label)
                });
            root["markers"] = markers;

            // Sayaçlar: önce bilinen önekler sabit sırayla, diğerleri (ileride) sıralı
            var counters = new JObject();
            foreach (string key in CounterPrefixes)
            {
                int n;
                IdCounters.TryGetValue(key, out n);
                counters[key] = n;
            }
            foreach (var kv in IdCounters.Where(k => !CounterPrefixes.Contains(k.Key)).OrderBy(k => k.Key, StringComparer.Ordinal))
                counters[kv.Key] = kv.Value;
            root["idCounters"] = counters;

            return root.ToString(Formatting.Indented);
        }

        internal static JObject EffectJson(EffectItem i)
        {
            var o = new JObject();
            o["id"] = i.Id;
            o["effect"] = i.Effect;
            o["label"] = i.Label == null ? JValue.CreateNull() : new JValue(i.Label);
            o["startMs"] = i.StartMs;
            o["seed"] = i.Seed;
            o["intensity"] = Anim(i, "intensity", i.Intensity);
            o["mix"] = Anim(i, "mix", i.Mix);
            var prms = new JObject();
            if (i.Params != null)
                foreach (JProperty p in i.Params.Properties())
                    prms[p.Name] = i.Animations.ContainsKey("params." + p.Name) ? KeysJson(i.Animations["params." + p.Name]) : p.Value.DeepClone();
            o["params"] = prms;
            o["envelope"] = i.Envelope.ToJson();   // attackCurve/holdPulse yalnız varsayılandan farklıysa
            o["sourcePackId"] = i.SourcePackId.HasValue ? new JValue(i.SourcePackId.Value) : JValue.CreateNull();
            if (i.Mask != null) o["mask"] = MaskJson(i, i.Mask);   // isteğe bağlı: yalnız varsa yazılır (v1 öğeleri aynen kalsın)
            if (!string.IsNullOrEmpty(i.Blend)) o["blend"] = i.Blend;   // G57-B: yalnız kullanıcı seçtiyse
            if (i.UntilEnd) o["untilEnd"] = true;   // C63: yalnız true ise yazılır (eski projeler bayt bayt aynı)
            AddModulators(o, i);   // G60
            return o;
        }

        /// <summary>G59 üretici öğesi: yalnız anlamlı alanlar (startMs, zarf, maske, karışım üreticide yoktur: zaman ve karışım klipten gelir).</summary>
        private static JObject GeneratorJson(EffectItem i)
        {
            var o = new JObject { ["id"] = i.Id, ["effect"] = i.Effect };
            if (i.Label != null) o["label"] = i.Label;
            o["seed"] = i.Seed;
            if (i.Intensity != 1.0 || i.Animations.ContainsKey("intensity")) o["intensity"] = Anim(i, "intensity", i.Intensity);
            if (i.Mix != 1.0 || i.Animations.ContainsKey("mix")) o["mix"] = Anim(i, "mix", i.Mix);
            var prms = new JObject();
            if (i.Params != null)
                foreach (JProperty p in i.Params.Properties())
                    prms[p.Name] = i.Animations.ContainsKey("params." + p.Name) ? KeysJson(i.Animations["params." + p.Name]) : p.Value.DeepClone();
            o["params"] = prms;
            AddModulators(o, i);
            return o;
        }

        private static JObject GeneratorClipJson(ClipItem c)
        {
            var o = new JObject { ["id"] = c.Id, ["generator"] = GeneratorJson(c.Generator), ["startMs"] = c.StartMs, ["durationMs"] = c.DurationMs ?? 0 };
            if (c.Transform != null) o["transform"] = TransformJson(c, c.Transform);
            // ses alanları üreticide anlamsız: yalnız (elle) değiştirildiyse yazılır
            if (c.Volume != 1.0 || c.Animations.ContainsKey("volume")) o["volume"] = Anim(c, "volume", c.Volume);
            if (c.FadeInMs != 0) o["fadeInMs"] = c.FadeInMs;
            if (c.FadeOutMs != 0) o["fadeOutMs"] = c.FadeOutMs;
            var fx = new JArray();
            foreach (EffectItem e in c.Effects ?? new List<EffectItem>()) fx.Add(EffectJson(e));
            o["effects"] = fx;
            o["mask"] = c.Mask == null ? (JToken)JValue.CreateNull() : MaskJson(c, c.Mask);
            if (BlendModes.ForStorage(c.Blend) != null) o["blend"] = c.Blend;
            AddMotionBlur(o, c.MotionBlur);
            AddModulators(o, c);
            return o;
        }

        private static JObject ClipJson(ClipItem c)
        {
            if (c.Generator != null) return GeneratorClipJson(c);
            var o = new JObject { ["id"] = c.Id, ["media"] = c.Media, ["startMs"] = c.StartMs };
            if (c.IsImage)
            {
                o["durationMs"] = c.DurationMs.Value;
                if (c.FreezeAtMs.HasValue) o["freezeAtMs"] = c.FreezeAtMs.Value;   // G68: donmuş parça
            }
            else
            {
                o["inMs"] = c.InMs;
                o["outMs"] = c.OutMs;
                o["speed"] = Anim(c, "speed", c.Speed);
                if (c.Reverse) o["reverse"] = true;   // G68: yalnız doluysa (eski projeler bayt bayt aynı)
            }
            if (c.Transform != null) o["transform"] = TransformJson(c, c.Transform);
            o["volume"] = Anim(c, "volume", c.Volume);
            o["fadeInMs"] = c.FadeInMs;
            o["fadeOutMs"] = c.FadeOutMs;
            if (c.Transform != null)
            {
                var fx = new JArray();
                foreach (EffectItem e in c.Effects ?? new List<EffectItem>()) fx.Add(EffectJson(e));
                o["effects"] = fx;
                o["mask"] = c.Mask == null ? (JToken)JValue.CreateNull() : MaskJson(c, c.Mask);
            }
            if (c.Transform != null && BlendModes.ForStorage(c.Blend) != null) o["blend"] = c.Blend;   // G57-B
            AddMotionBlur(o, c.MotionBlur);
            AddModulators(o, c);   // G60
            return o;
        }

        private static JObject TextJson(TextItem x)
        {
            var o = new JObject
            {
                ["id"] = x.Id,
                ["text"] = x.Text,
                ["startMs"] = x.StartMs,
                ["durationMs"] = x.DurationMs,
                ["transform"] = TransformJson(x, x.Transform),
                ["style"] = x.Style == null ? new JObject() : (JObject)x.Style.DeepClone()
            };
            // G44: kelime listesi yalnız varsa yazılır (eski belge aç-kaydet bayt bayt aynı)
            if (x.Words != null && x.Words.Count > 0)
            {
                var ws = new JArray();
                foreach (TextWord w in x.Words) ws.Add(new JObject { ["text"] = w.Text, ["startMs"] = w.StartMs, ["durationMs"] = w.DurationMs });
                o["words"] = ws;
            }
            if (BlendModes.ForStorage(x.Blend) != null) o["blend"] = x.Blend;   // G57-B
            AddMotionBlur(o, x.MotionBlur);
            AddModulators(o, x);   // G60
            return o;
        }

        /// <summary>G101: "motionBlur" yalnız verildiyse yazılır (null = varsayılan; eski proje bayt bayt aynı).</summary>
        private static void AddMotionBlur(JObject o, double? value)
        {
            if (value.HasValue) o["motionBlur"] = Suggest.NumToken(value.Value);
        }

        /// <summary>G60: "modulators" dizisi yalnız boş değilse yazılır (modülatörsüz proje bayt bayt eskisi gibi).</summary>
        private static void AddModulators(JObject o, IAnimatable owner)
        {
            if (owner.Modulators.Count == 0) return;
            var arr = new JArray();
            foreach (ModulatorSpec m in owner.Modulators) arr.Add(m.ToJson());
            o["modulators"] = arr;
        }

        private static JObject TransformJson(IAnimatable owner, TransformData t)
        {
            var o = new JObject
            {
                ["x"] = Anim(owner, "transform.x", t.X),
                ["y"] = Anim(owner, "transform.y", t.Y),
                ["scale"] = Anim(owner, "transform.scale", t.Scale),
                ["rotationDeg"] = Anim(owner, "transform.rotationDeg", t.RotationDeg)
            };
            if (t.Crop != null) { o["flipH"] = t.FlipH; o["flipV"] = t.FlipV; }
            if (t.AnchorX != 0.5) o["anchorX"] = Suggest.NumToken(t.AnchorX);   // G101: yalnız ortadan kaydırıldıysa (eski proje bayt bayt aynı)
            if (t.AnchorY != 0.5) o["anchorY"] = Suggest.NumToken(t.AnchorY);
            o["opacity"] = Anim(owner, "transform.opacity", t.Opacity);
            if (t.Crop != null)
                o["crop"] = new JObject
                {
                    ["l"] = Anim(owner, "transform.crop.l", t.Crop.L),
                    ["t"] = Anim(owner, "transform.crop.t", t.Crop.T),
                    ["r"] = Anim(owner, "transform.crop.r", t.Crop.R),
                    ["b"] = Anim(owner, "transform.crop.b", t.Crop.B)
                };
            return o;
        }

        private static JObject MaskJson(IAnimatable owner, MaskData m)
        {
            return new JObject
            {
                ["shape"] = m.Shape,
                ["x"] = Anim(owner, "mask.x", m.X),
                ["y"] = Anim(owner, "mask.y", m.Y),
                ["w"] = Anim(owner, "mask.w", m.W),
                ["h"] = Anim(owner, "mask.h", m.H),
                ["feather"] = Anim(owner, "mask.feather", m.Feather),
                ["invert"] = m.Invert
            };
        }

        /// <summary>Yolda anahtar varsa {"keys":[…]}, yoksa sayı.</summary>
        private static JToken Anim(IAnimatable owner, string path, double baseValue)
        {
            List<Keyframe> keys;
            if (owner.Animations.TryGetValue(path, out keys) && keys.Count > 0) return KeysJson(keys);
            return Suggest.NumToken(baseValue);
        }

        private static JObject KeysJson(List<Keyframe> keys)
        {
            var arr = new JArray();
            foreach (Keyframe k in keys)
            {
                var o = new JObject { ["tMs"] = k.TMs, ["v"] = Suggest.NumToken(k.V) };
                if (k.Ease != Animatable.DefaultEase) o["ease"] = k.Ease;
                arr.Add(o);
            }
            return new JObject { ["keys"] = arr };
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
                    Msg.T("engine.document.theProjectIsNotValidJson", "Proje geçerli JSON değil (satır {0}, konum {1}): {2}", ex.LineNumber, ex.LinePosition, ex.Message),
                    Msg.T("engine.document.checkCommasQuotesAndBrackets", "virgül, tırnak ve parantezleri kontrol edin"), "line " + ex.LineNumber + ", position " + ex.LinePosition));
                return result;
            }

            root = ProjectMigrations.Upgrade(root, result.Errors);
            if (root == null) return result;

            var r = new Reader(result);
            ProjectDocument doc = r.Read(root);
            if (result.Errors.Count == 0) result.Document = doc;
            return result;
        }

        /// <summary>Okuma durumu: hatalar, uyarılar, görülen kimlikler ve önek başına en büyük numara.</summary>
        private sealed class Reader
        {
            private readonly ProjectLoadResult _result;
            private readonly List<EngineError> _errs;
            private readonly HashSet<string> _ids = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<string, int> _max = CounterPrefixes.ToDictionary(p => p, p => 0);

            public Reader(ProjectLoadResult result)
            {
                _result = result;
                _errs = result.Errors;
            }

            public ProjectDocument Read(JObject root)
            {
                var doc = new ProjectDocument { SchemaVersion = CurrentSchemaVersion };
                var known = new HashSet<string> { "schemaVersion", "fps", "canvas", "platform", "media", "camera", "tracks", "groups", "markers", "idCounters" };
                foreach (var p in root.Properties())
                    if (!known.Contains(p.Name)) _result.AddWarning(Msg.T("engine.document.unknownFieldIgnored", "Bilinmeyen alan yok sayıldı: '{0}'.", p.Name));

                // fps
                string fpsText;
                if (ReadString(root, "fps", "fps", _errs, true, out fpsText) && fpsText != null)
                {
                    FrameRate rate;
                    if (!FrameRate.TryParse(fpsText, out rate) || !rate.IsValid)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.couldNotReadFps", "fps anlaşılamadı: \"{0}\".", fpsText), Msg.T("engine.document.eG301Or30000", "örn. \"30/1\" ya da \"30000/1001\""), "fps"));
                    else doc.Fps = rate.ToString();
                }

                ReadCanvas(root, doc);
                ReadPlatform(root, doc);
                ReadMedia(root, doc);
                ReadCamera(root, doc);
                ReadTracks(root, doc);
                ReadGroups(root, doc);
                ReadMarkers(root, doc);
                ReadCounters(root, doc);
                doc.ResolveUntilEnd();   // C63: "projenin sonuna kadar" efektlerin tutma süresi güncel olsun (dışarıda düzenlenen dosya dahil)
                return doc;
            }

            private void ReadPlatform(JObject root, ProjectDocument doc)
            {
                JToken pt = root["platform"];
                if (pt == null || pt.Type == JTokenType.Null) return;
                string name = pt.Type == JTokenType.String ? (string)pt : null;
                if (name == null || PlatformTable.Find(name) == null)
                {
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.platformIsNotAValidName", "'platform' geçerli bir ad değil: {0}.", pt.ToString(Formatting.None)),
                        Msg.T("engine.document.validNames", "geçerli adlar: {0}", string.Join(", ", PlatformTable.Names)), "platform"));
                    return;
                }
                doc.Platform = name;
            }

            private void ReadCanvas(JObject root, ProjectDocument doc)
            {
                JToken ct = root["canvas"];
                if (ct == null || ct.Type == JTokenType.Null) return;   // yoksa varsayılan 1920x1080
                var co = ct as JObject;
                if (co == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.canvasMustBeAnObject", "'canvas' nesne olmalı."), "{\"width\":1080,\"height\":1920,\"background\":\"#000000\"}", "canvas")); return; }
                long w, h;
                string bg;
                if (ReadLong(co, "width", "canvas.width", _errs, true, 2, out w)) doc.Canvas.Width = (int)w;
                if (ReadLong(co, "height", "canvas.height", _errs, true, 2, out h)) doc.Canvas.Height = (int)h;
                if (co["durationMs"] != null && co["durationMs"].Type != JTokenType.Null)
                {
                    long dur;
                    if (ReadLong(co, "durationMs", "canvas.durationMs", _errs, false, 1, out dur)) doc.Canvas.DurationMs = dur;
                }
                doc.Canvas.MotionBlur = ReadMotionBlur(co, "canvas");
                if (ReadString(co, "background", "canvas.background", _errs, false, out bg) && bg != null)
                {
                    if (!HexColor.IsMatch(bg)) _errs.Add(new EngineError(ErrorCodes.InvalidColor, Msg.T("engine.document.canvasBackgroundIsNotAValid", "'canvas.background' geçerli bir renk değil: '{0}'.", bg), Msg.T("engine.timeline.theColorMustBeRrggbbE", "renk \"#RRGGBB\" biçiminde olmalı, ör. \"#000000\""), "canvas.background"));
                    else doc.Canvas.Background = bg.ToUpperInvariant();
                }
            }

            private void ReadMedia(JObject root, ProjectDocument doc)
            {
                JToken mt = root["media"];
                if (mt == null || mt.Type == JTokenType.Null) return;
                var arr = mt as JArray;
                if (arr == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mediaMustBeAnArraySchema", "'media' dizi olmalı (şema 2: medya havuzu)."), "[{\"id\":\"md_1\",\"kind\":\"video\",\"path\":...}]", "media")); return; }
                for (int i = 0; i < arr.Count; i++)
                {
                    string p = "media[" + i + "]";
                    var mo = arr[i] as JObject;
                    if (mo == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", p), null, p)); continue; }
                    var m = new MediaRef();
                    string id, kind, path, sourcePath;
                    long dur, w, h;
                    if (ReadString(mo, "id", p + ".id", _errs, true, out id)) { m.Id = id; CheckId(id, "md", p + ".id"); }
                    if (ReadString(mo, "kind", p + ".kind", _errs, true, out kind))
                    {
                        if (Array.IndexOf(MediaRef.Kinds, kind) < 0)
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.unknownMediaType", "Bilinmeyen medya türü: '{0}'.", kind), Suggest.Hint(kind, MediaRef.Kinds, Msg.T("engine.label.validKinds", "geçerli türler")), p + ".kind"));
                        else m.Kind = kind;
                    }
                    if (ReadString(mo, "path", p + ".path", _errs, true, out path)) m.Path = path;
                    // İsteğe bağlı: eski dosyalarda yok → null
                    if (ReadString(mo, "sourcePath", p + ".sourcePath", _errs, false, out sourcePath)) m.SourcePath = string.IsNullOrEmpty(sourcePath) ? null : sourcePath;
                    if (m.HasDuration && ReadLong(mo, "durationMs", p + ".durationMs", _errs, true, 1, out dur)) m.DurationMs = dur;
                    if (m.HasSize && ReadLong(mo, "width", p + ".width", _errs, true, 2, out w)) m.Width = (int)w;
                    if (m.HasSize && ReadLong(mo, "height", p + ".height", _errs, true, 2, out h)) m.Height = (int)h;
                    JToken ha = mo["hasAudio"];
                    if (ha != null && ha.Type != JTokenType.Null)
                    {
                        if (ha.Type != JTokenType.Boolean) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.hasaudioMustBeTrueFalse", "'{0}.hasAudio' true/false olmalı.", p), Msg.T("engine.document.omitTheFieldIfUnknown", "bilinmiyorsa alanı yazmayın"), p + ".hasAudio"));
                        else m.HasAudio = (bool)ha;
                    }
                    ReadAlpha(mo, p, m);
                    ReadSynth(mo, p, m);
                    ReadTempo(mo, p, m);
                    doc.MediaPool.Add(m);
                }
            }

            /// <summary>G83: medyanın isteğe bağlı "hasAlpha" ve "sequence" alanları. Yoksa (eski projeler) hiçbir şey yapmaz.</summary>
            private void ReadAlpha(JObject mo, string p, MediaRef m)
            {
                JToken alpha = mo["hasAlpha"];
                if (alpha != null && alpha.Type != JTokenType.Null)
                {
                    if (alpha.Type != JTokenType.Boolean) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.hasalphaMustBeTrueFalse", "'{0}.hasAlpha' true/false olmalı.", p), Msg.T("engine.document.omitTheFieldIfNotTransparent", "şeffaf değilse alanı yazmayın"), p + ".hasAlpha"));
                    else m.HasAlpha = (bool)alpha;
                }

                JToken st = mo["sequence"];
                if (st == null || st.Type == JTokenType.Null) return;
                var so = st as JObject;
                if (so == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.sequenceMustBeAnObject", "'{0}.sequence' nesne olmalı.", p), "{\"fps\":\"30/1\"}", p + ".sequence")); return; }
                string fps;
                if (!ReadString(so, "fps", p + ".sequence.fps", _errs, true, out fps)) return;
                MyProject.Video.FrameRate rate;
                if (!MyProject.Video.FrameRate.TryParse(fps, out rate) || !rate.IsValid)
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.couldNotReadSequenceFps", "'{0}.sequence.fps' anlaşılamadı: \"{1}\".", p, fps), Msg.T("engine.effect.giveItAsAFraction302", "kesir olarak verin: \"30/1\", \"24/1\""), p + ".sequence.fps"));
                else m.SequenceFps = fps;
            }

            /// <summary>G99: medyanın isteğe bağlı "tempo" alanı (elle verilen tempo). Yoksa hiçbir şey yapmaz.</summary>
            private void ReadTempo(JObject mo, string p, MediaRef m)
            {
                JToken t = mo["tempo"];
                if (t == null || t.Type == JTokenType.Null) return;
                var o = t as JObject;
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.tempoMustBeAnObject", "'{0}.tempo' nesne olmalı.", p), "{\"bpm\":128,\"firstBeatMs\":0}", p + ".tempo")); return; }
                JToken bpm = o["bpm"];
                bool number = bpm != null && (bpm.Type == JTokenType.Integer || bpm.Type == JTokenType.Float);
                double value = number ? Suggest.ToDouble(bpm) : 0;
                if (!number || !(value >= TempoGrid.MinBpm && value <= TempoGrid.MaxBpm))
                {
                    _errs.Add(new EngineError(number ? ErrorCodes.OutOfRange : ErrorCodes.BadType, Msg.T("engine.document.tempoBpmRange", "'{0}.tempo.bpm' {1}..{2} arasında bir sayı olmalı.", p, TempoGrid.MinBpm, TempoGrid.MaxBpm), null, p + ".tempo.bpm"));
                    return;
                }
                long first;
                if (!ReadLong(o, "firstBeatMs", p + ".tempo.firstBeatMs", _errs, true, 0, out first)) return;
                m.Tempo = new TempoSpec { Bpm = value, FirstBeatMs = first };
            }

            /// <summary>G76: medyanın isteğe bağlı "synth" alanı (kodla üretilen ses efekti tarifi). Yoksa hiçbir şey yapmaz.</summary>
            private void ReadSynth(JObject mo, string p, MediaRef m)
            {
                JToken st = mo["synth"];
                if (st == null || st.Type == JTokenType.Null) return;
                var so = st as JObject;
                if (so == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.synthMustBeAnObject", "'{0}.synth' nesne olmalı.", p), "{\"kind\":\"whoosh\",\"params\":{},\"seed\":7}", p + ".synth")); return; }
                string kind;
                long seed;
                if (!ReadString(so, "kind", p + ".synth.kind", _errs, true, out kind)) return;
                if (!ReadLong(so, "seed", p + ".synth.seed", _errs, true, 0, out seed)) return;
                var spec = new SynthSpec { Kind = kind, Seed = (int)seed };
                var po = so["params"] as JObject;
                if (po != null)
                    foreach (JProperty pp in po.Properties())
                    {
                        if (pp.Value.Type != JTokenType.Integer && pp.Value.Type != JTokenType.Float)
                        {
                            _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.synthParamsMustBeANumber", "'{0}.synth.params.{1}' sayı olmalı.", p, pp.Name), null, p + ".synth.params." + pp.Name));
                            return;
                        }
                        spec.Params[pp.Name] = Suggest.ToDouble(pp.Value);
                    }
                EngineError bad = MyProject.Engine.Audio.Music.MusicCatalog.IsStyle(kind)
                    ? MyProject.Engine.Audio.Music.MusicCatalog.Validate(kind, spec.Params, p + ".synth.params")   // T5-1: kodla müzik
                    : MyProject.Engine.Audio.Sfx.SfxLibrary.Validate(kind, spec.Params, p + ".synth");
                if (bad != null) { _errs.Add(bad); return; }
                m.Synth = spec;
            }

            private void ReadCamera(JObject root, ProjectDocument doc)
            {
                JToken ct = root["camera"];
                if (ct == null || ct.Type == JTokenType.Null) return;
                var co = ct as JObject;
                if (co == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.cameraMustBeAnObject", "'camera' nesne olmalı."), null, "camera")); return; }
                CameraData cam = doc.Camera;
                double v;
                if (ReadAnim(co, "x", "camera.x", cam, "x", 0.5, out v)) cam.X = v;
                if (ReadAnim(co, "y", "camera.y", cam, "y", 0.5, out v)) cam.Y = v;
                if (ReadAnim(co, "zoom", "camera.zoom", cam, "zoom", 1.0, out v)) cam.Zoom = v;
                if (ReadAnim(co, "rotationDeg", "camera.rotationDeg", cam, "rotationDeg", 0, out v)) cam.RotationDeg = v;
                JToken st = co["shake"];
                if (st != null && st.Type != JTokenType.Null)
                {
                    var so = st as JObject;
                    if (so == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.cameraShakeMustBeAnObject", "'camera.shake' nesne olmalı."), "{\"amp\":0,\"freq\":8,\"seed\":1}", "camera.shake")); return; }
                    long seed;
                    if (ReadAnim(so, "amp", "camera.shake.amp", cam, "shake.amp", 0, out v)) cam.Shake.Amp = v;
                    if (ReadAnim(so, "freq", "camera.shake.freq", cam, "shake.freq", 8, out v)) cam.Shake.Freq = v;
                    if (ReadLong(so, "seed", "camera.shake.seed", _errs, false, 0, out seed) && so["seed"] != null) cam.Shake.Seed = (int)seed;
                }
                cam.MotionBlur = ReadMotionBlur(co, "camera");
                ReadModulators(co, "camera", cam);   // G60
            }

            /// <summary>G60: isteğe bağlı "modulators" dizisi. Her biri doğrulanır (hedef bu öğede geçerli mi, alan aralıkları); aynı hedefe ikinci modülatör hata.</summary>
            private void ReadModulators(JObject o, string path, IAnimatable owner)
            {
                JToken mt = o["modulators"];
                if (mt == null || mt.Type == JTokenType.Null) return;
                var arr = mt as JArray;
                if (arr == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.modulatorsMustBeAnArray", "'{0}.modulators' dizi olmalı.", path), "[{\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":0.3,\"lfo\":{\"hz\":1}}]", path + ".modulators")); return; }
                for (int i = 0; i < arr.Count; i++)
                {
                    string mp = path + ".modulators[" + i + "]";
                    ModulatorSpec m = ModulatorSpec.FromJson(arr[i], owner, mp, _errs);
                    if (m == null) continue;
                    if (owner.Modulators.Any(x => x.Target == m.Target))
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.targetTargetAlreadyHasAModulator", "'{0}.target': '{1}' hedefine zaten bir modülatör bağlı (hedef başına en fazla bir tane).", mp, m.Target), Msg.T("engine.document.mergeTheTwoIntoOneModulator", "ikisini tek modülatörde birleştirin ya da birini silin"), mp + ".target"));
                    else owner.Modulators.Add(m);
                }
            }

            private void ReadTracks(JObject root, ProjectDocument doc)
            {
                var tracksArr = root["tracks"] as JArray;
                if (tracksArr == null)
                {
                    _errs.Add(new EngineError(root["tracks"] == null ? ErrorCodes.MissingArg : ErrorCodes.BadType, Msg.T("engine.document.theTracksArrayIsMissingOr", "'tracks' dizisi eksik ya da dizi değil."), Msg.T("engine.document.atLeastOneEffectsTrackIs", "en az bir \"effects\" izi gerekir"), "tracks"));
                    return;
                }
                for (int ti = 0; ti < tracksArr.Count; ti++)
                {
                    string tp = "tracks[" + ti + "]";
                    var to = tracksArr[ti] as JObject;
                    if (to == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", tp), null, tp)); continue; }
                    var track = new Track();
                    string tid, kind;
                    if (ReadString(to, "id", tp + ".id", _errs, true, out tid))
                    {
                        track.Id = tid;
                        CheckUnique(tid, tp + ".id");
                        Match m = TrackId.Match(tid);
                        int n;
                        if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > _max["trk"]) _max["trk"] = n;
                    }
                    bool kindOk = false;
                    if (ReadString(to, "kind", tp + ".kind", _errs, true, out kind))
                    {
                        track.Kind = kind;
                        kindOk = Array.IndexOf(TrackKinds, kind) >= 0;
                        if (!kindOk)
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.unknownTrackType", "Bilinmeyen iz türü: '{0}'.", kind), Suggest.Hint(kind, TrackKinds, Msg.T("engine.label.validKinds", "geçerli türler")), tp + ".kind"));
                    }
                    if (kindOk && (to["volume"] != null || to["muted"] != null || to["solo"] != null))
                    {
                        if (kind != VideoKind && kind != AudioKind)
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.trackCannotHaveAudioSettingsVolume", "'{0}' izinde ({1}) ses ayarı (volume/muted/solo) olamaz.", tp, kind),
                                Msg.T("engine.document.audioSettingsAreOnlyValidOn", "ses ayarı yalnız \"video\" ve \"audio\" izlerinde geçerlidir"), tp));
                        else
                        {
                            double vol;
                            bool flag;
                            if (ReadDouble(to, "volume", tp + ".volume", _errs, 0.0, 2.0, 1.0, out vol)) track.Volume = vol;
                            if (ReadBool(to, "muted", tp + ".muted", out flag)) track.Muted = flag;
                            if (ReadBool(to, "solo", tp + ".solo", out flag)) track.Solo = flag;
                        }
                    }
                    {
                        // G43-c: kilit ve gizleme (her iz türünde kilit; gizleme ses izinde anlamsız)
                        bool lockFlag;
                        if (ReadBool(to, "locked", tp + ".locked", out lockFlag)) track.Locked = lockFlag;
                        if (ReadBool(to, "hidden", tp + ".hidden", out lockFlag))
                        {
                            if (kindOk && kind == AudioKind)
                                _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.audioTrackCannotBeHiddenAn", "'{0}' ses izi gizlenemez (ses izi zaten görüntüye girmez).", tp), Msg.T("engine.document.useMutedToSilenceIt", "sesi kapatmak için \"muted\" kullanın"), tp + ".hidden"));
                            else track.Hidden = lockFlag;
                        }
                    }
                    var itemsArr = to["items"] as JArray;
                    if (itemsArr == null)
                        _errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.document.theItemsArrayIsMissing", "'{0}.items' dizisi eksik.", tp), null, tp + ".items"));
                    else if (kindOk)
                        for (int ii = 0; ii < itemsArr.Count; ii++)
                        {
                            string ip = tp + ".items[" + ii + "]";
                            if (kind == EffectsKind) { EffectItem e = ReadEffect(itemsArr[ii], ip); if (e != null) track.Items.Add(e); }
                            else if (kind == TextKind) { TextItem x = ReadText(itemsArr[ii], ip); if (x != null) track.Texts.Add(x); }
                            else { ClipItem c = ReadClip(itemsArr[ii], ip, kind, doc); if (c != null) track.Clips.Add(c); }
                        }
                    if (kindOk) CheckOverlaps(track, tp);
                    if (kindOk) ReadTransitions(to, track, tp, kind);   // G53
                    doc.Tracks.Add(track);
                }
                if (doc.Tracks.Count(t => t.Kind == EffectsKind) == 0 && _errs.Count == 0)
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.theDocumentHasNoEffectsTrack", "Belgede \"effects\" türünde iz yok."), Msg.T("engine.document.addIdTrk1KindEffects", "tracks içine {\"id\":\"trk_1\",\"kind\":\"effects\",\"items\":[]} ekleyin"), "tracks"));
            }

            private int _maxTransition;   // G53: görülen en büyük tr_N (sayaç bunun altına düşmesin)
            private static readonly Regex TransitionIdPattern = new Regex(@"^tr_(\d+)$", RegexOptions.Compiled);

            /// <summary>
            /// G53: izin "transitions" dizisi. Yapı hataları (tür, eksik alan, aralık) HATADIR; ama komşuluğu bozulmuş geçiş (klip yok / bitişik değil / aynı çift iki kez)
            /// elle düzenlenmiş dosyada olabilir: UYARI verilip atlanır, proje açılır.
            /// </summary>
            private void ReadTransitions(JObject to, Track track, string tp, string kind)
            {
                JToken tt = to["transitions"];
                if (tt == null || tt.Type == JTokenType.Null) return;
                var arr = tt as JArray;
                if (arr == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.transitionsMustBeAnArray", "'{0}.transitions' dizi olmalı.", tp), null, tp + ".transitions")); return; }
                if (kind != VideoKind)
                {
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.trackCannotHaveTransitions", "'{0}' izinde ({1}) geçiş olamaz.", tp, kind), Msg.T("engine.document.transitionsAreOnlyOnAVideo", "geçişler yalnız \"video\" izinde, iki komşu klip arasında olur"), tp + ".transitions"));
                    return;
                }
                for (int i = 0; i < arr.Count; i++)
                {
                    string path = tp + ".transitions[" + i + "]";
                    var o = arr[i] as JObject;
                    if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", path), null, path)); continue; }
                    int before = _errs.Count;
                    var tr = new TransitionItem();
                    string id, code, from, toClip, align;
                    long dur;
                    if (ReadString(o, "id", path + ".id", _errs, true, out id))
                    {
                        tr.Id = id;
                        Match m = TransitionIdPattern.Match(id);
                        if (!m.Success) _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.theIdMustHaveTheForm", "Kimlik 'tr_<sayı>' biçiminde olmalı, verilen '{0}'.", id), Msg.T("engine.document.eGTr1", "örn. tr_1"), path + ".id"));
                        else
                        {
                            CheckUnique(id, path + ".id");
                            int n;
                            if (int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > _maxTransition) _maxTransition = n;
                        }
                    }
                    if (ReadString(o, "transition", path + ".transition", _errs, true, out code)) tr.Transition = code;
                    if (ReadString(o, "fromClip", path + ".fromClip", _errs, true, out from)) tr.FromClip = from;
                    if (ReadString(o, "toClip", path + ".toClip", _errs, true, out toClip)) tr.ToClip = toClip;
                    if (ReadLong(o, "durationMs", path + ".durationMs", _errs, true, TransitionRules.MinDurationMs, out dur))
                    {
                        if (dur > TransitionRules.MaxDurationMs)
                            _errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.durationmsMustBeAtMostGot", "'{0}.durationMs' en çok {1} olmalı, verilen {2}.", path, TransitionRules.MaxDurationMs, dur), Msg.T("engine.timeline.validRange", "geçerli aralık {0}..{1}", TransitionRules.MinDurationMs, TransitionRules.MaxDurationMs), path + ".durationMs"));
                        else tr.DurationMs = (int)dur;
                    }
                    if (o["align"] != null && o["align"].Type != JTokenType.Null && ReadString(o, "align", path + ".align", _errs, false, out align))
                    {
                        if (Array.IndexOf(TransitionRules.Aligns, align) < 0)
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.alignIsInvalid", "'{0}.align' geçersiz: '{1}'.", path, align), Suggest.Hint(align, TransitionRules.Aligns, Msg.T("engine.label.validAlignments", "geçerli hizalamalar")), path + ".align"));
                        else tr.Align = align;
                    }
                    JToken pt = o["params"];
                    if (pt != null && pt.Type != JTokenType.Null)
                    {
                        var po = pt as JObject;
                        if (po == null) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.paramsMustBeAnObject", "'{0}.params' nesne olmalı.", path), null, path + ".params"));
                        else
                        {
                            var np = new JObject();
                            foreach (JProperty prop in po.Properties())
                            {
                                if (prop.Value.Type == JTokenType.Integer || prop.Value.Type == JTokenType.Float) np[prop.Name] = Suggest.NumToken(Suggest.ToDouble(prop.Value));
                                else if (prop.Value.Type == JTokenType.String) np[prop.Name] = new JValue((string)prop.Value);
                                else _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.paramsMustBeANumberOr", "'{0}.params.{1}' sayı ya da renk metni olmalı.", path, prop.Name), null, path + ".params." + prop.Name));
                            }
                            tr.Params = np;
                        }
                    }
                    if (_errs.Count != before) continue;

                    ClipItem a = track.Clips.FirstOrDefault(c => c.Id == tr.FromClip);
                    ClipItem b = track.Clips.FirstOrDefault(c => c.Id == tr.ToClip);
                    MessageText why = null;
                    if (a == null) why = Msg.T("engine.document.clipIsNotOnThisTrack", "'{0}' klibi bu izde yok", tr.FromClip);
                    else if (b == null) why = Msg.T("engine.document.clipIsNotOnThisTrack", "'{0}' klibi bu izde yok", tr.ToClip);
                    else if (!TransitionRules.AreAdjacent(a, b)) why = Msg.T("engine.document.clipsAreNotAdjacent", "'{0}' ile '{1}' bitişik değil", tr.FromClip, tr.ToClip);
                    else if (track.Transitions.Any(x => x.FromClip == tr.FromClip && x.ToClip == tr.ToClip)) why = Msg.T("engine.document.anotherTransitionOnTheSamePair", "aynı klip çiftinde başka bir geçiş var");
                    if (why != null) { _result.AddWarning(Msg.T("engine.document.transitionWasSkipped", "'{0}' ({1}) geçişi atlandı: {2}.", path, tr.Id, why)); continue; }
                    track.Transitions.Add(tr);
                }
            }

            /// <summary>Aynı izde klipler (ve yazılar) üst üste binemez.</summary>
            private void CheckOverlaps(Track track, string tp)
            {
                var spans = track.Clips.Select((c, i) => new { Id = c.Id, Start = c.StartMs, End = Timeline.ClipEndMs(c), Index = i })
                    .Concat(track.Texts.Select((x, i) => new { Id = x.Id, Start = x.StartMs, End = x.StartMs + x.DurationMs, Index = i }))
                    .OrderBy(s => s.Start).ToList();
                for (int i = 1; i < spans.Count; i++)
                    if (spans[i].Start < spans[i - 1].End)
                        _errs.Add(new EngineError(ErrorCodes.Overlap,
                            Msg.T("engine.document.startsAtMsOverlapsOnThe", "'{0}' ({1} ms'de başlıyor) aynı izdeki '{2}' ile üst üste biniyor (o {3} ms'de bitiyor).", spans[i].Id, spans[i].Start, spans[i - 1].Id, spans[i - 1].End),
                            Msg.T("engine.document.canStartAtMsAtThe", "'{0}' en erken {1} ms'de başlayabilir ya da başka bir ize taşınmalı", spans[i].Id, spans[i - 1].End), tp + ".items[" + spans[i].Index + "].startMs"));
            }

            private EffectItem ReadEffect(JToken token, string path)
            {
                var o = token as JObject;
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", path), null, path)); return null; }
                int before = _errs.Count;
                var item = new EffectItem();
                string id, effect, label;
                long start, seed, pack;
                double v;

                if (ReadString(o, "id", path + ".id", _errs, true, out id)) { item.Id = id; CheckId(id, "fx", path + ".id"); }
                if (ReadString(o, "effect", path + ".effect", _errs, true, out effect)) item.Effect = effect;
                if (ReadString(o, "label", path + ".label", _errs, false, out label)) item.Label = label;
                if (ReadLong(o, "startMs", path + ".startMs", _errs, true, 0, out start)) item.StartMs = start;
                if (ReadLong(o, "seed", path + ".seed", _errs, false, 0, out seed)) item.Seed = (int)seed;
                if (ReadAnim(o, "intensity", path + ".intensity", item, "intensity", 1.0, out v, 0, 1e6)) item.Intensity = v;
                if (ReadAnim(o, "mix", path + ".mix", item, "mix", 1.0, out v)) item.Mix = v;

                ReadParams(o, path, item);

                var eo = o["envelope"] as JObject;
                if (eo == null)
                    _errs.Add(new EngineError(o["envelope"] == null ? ErrorCodes.MissingArg : ErrorCodes.BadType, Msg.T("engine.document.envelopeIsMissingOrNotAn", "'{0}.envelope' eksik ya da nesne değil.", path),
                        Msg.T("engine.document.everyEffectItemNeedsEnvelopeAttackms", "envelope her efekt öğesinde bulunmalı: {\"attackMs\":..,\"holdMs\":..,\"decayMs\":..,\"curve\":..}"), path + ".envelope"));
                else
                {
                    var env = new EnvelopeData();
                    long a, h, d;
                    string curve;
                    if (ReadLong(eo, "attackMs", path + ".envelope.attackMs", _errs, true, 0, out a)) env.AttackMs = (int)a;
                    if (ReadLong(eo, "holdMs", path + ".envelope.holdMs", _errs, true, 0, out h)) env.HoldMs = (int)h;
                    if (ReadLong(eo, "decayMs", path + ".envelope.decayMs", _errs, true, 0, out d)) env.DecayMs = (int)d;
                    if (ReadString(eo, "curve", path + ".envelope.curve", _errs, true, out curve))
                    {
                        MessageText cerr = Easing.Problem(curve);
                        if (cerr != null) _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.envelopeCurve", "'{0}.envelope.curve': {1}", path, cerr), null, path + ".envelope.curve"));
                        else env.Curve = curve;
                    }
                    var extras = new EnvelopeSpec();
                    var extraErrs = new List<string>();
                    EnvelopeSpec.ReadExtras(eo, extras, path + ".envelope.", extraErrs);   // hata metni "<yol>.envelope.holdPulse.hz = 16 geçersiz; …"
                    foreach (string ee in extraErrs)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, ee, null, path + ".envelope"));
                    env.AttackCurve = extras.AttackCurve;
                    env.HoldPulse = extras.HoldPulse;
                    env.HoldEndLevel = extras.HoldEndLevel;
                    env.HoldCurve = extras.HoldCurve;
                    item.Envelope = env;
                }

                JToken sp = o["sourcePackId"];
                if (sp != null && sp.Type != JTokenType.Null)
                {
                    if (ReadLong(o, "sourcePackId", path + ".sourcePackId", _errs, false, 0, out pack)) item.SourcePackId = (int)pack;
                }
                item.Mask = ReadMask(o, path, item);
                item.Blend = ReadBlend(o, path);   // G57-B
                JToken ue = o["untilEnd"];
                if (ue != null && ue.Type != JTokenType.Null)
                {
                    if (ue.Type != JTokenType.Boolean) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.untilendMustBeTrueOrFalse", "'{0}.untilEnd' true ya da false olmalı.", path), null, path + ".untilEnd"));
                    else item.UntilEnd = (bool)ue;
                }
                ReadModulators(o, path, item);   // G60 (hedefler params okunduktan sonra denetlenir)
                return _errs.Count == before ? item : null;
            }

            /// <summary>Öğenin "params" nesnesi (efekt ve G59 üretici öğesi ortak): sayı, metin ya da {"keys":[…]} (keyframe'liyse taban = ilk anahtar).</summary>
            private void ReadParams(JObject o, string path, EffectItem item)
            {
                JToken pt = o["params"];
                if (pt == null || pt.Type == JTokenType.Null) item.Params = new JObject();
                else if (!(pt is JObject)) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.paramsMustBeAnObject", "'{0}.params' nesne olmalı.", path), null, path + ".params"));
                else
                {
                    var np = new JObject();
                    foreach (var prop in ((JObject)pt).Properties())
                    {
                        JToken pv = prop.Value;
                        string pp = path + ".params." + prop.Name;
                        // Sayıları normalle: 20 ve 20.0 aynı biçimde saklansın
                        if (pv.Type == JTokenType.Integer || pv.Type == JTokenType.Float) np[prop.Name] = Suggest.NumToken(Suggest.ToDouble(pv));
                        else if (pv.Type == JTokenType.String) np[prop.Name] = new JValue((string)pv);
                        else if (pv.Type == JTokenType.Object)
                        {
                            List<Keyframe> keys = ReadKeys((JObject)pv, pp, double.MinValue, double.MaxValue);
                            if (keys != null) { item.Animations["params." + prop.Name] = keys; np[prop.Name] = Suggest.NumToken(keys[0].V); }
                        }
                        else _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mustBeANumberTextOr", "'{0}' sayı, metin ya da {{\"keys\":[…]}} olmalı.", pp), null, pp));
                    }
                    item.Params = np;
                }
            }

            /// <summary>
            /// G59: klibin "generator" nesnesi: {"id":"fx_7","effect":"gradient","params":{…}} + isteğe bağlı label, seed, intensity, mix, modulators.
            /// Bilinmeyen yerleşik kod hatadır; "user/…" kodları belge okunurken denetlenemez (kaynak render sırasında bilinir).
            /// </summary>
            private EffectItem ReadGenerator(JToken token, string path)
            {
                var o = token as JObject;
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", path), "{\"id\":\"fx_1\",\"effect\":\"gradient\",\"params\":{}}", path)); return null; }
                int before = _errs.Count;
                var item = new EffectItem();
                string id, effect, label;
                long seed;
                double v;
                if (ReadString(o, "id", path + ".id", _errs, true, out id)) { item.Id = id; CheckId(id, "fx", path + ".id"); }
                if (ReadString(o, "effect", path + ".effect", _errs, true, out effect))
                {
                    item.Effect = effect;
                    if (effect != null && !effect.StartsWith(GeneratorLibrary.UserPrefix, StringComparison.Ordinal) && GeneratorLibrary.Resolve(effect) == null)
                        _errs.Add(new EngineError(ErrorCodes.UnknownEffect, Msg.T("engine.generator.unknownGeneratorValidGenerators", "Bilinmeyen üretici: '{0}'. Geçerli üreticiler: {1}.", effect, string.Join(", ", GeneratorLibrary.Codes)),
                            Suggest.Hint(effect, GeneratorLibrary.Codes, Msg.T("engine.label.validGenerators", "geçerli üreticiler")), path + ".effect"));
                }
                if (ReadString(o, "label", path + ".label", _errs, false, out label)) item.Label = label;
                if (ReadLong(o, "seed", path + ".seed", _errs, false, 0, out seed)) item.Seed = (int)seed;
                if (ReadAnim(o, "intensity", path + ".intensity", item, "intensity", 1.0, out v, 0, 1e6)) item.Intensity = v;
                if (ReadAnim(o, "mix", path + ".mix", item, "mix", 1.0, out v)) item.Mix = v;
                ReadParams(o, path, item);
                foreach (string ignored in new[] { "startMs", "envelope", "mask", "blend", "untilEnd" })
                    if (o[ignored] != null)
                        _result.AddWarning(Msg.T("engine.document.wasIgnoredAGeneratorItemHas", "'{0}.{1}' yok sayıldı: üretici öğesinde zaman, zarf, maske ve karışım yoktur (bunlar klibindir).", path, ignored));
                item.Envelope = new EnvelopeData { AttackMs = 0, HoldMs = 1, DecayMs = 0, Curve = "linear" };   // süre ResolveUntilEnd'de klibe eşitlenir
                ReadModulators(o, path, item);
                return _errs.Count == before ? item : null;
            }

            /// <summary>G101: isteğe bağlı "motionBlur" (0–1); yoksa ya da hatalıysa null.</summary>
            private double? ReadMotionBlur(JObject o, string path)
            {
                double v;
                JToken t = o["motionBlur"];
                if (t == null || t.Type == JTokenType.Null) return null;
                return ReadDouble(o, "motionBlur", path + ".motionBlur", _errs, 0, 1, 0, out v) ? v : (double?)null;
            }

            /// <summary>G57-B: isteğe bağlı "blend" alanı. Yoksa null; geçersiz addan hata (geçerli modlar + "bunu mu demek istediniz").</summary>
            private string ReadBlend(JObject o, string path)
            {
                JToken t = o["blend"];
                if (t == null || t.Type == JTokenType.Null) return null;
                if (t.Type != JTokenType.String)
                {
                    _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.blendMustBeTextGot", "'{0}.blend' metin olmalı, verilen {1}.", path, t.ToString(Formatting.None)), Msg.T("engine.document.validModes", "geçerli modlar: {0}", string.Join(", ", BlendModes.Names)), path + ".blend"));
                    return null;
                }
                string name = (string)t;
                MessageText err = BlendModes.Check(name);
                if (err != null) { _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.blend", "'{0}.blend': {1}", path, err), null, path + ".blend")); return null; }
                return name;
            }

            private ClipItem ReadClip(JToken token, string path, string trackKind, ProjectDocument doc)
            {
                var o = token as JObject;
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", path), null, path)); return null; }
                int before = _errs.Count;
                var c = new ClipItem();
                string id, mediaId;
                long start, n;
                double v;
                if (ReadString(o, "id", path + ".id", _errs, true, out id)) { c.Id = id; CheckId(id, "cl", path + ".id"); }
                if (ReadLong(o, "startMs", path + ".startMs", _errs, true, 0, out start)) c.StartMs = start;

                MediaRef media = null;
                JToken gt = o["generator"];
                bool isGenerator = gt != null && gt.Type != JTokenType.Null;
                bool hasMedia = o["media"] != null && o["media"].Type != JTokenType.Null;
                if (isGenerator)
                {
                    // G59: kaynağı formül olan klip (medyasız, süreli)
                    if (hasMedia)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.clipHasBothMediaAndGenerator", "'{0}' klibinde hem 'media' hem 'generator' var: klibin tek bir kaynağı olur.", path),
                            Msg.T("engine.document.deleteGeneratorForAClipFrom", "dosyadan klip için 'generator'ı, formülle çizilen katman için 'media'yı silin"), path + ".generator"));
                    if (trackKind != VideoKind)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.aGeneratorClipCanOnlyBe", "'{0}': üretici klibi yalnız \"video\" izinde olur (ses izine konamaz).", path), Msg.T("engine.document.moveTheClipToAVideo", "klibi bir video izine taşıyın"), path + ".generator"));
                    c.Generator = ReadGenerator(gt, path + ".generator");
                }
                else if (!hasMedia)
                    _errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.document.theMediaFieldIsMissing", "'{0}.media' alanı eksik.", path),
                        Msg.T("engine.document.theClipNeedsASourceMedia", "klibin kaynağı gerekir: dosyadan klip için \"media\":\"md_1\", formülle çizilen katman için \"generator\":{\"id\":\"fx_1\",\"effect\":\"gradient\",\"params\":{}}"), path + ".media"));
                else if (ReadString(o, "media", path + ".media", _errs, true, out mediaId))
                {
                    c.Media = mediaId;
                    media = doc.FindMedia(mediaId);
                    if (media == null)
                        _errs.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.document.mediaRefersToWhichIsNot", "'{0}.media' medya havuzunda olmayan '{1}' kimliğine başvuruyor.", path, mediaId),
                            Suggest.Hint(mediaId, doc.MediaPool.Select(m => m.Id), Msg.T("engine.label.poolMedia", "havuzdaki medyalar")), path + ".media"));
                    else if (trackKind == VideoKind && media.Kind == MediaRef.AudioKind)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.audioMediaIsOnAVideo", "Video izine ses medyası ('{0}') konmuş.", mediaId), Msg.T("engine.document.audioMediaGoesOnAnAudio", "ses medyası \"audio\" türünde bir ize konur"), path + ".media"));
                    else if (trackKind == AudioKind && media.Kind == MediaRef.ImageKind)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.imageMediaIsOnAnAudio", "Ses izine görüntü medyası ('{0}') konmuş.", mediaId), Msg.T("engine.document.anImageGoesOnAVideo", "görüntü \"video\" türünde bir ize konur"), path + ".media"));
                }
                if (_errs.Count > before) return null;

                JToken freezeToken = o["freezeAtMs"], reverseToken = o["reverse"];
                bool frozen = freezeToken != null && freezeToken.Type != JTokenType.Null;   // G68
                if (frozen && (isGenerator || media.Kind != MediaRef.VideoKind || trackKind != VideoKind))
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.freezeatmsIsOnlyForAVideo", "'{0}.freezeAtMs' yalnız video izindeki video medyalı klipte olur (donmuş kare).", path),
                        Msg.T("engine.document.deleteTheFieldOrPutThe", "alanı silin ya da klibi video medyasıyla bir video izine koyun"), path + ".freezeAtMs"));
                if (reverseToken != null && reverseToken.Type != JTokenType.Null)
                {
                    if (reverseToken.Type != JTokenType.Boolean)
                        _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.reverseMustBeTrueFalseGot", "'{0}.reverse' true/false olmalı, verilen {1}.", path, reverseToken.ToString(Formatting.None)), Msg.T("engine.document.writeTrueForReversePlaybackOr", "ters oynatma için true yazın ya da alanı silin"), path + ".reverse"));
                    else if ((bool)reverseToken)
                    {
                        if (frozen || isGenerator || media.Kind == MediaRef.ImageKind)
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.reverseAFrozenPieceImageOr", "'{0}.reverse': donmuş parça, görüntü ve üretici klibi ters oynatılamaz (oynayan bir kaynağı yok).", path),
                                Msg.T("engine.document.deleteTheReverseField", "'reverse' alanını silin"), path + ".reverse"));
                        else c.Reverse = true;
                    }
                }

                if (isGenerator || media.Kind == MediaRef.ImageKind)
                {
                    if (ReadLong(o, "durationMs", path + ".durationMs", _errs, true, 1, out n)) c.DurationMs = n;
                }
                else if (frozen)
                {
                    // G68: donmuş parça: süre + kaynak anı; in/out/hız yok
                    if (ReadLong(o, "durationMs", path + ".durationMs", _errs, true, 1, out n)) c.DurationMs = n;
                    if (ReadLong(o, "freezeAtMs", path + ".freezeAtMs", _errs, true, 0, out n)) c.FreezeAtMs = n;
                    if (media.Kind == MediaRef.VideoKind && c.FreezeAtMs.HasValue && c.FreezeAtMs.Value >= media.DurationMs)
                        _errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.freezeatmsIsOutsideTheMediaThe", "'{0}.freezeAtMs' {1} medyanın dışında (medya {2} ms).", path, c.FreezeAtMs.Value, media.DurationMs),
                            Msg.T("engine.document.v0FreezeatmsIsRequired", "0 ≤ freezeAtMs < {0} olmalı", media.DurationMs), path + ".freezeAtMs"));
                    foreach (string unused in new[] { "inMs", "outMs", "speed" })
                        if (o[unused] != null)
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.isNotAllowedOnAFrozen", "'{0}.{1}' donmuş parçada olmaz: tek kare {2} ms gösterilir.", path, unused, (c.DurationMs ?? 0)),
                                Msg.T("engine.document.deleteTheFieldDurationmsForThe", "'{0}' alanını silin; süre için durationMs, kare için freezeAtMs", unused), path + "." + unused));
                }
                else
                {
                    long inMs, outMs;
                    if (ReadLong(o, "inMs", path + ".inMs", _errs, true, 0, out inMs)) c.InMs = inMs;
                    if (ReadLong(o, "outMs", path + ".outMs", _errs, true, 1, out outMs)) c.OutMs = outMs;
                    if (_errs.Count == before && (c.OutMs <= c.InMs || c.OutMs > media.DurationMs))
                        _errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.hasAnInvalidSourceRangeInms", "'{0}' kaynak aralığı geçersiz: inMs {1}, outMs {2} (medya {3} ms).", path, c.InMs, c.OutMs, media.DurationMs),
                            Msg.T("engine.timeline.v0InmsOutmsIsRequired", "0 ≤ inMs < outMs ≤ {0} olmalı", media.DurationMs), path + ".outMs"));
                    if (ReadAnim(o, "speed", path + ".speed", c, "speed", 1.0, out v)) c.Speed = v;
                }

                if (trackKind == VideoKind)
                {
                    c.Transform = ReadTransform(o, path, c, false);
                    c.MotionBlur = ReadMotionBlur(o, path);
                    c.Effects = new List<EffectItem>();
                    JToken ft = o["effects"];
                    if (ft != null && ft.Type != JTokenType.Null)
                    {
                        var fa = ft as JArray;
                        if (fa == null) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.effectsMustBeAnArray", "'{0}.effects' dizi olmalı.", path), null, path + ".effects"));
                        else
                            for (int i = 0; i < fa.Count; i++)
                            {
                                EffectItem e = ReadEffect(fa[i], path + ".effects[" + i + "]");
                                if (e != null) c.Effects.Add(e);
                            }
                    }
                    c.Mask = ReadMask(o, path, c);
                }
                if (ReadAnim(o, "volume", path + ".volume", c, "volume", 1.0, out v)) c.Volume = v;
                if (ReadLong(o, "fadeInMs", path + ".fadeInMs", _errs, false, 0, out n)) c.FadeInMs = n;
                if (ReadLong(o, "fadeOutMs", path + ".fadeOutMs", _errs, false, 0, out n)) c.FadeOutMs = n;
                string cb = ReadBlend(o, path);
                if (cb != null) c.Blend = cb;   // G57-B
                ReadModulators(o, path, c);   // G60
                return _errs.Count == before ? c : null;
            }

            private TextItem ReadText(JToken token, string path)
            {
                var o = token as JObject;
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", path), null, path)); return null; }
                int before = _errs.Count;
                var x = new TextItem();
                string id, text;
                long start, dur;
                if (ReadString(o, "id", path + ".id", _errs, true, out id)) { x.Id = id; CheckId(id, "tx", path + ".id"); }
                if (ReadString(o, "text", path + ".text", _errs, true, out text)) x.Text = text;
                if (ReadLong(o, "startMs", path + ".startMs", _errs, true, 0, out start)) x.StartMs = start;
                if (ReadLong(o, "durationMs", path + ".durationMs", _errs, true, 1, out dur)) x.DurationMs = dur;
                x.Transform = ReadTransform(o, path, x, true);
                x.MotionBlur = ReadMotionBlur(o, path);
                string xb = ReadBlend(o, path);
                if (xb != null) x.Blend = xb;   // G57-B
                JToken st = o["style"];
                if (st != null && st.Type != JTokenType.Null)
                {
                    // G44: stil artık doğrulanır (alan adları, aralıklar, eğri adları); belgede yine olduğu gibi (yalnız yazılanlar) saklanır
                    if (st.Type != JTokenType.Object) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.styleMustBeAnObject", "'{0}.style' nesne olmalı.", path), Msg.T("engine.document.orFontInterSizepx64", "{} ya da {\"font\":\"Inter\",\"sizePx\":64}"), path + ".style"));
                    else
                    {
                        x.Style = (JObject)st.DeepClone();
                        TextStyleSpec.Parse(x.Style, path + ".style", _errs);
                    }
                }
                JToken wt = o["words"];
                if (wt != null && wt.Type != JTokenType.Null)
                {
                    var wa = wt as JArray;
                    if (wa == null) _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.wordsMustBeAnArray", "'{0}.words' dizi olmalı.", path), Msg.T("engine.document.textHelloStartms0Durationms400", "[{\"text\":\"Merhaba\",\"startMs\":0,\"durationMs\":400}]"), path + ".words"));
                    else
                    {
                        var list = new List<TextWord>();
                        int wbefore = _errs.Count;
                        for (int wi = 0; wi < wa.Count; wi++)
                        {
                            var wo = wa[wi] as JObject;
                            string wp = path + ".words[" + wi + "]";
                            if (wo == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", wp), Msg.T("engine.document.textHelloStartms0Durationms4002", "{\"text\":\"Merhaba\",\"startMs\":0,\"durationMs\":400}"), wp)); continue; }
                            var w = new TextWord();
                            string wtext;
                            long ws, wd;
                            if (ReadString(wo, "text", wp + ".text", _errs, true, out wtext)) w.Text = wtext;
                            if (ReadLong(wo, "startMs", wp + ".startMs", _errs, true, 0, out ws)) w.StartMs = ws;
                            if (ReadLong(wo, "durationMs", wp + ".durationMs", _errs, true, 1, out wd)) w.DurationMs = wd;
                            list.Add(w);
                        }
                        if (_errs.Count == wbefore)
                        {
                            TextWordRules.Check(list, x.DurationMs, path + ".words", _errs);
                            if (list.Count > 0) x.Words = list;
                        }
                    }
                }
                ReadModulators(o, path, x);   // G60
                return _errs.Count == before ? x : null;
            }

            private TransformData ReadTransform(JObject owner, string path, IAnimatable anim, bool text)
            {
                var t = text ? TransformData.ForText(0.5, 0.85) : new TransformData();
                JToken tt = owner["transform"];
                if (tt == null || tt.Type == JTokenType.Null) return t;
                var o = tt as JObject;
                string p = path + ".transform";
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", p), null, p)); return t; }
                double v;
                bool b;
                if (ReadAnim(o, "x", p + ".x", anim, "transform.x", t.X, out v)) t.X = v;
                if (ReadAnim(o, "y", p + ".y", anim, "transform.y", t.Y, out v)) t.Y = v;
                if (ReadAnim(o, "scale", p + ".scale", anim, "transform.scale", 1.0, out v)) t.Scale = v;
                if (ReadAnim(o, "rotationDeg", p + ".rotationDeg", anim, "transform.rotationDeg", 0, out v)) t.RotationDeg = v;
                if (ReadAnim(o, "opacity", p + ".opacity", anim, "transform.opacity", 1.0, out v)) t.Opacity = v;
                if (text) return t;
                if (ReadDouble(o, "anchorX", p + ".anchorX", _errs, 0, 1, 0.5, out v)) t.AnchorX = v;
                if (ReadDouble(o, "anchorY", p + ".anchorY", _errs, 0, 1, 0.5, out v)) t.AnchorY = v;
                if (ReadBool(o, "flipH", p + ".flipH", out b)) t.FlipH = b;
                if (ReadBool(o, "flipV", p + ".flipV", out b)) t.FlipV = b;
                JToken ct = o["crop"];
                if (ct != null && ct.Type != JTokenType.Null)
                {
                    var co = ct as JObject;
                    if (co == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.cropMustBeAnObject", "'{0}.crop' nesne olmalı.", p), "{\"l\":0,\"t\":0,\"r\":0,\"b\":0}", p + ".crop")); return t; }
                    if (ReadAnim(co, "l", p + ".crop.l", anim, "transform.crop.l", 0, out v)) t.Crop.L = v;
                    if (ReadAnim(co, "t", p + ".crop.t", anim, "transform.crop.t", 0, out v)) t.Crop.T = v;
                    if (ReadAnim(co, "r", p + ".crop.r", anim, "transform.crop.r", 0, out v)) t.Crop.R = v;
                    if (ReadAnim(co, "b", p + ".crop.b", anim, "transform.crop.b", 0, out v)) t.Crop.B = v;
                    if (t.Crop.L + t.Crop.R >= 1 || t.Crop.T + t.Crop.B >= 1)
                        _errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.cropCutsAwayTheWholePicture", "'{0}.crop' görüntünün tamamını kesiyor (l+r ve t+b 1'den küçük olmalı).", p), Msg.T("engine.document.eGL01R", "örn. {\"l\":0.1,\"r\":0.1}"), p + ".crop"));
                }
                return t;
            }

            private MaskData ReadMask(JObject owner, string path, IAnimatable anim)
            {
                JToken mt = owner["mask"];
                if (mt == null || mt.Type == JTokenType.Null) return null;
                string p = path + ".mask";
                var o = mt as JObject;
                if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mustBeAnObjectOrNull", "'{0}' nesne ya da null olmalı.", p), "{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":0.5,\"feather\":0.1,\"invert\":false}", p)); return null; }
                var m = new MaskData();
                string shape;
                double v;
                bool b;
                if (ReadString(o, "shape", p + ".shape", _errs, true, out shape))
                {
                    if (Array.IndexOf(MaskData.Shapes, shape) < 0)
                        _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.timeline.unknownMaskShape", "Bilinmeyen maske şekli: '{0}'.", shape),
                            Msg.Concat(Suggest.Hint(shape, MaskData.Shapes, Msg.T("engine.label.validShapes", "geçerli şekiller")), Msg.T("engine.common.pathAndFourierNotYet", " (\"path\" ve \"fourier\" henüz yok)")), p + ".shape"));
                    else m.Shape = shape;
                }
                if (ReadAnim(o, "x", p + ".x", anim, "mask.x", 0.5, out v)) m.X = v;
                if (ReadAnim(o, "y", p + ".y", anim, "mask.y", 0.5, out v)) m.Y = v;
                if (ReadAnim(o, "w", p + ".w", anim, "mask.w", 1.0, out v)) m.W = v;
                if (ReadAnim(o, "h", p + ".h", anim, "mask.h", 1.0, out v)) m.H = v;
                if (ReadAnim(o, "feather", p + ".feather", anim, "mask.feather", 0, out v)) m.Feather = v;
                if (ReadBool(o, "invert", p + ".invert", out b)) m.Invert = b;
                return m;
            }

            private void ReadGroups(JObject root, ProjectDocument doc)
            {
                JToken gt = root["groups"];
                if (gt == null || gt.Type == JTokenType.Null) return;
                var arr = gt as JArray;
                if (arr == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.groupsMustBeAnArray", "'groups' dizi olmalı."), null, "groups")); return; }
                var member = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < arr.Count; i++)
                {
                    string p = "groups[" + i + "]";
                    var o = arr[i] as JObject;
                    if (o == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", p), null, p)); continue; }
                    var g = new ItemGroup();
                    string id, label;
                    long pack;
                    if (ReadString(o, "id", p + ".id", _errs, true, out id)) { g.Id = id; CheckId(id, "gr", p + ".id"); }
                    if (ReadString(o, "label", p + ".label", _errs, false, out label)) g.Label = label;
                    JToken sp = o["sourcePackId"];
                    if (sp != null && sp.Type != JTokenType.Null && ReadLong(o, "sourcePackId", p + ".sourcePackId", _errs, false, 0, out pack)) g.SourcePackId = (int)pack;
                    if (o["recipe"] != null && o["recipe"].Type != JTokenType.Null)
                    {
                        string problem;
                        g.Recipe = GroupRecipe.Read(o["recipe"], out problem);
                        if (g.Recipe == null)
                            _result.AddWarning(Msg.T("engine.document.groupRecipeIgnored", "'{0}' grubunun tarifi okunamadı ({1}); grup düz grup olarak açıldı, vuruşlara yeniden dizilemez.", g.Id ?? p, p + "." + problem));
                    }
                    var items = o["items"] as JArray;
                    if (items == null) { _errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.document.theItemsArrayIsMissing", "'{0}.items' dizisi eksik.", p), "[\"fx_1\",\"fx_2\"]", p + ".items")); continue; }
                    if (items.Count == 0) _errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.itemsIsEmptyAGroupNeeds", "'{0}.items' boş: grup en az bir öğe içermeli.", p), Msg.T("engine.document.deleteTheEmptyGroup", "boş grubu silin"), p + ".items"));
                    for (int k = 0; k < items.Count; k++)
                    {
                        string ip = p + ".items[" + k + "]";
                        if (items[k].Type != JTokenType.String) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mustBeAnIdText", "'{0}' kimlik metni olmalı.", ip), null, ip)); continue; }
                        string itemId = (string)items[k];
                        if (doc.FindItem(itemId) == null && doc.FindClip(itemId) == null && doc.FindText(itemId) == null)
                            _errs.Add(new EngineError(ErrorCodes.NotFound, Msg.T("engine.document.groupContainsItemWhichIsNot", "Grup '{0}' belgede olmayan '{1}' öğesini içeriyor.", g.Id, itemId), Msg.T("engine.document.aGroupOnlyHoldsIdsOf", "grup yalnız var olan efekt/klip/yazı kimliklerini içerir"), ip));
                        else if (member.ContainsKey(itemId))
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.isInTwoGroupsAnd", "'{0}' iki grupta birden: '{1}' ve '{2}'.", itemId, member[itemId], g.Id), Msg.T("engine.document.anItemCanBeInAt", "bir öğe en fazla bir grupta olabilir"), ip));
                        else member[itemId] = g.Id;
                        g.Items.Add(itemId);
                    }
                    doc.Groups.Add(g);
                }
            }

            private void ReadMarkers(JObject root, ProjectDocument doc)
            {
                var markersArr = root["markers"] as JArray;
                if (root["markers"] != null && root["markers"].Type != JTokenType.Null && markersArr == null)
                    _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.markersMustBeAnArray", "'markers' dizi olmalı."), null, "markers"));
                else if (markersArr != null)
                    for (int mi = 0; mi < markersArr.Count; mi++)
                    {
                        string mp = "markers[" + mi + "]";
                        var mo = markersArr[mi] as JObject;
                        if (mo == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.modulator.mustBeAnObject", "'{0}' nesne olmalı.", mp), null, mp)); continue; }
                        var marker = new Marker();
                        string id, label;
                        long at;
                        if (ReadString(mo, "id", mp + ".id", _errs, true, out id)) { marker.Id = id; CheckId(id, "mk", mp + ".id"); }
                        if (ReadLong(mo, "atMs", mp + ".atMs", _errs, true, 0, out at)) marker.AtMs = at;
                        if (ReadString(mo, "label", mp + ".label", _errs, false, out label)) marker.Label = label;
                        doc.Markers.Add(marker);
                    }
            }

            private void ReadCounters(JObject root, ProjectDocument doc)
            {
                // Elle düzenlenmiş dosyada sayaç belgedeki en büyük numaradan küçükse yükselt
                var countersObj = root["idCounters"] as JObject;
                if (root["idCounters"] != null && countersObj == null)
                    _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.idcountersMustBeAnObject", "'idCounters' nesne olmalı."), null, "idCounters"));
                foreach (string prefix in CounterPrefixes)
                {
                    long n = 0;
                    if (countersObj != null && countersObj[prefix] != null)
                        ReadLong(countersObj, prefix, "idCounters." + prefix, _errs, false, 0, out n);
                    doc.IdCounters[prefix] = (int)Math.Max(n, _max[prefix]);
                }
                if (countersObj != null)
                    foreach (var p in countersObj.Properties().Where(p => !CounterPrefixes.Contains(p.Name)))
                    {
                        long n;
                        if (ReadLong(countersObj, p.Name, "idCounters." + p.Name, _errs, false, 0, out n)) doc.IdCounters[p.Name] = (int)n;
                    }
                if (_maxTransition > 0)   // G53: tr_N sayacı belgedeki en büyük numaranın altına düşmesin (yalnız geçiş varsa; geçişsiz belgede sayaç yazılmaz)
                {
                    int cur;
                    doc.IdCounters.TryGetValue("tr", out cur);
                    if (cur < _maxTransition) doc.IdCounters["tr"] = _maxTransition;
                }
            }

            // ---- Ortak denetimler

            private void CheckId(string id, string prefix, string path)
            {
                Match m = IdPatterns[prefix].Match(id);
                if (!m.Success)
                {
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.theIdMustHaveTheForm2", "Kimlik '{0}_<sayı>' biçiminde olmalı, verilen '{1}'.", prefix, id), Msg.T("engine.document.eG1", "örn. {0}_1", prefix), path));
                    return;
                }
                CheckUnique(id, path);
                int n;
                if (int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > _max[prefix]) _max[prefix] = n;
            }

            private void CheckUnique(string id, string path)
            {
                if (!_ids.Add(id))
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.idIsUsedMoreThanOnce", "Kimlik '{0}' birden fazla yerde kullanılmış.", id), Msg.T("engine.document.everyItemNeedsAUniqueId", "her öğenin kimliği benzersiz olmalı"), path));
            }

            /// <summary>Sayı ya da {"keys":[…]}: başarılıysa değer (keyframe'liyse ilk anahtarın v'si) ve anahtarlar owner.Animations'a.</summary>
            private bool ReadAnim(JObject o, string name, string path, IAnimatable owner, string animPath, double fallback, out double value, double? minOverride = null, double? maxOverride = null)
            {
                double min, max;
                AnimPaths.TryRange(animPath, out min, out max);
                if (minOverride.HasValue) min = minOverride.Value;
                if (maxOverride.HasValue) max = maxOverride.Value;
                JToken t = o[name];
                if (t != null && t.Type == JTokenType.Object)
                {
                    value = fallback;
                    List<Keyframe> keys = ReadKeys((JObject)t, path, min, max);
                    if (keys == null) return false;
                    owner.Animations[animPath] = keys;
                    value = keys[0].V;
                    return true;
                }
                return ReadDouble(o, name, path, _errs, min, max, fallback, out value);
            }

            private List<Keyframe> ReadKeys(JObject o, string path, double min, double max)
            {
                int before = _errs.Count;
                var arr = o["keys"] as JArray;
                foreach (JProperty extra in o.Properties().Where(p => p.Name != "keys"))
                    _errs.Add(new EngineError(ErrorCodes.UnknownArg, Msg.T("engine.document.unknownFieldIn", "'{0}' içinde bilinmeyen alan: '{1}'.", path, extra.Name), Msg.T("engine.document.aKeyframeObjectOnlyHasKeys", "keyframe nesnesi yalnız \"keys\" içerir"), path + "." + extra.Name));
                if (arr == null)
                {
                    _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mustBeANumberOrKeys", "'{0}' sayı ya da {{\"keys\":[…]}} olmalı.", path), Msg.T("engine.document.eGKeysTms0V", "örn. {\"keys\":[{\"tMs\":0,\"v\":0,\"ease\":\"smooth\"},{\"tMs\":500,\"v\":40}]}"), path));
                    return null;
                }
                var keys = new List<Keyframe>();
                for (int i = 0; i < arr.Count; i++)
                {
                    string kp = path + ".keys[" + i + "]";
                    var ko = arr[i] as JObject;
                    if (ko == null) { _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mustBeAnObjectTmsV", "'{0}' nesne olmalı: {{\"tMs\":..,\"v\":..}}.", kp), null, kp)); continue; }
                    long tMs;
                    double v;
                    string ease;
                    var k = new Keyframe();
                    if (ReadLong(ko, "tMs", kp + ".tMs", _errs, true, 0, out tMs)) k.TMs = tMs;
                    if (ko["v"] == null) _errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.document.theVFieldIsMissing", "'{0}.v' alanı eksik.", kp), null, kp + ".v"));
                    else if (ReadDouble(ko, "v", kp + ".v", _errs, min, max, 0, out v)) k.V = v;
                    if (ReadString(ko, "ease", kp + ".ease", _errs, false, out ease) && ease != null)
                    {
                        string easeErr;
                        if (!Easing.IsValid(ease, out easeErr))
                            _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.layer.unknownCurve", "Bilinmeyen eğri: '{0}'.", ease), Msg.Concat(Suggest.Hint(ease, Easing.Names, Msg.T("engine.label.validCurves", "geçerli eğriler")), Msg.T("engine.common.orBezierDetails", " (ya da cubic-bezier(x1, y1, x2, y2); ayrıntı: listCurves)")), kp + ".ease"));
                        else k.Ease = ease;
                    }
                    keys.Add(k);
                }
                if (_errs.Count > before) return null;
                string problem = Animatable.Validate(keys);
                if (problem != null)
                {
                    _errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.document.keysIsNotWellFormed", "'{0}.keys' kurallı değil: {1}.", path, problem),
                        Msg.T("engine.document.keysMustBeInAscendingTms", "anahtarlar tMs'e göre artan sırada ve her tMs bir kez olmalı; şu anki tMs'ler: {0}", Animatable.KeysText(keys)), path + ".keys"));
                    return null;
                }
                return keys;
            }

            private bool ReadBool(JObject o, string name, string path, out bool value)
            {
                value = false;
                JToken t = o[name];
                if (t == null || t.Type == JTokenType.Null) return false;
                if (t.Type != JTokenType.Boolean)
                {
                    _errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.document.mustBeTrueFalseGot", "'{0}' true/false olmalı, verilen {1}.", path, t.ToString(Formatting.None)), null, path));
                    return false;
                }
                value = (bool)t;
                return true;
            }
        }

        // ---- Alan okuyucular: hatayı errs'e yazar, başarıyla okuduysa true ----

        private static bool ReadString(JObject o, string name, string path, List<EngineError> errs, bool required, out string value)
        {
            value = null;
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null)
            {
                if (required) { errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.document.theFieldIsMissing", "'{0}' alanı eksik.", path), null, path)); return false; }
                return true;
            }
            if (t.Type != JTokenType.String)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.textStyle.mustBeTextGot", "'{0}' metin olmalı, verilen {1}.", path, t.ToString(Formatting.None)), null, path));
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
                if (required) { errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.document.theFieldIsMissing", "'{0}' alanı eksik.", path), null, path)); return false; }
                return true;
            }
            if (t.Type != JTokenType.Integer)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.effect.mustBeAWholeNumberGot", "'{0}' tamsayı olmalı, verilen {1}.", path, t.ToString(Formatting.None)), null, path));
                return false;
            }
            value = (long)t;
            if (value < min)
            {
                errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.document.mustBeAtLeastGot", "'{0}' en az {1} olmalı, verilen {2}.", path, min, value), Msg.T("engine.document.validRangeAndAbove", "geçerli aralık {0} ve üstü", min), path));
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
                errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.effect.mustBeANumberGot", "'{0}' sayı olmalı, verilen {1}.", path, t.ToString(Formatting.None)), null, path));
                return false;
            }
            value = Suggest.ToDouble(t);
            if (value < min || value > max)
            {
                errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.effect.mustBeInGot", "'{0}' {1}..{2} aralığında olmalı, verilen {3}.", path, Suggest.Num(min), Suggest.Num(max), Suggest.Num(value)),
                    Msg.T("engine.timeline.validRange", "geçerli aralık {0}..{1}", Suggest.Num(min), Suggest.Num(max)), path));
                return false;
            }
            return true;
        }
    }
}
