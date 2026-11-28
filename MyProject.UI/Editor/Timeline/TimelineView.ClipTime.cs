using System;
using System.Drawing;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    // G68 klip zamanı: sağ tık menüsündeki "Kareyi dondur" / "Ters oynat" eylemleri ve ters kopya hazırlık şeridi.
    // İş mantığı yok: her eylem bir EditorSession komutu (tek Geri Al).
    public partial class TimelineView
    {
        /// <summary>Menüden dondurmanın süresi (denetçide süre seçilebilir).</summary>
        public const long DefaultFreezeMs = 1000;

        private ReverseProxyBar _reverseBar;

        /// <summary>Ters kopya hazırlık şeridi (zaman çizgisinin sağ üstünde; yalnız hazırlık varken görünür).</summary>
        public ReverseProxyBar ReverseBar
        {
            get { EnsureReverseBar(); return _reverseBar; }
        }

        private void EnsureReverseBar()
        {
            if (_reverseBar != null) return;
            _reverseBar = new ReverseProxyBar();
            _reverseBar.Message += (text, error) => Report(text, error);
            _reverseBar.Ready += (s, e) => Invalidate();
            Controls.Add(_reverseBar);
            Resize += (s, e) => PlaceReverseBar();
            PlaceReverseBar();
        }

        private void PlaceReverseBar()
        {
            if (_reverseBar == null) return;
            _reverseBar.Location = new Point(Math.Max(ContentLeft, CanvasWidth - _reverseBar.Width - UiTheme.Space2), HeaderHeight + UiTheme.Space1);
        }

        /// <summary>Belge değişince: ters klibin kopyası yoksa arka planda hazırlanır (ters klip yoksa hiçbir şey yapılmaz).</summary>
        private void SyncReverseProxies()
        {
            if (_session == null || DesignMode) return;
            ProjectDocument doc = _session.Document;
            if (_reverseBar == null && !doc.Tracks.Any(t => t.Clips.Any(c => c.Reverse))) return;
            EnsureReverseBar();
            PlaceReverseBar();
            _reverseBar.Sync(doc);
        }

        /// <summary>"Kareyi dondur": kafadaki an, klibin içine durationMs'lik donmuş parça (sağdakiler kayar). Donmuş parça seçilir.</summary>
        public bool FreezeAtPlayhead(string id, long durationMs = DefaultFreezeMs)
        {
            if (_session == null) return false;
            ItemInfo it = FindInfo(id);
            if (it == null || it.Kind != ItemKind.VideoClip) { Report("Kareyi dondurmak için bir video klibi seçin.", true); return false; }
            long at = PlayheadNow;
            if (at <= it.Start || at >= it.End)
            {
                Report("Kareyi dondurmak için oynatma kafasını " + id + " klibinin içine getirin (" + Sec(it.Start) + "–" + Sec(it.End) + " sn; kafa " + Sec(at) + " sn).", true);
                return false;
            }
            int counter;
            _session.Document.IdCounters.TryGetValue("cl", out counter);
            if (!Send("freezeFrame", new JObject { ["id"] = id, ["atMs"] = at, ["durationMs"] = durationMs },
                    Sec(at) + " sn'deki kare " + Sec(durationMs) + " sn donduruldu (sağdaki klipler kaydı).")) return false;
            // Yeni donmuş parça: komuttan sonra doğan, freezeAtMs'li klip
            ClipItem frozen = _session.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.FreezeAtMs.HasValue && IdNumber(c.Id) > counter);
            if (frozen != null) SelectById(frozen.Id);
            return true;
        }

        private static int IdNumber(string id)
        {
            int n;
            int i = id.LastIndexOf('_');
            return i >= 0 && int.TryParse(id.Substring(i + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        /// <summary>"Ters oynat": tıklanan klibin durumunun tersi, seçili bütün video/ses kliplerine (tek Batch).</summary>
        public bool ToggleReverseSelection(string anchorId)
        {
            if (_session == null) return false;
            ItemInfo anchor = FindInfo(anchorId);
            if (anchor == null || anchor.Clip == null || anchor.Clip.IsImage) { Report("Ters oynatma için video ya da ses klibi seçin.", true); return false; }
            bool value = !anchor.Clip.Reverse;
            var ids = IsSelected(anchorId) ? _selected.ToList() : new System.Collections.Generic.List<string> { anchorId };
            var cmds = new JArray();
            foreach (string id in ids)
            {
                ItemInfo it = FindInfo(id);
                if (it != null && it.Clip != null && !it.Clip.IsImage) cmds.Add(Cmd("setClip", new JObject { ["id"] = id, ["reverse"] = value }));
            }
            string who = cmds.Count == 1 ? anchorId : cmds.Count + " klip";
            return SendBatch(cmds, value ? who + " ters oynuyor." : who + " düz oynuyor.");
        }
    }
}
