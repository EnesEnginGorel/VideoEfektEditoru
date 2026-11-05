using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    // G40 · Compositor: çok klip, görsel, dönüşüm, maske, kamera, keyframe; ışık lineer uzayda.
    // Tüm piksel kontrolleri HAM karelerde (mp4 değil) yapılır; her sahne için bir PNG şeridi %TEMP%\RenderSandbox\g40_*.png olarak yazılır.
    internal static partial class Program
    {
        private const int CW = 320, CH = 180;

        private static EditorSession NewSession()
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + CW + ",\"height\":" + CH + ",\"background\":\"#000000\"}");
            return s;
        }

        /// <summary>Komutu çalıştırır, hata varsa istisna fırlatır, ilk oluşan kimliği döner.</summary>
        private static string Cmd(EditorSession s, string name, string argsJson)
        {
            CommandResult r = s.Execute(name, JObject.Parse(argsJson));
            if (!r.Ok) throw new InvalidOperationException(name + " " + argsJson + " -> " + string.Join("; ", r.Errors));
            return r.CreatedIds.FirstOrDefault();
        }

        private static string AddMediaCmd(EditorSession s, Media m, string kind = "video")
        {
            return Cmd(s, "addMedia", new JObject
            {
                ["path"] = m.Path, ["kind"] = kind, ["durationMs"] = kind == "image" ? (long?)null : m.DurationMs, ["width"] = m.Width, ["height"] = m.Height
            }.ToString());
        }

        private static string AddClipCmd(EditorSession s, string media, long startMs, long inMs, long outMs, string track = null)
        {
            var a = new JObject { ["media"] = media, ["startMs"] = startMs, ["inMs"] = inMs, ["outMs"] = outMs };
            if (track != null) a["track"] = track;
            return Cmd(s, "addClip", a.ToString());
        }

        private static string VideoTrackOf(EditorSession s, string clipId)
        {
            Track t;
            s.Document.FindClip(clipId, out t);
            return t.Id;
        }

        // ffmpeg RGB→YUV'da etiketsiz kalırsa BT.601 kullanır; çalışma kopyası BT.709 okur ve renkler kayar (kırmızıya yeşil karışır).
        // Test renklerini temiz tutmak için kaynağı açıkça BT.709 dönüştürüp etiketleriz.
        private const string Bt709Scale = "scale=out_color_matrix=bt709:out_range=tv";
        private const string Bt709Tags = " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv";

        private static Media ColorMedia(string name, string color, int seconds = 2, bool withAudio = false, string size = "320x180")
        {
            string src = System.IO.Path.Combine(_dir, name + "_src.mp4");
            string args = "-f lavfi -i \"color=c=" + color + ":size=" + size + ":rate=30:duration=" + seconds + "\"";
            if (withAudio) args += " -f lavfi -i \"sine=frequency=440:duration=" + seconds + "\" -c:a aac -shortest";
            Ffmpeg(args + " -vf " + Bt709Scale + " -c:v libx264 -pix_fmt yuv420p" + Bt709Tags + " \"" + src + "\"");
            return Import(src);
        }

        /// <summary>Sol yarı mavi, sağ yarı kırmızı 320x180 video: yönü (döndürme, ayna) gösterir.</summary>
        private static Media SplitMedia()
        {
            string src = System.IO.Path.Combine(_dir, "split_src.mp4");
            Ffmpeg("-f lavfi -i \"color=c=blue:size=160x180:rate=30:duration=2\" -f lavfi -i \"color=c=red:size=160x180:rate=30:duration=2\""
                + " -filter_complex \"hstack," + Bt709Scale + "\" -c:v libx264 -pix_fmt yuv420p" + Bt709Tags + " \"" + src + "\"");
            return Import(src);
        }

        /// <summary>1 sn kırmızı, 1 sn yeşil, 1 sn mavi, 1 sn sarı (4 sn): hız ve kesim kaynağını renkle gösterir.</summary>
        private static Media Seq4Media()
        {
            string src = System.IO.Path.Combine(_dir, "seq4_src.mp4");
            string[] colors = { "red", "green", "blue", "yellow" };
            var sb = new StringBuilder();
            foreach (string c in colors) sb.Append("-f lavfi -i \"color=c=" + c + ":size=320x180:rate=30:duration=1\" ");
            Ffmpeg(sb + "-filter_complex \"[0:v][1:v][2:v][3:v]concat=n=4:v=1," + Bt709Scale + "[v]\" -map \"[v]\" -c:v libx264 -pix_fmt yuv420p" + Bt709Tags + " \"" + src + "\"");
            return Import(src);
        }

        private static byte[] RenderAt(ProjectDocument doc, long ms, int w = CW, int h = CH)
        {
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult prep = c.Prepare(doc, w, h);
                if (!prep.Ok) throw new InvalidOperationException("Prepare: " + string.Join("; ", prep.Errors));
                var buf = new byte[w * h * 4];
                c.RenderFrame(buf, TimeMap.FrameAtMs(new FrameRate(30, 1), ms));
                if (c.ReadErrors.Count > 0) throw new InvalidOperationException("okuma: " + string.Join("; ", c.ReadErrors));
                return buf;
            }
        }

        private static int[] Px(byte[] bgra, int x, int y, int w = CW)
        {
            int i = (y * w + x) * 4;
            return new[] { (int)bgra[i + 2], (int)bgra[i + 1], (int)bgra[i] };
        }

        private static bool Near(int[] px, int r, int g, int b, int tol = 14)
        {
            return Math.Abs(px[0] - r) <= tol && Math.Abs(px[1] - g) <= tol && Math.Abs(px[2] - b) <= tol;
        }

        private static string Rgb(int[] p) { return "(" + p[0] + "," + p[1] + "," + p[2] + ")"; }

        private static void Pix(string name, byte[] frame, int x, int y, int r, int g, int b, int tol = 14, int w = CW)
        {
            int[] p = Px(frame, x, y, w);
            Check(name + " piksel (" + x + "," + y + ") = " + Rgb(p) + " ≈ (" + r + "," + g + "," + b + ")", Near(p, r, g, b, tol));
        }

        private static void SaveStrip(string name, int w, int h, params byte[][] frames)
        {
            int gap = 4, n = frames.Length;
            int sw = n * w + (n - 1) * gap;
            var strip = new byte[sw * h * 4];
            for (int i = 3; i < strip.Length; i += 4) strip[i] = 255;
            for (int f = 0; f < n; f++)
                for (int y = 0; y < h; y++)
                    Buffer.BlockCopy(frames[f], y * w * 4, strip, (y * sw + f * (w + gap)) * 4, w * 4);
            string path = System.IO.Path.Combine(_dir, name);
            RenderService.WritePng(strip, sw, h, path);
            Console.WriteLine("   PNG: " + path);
        }

        private static void EffectOn(EditorSession s, string effect, string extra = null)
        {
            // Zarf: 2 sn boyunca tam güçte (uEnv = 1); animasyon testleri zamanı keyframe ile verir
            Cmd(s, "addEffect", "{\"effect\":\"" + effect + "\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":2000,\"decayMs\":1,\"curve\":\"linear\"}"
                + (extra != null ? "," + extra : "") + "}");
        }

        // ---------------------------------------------------------------- 20) Compositor

        private static void T20_Compose()
        {
            Section("20) Compositor: çok klip, dönüşüm, kırpma, hız, kesim, keyframe, maske, klip efekti, ayar katmanı, kamera");
            Media red = ColorMedia("g40_red", "red"), blue = ColorMedia("g40_blue", "blue"), green = ColorMedia("g40_green", "green");
            Media split = SplitMedia(), seq = Seq4Media();

            // a) kesme: iki klip art arda aynı izde
            {
                EditorSession s = NewSession();
                string mr = AddMediaCmd(s, red), mb = AddMediaCmd(s, blue);
                string c1 = AddClipCmd(s, mr, 0, 0, 1000);
                string trk = VideoTrackOf(s, c1);
                AddClipCmd(s, mb, 1000, 0, 1000, trk);
                ProjectDocument d = s.Snapshot();
                byte[] f0 = RenderAt(d, 500), f1 = RenderAt(d, 1500), f2 = RenderAt(d, 1000), f3 = RenderAt(d, 2500);
                Console.WriteLine("   kesme:");
                Pix("   500 ms kırmızı", f0, 160, 90, 254, 0, 0);
                Pix("   1500 ms mavi", f1, 160, 90, 0, 0, 254);
                Pix("   1000 ms (ikinci klibin ilk karesi) mavi", f2, 160, 90, 0, 0, 254);
                Pix("   2500 ms (klip yok) arka plan siyah", f3, 160, 90, 0, 0, 0, 2);
                SaveStrip("g40_kesme.png", CW, CH, f0, f1, f3);
            }

            // b) PiP + dönüşümler (kırmızı zemin, üstünde mavi)
            {
                EditorSession s = PipSession(red, blue, out string pip);
                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5}");
                byte[] f = RenderAt(s.Snapshot(), 500);
                Console.WriteLine("   PiP (scale 0,5, merkez 0,5/0,5):");
                Pix("   merkez mavi", f, 160, 90, 0, 0, 254);
                Pix("   sol-üst iç köşe (83,48) mavi", f, 83, 48, 0, 0, 254);
                Pix("   sağ-alt iç köşe (236,131) mavi", f, 236, 131, 0, 0, 254);
                Pix("   sol dış (76,90) kırmızı", f, 76, 90, 254, 0, 0);
                Pix("   üst dış (160,41) kırmızı", f, 160, 41, 254, 0, 0);
                // ±1 piksel kenar: mavi bölgenin yatay genişliği 160 olmalı
                int first = -1, last = -1;
                for (int x = 0; x < CW; x++) if (Px(f, x, 90)[2] > 127) { if (first < 0) first = x; last = x; }
                Check("   mavi bölge genişliği " + (last - first + 1) + " px (beklenen 160 ± 1), x " + first + ".." + last, Math.Abs((last - first + 1) - 160) <= 1 && Math.Abs(first - 80) <= 1);

                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5,\"x\":0.25,\"y\":0.5}");
                byte[] fx = RenderAt(s.Snapshot(), 500);
                Pix("   x=0,25: sol çeyrek merkezi (80,90) mavi", fx, 80, 90, 0, 0, 254);
                Pix("   x=0,25: sağ (240,90) kırmızı zemin", fx, 240, 90, 254, 0, 0);
                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5,\"x\":0.5,\"opacity\":0.5}");
                byte[] fo = RenderAt(s.Snapshot(), 500);
                Pix("   opacity 0,5: mavi/kırmızı yarı yarıya karışır", fo, 160, 90, 125, 0, 125, 16);
                SaveStrip("g40_pip.png", CW, CH, f, fx, fo);
            }

            // c) yön: döndürme, ayna, kırpma (sol mavi / sağ kırmızı klip)
            {
                EditorSession s = NewSession();
                string c = AddClipCmd(s, AddMediaCmd(s, split), 0, 0, 2000);
                byte[] plain = RenderAt(s.Snapshot(), 500);
                Console.WriteLine("   yön (sol mavi, sağ kırmızı klip):");
                Pix("   düz: sol mavi", plain, 40, 90, 0, 0, 254);
                Pix("   düz: sağ kırmızı", plain, 280, 90, 254, 0, 0);

                Cmd(s, "setTransform", "{\"id\":\"" + c + "\",\"rotationDeg\":90}");
                byte[] rot = RenderAt(s.Snapshot(), 500);
                Pix("   rotationDeg 90 (saat yönü): sol yarı ÜSTE gider → üst mavi", rot, 160, 20, 0, 0, 254);
                Pix("   rotationDeg 90: alt kırmızı", rot, 160, 160, 254, 0, 0);
                Pix("   rotationDeg 90: yan boşluk siyah", rot, 40, 90, 0, 0, 0, 2);

                Cmd(s, "setTransform", "{\"id\":\"" + c + "\",\"rotationDeg\":0,\"flipH\":true}");
                byte[] flip = RenderAt(s.Snapshot(), 500);
                Pix("   flipH: sol artık kırmızı", flip, 40, 90, 254, 0, 0);
                Pix("   flipH: sağ artık mavi", flip, 280, 90, 0, 0, 254);

                Cmd(s, "setTransform", "{\"id\":\"" + c + "\",\"flipH\":false,\"crop\":{\"l\":0.5}}");
                byte[] crop = RenderAt(s.Snapshot(), 500);
                Pix("   crop l=0,5: sol yarı kesildi → siyah", crop, 40, 90, 0, 0, 0, 2);
                Pix("   crop l=0,5: sağ yarı yerinde kırmızı", crop, 280, 90, 254, 0, 0);

                Cmd(s, "setTransform", "{\"id\":\"" + c + "\",\"crop\":{\"l\":0},\"scale\":0.5,\"x\":0.25}");
                byte[] small = RenderAt(s.Snapshot(), 500);
                Pix("   scale 0,5 x 0,25: kutu sol çeyrekte; mavi kısım", small, 40, 90, 0, 0, 254);
                Pix("   scale 0,5 x 0,25: kırmızı kısım", small, 120, 90, 254, 0, 0);
                Pix("   scale 0,5 x 0,25: dışı siyah", small, 200, 90, 0, 0, 0, 2);
                SaveStrip("g40_yon.png", CW, CH, plain, rot, flip, crop, small);
            }

            // d) hız 2, kesim (split) + taşıma
            {
                EditorSession s = NewSession();
                string c = AddClipCmd(s, AddMediaCmd(s, seq), 0, 0, 4000);
                Cmd(s, "setClip", "{\"id\":\"" + c + "\",\"speed\":2}");
                ProjectDocument d = s.Snapshot();
                long len = Timeline.ClipEndMs(d.FindClip(c));
                Console.WriteLine("   hız 2 (kaynak 4 sn → zaman çizgisi " + len + " ms):");
                Check("   klip süresi 2000 ms", len == 2000, "len=" + len);
                byte[] a = RenderAt(d, 300), b = RenderAt(d, 600), cc = RenderAt(d, 1100), e = RenderAt(d, 1700);
                Pix("   300 ms → kaynak 600 ms: kırmızı", a, 160, 90, 254, 0, 0);
                Pix("   600 ms → kaynak 1200 ms: yeşil", b, 160, 90, 0, 128, 0, 20);
                Pix("   1100 ms → kaynak 2200 ms: mavi", cc, 160, 90, 0, 0, 254);
                Pix("   1700 ms → kaynak 3400 ms: sarı", e, 160, 90, 254, 254, 0);
                SaveStrip("g40_hiz2.png", CW, CH, a, b, cc, e);

                EditorSession s2 = NewSession();
                string r = AddClipCmd(s2, AddMediaCmd(s2, red), 0, 0, 2000);
                string right = Cmd(s2, "splitAt", "{\"id\":\"" + r + "\",\"atMs\":1000}");
                Cmd(s2, "moveClip", "{\"id\":\"" + right + "\",\"startMs\":1500}");
                ProjectDocument d2 = s2.Snapshot();
                byte[] g1 = RenderAt(d2, 500), g2 = RenderAt(d2, 1200), g3 = RenderAt(d2, 1700);
                Pix("   split+taşı: 500 ms sol parça kırmızı", g1, 160, 90, 254, 0, 0);
                Pix("   split+taşı: 1200 ms boşluk siyah", g2, 160, 90, 0, 0, 0, 2);
                Pix("   split+taşı: 1700 ms sağ parça kırmızı", g3, 160, 90, 254, 0, 0);
                Check("   split+taşı: proje süresi 2500 ms", Timeline.ProjectDurationMs(d2) == 2500, "süre=" + Timeline.ProjectDurationMs(d2));
            }

            // e) keyframe'li transform.x
            {
                EditorSession s = PipSession(red, blue, out string pip);
                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.25}");
                Cmd(s, "setKeyframe", "{\"id\":\"" + pip + "\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.25}");
                Cmd(s, "setKeyframe", "{\"id\":\"" + pip + "\",\"path\":\"transform.x\",\"tMs\":1000,\"v\":0.75}");
                ProjectDocument d = s.Snapshot();
                byte[] k0 = RenderAt(d, 0), k5 = RenderAt(d, 500), k10 = RenderAt(d, 1000);
                Console.WriteLine("   keyframe transform.x 0,25 → 0,75 (1000 ms):");
                Pix("   0 ms: mavi (80,90)", k0, 80, 90, 0, 0, 254);
                Pix("   0 ms: (240,90) kırmızı zemin", k0, 240, 90, 254, 0, 0);
                Pix("   500 ms: mavi ortada (160,90)", k5, 160, 90, 0, 0, 254);
                Pix("   500 ms: (80,90) artık kırmızı", k5, 80, 90, 254, 0, 0);
                Pix("   1000 ms: mavi (240,90)", k10, 240, 90, 0, 0, 254);
                SaveStrip("g40_keyframe_x.png", CW, CH, k0, k5, k10);
            }

            // f) efekt parametresi keyframe'li (flash.strength 0 → 1) ve kırmızı klip
            {
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, red), 0, 0, 2000);
                EffectOn(s, "flash", "\"params\":{\"color\":\"#FFFFFF\",\"strength\":0.5}");
                string fx = s.Document.AllItems().First().Id;
                Cmd(s, "setKeyframe", "{\"id\":\"" + fx + "\",\"path\":\"params.strength\",\"tMs\":0,\"v\":0}");
                Cmd(s, "setKeyframe", "{\"id\":\"" + fx + "\",\"path\":\"params.strength\",\"tMs\":1000,\"v\":1}");
                ProjectDocument d = s.Snapshot();
                Check("   efekt izi videonun ÜSTÜNDE (ayar katmanı)", d.Tracks.FindIndex(t => t.Kind == "effects") > d.Tracks.FindIndex(t => t.Kind == "video"));
                byte[] p0 = RenderAt(d, 100), p5 = RenderAt(d, 500), p10 = RenderAt(d, 990);
                Console.WriteLine("   efekt parametresi keyframe (flash.strength 0→1):");
                Pix("   100 ms strength≈0,1: kırmızıya az beyaz (G≈25)", p0, 160, 90, 255, 25, 25, 16);
                Pix("   500 ms strength 0,5: G≈127", p5, 160, 90, 255, 127, 127, 16);
                Pix("   990 ms strength≈1: neredeyse beyaz", p10, 160, 90, 255, 252, 252, 16);
                SaveStrip("g40_efekt_keyframe.png", CW, CH, p0, p5, p10);
            }

            // g) maske: efekt maskesi (rect, feather, invert, ellipse) + klip maskesi
            {
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, red), 0, 0, 2000);
                EffectOn(s, "invert");
                string fx = s.Document.AllItems().First().Id;
                Cmd(s, "setMask", "{\"id\":\"" + fx + "\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":1}}");
                byte[] rect = RenderAt(s.Snapshot(), 500);
                Console.WriteLine("   efekt maskesi (invert efekti, kırmızı klip → ters = camgöbeği):");
                Pix("   rect: bant içi camgöbeği (160,90)", rect, 160, 90, 1, 254, 254);
                Pix("   rect: bant içi kenara yakın (84,90)", rect, 84, 90, 1, 254, 254);
                Pix("   rect: bant dışı kırmızı (60,90)", rect, 60, 90, 254, 0, 0);
                Pix("   rect: bant dışı kırmızı (260,90)", rect, 260, 90, 254, 0, 0);

                Cmd(s, "setMask", "{\"id\":\"" + fx + "\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":1,\"feather\":0.1}}");
                byte[] feather = RenderAt(s.Snapshot(), 500);
                int[] e0 = Px(feather, 40, 90), e1 = Px(feather, 80, 90), e2 = Px(feather, 120, 90);
                Check("   feather 0,1: kenarda (80,90) yumuşak geçiş " + Rgb(e1) + " (kırmızı ile camgöbeği arası)", e1[0] > 40 && e1[0] < 215 && e1[1] > 40 && e1[1] < 215);
                Check("   feather: dışarıda uzak (40,90) kırmızı " + Rgb(e0) + ", içeride uzak (120,90) camgöbeği " + Rgb(e2), Near(e0, 254, 0, 0, 20) && Near(e2, 1, 254, 254, 20));
                bool monotonic = true;
                for (int x = 50; x < 110; x++) if (Px(feather, x + 1, 90)[0] > Px(feather, x, 90)[0] + 1) monotonic = false;
                Check("   feather: geçiş tek yönlü (kırmızı azalır)", monotonic);

                Cmd(s, "setMask", "{\"id\":\"" + fx + "\",\"mask\":{\"shape\":\"rect\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":1,\"invert\":true}}");
                byte[] inv = RenderAt(s.Snapshot(), 500);
                Pix("   invert:true → bant içi artık kırmızı", inv, 160, 90, 254, 0, 0);
                Pix("   invert:true → bant dışı camgöbeği", inv, 40, 90, 1, 254, 254);

                Cmd(s, "setMask", "{\"id\":\"" + fx + "\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":0.5}}");
                byte[] ell = RenderAt(s.Snapshot(), 500);
                Pix("   ellipse: merkez camgöbeği", ell, 160, 90, 1, 254, 254);
                Pix("   ellipse: yatay yarıçap içi (110,90)", ell, 110, 90, 1, 254, 254);
                Pix("   ellipse: yatay yarıçap dışı (60,90) kırmızı", ell, 60, 90, 254, 0, 0);
                Pix("   ellipse: dikey içi (160,60)", ell, 160, 60, 1, 254, 254);
                Pix("   ellipse: dikey dışı (160,30) kırmızı", ell, 160, 30, 254, 0, 0);
                Pix("   ellipse: köşe (90,60) elips dışı kırmızı", ell, 90, 60, 254, 0, 0);
                SaveStrip("g40_maske_efekt.png", CW, CH, rect, feather, inv, ell);

                // klip maskesi: mavi klip kırmızının üstünde, ellipse
                EditorSession s2 = PipSession(red, blue, out string pip);
                Cmd(s2, "setMask", "{\"id\":\"" + pip + "\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.5,\"y\":0.5,\"w\":0.5,\"h\":0.5,\"feather\":0.02}}");
                byte[] cm = RenderAt(s2.Snapshot(), 500);
                Console.WriteLine("   klip maskesi:");
                Pix("   ellipse içi mavi", cm, 160, 90, 0, 0, 254);
                Pix("   dışı: alttaki kırmızı görünür (60,90)", cm, 60, 90, 254, 0, 0);
                Pix("   dışı köşe (10,10) kırmızı", cm, 10, 10, 254, 0, 0);
                SaveStrip("g40_maske_klip.png", CW, CH, cm);
            }

            // h) klip efekti yalnız o klibe; effects izi altındaki her şeye; effects izi videonun ALTINDAysa etkisiz
            {
                EditorSession s = PipSession(red, blue, out string pip);
                Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5}");
                Cmd(s, "addEffect", "{\"effect\":\"invert\",\"startMs\":0,\"clip\":\"" + pip + "\",\"envelope\":{\"attackMs\":1,\"holdMs\":2000,\"decayMs\":1,\"curve\":\"linear\"}}");
                byte[] ce = RenderAt(s.Snapshot(), 500);
                Console.WriteLine("   klip efekti (invert yalnız PiP klibinde):");
                Pix("   PiP içi ters mavi = sarı", ce, 160, 90, 254, 254, 1);
                Pix("   PiP dışı kırmızı DEĞİŞMEDİ", ce, 30, 20, 254, 0, 0);

                EditorSession s2 = PipSession(red, blue, out string pip2);
                Cmd(s2, "setTransform", "{\"id\":\"" + pip2 + "\",\"scale\":0.5}");
                EffectOn(s2, "invert");
                ProjectDocument d2 = s2.Snapshot();
                byte[] te = RenderAt(d2, 500);
                Console.WriteLine("   ayar katmanı (effects izi, videoların üstünde):");
                Pix("   PiP içi: mavi → sarı", te, 160, 90, 254, 254, 1);
                Pix("   zemin: kırmızı → camgöbeği", te, 30, 20, 1, 254, 254);

                string effTrack = d2.Tracks.First(t => t.Kind == "effects").Id;
                Cmd(s2, "moveTrack", "{\"id\":\"" + effTrack + "\",\"index\":0}");
                byte[] below = RenderAt(s2.Snapshot(), 500);
                Console.WriteLine("   effects izi videoların ALTINA taşındı:");
                Pix("   efekt etkisiz: PiP mavi", below, 160, 90, 0, 0, 254);
                Pix("   efekt etkisiz: zemin kırmızı", below, 30, 20, 254, 0, 0);
                SaveStrip("g40_efekt_katman.png", CW, CH, ce, te, below);
            }

            // i) katman sırası + bilerek-boz (ters gezinti)
            {
                EditorSession s = PipSession(red, blue, out string pip);
                ProjectDocument normal = s.Snapshot();
                byte[] fn = RenderAt(normal, 500);
                Check("   katman sırası: sonradan eklenen (üstteki) mavi klip kırmızının üstünde görünür", TopIsBlue(fn));

                // Bozuk çizim: izler TERS gezilirse (üstten alta) kırmızı mavinin üstüne çizilirdi. Aynı sonucu izleri ters çevrilmiş belgeyle üretiriz.
                ProjectDocument reversed = normal.Clone();
                reversed.Tracks.Reverse();
                byte[] fr = RenderAt(reversed, 500);
                Check("bilerek-boz: ters katman sırası 'üstteki mavi görünür' kontrolünden DÜŞER (merkez " + Rgb(Px(fr, 160, 90)) + ")", !TopIsBlue(fr));
                SaveStrip("g40_katman_sirasi.png", CW, CH, fn, fr);
            }

            // j) kamera: kaydırma+zoom, döndürme, sarsıntı (tohumlu, belirlenimli)
            {
                EditorSession s = NewSession();
                AddClipCmd(s, AddMediaCmd(s, split), 0, 0, 2000);
                byte[] plain = RenderAt(s.Snapshot(), 500);
                Cmd(s, "setCamera", "{\"x\":0.25,\"y\":0.5,\"zoom\":2}");
                byte[] zoom = RenderAt(s.Snapshot(), 500);
                Console.WriteLine("   kamera (sol mavi / sağ kırmızı klip):");
                Pix("   normal: sağ kırmızı", plain, 280, 90, 254, 0, 0);
                Pix("   x=0,25 zoom 2: sol çeyreğe bakar → köşe (5,5) mavi", zoom, 5, 5, 0, 0, 254);
                Pix("   x=0,25 zoom 2: sağ köşe (300,170) hâlâ mavi (kırmızı görünmez)", zoom, 300, 170, 0, 0, 254);

                Cmd(s, "setCamera", "{\"x\":0.5,\"y\":0.5,\"zoom\":1,\"rotationDeg\":90}");
                byte[] rot = RenderAt(s.Snapshot(), 500);
                Pix("   rotationDeg 90: üst mavi", rot, 160, 20, 0, 0, 254);
                Pix("   rotationDeg 90: alt kırmızı", rot, 160, 160, 254, 0, 0);
                Pix("   rotationDeg 90: yan boşluk arka plan", rot, 40, 90, 0, 0, 0, 2);

                Cmd(s, "setCamera", "{\"rotationDeg\":0,\"shake\":{\"amp\":0.05,\"freq\":10,\"seed\":3}}");
                ProjectDocument sh = s.Snapshot();
                byte[] a = RenderAt(sh, 200), b = RenderAt(sh, 200), later = RenderAt(sh, 267);
                Check("   shake: aynı tohum + aynı kare → bayt bayt aynı", Same(a, b));
                Check("   shake: farklı kare farklı (MAD " + Inv(Mad(a, later)) + ")", Mad(a, later) > 0.05);
                Cmd(s, "setCamera", "{\"shake\":{\"amp\":0.05,\"freq\":10,\"seed\":4}}");
                byte[] other = RenderAt(s.Snapshot(), 200);
                Check("   shake: farklı tohum farklı (MAD " + Inv(Mad(a, other)) + ")", Mad(a, other) > 0.05);
                Cmd(s, "setCamera", "{\"shake\":{\"amp\":0}}");
                byte[] calm = RenderAt(s.Snapshot(), 200);
                Check("   shake amp 0 → kamera düz, kare kamerasız ile aynı", Same(calm, RenderAt(s.Snapshot(), 200)) && Near(Px(calm, 280, 90), 254, 0, 0));
                SaveStrip("g40_kamera.png", CW, CH, plain, zoom, rot, a, later);
            }

            // k) hızlı yol dedektörü
            {
                Media m = ColorMedia("g40_fast", "red");
                var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), Effects, null, 1);
                Cmd(s, "setMedia", new JObject { ["path"] = m.Path, ["fps"] = m.Fps.ToString(), ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height }.ToString());
                Check("hızlı yol: tek klip + varsayılanlar → IsSimple", Compositor.IsSimple(s.Snapshot()));
                Cmd(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.9}");
                Check("hızlı yol: dönüşüm değişince basit DEĞİL", !Compositor.IsSimple(s.Snapshot()));
                Cmd(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":1}");
                Check("hızlı yol: dönüşüm geri → yine basit", Compositor.IsSimple(s.Snapshot()));
                Cmd(s, "setCamera", "{\"zoom\":1.2}");
                Check("hızlı yol: kamera değişince basit DEĞİL", !Compositor.IsSimple(s.Snapshot()));
                Cmd(s, "setCamera", "{\"zoom\":1}");
                Cmd(s, "splitAt", "{\"id\":\"cl_1\",\"atMs\":1000}");
                Check("hızlı yol: kesilmiş (2 klip) basit DEĞİL", !Compositor.IsSimple(s.Snapshot()));
            }
        }

        /// <summary>Kırmızı zemin (alt iz) + üstte mavi PiP (yeni iz). pip = mavi klibin kimliği.</summary>
        private static EditorSession PipSession(Media red, Media blue, out string pip)
        {
            EditorSession s = NewSession();
            AddClipCmd(s, AddMediaCmd(s, red), 0, 0, 2000);
            pip = AddClipCmd(s, AddMediaCmd(s, blue), 0, 0, 2000);
            return s;
        }

        private static bool TopIsBlue(byte[] frame)
        {
            return Near(Px(frame, 160, 90), 0, 0, 254);
        }

        // ---------------------------------------------------------------- 21) Belirlenimlilik

        private static void T21_Determinism()
        {
            Section("21) Compositor belirlenimliliği: aynı belge → bayt bayt aynı kareler");
            Media split = SplitMedia(), blue = ColorMedia("g40_det_blue", "blue");
            EditorSession s = NewSession();
            string c = AddClipCmd(s, AddMediaCmd(s, split), 0, 0, 2000);
            string pip = AddClipCmd(s, AddMediaCmd(s, blue), 0, 0, 2000);
            Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.4,\"rotationDeg\":20,\"x\":0.6}");
            Cmd(s, "setMask", "{\"id\":\"" + pip + "\",\"mask\":{\"shape\":\"ellipse\",\"w\":0.8,\"h\":0.8,\"feather\":0.1}}");
            Cmd(s, "setKeyframe", "{\"id\":\"" + pip + "\",\"path\":\"transform.x\",\"tMs\":0,\"v\":0.3}");
            Cmd(s, "setKeyframe", "{\"id\":\"" + pip + "\",\"path\":\"transform.x\",\"tMs\":1000,\"v\":0.7}");
            EffectOn(s, "shake", "\"seed\":99,\"params\":{\"amplitude\":20}");
            EffectOn(s, "vignette");
            Cmd(s, "setCamera", "{\"zoom\":1.2,\"shake\":{\"amp\":0.03,\"freq\":8,\"seed\":7}}");
            ProjectDocument doc = s.Snapshot();
            bool allSame = true;
            foreach (long ms in new long[] { 0, 233, 567, 1000, 1500 })
                if (!Same(RenderAt(doc, ms), RenderAt(doc, ms))) allSame = false;
            Check("5 farklı karede iki ayrı Compositor → bayt bayt aynı", allSame);

            using (var comp = new Compositor(Effects))
            {
                comp.Prepare(doc, CW, CH);
                var a = new byte[CW * CH * 4]; var b = new byte[a.Length];
                comp.RenderFrame(a, 17);
                comp.RenderFrame(b, 40);   // araya başka kare
                var again = new byte[a.Length];
                comp.RenderFrame(again, 17);
                Check("aynı Compositor'da 17 → 40 → 17: kare 17 yine aynı (durum sızmıyor)", Same(a, again) && !Same(a, b));
                comp.Prepare(doc, CW, CH);   // yeniden hazırla: okuyucular korunur
                var third = new byte[a.Length];
                comp.RenderFrame(third, 17);
                Check("Prepare'den sonra da kare 17 aynı", Same(a, third));
            }
        }

        // ---------------------------------------------------------------- 22) Görsel klibi: premultiplied alfa

        private static void T22_ImageAlpha()
        {
            Section("22) Görsel klibi: yarı saydam PNG, premultiplied alfa (kenarda hale yok)");
            const int N = 64;
            // Düz (straight) RGBA bayt dizisi: kırmızı disk, kenarda alfa 0'a iner (yumuşak). Premul DEĞİL.
            var straight = new byte[N * N * 4];   // R,G,B,A
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double d = Math.Sqrt((x - 31.5) * (x - 31.5) + (y - 31.5) * (y - 31.5));
                    double a = Math.Max(0, Math.Min(1, (28 - d) / 10.0)) * 0.9;
                    int i = (y * N + x) * 4;
                    straight[i] = 255; straight[i + 1] = 40; straight[i + 2] = 40; straight[i + 3] = (byte)Math.Round(a * 255);
                }
            string png = System.IO.Path.Combine(_dir, "g40_disk.png");
            using (var bmp = new SKBitmap(new SKImageInfo(N, N, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                System.Runtime.InteropServices.Marshal.Copy(straight, 0, bmp.GetPixels(), straight.Length);
                using (SKPixmap pm = bmp.PeekPixels())
                using (SKImage img = SKImage.FromPixels(pm))
                using (SKData data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (FileStream fs = File.Create(png)) data.SaveTo(fs);
            }

            // Yeşil arka plan üzerinde, 64x64 tuvalde, birebir (ölçek 1): beklenen = a·renk + (1−a)·yeşil, her pikselde
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + N + ",\"height\":" + N + ",\"background\":\"#00C800\"}");
            string md = Cmd(s, "addMedia", new JObject { ["path"] = png, ["kind"] = "image", ["width"] = N, ["height"] = N }.ToString());
            Cmd(s, "addClip", "{\"media\":\"" + md + "\",\"startMs\":0,\"durationMs\":1000}");
            byte[] frame = RenderAt(s.Snapshot(), 100, N, N);
            double worst = HaloDeviation(frame, straight, N);
            Check("görsel klibi birebir: en kötü piksel sapması " + Inv(worst) + "/255 (≤ 2)", worst <= 2.0);
            Pix("   merkez (alfa 0,9 kırmızı, yeşil zemin): 0,9·(255,40,40)+0,1·(0,200,0)", frame, 32, 32, 230, 56, 36, 3, N);
            Pix("   köşe (alfa 0) saf arka plan", frame, 1, 1, 0, 200, 0, 1, N);

            // Kenar şeridi: halka içindeki piksellerde (alfa 0,1..0,9) koyu/açık şerit yok → hepsi yukarıdaki toplam sapma içinde. Ayrıca ölçek/döndürme sonrası yumuşak kenar kontrolü:
            Cmd(s, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.5,\"rotationDeg\":30}");
            byte[] small = RenderAt(s.Snapshot(), 100, N, N);
            int darkOrLight = 0;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int[] p = Px(small, x, y, N);
                    // her piksel yeşil (0,200,0) ile kırmızı (255,40,40) doğrusu üzerinde olmalı: R artarken G azalır (G = 200 − (R/255)·160 ± 3)
                    double expectedG = 200 - (p[0] / 255.0) * 160;
                    if (Math.Abs(p[1] - expectedG) > 4 || p[2] > 40 * (p[0] / 255.0) + 4) darkOrLight++;
                }
            Check("ölçek 0,5 + döndürme 30°: karışım doğrusu üzerinde değil (koyu/açık hale) piksel sayısı " + darkOrLight, darkOrLight == 0);
            SaveStrip("g40_gorsel_alfa.png", N, N, frame, small);

            // bilerek-boz (b): düz alfalı baytlar "premul" sanılırsa hale çıkar → aynı kontrol DÜŞER
            byte[] bad = DrawStraightAsPremul(straight, N, 0, 200, 0);
            double badWorst = HaloDeviation(bad, straight, N);
            Check("bilerek-boz: straight alfa premul sanılırsa hale kontrolünden DÜŞER (sapma " + Inv(badWorst) + " > 2)", badWorst > 2.0);
            // ve doğru yol: aynı çizimi premul'e çevirerek yapınca kontrolden geçer
            byte[] good = DrawStraightAsPremul(Premultiply(straight), N, 0, 200, 0);
            double goodWorst = HaloDeviation(good, straight, N);
            Check("bilerek-boz: premul'e doğru çevrilmiş çizim hale kontrolünden GEÇER (sapma " + Inv(goodWorst) + ")", goodWorst <= 2.0);
        }

        /// <summary>Beklenen (düz alfa formülü) ile çizimi karşılaştırır: en büyük kanal sapması (0–255). Arka plan #00C800.</summary>
        private static double HaloDeviation(byte[] bgraFrame, byte[] straightRgba, int n)
        {
            double worst = 0;
            for (int i = 0; i < n * n; i++)
            {
                double a = straightRgba[i * 4 + 3] / 255.0;
                double er = a * straightRgba[i * 4] + (1 - a) * 0;
                double eg = a * straightRgba[i * 4 + 1] + (1 - a) * 200;
                double eb = a * straightRgba[i * 4 + 2] + (1 - a) * 0;
                worst = Math.Max(worst, Math.Abs(bgraFrame[i * 4 + 2] - er));
                worst = Math.Max(worst, Math.Abs(bgraFrame[i * 4 + 1] - eg));
                worst = Math.Max(worst, Math.Abs(bgraFrame[i * 4] - eb));
            }
            return worst;
        }

        private static byte[] Premultiply(byte[] straight)
        {
            var p = (byte[])straight.Clone();
            for (int i = 0; i < p.Length; i += 4)
            {
                double a = p[i + 3] / 255.0;
                p[i] = (byte)Math.Round(p[i] * a); p[i + 1] = (byte)Math.Round(p[i + 1] * a); p[i + 2] = (byte)Math.Round(p[i + 2] * a);
            }
            return p;
        }

        /// <summary>RGBA baytlarını "premul" etiketli bitmap olarak Skia ile düz renkli zemine çizer (kasıtlı yanlış etiketleme denemesi).</summary>
        private static byte[] DrawStraightAsPremul(byte[] rgba, int n, int br, int bg, int bb)
        {
            using (var src = new SKBitmap(new SKImageInfo(n, n, SKColorType.Rgba8888, SKAlphaType.Premul)))
            using (var dst = new SKBitmap(new SKImageInfo(n, n, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                System.Runtime.InteropServices.Marshal.Copy(rgba, 0, src.GetPixels(), rgba.Length);
                using (var canvas = new SKCanvas(dst))
                {
                    canvas.Clear(new SKColor((byte)br, (byte)bg, (byte)bb));
                    canvas.DrawBitmap(src, 0, 0);
                }
                var outBytes = new byte[n * n * 4];
                System.Runtime.InteropServices.Marshal.Copy(dst.GetPixels(), outBytes, 0, outBytes.Length);
                return outBytes;
            }
        }

        // ---------------------------------------------------------------- 23) Lineer ışık karışımı

        private const string GrayLightFx =
            "/*{\n  \"schemaVersion\": 1,\n  \"code\": \"graylight\",\n  \"name\": \"Gri ışık\",\n  \"category\": \"Test\",\n  \"description\": \"Sabit 0,5 gri ışık (test).\",\n"
            + "  \"blend\": \"BLENDMODE\",\n  \"envelope\": { \"attackMs\": 1, \"holdMs\": 2000, \"decayMs\": 1, \"curve\": \"linear\" }\n}*/\n"
            + "uniform shader image;\nuniform float uEnv;\nhalf4 main(float2 p) {\n    return half4(0.5, 0.5, 0.5, 1.0) * half(uEnv);\n}\n";

        private static IEffectSource LightEffects(out string dir)
        {
            dir = System.IO.Path.Combine(_dir, "fx_light");
            Directory.CreateDirectory(dir);
            File.WriteAllText(System.IO.Path.Combine(dir, "graylight_add.sksl"), GrayLightFx.Replace("graylight", "graylight_add").Replace("BLENDMODE", "add"), new UTF8Encoding(false));
            File.WriteAllText(System.IO.Path.Combine(dir, "graylight_screen.sksl"), GrayLightFx.Replace("graylight", "graylight_screen").Replace("BLENDMODE", "screen"), new UTF8Encoding(false));
            return new CompositeEffectSource(Effects, new DirectoryEffectSource(dir));
        }

        /// <summary>0,5 gri zemin (128) + tam güçte 0,5 gri ışık; ortadaki pikselin kırmızı kanalı.</summary>
        private static int LightResult(IEffectSource src, string code)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), src, null, 1);
            Cmd(s, "setCanvas", "{\"width\":64,\"height\":36,\"background\":\"#808080\"}");
            Cmd(s, "addEffect", "{\"effect\":\"user/" + code + "\",\"startMs\":0}");
            using (var c = new Compositor(src))
            {
                RenderPrepareResult prep = c.Prepare(s.Snapshot(), 64, 36);
                if (!prep.Ok) throw new InvalidOperationException(string.Join("; ", prep.Errors));
                var buf = new byte[64 * 36 * 4];
                c.RenderFrame(buf, 1);   // zarf 1 ms'de tepede: kare 1 = 33,3 ms → hold bölgesi
                return Px(buf, 32, 18, 64)[0];
            }
        }

        private static bool IsLinearAdd(int value) { return Math.Abs(value / 255.0 - 0.69) <= 0.02; }

        private static void T23_LinearLight()
        {
            Section("23) Işık efektleri lineer uzayda: 0,5 gri + 0,5 gri ışık");
            string dir;
            IEffectSource src = LightEffects(out dir);
            bool saved = EffectChain.LinearLightBlend;
            try
            {
                EffectChain.LinearLightBlend = true;
                int add = LightResult(src, "graylight_add");
                int screen = LightResult(src, "graylight_screen");
                Check("add: 0,5 + 0,5 lineer → " + Inv(add / 255.0) + " (beklenen ~0,69 ± 0,02; eski yol 1,0)", IsLinearAdd(add));
                Check("screen: 0,5 ekran 0,5 lineer → " + Inv(screen / 255.0) + " (beklenen ~0,66 ± 0,02; gamma ekranı 0,75)", Math.Abs(screen / 255.0 - 0.66) <= 0.02);

                EffectChain.LinearLightBlend = false;
                int oldAdd = LightResult(src, "graylight_add");
                Check("eski (gamma) yol: add → " + Inv(oldAdd / 255.0) + " (≈ 1,0: orta tonlar patlıyor)", oldAdd >= 250);
                Check("bilerek-boz: gamma uzayında toplama lineer kontrolden DÜŞER (" + Inv(oldAdd / 255.0) + " ≠ 0,69)", !IsLinearAdd(oldAdd));
            }
            finally { EffectChain.LinearLightBlend = saved; }

            // normal ve multiply AYNI kalır: lineer anahtar normal efektte çıktıyı değiştirmez
            Media m = ColorMedia("g40_lin_base", "gray");
            var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), Effects, null, 1);
            Cmd(s, "setMedia", new JObject { ["path"] = m.Path, ["fps"] = m.Fps.ToString(), ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height }.ToString());
            Cmd(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":0}");
            ProjectDocument doc = s.Snapshot();
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 1);
            EffectChain.LinearLightBlend = true;
            byte[] withLinear = Render(doc, m, 1, input);
            EffectChain.LinearLightBlend = false;
            byte[] withGamma = Render(doc, m, 1, input);
            EffectChain.LinearLightBlend = true;
            Check("normal karışımlı efekt (flash) lineer anahtardan etkilenmez", Same(withLinear, withGamma));
        }

        // ---------------------------------------------------------------- 24) Lineer karışım ölçümü (yöntem a: SkSL, yöntem b: Skia F16 lineer yüzey)

        private static void T24_LinearMeasure()
        {
            Section("24) Lineer karışım ölçümü: (a) SkSL bileştirme shader'ı, (b) Skia lineer renk uzaylı F16 yüzey");
            MeasureLightEffects();
            const int W = 1920, H = 1080;
            var baseBytes = new byte[W * H * 4];
            var lightBytes = new byte[W * H * 4];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = (y * W + x) * 4;
                    baseBytes[i] = (byte)(x * 255 / W); baseBytes[i + 1] = (byte)(y * 255 / H); baseBytes[i + 2] = (byte)((x + y) * 255 / (W + H)); baseBytes[i + 3] = 255;
                    int d = (int)Math.Min(255, Math.Sqrt((x - 1200.0) * (x - 1200.0) + (y - 400.0) * (y - 400.0)) / 3);
                    lightBytes[i] = (byte)(255 - d); lightBytes[i + 1] = (byte)(220 - d * 220 / 255); lightBytes[i + 2] = (byte)(150 - d * 150 / 255); lightBytes[i + 3] = 255;
                }

            // Kaynak: lightleak değil, düz gradyan; ışık efektinin ürettiği "ışık" yüzeyi olarak lightBytes verilir.
            // (a) = EffectChain'in kullandığı LinearBlend; (b) = F16 lineer yüzeyde Plus
            double msA = 0, msB = 0;
            byte[] resA = new byte[W * H * 4], resB = new byte[W * H * 4];
            using (var baseBmp = BitmapOf(baseBytes, W, H))
            using (var lightBmp = BitmapOf(lightBytes, W, H))
            using (var outA = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)))
            using (var outB = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)))
            using (SKImage baseImg = SKImage.FromPixels(baseBmp.PeekPixels()))
            using (SKImage lightImg = SKImage.FromPixels(lightBmp.PeekPixels()))
            {
                // (a): EffectChain üzerinden değil doğrudan aynı SkSL: reflection yerine EffectChain'i lightleak ile ölçeriz (aşağıda). Burada saf bileştirme süresi için
                // genel API'yi kullanıyoruz: RenderSandbox'ın erişebildiği tek yol EffectChain; bu yüzden (a)'yı sentetik ışık efektiyle ölçüyoruz.
                string dir;
                IEffectSource src = LightEffects(out dir);
                // Işık efekti: gradyan bir kare üzerinde graylight_add (sabit 0,5 gri). Bileştirme maliyeti ışığın içeriğinden bağımsızdır.
                var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), src, null, 1);
                Cmd(s, "setCanvas", "{\"width\":" + W + ",\"height\":" + H + ",\"background\":\"#808080\"}");
                Cmd(s, "addEffect", "{\"effect\":\"user/graylight_add\",\"startMs\":0}");
                var lc = new Compositor(src);
                try
                {
                    lc.Prepare(s.Snapshot(), W, H);
                    var buf = new byte[W * H * 4];
                    bool saved = EffectChain.LinearLightBlend;
                    try
                    {
                        EffectChain.LinearLightBlend = false;
                        for (int i = 0; i < 3; i++) lc.RenderFrame(buf, 1);
                        var sw0 = Stopwatch.StartNew();
                        for (int i = 0; i < 10; i++) lc.RenderFrame(buf, 1);
                        double gammaMs = sw0.Elapsed.TotalMilliseconds / 10;
                        EffectChain.LinearLightBlend = true;
                        for (int i = 0; i < 3; i++) lc.RenderFrame(buf, 1);
                        var sw1 = Stopwatch.StartNew();
                        for (int i = 0; i < 10; i++) lc.RenderFrame(buf, 1);
                        double linMs = sw1.Elapsed.TotalMilliseconds / 10;
                        msA = linMs - gammaMs;
                        Console.WriteLine("   1080p tam kare (tuval + 1 ışık efekti): eski gamma yolu " + Inv(gammaMs) + " ms, SkSL lineer " + Inv(linMs) + " ms → ek " + Inv(msA) + " ms");
                    }
                    finally { EffectChain.LinearLightBlend = saved; }
                }
                finally { lc.Dispose(); }

                // (b) Skia lineer renk uzaylı F16 yüzey: sRGB etiketli iki görüntüyü lineer yüzeye Plus ile bindir, geri sRGB'ye çiz
                var srgb = SKColorSpace.CreateSrgb();
                var linear = SKColorSpace.CreateSrgbLinear();
                var infoTagged = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul, srgb);
                var infoF16 = new SKImageInfo(W, H, SKColorType.RgbaF16, SKAlphaType.Premul, linear);
                using (var baseTagged = new SKBitmap(infoTagged))
                using (var lightTagged = new SKBitmap(infoTagged))
                {
                    System.Runtime.InteropServices.Marshal.Copy(baseBytes, 0, baseTagged.GetPixels(), baseBytes.Length);
                    System.Runtime.InteropServices.Marshal.Copy(lightBytes, 0, lightTagged.GetPixels(), lightBytes.Length);
                    using (SKImage bi = SKImage.FromPixels(baseTagged.PeekPixels()))
                    using (SKImage li = SKImage.FromPixels(lightTagged.PeekPixels()))
                    {
                        Action runB = () =>
                        {
                            using (SKSurface surf = SKSurface.Create(infoF16))
                            {
                                SKCanvas c = surf.Canvas;
                                using (var p0 = new SKPaint { BlendMode = SKBlendMode.Src }) c.DrawImage(bi, 0, 0, p0);
                                using (var p1 = new SKPaint { BlendMode = SKBlendMode.Plus }) c.DrawImage(li, 0, 0, p1);
                                using (SKImage snap = surf.Snapshot())
                                using (var cv = new SKCanvas(outB))
                                using (var p2 = new SKPaint { BlendMode = SKBlendMode.Src })
                                    cv.DrawImage(snap, 0, 0, p2);
                            }
                        };
                        for (int i = 0; i < 3; i++) runB();
                        var sw = Stopwatch.StartNew();
                        for (int i = 0; i < 10; i++) runB();
                        msB = sw.Elapsed.TotalMilliseconds / 10;
                        Console.WriteLine("   (b) F16 lineer yüzey, bileştirme (taban+ışık+geri): " + Inv(msB) + " ms (ışık efektinin KENDİ shader süresi hariç)");
                        System.Runtime.InteropServices.Marshal.Copy(outB.GetPixels(), resB, 0, resB.Length);
                    }
                }
            }
            Console.WriteLine("   Ölçüt: ışık efekti başına ek süre hedefi ≤ 15 ms/kare. (a) ek süre " + Inv(msA) + " ms. (b) bileştirme " + Inv(msB) + " ms + 8-bit↔F16 dönüşümleri.");
            Check("(a) SkSL lineer karışım: ışık efekti başına ek süre " + Inv(msA) + " ms ≤ 15 (hedef; yalnız VFX_PERF_STRICT=1 iken kapı)",
                Environment.GetEnvironmentVariable("VFX_PERF_STRICT") != "1" || msA <= 15);
            Check("ölçüm tamamlandı (a, b birer kez çalıştı)", msA != 0 || msB != 0);
        }

        /// <summary>Dört yerleşik ışık efektinin 1080p kare süresi (en iyi 15 koşunun en küçüğü = gürültüden arınmış), eski gamma / yeni lineer.</summary>
        private static void MeasureLightEffects()
        {
            const int W = 1920, H = 1080;
            var src = new BuiltInEffectSource();
            var input = new byte[W * H * 4];
            for (int i = 0; i < input.Length; i += 4) { input[i] = 60; input[i + 1] = 90; input[i + 2] = 120; input[i + 3] = 255; }
            var output = new byte[input.Length];
            bool saved = EffectChain.LinearLightBlend;
            try
            {
                foreach (string code in new[] { "lightleak", "shockring", "sparks", "speedlines" })
                {
                    EffectDescriptor d = src.Resolve(code);
                    CompileResult c = EffectCompiler.Compile(d.Sksl);
                    using (var chain = new EffectChain { Fps = 30 })
                    {
                        chain.Items.Add(new EffectInstance { Effect = c.Effect, Descriptor = d, Values = PresetValues.FromDefaults(d), StartSeconds = 0, Seed = 1234 });
                        double t = d.Meta.Envelope.AttackMs / 1000.0;
                        var best = new double[2];
                        for (int mode = 0; mode < 2; mode++)
                        {
                            EffectChain.LinearLightBlend = mode == 1;
                            for (int i = 0; i < 3; i++) chain.Render(input, output, W, H, t);
                            double min = double.MaxValue;
                            for (int i = 0; i < 15; i++)
                            {
                                long t0 = Stopwatch.GetTimestamp();
                                chain.Render(input, output, W, H, t);
                                min = Math.Min(min, (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
                            }
                            best[mode] = min;
                        }
                        Console.WriteLine("   " + code + " 1080p: eski gamma " + Inv(best[0]) + " ms, lineer " + Inv(best[1]) + " ms (fark " + Inv(best[1] - best[0]) + ")");
                    }
                    c.Effect.Dispose();
                }
            }
            finally { EffectChain.LinearLightBlend = saved; }
        }

        private static SKBitmap BitmapOf(byte[] bgra, int w, int h)
        {
            var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bmp.GetPixels(), bgra.Length);
            return bmp;
        }

        // ---------------------------------------------------------------- 25) Dışa aktarma: çok klip, dikey tuval, ses uyarısı, bellek

        private static void T25_ComposedExport()
        {
            Section("25) Çok klipli dışa aktarma: dikey 9:16, ses uyarısı, 300 karede bellek");
            Media red = ColorMedia("g40_exp_red", "red", 10, true, "640x360");
            Media blue = ColorMedia("g40_exp_blue", "blue", 10);

            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"aspect\":\"9:16\"}");
            string m1 = Cmd(s, "addMedia", new JObject { ["path"] = red.Path, ["kind"] = "video", ["durationMs"] = red.DurationMs, ["width"] = red.Width, ["height"] = red.Height, ["hasAudio"] = true }.ToString());
            string m2 = AddMediaCmd(s, blue);
            AddClipCmd(s, m1, 0, 0, 10000);
            string pip = AddClipCmd(s, m2, 0, 0, 10000);
            Cmd(s, "setTransform", "{\"id\":\"" + pip + "\",\"scale\":0.5,\"y\":0.25}");
            EffectOn(s, "vignette");
            Cmd(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":2000,\"seed\":5}");
            ProjectDocument doc = s.Snapshot();

            string mp4 = System.IO.Path.Combine(_dir, "g40_vertical.mp4");
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long before = GC.GetTotalMemory(true);
            var sw = Stopwatch.StartNew();
            ExportResult r = RenderService.Export(doc, Effects, new ExportOptions { OutputPath = mp4, MaxHeight = 640 }, null, CancellationToken.None);
            sw.Stop();
            long after = GC.GetTotalMemory(true);
            Check("Export (dikey 9:16, 2 klip, 2 efekt, 300 kare) başarılı", r.Ok && File.Exists(mp4), string.Join("; ", r.Errors));
            VideoInfo vi = File.Exists(mp4) ? VideoInfo.Probe(mp4) : null;
            Check("çıktı 360x640 (dikey, çift sayı), " + (vi == null ? "?" : vi.Width + "x" + vi.Height), vi != null && vi.Width == 360 && vi.Height == 640);
            Check("kare sayısı 300 (yazılan " + r.FramesWritten + ")", r.FramesWritten == 300);
            // G42: ara çözüm kalktı. Kırmızı klibin sesi artık karıştırıcıyla yazılır (eski beklenti: ses yok + AUDIO_NOT_EXPORTED)
            Check("ses yazıldı (G42 karıştırıcı) ve AUDIO_NOT_EXPORTED uyarısı YOK",
                vi != null && vi.HasAudio && !r.Warnings.Any(w => w.Code == "AUDIO_NOT_EXPORTED"), vi == null ? "" : "HasAudio=" + vi.HasAudio + " uyarı=" + r.Warnings.Count);
            long growthMb = (after - before) / (1024 * 1024);
            Console.WriteLine("   300 kare: " + Inv(sw.Elapsed.TotalSeconds) + " sn (" + Inv(r.FramesPerSecond) + " kare/sn), yönetilen bellek artışı " + growthMb + " MB");
            Check("300 karelik dışa aktarmada yönetilen bellek artışı " + growthMb + " MB (< 50)", growthMb < 50);

            // çıktı kareleri: mavi PiP (üst, y=0.25) ve kırmızı zemin
            if (vi != null)
            {
                byte[] f = ReadFrame(mp4, 360, 640, new FrameRate(30, 1), 10);
                Check("   çıktı kare 10: PiP bölgesi mavi (vinyet biraz karartır) " + Rgb(Px(f, 180, 160, 360)), Px(f, 180, 160, 360)[2] > 150 && Px(f, 180, 160, 360)[0] < 40, Rgb(Px(f, 180, 160, 360)));
                Check("   çıktı kare 10: orta bölge kırmızı zemin " + Rgb(Px(f, 180, 320, 360)), Px(f, 180, 320, 360)[0] > 150 && Px(f, 180, 320, 360)[2] < 40);
                Pix("   çıktı kare 10: tuval üst boşluğu (video dışı) siyah", f, 180, 20, 0, 0, 0, 4, 360);
                RenderService.WritePng(f, 360, 640, System.IO.Path.Combine(_dir, "g40_vertical_kare10.png"));
                Console.WriteLine("   PNG: " + System.IO.Path.Combine(_dir, "g40_vertical_kare10.png"));
            }

            // Sürüm: tek klip (basit) sesi korur, kesilince sessiz + uyarı
            ProjectDocument simple = MakeDoc(red);
            Check("basit belge (tek klip) IsSimple", Compositor.IsSimple(simple));

            // Eksik medya dosyası: Prepare hatası, dışa aktarma başlamaz
            ProjectDocument broken = doc.Clone();
            broken.MediaPool[0].Path = System.IO.Path.Combine(_dir, "yok.mp4");
            ExportResult rb = RenderService.Export(broken, Effects, new ExportOptions { OutputPath = System.IO.Path.Combine(_dir, "g40_broken.mp4"), MaxHeight = 180 }, null, CancellationToken.None);
            Check("eksik medya dosyası → Export başlamaz, PrepareErrors'ta NOT_FOUND", !rb.Ok && rb.PrepareErrors.Any(e => e.Code == "NOT_FOUND"), string.Join("; ", rb.Errors));
            RenderFrameResult fb = RenderService.RenderFrameToPng(broken, Effects, 500, System.IO.Path.Combine(_dir, "g40_broken.png"), 180);
            Check("eksik medya dosyası → tek kare de NOT_FOUND", !fb.Ok && fb.Errors.Any(e => e.Code == "NOT_FOUND"));
        }

        // ---------------------------------------------------------------- 26) Hızlı yol bayt bayt eşitliği ve önizleme hızı

        private static void T26_FastPathAndPreview(Media m)
        {
            Section("26) Hızlı yol: Compositor basit belgede eski Renderer ile aynı bayt; önizleme hızı");
            ProjectDocument doc = MakeDoc(m, Shake30(1000), Add("flash", 1000));
            Check("MakeDoc (setMedia + 2 efekt) basit belge", Compositor.IsSimple(doc));
            byte[] input = ReadFrame(m.Path, m.Width, m.Height, m.Fps, 31);
            byte[] legacy = Render(doc, m, 31, input);
            byte[] viaComp;
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult prep = c.Prepare(doc, m.Width, m.Height);
                viaComp = new byte[m.Width * m.Height * 4];
                c.RenderFrame(viaComp, 31);
                Check("Compositor (tek klip, varsayılan dönüşüm) = eski Renderer çıktısı, bayt bayt (MAD " + Inv(Mad(legacy, viaComp)) + ")", prep.Ok && Same(legacy, viaComp));
            }
            string png = System.IO.Path.Combine(_dir, "g40_fast.png");
            RenderFrameResult rf = RenderService.RenderFrameToPng(doc, Effects, 1033, png);
            Check("RenderFrameToPng basit belgede eski yol (UsesCompositor=false)", rf.Ok && !RenderService.UsesCompositor(doc));

            // Önizleme: 2 video klibi (aynı medya iki kez: zemin + PiP) + 2 efekt, 480p
            var s = new EditorSession(ProjectDocument.CreateEmpty(m.Fps), Effects, null, 1);
            string md = Cmd(s, "addMedia", new JObject { ["path"] = m.Path, ["kind"] = "video", ["durationMs"] = m.DurationMs, ["width"] = m.Width, ["height"] = m.Height }.ToString());
            string c1 = AddClipCmd(s, md, 0, 0, m.DurationMs);
            string c2 = AddClipCmd(s, md, 1000, 0, m.DurationMs);
            Cmd(s, "setTransform", "{\"id\":\"" + c2 + "\",\"scale\":0.4,\"x\":0.75,\"y\":0.3,\"rotationDeg\":8}");
            Cmd(s, "addEffect", "{\"effect\":\"vignette\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":3900,\"decayMs\":1,\"curve\":\"linear\"}}");
            Cmd(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":0,\"envelope\":{\"attackMs\":1,\"holdMs\":3900,\"decayMs\":1,\"curve\":\"linear\"}}");
            ProjectDocument pdoc = s.Snapshot();

            // Saf Compositor hızı (480p tuval)
            FrameSize sz = RenderService.CanvasSize(pdoc, 480);
            double compMs;
            using (var c = new Compositor(Effects))
            {
                c.Prepare(pdoc, sz.Width, sz.Height);
                var buf = new byte[sz.Width * sz.Height * 4];
                for (int i = 0; i < 5; i++) c.RenderFrame(buf, i);
                var sw = Stopwatch.StartNew();
                for (int i = 5; i < 65; i++) c.RenderFrame(buf, i);
                compMs = sw.Elapsed.TotalMilliseconds / 60;
                Console.WriteLine("   Compositor 480p (" + sz.Width + "x" + sz.Height + ", 2 klip + 2 efekt): " + Inv(compMs) + " ms/kare = " + Inv(1000 / compMs) + " kare/sn");
            }

            // PreviewPlayer ile gerçek oynatma (sahte ses çıkışı: gerçek zamanlı tüketim ölçülebilsin, hoparlör çalmasın)
            using (var p = new PreviewPlayer(Effects, null))
            {
                p.SetDocument(pdoc);
                WaitFor(() => p.FramesRendered > 0, 15000);
                Check("önizleme kompozisyon kipinde ilk kareyi çizdi (" + p.Width + "x" + p.Height + ")", p.FramesRendered > 0 && p.Height == 480);
                Check("önizleme kare sayısı proje süresinden: " + p.FrameCount + " (beklenen " + TimeMap.FrameAtMs(m.Fps, Timeline.ProjectDurationMs(pdoc)) + ")",
                    p.FrameCount == TimeMap.FrameAtMs(m.Fps, Timeline.ProjectDurationMs(pdoc)));
                p.Seek(0);
                WaitFor(() => p.CurrentFrame == 0, 5000);
                int r0 = p.FramesRendered;
                var sw = Stopwatch.StartNew();
                p.Play();
                Thread.Sleep(2500);
                p.Pause();
                double secs = sw.Elapsed.TotalSeconds;
                int rendered = p.FramesRendered - r0;
                double fps = rendered / secs;
                int dropped = p.FramesDropped;
                Console.WriteLine("   Önizleme oynatma (2 klip + 2 efekt, 480p): " + rendered + " kare / " + Inv(secs) + " sn = " + Inv(fps) + " kare/sn, düşen " + dropped + ", son kare süresi " + Inv(p.LastRenderMs) + " ms");
                bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
                if (fps < 25 && !strict) Console.WriteLine("   UYARI (yük/kısma olabilir): önizleme " + Inv(fps) + " kare/sn < 25");
                Check("önizleme oynatma " + Inv(fps) + " kare/sn (hedef ≥ 25; yalnız VFX_PERF_STRICT=1 iken kapı, yoksa en az 5)", strict ? fps >= 25 : fps >= 5);
                long lf;
                var latest = new byte[p.Width * p.Height * 4];
                Check("son kare okunabiliyor", p.TryCopyLatestFrame(latest, out lf) && lf >= 0);
                RenderService.WritePng(latest, p.Width, p.Height, System.IO.Path.Combine(_dir, "g40_preview_kare.png"));
                Console.WriteLine("   PNG: " + System.IO.Path.Combine(_dir, "g40_preview_kare.png"));

                // Belge basit olunca eski yola dön
                ProjectDocument back = MakeDoc(m);
                p.Open(m.Path, m.Fps, m.Width, m.Height, m.DurationMs);
                p.SetDocument(back);
                long ok = WaitFor(() => p.FrameCount == TimeMap.FrameAtMs(m.Fps, m.DurationMs), 8000);
                Check("belge yeniden basit → önizleme eski yola döndü (kare sayısı " + p.FrameCount + ")", ok >= 0);
            }
        }

        // ---------------------------------------------------------------- 27) Önce/sonra: lineer karışım, zarf tepesinde

        /// <summary>Koyu-orta gri (#404040) zeminli, gerçekçi bir sahne karesi: dikey ışık geçişi, ufuk, iki parlak olmayan cisim ve hafif gürültüsüz doku.</summary>
        private static byte[] SceneFrame(int w, int h)
        {
            var b = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double v = 0x40 + (0.5 - (double)y / h) * 28;              // #404040 çevresinde, üst biraz açık
                    double r = v, g = v, bl = v;
                    if (y > h * 0.62) { r *= 0.8; g *= 0.85; bl *= 0.9; }       // zemin (alt) biraz koyu
                    double d1 = Math.Sqrt(Math.Pow(x - w * 0.3, 2) + Math.Pow(y - h * 0.55, 2));
                    if (d1 < h * 0.16) { r = 150; g = 95; bl = 70; }             // turuncumsu cisim
                    if (x > w * 0.62 && x < w * 0.8 && y > h * 0.35 && y < h * 0.7) { r = 60; g = 90; bl = 130; }   // mavimsi kutu
                    int i = (y * w + x) * 4;
                    b[i] = (byte)Math.Max(0, Math.Min(255, bl)); b[i + 1] = (byte)Math.Max(0, Math.Min(255, g)); b[i + 2] = (byte)Math.Max(0, Math.Min(255, r)); b[i + 3] = 255;
                }
            return b;
        }

        private static void T27_LinearBeforeAfter()
        {
            Section("27) Işık efektleri zarf TEPESİNDE: eski gamma | yeni lineer | fark ×4 (#404040 zeminli sahne)");
            const int W = 960, H = 540;
            var src = new BuiltInEffectSource();
            byte[] scene = SceneFrame(W, H);
            bool saved = EffectChain.LinearLightBlend;
            try
            {
                foreach (string code in new[] { "lightleak", "shockring", "sparks", "speedlines" })
                {
                    EffectDescriptor d = src.Resolve(code);
                    CompileResult c = EffectCompiler.Compile(d.Sksl);
                    var oldOut = new byte[scene.Length]; var newOut = new byte[scene.Length];
                    using (var chain = new EffectChain { Fps = 30 })
                    {
                        chain.Items.Add(new EffectInstance { Effect = c.Effect, Descriptor = d, Values = PresetValues.FromDefaults(d), StartSeconds = 0, Seed = 1234 });
                        double t = d.Meta.Envelope.AttackMs / 1000.0;   // zarf tepesi: startMs + attackMs
                        EffectChain.LinearLightBlend = false; chain.Render(scene, oldOut, W, H, t);
                        EffectChain.LinearLightBlend = true; chain.Render(scene, newOut, W, H, t);
                    }
                    c.Effect.Dispose();

                    var diff = new byte[scene.Length];
                    double lumOld = 0, lumNew = 0, lumScene = 0; int lit = 0;
                    for (int i = 0; i < scene.Length; i += 4)
                    {
                        for (int k = 0; k < 3; k++) diff[i + k] = (byte)Math.Min(255, Math.Abs(newOut[i + k] - oldOut[i + k]) * 4);
                        diff[i + 3] = 255;
                        lumScene += scene[i + 1]; lumOld += oldOut[i + 1]; lumNew += newOut[i + 1];
                        if (oldOut[i + 1] - scene[i + 1] >= 20) lit++;
                    }
                    int n = scene.Length / 4;
                    Console.WriteLine("   " + code + ": ortalama G zemin " + Inv(lumScene / n) + ", eski " + Inv(lumOld / n) + ", yeni " + Inv(lumNew / n)
                        + "; eski yolda ≥20 artan piksel " + lit + " (" + Inv(100.0 * lit / n) + "%)");
                    SaveStrip("g40_linear_once_sonra_" + code + ".png", W, H, oldOut, newOut, diff);
                    Check(code + ": zarf tepesinde ışık görünür (≥20 artan piksel var: " + lit + ")", lit > 0);
                }
            }
            finally { EffectChain.LinearLightBlend = saved; }
        }
    }
}
