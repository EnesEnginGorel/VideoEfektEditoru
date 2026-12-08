using System;
using System.Collections.Generic;
using System.IO;
using MyProject.Video;

namespace MyProject.Engine.Audio
{
    /// <summary>
    /// Karıştırıcının okuduğu bir ses akışı: 48 kHz, stereo, araya geçmeli (L R L R …) kayan noktalı örnekler (−1..+1).
    /// Akış istenen yerden başlar ve PROJE zamanında akar (hız çarpanı zaten uygulanmıştır: tempo 2 ise akış kaynağı iki kat hızlı tüketir).
    /// </summary>
    public interface IAudioStream : IDisposable
    {
        /// <summary>
        /// En çok <paramref name="frames"/> örnek çerçevesini (her çerçeve = L + R) dst[frameOffset*2 ...]'e yazar; kaç çerçeve yazdığını döndürür.
        /// Akış bitmedikçe istenenin tamamını doldurur; 0 dönerse akış bitti.
        /// </summary>
        int Read(float[] dst, int frameOffset, int frames);

        /// <summary>Akış bittikten sonra sorulur: kesik/bozuk kaynak gibi bir sorun varsa Türkçe açıklama, yoksa null.</summary>
        string Problem();

        /// <summary>Başka iş parçacığından: bekleyen Read'i çözer (kaynak süreci öldürülür). Sonrasında akış kullanılmaz, yalnız Dispose edilir.</summary>
        void Cancel();
    }

    /// <summary>
    /// Medyadan ses okuma kaynağı. Gerçek uygulama ffmpeg'dir (<see cref="FfmpegAudioSource"/>); testte sentetik sinüs verilir.
    /// Karıştırıcı UI ve ffmpeg süreci bilmez: yalnız bu arayüzü bilir.
    /// </summary>
    public interface IAudioSource
    {
        /// <summary>
        /// Bu medyanın sesi var mı. Belgede <c>hasAudio</c> yazıyorsa karıştırıcı bunu sormaz; bilinmiyorsa (null) bir kez sorulur,
        /// sonuç kaynağın içinde önbelleklenir (belgeye YAZILMAZ).
        /// </summary>
        bool HasAudio(MediaRef media);

        /// <summary>
        /// Medyanın sourceStartMs anından (KAYNAK zamanı) başlayan akışı açar; tempo ≠ 1 ise perde korunarak hızlandırılmış/yavaşlatılmış.
        /// Açılamazsa null + error.
        /// </summary>
        IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error);
    }

    /// <summary>ffmpeg (AudioReader) üstünde gerçek ses kaynağı.</summary>
    public sealed class FfmpegAudioSource : IAudioSource
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, bool> _hasAudio = new Dictionary<string, bool>(StringComparer.Ordinal);

        public bool HasAudio(MediaRef media)
        {
            if (media == null) return false;
            if (media.Kind == MediaRef.AudioKind) return true;
            if (media.Kind != MediaRef.VideoKind) return false;
            if (media.HasAudio.HasValue) return media.HasAudio.Value;
            lock (_lock)
            {
                bool known;
                string key = media.Path ?? media.Id ?? "";
                if (_hasAudio.TryGetValue(key, out known)) return known;
                bool has = AudioReader.HasAudioStream(media.Path);
                _hasAudio[key] = has;
                return has;
            }
        }

        public IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error)
        {
            // G76: kodla üretilmiş ses (synth alanı) ve dosyası yoksa aynı sesi yeniden üret, sonra aç
            error = MyProject.Engine.Audio.Sfx.SfxFiles.Restore(media);
            if (error != null) return null;
            try
            {
                return new FfmpegAudioStream(new AudioReader(media.Path, Math.Max(0.0, sourceStartMs) / 1000.0, tempo));
            }
            catch (FileNotFoundException)
            {
                error = "Ses kaynağı dosyası bulunamadı: " + media.Path;
                return null;
            }
            catch (Exception ex)
            {
                error = "Ses kaynağı açılamadı (" + media.Path + "): " + ex.Message;
                return null;
            }
        }
    }

    internal sealed class FfmpegAudioStream : IAudioStream
    {
        private const int ChunkFrames = 4800;   // 100 ms'lik bayt tamponu (bir kez ayrılır)

        private readonly AudioReader _reader;
        private readonly byte[] _bytes = new byte[ChunkFrames * AudioReader.BytesPerFrame];
        private int _have;                       // _bytes içinde işlenmemiş bayt sayısı
        private int _haveStart;                  // işlenmemiş baytların başlangıç konumu
        private bool _eof;

        public FfmpegAudioStream(AudioReader reader)
        {
            _reader = reader;
        }

        public int Read(float[] dst, int frameOffset, int frames)
        {
            int done = 0;
            while (done < frames)
            {
                if (_have < AudioReader.BytesPerFrame)
                {
                    if (_eof) break;
                    // Yarım kalan baytları başa taşı, gerisini ffmpeg'den doldur
                    if (_have > 0) Buffer.BlockCopy(_bytes, _haveStart, _bytes, 0, _have);
                    _haveStart = 0;
                    int n = _reader.Read(_bytes, _have, _bytes.Length - _have);
                    if (n <= 0) { _eof = true; break; }
                    _have += n;
                    continue;
                }
                int whole = Math.Min(_have / AudioReader.BytesPerFrame, frames - done);
                int p = _haveStart;
                int o = (frameOffset + done) * 2;
                for (int i = 0; i < whole * 2; i++)
                {
                    // 16 bit işaretli, küçük sonlu: −32768..32767 → −1..+1 (32768'e bölünür)
                    dst[o + i] = (short)(_bytes[p] | (_bytes[p + 1] << 8)) / 32768f;
                    p += 2;
                }
                int used = whole * AudioReader.BytesPerFrame;
                _haveStart += used;
                _have -= used;
                done += whole;
            }
            return done;
        }

        public string Problem()
        {
            return _reader.FinishProblem();
        }

        public void Cancel()
        {
            _reader.Cancel();
        }

        public void Dispose()
        {
            _reader.Dispose();
        }
    }
}
