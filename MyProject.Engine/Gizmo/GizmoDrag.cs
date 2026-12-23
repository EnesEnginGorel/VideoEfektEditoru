using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Gizmo
{
    /// <summary>
    /// Bir tutamağı sürükleme: Begin (fare basıldı) → Update (her hareket) → komutlar. Update HEP BAŞLANGIÇ durumundan hesaplar (artımlı değil):
    /// aynı imleç konumu aynı değeri verir, kayma birikmez, hareket kimliğiyle birleşen komutlar idempotent kalır.
    /// Komutlar PropertyEdit kuralıyla üretilir: anahtarı olan alan → anahtar güncellenir; Otomatik keyframe açıksa anahtar eklenir; yoksa düz değer.
    ///
    /// Yapışma (Move): kutunun sol/orta/sağ (ve üst/orta/alt) çizgileri → tuval merkezi, kenarlar, üçte birler, öteki katmanların aynı çizgileri.
    /// Eşik görünümde SnapPx piksel (tuvale çevrilir). Alt basılıyken kapalı. Shift: döndürmede 15° adımlar.
    /// </summary>
    public sealed class GizmoDrag
    {
        private readonly GizmoContext _ctx;
        private readonly GizmoSet _set;
        private readonly GizmoHandle _handle;
        private readonly PointD _start;      // başlangıç imleci, ekran
        private readonly CameraMap _cam;

        // klip / yazı başlangıç durumu
        private BoxFrame _f0;
        private double _x0, _y0, _scale0, _rot0;
        private double _cl, _ct, _cr, _cb;   // kırpma (soldan, üstten, sağdan, alttan)
        // G101: klibin dönüşümü (yazıda null). Odak ortada değilse kutunun merkezi (x, y) değildir: x, y yazılırken kayma geri çıkarılır
        private TransformData _anchored;
        private PointD _startCanvas;
        private double _startU, _startV;
        // maske
        private BoxFrame _space;
        private double _mx, _my, _mw, _mh, _mfeather;
        private long _local;
        // kamera
        private double _camX, _camY, _camZoom, _camRot;
        // efekt
        private EffectItem _fx;
        private EffectDescriptor _desc;
        private EffectHandle _fxHandle;
        private double _fxStartValue;

        private GizmoDrag(GizmoContext ctx, GizmoSet set, GizmoHandle handle, PointD start)
        {
            _ctx = ctx; _set = set; _handle = handle; _start = start;
            _cam = GizmoGeometry.CameraAt(ctx);
        }

        public GizmoHandle Handle { get { return _handle; } }
        public GizmoSet Set { get { return _set; } }

        /// <summary>Fare basıldığında. set kilitli olsa da kurulur (komut TRACK_LOCKED ile reddedilir, kullanıcıya gösterilir).</summary>
        public static GizmoDrag Begin(GizmoContext ctx, GizmoSet set, GizmoHandle handle, PointD screenPoint)
        {
            var d = new GizmoDrag(ctx, set, handle, screenPoint);
            d.Capture();
            return d;
        }

        private void Capture()
        {
            ProjectDocument doc = _ctx.Doc;
            _startCanvas = _cam.Inverse(_start);
            switch (_handle.Kind)
            {
                case HandleKind.Move: case HandleKind.ScaleCorner: case HandleKind.Rotate: case HandleKind.CropEdge:
                    CaptureBox(doc);
                    break;
                case HandleKind.MaskMove: case HandleKind.MaskCorner: case HandleKind.MaskFeather:
                    CaptureMask(doc);
                    break;
                case HandleKind.CameraPan: case HandleKind.CameraZoom: case HandleKind.CameraRotate:
                    CameraData cam = doc.Camera;
                    long t = _ctx.Ms;
                    _camX = GizmoGeometry.V(cam, "x", cam.X, t); _camY = GizmoGeometry.V(cam, "y", cam.Y, t);
                    _camZoom = GizmoGeometry.V(cam, "zoom", cam.Zoom, t); _camRot = GizmoGeometry.V(cam, "rotationDeg", cam.RotationDeg, t);
                    break;
                case HandleKind.EffectPoint: case HandleKind.EffectRadius: case HandleKind.EffectAngle:
                    CaptureEffect(doc);
                    break;
            }
        }

        private void CaptureBox(ProjectDocument doc)
        {
            ClipItem clip = doc.FindClip(_set.ItemId);
            if (clip != null)
            {
                _f0 = GizmoGeometry.ClipFrame(_ctx, clip, _cam, out _local);
                TransformData tr = _anchored = clip.Transform;
                _x0 = GizmoGeometry.V(clip, "transform.x", tr.X, _local); _y0 = GizmoGeometry.V(clip, "transform.y", tr.Y, _local);
                _scale0 = GizmoGeometry.V(clip, "transform.scale", tr.Scale, _local); _rot0 = GizmoGeometry.V(clip, "transform.rotationDeg", tr.RotationDeg, _local);
                GizmoGeometry.CropAt(clip, _local, out _cl, out _ct, out _cr, out _cb);
            }
            else
            {
                TextItem text = doc.FindText(_set.ItemId);
                _f0 = GizmoGeometry.TextFrame(_ctx, text, _cam, out _local);
                TransformData tr = text.Transform;
                _x0 = GizmoGeometry.V(text, "transform.x", tr.X, _local); _y0 = GizmoGeometry.V(text, "transform.y", tr.Y, _local);
                _scale0 = GizmoGeometry.V(text, "transform.scale", tr.Scale, _local); _rot0 = GizmoGeometry.V(text, "transform.rotationDeg", tr.RotationDeg, _local);
                _cl = _ct = _cr = _cb = 0;
            }
            _f0.FromScreen(_start, out _startU, out _startV);
        }

        private void CaptureMask(ProjectDocument doc)
        {
            IAnimatable owner = doc.FindAnimatable(_set.ItemId);
            MaskData m;
            ClipItem clip = owner as ClipItem;
            EffectItem fx = owner as EffectItem;
            if (clip != null) { _space = GizmoGeometry.ClipFrame(_ctx, clip, _cam, out _local); m = clip.Mask; }
            else
            {
                ClipItem oc;
                _space = GizmoGeometry.EffectSpace(_ctx, fx, _cam, out _local, out oc);
                m = fx.Mask;
            }
            _mx = GizmoGeometry.V(owner, "mask.x", m.X, _local); _my = GizmoGeometry.V(owner, "mask.y", m.Y, _local);
            _mw = GizmoGeometry.V(owner, "mask.w", m.W, _local); _mh = GizmoGeometry.V(owner, "mask.h", m.H, _local);
            _mfeather = GizmoGeometry.V(owner, "mask.feather", m.Feather, _local);
            _space.FromScreen(_start, out _startU, out _startV);
        }

        private void CaptureEffect(ProjectDocument doc)
        {
            _fx = doc.FindItem(_set.ItemId);
            _desc = _ctx.Effects != null ? _ctx.Effects.Resolve(_fx.Effect) : null;
            ClipItem oc;
            _space = GizmoGeometry.EffectSpace(_ctx, _fx, _cam, out _local, out oc);
            _fxHandle = _desc.Handles[_handle.Index];
            if (_handle.Kind != HandleKind.EffectPoint) _fxStartValue = GizmoGeometry.ParamValue(_fx, _desc, _fxHandle.Param, _local);
        }

        // ---------------------------------------------------------------- güncelleme

        /// <summary>İmleç screenPoint'e geldi: bu andaki belgeye göre uygulanacak komutlar. Değişiklik yoksa Commands boş.</summary>
        public GizmoEdit Update(ProjectDocument currentDoc, PointD screenPoint, GizmoModifiers mods)
        {
            var edit = new GizmoEdit();
            var changes = new List<KeyValuePair<string, double>>();
            string owner = _set.ItemId;
            switch (_handle.Kind)
            {
                case HandleKind.Move: Move(edit, changes, screenPoint, mods); break;
                case HandleKind.ScaleCorner: Scale(edit, changes, screenPoint); break;
                case HandleKind.Rotate: Rotate(edit, changes, screenPoint, mods); break;
                case HandleKind.CropEdge: Crop(edit, changes, screenPoint); break;
                case HandleKind.MaskMove: case HandleKind.MaskCorner: case HandleKind.MaskFeather: Mask(edit, changes, screenPoint); break;
                case HandleKind.CameraPan: case HandleKind.CameraZoom: case HandleKind.CameraRotate:
                    owner = CameraData.Id; Camera(edit, changes, screenPoint, mods); break;
                case HandleKind.EffectPoint: case HandleKind.EffectRadius: case HandleKind.EffectAngle: Effect(edit, changes, screenPoint); break;
            }
            edit.Commands = PropertyEdit.Build(currentDoc, _ctx.Effects, owner, changes, _ctx.Ms, _ctx.AutoKeyframe);
            return edit;
        }

        private static void Add(List<KeyValuePair<string, double>> list, string path, double v)
        {
            list.Add(new KeyValuePair<string, double>(path, v));
        }

        private static string F(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        // ---- taşı (yapışmalı)

        private void Move(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen, GizmoModifiers mods)
        {
            PointD delta = _cam.Inverse(screen) - _startCanvas;
            double dx = delta.X, dy = delta.Y;
            if ((mods & GizmoModifiers.Alt) == 0 && _ctx.SnapPx > 0)
            {
                double thr = _ctx.SnapPx * _ctx.CanvasPerViewPx;
                Snap(ref dx, ref dy, thr, edit);
            }
            PointD off = AnchorOffset(_scale0, _rot0);
            double x = (_f0.Cx - off.X + dx) / _ctx.CanvasW, y = (_f0.Cy - off.Y + dy) / _ctx.CanvasH;
            Add(ch, "transform.x", x);
            Add(ch, "transform.y", y);
            edit.SummaryText = Msg.T("engine.gizmo.position", "Konum {0}% · {1}%", F(x * 100), F(y * 100));
        }

        /// <summary>Kutunun merkezi ile (x·W, y·H) arasındaki fark, verilen ölçek ve dönmede (odak ortadaysa 0).</summary>
        private PointD AnchorOffset(double scale, double rot)
        {
            double ox = 0, oy = 0;
            if (_anchored != null) _anchored.CenterOffset(_f0.W / _scale0, _f0.H / _scale0, scale, rot, out ox, out oy);
            return new PointD(ox, oy);
        }

        private void Snap(ref double dx, ref double dy, double thr, GizmoEdit edit)
        {
            // taşınan kutunun (kırpma sonrası görünen) sınır dikdörtgeni, tuval
            PointD[] c = { _f0.ToCanvas(_cl, _ct), _f0.ToCanvas(1 - _cr, _ct), _f0.ToCanvas(1 - _cr, 1 - _cb), _f0.ToCanvas(_cl, 1 - _cb) };
            double minX = c.Min(p => p.X), maxX = c.Max(p => p.X), minY = c.Min(p => p.Y), maxY = c.Max(p => p.Y);
            double[] ownX = { minX, (minX + maxX) / 2, maxX };
            double[] ownY = { minY, (minY + maxY) / 2, maxY };

            var tx = new List<double> { 0, _ctx.CanvasW / 3.0, _ctx.CanvasW / 2.0, _ctx.CanvasW * 2 / 3.0, _ctx.CanvasW };
            var ty = new List<double> { 0, _ctx.CanvasH / 3.0, _ctx.CanvasH / 2.0, _ctx.CanvasH * 2 / 3.0, _ctx.CanvasH };
            foreach (double[] box in OtherLayerBoxes(_set.ItemId))
            {
                tx.Add(box[0]); tx.Add((box[0] + box[2]) / 2); tx.Add(box[2]);
                ty.Add(box[1]); ty.Add((box[1] + box[3]) / 2); ty.Add(box[3]);
            }

            double bestX = double.MaxValue, guideX = 0, bestY = double.MaxValue, guideY = 0;
            foreach (double ox in ownX)
                foreach (double t in tx)
                {
                    double d = t - (ox + dx);
                    if (Math.Abs(d) <= thr && Math.Abs(d) < Math.Abs(bestX)) { bestX = d; guideX = t; }
                }
            foreach (double oy in ownY)
                foreach (double t in ty)
                {
                    double d = t - (oy + dy);
                    if (Math.Abs(d) <= thr && Math.Abs(d) < Math.Abs(bestY)) { bestY = d; guideY = t; }
                }
            if (bestX != double.MaxValue)
            {
                dx += bestX;
                edit.Guides.Add(new GizmoGuide { A = _cam.Forward(new PointD(guideX, 0)), B = _cam.Forward(new PointD(guideX, _ctx.CanvasH)) });
            }
            if (bestY != double.MaxValue)
            {
                dy += bestY;
                edit.Guides.Add(new GizmoGuide { A = _cam.Forward(new PointD(0, guideY)), B = _cam.Forward(new PointD(_ctx.CanvasW, guideY)) });
            }
        }

        /// <summary>O anda görünen öteki katmanların sınır dikdörtgenleri [minX, minY, maxX, maxY], tuval pikseli (kamerasız).</summary>
        private List<double[]> OtherLayerBoxes(string excludeId)
        {
            var list = new List<double[]>();
            ProjectDocument doc = _ctx.Doc;
            foreach (Track track in doc.Tracks)
            {
                if (track.Hidden) continue;
                long local;
                foreach (ClipItem c in track.Clips)
                {
                    if (c.Id == excludeId || _ctx.Ms < c.StartMs || _ctx.Ms >= Timeline.ClipEndMs(c)) continue;
                    BoxFrame f = GizmoGeometry.ClipFrame(_ctx, c, _cam, out local);
                    if (f == null) continue;
                    double l, t, r, b;
                    GizmoGeometry.CropAt(c, local, out l, out t, out r, out b);
                    list.Add(Bounds(f, l, t, 1 - r, 1 - b));
                }
                foreach (TextItem x in track.Texts)
                {
                    if (x.Id == excludeId || _ctx.Ms < x.StartMs || _ctx.Ms >= x.StartMs + x.DurationMs) continue;
                    list.Add(Bounds(GizmoGeometry.TextFrame(_ctx, x, _cam, out local), 0, 0, 1, 1));
                }
            }
            return list;
        }

        private static double[] Bounds(BoxFrame f, double l, double t, double r, double b)
        {
            PointD[] c = { f.ToCanvas(l, t), f.ToCanvas(r, t), f.ToCanvas(r, b), f.ToCanvas(l, b) };
            return new[] { c.Min(p => p.X), c.Min(p => p.Y), c.Max(p => p.X), c.Max(p => p.Y) };
        }

        // ---- ölçekle (karşı köşe sabit)

        private void Scale(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen)
        {
            int i = _handle.Index;
            PointD[] corners = { _f0.ToCanvas(_cl, _ct), _f0.ToCanvas(1 - _cr, _ct), _f0.ToCanvas(1 - _cr, 1 - _cb), _f0.ToCanvas(_cl, 1 - _cb) };
            PointD grabbed = corners[i], opposite = corners[(i + 2) % 4];
            PointD diag = grabbed - opposite;
            double len2 = PointD.Dot(diag, diag);
            if (len2 < 1e-9) return;
            PointD p = _cam.Inverse(screen);
            double t = PointD.Dot(p - opposite, diag) / len2;           // 1 = köşe yerinde, 0.5 = yarı boy
            double newScale = Math.Max(0.01, Math.Min(20.0, _scale0 * t));
            t = newScale / _scale0;
            // karşı köşe sabit: bütün noktalar 'opposite' etrafında t kat ölçeklenir
            PointD newCenter = opposite + (_f0.Center - opposite) * t - AnchorOffset(newScale, _rot0);
            Add(ch, "transform.scale", newScale);
            Add(ch, "transform.x", newCenter.X / _ctx.CanvasW);
            Add(ch, "transform.y", newCenter.Y / _ctx.CanvasH);
            edit.SummaryText = Msg.T("engine.gizmo.scaleValue", "Ölçek {0}", F(newScale));
        }

        // ---- döndür

        private void Rotate(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen, GizmoModifiers mods)
        {
            PointD c = _anchored == null ? _f0.Center : _f0.ToCanvas(_anchored.AnchorX, _anchored.AnchorY);   // dönme odağın çevresinde
            PointD p0 = _startCanvas - c, p1 = _cam.Inverse(screen) - c;
            if (p1.Length < 1e-6 || p0.Length < 1e-6) return;
            double a0 = Math.Atan2(p0.X, -p0.Y) * 180.0 / Math.PI, a1 = Math.Atan2(p1.X, -p1.Y) * 180.0 / Math.PI;
            double rot = _rot0 + Geometry.WrapDeg(a1 - a0);           // başlangıç dönüşünden artan açı: yakalama ofseti zıplatmaz
            if ((mods & GizmoModifiers.Shift) != 0) rot = Math.Round(rot / GizmoGeometry.RotateStepDeg) * GizmoGeometry.RotateStepDeg;
            rot = Math.Max(-3600, Math.Min(3600, rot));
            Add(ch, "transform.rotationDeg", rot);
            edit.SummaryText = Msg.T("engine.gizmo.rotation", "Dönme {0}°", F(rot));
        }

        // ---- kırp

        private void Crop(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen)
        {
            double u, v;
            _f0.FromScreen(screen, out u, out v);
            const double minKeep = 0.02;   // en az %2 görünür kalır
            double l = _cl, t = _ct, r = _cr, b = _cb;
            switch (_handle.Index)
            {
                case 0: l = Math.Max(0, Math.Min(u, 1 - r - minKeep)); Add(ch, "transform.crop.l", l); break;
                case 1: t = Math.Max(0, Math.Min(v, 1 - b - minKeep)); Add(ch, "transform.crop.t", t); break;
                case 2: r = Math.Max(0, Math.Min(1 - u, 1 - l - minKeep)); Add(ch, "transform.crop.r", r); break;
                default: b = Math.Max(0, Math.Min(1 - v, 1 - t - minKeep)); Add(ch, "transform.crop.b", b); break;
            }
            edit.SummaryText = Msg.T("engine.gizmo.cropValues", "Kırp: sol {0}% üst {1}% sağ {2}% alt {3}%", F(l * 100), F(t * 100), F(r * 100), F(b * 100));
        }

        // ---- maske

        private void Mask(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen)
        {
            double u, v;
            _space.FromScreen(screen, out u, out v);
            switch (_handle.Kind)
            {
                case HandleKind.MaskMove:
                    Add(ch, "mask.x", _mx + (u - _startU));
                    Add(ch, "mask.y", _my + (v - _startV));
                    edit.SummaryText = Msg.T("engine.gizmo.maskPosition", "Maske konumu {0}% · {1}%", F((_mx + u - _startU) * 100), F((_my + v - _startV) * 100));
                    break;
                case HandleKind.MaskCorner:
                {
                    // karşı köşe sabit; yeni köşe imleç
                    double l = _mx - _mw / 2, r = _mx + _mw / 2, t = _my - _mh / 2, b = _my + _mh / 2;
                    int i = _handle.Index;                      // 0 sol-üst, 1 sağ-üst, 2 sağ-alt, 3 sol-alt
                    double ox = (i == 0 || i == 3) ? r : l, oy = (i == 0 || i == 1) ? b : t;
                    double w = Math.Max(0.01, Math.Min(4.0, Math.Abs(u - ox))), h = Math.Max(0.01, Math.Min(4.0, Math.Abs(v - oy)));
                    double cx = ox + ((u >= ox) ? w : -w) / 2, cy = oy + ((v >= oy) ? h : -h) / 2;
                    Add(ch, "mask.x", cx); Add(ch, "mask.y", cy); Add(ch, "mask.w", w); Add(ch, "mask.h", h);
                    edit.SummaryText = Msg.T("engine.gizmo.maskSize", "Maske boyutu {0}% × {1}%", F(w * 100), F(h * 100));
                    break;
                }
                default:
                {
                    // yumuşaklık: sağ kenardan dışarıya uzaklık (kutu yüksekliği biriminde)
                    double edgeU = _mx + _mw / 2;
                    double f = Math.Max(0, Math.Min(0.5, (u - edgeU) * _space.W / Math.Max(1e-9, _space.H)));
                    Add(ch, "mask.feather", f);
                    edit.SummaryText = Msg.T("engine.gizmo.featherValue", "Yumuşaklık {0}%", F(f * 100));
                    break;
                }
            }
        }

        // ---- kamera (ekran uzayı)

        private void Camera(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen, GizmoModifiers mods)
        {
            var center = new PointD(_ctx.CanvasW / 2.0, _ctx.CanvasH / 2.0);
            switch (_handle.Kind)
            {
                case HandleKind.CameraPan:
                {
                    // sahne imleçle birlikte kayar: ekran kayması Δ → bakılan nokta −R⁻¹Δ/zoom kadar oynar
                    PointD d = screen - _start;
                    double r = _camRot * Math.PI / 180.0, cos = Math.Cos(r), sin = Math.Sin(r);
                    double qx = (d.X * cos + d.Y * sin) / _camZoom, qy = (-d.X * sin + d.Y * cos) / _camZoom;
                    Add(ch, "x", _camX - qx / _ctx.CanvasW);
                    Add(ch, "y", _camY - qy / _ctx.CanvasH);
                    edit.SummaryText = Msg.T("engine.gizmo.cameraPosition", "Kamera konumu {0}% · {1}%", F((_camX - qx / _ctx.CanvasW) * 100), F((_camY - qy / _ctx.CanvasH) * 100));
                    break;
                }
                case HandleKind.CameraZoom:
                {
                    double d0 = (_start - center).Length, d1 = (screen - center).Length;
                    if (d0 < 1e-6) return;
                    double z = Math.Max(0.1, Math.Min(20.0, _camZoom * d1 / d0));
                    Add(ch, "zoom", z);
                    edit.SummaryText = Msg.T("engine.gizmo.zoomValue", "Yakınlaştırma {0}×", F(z));
                    break;
                }
                default:
                {
                    PointD p0 = _start - center, p1 = screen - center;
                    if (p0.Length < 1e-6 || p1.Length < 1e-6) return;
                    double a0 = Math.Atan2(p0.X, -p0.Y) * 180.0 / Math.PI, a1 = Math.Atan2(p1.X, -p1.Y) * 180.0 / Math.PI;
                    double rot = _camRot + Geometry.WrapDeg(a1 - a0);
                    if ((mods & GizmoModifiers.Shift) != 0) rot = Math.Round(rot / GizmoGeometry.RotateStepDeg) * GizmoGeometry.RotateStepDeg;
                    rot = Math.Max(-3600, Math.Min(3600, rot));
                    Add(ch, "rotationDeg", rot);
                    edit.SummaryText = Msg.T("engine.gizmo.cameraRotation", "Kamera dönmesi {0}°", F(rot));
                    break;
                }
            }
        }

        // ---- efekt tutamağı

        private void Effect(GizmoEdit edit, List<KeyValuePair<string, double>> ch, PointD screen)
        {
            double u, v;
            _space.FromScreen(screen, out u, out v);
            EffectHandle h = _fxHandle;
            if (_handle.Kind == HandleKind.EffectPoint)
            {
                Add(ch, "params." + h.X, u);
                Add(ch, "params." + h.Y, v);
                edit.SummaryText = Msg.Concat((MessageText)h.Label, ": " + F(u * 100) + "% · " + F(v * 100) + "%");
                return;
            }
            double cu = GizmoGeometry.ParamValue(_fx, _desc, h.OfX, _local), cv = GizmoGeometry.ParamValue(_fx, _desc, h.OfY, _local);
            double dxPx = (u - cu) * _space.W, dyPx = (v - cv) * _space.H;
            if (_handle.Kind == HandleKind.EffectRadius)
            {
                double value = Math.Sqrt(dxPx * dxPx + dyPx * dyPx) / GizmoGeometry.RadiusUnit(_desc, h.Param, _space);
                Add(ch, "params." + h.Param, value);
                edit.SummaryText = Msg.Concat((MessageText)h.Label, ": " + F(value));
            }
            else
            {
                if (Math.Abs(dxPx) + Math.Abs(dyPx) < 1e-6) return;
                double deg = Math.Atan2(dyPx, dxPx) * 180.0 / Math.PI;     // 0 = sağ, saat yönü (y aşağı)
                EffectParam p = _desc.Params.First(x => x.Name == h.Param);
                // parametrenin aralığındaki en yakın eşdeğer açı (ör. 0–360 aralığı için −90 → 270)
                double best = deg, bestDist = double.MaxValue;
                for (int k = -4; k <= 4; k++)
                {
                    double cand = deg + 360.0 * k;
                    if (cand < p.Min - 1e-9 || cand > p.Max + 1e-9) continue;
                    double dist = Math.Abs(cand - _fxStartValue);
                    if (dist < bestDist) { bestDist = dist; best = cand; }
                }
                Add(ch, "params." + h.Param, best);
                edit.SummaryText = Msg.Concat((MessageText)h.Label, ": " + F(best) + "°");
            }
        }
    }
}
