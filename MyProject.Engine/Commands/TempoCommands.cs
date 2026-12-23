using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using MyProject.Effects;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>setTempo'nun sonucu: ızgara nereye oturdu, hangi gruplar eskide kaldı. Sonuç JSON'unda "tempos".</summary>
    public sealed class TempoChange
    {
        public string Media { get; internal set; }
        /// <summary>true: elle tempo kaldırıldı, sayılar yine otomatik analizinkiler.</summary>
        public bool Cleared { get; internal set; }
        public double Bpm { get; internal set; }
        /// <summary>İlk vuruş, medyanın KENDİ zamanında (ms); vuruş yoksa null.</summary>
        public long? FirstBeatMs { get; internal set; }
        /// <summary>true: başlangıcı motor buldu (firstBeatMs verilmedi).</summary>
        public bool FirstBeatFound { get; internal set; }
        /// <summary>Neredeyse aynı derecede iyi oturan ikinci başlangıç; yoksa null.</summary>
        public long? AlternativeFirstBeatMs { get; internal set; }
        public int BeatCount { get; internal set; }
        /// <summary>Eski tempoya göre duran vuruş grupları (placeOnBeats replaceGroup ile yeniden dizilir).</summary>
        public List<string> StaleGroups { get; } = new List<string>();

        public JObject ToJson()
        {
            var o = new JObject { ["media"] = Media };
            if (Cleared) o["cleared"] = true;
            o["bpm"] = Bpm;
            if (FirstBeatMs.HasValue) o["firstBeatMs"] = FirstBeatMs.Value;
            if (!Cleared) o["firstBeatFound"] = FirstBeatFound;
            if (AlternativeFirstBeatMs.HasValue) o["alternativeFirstBeatMs"] = AlternativeFirstBeatMs.Value;
            o["beatCount"] = BeatCount;
            o["staleGroups"] = new JArray(StaleGroups);
            return o;
        }
    }

    /// <summary>G99: setTempo — müziğin temposunu elle verir. Yalnız medyanın "tempo" alanını yazar; ızgarayı <see cref="ManualTempo"/> kurar.</summary>
    internal static class TempoCommands
    {
        internal static JObject Props()
        {
            return new JObject
            {
                ["media"] = S.Str("Müziğin (ya da sesli videonun) medya kimliği, ör. \"md_2\"."),
                ["bpm"] = S.Num("Doğru tempo, dakikadaki vuruş (30..400).", TempoGrid.MinBpm, TempoGrid.MaxBpm),
                ["firstBeatMs"] = S.Int("İsteğe bağlı: ilk vuruşun (ölçü başı) ses dosyasının İÇİNDEKİ anı, ms. Verilmezse motor sese en iyi oturan başlangıcı bulur ve sonuçta yazar.", 0),
                ["clear"] = new JObject { ["type"] = "boolean", ["description"] = "true: elle verilen tempoyu kaldırır, otomatik bulunana dönülür. bpm ve firstBeatMs ile birlikte verilmez." }
            };
        }

        public static void SetTempo(CommandContext c, JObject a, string p)
        {
            string id = (string)a["media"];
            MediaRef m = c.Doc.FindMedia(id);
            if (m == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.tempo.noMediaWithId", "'{0}' kimlikli medya bulunamadı.", id),
                    Suggest.Hint(id, c.Doc.MediaPool.Where(x => x.HasDuration).Select(x => x.Id), Msg.T("engine.label.poolMedia", "havuzdaki medyalar")), p + ".media");
                return;
            }
            if (!m.HasDuration)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.tempo.imageHasNoTempo", "'{0}' bir görüntü: temposu olmaz.", id), Msg.T("engine.tempo.pickMusicOrVideo", "müziğin ya da sesli videonun kimliğini verin"), p + ".media");
                return;
            }
            bool clear = a["clear"] != null && (bool)a["clear"];
            if (clear && (a["bpm"] != null || a["firstBeatMs"] != null))
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.tempo.clearGoesAlone", "'clear' ile 'bpm' ya da 'firstBeatMs' birlikte verilmez."), Msg.T("engine.tempo.setOrClear", "tempo vermek için {\"bpm\":128}, kaldırmak için {\"clear\":true}"), p + ".clear");
                return;
            }
            if (!clear && a["bpm"] == null)
            {
                c.Err(ErrorCodes.MissingArg, Msg.T("engine.tempo.bpmRequired", "'setTempo' için 'bpm' ya da \"clear\":true gerekir."), Msg.T("engine.tempo.setOrClear", "tempo vermek için {\"bpm\":128}, kaldırmak için {\"clear\":true}"), p + ".bpm");
                return;
            }
            if (clear && m.Tempo == null)
            {
                c.NoChange = true;
                c.Warnings.Add(Msg.T("engine.tempo.nothingToClear", "'{0}' için elle verilmiş tempo yok; proje değişmedi.", id));
                return;
            }

            TempoSpec was = m.Tempo;
            m.Tempo = null;
            AnalyzedMedia auto = ProjectAnalysis.AnalyzeOne(m, false, true, null, CancellationToken.None, 0);
            var change = new TempoChange { Media = id, Cleared = clear };
            if (clear)
            {
                // Analiz silinmiş olsa da düzeltme kaldırılabilsin
                if (auto.Analysis != null)
                {
                    change.Bpm = auto.Analysis.Bpm;
                    change.BeatCount = auto.Analysis.Beats.Count;
                    if (change.BeatCount > 0) change.FirstBeatMs = auto.Analysis.Beats[0].AtMs;
                }
                c.Warnings.Add(change.Bpm > 0 ? Msg.T("engine.tempo.cleared", "'{0}': elle verilen tempo kaldırıldı, otomatik bulunan {1} BPM kullanılıyor.", id, Text(change.Bpm))
                    : Msg.T("engine.tempo.clearedNoAuto", "'{0}': elle verilen tempo kaldırıldı.", id));
                c.HistorySummary = Msg.T("engine.history.tempoAuto", "Tempo: otomatik");
            }
            else if (!Set(c, a, p, m, was, auto, change)) return;

            FindStaleGroups(c, m, was, change);
            c.Tempo = change;
        }

        private static bool Set(CommandContext c, JObject a, string p, MediaRef m, TempoSpec was, AnalyzedMedia auto, TempoChange change)
        {
            if (auto.Analysis == null)
            {
                if (auto.ErrorText != null) c.Err(ErrorCodes.NoMedia, auto.ErrorText, null, p + ".media");
                else c.Err(AnalysisAccess.MissingCode, AnalysisAccess.MissingText, AnalysisAccess.AnalyzeHintText, p + ".media");
                return false;
            }
            if (!auto.Analysis.HasAudio)
            {
                c.Err(AnalysisReports.NoAudioCode, Msg.T("engine.analysis.mediaHasNoAudioTrack", "{0} medyasında ses izi yok.", m.Id), Msg.T("engine.tempo.pickMusicOrVideo", "müziğin ya da sesli videonun kimliğini verin"), p + ".media");
                return false;
            }
            double bpm = CommandContext.Double(a, "bpm");
            long first;
            if (a["firstBeatMs"] != null)
            {
                first = CommandContext.Long(a, "firstBeatMs");
                long length = auto.Analysis.SourceDurationMs > 0 ? auto.Analysis.SourceDurationMs : m.DurationMs;
                if (first >= length)
                {
                    c.Err(ErrorCodes.OutOfRange, Msg.T("engine.tempo.firstBeatOutside", "'firstBeatMs' {0} ms, ama ses {1} ms sürüyor.", first, length),
                        Msg.T("engine.tempo.firstBeatRange", "0..{0} arasında verin; bu, ses dosyasının içindeki andır (zaman çizgisindeki değil)", length - 1), p + ".firstBeatMs");
                    return false;
                }
            }
            else
            {
                TempoGrid.Fit fit = TempoGrid.FindFirstBeat(auto.Analysis.Onsets, bpm, auto.Analysis.Beats.Select(b => b.AtMs).ToList());
                first = fit.FirstBeatMs;
                change.FirstBeatFound = true;
                change.AlternativeFirstBeatMs = fit.AlternativeMs;
                if (fit.Bpm != bpm) c.Warnings.Add(Msg.T("engine.tempo.refined", "Tempo sese göre inceltildi: {0} → {1} BPM. Verdiğiniz sayı aynen kalsın isterseniz firstBeatMs de verin.", Text(bpm), Text(fit.Bpm)));
                bpm = fit.Bpm;
                c.Warnings.Add(Msg.T("engine.tempo.firstBeatFound", "İlk vuruş {0} ms'de bulundu.", first));
                if (fit.AlternativeMs.HasValue)
                    c.Warnings.Add(Msg.T("engine.tempo.alternative", "{0} ms de neredeyse aynı kadar iyi oturuyor: dinleyince vuruşlar kaymış gelirse \"firstBeatMs\":{0} verin.", fit.AlternativeMs.Value));
            }
            m.Tempo = new TempoSpec { Bpm = bpm, FirstBeatMs = first };
            change.Bpm = bpm;
            change.FirstBeatMs = first;
            change.BeatCount = ManualTempo.Apply(m, auto.Analysis).Beats.Count;
            if (was != null && was.Bpm == bpm && was.FirstBeatMs == first)
            {
                c.NoChange = true;
                c.Warnings.Add(Msg.T("engine.tempo.same", "'{0}' zaten bu tempoda; proje değişmedi.", m.Id));
                c.Tempo = change;
                return false;
            }
            if (auto.Analysis.Exact)
                c.Warnings.Add(Msg.T("engine.tempo.exactMusic", "'{0}' editörün ürettiği müzik: temposu ({1} BPM) zaten kesin biliniyor. Verdiğiniz tempo yine de kullanılacak; geri dönmek için \"clear\":true.", m.Id, Text(auto.Analysis.Bpm)));
            c.HistorySummary = Msg.T("engine.history.tempo", "Tempo: {0} BPM", Msg.Dec(bpm, "0.###"));
            return true;
        }

        /// <summary>
        /// Bu müziğin vuruşlarına dizilmiş gruplar kendiliğinden oynatılmaz (elle ayarlanmış olabilirler): yalnız söylenir. Tarifte medya yazmıyorsa
        /// komutun kendi seçimi sorulur; tempo değişince seçilen ses de değişebildiği için hem önceki hem yeni hâle bakılır.
        /// </summary>
        private static void FindStaleGroups(CommandContext c, MediaRef m, TempoSpec was, TempoChange change)
        {
            List<ItemGroup> groups = c.Doc.Groups.Where(g => g.Recipe != null).ToList();
            if (groups.Count == 0) return;
            bool isDefault = false;
            if (groups.Any(g => g.Recipe.Args["media"] == null))
            {
                TempoSpec now = m.Tempo;
                isDefault = IsDefaultSource(c.Doc, m);
                if (!isDefault)
                {
                    m.Tempo = was;
                    isDefault = IsDefaultSource(c.Doc, m);
                    m.Tempo = now;
                }
            }
            foreach (ItemGroup g in groups)
                if (g.Recipe.Args["media"] == null ? isDefault : (string)g.Recipe.Args["media"] == m.Id) change.StaleGroups.Add(g.Id);
            if (change.StaleGroups.Count > 0)
                c.Warnings.Add(Msg.T("engine.tempo.staleGroups", "{0} vuruş grubu eski tempoya göre duruyor, yeniden dizilebilir: {1} (placeOnBeats \"replaceGroup\").", change.StaleGroups.Count, string.Join(", ", change.StaleGroups)));
        }

        private static bool IsDefaultSource(ProjectDocument doc, MediaRef m)
        {
            MessageText why;
            AnalyzedMedia src = AnalysisAccess.PickSource(AnalysisAccess.Cached(doc), null, true, out why);
            return src != null && src.Media.Id == m.Id;
        }

        private static string Text(double bpm) { return bpm.ToString("0.###", CultureInfo.InvariantCulture); }
    }
}
