using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SharedTools
{
    /// <summary>Üretilen parçadaki GERÇEK bir vuruş (doğru cevap): anı (ms), ölçü başı mı, vurgulu mu (zil / drop anı).</summary>
    public sealed class SynthBeat
    {
        public long AtMs { get; set; }
        public bool Downbeat { get; set; }
        public bool Accent { get; set; }
    }

    /// <summary>Parçanın bir bölümü [StartMs, EndMs). Bpm = 0 → bu bölümde vuruş beklenmez (sessiz giriş, riser).</summary>
    public sealed class SynthSection
    {
        public string Name { get; set; }
        public long StartMs { get; set; }
        public long EndMs { get; set; }
        public double Bpm { get; set; }
    }

    /// <summary>G77: parçanın DOĞRU yapı bölümü [StartMs, EndMs): Kind = intro | build | drop | break | outro | verse (MusicSection.Kind ile aynı adlar).</summary>
    public sealed class SynthPart
    {
        public string Kind { get; set; }
        public long StartMs { get; set; }
        public long EndMs { get; set; }
    }

    /// <summary>Üretilen parça: örnekler (48 kHz mono, -1..1) + doğru vuruş listesi + bölümler + beklenen tempo.</summary>
    public sealed class SynthTrack
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public uint Seed { get; set; }
        public float[] Samples { get; set; }
        /// <summary>Beklenen tempo (tempo değişen parçada ilk bölümünki; bütün tempolar Sections'ta).</summary>
        public double Bpm { get; set; }
        public List<SynthBeat> Beats { get; } = new List<SynthBeat>();
        public List<SynthSection> Sections { get; } = new List<SynthSection>();
        /// <summary>G77: doğru yapı bölümleri (boşluksuz, 0'dan süreye). Düz parçada tek "verse".</summary>
        public List<SynthPart> Parts { get; } = new List<SynthPart>();
        /// <summary>G77: doğru drop anları (ms).</summary>
        public List<long> DropsMs { get; } = new List<long>();
    }

    /// <summary>
    /// Kodla, tohumdan "müziğe benzeyen" test parçaları üretir (ürün kodu değil; sandbox yardımcısı). Her vuruşun anı bilindiği için vuruş bulma
    /// bu doğru cevaba göre puanlanabilir. Belirlenimli: aynı senaryo + tohum → bayt bayt aynı örnekler (System.Random yok; kendi xorshift'imiz).
    /// </summary>
    public static class SynthMusic
    {
        public const int SampleRate = 48000;
        public const uint DefaultSeed = 7301;

        public static readonly string[] ScenarioNames =
        {
            "net_124", "drop_150", "tempo_degisimi", "swing_96", "bas_baskin_140", "hiphop_vokal_90", "piyano_davulsuz_72", "gurultulu_120"
        };

        /// <summary>G77: yapı sınaması için senaryolar: 8 vuruş senaryosu + bölümleri belirgin iki yeni parça. ScenarioNames (G73) DEĞİŞMEZ.</summary>
        public static readonly string[] StructureScenarioNames =
        {
            "net_124", "drop_150", "tempo_degisimi", "swing_96", "bas_baskin_140", "hiphop_vokal_90", "piyano_davulsuz_72", "gurultulu_120", "yapi_128", "yapi_120"
        };

        // Akor dizisi (La minör: Am – F – C – G) ve her akorun bas notası. Değerler Hz.
        private static readonly double[][] Chords =
        {
            new[] { 220.00, 261.63, 329.63 }, new[] { 174.61, 220.00, 261.63 }, new[] { 261.63, 329.63, 392.00 }, new[] { 196.00, 246.94, 293.66 }
        };
        private static readonly double[] Roots = { 55.00, 43.65, 65.41, 49.00 };

        public static SynthTrack Create(string name, uint seed = DefaultSeed)
        {
            switch (name)
            {
                case "net_124": return Net124(seed);
                case "drop_150": return Drop150(seed);
                case "tempo_degisimi": return TempoChange(seed);
                case "swing_96": return Swing96(seed);
                case "bas_baskin_140": return BassHeavy140(seed);
                case "hiphop_vokal_90": return HipHopVocal90(seed);
                case "piyano_davulsuz_72": return PianoOnly72(seed);
                case "gurultulu_120": return Noisy120(seed);
                case "yapi_128": return Structure128(seed);
                case "yapi_120": return Structure120(seed);
            }
            throw new ArgumentException("Bilinmeyen senaryo: '" + name + "'. Geçerli adlar: " + string.Join(", ", StructureScenarioNames) + ".", "name");
        }

        // ------------------------------------------------------------------ Senaryolar

        /// <summary>1) 4/4 house: her vuruşta davul, 2-4'te trampet, sekizlik hi-hat, vuruş arası bas, pad.</summary>
        private static SynthTrack Net124(uint seed)
        {
            var t = NewTrack("net_124", "4/4 house, 124 BPM: kick her vuruş, snare 2-4, hi-hat sekizlik, bas, pad", seed, 124, 40);
            var m = new Mixer(t.Samples, seed);
            House(t, m, 124, 350, 39500, 0);
            AddSection(t, "house", 0, 40000, 124);
            AddPart(t, "verse", 0, 40000);
            return Finish(t);
        }

        /// <summary>2) phonk/EDM: 8 sn neredeyse sessiz giriş (kısık pad), 4 sn yükselen gürültü, sonra sert drop. Vuruş YALNIZ drop'ta.</summary>
        private static SynthTrack Drop150(uint seed)
        {
            var t = NewTrack("drop_150", "150 BPM: 0-8 sn kısık pad (~-40 dBFS), 8-12 sn riser, 12 sn'de drop (tam davul)", seed, 150, 40);
            var m = new Mixer(t.Samples, seed);
            m.Pad(0, 12000, Chords[0], 0.004);
            m.Riser(8000, 11980, 0.22);
            const double period = 400;
            int k = 0;
            for (double at = 12000; at < 39500; at += period, k++)
            {
                m.Kick(at, 0.70);
                if (k % 4 == 1 || k % 4 == 3) m.Snare(at, 0.32);
                m.HiHat(at, 0.10);
                m.HiHat(at + period / 2, 0.13);
                double root = Roots[(k / 4) % 4];
                if (k % 4 == 0) m.Bass808(at, period * 2.4, root, 0.30);
                if (k % 4 == 2) m.Bass808(at + period / 2, period * 1.4, root * 1.5, 0.24);
                if (k % 16 == 0) m.Crash(at, 0.16);
                AddBeat(t, at, k % 4 == 0, k % 16 == 0);
            }
            AddSection(t, "sessiz giriş", 0, 8000, 0);
            AddSection(t, "riser", 8000, 12000, 0);
            AddSection(t, "drop", 12000, 40000, 150);
            AddPart(t, "intro", 0, 8000); AddPart(t, "build", 8000, 12000); AddPart(t, "drop", 12000, 40000); t.DropsMs.Add(12000);
            return Finish(t);
        }

        /// <summary>3) İlk yarı 100 BPM, ikinci yarı 128 BPM; geçiş ani (tek ızgaranın sınırını gösterir).</summary>
        private static SynthTrack TempoChange(uint seed)
        {
            var t = NewTrack("tempo_degisimi", "ilk yarı 100 BPM, 24,3 sn'den sonra 128 BPM (ani geçiş)", seed, 100, 48);
            var m = new Mixer(t.Samples, seed);
            int k = House(t, m, 100, 300, 24000, 0);   // 300 … 23 700 ms: 40 vuruş (10 ölçü)
            House(t, m, 128, 24300, 47500, k);
            AddSection(t, "100 BPM", 0, 24300, 100);
            AddSection(t, "128 BPM", 24300, 48000, 128);
            AddPart(t, "verse", 0, 48000);   // tempo değişir ama yapı değişmez
            return Finish(t);
        }

        /// <summary>4) Davul düz, hi-hat "swing": ikinci sekizlik ortada değil üçlemenin 3. parçasında (vuruşun 2/3'ü).</summary>
        private static SynthTrack Swing96(uint seed)
        {
            var t = NewTrack("swing_96", "96 BPM: kick 1-3, snare 2-4, hi-hat swing (üçleme hissi)", seed, 96, 40);
            var m = new Mixer(t.Samples, seed);
            double period = 60000.0 / 96;
            int k = 0;
            for (double at = 400; at < 39500; at += period, k++)
            {
                if (k % 2 == 0) m.Kick(at, 0.60); else m.Snare(at, 0.34);
                m.HiHat(at, 0.13);
                m.HiHat(at + period * 2 / 3, 0.11);
                double root = Roots[(k / 4) % 4];
                if (k % 4 == 0) m.Bass808(at, period * 1.5, root, 0.22);
                if (k % 4 == 2) m.Bass808(at + period * 2 / 3, period, root * 1.5, 0.16);
                if (k % 4 == 0) m.Pad(at, at + period * 4, Chords[(k / 4) % 4], 0.025);
                AddBeat(t, at, k % 4 == 0, false);
            }
            AddSection(t, "swing", 0, 40000, 96);
            AddPart(t, "verse", 0, 40000);
            return Finish(t);
        }

        /// <summary>5) Uzun ve yüksek 808 bas (vuruş arasına da girer), davul kısık: bas, kick'in "tık"ını örter.</summary>
        private static SynthTrack BassHeavy140(uint seed)
        {
            var t = NewTrack("bas_baskin_140", "140 BPM: 808 bas baskın ve senkoplu, kick kısık", seed, 140, 40);
            var m = new Mixer(t.Samples, seed);
            double period = 60000.0 / 140;
            int k = 0;
            for (double at = 350; at < 39500; at += period, k++)
            {
                m.Kick(at, 0.18);
                if (k % 4 == 1 || k % 4 == 3) m.Snare(at, 0.18);
                m.HiHat(at, 0.07);
                m.HiHat(at + period / 2, 0.06);
                double root = Roots[(k / 4) % 4];
                // 808 notaları: ölçünün 1. vuruşu, 2. vuruşun yarısı ve 3. vuruşun yarısı (senkop)
                if (k % 4 == 0) m.Bass808(at, period * 1.5, root, 0.55);
                if (k % 4 == 1) m.Bass808(at + period / 2, period, root * 1.335, 0.50);
                if (k % 4 == 2) m.Bass808(at + period / 2, period * 1.5, root * 1.498, 0.50);
                AddBeat(t, at, k % 4 == 0, false);
            }
            AddSection(t, "bas baskın", 0, 40000, 140);
            AddPart(t, "verse", 0, 40000);
            return Finish(t);
        }

        /// <summary>6) Boom-bap davul (senkoplu kick) + hiç susmayan "vokal benzeri" orta bant + hafif plak hışırtısı.</summary>
        private static SynthTrack HipHopVocal90(uint seed)
        {
            var t = NewTrack("hiphop_vokal_90", "90 BPM boom-bap + sürekli vokal benzeri orta bant", seed, 90, 48);
            var m = new Mixer(t.Samples, seed);
            double period = 60000.0 / 90;
            int k = 0;
            for (double at = 450; at < 47500; at += period, k++)
            {
                if (k % 4 == 0) m.Kick(at, 0.60);
                if (k % 4 == 2) { m.Kick(at, 0.52); m.Kick(at + period / 2, 0.42); }
                if (k % 4 == 1 || k % 4 == 3) m.Snare(at, 0.38);
                m.HiHat(at, 0.09);
                m.HiHat(at + period / 2, 0.07);
                if (k % 4 == 0) m.Bass808(at, period * 1.8, Roots[(k / 4) % 4], 0.22);
                AddBeat(t, at, k % 4 == 0, false);
            }
            m.Vocal(0, 48000, 0.075);
            m.PinkNoise(0.004);
            AddSection(t, "boom-bap + vokal", 0, 48000, 90);
            AddPart(t, "verse", 0, 48000);
            return Finish(t);
        }

        /// <summary>7) Yalnız piyano benzeri akorlar: her 2 vuruşta bir akor. Davul yok; aradaki vuruşlar yalnız "hissedilir".</summary>
        private static SynthTrack PianoOnly72(uint seed)
        {
            var t = NewTrack("piyano_davulsuz_72", "72 BPM, davulsuz: her 2 vuruşta bir piyano akoru", seed, 72, 48);
            var m = new Mixer(t.Samples, seed);
            double period = 60000.0 / 72;
            int k = 0;
            for (double at = 400; at < 47500; at += period, k++)
            {
                if (k % 2 == 0)
                {
                    int c = (k / 4) % 4;
                    double dur = period * 2 * 0.98;
                    foreach (double hz in Chords[c]) m.Piano(at, dur, hz, 0.13);
                    m.Piano(at, dur, Roots[c] * 2, 0.15);
                }
                AddBeat(t, at, k % 4 == 0, false);
            }
            AddSection(t, "piyano", 0, 48000, 72);
            AddPart(t, "verse", 0, 48000);
            return Finish(t);
        }

        /// <summary>8) 1 numaranın aynı düzenlemesi (120 BPM) + bütün parça boyunca beyaz gürültü; sinyal/gürültü oranı ≈ 6 dB (belirgin hışırtı).</summary>
        private static SynthTrack Noisy120(uint seed)
        {
            var t = NewTrack("gurultulu_120", "120 BPM house + beyaz gürültü (SNR ≈ 6 dB)", seed, 120, 40);
            var m = new Mixer(t.Samples, seed);
            House(t, m, 120, 350, 39500, 0);
            double rms = Rms(t.Samples);
            m.WhiteNoise(rms / Math.Pow(10, 6.0 / 20.0));
            AddSection(t, "house + gürültü", 0, 40000, 120);
            AddPart(t, "verse", 0, 40000);
            return Finish(t);
        }

        /// <summary>
        /// 9) G77 yapı parçası, 128 BPM (ölçü 1875 ms): 4 ölçü sakin giriş → 4 ölçü yükseliş (riser + davul + trampet rulosu) → 8 ölçü drop →
        /// 4 ölçü kırılma (yalnız pad + piyano, davul yok) → 8 ölçü ikinci drop. Toplam 52,5 sn.
        /// </summary>
        private static SynthTrack Structure128(uint seed)
        {
            var t = NewTrack("yapi_128", "128 BPM yapı: giriş 4 ölçü, yükseliş 4, drop 8, kırılma 4, drop 8", seed, 128, 53);
            var m = new Mixer(t.Samples, seed);
            double beat = 60000.0 / 128, bar = beat * 4;
            Calm(t, m, 0, 4, beat, 0.05);
            Build(t, m, 4 * bar, 4, beat);
            int k = 32;
            k = DropBars(t, m, 8 * bar, 8, beat, k);
            for (int i = 0; i < 4; i++)   // kırılma: pad + yumuşak piyano, davul yok
            {
                double at = 16 * bar + i * bar;
                m.Pad(at, at + bar, Chords[i % 4], 0.04);
                foreach (double hz in Chords[i % 4]) m.Piano(at, bar * 0.95, hz, 0.06);
                for (int q = 0; q < 4; q++) AddBeat(t, at + q * beat, q == 0, false);
            }
            DropBars(t, m, 20 * bar, 8, beat, 0);
            AddSection(t, "yapı", 0, 52500, 128);
            AddPart(t, "intro", 0, Ms(4 * bar)); AddPart(t, "build", Ms(4 * bar), Ms(8 * bar)); AddPart(t, "drop", Ms(8 * bar), Ms(16 * bar));
            AddPart(t, "break", Ms(16 * bar), Ms(20 * bar)); AddPart(t, "drop", Ms(20 * bar), Ms(28 * bar));
            t.DropsMs.Add(Ms(8 * bar)); t.DropsMs.Add(Ms(20 * bar));
            return Finish(t);
        }

        /// <summary>10) G77 yapı parçası, 120 BPM (ölçü 2000 ms): 4 ölçü giriş → 4 ölçü yükseliş → 8 ölçü drop → 4 ölçü çıkış (yalnız pad + seyrek hi-hat). 40 sn.</summary>
        private static SynthTrack Structure120(uint seed)
        {
            var t = NewTrack("yapi_120", "120 BPM yapı: giriş 4 ölçü, yükseliş 4, drop 8, çıkış 4", seed, 120, 40);
            var m = new Mixer(t.Samples, seed);
            double beat = 500, bar = 2000;
            Calm(t, m, 0, 4, beat, 0.04);
            Build(t, m, 4 * bar, 4, beat);
            DropBars(t, m, 8 * bar, 8, beat, 0);
            Calm(t, m, 16 * bar, 4, beat, 0.035);
            AddSection(t, "yapı", 0, 40000, 120);
            AddPart(t, "intro", 0, 8000); AddPart(t, "build", 8000, 16000); AddPart(t, "drop", 16000, 32000); AddPart(t, "outro", 32000, 40000);
            t.DropsMs.Add(16000);
            return Finish(t);
        }

        private static long Ms(double v) { return (long)Math.Round(v); }

        /// <summary>Sakin bölüm: her ölçüde bir pad akoru + vuruşta kısık hi-hat (davul yok). Giriş ve çıkış bununla kurulur.</summary>
        private static void Calm(SynthTrack t, Mixer m, double startMs, int bars, double beat, double hatAmp)
        {
            double bar = beat * 4;
            for (int i = 0; i < bars; i++)
            {
                double at = startMs + i * bar;
                m.Pad(at, at + bar, Chords[i % 4], 0.03);
                for (int q = 0; q < 4; q++) { m.HiHat(at + q * beat, hatAmp); AddBeat(t, at + q * beat, q == 0, false); }
            }
        }

        /// <summary>Yükseliş: bütün bölüm boyunca riser + yükselen hi-hat (kick yok); son 2 ölçüde trampet rulosu (sekizlik → onaltılık, şiddet artar).</summary>
        private static void Build(SynthTrack t, Mixer m, double startMs, int bars, double beat)
        {
            double bar = beat * 4, total = bars * bar;
            m.Riser(startMs, startMs + total - 20, 0.22);
            for (int i = 0; i < bars; i++)
            {
                double at = startMs + i * bar;
                m.Pad(at, at + bar, Chords[i % 4], 0.03);
                for (int q = 0; q < 4; q++)
                {
                    double bt = at + q * beat;
                    double rise = (bt - startMs) / total;
                    m.HiHat(bt, 0.05 + 0.10 * rise);
                    AddBeat(t, bt, q == 0, false);
                }
            }
            // trampet rulosu: sondan 2. ölçüde sekizlik, son ölçüde onaltılık; şiddet sürekli artar
            double rollStart = startMs + (bars - 2) * bar;
            for (int q = 0; q < 8; q++) m.Snare(rollStart + q * beat / 2, 0.08 + 0.015 * q);
            for (int q = 0; q < 16; q++) m.Snare(rollStart + bar + q * beat / 4, 0.20 + 0.012 * q);
        }

        /// <summary>Drop: tam davul (kick her vuruş, trampet 2-4, sekizlik hi-hat), 808 bas, pad; ilk vuruşta crash. Vuruş sayacını döndürür.</summary>
        private static int DropBars(SynthTrack t, Mixer m, double startMs, int bars, double beat, int firstIndex)
        {
            int k = 0;
            for (int i = 0; i < bars * 4; i++, k++)
            {
                double at = startMs + i * beat;
                int c = (i / 4) % 4;
                m.Kick(at, 0.70);
                if (i % 4 == 1 || i % 4 == 3) m.Snare(at, 0.32);
                m.HiHat(at, 0.10);
                m.HiHat(at + beat / 2, 0.13);
                m.Bass808(at + beat / 2, beat * 0.9, Roots[c], 0.26);
                if (i % 4 == 0) m.Pad(at, at + beat * 4, Chords[c], 0.035);
                if (i == 0) m.Crash(at, 0.16);
                AddBeat(t, at, i % 4 == 0, i == 0);
            }
            return firstIndex + k;
        }

        /// <summary>House düzenlemesi [startMs, endMs): vuruş sayacı firstIndex'ten sürer; bir sonraki sayacı döndürür.</summary>
        private static int House(SynthTrack t, Mixer m, double bpm, double startMs, double endMs, int firstIndex)
        {
            double period = 60000.0 / bpm;
            int k = firstIndex;
            for (int i = 0; startMs + i * period < endMs; i++, k++)
            {
                double at = startMs + i * period;
                int c = (k / 4) % 4;
                m.Kick(at, k % 4 == 0 ? 0.65 : 0.55);
                if (k % 4 == 1 || k % 4 == 3) m.Snare(at, 0.28);
                m.HiHat(at, 0.09);
                m.HiHat(at + period / 2, 0.13);
                m.Bass808(at + period / 2, period * 0.45, Roots[c], 0.22);
                if (k % 4 == 0) m.Pad(at, at + period * 4, Chords[c], 0.035);
                if (k % 16 == 0) m.Crash(at, 0.12);
                AddBeat(t, at, k % 4 == 0, k % 16 == 0);
            }
            return k;
        }

        // ------------------------------------------------------------------ Yardımcılar

        private static SynthTrack NewTrack(string name, string description, uint seed, double bpm, int seconds)
        {
            return new SynthTrack { Name = name, Description = description, Seed = seed, Bpm = bpm, Samples = new float[seconds * SampleRate] };
        }

        private static void AddBeat(SynthTrack t, double atMs, bool downbeat, bool accent)
        {
            t.Beats.Add(new SynthBeat { AtMs = (long)Math.Round(atMs), Downbeat = downbeat, Accent = accent });
        }

        private static void AddPart(SynthTrack t, string kind, long startMs, long endMs)
        {
            t.Parts.Add(new SynthPart { Kind = kind, StartMs = startMs, EndMs = endMs });
        }

        private static void AddSection(SynthTrack t, string name, long startMs, long endMs, double bpm)
        {
            t.Sections.Add(new SynthSection { Name = name, StartMs = startMs, EndMs = endMs, Bpm = bpm });
        }

        /// <summary>Tepe 0,97'yi aşıyorsa bütün parçayı aynı oranda kıs (kırpılma cızırtısı olmasın).</summary>
        private static SynthTrack Finish(SynthTrack t)
        {
            double peak = 0;
            foreach (float v in t.Samples) peak = Math.Max(peak, Math.Abs(v));
            if (peak > 0.97)
            {
                float g = (float)(0.97 / peak);
                for (int i = 0; i < t.Samples.Length; i++) t.Samples[i] *= g;
            }
            return t;
        }

        private static double Rms(float[] x)
        {
            double sq = 0;
            for (int i = 0; i < x.Length; i++) sq += (double)x[i] * x[i];
            return x.Length == 0 ? 0 : Math.Sqrt(sq / x.Length);
        }

        /// <summary>16 bit stereo 48 kHz WAV yazar (örnekler -1..1; her iki kanalda aynı).</summary>
        public static void WriteWav(string path, float[] mono)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = mono.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2);
                w.Write(SampleRate); w.Write(SampleRate * 4); w.Write((short)4); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
                foreach (float f in mono)
                {
                    short s = (short)Math.Max(-32768, Math.Min(32767, Math.Round(f * 32767.0)));
                    w.Write(s); w.Write(s);
                }
            }
        }

        // ------------------------------------------------------------------ Tohumlu rastgele sayı

        private sealed class Xorshift
        {
            private uint _s;
            public Xorshift(uint seed) { _s = seed == 0 ? 2463534242u : seed; }
            /// <summary>-1..1 arası düzgün sayı.</summary>
            public double Next()
            {
                _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
                return _s / 2147483648.0 - 1.0;
            }
            /// <summary>[lo, hi) arası düzgün sayı.</summary>
            public double Range(double lo, double hi) { return lo + (hi - lo) * (Next() + 1.0) * 0.5; }
        }

        /// <summary>İkinci dereceden bant geçiren süzgeç: yalnız merkez frekansın çevresini geçirir (Q büyüdükçe bant daralır).</summary>
        private struct BandPass
        {
            private double _b0, _a1, _a2, _x1, _x2, _y1, _y2;

            public void Set(double hz, double q)
            {
                double w = 2 * Math.PI * hz / SampleRate;
                double alpha = Math.Sin(w) / (2 * q);
                double a0 = 1 + alpha;
                _b0 = alpha / a0;
                _a1 = -2 * Math.Cos(w) / a0;
                _a2 = (1 - alpha) / a0;
            }

            public double Step(double x)
            {
                double y = _b0 * (x - _x2) - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
                return y;
            }
        }

        // ------------------------------------------------------------------ Katmanlar (her biri bir "çalgı")

        /// <summary>Çalgıları aynı tampona ekler. Her çalgının kendi rastgele akışı vardır: birini değiştirmek ötekilerin gürültüsünü kaydırmaz.</summary>
        private sealed class Mixer
        {
            private readonly float[] _x;
            private readonly Xorshift _kick, _snare, _hat, _crash, _pad, _vocal, _riser, _noise;

            public Mixer(float[] target, uint seed)
            {
                _x = target;
                _kick = Stream(seed, 1); _snare = Stream(seed, 2); _hat = Stream(seed, 3); _crash = Stream(seed, 4);
                _pad = Stream(seed, 5); _vocal = Stream(seed, 6); _riser = Stream(seed, 7); _noise = Stream(seed, 8);
            }

            private static Xorshift Stream(uint seed, uint layer)
            {
                var r = new Xorshift(unchecked(seed * 2654435761u + layer * 40503u));
                for (int i = 0; i < 16; i++) r.Next();   // yakın tohumların ilk sayıları birbirine benzemesin
                return r;
            }

            private static int Samples(double ms) { return (int)Math.Round(ms * SampleRate / 1000.0); }

            private void Add(int index, double v) { if (index >= 0 && index < _x.Length) _x[index] += (float)v; }

            /// <summary>Sondaki releaseMs içinde 1 → 0 iner: ses bıçak gibi kesilip "çıt" etmesin.</summary>
            private static double Release(int i, int length, double releaseMs)
            {
                double left = (length - i) * 1000.0 / SampleRate;
                return left >= releaseMs ? 1.0 : left / releaseMs;
            }

            /// <summary>Kick (bas davul) — kulağa "güm": 80 Hz'den 45 Hz'e hızla alçalan sinüs; başında tokmağın deriye değdiği kısa "tık".</summary>
            public void Kick(double atMs, double amp)
            {
                int s = Samples(atMs), n = Samples(220);
                double phase = 0;
                int click = Samples(4);
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SampleRate;
                    phase += 2 * Math.PI * (45 + 35 * Math.Exp(-t / 0.030)) / SampleRate;
                    double v = Math.Min(1.0, t / 0.002) * Math.Exp(-t / 0.070) * Math.Sin(phase);
                    if (i < click) v += 0.30 * _kick.Next() * (1.0 - i / (double)click);
                    Add(s + i, amp * v * Release(i, n, 25));
                }
            }

            /// <summary>Snare (trampet) — kulağa "çak": tel hışırtısı (tize eğimli gürültü) + 180 Hz'lik kısa gövde tonu.</summary>
            public void Snare(double atMs, double amp)
            {
                int s = Samples(atMs), n = Samples(180);
                double prev = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SampleRate;
                    double w = _snare.Next();
                    double hiss = w - 0.6 * prev;
                    prev = w;
                    double body = Math.Sin(2 * Math.PI * 180 * t) * Math.Exp(-t / 0.035);
                    Add(s + i, amp * (hiss * Math.Exp(-t / 0.045) + 0.7 * body) * Release(i, n, 15));
                }
            }

            /// <summary>Hi-hat — kulağa "tss": ikinci farkı alınmış (yüksek geçiren) gürültü, çok kısa sönüm.</summary>
            public void HiHat(double atMs, double amp)
            {
                int s = Samples(atMs), n = Samples(60);
                double p1 = 0, p2 = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SampleRate;
                    double w = _hat.Next();
                    double hp = (w - 2 * p1 + p2) * 0.4;
                    p2 = p1; p1 = w;
                    Add(s + i, amp * hp * Math.Exp(-t / 0.012) * Release(i, n, 8));
                }
            }

            /// <summary>Crash (büyük zil) — kulağa "pşşş": tiz gürültünün yarım saniyelik kuyruğu; bölüm başlarını vurgular.</summary>
            public void Crash(double atMs, double amp)
            {
                int s = Samples(atMs), n = Samples(700);
                double prev = 0;
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SampleRate;
                    double w = _crash.Next();
                    double hp = w - prev;
                    prev = w;
                    Add(s + i, amp * hp * Math.Exp(-t / 0.22) * Release(i, n, 60));
                }
            }

            /// <summary>808 bas — kulağa uzun "vuuum": notaya yukarıdan kayarak inen, hafif doyurulmuş (tanh) alçak sinüs.</summary>
            public void Bass808(double atMs, double durationMs, double hz, double amp)
            {
                int s = Samples(atMs), n = Samples(durationMs);
                double phase = 0, norm = Math.Tanh(1.6);
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)SampleRate;
                    phase += 2 * Math.PI * hz * (1.0 + 0.6 * Math.Exp(-t / 0.040)) / SampleRate;
                    double env = Math.Min(1.0, t / 0.006) * Math.Exp(-t / 0.65);
                    Add(s + i, amp * env * Math.Tanh(1.6 * Math.Sin(phase)) / norm * Release(i, n, 30));
                }
            }

            /// <summary>Pad (akor) — kulağa yumuşak "aaa": akorun sinüsleri yavaşça açılıp yavaşça kapanır; keskin başlangıcı yoktur.</summary>
            public void Pad(double startMs, double endMs, double[] chord, double amp)
            {
                int s = Samples(startMs), n = Samples(endMs - startMs);
                double attack = Math.Min(600.0, (endMs - startMs) / 3);
                var phases = new double[chord.Length];
                for (int c = 0; c < chord.Length; c++) phases[c] = _pad.Range(0, 2 * Math.PI);
                for (int i = 0; i < n; i++)
                {
                    double ms = i * 1000.0 / SampleRate;
                    double env = Math.Min(1.0, ms / attack) * Release(i, n, attack);
                    double v = 0;
                    for (int c = 0; c < chord.Length; c++) v += Math.Sin(phases[c] + 2 * Math.PI * chord[c] * i / SampleRate);
                    Add(s + i, amp * env * v);
                }
            }

            /// <summary>Piyano benzeri nota — kulağa "tın": ani başlar, temel ses + 5 harmonik; tiz harmonikler daha çabuk söner.</summary>
            public void Piano(double atMs, double durationMs, double hz, double amp)
            {
                int s = Samples(atMs), n = Samples(durationMs);
                for (int h = 1; h <= 6; h++)
                {
                    double weight = 1.0 / Math.Pow(h, 1.4);
                    double tau = 1.1 / (1.0 + 0.6 * (h - 1));
                    double w = 2 * Math.PI * hz * h * Math.Sqrt(1.0 + 0.0004 * h * h) / SampleRate;   // tel sertliği: harmonikler azıcık tiz
                    for (int i = 0; i < n; i++)
                    {
                        double t = i / (double)SampleRate;
                        double env = Math.Min(1.0, t / 0.005) * Math.Exp(-t / tau);
                        Add(s + i, amp * weight * env * Math.Sin(w * i) * Release(i, n, 60));
                    }
                }
            }

            /// <summary>
            /// "Vokal benzeri" — kulağa anlaşılmaz mırıltı: gürültü, ağız boşluğu gibi davranan üç bant geçiren süzgeçten (formant, 300–3000 Hz) geçer;
            /// 130–320 ms'lik "heceler" ızgaraya uymadan başlar ve biter. targetRms = bölümün ortalama ses şiddeti.
            /// </summary>
            public void Vocal(double startMs, double endMs, double targetRms)
            {
                int s = Samples(startMs), n = Math.Min(Samples(endMs - startMs), _x.Length - s);
                var v = new double[n];
                BandPass f1 = new BandPass(), f2 = new BandPass(), f3 = new BandPass();
                int pos = 0;
                while (pos < n)
                {
                    f1.Set(_vocal.Range(350, 800), 6);
                    f2.Set(_vocal.Range(900, 1800), 8);
                    f3.Set(_vocal.Range(2200, 2900), 9);
                    int len = Samples(_vocal.Range(130, 320));
                    double level = _vocal.Range(0.6, 1.0);
                    for (int i = 0; i < len && pos + i < n; i++)
                    {
                        double ms = i * 1000.0 / SampleRate;
                        double env = level * (0.2 + 0.8 * Math.Min(1.0, ms / 45) * Release(i, len, 70));   // heceler arası tam susmaz
                        double w = _vocal.Next();
                        v[pos + i] = env * (f1.Step(w) + 0.7 * f2.Step(w) + 0.4 * f3.Step(w));
                    }
                    pos += len;
                }
                double sq = 0;
                for (int i = 0; i < n; i++) sq += v[i] * v[i];
                double gain = sq > 0 ? targetRms / Math.Sqrt(sq / n) : 0;
                for (int i = 0; i < n; i++) Add(s + i, gain * v[i]);
            }

            /// <summary>Riser — kulağa yaklaşan jet "fşşŞŞ": süzgeç merkezi 300 Hz'den 8 kHz'e tırmanır, ses giderek yükselir (drop beklentisi).</summary>
            public void Riser(double startMs, double endMs, double ampEnd)
            {
                int s = Samples(startMs), n = Samples(endMs - startMs);
                var f = new BandPass();
                for (int i = 0; i < n; i++)
                {
                    double p = i / (double)n;
                    if (i % 64 == 0) f.Set(300 * Math.Pow(8000.0 / 300.0, p), 1.5);
                    Add(s + i, ampEnd * 2.0 * p * p * f.Step(_riser.Next()) * Release(i, n, 15));
                }
            }

            /// <summary>Beyaz gürültü — kulağa "şşşş" (her frekanstan eşit): bütün parçaya verilen şiddette (rms) eklenir.</summary>
            public void WhiteNoise(double rms)
            {
                double amp = rms * Math.Sqrt(3.0);   // -1..1 düzgün gürültünün RMS'i 1/√3
                for (int i = 0; i < _x.Length; i++) _x[i] += (float)(amp * _noise.Next());
            }

            /// <summary>Pembe gürültü — kulağa yağmur / plak hışırtısı: tizleri kısılmış gürültü (üç basit alçak geçirenin toplamı).</summary>
            public void PinkNoise(double rms)
            {
                var v = new double[_x.Length];
                double b0 = 0, b1 = 0, b2 = 0, sq = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    double w = _noise.Next();
                    b0 = 0.99765 * b0 + w * 0.0990460;
                    b1 = 0.96300 * b1 + w * 0.2965164;
                    b2 = 0.57000 * b2 + w * 1.0526913;
                    v[i] = b0 + b1 + b2 + w * 0.1848;
                    sq += v[i] * v[i];
                }
                double gain = sq > 0 ? rms / Math.Sqrt(sq / v.Length) : 0;
                for (int i = 0; i < v.Length; i++) _x[i] += (float)(gain * v[i]);
            }
        }
    }
}
