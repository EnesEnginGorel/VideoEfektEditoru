using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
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
                cmds.Add(Cmd("splitAt", new JObject { ["id"] = it.Id, ["atMs"] = at }));
            }
            if (cmds.Count == 0)
            {
                Report(locked > 0 ? UiText.F("timeline.cutLocked", locked)
                    : UiText.F("timeline.cutNothing", Sec(at)), true);
                return false;
            }
            return SendBatch(cmds, UiText.F("timeline.cutMany", count, Sec(at), (locked > 0 ? UiText.F("timeline.lockedSkipped", locked) : ".")));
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
            if (track == null) { Report(UiText.T("timeline.gapNeedsItem"), true); return false; }
            if (track.Locked) { Report(UiText.F("timeline.gapLocked", TrackName(track)), true); return false; }
            List<ItemInfo> items = AllInfos().Where(i => ReferenceEquals(i.Track, track)).OrderBy(i => i.Start).ToList();
            if (items.Any(i => at >= i.Start && at < i.End)) { Report(UiText.F("timeline.gapInsideItem", Sec(at)), true); return false; }
            long prevEnd = items.Where(i => i.End <= at).Select(i => i.End).DefaultIfEmpty(0).Max();
            ItemInfo next = items.FirstOrDefault(i => i.Start > at);
            if (next == null) { Report(UiText.T("timeline.gapNothingRight"), true); return false; }
            long gap = next.Start - prevEnd;
            if (gap <= 0) { Report(UiText.T("timeline.noGap"), true); return false; }
            var cmds = new JArray();
            foreach (ItemInfo it in items.Where(i => i.Start >= next.Start))
                cmds.Add(Cmd(it.Kind == ItemKind.Effect ? "setItem" : "moveClip", new JObject { ["id"] = it.Id, ["startMs"] = it.Start - gap }));
            return SendBatch(cmds, UiText.F("timeline.gapClosed", Sec(gap), cmds.Count));
        }

        // ---------------------------------------------------------------- ◆ Keyframe (kafanın anında ekle/kaldır)

        /// <summary>
        /// Seçili öğede ◇'ın anahtarlayacağı yollar (G79, CapCut gibi: tek tık = anlamlı BÜTÜN ayarlar). Adaylar <see cref="AnimPaths.For"/>'dan gelir
        /// (şu anda keyframe'lenebilen yolların tek kaynağı): efekt → intensity, mix, bütün sayı parametreleri, varsa maske (seçim parametresi @choice
        /// hariç: mod anahtarla değiştirilmez; renk zaten listede yok); video/görüntü klibi → 5 dönüşüm + varsa maske (kırpma, ses düzeyi ve hız hariç:
        /// hız anahtarı klibin süresini değiştirir); yazı → 5 dönüşüm; ses klibi → volume.
        /// unknownEffect: efektin tanımı bulunamadı (silinmiş kullanıcı efekti) → seçim parametresi ayırt edilemez, bütün sayı parametreleri alınır.
        /// </summary>
        private List<string> KeyframePathsOf(ItemInfo it, out bool unknownEffect)
        {
            unknownEffect = false;
            List<string> all = AnimPaths.For(it.Anim);
            if (it.Effect != null)
            {
                EffectDescriptor d = _effects != null ? _effects.Resolve(it.Effect.Effect) : null;
                if (d == null) { unknownEffect = true; return all; }
                var choices = new HashSet<string>(d.Params.Where(p => p.Choices != null).Select(p => "params." + p.Name), StringComparer.Ordinal);
                return all.Where(p => !choices.Contains(p)).ToList();
            }
            if (it.Kind == ItemKind.AudioClip) return all.Where(p => p == "volume").ToList();
            return all.Where(p => p.StartsWith("mask.", StringComparison.Ordinal)
                || (p.StartsWith("transform.", StringComparison.Ordinal) && !p.StartsWith("transform.crop.", StringComparison.Ordinal))).ToList();
        }

        /// <summary>◆ düğmesinin şimdiki durumu ve (kapalıysa) nedeni / (açıksa) ipucu açıklaması.</summary>
        public KeyframeButtonState GetKeyframeState(out string reason)
        {
            reason = "";
            if (_session == null) { reason = UiText.T("timeline.noProject"); return KeyframeButtonState.Disabled; }
            if (_selected.Count == 0) { reason = UiText.T("timeline.kfNeedsItem"); return KeyframeButtonState.Disabled; }
            if (_selected.Count > 1) { reason = UiText.F("timeline.kfOneItem", _selected.Count); return KeyframeButtonState.Disabled; }
            ItemInfo it = FindInfo(_selected[0]);
            if (it == null) { reason = UiText.T("timeline.kfItemGone"); return KeyframeButtonState.Disabled; }
            long at = PlayheadNow;
            if (at < it.Start || at > it.End) { reason = UiText.F("timeline.kfOutside", ItemName(it), Sec(it.Start), Sec(it.End)); return KeyframeButtonState.Disabled; }
            if (it.Track.Locked) { reason = UiText.F("timeline.trackLocked", TrackName(it.Track)); return KeyframeButtonState.Disabled; }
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
                return SendBatch(cmds, UiText.F("timeline.kfRemoved", ItemName(it), Sec(local)));
            }
            bool first = !it.Anim.Animations.Values.Any(keys => keys.Count > 0);   // öğenin İLK anahtarı mı: akışı bir kez anlat
            bool unknownEffect;
            foreach (string path in KeyframePathsOf(it, out unknownEffect))
            {
                // O an EKRANDA görünen değer: tamsayı parametre motorun yaptığı gibi aşağı yuvarlanır, taşan eğri (back/elastic) sınıra çekilir
                double v = PropertyEdit.Clamp(_session.Document, _effects, it.Anim, path, Animatable.ValueAt(it.Anim, path, local));
                cmds.Add(Cmd("setKeyframe", new JObject { ["id"] = it.Id, ["path"] = path, ["tMs"] = local, ["v"] = v }));
            }
            if (cmds.Count == 0) { Report(UiText.F("timeline.kfNoSettings", ItemName(it)), true); return false; }
            string message = UiText.F("timeline.kfAdded", ItemName(it), Sec(local), cmds.Count);
            if (first) message += UiText.T("timeline.kfAutoHint");
            if (unknownEffect) message += UiText.T("timeline.kfNoDescriptor");
            return SendBatch(cmds, message);
        }

        // ---------------------------------------------------------------- G79: kafadaki anahtarın eğrisi ("Eğri" düğmesi)

        /// <summary>
        /// Oynatma kafası tek seçili öğenin bir anahtarının TAM üstünde mi? Evetse öğe, öğeye göre an ve o andaki ortak eğri (alanlarda
        /// farklıysa ease = null). Hayırsa nedeni reason'da.
        /// </summary>
        public bool TryGetPlayheadKeyframe(out string ownerId, out long tMs, out string ease, out string reason)
        {
            ownerId = null;
            tMs = 0;
            ease = null;
            KeyframeButtonState st = GetKeyframeState(out reason);
            if (st == KeyframeButtonState.Empty) reason = UiText.T("timeline.kfNotOnKey");
            if (st != KeyframeButtonState.Filled) return false;
            ItemInfo it = FindInfo(_selected[0]);
            ownerId = it.Id;
            tMs = PlayheadNow - it.Start;
            List<KeyValuePair<string, Keyframe>> keys = KeysAt(it.Anim, tMs);
            if (keys.All(k => k.Value.Ease == keys[0].Value.Ease)) ease = keys[0].Value.Ease;
            return true;
        }

        /// <summary>"Eğri" düğmesi: kafadaki anahtarın eğri galerisini anchor'ın altında açar (seçim SetDiamondEase ile uygulanır).</summary>
        public bool OpenPlayheadCurveGallery(Control anchor)
        {
            string ownerId, ease, reason;
            long tMs;
            if (!TryGetPlayheadKeyframe(out ownerId, out tMs, out ease, out reason)) { Report(reason, true); return false; }
            ShowDiamondGallery(anchor, ownerId, tMs, ease ?? "");   // "" = karışık: galeride hiçbir eğri işaretli değil
            return true;
        }

        /// <summary>◀◆ / ◆▶: seçili öğenin (seçim yoksa kameranın değil, yalnız seçili öğenin) önceki/sonraki anahtarına kafayı götürür.</summary>
        public bool SeekToAdjacentKeyframe(bool next)
        {
            if (_session == null) return false;
            if (_selected.Count != 1) { Report(UiText.T("timeline.kfNavNeedsOne"), true); return false; }
            ItemInfo it = FindInfo(_selected[0]);
            if (it == null) return false;
            long at = PlayheadNow;
            var times = TimelineItems.Diamonds(it.Anim).Select(d => it.Start + d.TMs).ToList();
            if (times.Count == 0) { Report(UiText.F("timeline.kfNone", ItemName(it)), true); return false; }
            long target;
            if (next)
            {
                var after = times.Where(t => t > at).ToList();
                if (after.Count == 0) { Report(UiText.T("timeline.kfNoneRight"), true); return false; }
                target = after.Min();
            }
            else
            {
                var before = times.Where(t => t < at).ToList();
                if (before.Count == 0) { Report(UiText.T("timeline.kfNoneLeft"), true); return false; }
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

        /// <summary>Aralığın tamamı görünmüyorsa başı görünür alanın solunda kalacak kadar kaydırır (sona eklenen klip fark edilsin).</summary>
        public void ScrollToSpan(long fromMs, long toMs)
        {
            if (XAtMs(fromMs) < ContentLeft || XAtMs(toMs) > CanvasWidth) ScrollMs = Math.Max(0, fromMs - VisibleMs / 10);
        }
    }
}
