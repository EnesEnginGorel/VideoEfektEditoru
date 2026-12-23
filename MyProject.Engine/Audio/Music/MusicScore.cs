using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine.Audio.Sfx;

namespace MyProject.Engine.Audio.Music
{
    /// <summary>Besteyi çalan sesler.</summary>
    public enum MusicInstrument { Kick, Bass808, Cowbell, Clap, Snare, HatClosed, HatOpen, Pluck, Pad, Riser, Impact }

    /// <summary>Tek nota/vuruş. Zamanlar VURUŞ cinsindendir (0 = parçanın başı, 0,25 = on altılık): tempo ızgarası kayma biriktirmez.</summary>
    public sealed class MusicNote
    {
        public MusicInstrument Instrument { get; internal set; }
        public double Beat { get; internal set; }
        public double Beats { get; internal set; }
        /// <summary>MIDI notası (69 = A4 = 440 Hz); davulda kullanılmaz.</summary>
        public double Midi { get; internal set; }
        /// <summary>808 kayması: bu notadan başlayıp Midi'ye süzülür; 0 = kayma yok.</summary>
        public double GlideFrom { get; internal set; }
        /// <summary>Sondan önce bir oktav yukarı kayan 808.</summary>
        public bool OctaveSlide { get; internal set; }
        public double Velocity { get; internal set; }
        /// <summary>Alçak geçiren süzgecin kesim frekansı (Hz); 0 = süzgeç yok. Giriş/ara bölümlerinde "boğuk" ses.</summary>
        public double Cutoff { get; internal set; }
    }

    /// <summary>Bir bölüm [StartBar, EndBar): intro, build, drop, break, outro. Hepsi ölçü başında başlar.</summary>
    public sealed class MusicPart
    {
        public string Kind { get; internal set; }
        public int StartBar { get; internal set; }
        public int EndBar { get; internal set; }
    }

    /// <summary>
    /// Bestelenmiş parça: tempo, ton, bölümler ve nota listesi. Ses ÜRETMEZ; vuruş/ölçü/bölüm/drop anlarının DOĞRU kaynağı budur
    /// (analiz önbelleğine buradan yazılır, sesten tahmin edilmez). Aynı tarz + ayar + tohum = aynı beste.
    /// </summary>
    public sealed class MusicScore
    {
        public const int SampleRate = 48000;

        public string Style { get; private set; }
        public int Bpm { get; private set; }
        public int Key { get; private set; }
        public int Seed { get; private set; }
        public int DurationMs { get; private set; }
        public double Energy { get; private set; }
        public IReadOnlyList<MusicPart> Parts { get { return _parts; } }
        public IReadOnlyList<MusicNote> Notes { get { return _notes; } }
        /// <summary>Tam ölçü sayısı (sondaki yarım ölçü çıkış bölümüne katılır).</summary>
        public int Bars { get; private set; }

        private readonly List<MusicPart> _parts = new List<MusicPart>();
        private readonly List<MusicNote> _notes = new List<MusicNote>();

        public int TotalSamples { get { return (int)((long)DurationMs * SampleRate / 1000); } }
        /// <summary>Vuruşun örnek numarası (yuvarlama yalnız burada: hata birikmez).</summary>
        public long SampleAt(double beat) { return (long)Math.Round(beat * 60.0 * SampleRate / Bpm); }
        public long MsAt(double beat) { return (long)Math.Round(beat * 60000.0 / Bpm); }
        /// <summary>Süre içindeki vuruş sayısı.</summary>
        public int BeatCount { get { int n = 0; while (MsAt(n) < DurationMs) n++; return n; } }

        // ---------------------------------------------------------------- Beste

        /// <summary>Doğal minör dizi: kökten yarım ton uzaklıkları (hüzünlü/karanlık renk).</summary>
        private static readonly int[] Minor = { 0, 2, 3, 5, 7, 8, 10 };
        /// <summary>4 ölçülük akor yürüyüşleri (dizi derecesi, 0 = kök).</summary>
        private static readonly int[][] Progressions = { new[] { 0, 0, 5, 6 }, new[] { 0, 5, 6, 0 }, new[] { 0, 0, 3, 4 }, new[] { 0, 6, 5, 6 } };

        private int[] _progression;
        private int _bassRoot;       // 808 kökü: MIDI 28..39 (41..78 Hz)
        private int _melodyRoot;

        public static MusicScore Compose(string style, IDictionary<string, double> prms, int seed)
        {
            EngineError bad = MusicCatalog.Validate(style, prms, null);
            if (bad != null) throw new ArgumentException(bad.Message + (bad.Hint != null ? " (" + bad.Hint + ")" : ""));
            SortedDictionary<string, double> p = MusicCatalog.Resolve(style, prms, seed);
            var score = new MusicScore
            {
                Style = style, Seed = seed, Bpm = (int)p["bpm"], Key = (int)p["key"], DurationMs = (int)p["durationMs"], Energy = p["energy"]
            };
            score.Bars = (int)Math.Floor(score.DurationMs * score.Bpm / 240000.0 + 1e-9);
            score.BuildParts();
            score._progression = Progressions[score.Rng(1).Int(Progressions.Length)];
            score._bassRoot = 28 + (score.Key - 4 + 12) % 12;
            score._melodyRoot = (style == "phonk" ? 72 : 60) + score.Key;
            if (style == "phonk") score.ComposePhonk(); else score.ComposeTrap();
            score._notes.RemoveAll(n => score.SampleAt(n.Beat) >= score.TotalSamples);
            return score;
        }

        private SfxRng Rng(uint layer) { return new SfxRng(unchecked((uint)Seed), layer); }

        /// <summary>
        /// Ölçüleri altı bölüme dağıtır (giriş, yükseliş, drop, ara, drop, çıkış). En küçük yerleşim 1-1-2-1-2-1; fazlası tek tek,
        /// "ölçü / ağırlık" oranı en küçük bölüme verilir (ağırlık 2-2-4-2-4-2): 16 ölçüde tam 2-2-4-2-4-2 olur.
        /// </summary>
        private void BuildParts()
        {
            string[] kinds = { "intro", "build", "drop", "break", "drop", "outro" };
            int[] len = { 1, 1, 2, 1, 2, 1 };
            int[] weight = { 2, 2, 4, 2, 4, 2 };
            int[] priority = { 2, 4, 1, 0, 3, 5 };   // eşitlikte: drop'lar, yükseliş, giriş, ara, çıkış
            for (int extra = Bars - MusicCatalog.MinBars; extra > 0; extra--)
            {
                int best = priority[0];
                foreach (int i in priority)
                    if (len[i] * weight[best] < len[best] * weight[i]) best = i;
                len[best]++;
            }
            int bar = 0;
            for (int i = 0; i < kinds.Length; i++)
            {
                _parts.Add(new MusicPart { Kind = kinds[i], StartBar = bar, EndBar = bar + len[i] });
                bar += len[i];
            }
        }

        private void Add(MusicInstrument ins, double beat, double beats, double velocity, double midi = 0, double cutoff = 0, double glideFrom = 0, bool octaveSlide = false)
        {
            _notes.Add(new MusicNote
            {
                Instrument = ins, Beat = beat, Beats = beats, Velocity = velocity, Midi = midi, Cutoff = cutoff, GlideFrom = glideFrom, OctaveSlide = octaveSlide
            });
        }

        /// <summary>Dizinin derece'sinin MIDI notası (derece 7'yi aşınca üst oktava geçer).</summary>
        private static int Scale(int root, int degree)
        {
            int octave = (int)Math.Floor(degree / 7.0);
            return root + 12 * octave + Minor[degree - 7 * octave];
        }

        /// <summary>Akorun 808 notası: 41–98 Hz aralığında kalır (MIDI 28..43); taşarsa bir oktav iner.</summary>
        private int BassNote(int degree)
        {
            int m = Scale(_bassRoot, degree);
            return m > 43 ? m - 12 : m;
        }

        private int DegreeAt(int bar) { return _progression[bar % 4]; }

        // ------------------------------------------------ Motif (kendi ürettiğimiz melodi; hiçbir şarkıdan alınmaz)

        private struct Step { public int At; public int Degree; }

        /// <summary>
        /// Bir ölçülük motif: seçilen ritim kalıbının adımlarında (16'lık) dizide küçük adımlarla gezinen notalar. Ölçünün güçlü adımında
        /// akor sesine (0, 2, 4) oturur: kulak "melodi" duyar, rastgele nota yağmuru değil.
        /// </summary>
        private Step[] Motif(SfxRng rng, int[][] rhythms, int low, int high)
        {
            int[] rhythm = rhythms[rng.Int(rhythms.Length)];
            var steps = new Step[rhythm.Length];
            int degree = new[] { 0, 2, 4, 7 }[rng.Int(4)];
            for (int i = 0; i < rhythm.Length; i++)
            {
                if (i > 0) degree += new[] { -2, -1, -1, 0, 1, 1, 2 }[rng.Int(7)];
                if (rhythm[i] % 8 == 0) degree = NearestChordTone(degree);
                degree = Math.Max(low, Math.Min(high, degree));
                steps[i] = new Step { At = rhythm[i], Degree = degree };
            }
            return steps;
        }

        private static int NearestChordTone(int degree)
        {
            int[] tones = { -3, 0, 2, 4, 7, 9, 11 };
            int best = tones[0];
            foreach (int t in tones)
                if (Math.Abs(t - degree) < Math.Abs(best - degree)) best = t;
            return best;
        }

        /// <summary>Motifin son iki notasını değiştirilmiş hâli (cümlenin 2. ve 4. ölçüsü: "soru–cevap").</summary>
        private static Step[] Vary(Step[] motif, SfxRng rng, int low, int high)
        {
            var copy = (Step[])motif.Clone();
            for (int i = Math.Max(0, copy.Length - 2); i < copy.Length; i++)
                copy[i].Degree = Math.Max(low, Math.Min(high, copy[i].Degree + new[] { -3, -2, -1, 1, 2, 3 }[rng.Int(6)]));
            return copy;
        }

        // ------------------------------------------------ Phonk

        private void ComposePhonk()
        {
            SfxRng rng = Rng(2);
            int[][] rhythms =
            {
                new[] { 0, 3, 6, 8, 10, 12, 14 }, new[] { 0, 2, 3, 6, 8, 11, 14 }, new[] { 0, 3, 4, 7, 8, 11, 12, 14 }, new[] { 0, 2, 4, 6, 7, 10, 12 }
            };
            Step[] a = Motif(rng, rhythms, -3, 9), a2 = Vary(a, rng, -3, 9), b = Vary(Motif(rng, rhythms, -3, 9), rng, -3, 9);
            Step[][] phrase = { a, a2, a, b };
            int[][] kicks = { new[] { 0, 4, 8, 12 }, new[] { 0, 4, 8, 11, 12 }, new[] { 0, 4, 8, 12, 14 }, new[] { 0, 4, 7, 8, 12 } };
            int[] kickA = kicks[rng.Int(kicks.Length)], kickB = kicks[rng.Int(kicks.Length)];

            int drops = 0;
            foreach (MusicPart part in _parts)
            {
                if (part.Kind == "drop") drops++;
                int bars = part.EndBar - part.StartBar;
                for (int bar = part.StartBar; bar <= part.EndBar; bar++)
                {
                    // bar == EndBar yalnız son bölümde: parçanın sonundaki yarım ölçü boş kalmasın
                    if (bar == part.EndBar && part.Kind != "outro") break;
                    int local = bar - part.StartBar;
                    double beat = bar * 4.0;
                    Step[] melody = phrase[PhraseIndex(part, drops, local)];
                    int degree = DegreeAt(bar);
                    switch (part.Kind)
                    {
                        case "intro":
                            // boğuk ama duyulur: süzgeç bölüm boyunca biraz açılır
                            Cowbells(melody, beat, 1.0, 2600 + 1400.0 * local / Math.Max(1, bars - 1), false);
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.HatClosed, beat + q, 0.25, q == 0 ? 0.8 : 0.6);
                            PadChord(bar, degree, 1.8);
                            break;
                        case "build":
                            Cowbells(melody, beat, 0.55 + 0.25 * local / bars, 2500 + 4000.0 * local / bars, false);
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.Kick, beat + q, 0.5, 0.45);
                            BuildRoll(beat, local, bars);
                            break;
                        case "drop":
                            Cowbells(melody, beat, 1.0, 0, drops == 2);
                            {
                                int[] kick = local % 4 == 3 ? kickB : kickA;
                                foreach (int s in kick) Add(MusicInstrument.Kick, beat + s / 4.0, 0.5, s % 4 == 0 ? 1.0 : 0.7);
                                // 808: akorun kökünde, kick'lerle birlikte yeniden vurur; bir sonraki kick'e kadar sürer
                                int[] bass = kick.Contains(11) || kick.Contains(7) ? kick.Where(s => s != 4 && s != 12).ToArray() : new[] { 0, 8 };
                                for (int i = 0; i < bass.Length; i++)
                                {
                                    int end = i + 1 < bass.Length ? bass[i + 1] : 16;
                                    Add(MusicInstrument.Bass808, beat + bass[i] / 4.0, (end - bass[i]) / 4.0, 1.0, BassNote(degree));
                                }
                            }
                            Add(MusicInstrument.Clap, beat + 1, 0.5, 1.0);
                            Add(MusicInstrument.Clap, beat + 3, 0.5, 1.0);
                            Hats(beat, rng, 2, drops == 2 ? 0.45 * Energy : 0.25 * Energy);
                            if (local % 2 == 1) Add(MusicInstrument.HatOpen, beat + 3.5, 0.5, 0.7);
                            break;
                        case "break":
                            Cowbells(melody, beat, 0.6, 1600, false);
                            PadChord(bar, degree, 1.0);
                            Add(MusicInstrument.Bass808, beat, 4, 0.45, BassNote(degree));
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.HatClosed, beat + q + 0.5, 0.25, 0.35);
                            if (local == bars - 1) { Add(MusicInstrument.Clap, beat + 3, 0.5, 0.8); Add(MusicInstrument.Snare, beat + 3.5, 0.25, 0.7); Add(MusicInstrument.Snare, beat + 3.75, 0.25, 0.9); }
                            break;
                        default:   // outro
                        {
                            double fade = 1.0 - 0.7 * local / Math.Max(1, bars);
                            Cowbells(melody, beat, 0.7 * fade, 2200 - 1400.0 * local / Math.Max(1, bars), false);
                            Add(MusicInstrument.Kick, beat, 0.5, 0.8 * fade);
                            Add(MusicInstrument.Kick, beat + 2, 0.5, 0.6 * fade);
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.HatClosed, beat + q, 0.25, 0.4 * fade);
                            Add(MusicInstrument.Bass808, beat, 4, 0.5 * fade, BassNote(degree));
                            break;
                        }
                    }
                }
                if (part.Kind == "drop") Add(MusicInstrument.Impact, part.StartBar * 4.0, 4, 1.0);
            }
        }

        /// <summary>
        /// Ölçüde cümlenin hangi motifi: normalde sırayla 4'lü; 2. drop bir önceki ölçüden (cevap motifinden) başlar, uzun bölümlerde her
        /// 8 ölçüde sıra iki kayar: aynı malzeme, tıpatıp tekrar değil.
        /// </summary>
        private static int PhraseIndex(MusicPart part, int drops, int local)
        {
            int shift = part.Kind == "drop" && drops == 2 ? 3 : 0;
            return (local + shift + local / 8 * 2) % 4;
        }

        private void Cowbells(Step[] melody, double barBeat, double velocity, double cutoff, bool octaveDouble)
        {
            foreach (Step s in melody)
            {
                int midi = Scale(_melodyRoot, s.Degree);
                Add(MusicInstrument.Cowbell, barBeat + s.At / 4.0, 0.5, velocity * (s.At % 4 == 0 ? 1.0 : 0.8), midi, cutoff);
                if (octaveDouble && s.At % 4 == 0) Add(MusicInstrument.Cowbell, barBeat + s.At / 4.0, 0.5, velocity * 0.35, midi + 12, cutoff);
            }
        }

        // ------------------------------------------------ Trap

        private void ComposeTrap()
        {
            SfxRng rng = Rng(3);
            int[][] rhythms = { new[] { 0, 6, 10 }, new[] { 0, 3, 8, 14 }, new[] { 2, 8, 11 }, new[] { 0, 7, 12 } };
            Step[] a = Motif(rng, rhythms, -2, 9), a2 = Vary(a, rng, -2, 9), b = Motif(rng, rhythms, -2, 9), b2 = Vary(b, rng, -2, 9);
            Step[][] phrase = { a, b, a2, b2 };
            int[][] kicks = { new[] { 0, 7, 10 }, new[] { 0, 6, 11 }, new[] { 0, 3, 10, 14 }, new[] { 0, 10, 13 } };
            int[] kickA = kicks[rng.Int(kicks.Length)], kickB = kicks[rng.Int(kicks.Length)], kickC = kicks[rng.Int(kicks.Length)];

            int drops = 0, lastBass = 0;
            foreach (MusicPart part in _parts)
            {
                if (part.Kind == "drop") drops++;
                int bars = part.EndBar - part.StartBar;
                for (int bar = part.StartBar; bar <= part.EndBar; bar++)
                {
                    if (bar == part.EndBar && part.Kind != "outro") break;
                    int local = bar - part.StartBar;
                    double beat = bar * 4.0;
                    Step[] melody = phrase[PhraseIndex(part, drops, local)];
                    int degree = DegreeAt(bar);
                    switch (part.Kind)
                    {
                        case "intro":
                            Plucks(melody, beat, 0.8, 2500);
                            PadChord(bar, degree, 1.0);
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.HatClosed, beat + q, 0.25, q == 0 ? 0.5 : 0.35);
                            break;
                        case "build":
                            Plucks(melody, beat, 0.85, 4000 + 4000.0 * local / bars);
                            PadChord(bar, degree, 0.7);
                            Hats(beat, rng, 2, 0.2 * local / bars);
                            BuildRoll(beat, local, bars);
                            Add(MusicInstrument.Kick, beat, 0.5, 0.45);
                            break;
                        case "drop":
                        {
                            Plucks(melody, beat, 0.9, 0);
                            if (drops == 2) Add(MusicInstrument.Pluck, beat + melody[0].At / 4.0, 1.0, 0.4, Scale(_melodyRoot + 24, melody[0].Degree));
                            int[] kick = local % 4 == 3 ? kickC : local % 2 == 1 ? kickB : kickA;
                            for (int i = 0; i < kick.Length; i++)
                            {
                                double at = beat + kick[i] / 4.0;
                                int end = i + 1 < kick.Length ? kick[i + 1] : 16;
                                Add(MusicInstrument.Kick, at, 0.5, i == 0 ? 1.0 : 0.85);
                                int note = BassNote(degree);
                                if (i > 0 && rng.Int(3) == 0) note = note + 7 <= 43 ? note + 7 : note - 5;   // ara nota: beşli
                                bool glide = lastBass != 0 && lastBass != note && rng.Int(2) == 0;
                                bool up = i == kick.Length - 1 && local % 2 == 1 && rng.Int(2) == 0;
                                Add(MusicInstrument.Bass808, at, (end - kick[i]) / 4.0, 1.0, note, 0, glide ? lastBass : 0, up);
                                lastBass = note;
                            }
                            Add(MusicInstrument.Clap, beat + 2, 0.5, 1.0);
                            Hats(beat, rng, 2, (drops == 2 ? 0.5 : 0.35) * (0.4 + Energy));
                            if (local % 4 == 3) Add(MusicInstrument.HatOpen, beat + 3.5, 0.5, 0.6);
                            break;
                        }
                        case "break":
                            Plucks(melody, beat, 0.85, 2000);
                            PadChord(bar, degree, 1.3);
                            Add(MusicInstrument.Bass808, beat, 4, 0.4, BassNote(degree));
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.HatClosed, beat + q, 0.25, 0.3);
                            lastBass = BassNote(degree);
                            if (local == bars - 1) { Add(MusicInstrument.Snare, beat + 3.5, 0.25, 0.7); Add(MusicInstrument.Snare, beat + 3.75, 0.25, 0.9); }
                            break;
                        default:   // outro
                        {
                            double fade = 1.0 - 0.7 * local / Math.Max(1, bars);
                            Plucks(melody, beat, 0.8 * fade, 2200);
                            PadChord(bar, degree, fade);
                            for (int q = 0; q < 4; q++) Add(MusicInstrument.HatClosed, beat + q, 0.25, 0.35 * fade);
                            Add(MusicInstrument.Kick, beat, 0.5, 0.7 * fade);
                            Add(MusicInstrument.Bass808, beat, 4, 0.5 * fade, BassNote(degree));
                            Add(MusicInstrument.Clap, beat + 2, 0.5, 0.5 * fade);
                            break;
                        }
                    }
                }
                if (part.Kind == "drop") Add(MusicInstrument.Impact, part.StartBar * 4.0, 4, 1.0);
            }
        }

        private void Plucks(Step[] melody, double barBeat, double velocity, double cutoff)
        {
            foreach (Step s in melody)
                Add(MusicInstrument.Pluck, barBeat + s.At / 4.0, 1.0, velocity, Scale(_melodyRoot + 12, s.Degree), cutoff);
        }

        // ------------------------------------------------ Ortak

        /// <summary>Akor zemini: kök, üçlü, beşli (MIDI 48 çevresinde), bir ölçü boyu.</summary>
        private void PadChord(int bar, int degree, double velocity)
        {
            foreach (int d in new[] { degree, degree + 2, degree + 4 })
                Add(MusicInstrument.Pad, bar * 4.0, 4, velocity, Scale(48 + Key, d));
        }

        /// <summary>
        /// Hat çizgisi: her vuruş "division" parçaya (2 = sekizlik); rollChance olasılıkla vuruş ruloya dönüşür
        /// (4 = on altılık, 6 = üçlemeli, 8 = otuz ikilik), rulonun sesi yükselerek gelir.
        /// </summary>
        private void Hats(double barBeat, SfxRng rng, int division, double rollChance)
        {
            for (int q = 0; q < 4; q++)
            {
                bool roll = rng.Range(0, 1) < rollChance;
                int n = roll ? (Style == "trap" ? new[] { 4, 6, 8 }[rng.Int(3)] : 4) : division;
                for (int i = 0; i < n; i++)
                    Add(MusicInstrument.HatClosed, barBeat + q + i / (double)n, 1.0 / n,
                        roll ? 0.35 + 0.45 * i / n : (i == 0 ? 0.8 : 0.55));
            }
        }

        /// <summary>
        /// Yükseliş rulosu: bölümün ilk yarısında dörtlük, sonra sekizlik, son ölçüde on altılık trampet; ses gitgide yükselir ve riser biner.
        /// Son yarım vuruş BOŞ bırakılır: sessizlikten sonra gelen drop daha sert duyulur.
        /// </summary>
        private void BuildRoll(double barBeat, int local, int bars)
        {
            double progress = (local + 0.5) / bars;
            int division = local == bars - 1 ? 4 : progress < 0.5 ? 1 : 2;
            int n = 4 * division;
            for (int i = 0; i < n; i++)
            {
                double at = i / (double)division;
                if (local == bars - 1 && at >= 3.5) break;
                Add(MusicInstrument.Snare, barBeat + at, 1.0 / division, 0.3 + 0.6 * (local + at / 4.0) / bars);
            }
            if (local == 0) Add(MusicInstrument.Riser, barBeat, bars * 4 - 0.5, 1.0);
        }
    }
}
