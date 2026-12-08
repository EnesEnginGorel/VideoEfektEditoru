using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Effects;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Komut gövdeleri. Argümanlar buraya şema doğrulamasından GEÇMİŞ gelir (tür/zorunlu/aralık tamam);
    /// burada yalnız anlamsal kurallar denetlenir: efekt var mı, parametre var mı, medya süresi, kimlik var mı.
    /// Hata varsa sessizce düzeltmek yerine hatayı yazarız ki LLM neyin yanlış olduğunu öğrensin.
    /// </summary>
    internal static class EffectCommands
    {
        private static readonly Regex ColorRegex = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        /// <summary>G70: addEffect/setItem sonucundaki uyarının kodu (uyarı metni bununla başlar). Hata DEĞİLDİR: komut uygulanır.</summary>
        internal const string IntensitySaturatedWarning = "INTENSITY_SATURATED";
        private const string IntensityMaxHelp = " Birçok efekt daha erken doyar (listEffects → intensityMax, ör. 1): üstü görüntüyü değiştirmez ve " + IntensitySaturatedWarning + " uyarısı verir; daha güçlü etki için parametreleri artırın.";

        // G70: "Güç" efektin üst sınırının üstündeyse söyle (komut reddedilmez: eski vfxcli/MCP çağrıları kırılmasın).
        private static void WarnSaturated(CommandContext c, EffectDescriptor desc, string code, double intensity)
        {
            if (desc == null || intensity <= desc.IntensityMax) return;
            c.Warnings.Add(IntensitySaturatedWarning + ": '" + desc.Meta.Name + "' (" + code + ") efektinde Güç en çok " + Suggest.Num(desc.IntensityMax) +
                " (%" + Suggest.Num(Math.Round(desc.IntensityMax * 100)) + "); verilen " + Suggest.Num(intensity) + " bundan fazlasını göstermez. Daha güçlü etki için parametreleri artırın.");
        }

        // ---------------------------------------------------------------- Şemalar

        internal const string CurveHelp = "Eğri adı: klasik linear, smooth, exp, bounce, step; Penner in/out/inOut + sine, quad, cubic, quart, quint, expo, circ, back, elastic, bounce " +
            "(ör. outQuad, inOutCubic, outBack, outElastic); ya da özel cubic-bezier(x1, y1, x2, y2) (x 0..1, y -1..2; ör. cubic-bezier(0.25, 0.1, 0.25, 1)). Tam liste ve açıklamalar: listCurves.";

        private static JObject EnvelopeSchema()
        {
            return S.Obj(new JObject
            {
                ["attackMs"] = S.Int("Yükseliş süresi (ms).", 0, 60000),
                ["holdMs"] = S.Int("Tepede tutma süresi (ms).", 0, 60000),
                ["decayMs"] = S.Int("Sönüm süresi (ms).", 0, 60000),
                ["curve"] = S.Str("SÖNÜM eğrisi (varsayılan exp). " + CurveHelp),
                ["attackCurve"] = S.Str("YÜKSELİŞ eğrisi (varsayılan outQuad = hızlı başlar, tepede yavaşlar). " + CurveHelp),
                ["holdEndLevel"] = S.Num("Tutmanın SONUNDAKİ güç, 0..1,25 (varsayılan 1 = düz tutma). 0,5 verilirse tutma 1'den 0,5'e iner, sönüm 0,5'ten başlar.", 0, 1.25),
                ["holdCurve"] = S.Str("Tutmanın 1'den holdEndLevel'e gidiş eğrisi (varsayılan linear; holdEndLevel 1 iken etkisiz). " + CurveHelp),
                ["holdPulse"] = S.Obj(new JObject
                {
                    ["hz"] = S.Num("Nabız hızı, Hz: 0,5–15 (30 kare/sn'de 15'ten hızlısı görünmez; aralık dışı açıklayıcı hata verir)."),
                    ["depth"] = S.Num("Nabız derinliği 0..1 (0 = nabızı kaldırır, düz tutma)."),
                    ["shape"] = S.Enum("Dalga şekli: sine = yumuşak, square = yanıp sönme.", PulseSpec.Shapes)
                }, null, "Tutmada nabız (verilmeyen alanlar: hz 6, depth 0.5, shape sine). depth 0 verilirse nabız kaldırılır.")
            }, null, "Zarf; verilmeyen alanlar efektin varsayılanından gelir. attack+hold+decay toplamı 1..60000 ms olmalı. Değer en çok 1,25'e kırpılır (aşmalı eğriler vuruşta %25 fazla yapabilir).");
        }

        private static void AddCommonFields(JObject p)
        {
            p["params"] = S.FreeObj("Parametre adı → değer (sayı ya da \"#RRGGBB\"). Efektin tanımındaki adlar ve aralıklar geçerlidir; verilmeyenler varsayılan olur.");
            p["envelope"] = EnvelopeSchema();
            p["intensity"] = S.Num("Genel şiddet çarpanı, 0..4 (varsayılan 1)." + IntensityMaxHelp, 0, 4);
            p["mix"] = S.Num("Orijinalle karışım, 0..1 (1 = tam efekt).", 0, 1);
            p["seed"] = S.Int("Rastgelelik tohumu, 1..16777215 (verilmezse üretilir ve belgeye yazılır).", 1, 16777215);
            p["label"] = S.Str("İsteğe bağlı kısa ad.");
        }

        private static void AddDurationFields(JObject p)
        {
            p["durationMs"] = S.Int("C63: efektin TOPLAM süresi, ms (attack+hold+decay); tutma = durationMs − attackMs − decayMs. envelope.holdMs ve untilEnd ile birlikte verilmez.", 1, 60000);
            p["untilEnd"] = new JObject { ["type"] = "boolean", ["description"] = "true: efekt SONA kadar sürer: effects izindeki efekt PROJENİN sonuna, klip efekti KLİBİN sonuna kadar (tutma süresi kendiliğinden hesaplanır; proje/klip uzayınca ya da kısalınca uyar). Tüm videoyu kaplayan vinyet/gren ya da klip boyunca renk anahtarı için. false: bayrağı kaldırır." };
        }

        internal static JObject ItemProps(bool forAdd)
        {
            var p = new JObject
            {
                ["effect"] = S.Str("Efekt kodu, ör. \"shake\" (kullanıcının efektleri \"user/<kod>\")."),
                ["startMs"] = S.Int("Efektin başladığı an, milisaniye (medya varsa süreden küçük olmalı).", 0)
            };
            AddCommonFields(p);
            p["index"] = S.Int("Zincirdeki yer, 0 tabanlı (verilmezse sona eklenir).", 0);
            AddDurationFields(p);
            if (forAdd)
            {
                p["track"] = S.Str("İsteğe bağlı: hangi effects izine (verilmezse ilk effects izi).");
                p["clip"] = S.Str("İsteğe bağlı: efekt yalnız bu klibe uygulanır (\"cl_1\"); startMs o zaman KLİBİN başına göredir.");
            }
            return p;
        }

        internal static JObject PackItemProps()
        {
            var p = new JObject
            {
                ["effect"] = S.Str("Efekt kodu."),
                ["offsetMs"] = S.Int("Paketin başlangıcına göre kayma, ms.", 0)
            };
            AddCommonFields(p);
            return p;
        }

        internal static JObject SetItemProps()
        {
            var p = new JObject
            {
                ["id"] = S.Str("Efekt öğesinin kimliği."),
                ["startMs"] = S.Int("Yeni başlangıç anı, ms.", 0)
            };
            p["envelope"] = EnvelopeSchema();
            AddDurationFields(p);
            p["intensity"] = S.Num("Genel şiddet çarpanı, 0..4." + IntensityMaxHelp, 0, 4);
            p["mix"] = S.Num("Orijinalle karışım, 0..1.", 0, 1);
            p["seed"] = S.Int("Rastgelelik tohumu, 1..16777215.", 1, 16777215);
            p["blend"] = S.Enum("Karışım modu: efektin sonucunun altındaki görüntüyle birleşme biçimi (" + string.Join(", ", BlendModes.Names) + "). \"default\" = efektin kendi (üst bilgideki) modu.", BlendModes.Names.Concat(new[] { "default" }).ToArray());
            p["label"] = S.Str("Kısa ad (boş metin = adı kaldır).");
            return p;
        }

        // ---------------------------------------------------------------- Komutlar

        public static void SetMedia(CommandContext c, JObject a, string p)
        {
            string fpsText = (string)a["fps"];
            FrameRate rate;
            if (!FrameRate.TryParse(fpsText, out rate) || !rate.IsValid)
            {
                c.Err(ErrorCodes.InvalidValue, "'fps' anlaşılamadı: \"" + fpsText + "\".", "kesir olarak verin: \"30/1\", \"30000/1001\", \"25/1\"", p + ".fps");
                return;
            }
            string path = (string)a["path"];
            if (string.IsNullOrWhiteSpace(path))
            {
                c.Err(ErrorCodes.InvalidValue, "'path' boş olamaz.", "video dosyasının yolunu verin", p + ".path");
                return;
            }
            long duration = CommandContext.Long(a, "durationMs");
            string sourcePath = a["sourcePath"] != null && a["sourcePath"].Type == JTokenType.String ? (string)a["sourcePath"] : null;
            c.Doc.Fps = rate.ToString();
            c.Doc.Media = new MediaRef
            {
                Path = path,
                SourcePath = string.IsNullOrWhiteSpace(sourcePath) ? null : sourcePath,
                DurationMs = duration,
                Width = (int)CommandContext.Long(a, "width"),
                Height = (int)CommandContext.Long(a, "height")
            };
            foreach (EffectItem i in c.Doc.AllItems().Where(i => i.StartMs >= duration))
                c.Warnings.Add("'" + i.Id + "' efektinin başlangıcı (" + i.StartMs + " ms) yeni medya süresinin (" + duration + " ms) dışında kalıyor.");
        }

        public static void AddEffect(CommandContext c, JObject a, string p)
        {
            List<EffectItem> chain;
            ClipItem clip = null;
            if (a["clip"] != null)
            {
                if (a["track"] != null) { c.Err(ErrorCodes.InvalidValue, "'clip' ile 'track' birlikte verilmez.", "klip efekti için yalnız 'clip', iz efekti için yalnız 'track'", p + ".track"); return; }
                string clipId = (string)a["clip"];
                clip = c.Doc.FindClip(clipId);
                if (clip == null || clip.Effects == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + clipId + "' kimlikli video/görüntü klibi bulunamadı.",
                        Suggest.Hint(clipId, c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Effects != null).Select(x => x.Id), "efekt alabilen klipler"), p + ".clip");
                    return;
                }
                chain = clip.Effects;
            }
            else if (a["track"] != null)
            {
                string trackId = (string)a["track"];
                Track t = c.Doc.FindTrack(trackId);
                if (t == null || t.Kind != ProjectDocument.EffectsKind)
                {
                    c.Err(ErrorCodes.NotFound, "'" + trackId + "' kimlikli effects izi bulunamadı.",
                        Suggest.Hint(trackId, c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.EffectsKind).Select(x => x.Id), "effects izleri"), p + ".track");
                    return;
                }
                chain = t.Items;
            }
            else
            {
                // Elle yazılmış / videosuz projede effects izi hiç olmayabilir: önceden NullReferenceException atardı; şimdi iz kendiliğinden açılır
                Track fxTrack = c.Doc.EffectsTrack;
                if (fxTrack == null)
                {
                    fxTrack = new Track { Id = c.Doc.NextTrackId(ProjectDocument.EffectsKind), Kind = ProjectDocument.EffectsKind };
                    c.Doc.Tracks.Add(fxTrack);
                }
                chain = fxTrack.Items;
            }

            int index = chain.Count;
            if (a["index"] != null)
            {
                index = (int)CommandContext.Long(a, "index");
                if (index > chain.Count)
                {
                    c.Err(ErrorCodes.OutOfRange, "'index' 0.." + chain.Count + " aralığında olmalı, verilen " + index + ".",
                        "geçerli aralık 0.." + chain.Count + " (zincirde " + chain.Count + " efekt var)", p + ".index");
                    return;
                }
            }
            long start = CommandContext.Long(a, "startMs");
            if (clip != null)
            {
                long len = Timeline.ClipLengthMs(clip);
                if (start >= len)
                {
                    c.Err(ErrorCodes.OutOfRange, "Klip efektinde 'startMs' klibin başına göredir ve klip süresinden (" + len + " ms) küçük olmalı, verilen " + start + ".",
                        "geçerli aralık 0.." + (len - 1), p + ".startMs");
                    return;
                }
            }
            EffectItem item = BuildItem(c, a, p, start, p + ".startMs", clip == null);
            if (item == null) return;
            item.Id = c.Doc.NextId("fx");
            chain.Insert(index, item);
            c.Created.Add(item.Id);
            if (a["intensity"] != null) WarnSaturated(c, c.Effects.Resolve(item.Effect), item.Effect, item.Intensity);   // G70
        }

        /// <summary>Efekt öğesini, klibi, yazıyı ya da grubu siler. Grup silinince İÇİNDEKİ öğeler de silinir (yalnız grubu çözmek için ungroup).</summary>
        public static void RemoveItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            ItemGroup group = c.Doc.FindGroup(id);
            if (group != null)
            {
                foreach (string member in group.Items.ToList()) RemoveOne(c.Doc, member);
                c.Doc.Groups.Remove(group);
                return;
            }
            if (!RemoveOne(c.Doc, id))
                c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli öğe bulunamadı.",
                    Suggest.Hint(id, c.Doc.AllEffectItems().Select(i => i.Id).Concat(c.Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id))
                        .Concat(c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id)).Concat(c.Doc.Groups.Select(g => g.Id)), "mevcut efekt öğeleri"), p + ".id");
        }

        private static bool RemoveOne(ProjectDocument doc, string id)
        {
            List<EffectItem> chain = doc.ListOf(id);
            bool removed = false;
            if (chain != null) removed = chain.RemoveAll(i => i.Id == id) > 0;
            foreach (Track t in doc.Tracks)
            {
                ClipItem clip = t.Clips.FirstOrDefault(x => x.Id == id);
                if (clip != null)
                {
                    t.Clips.Remove(clip);
                    // Klibin kendi efektleri de gider; gruplardan da düşsünler
                    foreach (EffectItem e in clip.Effects ?? new List<EffectItem>()) doc.RemoveFromGroups(e.Id);
                    removed = true;
                }
                removed |= t.Texts.RemoveAll(x => x.Id == id) > 0;
            }
            if (removed) doc.RemoveFromGroups(id);
            return removed;
        }

        public static void SetParam(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            EffectDescriptor desc = ResolveEffect(c, item.Effect, p + ".id");
            if (desc == null) return;

            string name = (string)a["name"];
            EffectParam param = desc.Params.FirstOrDefault(x => x.Name == name);
            if (param == null)
            {
                c.Err(ErrorCodes.UnknownParam, "'" + item.Effect + "' efektinde '" + name + "' adlı parametre yok.",
                    Suggest.Hint(name, desc.Params.Select(x => x.Name), "geçerli parametreler"), p + ".name");
                return;
            }
            JToken value = CoerceParam(c, param, a["value"], p + ".value");
            if (value == null) return;
            if (!TimelineCommands.NotAnimated(c, item, "params." + name, p + ".value")) return;
            item.Params[name] = value;
        }

        public static void SetItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, "'setItem' için en az bir değiştirilecek alan gerekir.",
                    "şunlardan en az birini verin: startMs, intensity, mix, blend, seed, label, envelope", p);
                return;
            }
            if (a["startMs"] != null)
            {
                long start = CommandContext.Long(a, "startMs");
                if (!CheckInsideMedia(c, start, p + ".startMs", "startMs")) return;
                item.StartMs = start;
            }
            if (a["intensity"] != null)
            {
                if (!TimelineCommands.NotAnimated(c, item, "intensity", p + ".intensity")) return;
                item.Intensity = CommandContext.Double(a, "intensity");
                // G70: üretici öğesinin tanımı üretici kitaplığından gelir
                WarnSaturated(c, c.Doc.FindGeneratorClip(item.Id) != null ? GeneratorLibrary.Resolve(c.Effects, item.Effect) : c.Effects.Resolve(item.Effect), item.Effect, item.Intensity);
            }
            if (a["mix"] != null)
            {
                if (!TimelineCommands.NotAnimated(c, item, "mix", p + ".mix")) return;
                item.Mix = CommandContext.Double(a, "mix");
            }
            if (a["seed"] != null) item.Seed = (int)CommandContext.Long(a, "seed");
            if (a["blend"] != null) item.Blend = (string)a["blend"] == "default" ? null : (string)a["blend"];   // G57-B: "default" = efektin kendi modu
            if (a["label"] != null) item.Label = LabelOrNull((string)a["label"]);
            if (a["envelope"] != null)
            {
                // untilEnd efektte kayıtlı tutma süresi proje/klip sonundan türetilmiştir; taban olarak 0'dan başla (60000 ms sınırı yanlışlıkla takılmasın)
                EnvelopeData baseEnv = item.Envelope;
                JObject given = (JObject)a["envelope"];
                if (item.UntilEnd)
                {
                    baseEnv = item.Envelope.Clone();
                    baseEnv.HoldMs = baseEnv.AttackMs + baseEnv.DecayMs == 0 ? 1 : 0;
                    // G63-b: öğe "sona kadar" KALIYORSA gönderilen holdMs zaten ezilecek (denetçi zarfın tamamını yollar; 60 sn'den uzun klipte aralık hatası vermesin)
                    if (a["durationMs"] == null && a["untilEnd"] == null && given["holdMs"] != null)
                    {
                        given = (JObject)given.DeepClone();
                        given.Remove("holdMs");
                    }
                }
                EnvelopeData env = ResolveEnvelope(c, baseEnv, given, p + ".envelope");
                if (env == null) return;
                item.Envelope = env;
            }
            if (a["durationMs"] != null || a["untilEnd"] != null)
            {
                bool untilEnd;
                if (!ApplyDurationArgs(c, a, p, item.Envelope, out untilEnd)) return;
                item.UntilEnd = untilEnd;
            }
        }

        /// <summary>
        /// C63: addEffect/setItem 'durationMs' (attack+hold+decay toplamı) ve 'untilEnd' (sona kadar). env'in tutma süresini ayarlar.
        /// untilEnd = true ise tutma sonradan EditorSession tarafından hesaplanır (ProjectDocument.ResolveUntilEnd):
        /// effects izindeki efekt proje sonuna, klip efekti (G63-b) kendi klibinin sonuna kadar.
        /// </summary>
        private static bool ApplyDurationArgs(CommandContext c, JObject a, string p, EnvelopeData env, out bool untilEnd)
        {
            untilEnd = false;
            JObject given = a["envelope"] as JObject;
            bool wantsUntilEnd = a["untilEnd"] != null && (bool)((JValue)a["untilEnd"]).Value;
            if (wantsUntilEnd && a["durationMs"] != null)
            {
                c.Err(ErrorCodes.InvalidValue, "'durationMs' ile 'untilEnd' birlikte verilmez.", "ya sabit süre (durationMs) ya da sona kadar (untilEnd:true)", p + ".untilEnd");
                return false;
            }
            if ((wantsUntilEnd || a["durationMs"] != null) && given != null && given["holdMs"] != null)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + (wantsUntilEnd ? "untilEnd" : "durationMs") + "' ile 'envelope.holdMs' birlikte verilmez: tutma süresini bunlar belirler.",
                    "envelope'tan holdMs'i çıkarın (attackMs/decayMs verilebilir)", p + ".envelope.holdMs");
                return false;
            }
            if (wantsUntilEnd)
            {
                untilEnd = true;
                return true;   // tutma, belge her değiştiğinde ResolveUntilEnd ile hesaplanır
            }
            if (a["durationMs"] == null) return true;   // untilEnd:false: yalnız bayrağı kaldırır

            long duration = CommandContext.Long(a, "durationMs");
            long fixedPart = (long)env.AttackMs + env.DecayMs;
            if (duration < fixedPart || duration < 1 || duration > 60000)
            {
                c.Err(ErrorCodes.OutOfRange, "durationMs " + duration + " geçersiz: attackMs (" + env.AttackMs + ") + decayMs (" + env.DecayMs + ") = " + fixedPart + " ms'den kısa olamaz, en çok 60000.",
                    "geçerli aralık " + Math.Max(1, fixedPart) + ".." + 60000 + " ms (daha kısa istiyorsanız envelope.attackMs/decayMs'i de küçültün)", p + ".durationMs");
                return false;
            }
            env.HoldMs = EnvelopeSpec.HoldToReach(duration, env.AttackMs, env.DecayMs);
            return true;
        }

        public static void MoveItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            List<EffectItem> chain = c.Doc.ListOf(id);   // effects izi ya da klibin kendi zinciri
            if (chain == null) { ItemNotFound(c, id, p + ".id"); return; }
            EffectItem item = chain.First(i => i.Id == id);
            int to = (int)CommandContext.Long(a, "toIndex");
            if (to >= chain.Count)
            {
                c.Err(ErrorCodes.OutOfRange, "'toIndex' 0.." + (chain.Count - 1) + " aralığında olmalı, verilen " + to + ".",
                    "geçerli aralık 0.." + (chain.Count - 1) + " (zincirde " + chain.Count + " efekt var)", p + ".toIndex");
                return;
            }
            chain.Remove(item);
            chain.Insert(to, item);
        }

        public static void PlacePack(CommandContext c, JObject a, string p)
        {
            long at = CommandContext.Long(a, "atMs");
            if (!CheckInsideMedia(c, at, p + ".atMs", "atMs")) return;
            int? packId = a["sourcePackId"] != null ? (int?)CommandContext.Long(a, "sourcePackId") : null;
            Track track = c.Doc.EffectsTrack;
            var items = (JArray)a["items"];
            var placed = new List<string>();
            for (int i = 0; i < items.Count; i++)
            {
                var ia = (JObject)items[i];
                string ip = p + ".items[" + i + "]";
                long start = at + CommandContext.Long(ia, "offsetMs");
                EffectItem item = BuildItem(c, ia, ip, start, ip + ".offsetMs");
                if (item == null) return;
                item.SourcePackId = packId;
                item.Id = c.Doc.NextId("fx");
                track.Items.Add(item);
                c.Created.Add(item.Id);
                placed.Add(item.Id);
            }
            // Kombo birlikte tutulsun: yerleştirilen öğeler bir grup olur (grup kimliği createdIds'e girmez: eski çağıranlar yalnız fx bekler)
            string label = a["label"] != null && ((string)a["label"]).Length > 0 ? (string)a["label"] : null;
            c.Doc.Groups.Add(new ItemGroup { Id = c.Doc.NextId("gr"), Label = label, Items = placed, SourcePackId = packId });
        }

        public static void AddMarker(CommandContext c, JObject a, string p)
        {
            long at = CommandContext.Long(a, "atMs");
            if (!CheckInsideMedia(c, at, p + ".atMs", "atMs")) return;
            c.Doc.Markers.Add(new Marker { Id = c.Doc.NextId("mk"), AtMs = at, Label = a["label"] != null ? LabelOrNull((string)a["label"]) : null });
            c.Created.Add(c.Doc.Markers[c.Doc.Markers.Count - 1].Id);
        }

        public static void RemoveMarker(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Marker m = c.Doc.FindMarker(id);
            if (m == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli işaret bulunamadı.",
                    Suggest.Hint(id, c.Doc.Markers.Select(x => x.Id), "mevcut işaretler"), p + ".id");
                return;
            }
            c.Doc.Markers.Remove(m);
        }

        // ---------------------------------------------------------------- Ortak parçalar

        /// <summary>addEffect/placePack öğesini doğrulayıp kurar (kimlik atamaz). Hata varsa null.</summary>
        private static EffectItem BuildItem(CommandContext c, JObject a, string p, long startMs, string startPath, bool checkMedia = true)
        {
            int errorsBefore = c.Errors.Count;
            EffectDescriptor desc = ResolveEffect(c, (string)a["effect"], p + ".effect");
            if (desc == null) return null;
            if (checkMedia && !CheckInsideMedia(c, startMs, startPath, "startMs")) return null;

            JObject given = a["params"] as JObject;
            JObject prms = ResolveParams(c, desc, given, null, p + ".params");
            EnvelopeData baseEnv = ToData(desc.Meta.Envelope);
            // G63-b: "sona kadar" istenirse tutma sonradan hesaplanır; efektin varsayılan tutması (colorkey'de 60000) verilen yükselişle birlikte sınıra takılmasın
            if (a["untilEnd"] != null && (bool)((JValue)a["untilEnd"]).Value) baseEnv.HoldMs = 1;
            EnvelopeData env = ResolveEnvelope(c, baseEnv, a["envelope"] as JObject, p + ".envelope");
            if (c.Errors.Count > errorsBefore) return null;
            bool untilEnd;
            if (!ApplyDurationArgs(c, a, p, env, out untilEnd)) return null;   // C63: durationMs / untilEnd

            return new EffectItem
            {
                UntilEnd = untilEnd,
                Effect = (string)a["effect"],
                Label = a["label"] != null ? LabelOrNull((string)a["label"]) : null,
                StartMs = startMs,
                Seed = a["seed"] != null ? (int)CommandContext.Long(a, "seed") : c.Rng.Next(1, 16777216),
                Intensity = a["intensity"] != null ? CommandContext.Double(a, "intensity") : 1.0,
                Mix = a["mix"] != null ? CommandContext.Double(a, "mix") : 1.0,
                Params = prms,
                Envelope = env
            };
        }

        private static EffectDescriptor ResolveEffect(CommandContext c, string code, string path)
        {
            EffectDescriptor d = c.Effects.Resolve(code);
            if (d != null) return d;
            c.Err(ErrorCodes.UnknownEffect, "'" + code + "' adlı efekt bulunamadı.", Suggest.Hint(code, c.Effects.Codes, "geçerli efektler"), path);
            return null;
        }

        /// <summary>Eksiksiz parametre nesnesi: verilen değerler doğrulanır; eksikler existing'den, o da yoksa efektin varsayılanından gelir. Sıra efektteki sıradır.</summary>
        private static JObject ResolveParams(CommandContext c, EffectDescriptor desc, JObject given, JObject existing, string path)
        {
            var coerced = new Dictionary<string, JToken>();
            if (given != null)
                foreach (JProperty prop in given.Properties())
                {
                    EffectParam param = desc.Params.FirstOrDefault(x => x.Name == prop.Name);
                    if (param == null)
                    {
                        c.Err(ErrorCodes.UnknownParam, "'" + desc.Meta.Code + "' efektinde '" + prop.Name + "' adlı parametre yok.",
                            Suggest.Hint(prop.Name, desc.Params.Select(x => x.Name), "geçerli parametreler"), path + "." + prop.Name);
                        continue;
                    }
                    JToken v = CoerceParam(c, param, prop.Value, path + "." + prop.Name);
                    if (v != null) coerced[prop.Name] = v;
                }

            var result = new JObject();
            foreach (EffectParam param in desc.Params)
            {
                JToken v;
                if (coerced.TryGetValue(param.Name, out v)) result[param.Name] = v;
                else if (existing != null && existing[param.Name] != null) result[param.Name] = existing[param.Name].DeepClone();
                else if (param.Type == "color") result[param.Name] = new JValue(param.DefaultColor.ToUpperInvariant());
                else result[param.Name] = Suggest.NumToken(param.Default);
            }
            return result;
        }

        /// <summary>Parametre değerini doğrular ve belge biçimine çevirir (sayı ya da büyük harf "#RRGGBB"). Hata varsa null.</summary>
        private static JToken CoerceParam(CommandContext c, EffectParam param, JToken value, string path)
        {
            if (param.Type == "color")
            {
                if (value == null || value.Type != JTokenType.String)
                {
                    c.Err(ErrorCodes.BadType, "'" + param.Name + "' bir renk olmalı (metin), verilen " + Show(value) + ".", "renk \"#RRGGBB\" biçiminde olmalı, ör. \"#FFE0A0\"", path);
                    return null;
                }
                string s = (string)value;
                if (!ColorRegex.IsMatch(s))
                {
                    c.Err(ErrorCodes.InvalidColor, "'" + s + "' geçerli bir renk değil.", "renk \"#RRGGBB\" biçiminde olmalı (6 onaltılık hane), ör. \"#FFE0A0\"", path);
                    return null;
                }
                return new JValue(s.ToUpperInvariant());
            }

            // G57-A: seçim parametresi seçenek ADIYLA da verilebilir ("Konfeti"); belgeye sıra numarası yazılır
            if (param.Choices != null && value != null && value.Type == JTokenType.String)
            {
                string optionName = (string)value;
                int at = Array.FindIndex(param.Choices, o => string.Equals(o, optionName, StringComparison.OrdinalIgnoreCase));
                if (at < 0)
                {
                    c.Err(ErrorCodes.InvalidValue, "'" + optionName + "', '" + param.Name + "' için geçerli bir seçenek değil.",
                        "seçenekler: " + ChoiceText(param) + (Suggest.Closest(optionName, param.Choices) != null ? " — bunu mu demek istediniz: '" + Suggest.Closest(optionName, param.Choices) + "'?" : ""), path);
                    return null;
                }
                return Suggest.NumToken(at);
            }

            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float))
            {
                c.Err(ErrorCodes.BadType, "'" + param.Name + "' sayı olmalı, verilen " + Show(value) + ".",
                    "geçerli aralık " + RangeText(param), path);
                return null;
            }
            double v = Suggest.ToDouble(value);
            if (v < param.Min || v > param.Max)
            {
                c.Err(ErrorCodes.OutOfRange, "'" + param.Name + "' " + Suggest.Num(param.Min) + ".." + Suggest.Num(param.Max) + " aralığında olmalı, verilen " + Suggest.Num(v) + ".",
                    "geçerli aralık " + RangeText(param), path);
                return null;
            }
            if (param.IsDiscrete && v != Math.Floor(v))
            {
                c.Err(ErrorCodes.InvalidValue, "'" + param.Name + "' tamsayı olmalı, verilen " + Suggest.Num(v) + ".",
                    param.Choices != null ? "seçenekler: " + ChoiceText(param) : "geçerli aralık " + RangeText(param) + " (yalnız tamsayılar)", path);
                return null;
            }
            return Suggest.NumToken(v);
        }

        private static string RangeText(EffectParam p)
        {
            if (p.Choices != null) return Suggest.Num(p.Min) + ".." + Suggest.Num(p.Max) + " (seçim: " + ChoiceText(p) + ")";
            return Suggest.Num(p.Min) + ".." + Suggest.Num(p.Max) + (p.IsInt ? ", tamsayı" : "") + (p.Unit != null ? ", birim " + p.Unit : "");
        }

        /// <summary>"0=Kıvılcım, 1=Konfeti, ..." (LLM hem sırayı hem adı kullanabilir).</summary>
        private static string ChoiceText(EffectParam p)
        {
            return string.Join(", ", p.Choices.Select((o, i) => i + "=" + o));
        }

        // ---------------------------------------------------------------- G57-A: hızlı stil ve zar

        internal static JObject ApplyStyleProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Efekt öğesinin kimliği, ör. \"fx_3\"."),
                ["style"] = S.Str("Hızlı stilin adı, ör. \"Altın yağmur\" (efektin stilleri: listEffects → styles). Büyük/küçük harf önemsiz.")
            };
        }

        /// <summary>Stilin parametrelerini (ve varsa zarf alanlarını) efekt öğesine yazar. Tek komut = tek geri al adımı.</summary>
        public static void ApplyStyle(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            EffectDescriptor desc = ResolveEffect(c, item.Effect, p + ".id");
            if (desc == null) return;

            string styleName = (string)a["style"];
            if (desc.Styles.Count == 0)
            {
                c.Err(ErrorCodes.NotFound, "'" + item.Effect + "' efektinin hızlı stili yok.", "stili olan efektleri listEffects çıktısındaki 'styles' alanından görebilirsiniz", p + ".style");
                return;
            }
            EffectStyle style = desc.Styles.FirstOrDefault(s => string.Equals(s.Name, styleName, StringComparison.OrdinalIgnoreCase));
            if (style == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + item.Effect + "' efektinde '" + styleName + "' adlı stil yok.",
                    Suggest.Hint(styleName, desc.Styles.Select(s => s.Name), "geçerli stiller"), p + ".style");
                return;
            }

            // Keyframe'li parametreye stil yazılamaz: hepsini önce denetle, hiçbirini yarım bırakma
            int errorsBefore = c.Errors.Count;
            foreach (string name in style.Floats.Keys.Concat(style.Colors.Keys))
                TimelineCommands.NotAnimated(c, item, "params." + name, p + ".style");
            if (c.Errors.Count > errorsBefore) return;

            EnvelopeData env = null;
            if (style.Envelope != null)
            {
                env = ResolveEnvelope(c, item.Envelope, style.Envelope, p + ".style");
                if (env == null) return;
            }
            foreach (KeyValuePair<string, double> kv in style.Floats) item.Params[kv.Key] = Suggest.NumToken(kv.Value);
            foreach (KeyValuePair<string, string> kv in style.Colors) item.Params[kv.Key] = new JValue(kv.Value);
            if (env != null) item.Envelope = env;
        }

        internal static JObject RandomizeProps()
        {
            return new JObject
            {
                ["id"] = S.Str("Efekt öğesinin kimliği, ör. \"fx_3\"."),
                ["seed"] = S.Int("Zar tohumu, 0..16777215. Aynı tohum aynı değerleri verir. Verilmezse belgeden belirlenimli türetilir (her çağrıda farklı).", 0, 16777215)
            };
        }

        /// <summary>
        /// 🎲 Zar: efektin @dice'lı parametrelerini tohumdan üretilen değerlerle değiştirir ve efekt tohumunu (uSeed) yeniler.
        /// System.Random yok: değerler ParamDice'ın hash'inden gelir. Keyframe'li parametreler atlanır (uyarı verilir).
        /// </summary>
        public static void RandomizeParams(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            EffectDescriptor desc = ResolveEffect(c, item.Effect, p + ".id");
            if (desc == null) return;

            int diceSeed;
            if (a["seed"] != null) diceSeed = (int)CommandContext.Long(a, "seed");
            else
            {
                // Tohum verilmedi: öğenin şimdiki tohumu + belgenin fx sayacından türet → belirlenimli ve her basışta farklı
                int fxCounter;
                c.Doc.IdCounters.TryGetValue("fx", out fxCounter);
                unchecked { diceSeed = (item.Seed * 31 + fxCounter) & 0xFFFFFF; }
            }

            Dictionary<string, double> rolled = ParamDice.Roll(desc, diceSeed);
            if (rolled.Count == 0)
                c.Warnings.Add("'" + item.Effect + "' efektinin @dice işaretli parametresi yok; yalnız efekt tohumu (uSeed) yenilendi.");
            foreach (KeyValuePair<string, double> kv in rolled)
            {
                if (AnimPaths.IsAnimated(item, "params." + kv.Key))
                {
                    c.Warnings.Add("'" + kv.Key + "' keyframe'li olduğu için zar ona dokunmadı.");
                    continue;
                }
                item.Params[kv.Key] = Suggest.NumToken(kv.Value);
            }
            item.Seed = ParamDice.SeedFor(diceSeed);
        }

        /// <summary>Zarf: base'in üstüne verilen alanlar yazılır, toplam 1..60000 ms denetlenir. Hata varsa null.</summary>
        private static EnvelopeData ResolveEnvelope(CommandContext c, EnvelopeData baseEnv, JObject given, string path)
        {
            EnvelopeData env = baseEnv.Clone();
            if (given != null)
            {
                if (given["attackMs"] != null) env.AttackMs = (int)CommandContext.Long(given, "attackMs");
                if (given["holdMs"] != null) env.HoldMs = (int)CommandContext.Long(given, "holdMs");
                if (given["decayMs"] != null) env.DecayMs = (int)CommandContext.Long(given, "decayMs");
                foreach (string key in new[] { "curve", "attackCurve", "holdCurve" })
                {
                    if (given[key] == null) continue;
                    string name = (string)given[key];
                    string curveErr = EnvelopeSpec.CheckCurve(name);
                    if (curveErr != null)
                    {
                        c.Err(ErrorCodes.InvalidValue, "Zarf " + key + ": " + curveErr, Suggest.Hint(name, Easing.Names, "geçerli eğriler") + " (özel eğri: cubic-bezier(x1, y1, x2, y2); tam liste: listCurves)", path + "." + key);
                        return null;
                    }
                    if (key == "curve") env.Curve = name; else if (key == "attackCurve") env.AttackCurve = name; else env.HoldCurve = name;
                }
                if (given["holdEndLevel"] != null)
                {
                    double lv = CommandContext.Double(given, "holdEndLevel");
                    if (double.IsNaN(lv) || lv < 0.0 || lv > EnvelopeSpec.MaxValue)
                    {
                        c.Err(ErrorCodes.OutOfRange, "Zarf holdEndLevel 0..1,25 aralığında olmalı, verilen " + Suggest.Num(lv) + ".", "geçerli aralık 0..1,25 (1 = düz tutma)", path + ".holdEndLevel");
                        return null;
                    }
                    env.HoldEndLevel = lv;
                }
                JObject gp = given["holdPulse"] as JObject;
                if (gp != null)
                {
                    PulseSpec pulse = env.HoldPulse != null ? env.HoldPulse.Clone() : new PulseSpec();
                    if (gp["hz"] != null) pulse.Hz = CommandContext.Double(gp, "hz");
                    if (gp["depth"] != null) pulse.Depth = CommandContext.Double(gp, "depth");
                    if (gp["shape"] != null) pulse.Shape = (string)gp["shape"];
                    string pe = pulse.Validate();
                    if (pe != null)
                    {
                        c.Err(ErrorCodes.OutOfRange, "Zarf holdPulse." + pe, "hz 0,5–15, depth 0–1, shape sine|square", path + ".holdPulse");
                        return null;
                    }
                    env.HoldPulse = pulse.Depth == 0.0 ? null : pulse;   // depth 0 = nabız yok
                }
            }
            long total = env.TotalMs;
            if (total < 1 || total > 60000)
            {
                c.Err(ErrorCodes.OutOfRange, "Zarf süresi (attackMs + holdMs + decayMs) 1..60000 ms olmalı, verilen " + total + ".",
                    "geçerli aralık 1..60000 ms; toplam süre efektin ne kadar yaşadığını belirler", path);
                return null;
            }
            return env;
        }

        private static EnvelopeData ToData(EnvelopeSpec s)
        {
            return new EnvelopeData
            {
                AttackMs = s.AttackMs, HoldMs = s.HoldMs, DecayMs = s.DecayMs, Curve = s.Curve,
                AttackCurve = s.AttackCurve, HoldPulse = s.HoldPulse == null ? null : s.HoldPulse.Clone(),
                HoldEndLevel = s.HoldEndLevel, HoldCurve = s.HoldCurve
            };
        }

        private static bool CheckInsideMedia(CommandContext c, long ms, string path, string name)
        {
            // G76: sınır ana medyanın değil ZAMAN ÇİZGİSİNİN süresidir (son klip/üretici/yazının sonu; videosuz projede tuval süresi).
            // Efekt öğeleri sınırı belirlemez (aksi halde efekt kendi sınırını uzatırdı). Zaman çizgisinde hiçbir şey yoksa eski davranış: ana medyanın süresi.
            long end = 0;
            foreach (Track t in c.Doc.Tracks)
            {
                foreach (ClipItem cl in t.Clips) end = Math.Max(end, Timeline.ClipEndMs(cl));
                foreach (TextItem x in t.Texts) end = Math.Max(end, x.StartMs + x.DurationMs);
            }
            if (end == 0)
            {
                MediaRef m = c.Doc.Media;
                if (m == null) return true;   // boş proje: eski davranış (sınır yok)
                end = m.DurationMs;
            }
            else if (c.Doc.Canvas.DurationMs.HasValue) end = Math.Max(end, c.Doc.Canvas.DurationMs.Value);   // videosuz projenin tuval süresi
            if (ms < end) return true;
            c.Err(ErrorCodes.OutOfRange, "'" + name + "' zaman çizgisinin süresinden (" + end + " ms) küçük olmalı, verilen " + ms + ".",
                "geçerli aralık 0.." + (end - 1) + " (son klip/yazı/üretici " + end + " ms'de biter)", path);
            return false;
        }

        private static void ItemNotFound(CommandContext c, string id, string path)
        {
            c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli efekt öğesi bulunamadı.",
                Suggest.Hint(id, c.Doc.AllEffectItems().Select(i => i.Id), "mevcut efekt öğeleri"), path);
        }

        private static string LabelOrNull(string s)
        {
            return string.IsNullOrEmpty(s) ? null : s;
        }

        private static string Show(JToken v)
        {
            return v == null ? "(yok)" : v.ToString(Newtonsoft.Json.Formatting.None);
        }
    }
}
