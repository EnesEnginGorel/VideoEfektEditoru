using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using MyProject.Video.Analysis;

namespace MyProject.Engine.Analysis
{
    /// <summary>
    /// G99: elle verilen tempoyu (<see cref="MediaRef.Tempo"/>) analizin üstüne koyar. TEK GEÇİŞ NOKTASI: vuruş okuyan her yol analizi
    /// <see cref="ProjectAnalysis.AnalyzeOne"/>, <see cref="BeatGridCache"/> ya da <see cref="Modulation.SignalProvider"/> üzerinden alır, üçü de buradan geçer.
    /// analysis.json'a yazılmaz: yeniden analiz düzeltmeyi silmez, aynı müziği kullanan başka proje etkilenmez.
    /// </summary>
    public static class ManualTempo
    {
        private sealed class Applied { public string Key; public MediaAnalysis Result; }

        // Aynı analiz nesnesi sık sorulur (önizlemede her hazırlık); düzeltilmiş hâli analiz yaşadıkça saklanır
        private static readonly ConditionalWeakTable<MediaAnalysis, Applied> Cache = new ConditionalWeakTable<MediaAnalysis, Applied>();
        private static readonly object Lock = new object();

        /// <summary>Tempo elle verilmediyse (ya da ses yoksa) analizin KENDİSİ; verildiyse düzeltilmiş kopyası. Verilen nesne değişmez.</summary>
        public static MediaAnalysis Apply(MediaRef media, MediaAnalysis a)
        {
            if (a == null || media == null || media.Tempo == null || !a.HasAudio) return a;
            string key = KeyOf(media);
            lock (Lock)
            {
                Applied hit;
                if (Cache.TryGetValue(a, out hit) && hit.Key == key) return hit.Result;
                Cache.Remove(a);
                hit = new Applied { Key = key, Result = Build(media.Tempo, a) };
                Cache.Add(a, hit);
                return hit.Result;
            }
        }

        /// <summary>Önbellek imzalarına girer: tempo değişince vuruşlar yeniden kurulsun. Tempo yoksa boş.</summary>
        internal static string KeyOf(MediaRef media)
        {
            return media.Tempo == null ? "" : media.Tempo.Bpm.ToString("R", CultureInfo.InvariantCulture) + "@" + media.Tempo.FirstBeatMs.ToString(CultureInfo.InvariantCulture);
        }

        private static MediaAnalysis Build(TempoSpec tempo, MediaAnalysis a)
        {
            var r = new MediaAnalysis
            {
                SchemaVersion = a.SchemaVersion, AnalyzerVersion = a.AnalyzerVersion, SourceSizeBytes = a.SourceSizeBytes, SourceModifiedUnixMs = a.SourceModifiedUnixMs,
                SourceDurationMs = a.SourceDurationMs, Exact = a.Exact, HasAudio = a.HasAudio, SilenceThresholdDb = a.SilenceThresholdDb, SilenceMinMs = a.SilenceMinMs,
                Loudness = a.Loudness, Levels = a.Levels, HasVideo = a.HasVideo, ClipScore = a.ClipScore,
                Bpm = tempo.Bpm, Confidence = 1   // kullanıcı söyledi: tahmin değil, "güven düşük" diye durulmaz
            };
            r.Onsets.AddRange(a.Onsets);
            r.Silences.AddRange(a.Silences);
            r.SceneCuts.AddRange(a.SceneCuts);
            r.Beats.AddRange(TempoGrid.Build(tempo.Bpm, tempo.FirstBeatMs, a.SourceDurationMs, a.Onsets, a.Levels));
            // Bölüm ve drop'lar ölçü başlarına oturur: tahmin edilmişse yeni ızgarayla yeniden bulunur, besteden biliniyorsa dokunulmaz
            r.Structure = a.Exact || a.Structure == null ? a.Structure : MusicStructureAnalyzer.Analyze(a.Levels, r.Beats, a.Onsets, tempo.Bpm, a.SourceDurationMs);
            // Otomatik temponun uyarıları ("Düşük güven", "Tempo parça içinde değişiyor", "Tempo bulunamadı") artık geçersiz
            r.Warnings.AddRange(a.Warnings.Where(w => !w.StartsWith("Düşük güven", StringComparison.Ordinal) && !w.StartsWith("Tempo ", StringComparison.Ordinal)));
            return r;
        }
    }
}
