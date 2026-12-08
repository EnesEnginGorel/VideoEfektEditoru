using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G74 (Dalga T1): medya soyutlaması. Sentetik, ffmpeg'siz IMediaBackend ile dışa aktarma/tek kare/hata yolu;
    // varsayılan yolun hâlâ ffmpeg olduğu. Sentetik altyapı yalnız bu dosyadadır (kütüphanede test kodu yok).
    internal static partial class Program
    {
        private const int G74W = 640, G74H = 360;
        private const long G74DurationMs = 3000;
        private static readonly FrameRate G74Fps = new FrameRate(30000, 1001);

        /// <summary>Bellekte çalışan sahte altyapı: okuyucu belirlenimli desen üretir, yazıcı kareleri sayar ve özetler. Hiçbir süreç başlatmaz.</summary>
        private sealed class SyntheticMediaBackend : IMediaBackend
        {
            public int ReaderOpens, WriterOpens, ProbeCalls, ImportCalls;
            public double LastReaderStartSeconds = -1;
            public string LastReaderColorSpace;
            /// <summary>&gt; 0: okuyucu bu numaralı ReadFrame çağrısında (1'den) false döner ("kesik dosya" taklidi).</summary>
            public int FailReadAt;
            public readonly List<SyntheticSink> Sinks = new List<SyntheticSink>();

            public string Name { get { return "synthetic"; } }
            public IMediaProbe Probe { get; private set; }
            public IMediaImporter Importer { get; private set; }

            public SyntheticMediaBackend()
            {
                Probe = new SyntheticProbe(this);
                Importer = new SyntheticImporter(this);
            }

            public IFrameSource OpenReader(string path, int width, int height, FrameRate fps, double startSeconds, string sourceColorSpace)
            {
                ReaderOpens++;
                LastReaderStartSeconds = startSeconds;
                LastReaderColorSpace = sourceColorSpace;
                return new SyntheticSource(width, height, fps, startSeconds, FailReadAt);
            }

            public IFrameSink OpenWriter(string outputPath, int width, int height, FrameRate fps, string audioSourcePath, EncodeOptions encode)
            {
                WriterOpens++;
                var sink = new SyntheticSink(outputPath, width, height, fps);
                Sinks.Add(sink);
                return sink;
            }

            private sealed class SyntheticProbe : IMediaProbe
            {
                private readonly SyntheticMediaBackend _owner;
                public SyntheticProbe(SyntheticMediaBackend owner) { _owner = owner; }
                public VideoInfo Probe(string path) { _owner.ProbeCalls++; return G74Info(path); }
            }

            private sealed class SyntheticImporter : IMediaImporter
            {
                private readonly SyntheticMediaBackend _owner;
                public SyntheticImporter(SyntheticMediaBackend owner) { _owner = owner; }
                public string SourceHint { get { return "sentetik kaynak"; } }
                public ImportResult Import(string sourcePath, IProgress<double> progress, CancellationToken ct)
                {
                    _owner.ImportCalls++;
                    var r = new ImportResult();
                    G74Set(r, "WorkingCopyPath", sourcePath);
                    G74Set(r, "WorkingInfo", G74Info(sourcePath));
                    G74Set(r, "FromCache", true);
                    return r;
                }
            }
        }

        private sealed class SyntheticSource : IFrameSource
        {
            private readonly long _first, _total;
            private readonly int _failAt;
            private int _calls;

            public SyntheticSource(int w, int h, FrameRate fps, double startSeconds, int failAt)
            {
                Width = w; Height = h; Fps = fps; StartSeconds = startSeconds;
                FrameSizeBytes = w * h * 4;
                _first = (long)Math.Round(startSeconds * fps.Num / fps.Den);
                _total = TimeMap.FrameAtMs(fps, G74DurationMs) - _first;
                _failAt = failAt;
            }

            public int Width { get; private set; }
            public int Height { get; private set; }
            public FrameRate Fps { get; private set; }
            public int FrameSizeBytes { get; private set; }
            public long FramesRead { get; private set; }
            public double StartSeconds { get; private set; }
            public bool EndOfStream { get; private set; }
            public string LastError { get { return ""; } }

            public bool ReadFrame(byte[] buffer)
            {
                if (buffer == null || buffer.Length < FrameSizeBytes) throw new ArgumentException("Tampon çok küçük.", "buffer");
                _calls++;
                if (EndOfStream || FramesRead >= _total || (_failAt > 0 && _calls >= _failAt)) { EndOfStream = true; return false; }
                // Belirlenimli desen (System.Random yok): kare numarasına ve konuma bağlı degrade
                long g = _first + FramesRead;
                int i = 0;
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++, i += 4)
                    {
                        buffer[i] = (byte)((x * 255 / Width + g * 3) & 255);
                        buffer[i + 1] = (byte)((y * 255 / Height + g * 5) & 255);
                        buffer[i + 2] = (byte)(((x + y) * 2 + g * 7) & 255);
                        buffer[i + 3] = 255;
                    }
                FramesRead++;
                return true;
            }

            public double TimeOfFrame(long frameIndex) { return Fps.TimeOfFrame(frameIndex); }

            public FrameReadOutcome Finish(long expectedFrames = -1, int frameTolerance = FrameReadOutcome.DefaultFrameTolerance)
            {
                if (!EndOfStream) throw new InvalidOperationException("Finish yalnız ReadFrame false döndükten sonra çağrılır.");
                return new FrameReadOutcome(0, FramesRead, expectedFrames, frameTolerance, 0, "");
            }

            public void Dispose() { }
        }

        private sealed class SyntheticSink : IFrameSink
        {
            private readonly string _path;
            public readonly List<string> Hashes = new List<string>();
            public bool Finished, Disposed;
            public long NonBlank;

            public SyntheticSink(string path, int w, int h, FrameRate fps)
            {
                _path = path; Width = w; Height = h; Fps = fps; FrameSizeBytes = w * h * 4;
            }

            public int Width { get; private set; }
            public int Height { get; private set; }
            public FrameRate Fps { get; private set; }
            public int FrameSizeBytes { get; private set; }
            public long FramesWritten { get; private set; }
            public string LastError { get { return ""; } }

            public void WriteFrame(byte[] bgra)
            {
                if (bgra == null || bgra.Length != FrameSizeBytes) throw new ArgumentException("Kare boyutu yanlış.", "bgra");
                using (var sha = SHA1.Create()) Hashes.Add(BitConverter.ToString(sha.ComputeHash(bgra)));
                bool any = false;
                for (int i = 0; i < bgra.Length; i++) if (bgra[i] != 0) { any = true; break; }
                if (any) NonBlank++;
                FramesWritten++;
            }

            public void Finish()
            {
                File.WriteAllText(_path, "sentetik çıktı: " + FramesWritten + " kare");   // dosya YALNIZ Finish'te oluşur (yarım dosya yok)
                Finished = true;
            }

            public void Dispose() { Disposed = true; }
        }

        private static VideoInfo G74Info(string path)
        {
            var v = (VideoInfo)Activator.CreateInstance(typeof(VideoInfo), true);
            G74Set(v, "Path", path);
            G74Set(v, "Width", G74W); G74Set(v, "Height", G74H);
            G74Set(v, "DisplayWidth", G74W); G74Set(v, "DisplayHeight", G74H);
            G74Set(v, "Fps", G74Fps);
            G74Set(v, "Duration", TimeSpan.FromMilliseconds(G74DurationMs));
            G74Set(v, "SampleAspectRatio", "1:1");
            G74Set(v, "ColorSpace", "bt709");
            return v;
        }

        private static void G74Set(object target, string property, object value)
        {
            target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetSetMethod(true).Invoke(target, new[] { value });
        }

        private static ProjectDocument G74Project(string dummyVideo)
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(G74Fps), new BuiltInEffectSource(), null, 42);
            CommandResult cr = s.Execute("setMedia", new JObject
            {
                ["path"] = dummyVideo, ["fps"] = G74Fps.ToString(), ["durationMs"] = G74DurationMs, ["width"] = G74W, ["height"] = G74H
            });
            if (!cr.Ok) throw new InvalidOperationException("G74 setMedia: " + cr.Errors[0].Message);
            Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":300,\"seed\":7,\"envelope\":{\"attackMs\":100,\"holdMs\":1200,\"decayMs\":300}}");
            Run(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":1500,\"seed\":9}");
            return s.Document;
        }

        private static void T_G74()
        {
            Section("G74) medya soyutlaması: sentetik (ffmpeg'siz) IMediaBackend ile dışa aktarma, tek kare, varsayılan yol, hata");
            string dir = Path.Combine(_outDir, "g74");
            Directory.CreateDirectory(dir);
            string dummy = Path.Combine(dir, "sentetik.mp4");
            File.WriteAllText(dummy, "gerçek video değil: sentetik altyapı dosyayı hiç açmaz");
            ProjectDocument doc = G74Project(dummy);
            var effects = new BuiltInEffectSource();
            long expected = TimeMap.FrameAtMs(G74Fps, G74DurationMs);   // beklenen kare sayısı belgenin rasyonel fps'inden (TimeMap) hesaplanır, 30 sabit varsayılmaz

            // 1) Dışa aktarma: ffmpeg yok, kare sayısı tam, kareler boş değil
            var be = new SyntheticMediaBackend();
            string out1 = Path.Combine(dir, "a.mp4");
            ExportResult r1 = RenderService.Export(doc, effects, new ExportOptions { OutputPath = out1, Media = be }, null, CancellationToken.None);
            SyntheticSink s1 = be.Sinks.Count == 1 ? be.Sinks[0] : null;
            Check("G74-1 sentetik altyapıyla dışa aktarma Ok", r1.Ok && s1 != null && s1.Finished, string.Join("; ", r1.Errors.Concat(r1.PrepareErrors).Select(e => e.ToString())));
            Check("G74-1 ffmpeg HİÇ başlamadı: okuyucu 1, yazıcı 1 kez altyapıdan açıldı (varsayılan ffmpeg altyapısı çağrılmadı)", be.ReaderOpens == 1 && be.WriterOpens == 1 && be.LastReaderColorSpace == "bt709");
            Check("G74-1 yazılan kare sayısı = beklenen " + expected + " (29,97'de kayma yok)", r1.FramesWritten == expected && s1 != null && s1.FramesWritten == expected,
                r1.FramesWritten + " / " + (s1 == null ? -1 : s1.FramesWritten));
            Check("G74-1 her kare boş değil (siyah/sıfır kare yok)", s1 != null && s1.NonBlank == expected);
            Check("G74-1 kareler birbirinden farklı (desen + efekt zamanla değişiyor)", s1 != null && s1.Hashes.Distinct().Count() > expected / 2, s1 == null ? null : s1.Hashes.Distinct().Count() + " farklı");
            Check("G74-1 çıktı yalnız Finish'te oluştu, yazıcı bırakıldı", File.Exists(out1) && s1 != null && s1.Disposed);
            Check("G74-1 kare boyutu belgeden (640x360) ve fps rasyonel (30000/1001)", s1 != null && s1.Width == G74W && s1.Height == G74H && s1.Fps.Num == 30000 && s1.Fps.Den == 1001);

            // 1b) Çok klipli + geçişli proje (Compositor yolu): ffmpeg yine hiç başlamaz
            string dummyB = Path.Combine(dir, "sentetik_b.mp4");
            File.WriteAllText(dummyB, "gerçek video değil");
            var ms = new EditorSession(ProjectDocument.CreateEmpty(G74Fps), effects, null, 42);
            string ma = Run(ms, "addMedia", "{\"path\":" + JValue.CreateString(dummy).ToString(Newtonsoft.Json.Formatting.None) + ",\"durationMs\":3000,\"width\":640,\"height\":360,\"hasAudio\":false}").CreatedIds[0];
            string mb = Run(ms, "addMedia", "{\"path\":" + JValue.CreateString(dummyB).ToString(Newtonsoft.Json.Formatting.None) + ",\"durationMs\":3000,\"width\":640,\"height\":360,\"hasAudio\":false}").CreatedIds[0];
            string ca = Run(ms, "addClip", "{\"media\":\"" + ma + "\",\"startMs\":0,\"inMs\":0,\"outMs\":1500}").CreatedIds[0];
            string cb = Run(ms, "addClip", "{\"media\":\"" + mb + "\",\"startMs\":1500,\"inMs\":500,\"outMs\":2000}").CreatedIds[0];
            Run(ms, "addTransition", "{\"fromClip\":\"" + ca + "\",\"toClip\":\"" + cb + "\",\"transition\":\"push\",\"durationMs\":500}");
            Run(ms, "addEffect", "{\"effect\":\"shake\",\"startMs\":300,\"seed\":7}");
            Check("G74-1b proje çok klipli + geçişli (Compositor yolu)", RenderService.UsesCompositor(ms.Document) && ms.Document.Tracks.SelectMany(t => t.Transitions).Any());
            long expectedMulti = TimeMap.FrameAtMs(G74Fps, 3000);
            var beM = new SyntheticMediaBackend();
            ExportResult rm = RenderService.Export(ms.Document, effects, new ExportOptions { OutputPath = Path.Combine(dir, "m.mp4"), IncludeAudio = false, Media = beM }, null, CancellationToken.None);
            Check("G74-1b çok klipli dışa aktarma Ok, kare sayısı tam, ffmpeg yok (2 klip kaynağı + 1 yazıcı altyapıdan açıldı)",
                rm.Ok && rm.FramesWritten == expectedMulti && beM.ReaderOpens >= 2 && beM.WriterOpens == 1 && beM.Sinks[0].Finished && beM.Sinks[0].NonBlank == expectedMulti,
                string.Join("; ", rm.Errors.Concat(rm.PrepareErrors).Select(e => e.ToString())) + " kare " + rm.FramesWritten + " okuyucu " + beM.ReaderOpens);
            var beM2 = new SyntheticMediaBackend();
            RenderService.Export(ms.Document, effects, new ExportOptions { OutputPath = Path.Combine(dir, "m2.mp4"), IncludeAudio = false, Media = beM2 }, null, CancellationToken.None);
            Check("G74-1b çok klipli çıktı iki kez bayt bayt aynı (belirlenimli)", beM2.Sinks.Count == 1 && beM2.Sinks[0].Hashes.SequenceEqual(beM.Sinks[0].Hashes));
            var beMf = new SyntheticMediaBackend();
            RenderFrameResult mf = RenderService.RenderFrameToPng(ms.Document, effects, 1700, Path.Combine(dir, "m.png"), null, beMf);
            Check("G74-1b çok klipli tek kare de altyapıdan okundu", mf.Ok && beMf.ReaderOpens >= 1, string.Join("; ", mf.Errors.Select(e => e.ToString())));

            // 2) Belirlenimlilik: aynı proje iki kez → kare özetleri bayt bayt aynı
            var be2 = new SyntheticMediaBackend();
            ExportResult r2 = RenderService.Export(doc, effects, new ExportOptions { OutputPath = Path.Combine(dir, "b.mp4"), Media = be2 }, null, CancellationToken.None);
            Check("G74-2 ikinci dışa aktarma Ok ve kare özetleri bayt bayt aynı", r2.Ok && be2.Sinks[0].Hashes.SequenceEqual(s1.Hashes));
            Check("bilerek-boz: kısmi aralık (1000–2000 ms) AYNI özetleri vermez", RenderService.Export(doc, effects,
                new ExportOptions { OutputPath = Path.Combine(dir, "c.mp4"), Media = be2, FromMs = 1000, ToMs = 2000 }, null, CancellationToken.None).Ok
                && !be2.Sinks[1].Hashes.SequenceEqual(s1.Hashes));

            // 3) Tek kare: önizleme/RenderFrame yolu da altyapıdan okur
            var be3 = new SyntheticMediaBackend();
            string png = Path.Combine(dir, "kare.png");
            RenderFrameResult fr = RenderService.RenderFrameToPng(doc, effects, 1500, png, null, be3);
            Check("G74-3 tek kare PNG sentetik altyapıdan okundu (ffmpeg yok)", fr.Ok && File.Exists(png) && new FileInfo(png).Length > 0 && be3.ReaderOpens == 1 && be3.WriterOpens == 0,
                string.Join("; ", fr.Errors.Select(e => e.ToString())));
            Check("G74-3 okuyucu istenen anın saniyesinden açıldı (kare " + fr.FrameIndex + ")", Math.Abs(be3.LastReaderStartSeconds - TimeMap.MsOfFrame(G74Fps, fr.FrameIndex) / 1000.0) < 1e-9, be3.LastReaderStartSeconds.ToString());

            // 4) Varsayılan yol: altyapı verilmezse ffmpeg
            Check("G74-4 MediaBackends.Default.Name == \"ffmpeg\"", MediaBackends.Default.Name == "ffmpeg" && MediaBackends.Default is FfmpegMediaBackend);
            Check("G74-4 ExportOptions.Media varsayılanı null (= Default)", new ExportOptions().Media == null);
            string real = Path.Combine(dir, "gercek.mp4");
            var ff = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(FfmpegLocator.FfmpegPath,
                "-v error -y -f lavfi -i testsrc2=size=320x180:rate=30:duration=1 -c:v libx264 -pix_fmt yuv420p \"" + real + "\"") { UseShellExecute = false, CreateNoWindow = true });
            ff.WaitForExit();
            if (File.Exists(real))
            {
                var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), effects, null, 42);
                s.Execute("setMedia", new JObject { ["path"] = real, ["fps"] = "30/1", ["durationMs"] = 1000, ["width"] = 320, ["height"] = 180 });
                string realPng = Path.Combine(dir, "gercek.png");
                RenderFrameResult rr = RenderService.RenderFrameToPng(s.Document, effects, 500, realPng);
                Check("G74-4 altyapı verilmeyen eski çağrı gerçek ffmpeg ile çalışır (PNG yazıldı)", rr.Ok && File.Exists(realPng), string.Join("; ", rr.Errors.Select(e => e.ToString())));
                using (IFrameSource src = MediaBackends.Default.OpenReader(real, 320, 180, new FrameRate(30, 1), 0, "bt709"))
                    Check("G74-4 Default.OpenReader ffmpeg bağdaştırıcısı döndürür ve kare okur", src.GetType().Name == "FfmpegFrameSource" && src.ReadFrame(new byte[src.FrameSizeBytes]) && src.FramesRead == 1);
                Check("G74-4 Default.Probe gerçek dosyayı okur (320x180, 1 sn)", MediaBackends.Default.Probe.Probe(real).Width == 320 && Math.Abs(MediaBackends.Default.Probe.Probe(real).Duration.TotalSeconds - 1) < 0.2);
            }
            else Check("G74-4 test videosu üretilemedi (ffmpeg)", false, real);

            // 5) bilerek-boz: okuyucu 10. karede false → anlaşılır hata, yarım dosya/yarım sonuç yok
            var be5 = new SyntheticMediaBackend { FailReadAt = 10 };
            string out5 = Path.Combine(dir, "bozuk.mp4");
            ExportResult r5 = RenderService.Export(doc, effects, new ExportOptions { OutputPath = out5, Media = be5 }, null, CancellationToken.None);
            SyntheticSink s5 = be5.Sinks.Count == 1 ? be5.Sinks[0] : null;
            Check("G74-5 kesik okuma: hata MEDIA_DECODE_FAILED (mevcut kod), ileti kare sayısını söylüyor", !r5.Ok && r5.Errors.Any(e => e.Code == ErrorCodes.MediaDecodeFailed && e.Message.Contains("9/" + expected)),
                string.Join("; ", r5.Errors.Select(e => e.ToString())));
            Check("G74-5 yarım çıktı yok: yazıcı Finish edilmedi, bırakıldı, dosya oluşmadı", s5 != null && !s5.Finished && s5.Disposed && !File.Exists(out5));
            Check("G74-5 ReadOutcome.Failed ve 9 kare okundu", r5.ReadOutcome != null && r5.ReadOutcome.Failed && r5.ReadOutcome.FramesRead == 9);
        }
    }
}
