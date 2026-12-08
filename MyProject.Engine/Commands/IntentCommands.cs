using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>G69: placeTransitionsOnBeats sınırları (arayüz iletişim kutusu da aynı sayıları kullanır).</summary>
    public static class BeatCutLimits
    {
        /// <summary>Tek komutta en çok bu kadar vuruş kesilir.</summary>
        public const int MaxCuts = 200;
        /// <summary>Bölmeden doğan parça bundan kısa olmaz; vuruşa bu kadar yakın hazır kesme varsa o kullanılır.</summary>
        public const long MinPieceMs = 100;
        public static readonly int[] EveryValues = { 1, 2, 4, 8 };
    }

    /// <summary>
    /// G46 niyet komutları: "her vuruşa flaş koy", "klipleri vuruşa oturt", "sessiz yerleri kes", "Reels'e hazırla".
    /// Bir NİYET, temel komutların (addEffect, placePack, moveClip, setItem, splitAt, removeItem, setCanvas, fitClip) SIRAYLA çalıştırılmasıdır;
    /// mantık burada kopyalanmaz, temel komutların kendi gövdeleri aynı çalışma belgesinde çağrılır (<see cref="Run"/>). Komut bir bütün olarak
    /// atomiktir ve EditorSession'da TEK geri alma adımıdır (bir şey hata verirse belge hiç değişmez).
    /// Analiz (vuruş/sessizlik) komut içinde ffmpeg ÇALIŞTIRILARAK alınmaz: analysis.json önbelleğinden okunur; yoksa anlaşılır hata ("önce analiz").
    /// </summary>
    internal static class IntentCommands
    {
        public const int MaxPlaced = IntentLimits.MaxPlaced;
        public const long DefaultOffsetMs = -40;

        // ---------------------------------------------------------------- Temel komutları aynı belgede çağırma

        /// <summary>Temel komutu doğrular (şema + iz kilidi) ve gövdesini çağıranın çalışma belgesinde çalıştırır. Hata varsa c.Errors'a yazılır ve false döner.</summary>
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

        /// <summary>Run gibi ama hata komutu düşürmez: neden metni döner (hizalama/sığdırmada "bu öğe yapılamadı" uyarısı için).</summary>
        private static bool TryRun(CommandContext c, string name, JObject args, string p, out string why)
        {
            var sub = new CommandContext { Doc = c.Doc, Effects = c.Effects, Rng = c.Rng, Errors = new List<EngineError>(), Warnings = c.Warnings, Created = c.Created };
            bool ok = Run(sub, name, args, p);
            why = ok ? null : sub.Errors[0].Message;
            return ok;
        }

        /// <summary>
        /// Geçmiş satırı için kısa not ("32 efekt"). G67: açık yol: not komut bağlamına yazılır, EditorSession onu CommandResult.HistorySummary'den alıp
        /// "placeOnBeats · 32 efekt" etiketini kurar (eskiden args["id"] yuvasına yazılırdı; çağıranın argümanları artık değişmez).
        /// </summary>
        private static void Note(CommandContext c, string text)
        {
            c.HistorySummary = text;
        }

        private static bool Bool(JObject a, string name, bool dflt)
        {
            return a[name] == null ? dflt : (bool)((JValue)a[name]).Value;
        }

        // ---------------------------------------------------------------- Şemalar

        internal static JObject PlaceProps()
        {
            return new JObject
            {
                ["effect"] = S.Str("Her vuruşa konacak efektin kodu (ör. \"flash\", \"shake\"). effect, pack ve preset'ten tam biri verilir."),
                ["pack"] = S.FreeObj("Her vuruşa yerleştirilecek paket (satır içi): {\"label\":\"ad\", \"items\":[{\"effect\":\"flash\",\"offsetMs\":0}, ...]} — placePack'in items biçimi; offsetMs vuruş anına göredir."),
                ["preset"] = S.FreeObj("Her vuruşa konacak hazır ayarlı efekt (satır içi): addEffect alanları (effect zorunlu; params, envelope, intensity, mix, label…). Kitaplıktaki preset'in JSON'u buraya verilir."),
                ["every"] = S.Int("Hangi vuruşlar: 1 = her vuruş (varsayılan), 2 = her ikinci, 4 = her dördüncü (ölçü başı). İlk ölçü başından (downbeat) başlayarak sayılır.", 1, 4),
                ["accentsOnly"] = new JObject { ["type"] = "boolean", ["description"] = "true: yalnız vurgulu (accent) vuruşlar." },
                ["minStrength"] = S.Num("Vuruş gücü alt sınırı, 0..1 (varsayılan 0 = hepsi).", 0, 1),
                ["offsetMs"] = S.Int("Efekt vuruş anından bu kadar ms SONRA başlar; negatif = önce (varsayılan -40: darbenin tepesi vuruşa denk gelsin).", -5000, 5000),
                ["fromMs"] = S.Int("Yalnız bu andan sonraki vuruşlar (proje zamanı, ms; varsayılan 0).", 0),
                ["toMs"] = S.Int("Yalnız bu ana kadarki vuruşlar (proje zamanı, ms; varsayılan sona kadar).", 0),
                ["media"] = S.Str("Hangi medyanın vuruşları (md_N). Verilmezse zaman çizgisinde en çok yer kaplayan, vuruşu güvenilir ses."),
                ["params"] = S.FreeObj("Efekt parametreleri (addEffect'teki params ile aynı; preset ile birlikte verilirse preset'inkilerin üstüne yazar)."),
                ["envelope"] = S.FreeObj("Zarf (addEffect'teki envelope ile aynı)."),
                ["intensity"] = S.Num("Genel şiddet çarpanı, 0..4 (varsayılan 1).", 0, 4),
                ["mix"] = S.Num("Orijinalle karışım, 0..1.", 0, 1),
                ["label"] = S.Str("İsteğe bağlı kısa ad."),
                ["intensityByStrength"] = new JObject { ["type"] = "boolean", ["description"] = "true: şiddet vuruş gücüne göre değişir: şiddet × (0,4 + 0,6 × güç). Zayıf vuruş %40, en güçlüsü %100." },
                ["minConfidence"] = S.Num("Vuruş güveni bundan düşükse hata (0..1, varsayılan 0,3; 0 = denetimi kapat).", 0, 1)
            };
        }

        internal static JObject AlignProps()
        {
            return new JObject
            {
                ["ids"] = S.Arr(S.Str("Klip, yazı ya da efekt öğesi kimliği."), "Hizalanacak öğeler (ids ya da track'ten biri).", 1),
                ["track"] = S.Str("İzin TÜM öğeleri hizalanır (iz kimliği, ör. \"trk_2\"). ids ile birlikte verilmez."),
                ["edge"] = S.Enum("start = öğenin BAŞI vuruşa oturur; end = öğenin SONU vuruşa oturur. Öğe uzunluğu değişmez, öğe kayar.", "start", "end"),
                ["maxShiftMs"] = S.Int("En çok kaç ms kaydırılsın (varsayılan 150). En yakın vuruş daha uzaktaysa öğe yerinde kalır ve uyarı yazılır.", 1, 5000),
                ["media"] = S.Str("Hangi medyanın vuruşları (md_N); verilmezse otomatik.")
            };
        }

        internal static JObject CutProps()
        {
            return new JObject
            {
                ["clip"] = S.Str("Yalnız bu klibin sessizlikleri (cl_N). clip ya da media verilir; ikisi de yoksa en çok yer kaplayan ses."),
                ["media"] = S.Str("Bu medyanın bütün klipleri (md_N)."),
                ["thresholdDb"] = S.Num("Sessizlik eşiği, dBFS (varsayılan -35; daha küçük = daha sessiz sayılır). -90..-5.", -90, -5),
                ["minMs"] = S.Int("En az bu kadar süren sessizlik kesilir (varsayılan 400). 50..600000.", 50, 600000),
                ["paddingMs"] = S.Int("Sessizliğin iki ucunda bırakılacak pay, ms (varsayılan 120; konuşmanın başı/sonu yutulmasın). 0..2000.", 0, 2000),
                ["ripple"] = new JObject { ["type"] = "boolean", ["description"] = "true (varsayılan): kesilen boşluk kapanır, aynı izde sonraki klipler sola kayar. false: boşluk kalır." },
                ["dryRun"] = new JObject { ["type"] = "boolean", ["description"] = "true: HİÇBİR değişiklik yapmaz, kesilecek aralıkları uyarı olarak listeler (uygulamadan önce kontrol için)." }
            };
        }

        internal static JObject PlatformProps()
        {
            return new JObject
            {
                ["preset"] = S.Enum("reels (Instagram Reels, 9:16) | tiktok (9:16) | shorts (YouTube Shorts, 9:16) | youtube (16:9) | square (1:1) | portrait45 (4:5).", PlatformTable.Names.ToArray()),
                ["fit"] = S.Enum("Klipler tuvale nasıl oturtulsun: none = dokunma (varsayılan) | fill = tuvali doldur (taşan kısım kesilir) | fit = sığdır (kenarlarda boşluk kalabilir).", "none", "fill", "fit")
            };
        }

        // ---------------------------------------------------------------- placeOnBeats

        public static void PlaceOnBeats(CommandContext c, JObject a, string p)
        {
            int modes = (a["effect"] != null ? 1 : 0) + (a["pack"] != null ? 1 : 0) + (a["preset"] != null ? 1 : 0);
            if (modes != 1)
            {
                c.Err(modes == 0 ? ErrorCodes.MissingArg : ErrorCodes.InvalidValue,
                    modes == 0 ? "'placeOnBeats' için 'effect', 'pack' ya da 'preset'ten biri gerekir." : "'effect', 'pack' ve 'preset'ten yalnız BİRİ verilir.",
                    "örn. {\"effect\":\"flash\",\"every\":2}", p);
                return;
            }
            int every = a["every"] != null ? (int)CommandContext.Long(a, "every") : 1;
            if (every == 3)
            {
                c.Err(ErrorCodes.InvalidValue, "'every' 1, 2 ya da 4 olmalı, verilen 3.", "bunu mu demek istediniz: 2 (her ikinci vuruş) ya da 4 (her dördüncü / ölçü başı)?", p + ".every");
                return;
            }
            long offset = a["offsetMs"] != null ? CommandContext.Long(a, "offsetMs") : DefaultOffsetMs;
            long from = a["fromMs"] != null ? CommandContext.Long(a, "fromMs") : 0;
            long to = a["toMs"] != null ? CommandContext.Long(a, "toMs") : long.MaxValue;
            if (to <= from)
            {
                c.Err(ErrorCodes.OutOfRange, "'toMs' (" + to + ") 'fromMs'ten (" + from + ") büyük olmalı.", "örn. fromMs 0, toMs 10000", p + ".toMs");
                return;
            }
            bool pack = a["pack"] != null;

            // 1) Şablon: her vuruşta (startMs/atMs hariç) aynı argümanlar
            JObject template = null, packTemplate = null;
            if (pack)
            {
                packTemplate = (JObject)((JObject)a["pack"]).DeepClone();
                if (packTemplate["items"] == null)
                {
                    c.Err(ErrorCodes.MissingArg, "'pack' içinde 'items' dizisi gerekir.", "örn. {\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":50}]}", p + ".pack");
                    return;
                }
            }
            else
            {
                template = a["preset"] != null ? (JObject)((JObject)a["preset"]).DeepClone() : new JObject { ["effect"] = a["effect"].DeepClone() };
                template.Remove("startMs");
                if (template["effect"] == null)
                {
                    c.Err(ErrorCodes.MissingArg, "'preset' içinde 'effect' (efekt kodu) gerekir.", "örn. {\"effect\":\"flash\",\"params\":{...}}", p + ".preset");
                    return;
                }
                foreach (string name in new[] { "envelope", "intensity", "mix", "label" })
                    if (a[name] != null) template[name] = a[name].DeepClone();
                if (a["params"] != null)
                {
                    var merged = template["params"] as JObject ?? new JObject();
                    foreach (JProperty prop in ((JObject)a["params"]).Properties()) merged[prop.Name] = prop.Value.DeepClone();
                    template["params"] = merged;
                }
            }

            // 2) Deneme: şablonu (kopya belgede) bir kez koy: hatalar (bilinmeyen efekt/parametre…) hemen yazılır ve efektin süresi öğrenilir
            long windowMs = 1;
            {
                ProjectDocument probe = c.Doc.Clone();
                var pc = new CommandContext { Doc = probe, Effects = c.Effects, Rng = new Random(1), Errors = c.Errors, Warnings = new List<string>(), Created = new List<string>() };
                int errsBefore = c.Errors.Count;
                if (pack)
                {
                    var pa = new JObject { ["atMs"] = 0, ["items"] = packTemplate["items"].DeepClone() };
                    if (packTemplate["label"] != null) pa["label"] = packTemplate["label"].DeepClone();
                    Run(pc, "placePack", pa, p + ".pack");
                }
                else
                {
                    var ta = (JObject)template.DeepClone();
                    ta["startMs"] = 0;
                    if (Run(pc, "addEffect", ta, p)) windowMs = Math.Max(1, probe.AllItems().Last().Envelope.TotalMs);
                }
                if (c.Errors.Count > errsBefore) return;
            }

            // 3) Vuruşlar
            var all = AnalysisAccess.Cached(c.Doc);
            string why;
            AnalyzedMedia src = AnalysisAccess.PickSource(all, a["media"] != null ? (string)a["media"] : null, true, out why);
            if (src == null)
            {
                bool missing = why == AnalysisAccess.MissingMessage;
                c.Err(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHint, a["media"] != null ? p + ".media" : p);
                return;
            }
            double minConf = a["minConfidence"] != null ? CommandContext.Double(a, "minConfidence") : 0.3;
            if (src.Analysis.Confidence < minConf)
            {
                c.Err(AnalysisReports.LowConfidenceCode,
                    "Vuruş güveni düşük (" + src.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + " < " + minConf.ToString("0.00", CultureInfo.InvariantCulture)
                    + "): bu sesin düzenli vuruşu yok ya da belirsiz; bu vuruşlara efekt koymak müzikle uyumsuz çıkar.",
                    "sesi kontrol edin (vuruş var mı?); yine de koymak için minConfidence 0 verin", p + ".minConfidence");
                return;
            }
            List<ProjectBeat> beats = ProjectAnalysis.BeatsInProject(c.Doc, src);
            var filter = new BeatPlacement.Filter { Every = every, MinStrength = a["minStrength"] != null ? CommandContext.Double(a, "minStrength") : 0, AccentsOnly = Bool(a, "accentsOnly", false) };
            List<ProjectBeat> chosen = BeatPlacement.Select(beats, filter).Where(b => b.AtMs >= from && b.AtMs <= to).ToList();
            if (chosen.Count == 0)
            {
                c.Warnings.Add("Seçilen vuruş yok (filtreler çok sıkı, aralıkta vuruş yok ya da ses vuruşsuz); proje değişmedi.");
                return;
            }
            if (chosen.Count > MaxPlaced)
            {
                c.Err(ErrorCodes.OutOfRange, chosen.Count + " vuruş seçildi; tek komutta en çok " + MaxPlaced + " öğe konur.",
                    (every < 4 ? "every " + (every == 1 ? 2 : 4) + " deneyin, " : "") + "fromMs/toMs ile aralığı daraltın ya da minStrength/accentsOnly ile yalnız güçlü vuruşları seçin", p + ".every");
                return;
            }

            // 4) Koyma: aynı efektin ZATEN orada olduğu vuruşlar atlanır (komutu ikinci kez çalıştırınca çift efekt çıkmasın)
            MediaRef media = c.Doc.Media;
            long limit = media == null ? long.MaxValue : media.DurationMs;
            var existing = pack ? new List<EffectItem>() : c.Doc.AllItems().Where(e => e.Effect == (string)template["effect"]).ToList();
            bool byStrength = Bool(a, "intensityByStrength", false);
            int placed = 0, skippedConflict = 0, skippedOutside = 0;
            foreach (ProjectBeat b in chosen)
            {
                long start = Math.Max(0, b.AtMs + offset);
                if (start >= limit) { skippedOutside++; continue; }
                if (existing.Any(e => start < e.StartMs + e.Envelope.TotalMs && e.StartMs < start + windowMs)) { skippedConflict++; continue; }
                double factor = 0.4 + 0.6 * Math.Max(0, Math.Min(1, b.Strength));
                if (pack)
                {
                    var pa = new JObject { ["atMs"] = start, ["items"] = packTemplate["items"].DeepClone() };
                    if (packTemplate["label"] != null) pa["label"] = packTemplate["label"].DeepClone();
                    if (byStrength)
                        foreach (JObject item in (JArray)pa["items"])
                            item["intensity"] = Math.Round(Math.Min(4, (item["intensity"] != null ? (double)item["intensity"] : 1.0) * factor), 3);
                    if (!Run(c, "placePack", pa, p + ".pack")) return;
                }
                else
                {
                    var ea = (JObject)template.DeepClone();
                    ea["startMs"] = start;
                    if (byStrength) ea["intensity"] = Math.Round(Math.Min(4, (template["intensity"] != null ? (double)template["intensity"] : 1.0) * factor), 3);
                    if (!Run(c, "addEffect", ea, p)) return;
                }
                placed++;
            }
            if (skippedConflict > 0) c.Warnings.Add(skippedConflict + " vuruş atlandı: aynı efekt zaten orada (üst üste binerdi).");
            if (skippedOutside > 0) c.Warnings.Add(skippedOutside + " vuruş atlandı: video süresinin (" + limit + " ms) dışında.");
            if (src.Analysis.Confidence < 0.5) c.Warnings.Add("Vuruş güveni orta/düşük (" + src.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + "): vuruşlar tahmindir; sonucu dinleyerek kontrol edin.");
            if (placed == 0) { c.Warnings.Add("Hiçbir öğe konmadı; proje değişmedi."); return; }
            Note(c, placed + (pack ? " paket" : " efekt"));
        }

        // ---------------------------------------------------------------- alignToBeats

        private sealed class Target
        {
            public string Id;
            public long Start;
            public long Length;
            public bool IsEffect;
        }

        public static void AlignToBeats(CommandContext c, JObject a, string p)
        {
            bool hasIds = a["ids"] != null, hasTrack = a["track"] != null;
            if (hasIds == hasTrack)
            {
                c.Err(hasIds ? ErrorCodes.InvalidValue : ErrorCodes.MissingArg, hasIds ? "'ids' ile 'track' birlikte verilmez." : "'alignToBeats' için 'ids' ya da 'track' gerekir.",
                    "örn. {\"ids\":[\"cl_1\",\"cl_2\"],\"edge\":\"start\"} ya da {\"track\":\"trk_2\"}", p);
                return;
            }
            bool end = a["edge"] != null && (string)a["edge"] == "end";
            long maxShift = a["maxShiftMs"] != null ? CommandContext.Long(a, "maxShiftMs") : 150;

            // Hedefler
            var targets = new List<Target>();
            if (hasIds)
            {
                var ids = (JArray)a["ids"];
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = (string)ids[i];
                    Target t = Resolve(c.Doc, id);
                    if (t == null)
                    {
                        c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli klip, yazı ya da efekt öğesi bulunamadı.",
                            Suggest.Hint(id, AllMovableIds(c.Doc), "taşınabilir öğeler"), p + ".ids[" + i + "]");
                        return;
                    }
                    if (!targets.Any(x => x.Id == t.Id)) targets.Add(t);
                }
            }
            else
            {
                string trackId = (string)a["track"];
                Track tr = c.Doc.FindTrack(trackId);
                if (tr == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + trackId + "' kimlikli iz bulunamadı.", Suggest.Hint(trackId, c.Doc.Tracks.Select(x => x.Id), "izler"), p + ".track");
                    return;
                }
                foreach (ClipItem x in tr.Clips) targets.Add(new Target { Id = x.Id, Start = x.StartMs, Length = Timeline.ClipLengthMs(x) });
                foreach (TextItem x in tr.Texts) targets.Add(new Target { Id = x.Id, Start = x.StartMs, Length = x.DurationMs });
                foreach (EffectItem x in tr.Items) targets.Add(new Target { Id = x.Id, Start = x.StartMs, Length = x.Envelope.TotalMs, IsEffect = true });
                if (targets.Count == 0) { c.Warnings.Add("'" + trackId + "' izinde öğe yok; proje değişmedi."); return; }
            }

            var all = AnalysisAccess.Cached(c.Doc);
            string why;
            AnalyzedMedia src = AnalysisAccess.PickSource(all, a["media"] != null ? (string)a["media"] : null, true, out why);
            if (src == null)
            {
                bool missing = why == AnalysisAccess.MissingMessage;
                c.Err(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHint, a["media"] != null ? p + ".media" : p);
                return;
            }
            List<long> beatTimes = BeatSnap.Times(ProjectAnalysis.BeatsInProject(c.Doc, src));
            if (beatTimes.Count == 0) { c.Err(ErrorCodes.NotFound, "Seçilen ses için zaman çizgisinde vuruş bulunamadı.", "ses klibinin zaman çizgisinde olduğundan emin olun; vfxcli beats ile vuruşlara bakın", p); return; }

            // Kayma hesapla; uzak olanlar uyarı
            var pending = new List<KeyValuePair<Target, long>>();   // hedef + yeni başlangıç
            int already = 0;
            foreach (Target t in targets)
            {
                long edge = end ? t.Start + t.Length : t.Start;
                long beat = BeatSnap.Nearest(beatTimes, edge).Value;
                long shift = beat - edge;
                if (shift == 0) { already++; continue; }
                if (Math.Abs(shift) > maxShift)
                {
                    c.Warnings.Add("'" + t.Id + "' yerinde kaldı: en yakın vuruş " + Math.Abs(shift) + " ms uzakta (en çok " + maxShift + " ms kaydırılır; maxShiftMs ile artırabilirsiniz).");
                    continue;
                }
                long ns = t.Start + shift;
                if (ns < 0) { c.Warnings.Add("'" + t.Id + "' yerinde kaldı: vuruşa kaydırınca zaman çizgisinin başından (0 ms) önce kalırdı."); continue; }
                pending.Add(new KeyValuePair<Target, long>(t, ns));
            }

            // Taşıma: komşu klipler birbirinin yerine geçebileceği için, yer açılana kadar birkaç tur denenir
            int moved = 0;
            var reasons = new Dictionary<string, string>();
            bool progress = true;
            while (pending.Count > 0 && progress)
            {
                progress = false;
                foreach (KeyValuePair<Target, long> kv in pending.ToList())
                {
                    var args = new JObject { ["id"] = kv.Key.Id, ["startMs"] = kv.Value };
                    string reason;
                    if (TryRun(c, kv.Key.IsEffect ? "setItem" : "moveClip", args, p, out reason))
                    {
                        pending.Remove(kv);
                        moved++;
                        progress = true;
                    }
                    else reasons[kv.Key.Id] = reason;
                }
            }
            foreach (KeyValuePair<Target, long> kv in pending)
                c.Warnings.Add("'" + kv.Key.Id + "' yerinde kaldı: " + (reasons.ContainsKey(kv.Key.Id) ? reasons[kv.Key.Id] : "taşınamadı"));
            if (already > 0 && moved == 0 && pending.Count == 0) c.Warnings.Add("Öğeler zaten vuruşlarda; bir şey değişmedi.");
            if (moved > 0) Note(c, moved + " öğe vuruşa hizalandı");
        }

        // ---------------------------------------------------------------- snapCutsToBeats (G77)

        internal static JObject SnapCutProps()
        {
            return new JObject
            {
                ["track"] = S.Str("Hizalanacak video izi (iz kimliği, ör. \"trk_2\"). Verilmezse ids'in izleri; ikisi de yoksa kilitsiz TÜM video izleri."),
                ["ids"] = S.Arr(S.Str("GİREN klip kimliği: kesme = bu klibin başladığı an (solundaki klibin bittiği an)."), "Yalnız bu kesmeler hizalanır.", 1),
                ["maxShiftMs"] = S.Int("Bir kesme en çok kaç ms kaydırılsın (varsayılan 120). En yakın vuruş daha uzaktaysa kesme yerinde kalır ve uyarı yazılır.", 1, 5000),
                ["media"] = S.Str("Hangi medyanın vuruşları (md_N); verilmezse otomatik.")
            };
        }

        /// <summary>
        /// Bir video izindeki her KESMEYİ (bitişik iki klibin sınırı) en yakın vuruşa taşır. Gözle: iki klibin arasındaki dikişi zaman çizgisinde vuruş çizgisine
        /// "yapıştırmak" gibi; soldaki klip dikişe kadar uzar/kısalır, sağdaki klip aynı kadar kısalır/uzar → izde boşluk ya da bindirme oluşmaz, toplam süre aynı kalır.
        /// Hız çarpanı varsa kaynaktaki kayma = proje kayması × hız. Kaynakta tutamak (kullanılmamış malzeme) yetmiyorsa o kesme taşınmaz + uyarı.
        /// Kesmeye bağlı geçiş klip kimliğine bağlıdır: kesmeyle birlikte kayar (komşuluk korunur, geçiş silinmez).
        /// </summary>
        public static void SnapCutsToBeats(CommandContext c, JObject a, string p)
        {
            long maxShift = a["maxShiftMs"] != null ? CommandContext.Long(a, "maxShiftMs") : 120;
            bool explicitScope = a["track"] != null || a["ids"] != null;

            // Hangi izler, hangi kesmeler
            var tracks = new List<Track>();
            var incoming = a["ids"] != null ? new HashSet<string>(StringComparer.Ordinal) : null;
            if (a["track"] != null)
            {
                string trackId = (string)a["track"];
                Track tr = c.Doc.FindTrack(trackId);
                if (tr == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + trackId + "' kimlikli iz bulunamadı.", Suggest.Hint(trackId, c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind).Select(x => x.Id), "video izleri"), p + ".track");
                    return;
                }
                if (tr.Kind != ProjectDocument.VideoKind)
                {
                    c.Err(ErrorCodes.InvalidValue, "'" + trackId + "' bir " + tr.Kind + " izi; kesmeler video izinde hizalanır.", "bir video izi verin: " + string.Join(", ", c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind).Select(x => x.Id)), p + ".track");
                    return;
                }
                tracks.Add(tr);
            }
            if (a["ids"] != null)
            {
                var ids = (JArray)a["ids"];
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = (string)ids[i];
                    Track owner = c.Doc.Tracks.FirstOrDefault(x => x.Clips.Any(k => k.Id == id));
                    if (owner == null)
                    {
                        c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli klip bulunamadı.", Suggest.Hint(id, c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind).SelectMany(x => x.Clips.Select(k => k.Id)), "video klipleri"), p + ".ids[" + i + "]");
                        return;
                    }
                    if (a["track"] != null && !tracks.Contains(owner))
                    {
                        c.Err(ErrorCodes.InvalidValue, "'" + id + "' klibi '" + (string)a["track"] + "' izinde değil ('" + owner.Id + "' izinde).", "'track' vermeyin ya da klibin izini verin", p + ".ids[" + i + "]");
                        return;
                    }
                    if (owner.Kind != ProjectDocument.VideoKind)
                    {
                        c.Err(ErrorCodes.InvalidValue, "'" + id + "' bir " + owner.Kind + " klibi; kesmeler video izinde hizalanır.", "video klibi kimliği verin", p + ".ids[" + i + "]");
                        return;
                    }
                    if (!tracks.Contains(owner)) tracks.Add(owner);
                    incoming.Add(id);
                }
            }
            if (!explicitScope)
            {
                foreach (Track tr in c.Doc.Tracks.Where(x => x.Kind == ProjectDocument.VideoKind))
                {
                    if (tr.Locked) { c.Warnings.Add("'" + tr.Id + "' izi kilitli: kesmelerine dokunulmadı."); continue; }
                    tracks.Add(tr);
                }
                if (tracks.Count == 0) { c.Warnings.Add("Kilitsiz video izi yok; proje değişmedi."); return; }
            }
            foreach (Track tr in tracks)
                if (tr.Locked)
                {
                    c.Err(ErrorCodes.TrackLocked, "'" + tr.Id + "' izi kilitli: 'snapCutsToBeats' onu değiştiremez.",
                        "önce kilidi açın: {\"command\":\"setTrack\",\"args\":{\"id\":\"" + tr.Id + "\",\"locked\":false}}", p);
                    return;
                }

            var all = AnalysisAccess.Cached(c.Doc);
            string why;
            AnalyzedMedia src = AnalysisAccess.PickSource(all, a["media"] != null ? (string)a["media"] : null, true, out why);
            if (src == null)
            {
                bool missing = why == AnalysisAccess.MissingMessage;
                c.Err(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHint, a["media"] != null ? p + ".media" : p);
                return;
            }
            List<long> beatTimes = BeatSnap.Times(ProjectAnalysis.BeatsInProject(c.Doc, src));
            if (beatTimes.Count == 0) { c.Err(ErrorCodes.NotFound, "Seçilen ses için zaman çizgisinde vuruş bulunamadı.", "ses klibinin zaman çizgisinde olduğundan emin olun; vfxcli beats ile vuruşlara bakın", p); return; }

            int seen = 0, moved = 0, already = 0;
            foreach (Track tr in tracks)
            {
                foreach (KeyValuePair<ClipItem, ClipItem> cut in TransitionRules.Cuts(tr))   // zamana göre; soldaki → sağdaki
                {
                    ClipItem left = cut.Key, right = cut.Value;
                    if (incoming != null && !incoming.Contains(right.Id)) continue;
                    seen++;
                    long at = right.StartMs;
                    long beat = BeatSnap.Nearest(beatTimes, at).Value;
                    long shift = beat - at;
                    if (shift == 0) { already++; continue; }
                    string cutName = "'" + left.Id + "' | '" + right.Id + "' kesmesi (" + at + " ms)";
                    if (Math.Abs(shift) > maxShift)
                    {
                        c.Warnings.Add(cutName + " yerinde kaldı: en yakın vuruş " + Math.Abs(shift) + " ms uzakta (en çok " + maxShift + " ms kaydırılır; maxShiftMs ile artırabilirsiniz).");
                        continue;
                    }
                    long lenL = Timeline.ClipLengthMs(left), lenR = Timeline.ClipLengthMs(right);
                    long newL = lenL + shift, newR = lenR - shift;
                    if (newL < Math.Min(lenL, BeatCutLimits.MinPieceMs) || newR < Math.Min(lenR, BeatCutLimits.MinPieceMs))
                    {
                        c.Warnings.Add(cutName + " yerinde kaldı: taşıyınca bir klip " + BeatCutLimits.MinPieceMs + " ms'den kısa kalırdı.");
                        continue;
                    }
                    long l1, l2, r1, r2; string whyNot;
                    // Soldaki klibin SONU, sağdakinin BAŞI oynar
                    if (!PlanResize(c.Doc, left, true, newL, out l1, out l2, out whyNot) || !PlanResize(c.Doc, right, false, newR, out r1, out r2, out whyNot))
                    {
                        c.Warnings.Add(cutName + " yerinde kaldı: " + whyNot);
                        continue;
                    }
                    ApplyResize(left, l1, l2, newL);
                    ApplyResize(right, r1, r2, newR);
                    right.StartMs = beat;
                    moved++;
                }
            }
            if (seen == 0) { c.Warnings.Add("Hizalanacak kesme yok (iz tek klipten oluşuyor ya da klipler bitişik değil); proje değişmedi."); return; }
            if (moved == 0 && already == seen) c.Warnings.Add("Kesmeler zaten vuruşlarda; bir şey değişmedi.");
            if (moved > 0) Note(c, moved + " kesme vuruşa hizalandı");
        }

        /// <summary>
        /// Klibin zaman çizgisindeki bir ucunu (atEnd: sonu, değilse başı) yeni uzunluğa getirmek için kaynak aralığını hesaplar. Görüntü/üretici/donmuş klipte yalnız süre
        /// değişir (in1/in2 kullanılmaz). Video klibinde oynayan uç (ters klipte öbürü) kaynağa hızla çevrilir: kaynak Δ = proje Δ × hız; ClipLengthMs yukarı yuvarladığı için
        /// aday tam newLength'i veren değere ±2 ms aranarak oturtulur. Kaynakta yer yoksa ya da hız anahtarlıysa false + nedeni.
        /// </summary>
        private static bool PlanResize(ProjectDocument doc, ClipItem clip, bool atEnd, long newLength, out long newIn, out long newOut, out string why)
        {
            newIn = clip.InMs; newOut = clip.OutMs; why = null;
            if (clip.IsImage) return newLength >= 1;
            if (clip.Animations.ContainsKey("speed") && clip.Animations["speed"].Count > 0)
            {
                why = "'" + clip.Id + "' klibinin hızı anahtarlı; kaynak payı hesaplanamıyor (önce hız anahtarlarını silin ya da kesmeyi elle kırpın).";
                return false;
            }
            MediaRef media = doc.FindMedia(clip.Media);
            long mediaMs = media != null ? media.DurationMs : long.MaxValue;
            bool movesOut = clip.Reverse ? !atEnd : atEnd;   // normal klipte sonu oynatan kaynak bitişidir; ters klipte kaynak başlangıcıdır
            long oldIn = clip.InMs, oldOut = clip.OutMs;
            long target = (long)Math.Round(newLength * clip.Speed, MidpointRounding.AwayFromZero);
            try
            {
                for (int k = 0; k <= 4; k++)
                {
                    long d = (k % 2 == 1 ? 1 : -1) * ((k + 1) / 2);   // 0, +1, -1, +2, -2
                    long span = target + d;
                    if (span < 1) continue;
                    if (movesOut) { clip.OutMs = oldIn + span; clip.InMs = oldIn; } else { clip.InMs = oldOut - span; clip.OutMs = oldOut; }
                    if (Timeline.ClipLengthMs(clip) != newLength) continue;
                    newIn = clip.InMs; newOut = clip.OutMs;
                    if (newIn < 0 || newOut > mediaMs)
                    {
                        why = "'" + clip.Id + "' klibinin kaynağında yeterli malzeme (tutamak) yok: " + (newIn < 0 ? "başta " + (-newIn) + " ms" : "sonda " + (newOut - mediaMs) + " ms") + " eksik.";
                        return false;
                    }
                    return true;
                }
                why = "'" + clip.Id + "' klibinin yeni uzunluğu (" + newLength + " ms) kaynak aralığıyla tam eşleşmiyor.";
                return false;
            }
            finally { clip.InMs = oldIn; clip.OutMs = oldOut; }
        }

        private static void ApplyResize(ClipItem clip, long newIn, long newOut, long newLength)
        {
            if (clip.IsImage) { clip.DurationMs = newLength; return; }
            clip.InMs = newIn;
            clip.OutMs = newOut;
        }

        private static Target Resolve(ProjectDocument doc, string id)
        {
            ClipItem clip = doc.FindClip(id);
            if (clip != null) return new Target { Id = id, Start = clip.StartMs, Length = Timeline.ClipLengthMs(clip) };
            TextItem text = doc.FindText(id);
            if (text != null) return new Target { Id = id, Start = text.StartMs, Length = text.DurationMs };
            EffectItem fx = doc.FindItem(id);
            if (fx != null) return new Target { Id = id, Start = fx.StartMs, Length = fx.Envelope.TotalMs, IsEffect = true };
            return null;
        }

        private static IEnumerable<string> AllMovableIds(ProjectDocument doc)
        {
            return doc.Tracks.SelectMany(t => t.Clips.Select(x => x.Id).Concat(t.Texts.Select(x => x.Id)).Concat(t.Items.Select(x => x.Id)));
        }

        // ---------------------------------------------------------------- cutSilences

        public static void CutSilences(CommandContext c, JObject a, string p)
        {
            double thr = a["thresholdDb"] != null ? CommandContext.Double(a, "thresholdDb") : MyProject.Video.Analysis.SilenceDetector.DefaultThresholdDb;
            long minMs = a["minMs"] != null ? CommandContext.Long(a, "minMs") : MyProject.Video.Analysis.SilenceDetector.DefaultMinMs;
            long pad = a["paddingMs"] != null ? CommandContext.Long(a, "paddingMs") : 120;
            bool ripple = Bool(a, "ripple", true), dry = Bool(a, "dryRun", false);

            EngineError error;
            SilenceCutPlanner.PlanResult plan = SilenceCutPlanner.Plan(c.Doc, AnalysisAccess.Cached(c.Doc), a["clip"] != null ? (string)a["clip"] : null,
                a["media"] != null ? (string)a["media"] : null, thr, minMs, pad, CancellationToken.None, out error);
            if (plan == null) { c.Errors.Add(new EngineError(error.Code, error.Message, error.Hint, p + "." + error.Path)); return; }
            foreach (string w in plan.Warnings) c.Warnings.Add(w);
            if (plan.Cuts.Count == 0) { c.Warnings.Add("Kesilecek sessizlik yok (eşik " + thr.ToString("0.###", CultureInfo.InvariantCulture) + " dB, en az " + minMs + " ms); proje değişmedi."); return; }

            if (dry)
            {
                c.NoChange = true;   // G67: dryRun belgeyi değiştirmez; geçmişe adım eklenmez
                c.Warnings.Add("dryRun: " + plan.Cuts.Count + " sessiz aralık kesilecek, toplam " + plan.TotalCutMs + " ms kısalır (hiçbir şey uygulanmadı):");
                foreach (SilenceCut cut in plan.Cuts.Take(30))
                    c.Warnings.Add("  " + cut.ClipId + " (" + cut.TrackId + "): " + cut.StartMs + "–" + cut.EndMs + " ms (" + cut.LengthMs + " ms)");
                if (plan.Cuts.Count > 30) c.Warnings.Add("  … ve " + (plan.Cuts.Count - 30) + " aralık daha");
                return;
            }

            int createdStart = c.Created.Count;
            long firstCutStart = plan.Cuts.Min(x => x.StartMs);
            // Sondan başa: bir kesim yalnız ondan SONRAKİ zamanları kaydırır, önceki kesimlerin anları geçerli kalır
            foreach (string trackId in plan.Cuts.Select(x => x.TrackId).Distinct().ToList())
            {
                foreach (SilenceCut cut in plan.Cuts.Where(x => x.TrackId == trackId).OrderByDescending(x => x.StartMs))
                    if (!ApplyCut(c, trackId, cut, ripple, p)) return;
            }
            for (int i = c.Created.Count - 1; i >= createdStart; i--)
            {
                string id = c.Created[i];
                if (c.Doc.FindClip(id) == null && c.Doc.FindItem(id) == null) c.Created.RemoveAt(i);   // kesilip atılan parçalar sonuçta görünmesin
            }
            if (ripple)
            {
                var cutTracks = new HashSet<string>(plan.Cuts.Select(x => x.TrackId));
                bool others = c.Doc.Tracks.Any(t => !cutTracks.Contains(t.Id)
                    && (t.Clips.Any(x => Timeline.ClipEndMs(x) > firstCutStart) || t.Texts.Any(x => x.StartMs + x.DurationMs > firstCutStart) || t.Items.Any(x => x.StartMs + x.Envelope.TotalMs > firstCutStart)));
                if (others) c.Warnings.Add("Boşluk yalnız kesilen izlerde kapandı; diğer izlerdeki (görüntü, yazı, efekt) öğeler kaymadı. Gerekirse onları da kaydırın.");
            }
            Note(c, plan.Cuts.Count + " sessizlik kesildi");
        }

        private static bool ApplyCut(CommandContext c, string trackId, SilenceCut cut, bool ripple, string p)
        {
            Track tr = c.Doc.FindTrack(trackId);
            ClipItem host = tr.Clips.FirstOrDefault(x => x.StartMs <= cut.StartMs && cut.StartMs < Timeline.ClipEndMs(x));
            if (host == null) { c.Err(ErrorCodes.NotFound, "Kesim yeri (" + cut.StartMs + " ms) '" + trackId + "' izinde bir klibe denk gelmiyor.", "kesim planı eskimiş olabilir; komutu yeniden çalıştırın", p); return false; }
            long hostEnd = Timeline.ClipEndMs(host);
            long cutEnd = Math.Min(cut.EndMs, hostEnd);
            long len = cutEnd - cut.StartMs;
            if (len <= 0) return true;

            string middle = host.Id;
            if (cut.StartMs > host.StartMs)
            {
                int n = c.Created.Count;
                if (!Run(c, "splitAt", new JObject { ["id"] = host.Id, ["atMs"] = cut.StartMs }, p)) return false;
                middle = c.Created[n];   // splitAt'in ilk ürettiği kimlik = sağ parçanın klip kimliği
            }
            if (cutEnd < hostEnd)
                if (!Run(c, "splitAt", new JObject { ["id"] = middle, ["atMs"] = cutEnd }, p)) return false;
            if (!Run(c, "removeItem", new JObject { ["id"] = middle }, p)) return false;

            if (ripple)
                foreach (ClipItem x in tr.Clips.Where(x => x.StartMs >= cutEnd).OrderBy(x => x.StartMs).ToList())
                    if (!Run(c, "moveClip", new JObject { ["id"] = x.Id, ["startMs"] = x.StartMs - len }, p)) return false;
            return true;
        }

        // ---------------------------------------------------------------- hitFrame (G69)

        internal static JObject HitProps()
        {
            return new JObject
            {
                ["atMs"] = S.Int("Darbe anı, zaman çizgisinde ms (örn. 3200 = 3,2 sn).", 0),
                ["clip"] = S.Str("Hangi video klibi (cl_N); verilmezse atMs'teki en üstteki video klibi."),
                ["freezeMs"] = S.Int("Darbe karesinin süresi, ms (100–10000, varsayılan 400): donma, efektler ve yazı bu kadar sürer.", 100, 10000),
                ["freeze"] = new JObject { ["type"] = "boolean", ["description"] = "true (varsayılan): kare donar, sağdaki klipler freezeMs kadar kayar. false: dondurmadan, efektler o ana konur." },
                ["ripple"] = new JObject { ["type"] = "boolean", ["description"] = "freezeFrame'e geçer. true (varsayılan): sağdaki klipler kayar. false: donmuş parça klibin devamının üstüne yazar; müzik ve yazı izleri kaymaz." },
                ["look"] = S.Enum("Donan karenin görünümü: posterize (renk bantları, varsayılan) ya da halftone (siyah-beyaz gazete noktaları).", "posterize", "halftone"),
                ["text"] = S.Str("Üstteki yazı (varsayılan \"POW!\"); boş metin \"\" = yazı konmaz."),
                ["style"] = S.Str("Yazı hazır stili (varsayılan \"comic\" = Çizgi roman; listTextStyles'taki adlar da olur).")
            };
        }

        public static void HitFrame(CommandContext c, JObject a, string p)
        {
            long at = CommandContext.Long(a, "atMs");
            long len = a["freezeMs"] != null ? CommandContext.Long(a, "freezeMs") : 400;
            bool freeze = Bool(a, "freeze", true);
            string look = a["look"] != null ? (string)a["look"] : "posterize";
            string text = a["text"] != null ? (string)a["text"] : "POW!";
            string styleName = a["style"] != null ? (string)a["style"] : TextStyles.ComicAlias;

            ClipItem clip = HitClip(c, a, at, p);
            if (clip == null) return;
            TextStyles.Preset style = TextStyles.Find(styleName);
            if (style == null)
            {
                c.Err(ErrorCodes.NotFound, "'" + styleName + "' adlı hazır yazı stili yok.",
                    Suggest.Hint(styleName, new[] { TextStyles.ComicAlias }.Concat(TextStyles.Names), "hazır stiller"), p + ".style");
                return;
            }

            // 1) Dondurma (G68 freezeFrame). Sabit görüntü / üretici / donmuş parça zaten hareketsizdir: dondurulmaz.
            string targetId = clip.Id;
            long local = at - clip.StartMs;
            if (freeze && clip.IsImage)
            {
                c.Warnings.Add("'" + clip.Id + "' dondurulmadı (sabit görüntü, üretici ya da zaten donmuş parça); efektler doğrudan bu klibe kondu.");
                freeze = false;
            }
            if (freeze)
            {
                if (CommandRegistry.Find("freezeFrame") == null)
                {
                    c.Err(ErrorCodes.InvalidValue, "Bu sürümde kare dondurma (freezeFrame) yok.", "freeze:false verin: efektler dondurmadan konur", p + ".freeze");
                    return;
                }
                // Vuruş çoğu zaman tam kesmeye denk gelir; freezeFrame ise klibin İÇİNDE bir an ister: uçlardan bir kare içeri alınır
                long frameMs = FrameStepMs(c.Doc);
                long end = Timeline.ClipEndMs(clip);
                long inside = Math.Max(clip.StartMs + frameMs, Math.Min(end - frameMs, at));
                if (end - clip.StartMs < 2 * frameMs)
                {
                    c.Err(ErrorCodes.OutOfRange, "'" + clip.Id + "' dondurmak için çok kısa (" + (end - clip.StartMs) + " ms).", "daha uzun bir klip seçin ya da freeze:false verin", p + ".clip");
                    return;
                }
                if (inside != at) c.Warnings.Add("Darbe anı klibin ucunda olduğu için dondurma " + at + " ms yerine " + inside + " ms'ye alındı.");
                int n = c.Created.Count;
                var freezeArgs = new JObject { ["id"] = clip.Id, ["atMs"] = inside, ["durationMs"] = len };
                if (a["ripple"] != null) freezeArgs["ripple"] = a["ripple"].DeepClone();   // G71: yalnız argüman geçişi
                if (!Run(c, "freezeFrame", freezeArgs, p)) return;
                targetId = c.Created[n];   // sözleşme: createdIds = [donmuş parça, sağ parça, …]
                len = c.Doc.FindClip(targetId).DurationMs.Value;   // G71: ripple:false'ta parça klibin sonunda kısalabilir; efektler ve yazı ona uyar
                local = 0;
            }

            // 2) Efektler: sıra önemli — önce renk bantları, sonra yakınlaşma, en üste ışınlar ve flaş
            long flashDecay = Math.Min(180, len - 30);
            long zoomDecay = Math.Min(260, len - 40);
            long burstDecay = Math.Min(200, (len - 60) / 2);
            if (!HitEffect(c, targetId, look, local, 0, len, 0, null, p)) return;
            if (!HitEffect(c, targetId, "zoompunch", local, 40, 0, zoomDecay, null, p)) return;
            if (!HitEffect(c, targetId, "radialburst", local, 60, len - 60 - burstDecay, burstDecay, null, p)) return;
            if (!HitEffect(c, targetId, "flash", local, 30, 0, flashDecay, 0.8, p)) return;

            // 3) Yazı: videonun ÜSTÜNDEKİ boş bir yazı izine (yoksa yeni iz)
            ClipItem target = c.Doc.FindClip(targetId);
            long textStart = target.StartMs + local;
            if (!string.IsNullOrWhiteSpace(text))
            {
                Track videoTrack;
                c.Doc.FindClip(targetId, out videoTrack);
                var args = new JObject
                {
                    ["text"] = text, ["startMs"] = textStart, ["durationMs"] = len,
                    ["transform"] = new JObject { ["x"] = 0.5, ["y"] = 0.5 },
                    ["style"] = style.Style.DeepClone()
                };
                int videoIndex = c.Doc.Tracks.IndexOf(videoTrack);
                Track free = c.Doc.Tracks.Skip(videoIndex + 1).LastOrDefault(t => t.Kind == ProjectDocument.TextKind && !t.Locked
                    && t.Texts.All(x => x.StartMs + x.DurationMs <= textStart || x.StartMs >= textStart + len));
                if (free != null) args["track"] = free.Id;
                if (!Run(c, "addText", args, p)) return;
            }
            Note(c, "darbe karesi " + (textStart / 1000.0).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + " sn");
        }

        /// <summary>Darbe karesinin klibi: 'clip' verildiyse o (atMs içinde olmalı), yoksa atMs'teki en üstteki video izindeki klip.</summary>
        private static ClipItem HitClip(CommandContext c, JObject a, long at, string p)
        {
            var videoClips = c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).SelectMany(t => t.Clips).Where(x => x.Effects != null).ToList();
            string where = videoClips.Count == 0 ? "projede video klibi yok (önce addClip)"
                : "video klipleri: " + string.Join(", ", videoClips.OrderBy(x => x.StartMs).Take(12).Select(x => x.Id + " " + x.StartMs + "–" + Timeline.ClipEndMs(x) + " ms"));
            if (a["clip"] != null)
            {
                string id = (string)a["clip"];
                ClipItem x = videoClips.FirstOrDefault(v => v.Id == id);
                if (x == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli video klibi bulunamadı.", Suggest.Hint(id, videoClips.Select(v => v.Id), "video klipleri"), p + ".clip");
                    return null;
                }
                if (at < x.StartMs || at >= Timeline.ClipEndMs(x))
                {
                    c.Err(ErrorCodes.OutOfRange, "'atMs' (" + at + ") '" + id + "' klibinin içinde değil (" + x.StartMs + "–" + Timeline.ClipEndMs(x) + " ms).", where, p + ".atMs");
                    return null;
                }
                return x;
            }
            for (int i = c.Doc.Tracks.Count - 1; i >= 0; i--)   // iz listesi alttan üste: sondan başa = en üstteki
            {
                Track t = c.Doc.Tracks[i];
                if (t.Kind != ProjectDocument.VideoKind) continue;
                ClipItem x = t.Clips.FirstOrDefault(v => v.Effects != null && v.StartMs <= at && at < Timeline.ClipEndMs(v));
                if (x != null) return x;
            }
            c.Err(ErrorCodes.NotFound, at + " ms'de video klibi yok.", where, p + ".atMs");
            return null;
        }

        private static bool HitEffect(CommandContext c, string clipId, string effect, long startMs, long attack, long hold, long decay, double? intensity, string p)
        {
            var args = new JObject
            {
                ["effect"] = effect, ["clip"] = clipId, ["startMs"] = startMs,
                ["envelope"] = new JObject { ["attackMs"] = attack, ["holdMs"] = Math.Max(0, hold), ["decayMs"] = Math.Max(0, decay), ["curve"] = "linear" }
            };
            if (intensity.HasValue) args["intensity"] = intensity.Value;
            return Run(c, "addEffect", args, p);
        }

        private static long FrameStepMs(ProjectDocument doc)
        {
            MyProject.Video.FrameRate fps;
            if (!MyProject.Video.FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid) return 40;
            return (long)Math.Ceiling(1000.0 * fps.Den / fps.Num);
        }

        // ---------------------------------------------------------------- placeTransitionsOnBeats (G69)

        internal static JObject BeatCutProps()
        {
            return new JObject
            {
                ["transition"] = S.Str("Geçiş kodu (ör. \"push\" = kaydırma/itme, \"whip\", \"zoomin\", \"dipwhite\" = flaş): " + string.Join(", ", TransitionLibrary.Codes) + "."),
                ["every"] = S.Int("Hangi vuruşlar: 1, 2, 4 (ölçü başı, varsayılan) ya da 8. İlk ölçü başından sayılır.", 1, 8),
                ["fromMs"] = S.Int("Yalnız bu andan sonraki vuruşlar (proje zamanı, ms).", 0),
                ["toMs"] = S.Int("Yalnız bu ana kadarki vuruşlar (proje zamanı, ms).", 0),
                ["track"] = S.Str("Hangi video izi; verilmezse klipleri en uzun süre kaplayan video izi."),
                ["durationMs"] = S.Int("Geçiş süresi, ms; verilmezse geçişin varsayılanı (kısa parçalarda kendiliğinden kısalır).", TransitionRules.MinDurationMs, TransitionRules.MaxDurationMs),
                ["media"] = S.Str("Hangi medyanın vuruşları (md_N); verilmezse otomatik."),
                ["minConfidence"] = S.Num("Vuruş güveni bundan düşükse hata (0..1, varsayılan 0,3; 0 = denetimi kapat).", 0, 1)
            };
        }

        public static void PlaceTransitionsOnBeats(CommandContext c, JObject a, string p)
        {
            string code = (string)a["transition"];
            var desc = TransitionLibrary.Resolve(code);
            if (desc == null)
            {
                c.Err(ErrorCodes.UnknownEffect, "'" + code + "' adlı geçiş bulunamadı.", Suggest.Hint(code, TransitionLibrary.Codes, "geçerli geçişler"), p + ".transition");
                return;
            }
            int every = a["every"] != null ? (int)CommandContext.Long(a, "every") : 4;
            if (!BeatCutLimits.EveryValues.Contains(every))
            {
                c.Err(ErrorCodes.InvalidValue, "'every' 1, 2, 4 ya da 8 olmalı, verilen " + every + ".", "bunu mu demek istediniz: 4 (ölçü başları)?", p + ".every");
                return;
            }
            long from = a["fromMs"] != null ? CommandContext.Long(a, "fromMs") : 0;
            long to = a["toMs"] != null ? CommandContext.Long(a, "toMs") : long.MaxValue;
            if (to <= from)
            {
                c.Err(ErrorCodes.OutOfRange, "'toMs' (" + to + ") 'fromMs'ten (" + from + ") büyük olmalı.", "örn. fromMs 0, toMs 10000", p + ".toMs");
                return;
            }

            // Video izi
            var videoTracks = c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.VideoKind).ToList();
            Track track;
            if (a["track"] != null)
            {
                string id = (string)a["track"];
                track = videoTracks.FirstOrDefault(t => t.Id == id);
                if (track == null)
                {
                    c.Err(ErrorCodes.NotFound, "'" + id + "' kimlikli video izi bulunamadı.", Suggest.Hint(id, videoTracks.Select(t => t.Id), "video izleri"), p + ".track");
                    return;
                }
            }
            else track = videoTracks.Where(t => t.Clips.Count > 0).OrderByDescending(t => t.Clips.Sum(x => Timeline.ClipLengthMs(x))).FirstOrDefault();
            if (track == null || track.Clips.Count == 0)
            {
                c.Err(ErrorCodes.NotFound, "Video izinde klip yok; geçiş konacak bir şey bulunamadı.", "önce videoyu zaman çizgisine ekleyin (addClip)", p + ".track");
                return;
            }
            string trackId = track.Id;

            // Vuruşlar (analiz önbelleğinden)
            var all = AnalysisAccess.Cached(c.Doc);
            string why;
            AnalyzedMedia src = AnalysisAccess.PickSource(all, a["media"] != null ? (string)a["media"] : null, true, out why);
            if (src == null)
            {
                bool missing = why == AnalysisAccess.MissingMessage;
                c.Err(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHint, a["media"] != null ? p + ".media" : p);
                return;
            }
            double minConf = a["minConfidence"] != null ? CommandContext.Double(a, "minConfidence") : 0.3;
            if (src.Analysis.Confidence < minConf)
            {
                c.Err(AnalysisReports.LowConfidenceCode,
                    "Vuruş güveni düşük (" + src.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + " < " + minConf.ToString("0.00", CultureInfo.InvariantCulture)
                    + "): bu sesin düzenli vuruşu yok ya da belirsiz; bu vuruşlardan kesmek müzikle uyumsuz çıkar.",
                    "sesi kontrol edin; yine de kesmek için minConfidence 0 verin", p + ".minConfidence");
                return;
            }
            List<long> times = BeatPlacement.Select(ProjectAnalysis.BeatsInProject(c.Doc, src), new BeatPlacement.Filter { Every = every })
                .Select(b => b.AtMs).Where(t => t >= from && t <= to).Distinct().OrderBy(t => t).ToList();
            if (times.Count == 0)
            {
                c.NoChange = true;
                c.Warnings.Add("Seçilen vuruş yok (aralıkta vuruş yok ya da ses vuruşsuz); proje değişmedi.");
                return;
            }
            if (times.Count > BeatCutLimits.MaxCuts)
            {
                c.Err(ErrorCodes.OutOfRange, times.Count + " vuruş seçildi; tek komutta en çok " + BeatCutLimits.MaxCuts + " kesim yapılır.",
                    (every < 8 ? "every " + (every * 2) + " deneyin, " : "") + "fromMs/toMs ile aralığı daraltın", p + ".every");
                return;
            }

            // 1) Kesimler: önce bütün bölmeler (geçişler sonra eklenir, yoksa bölme onları bozardı)
            var pairs = new List<KeyValuePair<string, string>>();
            int splits = 0, outside = 0, edge = 0;
            foreach (long t in times)
            {
                Track tr = c.Doc.FindTrack(trackId);
                var near = TransitionRules.Cuts(tr).Where(k => Math.Abs(k.Value.StartMs - t) <= BeatCutLimits.MinPieceMs)
                    .OrderBy(k => Math.Abs(k.Value.StartMs - t)).FirstOrDefault();
                if (near.Key != null)
                {
                    var pair = new KeyValuePair<string, string>(near.Key.Id, near.Value.Id);
                    if (!pairs.Contains(pair)) pairs.Add(pair);
                    continue;
                }
                ClipItem host = tr.Clips.FirstOrDefault(x => x.StartMs < t && t < Timeline.ClipEndMs(x));
                if (host == null) { outside++; continue; }
                if (t - host.StartMs < BeatCutLimits.MinPieceMs || Timeline.ClipEndMs(host) - t < BeatCutLimits.MinPieceMs) { edge++; continue; }
                // Klibin SONUNDAKİ kesmeye ait geçiş bölünce sağ parçanın olur: bölme sırasında kenara alınıp sağ parçaya bağlanır
                var outgoing = tr.Transitions.Where(x => x.FromClip == host.Id).ToList();
                foreach (TransitionItem x in outgoing) tr.Transitions.Remove(x);
                int n = c.Created.Count;
                if (!Run(c, "splitAt", new JObject { ["id"] = host.Id, ["atMs"] = t }, p)) return;
                string rightId = c.Created[n];   // splitAt'in ilk ürettiği kimlik = sağ parça
                foreach (TransitionItem x in outgoing) { x.FromClip = rightId; c.Doc.FindTrack(trackId).Transitions.Add(x); }
                pairs.Add(new KeyValuePair<string, string>(host.Id, rightId));
                splits++;
            }

            // 2) Geçişler
            int added = 0, existing = 0, shortened = 0;
            foreach (KeyValuePair<string, string> pair in pairs)
            {
                Track tr = c.Doc.FindTrack(trackId);
                if (tr.Transitions.Any(x => x.FromClip == pair.Key && x.ToClip == pair.Value)) { existing++; continue; }
                long duration;
                if (a["durationMs"] != null) duration = CommandContext.Long(a, "durationMs");
                else
                {
                    long shortest = Math.Min(Timeline.ClipLengthMs(c.Doc.FindClip(pair.Key)), Timeline.ClipLengthMs(c.Doc.FindClip(pair.Value)));
                    duration = Math.Max(TransitionRules.MinDurationMs, Math.Min(desc.Meta.DurationMs, shortest * 8 / 10));
                }
                int warnings = c.Warnings.Count;
                if (!Run(c, "addTransition", new JObject { ["fromClip"] = pair.Key, ["toClip"] = pair.Value, ["transition"] = code, ["durationMs"] = duration }, p)) return;
                if (c.Warnings.Count > warnings) { shortened++; c.Warnings.RemoveRange(warnings, c.Warnings.Count - warnings); }   // tek tek değil, özet uyarı
                added++;
            }

            if (outside > 0) c.Warnings.Add(outside + " vuruş atlandı: o anda '" + trackId + "' izinde klip yok.");
            if (edge > 0) c.Warnings.Add(edge + " vuruş atlandı: klibin ucuna " + BeatCutLimits.MinPieceMs + " ms'den yakın.");
            if (existing > 0) c.Warnings.Add(existing + " kesmede zaten geçiş vardı; onlara dokunulmadı.");
            if (shortened > 0) c.Warnings.Add(shortened + " geçiş kısa klipler yüzünden istenenden kısa uygulanacak.");
            if (code == "fade" && splits > 0) c.Warnings.Add("'fade' aynı klibin iki parçası arasında gözle görünmez; push, whip, zoomin ya da dipwhite deneyin.");
            if (added == 0 && splits == 0)
            {
                c.NoChange = true;
                c.Warnings.Insert(0, "Hiçbir öğe konmadı: seçilen vuruşlarda kesilecek yer yok; proje değişmedi.");
                return;
            }
            if (src.Analysis.Confidence < 0.5) c.Warnings.Add("Vuruş güveni orta/düşük (" + src.Analysis.Confidence.ToString("0.00", CultureInfo.InvariantCulture) + "): vuruşlar tahmindir; sonucu dinleyerek kontrol edin.");
            Note(c, added + " geçiş (" + splits + " bölme)");
        }

        // ---------------------------------------------------------------- setPlatform

        public static void SetPlatform(CommandContext c, JObject a, string p)
        {
            string name = (string)a["preset"];
            PlatformPreset preset = PlatformTable.Find(name);
            if (preset == null)
            {
                c.Err(ErrorCodes.InvalidValue, "Bilinmeyen platform: '" + name + "'.", Suggest.Hint(name, PlatformTable.Names, "geçerli platformlar"), p + ".preset");
                return;
            }
            string fit = a["fit"] != null ? (string)a["fit"] : "none";
            if (!Run(c, "setCanvas", new JObject { ["aspect"] = preset.Aspect }, p)) return;
            c.Doc.Platform = preset.Name;
            int fitted = 0;
            if (fit != "none")
            {
                foreach (ClipItem clip in c.Doc.Tracks.SelectMany(t => t.Clips).Where(x => x.Transform != null).ToList())
                {
                    string why;
                    if (TryRun(c, "fitClip", new JObject { ["id"] = clip.Id, ["mode"] = fit }, p, out why)) fitted++;
                    else c.Warnings.Add("'" + clip.Id + "' tuvale oturtulamadı: " + why);
                }
            }
            Note(c, preset.Title + " " + c.Doc.Canvas.Width + "×" + c.Doc.Canvas.Height + (fit != "none" ? ", " + fitted + " klip " + (fit == "fill" ? "dolduruldu" : "sığdırıldı") : ""));
        }
    }
}
