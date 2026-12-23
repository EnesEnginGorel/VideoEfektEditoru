using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G101: hareket bulanıklığı alanı ve komutu (çizimi RenderSandbox G101'de).
    internal static partial class Program
    {
        private static EditorSession G101Session()
        {
            ProjectDocument doc;
            var errors = new List<EngineError>();
            if (!ProjectDocument.TryCreateVideoless(null, 1920, 1080, "30/1", 5000, out doc, errors)) throw new InvalidOperationException(string.Join("; ", errors));
            var s = new EditorSession(doc, G45Effects, null, 1);
            G94Ok(s, "addMedia", "{\"path\":\"C:\\\\yok\\\\a.png\",\"kind\":\"image\",\"width\":1080,\"height\":1920}");
            G94Ok(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0,\"durationMs\":2000}");
            G94Ok(s, "addText", "{\"text\":\"HIZ\",\"startMs\":0,\"durationMs\":2000}");
            return s;
        }

        private static ProjectDocument G101Reopen(ProjectDocument doc)
        {
            ProjectLoadResult r = ProjectDocument.Parse(doc.ToJson());
            if (r.Document == null) throw new InvalidOperationException(string.Join("; ", r.Errors));
            return r.Document;
        }

        private static void T_G101()
        {
            G101_MotionBlur();
            G101_Anchor();
            G101_Keyframes();
        }

        private static void G101_MotionBlur()
        {
            Section("G101 setMotionBlur: proje varsayılanı, öğenin kendi değeri, kopya");
            EditorSession s = G101Session();
            string plain = s.Document.ToJson();
            Check("alan verilmeden belgeye yazılmaz", !plain.Contains("motionBlur"));
            G94Ok(s, "setMotionBlur", "{\"amount\":0.5}");
            G94Ok(s, "setMotionBlur", "{\"id\":\"cl_1\",\"amount\":0}");
            G94Ok(s, "setMotionBlur", "{\"id\":\"tx_1\",\"amount\":1}");
            G94Ok(s, "setMotionBlur", "{\"id\":\"camera\",\"amount\":0.25}");
            ProjectDocument d = G101Reopen(s.Document);
            Check("kaydet-aç: proje 0,5, klip 0 (ezer), yazı 1, kamera 0,25", d.Canvas.MotionBlur == 0.5 && d.FindClip("cl_1").MotionBlur == 0 && d.FindText("tx_1").MotionBlur == 1
                && d.Camera.MotionBlur == 0.25 && d.ToJson() == s.Document.ToJson());
            string text = ProjectDescriber.Describe(s.Document, G45Effects);
            Check("describe değerleri gösterir", text.Contains("Hareket bulanıklığı (proje): 0.5") && text.Contains("hareketBulanıklığı=0") && text.Contains("hareketBulanıklığı=1"), text);

            // Bölünen ve kopyalanan klip/yazı değeri taşır
            G94Ok(s, "setMotionBlur", "{\"id\":\"cl_1\",\"amount\":0.7}");
            G94Ok(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":1000}");
            var cmds = new JArray();
            var ids = new List<string>();
            Dictionary<string, int> counters = ItemCopy.CountersOf(s.Document);
            G94Ok(s, "addTrack", "{\"kind\":\"video\"}");
            G94Ok(s, "addTrack", "{\"kind\":\"text\"}");
            ItemCopy.AppendClipPaste(cmds, s.Document.FindClip("cl_2"), s.Document.Tracks.Last(t => t.Kind == "video").Id, 0, counters, ids);
            ItemCopy.AppendTextPaste(cmds, s.Document.FindText("tx_1"), s.Document.Tracks.Last(t => t.Kind == "text").Id, 0, counters, ids);
            CommandResult r = s.ExecuteBatch(cmds);
            Check("splitAt ve kopya değeri taşır", r.Ok && s.Document.FindClip("cl_2").MotionBlur == 0.7 && s.Document.FindClip(ids[0]).MotionBlur == 0.7 && s.Document.FindText(ids[1]).MotionBlur == 1,
                string.Join("; ", r.Errors));

            G94Ok(s, "setMotionBlur", "{\"id\":\"cl_1\",\"inherit\":true}");
            Check("inherit öğenin değerini siler", s.Document.FindClip("cl_1").MotionBlur == null);
            EditorSession z = G101Session();
            G94Ok(z, "setMotionBlur", "{\"amount\":0.5}");
            G94Ok(z, "setMotionBlur", "{\"amount\":0}");
            Check("proje değeri 0 = eski belge", z.Document.ToJson() == plain);

            ExpectError(s, "bilerek-boz: aralık dışı", "setMotionBlur", "{\"amount\":1.5}", ErrorCodes.OutOfRange, "0..1", ".amount");
            ExpectError(s, "bilerek-boz: amount da inherit de yok", "setMotionBlur", "{\"id\":\"cl_1\"}", ErrorCodes.MissingArg, "amount", ".amount");
            ExpectError(s, "bilerek-boz: ikisi birden", "setMotionBlur", "{\"amount\":0.5,\"inherit\":true}", ErrorCodes.InvalidValue, "inherit", ".amount");
            ExpectError(s, "bilerek-boz: öğe yok", "setMotionBlur", "{\"id\":\"cl_99\",\"amount\":0.5}", ErrorCodes.NotFound, "cl_1", ".id");
            JObject bad = JObject.Parse(plain);
            bad["canvas"]["motionBlur"] = 3;
            Check("bilerek-boz: dosyada aralık dışı motionBlur → belge açılmaz, yolu yazar", ProjectDocument.Parse(bad.ToString()).Errors.Any(e => e.Path == "canvas.motionBlur" && e.Code == ErrorCodes.OutOfRange));
        }

        /// <summary>Klibin (u, v) noktasının ekrandaki yeri, tutamakların köşelerinden (kırpmasız klip).</summary>
        private static PointD G101Point(EditorSession s, double u, double v)
        {
            GizmoSet set = GizmoGeometry.For(G57bCtx(s), "cl_1");
            PointD[] c = Enumerable.Range(0, 4).Select(i => G57bHandle(set, HandleKind.ScaleCorner, i).Position).ToArray();
            return c[0] + (c[1] - c[0]) * u + (c[3] - c[0]) * v;
        }

        private static void G101_Anchor()
        {
            Section("G101 odak noktası (anchorX/anchorY) ve tuval tutamakları");
            EditorSession s = G101Session();
            string plain = s.Document.ToJson();
            G94Ok(s, "setTransform", "{\"id\":\"cl_1\",\"anchorX\":0.5,\"anchorY\":0.5}");
            Check("odak ortadayken belgeye yazılmaz", s.Document.ToJson() == plain);
            G94Ok(s, "setTransform", "{\"id\":\"cl_1\",\"anchorX\":0.25,\"anchorY\":0.2}");
            ProjectDocument d = G101Reopen(s.Document);
            Check("kaydet-aç odağı korur", d.FindClip("cl_1").Transform.AnchorX == 0.25 && d.FindClip("cl_1").Transform.AnchorY == 0.2 && d.ToJson() == s.Document.ToJson());

            PointD at = G101Point(s, 0.25, 0.2);
            bool fixedPoint = true;
            foreach (string t in new[] { "\"scale\":2.5", "\"rotationDeg\":40", "\"scale\":0.4,\"rotationDeg\":-75" })
            {
                G94Ok(s, "setTransform", "{\"id\":\"cl_1\"," + t + "}");
                PointD p = G101Point(s, 0.25, 0.2);
                fixedPoint &= G57bNear(p.X, at.X, 1e-6) && G57bNear(p.Y, at.Y, 1e-6);
            }
            Check("ölçek ve dönme değişirken odak yerinde", fixedPoint);
            G94Ok(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.8,\"rotationDeg\":30,\"flipH\":true}");
            PointD flipped = G101Point(s, 0.25, 0.2);
            G94Ok(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":1.6,\"rotationDeg\":10}");
            PointD flipped2 = G101Point(s, 0.25, 0.2);
            Check("aynalı klipte de odak yerinde", G57bNear(flipped.X, flipped2.X, 1e-6) && G57bNear(flipped.Y, flipped2.Y, 1e-6));

            // Sürükleme: taşımada klip imleç kadar gider; köşe çekilince karşı köşe, döndürünce odak yerinde kalır
            GizmoContext ctx = G57bCtx(s);
            ctx.SnapPx = 0;
            PointD c0 = G101Point(s, 0, 0), grab = G101Point(s, 0.5, 0.5);
            G57bDrag(s, ctx, "cl_1", HandleKind.Move, 0, new PointD(grab.X + 100, grab.Y - 50), GizmoModifiers.None, grab);
            PointD c1 = G101Point(s, 0, 0);
            Check("Taşı: klip imleç kadar gider", G57bNear(c1.X - c0.X, 100, 1e-6) && G57bNear(c1.Y - c0.Y, -50, 1e-6), (c1.X - c0.X) + ", " + (c1.Y - c0.Y));
            PointD opposite = G101Point(s, 0, 0), corner = G101Point(s, 1, 1);
            ctx = G57bCtx(s);
            G57bDrag(s, ctx, "cl_1", HandleKind.ScaleCorner, 2, opposite + (corner - opposite) * 0.5);
            PointD still = G101Point(s, 0, 0), half = G101Point(s, 1, 1);
            Check("Köşe: karşı köşe yerinde, tutulan köşe imleçte", G57bNear(still.X, opposite.X, 1e-6) && G57bNear(still.Y, opposite.Y, 1e-6)
                && G57bNear(half.X, (opposite.X + corner.X) / 2, 1e-6) && G57bNear(s.Document.FindClip("cl_1").Transform.Scale, 0.8, 1e-9));
            PointD pivot = G101Point(s, 0.25, 0.2);
            ctx = G57bCtx(s);
            PointD knob = G57bHandle(GizmoGeometry.For(ctx, "cl_1"), HandleKind.Rotate, 0).Position, arm = knob - pivot;
            double rot0 = s.Document.FindClip("cl_1").Transform.RotationDeg;
            G57bDrag(s, ctx, "cl_1", HandleKind.Rotate, 0, new PointD(pivot.X - arm.Y, pivot.Y + arm.X));   // topuzu odağın çevresinde 90° çevir
            PointD pivot2 = G101Point(s, 0.25, 0.2);
            Check("Döndür: odak yerinde, açı imleç kadar (90°)", G57bNear(pivot.X, pivot2.X, 1e-6) && G57bNear(pivot.Y, pivot2.Y, 1e-6)
                && G57bNear(s.Document.FindClip("cl_1").Transform.RotationDeg - rot0, 90, 1e-6), (s.Document.FindClip("cl_1").Transform.RotationDeg - rot0).ToString());

            var cmds = new JArray();
            var ids = new List<string>();
            Dictionary<string, int> counters = ItemCopy.CountersOf(s.Document);
            G94Ok(s, "addTrack", "{\"kind\":\"video\"}");
            ItemCopy.AppendClipPaste(cmds, s.Document.FindClip("cl_1"), s.Document.Tracks.Last(t => t.Kind == "video").Id, 0, counters, ids);
            Check("kopya odağı taşır", s.ExecuteBatch(cmds).Ok && s.Document.FindClip(ids[0]).Transform.AnchorY == 0.2);
            G94Ok(s, "fitClip", "{\"id\":\"cl_1\",\"mode\":\"fill\"}");
            Check("fitClip odağı ortaya alır", s.Document.FindClip("cl_1").Transform.AnchorX == 0.5 && s.Document.FindClip("cl_1").Transform.AnchorY == 0.5);

            ExpectError(s, "bilerek-boz: odak aralık dışı", "setTransform", "{\"id\":\"cl_1\",\"anchorX\":1.2}", ErrorCodes.OutOfRange, "0..1", ".anchorX");
            ExpectError(s, "bilerek-boz: yazıda odak yok", "setTransform", "{\"id\":\"tx_1\",\"anchorX\":0.2}", ErrorCodes.InvalidValue, "scale", ".anchorX");
        }

        private static void G101_Keyframes()
        {
            Section("G101 setKeyframes: tek komutta birçok anahtar");
            const string keys = "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.scale\",\"tMs\":0,\"v\":1.4,\"ease\":\"outExpo\"},{\"path\":\"transform.scale\",\"tMs\":300,\"v\":1},"
                + "{\"path\":\"transform.x\",\"tMs\":0,\"v\":0.2},{\"path\":\"transform.x\",\"tMs\":200,\"v\":0.5,\"ease\":\"cubic-bezier(0.2, 0, 0, 1)\"}]}";
            EditorSession s = G101Session(), one = G101Session();
            string plain = s.Document.ToJson();
            int steps = s.History.Count;
            CommandResult r = G94Ok(s, "setKeyframes", keys);
            foreach (JToken k in (JArray)JObject.Parse(keys)["keys"])
            {
                var a = (JObject)k.DeepClone();
                a["id"] = "cl_1";
                G94Ok(one, "setKeyframe", a);
            }
            Check("sonuç tek tek setKeyframe ile aynı", s.Document.ToJson() == one.Document.ToJson());
            Check("tek geri al adımı, geçmişte anahtar sayısı", s.History.Count == steps + 1 && s.History.Last().Summary == "cl_1 4 anahtar", s.History.Last().Label);
            s.Undo();
            Check("geri al hepsini kaldırır", s.Document.ToJson() == plain);

            ExpectError(s, "bilerek-boz: bir anahtar hatalıysa hiçbiri yazılmaz", "setKeyframes",
                "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.scale\",\"tMs\":0,\"v\":1.4},{\"path\":\"transform.scale\",\"tMs\":100,\"v\":99}]}", ErrorCodes.OutOfRange, "0.01..20", ".keys[1].v");
            ExpectError(s, "bilerek-boz: yanlış yol", "setKeyframes", "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.scal\",\"tMs\":0,\"v\":1}]}", ErrorCodes.UnknownPath, "transform.scale", ".keys[0].path");
            ExpectError(s, "bilerek-boz: yanlış eğri", "setKeyframes", "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.x\",\"tMs\":0,\"v\":0,\"ease\":\"outExp\"}]}", ErrorCodes.InvalidValue, "outExpo", ".keys[0].ease");
            ExpectError(s, "bilerek-boz: aynı anahtar iki kez", "setKeyframes", "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.x\",\"tMs\":5,\"v\":0},{\"path\":\"transform.x\",\"tMs\":5,\"v\":1}]}", ErrorCodes.InvalidValue, "bir anahtar", ".keys[1].tMs");
            ExpectError(s, "bilerek-boz: öğe yok", "setKeyframes", "{\"id\":\"cl_9\",\"keys\":[{\"path\":\"transform.x\",\"tMs\":0,\"v\":0}]}", ErrorCodes.NotFound, "cl_1", "args.id");
            ExpectError(s, "bilerek-boz: boş liste", "setKeyframes", "{\"id\":\"cl_1\",\"keys\":[]}", ErrorCodes.OutOfRange, null, ".keys");
            r = Run(s, "setKeyframes", "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.x\",\"tMs\":0,\"v\":9},{\"path\":\"transform.y\",\"tMs\":0,\"v\":9}]}");
            Check("bütün hatalar birlikte bildirilir", r.Errors.Count == 2, r.Errors.Count.ToString());
            G94Ok(s, "setTrack", new JObject { ["id"] = s.Document.Tracks.First(t => t.Clips.Count > 0).Id, ["locked"] = true });
            ExpectError(s, "bilerek-boz: kilitli iz", "setKeyframes", "{\"id\":\"cl_1\",\"keys\":[{\"path\":\"transform.x\",\"tMs\":0,\"v\":0}]}", ErrorCodes.TrackLocked, "locked");
        }
    }
}
