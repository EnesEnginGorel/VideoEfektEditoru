using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G43-b: kısayol eylemlerinin zaman çizgisi tarafı (ShortcutMap eylem kimliği → iş) ve yeni düzenleme işleri:
    // dalgalı sil, kafaya kadar kırp (Q/W), sesi ayır. Hepsi TEK Batch = tek geri al adımı; iş mantığı motor komutlarındadır.
    public partial class TimelineView
    {
        /// <summary>
        /// Kısayol eylemini çalıştırır. Eylemi bu denetim yapıyorsa (ShortcutAction.TimelineScoped) true döner = tuş tüketildi.
        /// Seçimi olmayan Sil/Esc gibi eylemlerde false: tuş başka kontrole kalır.
        /// </summary>
        public bool RunShortcutAction(string actionId)
        {
            if (_session == null) return false;
            switch (actionId)
            {
                case ShortcutMap.Split: SplitSelectedAtPlayhead(); return true;
                case ShortcutMap.Delete:
                    if (_selected.Count == 0 && _selectedDiamonds.Count == 0) return false;
                    DeleteSelection();
                    return true;
                case ShortcutMap.RippleDelete:
                    if (_selected.Count == 0 && _selectedDiamonds.Count == 0) return false;
                    RippleDeleteSelection();
                    return true;
                case ShortcutMap.TrimStart: TrimToPlayhead(true); return true;
                case ShortcutMap.TrimEnd: TrimToPlayhead(false); return true;
                case ShortcutMap.Duplicate: DuplicateSelection(); return true;
                case ShortcutMap.SelectAll: SelectByIds(AllInfos().Select(i => i.Id)); return true;
                case ShortcutMap.Deselect:
                    if (IsDragging || (_selected.Count == 0 && _selectedDiamonds.Count == 0)) return false;
                    ClearSelection();
                    return true;
                case ShortcutMap.AddMarker: AddMarkerAtPlayhead(); return true;
                case ShortcutMap.Group: GroupSelected(); return true;
                case ShortcutMap.Ungroup: UngroupSelected(); return true;
                case ShortcutMap.ZoomIn: ZoomAroundPlayhead(ZoomStep); return true;
                case ShortcutMap.ZoomOut: ZoomAroundPlayhead(1.0 / ZoomStep); return true;
                case ShortcutMap.Fit: FitToProject(); return true;
                case ShortcutMap.SplitAll: SplitAllTracksAtPlayhead(); return true;
                case ShortcutMap.CloseGap: CloseGapAtPlayhead(); return true;
                case ShortcutMap.ToggleKeyframe: ToggleKeyframeAtPlayhead(); return true;
                case ShortcutMap.PrevKeyframe: SeekToAdjacentKeyframe(false); return true;
                case ShortcutMap.NextKeyframe: SeekToAdjacentKeyframe(true); return true;
                case ShortcutMap.Cut: CutSelection(); return true;
                case ShortcutMap.Copy: CopySelection(); return true;
                case ShortcutMap.Paste: PasteAtPlayhead(); return true;
            }
            return false;
        }

        /// <summary>Seçimi (öğeler ve keyframe elmasları) bırakır.</summary>
        public void ClearSelection()
        {
            _selectedDiamonds.Clear();
            SetSelection(new string[0]);
            Invalidate();
        }

        // ---------------------------------------------------------------- Dalgalı sil

        /// <summary>
        /// Shift+Del: seçili öğeleri siler ve AYNI İZDE sağdakileri silinen boşluk kadar sola kaydırır (tek Batch).
        /// Kaydırma miktarı = silinen öğelerin, kaydırılan öğenin başlangıcından ÖNCEKİ kısmının toplam süresi (üst üste binenler bir kez sayılır).
        /// Keyframe elması seçiliyse dalgalı silmenin anlamı yok: yalnız anahtarlar silinir.
        /// </summary>
        public bool RippleDeleteSelection()
        {
            if (_session == null) return false;
            if (_selectedDiamonds.Count > 0) return DeleteSelection();
            var doomed = _selected.Select(FindInfo).Where(i => i != null).ToList();
            if (doomed.Count == 0) { Report("Dalgalı silmek için önce bir öğe seçin.", true); return false; }

            var cmds = new JArray();
            foreach (ItemInfo d in doomed) cmds.Add(Cmd("removeItem", new JObject { ["id"] = d.Id }));
            int shifted = 0;
            var ids = new HashSet<string>(doomed.Select(d => d.Id));
            foreach (Track t in doomed.Select(d => d.Track).Distinct())
            {
                List<ItemInfo> gone = doomed.Where(d => ReferenceEquals(d.Track, t)).ToList();
                foreach (ItemInfo it in AllInfos().Where(i => ReferenceEquals(i.Track, t) && !ids.Contains(i.Id)).OrderBy(i => i.Start))
                {
                    long gap = CoveredBefore(gone, it.Start);
                    if (gap <= 0) continue;
                    var args = new JObject { ["id"] = it.Id, ["startMs"] = it.Start - gap };
                    cmds.Add(Cmd(it.Kind == ItemKind.Effect ? "setItem" : "moveClip", args));
                    shifted++;
                }
            }
            return SendBatch(cmds, doomed.Count + " öğe silindi" + (shifted > 0 ? ", sağdaki " + shifted + " öğe boşluk kadar sola kaydı." : " (sağında kaydırılacak öğe yoktu)."));
        }

        /// <summary>Silinen öğelerin [0, limit) aralığında kapladığı toplam süre (üst üste binenler bir kez).</summary>
        private static long CoveredBefore(List<ItemInfo> gone, long limit)
        {
            long total = 0, curStart = -1, curEnd = -1;
            foreach (ItemInfo g in gone.OrderBy(x => x.Start))
            {
                long s = g.Start, e = Math.Min(g.End, limit);
                if (e <= s) continue;
                if (curEnd < 0 || s > curEnd) { if (curEnd >= 0) total += curEnd - curStart; curStart = s; curEnd = e; }
                else curEnd = Math.Max(curEnd, e);
            }
            if (curEnd >= 0) total += curEnd - curStart;
            return total;
        }

        // ---------------------------------------------------------------- Q / W: kafaya kadar kırp

        /// <summary>
        /// Q (start=true): öğenin başını oynatma kafasına kadar keser; W (start=false): sonunu kafadan itibaren keser (tek Batch).
        /// Seçim yoksa kafa altındaki en üst klip. Kafa öğenin içinde değilse anlaşılır mesaj.
        /// </summary>
        public bool TrimToPlayhead(bool start)
        {
            if (_session == null) return false;
            long at = PlayheadNow;
            ProjectDocument doc = _session.Document;
            var targets = new List<ItemInfo>();
            if (_selected.Count > 0) targets.AddRange(_selected.Select(FindInfo).Where(i => i != null));
            else
            {
                for (int ti = doc.Tracks.Count - 1; ti >= 0 && targets.Count == 0; ti--)
                    foreach (ClipItem c in doc.Tracks[ti].Clips)
                        if (at > c.StartMs && at < Timeline.ClipEndMs(c)) { targets.Add(ItemInfo.ForClip(doc, doc.Tracks[ti], c)); break; }
            }
            if (targets.Count == 0)
            {
                Report("Kırpmak için bir öğe seçin ya da oynatma kafasını bir klibin içine getirin.", true);
                return false;
            }

            var cmds = new JArray();
            string last = null;
            string skipped = null;
            foreach (ItemInfo it in targets)
            {
                if (it.Track.Locked) { skipped = it.Id + " kilitli '" + it.Track.Id + "' izinde: önce kilidi açın."; continue; }
                if (at <= it.Start || at >= it.End)
                {
                    skipped = it.Id + " için oynatma kafası (" + Sec(at) + " sn) öğenin içinde değil (" + Sec(it.Start) + "–" + Sec(it.End) + " sn).";
                    continue;
                }
                long newStart = start ? at : it.Start;
                long newLen = start ? it.End - at : at - it.Start;
                long min = it.Kind == ItemKind.Effect ? Math.Max(1, it.Effect.Envelope.AttackMs + it.Effect.Envelope.DecayMs) : FrameMs;
                if (newLen < min) { skipped = it.Id + " en az " + min + " ms olmalı; bu kırpma çok kısa bırakırdı."; continue; }
                if (start && it.Clip != null && !it.Clip.IsImage && it.Clip.Animations.ContainsKey("speed"))
                {
                    skipped = it.Id + ": hızı anahtarlı klipte baş kırpma yok (hız eğrisi klibin başına bağlı). Hız anahtarlarını silin ya da W ile sondan kırpın.";
                    continue;
                }
                var ghost = new GhostItem { Info = it, Row = RowOf(it.Track), Kind = it.Kind, Lane = it.Lane, Start = newStart, Length = newLen };
                string msg;
                foreach (JToken c in ResizeCommands(it, ghost, start, out msg)) cmds.Add(c);
                last = msg;
            }
            if (cmds.Count == 0) { Report(skipped ?? "Kırpılacak bir şey yok.", true); return false; }
            bool ok = SendBatch(cmds, targets.Count == 1 || last == null ? (last ?? "Kırpıldı.") : targets.Count + " öğe " + (start ? "başından" : "sonundan") + " kafaya kadar kırpıldı.");
            return ok;
        }

        // ---------------------------------------------------------------- Sesi ayır

        /// <summary>
        /// Video klibinin sesini ayrı bir ses klibine koyar: aynı medya, aynı kaynak aralığı, aynı hız ve startMs; hedef = klibin aralığında boş olan
        /// ilk ses izi, yoksa yeni ses izi. Video klibinin ses düzeyi 0 olur (aynı ses iki kez çalmasın). Tek Batch = tek geri al.
        /// </summary>
        public bool DetachAudio(string clipId)
        {
            if (_session == null) return false;
            ItemInfo it = FindInfo(clipId);
            if (it == null || it.Kind != ItemKind.VideoClip)
            {
                Report("Sesi ayırmak için bir VİDEO klibi seçin (görüntü ve ses kliplerinde ayrılacak ses yok).", true);
                return false;
            }
            ProjectDocument doc = _session.Document;
            ClipItem c = it.Clip;
            MediaRef media = doc.FindMedia(c.Media);
            if (media != null && media.HasAudio == false) { Report(clipId + " klibinin videosunda ses yok: ayrılacak bir şey yok.", true); return false; }
            if (c.Animations.ContainsKey("speed")) { Report(clipId + " hızı anahtarlı: sesi hız eğrisiyle ayırmak desteklenmiyor. Önce hız anahtarlarını silin (clearKeyframes).", true); return false; }
            if (c.Animations.ContainsKey("volume")) { Report(clipId + " ses düzeyi anahtarlı: sesi ayırmadan önce ses anahtarlarını silin (clearKeyframes).", true); return false; }

            int n;
            doc.IdCounters.TryGetValue("cl", out n);
            string newId = "cl_" + (n + 1).ToString(CultureInfo.InvariantCulture);   // kimlik sayaçtan önceden bilinir (belirlenimli)
            var add = new JObject { ["media"] = c.Media, ["startMs"] = c.StartMs, ["inMs"] = c.InMs, ["outMs"] = c.OutMs };
            if (c.Reverse) add["reverse"] = true;   // G68: ters klibin sesi de ters
            Track target = doc.Tracks.FirstOrDefault(t => t.Kind == ProjectDocument.AudioKind && FreeOf(t, it.Start, it.Length, new string[0]));
            var cmds = new JArray();
            if (target != null) add["track"] = target.Id;
            else
            {
                // boş ses izi yok: önce ses izi açılır (izsiz addClip video medyasını VİDEO izine koyardı). İz kimliği sayaçtan önceden bilinir.
                int tn;
                doc.IdCounters.TryGetValue("trk", out tn);
                add["track"] = "trk_a" + (tn + 1).ToString(CultureInfo.InvariantCulture);
                cmds.Add(Cmd("addTrack", new JObject { ["kind"] = "audio" }));
            }
            cmds.Add(Cmd("addClip", add));
            var set = new JObject { ["id"] = newId };
            if (c.Speed != 1.0) set["speed"] = c.Speed;
            if (c.Volume != 1.0) set["volume"] = c.Volume;
            if (c.FadeInMs > 0) set["fadeInMs"] = c.FadeInMs;
            if (c.FadeOutMs > 0) set["fadeOutMs"] = c.FadeOutMs;
            if (set.Count > 1) cmds.Add(Cmd("setClip", set));
            cmds.Add(Cmd("setClip", new JObject { ["id"] = clipId, ["volume"] = 0 }));
            return SendBatch(cmds, clipId + " sesi ayrıldı: " + newId + (target != null ? " (" + target.Id + " izinde)" : " (yeni ses izinde)") + "; video klibi sessiz.");
        }
    }
}
