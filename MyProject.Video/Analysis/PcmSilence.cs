using System;
using System.Collections.Generic;

namespace MyProject.Video.Analysis
{
    /// <summary>
    /// G75: sessizlik bulma, ffmpeg'siz — doğrudan PCM örnekleri üzerinde (telefonda ffmpeg süreci olmayacağı için saf C#).
    /// ffmpeg <c>silencedetect</c>'in anlamıyla aynı: "bütün kanallarda |örnek| eşiğin altında" olan KESİNTİSİZ bir dizi en az minMs sürerse sessizlik.
    ///
    /// Eşik dBFS cinsindendir: genlik = 10^(dB/20). Kulağa anlamı (tam ölçek = 0 dB = sesin alabileceği en büyük genlik):
    ///   −35 dB → genliğin %1,8'i: konuşma arası nefes/oda sesi sessizlik sayılır, kısık konuşma sayılmaz.
    ///   −50 dB → %0,3: neredeyse sadece "gerçekten sıfıra yakın" boşluklar (çok sessiz bir odanın fon gürültüsü bile bunu aşabilir).
    ///   −20 dB → %10: epey yüksek; sessiz müzik bölümleri de sessizlik sayılır.
    /// Her dB 6'da bir genlik yarıya iner: −35 dB'den −41 dB'ye inmek eşiği yarıya düşürür.
    /// </summary>
    public sealed class PcmSilenceDetector
    {
        private readonly int _channels;
        private readonly int _sampleRate;
        private readonly float _noise;          // genlik eşiği (0–1)
        private readonly long _minFrames;       // sessizlik sayılması için gereken en az kare (çerçeve) sayısı
        private readonly List<SilenceSpan> _spans = new List<SilenceSpan>();

        private long _frame;        // şimdiye dek görülen kare sayısı
        private long _runStart;     // sessiz koşunun ilk karesi
        private long _runLength;    // o koşunun uzunluğu (kare)
        private bool _open;         // koşu minMs'e ulaştı: aralık açık
        private long _openStart;

        public PcmSilenceDetector(int sampleRate, int channels, double thresholdDb, long minMs)
        {
            if (sampleRate < 8000 || sampleRate > 384000) throw new ArgumentOutOfRangeException("sampleRate", "Örnek hızı 8000–384000 Hz olmalı (verilen: " + sampleRate + ").");
            if (channels < 1 || channels > 16) throw new ArgumentOutOfRangeException("channels", "Kanal sayısı 1–16 olmalı (verilen: " + channels + ").");
            _sampleRate = sampleRate;
            _channels = channels;
            _noise = (float)Math.Pow(10.0, thresholdDb / 20.0);     // dB → genlik
            _minFrames = Math.Max(1, (long)Math.Round(minMs / 1000.0 * sampleRate));
        }

        /// <summary>Şimdiye dek verilen kare sayısı (bir kare = her kanaldan bir örnek).</summary>
        public long TotalFrames { get { return _frame; } }

        /// <summary>interleaved: kanal örnekleri iç içe (L,R,L,R…), −1..1. frames kare okunur.</summary>
        public void Push(float[] interleaved, int frames)
        {
            int ch = _channels;
            int idx = 0;
            for (int f = 0; f < frames; f++, idx += ch)
            {
                bool quiet = true;
                for (int c = 0; c < ch; c++)
                {
                    float v = interleaved[idx + c];
                    if (v >= _noise || v <= -_noise) { quiet = false; break; }   // ffmpeg: fabs(örnek) < eşik ise "boş" örnek
                }
                if (quiet)
                {
                    if (_runLength == 0) _runStart = _frame;
                    _runLength++;
                    if (!_open && _runLength >= _minFrames) { _open = true; _openStart = _runStart; }
                }
                else
                {
                    if (_open) AddSpan(_openStart, _frame);   // sessizlik, ilk gürültülü örnekte biter
                    _open = false;
                    _runLength = 0;
                }
                _frame++;
            }
        }

        /// <summary>
        /// Taramayı bitirir. Sessizlikle biten dosyada açık aralık durationHintMs'e (yoksa son örneğe) kadar kapanır.
        /// </summary>
        public List<SilenceSpan> Finish(long? durationHintMs)
        {
            if (_open)
            {
                long end = durationHintMs.HasValue ? durationHintMs.Value : FrameToMs(_frame);
                long start = FrameToMs(_openStart);
                if (end > start) _spans.Add(new SilenceSpan { StartMs = Math.Max(0, start), EndMs = end });
                _open = false;
            }
            return new List<SilenceSpan>(_spans);
        }

        private void AddSpan(long startFrame, long endFrame)
        {
            long s = FrameToMs(startFrame), e = FrameToMs(endFrame);
            if (e > s) _spans.Add(new SilenceSpan { StartMs = Math.Max(0, s), EndMs = e });
        }

        private long FrameToMs(long frame)
        {
            return (long)Math.Round(frame * 1000.0 / _sampleRate);
        }
    }

    /// <summary>Tek çağrılık kolaylık: bellekteki örnek dizisinde sessizlik bul (ölçüm ve testler için).</summary>
    public static class PcmSilence
    {
        /// <summary>samples: kanallar iç içe (mono ise channels=1), −1..1.</summary>
        public static List<SilenceSpan> Detect(float[] samples, int sampleRate, double thresholdDb, long minMs, long? durationHintMs, int channels = 1)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            var d = new PcmSilenceDetector(sampleRate, channels, thresholdDb, minMs);
            d.Push(samples, samples.Length / channels);
            return d.Finish(durationHintMs);
        }
    }
}
