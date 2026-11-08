using System;
using MyProject.Engine.Render;

namespace MyProject.Engine.Gizmo
{
    /// <summary>
    /// Kamera dönüşümü (Compositor.ApplyCamera ile AYNI): tuval noktası → ekranda görünen nokta ve tersi.
    /// Ekran = (W/2, H/2) + R(dönme)·zoom·(nokta − (x·W, y·H)); sarsıntı kayması ve hafif yakınlaşma dahil (aynı tohumlu gürültü).
    /// </summary>
    internal sealed class CameraMap
    {
        private readonly double _w, _h, _x, _y, _zoom, _cos, _sin, _sx, _sy;
        public readonly bool Identity;

        public CameraMap(ProjectDocument doc, int w, int h, long ms)
        {
            CameraData cam = doc.Camera;
            double t = ms;
            double x = V(cam, "x", cam.X, t), y = V(cam, "y", cam.Y, t);
            double zoom = V(cam, "zoom", cam.Zoom, t), rot = V(cam, "rotationDeg", cam.RotationDeg, t);
            double amp = V(cam, "shake.amp", cam.Shake.Amp, t), freq = V(cam, "shake.freq", cam.Shake.Freq, t);
            _w = w; _h = h;
            if (x == 0.5 && y == 0.5 && zoom == 1.0 && rot == 0.0 && amp <= 0.0) { Identity = true; _zoom = 1; _cos = 1; return; }
            double sx = 0, sy = 0;
            if (amp > 0.0)
            {
                double shortSide = Math.Min(w, h);
                sx = amp * shortSide * Compositor.ShakeNoise(cam.Shake.Seed, 0, t / 1000.0, freq);
                sy = amp * shortSide * Compositor.ShakeNoise(cam.Shake.Seed, 1, t / 1000.0, freq);
                zoom *= 1.0 + 2.0 * amp;
            }
            _x = x; _y = y; _zoom = zoom; _sx = sx; _sy = sy;
            double r = rot * Math.PI / 180.0;
            _cos = Math.Cos(r); _sin = Math.Sin(r);
        }

        public PointD Forward(PointD p)
        {
            if (Identity) return p;
            double dx = (p.X - _x * _w) * _zoom, dy = (p.Y - _y * _h) * _zoom;
            return new PointD(_w / 2 + _sx + dx * _cos - dy * _sin, _h / 2 + _sy + dx * _sin + dy * _cos);
        }

        public PointD Inverse(PointD s)
        {
            if (Identity) return s;
            double dx = s.X - (_w / 2 + _sx), dy = s.Y - (_h / 2 + _sy);
            double ux = dx * _cos + dy * _sin, uy = -dx * _sin + dy * _cos;
            return new PointD(ux / _zoom + _x * _w, uy / _zoom + _y * _h);
        }

        /// <summary>Bir yön vektörünün (uzunluk değil, yön) ekrandaki karşılığı: kameranın doğrusal kısmı uygulanır.</summary>
        public PointD ForwardDirection(PointD d)
        {
            if (Identity) return d;
            return new PointD((d.X * _cos - d.Y * _sin) * _zoom, (d.X * _sin + d.Y * _cos) * _zoom);
        }

        private static double V(IAnimatable owner, string path, double baseValue, double t)
        {
            System.Collections.Generic.List<Keyframe> keys;
            return owner.Animations.TryGetValue(path, out keys) && keys.Count > 0 ? Animatable.Evaluate(baseValue, keys, t) : baseValue;
        }
    }

    /// <summary>
    /// Bir kutunun (klip, yazı ya da efektin "alan"ı) tuvaldeki yeri. Kutu yerel koordinatı (u,v) ∈ [0,1]² kaynak kutusudur:
    ///   tuval noktası = merkez + R(dönme) · aynalama · ((u−½)·W, (v−½)·H)        (Compositor.DrawClip matrisi ile aynı)
    /// Ekran noktası = kamera(tuval noktası). FromScreen bunun TERSİDİR: önce kamera tersi, sonra kutu tersi.
    /// (Kamerasız ters dönüşüm yapan sürüm, kameralı sahnede yanlış yere düşer: EngineSandbox "bilerek-boz" bunu yakalar.)
    /// </summary>
    internal sealed class BoxFrame
    {
        public double Cx, Cy, W, H, RotDeg;
        public bool FlipH, FlipV;
        public CameraMap Cam;
        private double _cos = 1, _sin = 0;

        public BoxFrame(double cx, double cy, double w, double h, double rotDeg, bool flipH, bool flipV, CameraMap cam)
        {
            Cx = cx; Cy = cy; W = w; H = h; RotDeg = rotDeg; FlipH = flipH; FlipV = flipV; Cam = cam;
            double r = rotDeg * Math.PI / 180.0;
            _cos = Math.Cos(r); _sin = Math.Sin(r);
        }

        /// <summary>Kutu merkezi, tuval (kamerasız).</summary>
        public PointD Center { get { return new PointD(Cx, Cy); } }

        public PointD ToCanvas(double u, double v)
        {
            double x = (u - 0.5) * W * (FlipH ? -1 : 1), y = (v - 0.5) * H * (FlipV ? -1 : 1);
            return new PointD(Cx + x * _cos - y * _sin, Cy + x * _sin + y * _cos);
        }

        public PointD ToScreen(double u, double v)
        {
            return Cam.Forward(ToCanvas(u, v));
        }

        public void FromCanvas(PointD c, out double u, out double v)
        {
            double dx = c.X - Cx, dy = c.Y - Cy;
            double x = dx * _cos + dy * _sin, y = -dx * _sin + dy * _cos;
            if (FlipH) x = -x;
            if (FlipV) y = -y;
            u = x / W + 0.5;
            v = y / H + 0.5;
        }

        public void FromScreen(PointD s, out double u, out double v)
        {
            FromCanvas(Cam.Inverse(s), out u, out v);
        }

        /// <summary>Görünür dikdörtgenin (kırpma sonrası) dört köşesi, ekran: sol-üst, sağ-üst, sağ-alt, sol-alt (KAYNAK koordinatı sırası).</summary>
        public PointD[] ScreenCorners(double l, double t, double r, double b)
        {
            return new[] { ToScreen(l, t), ToScreen(r, t), ToScreen(r, b), ToScreen(l, b) };
        }
    }
}
