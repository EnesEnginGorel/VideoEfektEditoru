using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// Hangi öğede hangi alan keyframe'lenebilir, taban değeri nerede, geçerli aralığı ne. Yol = öğenin JSON'undaki yer:
    /// "intensity", "params.amplitude", "transform.x", "transform.crop.l", "mask.feather", "speed"; kamerada "zoom", "shake.amp".
    /// </summary>
    public static class AnimPaths
    {
        private static readonly string[] MaskPaths = { "mask.x", "mask.y", "mask.w", "mask.h", "mask.feather" };
        private static readonly string[] TransformPaths = { "transform.x", "transform.y", "transform.scale", "transform.rotationDeg", "transform.opacity" };
        private static readonly string[] CropPaths = { "transform.crop.l", "transform.crop.t", "transform.crop.r", "transform.crop.b" };
        private static readonly string[] CameraPaths = { "x", "y", "zoom", "rotationDeg", "shake.amp", "shake.freq" };

        // Yol sonu → [min, max]. Parametre aralığı efektin tanımından gelir (burada yok).
        private static readonly Dictionary<string, double[]> Ranges = new Dictionary<string, double[]>(StringComparer.Ordinal)
        {
            { "intensity", new[] { 0.0, 4.0 } },
            { "mix", new[] { 0.0, 1.0 } },
            { "speed", new[] { 0.1, 10.0 } },
            { "volume", new[] { 0.0, 4.0 } },
            { "transform.x", new[] { -2.0, 3.0 } },
            { "transform.y", new[] { -2.0, 3.0 } },
            { "transform.scale", new[] { 0.01, 20.0 } },
            { "transform.rotationDeg", new[] { -3600.0, 3600.0 } },
            { "transform.opacity", new[] { 0.0, 1.0 } },
            { "transform.crop.l", new[] { 0.0, 0.95 } },
            { "transform.crop.t", new[] { 0.0, 0.95 } },
            { "transform.crop.r", new[] { 0.0, 0.95 } },
            { "transform.crop.b", new[] { 0.0, 0.95 } },
            { "mask.x", new[] { -2.0, 3.0 } },
            { "mask.y", new[] { -2.0, 3.0 } },
            { "mask.w", new[] { 0.0, 4.0 } },
            { "mask.h", new[] { 0.0, 4.0 } },
            { "mask.feather", new[] { 0.0, 0.5 } },
            { "x", new[] { -2.0, 3.0 } },
            { "y", new[] { -2.0, 3.0 } },
            { "zoom", new[] { 0.1, 20.0 } },
            { "rotationDeg", new[] { -3600.0, 3600.0 } },
            { "shake.amp", new[] { 0.0, 1.0 } },
            { "shake.freq", new[] { 0.0, 60.0 } }
        };

        /// <summary>Öğede şu anda keyframe'lenebilen yollar (maske yoksa mask.* yok; renk parametresi yok).</summary>
        public static List<string> For(IAnimatable owner)
        {
            var list = new List<string>();
            var e = owner as EffectItem;
            if (e != null)
            {
                list.Add("intensity");
                list.Add("mix");
                if (e.Params != null)
                    foreach (JProperty p in e.Params.Properties())
                        if (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) list.Add("params." + p.Name);
                if (e.Mask != null) list.AddRange(MaskPaths);
                return list;
            }
            var c = owner as ClipItem;
            if (c != null)
            {
                if (c.Transform != null) { list.AddRange(TransformPaths); list.AddRange(CropPaths); }
                list.Add("volume");
                if (!c.IsImage) list.Add("speed");
                if (c.Mask != null) list.AddRange(MaskPaths);
                return list;
            }
            if (owner is TextItem) { list.AddRange(TransformPaths); return list; }
            if (owner is CameraData) list.AddRange(CameraPaths);
            return list;
        }

        /// <summary>Yolun aralığı; parametre yolu için false (efekt tanımına bakılır).</summary>
        public static bool TryRange(string path, out double min, out double max)
        {
            double[] r;
            if (Ranges.TryGetValue(path, out r)) { min = r[0]; max = r[1]; return true; }
            min = double.MinValue;
            max = double.MaxValue;
            return false;
        }

        public static bool TryGetBase(IAnimatable owner, string path, out double value)
        {
            value = 0;
            if (!For(owner).Contains(path)) return false;
            double? v = Access(owner, path, null);
            if (!v.HasValue) return false;
            value = v.Value;
            return true;
        }

        /// <summary>Taban değeri yazar (yol geçerli olmalı).</summary>
        internal static void SetBase(IAnimatable owner, string path, double value)
        {
            Access(owner, path, value);
        }

        /// <summary>set null ise okur; değilse yazar ve yazılan değeri döner.</summary>
        private static double? Access(IAnimatable owner, string path, double? set)
        {
            var e = owner as EffectItem;
            if (e != null)
            {
                if (path == "intensity") { if (set.HasValue) e.Intensity = set.Value; return e.Intensity; }
                if (path == "mix") { if (set.HasValue) e.Mix = set.Value; return e.Mix; }
                if (path.StartsWith("params.", StringComparison.Ordinal))
                {
                    string name = path.Substring(7);
                    if (set.HasValue) e.Params[name] = Suggest.NumToken(set.Value);
                    JToken t = e.Params[name];
                    return t == null ? (double?)null : Suggest.ToDouble(t);
                }
                return Mask(e.Mask, path, set);
            }
            var c = owner as ClipItem;
            if (c != null)
            {
                if (path == "speed") { if (set.HasValue) c.Speed = set.Value; return c.Speed; }
                if (path == "volume") { if (set.HasValue) c.Volume = set.Value; return c.Volume; }
                if (path.StartsWith("mask.", StringComparison.Ordinal)) return Mask(c.Mask, path, set);
                return Transform(c.Transform, path, set);
            }
            var x = owner as TextItem;
            if (x != null) return Transform(x.Transform, path, set);
            var cam = owner as CameraData;
            if (cam != null)
                switch (path)
                {
                    case "x": if (set.HasValue) cam.X = set.Value; return cam.X;
                    case "y": if (set.HasValue) cam.Y = set.Value; return cam.Y;
                    case "zoom": if (set.HasValue) cam.Zoom = set.Value; return cam.Zoom;
                    case "rotationDeg": if (set.HasValue) cam.RotationDeg = set.Value; return cam.RotationDeg;
                    case "shake.amp": if (set.HasValue) cam.Shake.Amp = set.Value; return cam.Shake.Amp;
                    case "shake.freq": if (set.HasValue) cam.Shake.Freq = set.Value; return cam.Shake.Freq;
                }
            return null;
        }

        private static double? Transform(TransformData t, string path, double? set)
        {
            if (t == null) return null;
            switch (path)
            {
                case "transform.x": if (set.HasValue) t.X = set.Value; return t.X;
                case "transform.y": if (set.HasValue) t.Y = set.Value; return t.Y;
                case "transform.scale": if (set.HasValue) t.Scale = set.Value; return t.Scale;
                case "transform.rotationDeg": if (set.HasValue) t.RotationDeg = set.Value; return t.RotationDeg;
                case "transform.opacity": if (set.HasValue) t.Opacity = set.Value; return t.Opacity;
            }
            if (t.Crop == null) return null;
            switch (path)
            {
                case "transform.crop.l": if (set.HasValue) t.Crop.L = set.Value; return t.Crop.L;
                case "transform.crop.t": if (set.HasValue) t.Crop.T = set.Value; return t.Crop.T;
                case "transform.crop.r": if (set.HasValue) t.Crop.R = set.Value; return t.Crop.R;
                case "transform.crop.b": if (set.HasValue) t.Crop.B = set.Value; return t.Crop.B;
            }
            return null;
        }

        private static double? Mask(MaskData m, string path, double? set)
        {
            if (m == null) return null;
            switch (path)
            {
                case "mask.x": if (set.HasValue) m.X = set.Value; return m.X;
                case "mask.y": if (set.HasValue) m.Y = set.Value; return m.Y;
                case "mask.w": if (set.HasValue) m.W = set.Value; return m.W;
                case "mask.h": if (set.HasValue) m.H = set.Value; return m.H;
                case "mask.feather": if (set.HasValue) m.Feather = set.Value; return m.Feather;
            }
            return null;
        }

        /// <summary>Komutların "bu alan keyframe'li, doğrudan değiştirilemez" denetimi için.</summary>
        internal static bool IsAnimated(IAnimatable owner, string path)
        {
            List<Keyframe> keys;
            return owner.Animations.TryGetValue(path, out keys) && keys.Count > 0;
        }

        internal static IEnumerable<string> AnimatedPaths(IAnimatable owner)
        {
            return owner.Animations.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal);
        }
    }
}
