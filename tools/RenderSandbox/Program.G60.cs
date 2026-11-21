using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Modulation;
using MyProject.Engine.Render;
using MyProject.Video;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    /// <summary>
    /// G60 modülatör (render): vuruş/ses düzeyi/LFO modülatörlü kareler, modülatörsüz ama AYNI sayıyı elle yazılmış kareyle BAYT BAYT eşit olmalı
    /// ("modülatör = taban + sinyal"in render yolundaki kanıtı). Vuruşlar kare sınırına oturtulmuş, elle hazırlanmış bir analysis.json'dan gelir
    /// (30 fps'te 500 ms = kare 15), böylece "vuruş karesi" tam bellidir. Altın kareler tools\RenderSandbox\golden\g60_*.png.
    /// </summary>
    internal static partial class Program
    {
        private const int G60W = 640, G60H = 360;
        private static string _g60Dir;

        /// <summary>3 sn'lik (48 kHz stereo 16 bit) sessiz WAV: yalnız analysis.json'un parmak izi için gerçek bir ses dosyası olsun.</summary>
        private static string G60Wav(string name)
        {
            string path = Path.Combine(_g60Dir, name);
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = 3 * 48000 * 4;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                w.Write(System.Text.Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
                w.Write(new byte[dataBytes]);
            }
            return path;
        }

        /// <summary>
        /// Elle hazırlanmış analiz: vuruşlar 500, 1000 … 2500 ms (kare 15, 30, 45 …), güç 0,8; bas bandı 0–1500 ms'de tam (255), sonra 0; öteki bantlar 0.
        /// Gerçek ses analizi değil; render yolunun analysis.json'u OKUYUP kullandığını kare düzeyinde sınamak içindir (analiz mantığı EngineSandbox'ta).
        /// </summary>
        private static void G60SaveAnalysis(string wav)
        {
            var fi = new FileInfo(wav);
            var a = new MediaAnalysis
            {
                SourceSizeBytes = fi.Length,
                SourceModifiedUnixMs = (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds,
                SourceDurationMs = 3000,
                HasAudio = true,
                Bpm = 120,
                Confidence = 0.9
            };
            for (int i = 0; i < 5; i++) a.Beats.Add(new BeatInfo { AtMs = 500 + i * 500, Strength = 0.8, Downbeat = i % 4 == 0, Accent = false });
            var lv = new LevelEnvelope { StepMs = 10 };
            int n = 301;
            lv.Full = new byte[n]; lv.Bass = new byte[n]; lv.Mid = new byte[n]; lv.High = new byte[n];
            for (int i = 0; i < n; i++) { lv.Bass[i] = (byte)(i * 10 < 1500 ? 255 : 0); lv.Full[i] = 255; }
            a.Levels = lv;
            AnalysisCache.Save(wav, a);
        }

        private static string G60ScenePng()
        {
            string path = Path.Combine(_g60Dir, "sahne.png");
            G44SavePng(path, G58GoldenScene(), G58W, G58H);
            return path;
        }

        /// <summary>640x360 tuval, sahne görseli 3 sn, ses klibi (analizli), 3 sn'lik shake (amplitude 12, düz tutma).</summary>
        private static EditorSession G60Session(string wav, bool withEffect = true)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":" + G60W + ",\"height\":" + G60H + ",\"background\":\"#000000\"}");
            string img = Cmd(s, "addMedia", new JObject { ["path"] = G60ScenePng(), ["kind"] = "image", ["width"] = G58W, ["height"] = G58H }.ToString());
            Cmd(s, "addClip", "{\"media\":\"" + img + "\",\"startMs\":0,\"durationMs\":3000}");
            string au = Cmd(s, "addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 3000 }.ToString());
            Cmd(s, "addClip", "{\"media\":\"" + au + "\",\"startMs\":0}");
            if (withEffect) Cmd(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":0,\"envelope\":{\"attackMs\":0,\"holdMs\":3000,\"decayMs\":0},\"params\":{\"amplitude\":12},\"seed\":7}");
            return s;
        }

        private static string G60Fx(EditorSession s) { return s.Document.AllItems().First().Id; }
        private static string G60Clip(EditorSession s) { return s.Document.Tracks.SelectMany(t => t.Clips).First(c => c.Transform != null).Id; }

        private static byte[] G60Frame(ProjectDocument doc, long frame, List<EngineError> warnings = null)
        {
            using (var c = new Compositor(Effects))
            {
                RenderPrepareResult r = c.Prepare(doc, G60W, G60H);
                if (r.Errors.Count > 0) throw new InvalidOperationException("Prepare: " + string.Join("; ", r.Errors));
                if (warnings != null) warnings.AddRange(c.ReadWarnings);
                var buf = new byte[G60W * G60H * 4];
                c.RenderFrame(buf, frame);
                return buf;
            }
        }

        private static int G60Bright(byte[] f)
        {
            int n = 0;
            for (int i = 0; i < f.Length; i += 4) if (f[i + 1] > 200 && f[i + 2] > 200) n++;   // beyaz/sıcak sarı güneş diski
            return n;
        }

        private static void T_G60_Modulator()
        {
            Section("G60) Modülatör: vuruş / ses düzeyi / LFO ile kare düzeyinde eşitlik, altın kareler, belirlenimlilik, analiz yok");
            _g60Dir = Path.Combine(_dir, "G60");
            Directory.CreateDirectory(_g60Dir);
            string wav = G60Wav("muzik.wav");
            G60SaveAnalysis(wav);
            double baseAmp = 12;

            // ---- shake: params.amplitude ← beat
            EditorSession a = G60Session(wav);
            Cmd(a, "setModulator", "{\"id\":\"" + G60Fx(a) + "\",\"target\":\"params.amplitude\",\"source\":\"beat\",\"amount\":18,\"beat\":{\"decayMs\":180,\"curve\":\"outQuad\"}}");
            ProjectDocument da = a.Snapshot();
            Check("g60 modülatörlü belge basit (hızlı) yola GİRMEZ (Compositor çizer)", !Compositor.IsSimple(da));
            EditorSession plain = G60Session(wav);
            ProjectDocument dp = plain.Snapshot();

            Func<double, ProjectDocument> staticAmp = v =>
            {
                EditorSession b = G60Session(wav);
                Cmd(b, "setParam", "{\"id\":\"" + G60Fx(b) + "\",\"name\":\"amplitude\",\"value\":" + v.ToString("R", CultureInfo.InvariantCulture) + "}");
                return b.Snapshot();
            };

            byte[] beatFrame = G60Frame(da, 15);   // 500 ms: vuruş anı
            Check("g60 shake: vuruş karesi (500 ms) = genlik 12 + 18 = 30 ile elle yazılmış kareyle BAYT BAYT aynı", beatFrame.SequenceEqual(G60Frame(staticAmp(baseAmp + 18).Clone(), 15)));
            byte[] after = G60Frame(da, 21);       // 700 ms: 200 ms sonra, sönmüş
            Check("g60 shake: vuruştan 200 ms sonra (kare 21) modülatörsüz kareyle bayt bayt aynı (genlik temel 12)", after.SequenceEqual(G60Frame(dp, 21)));
            byte[] before = G60Frame(da, 14);      // 466 ms: ilk vuruştan önce
            Check("g60 shake: ilk vuruştan önce (kare 14) modülatörsüz kareyle bayt bayt aynı", before.SequenceEqual(G60Frame(dp, 14)));
            ModulatorSpec spec = da.AllItems().First().Modulators[0];
            SignalProvider sp = SignalProvider.Create(da);
            double mid = baseAmp + sp.Value(spec, TimeMap.MsOfFrame(new FrameRate(30, 1), 18));   // 600 ms: sönümün ortası
            Check("g60 shake: sönümün ortası (kare 18, genlik " + Inv(mid) + ") elle yazılmış kareyle bayt bayt aynı", G60Frame(da, 18).SequenceEqual(G60Frame(staticAmp(mid), 18)));
            Check("bilerek-boz: vuruş karesi, sönmüş kareden FARKLI (modülatör gerçekten bir şey değiştiriyor)", !beatFrame.SequenceEqual(after));
            Check("bilerek-boz: vuruş karesi, yanlış genlikle (31) çizilen kareden FARKLI (eşitlik kontrolü hassas)", !beatFrame.SequenceEqual(G60Frame(staticAmp(baseAmp + 19), 15)));
            G44Golden("g60_shake_beat", beatFrame, G60W, G60H);

            // ---- klip: scale ← beat
            EditorSession c1 = G60Session(wav, false);
            Cmd(c1, "setModulator", "{\"id\":\"" + G60Clip(c1) + "\",\"target\":\"scale\",\"source\":\"beat\",\"amount\":0.5,\"beat\":{\"decayMs\":180}}");
            ProjectDocument dc = c1.Snapshot();
            byte[] scaleBeat = G60Frame(dc, 15);
            EditorSession c2 = G60Session(wav, false);
            Cmd(c2, "setTransform", "{\"id\":\"" + G60Clip(c2) + "\",\"scale\":1.5}");
            Check("g60 klip scale: vuruş karesi (ölçek 1 + 0,5) = elle yazılmış ölçek 1,5 ile bayt bayt aynı", scaleBeat.SequenceEqual(G60Frame(c2.Snapshot(), 15)));
            EditorSession c3 = G60Session(wav, false);
            byte[] scaleAfter = G60Frame(dc, 21);
            Check("g60 klip scale: vuruştan 200 ms sonra ölçek 1 (modülatörsüz kareyle aynı)", scaleAfter.SequenceEqual(G60Frame(c3.Snapshot(), 21)));
            int brightBeat = G60Bright(scaleBeat), brightAfter = G60Bright(scaleAfter);
            Check("g60 klip scale: vuruş karesinde güneş diski büyük (" + brightBeat + " px, normalde " + brightAfter + " px; oran ≥ 1,8)", brightAfter > 0 && brightBeat >= 1.8 * brightAfter);
            G44Golden("g60_scale_beat", scaleBeat, G60W, G60H);

            // ---- kamera: zoom ← beat
            EditorSession k1 = G60Session(wav, false);
            Cmd(k1, "setModulator", "{\"id\":\"camera\",\"target\":\"zoom\",\"source\":\"beat\",\"amount\":0.05}");
            EditorSession k2 = G60Session(wav, false);
            Cmd(k2, "setCamera", "{\"zoom\":1.05}");
            Check("g60 kamera zoom: vuruş karesi = elle yazılmış zoom 1,05 ile bayt bayt aynı", G60Frame(k1.Snapshot(), 15).SequenceEqual(G60Frame(k2.Snapshot(), 15)));

            // ---- level: params.amplitude ← bas düzeyi (yumuşatmasız); 0–1500 ms yüksek, sonra 0
            EditorSession l1 = G60Session(wav);
            Cmd(l1, "setModulator", "{\"id\":\"" + G60Fx(l1) + "\",\"target\":\"params.amplitude\",\"source\":\"level\",\"amount\":20,\"level\":{\"band\":\"bass\",\"smoothMs\":0}}");
            ProjectDocument dl = l1.Snapshot();
            Check("g60 level: 750 ms (kare 22,5→23 ≈ 767 ms) bas yüksek → genlik 12 + 20 ile bayt bayt aynı", G60Frame(dl, 23).SequenceEqual(G60Frame(staticAmp(baseAmp + 20), 23)));
            Check("g60 level: 2000 ms'de bas yok → modülatörsüz kareyle aynı", G60Frame(dl, 60).SequenceEqual(G60Frame(dp, 60)));

            // ---- lfo: params.amplitude ← sine 1 Hz, amount 10
            EditorSession o1 = G60Session(wav);
            Cmd(o1, "setModulator", "{\"id\":\"" + G60Fx(o1) + "\",\"target\":\"params.amplitude\",\"source\":\"lfo\",\"amount\":10,\"lfo\":{\"hz\":1,\"shape\":\"sine\"}}");
            ProjectDocument dlfo = o1.Snapshot();
            SignalProvider spl = SignalProvider.Create(dlfo);
            double lfoAmp = baseAmp + spl.Value(dlfo.AllItems().First().Modulators[0], TimeMap.MsOfFrame(new FrameRate(30, 1), 8));
            Check("g60 lfo: kare 8 (266 ms, genlik " + Inv(lfoAmp) + ") elle yazılmış kareyle bayt bayt aynı", G60Frame(dlfo, 8).SequenceEqual(G60Frame(staticAmp(lfoAmp), 8)));
            Check("g60 lfo: kare 8 ile kare 23 (sinyal ters işaret) FARKLI kareler üretir", !G60Frame(dlfo, 8).SequenceEqual(G60Frame(dlfo, 23)));

            // ---- belirlenimlilik: iki ayrı render, ve rastgele erişim
            var hashesA = new List<string>();
            var hashesB = new List<string>();
            foreach (var list in new[] { hashesA, hashesB })
                using (var c = new Compositor(Effects))
                {
                    c.Prepare(da, G60W, G60H);
                    var buf = new byte[G60W * G60H * 4];
                    for (long f = 0; f < 45; f++)
                    {
                        c.RenderFrame(buf, f);
                        using (var md5 = System.Security.Cryptography.MD5.Create()) list.Add(BitConverter.ToString(md5.ComputeHash(buf)));
                    }
                }
            Check("g60 belirlenimli: iki ayrı render (45 kare) bayt bayt aynı", hashesA.SequenceEqual(hashesB));
            Check("g60 vuruş kareleri arasında kareler çeşitli (45 karede ≥ 10 farklı kare: modülatör hareket ediyor)", hashesA.Distinct().Count() >= 10, hashesA.Distinct().Count().ToString());
            using (var c = new Compositor(Effects))
            {
                c.Prepare(da, G60W, G60H);
                var buf = new byte[G60W * G60H * 4];
                c.RenderFrame(buf, 40);
                c.RenderFrame(buf, 3);
                c.RenderFrame(buf, 15);
                Check("g60 rastgele erişim: kareler 40, 3, 15 sırasıyla çizilince kare 15 sıralı render'daki ile aynı (önceki kareye bağımlılık yok)", buf.SequenceEqual(beatFrame));
            }

            // ---- hız (paralel yükte): modülatörsüz kare süresi ile 10 modülatörlü kare süresi
            double plainMs = G60TimeFrames(dp), modMs;
            {
                EditorSession many = G60Session(wav);
                string fx = G60Fx(many), clip = G60Clip(many);
                Cmd(many, "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"params.amplitude\",\"source\":\"beat\",\"amount\":18}");
                Cmd(many, "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"params.frequency\",\"source\":\"level\",\"amount\":4,\"level\":{\"band\":\"bass\"}}");
                Cmd(many, "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":0.2}");
                Cmd(many, "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"mix\",\"source\":\"noise\",\"amount\":0.1}");
                foreach (string t in new[] { "scale", "rotation", "opacity", "x", "y" })
                    Cmd(many, "setModulator", "{\"id\":\"" + clip + "\",\"target\":\"" + t + "\",\"source\":\"lfo\",\"amount\":0}");   // amount 0: sinyal hesaplanır ama görüntü yolu değişmez → ölçülen fark YALNIZ modülasyon maliyeti
                Cmd(many, "setModulator", "{\"id\":\"camera\",\"target\":\"zoom\",\"source\":\"beat\",\"amount\":0}");
                modMs = G60TimeFrames(many.Snapshot());
            }
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Check("g60 hız (paralel yükte): modülatörsüz " + Inv(plainMs) + " ms/kare; 10 modülatörlü " + Inv(modMs) + " ms/kare (ek " + Inv(modMs - plainMs) + " ms; hedef ≤ 0,5, yalnız VFX_PERF_STRICT=1 iken kapı)",
                !strict || modMs - plainMs <= 0.5 || modMs <= plainMs * 1.1);

            // ---- analiz yok: uyarı + sinyal 0 + çıkış başarılı
            var warnOk = new List<EngineError>();
            G60Frame(da, 15, warnOk);
            Check("g60 analiz varken Compositor uyarısı yok", warnOk.Count == 0);
            File.Delete(MediaAnalysis.SidecarPath(wav));   // bilerek-boz: analiz dosyası silinir
            var warn = new List<EngineError>();
            byte[] noAnalysis = G60Frame(da, 15, warn);
            Check("bilerek-boz: analiz dosyası silinince uyarı ÇIKAR (MODULATOR_NO_ANALYSIS: " + (warn.Count > 0 ? warn[0].Message : "yok") + ")",
                warn.Count == 1 && warn[0].Code == "MODULATOR_NO_ANALYSIS" && warn[0].Message.Contains("analiz yok") && warn[0].Hint.Contains("vfxcli analyze"));
            Check("g60 analiz yokken sinyal 0: vuruş karesi modülatörsüz kareyle aynı, çökme yok", noAnalysis.SequenceEqual(G60Frame(dp, 15)));
            string mp4 = Path.Combine(_g60Dir, "analizsiz.mp4");
            ExportResult er = RenderService.Export(da, Effects, new ExportOptions { OutputPath = mp4, MaxHeight = 180, IncludeAudio = false, ToMs = 700 }, null, CancellationToken.None);
            Check("g60 analiz yokken dışa aktarma BAŞARILI (çıkış 0) ve sonuçta MODULATOR_NO_ANALYSIS uyarısı var", er.Ok && File.Exists(mp4) && er.Warnings.Any(w => w.Code == "MODULATOR_NO_ANALYSIS"),
                er.Ok ? "uyarılar: " + string.Join("; ", er.Warnings.Select(w => w.Code)) : string.Join("; ", er.Errors));
            G60SaveAnalysis(wav);   // geri koy
            ExportResult er2 = RenderService.Export(da, Effects, new ExportOptions { OutputPath = Path.Combine(_g60Dir, "analizli.mp4"), MaxHeight = 180, IncludeAudio = false, ToMs = 700 }, null, CancellationToken.None);
            Check("g60 analiz geri gelince dışa aktarma uyarısız", er2.Ok && !er2.Warnings.Any(w => w.Code == "MODULATOR_NO_ANALYSIS"));
        }

        private static double G60TimeFrames(ProjectDocument doc)
        {
            using (var c = new Compositor(Effects))
            {
                c.Prepare(doc, G60W, G60H);
                var buf = new byte[G60W * G60H * 4];
                for (long f = 0; f < 10; f++) c.RenderFrame(buf, f);   // ısınma
                double best = double.MaxValue;
                for (int run = 0; run < 3; run++)
                {
                    var sw = Stopwatch.StartNew();
                    for (long f = 0; f < 60; f++) c.RenderFrame(buf, f);
                    sw.Stop();
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds / 60.0);
                }
                return best;
            }
        }
    }
}
