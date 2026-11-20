using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace MyProject.Engine.Audio
{
    /// <summary>Karıştırılmış sesin dosyaya yazılmış hâli.</summary>
    public sealed class AudioMixdownResult
    {
        /// <summary>Yazılan WAV dosyası (48 kHz, s16, stereo); başarısızsa null.</summary>
        public string Path { get; internal set; }
        public long FramesWritten { get; internal set; }
        public List<EngineError> Warnings { get; } = new List<EngineError>();
        /// <summary>Yazılamadıysa nedeni (Türkçe); başarılıysa null.</summary>
        public string Error { get; internal set; }
    }

    /// <summary>
    /// Dışa aktarma için karışmış sesi bir WAV dosyasına yazar. Önce "&lt;yol&gt;.part" yazılır, boyut doğrulanır, sonra adı değiştirilir
    /// (yarım dosya hiçbir zaman gerçek adıyla kalmaz; CLAUDE.md "önce .part'a yaz" kuralı). Sonra FrameWriter bu WAV'ı ses kaynağı olarak alır.
    /// </summary>
    public static class AudioMixdown
    {
        /// <summary>Bir seferde karıştırılan çerçeve sayısı (100 ms).</summary>
        public const int BlockFrames = 4800;

        public static AudioMixdownResult WriteWav(ProjectDocument doc, IAudioSource source, string wavPath, long totalFrames, CancellationToken ct, IProgress<double> progress)
        {
            return WriteWav(doc, source, wavPath, 0, totalFrames, ct, progress);
        }

        /// <summary>
        /// startSample: karıştırmaya proje zamanının bu örneğinden (48 kHz) başlanır — kısmi render: WAV'ın 0. örneği = proje FromMs anı.
        /// totalFrames yine YAZILAN örnek sayısıdır.
        /// </summary>
        public static AudioMixdownResult WriteWav(ProjectDocument doc, IAudioSource source, string wavPath, long startSample, long totalFrames, CancellationToken ct, IProgress<double> progress)
        {
            var result = new AudioMixdownResult();
            string part = wavPath + ".part";
            try
            {
                string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(wavPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                using (var mixer = new AudioMixer(source))
                using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    WriteHeader(fs, totalFrames);

                    // İki tampon döngüden ÖNCE bir kez ayrılır; blok başına new yok
                    var block = new float[BlockFrames * 2];
                    var bytes = new byte[BlockFrames * 4];
                    long done = 0;
                    while (done < totalFrames)
                    {
                        ct.ThrowIfCancellationRequested();
                        int n = (int)Math.Min(BlockFrames, totalFrames - done);
                        mixer.RenderSamples(doc, startSample + done, n, block);
                        ToS16(block, n * 2, bytes);
                        fs.Write(bytes, 0, n * 4);
                        done += n;
                        if (progress != null) progress.Report(Math.Min(1.0, (double)done / totalFrames));
                    }
                    fs.Flush();
                    result.FramesWritten = done;
                    result.Warnings.AddRange(mixer.GetWarnings());
                }

                long expectedBytes = 44 + totalFrames * 4;
                long actual = new FileInfo(part).Length;
                if (actual != expectedBytes)
                {
                    result.Error = "Karışmış ses dosyasının boyutu yanlış: " + actual + " bayt yazıldı, " + expectedBytes + " bekleniyordu.";
                    TryDelete(part);
                    return result;
                }
                if (File.Exists(wavPath)) File.Delete(wavPath);
                File.Move(part, wavPath);
                result.Path = wavPath;
            }
            catch (OperationCanceledException)
            {
                TryDelete(part);
                throw;
            }
            catch (Exception ex)
            {
                TryDelete(part);
                result.Error = "Ses karıştırılamadı: " + ex.Message;
            }
            return result;
        }

        /// <summary>
        /// float (−1..+1) → s16. 32768 ile çarpılır (s16 kaynak gidiş-dönüşte aynen çıkar), en yakın tam sayıya yuvarlanır, ±32767'ye kırpılır
        /// (sınırlayıcıdan sonra zaten 0,999'u aşmaz; kırpma yalnız son güvenlik).
        /// </summary>
        internal static void ToS16(float[] samples, int count, byte[] bytes)
        {
            for (int i = 0; i < count; i++)
            {
                double v = Math.Round(samples[i] * 32768.0);
                if (v > 32767.0) v = 32767.0;
                else if (v < -32768.0) v = -32768.0;
                short s = (short)v;
                bytes[i * 2] = (byte)(s & 0xFF);
                bytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
            }
        }

        private static void WriteHeader(Stream fs, long frames)
        {
            long dataBytes = frames * 4;
            if (dataBytes > uint.MaxValue - 36) throw new InvalidOperationException("Ses WAV sınırını (4 GB) aşıyor: " + frames + " çerçeve.");
            var w = new BinaryWriter(fs, new System.Text.UTF8Encoding(false), true);
            w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
            w.Write((uint)(36 + dataBytes));
            w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            w.Write((uint)16);                       // fmt parça boyu
            w.Write((ushort)1);                      // PCM
            w.Write((ushort)2);                      // stereo
            w.Write((uint)AudioMixer.SampleRate);
            w.Write((uint)(AudioMixer.SampleRate * 4));   // bayt/sn
            w.Write((ushort)4);                      // blok hizası
            w.Write((ushort)16);                     // bit
            w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
            w.Write((uint)dataBytes);
            w.Flush();
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
