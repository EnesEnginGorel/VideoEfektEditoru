using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>◆ Keyframe düğmesinin durumu.</summary>
    public enum KeyframeButtonState
    {
        /// <summary>Düğme kapalı (öğe seçili değil / kafa öğenin dışında / çoklu seçim): neden <c>reason</c>'da.</summary>
        Disabled,
        /// <summary>Kafada anahtar yok: tıklayınca eklenir (◇).</summary>
        Empty,
        /// <summary>Kafada anahtar var: tıklayınca kaldırılır (◆ dolu).</summary>
        Filled
    }

    // G43-c: oynatma satırındaki araçların zaman çizgisi tarafı: Böl ▾ (tüm izlerde böl), Sil ▾ (boşluğu kapat), ◆ Keyframe ve gezinme.
    // Hepsi TEK komut ya da TEK Batch (= tek Ctrl+Z); kilitli izler atlanır ya da motor TRACK_LOCKED ile reddeder.
    public partial class TimelineView
    {
        // ---------------------------------------------------------------- Tüm izlerde böl

        /// <summary>
        /// Shift+S: oynatma kafasının kestiği BÜTÜN klipleri (video/görüntü/ses) ve yazıları böler (tek Batch). Kilitli izler atlanır.
        /// Yazı: motorda splitAt yok; süre kısaltılır ve kalan kısım aynı biçimle yeni yazı olarak eklenir.
        /// </summary>
        public bool SplitAllTracksAtPlayhead()
        {
            if (_session == null) return false;
            long at = PlayheadNow;
            var cmds = new JArray();
            int locked = 0, count = 0;
            foreach (ItemInfo it in AllInfos().Where(i => i.Kind != ItemKind.Effect && at > i.Start && at < i.End))
            {
                if (it.Track.Locked) { locked++; continue; }
                count++;
                if (it.Clip != null) cmds.Add(Cmd("splitAt", new JObject { ["id"] = it.Id, ["atMs"] = at }));
                else
                {
                    TextItem x = it.Text;
                    cmds.Add(Cmd("setText", new JObject { ["id"] = x.Id, ["durationMs"] = at - x.StartMs }));
                    var add = new JObject { ["track"] = it.Track.Id, ["text"] = x.Text, ["startMs"] = at, ["durationMs"] = x.StartMs + x.DurationMs - at };
                    TransformData t = x.Transform;
                    if (t != null) add["transform"] = new JObject { ["x"] = t.X, ["y"] = t.Y, ["scale"] = t.Scale, ["rotationDeg"] = t.RotationDeg, ["opacity"] = t.Opacity };
                    if (x.Style != null && x.Style.Count > 0) add["style"] = x.Style.DeepClone();
                    cmds.Add(Cmd("addText", add));
                }
            }
            if (cmds.Count == 0)
            {
                Report(locked > 0 ? "Kafanın kestiği öğeler kilitli izlerde (" + locked + "): önce izin kilidini açın."
                    : "Oynatma kafası (" + Sec(at) + " sn) hiçbir klibin ya da yazının içinde değil: bölünecek bir şey yok.", true);
                return false;
            }
            return SendBatch(cmds, count + " öğe " + Sec(at) + " sn'de bölündü" + (locked > 0 ? " (" + locked + " kilitli iz atlandı)." : "."));
        }

        // ---------------------------------------------------------------- Boşluğu kapat

        /// <summary>
        /// Sil ▾ → Boşluğu kapat: kafanın bulunduğu BOŞLUĞU, seçili öğenin izinde (seçim yoksa en üstteki video izinde) kapatır: boşluğun sağındaki
        /// öğeler boşluk kadar sola kayar (tek Batch). Kafa bir öğenin içindeyse ya da sağda öğe yoksa anlaşılır mesaj.
        /// </summary>
        public bool CloseGapAtPlayhead()
        {
            if (_session == null) return false;
            long at = PlayheadNow;
            ProjectDocument doc = _session.Document;
            Track track = null;
            ItemInfo sel = _selected.Select(FindInfo).FirstOrDefault(i => i != null);
            if (sel != null) track = sel.Track;
            else
                for (int ti = doc.Tracks.Count - 1; ti >= 0 && track == null; ti--)
                    if (doc.Tracks[ti].Kind != ProjectDocument.AudioKind && doc.Tracks[ti].Kind != ProjectDocument.EffectsKind && (doc.Tracks[ti].Clips.Count > 0 || doc.Tracks[ti].Texts.Count > 0))
                        track = doc.Tracks[ti];
            if (track == null) { Report("Boşluğu kapatmak için bir öğe seçin ya da projede klip olsun.", true); return false; }
            if (track.Locked) { Report("'" + track.Id + "' izi kilitli: boşluk kapatılamaz. Önce kilidi açın.", true); return false; }
            List<ItemInfo> items = AllInfos().Where(i => ReferenceEquals(i.Track, track)).OrderBy(i => i.Start).ToList();
            if (items.Any(i => at >= i.Start && at < i.End)) { Report("Oynatma kafası (" + Sec(at) + " sn) bir öğenin içinde, boşlukta değil. Kafayı iki öğe arasındaki boşluğa getirin.", true); return false; }
            long prevEnd = items.Where(i => i.End <= at).Select(i => i.End).DefaultIfEmpty(0).Max();
            ItemInfo next = items.FirstOrDefault(i => i.Start > at);
            if (next == null) { Report("Kafanın sağında bu izde öğe yok: kapatılacak boşluk yok.", true); return false; }
            long gap = next.Start - prevEnd;
            if (gap <= 0) { Report("Burada boşluk yok.", true); return false; }
            var cmds = new JArray();
            foreach (ItemInfo it in items.Where(i => i.Start >= next.Start))
                cmds.Add(Cmd(it.Kind == ItemKind.Effect ? "setItem" : "moveClip", new JObject { ["id"] = it.Id, ["startMs"] = it.Start - gap }));
            return SendBatch(cmds, "Boşluk kapandı (" + Sec(gap) + " sn): sağdaki " + cmds.Count + " öğe sola kaydı.");
        }

        // ---------------------------------------------------------------- ◆ Keyframe (kafanın anında ekle/kaldır)

        private static readonly string[] VisualPaths = { "transform.x", "transform.y", "transform.scale", "transform.rotationDeg", "transform.opacity" };

        /// <summary>
        /// Seçili öğede ◆'in ekleyeceği yollar: görüntü/yazı → dönüşüm yolları; ses klibi → volume; efekt → intensity + mix + ZATEN anahtarı olan
        /// params.* yolları (G70: anahtarsız parametre K ile eklenmez; onun ◆'i efekt denetçisindeki satırındadır).
        /// </summary>
        private static string[] KeyframePathsOf(ItemInfo it)
        {
            if (it.Effect != null)
                return new[] { "intensity", "mix" }
                    .Concat(it.Anim.Animations.Where(k => k.Key.StartsWith("params.", StringComparison.Ordinal) && k.Value.Count > 0).Select(k => k.Key).OrderBy(k => k, StringComparer.Ordinal))
                    .ToArray();
            if (it.Kind == ItemKind.AudioClip) return new[] { "volume" };
            return VisualPaths;
        }

        /// <summary>◆ düğmesinin şimdiki durumu ve (kapalıysa) nedeni / (açıksa) ipucu açıklaması.</summary>
        public KeyframeButtonState GetKeyframeState(out string reason)
        {
            reason = "";
            if (_session == null) { reason = "Proje yok."; return KeyframeButtonState.Disabled; }
            if (_selected.Count == 0) { reason = "Keyframe için önce zaman çizgisinde bir öğe seçin."; return KeyframeButtonState.Disabled; }
            if (_selected.Count > 1) { reason = "Keyframe tek bir öğe seçiliyken eklenir (şu an " + _selected.Count + " öğe seçili)."; return KeyframeButtonState.Disabled; }
            ItemInfo it = FindInfo(_selected[0]);
            if (it == null) { reason = "Seçili öğe bulunamadı."; return KeyframeButtonState.Disabled; }
            long at = PlayheadNow;
            if (at < it.Start || at > it.End) { reason = "Oynatma kafası " + it.Id + " öğesinin dışında (" + Sec(it.Start) + "–" + Sec(it.End) + " sn): kafayı öğenin içine getirin."; return KeyframeButtonState.Disabled; }
            if (it.Track.Locked) { reason = "'" + it.Track.Id + "' izi kilitli."; return KeyframeButtonState.Disabled; }
            long local = at - it.Start;
            bool has = it.Anim.Animations.Values.Any(keys => keys.Any(k => k.TMs == local));
            return has ? KeyframeButtonState.Filled : KeyframeButtonState.Empty;
        }

        /// <summary>
        /// K: seçili tek öğenin kafadaki anında anahtar varsa BÜTÜN anahtarlarını kaldırır, yoksa ekler (tek Batch). Eklenen değer = o andaki
        /// hesaplanmış değer (görüntü değişmez). Yollar: bkz. <see cref="KeyframePathsOf"/>.
        /// </summary>
        public bool ToggleKeyframeAtPlayhead()
        {
            string reason;
            KeyframeButtonState st = GetKeyframeState(out reason);
            if (st == KeyframeButtonState.Disabled) { Report(reason, true); return false; }
            ItemInfo it = FindInfo(_selected[0]);
            long local = PlayheadNow - it.Start;
            var cmds = new JArray();
            if (st == KeyframeButtonState.Filled)
            {
                foreach (KeyValuePair<string, List<Keyframe>> kv in it.Anim.Animations.OrderBy(k => k.Key, StringComparer.Ordinal))
                    if (kv.Value.Any(k => k.TMs == local))
                        cmds.Add(Cmd("removeKeyframe", new JObject { ["id"] = it.Id, ["path"] = kv.Key, ["tMs"] = local }));
                return SendBatch(cmds, it.Id + ": " + Sec(local) + " sn'deki keyframe kaldırıldı.");
            }
            foreach (string path in KeyframePathsOf(it))
            {
                if (!AnimPaths.For(it.Anim).Contains(path)) continue;
                double v = Animatable.ValueAt(it.Anim, path, local);
                cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = it.Id, ["path"] = path, ["tMs"] = local, ["v"] = v }));
            }
            if (cmds.Count == 0) { Report(it.Id + " öğesinde keyframe'lenebilir yol yok.", true); return false; }
            return SendBatch(cmds, it.Id + ": " + Sec(local) + " sn'ye " + cmds.Count + " yol için keyframe eklendi (değerler o anki değer: görüntü değişmedi).");
        }

        /// <summary>◀◆ / ◆▶: seçili öğenin (seçim yoksa kameranın değil, yalnız seçili öğenin) önceki/sonraki anahtarına kafayı götürür.</summary>
        public bool SeekToAdjacentKeyframe(bool next)
        {
            if (_session == null) return false;
            if (_selected.Count != 1) { Report("Anahtarlar arasında gezinmek için tek bir öğe seçin.", true); return false; }
            ItemInfo it = FindInfo(_selected[0]);
            if (it == null) return false;
            long at = PlayheadNow;
            var times = TimelineItems.Diamonds(it.Anim).Select(d => it.Start + d.TMs).ToList();
            if (times.Count == 0) { Report(it.Id + " öğesinde keyframe yok.", true); return false; }
            long target;
            if (next)
            {
                var after = times.Where(t => t > at).ToList();
                if (after.Count == 0) { Report("Kafanın sağında keyframe yok.", true); return false; }
                target = after.Min();
            }
            else
            {
                var before = times.Where(t => t < at).ToList();
                if (before.Count == 0) { Report("Kafanın solunda keyframe yok.", true); return false; }
                target = before.Max();
            }
            SeekTo(target);
            ScrollToShow(target);
            return true;
        }

        /// <summary>Verilen an görünür alanda değilse kaydırır (kafa oraya gidince).</summary>
        public void ScrollToShow(long ms)
        {
            int x = XAtMs(ms);
            if (x < ContentLeft || x >= CanvasWidth) ScrollMs = ms - VisibleMs / 10;
        }
    }
}
