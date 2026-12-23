using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G43-c: iz kilidi. Kilitli izdeki bir öğeyi DEĞİŞTİREN her komut (taşı, kırp, böl, sil, ayar, keyframe, yazı…) TRACK_LOCKED ile reddedilir;
    /// okuma ve seçim serbesttir. Tek yerde denetlenir (komutların hiçbiri kendi başına bilmez): EditorSession her komuttan önce Check'i çağırır.
    /// İz ayarı komutları (setTrack, moveTrack, removeTrack, addTrack), tuval/medya/işaret komutları ve kamera denetlenmez.
    /// </summary>
    internal static class TrackLock
    {
        private static readonly HashSet<string> Exempt = new HashSet<string>(StringComparer.Ordinal)
        {
            "setTrack", "moveTrack", "removeTrack", "addTrack", "setCanvas", "setMedia", "addMedia", "removeMedia", "setTempo", "addMarker", "removeMarker", "groupItems", "ungroup"
        };

        public static void Check(ProjectDocument doc, string command, JObject args, IList<EngineError> errors, string argsPath)
        {
            if (Exempt.Contains(command)) return;
            var seen = new List<Track>();

            // 1) komutun dokunduğu mevcut öğe(ler): id (öğe ya da grup)
            string idArg = command == "placeOnBeats" ? "replaceGroup" : "id";   // G95: yeniden dizme grubun parçalarını kaldırır
            string id = args[idArg] != null && args[idArg].Type == JTokenType.String ? (string)args[idArg] : null;
            if (id != null)
            {
                ItemGroup g = doc.Groups.FirstOrDefault(x => x.Id == id);
                IEnumerable<string> ids = g != null ? (IEnumerable<string>)g.Items : new[] { id };
                foreach (string one in ids)
                {
                    Track t = TrackOf(doc, one);
                    if (t != null && !seen.Contains(t)) seen.Add(t);
                }
            }
            // 1a) moveToLayer ids:[…] (öğe ya da grup). Öteki 'ids' alan komutlar (alignToBeats…) kendi alt komutlarında denetlenir: davranışları değişmesin
            if (command == "moveToLayer" && args["ids"] is JArray)
                foreach (string given in ((JArray)args["ids"]).Where(x => x.Type == JTokenType.String).Select(x => (string)x))
                {
                    ItemGroup g = doc.FindGroup(given);
                    foreach (string one in g != null ? g.Items : new List<string> { given })
                    {
                        Track t = TrackOf(doc, one);
                        if (t != null && !seen.Contains(t)) seen.Add(t);
                    }
                }
            // 1b) addEffect clip:"cl_1" → klibin izi
            if (args["clip"] != null && args["clip"].Type == JTokenType.String)
            {
                Track ct = TrackOf(doc, (string)args["clip"]);
                if (ct != null && !seen.Contains(ct)) seen.Add(ct);
            }
            // 2) hedef iz (addClip/addText/addEffect/moveClip... 'track')
            if (args["track"] != null && args["track"].Type == JTokenType.String)
            {
                Track t = doc.FindTrack((string)args["track"]);
                if (t != null && !seen.Contains(t)) seen.Add(t);
            }
            else if ((command == "addEffect" || command == "placePack") && args["clip"] == null && args["layer"] == null)   // G94: "layer":"free" kilitli izi kendisi atlar
            {
                Track fx = doc.EffectsTrack;
                if (fx != null && !seen.Contains(fx)) seen.Add(fx);
            }
            foreach (Track t in seen)
                if (t.Locked)
                    errors.Add(new EngineError(ErrorCodes.TrackLocked, Msg.T("engine.generator.trackIsLockedCannotChangeIt", "'{0}' izi kilitli: '{1}' onu değiştiremez.", t.Id, command),
                        Msg.T("engine.generator.unlockItFirstCommandSettrackArgs", "önce kilidi açın: {{\"command\":\"setTrack\",\"args\":{{\"id\":\"{0}\",\"locked\":false}}}}", t.Id), argsPath));
        }

        /// <summary>Öğenin (efekt, klip, yazı ya da klip içi efekt) bulunduğu iz; yoksa null.</summary>
        private static Track TrackOf(ProjectDocument doc, string id)
        {
            foreach (Track t in doc.Tracks)
            {
                if (t.Items.Any(x => x.Id == id)) return t;
                if (t.Texts.Any(x => x.Id == id)) return t;
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Id == id) return t;
                    if (c.Effects != null && c.Effects.Any(e => e.Id == id)) return t;
                }
            }
            return null;
        }
    }
}
