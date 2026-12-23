using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>Planda konacak tek yer: vuruş ve efektin başlayacağı an (vuruş + offsetMs, en az 0).</summary>
    public sealed class BeatPlace
    {
        public long BeatMs { get; internal set; }
        public long StartMs { get; internal set; }
        /// <summary>Vuruşun gücü, 0..1.</summary>
        public double Strength { get; internal set; }
    }

    /// <summary>Seçilen ama atlanan vuruş ve nedeni.</summary>
    public sealed class BeatSkip
    {
        /// <summary>Aynı efekt zaten orada (üst üste binerdi).</summary>
        public const string SameEffect = "sameEffect";
        /// <summary>Vuruş projenin sonunda (son karede) ya da sonrasında, ya da efekt orada başlardı.</summary>
        public const string Outside = "outside";

        public long BeatMs { get; internal set; }
        public long StartMs { get; internal set; }
        public string Reason { get; internal set; }
    }

    /// <summary>
    /// G99/G106: "projenin sonundaki vuruşa bir şey konmaz" kuralı; placeOnBeats ve placeSfxOnCuts ortak kullanır. Tam bitişteki (ya da son karenin
    /// içindeki) vuruş videoda görülmez/duyulmaz; negatif offsetMs onu içeri çekse de konmaz, yoksa proje konan şey kadar uzar.
    /// Sınır, nesne kurulduğu anki belgeden okunur: konan sesler sınırı kendileri uzatmasın diye koymaya başlamadan kurulmalı.
    /// </summary>
    internal sealed class ProjectEnd
    {
        /// <summary>Konanın başlayabileceği sınır (dahil değil), ms.</summary>
        public long LimitMs { get; private set; }
        private readonly double _lastFrameMs;

        public ProjectEnd(ProjectDocument doc)
        {
            LimitMs = Timeline.EffectStartLimitMs(doc);
            MyProject.Video.FrameRate fps;   // hız okunamazsa yalnız tam bitiş sayılır
            _lastFrameMs = LimitMs - (MyProject.Video.FrameRate.TryParse(doc.Fps, out fps) && fps.IsValid ? 1000.0 * fps.Den / fps.Num : 0);
        }

        /// <summary>beatMs vuruşu atlanır mı? lastStartMs: o vuruşta en geç başlayacak parçanın anı.</summary>
        public bool Excludes(long beatMs, long lastStartMs)
        {
            return beatMs >= LimitMs || beatMs > _lastFrameMs || lastStartMs >= LimitMs;
        }
    }

    /// <summary>
    /// G95: placeOnBeats'in hesabı: hangi anlara konacak, hangileri neden atlanacak. Belgeyi DEĞİŞTİRMEZ. Komutun kendisi de bu planı uygular; bu yüzden
    /// "Koy (12 yer)" yazısı ile konan sayı aynıdır. Arayüz: <see cref="EditorSession.PlanBeats"/>; vfxcli/MCP: "dryRun":true.
    /// </summary>
    public sealed class BeatPlan
    {
        private readonly List<BeatPlace> _places = new List<BeatPlace>();
        private readonly List<BeatSkip> _skipped = new List<BeatSkip>();
        private readonly List<EngineError> _errors = new List<EngineError>();

        private BeatPlan() { }

        /// <summary>false: komut bu argümanlarla hata verir (nedeni <see cref="Errors"/>).</summary>
        public bool Ok { get { return _errors.Count == 0; } }
        public IReadOnlyList<EngineError> Errors { get { return _errors; } }
        /// <summary>Konacak yerler, zaman sırasıyla.</summary>
        public IReadOnlyList<BeatPlace> Places { get { return _places; } }
        public IReadOnlyList<BeatSkip> Skipped { get { return _skipped; } }
        /// <summary>Kaç yere konacak ("Koy (12 yer)").</summary>
        public int Count { get { return _places.Count; } }
        /// <summary>Filtrelerin seçtiği vuruş sayısı (konacak + atlanacak; 400'ü aşınca Errors dolar, bu sayı yine yazılır).</summary>
        public int SelectedCount { get; private set; }
        /// <summary>Her yere kaç efekt konur (pakette öğe sayısı, yoksa 1).</summary>
        public int ItemsPerPlace { get; private set; }
        /// <summary>replaceGroup: grubun kaç parçası elle değiştirilmiş (silinmiş ve başka katmana alınmış olanlar dahil); yeniden dizince kaybolurlar.</summary>
        public int EditedCount { get; private set; }
        /// <summary>replaceGroup verildiyse o grup; komut koyduktan sonra oluşan grup. Yoksa null.</summary>
        public string GroupId { get; internal set; }
        /// <summary>Grubun izi (yeniden dizmede bilinir; yeni grupta komut koyduktan sonra). Yoksa null.</summary>
        public string TrackId { get; internal set; }

        // ---- Komutun koyarken kullandığı ara sonuçlar
        /// <summary>Tarifle birleştirilmiş argümanlar.</summary>
        internal JObject Args;
        /// <summary>Tek grup, tek iz ("layer":"free" ya da replaceGroup).</summary>
        internal bool Grouped;
        internal ItemGroup Replaced;
        internal bool IsPack;
        /// <summary>addEffect argümanları (startMs'siz) ya da paket.</summary>
        internal JObject Template;
        /// <summary>Denemede kurulan efektler; StartMs = vuruşa konan andan kayma.</summary>
        internal List<EffectItem> Prototypes;
        internal double Confidence;
        internal long LimitMs;

        public JObject ToJson()
        {
            var o = new JObject { ["count"] = Count, ["itemsPerPlace"] = ItemsPerPlace };
            if (GroupId != null) o["group"] = GroupId;
            if (TrackId != null) o["track"] = TrackId;
            if (Replaced != null) o["editedCount"] = EditedCount;
            o["places"] = new JArray(_places.Select(x => new JObject { ["beatMs"] = x.BeatMs, ["startMs"] = x.StartMs }));
            o["skipped"] = new JArray(_skipped.Select(x => new JObject { ["beatMs"] = x.BeatMs, ["startMs"] = x.StartMs, ["reason"] = x.Reason }));
            return o;
        }

        // ---------------------------------------------------------------- Hesap

        /// <summary>
        /// Komuta verilecek argümanların planı. analyses: önceden okunmuş analizler (<see cref="BeatGridCache.Analyses"/>); kaydırıcı oynarken her seferinde
        /// diskten okunmasın diye. null = önbellek dosyalarından okunur (komutun yaptığı gibi).
        /// </summary>
        public static BeatPlan Create(ProjectDocument doc, IEffectSource effects, JObject args, IList<AnalyzedMedia> analyses = null)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            if (effects == null) throw new ArgumentNullException("effects");
            const string p = "args";
            var plan = new BeatPlan();
            BeatUnits.Resolution beat;
            if (!BeatUnits.Resolve(doc, "placeOnBeats", args ?? new JObject(), p, plan._errors, new WarningList(), out beat)) return plan;
            ArgsValidator.Validate(beat.Args, CommandRegistry.Find("placeOnBeats").Info.ArgsSchema, p, plan._errors);
            if (plan.Ok) TrackLock.Check(doc, "placeOnBeats", beat.Args, plan._errors, p);
            if (!plan.Ok) return plan;
            plan.Compute(doc, effects, beat.Args, p, analyses);
            plan.CheckPackEnds(doc, effects, p);
            return plan;
        }

        /// <summary>Komutun yolu: argümanlar şemadan ve kilit denetiminden geçmiştir.</summary>
        internal static BeatPlan For(CommandContext c, JObject args, string p)
        {
            var plan = new BeatPlan();
            plan.Compute(c.Doc, c.Effects, args, p, null);
            return plan;
        }

        private void Err(string code, MessageText message, MessageText hint, string path)
        {
            _errors.Add(new EngineError(code, message, hint, path));
        }

        private void Compute(ProjectDocument doc, IEffectSource effects, JObject given, string p, IList<AnalyzedMedia> analyses)
        {
            Args = given;
            if (given["replaceGroup"] != null && !UseRecipe(doc, given, p)) return;
            JObject a = Args;
            Grouped = a["layer"] != null;
            if (!ReadTemplate(a, p)) return;
            long windowMs;
            if (!Probe(doc, effects, p, out windowMs)) return;
            List<ProjectBeat> chosen = Beats(doc, a, p, analyses);
            if (chosen == null) return;

            // Aynı efektin ZATEN orada olduğu vuruşlar atlanır (komutu ikinci kez çalıştırınca çift efekt çıkmasın). Yeniden dizilen grup sayılmaz: o kalkacak.
            var own = new HashSet<string>(Replaced != null ? Replaced.Items : new List<string>(), StringComparer.Ordinal);
            List<EffectItem> existing = IsPack ? new List<EffectItem>() : doc.AllItems().Where(e => e.Effect == (string)Template["effect"] && !own.Contains(e.Id)).ToList();
            long offset = a["offsetMs"] != null ? CommandContext.Long(a, "offsetMs") : IntentCommands.DefaultOffsetMs;
            long tail = Grouped ? Prototypes.Max(x => x.StartMs) : 0;   // paketin en geç başlayan parçası da proje içinde başlamalı
            var end = new ProjectEnd(doc);
            LimitMs = end.LimitMs;
            foreach (ProjectBeat b in chosen)
            {
                long start = Math.Max(0, b.AtMs + offset);
                string skip = end.Excludes(b.AtMs, start + tail) ? BeatSkip.Outside
                    : existing.Any(e => start < e.StartMs + e.Envelope.TotalMs && e.StartMs < start + windowMs) ? BeatSkip.SameEffect : null;
                if (skip != null) _skipped.Add(new BeatSkip { BeatMs = b.AtMs, StartMs = start, Reason = skip });
                else _places.Add(new BeatPlace { BeatMs = b.AtMs, StartMs = start, Strength = b.Strength });
            }
        }

        /// <summary>replaceGroup: grubu bulur, tarifini verilen argümanlarla birleştirir, elle değişen parçaları sayar.</summary>
        private bool UseRecipe(ProjectDocument doc, JObject given, string p)
        {
            string id = (string)given["replaceGroup"];
            ItemGroup g = doc.FindGroup(id);
            MessageText hint = Suggest.Hint(id, doc.Groups.Where(x => x.Recipe != null).Select(x => x.Id), Msg.T("engine.label.beatGroups", "yeniden dizilebilen gruplar"));
            if (g == null)
            {
                Err(ErrorCodes.NotFound, Msg.T("engine.timeline.noGroupWithId", "'{0}' kimlikli grup bulunamadı.", id), hint, p + ".replaceGroup");
                return false;
            }
            Track track = g.Recipe == null ? null : GroupRecipe.TrackOf(doc, g);
            if (track == null)
            {
                Err(ErrorCodes.InvalidValue, Msg.T("engine.beatPlan.groupHasNoRecipe", "'{0}' grubunun tarifi yok: hangi ayarla üretildiği bilinmediği için yeniden dizilemez.", id),
                    Msg.Concat(Msg.T("engine.beatPlan.onlyFreeLayerGroups", "yalnız placeOnBeats \"layer\":\"free\" ile konan gruplar yeniden dizilir"), "; ", hint), p + ".replaceGroup");
                return false;
            }
            Args = g.Recipe.Merge(given);
            Replaced = g;
            GroupId = g.Id;
            TrackId = track.Id;
            EditedCount = g.Recipe.EditedCount(doc, g);
            return true;
        }

        /// <summary>Her vuruşta aynı olan argümanlar (şablon).</summary>
        private bool ReadTemplate(JObject a, string p)
        {
            int modes = (a["effect"] != null ? 1 : 0) + (a["pack"] != null ? 1 : 0) + (a["preset"] != null ? 1 : 0);
            if (modes != 1)
            {
                Err(modes == 0 ? ErrorCodes.MissingArg : ErrorCodes.InvalidValue,
                    modes == 0 ? Msg.T("engine.intent.placeOnBeatsNeedsOneOf", "'placeOnBeats' için 'effect', 'pack' ya da 'preset'ten biri gerekir.") : Msg.T("engine.intent.giveOnlyOneOfEffectPackPreset", "'effect', 'pack' ve 'preset'ten yalnız BİRİ verilir."),
                    Msg.T("engine.intent.eGEffectFlashEvery2", "örn. {\"effect\":\"flash\",\"every\":2}"), p);
                return false;
            }
            if (Every(a) == 3)
            {
                Err(ErrorCodes.InvalidValue, Msg.T("engine.intent.everyMustBe12Or", "'every' 1, 2 ya da 4 olmalı, verilen 3."), Msg.T("engine.intent.didYouMean2EverySecond", "bunu mu demek istediniz: 2 (her ikinci vuruş) ya da 4 (her dördüncü / ölçü başı)?"), p + ".every");
                return false;
            }
            if (To(a) <= From(a))
            {
                Err(ErrorCodes.OutOfRange, Msg.T("engine.intent.tomsMustBeGreaterThanFromms", "'toMs' ({0}) 'fromMs'ten ({1}) büyük olmalı.", To(a), From(a)), Msg.T("engine.intent.eGFromms0Toms10000", "örn. fromMs 0, toMs 10000"), p + ".toMs");
                return false;
            }
            IsPack = a["pack"] != null;
            if (IsPack)
            {
                Template = (JObject)a["pack"].DeepClone();
                if (Template["items"] == null)
                {
                    Err(ErrorCodes.MissingArg, Msg.T("engine.intent.packNeedsAnItemsArray", "'pack' içinde 'items' dizisi gerekir."), Msg.T("engine.intent.eGItemsEffectFlashOffsetms", "örn. {\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":50}]}"), p + ".pack");
                    return false;
                }
                // Eski yol bu alanları pakette sessizce yok sayar (davranışı değişmez); grupta söylenir, yoksa "Güç" değişmiş sanılır
                string ignored = Grouped ? new[] { "params", "envelope", "intensity", "mix" }.FirstOrDefault(n => a[n] != null) : null;
                if (ignored == null) return true;
                Err(ErrorCodes.InvalidValue, Msg.T("engine.beatPlan.notForPack", "'{0}' komboyla birlikte verilmez: komboda her efektin kendi ayarı vardır.", ignored),
                    Msg.T("engine.beatPlan.setInPackItems", "'{0}' değerini pack.items içindeki efektlere yazın", ignored), p + "." + ignored);
                return false;
            }
            Template = a["preset"] != null ? (JObject)a["preset"].DeepClone() : new JObject { ["effect"] = a["effect"].DeepClone() };
            Template.Remove("startMs");
            if (Template["effect"] == null)
            {
                Err(ErrorCodes.MissingArg, Msg.T("engine.intent.presetNeedsEffectTheEffectCode", "'preset' içinde 'effect' (efekt kodu) gerekir."), Msg.T("engine.intent.eGEffectFlashParams", "örn. {\"effect\":\"flash\",\"params\":{...}}"), p + ".preset");
                return false;
            }
            foreach (string name in new[] { "envelope", "intensity", "mix", "label" })
                if (a[name] != null) Template[name] = a[name].DeepClone();
            if (a["params"] != null)
            {
                var merged = Template["params"] as JObject ?? new JObject();
                foreach (JProperty prop in ((JObject)a["params"]).Properties()) merged[prop.Name] = prop.Value.DeepClone();
                Template["params"] = merged;
            }
            return true;
        }

        /// <summary>Şablonu bir kez, geçici belgede 0 ms'ye koyar: hatalar (bilinmeyen efekt/parametre…) hemen çıkar, efektin süresi ve içeriği öğrenilir.</summary>
        private bool Probe(ProjectDocument doc, IEffectSource effects, string p, out long windowMs)
        {
            windowMs = 1;
            CommandContext pc = ProbeContext(doc, effects);
            if (!RunOnce(pc, 0, p)) return false;
            Prototypes = pc.Created.Select(id => pc.Doc.FindItem(id)).Where(x => x != null).ToList();
            ItemsPerPlace = Prototypes.Count;
            // Eski yol süreyi belgedeki SON efektten okur (birden çok effects izinde başka bir efekt olabilir); eski sonuç değişmesin diye yalnız grupta düzeltildi
            EffectItem measured = Grouped ? Prototypes[0] : pc.Doc.AllItems().LastOrDefault() ?? Prototypes[0];
            if (!IsPack) windowMs = Math.Max(1, measured.Envelope.TotalMs);
            _probeWarnings = pc.Warnings.Items.Where(w => w.Key != "engine.generator.newTrackCreated").ToList();
            return true;
        }

        private List<MessageText> _probeWarnings;
        /// <summary>Denemenin uyarıları (ör. "Güç bu efektte en çok 1"); grup yolunda her parça için değil bir kez yazılır.</summary>
        internal IEnumerable<MessageText> ProbeWarnings { get { return _probeWarnings; } }

        private CommandContext ProbeContext(ProjectDocument doc, IEffectSource effects)
        {
            return new CommandContext
            {
                // Klibe konan preset klibin kendi listesini değiştirir: orada derin kopya gerekir
                Doc = !IsPack && Template["clip"] != null ? doc.Clone() : LightCopy(doc),
                Effects = effects, Rng = new Random(1), Errors = _errors, Warnings = new WarningList(), Created = new List<string>()
            };
        }

        /// <summary>Şablonu bir kez koyar (atMs anına). Hata varsa false.</summary>
        private bool RunOnce(CommandContext pc, long atMs, string p)
        {
            JObject args = PlaceArgs(atMs, null);
            if (Grouped) args["layer"] = LayerPicker.Free;   // 'clip'/'track' taşıyan preset burada anlaşılır hata alır; kilitli ilk iz engel olmaz
            return IntentCommands.Run(pc, IsPack ? "placePack" : "addEffect", args, IsPack ? p + ".pack" : p);
        }

        /// <summary>Bir yerin temel komut argümanları (paket: placePack, öteki: addEffect). strength doluysa şiddet vuruşun gücüyle çarpılır.</summary>
        internal JObject PlaceArgs(long startMs, double? strength)
        {
            if (!IsPack)
            {
                var ea = (JObject)Template.DeepClone();
                ea["startMs"] = startMs;
                if (strength.HasValue) ea["intensity"] = ByStrength(Template["intensity"] != null ? (double)Template["intensity"] : 1.0, strength.Value);
                return ea;
            }
            var pa = new JObject { ["atMs"] = startMs, ["items"] = Template["items"].DeepClone() };
            if (Template["label"] != null) pa["label"] = Template["label"].DeepClone();
            if (strength.HasValue)
                foreach (JObject item in (JArray)pa["items"])
                    item["intensity"] = ByStrength(item["intensity"] != null ? (double)item["intensity"] : 1.0, strength.Value);
            return pa;
        }

        /// <summary>Zayıf vuruş şiddetin %40'ı, en güçlü vuruş %100'ü: müzikle birlikte efekt de soluklaşır.</summary>
        internal static double ByStrength(double intensity, double strength)
        {
            return Math.Round(Math.Min(4, intensity * (0.4 + 0.6 * Math.Max(0, Math.Min(1, strength)))), 3);
        }

        /// <summary>
        /// "layer"sız pakette taşan parça eskiden beri komutu koyma sırasında düşürür (grupta o vuruş atlanır). Plan da aynı hatayı önceden göstersin.
        /// </summary>
        internal void CheckPackEnds(ProjectDocument doc, IEffectSource effects, string p)
        {
            if (!Ok || !IsPack || Grouped || Prototypes == null) return;
            long tail = Prototypes.Max(x => x.StartMs);
            BeatPlace bad = _places.FirstOrDefault(x => x.StartMs + tail >= LimitMs);
            if (bad != null) RunOnce(ProbeContext(doc, effects), bad.StartMs, p);
        }

        /// <summary>
        /// Deneme için ucuz kopya: iz listeleri ve sayaçlar yeni, öğeler ortak. addEffect/placePack yalnız listeye ekler ve sayaç artırır, var olan öğeyi
        /// değiştirmez. (Derin kopya bütün belgeyi JSON'a çevirir: kaydırıcı oynarken pahalı.)
        /// </summary>
        private static ProjectDocument LightCopy(ProjectDocument doc)
        {
            return new ProjectDocument
            {
                Fps = doc.Fps, Canvas = doc.Canvas, MediaPool = doc.MediaPool, Camera = doc.Camera,
                Tracks = doc.Tracks.Select(t => new Track { Id = t.Id, Kind = t.Kind, Locked = t.Locked, Hidden = t.Hidden, Items = t.Items.ToList(), Clips = t.Clips, Texts = t.Texts }).ToList(),
                IdCounters = new Dictionary<string, int>(doc.IdCounters)
            };
        }

        /// <summary>Filtrelerden geçen vuruşlar; ses kaynağı yoksa, güven düşükse ya da vuruş çok fazlaysa hata ve null.</summary>
        private List<ProjectBeat> Beats(ProjectDocument doc, JObject a, string p, IList<AnalyzedMedia> analyses)
        {
            MessageText why;
            AnalyzedMedia src = AnalysisAccess.PickSource(analyses ?? AnalysisAccess.Cached(doc), a["media"] != null ? (string)a["media"] : null, true, out why);
            if (src == null)
            {
                bool missing = why.Text == AnalysisAccess.MissingMessage;
                Err(missing ? AnalysisAccess.MissingCode : ErrorCodes.NoMedia, why, AnalysisAccess.AnalyzeHintText, a["media"] != null ? p + ".media" : p);
                return null;
            }
            double minConf = a["minConfidence"] != null ? CommandContext.Double(a, "minConfidence") : 0.3;
            Confidence = src.Analysis.Confidence;
            if (Confidence < minConf)
            {
                Err(AnalysisReports.LowConfidenceCode,
                    Msg.T("engine.intent.beatConfidenceIsLowThisAudio", "Vuruş güveni düşük ({0} < {1}): bu sesin düzenli vuruşu yok ya da belirsiz; bu vuruşlara efekt koymak müzikle uyumsuz çıkar.", Confidence.ToString("0.00", CultureInfo.InvariantCulture), minConf.ToString("0.00", CultureInfo.InvariantCulture)),
                    Msg.T("engine.intent.checkTheAudioIsThereA", "sesi kontrol edin (vuruş var mı?); yine de koymak için minConfidence 0 verin"), p + ".minConfidence");
                return null;
            }
            int every = Every(a);
            var filter = new BeatPlacement.Filter
            {
                Every = every,
                MinStrength = a["minStrength"] != null ? CommandContext.Double(a, "minStrength") : 0,
                AccentsOnly = a["accentsOnly"] != null && (bool)a["accentsOnly"]
            };
            List<ProjectBeat> chosen = BeatPlacement.Select(ProjectAnalysis.BeatsInProject(doc, src), filter).Where(b => b.AtMs >= From(a) && b.AtMs <= To(a)).ToList();
            SelectedCount = chosen.Count;
            if (chosen.Count <= IntentCommands.MaxPlaced) return chosen;
            Err(ErrorCodes.OutOfRange, Msg.T("engine.intent.beatsSelectedOneCommandPlacesAt", "{0} vuruş seçildi; tek komutta en çok {1} öğe konur.", chosen.Count, IntentCommands.MaxPlaced),
                Msg.Concat(every < 4 ? Msg.T("engine.common.tryEvery", "every {0} deneyin, ", every == 1 ? 2 : 4) : null, Msg.T("engine.intent.narrowRangeOrKeepStrongBeats", "fromMs/toMs ile aralığı daraltın ya da minStrength/accentsOnly ile yalnız güçlü vuruşları seçin")), p + ".every");
            return null;
        }

        private static int Every(JObject a) { return a["every"] != null ? (int)CommandContext.Long(a, "every") : 1; }
        private static long From(JObject a) { return a["fromMs"] != null ? CommandContext.Long(a, "fromMs") : 0; }
        private static long To(JObject a) { return a["toMs"] != null ? CommandContext.Long(a, "toMs") : long.MaxValue; }
    }
}
