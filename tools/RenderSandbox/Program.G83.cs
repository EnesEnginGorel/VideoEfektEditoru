using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G83: şeffaf klip alttaki videonun üstünde. Test dizisi 320x180: sol üçte bir alfa 0, orta kırmızı alfa 128, sağ yeşil alfa 255,
    // üstte (y 10–50) sağa kayan beyaz alfa 128 kare. Arka plan mavi video.
    internal static partial class Program
    {
        private const int G83W = 320, G83H = 180;

        private static void G83Frames(string dir)
        {
            Directory.CreateDirectory(dir);
            const string square = "between(X,N*8,N*8+39)*between(Y,10,49)";
            Ffmpeg("-f lavfi -i \"color=c=black:s=320x180:r=30,format=rgba,geq="
                + "r='if(" + square + ",255,if(lt(X,107),90,if(lt(X,214),255,0)))':"
                + "g='if(" + square + ",255,if(lt(X,107),60,if(lt(X,214),0,255)))':"
                + "b='if(" + square + ",255,if(lt(X,107),30,0))':"
                + "a='if(" + square + ",128,if(lt(X,107),0,if(lt(X,214),128,255)))'\" -frames:v 30 -pix_fmt rgba \"" + System.IO.Path.Combine(dir, "kare_%04d.png") + "\"");
        }

        private static string G83Json(string path) { return path.Replace("\\", "\\\\"); }

        // Editördeki gerçek akış: video aç (mavi), üstüne şeffaf klip ekle
        private static EditorSession G83Scene(Media blue, string alphaPath, out string clip)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(blue.Fps), Effects, null, 1);
            Cmd(s, "setMedia", new JObject { ["path"] = blue.Path, ["fps"] = blue.Fps.ToString(), ["durationMs"] = blue.DurationMs, ["width"] = blue.Width, ["height"] = blue.Height }.ToString());
            string md = Cmd(s, "addMedia", "{\"path\":\"" + G83Json(alphaPath) + "\",\"kind\":\"video\",\"durationMs\":1000,\"width\":320,\"height\":180}");
            clip = Cmd(s, "addClip", "{\"media\":\"" + md + "\",\"startMs\":0,\"inMs\":0,\"outMs\":1000}");
            return s;
        }

        private static byte[] G83Render(ProjectDocument doc, long frame, GpuDevice dev, out string info)
        {
            using (var c = dev != null ? new Compositor(Effects, dev) : new Compositor(Effects))
            {
                RenderPrepareResult prep = c.Prepare(doc, G83W, G83H);
                if (!prep.Ok || prep.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", prep.Errors));
                var buf = new byte[G83W * G83H * 4];
                c.RenderFrame(buf, frame);
                if (c.ReadErrors.Count > 0) throw new InvalidOperationException("okuma: " + string.Join("; ", c.ReadErrors));
                info = c.BackendInfo;
                return buf;
            }
        }

        private static byte[] G83Render(ProjectDocument doc, long frame)
        {
            string info;
            return G83Render(doc, frame, null, out info);
        }

        private static int[] G83Px(byte[] bgra, int x, int y)   // R,G,B
        {
            int o = (y * G83W + x) * 4;
            return new int[] { bgra[o + 2], bgra[o + 1], bgra[o] };
        }

        private static bool G83Near(int[] got, int tolerance, params int[] expected)
        {
            return got.Select((v, i) => Math.Abs(v - expected[i])).Max() <= tolerance;
        }

        private static string G83S(int[] px) { return "(" + string.Join(",", px) + ")"; }

        private static int G83MaxDiff(byte[] a, byte[] b)
        {
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff = Math.Max(diff, Math.Abs(a[i] - b[i]));
            return diff;
        }

        private static void T_G83_Alpha()
        {
            Section("G83) şeffaf video / PNG dizisi: bileşik, CPU=GPU, belirlenimlilik, ana medya");
            string seqDir = System.IO.Path.Combine(_dir, "g83_dizi");
            G83Frames(seqDir);
            ImportResult alpha = MediaImporter.ImportSequence(System.IO.Path.Combine(seqDir, "kare_0001.png"), new FrameRate(30, 1));
            Media blue = ColorMedia("g83_mavi", "0x0000FF", 2, false, "320x180");

            string clip;
            EditorSession s = G83Scene(blue, alpha.WorkingCopyPath, out clip);
            byte[] px = G83Render(s.Snapshot(), 9);
            int[] bg = G83Px(px, 50, 120), half = G83Px(px, 160, 120), solid = G83Px(px, 270, 120);
            int[] under = G83Px(ReadFrame(blue.Path, G83W, G83H, blue.Fps, 9), 50, 120);
            Check("alfa 0 bölge: alttaki mavi aynen görünür " + G83S(bg) + " (saydamın rengi 90,60,30 karışmaz)", G83Near(bg, 2, under[0], under[1], under[2]), G83S(bg) + " alttaki " + G83S(under));
            Check("alfa 128 kırmızı + mavi = mor ≈ (128,0,127): " + G83S(half), G83Near(half, 3, 128, 0, 127), G83S(half));
            Check("alfa 255 yeşil: alttaki görünmez " + G83S(solid), G83Near(solid, 2, 0, 255, 0), G83S(solid));
            int[] square = G83Px(px, 90, 30);   // 9. karede beyaz kare x 72–111; altı saydam bölge → mavi üstüne %50 beyaz
            Check("hareketli yarı saydam beyaz kare (10. kare) mavi üstünde " + G83S(square), G83Near(square, 3, 128, 128, 255), G83S(square));

            // bilerek-boz: premultiply atlayan okuyucu. Aynı FFV1 baytları alfalı eki olmayan adla → kare okuyucu premultiply yapmaz
            string broken = System.IO.Path.Combine(_dir, "g83_premultiplysiz.mov");
            File.Copy(alpha.WorkingCopyPath, broken, true);
            string clipBroken;
            byte[] bad = G83Render(G83Scene(blue, broken, out clipBroken).Snapshot(), 9);
            int[] badHalf = G83Px(bad, 160, 120);
            Check("bilerek-boz: premultiply atlayan okuma mor kontrolünden KALIR " + G83S(badHalf), !G83Near(badHalf, 3, 128, 0, 127) && badHalf[0] > 250, G83S(badHalf));

            // Belirlenimlilik
            Check("G83-5 aynı belge iki ayrı Compositor'la bayt bayt aynı", Same(px, G83Render(s.Snapshot(), 9)));

            // PNG kanıtları (RenderService: önizleme/PNG yolu)
            string png = System.IO.Path.Combine(_dir, "g83_alfa_mavi_zemin.png");
            RenderFrameResult rf = RenderService.RenderFrameToPng(s.Snapshot(), Effects, (long)Math.Ceiling(TimeMap.MsOfFrame(blue.Fps, 3)), png);
            Check("g83_alfa_mavi_zemin.png yazıldı", rf.Ok && File.Exists(png), string.Join("; ", rf.Errors));
            Console.WriteLine("   PNG: " + png);

            // Opaklık + dönüşüm
            Cmd(s, "setTransform", "{\"id\":\"" + clip + "\",\"opacity\":0.5,\"scale\":0.5,\"x\":0.25,\"y\":0.75}");
            byte[] moved = G83Render(s.Snapshot(), 9);
            int[] mHalf = G83Px(moved, 80, 150), mSolid = G83Px(moved, 140, 150), mOut = G83Px(moved, 250, 50);
            // klip 160x90, merkez (80,135): orta bölge x 53–107, sağ bölge x 107–160. Opaklık 0,5: kırmızı etkin alfa 64, yeşil 128
            Check("opaklık 0,5 + küçültme/taşıma: orta " + G83S(mHalf) + " ≈ (64,0,191), sağ " + G83S(mSolid) + " ≈ (0,128,127), dışarısı mavi " + G83S(mOut),
                G83Near(mHalf, 3, 64, 0, 191) && G83Near(mSolid, 3, 0, 128, 127) && G83Near(mOut, 2, under[0], under[1], under[2]));

            // CPU ↔ GPU
            string reason;
            GpuDevice dev = GpuDevice.TryCreate(RenderBackend.Gpu, out reason);
            if (dev == null) Console.WriteLine("   BİLGİ  GPU yok (" + reason + "): parite atlandı");
            else
            {
                using (dev)
                {
                    string c1, clipPlain;
                    EditorSession plain = G83Scene(blue, alpha.WorkingCopyPath, out clipPlain);
                    byte[] g = G83Render(plain.Snapshot(), 9, dev, out c1);
                    int d1 = G83MaxDiff(px, g);
                    Check("G83-4 CPU = GPU, tam kare bindirme (en büyük fark " + d1 + " ≤ 2; " + c1 + ")", c1.StartsWith("GPU", StringComparison.Ordinal) && d1 <= 2);
                    string c2;
                    byte[] g2 = G83Render(s.Snapshot(), 9, dev, out c2);
                    int d2 = G83MaxDiff(moved, g2);
                    Check("G83-4 CPU = GPU, opaklık + dönüşüm (en büyük fark " + d2 + " ≤ 2)", c2.StartsWith("GPU", StringComparison.Ordinal) && d2 <= 2);
                }
            }

            // Klip efekti şeffaflığı korur (konum ve kanal kaydıran efektler)
            foreach (string effect in new[] { "shake", "rgbsplit" })
            {
                string c3;
                EditorSession fx = G83Scene(blue, alpha.WorkingCopyPath, out c3);
                Cmd(fx, "addEffect", "{\"effect\":\"" + effect + "\",\"clip\":\"" + c3 + "\",\"startMs\":0,\"seed\":7}");
                byte[] f = G83Render(fx.Snapshot(), 9);
                int[] left = G83Px(f, 40, 120);
                Check("klip efekti '" + effect + "' şeffaflığı bozmaz: saydam bölgede mavi " + G83S(left), G83Near(left, 3, under[0], under[1], under[2]), G83S(left));
            }

            // Şeffaf ANA medya: hızlı yol kullanılmaz, saydam yerde tuval arka planı
            var main = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(main, "setMedia", new JObject { ["path"] = alpha.WorkingCopyPath, ["fps"] = "30/1", ["durationMs"] = 1000, ["width"] = G83W, ["height"] = G83H }.ToString());
            Cmd(main, "setCanvas", "{\"width\":320,\"height\":180,\"background\":\"#FF8000\"}");
            ProjectDocument mainDoc = main.Snapshot();
            Check("şeffaf ana medya bileşik yoldan çizilir (hasAlpha=true, IsSimple=false)", mainDoc.Media.HasAlpha && RenderService.UsesCompositor(mainDoc));
            string mainPng = System.IO.Path.Combine(_dir, "g83_dizi_kare_10.png");
            rf = RenderService.RenderFrameToPng(mainDoc, Effects, (long)Math.Ceiling(TimeMap.MsOfFrame(new FrameRate(30, 1), 9)), mainPng);
            Check("g83_dizi_kare_10.png yazıldı (dizinin 10. karesi, turuncu tuval üstünde)", rf.Ok && File.Exists(mainPng), string.Join("; ", rf.Errors));
            Console.WriteLine("   PNG: " + mainPng);
            using (var bmp = SKBitmap.Decode(mainPng))
            {
                SKColor clear = bmp.GetPixel(50, 120), mixed = bmp.GetPixel(160, 120), sq = bmp.GetPixel(90, 30);
                Check("şeffaf ana medya: saydam yer tuval rengi (" + clear + "), yarı saydam kırmızı onunla karışır (" + mixed + "), kare 10'daki yerinde (" + sq + ")",
                    Math.Abs(clear.Red - 255) <= 2 && Math.Abs(clear.Green - 128) <= 2 && clear.Blue <= 2
                    && Math.Abs(mixed.Red - 255) <= 3 && Math.Abs(mixed.Green - 64) <= 3 && sq.Red >= 250 && Math.Abs(sq.Green - 192) <= 4 && Math.Abs(sq.Blue - 128) <= 4);
            }

            // Tek PNG (foto klip) alfayı korur
            var photo = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(photo, "setCanvas", "{\"width\":320,\"height\":180,\"background\":\"#0000FF\"}");
            string pm = Cmd(photo, "addMedia", "{\"path\":\"" + G83Json(System.IO.Path.Combine(seqDir, "kare_0001.png")) + "\",\"width\":320,\"height\":180}");
            Cmd(photo, "addClip", "{\"media\":\"" + pm + "\",\"startMs\":0,\"durationMs\":1000}");
            byte[] p = G83Render(photo.Snapshot(), 0);
            Check("tek PNG foto klibi alfayı korur: " + G83S(G83Px(p, 50, 120)) + " / " + G83S(G83Px(p, 160, 120)),
                G83Near(G83Px(p, 50, 120), 2, 0, 0, 255) && G83Near(G83Px(p, 160, 120), 3, 128, 0, 127));

            // Dışa aktarma: mp4'e bileşik yazılır
            string clipX;
            EditorSession export = G83Scene(blue, alpha.WorkingCopyPath, out clipX);
            string mp4 = System.IO.Path.Combine(_dir, "g83_export.mp4");
            ExportResult er = RenderService.Export(export.Snapshot(), Effects, new ExportOptions { OutputPath = mp4 }, null, CancellationToken.None);
            Check("dışa aktarma başarılı", er.Ok && File.Exists(mp4), string.Join("; ", er.Errors));
            byte[] back = ReadFrame(mp4, G83W, G83H, blue.Fps, 9);
            Check("mp4 karesi bileşik: mavi " + G83S(G83Px(back, 50, 120)) + ", mor " + G83S(G83Px(back, 160, 120)) + ", yeşil " + G83S(G83Px(back, 270, 120)),
                G83Near(G83Px(back, 50, 120), 6, under[0], under[1], under[2]) && G83Near(G83Px(back, 160, 120), 6, 128, 0, 127) && G83Near(G83Px(back, 270, 120), 6, 0, 255, 0));

            G83Speed();
        }

        // G83-12: 1080p alfalı kopyayı okuma hızı (premultiply dahil). Kapı değil, ölçüm; VFX_PERF_STRICT=1 iken 33 ms kapısı.
        private static void G83Speed()
        {
            string dir = System.IO.Path.Combine(_dir, "g83_hiz");
            Directory.CreateDirectory(dir);
            Ffmpeg("-f lavfi -i \"testsrc2=s=1920x1080:r=30,format=rgba,colorchannelmixer=aa=0.5\" -frames:v 60 -pix_fmt rgba \"" + System.IO.Path.Combine(dir, "kare_%04d.png") + "\"");
            ImportResult r = MediaImporter.ImportSequence(System.IO.Path.Combine(dir, "kare_0001.png"), new FrameRate(30, 1));
            var buf = new byte[1920 * 1080 * 4];
            var sw = new Stopwatch();
            int n = 0;
            using (var reader = new FrameReader(r.WorkingCopyPath, 1920, 1080, new FrameRate(30, 1), 0, "bt709"))
            {
                if (!reader.ReadFrame(buf)) throw new InvalidOperationException("okunamadı: " + reader.LastError);
                sw.Start();
                while (reader.ReadFrame(buf)) n++;
                sw.Stop();
            }
            double ms = sw.Elapsed.TotalMilliseconds / Math.Max(1, n);
            var pre = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) FrameReader.Premultiply(buf, buf.Length);
            pre.Stop();
            long size = new FileInfo(r.WorkingCopyPath).Length;
            Console.WriteLine("   BİLGİ  1080p alfalı okuma: " + Inv(ms) + " ms/kare (premultiply tek başına " + Inv(pre.Elapsed.TotalMilliseconds / 20) + " ms); kopya "
                + Inv(size / 1024.0 / 1024.0 / 2.0) + " MB/sn (testsrc2)");
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Check("G83-12 1080p alfalı kare okundu (" + n + " kare)" + (strict ? ", ≤ 33 ms/kare" : ""), n == 59 && (!strict || ms <= 33));
        }
    }
}
