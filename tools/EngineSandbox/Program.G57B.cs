using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G57-B: tuvalde tut-sürükle (Engine\Gizmo), keyframe değer düzenleme kuralı, applyAnimation, fitClip, karışım modu alanı.
    internal static partial class Program
    {
        private static readonly BuiltInEffectSource G57bEffects = new BuiltInEffectSource();

        /// <summary>1920×1080 tuval, mw×mh videolu tek klip (cl_1, 0–10000 ms). Medya dosyası gerekmez (komutlar yalnız belgeyi değiştirir).</summary>
        private static EditorSession G57bSession(int mw = 1920, int mh = 1080)
        {
            EditorSession s = NewSession();
            Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":10000,\"width\":" + mw + ",\"height\":" + mh + "}");
            Run(s, "setCanvas", "{\"width\":1920,\"height\":1080}");
            CommandResult r = Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
            if (!r.Ok) throw new InvalidOperationException("addClip: " + string.Join(" | ", r.Errors.Select(e => e.ToString())));
            return s;
        }

        private static GizmoContext G57bCtx(EditorSession s, long ms = 0, GizmoMode mode = GizmoMode.Transform, bool auto = false)
        {
            return new GizmoContext
            {
                Doc = s.Document, Effects = G57bEffects, CanvasW = s.Document.Canvas.Width, CanvasH = s.Document.Canvas.Height,
                Ms = ms, Mode = mode, AutoKeyframe = auto, CanvasPerViewPx = 1.0
            };
        }

        private static GizmoHandle G57bHandle(GizmoSet set, HandleKind kind, int index = 0)
        {
            return set.Handles.First(h => h.Kind == kind && h.Index == index);
        }

        /// <summary>Tutamağı tut → 'to'ya sürükle → komutları ExecuteGesture ile uygula. startAt: gövde tutamağında tutulan nokta (yoksa tutamağın yeri).</summary>
        private static GizmoEdit G57bDrag(EditorSession s, GizmoContext ctx, string id, HandleKind kind, int index, PointD to, GizmoModifiers mods = GizmoModifiers.None, PointD? startAt = null, string gesture = "g1")
        {
            GizmoSet set = GizmoGeometry.For(ctx, id);
            GizmoHandle h = G57bHandle(set, kind, index);
            PointD start = startAt ?? h.Position;
            GizmoDrag d = GizmoDrag.Begin(ctx, set, h, start);
            GizmoEdit edit = d.Update(s.Document, to, mods);
            if (edit.Commands.Count > 0) s.ExecuteGesture(gesture, edit.Commands);
            return edit;
        }

        private static bool G57bNear(double a, double b, double tol = 1e-6) { return Math.Abs(a - b) <= tol; }

        private static double G57bVal(EditorSession s, string id, string path, long local = 0)
        {
            return Animatable.ValueAt(s.Document.FindAnimatable(id), path, local);
        }

        private static void T_G57B_Commands()
        {
            Section("G57-B) gizmo: tutamak konumları");
            {
                EditorSession s = G57bSession();
                GizmoSet set = GizmoGeometry.For(G57bCtx(s), "cl_1");
                Check("klip seçili: gövde + 4 köşe + döndürme topuzu = 6 tutamak", set != null && set.Handles.Count == 6, set == null ? "set yok" : set.Handles.Count.ToString());
                Check("köşeler tuval köşelerinde (0,0)(1920,0)(1920,1080)(0,1080)",
                    G57bNear(G57bHandle(set, HandleKind.ScaleCorner, 0).Position.X, 0) && G57bNear(G57bHandle(set, HandleKind.ScaleCorner, 2).Position.X, 1920) &&
                    G57bNear(G57bHandle(set, HandleKind.ScaleCorner, 2).Position.Y, 1080) && G57bNear(G57bHandle(set, HandleKind.ScaleCorner, 3).Position.Y, 1080));
                GizmoHandle knob = G57bHandle(set, HandleKind.Rotate);
                Check("döndürme topuzu kutunun üstünde, ortada; tuvali kaplayan kutuda tuval dışına en çok 8 px taşar (960, −8)", G57bNear(knob.Position.X, 960) && G57bNear(knob.Position.Y, -8));
                Check("klip dışındaki an: set yok (klip 0–10000 ms)", GizmoGeometry.For(G57bCtx(s, 10000), "cl_1") == null);
                Check("olmayan öğe için set yok", GizmoGeometry.For(G57bCtx(s), "cl_99") == null);
            }

            Section("G57-B) gizmo: taşı / ölçekle / döndür / kırp (sayıyla)");
            {
                EditorSession s = G57bSession();
                GizmoEdit e = G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.Move, 0, new PointD(1060, 590), GizmoModifiers.Alt, new PointD(960, 540));
                Check("taşı (Alt = yapışma kapalı): x = (960+100)/1920, y = (540+50)/1080", G57bNear(G57bVal(s, "cl_1", "transform.x"), 1060 / 1920.0) && G57bNear(G57bVal(s, "cl_1", "transform.y"), 590 / 1080.0),
                    G57bVal(s, "cl_1", "transform.x") + " " + G57bVal(s, "cl_1", "transform.y"));
                Check("taşı: komut = tek setTransform", e.Commands.Count == 1 && (string)e.Commands[0]["command"] == "setTransform");
            }
            {
                EditorSession s = G57bSession();
                GizmoEdit e = G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.Move, 0, new PointD(963, 538), GizmoModifiers.None, new PointD(960, 540));
                Check("yapışma: merkeze 3 px yakın bırakılan klip tuval merkezine oturur (x=0,5 y=0,5) ve kılavuz çizgileri döner",
                    G57bNear(G57bVal(s, "cl_1", "transform.x"), 0.5) && G57bNear(G57bVal(s, "cl_1", "transform.y"), 0.5) && e.Guides.Count >= 2, e.Guides.Count.ToString());
                EditorSession s2 = G57bSession();
                G57bDrag(s2, G57bCtx(s2), "cl_1", HandleKind.Move, 0, new PointD(963, 538), GizmoModifiers.Alt, new PointD(960, 540));
                Check("bilerek-boz: Alt basılıyken yapışma yok (x = 0,5 + 3/1920)", G57bNear(G57bVal(s2, "cl_1", "transform.x"), 0.5 + 3 / 1920.0));
                EditorSession s3 = G57bSession();
                GizmoEdit far = G57bDrag(s3, G57bCtx(s3), "cl_1", HandleKind.Move, 0, new PointD(960 + 40, 540 + 40), GizmoModifiers.None, new PointD(960, 540));
                Check("bilerek-boz: eşiğin (6 px) dışındaki bırakışta yapışma yok", G57bNear(G57bVal(s3, "cl_1", "transform.x"), 1000 / 1920.0) && far.Guides.Count == 0);
            }
            {
                // başka katmanın kenarına yapışma: ikinci klip sağa kaymış (x 0.75, scale 0.25 → sol kenarı 1440+... )
                EditorSession s = G57bSession();
                Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
                string other = s.Document.Tracks.SelectMany(t => t.Clips).Last().Id;
                Run(s, "setTransform", "{\"id\":\"" + other + "\",\"scale\":0.5,\"x\":0.75,\"y\":0.5}");   // kutu 960 geniş: 960…1920 arası, sol kenar 960, merkez 1440
                // cl_1 (scale 0.25) sol-merkez-sağ: kenar çizgileri; kutu sol kenarı 240+dx; sağ kenarı 720+dx hedef 960 (öteki katmanın sol kenarı)
                Run(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.25,\"x\":0.25,\"y\":0.2}");
                // cl_1: genişlik 480, merkez 480 → sağ kenar 720. 'other' sol kenarı 960 (ve tuvalin 960=yarı çizgisi aynı yer). dx=+237 → sağ 957 → 960'a yapışmalı (d=3)
                GizmoEdit e = G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.Move, 0, new PointD(480 + 237, 216), GizmoModifiers.None, new PointD(480, 216));
                Check("yapışma: kenar, öteki katmanın sol kenarına (960) oturur → x = (480+240)/1920", G57bNear(G57bVal(s, "cl_1", "transform.x"), 720 / 1920.0), G57bVal(s, "cl_1", "transform.x").ToString());
            }
            {
                EditorSession s = G57bSession();
                G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.ScaleCorner, 2, new PointD(1440, 810));
                Check("ölçekle: sağ-alt köşe (1440,810)'a → scale 0,75; karşı köşe (sol-üst) sabit → x = y = 0,375",
                    G57bNear(G57bVal(s, "cl_1", "transform.scale"), 0.75) && G57bNear(G57bVal(s, "cl_1", "transform.x"), 0.375) && G57bNear(G57bVal(s, "cl_1", "transform.y"), 0.375));
                GizmoSet set = GizmoGeometry.For(G57bCtx(s), "cl_1");
                Check("ölçeklemeden sonra sol-üst köşe hâlâ (0,0)", G57bNear(G57bHandle(set, HandleKind.ScaleCorner, 0).Position.X, 0, 1e-6) && G57bNear(G57bHandle(set, HandleKind.ScaleCorner, 0).Position.Y, 0, 1e-6));
            }
            {
                EditorSession s = G57bSession();
                PointD c = new PointD(960, 540);
                double a = 30 * Math.PI / 180;
                G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.Rotate, 0, new PointD(c.X + Math.Sin(a) * 300, c.Y - Math.Cos(a) * 300));
                Check("döndür: topuz 30° saat yönüne → rotationDeg 30", G57bNear(G57bVal(s, "cl_1", "transform.rotationDeg"), 30), G57bVal(s, "cl_1", "transform.rotationDeg").ToString());
                EditorSession s2 = G57bSession();
                double b = 37 * Math.PI / 180;
                G57bDrag(s2, G57bCtx(s2), "cl_1", HandleKind.Rotate, 0, new PointD(c.X + Math.Sin(b) * 300, c.Y - Math.Cos(b) * 300), GizmoModifiers.Shift);
                Check("döndür + Shift: 37° → 15° adıma yuvarlanır = 30", G57bNear(G57bVal(s2, "cl_1", "transform.rotationDeg"), 30));
                EditorSession s3 = G57bSession();
                double d = 38 * Math.PI / 180;
                G57bDrag(s3, G57bCtx(s3), "cl_1", HandleKind.Rotate, 0, new PointD(c.X + Math.Sin(d) * 300, c.Y - Math.Cos(d) * 300), GizmoModifiers.Shift);
                Check("döndür + Shift: 38° → 45", G57bNear(G57bVal(s3, "cl_1", "transform.rotationDeg"), 45));
                // yakalama ofseti zıplatmaz: klip 100° dönmüşken topuzu yakalayıp kıpırdatmadan bırak → değer aynı
                EditorSession s4 = G57bSession();
                Run(s4, "setTransform", "{\"id\":\"cl_1\",\"rotationDeg\":100}");
                GizmoSet set4 = GizmoGeometry.For(G57bCtx(s4), "cl_1");
                GizmoEdit none = G57bDrag(s4, G57bCtx(s4), "cl_1", HandleKind.Rotate, 0, G57bHandle(set4, HandleKind.Rotate).Position);
                Check("döndür: topuzu kıpırdatmadan bırakmak dönmeyi değiştirmez (100)", G57bNear(G57bVal(s4, "cl_1", "transform.rotationDeg"), 100));
            }
            {
                EditorSession s = G57bSession();
                GizmoContext ctx = G57bCtx(s, 0, GizmoMode.Crop);
                GizmoSet set = GizmoGeometry.For(ctx, "cl_1");
                Check("kırp kipi: 4 kenar tutamağı var, köşe/topuz yok", set.Handles.Count(h => h.Kind == HandleKind.CropEdge) == 4 && !set.Handles.Any(h => h.Kind == HandleKind.ScaleCorner || h.Kind == HandleKind.Rotate));
                G57bDrag(s, ctx, "cl_1", HandleKind.CropEdge, 0, new PointD(384, 540), GizmoModifiers.None, null, "gc1");
                G57bDrag(s, G57bCtx(s, 0, GizmoMode.Crop), "cl_1", HandleKind.CropEdge, 2, new PointD(1728, 540), GizmoModifiers.None, null, "gc2");
                Check("kırp: sol kenar u=0,2 → crop.l 0,2; sağ kenar u=0,9 → crop.r 0,1", G57bNear(G57bVal(s, "cl_1", "transform.crop.l"), 0.2) && G57bNear(G57bVal(s, "cl_1", "transform.crop.r"), 0.1));
                G57bDrag(s, G57bCtx(s, 0, GizmoMode.Crop), "cl_1", HandleKind.CropEdge, 0, new PointD(1900, 540), GizmoModifiers.None, null, "gc3");
                Check("bilerek-boz: sol kenarı sağ kenarın ötesine sürüklemek en az %2 görünür bırakır (l ≤ 0,88)", G57bVal(s, "cl_1", "transform.crop.l") <= 0.88 + 1e-9 && G57bVal(s, "cl_1", "transform.crop.l") > 0.8);
                GizmoSet after = GizmoGeometry.For(G57bCtx(s, 0), "cl_1");
                Check("kırpma sonrası görünür çerçeve daralmış (Transform kipi köşeleri x ≥ 192 .. ≤ 1728 aralığında)", G57bHandle(after, HandleKind.ScaleCorner, 0).Position.X >= 192 - 1e-6);
            }

            Section("G57-B) gizmo: maske");
            {
                EditorSession s = G57bSession();
                Run(s, "setMask", "{\"id\":\"cl_1\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":0.5,\"feather\":0,\"invert\":false}}");
                GizmoContext ctx = G57bCtx(s, 0, GizmoMode.Mask);
                GizmoSet set = GizmoGeometry.For(ctx, "cl_1");
                Check("maske kipi: maske gövdesi + 4 köşe + yumuşaklık topuzu; klip köşe/topuzu gizli", set.Handles.Count(h => h.Kind == HandleKind.MaskCorner) == 4 && set.Handles.Any(h => h.Kind == HandleKind.MaskFeather) &&
                      set.Handles.Any(h => h.Kind == HandleKind.MaskMove) && !set.Handles.Any(h => h.Kind == HandleKind.ScaleCorner));
                G57bDrag(s, ctx, "cl_1", HandleKind.MaskCorner, 0, new PointD(192, 216), GizmoModifiers.None, null, "gm1");
                MaskData m = s.Document.FindClip("cl_1").Mask;
                Check("maske köşesi (sol-üst) (0,1 / 0,2)'ye: w 0,65 h 0,55 merkez (0,425 / 0,475), karşı köşe sabit",
                    G57bNear(m.W, 0.65) && G57bNear(m.H, 0.55) && G57bNear(m.X, 0.425) && G57bNear(m.Y, 0.475), m.X + " " + m.Y + " " + m.W + " " + m.H);
                GizmoContext ctx2 = G57bCtx(s, 0, GizmoMode.Mask);
                GizmoSet set2 = GizmoGeometry.For(ctx2, "cl_1");
                PointD feather = G57bHandle(set2, HandleKind.MaskFeather).Position;
                G57bDrag(s, ctx2, "cl_1", HandleKind.MaskFeather, 0, new PointD(feather.X + 0.05 * 1920, feather.Y), GizmoModifiers.None, null, "gm2");
                Check("yumuşaklık: kenardan 0,05 genişlik dışarı → feather = 0,05·1920/1080", G57bNear(s.Document.FindClip("cl_1").Mask.Feather, 0.05 * 1920 / 1080.0), s.Document.FindClip("cl_1").Mask.Feather.ToString());
                G57bDrag(s, G57bCtx(s, 0, GizmoMode.Mask), "cl_1", HandleKind.MaskMove, 0, new PointD(960 + 192, 540), GizmoModifiers.None, new PointD(960, 540), "gm3");
                Check("maskeyi taşı: +192 px → mask.x + 0,1", G57bNear(s.Document.FindClip("cl_1").Mask.X, 0.525), s.Document.FindClip("cl_1").Mask.X.ToString());
            }

            Section("G57-B) gizmo: kamera");
            {
                EditorSession s = G57bSession();
                GizmoContext ctx = G57bCtx(s);
                GizmoSet cam = GizmoGeometry.For(ctx, "camera");
                Check("kamera: gövde + 4 köşe + döndürme topuzu", cam != null && cam.Handles.Count == 6 && cam.Target == GizmoTarget.Camera);
                PointD corner = G57bHandle(cam, HandleKind.CameraZoom, 2).Position;
                PointD c = new PointD(960, 540);
                G57bDrag(s, ctx, "camera", HandleKind.CameraZoom, 2, c + (corner - c) * 2.0, GizmoModifiers.None, null, "gk1");
                Check("kamera köşesi merkezden 2 kat uzağa → zoom 2", G57bNear(s.Document.Camera.Zoom, 2.0), s.Document.Camera.Zoom.ToString());
                EditorSession s2 = G57bSession();
                G57bDrag(s2, G57bCtx(s2), "camera", HandleKind.CameraPan, 0, new PointD(1060, 540), GizmoModifiers.None, new PointD(960, 540));
                Check("kamera gövdesini +100 px sürüklemek sahneyi parmakla iter: x = 0,5 − 100/1920", G57bNear(s2.Document.Camera.X, 0.5 - 100 / 1920.0));
                EditorSession s3 = G57bSession();
                Run(s3, "setCamera", "{\"zoom\":2}");
                G57bDrag(s3, G57bCtx(s3), "camera", HandleKind.CameraPan, 0, new PointD(1060, 540), GizmoModifiers.None, new PointD(960, 540));
                Check("zoom 2'de aynı sürükleme bakılan noktayı yarı kadar oynatır: x = 0,5 − 50/1920", G57bNear(s3.Document.Camera.X, 0.5 - 50 / 1920.0));
                EditorSession s4 = G57bSession();
                GizmoSet k4 = GizmoGeometry.For(G57bCtx(s4), "camera");
                double a = 45 * Math.PI / 180;
                G57bDrag(s4, G57bCtx(s4), "camera", HandleKind.CameraRotate, 0, new PointD(960 + Math.Sin(a) * 300, 540 - Math.Cos(a) * 300));
                Check("kamera topuzu 45° → rotationDeg 45", G57bNear(s4.Document.Camera.RotationDeg, 45), s4.Document.Camera.RotationDeg.ToString());
            }

            Section("G57-B) gizmo: efekt tutamakları (sparks: nokta + açı; shockring: nokta + yarıçap)");
            {
                EditorSession s = G57bSession();
                Run(s, "addEffect", "{\"effect\":\"sparks\",\"startMs\":0}");
                string fx = s.Document.EffectsTrack.Items.Last().Id;
                GizmoContext ctx = G57bCtx(s);
                GizmoSet set = GizmoGeometry.For(ctx, fx);
                Check("sparks seçili: nokta + açı tutamağı (efekt dosyasının handles listesi)", set != null && set.Handles.Any(h => h.Kind == HandleKind.EffectPoint) && set.Handles.Any(h => h.Kind == HandleKind.EffectAngle), set == null ? "set yok" : set.Handles.Count.ToString());
                G57bDrag(s, ctx, fx, HandleKind.EffectPoint, 0, new PointD(480, 270), GizmoModifiers.None, null, "ge1");
                EffectItem item = s.Document.FindItem(fx);
                Check("efekt noktası (480,270)'e → cx 0,25 cy 0,25", G57bNear(Convert.ToDouble(item.Params["cx"]), 0.25) && G57bNear(Convert.ToDouble(item.Params["cy"]), 0.25), item.Params.ToString(Newtonsoft.Json.Formatting.None));
                GizmoContext ctx2 = G57bCtx(s);
                GizmoSet set2 = GizmoGeometry.For(ctx2, fx);
                PointD ctr = G57bHandle(set2, HandleKind.EffectPoint).Position;
                G57bDrag(s, ctx2, fx, HandleKind.EffectAngle, set2.Handles.First(h => h.Kind == HandleKind.EffectAngle).Index, new PointD(ctr.X, ctr.Y + 100), GizmoModifiers.None, null, "ge2");
                Check("açı tutamağı merkezin altına → dir 90 (0 = sağ, saat yönü)", G57bNear(Convert.ToDouble(s.Document.FindItem(fx).Params["dir"]), 90));
                G57bDrag(s, G57bCtx(s), fx, HandleKind.EffectAngle, set2.Handles.First(h => h.Kind == HandleKind.EffectAngle).Index, new PointD(ctr.X, ctr.Y - 100), GizmoModifiers.None, null, "ge3");
                Check("açı tutamağı merkezin üstüne → dir 270 (aralık 0–360'a sarılır)", G57bNear(Convert.ToDouble(s.Document.FindItem(fx).Params["dir"]), 270));
            }
            {
                EditorSession s = G57bSession();
                Run(s, "addEffect", "{\"effect\":\"shockring\",\"startMs\":0}");
                string fx = s.Document.EffectsTrack.Items.Last().Id;
                GizmoContext ctx = G57bCtx(s);
                GizmoSet set = GizmoGeometry.For(ctx, fx);
                GizmoHandle pt = G57bHandle(set, HandleKind.EffectPoint);
                GizmoHandle rad = set.Handles.First(h => h.Kind == HandleKind.EffectRadius);
                G57bDrag(s, ctx, fx, HandleKind.EffectRadius, rad.Index, new PointD(pt.Position.X + 0.3 * 1080, pt.Position.Y), GizmoModifiers.None, null, "gr1");
                Check("yarıçap tutamağı merkezden 0,3·kısa kenar uzağa → rMax 0,3", G57bNear(Convert.ToDouble(s.Document.FindItem(fx).Params["rMax"]), 0.3, 1e-5), s.Document.FindItem(fx).Params["rMax"].ToString());
            }

            Section("G57-B) gizmo: rotasyon + ayna + kamera birlikte (isabet testi)");
            {
                EditorSession s = G57bSession();
                Run(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.5,\"rotationDeg\":30,\"flipH\":true}");
                Run(s, "setCamera", "{\"x\":0.4,\"y\":0.5,\"zoom\":1.5}");
                GizmoContext ctx = G57bCtx(s);
                GizmoSet set = GizmoGeometry.For(ctx, "cl_1");
                // bağımsız hesap (kütüphane kodundan ayrı): yerel (u,v) → tuval → kamera → ekran
                Func<double, double, PointD> expect = (u, v) =>
                {
                    double w = 960, h = 540;
                    double lx = (u - 0.5) * w * -1.0, ly = (v - 0.5) * h;           // flipH: yatay ters
                    double r = 30 * Math.PI / 180;
                    double cx = 960 + lx * Math.Cos(r) - ly * Math.Sin(r), cy = 540 + lx * Math.Sin(r) + ly * Math.Cos(r);
                    return new PointD(960 + 1.5 * (cx - 0.4 * 1920), 540 + 1.5 * (cy - 0.5 * 1080));
                };
                PointD[] corners = { expect(0, 0), expect(1, 0), expect(1, 1), expect(0, 1) };
                bool cornersOk = true;
                for (int i = 0; i < 4; i++)
                    cornersOk &= G57bNear(G57bHandle(set, HandleKind.ScaleCorner, i).Position.X, corners[i].X, 1e-6) && G57bNear(G57bHandle(set, HandleKind.ScaleCorner, i).Position.Y, corners[i].Y, 1e-6);
                Check("döndürülmüş + aynalı + kameralı kutunun köşeleri bağımsız hesapla ±1e-6 aynı", cornersOk);
                PointD inside = expect(0.9, 0.9), outside = expect(1.1, 0.5);
                string hitIn = GizmoGeometry.Pick(ctx, inside, 0), hitOut = GizmoGeometry.Pick(ctx, outside, 0);
                Check("isabet: kutunun içinde (0,9;0,9) → cl_1; dışında (1,1;0,5) → hiçbiri", hitIn == "cl_1" && hitOut == null, hitIn + " / " + hitOut);
                // bilerek-boz: ters dönüşümü kameradan bağımsız yapan (naif) sürüm bu noktada YANLIŞ çıkar → test onu ayırt eder
                Func<PointD, bool> naiveHit = p =>
                {
                    double r = 30 * Math.PI / 180;
                    double dx = p.X - 960, dy = p.Y - 540;
                    double x = dx * Math.Cos(r) + dy * Math.Sin(r), y = -dx * Math.Sin(r) + dy * Math.Cos(r);
                    x = -x;
                    double u = x / 960 + 0.5, v = y / 540 + 0.5;
                    return u >= 0 && u <= 1 && v >= 0 && v <= 1;
                };
                int misjudged = 0;
                foreach (double[] uv in new[] { new[] { 0.9, 0.9 }, new[] { 0.1, 0.1 }, new[] { 0.9, 0.1 }, new[] { 0.1, 0.9 }, new[] { 0.5, 0.5 } })
                {
                    PointD sp = expect(uv[0], uv[1]);
                    if (!naiveHit(sp) && GizmoGeometry.Pick(ctx, sp, 0) == "cl_1") misjudged++;
                }
                Check("bilerek-boz: kamerasız ters dönüşüm kutunun içindeki noktalardan en az birini 'dışarıda' sanar (test bunu yakalar; gerçek kod hepsini içeride bulur)", misjudged >= 1, misjudged.ToString());
                // sürükleme de kameralı: ekranda 60 px sağa sürükle → tuvalde 40 px (zoom 1,5)
                GizmoEdit e = G57bDrag(s, ctx, "cl_1", HandleKind.Move, 0, new PointD(inside.X + 60, inside.Y), GizmoModifiers.Alt, inside);
                Check("kameralı sürükleme: ekranda +60 px = tuvalde +40 px (x = 0,5 + 40/1920)", G57bNear(G57bVal(s, "cl_1", "transform.x"), 0.5 + 40 / 1920.0), G57bVal(s, "cl_1", "transform.x").ToString());
            }
            {
                // Alt+tık: üst üste iki klip
                EditorSession s = G57bSession();
                Run(s, "addClip", "{\"media\":\"md_1\",\"startMs\":0}");
                string top = s.Document.Tracks.SelectMany(t => t.Clips).Last().Id;
                GizmoContext ctx = G57bCtx(s);
                List<string> all = GizmoGeometry.PickAll(ctx, new PointD(960, 540));
                Check("tıkla = seç: en üst katman önce (" + top + "), Alt+tık sıradakini verir (cl_1)", all.Count == 2 && all[0] == top && GizmoGeometry.Pick(ctx, new PointD(960, 540), 1) == "cl_1" && GizmoGeometry.Pick(ctx, new PointD(960, 540), 5) == "cl_1");
                string topTrack = s.Document.Tracks.First(t => t.Clips.Any(c => c.Id == top)).Id;
                Run(s, "setTrack", "{\"id\":\"" + topTrack + "\",\"hidden\":true}");
                Check("gizli izin klibi isabet almaz (tuvaldeki tıklama alttakini seçer)", GizmoGeometry.Pick(G57bCtx(s), new PointD(960, 540), 0) == "cl_1" && GizmoGeometry.For(G57bCtx(s), top) == null);
            }

            Section("G57-B) keyframe değer düzenleme kuralı ve tek geri al adımı");
            {
                EditorSession s = G57bSession();
                // (1) anahtar yok + Otomatik kapalı → düz değer
                var ctx = G57bCtx(s, 500, GizmoMode.Transform, false);
                GizmoEdit e1 = G57bDrag(s, ctx, "cl_1", HandleKind.Move, 0, new PointD(1060, 540), GizmoModifiers.Alt, new PointD(960, 540), "k1");
                Check("anahtar yok, Otomatik kapalı → setTransform (düz değer), keyframe yok", (string)e1.Commands[0]["command"] == "setTransform" && !s.Document.FindClip("cl_1").Animations.ContainsKey("transform.x"));
                // (2) Otomatik açık → kafaya (500 ms) anahtar
                Run(s, "setTransform", "{\"id\":\"cl_1\",\"x\":0.5}");
                var ctxA = G57bCtx(s, 500, GizmoMode.Transform, true);
                GizmoEdit e2 = G57bDrag(s, ctxA, "cl_1", HandleKind.Move, 0, new PointD(1060, 540), GizmoModifiers.Alt, new PointD(960, 540), "k2");
                var keys = s.Document.FindClip("cl_1").Animations["transform.x"];
                Check("Otomatik açık → transform.x'e 500 ms'de anahtar (komut setKeyframe)", keys.Count == 1 && keys[0].TMs == 500 && G57bNear(keys[0].V, 1060 / 1920.0) && (string)e2.Commands[0]["command"] == "setKeyframe");
                // (3) anahtar var, Otomatik KAPALI, farklı an → yeni anahtar eklenir (Premiere/CapCut)
                var ctxB = G57bCtx(s, 1500, GizmoMode.Transform, false);
                G57bDrag(s, ctxB, "cl_1", HandleKind.Move, 0, new PointD(1160, 540), GizmoModifiers.Alt, new PointD(960, 540), "k3");
                keys = s.Document.FindClip("cl_1").Animations["transform.x"];
                Check("yolda başka anahtar var, Otomatik kapalı → kafaya (1500) yeni anahtar eklenir (kutu 500'deki anahtarda tutulduğundan 1060 + 200 px)", keys.Count == 2 && keys[1].TMs == 1500 && G57bNear(keys[1].V, 1260 / 1920.0), keys.Count + " " + keys.Last().TMs + " " + keys.Last().V);
                // (4) aynı anda anahtar var → ANAHTAR güncellenir
                G57bDrag(s, G57bCtx(s, 500), "cl_1", HandleKind.Move, 0, new PointD(1260, 540), GizmoModifiers.Alt, new PointD(960, 540), "k4");
                keys = s.Document.FindClip("cl_1").Animations["transform.x"];
                Check("kafada anahtar var → o anahtar güncellenir (hâlâ 2 anahtar, 500'ün değeri 1060 + 300 px)", keys.Count == 2 && keys[0].TMs == 500 && G57bNear(keys[0].V, 1360 / 1920.0), keys.Count + " " + keys[0].TMs + " " + keys[0].V);
                // (5) Otomatik anahtar x ve y'yi birlikte yazdı; dokunulmayan alanlar (ölçek, dönme) düz kalır
                Check("Otomatik keyframe taşımada x ve y birlikte anahtarlanır; scale/rotationDeg düz kalır", s.Document.FindClip("cl_1").Animations.ContainsKey("transform.y") && !s.Document.FindClip("cl_1").Animations.ContainsKey("transform.scale") && !s.Document.FindClip("cl_1").Animations.ContainsKey("transform.rotationDeg"));
                // eski yol: keyframe'li alana setTransform hâlâ reddedilir (kural PropertyEdit'te, komutta değil)
                ExpectError(s, "bilerek-boz: keyframe'li alana doğrudan setTransform hâlâ reddedilir", "setTransform", "{\"id\":\"cl_1\",\"x\":0.1}", ErrorCodes.InvalidValue, "clearKeyframes");
            }
            {
                EditorSession s = G57bSession();
                string before = s.Document.ToJson();
                long rev = s.Revision;
                GizmoContext ctx = G57bCtx(s);
                GizmoSet set = GizmoGeometry.For(ctx, "cl_1");
                GizmoHandle body = G57bHandle(set, HandleKind.Move);
                GizmoDrag drag = GizmoDrag.Begin(ctx, set, body, new PointD(960, 540));
                for (int i = 1; i <= 25; i++)
                {
                    Tick(1500);   // fareyi bekleten kullanıcı: araya 1,5 sn girse de tek adım
                    GizmoEdit e = drag.Update(s.Document, new PointD(960 + i * 10, 540 + i * 4), GizmoModifiers.Alt);
                    s.ExecuteGesture("drag-A", e.Commands);
                }
                Check("25 güncelleme, aralarında 1,5 sn = revision 25 artar ama GERİ AL TEK ADIM", s.Revision == rev + 25);
                Check("tek Undo hepsini geri alır (belge bayt bayt ilk hâli)", s.Undo() && s.Document.ToJson() == before);
                Check("Redo hepsini geri getirir (x = 0,5 + 250/1920)", s.Redo() && G57bNear(G57bVal(s, "cl_1", "transform.x"), 0.5 + 250 / 1920.0));
                s.Undo();
                // farklı hareket kimliği = ayrı adım
                G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.Move, 0, new PointD(1000, 540), GizmoModifiers.Alt, new PointD(960, 540), "drag-B");
                G57bDrag(s, G57bCtx(s), "cl_1", HandleKind.Move, 0, new PointD(1000, 600), GizmoModifiers.Alt, new PointD(960, 540), "drag-C");
                s.Undo();
                Check("bilerek-boz: iki ayrı hareket iki ayrı adım (bir Undo yalnız ikincisini geri alır)", G57bNear(G57bVal(s, "cl_1", "transform.x"), 1000 / 1920.0) && G57bNear(G57bVal(s, "cl_1", "transform.y"), 0.5));
            }
            {
                // zaman penceresi: aynı komutlar ExecuteGesture olmadan 1,5 sn arayla = çok adım (hareket kimliği gerekçesi)
                EditorSession s = G57bSession();
                long rev = s.Revision;
                for (int i = 1; i <= 3; i++) { Tick(1500); Run(s, "setTransform", "{\"id\":\"cl_1\",\"x\":" + (0.5 + i * 0.01).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}"); }
                int steps = 0;
                while (s.Undo()) steps++;
                Check("bilerek-boz: hareket kimliği olmadan 1,5 sn arayla gelen komutlar üç ayrı geri al adımı (-1 başlangıç hariç)", steps >= 3, steps.ToString());
            }
            {
                // kilitli iz: sürükleme TRACK_LOCKED ile reddedilir, belge değişmez; tutamaklar kilitli işaretli
                EditorSession s = G57bSession();
                string trk = s.Document.Tracks.First(t => t.Clips.Count > 0).Id;
                Run(s, "setTrack", "{\"id\":\"" + trk + "\",\"locked\":true}");
                GizmoContext ctx = G57bCtx(s);
                GizmoSet set = GizmoGeometry.For(ctx, "cl_1");
                string before = s.Document.ToJson();
                GizmoDrag d = GizmoDrag.Begin(ctx, set, G57bHandle(set, HandleKind.Move), new PointD(960, 540));
                CommandResult r = s.ExecuteGesture("lk", d.Update(s.Document, new PointD(1100, 540), GizmoModifiers.Alt).Commands);
                Check("kilitli izde öğe seçilir (set var, Locked=true) ama sürükleme TRACK_LOCKED ile reddedilir", set != null && set.Locked && !r.Ok && r.Errors[0].Code == ErrorCodes.TrackLocked && s.Document.ToJson() == before,
                    r.Ok ? "komut kabul edildi" : r.Errors[0].ToString());
            }

            Section("G57-B) yazı kutusu tutamakları (TextProbe ölçüsü)");
            {
                EditorSession s = G57bSession();
                CommandResult r = Run(s, "addText", "{\"text\":\"Merhaba dünya\",\"startMs\":0,\"durationMs\":3000}");
                string tx = r.CreatedIds[0];
                GizmoSet set = GizmoGeometry.For(G57bCtx(s), tx);
                Check("yazı seçili: gövde + 4 köşe + döndürme topuzu (6)", set != null && set.Target == GizmoTarget.Text && set.Handles.Count == 6);
                double bw, bh;
                bool ok = MyProject.Engine.Render.TextProbe.BlockSizeAtUnitScale(s.Document.FindText(tx), 1920, 1080, out bw, out bh);
                PointD c0 = G57bHandle(set, HandleKind.ScaleCorner, 0).Position, c2 = G57bHandle(set, HandleKind.ScaleCorner, 2).Position;
                Check("yazı kutusu TextProbe ölçüsüne uyar (genişlik/yükseklik ±1e-6)", ok && G57bNear(c2.X - c0.X, bw) && G57bNear(c2.Y - c0.Y, bh), (c2.X - c0.X) + "x" + (c2.Y - c0.Y) + " vs " + bw + "x" + bh);
                // taşı: yazı merkezi
                double x0 = s.Document.FindText(tx).Transform.X, y0 = s.Document.FindText(tx).Transform.Y;
                G57bDrag(s, G57bCtx(s), tx, HandleKind.Move, 0, new PointD(960 + 120, 918 + 0), GizmoModifiers.Alt, new PointD(960, 918));
                Check("yazı taşı: x = 0,5 + 120/1920", G57bNear(s.Document.FindText(tx).Transform.X, x0 + 120 / 1920.0), s.Document.FindText(tx).Transform.X.ToString());
                // ölçekle: sağ-alt köşeyi merkeze doğru çek (karşı köşe sabit)
                GizmoSet set2 = GizmoGeometry.For(G57bCtx(s), tx);
                PointD br = G57bHandle(set2, HandleKind.ScaleCorner, 2).Position, tl = G57bHandle(set2, HandleKind.ScaleCorner, 0).Position;
                G57bDrag(s, G57bCtx(s), tx, HandleKind.ScaleCorner, 2, new PointD(tl.X + (br.X - tl.X) * 0.5, tl.Y + (br.Y - tl.Y) * 0.5), GizmoModifiers.None, null, "tx2");
                Check("yazı ölçekle: köşe yarıya → scale ×0,5 ve sol-üst köşe sabit", G57bNear(s.Document.FindText(tx).Transform.Scale, 0.5) &&
                      G57bNear(G57bHandle(GizmoGeometry.For(G57bCtx(s), tx), HandleKind.ScaleCorner, 0).Position.X, tl.X, 1e-5));
            }

            Section("G57-B) applyAnimation (hazır giriş/çıkış) ve fitClip");
            {
                Func<EditorSession> mk = () => G57bSession();
                Func<EditorSession, string, string, string, string> anim = (s, preset, kind, extra) =>
                    string.Join("|", Run(s, "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"" + preset + "\"" + (kind != null ? ",\"kind\":\"" + kind + "\"" : "") + extra + "}").Errors.Select(e => e.ToString()));
                Func<EditorSession, string, string> keysOf = (s, path) =>
                    string.Join(" ", s.Document.FindClip("cl_1").Animations[path].Select(k => k.TMs + ":" + Math.Round(k.V, 4).ToString(System.Globalization.CultureInfo.InvariantCulture)));

                EditorSession a = mk(); anim(a, "fade", "in", "");
                Check("fade giriş 500 ms: opaklık 0:0 → 500:1", keysOf(a, "transform.opacity") == "0:0 500:1", keysOf(a, "transform.opacity"));
                anim(a, "fade", "out", "");
                Check("fade giriş + çıkış birlikte: 0:0 500:1 9500:1 10000:0", keysOf(a, "transform.opacity") == "0:0 500:1 9500:1 10000:0", keysOf(a, "transform.opacity"));
                Check("fade ara değer: 250 ms'de opaklık 0,5'e yakın değil, eğri outCubic (>0,5); 5000'de 1", G57bVal(a, "cl_1", "transform.opacity", 250) > 0.5 && G57bNear(G57bVal(a, "cl_1", "transform.opacity", 5000), 1));

                EditorSession b = mk(); anim(b, "slideLeft", "in", "");
                Check("slideLeft giriş: sağdan gelir x 0,8 → 0,5", keysOf(b, "transform.x") == "0:0.8 500:0.5", keysOf(b, "transform.x"));
                anim(b, "slideLeft", "out", "");
                Check("slideLeft çıkış: sola gider 9500:0,5 → 10000:0,2", keysOf(b, "transform.x") == "0:0.8 500:0.5 9500:0.5 10000:0.2", keysOf(b, "transform.x"));
                EditorSession c = mk(); anim(c, "slideDown", "in", ",\"durationMs\":300");
                Check("slideDown giriş 300 ms: y yukarıdan 0,2 → 0,5", keysOf(c, "transform.y") == "0:0.2 300:0.5", keysOf(c, "transform.y"));
                EditorSession d = mk(); anim(d, "slideUp", "out", "");
                Check("slideUp çıkış: y 0,5 → 0,2", keysOf(d, "transform.y") == "9500:0.5 10000:0.2", keysOf(d, "transform.y"));
                EditorSession e2 = mk(); anim(e2, "zoomIn", "in", "");
                Check("zoomIn giriş: ölçek 0,5 → 1", keysOf(e2, "transform.scale") == "0:0.5 500:1", keysOf(e2, "transform.scale"));
                anim(e2, "zoomIn", "out", "");
                Check("zoomIn çıkış: ölçek 1 → 1,5", keysOf(e2, "transform.scale") == "0:0.5 500:1 9500:1 10000:1.5", keysOf(e2, "transform.scale"));
                EditorSession f = mk(); anim(f, "zoomOut", "in", "");
                Check("zoomOut giriş: ölçek 1,5 → 1", keysOf(f, "transform.scale") == "0:1.5 500:1", keysOf(f, "transform.scale"));
                EditorSession g = mk(); anim(g, "spin", "in", "");
                Check("spin giriş: dönme −180 → 0", keysOf(g, "transform.rotationDeg") == "0:-180 500:0", keysOf(g, "transform.rotationDeg"));
                EditorSession h = mk(); anim(h, "bounce", "in", "");
                Check("bounce giriş: ölçek 0:0,01 → 300:1,15 → 500:1 (taşıp oturur)", keysOf(h, "transform.scale") == "0:0.01 300:1.15 500:1", keysOf(h, "transform.scale"));
                EditorSession kb = mk(); anim(kb, "kenBurns", null, "");
                Check("kenBurns: tüm klip boyunca ölçek 1 → 1,15, x 0,5 → 0,52, y 0,5 → 0,49", keysOf(kb, "transform.scale") == "0:1 10000:1.15" && keysOf(kb, "transform.x") == "0:0.5 10000:0.52" && keysOf(kb, "transform.y") == "0:0.5 10000:0.49",
                    keysOf(kb, "transform.scale") + " | " + keysOf(kb, "transform.x"));

                // tek geri al adımı
                EditorSession u = mk(); string ub = u.Document.ToJson(); long ur = u.Revision;
                anim(u, "kenBurns", null, "");
                Check("applyAnimation tek komut = tek revision ve tek Undo", u.Revision == ur + 1 && u.Undo() && u.Document.ToJson() == ub);

                // bilerek-boz
                EditorSession x = mk(); anim(x, "fade", "in", "");
                ExpectError(x, "bilerek-boz: aynı aralıkta zaten keyframe varken fade → anlaşılır hata + clearKeyframes çözümü", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"fade\",\"kind\":\"in\"}", ErrorCodes.InvalidValue, "clearKeyframes");
                ExpectError(x, "bilerek-boz: kind eksik (fade)", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"zoomIn\"}", ErrorCodes.MissingArg, "kind");
                ExpectError(x, "bilerek-boz: kenBurns'e kind verilmez", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"kenBurns\",\"kind\":\"in\"}", ErrorCodes.InvalidValue, null);
                ExpectError(x, "bilerek-boz: süre klipten uzun (10001 > 10000)", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"zoomIn\",\"kind\":\"in\",\"durationMs\":20000}", ErrorCodes.OutOfRange, "1..10000");
                ExpectError(x, "bilerek-boz: bilinmeyen hazır (yazım hatası) → enum hatası", "applyAnimation", "{\"id\":\"cl_1\",\"preset\":\"zomIn\",\"kind\":\"in\"}", ErrorCodes.InvalidValue, null);
                ExpectError(x, "bilerek-boz: olmayan klip", "applyAnimation", "{\"id\":\"cl_77\",\"preset\":\"fade\",\"kind\":\"in\"}", ErrorCodes.NotFound, null);

                // yazıya da uygulanır
                EditorSession t = mk(); string tx = Run(t, "addText", "{\"text\":\"A\",\"startMs\":0,\"durationMs\":2000}").CreatedIds[0];
                Run(t, "applyAnimation", "{\"id\":\"" + tx + "\",\"preset\":\"fade\",\"kind\":\"out\",\"durationMs\":400}");
                var tk = t.Document.FindText(tx).Animations["transform.opacity"];
                Check("yazıya applyAnimation: çıkış fade 1600:1 → 2000:0", tk.Count == 2 && tk[0].TMs == 1600 && tk[0].V == 1 && tk[1].TMs == 2000 && tk[1].V == 0);
            }
            {
                // fitClip: dikey medya yatay tuvalde
                EditorSession s = G57bSession(1080, 1920);
                Run(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.3,\"x\":0.2,\"y\":0.9,\"rotationDeg\":15}");
                CommandResult fit = Run(s, "fitClip", "{\"id\":\"cl_1\",\"mode\":\"fit\"}");
                TransformData tr = s.Document.FindClip("cl_1").Transform;
                Check("fitClip fit: scale 1, ortalı, dönme sıfır", fit.Ok && tr.Scale == 1 && tr.X == 0.5 && tr.Y == 0.5 && tr.RotationDeg == 0);
                Run(s, "fitClip", "{\"id\":\"cl_1\",\"mode\":\"fill\"}");
                Check("fitClip fill: 1080x1920 medya 1920x1080 tuvali kaplar → scale = (1920/1080)/(1080/1920) = 3,1605", G57bNear(s.Document.FindClip("cl_1").Transform.Scale, (1920.0 / 1080) / (1080.0 / 1920), 1e-9), s.Document.FindClip("cl_1").Transform.Scale.ToString());
                EditorSession sq = G57bSession(1920, 1080);
                Run(sq, "fitClip", "{\"id\":\"cl_1\",\"mode\":\"fill\"}");
                Check("fitClip fill: oran tuvalle eşitse scale 1", G57bNear(sq.Document.FindClip("cl_1").Transform.Scale, 1.0));
                ExpectError(s, "bilerek-boz: geçersiz mode", "fitClip", "{\"id\":\"cl_1\",\"mode\":\"cover\"}", ErrorCodes.InvalidValue, null);
                Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.scale\",\"tMs\":0,\"v\":1}");
                Run(s, "setKeyframe", "{\"id\":\"cl_1\",\"path\":\"transform.scale\",\"tMs\":500,\"v\":2}");
                ExpectError(s, "bilerek-boz: ölçek keyframe'liyken fitClip reddedilir (clearKeyframes ipucu)", "fitClip", "{\"id\":\"cl_1\",\"mode\":\"fit\"}", ErrorCodes.InvalidValue, "clearKeyframes");
            }

            Section("G57-B) karışım modu alanı (blend): komut, JSON, eski proje bayt bayt aynı");
            {
                EditorSession s = G57bSession();
                string plain = s.Document.ToJson();
                Check("varsayılan klip JSON'unda 'blend' yazılmaz (eski projeler bayt bayt aynı)", !plain.Contains("\"blend\""));
                Check("eski JSON → Parse → ToJson bayt bayt aynı", ProjectDocument.Parse(plain).Document.ToJson() == plain);
                CommandResult r = Run(s, "setClip", "{\"id\":\"cl_1\",\"blend\":\"multiply\"}");
                Check("setClip blend=multiply: kaydedilir, JSON'da yazılır, gidiş-dönüş korunur", r.Ok && s.Document.FindClip("cl_1").Blend == "multiply" && s.Document.ToJson().Contains("\"blend\": \"multiply\"") &&
                      ProjectDocument.Parse(s.Document.ToJson()).Document.FindClip("cl_1").Blend == "multiply");
                Run(s, "setClip", "{\"id\":\"cl_1\",\"blend\":\"normal\"}");
                Check("blend=normal geri dönünce JSON'dan kalkar (bayt bayt eski)", s.Document.ToJson() == plain);
                ExpectError(s, "bilerek-boz: blend yazım hatası → geçerli modlar / öneri", "setClip", "{\"id\":\"cl_1\",\"blend\":\"mutiply\"}", ErrorCodes.InvalidValue, null);
                string bad = s.Document.ToJson().Replace("\"fadeInMs\": 0", "\"fadeInMs\": 0,\n \"blend\": \"mutiply\"");
                ProjectLoadResult pl = ProjectDocument.Parse(bad);
                Check("bilerek-boz: dosyada bozuk blend adı → 'bunu mu demek istediniz: multiply' ile okunmaz", !pl.Success && pl.Errors.Any(e => e.Message.Contains("blend") && e.Message.Contains("multiply")), string.Join("; ", pl.Errors.Select(e => e.ToString())));
                // yazı
                string tx = Run(s, "addText", "{\"text\":\"x\",\"startMs\":0,\"durationMs\":1000}").CreatedIds[0];
                Run(s, "setText", "{\"id\":\"" + tx + "\",\"blend\":\"screen\"}");
                Check("setText blend=screen", s.Document.FindText(tx).Blend == "screen" && ProjectDocument.Parse(s.Document.ToJson()).Document.FindText(tx).Blend == "screen");
                // efekt öğesi
                Run(s, "addEffect", "{\"effect\":\"invert\",\"startMs\":0}");
                string fx = s.Document.EffectsTrack.Items.Last().Id;
                Check("efekt öğesinde varsayılan blend null (efektin üst bilgisi geçerli); JSON'da yok", s.Document.FindItem(fx).Blend == null && !s.Document.ToJson().Contains("\"blend\": \"default\""));
                Run(s, "setItem", "{\"id\":\"" + fx + "\",\"blend\":\"softlight\"}");
                Check("setItem blend=softlight: kaydedilir ve gidiş-dönüş korunur", s.Document.FindItem(fx).Blend == "softlight" && ProjectDocument.Parse(s.Document.ToJson()).Document.FindItem(fx).Blend == "softlight");
                Run(s, "setItem", "{\"id\":\"" + fx + "\",\"blend\":\"default\"}");
                Check("setItem blend=default: seçim kalkar (null)", s.Document.FindItem(fx).Blend == null);
                ExpectError(s, "bilerek-boz: efekte olmayan blend adı", "setItem", "{\"id\":\"" + fx + "\",\"blend\":\"yumusak\"}", ErrorCodes.InvalidValue, null);
                // ses klibinde blend yok
                Run(s, "addMedia", "{\"path\":\"C:\\\\m.mp3\",\"durationMs\":4000}");
                string aclip = Run(s, "addClip", "{\"media\":\"md_2\",\"startMs\":0}").CreatedIds[0];
                ExpectError(s, "bilerek-boz: ses klibine blend verilemez", "setClip", "{\"id\":\"" + aclip + "\",\"blend\":\"add\"}", ErrorCodes.InvalidValue, null);
                Check("katalogda fitClip ve applyAnimation var", CommandRegistry.All.Any(x => x.Name == "fitClip") && CommandRegistry.All.Any(x => x.Name == "applyAnimation"));
            }
        }
    }
}
