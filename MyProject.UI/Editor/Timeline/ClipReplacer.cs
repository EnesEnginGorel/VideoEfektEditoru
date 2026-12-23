using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// "Değiştir…" ve kayıp video bağlama: klibin dosyasını değiştiren komutlar (tek Batch = tek geri al adımı). Klibin yeri, kimliği ve ayarları kalır;
    /// yeni dosya yetmiyorsa klip kısalır, arkasındakiler kaymaz.
    /// </summary>
    internal sealed class ClipReplacer
    {
        public JArray Commands { get; private set; } = new JArray();
        public long OldLengthMs { get; private set; }
        public long NewLengthMs { get; private set; }
        /// <summary>Yeni dosya yetmediği için kısalan klip sayısı (süreler ilkinindir).</summary>
        public int Shortened { get; private set; }

        private ClipReplacer() { }

        private static JObject Cmd(string name, JObject args) { return new JObject { ["command"] = name, ["args"] = args }; }

        /// <summary>Klibin dosyası diskte yok mu?</summary>
        public static bool IsMissing(MediaRef m) { return m != null && !string.IsNullOrEmpty(m.Path) && !File.Exists(m.Path); }

        /// <summary>
        /// clipIds'teki klipler yeni medyaya geçer. keepRange = false: yeni dosya başından oynar (başka bir video seçildi).
        /// keepRange = true: kaynak aralığı korunur (kayıp dosyanın kendisi yeniden gösterildi).
        /// </summary>
        public static ClipReplacer Swap(ProjectDocument doc, IEnumerable<string> clipIds, ProbedMedia media, bool keepRange)
        {
            var r = new ClipReplacer();
            string newMedia = MediaAdder.NextMediaId(doc);
            r.Commands.Add(Cmd("addMedia", MediaAdder.AddMediaArgs(media)));
            foreach (string id in clipIds) r.Commands.Add(Cmd("replaceClipMedia", new JObject { ["id"] = id, ["media"] = newMedia, ["keepRange"] = keepRange }));
            return r;
        }

        private static void FitRange(ClipItem c, long durationMs)
        {
            long need = c.OutMs - c.InMs;
            c.InMs = Math.Min(c.InMs, Math.Max(0, durationMs - need));
            c.OutMs = Math.Min(durationMs, c.InMs + need);
        }

        /// <summary>
        /// Ana videoyu yeniden bağlar: setMedia bütün klipleri yeni dosyaya geçirir ama aralıklarını denetlemez. Dosya kısaysa taşan klipler önce kısalır;
        /// uzunsa arkasında klip olan parça uzayıp ona binmesin diye eski süresinde tutulur.
        /// </summary>
        public static ClipReplacer Relink(ProjectDocument doc, JObject setMediaArgs)
        {
            var r = new ClipReplacer();
            MediaRef main = doc.Media;
            var hold = new JArray();
            if (main != null)
            {
                long duration = (long)setMediaArgs["durationMs"];
                ProjectDocument copy = doc.Clone();
                foreach (Track t in copy.Tracks)
                    foreach (ClipItem c in t.Clips.Where(c => c.Media == main.Id && !c.IsImage))
                    {
                        long before = MyProject.Engine.Timeline.ClipLengthMs(c), oldIn = c.InMs, oldOut = c.OutMs;
                        FitRange(c, duration);
                        var trim = new JObject { ["id"] = c.Id, ["inMs"] = c.InMs, ["outMs"] = c.OutMs };
                        if (c.InMs != oldIn || c.OutMs != oldOut)
                        {
                            r.Commands.Add(Cmd("trimClip", trim));
                            long after = MyProject.Engine.Timeline.ClipLengthMs(c);
                            if (after < before) r.CountShortened(before, after);
                        }
                        else if (duration > main.DurationMs && oldIn == 0 && oldOut == main.DurationMs && t.Clips.Any(x => x.StartMs > c.StartMs)) hold.Add(Cmd("trimClip", trim));
                    }
            }
            r.Commands.Add(Cmd("setMedia", setMediaArgs));
            foreach (JToken cmd in hold.ToList()) r.Commands.Add(cmd.DeepClone());
            return r;
        }

        /// <summary>Komutları gönderir; tek komutsa geçmişte adıyla görünsün diye Batch yapılmaz.</summary>
        public CommandResult Run(EditorSession session)
        {
            CommandResult result = Commands.Count == 1 ? session.Execute((string)Commands[0]["command"], (JObject)Commands[0]["args"]) : session.ExecuteBatch(Commands);
            foreach (ClipMediaChange c in result.ReplacedClips.Where(c => c.Shortened)) CountShortened(c.OldDurationMs, c.NewDurationMs);
            return result;
        }

        private void CountShortened(long before, long after)
        {
            if (Shortened++ == 0) { OldLengthMs = before; NewLengthMs = after; }
        }
    }
}
