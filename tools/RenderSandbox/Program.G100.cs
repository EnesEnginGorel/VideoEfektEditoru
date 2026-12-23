using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Modulation;
using MyProject.Engine.Render;
using MyProject.Video;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace RenderSandbox
{
    /// <summary>
    /// G100 kare doğruluğu: tamsayı ms'li öğeler en yakın kareye oturur. Tek karelik efekt tam istenen karede ve yalnız orada; uç uca kliplerde
    /// boş/çift kare yok; step anahtarı, vuruş sinyali ve geçiş aynı kareye uyar; frame, contact-sheet, önizleme yolu ve dışa aktarma aynı kareyi verir.
    /// </summary>
    internal static partial class Program
    {
        private const int G100W = 32, G100H = 18;
        private static readonly string[] G100Fps = { "24000/1001", "24/1", "25/1", "30000/1001", "30/1", "50/1", "60/1" };
        private static string _g100Dir;

        private static void T_G100_Frames()
        {
            Section("G100) Kare doğruluğu");
            _g100Dir = Path.Combine(_dir, "g100");
            Directory.CreateDirectory(_g100Dir);
            // Kare hızları birbirinden bağımsız: aynı anda koşar (her iş parçacığının kendi çizicisi var)
            var lines = new string[G100Fps.Length];
            var ok = new bool[G100Fps.Length];
            Parallel.For(0, G100Fps.Length, i => ok[i] = G100SingleFrames(G100Fps[i], out lines[i]));
            for (int i = 0; i < lines.Length; i++) Check("G100 " + G100Fps[i] + ": 200 karenin her birine konan tek karelik efekt tam o karede, yalnız bir karede", ok[i], lines[i]);
            G100Clips();
            G100KeysAndSignals();
            G100Tail();
            G100SameEverywhere();
        }

        private static EditorSession G100Session(string fps, long durationMs, int w = G100W, int h = G100H)
        {
            ProjectDocument doc;
            var errors = new List<EngineError>();
            if (!ProjectDocument.TryCreateVideoless(null, w, h, fps, durationMs, out doc, errors)) throw new InvalidOperationException(string.Join("; ", errors));
            var s = new EditorSession(doc, Effects, null, 1);
            Cmd(s, "setCanvas", "{\"background\":\"#204060\"}");
            return s;
        }

        /// <summary>Efekt k yalnız "k % 3 == part" karelerine konur (üst üste iki ters çevirme birbirini götürmesin, komşu kare de görülsün). Hem Compositor hem Renderer yolu.</summary>
        private static bool G100SingleFrames(string fpsText, out string detail)
        {
            FrameRate fps;
            FrameRate.TryParse(fpsText, out fps);
            int one = (int)Math.Floor(TimeMap.MsOfFrame(fps, 1));   // "bir kare" diyen kullanıcının yazdığı en kısa süre (33, 16, 41…)
            var bad = new List<string>();
            for (int part = 0; part < 3; part++)
                // Kullanıcı kare anını aşağı, yukarı ya da en yakına yuvarlamış olabilir: üçü de aynı kare
                for (int rounding = 0; rounding < 3; rounding++)
                {
                    EditorSession s = G100Session(fpsText, (long)Math.Ceiling(TimeMap.MsOfFrame(fps, 201)));
                    for (int k = part; k < 200; k += 3)
                    {
                        double at = TimeMap.MsOfFrame(fps, k);
                        long ms = (long)(rounding == 0 ? Math.Floor(at) : rounding == 1 ? Math.Ceiling(at) : Math.Round(at));
                        Cmd(s, "addEffect", "{\"effect\":\"invert\",\"startMs\":" + ms + ",\"envelope\":{\"attackMs\":0,\"holdMs\":" + one + ",\"decayMs\":0},\"params\":{}}");
                    }
                    ProjectDocument doc = s.Snapshot();
                    using (var c = new Compositor(Effects))
                    using (var r = new Renderer(Effects))
                    {
                        c.Prepare(doc, G100W, G100H);
                        r.Prepare(doc);
                        var buf = new byte[G100W * G100H * 4];
                        var plain = new byte[buf.Length];
                        for (int i = 0; i < plain.Length; i += 4) { plain[i] = 0x60; plain[i + 1] = 0x40; plain[i + 2] = 0x20; plain[i + 3] = 255; }
                        for (int f = 0; f <= 200; f++)
                        {
                            bool want = f < 200 && f % 3 == part;
                            c.RenderFrame(buf, f);
                            if (buf[0] > 128 != want) bad.Add("compositor kare " + f);
                            r.RenderFrame(plain, buf, G100W, G100H, f);
                            if (buf[0] > 128 != want) bad.Add("renderer kare " + f);
                        }
                    }
                }
            detail = bad.Count + " yanlış: " + string.Join(", ", bad.Take(8));
            return bad.Count == 0;
        }

        private static string G100Color(string name, SKColor c)
        {
            string path = Path.Combine(_g100Dir, name + ".png");
            using (var bmp = new SKBitmap(G100W, G100H)) { bmp.Erase(c); using (var fs = File.Create(path)) bmp.Encode(fs, SKEncodedImageFormat.Png, 100); }
            return path;
        }

        private static string G100Image(EditorSession s, string name, SKColor c)
        {
            return Cmd(s, "addMedia", new JObject { ["path"] = G100Color(name, c), ["kind"] = "image", ["width"] = G100W, ["height"] = G100H }.ToString());
        }

        /// <summary>frames karenin ilk pikselinin baskın kanalı: 'r', 'g', 'b' ya da '.' (zemin).</summary>
        private static string G100Letters(ProjectDocument doc, int frames)
        {
            var text = new char[frames];
            using (var c = new Compositor(Effects))
            {
                c.Prepare(doc, G100W, G100H);
                var buf = new byte[G100W * G100H * 4];
                for (int f = 0; f < frames; f++)
                {
                    c.RenderFrame(buf, f);
                    text[f] = buf[2] > 200 && buf[0] < 60 ? 'r' : buf[1] > 200 && buf[0] < 60 ? 'g' : buf[0] > 200 && buf[2] < 60 ? 'b' : '.';
                }
            }
            return new string(text);
        }

        private static void G100Clips()
        {
            // Uç uca, süreleri kareye oturmayan üç renkli klipler: her karede tam bir klip, sıra bozulmadan
            foreach (string fpsText in G100Fps)
            {
                FrameRate fps;
                FrameRate.TryParse(fpsText, out fps);
                EditorSession s = G100Session(fpsText, 1000);
                string[] media = { G100Image(s, "r", new SKColor(255, 0, 0)), G100Image(s, "g", new SKColor(0, 255, 0)), G100Image(s, "b", new SKColor(0, 0, 255)) };
                long t = 0;
                var expected = new List<char>();
                for (int i = 0; i < 30; i++)
                {
                    int d = 45 + i * 37 % 50;
                    Cmd(s, "addClip", "{\"media\":\"" + media[i % 3] + "\",\"startMs\":" + t + ",\"durationMs\":" + d + "}");
                    for (long f = TimeMap.FrameAtMs(fps, t); f < TimeMap.FrameAtMs(fps, t + d); f++) expected.Add("rgb"[i % 3]);
                    t += d;
                }
                string got = G100Letters(s.Snapshot(), expected.Count), want = new string(expected.ToArray());
                Check("G100 " + fpsText + ": uç uca 30 klip, boş ya da çift kare yok", got == want && want.Contains("rg"), got + " / beklenen " + want);
            }

            // Yarım kareden kısa kalan klip: bir karesini uzun komşusundan alır
            EditorSession k = G100Session("30/1", 400);
            string red = G100Image(k, "r", new SKColor(255, 0, 0)), green = G100Image(k, "g", new SKColor(0, 255, 0)), blue = G100Image(k, "b", new SKColor(0, 0, 255));
            Cmd(k, "addClip", "{\"media\":\"" + red + "\",\"startMs\":0,\"durationMs\":51}");
            Cmd(k, "addClip", "{\"media\":\"" + green + "\",\"startMs\":51,\"durationMs\":32}");
            Cmd(k, "addClip", "{\"media\":\"" + blue + "\",\"startMs\":83,\"durationMs\":200}");
            string row = G100Letters(k.Snapshot(), 9);
            Check("G100 32 ms'lik klip 30 fps'te bir karede görünür, komşusu bir kare sonra başlar", row == "rrgbbbbb.", row);
        }

        private static void G100KeysAndSignals()
        {
            // step anahtarı 67 ms'de: 30 fps'te 2. karede etkili olmalı (66,67 ms); eskiden 3. karede
            EditorSession s = G100Session("30/1", 1000);
            string red = G100Image(s, "r", new SKColor(255, 0, 0));
            string id = Cmd(s, "addClip", "{\"media\":\"" + red + "\",\"startMs\":0,\"durationMs\":1000}");
            Cmd(s, "setKeyframe", "{\"id\":\"" + id + "\",\"path\":\"transform.opacity\",\"tMs\":0,\"v\":0,\"ease\":\"step\"}");
            Cmd(s, "setKeyframe", "{\"id\":\"" + id + "\",\"path\":\"transform.opacity\",\"tMs\":67,\"v\":1,\"ease\":\"step\"}");
            Cmd(s, "setKeyframe", "{\"id\":\"" + id + "\",\"path\":\"transform.opacity\",\"tMs\":133,\"v\":0}");
            string row = G100Letters(s.Snapshot(), 8);
            Check("G100 step anahtarları (67 ms aç, 133 ms kapat) 2. ve 3. karede", row == "..rr....", row);

            // Klip efekti: klip 67 ms'de, efekt klibin 33. ms'sinde → projede 100 ms = 3. kare
            EditorSession ce = G100Session("30/1", 1000);
            string cr = G100Image(ce, "g", new SKColor(0, 255, 0));
            string cid = Cmd(ce, "addClip", "{\"media\":\"" + cr + "\",\"startMs\":67,\"durationMs\":500}");
            Cmd(ce, "addEffect", "{\"effect\":\"invert\",\"clip\":\"" + cid + "\",\"startMs\":33,\"envelope\":{\"attackMs\":0,\"holdMs\":33,\"decayMs\":0},\"params\":{}}");
            row = G100Letters(ce.Snapshot(), 8);
            Check("G100 klip içi tek karelik efekt projedeki karesinde (3)", row.Length == 8 && row.Substring(0, 3) == "..g" && row[3] == '.' && row.Substring(4) == "gggg", row);

            // Zarf tepesi: attack 0, exp sönüm; ilk karede tam güç (başlangıç 67 ms, kare 66,67 ms)
            EditorSession env = G100Session("30/1", 1000);
            Cmd(env, "addEffect", "{\"effect\":\"flash\",\"startMs\":67,\"envelope\":{\"attackMs\":0,\"holdMs\":0,\"decayMs\":200},\"params\":{\"strength\":1,\"color\":\"#FFFFFF\"}}");
            using (var c = new Compositor(Effects))
            {
                c.Prepare(env.Snapshot(), G100W, G100H);
                var a = new byte[G100W * G100H * 4];
                c.RenderFrame(a, 1); int before = a[2];
                c.RenderFrame(a, 2); int peak = a[2];
                c.RenderFrame(a, 3); int after = a[2];
                Check("G100 zarfın tepesi ilk karede: kare 1/2/3 kırmızı = " + before + "/" + peak + "/" + after, before == 0x20 && peak == 255 && after < 250 && after > before);
            }

            // Vuruş sinyali 67 ms'de: tepe 2. karede. Kapalı kapı: aynı sinyal ızgarasız okununca o karede 0'dır (eski davranış).
            var beat = new ModulatorSpec { Target = "transform.opacity", Source = ModulatorSpec.Beat, Amount = 1, DecayMs = 200, Curve = "linear" };
            EditorSession m = G100Session("30/1", 1000);
            string wav = Path.Combine(_g100Dir, "v.wav");
            _g60Dir = _g100Dir;
            G60Wav("v.wav");
            string md = Cmd(m, "addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 1000 }.ToString());
            Cmd(m, "addClip", "{\"media\":\"" + md + "\",\"startMs\":0}");
            string mc = Cmd(m, "addClip", "{\"media\":\"" + G100Image(m, "r", new SKColor(255, 0, 0)) + "\",\"startMs\":0,\"durationMs\":1000}");
            ProjectDocument md0 = m.Snapshot();
            ClipItem mclip = md0.FindClip(mc);
            mclip.Transform.Opacity = 0;
            mclip.Modulators.Add(beat);
            var fi = new FileInfo(wav);
            var an = new MediaAnalysis
            {
                SourceSizeBytes = fi.Length, SourceModifiedUnixMs = (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds,
                SourceDurationMs = 1000, HasAudio = true, Bpm = 120, Confidence = 0.9
            };
            an.Beats.Add(new BeatInfo { AtMs = 67, Strength = 1 });
            an.Levels = new LevelEnvelope { StepMs = 10, Full = new byte[101], Bass = new byte[101], Mid = new byte[101], High = new byte[101] };
            AnalysisCache.Save(wav, an);
            row = G100Letters(md0, 6);
            double raw = SignalProvider.Create(md0).Signal(beat, TimeMap.MsOfFrame(new FrameRate(30, 1), 2));
            Check("G100 67 ms'deki vuruşun tepesi 2. karede (ızgarasız sinyal o karede " + Inv(raw) + ")", row.StartsWith("..r", StringComparison.Ordinal) && row[1] == '.' && raw == 0, row);

            // Kareye oturmayan kesmede geçiş: ortası kesmenin karesinde; kesme 1017 ms → kare 31 (1033,3)
            EditorSession t = G100Session("30/1", 3000);
            string ra = G100Image(t, "r", new SKColor(255, 0, 0)), ga = G100Image(t, "g", new SKColor(0, 255, 0));
            string ca = Cmd(t, "addClip", "{\"media\":\"" + ra + "\",\"startMs\":0,\"durationMs\":1017}");
            string cb = Cmd(t, "addClip", "{\"media\":\"" + ga + "\",\"startMs\":1017,\"durationMs\":1000}");
            Cmd(t, "addTransition", "{\"fromClip\":\"" + ca + "\",\"toClip\":\"" + cb + "\",\"transition\":\"fade\",\"durationMs\":200}");
            using (var c = new Compositor(Effects))
            {
                c.Prepare(t.Snapshot(), G100W, G100H);
                var a = new byte[G100W * G100H * 4];
                c.RenderFrame(a, 31);
                int r = a[2], g = a[1];
                Check("G100 geçişin ortası kesmenin karesinde (kırmızı " + r + ", yeşil " + g + ")", Math.Abs(r - g) <= 3 && r > 60);
            }
        }

        private static void G100Tail()
        {
            // Proje 110 ms = 3 kare (0..2). 101 ms'deki efekt 3. kareye oturur ama o kare yok: son kareye çekilir
            EditorSession s = G100Session("30/1", 110);
            Cmd(s, "addEffect", "{\"effect\":\"invert\",\"startMs\":101,\"envelope\":{\"attackMs\":0,\"holdMs\":9,\"decayMs\":0},\"params\":{}}");
            var grid = new FrameGrid(s.Snapshot(), new FrameRate(30, 1));
            FrameSpan span = grid.Of(s.Document.AllItems().First());
            Check("G100 sondaki yarım karede başlayan efekt son karede (belgede olmayan öğe boş aralık)", grid.FrameCount == 3 && span.EndFrame == 0);
            ProjectDocument doc = s.Snapshot();
            span = new FrameGrid(doc, new FrameRate(30, 1)).Of(doc.AllItems().First());
            Check("G100 aynı efektin kare aralığı [2, 3)", span.StartFrame == 2 && span.EndFrame == 3, span.StartFrame + ".." + span.EndFrame);
            string png = Path.Combine(_g100Dir, "son.png");
            RenderFrameResult r = RenderService.RenderFrameToPng(doc, Effects, 109, png);
            Check("G100 frame --at 109 dışa aktarmanın son karesini verir (2), siyah kare değil", r.Ok && r.FrameIndex == 2, string.Join("; ", r.Errors));
        }

        /// <summary>frame, contact-sheet ile dışa aktarma ve önizleme aynı Compositor'dan geçer; burada gerçek çıktıları karşılaştırılır.</summary>
        private static void G100SameEverywhere()
        {
            EditorSession s = G100Session("30/1", 700, 64, 36);
            string red = G100Image(s, "r", new SKColor(200, 30, 30));
            string id = Cmd(s, "addClip", "{\"media\":\"" + red + "\",\"startMs\":33,\"durationMs\":600}");
            foreach (string k in new[] { "0,\"v\":0.3", "67,\"v\":1", "233,\"v\":0.5" }) Cmd(s, "setKeyframe", "{\"id\":\"" + id + "\",\"path\":\"transform.scale\",\"tMs\":" + k + "}");
            foreach (int f in new[] { 0, 2, 4, 5, 7, 11, 20 })
                Cmd(s, "addEffect", "{\"effect\":\"invert\",\"startMs\":" + Math.Round(f * 1000 / 30.0) + ",\"envelope\":{\"attackMs\":0,\"holdMs\":33,\"decayMs\":0},\"params\":{}}");
            G101Amount(s, null, 0.8);   // hareket bulanıklığı açıkken de üçü aynı kare
            ProjectDocument doc = s.Snapshot();
            var exported = new List<byte[]>();
            var opt = new ExportOptions { OutputPath = Path.Combine(_g100Dir, "ayni.mp4"), IncludeAudio = false, FrameTap = (i, b) => exported.Add((byte[])b.Clone()) };
            ExportResult er = RenderService.Export(doc, Effects, opt, null, CancellationToken.None);
            Check("G100 dışa aktarma 21 kare", er.Ok && exported.Count == 21, string.Join("; ", er.Errors) + " " + exported.Count);

            int different = 0;
            using (var player = new PreviewPlayer(Effects, null))
            using (var ready = new AutoResetEvent(false))
            {
                player.FrameReady += (o, e) => ready.Set();
                player.SetDocument(doc);
                for (int f = 0; f < exported.Count; f++)
                {
                    string png = Path.Combine(_g100Dir, "k.png");
                    RenderService.RenderFrameToPng(doc, Effects, (long)Math.Round(f * 1000 / 30.0), png);
                    using (SKBitmap bmp = SKBitmap.Decode(png))
                    {
                        var px = new byte[exported[f].Length];
                        System.Runtime.InteropServices.Marshal.Copy(bmp.GetPixels(), px, 0, px.Length);
                        if (!Same(px, exported[f])) different++;
                    }
                    player.Seek(f);
                    var got = new byte[exported[f].Length];
                    long shown = -1;
                    var sw = Stopwatch.StartNew();
                    while (shown != f && sw.ElapsedMilliseconds < 3000) { ready.WaitOne(50); if (!player.TryCopyLatestFrame(got, out shown)) shown = -1; }
                    if (shown != f || !Same(got, exported[f])) different++;
                }
            }
            Check("G100 frame ve önizleme, dışa aktarmanın 21 karesiyle bayt bayt aynı", different == 0, different + " farklı");
        }
    }
}
