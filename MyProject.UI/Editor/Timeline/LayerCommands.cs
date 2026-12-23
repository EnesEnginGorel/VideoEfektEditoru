using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// "Şu katmana ekle; yer doluysa üstüne yeni katman aç" komut dizileri (Batch = tek geri al adımı). Belgeyi değiştirmez, komut kurar.
    /// Yeni izin kimliği komuttan önce bilinmediği için "as" takma adıyla geçilir.
    /// </summary>
    internal static class LayerCommands
    {
        private const string NewLayer = "yeniKatman";

        private static JObject Cmd(string name, JObject args) { return new JObject { ["command"] = name, ["args"] = args }; }

        /// <summary>Yeni iz açan komut; sonraki komutlar ona dönen adla ("$ad") başvurur.</summary>
        public static string AppendNewTrack(JArray cmds, string kind, int index, string name = NewLayer)
        {
            var args = new JObject { ["kind"] = kind };
            if (index >= 0) args["index"] = index;
            JObject add = Cmd("addTrack", args);
            add["as"] = name;
            cmds.Add(add);
            return "$" + name;
        }

        /// <summary>
        /// Efekti belli bir katmana ya da araya açılacak yeni katmana ekler. Efektin süresini motor bilir (zarf varsayılanı): yer doluysa moveToLayer
        /// onu hemen üste açılan yeni katmana alır, boşsa hiçbir şey yapmaz. Araya bırakılınca, projede boş duran efekt katmanı varsa yeni katman
        /// açmak yerine o katman oraya taşınır: ilk efektten sonra ortada boş "+ Efekt ekle" satırı kalmaz.
        /// </summary>
        public static JArray AddEffectTo(ProjectDocument doc, JObject addEffectArgs, string trackId, int newTrackAt)
        {
            var cmds = new JArray();
            var args = new JObject(addEffectArgs);
            int idle = newTrackAt < 0 ? -1 : doc.Tracks.FindIndex(t => t.Kind == ProjectDocument.EffectsKind && t.Items.Count == 0 && !t.Locked && !t.Hidden);
            if (idle >= 0)
            {
                int to = idle < newTrackAt ? newTrackAt - 1 : newTrackAt;   // iz önce listeden çıkar, üstündekiler bir aşağı iner
                if (to != idle) cmds.Add(Cmd("moveTrack", new JObject { ["id"] = doc.Tracks[idle].Id, ["index"] = to }));
                args["track"] = doc.Tracks[idle].Id;
            }
            else args["track"] = newTrackAt >= 0 ? AppendNewTrack(cmds, ProjectDocument.EffectsKind, newTrackAt) : trackId;
            JObject add = Cmd("addEffect", args);
            cmds.Add(add);
            if (newTrackAt >= 0) return cmds;
            add["as"] = "eklenen";
            cmds.Add(Cmd("moveToLayer", new JObject { ["ids"] = new JArray("$eklenen"), ["track"] = trackId }));
            return cmds;
        }

        /// <summary>
        /// Süresi bilinen öğeyi (yazı, klip, üretici) ekler. trackId verilirse o katman, yoksa en üstteki boş uygun katman; yer yoksa istenen
        /// katmanın (yoksa aynı türün en üsttekinin) hemen üstüne yeni katman. Aynı türde hiç katman yoksa yerini motor seçer.
        /// </summary>
        public static JArray AddTimed(ProjectDocument doc, string command, JObject args, string kind, long startMs, long lengthMs, string trackId)
        {
            var cmds = new JArray();
            args = new JObject(args);
            Track wanted = trackId == null ? null : doc.FindTrack(trackId);
            Track free = wanted != null ? (IsFree(wanted, startMs, lengthMs) ? wanted : null) : FreeTrack(doc, kind, startMs, lengthMs);
            if (free != null) args["track"] = free.Id;
            else
            {
                Track below = wanted ?? doc.Tracks.LastOrDefault(t => t.Kind == kind);
                args["track"] = AppendNewTrack(cmds, kind, below == null ? -1 : IndexAbove(doc, below));
            }
            cmds.Add(Cmd(command, args));
            return cmds;
        }

        /// <summary>Kilitsiz, görünür ve o aralığı boş olan EN ÜST katman; yoksa null.</summary>
        public static Track FreeTrack(ProjectDocument doc, string kind, long startMs, long lengthMs)
        {
            return doc.Tracks.LastOrDefault(t => t.Kind == kind && !t.Locked && !t.Hidden && IsFree(t, startMs, lengthMs));
        }

        public static bool IsFree(Track t, long startMs, long lengthMs)
        {
            return TimelineLayers.Fits(t, new[] { new ItemInfo { Start = startMs, Length = lengthMs } }, 0, new string[0]);
        }

        /// <summary>EKRANDA hemen üstüne açılacak izin belgedeki sırası (ses izleri ekranda belge sırasıyla dizilir).</summary>
        public static int IndexAbove(ProjectDocument doc, Track t)
        {
            return doc.Tracks.IndexOf(t) + (t.Kind == ProjectDocument.AudioKind ? 0 : 1);
        }

        // ---------------------------------------------------------------- Kopyalar (yapıştırma ve çoğaltma)

        /// <summary>Kopyası konacak öğe: kaynağı, özgün katmanı ve yeni başlangıcı.</summary>
        internal sealed class Copy
        {
            public string TrackId;
            public string TrackKind;
            public long Start;
            public long Length;
            public ClipItem Clip;
            public TextItem Text;
            public EffectItem Effect;
        }

        /// <summary>
        /// Kopyaları özgün katmanlarına koyar. Aynı katmandan gelenler birlikte durur; hepsi sığmıyorsa hemen üstüne açılan yeni katmana gider
        /// (hiçbir öğe ezilmez, kaymaz). Katman artık yoksa aynı türden yeni katman açılır. newIds: yeni öğelerin kimlikleri.
        /// </summary>
        public static JArray AddCopies(ProjectDocument doc, IEnumerable<Copy> copies, List<string> newIds)
        {
            var cmds = new JArray();
            Dictionary<string, int> counters = ItemCopy.CountersOf(doc);
            int opened = 0;
            // Klipler ve yazılar efektlerden önce: projenin sonunu uzatırlar, efekt o sonun içinde başlayabilir
            var groups = copies.GroupBy(c => c.TrackId)
                .Select(g => new { Items = g.ToList(), Track = doc.Tracks.FirstOrDefault(t => t.Id == g.Key && t.Kind == g.First().TrackKind) })
                .OrderBy(g => g.Track == null ? int.MaxValue : doc.Tracks.IndexOf(g.Track)).ToList();
            var place = new Dictionary<Copy, string>();
            foreach (var g in groups)
            {
                string track;
                if (g.Track != null && TimelineLayers.Fits(g.Track, g.Items.Select(InfoOf), 0, new string[0])) track = g.Track.Id;
                else
                {
                    int index = g.Track == null ? -1 : doc.Tracks.IndexOf(g.Track) + 1 + opened;
                    track = AppendNewTrack(cmds, g.Items[0].TrackKind, index, NewLayer + opened);
                    opened++;
                }
                foreach (Copy c in g.Items) place[c] = track;
            }
            foreach (Copy c in groups.SelectMany(g => g.Items).OrderBy(c => c.Effect != null ? 1 : 0))
            {
                if (c.Effect != null) ItemCopy.AppendEffectPaste(cmds, c.Effect, place[c], c.Start, counters, newIds);
                else if (c.Clip != null) ItemCopy.AppendClipPaste(cmds, c.Clip, place[c], c.Start, counters, newIds);
                else ItemCopy.AppendTextPaste(cmds, c.Text, place[c], c.Start, counters, newIds);
            }
            return cmds;
        }

        private static ItemInfo InfoOf(Copy c) { return new ItemInfo { Start = c.Start, Length = c.Length, Effect = c.Effect }; }
    }
}
