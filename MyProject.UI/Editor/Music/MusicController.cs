using System;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Audio.Music;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor.Music
{
    /// <summary>
    /// T5-2: "Müzik üret…" akışı: pencereyi açar, seçimi addMusic komutuna çevirir; "Drop'lara işaret koy" açıksa addMusic + addMarker'lar
    /// TEK Batch'tir (tek geri al adımı). Sonucu durum satırına yazar.
    /// </summary>
    public sealed class MusicController
    {
        private readonly Form _owner;
        private readonly Func<EditorSession> _session;
        private readonly Func<PreviewPlayer> _player;
        private readonly Action<string, bool> _status;
        private readonly Random _seeds = new Random();

        /// <summary>Test için: pencereyi kullanıcı yerine yanıtlayan kanca (null = gerçek pencere).</summary>
        public Func<long, MusicChoice> DialogOverride { get; set; }

        public MusicController(Form owner, Func<EditorSession> session, Func<PreviewPlayer> player, Action<string, bool> status)
        {
            _owner = owner;
            _session = session;
            _player = player;
            _status = status;
        }

        public void Open()
        {
            PausePreview();
            long duration = DefaultDurationMs(_session().Document);
            MusicChoice choice;
            if (DialogOverride != null) choice = DialogOverride(duration);
            else
                using (var dlg = new MusicDialog(duration, _seeds.Next(1, 1000000), PreviewPlayer.DefaultAudioOutput, PausePreview))
                    choice = dlg.ShowDialog(_owner) == DialogResult.OK ? dlg.Choice : null;
            if (choice != null) Add(choice);
        }

        /// <summary>Varsayılan süre: videonun (klip ve yazıların) sonuna kadar; çizgi boşsa motorun varsayılanı. Sınırları pencere uygular.</summary>
        public static long DefaultDurationMs(ProjectDocument doc)
        {
            long end = 0;
            foreach (Track t in doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind || t.Texts.Count > 0))
            {
                foreach (ClipItem c in t.Clips) end = Math.Max(end, Timeline.ClipEndMs(c));
                foreach (TextItem x in t.Texts) end = Math.Max(end, x.StartMs + x.DurationMs);
            }
            return end > 0 ? end : MusicCatalog.DefaultDurationMs;
        }

        private void PausePreview()
        {
            PreviewPlayer p = _player();
            if (p != null && p.IsPlaying) p.Pause();
        }

        private void Add(MusicChoice c)
        {
            var args = new JObject
            {
                ["style"] = c.Style, ["atMs"] = 0, ["bpm"] = c.Bpm, ["key"] = MusicCatalog.KeyName(c.Key),
                ["energy"] = c.Energy, ["durationMs"] = c.DurationMs, ["seed"] = c.Seed
            };
            int markers = 0;
            CommandResult r;
            if (!c.DropMarkers) r = _session().Execute("addMusic", args);
            else
            {
                var batch = new JArray(new JObject { ["command"] = "addMusic", ["args"] = args });
                MusicScore score = c.Compose();
                foreach (MusicPart p in score.Parts.Where(p => p.Kind == "drop"))
                {
                    batch.Add(new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = score.MsAt(p.StartBar * 4), ["label"] = "Drop" } });
                    markers++;
                }
                r = _session().ExecuteBatch(batch);
            }
            if (!r.Ok) { _status(EffectListView.ErrorText(r), true); return; }
            string done = UiText.F("music.added", MusicCatalog.Find(c.Style).Name, c.Bpm, MusicCatalog.KeyName(c.Key));
            _status(markers > 0 ? done + " " + UiText.F("music.markersAdded", markers) : done, false);
        }
    }
}
