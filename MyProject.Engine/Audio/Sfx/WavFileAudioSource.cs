using System;
using System.IO;

namespace MyProject.Engine.Audio.Sfx
{
    /// <summary>
    /// Saf C# WAV ses kaynağı (ffmpeg yok): 48 kHz, 16 bit PCM stereo WAV okur (SFX üreticisinin yazdığı biçim). Telefon sürümü ve ffmpeg'siz testler için.
    /// Medyanın "synth" alanı varsa ve dosya yoksa önce aynı sesi yeniden üretir. tempo ≠ 1 ise doğrusal aradeğerlemeyle hızlandırılır (perde de değişir).
    /// </summary>
    public sealed class WavFileAudioSource : IAudioSource
    {
        public bool HasAudio(MediaRef media) { return media != null && media.Kind == MediaRef.AudioKind; }

        public IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error)
        {
            error = SfxFiles.Restore(media);
            if (error != null) return null;
            try
            {
                if (!File.Exists(media.Path)) { error = "Ses kaynağı dosyası bulunamadı: " + media.Path; return null; }
                return new WavStream(ReadPcm16Stereo(media.Path), sourceStartMs, tempo);
            }
            catch (Exception ex)
            {
                error = "Ses kaynağı açılamadı (" + media.Path + "): " + ex.Message;
                return null;
            }
        }

        internal static float[] ReadPcm16Stereo(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            if (b.Length < 44 || b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') throw new InvalidDataException("RIFF/WAV değil.");
            int pos = 12;
            while (pos + 8 <= b.Length)
            {
                int size = BitConverter.ToInt32(b, pos + 4);
                bool isData = b[pos] == 'd' && b[pos + 1] == 'a' && b[pos + 2] == 't' && b[pos + 3] == 'a';
                if (isData)
                {
                    int bytes = Math.Min(size, b.Length - pos - 8) / 4 * 4;
                    var s = new float[bytes / 2];
                    for (int i = 0; i < s.Length; i++) s[i] = BitConverter.ToInt16(b, pos + 8 + i * 2) / 32768f;
                    return s;
                }
                pos += 8 + size + (size & 1);
            }
            throw new InvalidDataException("'data' parçası yok.");
        }

        private sealed class WavStream : IAudioStream
        {
            private readonly float[] _s;
            private readonly int _frames;
            private readonly double _tempo;
            private double _pos;   // kaynak çerçeve konumu

            public WavStream(float[] samples, double startMs, double tempo)
            {
                _s = samples; _frames = samples.Length / 2; _tempo = tempo <= 0 ? 1 : tempo;
                _pos = startMs * 48.0;
            }

            public int Read(float[] dst, int frameOffset, int frames)
            {
                int n = 0;
                while (n < frames)
                {
                    int i0 = (int)_pos;
                    if (i0 >= _frames) break;
                    int i1 = Math.Min(i0 + 1, _frames - 1);
                    float f = (float)(_pos - i0);
                    int o = (frameOffset + n) * 2;
                    dst[o] = _s[i0 * 2] * (1 - f) + _s[i1 * 2] * f;
                    dst[o + 1] = _s[i0 * 2 + 1] * (1 - f) + _s[i1 * 2 + 1] * f;
                    _pos += _tempo;
                    n++;
                }
                return n;
            }

            public string Problem() { return null; }
            public void Cancel() { }
            public void Dispose() { }
        }
    }
}
