using System;
using System.Collections.Generic;
using System.Globalization;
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
            c.Warnings.Add(Msg.T("engine.effect.intensityOfGoesUpToAt", "{0}: '{1}' ({2}) efektinde Güç en çok {3} (%{4}); verilen {5} bundan fazlasını göstermez. Daha güçlü etki için parametreleri artırın.", IntensitySaturatedWarning, Msg.Name("effect", code, desc.Meta.Name), code, Suggest.Num(desc.IntensityMax), Suggest.Num(Math.Round(desc.IntensityMax * 100)), Suggest.Num(intensity)));
        }

        // G80: verilen parametre şu anki seçimle görüntüyü değiştirmiyorsa söyle (komut uygulanır; hata değildir).
        internal static void WarnInactive(CommandContext c, EffectDescriptor desc, EffectItem item, IEnumerable<string> names)
        {
            if (desc == null || item == null) return;
            foreach (string name in names)
            {
                EffectParam p = desc.Params.FirstOrDefault(x => x.Name == name);
                if (p == null || p.ShowIf == null) continue;
                EffectParam ctrl = desc.Params.FirstOrDefault(x => x.Name == p.ShowIf.Param);
                if (ctrl == null) continue;
                string path = "params." + ctrl.Name;
                // Kontrol eden parametre zamanla değişiyorsa: hiçbir anahtarında koşul sağlanmıyorsa uyar; modülatörlüyse bilinemez
                if (item.Modulators.Any(m => m.Target == path)) continue;
                List<Keyframe> keys;
                bool met;
                if (item.Animations.TryGetValue(path, out keys) && keys.Count > 0) met = keys.Any(k => p.ShowIf.IsMet(ctrl.Quantize(k.V)));
                else
                {
                    JToken t = item.Params[ctrl.Name];
                    met = p.ShowIf.IsMet(ctrl.Quantize(t != null ? Suggest.ToDouble(t) : ctrl.Default));
                }
                if (!met) c.Warnings.Add(ShowIf.Warning(desc, p, item.Effect));
            }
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

        /// <summary>G94: isteğe bağlı "layer":"free" (addEffect, placePack, placeCombo). Verilmezse eski davranış.</summary>
        internal static JObject LayerSchema()
        {
            return S.Enum("İsteğe bağlı: \"free\" = efektler BOŞ bir katmana konur: videoların üstünde, yazıların altında, o sürede boş, kilitsiz ve görünür effects izi; yoksa oraya yeni iz açılır. " +
                "Verilmezse ilk effects izi (oradaki efektlerle üst üste binebilir).", LayerPicker.Free);
        }

        internal static JObject ItemProps(bool forAdd)
        {
            var p = new JObject
            {
                ["effect"] = S.Str("Efekt kodu, ör. \"shake\" (kullanıcının efektleri \"user/<kod>\")."),
                ["startMs"] = S.Int("Efektin başladığı an, milisaniye. Zaman çizgisindeki efektte zaman çizgisinin süresinden (son klip/yazı/üretici sonu ya da daha uzunsa tuval süresi; zaman çizgisi boşsa ana medyanın süresi) küçük olmalı; klibe bağlı efektte ('clip') klibin başına göredir ve klip süresinden küçük olmalı.", 0)
            };
            AddCommonFields(p);
            p["index"] = S.Int("Zincirdeki yer, 0 tabanlı (verilmezse sona eklenir).", 0);
            AddDurationFields(p);
            if (forAdd)
            {
                p["track"] = S.Str("İsteğe bağlı: hangi effects izine (verilmezse ilk effects izi).");
                p["layer"] = LayerSchema();
                p["clip"] = S.Str("İsteğe bağlı: efekt yalnız bu klibe uygulanır (\"cl_1\"); startMs o zaman KLİBİN başına göredir.");
                p["copyFrom"] = S.Str("İsteğe bağlı (çoğaltma): bu efekt öğesinin (\"fx_1\", aynı 'effect' olmalı) keyframe'leri, maskesi, karışım modu ve modülatörleri yeni öğeye kopyalanır.");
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
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.couldNotReadFps", "'fps' anlaşılamadı: \"{0}\".", fpsText), Msg.T("engine.effect.giveItAsAFraction30", "kesir olarak verin: \"30/1\", \"30000/1001\", \"25/1\""), p + ".fps");
                return;
            }
            string path = (string)a["path"];
            if (string.IsNullOrWhiteSpace(path))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.pathCannotBeEmpty", "'path' boş olamaz."), Msg.T("engine.effect.giveThePathOfTheVideo", "video dosyasının yolunu verin"), p + ".path");
                return;
            }
            string sequenceFps = a["sequenceFps"] != null ? (string)a["sequenceFps"] : null;   // G83: ana medya PNG dizisiyse
            FrameRate sequenceRate;
            if (sequenceFps != null && (!FrameRate.TryParse(sequenceFps, out sequenceRate) || !sequenceRate.IsValid))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.couldNotReadSequencefps", "'sequenceFps' anlaşılamadı: \"{0}\".", sequenceFps), Msg.T("engine.effect.giveItAsAFraction302", "kesir olarak verin: \"30/1\", \"24/1\""), p + ".sequenceFps");
                return;
            }
            long duration = CommandContext.Long(a, "durationMs");
            string sourcePath = a["sourcePath"] != null && a["sourcePath"].Type == JTokenType.String ? (string)a["sourcePath"] : null;
            MediaRef old = c.Doc.Media;
            TempoSpec tempo = old != null ? old.Tempo : null;
            // G106: süresi (en çok bir kare farkla) aynı olan dosya aynı dosyadır (kayıp video yeniden bağlandı): elle verilen tempo kalır.
            // Başka uzunluktaki dosyada ilk vuruşun yeri tutmaz: düşer ve söylenir.
            if (tempo != null && Math.Abs(old.DurationMs - duration) > Math.Ceiling(1000.0 * rate.Den / rate.Num))
            {
                c.Warnings.Add(Msg.T("engine.effect.tempoDroppedNewLength", "'{0}': yeni dosyanın süresi farklı ({1} → {2} ms), elle verilen tempo ({3} BPM) kaldırıldı; gerekirse setTempo ile yeniden verin.",
                    old.Id, old.DurationMs, duration, tempo.Bpm.ToString("0.###", CultureInfo.InvariantCulture)));
                tempo = null;
            }
            c.Doc.Fps = rate.ToString();
            c.Doc.Media = new MediaRef
            {
                Path = path,
                SourcePath = string.IsNullOrWhiteSpace(sourcePath) ? null : sourcePath,
                DurationMs = duration,
                Width = (int)CommandContext.Long(a, "width"),
                Height = (int)CommandContext.Long(a, "height"),
                HasAlpha = MyProject.Video.MediaImporter.IsAlphaWorkingCopy(path),   // G83
                SequenceFps = sequenceFps,
                Tempo = tempo
            };
            foreach (EffectItem i in c.Doc.AllItems().Where(i => i.StartMs >= duration))
                c.Warnings.Add(Msg.T("engine.effect.theStartOfEffectMsIs", "'{0}' efektinin başlangıcı ({1} ms) yeni medya süresinin ({2} ms) dışında kalıyor.", i.Id, i.StartMs, duration));
        }

        public static void AddEffect(CommandContext c, JObject a, string p)
        {
            List<EffectItem> chain;
            ClipItem clip = null;
            bool free = a["layer"] != null;   // G94: "free" (şema başka değer kabul etmez); iz, efektin süresi belli olunca seçilir
            if (free && (a["clip"] != null || a["track"] != null))
            {
                string other = a["clip"] != null ? "clip" : "track";
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.layerCannotBeCombined", "'layer' ile '{0}' birlikte verilmez.", other),
                    Msg.T("engine.effect.layerOrExplicitTarget", "boş katmanı motor seçsin istiyorsanız yalnız \"layer\":\"free\"; yeri siz seçiyorsanız yalnız '{0}' verin", other), p + ".layer");
                return;
            }
            if (free) chain = null;
            else if (a["clip"] != null)
            {
                if (a["track"] != null) { c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.clipAndTrackCannotBeGiven", "'clip' ile 'track' birlikte verilmez."), Msg.T("engine.effect.onlyClipForAClipEffect", "klip efekti için yalnız 'clip', iz efekti için yalnız 'track'"), p + ".track"); return; }
                string clipId = (string)a["clip"];
                clip = c.Doc.FindClip(clipId);
                if (clip == null || clip.Effects == null)
                {
                    c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.noVideoImageClipWithId", "'{0}' kimlikli video/görüntü klibi bulunamadı.", clipId),
                        Suggest.Hint(clipId, c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Effects != null).Select(x => x.Id), Msg.T("engine.label.effectCapableClips", "efekt alabilen klipler")), p + ".clip");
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
                    c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.noEffectsTrackWithId", "'{0}' kimlikli effects izi bulunamadı.", trackId),
                        Suggest.Hint(trackId, c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.EffectsKind).Select(x => x.Id), Msg.T("engine.label.effectsTracks", "effects izleri")), p + ".track");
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

            int index = 0;
            if (!free && !ReadIndex(c, a, chain, p, out index)) return;
            long start = CommandContext.Long(a, "startMs");
            if (clip != null && !CheckInsideClip(c, clip, start, p + ".startMs")) return;
            EffectItem item = BuildItem(c, a, p, start, p + ".startMs", clip == null);
            if (item == null) return;
            if (a["copyFrom"] != null && !CopyExtras(c, (string)a["copyFrom"], item, p + ".copyFrom")) return;
            if (free)
            {
                chain = FreeTrackFor(c, new List<EffectItem> { item }).Items;
                if (!ReadIndex(c, a, chain, p, out index)) return;
            }
            item.Id = c.Doc.NextId("fx");
            chain.Insert(index, item);
            c.Created.Add(item.Id);
            if (a["intensity"] != null) WarnSaturated(c, c.Effects.Resolve(item.Effect), item.Effect, item.Intensity);   // G70
            JObject setParams = a["params"] as JObject;
            if (setParams != null) WarnInactive(c, c.Effects.Resolve(item.Effect), item, setParams.Properties().Select(x => x.Name));   // G80
        }

        /// <summary>'index' argümanı (zincirdeki yer); verilmediyse sona.</summary>
        private static bool ReadIndex(CommandContext c, JObject a, List<EffectItem> chain, string p, out int index)
        {
            index = chain.Count;
            if (a["index"] == null) return true;
            index = (int)CommandContext.Long(a, "index");
            if (index <= chain.Count) return true;
            c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.indexMustBeIn0Got", "'index' 0..{0} aralığında olmalı, verilen {1}.", chain.Count, index),
                Msg.T("engine.effect.validRange0TheChainHas", "geçerli aralık 0..{0} (zincirde {1} efekt var)", chain.Count, chain.Count), p + ".index");
            return false;
        }

        /// <summary>"layer":"free": bu efektlerin (zamanları proje zamanı) birlikte sığdığı effects izi; gerekirse yeni iz açılır ve uyarıda yazılır.</summary>
        private static Track FreeTrackFor(CommandContext c, List<EffectItem> items)
        {
            bool created;
            Track track = LayerPicker.FreeEffectsTrack(c.Doc, new Track { Kind = ProjectDocument.EffectsKind, Items = items }, 0, out created);
            if (created) LayerPicker.WarnNewTrack(c, track);
            return track;
        }

        /// <summary>Efekt öğesini, klibi, yazıyı ya da grubu siler. Grup silinince İÇİNDEKİ öğeler de silinir (yalnız grubu çözmek için ungroup).</summary>
        /// <summary>
        /// addEffect.copyFrom: çoğaltılan efektin komut alanlarıyla taşınmayan parçaları (keyframe'ler, maske, karışım, modülatörler) derin
        /// kopyayla yeni öğeye geçer. Keyframe zamanları öğenin kendi başına göre olduğu için kaydırma gerekmez.
        /// </summary>
        private static bool CopyExtras(CommandContext c, string sourceId, EffectItem item, string path)
        {
            EffectItem source = c.Doc.FindItem(sourceId);
            if (source == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.copyfromNoEffectItemWithId", "'copyFrom': '{0}' kimlikli efekt öğesi bulunamadı.", sourceId),
                    Suggest.Hint(sourceId, c.Doc.AllEffectItems().Select(x => x.Id), Msg.T("engine.label.existingEffects", "mevcut efektler")), path);
                return false;
            }
            if (source.Effect != item.Effect)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.copyfromMustUseTheSameEffect", "'copyFrom' aynı efektten olmalı: '{0}' \"{1}\", eklenen \"{2}\".", sourceId, source.Effect, item.Effect),
                    Msg.T("engine.effect.giveEffect", "\"effect\": \"{0}\" verin", source.Effect), path);
                return false;
            }
            foreach (var kv in source.Animations) item.Animations[kv.Key] = kv.Value.Select(k => k.Clone()).ToList();
            foreach (ModulatorSpec m in source.Modulators) item.Modulators.Add(m.Clone());
            item.Mask = source.Mask != null ? source.Mask.Clone() : null;
            item.Blend = source.Blend;
            return true;
        }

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
                c.Err(ErrorCodes.NotFound, Msg.T("engine.beat.noItemWithId", "'{0}' kimlikli öğe bulunamadı.", id),
                    Suggest.Hint(id, c.Doc.AllEffectItems().Select(i => i.Id).Concat(c.Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id))
                        .Concat(c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id)).Concat(c.Doc.Groups.Select(g => g.Id)), Msg.T("engine.label.existingEffectItems", "mevcut efekt öğeleri")), p + ".id");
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
                c.Err(ErrorCodes.UnknownParam, Msg.T("engine.effect.effectHasNoParameterNamed", "'{0}' efektinde '{1}' adlı parametre yok.", item.Effect, name),
                    Suggest.Hint(name, desc.Params.Select(x => x.Name), Msg.T("engine.label.validParameters", "geçerli parametreler")), p + ".name");
                return;
            }
            JToken value = CoerceParam(c, param, a["value"], p + ".value");
            if (value == null) return;
            if (!TimelineCommands.NotAnimated(c, item, "params." + name, p + ".value")) return;
            item.Params[name] = value;
            WarnInactive(c, desc, item, new[] { name });   // G80
        }

        public static void SetItem(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem item = c.Doc.FindItem(id);
            if (item == null) { ItemNotFound(c, id, p + ".id"); return; }
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, Msg.T("engine.effect.setitemNeedsAtLeastOneField", "'setItem' için en az bir değiştirilecek alan gerekir."),
                    Msg.T("engine.effect.giveAtLeastOneOfStartms", "şunlardan en az birini verin: startMs, intensity, mix, blend, seed, label, envelope"), p);
                return;
            }
            if (a["startMs"] != null)
            {
                long start = CommandContext.Long(a, "startMs");
                // G86: klip efektinde startMs klibin başına göredir: addEffect ile aynı sınır (zaman çizgisi süresi değil, klip süresi)
                ClipItem owner = c.Doc.Tracks.SelectMany(t => t.Clips).FirstOrDefault(k => k.Effects != null && k.Effects.Contains(item));
                if (owner != null ? !CheckInsideClip(c, owner, start, p + ".startMs") : !CheckInsideMedia(c, start, p + ".startMs", "startMs")) return;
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
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.durationmsAndUntilendCannotBeGiven", "'durationMs' ile 'untilEnd' birlikte verilmez."), Msg.T("engine.effect.eitherAFixedLengthDurationmsOr", "ya sabit süre (durationMs) ya da sona kadar (untilEnd:true)"), p + ".untilEnd");
                return false;
            }
            if ((wantsUntilEnd || a["durationMs"] != null) && given != null && given["holdMs"] != null)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.holdMsCannotBeCombined", "'{0}' ile 'envelope.holdMs' birlikte verilmez: tutma süresini bunlar belirler.", wantsUntilEnd ? "untilEnd" : "durationMs"),
                    Msg.T("engine.effect.removeHoldmsFromEnvelopeAttackmsDecayms", "envelope'tan holdMs'i çıkarın (attackMs/decayMs verilebilir)"), p + ".envelope.holdMs");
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
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.durationmsIsInvalidItCannotBe", "durationMs {0} geçersiz: attackMs ({1}) + decayMs ({2}) = {3} ms'den kısa olamaz, en çok 60000.", duration, env.AttackMs, env.DecayMs, fixedPart),
                    Msg.T("engine.effect.validRangeMsForShorterAlso", "geçerli aralık {0}..{1} ms (daha kısa istiyorsanız envelope.attackMs/decayMs'i de küçültün)", Math.Max(1, fixedPart), 60000), p + ".durationMs");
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
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.toindexMustBeIn0Got", "'toIndex' 0..{0} aralığında olmalı, verilen {1}.", (chain.Count - 1), to),
                    Msg.T("engine.effect.validRange0TheChainHas", "geçerli aralık 0..{0} (zincirde {1} efekt var)", (chain.Count - 1), chain.Count), p + ".toIndex");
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
            bool free = a["layer"] != null;   // G94: önce geçici bir katmanda toplanır, sonra hepsinin birlikte sığdığı ize konur
            Track track = free ? new Track { Kind = ProjectDocument.EffectsKind } : c.Doc.EffectsTrack;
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
            if (free) FreeTrackFor(c, track.Items).Items.AddRange(track.Items);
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
                c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.noMarkerWithId", "'{0}' kimlikli işaret bulunamadı.", id),
                    Suggest.Hint(id, c.Doc.Markers.Select(x => x.Id), Msg.T("engine.label.existingMarkers", "mevcut işaretler")), p + ".id");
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
            c.Err(ErrorCodes.UnknownEffect, Msg.T("engine.effect.noEffectNamed", "'{0}' adlı efekt bulunamadı.", code), Suggest.Hint(code, c.Effects.Codes, Msg.T("engine.label.validEffects", "geçerli efektler")), path);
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
                        c.Err(ErrorCodes.UnknownParam, Msg.T("engine.effect.effectHasNoParameterNamed", "'{0}' efektinde '{1}' adlı parametre yok.", desc.Meta.Code, prop.Name),
                            Suggest.Hint(prop.Name, desc.Params.Select(x => x.Name), Msg.T("engine.label.validParameters", "geçerli parametreler")), path + "." + prop.Name);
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
                    c.Err(ErrorCodes.BadType, Msg.T("engine.effect.mustBeAColorTextGot", "'{0}' bir renk olmalı (metin), verilen {1}.", param.Name, Show(value)), Msg.T("engine.effect.theColorMustBeRrggbbE", "renk \"#RRGGBB\" biçiminde olmalı, ör. \"#FFE0A0\""), path);
                    return null;
                }
                string s = (string)value;
                if (!ColorRegex.IsMatch(s))
                {
                    c.Err(ErrorCodes.InvalidColor, Msg.T("engine.effect.isNotAValidColor", "'{0}' geçerli bir renk değil.", s), Msg.T("engine.effect.theColorMustBeRrggbb6", "renk \"#RRGGBB\" biçiminde olmalı (6 onaltılık hane), ör. \"#FFE0A0\""), path);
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
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.isNotAValidOptionFor", "'{0}', '{1}' için geçerli bir seçenek değil.", optionName, param.Name),
                        Msg.Concat(Msg.T("engine.effect.options", "seçenekler: {0}", ChoiceText(param)), Suggest.Closest(optionName, param.Choices) != null ? Msg.T("engine.effect.dashDidYouMean", " — bunu mu demek istediniz: '{0}'?", Suggest.Closest(optionName, param.Choices)) : null), path);
                    return null;
                }
                return Suggest.NumToken(at);
            }

            if (value == null || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float))
            {
                c.Err(ErrorCodes.BadType, Msg.T("engine.effect.mustBeANumberGot", "'{0}' sayı olmalı, verilen {1}.", param.Name, Show(value)),
                    Msg.T("engine.args.validRange", "geçerli aralık {0}", RangeText(param)), path);
                return null;
            }
            double v = Suggest.ToDouble(value);
            if (v < param.Min || v > param.Max)
            {
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.mustBeInGot", "'{0}' {1}..{2} aralığında olmalı, verilen {3}.", param.Name, Suggest.Num(param.Min), Suggest.Num(param.Max), Suggest.Num(v)),
                    Msg.T("engine.args.validRange", "geçerli aralık {0}", RangeText(param)), path);
                return null;
            }
            if (param.IsDiscrete && v != Math.Floor(v))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.mustBeAWholeNumberGot", "'{0}' tamsayı olmalı, verilen {1}.", param.Name, Suggest.Num(v)),
                    param.Choices != null ? Msg.T("engine.effect.options", "seçenekler: {0}", ChoiceText(param)) : Msg.T("engine.effect.validRangeWholeOnly", "geçerli aralık {0} (yalnız tamsayılar)", RangeText(param)), path);
                return null;
            }
            return Suggest.NumToken(v);
        }

        private static MessageText RangeText(EffectParam p)
        {
            string range = Suggest.Num(p.Min) + ".." + Suggest.Num(p.Max);
            if (p.Choices != null) return Msg.T("engine.effect.rangeWithChoices", "{0} (seçim: {1})", range, ChoiceText(p));
            return Msg.Concat(range, p.IsInt ? Msg.T("engine.effect.rangeWholeNumber", ", tamsayı") : null, p.Unit != null ? Msg.T("engine.effect.rangeUnit", ", birim {0}", p.Unit) : null);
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
                c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.effectHasNoQuickStyles", "'{0}' efektinin hızlı stili yok.", item.Effect), Msg.T("engine.effect.effectsWithStylesAreListedIn", "stili olan efektleri listEffects çıktısındaki 'styles' alanından görebilirsiniz"), p + ".style");
                return;
            }
            EffectStyle style = desc.Styles.FirstOrDefault(s => string.Equals(s.Name, styleName, StringComparison.OrdinalIgnoreCase));
            if (style == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.effectHasNoStyleNamed", "'{0}' efektinde '{1}' adlı stil yok.", item.Effect, styleName),
                    Suggest.Hint(styleName, desc.Styles.Select(s => s.Name), Msg.T("engine.label.validStyleNames", "geçerli stiller")), p + ".style");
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
                c.Warnings.Add(Msg.T("engine.effect.effectHasNoDiceParameterOnly", "'{0}' efektinin @dice işaretli parametresi yok; yalnız efekt tohumu (uSeed) yenilendi.", item.Effect));
            foreach (KeyValuePair<string, double> kv in rolled)
            {
                if (AnimPaths.IsAnimated(item, "params." + kv.Key))
                {
                    c.Warnings.Add(Msg.T("engine.effect.isKeyframedSoTheDiceLeft", "'{0}' keyframe'li olduğu için zar ona dokunmadı.", kv.Key));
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
                    MessageText curveErr = Easing.Problem(name);
                    if (curveErr != null)
                    {
                        c.Err(ErrorCodes.InvalidValue, Msg.T("engine.effect.envelope", "Zarf {0}: {1}", key, curveErr), Msg.Concat(Suggest.Hint(name, Easing.Names, Msg.T("engine.label.validCurves", "geçerli eğriler")), Msg.T("engine.common.customCurveFullList", " (özel eğri: cubic-bezier(x1, y1, x2, y2); tam liste: listCurves)")), path + "." + key);
                        return null;
                    }
                    if (key == "curve") env.Curve = name; else if (key == "attackCurve") env.AttackCurve = name; else env.HoldCurve = name;
                }
                if (given["holdEndLevel"] != null)
                {
                    double lv = CommandContext.Double(given, "holdEndLevel");
                    if (double.IsNaN(lv) || lv < 0.0 || lv > EnvelopeSpec.MaxValue)
                    {
                        c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.envelopeHoldendlevelMustBeIn0", "Zarf holdEndLevel 0..1,25 aralığında olmalı, verilen {0}.", Suggest.Num(lv)), Msg.T("engine.effect.validRange01251", "geçerli aralık 0..1,25 (1 = düz tutma)"), path + ".holdEndLevel");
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
                    MessageText pe = pulse.ValidateText();
                    if (pe != null)
                    {
                        c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.envelopeHoldpulse", "Zarf holdPulse.{0}", pe), Msg.T("engine.effect.hz0515Depth0", "hz 0,5–15, depth 0–1, shape sine|square"), path + ".holdPulse");
                        return null;
                    }
                    env.HoldPulse = pulse.Depth == 0.0 ? null : pulse;   // depth 0 = nabız yok
                }
            }
            long total = env.TotalMs;
            if (total < 1 || total > 60000)
            {
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.envelopeLengthAttackmsHoldmsDecaymsMust", "Zarf süresi (attackMs + holdMs + decayMs) 1..60000 ms olmalı, verilen {0}.", total),
                    Msg.T("engine.effect.validRange160000MsThe", "geçerli aralık 1..60000 ms; toplam süre efektin ne kadar yaşadığını belirler"), path);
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

        private static bool CheckInsideClip(CommandContext c, ClipItem clip, long start, string path)
        {
            long len = Timeline.ClipLengthMs(clip);
            if (start < len) return true;
            c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.startmsOfAClipEffectIs", "Klip efektinde 'startMs' klibin başına göredir ve klip süresinden ({0} ms) küçük olmalı, verilen {1}.", len, start),
                Msg.T("engine.clipTime.validRange0", "geçerli aralık 0..{0}", (len - 1)), path);
            return false;
        }

        internal static bool CheckInsideMedia(CommandContext c, long ms, string path, string name)
        {
            // G76: sınır ana medyanın değil ZAMAN ÇİZGİSİNİN süresidir (son klip/üretici/yazının sonu; videosuz projede tuval süresi).
            // Efekt öğeleri sınırı belirlemez (aksi halde efekt kendi sınırını uzatırdı). Zaman çizgisinde hiçbir şey yoksa eski davranış: ana medyanın süresi.
            long end = Timeline.EffectStartLimitMs(c.Doc);
            if (ms < end) return true;
            c.Err(ErrorCodes.OutOfRange, Msg.T("engine.effect.mustBeLessThanTheTimeline", "'{0}' zaman çizgisinin süresinden ({1} ms) küçük olmalı, verilen {2}.", name, end, ms),
                Msg.T("engine.effect.validRange0TheLastClip", "geçerli aralık 0..{0} (son klip/yazı/üretici {1} ms'de biter)", (end - 1), end), path);
            return false;
        }

        private static void ItemNotFound(CommandContext c, string id, string path)
        {
            c.Err(ErrorCodes.NotFound, Msg.T("engine.effect.noEffectItemWithId", "'{0}' kimlikli efekt öğesi bulunamadı.", id),
                Suggest.Hint(id, c.Doc.AllEffectItems().Select(i => i.Id), Msg.T("engine.label.existingEffectItems", "mevcut efekt öğeleri")), path);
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
