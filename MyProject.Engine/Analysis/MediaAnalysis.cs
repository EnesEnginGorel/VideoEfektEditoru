using System;
using System.Collections.Generic;
using System.Globalization;
using MyProject.Video.Analysis;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>Video analizindeki sahne kesmesi (kesmeden sonraki ilk karenin anı + ffmpeg sahne puanı 0–1; yoksa null).</summary>
    public sealed class SceneCutInfo
    {
        public long AtMs { get; set; }
        public double? Score { get; set; }
    }

    /// <summary>
    /// Bir medya dosyasının (ses ya da video) analizi: ses (vuruş, onset, sessizlik, ses yüksekliği) + video (sahne kesmeleri).
    /// Çalışma kopyasının yanında "&lt;dosya adı&gt;.analysis.json" olarak saklanır; biçimin tek tanımı docs\ANALIZ.md.
    /// Bütün zamanlar tamsayı ms ve alan adında birimle; JSON belirlenimlidir (aynı analiz → bayt bayt aynı dosya, saat/tarih yazılmaz).
    /// </summary>
    public sealed class MediaAnalysis
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        /// <summary>Çözümleyici sürümü (AudioAnalyzer.Version); algoritma değişince önbellek geçersiz olur.</summary>
        public int AnalyzerVersion { get; set; } = AudioAnalyzer.Version;

        // Kaynak parmak izi: eşleşmezse analiz yeniden hesaplanır
        public long SourceSizeBytes { get; set; }
        public long SourceModifiedUnixMs { get; set; }
        public long SourceDurationMs { get; set; }

        /// <summary>
        /// true: analiz sesten TAHMİN edilmedi, sesi üreten besteden KESİN yazıldı (kodla müzik). Böyle bir analizin üstüne
        /// "yeniden analiz et" (force) tahmin yazamaz. JSON'da yalnız true iken "exact" olarak durur.
        /// </summary>
        public bool Exact { get; set; }

        public List<string> Warnings { get; } = new List<string>();

        public bool HasAudio { get; set; }
        public double Bpm { get; set; }
        public double Confidence { get; set; }
        public List<BeatInfo> Beats { get; } = new List<BeatInfo>();
        public List<OnsetInfo> Onsets { get; } = new List<OnsetInfo>();
        public List<SilenceSpan> Silences { get; } = new List<SilenceSpan>();
        public double SilenceThresholdDb { get; set; } = SilenceDetector.DefaultThresholdDb;
        public long SilenceMinMs { get; set; } = SilenceDetector.DefaultMinMs;
        /// <summary>Ses yüksekliği; ses yoksa null.</summary>
        public LoudnessResult Loudness { get; set; }
        /// <summary>G60: 10 ms adımlı bant zarfları (full/bass/mid/high, 0–255); ses yoksa null. Modülatörün "level" kaynağı bunu okur.</summary>
        public LevelEnvelope Levels { get; set; }
        /// <summary>G77: müzik yapısı (bölümler + drop'lar); ses yoksa null.</summary>
        public MusicStructure Structure { get; set; }

        /// <summary>Video bölümü var mı (medya video türünde ve sahne taraması yapıldı).</summary>
        public bool HasVideo { get; set; }
        public List<SceneCutInfo> SceneCuts { get; } = new List<SceneCutInfo>();

        /// <summary>G86: an puanları (netlik/pozlama/hareket); istenene dek null. Eski dosyalarda yoktur ve analiz yine geçerlidir.</summary>
        public ClipScores ClipScore { get; set; }

        public JObject ToJObject()
        {
            var o = new JObject
            {
                ["schemaVersion"] = SchemaVersion,
                ["analyzerVersion"] = AnalyzerVersion,
                ["source"] = new JObject { ["sizeBytes"] = SourceSizeBytes, ["modifiedUnixMs"] = SourceModifiedUnixMs, ["durationMs"] = SourceDurationMs },
                ["warnings"] = new JArray(Warnings)
            };
            if (Exact) o["exact"] = true;   // yalnız üretilen müzikte: öteki analiz dosyaları eskisiyle aynı
            var audio = new JObject { ["hasAudio"] = HasAudio };
            if (HasAudio)
            {
                audio["bpm"] = Math.Round(Bpm, 1);
                audio["confidence"] = Math.Round(Confidence, 3);
                var beats = new JArray();
                foreach (BeatInfo b in Beats)
                    beats.Add(new JObject { ["atMs"] = b.AtMs, ["strength"] = Math.Round(b.Strength, 3), ["downbeat"] = b.Downbeat, ["accent"] = b.Accent });
                audio["beats"] = beats;
                var onsets = new JArray();
                foreach (OnsetInfo n in Onsets) onsets.Add(new JObject { ["atMs"] = n.AtMs, ["strength"] = Math.Round(n.Strength, 3) });
                audio["onsets"] = onsets;
                audio["silenceParams"] = new JObject { ["thresholdDb"] = SilenceThresholdDb, ["minMs"] = SilenceMinMs };
                var sil = new JArray();
                foreach (SilenceSpan s in Silences) sil.Add(new JObject { ["startMs"] = s.StartMs, ["endMs"] = s.EndMs });
                audio["silences"] = sil;
                if (Levels != null)
                {
                    // Bantlar base64 (her bayt = 10 ms'lik bir örnek, 0–255): 4 dk'lık parça ≈ 130 KB (sayı dizisi olsaydı ~600 KB)
                    audio["levels"] = new JObject
                    {
                        ["stepMs"] = Levels.StepMs,
                        ["count"] = Levels.Count,
                        ["encoding"] = "base64-u8",
                        ["full"] = Convert.ToBase64String(Levels.Full),
                        ["bass"] = Convert.ToBase64String(Levels.Bass),
                        ["mid"] = Convert.ToBase64String(Levels.Mid),
                        ["high"] = Convert.ToBase64String(Levels.High)
                    };
                }
                if (Structure != null)
                {
                    var secs = new JArray();
                    foreach (MusicSection sc in Structure.Sections)
                        secs.Add(new JObject { ["startMs"] = sc.StartMs, ["endMs"] = sc.EndMs, ["kind"] = sc.Kind, ["energy"] = Math.Round(sc.Energy, 3) });
                    var drops = new JArray();
                    foreach (MusicDrop dr in Structure.Drops)
                        drops.Add(new JObject { ["atMs"] = dr.AtMs, ["strength"] = Math.Round(dr.Strength, 3) });
                    audio["structure"] = new JObject { ["sections"] = secs, ["drops"] = drops };
                }
                if (Loudness != null)
                {
                    var st = new JArray();
                    foreach (LoudnessPoint p in Loudness.ShortTerm) st.Add(new JObject { ["atMs"] = p.AtMs, ["lufs"] = Math.Round(p.Lufs, 1) });
                    audio["loudness"] = new JObject
                    {
                        ["integratedLufs"] = Math.Round(Loudness.IntegratedLufs, 1),
                        ["lra"] = Math.Round(Loudness.Lra, 1),
                        ["truePeakDbtp"] = Math.Round(Loudness.TruePeakDbtp, 1),
                        ["shortTermLufs"] = st
                    };
                }
            }
            o["audio"] = audio;
            if (HasVideo)
            {
                var cuts = new JArray();
                foreach (SceneCutInfo c in SceneCuts)
                {
                    var j = new JObject { ["atMs"] = c.AtMs };
                    if (c.Score.HasValue) j["score"] = Math.Round(c.Score.Value, 3);
                    cuts.Add(j);
                }
                o["video"] = new JObject { ["sceneCuts"] = cuts };
            }
            if (ClipScore != null) o["clipScore"] = ClipScore.ToJObject();
            return o;
        }

        public string ToJson()
        {
            return ToJObject().ToString(Formatting.Indented);
        }

        /// <summary>JSON'dan okur; bozuksa ya da şema/çözümleyici sürümü bu koda uymuyorsa null (çağıran yeniden hesaplar).</summary>
        public static MediaAnalysis TryParse(string json)
        {
            try
            {
                JObject o = JObject.Parse(json);
                var a = new MediaAnalysis();
                a.SchemaVersion = (int)o["schemaVersion"];
                a.AnalyzerVersion = (int)o["analyzerVersion"];
                if (a.SchemaVersion != CurrentSchemaVersion || a.AnalyzerVersion != AudioAnalyzer.Version) return null;
                JObject src = (JObject)o["source"];
                a.SourceSizeBytes = (long)src["sizeBytes"];
                a.SourceModifiedUnixMs = (long)src["modifiedUnixMs"];
                a.SourceDurationMs = (long)src["durationMs"];
                foreach (JToken w in (JArray)o["warnings"]) a.Warnings.Add((string)w);
                a.Exact = (bool?)o["exact"] ?? false;

                JObject audio = (JObject)o["audio"];
                a.HasAudio = (bool)audio["hasAudio"];
                if (a.HasAudio)
                {
                    a.Bpm = (double)audio["bpm"];
                    a.Confidence = (double)audio["confidence"];
                    foreach (JObject b in (JArray)audio["beats"])
                        a.Beats.Add(new BeatInfo { AtMs = (long)b["atMs"], Strength = (double)b["strength"], Downbeat = (bool)b["downbeat"], Accent = (bool)b["accent"] });
                    foreach (JObject n in (JArray)audio["onsets"])
                        a.Onsets.Add(new OnsetInfo { AtMs = (long)n["atMs"], Strength = (double)n["strength"] });
                    JObject sp = (JObject)audio["silenceParams"];
                    a.SilenceThresholdDb = (double)sp["thresholdDb"];
                    a.SilenceMinMs = (long)sp["minMs"];
                    foreach (JObject s in (JArray)audio["silences"])
                        a.Silences.Add(new SilenceSpan { StartMs = (long)s["startMs"], EndMs = (long)s["endMs"] });
                    JObject lv = audio["levels"] as JObject;
                    if (lv == null) return null;   // G60: zarfsız (eski) dosya geçersiz; analyzerVersion zaten uyuşmazdı, bu ikinci güvence
                    a.Levels = new LevelEnvelope
                    {
                        StepMs = (int)lv["stepMs"],
                        Full = Convert.FromBase64String((string)lv["full"]),
                        Bass = Convert.FromBase64String((string)lv["bass"]),
                        Mid = Convert.FromBase64String((string)lv["mid"]),
                        High = Convert.FromBase64String((string)lv["high"])
                    };
                    JObject stj = audio["structure"] as JObject;   // G77: isteğe bağlı (eski sürümler zaten analyzerVersion ile elenir; elle kurulmuş analizde olmayabilir)
                    if (stj != null)
                    {
                        a.Structure = new MusicStructure();
                        foreach (JObject sc in (JArray)stj["sections"])
                            a.Structure.Sections.Add(new MusicSection { StartMs = (long)sc["startMs"], EndMs = (long)sc["endMs"], Kind = (string)sc["kind"], Energy = (double)sc["energy"] });
                        foreach (JObject dr in (JArray)stj["drops"])
                            a.Structure.Drops.Add(new MusicDrop { AtMs = (long)dr["atMs"], Strength = (double)dr["strength"] });
                    }
                    JObject l = audio["loudness"] as JObject;
                    if (l != null)
                    {
                        a.Loudness = new LoudnessResult { IntegratedLufs = (double)l["integratedLufs"], Lra = (double)l["lra"], TruePeakDbtp = (double)l["truePeakDbtp"] };
                        foreach (JObject p in (JArray)l["shortTermLufs"])
                            a.Loudness.ShortTerm.Add(new LoudnessPoint { AtMs = (long)p["atMs"], Lufs = (double)p["lufs"] });
                    }
                }
                JObject video = o["video"] as JObject;
                if (video != null)
                {
                    a.HasVideo = true;
                    foreach (JObject c in (JArray)video["sceneCuts"])
                        a.SceneCuts.Add(new SceneCutInfo { AtMs = (long)c["atMs"], Score = c["score"] == null ? (double?)null : (double)c["score"] });
                }
                a.ClipScore = ClipScores.FromJObject(o["clipScore"] as JObject);   // sürümü eskiyse null: yalnız puanlar yeniden hesaplanır
                return a;
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidCastException || ex is NullReferenceException || ex is ArgumentException || ex is FormatException)
            {
                return null;
            }
        }

        /// <summary>Çalışma kopyasındaki medya yolu için analiz dosyası yolu: "&lt;aynı klasör&gt;\&lt;dosya adı uzantılı&gt;.analysis.json".</summary>
        public static string SidecarPath(string mediaPath)
        {
            return mediaPath + ".analysis.json";
        }

        internal static string Inv(long v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }
    }
}
