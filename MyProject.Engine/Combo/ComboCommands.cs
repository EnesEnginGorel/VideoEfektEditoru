using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G89 placeCombo: kombo içeriğini (ComboContent) zaman çizgisine koyar. Öğeler panodaki yapıştırmayla AYNI kuruculardan (ItemCopy) geçer.
    /// Kurallar: zamanlar hiç kaymaz; var olan hiçbir şeyin üstüne yazılmaz (yer doluysa boş ize, yoksa yeni ize); katman sırası (yazı efektin altında mı
    /// üstünde mi) korunur; öğeler tek grup olur; atomik ve TEK geri al adımı.
    /// </summary>
    internal static class ComboCommands
    {
        public static void PlaceCombo(CommandContext c, JObject a, string p)
        {
            long at = CommandContext.Long(a, "atMs");
            int? packId = a["sourcePackId"] != null ? (int?)CommandContext.Long(a, "sourcePackId") : null;
            string label = a["label"] != null && ((string)a["label"]).Length > 0 ? (string)a["label"] : null;

            ComboParseResult parsed = ComboContent.Parse((JObject)a["content"]);
            foreach (string w in parsed.Warnings) c.Warnings.Add(w);
            if (!parsed.Ok)
            {
                foreach (EngineError e in parsed.Errors) c.Err(e.Code, e.MessageText, e.HintText, p + "." + e.Path);
                return;
            }
            ProjectDocument combo = parsed.Document;

            // Artık bulunmayan (silinmiş) efektler atlanır, kalanı bırakılır; kullanıcı hangisinin eksik olduğunu görür
            foreach (Track t in combo.Tracks)
                foreach (EffectItem e in t.Items.Where(x => c.Effects.Resolve(x.Effect) == null).ToList())
                {
                    t.Items.Remove(e);
                    c.Warnings.Add(Msg.T("engine.combo.effectGone", "'{0}' efekti artık yok; kombonun bu parçası atlandı.", e.Effect));
                }
            combo.Tracks.RemoveAll(t => t.Items.Count == 0 && t.Clips.Count == 0 && t.Texts.Count == 0);
            if (combo.Tracks.Count == 0)
            {
                c.Err(ErrorCodes.UnknownEffect, Msg.T("engine.combo.allGone", "Kombonun kullandığı efektlerin hiçbiri artık yok; bırakılacak bir şey kalmadı."), Msg.T("engine.combo.allGoneHint", "silinen efektleri geri ekleyin ya da başka bir kombo seçin"), p + ".content");
                return;
            }

            if (!EffectCommands.CheckInsideMedia(c, at, p + ".atMs", "atMs")) return;   // kombodaki yazı projeyi uzatıp denetimi aşmasın

            Dictionary<Track, Track> target = MapLanes(c.Doc, combo, at, a["layer"] != null);
            int createdBefore = c.Created.Count;
            var ids = new List<string>();
            // Önce yazı ve sesler: efektin başlayabileceği son an onların bitişine göre de hesaplanır
            foreach (Track lane in combo.Tracks)
            {
                foreach (TextItem x in lane.Texts)
                {
                    var cmds = new JArray();
                    ItemCopy.AppendTextPaste(cmds, x, target[lane].Id, at + x.StartMs, ItemCopy.CountersOf(c.Doc), ids);
                    if (!RunAll(c, cmds, p)) return;
                }
                foreach (ClipItem clip in lane.Clips)
                {
                    MediaRef media = SfxCommands.EnsureMedia(c, combo.FindMedia(clip.Media).Synth, p);
                    if (media == null) return;
                    clip.Media = media.Id;
                    var cmds = new JArray();
                    ItemCopy.AppendClipPaste(cmds, clip, target[lane].Id, at + clip.StartMs, ItemCopy.CountersOf(c.Doc), ids);
                    if (!RunAll(c, cmds, p)) return;
                }
            }
            foreach (Track lane in combo.Tracks)
                foreach (EffectItem e in lane.Items)
                {
                    if (!EffectCommands.CheckInsideMedia(c, at + e.StartMs, p + ".atMs", "atMs")) return;
                    PlaceEffect(c, e, target[lane], at + e.StartMs, packId, p, ids);
                }
            if (ids.Count == 0)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.Concat(Msg.T("engine.combo.nothingPlaced", "Kombonun hiçbir parçası bırakılamadı."), " ", Msg.Join(" ", c.Warnings.Items)), null, p + ".content");
                return;
            }

            c.Created.RemoveRange(createdBefore, c.Created.Count - createdBefore);   // ara ürünler (medya, iz) değil, yalnız kombonun öğeleri
            c.Created.AddRange(ids);
            c.Doc.Groups.Add(new ItemGroup { Id = c.Doc.NextId("gr"), Label = label, Items = ids, SourcePackId = packId });
            c.HistorySummary = label != null
                ? Msg.T("engine.history.nameAtSeconds", "{0} {1} sn'de", label, Msg.Dec(at / 1000.0, "0.0##"))
                : Msg.T("engine.history.atSeconds", "{0} sn'de", Msg.Dec(at / 1000.0, "0.0##"));
        }

        /// <summary>
        /// Efekti ekler. Efektin kodu kombo kaydedildikten sonra değiştiyse (parametre kalkmış, aralık daralmış) yalnız bu parça atlanır ve nedeni uyarı olur.
        /// </summary>
        private static void PlaceEffect(CommandContext c, EffectItem e, Track track, long start, int? packId, string p, List<string> ids)
        {
            int errors = c.Errors.Count;
            var mine = new List<string>();
            var cmds = new JArray();
            ItemCopy.AppendEffectPaste(cmds, e, track.Id, start, ItemCopy.CountersOf(c.Doc), mine);
            if (RunAll(c, cmds, p))
            {
                track.Items.First(x => x.Id == mine[0]).SourcePackId = packId;
                ids.AddRange(mine);
                return;
            }
            EngineError why = c.Errors[errors];
            c.Errors.RemoveRange(errors, c.Errors.Count - errors);
            track.Items.RemoveAll(x => x.Id == mine[0]);
            c.Warnings.Add(Msg.T("engine.combo.effectChanged", "'{0}' efekti kombo kaydedildikten sonra değişmiş; bu parça atlandı: {1}", e.Effect, why.MessageText));
        }

        private static bool RunAll(CommandContext c, JArray commands, string p)
        {
            foreach (JToken cmd in commands)
                if (!SfxCommands.Run(c, (string)cmd["command"], (JObject)cmd["args"], p)) return false;
            return true;
        }

        // ---------------------------------------------------------------- Katman → iz

        /// <summary>
        /// Kombonun her katmanına projede bir iz seçer (gerekirse yeni iz açar). Görüntü katmanlarının sırası korunur: önce ilk efekt katmanı projenin
        /// efekt izine oturur, üstündeki katmanlar onun üstünde, altındakiler onun altında yer arar. Ses katmanının sırası önemsizdir.
        /// free ("layer":"free", G94): efektler de var olanlarla binmez; ilk efekt katmanı videoların üstünde, yazının altında yer arar.
        /// </summary>
        private static Dictionary<Track, Track> MapLanes(ProjectDocument doc, ProjectDocument combo, long at, bool free)
        {
            var map = new Dictionary<Track, Track>();
            foreach (Track lane in combo.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind))
                map[lane] = doc.Tracks.FirstOrDefault(t => LayerPicker.Usable(t, lane, at, free) && !t.Muted && !map.ContainsValue(t)) ?? LayerPicker.NewTrack(doc, lane.Kind, doc.Tracks.Count);

            List<Track> visual = combo.Tracks.Where(t => t.Kind != ProjectDocument.AudioKind).ToList();
            if (visual.Count == 0) return map;
            int anchor = Math.Max(0, visual.FindIndex(t => t.Kind == ProjectDocument.EffectsKind));
            bool created;
            map[visual[anchor]] = free && visual[anchor].Kind == ProjectDocument.EffectsKind
                ? LayerPicker.FreeEffectsTrack(doc, visual[anchor], at, out created)
                : doc.Tracks.FirstOrDefault(t => LayerPicker.Usable(t, visual[anchor], at, free)) ?? LayerPicker.NewTrack(doc, visual[anchor].Kind, doc.Tracks.Count);
            for (int i = anchor + 1; i < visual.Count; i++)
            {
                int below = doc.Tracks.IndexOf(map[visual[i - 1]]);
                map[visual[i]] = doc.Tracks.Skip(below + 1).FirstOrDefault(t => LayerPicker.Usable(t, visual[i], at, free)) ?? LayerPicker.NewTrack(doc, visual[i].Kind, doc.Tracks.Count);
            }
            for (int i = anchor - 1; i >= 0; i--)
            {
                int above = doc.Tracks.IndexOf(map[visual[i + 1]]);
                map[visual[i]] = doc.Tracks.Take(above).LastOrDefault(t => LayerPicker.Usable(t, visual[i], at, free)) ?? LayerPicker.NewTrack(doc, visual[i].Kind, above);
            }
            return map;
        }
    }
}
