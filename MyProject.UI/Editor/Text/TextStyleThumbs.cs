using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MyProject.Engine;
using MyProject.Engine.Render;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Hazır yazı stillerinin küçük resimleri (96×54'ün iki katı, 192×108). Gerçek Compositor'la (CPU) "Aa" yazısı çizilir:
    /// kartta görünen, uygulanınca ekranda görüneni birebir yansıtır. Bir kez üretilir ve önbelleğe alınır (UI iş parçacığı).
    /// Küçük resimde piksel değerleri (kontur, gölge, kutu) 5 kat büyütülür; çünkü 960×540 çizilip 5 kat küçültülür.
    /// </summary>
    internal static class TextStyleThumbs
    {
        private const int ThumbW = 192, ThumbH = 108;
        private const int RenderW = 960, RenderH = 540;
        private const double Shrink = 5.0;   // 960 / 192
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);

        public static Bitmap Get(string presetName)
        {
            Bitmap b;
            if (Cache.TryGetValue(presetName, out b)) return b;
            try { b = Render(presetName); }
            catch (Exception) { b = null; }   // küçük resim süsüdür; çizilemezse kart boş kalır
            if (b != null) Cache[presetName] = b;
            return b;
        }

        private static Bitmap Render(string presetName)
        {
            TextStyles.Preset preset = TextStyles.Find(presetName);
            if (preset == null) return null;
            JObject style = (JObject)preset.Style.DeepClone();
            style["sizePx"] = 300;
            Scale(style["stroke"] as JObject, "widthPx");
            Scale(style["halo"] as JObject, "widthPx");
            JObject sh = style["shadow"] as JObject;
            if (sh != null) { Scale(sh, "blurPx"); Scale(sh, "dxPx"); Scale(sh, "dyPx"); }
            JObject box = style["box"] as JObject;
            if (box != null) { Scale(box, "paddingPx"); Scale(box, "radiusPx"); }
            JObject hl = style["highlight"] as JObject;
            if (hl != null && hl["box"] is JObject) { Scale((JObject)hl["box"], "paddingPx"); Scale((JObject)hl["box"], "radiusPx"); }
            style.Remove("maxWidth");
            style.Remove("align");   // küçük resimde hep ortada

            var session = new EditorSession(ProjectDocument.CreateEmpty(new MyProject.Video.FrameRate(30, 1)), new BuiltInEffectSource(), null, 1);
            Check(session.Execute("setCanvas", new JObject { ["width"] = RenderW, ["height"] = RenderH, ["background"] = "#3B4B5E" }));
            string id = session.Execute("addText", new JObject
            {
                ["text"] = style["highlight"] != null ? "Aa Bb" : "Aa",
                ["startMs"] = 0, ["durationMs"] = 2000,
                ["transform"] = new JObject { ["x"] = 0.5, ["y"] = 0.5 },
                ["style"] = style
            }).CreatedIds[0];
            if (style["highlight"] != null) Check(session.Execute("splitWords", new JObject { ["id"] = id, ["mode"] = "even" }));

            var bgra = new byte[RenderW * RenderH * 4];
            using (var comp = new Compositor(new BuiltInEffectSource()))
            {
                RenderPrepareResult r = comp.Prepare(session.Snapshot(), RenderW, RenderH);
                if (r.Errors.Count > 0) return null;
                comp.RenderFrame(bgra, 12);   // 400 ms: girişler bitmiş, kelime vurgusunda ilk kelime etkin
            }
            using (var full = new Bitmap(RenderW, RenderH, PixelFormat.Format32bppRgb))
            {
                BitmapData d = full.LockBits(new Rectangle(0, 0, RenderW, RenderH), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try { Marshal.Copy(bgra, 0, d.Scan0, bgra.Length); }
                finally { full.UnlockBits(d); }
                var thumb = new Bitmap(ThumbW, ThumbH, PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(full, new Rectangle(0, 0, ThumbW, ThumbH));
                }
                return thumb;
            }
        }

        private static void Check(CommandResult r)
        {
            if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors));
        }

        private static void Scale(JObject o, string key)
        {
            if (o == null || o[key] == null) return;
            o[key] = (double)o[key] * Shrink;
        }
    }
}
