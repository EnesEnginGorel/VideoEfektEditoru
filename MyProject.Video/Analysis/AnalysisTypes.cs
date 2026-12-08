using System.Collections.Generic;

namespace MyProject.Video.Analysis
{
    /// <summary>Ani ses artışı (onset): davul vuruşu, nota başlangıcı. strength 0–1 (dosyadaki en güçlü onset = 1).</summary>
    public sealed class OnsetInfo
    {
        public long AtMs { get; set; }
        public double Strength { get; set; }
    }

    /// <summary>
    /// Tempo ızgarasındaki bir vuruş (müzikte ayağınızı vurduğunuz an). Strength = 0,45·onset + 0,25·spektral kontrast + 0,20·RMS + 0,10·bas
    /// (her biri 0–1'e normalize). Downbeat = ölçünün (4/4) birinci vuruşu. Accent = en güçlü %10 vuruş ("drop" adayı).
    /// </summary>
    public sealed class BeatInfo
    {
        public long AtMs { get; set; }
        public double Strength { get; set; }
        public bool Downbeat { get; set; }
        public bool Accent { get; set; }
    }

    /// <summary>Sessiz aralık [StartMs, EndMs).</summary>
    public sealed class SilenceSpan
    {
        public long StartMs { get; set; }
        public long EndMs { get; set; }
    }

    /// <summary>Ses yüksekliği ölçüm noktası: atMs anında biten 400 ms'lik pencerenin LUFS değeri.</summary>
    public sealed class LoudnessPoint
    {
        public long AtMs { get; set; }
        public double Lufs { get; set; }
    }

    /// <summary>EBU R128 ses yüksekliği: entegre LUFS (tüm parça), LRA (dinamik aralık, LU), gerçek tepe (dBTP) ve 1 sn adımlı seri.</summary>
    public sealed class LoudnessResult
    {
        public double IntegratedLufs { get; set; }
        public double Lra { get; set; }
        public double TruePeakDbtp { get; set; }
        public List<LoudnessPoint> ShortTerm { get; } = new List<LoudnessPoint>();
    }

    /// <summary>
    /// G60: ses düzeyi zarfı — her 10 ms için dört bantta 0–255 tamsayı değer (değer/255 = 0–1 düzey). 0–1'e normalize edilmiştir: her bandın KENDİ parçasının
    /// %95'lik dilimi 255'tir (en gürültülü %5 tavana yapışır; böylece tek bir ani tepe bütün zarfı bastırmaz).
    /// Bantlar: full (tüm ses, RMS), bass (≤ 150 Hz), mid (150 Hz – 2 kHz), high (2 kHz üstü).
    /// </summary>
    public sealed class LevelEnvelope
    {
        public const int DefaultStepMs = 10;
        public static readonly string[] Bands = { "full", "bass", "mid", "high" };

        public int StepMs { get; set; } = DefaultStepMs;
        public byte[] Full { get; set; } = new byte[0];
        public byte[] Bass { get; set; } = new byte[0];
        public byte[] Mid { get; set; } = new byte[0];
        public byte[] High { get; set; } = new byte[0];

        public int Count { get { return Full.Length; } }

        /// <summary>Bant adından seri ("full" | "bass" | "mid" | "high"); bilinmeyen ad null.</summary>
        public byte[] Band(string name)
        {
            switch (name)
            {
                case "full": return Full;
                case "bass": return Bass;
                case "mid": return Mid;
                case "high": return High;
            }
            return null;
        }
    }

    /// <summary>G77: müziğin bir bölümü [StartMs, EndMs). Kind: intro, build, drop, break, outro, verse. Energy = bölümün ortalama ses düzeyi (0–1; parçanın %95'lik düzeyi = 1).</summary>
    public sealed class MusicSection
    {
        public long StartMs { get; set; }
        public long EndMs { get; set; }
        public string Kind { get; set; }
        public double Energy { get; set; }
    }

    /// <summary>G77: drop anı (uzun yükselişten ya da sessizlikten sonra enerji ve basın ani sıçradığı ölçü başı). Strength 0–1.</summary>
    public sealed class MusicDrop
    {
        public long AtMs { get; set; }
        public double Strength { get; set; }
    }

    /// <summary>G77: müzik yapısı (bölümler + drop'lar). Bölümler boşluksuz ve sıralıdır: ilki 0'da başlar, sonuncusu parça süresinde biter. Çok kısa sesde boş.</summary>
    public sealed class MusicStructure
    {
        public static readonly string[] Kinds = { "intro", "build", "drop", "break", "outro", "verse" };
        public List<MusicSection> Sections { get; } = new List<MusicSection>();
        public List<MusicDrop> Drops { get; } = new List<MusicDrop>();
    }

    /// <summary>Ses analizi sonucu (onset + tempo + vuruşlar). Ses izi yoksa HasAudio=false (hata değil).</summary>
    public sealed class AudioAnalysisResult
    {
        public bool HasAudio { get; set; }
        public long DurationMs { get; set; }
        public double Bpm { get; set; }
        public double Confidence { get; set; }
        public List<BeatInfo> Beats { get; } = new List<BeatInfo>();
        public List<OnsetInfo> Onsets { get; } = new List<OnsetInfo>();
        /// <summary>G60: 10 ms adımlı bant zarfları (ses varsa dolu).</summary>
        public LevelEnvelope Levels { get; set; }
        /// <summary>G77: bölümler ve drop'lar (ses varsa dolu; çok kısa sesde boş).</summary>
        public MusicStructure Structure { get; set; }
        public List<string> Warnings { get; } = new List<string>();
    }
}
