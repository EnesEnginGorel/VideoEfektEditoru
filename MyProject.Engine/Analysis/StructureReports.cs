using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>G77: müzik yapısı sorgusunun sonucu (kaynak medya + bölümler/drop'lar; projede PROJE zamanında) ya da hata.</summary>
    public sealed class StructureQuery
    {
        public AnalyzedMedia Source { get; set; }
        public List<MusicSection> Sections { get; set; } = new List<MusicSection>();
        public List<MusicDrop> Drops { get; set; } = new List<MusicDrop>();
        public EngineError Error { get; set; }
    }

    /// <summary>
    /// G77: vfxcli <c>structure</c> ve MCP'nin ORTAK iş kodu: müziğin bölümlerini (intro/build/drop/break/outro/verse) ve drop anlarını sorgular, JSON üretir,
    /// bölüm başlarına işaret koyar. Biçimin tek tanımı docs\ANALIZ.md "Müzik yapısı".
    /// </summary>
    public static class StructureReports
    {
        /// <summary>İşaret adları (Türkçe, kısa): kind → etiket. verse işaretlenmez (her yerde olur, gürültü katar).</summary>
        public static string MarkerLabel(string kind)
        {
            switch (kind)
            {
                case "intro": return "giriş";
                case "build": return "yükseliş";
                case "drop": return "drop";
                case "break": return "kırılma";
                case "outro": return "çıkış";
            }
            return null;
        }

        public static StructureQuery Query(AnalysisInput input, string mediaId)
        {
            var q = new StructureQuery();
            MessageText err;
            AnalyzedMedia src = ProjectAnalysis.PickAudioSourceText(input.Media, mediaId, false, out err);
            if (src == null) { q.Error = new EngineError(AnalysisReports.NoAudioCode, err, "ses izli bir klip ekleyin; --media md_N ile medya seçin", mediaId ?? "media"); return q; }
            q.Source = src;
            MusicStructure st = src.Analysis.Structure;
            if (st == null) { q.Error = new EngineError(AnalysisReports.NoAudioCode, "Bu medyanın analizinde müzik yapısı yok (eski analiz).", "vfxcli analyze <girdi> --force ile analizi yenileyin", src.Media.Id); return q; }
            if (!input.IsProject)
            {
                q.Sections.AddRange(st.Sections);
                q.Drops.AddRange(st.Drops);
                return q;
            }
            // Proje: medyayı kullanan her işitilebilir klip için kaynak aralığıyla kesişen parçalar proje zamanına çevrilir
            foreach (Track t in input.Doc.Tracks)
            {
                if (!ProjectAnalysis.IsAudible(input.Doc, t)) continue;
                foreach (ClipItem c in t.Clips.OrderBy(x => x.StartMs))
                {
                    if (c.Media != src.Media.Id || c.IsImage) continue;
                    foreach (MusicSection s in st.Sections)
                    {
                        long a = Math.Max(s.StartMs, c.InMs), b = Math.Min(s.EndMs, c.OutMs);
                        if (b <= a) continue;
                        long? ps = ProjectAnalysis.SourceToProjectMs(c, c.Reverse ? b : a), pe = ProjectAnalysis.SourceToProjectMs(c, c.Reverse ? a : b);
                        if (ps.HasValue && pe.HasValue && pe.Value > ps.Value)
                            q.Sections.Add(new MusicSection { StartMs = ps.Value, EndMs = pe.Value, Kind = s.Kind, Energy = s.Energy });
                    }
                    foreach (MusicDrop d in st.Drops)
                    {
                        long? at = ProjectAnalysis.SourceToProjectMs(c, d.AtMs);
                        if (at.HasValue) q.Drops.Add(new MusicDrop { AtMs = at.Value, Strength = d.Strength });
                    }
                }
            }
            q.Sections = q.Sections.OrderBy(s => s.StartMs).ToList();
            q.Drops = q.Drops.OrderBy(d => d.AtMs).ToList();
            return q;
        }

        public static JObject Report(AnalysisInput input, StructureQuery q)
        {
            MediaAnalysis a = q.Source.Analysis;
            var secs = new JArray();
            foreach (MusicSection s in q.Sections)
                secs.Add(new JObject { ["startMs"] = s.StartMs, ["endMs"] = s.EndMs, ["kind"] = s.Kind, ["energy"] = Math.Round(s.Energy, 3) });
            var drops = new JArray();
            foreach (MusicDrop d in q.Drops) drops.Add(new JObject { ["atMs"] = d.AtMs, ["strength"] = Math.Round(d.Strength, 3) });
            var warnings = new JArray(a.Warnings);
            if (q.Sections.Count <= 1) warnings.Add("Belirgin bölüm değişimi bulunamadı (düz ya da kısa parça): tek bölüm.");
            return new JObject
            {
                ["ok"] = true,
                ["source"] = new JObject { ["mediaId"] = q.Source.Media.Id, ["path"] = q.Source.Media.Path },
                ["timeBase"] = input.IsProject ? "project" : "source",
                ["bpm"] = Math.Round(a.Bpm, 1),
                ["sectionCount"] = q.Sections.Count,
                ["dropCount"] = q.Drops.Count,
                ["sections"] = secs,
                ["drops"] = drops,
                ["warnings"] = warnings
            };
        }

        /// <summary>Bölüm başlarına (verse hariç) ve drop anlarına addMarker komutları (tek Batch için). Drop işareti drop'un incelenmiş anındadır.</summary>
        public static JArray MarkerBatch(StructureQuery q)
        {
            var batch = new JArray();
            var items = new List<KeyValuePair<long, string>>();
            foreach (MusicSection s in q.Sections)
            {
                string label = MarkerLabel(s.Kind);
                if (label == null || s.Kind == "drop") continue;
                items.Add(new KeyValuePair<long, string>(s.StartMs, label));
            }
            foreach (MusicDrop d in q.Drops) items.Add(new KeyValuePair<long, string>(d.AtMs, "drop"));
            foreach (KeyValuePair<long, string> it in items.OrderBy(x => x.Key).ThenBy(x => x.Value, StringComparer.Ordinal))
                batch.Add(new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = Math.Max(0, it.Key), ["label"] = it.Value } });
            return batch;
        }

        /// <summary>İşaretleri tek Batch olarak koyar (atomik, tek geri al). Proje girdisi şart.</summary>
        public static CommandResult PlaceMarkers(AnalysisInput input, StructureQuery q, IEffectSource effects, out EditorSession session, out JArray batch)
        {
            session = null;
            batch = new JArray();
            var fail = new CommandResult();
            if (!input.IsProject)
            {
                fail.Errors.Add(new EngineError(ErrorCodes.InvalidValue, "İşaret koymak için proje (.vfxproj) gerekir; verilen tek dosya.", "örn. vfxcli structure proje.vfxproj --add-markers", "input"));
                return fail;
            }
            batch = MarkerBatch(q);
            session = new EditorSession(input.Doc, effects);
            if (batch.Count == 0) return new CommandResult();
            return session.ExecuteBatch(batch);
        }
    }
}
