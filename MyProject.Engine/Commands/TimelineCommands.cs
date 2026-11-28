using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Şema 2 komutları: medya havuzu, klipler, izler, yazı, grup, tuval, kamera, dönüşüm, maske, keyframe.
    /// Argümanlar şema doğrulamasından GEÇMİŞ gelir; burada anlamsal kurallar (kimlik var mı, üst üste binme, aralık) denetlenir.
    /// </summary>
    internal static class TimelineCommands
    {
        private static readonly Regex ColorRegex = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        internal static readonly string[] VideoExt = { ".mp4", ".mov", ".mkv", ".webm", ".avi", ".m4v" };
        internal static readonly string[] AudioExt = { ".mp3", ".m4a", ".wav", ".aac", ".ogg", ".flac", ".opus" };
        internal static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
        internal const long DefaultImageMs = 3000;

        // Hazır en-boy oranları, 1080 tabanlı (kısa kenar 1080)
        internal static readonly Dictionary<string, int[]> Aspects = new Dictionary<string, int[]>(StringComparer.Ordinal)
        {
            { "9:16", new[] { 1080, 1920 } },
            { "16:9", new[] { 1920, 1080 } },
            { "1:1", new[] { 1080, 1080 } },
            { "4:5", new[] { 1080, 1350 } }
        };

        // ---------------------------------------------------------------- Şemalar

        internal static JObject Range(string description, string animPath)
        {
            double min, max;
            AnimPaths.TryRange(animPath, out min, out max);
            return S.Num(description + " (" + Suggest.Num(min) + ".." + Suggest.Num(max) + ")", min, max);
        }

        internal static JObject CropSchema()
        {
            return S.Obj(new JObject
            {
                ["l"] = Range("Soldan kesilen oran", "transform.crop.l"),
                ["t"] = Range("Üstten kesilen oran", "transform.crop.t"),
                ["r"] = Range("Sağdan kesilen oran", "transform.crop.r"),
                ["b"] = Range("Alttan kesilen oran", "transform.crop.b")
            }, null, "Kırpma; verilmeyen kenarlar değişmez. l+r ve t+b 1'den küçük olmalı.");
        }

        internal static JObject TextTransformSchema()
        {
            return S.Obj(new JObject
            {
                ["x"] = Range("Yazı merkezinin yatay yeri, tuvale oran", "transform.x"),
                ["y"] = Range("Yazı merkezinin dikey yeri, tuvale oran", "transform.y"),
                ["scale"] = Range("Boyut çarpanı", "transform.scale"),
                ["rotationDeg"] = Range("Dönme, derece", "transform.rotationDeg"),
                ["opacity"] = Range("Opaklık", "transform.opacity")
            }, null, "Yazının yeri; verilmeyenler varsayılan (x 0.5, y 0.85, scale 1, rotationDeg 0, opacity 1).");
        }

        // ---------------------------------------------------------------- Medya ve klipler

        public static void AddMedia(CommandContext c, JObject a, string p)
        {
            string path = (string)a["path"];
            if (string.IsNullOrWhiteSpace(path)) { c.Err(ErrorCodes.InvalidValue, "'path' boş olamaz.", "medya dosyasının yolunu verin", p + ".path"); return; }
            string kind = a["kind"] != null ? (string)a["kind"] : KindFromExtension(path);
            if (kind == null)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + Path.GetExtension(path) + "' uzantısından medya türü anlaşılamadı.",
                    "'kind' verin: " + string.Join(", ", MediaRef.Kinds) + " (video: " + string.Join(" ", VideoExt) + "; ses: " + string.Join(" ", AudioExt) + "; görüntü: " + string.Join(" ", ImageExt) + ")", p + ".kind");
                return;
            }
            var m = new MediaRef { Kind = kind, Path = path };
            if (a["sourcePath"] != null && !string.IsNullOrWhiteSpace((string)a["sourcePath"])) m.SourcePath = (string)a["sourcePath"];
            if (m.HasDuration)
            {
                if (a["durationMs"] == null) { c.Err(ErrorCodes.MissingArg, "'" + kind + "' medyası için 'durationMs' gerekir.", "ffprobe'un verdiği süreyi ms olarak verin", p + ".durationMs"); return; }
                m.DurationMs = CommandContext.Long(a, "durationMs");
            }
            if (m.HasSize)
            {
                if (a["width"] == null || a["height"] == null) { c.Err(ErrorCodes.MissingArg, "'" + kind + "' medyası için 'width' ve 'height' gerekir.", "döndürme uygulanmış görüntü boyutunu verin", p + (a["width"] == null ? ".width" : ".height")); return; }
                m.Width = (int)CommandContext.Long(a, "width");
                m.Height = (int)CommandContext.Long(a, "height");
            }
            if (a["hasAudio"] != null)
            {
                if (kind != MediaRef.VideoKind) { c.Err(ErrorCodes.InvalidValue, "'hasAudio' yalnız video medyasında anlamlı.", "ses medyası zaten sestir; görüntüde ses yok", p + ".hasAudio"); return; }
                m.HasAudio = (bool)a["hasAudio"];
            }
            m.Id = c.Doc.NextId("md");
            c.Doc.MediaPool.Add(m);
            c.Created.Add(m.Id);
        }

        public static void AddClip(CommandContext c, JObject a, string p)
        {
            MediaRef media = FindMedia(c, (string)a["media"], p + ".media");
            if (media == null) return;
            Track track;
            bool newTrack = false;
            if (a["track"] != null)
            {
                track = FindTrack(c, (string)a["track"], p + ".track");
                if (track == null || !CheckTrackAccepts(c, track, media, p + ".track")) return;
            }
            else
            {
                track = new Track { Kind = media.Kind == MediaRef.AudioKind ? ProjectDocument.AudioKind : ProjectDocument.VideoKind };
                newTrack = true;
            }

            var clip = new ClipItem { Media = media.Id, StartMs = CommandContext.Long(a, "startMs") };
            Track reuse = null;   // C60: 'track' verilmediyse aynı türde, aralığı boş MEVCUT iz (en üstteki) kullanılır; yoksa yeni iz
            if (media.Kind == MediaRef.ImageKind)
            {
                if (a["inMs"] != null || a["outMs"] != null) { c.Err(ErrorCodes.InvalidValue, "Görüntü klibinde 'inMs'/'outMs' yok.", "süre için 'durationMs' verin (varsayılan " + DefaultImageMs + ")", p + (a["inMs"] != null ? ".inMs" : ".outMs")); return; }
                clip.DurationMs = a["durationMs"] != null ? CommandContext.Long(a, "durationMs") : DefaultImageMs;
            }
            else
            {
                if (a["durationMs"] != null) { c.Err(ErrorCodes.InvalidValue, "'durationMs' yalnız görüntü klibinde verilir.", "video/ses klibinin süresini 'inMs'/'outMs' belirler", p + ".durationMs"); return; }
                clip.InMs = a["inMs"] != null ? CommandContext.Long(a, "inMs") : 0;
                clip.OutMs = a["outMs"] != null ? CommandContext.Long(a, "outMs") : media.DurationMs;
                if (!CheckSourceRange(c, media, clip.InMs, clip.OutMs, p)) return;
            }
            if (track.Kind == ProjectDocument.VideoKind) { clip.Transform = new TransformData(); clip.Effects = new List<EffectItem>(); }
            if (newTrack)
            {
                // Listede en üstteki (son) uygun iz: aynı tür, kilitsiz, [start, start+süre) boş. Kilitli iz seçilmez (TrackLock reddederdi).
                long length = Timeline.ClipLengthMs(clip);
                for (int ti = c.Doc.Tracks.Count - 1; ti >= 0 && reuse == null; ti--)
                {
                    Track cand = c.Doc.Tracks[ti];
                    if (cand.Kind != track.Kind || cand.Locked) continue;
                    if (Timeline.OverlapWith(cand, clip.StartMs, length, null) == null) reuse = cand;
                }
                if (reuse != null) { track = reuse; newTrack = false; }
            }
            if (!newTrack && !CheckFree(c, track, clip.StartMs, Timeline.ClipLengthMs(clip), null, p + ".startMs")) return;

            if (newTrack)
            {
                track.Id = c.Doc.NextTrackId(track.Kind);
                InsertTrack(c.Doc, track);
                c.Warnings.Add("Yeni iz oluşturuldu: '" + track.Id + "' (" + track.Kind + ").");
            }
            clip.Id = c.Doc.NextId("cl");
            track.Clips.Add(clip);
            c.Created.Add(clip.Id);
        }

        public static void MoveClip(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            long start = CommandContext.Long(a, "startMs");
            Track from;
            ClipItem clip = c.Doc.FindClip(id, out from);
            if (clip == null)
            {
                TextItem text = c.Doc.FindText(id, out from);
                if (text == null) { ClipNotFound(c, id, p + ".id"); return; }
                Track toText = from;
                if (a["track"] != null)
                {
                    toText = FindTrack(c, (string)a["track"], p + ".track");
                    if (toText == null) return;
                    if (toText.Kind != ProjectDocument.TextKind) { c.Err(ErrorCodes.InvalidValue, "Yazı yalnız \"text\" türünde bir ize taşınır; '" + toText.Id + "' " + toText.Kind + " izi.", Suggest.Hint("", TrackIds(c.Doc, ProjectDocument.TextKind), "yazı izleri"), p + ".track"); return; }
                }
                if (!CheckFree(c, toText, start, text.DurationMs, id, p + ".startMs")) return;
                text.StartMs = start;
                if (toText != from) { from.Texts.Remove(text); toText.Texts.Add(text); }
                return;
            }
            Track to = from;
            if (a["track"] != null)
            {
                to = FindTrack(c, (string)a["track"], p + ".track");
                if (to == null || !CheckTrackAccepts(c, to, c.Doc.FindMedia(clip.Media), p + ".track")) return;
                if ((to.Kind == ProjectDocument.VideoKind) != (from.Kind == ProjectDocument.VideoKind))
                {
                    c.Err(ErrorCodes.InvalidValue, "Klip '" + from.Kind + "' izinden '" + to.Kind + "' izine taşınamaz (dönüşüm/efekt bilgisi kaybolur).", "aynı türde bir iz seçin: " + string.Join(", ", TrackIds(c.Doc, from.Kind)), p + ".track");
                    return;
                }
            }
            if (!CheckFree(c, to, start, Timeline.ClipLengthMs(clip), id, p + ".startMs")) return;
            clip.StartMs = start;
            if (to != from) { from.Clips.Remove(clip); to.Clips.Add(clip); }
        }

        public static void TrimClip(CommandContext c, JObject a, string p)
        {
            Track track;
            ClipItem clip = FindClip(c, (string)a["id"], p + ".id", out track);
            if (clip == null) return;
            if (a["inMs"] == null && a["outMs"] == null && a["durationMs"] == null)
            {
                c.Err(ErrorCodes.MissingArg, "'trimClip' için en az bir alan gerekir.", clip.IsImage ? "görüntü klibinde 'durationMs' verin" : "'inMs' ve/veya 'outMs' verin", p);
                return;
            }
            if (clip.IsImage)
            {
                if (a["inMs"] != null || a["outMs"] != null) { c.Err(ErrorCodes.InvalidValue, "Görüntü klibinde 'inMs'/'outMs' yok.", "süreyi 'durationMs' ile değiştirin", p + (a["inMs"] != null ? ".inMs" : ".outMs")); return; }
                long dur = CommandContext.Long(a, "durationMs");
                if (!CheckFree(c, track, clip.StartMs, dur, clip.Id, p + ".durationMs")) return;
                clip.DurationMs = dur;
                return;
            }
            if (a["durationMs"] != null) { c.Err(ErrorCodes.InvalidValue, "'durationMs' yalnız görüntü klibinde verilir.", "video/ses klibinde 'inMs'/'outMs' verin", p + ".durationMs"); return; }
            long inMs = a["inMs"] != null ? CommandContext.Long(a, "inMs") : clip.InMs;
            long outMs = a["outMs"] != null ? CommandContext.Long(a, "outMs") : clip.OutMs;
            if (!CheckSourceRange(c, c.Doc.FindMedia(clip.Media), inMs, outMs, p)) return;
            bool keep = a["keepContentAnimation"] != null && (bool)a["keepContentAnimation"];
            long shift = 0;   // baş kırpmada klibin başlangıcının zaman çizgisinde kayacağı ms (yalnız keepContentAnimation)
            // G68: ters klibin BAŞI kaynağın sonudur (outMs): başı kırpılan klipte outMs değişir
            long headDelta = clip.Reverse ? clip.OutMs - outMs : inMs - clip.InMs;
            if (keep && headDelta != 0)
            {
                if (clip.Animations.ContainsKey("speed") && clip.Animations["speed"].Count > 0)
                {
                    c.Err(ErrorCodes.InvalidValue, "Hızı anahtarlı klipte baş kırpılırken animasyon içerikle taşınamaz (hız integrali başa bağlı).",
                        "önce hız anahtarlarını silin ya da 'keepContentAnimation' vermeyin", p + ".keepContentAnimation");
                    return;
                }
                // Gözle: kaynaktan Δkaynak ms atlanırsa klip zaman çizgisinde Δkaynak/hız ms sağa başlar; animasyon bu kadar sola kayar ki içerikle aynı karede kalsın.
                shift = (long)Math.Round(headDelta / clip.Speed, MidpointRounding.AwayFromZero);
            }
            long oldIn = clip.InMs, oldOut = clip.OutMs;
            clip.InMs = inMs;
            clip.OutMs = outMs;
            if (!CheckFree(c, track, clip.StartMs, Timeline.ClipLengthMs(clip), clip.Id, p + ".outMs")) { clip.InMs = oldIn; clip.OutMs = oldOut; return; }
            if (shift != 0) ShiftClipAnimation(c, clip, shift);
        }

        /// <summary>
        /// Baş kırpmada klibin yerel zamanı shift ms kadar "sola" kayar (shift &gt; 0: kırpma; shift &lt; 0: sola uzatma). Klibin kendi anahtarları −shift ms taşınır;
        /// 0'ın soluna düşenler splitAt kuralıyla sınırda tek anahtara indirgenir (sınırdaki değer korunur). Klip içi efektlerin başlangıcı aynı kadar kayar;
        /// tümüyle sol tarafta kalanlar silinir, sınırı aşanların kalan kısmı tutulur. Efektin kendi anahtarları efektin başına göredir: yalnız kesilince bölünür.
        /// </summary>
        private static void ShiftClipAnimation(CommandContext c, ClipItem clip, long shift)
        {
            foreach (var kv in clip.Animations.ToList())
            {
                if (kv.Value.Count == 0) continue;
                if (shift < 0 || kv.Value[0].TMs >= shift)
                {
                    // tümü sınırın sağında (ya da sola uzatma): hepsi aynı miktar kayar, ilk değer öncesini dolduruyor
                    foreach (Keyframe k in kv.Value) k.TMs -= shift;
                    continue;
                }
                List<Keyframe> l, r;
                Animatable.Split(kv.Value, shift, out l, out r);
                clip.Animations[kv.Key] = r;
                AnimPaths.SetBase(clip, kv.Key, r[0].V);
            }
            if (clip.Effects == null) return;
            foreach (EffectItem e in clip.Effects.ToList())
            {
                if (shift < 0) { e.StartMs -= shift; continue; }
                long eEnd = e.StartMs + e.Envelope.TotalMs;
                int at = clip.Effects.IndexOf(e);
                if (eEnd <= shift) { clip.Effects.RemoveAt(at); continue; }      // tümüyle kırpılan kısımda kaldı
                if (e.StartMs >= shift) { e.StartMs -= shift; continue; }          // tümüyle sağda: yalnız kayar
                EffectItem cut = SplitEffect(c, e, shift - e.StartMs);             // sınırı aşıyor: kalan kısım 0'dan başlar
                cut.Id = e.Id;
                clip.Effects[at] = cut;
            }
        }

        /// <summary>
        /// Klibi atMs'te ikiye böler: sol parça eski kimliği korur, sağ parça yeni kimlik alır. Kaynakta kesim noktası = SourceMs(atMs) (en yakın ms).
        /// Keyframe'ler kesimde ikiye ayrılır (iki parça kesim anında aynı değeri gösterir). Klip efektleri: tümüyle soldakiler solda, tümüyle
        /// sağdakiler sağda (başlangıçları kaydırılır), kesimi aşan efekt İKİ parçaya da konur (sağdaki yeni kimlikle, zarfı kalan süreye göre).
        /// Klip bir gruptaysa sağ parça da o gruba girer.
        /// </summary>
        public static void SplitAt(CommandContext c, JObject a, string p)
        {
            Track track;
            ClipItem left = FindClip(c, (string)a["id"], p + ".id", out track);
            if (left == null) return;
            long at = CommandContext.Long(a, "atMs");
            long end = Timeline.ClipEndMs(left);
            if (at <= left.StartMs || at >= end)
            {
                c.Err(ErrorCodes.OutOfRange, "'atMs' klibin içinde olmalı (" + (left.StartMs + 1) + ".." + (end - 1) + "), verilen " + at + ".",
                    "geçerli aralık " + (left.StartMs + 1) + ".." + (end - 1) + " ms (zaman çizgisinde)", p + ".atMs");
                return;
            }
            long local = at - left.StartMs;
            var right = new ClipItem
            {
                Media = left.Media,
                StartMs = at,
                Speed = left.Speed,
                Transform = left.Transform != null ? left.Transform.Clone() : null,
                Volume = left.Volume,
                FadeInMs = 0,
                FadeOutMs = left.FadeOutMs,
                Blend = left.Blend,   // G67-b: klip karışım modu iki parçada da aynı
                Mask = left.Mask != null ? left.Mask.Clone() : null,
                Effects = left.Effects != null ? new List<EffectItem>() : null,
                FreezeAtMs = left.FreezeAtMs,   // G68: donmuş parçanın iki yarısı da aynı kareyi gösterir
                Reverse = left.Reverse
            };
            if (left.IsImage)
            {
                right.DurationMs = end - at;
                left.DurationMs = local;
            }
            else if (left.Reverse)
            {
                // G68: ters klip sondan başa oynar: sol parça kaynağın ÜST kısmını [kesim, out), sağ parça ALT kısmını [in, kesim) alır
                long cut = (long)Math.Round(Timeline.SourceMs(left, at), MidpointRounding.AwayFromZero);
                cut = Math.Max(left.InMs + 1, Math.Min(left.OutMs - 1, cut));
                right.InMs = left.InMs;
                right.OutMs = cut;
                left.InMs = cut;
            }
            else
            {
                long cut = (long)Math.Round(Timeline.SourceMs(left, at), MidpointRounding.AwayFromZero);
                cut = Math.Max(left.InMs + 1, Math.Min(left.OutMs - 1, cut));
                right.InMs = cut;
                right.OutMs = left.OutMs;
                left.OutMs = cut;
            }
            left.FadeOutMs = 0;
            SplitAnimations(left, right, local);
            CopyModulators(left, right);   // G67: modülatörler iki parçada da geçerli (derin kopya)
            if (left.Generator != null) right.Generator = SplitGenerator(left.Generator, local);   // G59

            if (left.Effects != null)
                foreach (EffectItem e in left.Effects.ToList())
                {
                    long eEnd = e.StartMs + e.Envelope.TotalMs;
                    if (eEnd <= local) continue;   // tümüyle solda
                    if (e.StartMs >= local)
                    {
                        left.Effects.Remove(e);
                        e.StartMs -= local;
                        right.Effects.Add(e);
                        continue;
                    }
                    right.Effects.Add(SplitEffect(c, e, local - e.StartMs));
                }

            right.Id = c.Doc.NextId("cl");
            track.Clips.Insert(track.Clips.IndexOf(left) + 1, right);
            ItemGroup g = c.Doc.GroupOf(left.Id);
            if (g != null) g.Items.Insert(g.Items.IndexOf(left.Id) + 1, right.Id);
            c.Created.Add(right.Id);
            if (right.Generator != null) { right.Generator.Id = c.Doc.NextId("fx"); c.Created.Add(right.Generator.Id); }   // G59
            foreach (EffectItem e in right.Effects ?? new List<EffectItem>())
                if (e.Id == null) { e.Id = c.Doc.NextId("fx"); c.Created.Add(e.Id); }
        }

        /// <summary>
        /// G59: bölünen üretici klibinin sağ parçasına üretici öğesinin DERİN kopyası (kimliği sonra verilir): parametre keyframe'leri kesim anında ikiye ayrılır,
        /// modülatörler iki parçada da kalır. Sağ parçanın saati kendi başından işler (üretici zamanı = klip yerel zamanı).
        /// </summary>
        private static EffectItem SplitGenerator(EffectItem left, long local)
        {
            var right = new EffectItem
            {
                Effect = left.Effect,
                Label = left.Label,
                Seed = left.Seed,
                Intensity = left.Intensity,
                Mix = left.Mix,
                Params = (JObject)left.Params.DeepClone(),
                Envelope = left.Envelope != null ? left.Envelope.Clone() : null
            };
            CopyModulators(left, right);
            SplitAnimations(left, right, local);
            return right;
        }

        /// <summary>Kesimi aşan efektin sağ kopyası: zaman 0'dan başlar, zarf kalan süreyi kaplar (tutma birebir; yükseliş/sönüm ortasında kesimde şekil yeniden ölçeklenir).</summary>
        private static EffectItem SplitEffect(CommandContext c, EffectItem e, long elapsed)
        {
            EnvelopeData env = e.Envelope;
            long a = env.AttackMs, h = env.HoldMs, d = env.DecayMs;
            var ne = new EnvelopeData { Curve = env.Curve, AttackCurve = env.AttackCurve, HoldPulse = env.HoldPulse == null ? null : env.HoldPulse.Clone(), HoldEndLevel = env.HoldEndLevel, HoldCurve = env.HoldCurve };
            ne.AttackMs = (int)Math.Max(0, a - elapsed);
            ne.HoldMs = (int)Math.Max(0, h - Math.Max(0, elapsed - a));
            ne.DecayMs = (int)Math.Min(d, a + h + d - elapsed);
            var copy = new EffectItem
            {
                Effect = e.Effect,
                Label = e.Label,
                StartMs = 0,
                Seed = e.Seed,
                Intensity = e.Intensity,
                Mix = e.Mix,
                Params = (JObject)e.Params.DeepClone(),
                Envelope = ne,
                SourcePackId = e.SourcePackId,
                Mask = e.Mask != null ? e.Mask.Clone() : null,
                Blend = e.Blend,           // G67-b: kullanıcı karışımı iki parçada da aynı
                UntilEnd = e.UntilEnd      // G63-b: "sona kadar" bayrağı iki parçada da kalır: her parça kendi klibinin sonuna kadar sürer
            };                             // (sol parçanın tutması komuttan sonra ResolveUntilEnd ile kısalır: yine tam bölme noktasında biter)
            CopyModulators(e, copy);   // G67: modülatörler iki parçada da geçerli (derin kopya)
            SplitAnimations(e, copy, elapsed);   // sol efektin kesimden sonrası klip dışında kalır (görünmez); süresi değişmez
            return copy;
        }

        /// <summary>G67: bölünen öğenin modülatörlerini sağ parçaya derin kopyalar (vuruş/LFO/gürültü zamanı PROJE zamanından okur, bölmek anlamı değiştirmez).</summary>
        private static void CopyModulators(IAnimatable left, IAnimatable right)
        {
            foreach (ModulatorSpec m in left.Modulators) right.Modulators.Add(m.Clone());
        }

        private static void SplitAnimations(IAnimatable left, IAnimatable right, long local)
        {
            foreach (var kv in left.Animations.ToList())
            {
                List<Keyframe> l, r;
                Animatable.Split(kv.Value, local, out l, out r);
                left.Animations[kv.Key] = l;
                right.Animations[kv.Key] = r;
                double v = r[0].V;
                AnimPaths.SetBase(right, kv.Key, v);
                AnimPaths.SetBase(left, kv.Key, l[0].V);
            }
        }

        public static void SetClip(CommandContext c, JObject a, string p)
        {
            Track track;
            ClipItem clip = FindClip(c, (string)a["id"], p + ".id", out track);
            if (clip == null) return;
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, "'setClip' için en az bir değiştirilecek alan gerekir.", "şunlardan en az birini verin: speed, volume, fadeInMs, fadeOutMs, blend", p);
                return;
            }
            if (a["blend"] != null)
            {
                if (clip.Transform == null) { c.Err(ErrorCodes.InvalidValue, "Ses klibinin ('" + clip.Id + "') karışım modu yok.", "karışım modu video/görüntü klibinde, yazıda ve efekt öğesinde olur", p + ".blend"); return; }
                clip.Blend = (string)a["blend"];   // G57-B: ad şemadan (enum) doğrulandı
            }
            if (a["speed"] != null)
            {
                if (clip.IsImage) { c.Err(ErrorCodes.InvalidValue, "Görüntü klibinin hızı yok.", "süreyi trimClip durationMs ile değiştirin", p + ".speed"); return; }
                if (!NotAnimated(c, clip, "speed", p + ".speed")) return;
                double old = clip.Speed;
                clip.Speed = CommandContext.Double(a, "speed");
                if (!CheckFree(c, track, clip.StartMs, Timeline.ClipLengthMs(clip), clip.Id, p + ".speed")) { clip.Speed = old; return; }
            }
            if (a["volume"] != null)
            {
                if (!NotAnimated(c, clip, "volume", p + ".volume")) return;
                clip.Volume = CommandContext.Double(a, "volume");
            }
            long len = Timeline.ClipLengthMs(clip);
            foreach (string f in new[] { "fadeInMs", "fadeOutMs" })
            {
                if (a[f] == null) continue;
                long v = CommandContext.Long(a, f);
                if (v > len) { c.Err(ErrorCodes.OutOfRange, "'" + f + "' klip süresinden (" + len + " ms) uzun olamaz, verilen " + v + ".", "geçerli aralık 0.." + len, p + "." + f); return; }
                if (f == "fadeInMs") clip.FadeInMs = v; else clip.FadeOutMs = v;
            }
        }

        public static void SetTransform(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            IAnimatable owner;
            TransformData t;
            ClipItem clip = c.Doc.FindClip(id);
            if (clip != null)
            {
                if (clip.Transform == null) { c.Err(ErrorCodes.InvalidValue, "Ses klibinin ('" + id + "') görüntü dönüşümü yok.", "dönüşüm video/görüntü klibinde ve yazıda olur", p + ".id"); return; }
                owner = clip;
                t = clip.Transform;
            }
            else
            {
                TextItem text = c.Doc.FindText(id);
                if (text == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli klip ya da yazı bulunamadı.", Suggest.Hint(id, VisualIds(c.Doc), "dönüşümü olan öğeler"), p + ".id");
                    return;
                }
                owner = text;
                t = text.Transform;
                foreach (string f in new[] { "flipH", "flipV", "crop" })
                    if (a[f] != null) { c.Err(ErrorCodes.InvalidValue, "Yazıda '" + f + "' yok.", "yazıda x, y, scale, rotationDeg, opacity değişir", p + "." + f); return; }
            }
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, "'setTransform' için en az bir alan gerekir.", "şunlardan en az birini verin: x, y, scale, rotationDeg, opacity" + (clip != null ? ", flipH, flipV, crop" : ""), p);
                return;
            }
            foreach (string f in new[] { "x", "y", "scale", "rotationDeg", "opacity" })
            {
                if (a[f] == null) continue;
                if (!NotAnimated(c, owner, "transform." + f, p + "." + f)) return;
                AnimPaths.SetBase(owner, "transform." + f, CommandContext.Double(a, f));
            }
            if (a["flipH"] != null) t.FlipH = (bool)a["flipH"];
            if (a["flipV"] != null) t.FlipV = (bool)a["flipV"];
            var crop = a["crop"] as JObject;
            if (crop != null)
            {
                foreach (string f in new[] { "l", "t", "r", "b" })
                {
                    if (crop[f] == null) continue;
                    if (!NotAnimated(c, owner, "transform.crop." + f, p + ".crop." + f)) return;
                    AnimPaths.SetBase(owner, "transform.crop." + f, CommandContext.Double(crop, f));
                }
                if (t.Crop.L + t.Crop.R >= 1 || t.Crop.T + t.Crop.B >= 1)
                    c.Err(ErrorCodes.OutOfRange, "Kırpma görüntünün tamamını kesiyor: l+r = " + Suggest.Num(t.Crop.L + t.Crop.R) + ", t+b = " + Suggest.Num(t.Crop.T + t.Crop.B) + ".",
                        "l+r ve t+b 1'den küçük olmalı", p + ".crop");
            }
        }

        // ---------------------------------------------------------------- İzler

        public static void AddTrack(CommandContext c, JObject a, string p)
        {
            var track = new Track { Kind = (string)a["kind"] };
            track.Id = c.Doc.NextTrackId(track.Kind);
            InsertTrack(c.Doc, track);
            c.Created.Add(track.Id);
        }

        /// <summary>
        /// G42: izin ses ayarı. volume 0–2 çarpan (1 = olduğu gibi), muted = iz susar, solo = solo olmayan izler susar.
        /// Yalnız video ve ses izlerinde; verilmeyen alan değişmez.
        /// </summary>
        public static void SetTrack(CommandContext c, JObject a, string p)
        {
            Track track = FindTrack(c, (string)a["id"], p + ".id");
            if (track == null) return;
            bool wantsAudio = a["volume"] != null || a["muted"] != null || a["solo"] != null;
            if (a["locked"] != null) track.Locked = (bool)a["locked"];   // G43-c: kilit her iz türünde
            if (a["hidden"] != null)
            {
                if (track.Kind == ProjectDocument.AudioKind)
                {
                    c.Err(ErrorCodes.InvalidValue, "'" + track.Id + "' bir ses izi: gizlenemez (ses görüntüye girmez).", "sesi kapatmak için \"muted\": true verin", p + ".hidden");
                    return;
                }
                track.Hidden = (bool)a["hidden"];
            }
            if ((a["locked"] != null || a["hidden"] != null) && !wantsAudio) return;
            if (!track.HasAudioSettings)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + track.Id + "' bir " + track.Kind + " izi: ses ayarı (volume/muted/solo) yok.",
                    "ses ayarı yalnız video ve ses izlerinde geçerlidir: " + string.Join(", ", c.Doc.Tracks.Where(t => t.HasAudioSettings).Select(t => t.Id)), p + ".id");
                return;
            }
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, "'setTrack' için en az bir alan gerekir.", "şunlardan en az birini verin: volume (0–2), muted, solo, locked, hidden (true/false)", p);
                return;
            }
            if (a["volume"] != null)
            {
                double v = CommandContext.Double(a, "volume");
                if (double.IsNaN(v) || v < 0.0 || v > 2.0)
                {
                    c.Err(ErrorCodes.OutOfRange, "'volume' 0..2 aralığında olmalı, verilen " + Suggest.Num(v) + ".",
                        "geçerli aralık 0..2 (1 = olduğu gibi, 0,5 = −6 dB, 2 = +6 dB)", p + ".volume");
                    return;
                }
                track.Volume = v;
            }
            if (a["muted"] != null) track.Muted = (bool)a["muted"];
            if (a["solo"] != null) track.Solo = (bool)a["solo"];
        }

        /// <summary>
        /// G43: BOŞ izi siler (doluysa anlaşılır hata: önce öğeleri silin). Belgedeki SON efekt izi silinmez
        /// (addEffect gibi komutların varsayılan hedefi o izdir).
        /// </summary>
        public static void RemoveTrack(CommandContext c, JObject a, string p)
        {
            Track track = FindTrack(c, (string)a["id"], p + ".id");
            if (track == null) return;
            var ids = track.Items.Select(i => i.Id).Concat(track.Clips.Select(i => i.Id)).Concat(track.Texts.Select(i => i.Id)).ToList();
            if (ids.Count > 0)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + track.Id + "' izi boş değil (" + ids.Count + " öğe): yalnız boş iz silinir.",
                    "önce öğelerini silin: " + string.Join(", ", ids.Take(5).Select(i => "removeItem {\"id\":\"" + i + "\"}")) + (ids.Count > 5 ? " …" : ""), p + ".id");
                return;
            }
            if (track.Kind == ProjectDocument.EffectsKind && c.Doc.Tracks.Count(t => t.Kind == ProjectDocument.EffectsKind) == 1)
            {
                c.Err(ErrorCodes.InvalidValue, "'" + track.Id + "' belgedeki son efekt izi: silinemez.",
                    "efekt komutları (addEffect…) bu izi kullanır; başka bir efekt izi eklerseniz bu silinebilir (addTrack {\"kind\":\"effects\"})", p + ".id");
                return;
            }
            c.Doc.Tracks.Remove(track);
        }

        public static void MoveTrack(CommandContext c, JObject a, string p)
        {
            Track track = FindTrack(c, (string)a["id"], p + ".id");
            if (track == null) return;
            int to = (int)CommandContext.Long(a, "index");
            if (to >= c.Doc.Tracks.Count)
            {
                c.Err(ErrorCodes.OutOfRange, "'index' 0.." + (c.Doc.Tracks.Count - 1) + " aralığında olmalı, verilen " + to + ".",
                    "geçerli aralık 0.." + (c.Doc.Tracks.Count - 1) + " (0 = en alttaki iz; belgede " + c.Doc.Tracks.Count + " iz var)", p + ".index");
                return;
            }
            c.Doc.Tracks.Remove(track);
            c.Doc.Tracks.Insert(to, track);
        }

        /// <summary>Yeni iz yeri: video izi son video izinin hemen üstüne (effects izleri yeni videoyu da etkilesin); diğerleri en üste.</summary>
        internal static void InsertTrack(ProjectDocument doc, Track track)
        {
            if (track.Kind == ProjectDocument.VideoKind)
            {
                int last = doc.Tracks.FindLastIndex(t => t.Kind == ProjectDocument.VideoKind);
                doc.Tracks.Insert(last + 1, track);
            }
            else doc.Tracks.Add(track);
        }

        // ---------------------------------------------------------------- Yazı

        public static void AddText(CommandContext c, JObject a, string p)
        {
            Track track = null;
            if (a["track"] != null)
            {
                track = FindTrack(c, (string)a["track"], p + ".track");
                if (track == null) return;
                if (track.Kind != ProjectDocument.TextKind)
                {
                    c.Err(ErrorCodes.InvalidValue, "Yazı yalnız \"text\" türünde bir ize konur; '" + track.Id + "' " + track.Kind + " izi.", Suggest.Hint("", TrackIds(c.Doc, ProjectDocument.TextKind), "yazı izleri") + " (ya da 'track' vermeyin: yeni yazı izi açılır)", p + ".track");
                    return;
                }
            }
            var text = new TextItem { Text = (string)a["text"], StartMs = CommandContext.Long(a, "startMs"), DurationMs = CommandContext.Long(a, "durationMs") };
            var tr = a["transform"] as JObject;
            if (tr != null)
                foreach (string f in new[] { "x", "y", "scale", "rotationDeg", "opacity" })
                    if (tr[f] != null) AnimPaths.SetBase(text, "transform." + f, CommandContext.Double(tr, f));
            if (a["style"] != null)
            {
                if (!TextCommands.CheckStyle(c, (JObject)a["style"], p + ".style")) return;   // G44: stil artık doğrulanır
                text.Style = (JObject)a["style"].DeepClone();
            }
            var wordsArg = a["words"] as JArray;
            if (wordsArg != null)
            {
                // G43-c2: kelime kelime altyazı (kopyalama/yapıştırma tam kopya olsun): zamanlar yazının başına göre, kurallar splitWords/setWord ile aynı
                var words = new List<TextWord>();
                int before = c.Errors.Count;
                foreach (JToken wt in wordsArg)
                {
                    var wo = wt as JObject;
                    if (wo == null || wo["text"] == null || wo["startMs"] == null || wo["durationMs"] == null)
                    {
                        c.Err(ErrorCodes.MissingArg, "'words' öğeleri {\"text\":\"...\",\"startMs\":0,\"durationMs\":300} biçiminde olmalı.", "örn. [{\"text\":\"Merhaba\",\"startMs\":0,\"durationMs\":400}]", p + ".words");
                        return;
                    }
                    words.Add(new TextWord { Text = (string)wo["text"], StartMs = CommandContext.Long(wo, "startMs"), DurationMs = CommandContext.Long(wo, "durationMs") });
                }
                TextWordRules.Check(words, text.DurationMs, p + ".words", c.Errors);
                if (c.Errors.Count > before) return;
                text.Words = words;
            }
            if (track != null && !CheckFree(c, track, text.StartMs, text.DurationMs, null, p + ".startMs")) return;
            if (track == null)
            {
                track = new Track { Kind = ProjectDocument.TextKind, Id = c.Doc.NextTrackId(ProjectDocument.TextKind) };
                InsertTrack(c.Doc, track);
                c.Warnings.Add("Yeni iz oluşturuldu: '" + track.Id + "' (text).");
            }
            text.Id = c.Doc.NextId("tx");
            track.Texts.Add(text);
            c.Created.Add(text.Id);
        }

        public static void SetText(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            Track track;
            TextItem text = c.Doc.FindText(id, out track);
            if (text == null) { c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli yazı bulunamadı.", Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id), "mevcut yazılar"), p + ".id"); return; }
            if (!a.Properties().Any(x => x.Name != "id"))
            {
                c.Err(ErrorCodes.MissingArg, "'setText' için en az bir alan gerekir.", "şunlardan en az birini verin: text, startMs, durationMs, style, blend", p);
                return;
            }
            long start = a["startMs"] != null ? CommandContext.Long(a, "startMs") : text.StartMs;
            long dur = a["durationMs"] != null ? CommandContext.Long(a, "durationMs") : text.DurationMs;
            if (!CheckFree(c, track, start, dur, id, p + (a["startMs"] != null ? ".startMs" : ".durationMs"))) return;
            if (a["style"] != null && !TextCommands.CheckStyle(c, (JObject)a["style"], p + ".style")) return;   // G44: stil artık doğrulanır
            text.StartMs = start;
            text.DurationMs = dur;
            if (a["text"] != null)
            {
                // G44: metin değişince kelime listesi (eski metne göre zamanlanmıştı) geçersiz olur: silinir, yeniden splitWords gerekir
                if (text.Words != null && text.Words.Count > 0 && (string)a["text"] != text.Text)
                {
                    text.Words = null;
                    c.Warnings.Add("'" + text.Id + "' metni değiştiği için kelime listesi silindi; yeniden bölmek için splitWords.");
                }
                text.Text = (string)a["text"];
            }
            if (a["style"] != null) text.Style = (JObject)a["style"].DeepClone();
            if (a["blend"] != null) text.Blend = (string)a["blend"];   // G57-B
            if (text.Words != null && text.Words.Count > 0)
            {
                // süre kısaldıysa kelimeler öğeden taşabilir: belge açılmayacağı için burada anlaşılır hata ver
                int before = c.Errors.Count;
                TextWordRules.Check(text.Words, text.DurationMs, "words", c.Errors);
                if (c.Errors.Count > before) return;
            }
        }

        // ---------------------------------------------------------------- Gruplar

        public static void GroupItems(CommandContext c, JObject a, string p)
        {
            var ids = ((JArray)a["ids"]).Select(t => (string)t).ToList();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < ids.Count; i++)
            {
                string ip = p + ".ids[" + i + "]";
                if (!seen.Add(ids[i])) { c.Err(ErrorCodes.InvalidValue, "'" + ids[i] + "' listede iki kez var.", "her kimliği bir kez verin", ip); return; }
                if (c.Doc.FindItem(ids[i]) == null && c.Doc.FindClip(ids[i]) == null && c.Doc.FindText(ids[i]) == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + ids[i] + "' kimlikli öğe bulunamadı.", Suggest.Hint(ids[i], GroupableIds(c.Doc), "gruplanabilir öğeler"), ip);
                    return;
                }
                ItemGroup g = c.Doc.GroupOf(ids[i]);
                if (g != null) { c.Err(ErrorCodes.InvalidValue, "'" + ids[i] + "' zaten '" + g.Id + "' grubunda.", "önce ungroup {\"id\":\"" + g.Id + "\"} verin (bir öğe en fazla bir grupta)", ip); return; }
            }
            var group = new ItemGroup { Id = c.Doc.NextId("gr"), Label = a["label"] != null && ((string)a["label"]).Length > 0 ? (string)a["label"] : null, Items = ids };
            c.Doc.Groups.Add(group);
            c.Created.Add(group.Id);
        }

        public static void Ungroup(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            ItemGroup g = c.Doc.FindGroup(id);
            if (g == null) { c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli grup bulunamadı.", Suggest.Hint(id, c.Doc.Groups.Select(x => x.Id), "mevcut gruplar"), p + ".id"); return; }
            c.Doc.Groups.Remove(g);
        }

        // ---------------------------------------------------------------- Tuval, kamera, maske

        public static void SetCanvas(CommandContext c, JObject a, string p)
        {
            int w = c.Doc.Canvas.Width, h = c.Doc.Canvas.Height;
            if (a["aspect"] != null)
            {
                if (a["width"] != null || a["height"] != null) { c.Err(ErrorCodes.InvalidValue, "'aspect' ile 'width'/'height' birlikte verilmez.", "ya \"aspect\":\"9:16\" ya da width+height", p + ".aspect"); return; }
                int[] size = Aspects[(string)a["aspect"]];
                w = size[0];
                h = size[1];
            }
            else if (a["width"] != null || a["height"] != null)
            {
                if (a["width"] == null || a["height"] == null) { c.Err(ErrorCodes.MissingArg, "'width' ve 'height' birlikte verilmeli.", "ya da hazır oran: \"aspect\": " + string.Join(" | ", Aspects.Keys.Select(k => "\"" + k + "\"")), p + (a["width"] == null ? ".width" : ".height")); return; }
                w = (int)CommandContext.Long(a, "width");
                h = (int)CommandContext.Long(a, "height");
                foreach (var side in new[] { new { Name = "width", V = w }, new { Name = "height", V = h } })
                    if (side.V % 2 != 0)
                    {
                        c.Err(ErrorCodes.InvalidValue, "'" + side.Name + "' çift sayı olmalı (video kodlayıcı tek boyutu kabul etmez), verilen " + side.V + ".", "bunu mu demek istediniz: " + (side.V + 1) + "?", p + "." + side.Name);
                        return;
                    }
            }
            else if (a["background"] == null)
            {
                c.Err(ErrorCodes.MissingArg, "'setCanvas' için 'aspect', 'width'+'height' ya da 'background' gerekir.", "örn. {\"aspect\":\"9:16\"} ya da {\"width\":1080,\"height\":1920}", p);
                return;
            }
            if (a["background"] != null)
            {
                string bg = (string)a["background"];
                if (!ColorRegex.IsMatch(bg)) { c.Err(ErrorCodes.InvalidColor, "'" + bg + "' geçerli bir renk değil.", "renk \"#RRGGBB\" biçiminde olmalı, ör. \"#000000\"", p + ".background"); return; }
                c.Doc.Canvas.Background = bg.ToUpperInvariant();
            }
            c.Doc.Canvas.Width = w;
            c.Doc.Canvas.Height = h;
        }

        public static void SetCamera(CommandContext c, JObject a, string p)
        {
            CameraData cam = c.Doc.Camera;
            if (!a.Properties().Any())
            {
                c.Err(ErrorCodes.MissingArg, "'setCamera' için en az bir alan gerekir.", "şunlardan en az birini verin: x, y, zoom, rotationDeg, shake", p);
                return;
            }
            foreach (string f in new[] { "x", "y", "zoom", "rotationDeg" })
            {
                if (a[f] == null) continue;
                if (!NotAnimated(c, cam, f, p + "." + f)) return;
                AnimPaths.SetBase(cam, f, CommandContext.Double(a, f));
            }
            var shake = a["shake"] as JObject;
            if (shake != null)
            {
                foreach (string f in new[] { "amp", "freq" })
                {
                    if (shake[f] == null) continue;
                    if (!NotAnimated(c, cam, "shake." + f, p + ".shake." + f)) return;
                    AnimPaths.SetBase(cam, "shake." + f, CommandContext.Double(shake, f));
                }
                if (shake["seed"] != null) cam.Shake.Seed = (int)CommandContext.Long(shake, "seed");
            }
        }

        public static void SetMask(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            EffectItem effect = c.Doc.FindItem(id);
            ClipItem clip = effect == null ? c.Doc.FindClip(id) : null;
            if (effect == null && clip == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli efekt ya da klip bulunamadı.", Suggest.Hint(id, MaskableIds(c.Doc), "maske alabilen öğeler"), p + ".id");
                return;
            }
            if (clip != null && clip.Transform == null) { c.Err(ErrorCodes.InvalidValue, "Ses klibine ('" + id + "') maske konmaz.", "maske efekt öğesinde ya da video/görüntü klibinde olur", p + ".id"); return; }
            IAnimatable owner = (IAnimatable)effect ?? clip;
            JToken mt = a["mask"];
            MaskData mask = null;
            if (mt.Type != JTokenType.Null)
            {
                mask = ParseMask(c, mt, p + ".mask");
                if (mask == null) return;
            }
            // Maske değişince eski maske keyframe'leri anlamını yitirir: silinir
            foreach (string key in owner.Animations.Keys.Where(k => k.StartsWith("mask.", StringComparison.Ordinal)).ToList()) owner.Animations.Remove(key);
            if (effect != null) effect.Mask = mask; else clip.Mask = mask;
        }

        private static MaskData ParseMask(CommandContext c, JToken token, string p)
        {
            var o = token as JObject;
            const string example = "{\"shape\":\"ellipse\",\"x\":0.5,\"y\":0.5,\"w\":0.6,\"h\":0.6,\"feather\":0.1,\"invert\":false}";
            if (o == null) { c.Err(ErrorCodes.BadType, "'mask' nesne ya da null olmalı.", "örn. " + example + " (null = maskeyi kaldır)", p); return null; }
            var known = new[] { "shape", "x", "y", "w", "h", "feather", "invert" };
            foreach (JProperty prop in o.Properties())
                if (Array.IndexOf(known, prop.Name) < 0) { c.Err(ErrorCodes.UnknownArg, "Maskede bilinmeyen alan: '" + prop.Name + "'.", Suggest.Hint(prop.Name, known, "geçerli alanlar"), p + "." + prop.Name); return null; }
            JToken shape = o["shape"];
            if (shape == null || shape.Type != JTokenType.String) { c.Err(ErrorCodes.MissingArg, "Maskede 'shape' gerekir.", "geçerli şekiller: " + string.Join(", ", MaskData.Shapes), p + ".shape"); return null; }
            if (Array.IndexOf(MaskData.Shapes, (string)shape) < 0)
            {
                c.Err(ErrorCodes.InvalidValue, "Bilinmeyen maske şekli: '" + (string)shape + "'.", Suggest.Hint((string)shape, MaskData.Shapes, "geçerli şekiller") + " (\"path\" ve \"fourier\" henüz yok)", p + ".shape");
                return null;
            }
            var m = new MaskData { Shape = (string)shape };
            foreach (string f in new[] { "x", "y", "w", "h", "feather" })
            {
                JToken v = o[f];
                if (v == null) continue;
                double min, max;
                AnimPaths.TryRange("mask." + f, out min, out max);
                if (v.Type != JTokenType.Integer && v.Type != JTokenType.Float) { c.Err(ErrorCodes.BadType, "'mask." + f + "' sayı olmalı.", "geçerli aralık " + Suggest.Num(min) + ".." + Suggest.Num(max), p + "." + f); return null; }
                double d = Suggest.ToDouble(v);
                if (d < min || d > max) { c.Err(ErrorCodes.OutOfRange, "'mask." + f + "' " + Suggest.Num(min) + ".." + Suggest.Num(max) + " aralığında olmalı, verilen " + Suggest.Num(d) + ".", "geçerli aralık " + Suggest.Num(min) + ".." + Suggest.Num(max), p + "." + f); return null; }
                switch (f)
                {
                    case "x": m.X = d; break;
                    case "y": m.Y = d; break;
                    case "w": m.W = d; break;
                    case "h": m.H = d; break;
                    default: m.Feather = d; break;
                }
            }
            JToken inv = o["invert"];
            if (inv != null)
            {
                if (inv.Type != JTokenType.Boolean) { c.Err(ErrorCodes.BadType, "'mask.invert' true/false olmalı.", null, p + ".invert"); return null; }
                m.Invert = (bool)inv;
            }
            return m;
        }

        // ---------------------------------------------------------------- Keyframe

        public static void SetKeyframe(CommandContext c, JObject a, string p)
        {
            IAnimatable owner;
            string path;
            if (!ResolveTarget(c, a, p, out owner, out path)) return;
            double v = CommandContext.Double(a, "v");
            if (!CheckValue(c, owner, path, v, p + ".v")) return;
            if (a["ease"] != null)
            {
                string easeErr;
                if (!Easing.IsValid((string)a["ease"], out easeErr))
                {
                    c.Err(ErrorCodes.InvalidValue, "Bilinmeyen eğri: '" + (string)a["ease"] + "'.",
                        Suggest.Hint((string)a["ease"], Easing.Names, "geçerli eğriler") + " (özel: cubic-bezier(x1, y1, x2, y2); ayrıntı: listCurves)", p + ".ease");
                    return;
                }
            }
            List<Keyframe> keys;
            if (!owner.Animations.TryGetValue(path, out keys)) { keys = new List<Keyframe>(); owner.Animations[path] = keys; }
            var before = keys.Select(k => k.Clone()).ToList();
            double oldBase;
            AnimPaths.TryGetBase(owner, path, out oldBase);
            Animatable.Upsert(keys, new Keyframe { TMs = CommandContext.Long(a, "tMs"), V = v, Ease = a["ease"] != null ? (string)a["ease"] : Animatable.DefaultEase });
            AnimPaths.SetBase(owner, path, keys[0].V);   // taban değer = ilk anahtar
            if (path == "speed" && !CheckSpeedChange(c, (ClipItem)owner, p + ".v"))
            {
                // Hız değişince klip uzar/kısalır: başka klibe binerse geri al
                if (before.Count == 0) owner.Animations.Remove(path); else owner.Animations[path] = before;
                AnimPaths.SetBase(owner, path, oldBase);
            }
        }

        public static void RemoveKeyframe(CommandContext c, JObject a, string p)
        {
            IAnimatable owner;
            string path;
            if (!ResolveTarget(c, a, p, out owner, out path)) return;
            long t = CommandContext.Long(a, "tMs");
            List<Keyframe> keys;
            if (!owner.Animations.TryGetValue(path, out keys) || keys.Count == 0)
            {
                c.Err(ErrorCodes.NotFound, "'" + (string)a["id"] + "' öğesinin '" + path + "' alanında keyframe yok.",
                    Suggest.Hint(path, AnimPaths.AnimatedPaths(owner), "keyframe'li alanlar"), p + ".path");
                return;
            }
            int i = keys.FindIndex(k => k.TMs == t);
            if (i < 0) { c.Err(ErrorCodes.NotFound, "'" + path + "' alanında tMs " + t + " anahtarı yok.", "mevcut anahtarlar (tMs): " + Animatable.KeysText(keys), p + ".tMs"); return; }
            var before = keys.Select(k => k.Clone()).ToList();
            keys.RemoveAt(i);
            // Son anahtar silinince alan düz sayıya döner (o anahtarın değeriyle)
            if (keys.Count == 0) owner.Animations.Remove(path);
            else AnimPaths.SetBase(owner, path, keys[0].V);
            if (path == "speed" && !CheckSpeedChange(c, (ClipItem)owner, p + ".tMs")) { owner.Animations[path] = before; AnimPaths.SetBase(owner, path, before[0].V); }
        }

        public static void ClearKeyframes(CommandContext c, JObject a, string p)
        {
            IAnimatable owner;
            string path;
            if (!ResolveTarget(c, a, p, out owner, out path)) return;
            List<Keyframe> keys;
            if (!owner.Animations.TryGetValue(path, out keys))
            {
                c.Err(ErrorCodes.NotFound, "'" + (string)a["id"] + "' öğesinin '" + path + "' alanında keyframe yok.", Suggest.Hint(path, AnimPaths.AnimatedPaths(owner), "keyframe'li alanlar"), p + ".path");
                return;
            }
            owner.Animations.Remove(path);   // taban değer (ilk anahtarın değeri) kalır
            if (path == "speed" && !CheckSpeedChange(c, (ClipItem)owner, p + ".path")) owner.Animations[path] = keys;
        }

        /// <summary>
        /// G43: anahtarı zamanda taşır (değer ve eğri korunur). 'path' verilmezse o anda (fromMs) anahtarı olan BÜTÜN yollar birlikte taşınır
        /// (zaman çizgisindeki elmas = aynı ms'deki tüm yollar). Hedef ms'de aynı yolda başka anahtar varsa hata (sessizce üstüne yazmaz).
        /// </summary>
        public static void MoveKeyframe(CommandContext c, JObject a, string p)
        {
            string id = (string)a["id"];
            IAnimatable owner = c.Doc.FindAnimatable(id);
            if (owner == null)
            {
                var ids = c.Doc.AllEffectItems().Select(i => i.Id).Concat(c.Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id))
                    .Concat(c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id)).Concat(new[] { CameraData.Id });
                c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli öğe bulunamadı.", Suggest.Hint(id, ids, "keyframe alabilen öğeler"), p + ".id");
                return;
            }
            long from = CommandContext.Long(a, "fromMs");
            long to = CommandContext.Long(a, "toMs");
            if (from == to) { c.Err(ErrorCodes.InvalidValue, "'fromMs' ile 'toMs' aynı (" + from + "): taşınacak bir şey yok.", "farklı bir 'toMs' verin", p + ".toMs"); return; }

            List<string> paths;
            if (a["path"] != null)
            {
                string path = (string)a["path"];
                if (owner is CameraData && path.StartsWith("camera.", StringComparison.Ordinal)) path = path.Substring(7);
                paths = new List<string> { path };
            }
            else paths = AnimPaths.AnimatedPaths(owner).Where(x => owner.Animations[x].Any(k => k.TMs == from)).ToList();

            if (paths.Count == 0 || paths.Any(x => !owner.Animations.ContainsKey(x) || owner.Animations[x].All(k => k.TMs != from)))
            {
                var times = owner.Animations.Values.SelectMany(l => l).Select(k => k.TMs).Distinct().OrderBy(x => x).ToList();
                c.Err(ErrorCodes.NotFound, "'" + id + "' öğesinde " + from + " ms'de" + (a["path"] != null ? " '" + (string)a["path"] + "' yolunda" : "") + " anahtar yok.",
                    times.Count == 0 ? "öğede hiç keyframe yok (önce setKeyframe)" : "anahtarı olan anlar (ms): " + string.Join(", ", times), p + ".fromMs");
                return;
            }
            if (to < 0) { c.Err(ErrorCodes.OutOfRange, "'toMs' 0 ya da büyük olmalı (öğenin başına göre), verilen " + to + ".", "geçerli aralık 0..", p + ".toMs"); return; }
            foreach (string path in paths)
                if (owner.Animations[path].Any(k => k.TMs == to))
                {
                    c.Err(ErrorCodes.InvalidValue, "'" + path + "' yolunda " + to + " ms'de zaten bir anahtar var.",
                        "başka bir an seçin ya da önce o anahtarı silin: removeKeyframe {\"id\":\"" + id + "\",\"path\":\"" + path + "\",\"tMs\":" + to + "}", p + ".toMs");
                    return;
                }

            var before = paths.ToDictionary(x => x, x => owner.Animations[x].Select(k => k.Clone()).ToList());
            foreach (string path in paths)
            {
                List<Keyframe> keys = owner.Animations[path];
                keys.First(k => k.TMs == from).TMs = to;
                keys.Sort((x, y) => x.TMs.CompareTo(y.TMs));
                AnimPaths.SetBase(owner, path, keys[0].V);   // taban değer = ilk anahtar (ilk anahtar değişmiş olabilir)
            }
            if (paths.Contains("speed") && !CheckSpeedChange(c, (ClipItem)owner, p + ".toMs"))
                foreach (string path in paths) { owner.Animations[path] = before[path]; AnimPaths.SetBase(owner, path, before[path][0].V); }
        }

        private static bool ResolveTarget(CommandContext c, JObject a, string p, out IAnimatable owner, out string path)
        {
            string id = (string)a["id"];
            path = (string)a["path"];
            owner = c.Doc.FindAnimatable(id);
            if (owner == null)
            {
                var ids = c.Doc.AllEffectItems().Select(i => i.Id).Concat(c.Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id))
                    .Concat(c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id)).Concat(new[] { CameraData.Id });
                c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli öğe bulunamadı.", Suggest.Hint(id, ids, "keyframe alabilen öğeler"), p + ".id");
                return false;
            }
            if (owner is CameraData && path.StartsWith("camera.", StringComparison.Ordinal)) path = path.Substring(7);
            List<string> valid = AnimPaths.For(owner);
            if (!valid.Contains(path))
            {
                string hint = Suggest.Hint(path, valid, "geçerli yollar");
                if (!hint.StartsWith("geçerli", StringComparison.Ordinal)) hint += " (geçerli yollar: " + string.Join(", ", valid) + ")";
                c.Err(ErrorCodes.UnknownPath, "'" + id + "' öğesinde '" + path + "' keyframe'lenebilir bir alan değil.", hint, p + ".path");
                return false;
            }
            return true;
        }

        private static bool CheckValue(CommandContext c, IAnimatable owner, string path, double v, string p)
        {
            double min, max;
            if (!AnimPaths.TryRange(path, out min, out max))
            {
                var e = owner as EffectItem;
                MyProject.Effects.EffectDescriptor d = e != null ? c.Effects.Resolve(e.Effect) : null;
                MyProject.Effects.EffectParam prm = d != null ? d.Params.FirstOrDefault(x => "params." + x.Name == path) : null;
                if (prm == null) return true;   // efekt çözülemiyor: aralık bilinmez, taban değer gibi kabul
                min = prm.Min;
                max = prm.Max;
            }
            if (v >= min && v <= max) return true;
            c.Err(ErrorCodes.OutOfRange, "'" + path + "' " + Suggest.Num(min) + ".." + Suggest.Num(max) + " aralığında olmalı, verilen " + Suggest.Num(v) + ".", "geçerli aralık " + Suggest.Num(min) + ".." + Suggest.Num(max), p);
            return false;
        }

        private static bool CheckSpeedChange(CommandContext c, ClipItem clip, string p)
        {
            Track track;
            c.Doc.FindClip(clip.Id, out track);
            return CheckFree(c, track, clip.StartMs, Timeline.ClipLengthMs(clip), clip.Id, p);
        }

        /// <summary>Keyframe'li alan doğrudan değiştirilemez (taban değer = ilk anahtar kuralı bozulmasın).</summary>
        internal static bool NotAnimated(CommandContext c, IAnimatable owner, string path, string p)
        {
            if (!AnimPaths.IsAnimated(owner, path)) return true;
            c.Err(ErrorCodes.InvalidValue, "'" + path + "' keyframe'li: değeri zamana göre anahtarlardan gelir, doğrudan değiştirilemez.",
                "setKeyframe ile bir anahtarı değiştirin ya da clearKeyframes {\"path\":\"" + path + "\"} ile anahtarları silin", p);
            return false;
        }

        // ---------------------------------------------------------------- Ortak parçalar

        internal static string KindFromExtension(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (VideoExt.Contains(ext)) return MediaRef.VideoKind;
            if (AudioExt.Contains(ext)) return MediaRef.AudioKind;
            if (ImageExt.Contains(ext)) return MediaRef.ImageKind;
            return null;
        }

        private static MediaRef FindMedia(CommandContext c, string id, string p)
        {
            MediaRef m = c.Doc.FindMedia(id);
            if (m == null) c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli medya havuzda yok.", Suggest.Hint(id, c.Doc.MediaPool.Select(x => x.Id), "havuzdaki medyalar") + " (önce addMedia)", p);
            return m;
        }

        private static Track FindTrack(CommandContext c, string id, string p)
        {
            Track t = c.Doc.FindTrack(id);
            if (t == null) c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli iz bulunamadı.", Suggest.Hint(id, c.Doc.Tracks.Select(x => x.Id), "mevcut izler"), p);
            return t;
        }

        private static ClipItem FindClip(CommandContext c, string id, string p, out Track track)
        {
            ClipItem clip = c.Doc.FindClip(id, out track);
            if (clip == null) ClipNotFound(c, id, p);
            return clip;
        }

        private static void ClipNotFound(CommandContext c, string id, string p)
        {
            c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli klip bulunamadı.", Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id), "mevcut klipler"), p);
        }

        private static bool CheckTrackAccepts(CommandContext c, Track track, MediaRef media, string p)
        {
            bool ok = (track.Kind == ProjectDocument.VideoKind && media.Kind != MediaRef.AudioKind)
                   || (track.Kind == ProjectDocument.AudioKind && media.Kind != MediaRef.ImageKind);
            if (ok) return true;
            string want = media.Kind == MediaRef.AudioKind ? ProjectDocument.AudioKind : ProjectDocument.VideoKind;
            c.Err(ErrorCodes.InvalidValue, "'" + media.Kind + "' medyası '" + track.Kind + "' izine konamaz.",
                Suggest.Hint("", TrackIds(c.Doc, want), want + " izleri") + " (ya da 'track' vermeyin: uygun yeni iz açılır)", p);
            return false;
        }

        private static bool CheckSourceRange(CommandContext c, MediaRef media, long inMs, long outMs, string p)
        {
            if (inMs < outMs && outMs <= media.DurationMs) return true;
            string field = outMs > media.DurationMs ? ".outMs" : ".inMs";
            c.Err(ErrorCodes.OutOfRange, "Kaynak aralığı geçersiz: inMs " + inMs + ", outMs " + outMs + " ('" + media.Id + "' " + media.DurationMs + " ms).",
                "0 ≤ inMs < outMs ≤ " + media.DurationMs + " olmalı", p + field);
            return false;
        }

        /// <summary>[start, start+len) izde boş mu? Değilse OVERLAP + en yakın boş başlangıç.</summary>
        internal static bool CheckFree(CommandContext c, Track track, long start, long len, string ignoreId, string p)
        {
            string other = Timeline.OverlapWith(track, start, len, ignoreId);
            if (other == null) return true;
            long free = Timeline.NearestFreeStart(track, start, len, ignoreId);
            c.Err(ErrorCodes.Overlap, start + "–" + (start + len) + " ms aralığı '" + track.Id + "' izinde '" + other + "' ile üst üste biniyor.",
                "en yakın boş yer: " + free + " ms (ya da başka bir iz verin)", p);
            return false;
        }

        private static IEnumerable<string> TrackIds(ProjectDocument doc, string kind)
        {
            return doc.Tracks.Where(t => t.Kind == kind).Select(t => t.Id);
        }

        private static IEnumerable<string> VisualIds(ProjectDocument doc)
        {
            return doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Transform != null).Select(x => x.Id).Concat(doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id));
        }

        private static IEnumerable<string> MaskableIds(ProjectDocument doc)
        {
            return doc.AllEffectItems().Select(i => i.Id).Concat(doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Transform != null).Select(x => x.Id));
        }

        private static IEnumerable<string> GroupableIds(ProjectDocument doc)
        {
            return doc.AllEffectItems().Select(i => i.Id).Concat(doc.Tracks.SelectMany(t => t.Clips).Select(x => x.Id)).Concat(doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id));
        }
    }

    /// <summary>
    /// G43: medya dosyası türleri (arayüz sürükle-bırak / "Medya ekle" için). Tek tanım Engine'dedir: addMedia'nın uzantıdan tür bulması ile aynı listeler.
    /// </summary>
    public static class MediaFileKinds
    {
        /// <summary>"video" | "audio" | "image" ya da uzantı tanınmıyorsa null.</summary>
        public static string KindOf(string path) { return TimelineCommands.KindFromExtension(path); }

        public static string[] VideoExtensions { get { return (string[])TimelineCommands.VideoExt.Clone(); } }
        public static string[] AudioExtensions { get { return (string[])TimelineCommands.AudioExt.Clone(); } }
        public static string[] ImageExtensions { get { return (string[])TimelineCommands.ImageExt.Clone(); } }

        /// <summary>Anlaşılır hata metni için: tüm desteklenen uzantılar.</summary>
        public static string SupportedText()
        {
            return "video: " + string.Join(" ", TimelineCommands.VideoExt) + "; ses: " + string.Join(" ", TimelineCommands.AudioExt) + "; görüntü: " + string.Join(" ", TimelineCommands.ImageExt);
        }
    }
}
