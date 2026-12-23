using MyProject.Effects;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Gizmo
{
    // G57-B: tuvalde tut-sürükle (gizmo) için SAF geometri. UI'yı, Skia'yı, fareyi bilmez; girdisi belge + nokta, çıktısı komut.
    // Koordinatlar TUVAL PİKSELİdir (ör. 1920×1080) ve KAMERA UYGULANMIŞ ekran hâlidir (önizlemede görünen); belgedeki 0–1 değerlere çevirmek bu katmanın işi.

    public struct PointD
    {
        public double X, Y;
        public PointD(double x, double y) { X = x; Y = y; }
        public static PointD operator +(PointD a, PointD b) { return new PointD(a.X + b.X, a.Y + b.Y); }
        public static PointD operator -(PointD a, PointD b) { return new PointD(a.X - b.X, a.Y - b.Y); }
        public static PointD operator *(PointD a, double k) { return new PointD(a.X * k, a.Y * k); }
        public double Length { get { return Math.Sqrt(X * X + Y * Y); } }
        public static double Dot(PointD a, PointD b) { return a.X * b.X + a.Y * b.Y; }
        public override string ToString() { return "(" + X.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ", " + Y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")"; }
    }

    public enum GizmoTarget { Clip, Text, Camera, Effect }

    /// <summary>Tutamak türü. Move/MaskMove/CameraPan gövdedir (içeriden sürüklenir); ötekiler nokta tutamaklardır.</summary>
    public enum HandleKind
    {
        Move, ScaleCorner, Rotate, CropEdge,
        MaskMove, MaskCorner, MaskFeather,
        CameraPan, CameraZoom, CameraRotate,
        EffectPoint, EffectRadius, EffectAngle
    }

    public enum GizmoCursor { Default, Move, SizeNWSE, SizeNESW, SizeNS, SizeWE, Rotate, Hand }

    [Flags]
    public enum GizmoModifiers { None = 0, Shift = 1, Alt = 2, Ctrl = 4 }

    public enum GizmoMode
    {
        /// <summary>Taşı / ölçekle / döndür.</summary>
        Transform,
        /// <summary>Kenar tutamakları crop.l/t/r/b'yi sürükler.</summary>
        Crop,
        /// <summary>Klibin maskesi düzenlenir (maske çerçevesi + yumuşaklık); klip tutamakları gizli.</summary>
        Mask
    }

    public sealed class GizmoHandle
    {
        public HandleKind Kind;
        /// <summary>Köşe 0–3 (sol-üst, sağ-üst, sağ-alt, sol-alt — KAYNAK koordinatında), kenar 0–3 (sol, üst, sağ, alt), efekt tutamağı sırası.</summary>
        public int Index;
        /// <summary>Tutamağın adı; <see cref="LabelText"/> çeviri anahtarlı hâli (G87).</summary>
        public string Label { get { return LabelText == null ? null : LabelText.Text; } set { LabelText = value; } }
        public MessageText LabelText;
        public PointD Position;
        public GizmoCursor Cursor;
        /// <summary>Gövdeler için tıklama alanı (çokgen, ekran). Nokta tutamaklarda null.</summary>
        public PointD[] Polygon;
        public bool IsBody { get { return Polygon != null; } }
        /// <summary>İsabet yarıçapı, GÖRÜNÜM pikseli (tuval pikseline çevirmek çağıranın CanvasPerViewPx'iyle).</summary>
        public double HitRadiusPx = 10;
        /// <summary>Çizim ipucu: true = yuvarlak topuz, false = kare köşe.</summary>
        public bool Round;
    }

    public enum OutlineKind { Box, Mask, CameraFrame }

    public sealed class GizmoOutline
    {
        public OutlineKind Kind;
        public PointD[] Points;
        public bool Closed = true;
    }

    /// <summary>Bir öğenin o andaki tutamakları ve çizgileri.</summary>
    public sealed class GizmoSet
    {
        public string ItemId;
        public GizmoTarget Target;
        public GizmoMode Mode;
        /// <summary>İzi kilitli: tutamaklar gri çizilir; sürükleme komutu TRACK_LOCKED ile reddedilir.</summary>
        public bool Locked;
        public readonly List<GizmoHandle> Handles = new List<GizmoHandle>();
        public readonly List<GizmoOutline> Outlines = new List<GizmoOutline>();
        public string Title;

        /// <summary>
        /// İmlecin altındaki tutamak: önce nokta tutamaklar (en yakın), sonra gövdeler (listedeki sıra = öncelik). Yoksa null.
        /// canvasPerViewPx: görünümde 1 pikselin tuvalde kaç piksel olduğu (isabet yarıçapı görünüm pikselidir).
        /// </summary>
        public GizmoHandle HitTest(PointD p, double canvasPerViewPx)
        {
            GizmoHandle best = null;
            double bestDist = double.MaxValue;
            foreach (GizmoHandle h in Handles)
            {
                if (h.IsBody) continue;
                double d = (h.Position - p).Length;
                if (d <= h.HitRadiusPx * canvasPerViewPx && d < bestDist) { best = h; bestDist = d; }
            }
            if (best != null) return best;
            foreach (GizmoHandle h in Handles)
                if (h.IsBody && Geometry.PointInPolygon(h.Polygon, p)) return h;
            return null;
        }
    }

    public sealed class GizmoGuide
    {
        /// <summary>Kılavuz çizgisi uçları (ekran, tuval pikseli).</summary>
        public PointD A, B;
    }

    /// <summary>Bir sürükleme adımının sonucu: uygulanacak komutlar (boş = değişiklik yok), yapışma kılavuzları, kısa metin.</summary>
    public sealed class GizmoEdit
    {
        /// <summary>[{"command":…,"args":…}] — EditorSession.ExecuteGesture'a verilir.</summary>
        public JArray Commands = new JArray();
        public List<GizmoGuide> Guides = new List<GizmoGuide>();
        /// <summary>Örn. "Ölçek 1,25" (durum çubuğu için).</summary>
        public string Summary { get { return SummaryText == null ? null : SummaryText.Text; } }
        public MessageText SummaryText;
    }

    /// <summary>Gizmo girdisi: belge + tuval + imleç/zaman durumu.</summary>
    public sealed class GizmoContext
    {
        public ProjectDocument Doc;
        public IEffectSource Effects;
        public int CanvasW = 1920, CanvasH = 1080;
        /// <summary>Görünümde 1 piksel = tuvalde kaç piksel (kamera yok: tuval genişliği / görünümdeki görüntü genişliği).</summary>
        public double CanvasPerViewPx = 1.0;
        /// <summary>Oynatma kafası, proje zamanı ms.</summary>
        public long Ms;
        public GizmoMode Mode = GizmoMode.Transform;
        /// <summary>Otomatik keyframe: sürükleme anahtarı olmayan alanlara da anahtar yazar.</summary>
        public bool AutoKeyframe;
        /// <summary>Yapışma eşiği, görünüm pikseli.</summary>
        public double SnapPx = 6;
        public double KnobOffsetPx = 26;
    }

    /// <summary>Küçük düz geometri yardımcıları.</summary>
    public static class Geometry
    {
        public static bool PointInPolygon(PointD[] poly, PointD p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if (((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
                    (p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X))
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Derece, (−180, 180] aralığına sarılır.</summary>
        public static double WrapDeg(double d)
        {
            d = d % 360.0;
            if (d > 180.0) d -= 360.0;
            if (d <= -180.0) d += 360.0;
            return d;
        }
    }
}
