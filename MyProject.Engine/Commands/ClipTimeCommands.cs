using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine.Analysis;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G68 klip zamanı komutları (AMV'nin zaman araçları): freezeFrame (kare dondurma), applySpeedRamp (hazır hız rampası),
    /// ters oynatma (setClip reverse) ve donmuş parçanın addClip ile yeniden kurulması (kopyala/yapıştır).
    /// </summary>
    internal static class ClipTimeCommands
    {
        public const long FreezeMinMs = 100, FreezeMaxMs = 10000;
        /// <summary>Rampa uygulanacak aralığın en kısa süresi, ms.</summary>
        public const long RampMinMs = 100;

        // ---------------------------------------------------------------- freezeFrame

        public static void FreezeFrame(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Track track;
            ClipItem clip = c.Doc.FindClip(id, out track);
            if (clip == null) { NotFound(c, id, p + ".id"); return; }
            if (clip.IsAudioOnly)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + id + "' bir ses klibi: dondurulacak görüntüsü yok.", "video izindeki video klibinin kimliğini verin (" + VideoClipList(c.Doc) + ")", p + ".id");
                return;
            }
            if (clip.FreezeAtMs.HasValue)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + id + "' zaten donmuş bir parça.", "süresini değiştirmek için trimClip {\"id\":\"" + id + "\",\"durationMs\":1500}", p + ".id");
                return;
            }
            MediaRef media = clip.Generator != null ? null : c.Doc.FindMedia(clip.Media);
            if (clip.IsImage || media == null || media.Kind != MediaRef.VideoKind)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + id + "' bir " + (clip.Generator != null ? "üretici" : "görüntü") + " klibi: yalnız video klibinin karesi dondurulur.",
                    (clip.Generator != null ? "üretici zaten süreli bir katmandır" : "fotoğraf zaten sabit durur") + "; süresi trimClip durationMs ile uzatılır. Video klipleri: " + VideoClipList(c.Doc), p + ".id");
                return;
            }

            long at = CommandContext.Long(a, "atMs");
            long start = clip.StartMs, end = Timeline.ClipEndMs(clip);
            if (at <= start || at >= end)
            {
                c.Err(ErrorCodes.OutOfRange, "'atMs' klibin içinde olmalı (" + (start + 1) + ".." + (end - 1) + "), verilen " + at + ".",
                    "geçerli aralık " + (start + 1) + ".." + (end - 1) + " ms (zaman çizgisinde); klibin ilk karesini dondurmak için atMs " + Math.Min(end - 1, start + 40), p + ".atMs");
                return;
            }
            long duration = CommandContext.Long(a, "durationMs");
            if (duration < FreezeMinMs || duration > FreezeMaxMs)
            {
                c.Err(ErrorCodes.OutOfRange, "'durationMs' " + FreezeMinMs + ".." + FreezeMaxMs + " aralığında olmalı, verilen " + duration + ".", "örn. 1000 (1 saniye)", p + ".durationMs");
                return;
            }
            FrameRate fps;
            if (!FrameRate.TryParse(c.Doc.Fps, out fps) || !fps.IsValid)
            {
                c.Err(ErrorCodes.InvalidValue, "Belgedeki kare hızı anlaşılamadı: \"" + c.Doc.Fps + "\".", "kesir olarak verin: \"30/1\"", "fps");
                return;
            }

            // G71: ripple:false → donmuş parça sağa İTMEZ, klibin devamının ÜSTÜNE yazar (klip aynı yerde biter; müzik ve yazı izleri kaymaz).
            // Üstüne yazılacak yer klibin kalan süresi kadardır: daha uzun istenirse parça klibin sonunda biter.
            bool ripple = a["ripple"] == null || (bool)a["ripple"];
            if (!ripple && end - at < FreezeMinMs)
            {
                c.Err(ErrorCodes.OutOfRange, "ripple:false iken donmuş parça klibin devamının üstüne yazar; '" + id + "' klibinde " + at + " ms'den sonra yalnız " + (end - at) + " ms kalıyor (en az " + FreezeMinMs + " gerekir).",
                    "atMs'yi en çok " + (end - FreezeMinMs) + " verin ya da ripple:true bırakın (sağdakiler kayar)", p + ".atMs");
                return;
            }

            // Donacak kare: kullanıcının oynatma kafasında gördüğü kare (hız ve ters oynatma hesaba katılır)
            long frame = ReverseSources.ShownSourceFrame(c.Doc, clip, fps, at);
            long freezeAt = (long)Math.Round(TimeMap.MsOfFrame(fps, frame), MidpointRounding.AwayFromZero);
            freezeAt = Math.Max(0, Math.Min(media.DurationMs - 1, freezeAt));

            if (!ripple) duration = Math.Min(duration, end - at);   // görünüm efektlerinin kopyası da kısalan süreye göre kurulur

            // Kesim anında etkin olan "görünüm" efektleri (renk, vinyet, renk anahtarı, sona kadar süren efektler) donmuş karede de kalmalı
            long local = at - start;
            List<EffectItem> looks = (clip.Effects ?? new List<EffectItem>())
                .Where(e => e.StartMs <= local && local < e.StartMs + e.Envelope.TotalMs && (e.UntilEnd || ProjectLint.ContinuousEffects.Contains(e.Effect)))
                .Select(e => HeldCopy(e, local - e.StartMs, duration)).ToList();

            int before = c.Created.Count;
            TimelineCommands.SplitAt(c, new JObject { ["id"] = id, ["atMs"] = at }, p);
            if (c.Errors.Count > 0) return;
            ClipItem right = c.Doc.FindClip(c.Created[before]);   // splitAt'in ilk ürettiği kimlik = sağ parça
            ClipItem left = clip;

            var frozen = new ClipItem
            {
                Media = left.Media,
                StartMs = Timeline.ClipEndMs(left),
                DurationMs = duration,
                FreezeAtMs = freezeAt,
                Volume = right.Volume,
                // Sağ parçanın taban değerleri kesim anındaki değerlerdir (splitAt anahtarları böyle böler): donan kare o anki yerinde durur
                Transform = right.Transform != null ? right.Transform.Clone() : new TransformData(),
                Mask = right.Mask != null ? right.Mask.Clone() : null,
                Blend = right.Blend,
                Effects = new List<EffectItem>()
            };
            foreach (ModulatorSpec m in right.Modulators) frozen.Modulators.Add(m.Clone());
            frozen.Id = c.Doc.NextId("cl");
            c.Created.Insert(before, frozen.Id);   // sözleşme: createdIds = [donmuş parça, sağ parça, …]
            foreach (EffectItem e in looks)
            {
                e.Id = c.Doc.NextId("fx");
                frozen.Effects.Add(e);
                c.Created.Add(e.Id);
            }

            if (!ripple)
            {
                OverwriteWithFrozen(c, track, left, right, frozen, end, Math.Max(1, (long)Math.Ceiling(1000.0 * fps.Den / fps.Num)), before, p);
                if (c.Errors.Count > 0) return;
                c.HistorySummary = id + " " + Seconds(at) + " sn'de " + Seconds(frozen.DurationMs.Value) + " sn dondur (kaydırmadan)";
                if (frozen.DurationMs.Value < CommandContext.Long(a, "durationMs") - 1)
                    c.Warnings.Add("Donmuş parça " + CommandContext.Long(a, "durationMs") + " ms yerine " + frozen.DurationMs.Value + " ms oldu: ripple:false iken klibin sonunu aşamaz.");
                return;
            }

            // Dalgalı kaydırma: sağ parça donmuş parçanın arkasına; aynı izde eskiden klibin sonrasında olan her şey aynı miktarda sağa
            right.StartMs = frozen.StartMs + duration;
            long delta = Timeline.ClipEndMs(right) - end;   // hız 1'de tam durationMs; hızlı klipte tamsayı yuvarlaması ±1 ms olabilir (komşuluk korunur)
            foreach (ClipItem other in track.Clips)
                if (other != left && other != right && other.StartMs >= end) other.StartMs += delta;
            foreach (TextItem x in track.Texts)
                if (x.StartMs >= end) x.StartMs += delta;

            track.Clips.Insert(track.Clips.IndexOf(left) + 1, frozen);
            ItemGroup g = c.Doc.GroupOf(left.Id);
            if (g != null) g.Items.Insert(g.Items.IndexOf(left.Id) + 1, frozen.Id);
            // Bölünen klipten SONRAKİ kesmeye konmuş geçiş artık sağ parçaya aittir
            foreach (TransitionItem tr in track.Transitions)
                if (tr.FromClip == left.Id) tr.FromClip = right.Id;

            c.HistorySummary = id + " " + Seconds(at) + " sn'de " + Seconds(duration) + " sn dondur";
        }

        /// <summary>
        /// G71 ripple:false: donmuş parça sağ parçanın başının ÜSTÜNE yazılır. Sağ parça bir kez daha bölünür, donmuş parçanın altında kalan
        /// orta dilim atılır; kuyruk eski bitiş anında biter. Zaman çizgisinde başka hiçbir şey yerinden oynamaz.
        /// Gözle: "sol | ❄ donmuş | kuyruk" — toplam genişlik dondurmadan önceki klibin genişliğine eşittir.
        /// </summary>
        private static void OverwriteWithFrozen(CommandContext c, Track track, ClipItem left, ClipItem right, ClipItem frozen, long end, long frameMs, int createdBefore, string p)
        {
            long cutEnd = frozen.StartMs + frozen.DurationMs.Value;
            ClipItem tail = null;
            ClipItem covered = right;
            if (end - cutEnd >= frameMs && cutEnd > right.StartMs && cutEnd < Timeline.ClipEndMs(right))
            {
                int splitFrom = c.Created.Count;
                TimelineCommands.SplitAt(c, new JObject { ["id"] = right.Id, ["atMs"] = cutEnd }, p);
                if (c.Errors.Count > 0) return;
                tail = c.Doc.FindClip(c.Created[splitFrom]);
                // Hızlı/yavaş klipte tamsayı yuvarlaması ±1 ms oynatabilir: kuyruk tam eski bitişte bitsin, fark donmuş parçaya gitsin
                long wanted = end - Timeline.ClipLengthMs(tail);
                tail.StartMs = Math.Max(frozen.StartMs + 1, wanted);
                frozen.DurationMs = tail.StartMs - frozen.StartMs;
            }
            else frozen.DurationMs = end - frozen.StartMs;   // kuyruk bir kareden kısa kalacaktı: donmuş parça klibin sonuna dek sürer

            // Donmuş parça yerine girer (kombodaysa kombonun üyesi olur: dilim atılınca kombo dağılmasın diye ÖNCE eklenir)
            track.Clips.Insert(track.Clips.IndexOf(left) + 1, frozen);
            ItemGroup g = c.Doc.GroupOf(left.Id);
            if (g != null) g.Items.Insert(g.Items.IndexOf(left.Id) + 1, frozen.Id);

            // Altta kalan dilim (ve efektleri) atılır
            track.Clips.Remove(covered);
            var gone = new List<string> { covered.Id };
            gone.AddRange((covered.Effects ?? new List<EffectItem>()).Select(e => e.Id));
            foreach (string id in gone) c.Doc.RemoveFromGroups(id);
            c.Created.RemoveAll(id => gone.Contains(id));
            // createdIds sözleşmesi: [donmuş parça, (varsa) kuyruk, …efektler]
            if (tail != null && c.Created.Remove(tail.Id)) c.Created.Insert(createdBefore + 1, tail.Id);
            // Bu klipten SONRAKİ kesmeye konmuş geçiş artık en sondaki parçaya aittir
            ClipItem last = tail ?? frozen;
            foreach (TransitionItem tr in track.Transitions)
                if (tr.FromClip == left.Id || tr.FromClip == covered.Id) tr.FromClip = last.Id;
        }

        /// <summary>
        /// Donmuş parçaya konan efekt kopyası: klip başından sonuna tam güçte. Keyframe'li değerler kesim anındaki hâlleriyle sabitlenir.
        /// </summary>
        private static EffectItem HeldCopy(EffectItem e, long elapsed, long duration)
        {
            var copy = new EffectItem
            {
                Effect = e.Effect, Label = e.Label, StartMs = 0, Seed = e.Seed, Intensity = e.Intensity, Mix = e.Mix,
                Params = (JObject)e.Params.DeepClone(),
                Envelope = new EnvelopeData { AttackMs = 0, HoldMs = (int)duration, DecayMs = 0, Curve = e.Envelope.Curve },
                SourcePackId = e.SourcePackId, Mask = e.Mask != null ? e.Mask.Clone() : null, Blend = e.Blend, UntilEnd = true
            };
            foreach (var kv in e.Animations)
                if (kv.Value.Count > 0) AnimPaths.SetBase(copy, kv.Key, Animatable.Evaluate(0, kv.Value, elapsed));
            foreach (ModulatorSpec m in e.Modulators) copy.Modulators.Add(m.Clone());
            return copy;
        }

        // ---------------------------------------------------------------- applySpeedRamp

        public static void ApplySpeedRamp(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Track track;
            ClipItem clip = c.Doc.FindClip(id, out track);
            if (clip == null) { NotFound(c, id, p + ".id"); return; }
            if (clip.IsImage)
            {
                string what = clip.FreezeAtMs.HasValue ? "donmuş parça" : clip.Generator != null ? "üretici klibi" : "görüntü klibi";
                c.Err(ErrorCodes.InvalidValue, "'" + id + "' bir " + what + ": oynatma hızı yok.", "hız rampası video ve ses klibinde olur (" + VideoClipList(c.Doc) + "); süreyi trimClip durationMs ile değiştirin", p + ".id");
                return;
            }
            string code = (string)a["ramp"];
            bool remove = code == SpeedRamps.None;
            if (clip.IsAudioOnly && !remove)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + id + "' bir ses klibi: hızı değişen klipte ses henüz çalınmıyor, rampa klibi tamamen sustururdu.",
                    "rampayı video klibine uygulayın; ses klibinde sabit hız setClip {\"id\":\"" + id + "\",\"speed\":1.5} ile verilir", p + ".id");
                return;
            }
            SpeedRamp ramp = remove ? null : SpeedRamps.Find(code);
            if (!remove && ramp == null)
            {
                var codes = SpeedRamps.Codes.Concat(new[] { SpeedRamps.None }).ToList();
                c.Err(ErrorCodes.InvalidValue, "Bilinmeyen hız rampası: '" + code + "'.", Suggest.Hint(code, codes, "geçerli rampalar"), p + ".ramp");
                return;
            }
            bool ripple = a["ripple"] == null || (bool)a["ripple"];
            long start = clip.StartMs, end = Timeline.ClipEndMs(clip);
            List<Keyframe> old;
            clip.Animations.TryGetValue("speed", out old);
            bool hadKeys = old != null && old.Count > 0;

            if (remove)
            {
                if (!hadKeys)
                {
                    c.Err(ErrorCodes.NotFound, "'" + id + "' klibinde hız rampası (hız anahtarı) yok.", "sabit hız setClip {\"id\":\"" + id + "\",\"speed\":1} ile değişir", p + ".ramp");
                    return;
                }
                clip.Animations.Remove("speed");
                clip.Speed = 1.0;
            }
            else
            {
                long from = a["fromMs"] != null ? CommandContext.Long(a, "fromMs") : start;
                long to = a["toMs"] != null ? CommandContext.Long(a, "toMs") : end;
                if (from < start || to > end || to - from < RampMinMs)
                {
                    c.Err(ErrorCodes.OutOfRange, "Rampa aralığı geçersiz: fromMs " + from + ", toMs " + to + " (klip " + start + ".." + end + " ms).",
                        "klibin içinde en az " + RampMinMs + " ms'lik bir aralık verin (zaman çizgisinde ms) ya da fromMs/toMs vermeyin (tüm klip)", p + (a["fromMs"] != null && (from < start || from > end - RampMinMs) ? ".fromMs" : ".toMs"));
                    return;
                }
                long source = clip.OutMs - clip.InMs;
                long fromLocal = from - start, toLocal = to - start;
                // Aralığın dışı sabit hızda kalır: anahtarlı klipte aralık başındaki hız, sabit hızlıda klibin hızı
                double outside = hadKeys ? Animatable.Evaluate(clip.Speed, old, fromLocal) : clip.Speed;
                // Rampanın göstereceği kaynak parçası = aralığın ESKİ hızla tükettiği kaynak (alan)
                double areaFrom = Math.Min(source, Animatable.Integrate(clip.Speed, old, fromLocal));
                double areaTo = to == end ? source : Math.Min(source, Animatable.Integrate(clip.Speed, old, toLocal));
                double part = areaTo - areaFrom;
                part = Math.Max(1.0, Math.Min(part, source - outside * fromLocal));
                // Alan sabit, ortalama hız belli → süre = alan / ortalama hız
                long length = Math.Max(ramp.Points.Count, (long)Math.Round(part / ramp.AverageSpeed, MidpointRounding.AwayFromZero));

                var keys = new List<Keyframe>();
                if (fromLocal > 0) keys.Add(new Keyframe { TMs = 0, V = outside, Ease = "step" });
                keys.AddRange(ramp.BuildKeys(length, fromLocal));
                if (to < end)
                {
                    Keyframe last = keys[keys.Count - 1];
                    last.Ease = "step";
                    keys.Add(new Keyframe { TMs = last.TMs + 1, V = outside, Ease = Animatable.DefaultEase });
                }
                clip.Animations["speed"] = keys;
                clip.Speed = keys[0].V;   // taban değer = ilk anahtar (setKeyframe ile aynı kural)
                if (hadKeys) c.Warnings.Add("'" + id + "' klibinin önceki hız anahtarları rampayla değiştirildi.");
            }

            long newEnd = Timeline.ClipEndMs(clip);
            if (ripple)
            {
                long delta = newEnd - end;
                if (delta != 0)
                {
                    foreach (ClipItem other in track.Clips)
                        if (other != clip && other.StartMs >= end) other.StartMs += delta;
                    foreach (TextItem x in track.Texts)
                        if (x.StartMs >= end) x.StartMs += delta;
                }
            }
            else
            {
                string other = Timeline.OverlapWith(track, clip.StartMs, newEnd - clip.StartMs, clip.Id);
                if (other != null)
                {
                    c.Err(ErrorCodes.Overlap, "Rampa klibi " + (newEnd - clip.StartMs) + " ms'ye uzatıyor ve '" + other + "' ile üst üste biniyor.",
                        "\"ripple\": true verin (sağdaki klipler kayar) ya da önce sağda yer açın", p + ".ripple");
                    return;
                }
            }
            long len = Timeline.ClipLengthMs(clip);
            if (clip.FadeInMs > len) clip.FadeInMs = len;
            if (clip.FadeOutMs > len) clip.FadeOutMs = len;

            MediaRef media = c.Doc.FindMedia(clip.Media);
            if (!remove && media != null && (media.Kind == MediaRef.AudioKind || media.HasAudio != false) && clip.Volume > 0)
                c.Warnings.Add("'" + id + "': hızı değişen (rampalı) klipte ses henüz çalınmıyor; görüntü etkilenmez.");

            c.HistorySummary = id + " " + (remove ? "hız rampası kaldırıldı" : ramp.Name);
        }

        // ---------------------------------------------------------------- setClip reverse

        /// <summary>setClip'in "reverse" alanı (öteki alanlar eski SetClip'e gider).</summary>
        public static void SetClipReverse(CommandContext c, JObject a, string p, Action<CommandContext, JObject, string> original)
        {
            string id = (string)a["id"];
            ClipItem clip = c.Doc.FindClip(id);
            if (clip == null) { original(c, a, p); return; }   // eski "klip bulunamadı" hatası
            if (!SetReverse(c, clip, (bool)a["reverse"], p + ".reverse")) return;
            var rest = (JObject)a.DeepClone();
            rest.Remove("reverse");
            if (rest.Properties().Any(x => x.Name != "id")) original(c, rest, p);
        }

        private static bool SetReverse(CommandContext c, ClipItem clip, bool value, string p)
        {
            if (value)
            {
                MediaRef media = clip.Generator != null ? null : c.Doc.FindMedia(clip.Media);
                if (clip.IsImage || media == null || media.Kind == MediaRef.ImageKind)
                {
                    string what = clip.FreezeAtMs.HasValue ? "donmuş parça" : clip.Generator != null ? "üretici klibi" : "görüntü klibi";
                    c.Err(ErrorCodes.InvalidValue, "'" + clip.Id + "' bir " + what + ": ters oynatılacak hareketli kaynağı yok.",
                        "ters oynatma video ve ses klibinde olur (" + VideoClipList(c.Doc) + ")", p);
                    return false;
                }
            }
            clip.Reverse = value;
            return true;
        }

        // ---------------------------------------------------------------- addClip: donmuş parça / ters

        /// <summary>addClip'in "freezeAtMs" ve "reverse" alanları.</summary>
        public static void AddClip(CommandContext c, JObject a, string p, Action<CommandContext, JObject, string> original)
        {
            if (a["freezeAtMs"] != null) { AddFrozenClip(c, a, p); return; }
            if (a["reverse"] == null) { original(c, a, p); return; }
            var rest = (JObject)a.DeepClone();
            rest.Remove("reverse");
            int before = c.Created.Count, errors = c.Errors.Count;
            original(c, rest, p);
            if (c.Errors.Count > errors || c.Created.Count <= before) return;
            ClipItem clip = c.Doc.FindClip(c.Created[c.Created.Count - 1]);
            if (clip != null) SetReverse(c, clip, (bool)a["reverse"], p + ".reverse");
        }

        private static void AddFrozenClip(CommandContext c, JObject a, string p)
        {
            string mediaId = (string)a["media"];
            MediaRef media = c.Doc.FindMedia(mediaId);
            if (media == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + mediaId + "' kimlikli medya havuzda yok.", Suggest.Hint(mediaId, c.Doc.MediaPool.Select(x => x.Id), "havuzdaki medyalar") + " (önce addMedia)", p + ".media");
                return;
            }
            if (media.Kind != MediaRef.VideoKind)
            {
                c.Err(ErrorCodes.InvalidValue, "'freezeAtMs' yalnız video medyasında olur; '" + mediaId + "' " + media.Kind + " medyası.", "video medyası verin", p + ".freezeAtMs");
                return;
            }
            foreach (string f in new[] { "inMs", "outMs", "reverse" })
                if (a[f] != null) { c.Err(ErrorCodes.InvalidValue, "Donmuş parçada '" + f + "' olmaz.", "yalnız freezeAtMs ve durationMs verin", p + "." + f); return; }
            if (a["durationMs"] == null) { c.Err(ErrorCodes.MissingArg, "Donmuş parça için 'durationMs' gerekir.", "örn. 1000", p + ".durationMs"); return; }
            long freezeAt = CommandContext.Long(a, "freezeAtMs");
            if (freezeAt >= media.DurationMs)
            {
                c.Err(ErrorCodes.OutOfRange, "'freezeAtMs' " + freezeAt + " medyanın dışında (" + media.DurationMs + " ms).", "geçerli aralık 0.." + (media.DurationMs - 1), p + ".freezeAtMs");
                return;
            }
            var clip = new ClipItem
            {
                Media = media.Id, StartMs = CommandContext.Long(a, "startMs"), DurationMs = CommandContext.Long(a, "durationMs"), FreezeAtMs = freezeAt,
                Transform = new TransformData(), Effects = new List<EffectItem>()
            };
            Track track = null;
            if (a["track"] != null)
            {
                string trackId = (string)a["track"];
                track = c.Doc.FindTrack(trackId);
                if (track == null || track.Kind != ProjectDocument.VideoKind)
                {
                    c.Err(track == null ? ErrorCodes.NotFound : ErrorCodes.InvalidValue, track == null ? "'" + trackId + "' kimlikli iz bulunamadı." : "Donmuş parça yalnız \"video\" izine konur; '" + trackId + "' " + track.Kind + " izi.",
                        Suggest.Hint(trackId, c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).Select(t => t.Id), "video izleri"), p + ".track");
                    return;
                }
                if (!TimelineCommands.CheckFree(c, track, clip.StartMs, clip.DurationMs.Value, null, p + ".startMs")) return;
            }
            else
                for (int i = c.Doc.Tracks.Count - 1; i >= 0 && track == null; i--)
                {
                    Track t = c.Doc.Tracks[i];
                    if (t.Kind == ProjectDocument.VideoKind && !t.Locked && Timeline.OverlapWith(t, clip.StartMs, clip.DurationMs.Value, null) == null) track = t;
                }
            if (track == null)
            {
                track = new Track { Kind = ProjectDocument.VideoKind, Id = c.Doc.NextTrackId(ProjectDocument.VideoKind) };
                TimelineCommands.InsertTrack(c.Doc, track);
                c.Warnings.Add("Yeni iz oluşturuldu: '" + track.Id + "' (video).");
            }
            clip.Id = c.Doc.NextId("cl");
            track.Clips.Add(clip);
            c.Created.Add(clip.Id);
        }

        // ---------------------------------------------------------------- Ortak

        private static void NotFound(CommandContext c, string id, string p)
        {
            c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli klip bulunamadı.", Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id), "mevcut klipler"), p);
        }

        private static string VideoClipList(ProjectDocument doc)
        {
            List<string> ids = doc.Tracks.SelectMany(t => t.Clips).Where(x => !x.IsImage && x.Transform != null).Select(x => x.Id).Take(10).ToList();
            return ids.Count == 0 ? "projede video klibi yok" : "video klipleri: " + string.Join(", ", ids);
        }

        private static string Seconds(long ms)
        {
            return (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture).Replace('.', ',');
        }
    }
}
