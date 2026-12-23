using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;

namespace MyProject.Engine.Audio.Music
{
    /// <summary>
    /// T5-1: üretilen parçanın analizi (analysis.json). Vuruş, ölçü başı, bölüm ve drop anları BESTEDEN gelir (kesin; sesten tahmin edilmez).
    /// Sesin kendisinden yalnız ÖLÇÜLEBİLEN şeyler okunur: düzey zarfları (modülatör), ses yüksekliği ve sessizlikler.
    /// </summary>
    public static class MusicAnalysis
    {
        private const int Rate = MusicScore.SampleRate;
        private const long OnsetMergeMs = 30;

        /// <summary>Notanın "ani ses artışı" gücü; yaylı/yükseliş gibi yumuşak sesler vuruş saymaz (0).</summary>
        private static double Weight(MusicInstrument i)
        {
            switch (i)
            {
                case MusicInstrument.Kick: return 1.0;
                case MusicInstrument.Impact: return 1.0;
                case MusicInstrument.Clap: return 0.85;
                case MusicInstrument.Bass808: return 0.8;
                case MusicInstrument.Snare: return 0.6;
                case MusicInstrument.Cowbell: return 0.55;
                case MusicInstrument.Pluck: return 0.5;
                case MusicInstrument.HatOpen: return 0.35;
                case MusicInstrument.HatClosed: return 0.25;
                default: return 0;
            }
        }

        /// <param name="samples">Parçanın araya geçmeli stereo örnekleri (48 kHz).</param>
        public static MediaAnalysis Build(MusicScore score, float[] samples)
        {
            var a = new MediaAnalysis
            {
                HasAudio = true,
                SourceDurationMs = score.DurationMs,
                Bpm = score.Bpm,
                Confidence = 1.0,
                Exact = true
            };
            AddBeats(score, a);
            AddOnsets(score, a);

            a.Silences.AddRange(PcmSilence.Detect(samples, Rate, a.SilenceThresholdDb, a.SilenceMinMs, score.DurationMs, 2));
            var meter = new EbuR128Meter(Rate, 2);
            meter.Push(samples, samples.Length / 2);
            a.Loudness = meter.Finish();
            a.Levels = AudioAnalyzer.LevelsOf(samples);
            a.Structure = Structure(score, a.Levels);
            return a;
        }

        private static void AddBeats(MusicScore score, MediaAnalysis a)
        {
            int count = score.BeatCount;
            var power = new double[count];
            foreach (MusicNote n in score.Notes)
            {
                int k = (int)Math.Round(n.Beat);
                if (k >= 0 && k < count && Math.Abs(n.Beat - k) < 1e-6) power[k] += Weight(n.Instrument) * n.Velocity;
            }
            double max = power.Length == 0 ? 0 : power.Max();
            var accents = new HashSet<int>(score.Parts.Where(p => p.Kind == "drop").Select(p => p.StartBar * 4));
            for (int k = 0; k < count; k++)
                a.Beats.Add(new BeatInfo
                {
                    AtMs = score.MsAt(k),
                    Strength = max <= 0 ? 0 : Math.Round(power[k] / max, 3),
                    Downbeat = k % 4 == 0,
                    Accent = accents.Contains(k)
                });
        }

        private static void AddOnsets(MusicScore score, MediaAnalysis a)
        {
            var all = score.Notes.Where(n => Weight(n.Instrument) > 0)
                .Select(n => new OnsetInfo { AtMs = score.MsAt(n.Beat), Strength = Weight(n.Instrument) * n.Velocity })
                .OrderBy(o => o.AtMs).ToList();
            double max = all.Count == 0 ? 1 : all.Max(o => o.Strength);
            foreach (OnsetInfo o in all)
            {
                o.Strength = Math.Round(o.Strength / max, 3);
                OnsetInfo last = a.Onsets.Count > 0 ? a.Onsets[a.Onsets.Count - 1] : null;
                // aynı anda çalan sesler tek onset: güçlüsü kalır
                if (last != null && o.AtMs - last.AtMs < OnsetMergeMs) { if (o.Strength > last.Strength) last.Strength = o.Strength; }
                else a.Onsets.Add(o);
            }
        }

        private static MusicStructure Structure(MusicScore score, LevelEnvelope levels)
        {
            var result = new MusicStructure();
            foreach (MusicPart p in score.Parts)
            {
                long start = score.MsAt(p.StartBar * 4);
                long end = p == score.Parts[score.Parts.Count - 1] ? score.DurationMs : score.MsAt(p.EndBar * 4);
                int from = (int)(start / levels.StepMs), to = (int)Math.Min(levels.Count, end / levels.StepMs);
                double sum = 0;
                for (int i = from; i < to; i++) sum += levels.Full[i];
                result.Sections.Add(new MusicSection { StartMs = start, EndMs = end, Kind = p.Kind, Energy = to > from ? Math.Round(sum / (255.0 * (to - from)), 3) : 0 });
                if (p.Kind == "drop") result.Drops.Add(new MusicDrop { AtMs = start, Strength = 1.0 });
            }
            return result;
        }
    }
}
