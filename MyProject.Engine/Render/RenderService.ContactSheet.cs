using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>Contact sheet'teki bir kare: istenen an ve o ana düşen kare numarası.</summary>
    public sealed class ContactSheetFrame
    {
        public long AtMs { get; internal set; }
        public long FrameIndex { get; internal set; }
    }

    public sealed class ContactSheetResult
    {
        public bool Ok { get { return Errors.Count == 0; } }
        public List<EngineError> Errors { get; } = new List<EngineError>();
        /// <summary>Çizimi durdurmayan sorunlar (ör. bozuk efekt atlandı).</summary>
        public List<EngineError> PrepareErrors { get; } = new List<EngineError>();
        public List<ContactSheetFrame> Frames { get; } = new List<ContactSheetFrame>();
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public int FrameWidth { get; internal set; }
        public int FrameHeight { get; internal set; }
        public int Cols { get; internal set; }
        public int Rows { get; internal set; }
    }

    // C64: çok kareli önizleme. LLM tek bakışta birkaç anı görsün: her kare RenderFrameToPng ile AYNI yoldan çizilir, tek PNG'de ızgaraya konur.
    public static partial class RenderService
    {
        /// <summary>Kareler arası ve kenar boşluğu, piksel.</summary>
        public const int ContactSheetGap = 8;
        /// <summary>Her karenin altındaki zaman yazısı şeridinin yüksekliği, piksel.</summary>
        public const int ContactSheetLabelStrip = 28;
        /// <summary>Bir sayfadaki en çok kare (daha fazlası görüntüyü okunmaz yapar).</summary>
        public const int ContactSheetMaxFrames = 48;
        public const int ContactSheetDefaultCols = 3, ContactSheetDefaultHeight = 360;
        private const uint ContactSheetBackground = 0xFF202020;   // koyu gri #202020

        /// <summary>
        /// Izgara boyutu (karelerin en-boy oranı korunur): kare genişliği = FitHeight ile aynı yuvarlama.
        /// PNG genişliği = cols·w + (cols+1)·8, yüksekliği = rows·(h + şerit) + (rows+1)·8.
        /// </summary>
        public static void ContactSheetSize(int frameWidth, int frameHeight, int count, int cols, out int width, out int height, out int rows)
        {
            rows = (count + cols - 1) / cols;
            width = cols * frameWidth + (cols + 1) * ContactSheetGap;
            height = rows * (frameHeight + ContactSheetLabelStrip) + (rows + 1) * ContactSheetGap;
        }

        /// <summary>Projenin uzunluğu (ms): tek videolu basit projede videonun süresi, öteki projelerde zaman çizgisinin sonu.</summary>
        public static long ProjectLengthMs(ProjectDocument doc)
        {
            if (doc.Media != null && !UsesCompositor(doc)) return doc.Media.DurationMs;
            return Timeline.ProjectDurationMs(doc);
        }

        /// <summary>"--every N": 0, N, 2N, … sona kadar. 48'den fazla kare çıkarsa hata + hangi aralığı denemeli.</summary>
        public static bool TryEveryTimes(ProjectDocument doc, long everyMs, List<long> times, List<EngineError> errors)
        {
            if (everyMs < 1)
            {
                errors.Add(new EngineError(ErrorCodes.OutOfRange, "every " + everyMs + " geçersiz: en az 1 ms olmalı.", "örn. --every 2000", "every"));
                return false;
            }
            long length = ProjectLengthMs(doc);
            if (length <= 0)
            {
                errors.Add(new EngineError(ErrorCodes.OutOfRange, "Projenin süresi 0: kare alınacak an yok.", "önce klip/öğe ekleyin ya da videosuz projede --duration-ms verin", "every"));
                return false;
            }
            long count = (length - 1) / everyMs + 1;   // 0, N, 2N … < length
            if (count > ContactSheetMaxFrames)
            {
                long suggest = ((length - 1) / (ContactSheetMaxFrames - 1)) + 1;   // sığacak en küçük aralık
                errors.Add(new EngineError(ErrorCodes.OutOfRange, "every " + everyMs + " ms ile " + count + " kare çıkar; en çok " + ContactSheetMaxFrames + " kare olur.",
                    "--every " + suggest + " deneyin (proje " + length + " ms)", "every"));
                return false;
            }
            for (long t = 0; t < length; t += everyMs) times.Add(t);
            return true;
        }

        /// <summary>Milisaniyeyi "dd:ss.mmm" yazar: 18300 → "00:18.300".</summary>
        public static string FormatSheetTime(long ms)
        {
            long minutes = ms / 60000;
            long seconds = (ms / 1000) % 60;
            long millis = ms % 1000;
            return minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + seconds.ToString("00", CultureInfo.InvariantCulture) + "." + millis.ToString("000", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Verilen anların karelerini tek PNG'de ızgaraya koyar; her karenin altında zaman yazar (Inter, projede gömülü).
        /// Her kare RenderFrameToPng ile aynı Renderer/Compositor yolundan geçer. Bir kare çizilemezse ilk hatada durur, PNG yazılmaz.
        /// </summary>
        public static ContactSheetResult RenderContactSheet(ProjectDocument doc, IEffectSource effects, IList<long> atMs, string pngPath,
            int cols = ContactSheetDefaultCols, int height = ContactSheetDefaultHeight)
        {
            var result = new ContactSheetResult();
            if (atMs == null || atMs.Count == 0)
            {
                result.Errors.Add(new EngineError(ErrorCodes.MissingArg, "Kare anı verilmedi.", "ör. at: 3000,18300,23000 ya da every: 2000", "at"));
                return result;
            }
            if (atMs.Count > ContactSheetMaxFrames)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, atMs.Count + " kare istendi; en çok " + ContactSheetMaxFrames + " olur.", "daha az an verin ya da aralığı büyütün", "at"));
                return result;
            }
            if (cols < 1 || cols > 12)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "cols " + cols + " geçersiz.", "geçerli aralık 1..12 (varsayılan 3)", "cols"));
                return result;
            }
            if (height < 2 || height > 1080)
            {
                result.Errors.Add(new EngineError(ErrorCodes.OutOfRange, "height " + height + " geçersiz.", "geçerli aralık 2..1080 (varsayılan 360)", "height"));
                return result;
            }
            if (string.IsNullOrWhiteSpace(pngPath))
            {
                result.Errors.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.export.noOutputPathWasGiven", "Çıktı yolu verilmedi."), "ör. --out sheet.png", "out"));
                return result;
            }

            SKBitmap sheet = null;
            SKCanvas canvas = null;
            SKPaint labelPaint = null;
            SKFont labelFont = null;
            try
            {
                int index = 0;
                foreach (long at in atMs)
                {
                    int i = index;
                    RenderFrameResult r = RenderFrameCore(doc, effects, at, null, height, (buf, w, h) =>
                    {
                        if (sheet == null)
                        {
                            int sw, sh, rows;
                            ContactSheetSize(w, h, atMs.Count, cols, out sw, out sh, out rows);
                            result.FrameWidth = w; result.FrameHeight = h; result.Cols = cols; result.Rows = rows; result.Width = sw; result.Height = sh;
                            sheet = new SKBitmap(new SKImageInfo(sw, sh, SKColorType.Bgra8888, SKAlphaType.Premul));
                            canvas = new SKCanvas(sheet);
                            canvas.Clear(new SKColor(ContactSheetBackground));
                            labelPaint = new SKPaint { Color = new SKColor(0xFFDDDDDD), IsAntialias = true };
                            labelFont = new SKFont(FontLibrary.Get("Inter", false), 16f);
                        }
                        int col = i % cols, row = i / cols;
                        int x = ContactSheetGap + col * (w + ContactSheetGap);
                        int y = ContactSheetGap + row * (h + ContactSheetLabelStrip + ContactSheetGap);
                        DrawFrameInto(canvas, buf, w, h, x, y);
                        // Zaman yazısı karenin altındaki şeritte, ortalı (şerit 28 px, yazı 16 px: taban çizgisi şeridin üstünden 20 px aşağıda)
                        string label = FormatSheetTime(at);
                        float tw = labelFont.MeasureText(label);
                        canvas.DrawText(label, x + (w - tw) / 2f, y + h + 20f, labelFont, labelPaint);
                    });
                    result.PrepareErrors.AddRange(r.PrepareErrors);
                    if (!r.Ok) { result.Errors.AddRange(r.Errors); return result; }
                    result.Frames.Add(new ContactSheetFrame { AtMs = at, FrameIndex = r.FrameIndex });
                    index++;
                }

                string dir = Path.GetDirectoryName(Path.GetFullPath(pngPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                canvas.Flush();
                using (SKImage image = SKImage.FromBitmap(sheet))
                using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                using (FileStream fs = File.Create(pngPath))
                    data.SaveTo(fs);
            }
            finally
            {
                if (labelFont != null) labelFont.Dispose();
                if (labelPaint != null) labelPaint.Dispose();
                if (canvas != null) canvas.Dispose();
                if (sheet != null) sheet.Dispose();
            }
            return result;
        }

        /// <summary>Tek karenin BGRA baytlarını (sıkı paketli) tuvale (x, y)'ye çizer.</summary>
        private static void DrawFrameInto(SKCanvas canvas, byte[] bgra, int width, int height, int x, int y)
        {
            using (var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                int rowBytes = width * 4;
                IntPtr dst = bmp.GetPixels();
                for (int row = 0; row < height; row++)
                    Marshal.Copy(bgra, row * rowBytes, dst + row * bmp.RowBytes, rowBytes);
                canvas.DrawBitmap(bmp, x, y);
            }
        }
    }
}
