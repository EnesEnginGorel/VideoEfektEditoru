using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G59 üretici komutları: addGenerator, setGenerator; ayrıca öteki komutların üretici öğesi / üretici klibiyle karşılaşınca ne yapacağı (<see cref="Guard"/>).
    /// Taşıma, kırpma, bölme, silme sıradan klip komutlarıyla yapılır (üretici klip görüntü klibi gibi süreli bir kliptir).
    /// </summary>
    internal static class GeneratorCommands
    {
        public const long DefaultDurationMs = 5000;

        /// <summary>Üretici öğesinin (fx_N) parametrelerini/keyframe'lerini okuyup yazan komutlar: efekt tanımı üretici kitaplığından da çözülür.</summary>
        private static readonly HashSet<string> ItemCommands = new HashSet<string>(StringComparer.Ordinal)
        {
            "setParam", "applyStyle", "randomizeParams", "setItem", "setKeyframe", "setKeyframes", "removeKeyframe", "clearKeyframes", "moveKeyframe",
            "setModulator", "removeModulator", "clearModulators"
        };

        internal static JObject AddProps()
        {
            return new JObject
            {
                ["generator"] = S.Str("Üretici kodu: gradient, meshgrad, pattern, noise, plasma, aurora, lensflare, solid, bokehkure (liste ve parametreler: vfxcli catalog --generators; kullanıcınınki \"user/<kod>\")."),
                ["startMs"] = S.Int("Zaman çizgisinde başladığı an, ms (varsayılan 0).", 0),
                ["durationMs"] = S.Int("Süre, ms (varsayılan " + DefaultDurationMs + ").", 1, ProjectDocument.MaxVideolessDurationMs),
                ["track"] = S.Str("İsteğe bağlı video izi kimliği. Verilmezse aralığı boş MEVCUT video izi (en üstteki), yoksa üstte yeni iz."),
                ["params"] = S.FreeObj("Parametre adı → değer; verilmeyenler üreticinin varsayılanından. Seçim parametresi adıyla da verilir (\"kind\":\"Dama\")."),
                ["blend"] = S.Enum("Klibin karışım modu: " + string.Join(", ", BlendModes.Names) + ". Verilmezse üreticinin varsayılanı (ışık üreticileri screen, ötekiler normal).", BlendModes.Names),
                ["seed"] = S.Int("Rastgelelik tohumu (gürültü, akış fazı); verilmezse rastgele seçilir ve belgede saklanır.", 1, 16777215)
            };
        }

        internal static JObject SetProps()
        {
            return new JObject
            {
                ["clip"] = S.Str("Üretici klibinin kimliği, ör. \"cl_4\"."),
                ["generator"] = S.Str("Yeni üretici kodu (aynı adlı ve uyumlu parametreler korunur).")
            };
        }

        // ---------------------------------------------------------------- addGenerator

        public static void AddGenerator(CommandContext c, JObject a, string p)
        {
            string code = (string)a["generator"];
            EffectDescriptor d = Resolve(c, code, p + ".generator");
            if (d == null) return;
            long start = a["startMs"] != null ? CommandContext.Long(a, "startMs") : 0;
            long duration = a["durationMs"] != null ? CommandContext.Long(a, "durationMs") : DefaultDurationMs;

            Track track = null;
            if (a["track"] != null)
            {
                string trackId = (string)a["track"];
                track = c.Doc.FindTrack(trackId);
                if (track == null)
                {
                    c.Err(ErrorCodes.NotFound, Msg.T("engine.generator.noTrackWithId", "'{0}' kimlikli iz bulunamadı.", trackId), Suggest.Hint(trackId, c.Doc.Tracks.Select(t => t.Id), Msg.T("engine.label.existingTracks", "mevcut izler")), p + ".track");
                    return;
                }
                if (track.Kind != ProjectDocument.VideoKind)
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.aGeneratorClipCanOnlyGo", "Üretici klibi yalnız \"video\" izine konur; '{0}' {1} izi.", trackId, track.Kind),
                        Msg.Concat(Suggest.Hint("", c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Select(t => t.Id), Msg.T("engine.label.videoTracks", "video izleri")), Msg.T("engine.common.orOmitTrack", " (ya da 'track' vermeyin)")), p + ".track");
                    return;
                }
                if (!TimelineCommands.CheckFree(c, track, start, duration, null, p + ".startMs")) return;
            }

            EffectItem item = BuildItem(c, code, d, a["params"] as JObject, a["seed"], p);
            if (item == null) return;
            JObject setParams = a["params"] as JObject;
            if (setParams != null) EffectCommands.WarnInactive(c, d, item, setParams.Properties().Select(x => x.Name));   // G80 (BuildItem'ın alt bağlamındaki uyarılar atılır)

            if (track == null)
            {
                // G65 addClip kuralı: aralığı boş, kilitsiz MEVCUT video izi (en üstteki); hiçbirinde yer yoksa yeni iz
                for (int i = c.Doc.Tracks.Count - 1; i >= 0 && track == null; i--)
                {
                    Track cand = c.Doc.Tracks[i];
                    if (cand.Kind != ProjectDocument.VideoKind || cand.Locked) continue;
                    if (Timeline.OverlapWith(cand, start, duration, null) == null) track = cand;
                }
                if (track == null)
                {
                    track = new Track { Id = c.Doc.NextTrackId(ProjectDocument.VideoKind), Kind = ProjectDocument.VideoKind };
                    TimelineCommands.InsertTrack(c.Doc, track);
                    c.Warnings.Add(Msg.T("engine.generator.newTrackCreated", "Yeni iz oluşturuldu: '{0}' ({1}).", track.Id, track.Kind));
                }
            }

            var clip = new ClipItem
            {
                Id = c.Doc.NextId("cl"), StartMs = start, DurationMs = duration,
                Transform = new TransformData(), Effects = new List<EffectItem>(),
                Blend = a["blend"] != null ? (string)a["blend"] : d.Meta.Blend
            };
            item.Id = c.Doc.NextId("fx");
            clip.Generator = item;
            track.Clips.Add(clip);
            c.Created.Add(clip.Id);
            c.Created.Add(item.Id);
            c.HistorySummary = Msg.T("engine.history.nameAtSeconds", "{0} {1} sn'de", Msg.Name("effect", d.Meta.Code, d.Meta.Name), Msg.Dec(start / 1000.0, "0.0##"));
        }

        // ---------------------------------------------------------------- setGenerator

        /// <summary>
        /// Klibin üreticisini değiştirir. Aynı adlı parametre yeni üreticide geçerliyse korunur (seçimde SEÇENEK ADI eşleşmeli); gerisi yeni varsayılan olur
        /// ve uyarıda sayılır. Uymayan parametrelerin keyframe ve modülatörleri silinir. Kimlik, tohum, güç ve karışım yüzdesi aynı kalır.
        /// Klip karışımı eski üreticinin varsayılanındaysa yeni üreticinin varsayılanına geçer; kullanıcı elle seçtiyse korunur.
        /// </summary>
        public static void SetGenerator(CommandContext c, JObject a, string p)
        {
            string id = (string)a["clip"];
            ClipItem clip = c.Doc.FindClip(id);
            if (clip == null || clip.Generator == null)
            {
                c.Err(ErrorCodes.NotFound, clip == null ? Msg.T("engine.beat.noClipWithId", "'{0}' kimlikli klip bulunamadı.", id) : Msg.T("engine.generator.isNotAGeneratorClip", "'{0}' bir üretici klibi değil (kaynağı medya).", id),
                    Msg.Concat(Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Generator != null).Select(x => x.Id), Msg.T("engine.label.generatorClips", "üretici klipleri")), Msg.T("engine.common.addGeneratorForNew", " (yeni üretici için addGenerator)")), p + ".clip");
                return;
            }
            string code = (string)a["generator"];
            EffectDescriptor next = Resolve(c, code, p + ".generator");
            if (next == null) return;
            EffectItem item = clip.Generator;
            if (item.Effect == code) { c.NoChange = true; return; }
            EffectDescriptor prev = GeneratorLibrary.Resolve(c.Effects, item.Effect);

            EffectItem fresh = BuildItem(c, code, next, null, new JValue((long)Math.Max(1, item.Seed)), p);
            if (fresh == null) return;
            var kept = new HashSet<string>(StringComparer.Ordinal);
            var dropped = new List<string>();
            foreach (JProperty old in item.Params.Properties())
            {
                EffectParam np = next.Params.FirstOrDefault(x => x.Name == old.Name);
                EffectParam op = prev != null ? prev.Params.FirstOrDefault(x => x.Name == old.Name) : null;
                // yalnız kullanıcının dokunduğu ayarlar (varsayılandan farklı, keyframe'li ya da modülatörlü) uyarıda sayılır: yoksa her değişimde uzun liste çıkar
                bool touched = op == null || !IsDefaultValue(old.Value, op) || item.Animations.ContainsKey("params." + old.Name) || item.Modulators.Any(m => m.Target == "params." + old.Name);
                if (np == null) { if (touched) dropped.Add(old.Name + " (" + next.Meta.Name + " üreticisinde yok)"); continue; }
                JToken value = Carry(old.Value, op, np);
                if (value == null) { if (touched) dropped.Add(old.Name + " (değer yeni parametreye uymuyor)"); continue; }
                List<Keyframe> keys;
                if (item.Animations.TryGetValue("params." + old.Name, out keys) && keys.Any(k => np.Type != "float" || k.V < np.Min || k.V > np.Max))
                {
                    dropped.Add(old.Name + " (keyframe değerleri aralık dışı)");
                    continue;
                }
                fresh.Params[old.Name] = value;
                kept.Add(old.Name);
            }

            fresh.Id = item.Id;
            fresh.Label = item.Label;
            fresh.Seed = item.Seed;
            fresh.Intensity = item.Intensity;
            fresh.Mix = item.Mix;
            foreach (var kv in item.Animations)
                if (!kv.Key.StartsWith("params.", StringComparison.Ordinal) || kept.Contains(kv.Key.Substring(7))) fresh.Animations[kv.Key] = kv.Value;
            int lostModulators = 0;
            foreach (ModulatorSpec m in item.Modulators)
                if (!m.Target.StartsWith("params.", StringComparison.Ordinal) || kept.Contains(m.Target.Substring(7))) fresh.Modulators.Add(m);
                else lostModulators++;

            string oldDefault = prev != null ? prev.Meta.Blend : BlendModes.Normal;
            if (string.Equals(clip.Blend ?? BlendModes.Normal, oldDefault, StringComparison.Ordinal)) clip.Blend = next.Meta.Blend;
            clip.Generator = fresh;
            if (dropped.Count > 0) c.Warnings.Add(Msg.T("engine.generator.generatorBecameParametersThatDoNot", "'{0}' üreticisi {1} oldu; uymayan parametreler varsayılana döndü: {2}.", id, Msg.Name("effect", next.Meta.Code, next.Meta.Name), string.Join(", ", dropped)));
            if (lostModulators > 0) c.Warnings.Add(Msg.T("engine.generator.modulatorsBoundToParametersThatDo", "Uymayan parametrelere bağlı {0} modülatör kaldırıldı.", lostModulators));
            c.HistorySummary = Msg.Concat(id + " → ", Msg.Name("effect", next.Meta.Code, next.Meta.Name));
        }

        private static bool IsDefaultValue(JToken value, EffectParam p)
        {
            if (p.Type == "color") return value.Type == JTokenType.String && string.Equals((string)value, p.DefaultColor, StringComparison.OrdinalIgnoreCase);
            return value.Type != JTokenType.String && Math.Abs(Suggest.ToDouble(value) - p.Default) < 1e-9;
        }

        /// <summary>Eski değeri yeni parametreye taşır; uymuyorsa null.</summary>
        private static JToken Carry(JToken value, EffectParam from, EffectParam to)
        {
            bool isText = value.Type == JTokenType.String;
            if (to.Type == "color") return isText ? value.DeepClone() : null;
            if (isText) return null;
            double v = Suggest.ToDouble(value);
            if (to.Choices != null)
            {
                // seçim: aynı SEÇENEK ADI yeni listede de varsa onun sırası (sayı aynı kalsa anlam değişirdi)
                if (from == null || from.Choices == null) return null;
                int i = (int)Math.Floor(v + 1e-4);
                if (i < 0 || i >= from.Choices.Length) return null;
                int at = Array.FindIndex(to.Choices, o => string.Equals(o, from.Choices[i], StringComparison.OrdinalIgnoreCase));
                return at < 0 ? null : Suggest.NumToken(at);
            }
            if (from != null && (from.Choices != null || from.Unit != to.Unit)) return null;
            if (v < to.Min || v > to.Max || (to.IsInt && v != Math.Floor(v))) return null;
            return value.DeepClone();
        }

        // ---------------------------------------------------------------- Öteki komutlar için koruma

        /// <summary>
        /// Her komutun önünde çalışır (CommandRegistry.Generator.cs sarar): üretici öğesini/klibini ilgilendiren durumlarda komutu reddeder, kendisi uygular
        /// ya da efekt kaynağını üretici tanımlarını da çözecek şekilde genişletip asıl komutu çağırır. Üreticisiz belgede asıl komut aynen çalışır.
        /// </summary>
        public static void Guard(string name, Action<CommandContext, JObject, string> original, CommandContext c, JObject a, string p)
        {
            if (!CheckEffectCodes(name, c, a, p)) return;

            if (name == "addClip" && string.IsNullOrEmpty(StringOf(a, "media")))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.mediaOfAddclipIsEmptyA", "'addClip' için 'media' boş. Üretici (formülle çizilen) klip bu komutla eklenmez ve kopyalanamaz."),
                    Msg.T("engine.generator.forAGeneratorClipUseAddgenerator", "üretici klip için addGenerator {\"generator\":\"gradient\"} (editörde \"Üretici ▾\")"), p + ".media");
                return;
            }
            if (name == "groupItems" && a["ids"] is JArray)
            {
                string bad = ((JArray)a["ids"]).Select(t => t.Type == JTokenType.String ? (string)t : null).FirstOrDefault(x => x != null && c.Doc.FindGeneratorClip(x) != null);
                if (bad != null)
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.isAGeneratorItemItCannot", "'{0}' bir üretici öğesi; tek başına gruplanmaz.", bad), Msg.T("engine.generator.groupItsClip", "klibini gruplayın: {0}", c.Doc.FindGeneratorClip(bad).Id), p + ".ids");
                    return;
                }
            }

            string id = StringOf(a, "id");
            if (id == null) { original(c, a, p); return; }

            ClipItem owner = c.Doc.FindGeneratorClip(id);
            if (owner != null) { GuardItem(name, original, c, a, p, id, owner); return; }

            Track track;
            ClipItem clip = c.Doc.FindClip(id, out track);
            if (clip != null && clip.Generator != null) { GuardClip(name, original, c, a, p, clip, track); return; }

            original(c, a, p);
        }

        private static void GuardItem(string name, Action<CommandContext, JObject, string> original, CommandContext c, JObject a, string p, string id, ClipItem owner)
        {
            Track track;
            c.Doc.FindClip(owner.Id, out track);
            if (track.Locked)
            {
                c.Err(ErrorCodes.TrackLocked, Msg.T("engine.generator.trackIsLockedCannotChangeIt", "'{0}' izi kilitli: '{1}' onu değiştiremez.", track.Id, name),
                    Msg.T("engine.generator.unlockItFirstCommandSettrackArgs", "önce kilidi açın: {{\"command\":\"setTrack\",\"args\":{{\"id\":\"{0}\",\"locked\":false}}}}", track.Id), p);
                return;
            }
            if (name == "removeItem" || name == "moveItem" || name == "setMask")
            {
                string why = name == "removeItem" ? "tek başına silinemez" : name == "moveItem" ? "efekt zincirinde değildir, sırası yoktur" : "maske almaz (maske klibe konur)";
                string hint = name == "removeItem" ? "klibi silin: removeItem {\"id\":\"" + owner.Id + "\"}" : name == "setMask" ? "setMask {\"id\":\"" + owner.Id + "\", …}" : "klip sırası için moveClip";
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.isTheGeneratorItemOfClip", "'{0}' {1} klibinin üretici öğesidir; {2}.", id, owner.Id, why), hint, p + ".id");
                return;
            }
            if (!ItemCommands.Contains(name)) { original(c, a, p); return; }

            if (name == "setItem")
            {
                foreach (string f in new[] { "startMs", "durationMs", "untilEnd" })
                    if (a[f] != null)
                    {
                        c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.generatorItemHasNoTimeOf", "'{0}' üretici öğesinin kendi zamanı yoktur ('{1}').", id, f),
                            Msg.T("engine.generator.timeBelongsToTheClipMoveclip", "zaman klibindir: moveClip / trimClip {{\"id\":\"{0}\", …}}", owner.Id), p + "." + f);
                        return;
                    }
                if (a["blend"] != null)
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.generatorItemHasNoBlendMode", "'{0}' üretici öğesinin kendi karışım modu yoktur.", id),
                        Msg.T("engine.generator.blendingBelongsToTheClipSetclip", "karışım klibindir: setClip {{\"id\":\"{0}\",\"blend\":\"screen\"}}", owner.Id), p + ".blend");
                    return;
                }
                if (a["envelope"] != null)
                {
                    a = (JObject)a.DeepClone();
                    a.Remove("envelope");
                    c.Warnings.Add(Msg.T("engine.generator.aGeneratorHasNoEnvelopeFull", "Üreticinin zarfı yoktur (klip boyunca tam güç); zarf yok sayıldı."));
                    if (!a.Properties().Any(x => x.Name != "id")) { c.NoChange = true; return; }
                }
            }
            c.Effects = GeneratorEffectSource.Wrap(c.Effects);
            original(c, a, p);
        }

        private static void GuardClip(string name, Action<CommandContext, JObject, string> original, CommandContext c, JObject a, string p, ClipItem clip, Track track)
        {
            if (name == "setParam" || name == "applyStyle" || name == "randomizeParams")
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.generator.isAClipAppliesToThe", "'{0}' bir klip; '{1}' üretici öğesine uygulanır.", clip.Id, name), Msg.T("engine.generator.giveTheIdOfTheGenerator", "üretici öğesinin kimliğini verin: \"{0}\"", clip.Generator.Id), p + ".id");
                return;
            }
            if (name == "setClip" && a["speed"] != null)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.aGeneratorClipHasNoPlayback", "Üretici klibinin oynatma hızı yok."), Msg.T("engine.generator.motionSpeedIsAGeneratorParameter", "hareket hızı üreticinin parametresidir (setParam {{\"id\":\"{0}\",\"name\":\"speed\", …}}); süre için trimClip durationMs", clip.Generator.Id), p + ".speed");
                return;
            }
            if (name == "fitClip")
            {
                // üretici zaten tuval boyundadır: "sığdır" ve "doldur" aynı sonucu verir (ortala, ölçek 1, dönme 0)
                foreach (string path in new[] { "transform.scale", "transform.x", "transform.y", "transform.rotationDeg" })
                    if (!TimelineCommands.NotAnimated(c, clip, path, p)) return;
                clip.Transform.Scale = 1.0;
                clip.Transform.X = 0.5;
                clip.Transform.Y = 0.5;
                clip.Transform.RotationDeg = 0;
                clip.Transform.AnchorX = clip.Transform.AnchorY = 0.5;   // odak ortada değilken "ortala + doldur" kenarda boşluk bırakırdı
                return;
            }
            if (name == "moveClip" && a["track"] != null)
            {
                string trackId = (string)a["track"];
                Track to = c.Doc.FindTrack(trackId);
                if (to == null || to.Kind != ProjectDocument.VideoKind)
                {
                    c.Err(to == null ? ErrorCodes.NotFound : ErrorCodes.InvalidValue, to == null ? Msg.T("engine.generator.noTrackWithId", "'{0}' kimlikli iz bulunamadı.", trackId) : Msg.T("engine.generator.generatorClipOnlyMovesToVideo", "Üretici klibi yalnız \"video\" izine taşınır; '{0}' {1} izi.", trackId, to.Kind),
                        Suggest.Hint(trackId, c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Select(t => t.Id), Msg.T("engine.label.videoTracks", "video izleri")), p + ".track");
                    return;
                }
                long start = CommandContext.Long(a, "startMs");
                if (!TimelineCommands.CheckFree(c, to, start, Timeline.ClipLengthMs(clip), clip.Id, p + ".startMs")) return;
                clip.StartMs = start;
                if (to != track) { track.Clips.Remove(clip); to.Clips.Add(clip); }
                return;
            }
            original(c, a, p);
        }

        /// <summary>Efekt bekleyen komutlara (addEffect, placePack, placeOnBeats) üretici kodu verilirse anlaşılır hata.</summary>
        private static bool CheckEffectCodes(string name, CommandContext c, JObject a, string p)
        {
            var codes = new List<KeyValuePair<string, string>>();   // kod → hata yolu
            if (name == "addEffect" || name == "placeOnBeats")
            {
                codes.Add(new KeyValuePair<string, string>(StringOf(a, "effect"), p + ".effect"));
                var preset = a["preset"] as JObject;
                if (preset != null) codes.Add(new KeyValuePair<string, string>(StringOf(preset, "effect"), p + ".preset.effect"));
            }
            var items = a["items"] as JArray ?? (a["pack"] is JObject ? ((JObject)a["pack"])["items"] as JArray : null);
            if ((name == "placePack" || name == "placeOnBeats") && items != null)
                for (int i = 0; i < items.Count; i++)
                    if (items[i] is JObject) codes.Add(new KeyValuePair<string, string>(StringOf((JObject)items[i], "effect"), p + ".items[" + i + "].effect"));
            foreach (var kv in codes)
            {
                if (kv.Key == null || GeneratorLibrary.Resolve(c.Effects, kv.Key) == null) continue;
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.generator.isAGeneratorItHasNo", "'{0}' bir üreticidir (girdisi yok); efekt olarak eklenemez.", kv.Key),
                    Msg.T("engine.generator.addItAsAGeneratorClip", "üretici klip olarak ekleyin: addGenerator {{\"generator\":\"{0}\"}}", kv.Key), kv.Value);
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- Ortak

        private static string StringOf(JObject a, string name)
        {
            JToken t = a[name];
            return t != null && t.Type == JTokenType.String ? (string)t : null;
        }

        private static EffectDescriptor Resolve(CommandContext c, string code, string path)
        {
            EffectDescriptor d = GeneratorLibrary.Resolve(c.Effects, code);
            if (d != null) return d;
            List<string> codes = GeneratorLibrary.AllCodes(c.Effects);
            c.Err(ErrorCodes.UnknownEffect, Msg.T("engine.generator.unknownGeneratorValidGenerators", "Bilinmeyen üretici: '{0}'. Geçerli üreticiler: {1}.", code, string.Join(", ", codes)), Suggest.Hint(code, codes, Msg.T("engine.label.validGenerators", "geçerli üreticiler")), path);
            return null;
        }

        /// <summary>
        /// Üretici öğesini efekt öğesiyle AYNI doğrulamadan geçirerek kurar (parametre türü/aralığı/seçim adı): addEffect geçici bir belgede çalıştırılır.
        /// Dönen öğenin kimliği yoktur (çağıran verir).
        /// </summary>
        private static EffectItem BuildItem(CommandContext c, string code, EffectDescriptor d, JObject prms, JToken seed, string p)
        {
            var probe = ProjectDocument.CreateEmpty(new MyProject.Video.FrameRate(30, 1));
            var sub = new CommandContext
            {
                Doc = probe, Effects = new Single(code, d), Rng = c.Rng, Errors = c.Errors, Warnings = new WarningList(), Created = new List<string>()
            };
            var args = new JObject { ["effect"] = code, ["startMs"] = 0 };
            if (prms != null) args["params"] = prms.DeepClone();
            if (seed != null) args["seed"] = seed.DeepClone();
            int before = c.Errors.Count;
            EffectCommands.AddEffect(sub, args, p);
            return c.Errors.Count > before ? null : probe.EffectsTrack.Items[0];
        }

        /// <summary>Tek tanımlı efekt kaynağı (BuildItem için).</summary>
        private sealed class Single : IEffectSource
        {
            private readonly string _code;
            private readonly EffectDescriptor _d;
            public Single(string code, EffectDescriptor d) { _code = code; _d = d; }
            public EffectDescriptor Resolve(string effectRef) { return effectRef == _code ? _d : null; }
            public IReadOnlyList<string> Codes { get { return new[] { _code }; } }
        }
    }
}
