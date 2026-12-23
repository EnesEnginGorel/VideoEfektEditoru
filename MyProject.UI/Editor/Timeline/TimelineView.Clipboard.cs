using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G43-c: Kes / Kopyala / Yapıştır. UYGULAMA İÇİ pano (Windows panosu değil): seçili öğelerin kopyaları (nesneler; belgedeki nesneler komutla
    // hiç değiştirilmediği, her komut yeni belge kurduğu için güvenli). Yapıştırma kafaya, göreli zamanlar korunarak, tek Batch.
    // Ctrl+D ile aynı kurucu (LayerCommands.AddCopies): ikisi de TAM kopyadır (keyframe, maske, klip içi efektler dahil).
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
            if (items.Count == 0) { Report(UiText.T("timeline.copyNeedsItem"), true); return false; }
            long min = items.Min(i => i.Start);
            _clipboard = items.Select(i => new ClipboardEntry
            {
                Kind = i.Kind, TrackId = i.Track.Id, TrackKind = i.Track.Kind, RelStart = i.Start - min, Length = i.Length,
                Clip = i.Clip, Text = i.Text, Effect = i.Effect
            }).ToList();
            Report(UiText.F("timeline.copied", items.Count), false);
            return true;
        }

        /// <summary>Ctrl+X: kopyala + sil (tek Batch; Ctrl+Z öğeleri geri getirir, pano kalır).</summary>
        public bool CutSelection()
        {
            if (_session == null) return false;
            if (_selected.Count == 0) { Report(UiText.T("timeline.cutNeedsItem"), true); return false; }
            List<ClipboardEntry> keep = _clipboard;
            if (!CopySelection()) return false;
            var del = new JArray();
            foreach (string id in _selected) del.Add(Cmd("removeItem", new JObject { ["id"] = id }));
            int n = _selected.Count;
            if (SendBatch(del, UiText.F("timeline.cutDone", n))) return true;
            _clipboard = keep;   // silinemedi (ör. kilitli iz): pano eskisi gibi kalsın
            return false;
        }

        /// <summary>Ctrl+V: panodakileri kafaya, kendi katmanlarına yapıştırır; yer doluysa hemen üstüne yeni katman açılır (hiçbir şey ezilmez).</summary>
        public bool PasteAtPlayhead()
        {
            if (_session == null) return false;
            if (_clipboard.Count == 0) { Report(UiText.T("timeline.clipboardEmpty"), true); return false; }
            ProjectDocument doc = _session.Document;
            long at = PlayheadNow;
            var copies = new List<LayerCommands.Copy>();
            foreach (ClipboardEntry e in _clipboard)
            {
                Track track = doc.FindTrack(e.TrackId);
                if (track != null && track.Kind == e.TrackKind && track.Locked) { Report(UiText.F("timeline.pasteTrackLocked", TrackName(track)), true); return false; }
                if (e.Clip != null && e.Clip.Generator == null && doc.FindMedia(e.Clip.Media) == null) { Report(UiText.F("timeline.pasteNoMedia", e.Clip.Media), true); return false; }
                copies.Add(new LayerCommands.Copy
                {
                    TrackId = e.TrackId, TrackKind = e.TrackKind, Start = at + e.RelStart, Length = e.Length, Clip = e.Clip, Text = e.Text, Effect = e.Effect
                });
            }
            var newIds = new List<string>();
            JArray cmds = LayerCommands.AddCopies(doc, copies, newIds);
            bool ok = SendBatch(cmds, UiText.F("timeline.pasted", _clipboard.Count, Sec(at)));
            if (ok) SelectByIds(newIds);
            return ok;
        }
    }
}
