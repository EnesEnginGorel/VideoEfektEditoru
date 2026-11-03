using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Video;

namespace VideoSandbox
{
    /// <summary>
    /// G39: ffmpeg okuma hatası denetimi + bilerek-boz kontrolleri. Sağlam test videosundan üç bozuk kopya üretilir:
    /// (a) %60'ta kesik (faststart: moov başta, dosya açılır ama veri yarım), (b) ortasında 64 KB sıfır, (c) okurken ffmpeg öldürülür.
    /// Bilerek-boz kuralı: bilinen KÖTÜ girdi kontrolden düşmeli, bilinen İYİ girdi geçmeli (kontrolün kendisi sınanır).
    /// </summary>
    internal static partial class Program
    {
        private const long G39ExpectedFrames = 150;   // 5 sn × 30 fps

        private static string _g39Good, _g39Cut, _g39Zero;

        private static void StepG39()
        {
            // Sağlam: input.mp4'ün faststart'lı kopyası (moov başta; kesilince yine açılabilsin, kesikliği okuma sırasında görelim)
            _g39Good = Path.Combine(_work, "g39_saglam.mp4");
            Ffmpeg("-y -i " + Q(_input) + " -c copy -movflags +faststart " + Q(_g39Good));
            byte[] bytes = File.ReadAllBytes(_g39Good);

            _g39Cut = Path.Combine(_work, "g39_a_kesik60.mp4");
            File.WriteAllBytes(_g39Cut, bytes.Take((int)(bytes.Length * 0.6)).ToArray());

            _g39Zero = Path.Combine(_work, "g39_b_sifir64k.mp4");
            byte[] zero = (byte[])bytes.Clone();
            Array.Clear(zero, zero.Length / 2, 64 * 1024);
            File.WriteAllBytes(_g39Zero, zero);

            // ---- Ölçüm tablosu: FrameReader.Finish ne diyor?
            Console.WriteLine("    ÖLÇÜM (854x480 okuma, beklenen " + G39ExpectedFrames + " kare):");
            Console.WriteLine("    durum | çıkış kodu | okunan/beklenen | stderr satırı | karar | stderr özeti");
            FrameReadOutcome good = G39Read(_g39Good, -1);
            FrameReadOutcome cut = G39Read(_g39Cut, -1);
            FrameReadOutcome zeroed = G39Read(_g39Zero, -1);
            FrameReadOutcome killed = G39Read(_g39Good, 30);
            G39Row("sağlam", good);
            G39Row("(a) %60 kesik", cut);
            G39Row("(b) 64 KB sıfır", zeroed);
            G39Row("(c) süreç öldürüldü", killed);

            Check("bilerek-boz: sağlam dosya → başarılı, uyarı yok (" + good.Describe() + ")", !good.Failed && !good.HasDecodeErrors && good.FramesRead == G39ExpectedFrames);
            Check("bilerek-boz: (a) kesik dosya → BAŞARISIZ (kare eksik), çıkış kodu " + cut.ExitCode, cut.Failed && cut.MissingFrames > 2, cut.Describe());
            Check("bilerek-boz: (b) 64 KB sıfır → başarılı ama UYARI (kareler tam, stderr'de kod çözme hatası)", !zeroed.Failed && zeroed.HasWarning, zeroed.Describe());
            Check("bilerek-boz: (c) öldürülen süreç → BAŞARISIZ, CompletedNormally=false", killed.Failed && !killed.CompletedNormally, killed.Describe());
            Check("(a) mesajı Türkçe: eksik kare + ffmpeg'in son satırları", cut.Describe().Contains("kare eksik") && cut.Describe().Contains("ffmpeg:"), cut.Describe());
            Check("ölçüm: çıkış kodu TEK BAŞINA yetmez — (a) ve (b)'de ffmpeg 0 ile çıktı", cut.ExitCode == 0 && zeroed.ExitCode == 0,
                "a=" + cut.ExitCode + " b=" + zeroed.ExitCode + " (ffmpeg sürümü değiştiyse ölçümü yenileyin)");

            var buffer = new byte[320 * 180 * 4];
            using (var reader = new FrameReader(_g39Good, 320, 180, new FrameRate(30, 1), 0, "bt709"))
            {
                reader.ReadFrame(buffer);
                Check("bilerek-boz: akış bitmeden Finish → InvalidOperationException (kilitlenmez)", Throws<InvalidOperationException>(() => reader.Finish(150)));
            }

            StepG39Import();
            StepG39Strips();
            StepG39Scenes();
            StepG39Gif();
            StepG39Audio();
        }

        private static void StepG39Audio()
        {
            Check("bilerek-boz: kesik dosyada ses okuma → FinishProblem sorun bildiriyor", G39AudioProblem(_g39Cut) != null);
            string ok = G39AudioProblem(_g39Good);
            Check("bilerek-boz: sağlam dosyada ses okuma → sorun yok", ok == null, ok);
        }

        private static string G39AudioProblem(string path)
        {
            var buffer = new byte[64 * 1024];
            using (var reader = new AudioReader(path, 0))
            {
                while (reader.Read(buffer, 0, buffer.Length) > 0) { }
                string p = reader.FinishProblem(5000);
                Console.WriteLine("    AudioReader " + Path.GetFileName(path) + ": " + (p ?? "sorun yok"));
                return p;
            }
        }

        /// <summary>Dosyayı sonuna kadar okur; killAfter ≥ 0 ise o kadar kareden sonra ffmpeg'i dışarıdan öldürür (c).</summary>
        private static FrameReadOutcome G39Read(string path, int killAfter)
        {
            var buffer = new byte[854 * 480 * 4];
            using (var reader = new FrameReader(path, 854, 480, new FrameRate(30, 1), 0, "bt709"))
            {
                while (reader.ReadFrame(buffer))
                {
                    if (killAfter >= 0 && reader.FramesRead == killAfter)
                    {
                        using (Process p = Process.GetProcessById(reader.ProcessId))
                        {
                            p.Kill();
                            p.WaitForExit(5000);
                        }
                    }
                }
                return reader.Finish(G39ExpectedFrames);
            }
        }

        private static void G39Row(string name, FrameReadOutcome o)
        {
            int lines = o.Stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
            string verdict = o.Failed ? "BAŞARISIZ" : o.HasWarning ? "UYARI" : "tamam";
            string tail = o.StderrTail.Length > 160 ? o.StderrTail.Substring(0, 160) + "…" : o.StderrTail;
            Console.WriteLine("    " + name + " | " + o.ExitCode + " | " + o.FramesRead + "/" + o.ExpectedFrames + " | " + lines + " | " + verdict + " | " + tail);
        }

        private static void StepG39Import()
        {
            string cache = Path.Combine(_work, "cache_g39");
            MediaImporter.CacheDirectory = cache;

            // (a) kesik kaynak: anlaşılır hata, önbellekte bu kaynağa ait HİÇBİR dosya (mp4, .part, sidecar) kalmaz
            string message = null;
            try { MediaImporter.Import(_g39Cut); }
            catch (InvalidDataException ex) { message = ex.Message; }
            catch (Exception ex) { message = "beklenmeyen tür " + ex.GetType().Name + ": " + ex.Message; }
            string key = MediaImporter.CacheKey(_g39Cut);
            string[] left = Directory.Exists(cache) ? Directory.GetFiles(cache, key + "*") : new string[0];
            Console.WriteLine("    Import (a) hata: " + message);
            Check("bilerek-boz: kesik kaynak Import → InvalidDataException, mesajda kare sayısı + ipucu",
                message != null && message.Contains("kare sayısı") && message.Contains(MediaImporter.SourceHint), message);
            Check("bilerek-boz: kesik kaynaktan önbellekte yarım çalışma kopyası/sidecar KALMADI", left.Length == 0, string.Join(", ", left));

            // (b) içi bozuk kaynak: kopya tam süreli olur → başarılı ama uyarı
            ImportResult z = MediaImporter.Import(_g39Zero);
            Check("bilerek-boz: içi bozuk kaynak Import → başarılı + Warnings dolu", z.Warnings.Count > 0 && File.Exists(z.WorkingCopyPath), string.Join(" / ", z.Warnings));

            // Sağlam kaynak: uyarısız
            ImportResult g = MediaImporter.Import(_g39Good);
            Check("bilerek-boz: sağlam kaynak Import → başarılı, uyarı yok", !g.FromCache && g.Warnings.Count == 0, string.Join(" / ", g.Warnings));

            // Önbellekteki kopya sonradan kesilirse "hazır" sanılmamalı (sidecar workingSizeBytes)
            long full = new FileInfo(g.WorkingCopyPath).Length;
            byte[] copy = File.ReadAllBytes(g.WorkingCopyPath);
            File.WriteAllBytes(g.WorkingCopyPath, copy.Take(copy.Length / 2).ToArray());
            ImportResult again = MediaImporter.Import(_g39Good);
            Check("bilerek-boz: önbellekte kesilmiş kopya → önbellekten DÖNMEDİ, yeniden üretildi (tam boy)",
                !again.FromCache && new FileInfo(again.WorkingCopyPath).Length == full, "FromCache=" + again.FromCache);
            Check("sağlam önbellek → FromCache", MediaImporter.Import(_g39Good).FromCache);
        }

        private static void StepG39Strips()
        {
            MediaStrips.CacheDirectory = Path.Combine(_work, "strips_g39");

            string message = null;
            try { MediaStrips.ExtractThumbnails(_g39Cut, 48, 500, CancellationToken.None); }
            catch (InvalidDataException ex) { message = ex.Message; }
            Check("bilerek-boz: kesik dosyada küçük resim şeridi → InvalidDataException", message != null && message.Contains("kare eksik"), message);
            Check("bilerek-boz: kısa şerit önbelleğe YAZILMADI", !File.Exists(MediaStrips.StripCachePath(_g39Cut, 48, 500)));
            ThumbnailStrip ok = MediaStrips.ExtractThumbnails(_g39Good, 48, 500, CancellationToken.None);
            Check("bilerek-boz: sağlam dosyada şerit 10 kare (±1)", Math.Abs(ok.Frames.Count - 10) <= 1, ok.Frames.Count.ToString());

            message = null;
            try { MediaStrips.ExtractWaveform(_g39Cut, 100, CancellationToken.None); }
            catch (InvalidDataException ex) { message = ex.Message; }
            Check("bilerek-boz: kesik dosyada dalga formu → InvalidDataException", message != null && message.Contains("Dalga formu eksik"), message);
            Check("bilerek-boz: eksik dalga formu önbelleğe YAZILMADI", !File.Exists(MediaStrips.WaveformCachePath(_g39Cut, 100)));
            Waveform w = MediaStrips.ExtractWaveform(_g39Good, 100, CancellationToken.None);
            Check("bilerek-boz: sağlam dosyada dalga formu ~500 kova", Math.Abs(w.Peaks.Length - 500) <= 5, w.Peaks.Length.ToString());
        }

        private static void StepG39Scenes()
        {
            SceneDetectResult good = SceneDetector.Detect(_g39Good);
            Check("bilerek-boz: sağlam videoda sahne taraması uyarısız", good.Warnings.Count == 0 && good.DecodeErrorCount == 0, string.Join(" / ", good.Warnings));
            SceneDetectResult bad = SceneDetector.Detect(_g39Zero);
            Check("bilerek-boz: içi bozuk videoda sahne taraması UYARI veriyor (" + bad.DecodeErrorCount + " hata satırı)", bad.Warnings.Count == 1 && bad.DecodeErrorCount > 0);
            SceneDetectResult cut = SceneDetector.Detect(_g39Cut);
            Check("bilerek-boz: kesik videoda sahne taraması UYARI veriyor", cut.Warnings.Count == 1, "hata satırı " + cut.DecodeErrorCount);
        }

        private static void StepG39Gif()
        {
            string gif = Path.Combine(_work, "g39_kesik.gif");
            string message = null;
            try { GifEncoder.Encode(_g39Cut, gif, 10, 160); }
            catch (InvalidDataException ex) { message = ex.Message; }
            Check("bilerek-boz: kesik girdiden GIF → InvalidDataException", message != null && message.Contains("GIF eksik"), message);
            Check("bilerek-boz: kesik girdide GIF ve .part YOK", !File.Exists(gif) && !File.Exists(gif + ".part"));
            string okGif = Path.Combine(_work, "g39_saglam.gif");
            GifEncoder.Encode(_g39Good, okGif, 10, 160);
            Check("bilerek-boz: sağlam girdiden GIF oluştu", File.Exists(okGif));
        }
    }
}
