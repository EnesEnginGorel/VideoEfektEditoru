using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Engine.Analysis;
using MyProject.Engine.Audio.Sfx;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G76 ses efekti komutları: addSfx (tek ses) ve placeSfxOnCuts (niyet: kesme/geçiş/işaret/vuruşa ses).
    /// Her ikisi de temel komutları (addMedia + addClip) AYNI çalışma belgesinde sırayla çalıştırır: tek atomik Batch, TEK geri al adımı.
    /// Ses KODLA üretilir (<see cref="SfxLibrary"/>), önbellek klasörüne WAV yazılır ve medyaya "synth" tarifi eklenir (dosya silinirse yeniden üretilir).
    /// </summary>
    internal static class SfxCommands
    {
        /// <summary>placeSfxOnCuts tek komutta en çok bu kadar ses koyar.</summary>
        public const int MaxPlaced = 200;
        public const int MaxSeed = 16777215;

        // ---------------------------------------------------------------- Şemalar

        internal static JObject AddProps()
        {
            return new JObject
            {
                ["kind"] = S.Str("Ses efekti türü: " + string.Join(", ", SfxLibrary.Codes) + " (açıklamalar ve ayarlar: vfxcli sfx list / listSfx)."),
                ["atMs"] = S.Int("Sesin zaman çizgisinde BAŞLADIĞI an, ms.", 0),
                ["params"] = S.FreeObj("Ayarlar: durationMs, pitch (yarım ton, −12..12), tone (0..1), intensity (0..1), pan (−1..1). Verilmeyenler türün varsayılanı."),
                ["seed"] = S.Int("Tohum: aynı tür + ayar + tohum = aynı ses; farklı tohum = aynı türün başka bir çeşidi. Verilmezse rastgele seçilir ve belgede saklanır.", 1, MaxSeed),
                ["volume"] = S.Num("Klip ses düzeyi çarpanı (1 = olduğu gibi).", 0, 4),
                ["track"] = S.Str("İsteğe bağlı ses izi kimliği. Verilmezse aralığı boş MEVCUT ses izi, yoksa yeni iz açılır.")
            };
        }

        internal static JObject PlaceProps()
        {
            return new JObject
            {
                ["kind"] = S.Str("Ses efekti türü: " + string.Join(", ", SfxLibrary.Codes) + ". whoosh geçişin/kesmenin ORTASINA, impact/bassdrop/shutter/glitch kesme anına, riser/swoosh_rev kesmeden ÖNCE bitecek (süresi kadar önce başlayacak), downlifter kesmede başlayacak şekilde konur."),
                ["on"] = S.Enum("Nereye: cuts = video izlerindeki kesmeler (bitişik klip çiftleri), transitions = geçişler, markers = işaretler, beats = müziğin vuruşları (analiz önbelleğinden).", "cuts", "transitions", "markers", "beats"),
                ["every"] = S.Int("Her n. olaya (1 = hepsi, 2 = bir atla bir…). Varsayılan 1.", 1, 16),
                ["offsetMs"] = S.Int("Her sese eklenen kaydırma, ms (negatif = önce; varsayılan 0).", -5000, 5000),
                ["fromMs"] = S.Int("Yalnız bu andan sonraki olaylar (proje zamanı, ms; varsayılan 0).", 0),
                ["toMs"] = S.Int("Yalnız bu ana kadarki olaylar (proje zamanı, ms; varsayılan sona kadar).", 0),
                ["params"] = S.FreeObj("Ayarlar (addSfx ile aynı)."),
                ["seed"] = S.Int("Başlangıç tohumu (varsayılan 1): i. sese tohum = seed + i verilir, aynı ses tekrar etmez.", 1, MaxSeed),
                ["volume"] = S.Num("Klip ses düzeyi çarpanı.", 0, 4),
                ["track"] = S.Str("İsteğe bağlı ses izi kimliği."),
                ["media"] = S.Str("Yalnız on=beats: hangi medyanın vuruşları (md_N). Verilmezse vuruşu en güvenilir ses.")
            };
        }

        // ---------------------------------------------------------------- Ortak

        private static bool Run(CommandContext c, string name, JObject args, string p)
        {
            CommandDef def = CommandRegistry.Find(name);
            int before = c.Errors.Count;
            ArgsValidator.Validate(args, def.Info.ArgsSchema, p, c.Errors);
            if (c.Errors.Count > before) return false;
            TrackLock.Check(c.Doc, name, args, c.Errors, p);
            if (c.Errors.Count > before) return false;
            def.Apply(c, args, p);
            return c.Errors.Count == before;
        }

        /// <summary>params nesnesini sayı sözlüğüne çevirir (sayı olmayan değer = BAD_TYPE); sonra tür ve aralıkları SfxLibrary doğrular.</summary>
        private static bool ReadParams(CommandContext c, JObject a, string kind, string p, out Dictionary<string, double> prms)
        {
            prms = new Dictionary<string, double>(StringComparer.Ordinal);
            var po = a["params"] as JObject;
            if (po != null)
                foreach (JProperty pp in po.Properties())
                {
                    if (pp.Value.Type != JTokenType.Integer && pp.Value.Type != JTokenType.Float)
                    {
                        c.Err(ErrorCodes.BadType, "'" + pp.Name + "' sayı olmalı, verilen " + pp.Value.ToString(Newtonsoft.Json.Formatting.None) + ".", "ör. {\"" + pp.Name + "\": 0.5}", p + ".params." + pp.Name);
                        return false;
                    }
                    prms[pp.Name] = Suggest.ToDouble(pp.Value);
                }
            EngineError bad = SfxLibrary.Validate(kind, prms, p);
            if (bad != null) { c.Errors.Add(bad); return false; }
            return true;
        }

        /// <summary>Sesi üretir (önbelleğe WAV), medyayı havuza koyar (aynı tarifli medya varsa onu kullanır) ve klibi ses izine koyar. Başarısızsa hata yazılmıştır.</summary>
        private static bool Place(CommandContext c, string kind, Dictionary<string, double> prms, int seed, long startMs, JToken volume, JToken track, string p, out string clipId)
        {
            clipId = null;
            string error;
            string path = SfxFiles.Ensure(kind, prms, seed, out error);
            if (path == null)
            {
                c.Err(ErrorCodes.RenderFailed, error, "önbellek klasörü yazılabilir mi kontrol edin: " + SfxFiles.CacheDirectory, p);
                return false;
            }
            var spec = new SynthSpec { Kind = kind, Seed = seed, Params = SfxLibrary.Resolve(kind, prms) };
            MediaRef media = c.Doc.MediaPool.FirstOrDefault(m => m.Kind == MediaRef.AudioKind && m.Synth != null && m.Synth.SameAs(spec) && m.Path == path);
            if (media == null)
            {
                var ma = new JObject { ["path"] = path, ["kind"] = MediaRef.AudioKind, ["durationMs"] = (long)spec.Params["durationMs"] };
                if (!Run(c, "addMedia", ma, p)) return false;
                media = c.Doc.FindMedia(c.Created[c.Created.Count - 1]);
                media.Synth = spec;
            }
            var ca = new JObject { ["media"] = media.Id, ["startMs"] = startMs };
            if (track != null) ca["track"] = track.DeepClone();
            if (!Run(c, "addClip", ca, p)) return false;
            clipId = c.Created[c.Created.Count - 1];
            if (volume != null)
            {
                ClipItem clip = c.Doc.FindClip(clipId);
                if (clip != null) clip.Volume = Suggest.ToDouble(volume);
            }
            return true;
        }

        private static string Sec(long ms)
        {
            return (ms / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture).Replace('.', ',');
        }

        // ---------------------------------------------------------------- addSfx

        public static void AddSfx(CommandContext c, JObject a, string p)
        {
            string kind = (string)a["kind"];
            Dictionary<string, double> prms;
            if (SfxLibrary.Validate(kind, null, p) != null) { c.Errors.Add(SfxLibrary.Validate(kind, null, p)); return; }
            if (!ReadParams(c, a, kind, p, out prms)) return;
            int seed = a["seed"] != null ? (int)CommandContext.Long(a, "seed") : c.Rng.Next(1, MaxSeed + 1);
            string clipId;
            if (!Place(c, kind, prms, seed, CommandContext.Long(a, "atMs"), a["volume"], a["track"], p, out clipId)) return;
            c.HistorySummary = SfxLibrary.Find(kind).Name + " " + Sec(CommandContext.Long(a, "atMs")) + " sn'de";
        }

        // ---------------------------------------------------------------- placeSfxOnCuts

        private struct Occasion
        {
            public long CutMs;   // kesme / işaret / vuruş anı
            public long MidMs;   // geçişin ortası (diğerlerinde CutMs ile aynı)
        }

        public static void PlaceSfxOnCuts(CommandContext c, JObject a, string p)
        {
            string kind = (string)a["kind"];
            EngineError badKind = SfxLibrary.Validate(kind, null, p);
            if (badKind != null) { c.Errors.Add(badKind); return; }
            Dictionary<string, double> prms;
            if (!ReadParams(c, a, kind, p, out prms)) return;
            SfxKind k = SfxLibrary.Find(kind);
            string on = (string)a["on"];
            int every = a["every"] != null ? (int)CommandContext.Long(a, "every") : 1;
            long offset = a["offsetMs"] != null ? CommandContext.Long(a, "offsetMs") : 0;
            long from = a["fromMs"] != null ? CommandContext.Long(a, "fromMs") : 0;
            long to = a["toMs"] != null ? CommandContext.Long(a, "toMs") : long.MaxValue;
            int baseSeed = a["seed"] != null ? (int)CommandContext.Long(a, "seed") : 1;

            var all = new List<Occasion>();
            switch (on)
            {
                case "cuts":
                    foreach (Track t in c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind))
                        foreach (var pair in TransitionRules.Cuts(t))
                            all.Add(new Occasion { CutMs = pair.Value.StartMs, MidMs = pair.Value.StartMs });
                    break;
                case "transitions":
                    foreach (Track t in c.Doc.Tracks)
                        foreach (TransitionWindow w in TransitionRules.Windows(t))
                            all.Add(new Occasion { CutMs = w.CutMs, MidMs = (w.StartMs + w.EndMs) / 2 });
                    break;
                case "markers":
                    foreach (Marker m in c.Doc.Markers) all.Add(new Occasion { CutMs = m.AtMs, MidMs = m.AtMs });
                    break;
                default:   // beats
                    if (!CollectBeats(c, a, p, all)) return;
                    break;
            }
            // aynı anda birden çok iz kesilmiş olabilir: aynı an bir kez
            List<Occasion> chosen = all.GroupBy(o => o.CutMs).Select(g => g.First()).OrderBy(o => o.CutMs)
                .Where(o => o.CutMs >= from && o.CutMs <= to).ToList();
            if (every > 1) chosen = chosen.Where((o, i) => i % every == 0).ToList();
            if (chosen.Count == 0)
            {
                c.Warnings.Add("Seçilen " + OnName(on) + " yok (projede hiç yok ya da fromMs/toMs/every hepsini dışarıda bıraktı); proje değişmedi.");
                c.NoChange = true;
                return;
            }
            if (chosen.Count > MaxPlaced)
            {
                c.Err(ErrorCodes.OutOfRange, chosen.Count + " " + OnName(on) + " seçildi; tek komutta en çok " + MaxPlaced + " ses konur.",
                    "every 2 ya da 4 deneyin; fromMs/toMs ile aralığı daraltın", p + ".every");
                return;
            }

            int dur = SfxLibrary.DurationMsOf(kind, prms);
            int placed = 0, skipped = 0;
            for (int i = 0; i < chosen.Count; i++)
            {
                long start;
                switch (k.Placement)
                {
                    case SfxKind.PlaceCentered: start = chosen[i].MidMs - dur / 2; break;
                    case SfxKind.PlaceEndsAtCut: start = chosen[i].CutMs - dur; break;
                    default: start = chosen[i].CutMs; break;
                }
                start += offset;
                if (start < 0) { skipped++; continue; }
                int seed = (int)((baseSeed - 1 + (long)i) % MaxSeed) + 1;   // seed + i, 1..MaxSeed içinde kalır
                string clipId;
                if (!Place(c, kind, prms, seed, start, a["volume"], a["track"], p, out clipId)) return;
                placed++;
            }
            if (skipped > 0) c.Warnings.Add(skipped + " ses atlandı: başlangıcı 0'dan önce kalıyor (" + k.Code + " " + dur + " ms sürüyor; kesme çok başta). offsetMs ile kaydırın ya da süreyi kısaltın.");
            if (placed == 0) { c.Warnings.Add("Hiçbir ses konmadı; proje değişmedi."); c.NoChange = true; return; }
            c.HistorySummary = placed + " " + k.Code;
        }

        private static string OnName(string on)
        {
            switch (on)
            {
                case "cuts": return "kesme";
                case "transitions": return "geçiş";
                case "markers": return "işaret";
                default: return "vuruş";
            }
        }

        private static bool CollectBeats(CommandContext c, JObject a, string p, List<Occasion> into)
        {
            var cached = AnalysisAccess.Cached(c.Doc);
            string why;
            AnalyzedMedia src = AnalysisAccess.PickSource(cached, a["media"] != null ? (string)a["media"] : null, true, out why);
            if (src == null)
            {
                bool missing = why == AnalysisAccess.MissingMessage;
                c.Err(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHint, a["media"] != null ? p + ".media" : p);
                return false;
            }
            if (src.Analysis.Confidence < 0.3)
            {
                c.Err(AnalysisReports.LowConfidenceCode,
                    "Vuruş güveni düşük (" + src.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + " < 0.30): bu sesin düzenli vuruşu yok ya da belirsiz.",
                    "sesi kontrol edin; vuruş yerine on=cuts ya da markers kullanın", p + ".on");
                return false;
            }
            foreach (ProjectBeat b in BeatPlacement.Select(ProjectAnalysis.BeatsInProject(c.Doc, src), new BeatPlacement.Filter { Every = 1 }))
                into.Add(new Occasion { CutMs = b.AtMs, MidMs = b.AtMs });
            return true;
        }
    }
}
