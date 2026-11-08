using System;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G43-c: iz kilidi (locked) ve gizleme (hidden): setTrack, JSON, TRACK_LOCKED.
    internal static partial class Program
    {
        private static void T_G43c_Commands()
        {
            Section("G43-c) setTrack locked/hidden + TRACK_LOCKED");
            ClipItem c;
            EditorSession s = G43bSession(out c);
            Track vt;
            s.Document.FindClip("cl_1", out vt);
            Run(s, "addText", "{\"text\":\"Merhaba\",\"startMs\":0,\"durationMs\":1000}");
            string beforeJson = s.Document.ToJson();
            Check("eski proje: locked/hidden alanı JSON'da YOK (bayt bayt aynı kalır)", !beforeJson.Contains("\"locked\"") && !beforeJson.Contains("\"hidden\""));

            CommandResult r = Run(s, "setTrack", "{\"id\":\"" + vt.Id + "\",\"locked\":true,\"hidden\":true}");
            Check("setTrack locked+hidden kabul edildi", r.Ok && s.Document.FindTrack(vt.Id).Locked && s.Document.FindTrack(vt.Id).Hidden);
            Check("JSON'a yalnız true iken yazıldı ve gidiş-dönüşte korunur", s.Document.ToJson().Contains("\"locked\": true") && ProjectDocument.Parse(s.Document.ToJson()).Document.FindTrack(vt.Id).Locked);
            s.Undo();
            Check("geri al: ikisi de false, JSON eski haliyle aynı", !s.Document.FindTrack(vt.Id).Locked && s.Document.ToJson() == beforeJson);
            Run(s, "setTrack", "{\"id\":\"" + vt.Id + "\",\"locked\":true}");

            string[][] bad =
            {
                new[] { "moveClip", "{\"id\":\"cl_1\",\"startMs\":4000}" },
                new[] { "trimClip", "{\"id\":\"cl_1\",\"outMs\":5000}" },
                new[] { "splitAt", "{\"id\":\"cl_1\",\"atMs\":4000}" },
                new[] { "removeItem", "{\"id\":\"cl_1\"}" },
                new[] { "setClip", "{\"id\":\"cl_1\",\"volume\":0.5}" },
                new[] { "setTransform", "{\"id\":\"cl_1\",\"scale\":0.5}" },
                new[] { "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.4}" },
                new[] { "addClip", "{\"media\":\"md_1\",\"track\":\"" + vt.Id + "\",\"startMs\":20000}" }
            };
            foreach (string[] b in bad)
                ExpectError(s, "TRACK_LOCKED: " + b[0], b[0], b[1], ErrorCodes.TrackLocked, "locked");
            Check("reddedilen komutlar belgeyi DEĞİŞTİRMEDİ", s.Document.FindClip("cl_1").StartMs == 2000 && s.Document.Tracks.SelectMany(t => t.Clips).Count() == 1);
            CommandResult batch = s.ExecuteBatch(JArray.Parse("[{\"command\":\"addMarker\",\"args\":{\"atMs\":100}},{\"command\":\"moveClip\",\"args\":{\"id\":\"cl_1\",\"startMs\":3000}}]"));
            Check("Batch ortasında kilitli izi değiştiren komut → bütün Batch geri döner (işaret de eklenmedi)", !batch.Ok && s.Document.Markers.Count == 0);

            Check("kilitli izde ses ayarı ve işaret serbest", Run(s, "addMarker", "{\"atMs\":100}").Ok && Run(s, "setTrack", "{\"id\":\"" + vt.Id + "\",\"muted\":true}").Ok);
            Run(s, "setTrack", "{\"id\":\"" + vt.Id + "\",\"muted\":false}");
            Check("bilerek-boz: kilitsiz izde aynı komut GEÇER", Run(s, "setTrack", "{\"id\":\"" + vt.Id + "\",\"locked\":false}").Ok && Run(s, "moveClip", "{\"id\":\"cl_1\",\"startMs\":4000}").Ok);

            string fxTrack = s.Document.EffectsTrack.Id;
            Run(s, "setTrack", "{\"id\":\"" + fxTrack + "\",\"locked\":true}");
            ExpectError(s, "kilitli efekt izine addEffect reddedilir", "addEffect", "{\"effect\":\"shake\",\"startMs\":0}", ErrorCodes.TrackLocked, "locked");
            Run(s, "setTrack", "{\"id\":\"" + fxTrack + "\",\"locked\":false}");
            Check("kilit açılınca addEffect geçer", Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":0}").Ok);

            string audio = Run(s, "addTrack", "{\"kind\":\"audio\"}").CreatedIds[0];
            ExpectError(s, "bilerek-boz: ses izi gizlenemez", "setTrack", "{\"id\":\"" + audio + "\",\"hidden\":true}", ErrorCodes.InvalidValue, "muted");
            Check("ses izi kilitlenebilir", Run(s, "setTrack", "{\"id\":\"" + audio + "\",\"locked\":true}").Ok);
            Check("yazı izi gizlenebilir", Run(s, "setTrack", "{\"id\":\"" + s.Document.Tracks.First(t => t.Kind == ProjectDocument.TextKind).Id + "\",\"hidden\":true}").Ok);
            Check("belge JSON gidiş-dönüşü bozulmadı", ProjectDocument.Parse(s.Document.ToJson()).Success);
        }
    }
}
