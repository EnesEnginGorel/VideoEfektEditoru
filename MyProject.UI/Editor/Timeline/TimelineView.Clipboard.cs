using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G43-c: Kes / Kopyala / Yapıştır. UYGULAMA İÇİ pano (Windows panosu değil): seçili öğelerin kopyaları (nesneler; belgedeki nesneler komutla
    // hiç değiştirilmediği, her komut yeni belge kurduğu için güvenli). Yapıştırma kafaya, göreli zamanlar korunarak, tek Batch.
    // Ctrl+D'den farkı: yapıştırma TAM kopyadır (keyframe, maske, klip içi efektler dahil); Ctrl+D yalnız temel alanları çoğaltır.
    public partial class TimelineView
    {
        private sealed class ClipboardEntry
        {
            public ItemKind Kind;
            public string TrackId;
            public string TrackKind;
            public long RelStart;
            public long Length;
            public ClipItem Clip;
            public TextItem Text;
            public EffectItem Effect;
        }

        private static List<ClipboardEntry> _clipboard = new List<ClipboardEntry>();

        /// <summary>Panoda kaç öğe var (test/tanı için).</summary>
        public static int ClipboardCount { get { return _clipboard.Count; } }

        /// <summary>Ctrl+C: seçili öğeleri uygulama içi panoya koyar. Belge değişmez.</summary>
        public bool CopySelection()
        {
            if (_session == null) return false;
            List<ItemInfo> items = _selected.Select(FindInfo).Where(i => i != null).ToList();
            if (items.Count == 0) { Report("Kopyalamak için önce bir öğe seçin.", true); return false; }
            long min = items.Min(i => i.Start);
            _clipboard = items.Select(i => new ClipboardEntry
            {
                Kind = i.Kind, TrackId = i.Track.Id, TrackKind = i.Track.Kind, RelStart = i.Start - min, Length = i.Length,
                Clip = i.Clip, Text = i.Text, Effect = i.Effect
            }).ToList();
            Report(items.Count + " öğe panoya alındı (tam kopya: keyframe, maske, klip efektleri dahil). Yapıştırmak için kafayı getirin: Ctrl+V.", false);
            return true;
        }

        /// <summary>Ctrl+X: kopyala + sil (tek Batch; Ctrl+Z öğeleri geri getirir, pano kalır).</summary>
        public bool CutSelection()
        {
            if (_session == null) return false;
            if (_selected.Count == 0) { Report("Kesmek için önce bir öğe seçin.", true); return false; }
            List<ClipboardEntry> keep = _clipboard;
            if (!CopySelection()) return false;
            var del = new JArray();
            foreach (string id in _selected) del.Add(Cmd("removeItem", new JObject { ["id"] = id }));
            int n = _selected.Count;
            if (SendBatch(del, n + " öğe kesildi (panoda; Ctrl+V ile yapıştırın).")) return true;
            _clipboard = keep;   // silinemedi (ör. kilitli iz): pano eskisi gibi kalsın
            return false;
        }

        /// <summary>Ctrl+V: panodakileri kafaya, kendi izlerine (yoksa uygun yeni iz) yapıştırır; çakışan öğe en yakın boş yere oturur.</summary>
        public bool PasteAtPlayhead()
        {
            if (_session == null) return false;
            if (_clipboard.Count == 0) { Report("Pano boş: önce bir öğeyi kopyalayın (Ctrl+C) ya da kesin (Ctrl+X).", true); return false; }
            ProjectDocument doc = _session.Document;
            long at = PlayheadNow;
            var counters = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string p in new[] { "cl", "tx", "fx", "trk" }) { int n; doc.IdCounters.TryGetValue(p, out n); counters[p] = n; }
            var cmds = new JArray();
            var planned = new Dictionary<string, List<long[]>>();   // iz → bu yapıştırmada ayrılan [başlangıç, bitiş)
            var newIds = new List<string>();
            int fxTrackCounter = 0;
            foreach (ClipboardEntry e in _clipboard)
            {
                long want = at + e.RelStart;
                Track track = doc.FindTrack(e.TrackId);
                if (track != null && track.Kind != e.TrackKind) track = null;
                if (e.Kind == ItemKind.Effect)
                {
                    if (track == null) track = doc.EffectsTrack;
                    if (track.Locked) { Report("'" + track.Id + "' izi kilitli: yapıştırılamaz. Önce kilidi açın.", true); return false; }
                    AppendEffectPaste(cmds, e.Effect, track.Id, want, counters, newIds);
                    continue;
                }
                bool newTrack = track == null;
                if (!newTrack && track.Locked) { Report("'" + track.Id + "' izi kilitli: yapıştırılamaz. Önce kilidi açın.", true); return false; }
                long start = want;
                if (!newTrack) start = FreeStartPlanned(track, want, e.Length, planned);
                string trackArg = null;
                if (newTrack)
                {
                    string kindArg = e.Kind == ItemKind.AudioClip ? "audio" : e.Kind == ItemKind.Text ? "text" : "video";
                    counters["trk"]++;
                    string letter = kindArg == "audio" ? "a" : kindArg == "text" ? "t" : "v";
                    trackArg = "trk_" + letter + counters["trk"].ToString(CultureInfo.InvariantCulture);
                    cmds.Add(Cmd("addTrack", new JObject { ["kind"] = kindArg }));
                }
                else trackArg = track.Id;
                if (e.Clip != null)
                {
                    if (e.Clip.Generator == null && doc.FindMedia(e.Clip.Media) == null) { Report("Kopyalanan klibin medyası (" + e.Clip.Media + ") bu projede yok: yapıştırılamaz.", true); return false; }
                    AppendClipPaste(cmds, e.Clip, trackArg, start, counters, newIds);
                }
                else AppendTextPaste(cmds, e.Text, trackArg, start, counters, newIds);
                List<long[]> list;
                if (!planned.TryGetValue(trackArg, out list)) planned[trackArg] = list = new List<long[]>();
                list.Add(new[] { start, start + e.Length });
            }
            if (cmds.Count == 0) return false;
            bool ok = SendBatch(cmds, _clipboard.Count + " öğe " + Sec(at) + " sn'ye yapıştırıldı (tam kopya).");
            if (ok) SelectByIds(newIds);
            return ok;
        }

        /// <summary>Hedef izde istenen yer boşsa o, değilse en yakın boş yer (bu yapıştırmada önceden ayrılanlar da dolu sayılır).</summary>
        private static long FreeStartPlanned(Track track, long want, long len, Dictionary<string, List<long[]>> planned)
        {
            long start = Timeline.NearestFreeStart(track, want, len, null);
            List<long[]> mine;
            if (!planned.TryGetValue(track.Id, out mine)) return start;
            for (int guard = 0; guard < 64; guard++)
            {
                long[] clash = mine.FirstOrDefault(r => start < r[1] && start + len > r[0]);
                if (clash == null) return start;
                start = Timeline.NearestFreeStart(track, clash[1], len, null);
                if (start < clash[1]) start = clash[1];
            }
            return start;
        }

        private static void AppendKeyframes(JArray cmds, string id, IAnimatable owner, string skipPath = null)
        {
            foreach (KeyValuePair<string, List<Keyframe>> kv in owner.Animations.Where(k => k.Key != skipPath).OrderBy(k => k.Key, StringComparer.Ordinal))
                foreach (Keyframe k in kv.Value)
                    cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = id, ["path"] = kv.Key, ["tMs"] = k.TMs, ["v"] = k.V, ["ease"] = k.Ease }));
        }

        private static void AppendClipPaste(JArray cmds, ClipItem c, string trackArg, long start, Dictionary<string, int> counters, List<string> newIds)
        {
            if (c.Generator != null)   // G59-b: üretici klip addGenerator ile kurulur
            {
                counters["cl"]++;
                string generatorClip = "cl_" + counters["cl"].ToString(CultureInfo.InvariantCulture);
                newIds.Add(generatorClip);
                AppendGeneratorCopy(cmds, c, trackArg, start, generatorClip, counters);
                return;
            }
            var add = new JObject { ["track"] = trackArg, ["media"] = c.Media, ["startMs"] = start };
            counters["cl"]++;
            string id = "cl_" + counters["cl"].ToString(CultureInfo.InvariantCulture);   // kimlik sayaçtan önceden bilinir (belirlenimli)
            newIds.Add(id);
            AppendClipSource(cmds, c, add, id);   // G68: donmuş / ters / hız rampalı klip
            var set = new JObject { ["id"] = id };
            if (!c.IsImage && c.Speed != 1.0 && !c.Animations.ContainsKey("speed")) set["speed"] = c.Speed;
            if (c.Volume != 1.0 && !c.Animations.ContainsKey("volume")) set["volume"] = c.Volume;
            if (c.FadeInMs > 0) set["fadeInMs"] = c.FadeInMs;
            if (c.FadeOutMs > 0) set["fadeOutMs"] = c.FadeOutMs;
            if (set.Count > 1) cmds.Add(Cmd("setClip", set));
            TransformData t = c.Transform;
            if (t != null)
            {
                var tr = new JObject { ["id"] = id };
                if (t.X != 0.5) tr["x"] = t.X;
                if (t.Y != 0.5) tr["y"] = t.Y;
                if (t.Scale != 1.0) tr["scale"] = t.Scale;
                if (t.RotationDeg != 0) tr["rotationDeg"] = t.RotationDeg;
                if (t.Opacity != 1.0) tr["opacity"] = t.Opacity;
                if (t.FlipH) tr["flipH"] = true;
                if (t.FlipV) tr["flipV"] = true;
                if (t.Crop != null && (t.Crop.L != 0 || t.Crop.T != 0 || t.Crop.R != 0 || t.Crop.B != 0))
                    tr["crop"] = new JObject { ["l"] = t.Crop.L, ["t"] = t.Crop.T, ["r"] = t.Crop.R, ["b"] = t.Crop.B };
                if (tr.Count > 1) cmds.Add(Cmd("setTransform", tr));
            }
            if (c.Mask != null)
                cmds.Add(Cmd("setMask", new JObject { ["id"] = id, ["mask"] = new JObject
                {
                    ["shape"] = c.Mask.Shape, ["x"] = c.Mask.X, ["y"] = c.Mask.Y, ["w"] = c.Mask.W, ["h"] = c.Mask.H, ["feather"] = c.Mask.Feather, ["invert"] = c.Mask.Invert
                } }));
            AppendKeyframes(cmds, id, c, c.IsImage ? null : "speed");   // taban değerler yukarıda yazıldı; anahtarlar üstüne (hız anahtarları AppendClipSource'ta)
            if (c.Effects != null)
                foreach (EffectItem fx in c.Effects)
                {
                    JObject args = EffectArgs(fx, fx.StartMs);
                    args["clip"] = id;
                    cmds.Add(Cmd("addEffect", args));
                    counters["fx"]++;
                    AppendKeyframes(cmds, "fx_" + counters["fx"].ToString(CultureInfo.InvariantCulture), fx);
                }
        }

        private static void AppendTextPaste(JArray cmds, TextItem x, string trackArg, long start, Dictionary<string, int> counters, List<string> newIds)
        {
            var add = new JObject { ["track"] = trackArg, ["text"] = x.Text, ["startMs"] = start, ["durationMs"] = x.DurationMs };
            TransformData t = x.Transform;
            if (t != null) add["transform"] = new JObject { ["x"] = t.X, ["y"] = t.Y, ["scale"] = t.Scale, ["rotationDeg"] = t.RotationDeg, ["opacity"] = t.Opacity };
            if (x.Style != null && x.Style.Count > 0) add["style"] = x.Style.DeepClone();
            AddWordsArg(add, x);   // kelime zamanları dahil TAM kopya
            cmds.Add(Cmd("addText", add));
            counters["tx"]++;
            string id = "tx_" + counters["tx"].ToString(CultureInfo.InvariantCulture);
            newIds.Add(id);
            AppendKeyframes(cmds, id, x);
        }

        private static JObject EffectArgs(EffectItem fx, long start)
        {
            var args = new JObject
            {
                ["effect"] = fx.Effect, ["startMs"] = start, ["params"] = (JObject)fx.Params.DeepClone(),
                ["intensity"] = fx.Intensity, ["mix"] = fx.Mix, ["seed"] = fx.Seed
            };
            if (fx.Envelope != null) args["envelope"] = EnvelopeJson(fx.Envelope, fx.Envelope.HoldMs);
            if (!string.IsNullOrEmpty(fx.Label)) args["label"] = fx.Label;
            CarryUntilEnd(args, fx);
            return args;
        }

        /// <summary>
        /// G63-b: "sona kadar" efektin kopyasında tutma süresi (60 sn'den uzun olabilir) gönderilmez, bayrak gönderilir: motor süreyi yeni yerine göre hesaplar.
        /// Bayraksız efektte argümanlar hiç değişmez.
        /// </summary>
        private static void CarryUntilEnd(JObject args, EffectItem fx)
        {
            if (!fx.UntilEnd) return;
            JObject envelope = args["envelope"] as JObject;
            if (envelope != null) envelope.Remove("holdMs");
            args["untilEnd"] = true;
        }

        private static void AppendEffectPaste(JArray cmds, EffectItem fx, string trackId, long start, Dictionary<string, int> counters, List<string> newIds)
        {
            JObject args = EffectArgs(fx, start);
            args["track"] = trackId;
            cmds.Add(Cmd("addEffect", args));
            counters["fx"]++;
            string id = "fx_" + counters["fx"].ToString(CultureInfo.InvariantCulture);
            newIds.Add(id);
            AppendKeyframes(cmds, id, fx);
        }
    }
}
