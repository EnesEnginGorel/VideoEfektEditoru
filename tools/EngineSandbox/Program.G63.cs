using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Keying;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace EngineSandbox
{
    // G63: renk anahtarı — KeyColorEstimator, KeyColorService (video/foto, hata), damlalık örnekleme (SampleCanvasColor), ProjectLint kuralları.
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır.
    internal static partial class Program
    {
        private static string _g63Dir;

        private static void T_G63()
        {
            _g63Dir = Path.Combine(_outDir, "G63");
            Directory.CreateDirectory(_g63Dir);
            G63_Estimator();
            G63_Service();
            G63_Sample();
            G63_Lint();
        }

        // ---------------------------------------------------------------- yardımcılar

        private const int FW = 640, FH = 360;

        private static byte[] G63Frame(SKColor bg, Action<byte[]> paint = null)
        {
            var f = new byte[FW * FH * 4];
            for (int i = 0; i < f.Length; i += 4) { f[i] = bg.Blue; f[i + 1] = bg.Green; f[i + 2] = bg.Red; f[i + 3] = 255; }
            if (paint != null) paint(f);
            return f;
        }

        private static void G63Rect(byte[] f, int x0, int y0, int x1, int y1, SKColor c)
        {
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) { int i = (y * FW + x) * 4; f[i] = c.Blue; f[i + 1] = c.Green; f[i + 2] = c.Red; f[i + 3] = 255; }
        }

        private static int G63Near(KeyColorEstimate e, SKColor target)
        {
            return Math.Max(Math.Abs(e.R - target.Red), Math.Max(Math.Abs(e.G - target.Green), Math.Abs(e.B - target.Blue)));
        }

        /// <summary>Sabit tohumlu gürültü: her kanala ±amp (LCG; System.Random yok).</summary>
        private static byte[] G63Noisy(byte[] src, int amp, uint seed)
        {
            var o = (byte[])src.Clone();
            uint s = seed;
            for (int i = 0; i < o.Length; i += 4)
                for (int c = 0; c < 3; c++)
                {
                    s = s * 1664525u + 1013904223u;
                    int d = (int)((s >> 8) % (uint)(2 * amp + 1)) - amp;
                    o[i + c] = (byte)Math.Max(0, Math.Min(255, o[i + c] + d));
                }
            return o;
        }

        private static string G63Png(string name, SKColor bg, SKColor box)
        {
            string path = Path.Combine(_g63Dir, name);
            using (var bmp = new SKBitmap(new SKImageInfo(320, 180, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (var c = new SKCanvas(bmp))
                {
                    c.Clear(bg);
                    using (var p = new SKPaint { Color = box }) c.DrawRect(new SKRect(110, 50, 210, 130), p);
                }
                using (var img = SKImage.FromBitmap(bmp))
                using (var data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (var fs = File.Create(path)) data.SaveTo(fs);
            }
            return path;
        }

        // ---------------------------------------------------------------- 1. KeyColorEstimator

        private static void G63_Estimator()
        {
            Section("G63 KeyColorEstimator: zemin rengi tahmini");
            var obj = new SKColor(220, 20, 20);
            SKColor[] grounds = { new SKColor(0x00, 0xB1, 0x40), new SKColor(0x00, 0x47, 0xBB), SKColors.Black, SKColors.White };
            string[] names = { "yeşil #00B140", "mavi #0047BB", "siyah", "beyaz" };
            for (int k = 0; k < grounds.Length; k++)
            {
                SKColor bg = grounds[k];
                byte[] f = G63Frame(bg, b => G63Rect(b, 200, 100, 440, 260, obj));
                KeyColorEstimate e = KeyColorEstimator.Estimate(f, FW, FH, FW * 4);
                Check("tahmin " + names[k] + ": kanal başına ≤ 6/255 (" + e.Color + "), kapsama ≥ 0.95, uyarı yok", G63Near(e, bg) <= 6 && e.Coverage >= 0.95 && e.Warning == null, e.Color + " cov " + e.Coverage);
                byte[] noisy = G63Noisy(f, 10, 7);
                KeyColorEstimate en = KeyColorEstimator.Estimate(noisy, FW, FH, FW * 4);
                Check("gürültülü (±10, sabit tohum) " + names[k] + ": ≤ 8/255 (" + en.Color + "), kapsama ≥ 0.6", G63Near(en, bg) <= 8 && en.Coverage >= 0.6, en.Color + " cov " + en.Coverage);
            }

            // aynı girdi iki kez → aynı sonuç
            byte[] same = G63Noisy(G63Frame(grounds[0], b => G63Rect(b, 200, 100, 440, 260, obj)), 10, 99);
            KeyColorEstimate a1 = KeyColorEstimator.Estimate(same, FW, FH, FW * 4), a2 = KeyColorEstimator.Estimate(same, FW, FH, FW * 4);
            Check("belirlenimli: aynı kare iki kez → aynı renk, kapsama, güven", a1.Color == a2.Color && a1.Coverage == a2.Coverage && a1.Confidence == a2.Confidence);

            // kenarı yarı yeşil yarı mavi: tek baskın renk yok
            byte[] half = G63Frame(grounds[0], b => G63Rect(b, FW / 2, 0, FW, FH, grounds[1]));
            KeyColorEstimate eh = KeyColorEstimator.Estimate(half, FW, FH, FW * 4);
            Check("kenarı yarı yeşil yarı mavi: Coverage < 0.6 (" + eh.Coverage.ToString("0.00", CultureInfo.InvariantCulture) + ")", eh.Coverage < 0.6 && eh.Coverage > 0.4, eh.Coverage.ToString("0.00", CultureInfo.InvariantCulture));
            // eşitlikte küçük kova dizini kazanır: mavi (kova 279) < yeşil (kova 712) → mavi
            Check("eşitlikte küçük kova dizini kazanır (belirlenimli): mavi seçildi", G63Near(eh, grounds[1]) <= 6, eh.Color);

            // bilerek-boz: kenarı rastgele çok renkli → güven düşük + uyarı; temiz zeminde uyarı yok
            var rnd = new byte[FW * FH * 4];
            uint s = 4242;
            for (int i = 0; i < rnd.Length; i += 4)
            {
                s = s * 1664525u + 1013904223u; rnd[i] = (byte)(s >> 24);
                s = s * 1664525u + 1013904223u; rnd[i + 1] = (byte)(s >> 24);
                s = s * 1664525u + 1013904223u; rnd[i + 2] = (byte)(s >> 24);
                rnd[i + 3] = 255;
            }
            KeyColorEstimate er = KeyColorEstimator.Estimate(rnd, FW, FH, FW * 4);
            Check("bilerek-boz: kenarı rastgele çok renkli → Confidence düşük (" + er.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + ") + 'Kenarda baskın bir zemin rengi yok' uyarısı",
                er.Confidence < 0.5 && er.Coverage < KeyColorEstimator.LowCoverage && er.Warning != null && er.Warning.Contains("Kenarda baskın bir zemin rengi yok"), er.Warning);
            KeyColorEstimate clean = KeyColorEstimator.Estimate(G63Frame(grounds[0]), FW, FH, FW * 4);
            Check("temiz zeminde güven yüksek (≥ 0.9), uyarı yok", clean.Confidence >= 0.9 && clean.Warning == null);

            // stride > genişlik × 4 (satır dolgusu) doğru okunur
            var padded = new byte[(FW * 4 + 64) * FH];
            for (int y = 0; y < FH; y++)
                for (int x = 0; x < FW; x++) { int i = y * (FW * 4 + 64) + x * 4; padded[i] = 0x40; padded[i + 1] = 0xB1; padded[i + 2] = 0x00; padded[i + 3] = 255; }
            KeyColorEstimate ep = KeyColorEstimator.Estimate(padded, FW, FH, FW * 4 + 64);
            Check("stride satır dolgulu karede doğru tahmin (#00B140)", G63Near(ep, grounds[0]) <= 2, ep.Color);
            bool threw = false;
            try { KeyColorEstimator.Estimate(new byte[10], FW, FH, FW * 4); } catch (ArgumentException) { threw = true; }
            Check("bilerek-boz: çok kısa tampon → anlaşılır ArgumentException", threw);
        }

        // ---------------------------------------------------------------- 2. KeyColorService

        private static EditorSession G63Project(out string imageClip, string imagePath)
        {
            EditorSession s = G65Videoless("16:9", 4000);
            s.Execute("addMedia", JObject.FromObject(new { path = imagePath, kind = "image", width = 320, height = 180 }));
            CommandResult c = s.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = 0, durationMs = 3000 }));
            imageClip = c.CreatedIds[0];
            return s;
        }

        private static void G63_Service()
        {
            Section("G63 KeyColorService: foto + video klibi, hatalar");
            string green = G63Png("yesil.png", new SKColor(0x00, 0xB1, 0x40), new SKColor(220, 20, 20));
            string clipId;
            EditorSession s = G63Project(out clipId, green);
            string before = s.Document.ToJson();
            KeyColorResult r = KeyColorService.EstimateForClip(s.Document, clipId, 1000);
            Check("foto klibi: yeşil perde #00B140 (≤ 3/255), kapsama ≥ 0.95", r.Ok && G63Near(r.Estimate, new SKColor(0x00, 0xB1, 0x40)) <= 3 && r.Estimate.Coverage >= 0.95, r.Ok ? r.Estimate.Color : r.Errors[0].Message);
            Check("belgeyi DEĞİŞTİRMEZ (yalnız okuma)", s.Document.ToJson() == before);
            JObject j = r.ToJObject(clipId);
            Check("JSON şeması: ok, clip, atMs, color, coverage, confidence (warning yok)", (bool)j["ok"] && (string)j["clip"] == clipId && j["atMs"] != null && (string)j["color"] == r.Estimate.Color && j["coverage"] != null && j["confidence"] != null && j["warning"] == null, j.ToString());

            // video klibi
            string video = Path.Combine(_g63Dir, "yesil.mp4");
            if (!File.Exists(video)) G65Ffmpeg("-f lavfi -i \"color=c=0x00B140:s=320x180:r=30:d=2\" -c:v libx264 -pix_fmt yuv420p \"" + video + "\"");
            EditorSession sv = G65Videoless("16:9", 4000);
            sv.Execute("addMedia", JObject.FromObject(new { path = video, kind = "video", width = 320, height = 180, durationMs = 2000 }));
            CommandResult cv = sv.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = 0 }));
            KeyColorResult rv = KeyColorService.EstimateForClip(sv.Document, cv.CreatedIds[0], 500);
            Check("video klibi: yeşil perde (≤ 6/255; sıkıştırma payı) ve atMs = 500", rv.Ok && G63Near(rv.Estimate, new SKColor(0x00, 0xB1, 0x40)) <= 6 && rv.UsedAtMs == 500, rv.Ok ? rv.Estimate.Color : rv.Errors[0].Message);
            KeyColorResult rOut = KeyColorService.EstimateForClip(sv.Document, cv.CreatedIds[0], 99999);
            Check("klibin dışındaki an klibe sıkıştırılır (son kare, hata yok)", rOut.Ok && rOut.UsedAtMs < 2000, rOut.Ok ? rOut.UsedAtMs + "" : rOut.Errors[0].Message);

            // çok renkli foto: uyarı
            string multi = Path.Combine(_g63Dir, "cokrenk.png");
            using (var bmp = new SKBitmap(new SKImageInfo(320, 180, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                uint seed = 77;
                for (int y = 0; y < 180; y++)
                    for (int x = 0; x < 320; x++)
                    {
                        seed = seed * 1664525u + 1013904223u; byte r1 = (byte)(seed >> 24);
                        seed = seed * 1664525u + 1013904223u; byte g1 = (byte)(seed >> 24);
                        seed = seed * 1664525u + 1013904223u; byte b1 = (byte)(seed >> 24);
                        bmp.SetPixel(x, y, new SKColor(r1, g1, b1));
                    }
                using (var img = SKImage.FromBitmap(bmp)) using (var data = img.Encode(SKEncodedImageFormat.Png, 100)) using (var fs = File.Create(multi)) data.SaveTo(fs);
            }
            string multiClip;
            EditorSession sm = G63Project(out multiClip, multi);
            KeyColorResult rm = KeyColorService.EstimateForClip(sm.Document, multiClip, 0);
            Check("bilerek-boz: çok renkli foto → Ok ama uyarılı, güven düşük; JSON'da warning var", rm.Ok && rm.Estimate.LowConfidence && rm.Estimate.Confidence < 0.5 && rm.ToJObject(multiClip)["warning"] != null, rm.Ok ? rm.Estimate.Warning : rm.Errors[0].Message);

            // hatalar: anlaşılır Türkçe + öneri
            KeyColorResult bad = KeyColorService.EstimateForClip(s.Document, "cl_9", 0);
            EngineError e0 = bad.Errors.FirstOrDefault();
            Check("bilerek-boz: olmayan klip 'cl_9' → NOT_FOUND + 'cl_1' önerisi (bunu mu demek istediniz)", !bad.Ok && e0 != null && e0.Code == "NOT_FOUND" && e0.Hint != null && e0.Hint.Contains(clipId), e0 == null ? "hata yok" : e0.Message + " | " + e0.Hint);
            Check("hata JSON'u: {ok:false, errors:[…]}", !(bool)bad.ToJObject("cl_9")["ok"] && bad.ToJObject("cl_9")["errors"] != null);
            string gone = Path.Combine(_g63Dir, "silinecek.png");
            File.Copy(green, gone, true);
            string goneClip;
            EditorSession sg = G63Project(out goneClip, gone);
            File.Delete(gone);
            KeyColorResult noFile = KeyColorService.EstimateForClip(sg.Document, goneClip, 0);
            Check("bilerek-boz: medya dosyası silinmiş → NOT_FOUND + dosya yolu + öneri", !noFile.Ok && noFile.Errors[0].Code == "NOT_FOUND" && noFile.Errors[0].Message.Contains("silinecek.png") && !string.IsNullOrEmpty(noFile.Errors[0].Hint), noFile.Ok ? "" : noFile.Errors[0].Message);
        }

        // ---------------------------------------------------------------- 3. damlalık örneklemesi

        private static void G63_Sample()
        {
            Section("G63 damlalık: SampleCanvasColor (efektsiz kare)");
            string green = G63Png("yesil2.png", new SKColor(0x00, 0xB1, 0x40), new SKColor(220, 20, 20));
            string clipId;
            EditorSession s = G63Project(out clipId, green);
            KeyColorService.SampleResult bg = KeyColorService.SampleCanvasColor(s.Snapshot(), G65Effects, 500, 0.05, 0.05);
            Check("zeminden örnek: #00B140 (± 3)", bg.Ok && G63Hex(bg.Color, new SKColor(0x00, 0xB1, 0x40), 3), bg.Ok ? bg.Color : bg.Errors[0].Message);
            KeyColorService.SampleResult obj = KeyColorService.SampleCanvasColor(s.Snapshot(), G65Effects, 500, 0.5, 0.5);
            Check("nesneden örnek: kırmızı (220,20,20; ± 3)", obj.Ok && G63Hex(obj.Color, new SKColor(220, 20, 20), 3), obj.Ok ? obj.Color : obj.Errors[0].Message);

            // klibe renk anahtarı konunca örnek HÂLÂ zemin rengi (efektsiz): damlalık anahtarlanmış (siyah) pikseli okumamalı
            CommandResult ck = s.Execute("addEffect", JObject.FromObject(new { effect = "colorkey", clip = clipId, startMs = 0, durationMs = 3000 }));
            Check("colorkey klibe eklendi", ck.Ok, ck.Ok ? "" : ck.Errors[0].Message);
            KeyColorService.SampleResult withKey = KeyColorService.SampleCanvasColor(s.Snapshot(), G65Effects, 500, 0.05, 0.05);
            Check("renk anahtarlı klipte de zemin örneği #00B140 (damlalık EFEKTSİZ kareden okur)", withKey.Ok && G63Hex(withKey.Color, new SKColor(0x00, 0xB1, 0x40), 3), withKey.Ok ? withKey.Color : withKey.Errors[0].Message);
            // bilerek-boz: aynı kare EFEKTLİ çizilirse zemin saydam → siyah (damlalığın neden efektsiz olması gerektiğinin kanıtı)
            string png = Path.Combine(_g63Dir, "efektli.png");
            MyProject.Engine.Render.RenderFrameResult rr = MyProject.Engine.Render.RenderService.RenderFrameToPng(s.Snapshot(), G65Effects, 500, png, 180);
            byte[] px = G63ReadPixel(png, 4, 4);
            Check("bilerek-boz: efektli çizimde zemin SİYAH (anahtar çalışıyor): (" + px[0] + "," + px[1] + "," + px[2] + ")", rr.Ok && px[0] <= 3 && px[1] <= 3 && px[2] <= 3, string.Join(",", px));

            KeyColorService.SampleResult oob = KeyColorService.SampleCanvasColor(s.Snapshot(), G65Effects, 500, 1.5, 0.5);
            Check("bilerek-boz: konum 1.5 (aralık dışı) → OUT_OF_RANGE + geçerli aralık", !oob.Ok && oob.Errors[0].Code == "OUT_OF_RANGE" && oob.Errors[0].Hint.Contains("0..1"), oob.Ok ? "" : oob.Errors[0].Message);
        }

        private static bool G63Hex(string hex, SKColor t, int tol)
        {
            if (hex == null || hex.Length != 7) return false;
            int r = int.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int g = int.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int b = int.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Math.Abs(r - t.Red) <= tol && Math.Abs(g - t.Green) <= tol && Math.Abs(b - t.Blue) <= tol;
        }

        private static byte[] G63ReadPixel(string png, int x, int y)
        {
            using (var bmp = SKBitmap.Decode(png))
            {
                SKColor c = bmp.GetPixel(x, y);
                return new[] { c.Red, c.Green, c.Blue };
            }
        }

        // ---------------------------------------------------------------- 4. ProjectLint

        private static void G63_Lint()
        {
            Section("G63 ProjectLint: COLORKEY_ON_TRACK, COLORKEY_MIX, COLORKEY_NOTHING_BELOW");
            string green = G63Png("yesil3.png", new SKColor(0x00, 0xB1, 0x40), new SKColor(220, 20, 20));
            Func<EditorSession, string, LintFinding> find = (sess, kind) => ProjectLint.CheckStatic(sess.Document).FirstOrDefault(f => f.Kind == kind);

            // iyi örnek: altta klip var, üstte colorkey'li klip, Mix 1 → üç kuralın hiçbiri
            EditorSession good = G65Videoless("16:9", 6000);
            good.Execute("addMedia", JObject.FromObject(new { path = green, kind = "image", width = 320, height = 180 }));
            good.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = 0, durationMs = 5000 }));
            CommandResult top = good.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = 0, durationMs = 5000 }));   // çakışınca YENİ (üst) iz
            string topClip = top.CreatedIds[0];
            good.Execute("addEffect", JObject.FromObject(new { effect = "colorkey", clip = topClip, startMs = 0, durationMs = 5000 }));
            Check("iyi örnek (altta klip var, klipte, Mix 100): üç colorkey bulgusu da YOK",
                find(good, "COLORKEY_ON_TRACK") == null && find(good, "COLORKEY_MIX") == null && find(good, "COLORKEY_NOTHING_BELOW") == null,
                string.Join(",", ProjectLint.CheckStatic(good.Document).Select(f => f.Kind)));

            // COLORKEY_ON_TRACK
            EditorSession onTrack = G65Videoless("16:9", 6000);
            onTrack.Execute("addMedia", JObject.FromObject(new { path = green, kind = "image", width = 320, height = 180 }));
            onTrack.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = 0, durationMs = 5000 }));
            CommandResult tr = onTrack.Execute("addEffect", JObject.FromObject(new { effect = "colorkey", startMs = 0, durationMs = 3000 }));
            LintFinding f1 = find(onTrack, "COLORKEY_ON_TRACK");
            Check("bilerek-boz: colorkey EFEKT İZİNDE → COLORKEY_ON_TRACK (uyarı) + 'klibe ekleyin' önerisi", tr.Ok && f1 != null && f1.Severity == LintFinding.Warning && f1.Message.Contains("klibe ekleyin"), f1 == null ? "bulgu yok" : f1.Message);

            // COLORKEY_MIX
            EditorSession mix = G65Videoless("16:9", 6000);
            mix.Execute("addMedia", JObject.FromObject(new { path = green, kind = "image", width = 320, height = 180 }));
            mix.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = 0, durationMs = 5000 }));
            CommandResult mc = mix.Execute("addEffect", JObject.FromObject(new { effect = "colorkey", clip = "cl_1", startMs = 0, durationMs = 5000, mix = 0.5 }));
            LintFinding f2 = find(mix, "COLORKEY_MIX");
            Check("bilerek-boz: klipteki colorkey Mix %50 → COLORKEY_MIX (uyarı) + Tolerans/Yumuşaklık önerisi", mc.Ok && f2 != null && f2.Severity == LintFinding.Warning && f2.Message.Contains("Tolerans"), f2 == null ? "bulgu yok" : f2.Message);
            Check("aynı projede Mix 1'e dönünce COLORKEY_MIX kalkar", mix.Execute("setItem", JObject.FromObject(new { id = "fx_1", mix = 1.0 })).Ok && find(mix, "COLORKEY_MIX") == null);

            // COLORKEY_NOTHING_BELOW
            LintFinding f3 = find(mix, "COLORKEY_NOTHING_BELOW");
            Check("bilerek-boz: klibin altında başka görüntü yok → COLORKEY_NOTHING_BELOW (BİLGİ düzeyi)", f3 != null && f3.Severity == LintFinding.Info && f3.Message.Contains("siyah"), f3 == null ? "bulgu yok" : f3.Message);
            // altına klip konunca kalkar (yukarıdaki 'good' projede yoktu)
            Check("altında klip olan klipte COLORKEY_NOTHING_BELOW YOK", find(good, "COLORKEY_NOTHING_BELOW") == null);
            // gizli alt iz sayılmaz
            string lowerTrack = good.Document.Tracks.First(t => t.Kind == "video").Id;
            good.Execute("setTrack", JObject.FromObject(new { id = lowerTrack, hidden = true }));
            Check("alttaki iz GİZLİYSE altında görüntü sayılmaz → bilgi çıkar", find(good, "COLORKEY_NOTHING_BELOW") != null);

            // colorkey tekrarı "repeated_effect" sayılmaz (sürekli efekt)
            EditorSession many = G65Videoless("16:9", 20000);
            many.Execute("addMedia", JObject.FromObject(new { path = green, kind = "image", width = 320, height = 180 }));
            for (int i = 0; i < 4; i++) many.Execute("addClip", JObject.FromObject(new { media = "md_1", startMs = i * 3000, durationMs = 2500 }));
            foreach (ClipItem c in many.Document.Tracks.SelectMany(t => t.Clips).ToList())
                many.Execute("addEffect", JObject.FromObject(new { effect = "colorkey", clip = c.Id, startMs = 0, durationMs = 2000 }));
            Check("klip başına colorkey (4 kez / 60 sn) 'repeated_effect' uyarısı vermez", ProjectLint.CheckStatic(many.Document).All(f => f.Kind != "repeated_effect"));
        }
    }
}
