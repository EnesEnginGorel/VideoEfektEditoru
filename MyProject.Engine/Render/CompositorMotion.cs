using System;
using System.Collections.Generic;
using MyProject.Effects;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    // G101: klip, yazı ve kameranın kendi hareketinden doğan bulanıklık. Hareket yoksa hiçbir fonksiyon buraya girmez (ek maliyet ve çıktı farkı yok).
    public sealed partial class Compositor
    {
        private static readonly string[] MovingPaths = { "transform.x", "transform.y", "transform.scale", "transform.rotationDeg" };
        private static readonly string[] CameraMovingPaths = { "x", "y", "zoom", "rotationDeg", "shake.amp", "shake.freq" };

        private MotionBlurRenderer _motion;
        private readonly Affine[] _knots = new Affine[MotionBlurRenderer.Knots];
        private readonly double[] _knotMs = new double[MotionBlurRenderer.Knots];

        /// <summary>Tanı: son karede bulanık çizilen katmanların örnek sayısı toplamı (0 = hiçbiri).</summary>
        public int LastMotionSamples { get; private set; }

        /// <summary>Öğenin etkin deklanşör payı: kendi değeri, yoksa projenin varsayılanı.</summary>
        private double Shutter(double? own)
        {
            return Math.Max(0.0, Math.Min(1.0, own ?? _doc.Canvas.MotionBlur ?? 0.0));
        }

        private static bool Moves(IAnimatable owner, string[] paths)
        {
            if (owner.Animations.Count == 0 && owner.Modulators.Count == 0) return false;
            foreach (string path in paths)
            {
                List<Keyframe> keys;
                if (owner.Animations.TryGetValue(path, out keys) && keys.Count > 1) return true;
            }
            foreach (ModulatorSpec m in owner.Modulators) if (Array.IndexOf(paths, m.Target) >= 0) return true;
            return false;
        }

        /// <summary>
        /// Deklanşörün açık kaldığı aralık: karenin anı ortada, toplam uzunluk shutter × kare süresi (1 = 360°, kareler arası boşluk yok). Öğenin başından önceye
        /// ve "step" sıçramasının öte yanına taşmaz: sıçrama hareket değildir, iki yerde birden görünmesin.
        /// </summary>
        private void SetKnotTimes(IAnimatable owner, string[] paths, double localMs, double shutter)
        {
            double half = shutter * 0.5 * TimeMap.MsOfFrame(_fps, 1);
            double from = Math.Max(Math.Min(0.0, localMs), localMs - half), to = localMs + half;
            foreach (string path in paths)
            {
                List<Keyframe> keys;
                if (!owner.Animations.TryGetValue(path, out keys)) continue;
                double[] times = _grid.KeyTimes(keys);
                for (int i = 1; i < keys.Count; i++)
                {
                    if (keys[i - 1].Ease != "step" && times[i] > times[i - 1]) continue;
                    if (times[i] <= localMs) from = Math.Max(from, times[i]);
                    else to = Math.Min(to, times[i] - 0.001);
                }
            }
            if (_signals != null && owner.Modulators.Count > 0)
            {
                // Modülatör proje saatini okur: sınırlar o saate çevrilip geri alınır
                double shift = _projectMs - localMs, a = from + shift, b = to + shift;
                _signals.LimitToJumps(owner, paths, _projectMs, ref a, ref b);
                from = Math.Min(localMs, a - shift);
                to = Math.Max(localMs, b - shift);
            }
            for (int k = 0; k < _knotMs.Length; k++) _knotMs[k] = from + (to - from) * k / (_knotMs.Length - 1);
        }

        /// <summary>Val'in kare içindeki başka bir ana göre olanı: modülatör de aynı kadar kaydırılmış proje zamanını okur.</summary>
        private double ValAt(IAnimatable owner, string path, double baseValue, double localMs, double frameLocalMs)
        {
            double keep = _projectMs;
            _projectMs = keep + (localMs - frameLocalMs);
            double v = Val(owner, path, baseValue, localMs);
            _projectMs = keep;
            return v;
        }

        // Tohum: öğenin kimliği ve kare numarası (string.GetHashCode sürece göre değişebilir, kullanılmaz)
        private uint MotionSeed(string id, long frame)
        {
            unchecked
            {
                uint h = 2166136261u;
                foreach (char c in id) h = (h ^ c) * 16777619u;
                h ^= (uint)frame * 0x9E3779B1u;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 13;
                return h;
            }
        }

        /// <summary>İzi target'a çizer. Olağan karışımda arka planın kopyası gerekir (GPU ve CPU'da hedef, üstüne çizilirken okunamaz).</summary>
        private void DrawMotion(RenderTarget source, RenderTarget target, SKRect box, double path, uint seed, string blend, double opacity)
        {
            if (_motion == null) _motion = new MotionBlurRenderer();
            int samples = MotionBlurRenderer.SamplesFor(path);
            LastMotionSamples += samples;
            RenderTarget behind = null;
            if (BlendModes.ForStorage(blend) == null) CopyTarget(target, behind = Free(_w, _h, source, target));
            SKBlender blender = null;
            using (var paint = new SKPaint { Color = new SKColor(255, 255, 255, (byte)Math.Round(behind != null ? 255.0 : opacity * 255.0)) })
            {
                blender = SetBlend(paint, blend);
                _motion.Draw(source, target, _knots, box, samples, seed, paint, behind, opacity);
            }
            if (blender != null) blender.Dispose();
        }

        /// <summary>Klibi hareket yolu boyunca bulanık çizer. Klip bu karede (gözle görülür) hareket etmiyorsa false: olağan çizim sürer.</summary>
        private bool TryDrawClipMotion(ClipItem clip, long frame, double local, RenderTarget src, double fitW, double fitH, double opacity)
        {
            double shutter = Shutter(clip.MotionBlur);
            // Geçişte sırası gelmemiş giren klip ilk karesinde bekler: hareketi başlamadı
            if (shutter <= 0.0 || !Moves(clip, MovingPaths) || frame < _grid.Of(clip).StartFrame) return false;
            TransformData tr = clip.Transform;
            SetKnotTimes(clip, MovingPaths, local, shutter);
            int sw = src.Width, sh = src.Height;
            double largest = 0;
            for (int k = 0; k < _knots.Length; k++)
            {
                double t = _knotMs[k];
                double scale = Math.Max(1e-4, ValAt(clip, "transform.scale", tr.Scale, t, local)), rot = ValAt(clip, "transform.rotationDeg", tr.RotationDeg, t, local);
                double ox, oy;
                tr.CenterOffset(fitW, fitH, scale, rot, out ox, out oy);
                double kx = scale * fitW / sw, ky = scale * fitH / sh;
                _knots[k] = Affine.Place(ValAt(clip, "transform.x", tr.X, t, local) * _w + ox, ValAt(clip, "transform.y", tr.Y, t, local) * _h + oy, rot,
                    tr.FlipH ? -kx : kx, tr.FlipV ? -ky : ky, sw / 2.0, sh / 2.0);
                largest = Math.Max(largest, Math.Max(kx, ky));
            }
            SKRect box = CropBox(clip, local, sw, sh);
            double path = MotionBlurRenderer.PathLength(_knots, box);
            if (path < MotionBlurRenderer.MinPathPx) return false;

            // Kaynak hedeften çok büyükse (küçültülen fotoğraf) önce süzülerek yarılanır: yoksa az örnek titreşen piksel verir. Maske de kaynağa işlenir: iz ile birlikte gider.
            int shrink = 1;
            while (largest * shrink < 0.5 && sw / (shrink * 2) >= 2 && sh / (shrink * 2) >= 2) shrink *= 2;
            RenderTarget work = src;
            if (shrink > 1 || clip.Mask != null)
            {
                work = Free(Math.Max(2, sw / shrink), Math.Max(2, sh / shrink), src);
                float rx = (float)work.Width / sw, ry = (float)work.Height / sh;
                using (var scope = work.Draw())
                using (SKImage image = src.Snapshot())
                using (var copy = new SKPaint { BlendMode = SKBlendMode.Src })
                {
                    scope.Canvas.Scale(rx, ry);
                    scope.Canvas.DrawImage(image, 0, 0, shrink > 1 ? _linearMip : _linear, copy);
                }
                if (clip.Mask != null)
                {
                    if (_masks == null) _masks = new MaskShaders();
                    _masks.ApplyCoverage(work, MakeMask(clip, clip.Mask, local, SKMatrix.CreateIdentity(), work.Width, work.Height));
                }
                for (int k = 0; k < _knots.Length; k++) { _knots[k].Ax /= rx; _knots[k].Ay /= rx; _knots[k].Bx /= ry; _knots[k].By /= ry; }
                box = new SKRect(box.Left * rx, box.Top * ry, box.Right * rx, box.Bottom * ry);
            }

            DrawMotion(work, _cv, box, path, MotionSeed(clip.Id, frame), clip.Blend, opacity);
            return true;
        }

        private SKRect CropBox(ClipItem clip, double local, float sw, float sh)
        {
            CropData c = clip.Transform.Crop;
            if (c == null) return new SKRect(0, 0, sw, sh);
            double l = Val(clip, "transform.crop.l", c.L, local), t = Val(clip, "transform.crop.t", c.T, local);
            double r = Val(clip, "transform.crop.r", c.R, local), b = Val(clip, "transform.crop.b", c.B, local);
            return new SKRect((float)(l * sw), (float)(t * sh), (float)((1 - r) * sw), (float)((1 - b) * sh));
        }

        /// <summary>
        /// Yazı: harfler bir kez, tuval ortasında (dönmeden) ayrı katmana çizilir; katman yazının yolu boyunca bulanıklaştırılır. Yazının giriş/çıkış canlandırması
        /// (pop, kayma) katmanın içindedir, onun hareketi bulanıklaşmaz.
        /// </summary>
        private bool TryDrawTextMotion(TextItem item, TextRenderer.Prepared tp, long frame, double local)
        {
            double shutter = Shutter(item.MotionBlur);
            if (shutter <= 0.0 || !Moves(item, MovingPaths)) return false;
            TransformData tr = item.Transform;
            double exact = _grid.LocalMs(item, frame);
            SetKnotTimes(item, MovingPaths, exact, shutter);
            double scaleNow = Val(item, "transform.scale", tr.Scale, exact);
            if (scaleNow <= 0.0) return false;
            double drawn = Math.Min(scaleNow, _textRenderer.LargestScaleInside(tp, _w, _h));   // katmana sığan boy; tuvalden büyük yazı biraz büyütülerek çizilir
            for (int k = 0; k < _knots.Length; k++)
            {
                double t = _knotMs[k], s = Math.Max(1e-4, ValAt(item, "transform.scale", tr.Scale, t, exact)) / drawn;
                _knots[k] = Affine.Place(ValAt(item, "transform.x", tr.X, t, exact) * _w, ValAt(item, "transform.y", tr.Y, t, exact) * _h,
                    ValAt(item, "transform.rotationDeg", tr.RotationDeg, t, exact), s, s, _w / 2.0, _h / 2.0);
            }
            SKSize block = _textRenderer.BlockSize(tp, _w, _h, drawn);
            double path = MotionBlurRenderer.PathLength(_knots, SKRect.Create((_w - block.Width) / 2f, (_h - block.Height) / 2f, block.Width, block.Height));
            if (path < MotionBlurRenderer.MinPathPx) return false;

            RenderTarget layer = Free(_w, _h);
            layer.Clear(SKColors.Transparent);
            using (var scope = layer.Draw())
                _textRenderer.Draw(scope.Canvas, tp, local, _w, _h, 0.5, 0.5, drawn, 0.0, Val(item, "transform.opacity", tr.Opacity, local));
            DrawMotion(layer, _cv, new SKRect(0, 0, _w, _h), path, MotionSeed(item.Id, frame), item.Blend, 1.0);
            return true;
        }

        /// <summary>Kamera: bütün tuval, kameranın yolu boyunca bulanıklaşır (sarsıntı dahil). Kamera durağansa false.</summary>
        private bool TryApplyCameraMotion(double tMs)
        {
            CameraData cam = _doc.Camera;
            double shutter = Shutter(cam.MotionBlur);
            if (shutter <= 0.0 || !(Moves(cam, CameraMovingPaths) || cam.Shake.Amp > 0.0)) return false;
            SetKnotTimes(cam, CameraMovingPaths, tMs, shutter);
            for (int k = 0; k < _knots.Length; k++)
            {
                double t = _knotMs[k];
                double zoom = Math.Max(1e-4, ValAt(cam, "zoom", cam.Zoom, t, tMs)), amp = ValAt(cam, "shake.amp", cam.Shake.Amp, t, tMs);
                double shakeX, shakeY;
                CameraShake(cam, amp, ValAt(cam, "shake.freq", cam.Shake.Freq, t, tMs), t, ref zoom, out shakeX, out shakeY);
                _knots[k] = Affine.Place(_w / 2.0 + shakeX, _h / 2.0 + shakeY, ValAt(cam, "rotationDeg", cam.RotationDeg, t, tMs), zoom, zoom,
                    ValAt(cam, "x", cam.X, t, tMs) * _w, ValAt(cam, "y", cam.Y, t, tMs) * _h);
            }
            var box = new SKRect(0, 0, _w, _h);
            double path = MotionBlurRenderer.PathLength(_knots, box);
            if (path < MotionBlurRenderer.MinPathPx) return false;
            RenderTarget dst = Free(_w, _h, _cv);
            dst.Clear(_background);
            DrawMotion(_cv, dst, box, path, MotionSeed(CameraData.Id, (long)Math.Round(tMs)), null, 1.0);
            _cv = dst;
            return true;
        }
    }
}
