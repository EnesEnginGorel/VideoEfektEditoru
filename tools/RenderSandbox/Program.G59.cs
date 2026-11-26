using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    // G59 üretici katman — videosuz motion grafik, video üstünde ışık katmanı, dönüşüm + maske + klip efekti, zaman, geçiş, küçük resim, vfxcli.
    // Altın kareler: g59_motion.png (bayt bayt), g59_flare_over_video.png (ffmpeg çözümüne bağlı olduğundan küçük payla).
    internal static partial class Program
    {
        private const int YW = 360, YH = 640;   // videosuz 9:16 proje

        private static EditorSession G59Videoless(int w, int h, long durationMs = 4000)
        {
            ProjectDocument doc;
            var errors = new List<EngineError>();
            if (!ProjectDocument.TryCreateVideoless(null, w, h, "30", durationMs, out doc, errors)) throw new InvalidOperationException(string.Join("; ", errors));
            return new EditorSession(doc, Effects, null, 1);
        }

        private static byte[] G59Frame(ProjectDocument doc, long ms = 0, int? w = null, int? h = null)
        {
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(doc, w ?? doc.Canvas.Width, h ?? doc.Canvas.Height);
                if (r.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", r.Errors));
                var buf = new byte[c.Width * c.Height * 4];
                c.RenderFrame(buf, TimeMap.FrameAtMs(r.Fps, ms));
                return buf;
            }
        }

        private static int[] G59Px(byte[] f, int w, int x, int y) { int i = (y * w + x) * 4; return new[] { (int)f[i + 2], (int)f[i + 1], (int)f[i] }; }

        private static bool G59Near(int[] a, int[] b, int tol) { return Math.Abs(a[0] - b[0]) <= tol && Math.Abs(a[1] - b[1]) <= tol && Math.Abs(a[2] - b[2]) <= tol; }

        private static string G59S(int[] p) { return "(" + string.Join(",", p) + ")"; }

        private static int G59MaxDiff(byte[] a, byte[] b, int w, int x0, int y0, int x1, int y1)
        {
            int m = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    for (int c = 0; c < 3; c++) m = Math.Max(m, Math.Abs(a[(y * w + x) * 4 + c] - b[(y * w + x) * 4 + c]));
            return m;
        }

        private static double G59Mean(byte[] f)
        {
            double s = 0;
            for (int i = 0; i < f.Length; i += 4) s += f[i] + f[i + 1] + f[i + 2];
            return s / (f.Length / 4 * 3);
        }

        private static void T_G59_Generators()
        {
            Section("59a) G59 videosuz motion grafik: gradient + desen (çarp) + yazı → altın kare");
            EditorSession s = G59Videoless(YW, YH);
            Cmd(s, "addGenerator", "{\"generator\":\"gradient\",\"seed\":1,\"durationMs\":4000,\"params\":{\"colorCount\":\"3 renk\",\"color1\":\"#2B1055\",\"color2\":\"#D53A7A\",\"color3\":\"#FFB15C\",\"angleDeg\":90}}");
            byte[] gradOnly = G59Frame(s.Snapshot(), 500);
            Check("yalnız gradient: üst Renk 1, alt Renk 3 (yukarıdan aşağı)", G59Near(G59Px(gradOnly, YW, 180, 0), new[] { 43, 16, 85 }, 4) && G59Near(G59Px(gradOnly, YW, 180, YH - 1), new[] { 255, 177, 92 }, 4),
                G59S(G59Px(gradOnly, YW, 180, 0)) + " " + G59S(G59Px(gradOnly, YW, 180, YH - 1)));
            Cmd(s, "addGenerator", "{\"generator\":\"pattern\",\"seed\":2,\"durationMs\":4000,\"blend\":\"multiply\",\"params\":{\"kind\":\"Şerit\",\"colorA\":\"#FFFFFF\",\"colorB\":\"#808080\",\"scale\":160,\"angleDeg\":45}}");
            byte[] striped = G59Frame(s.Snapshot(), 500);
            int same = 0, half = 0, other = 0;
            for (int y = 0; y < YH; y += 7)
                for (int x = 0; x < YW; x += 7)
                {
                    int[] a = G59Px(gradOnly, YW, x, y), b = G59Px(striped, YW, x, y);
                    if (G59Near(a, b, 2)) same++;
                    else if (G59Near(new[] { a[0] * 128 / 255, a[1] * 128 / 255, a[2] * 128 / 255 }, b, 3)) half++;
                    else other++;
                }
            Check("çarp karışımlı desen: beyaz şeritte gradient aynen, gri şeritte yarıya iner (aynı " + same + ", yarım " + half + ", kenar " + other + ")", same > 500 && half > 500 && other < (same + half) / 4);
            Cmd(s, "addText", "{\"text\":\"MOTION\",\"startMs\":0,\"durationMs\":4000,\"transform\":{\"x\":0.5,\"y\":0.5,\"scale\":1.2}}");
            byte[] motion = G59Frame(s.Snapshot(), 500);
            Check("yazı üretici katmanların üstünde (beyaz pikseller)", Enumerable.Range(0, motion.Length / 4).Count(i => motion[i * 4] > 245 && motion[i * 4 + 1] > 245 && motion[i * 4 + 2] > 245) > 200 && !motion.SequenceEqual(striped));
            G44Golden("g59_motion", motion, YW, YH);
            Check("belirlenimli: ayrı Compositor iki render bayt bayt aynı", G59Frame(s.Snapshot(), 500).SequenceEqual(motion));
            Check("bilerek-boz: farklı renkli proje altın kareden farklı", !gradOnly.SequenceEqual(motion));
            using (var c = new Compositor(Effects))
            {
                c.Prepare(s.Snapshot(), YW, YH);
                var one = new byte[YW * YH * 4];
                var two = new byte[YW * YH * 4];
                c.RenderFrame(one, 15);
                c.RenderFrame(two, 40);
                c.RenderFrame(two, 15);
                Check("aynı Compositor'da ileri-geri sarma: aynı kare bayt aynı", one.SequenceEqual(two) && one.SequenceEqual(motion));
            }
            Check("videosuz üretici projesi 'basit' yol değil, Compositor ile çizilir", !Compositor.IsSimple(s.Document) && RenderService.UsesCompositor(s.Document));

            Section("59b) G59 video üstünde lens parlaması (Ekran)");
            Media m = MakeMedia("g59", "testsrc2=size=320x180:rate=30:duration=2", false);
            var v = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(v, "setCanvas", "{\"width\":320,\"height\":180}");
            string md = AddMediaCmd(v, m);
            AddClipCmd(v, md, 0, 0, 2000);
            byte[] videoOnly = G59Frame(v.Snapshot(), 500);
            Cmd(v, "addGenerator", "{\"generator\":\"lensflare\",\"seed\":1,\"startMs\":0,\"durationMs\":2000,\"params\":{\"sourceX\":0.25,\"sourceY\":0.3,\"size\":0.5}}");
            Check("addGenerator videonun ÜSTÜNDE yeni izde, karışım screen", v.Document.Tracks.Last(t => t.Kind == ProjectDocument.VideoKind).Clips[0].IsGenerator && v.Document.FindClip("cl_2").Blend == "screen");
            byte[] flare = G59Frame(v.Snapshot(), 500);
            int dl = G59MaxDiff(videoOnly, flare, 320, 0, 150, 40, 180), tr = G59MaxDiff(videoOnly, flare, 320, 280, 0, 320, 18);
            Check("flare'den uzakta video pikselleri değişmedi (±2/255): sol alt " + dl + ", sağ üst " + tr, dl <= 2 && tr <= 2);
            int[] at = G59Px(flare, 320, 80, 54), was = G59Px(videoOnly, 320, 80, 54);
            Check("kaynak noktasında parlak ışık eklendi " + G59S(was) + " → " + G59S(at), at.Sum() > was.Sum() + 300 && at[0] > 230 && at[1] > 220);
            Check("ekran karışımı hiçbir pikseli karartmaz", Enumerable.Range(0, flare.Length).All(i => i % 4 == 3 || flare[i] >= videoOnly[i] - 2));
            Cmd(v, "setClip", "{\"id\":\"cl_2\",\"blend\":\"normal\"}");
            byte[] covered = G59Frame(v.Snapshot(), 500);
            Check("bilerek-boz: normal karışımda parlamanın siyah zemini videoyu örter", G59MaxDiff(videoOnly, covered, 320, 0, 150, 40, 180) > 60);
            G59GoldenTolerant("g59_flare_over_video", flare, 320, 180);

            Section("59c) G59 dönüşüm + elips maske + klip efekti");
            EditorSession box = G59Videoless(320, 180);
            Cmd(box, "setCanvas", "{\"background\":\"#203040\"}");
            Cmd(box, "addGenerator", "{\"generator\":\"gradient\",\"seed\":1,\"params\":{\"color1\":\"#FF0000\",\"color2\":\"#00FF00\"}}");
            Cmd(box, "setTransform", "{\"id\":\"cl_1\",\"scale\":0.5}");
            byte[] scaled = G59Frame(box.Snapshot());
            int[] bg = { 32, 48, 64 };
            Check("ölçek 0.5: kutu dışı arka plan, içi gradient", G59Near(G59Px(scaled, 320, 40, 20), bg, 1) && G59Near(G59Px(scaled, 320, 86, 50), new[] { 252, 3, 0 }, 8) && !G59Near(G59Px(scaled, 320, 160, 90), bg, 20), G59S(G59Px(scaled, 320, 86, 50)));
            Cmd(box, "setMask", "{\"id\":\"cl_1\",\"mask\":{\"shape\":\"ellipse\",\"x\":0.5,\"y\":0.5,\"w\":1,\"h\":1}}");
            byte[] masked = G59Frame(box.Snapshot());
            Check("elips maske: kutu köşesi artık arka plan, merkez duruyor", G59Near(G59Px(masked, 320, 84, 48), bg, 2) && G59Px(masked, 320, 160, 90).SequenceEqual(G59Px(scaled, 320, 160, 90)));
            Cmd(box, "addEffect", "{\"effect\":\"pixelate\",\"clip\":\"cl_1\",\"startMs\":0,\"durationMs\":4000,\"params\":{\"blockSize\":96},\"envelope\":{\"attackMs\":0,\"decayMs\":0}}");
            byte[] pix = G59Frame(box.Snapshot(), 100);
            int smoothSteps = G59Steps(masked, 320, 90, 120, 200), blockSteps = G59Steps(pix, 320, 90, 120, 200);
            Check("klip efekti (pikselleştir) üreticiye uygulanıyor: yatayda renk basamağı " + smoothSteps + " → " + blockSteps + " (bloklar)", blockSteps < smoothSteps / 3 && !pix.SequenceEqual(masked));
            Check("dönüşüm + maske + klip efekti: iki render bayt aynı", G59Frame(box.Snapshot(), 100).SequenceEqual(pix));
            Cmd(box, "setClip", "{\"id\":\"cl_1\",\"blend\":\"add\"}");
            byte[] add = G59Frame(box.Snapshot(), 100);
            Check("karışım Topla: merkez arka plandan ve normalden parlak", G59Px(add, 320, 160, 90).Sum() > G59Px(pix, 320, 160, 90).Sum() && G59Near(G59Px(add, 320, 40, 20), bg, 1));

            Section("59d) G59 zaman, keyframe, modülatör, geçiş");
            EditorSession plA = G59Videoless(160, 90);
            Cmd(plA, "addGenerator", "{\"generator\":\"plasma\",\"seed\":3,\"durationMs\":2000}");
            EditorSession plB = G59Videoless(160, 90);
            Cmd(plB, "addGenerator", "{\"generator\":\"plasma\",\"seed\":3,\"startMs\":1000,\"durationMs\":2000}");
            Check("zaman klibin yerel zamanıdır: 1000'de başlayan klibin 1500'ü = 0'da başlayanın 500'ü", G59Frame(plA.Snapshot(), 500).SequenceEqual(G59Frame(plB.Snapshot(), 1500)));
            Check("plazma zamanla akıyor", !G59Frame(plA.Snapshot(), 0).SequenceEqual(G59Frame(plA.Snapshot(), 1000)));
            Check("klip yokken arka plan", G59Mean(G59Frame(plB.Snapshot(), 200)) < 1);
            Check("ilk ve son kare tam güçte (zarf yok)", G59Mean(G59Frame(plA.Snapshot(), 0)) > 40 && G59Mean(G59Frame(plA.Snapshot(), 1966)) > 40);

            EditorSession k = G59Videoless(160, 90);
            Cmd(k, "addGenerator", "{\"generator\":\"solid\",\"durationMs\":2000,\"params\":{\"color\":\"#808080\"}}");
            Cmd(k, "addGenerator", "{\"generator\":\"pattern\",\"durationMs\":2000,\"blend\":\"screen\",\"params\":{\"kind\":\"Dama\",\"colorA\":\"#000000\",\"colorB\":\"#404040\"}}");
            byte[] still0 = G59Frame(k.Snapshot(), 0), still1 = G59Frame(k.Snapshot(), 1000);
            Check("hız 0 desen durağan", still0.SequenceEqual(still1));
            Cmd(k, "setKeyframe", "{\"id\":\"fx_2\",\"path\":\"params.scale\",\"tMs\":0,\"v\":120}");
            Cmd(k, "setKeyframe", "{\"id\":\"fx_2\",\"path\":\"params.scale\",\"tMs\":1000,\"v\":400}");
            Check("üretici parametresinde keyframe kareyi değiştiriyor; t=0 aynı kaldı", G59Frame(k.Snapshot(), 0).SequenceEqual(still0) && !G59Frame(k.Snapshot(), 1000).SequenceEqual(still1));
            Cmd(k, "clearKeyframes", "{\"id\":\"fx_2\",\"path\":\"params.scale\"}");
            Cmd(k, "setModulator", "{\"id\":\"fx_2\",\"target\":\"params.scale\",\"source\":\"lfo\",\"amount\":200,\"lfo\":{\"hz\":1,\"phase\":0}}");
            byte[] mod = G59Frame(k.Snapshot(), 233);
            Check("yalnız üretici öğesine bağlı modülatör (LFO) render'da etkili", !mod.SequenceEqual(still0) && !k.Document.AllItems().Any());
            Cmd(k, "removeModulator", "{\"id\":\"fx_2\",\"target\":\"params.scale\"}");
            Check("bilerek-boz: modülatör kaldırılınca durağan kare geri döner", G59Frame(k.Snapshot(), 233).SequenceEqual(still0));
            Cmd(k, "setItem", "{\"id\":\"fx_2\",\"mix\":0}");
            Check("üretici Karışım %0: katman görünmez (alttaki düz gri)", G59Near(G59Px(G59Frame(k.Snapshot(), 0), 160, 5, 5), new[] { 128, 128, 128 }, 1));

            EditorSession tr3 = G59Videoless(160, 90);
            string c1 = Cmd(tr3, "addGenerator", "{\"generator\":\"solid\",\"durationMs\":1000,\"params\":{\"color\":\"#FF0000\"}}");
            string c2 = Cmd(tr3, "addGenerator", "{\"generator\":\"solid\",\"startMs\":1000,\"durationMs\":1000,\"params\":{\"color\":\"#0000FF\"}}");
            Cmd(tr3, "addTransition", "{\"transition\":\"fade\",\"fromClip\":\"" + c1 + "\",\"toClip\":\"" + c2 + "\",\"durationMs\":600}");
            int[] midPx = G59Px(G59Frame(tr3.Snapshot(), 1000), 160, 80, 45), after = G59Px(G59Frame(tr3.Snapshot(), 1500), 160, 80, 45);
            Check("iki üretici klip arasında geçiş: kesmede karışım " + G59S(midPx) + ", sonra mavi", midPx[0] > 80 && midPx[0] < 180 && midPx[2] > 80 && midPx[2] < 180 && G59Near(after, new[] { 0, 0, 255 }, 1));

            EditorSession u = G59Videoless(160, 90);
            Cmd(u, "addGenerator", "{\"generator\":\"solid\"}");
            ProjectDocument broken = ProjectDocument.Parse(u.Document.ToJson().Replace("\"solid\"", "\"user/yok\"")).Document;
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(broken, 160, 90);
                var buf = new byte[160 * 90 * 4];
                c.RenderFrame(buf, 0);
                Check("bilerek-boz: kaynakta olmayan kullanıcı üreticisi → UNKNOWN_EFFECT, kare yine çizilir (arka plan)",
                    r.Errors.Count == 1 && r.Errors[0].Code == "UNKNOWN_EFFECT" && r.Errors[0].Message.Contains("üretici") && G59Mean(buf) < 1, string.Join(";", r.Errors));
            }

            Section("59e) G59 küçük resim ve dışa aktarma");
            ThumbnailResult thumb = null;
            using (var done = new ManualResetEventSlim(false))
            using (var tr2 = new ThumbnailRenderer(Effects))
            {
                tr2.Ready += (o, res) => { thumb = res; done.Set(); };
                tr2.Request(new ThumbnailRequest { Key = "g", EffectRef = "gradient", Seed = 1, Values = new JObject { ["params"] = new JObject { ["color1"] = "#FF0000", ["color2"] = "#0000FF" } }, Width = 120, Height = 68 });
                done.Wait(20000);
                Check("ThumbnailRenderer üreticiden küçük kare (sol kırmızı, sağ mavi)", thumb != null && thumb.Error == null && thumb.Frames.Count == 1
                    && G59Near(G59Px(thumb.Frames[0], 120, 0, 34), new[] { 253, 0, 2 }, 6) && G59Near(G59Px(thumb.Frames[0], 120, 119, 34), new[] { 2, 0, 253 }, 6), thumb == null ? "zaman aşımı" : thumb.Error);
                thumb = null; done.Reset();
                tr2.Request(new ThumbnailRequest { Key = "p", EffectRef = "plasma", Width = 96, Height = 54, Loop = true });
                done.Wait(30000);
                Check("hareketli döngü: birden çok ve farklı kare", thumb != null && thumb.Error == null && thumb.Frames.Count > 5 && !thumb.Frames[0].SequenceEqual(thumb.Frames[thumb.Frames.Count - 1]), thumb == null ? "zaman aşımı" : thumb.Error);
                thumb = null; done.Reset();
                tr2.Request(new ThumbnailRequest { Key = "e", EffectRef = "shake", Width = 96, Height = 54 });
                done.Wait(20000);
                Check("aynı çizici efekt küçük resmini de çizmeyi sürdürür", thumb != null && thumb.Error == null && thumb.Frames.Count == 1, thumb == null ? "zaman aşımı" : thumb.Error);
            }
            string mp4 = System.IO.Path.Combine(_dir, "g59_motion.mp4");
            ExportResult ex = RenderService.Export(s.Snapshot(), Effects, new ExportOptions { OutputPath = mp4, MaxHeight = 320 }, null, CancellationToken.None);
            Check("videosuz üretici projesi mp4 dışa aktarılır (120 kare)", ex.Ok && ex.FramesWritten == 120 && File.Exists(mp4), string.Join(";", ex.Errors));

            Section("59f) G59 vfxcli: new --empty + batch + frame; catalog --generators; describe-effect");
            string proj = System.IO.Path.Combine(_dir, "g59cli.vfxproj");
            CliResult n = Cli("new " + Q(proj) + " --empty --aspect 9:16 --duration-ms 3000 --force");
            CliResult ap = Cli("apply " + Q(proj) + " -", "[{\"command\":\"addGenerator\",\"as\":\"bg\",\"args\":{\"generator\":\"gradient\",\"durationMs\":3000}},"
                + "{\"command\":\"addGenerator\",\"args\":{\"generator\":\"lensflare\",\"durationMs\":3000}},{\"command\":\"addText\",\"args\":{\"text\":\"Merhaba\",\"startMs\":0,\"durationMs\":3000}}]");
            string png = System.IO.Path.Combine(_dir, "g59cli.png");
            CliResult fr = Cli("frame " + Q(proj) + " --at 1000 --out " + Q(png) + " --height 640");
            int w = 0, h = 0;
            byte[] shot = File.Exists(png) ? G44LoadPng(png, out w, out h) : new byte[4];
            Check("new --empty → batch[addGenerator…] → frame: çıkış 0, kare 360x640 ve siyah değil (ortalama " + G59Mean(shot).ToString("0") + ")", n.Code == 0 && ap.Code == 0 && fr.Code == 0 && w == 360 && h == 640 && G59Mean(shot) > 40, ap.Out + fr.Out + fr.Err);
            CliResult cat = Cli("catalog --generators");
            JObject co = SafeParse(cat.Out);
            Check("catalog --generators: {effects, generators}, 8 üretici", cat.Code == 0 && co != null && co["effects"] != null && ((JArray)co["generators"]).Count == 8 && co["transitions"] == null);
            CliResult both = Cli("catalog --generators --transitions");
            JObject bo = SafeParse(both.Out);
            Check("catalog --transitions --generators: üç liste", both.Code == 0 && bo != null && bo["transitions"] != null && ((JArray)bo["transitions"]).Count >= 14 && bo["generators"] != null);
            CliResult plain = Cli("catalog");
            Check("catalog (varsayılan) yine yalnız efekt DİZİSİ; üretici yok", plain.Code == 0 && plain.Out.TrimStart().StartsWith("[") && !plain.Out.Contains("\"generator\""));
            CliResult de = Cli("describe-effect lensflare");
            JObject dj = SafeParse(de.Out);
            Check("describe-effect lensflare: kind generator, tutamak ve parametreler", de.Code == 0 && dj != null && (string)dj["kind"] == "generator" && dj["handles"] != null && ((JArray)dj["params"]).Count >= 5, de.Out);
            CliResult de2 = Cli("describe-effect shake");
            Check("describe-effect efektte de çalışır", de2.Code == 0 && (string)SafeParse(de2.Out)["code"] == "shake");
            CliResult de3 = Cli("describe-effect lensflar");
            Check("bilerek-boz: describe-effect yanlış kod → çıkış 1 + öneri", de3.Code == 1 && de3.Out.Contains("lensflare"), de3.Out);
        }

        /// <summary>y satırında [x0, x1) boyunca kaç kez renk değişiyor.</summary>
        private static int G59Steps(byte[] f, int w, int y, int x0, int x1)
        {
            int n = 0;
            for (int x = x0 + 1; x < x1; x++) if (!G59Px(f, w, x, y).SequenceEqual(G59Px(f, w, x - 1, y))) n++;
            return n;
        }

        /// <summary>Video içeren altın kare: ffmpeg çözümü sürümden sürüme birkaç birim oynayabilir → ortalama ≤ 1, en çok %0,5 piksel > 6.</summary>
        private static void G59GoldenTolerant(string name, byte[] frame, int w, int h)
        {
            string root = G44RepoRoot();
            string src = root == null ? null : System.IO.Path.Combine(root, "tools", "RenderSandbox", "golden", name + ".png");
            string run = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "golden", name + ".png");
            string golden = File.Exists(run) ? run : (src != null && File.Exists(src) ? src : null);
            G44SavePng(System.IO.Path.Combine(_dir, name + ".png"), frame, w, h);
            if (golden == null) { G44Golden(name, frame, w, h); return; }
            int gw, gh;
            byte[] want = G44LoadPng(golden, out gw, out gh);
            double sum = 0; int far = 0;
            if (gw == w && gh == h)
                for (int i = 0; i < want.Length; i++) { int d = Math.Abs(want[i] - frame[i]); sum += d; if (d > 6) far++; }
            Check(name + ": altın kareye uyuyor (ortalama fark " + (sum / frame.Length).ToString("0.000") + " ≤ 1, > 6 olan bayt " + far + ")", gw == w && gh == h && sum / frame.Length <= 1.0 && far <= frame.Length / 200);
        }
    }
}
