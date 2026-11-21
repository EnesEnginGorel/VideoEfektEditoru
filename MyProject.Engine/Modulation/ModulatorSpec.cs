using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G60 modülatör: bir sayının (hedef) üstüne zamanla değişen bir SİNYAL ekler.
    ///   değer = (taban değer ya da keyframe değeri) + amount · sinyal(t)
    /// Sinyal beat ve level için 0–1, lfo ve noise için −1–1'dir. Sonuç hedefin geçerli aralığına kıstırılır.
    /// Keyframe'in "otomatik" hâli gibi düşünün: keyframe'de değeri siz zamana dizersiniz, modülatörde müzik/salınım/gürültü dizer.
    /// Biçimin tek tanımı docs\PROJE_BICIMI.md (modulators).
    /// </summary>
    public sealed class ModulatorSpec
    {
        public const string Beat = "beat", Level = "level", Lfo = "lfo", Noise = "noise";
        public static readonly string[] Sources = { Beat, Level, Lfo, Noise };
        public static readonly string[] Bands = { "full", "bass", "mid", "high" };
        public static readonly string[] Shapes = { "sine", "triangle", "square", "saw" };
        public static readonly int[] EveryValues = { 1, 2, 4 };

        public const int DefaultDecayMs = 180, MinDecayMs = 10, MaxDecayMs = 5000;
        public const string DefaultCurve = "outQuad";
        public const int DefaultSmoothMs = 60, MaxSmoothMs = 2000;
        public const double MinLfoHz = 0.05, MaxLfoHz = 20.0, MinNoiseHz = 0.1, MaxNoiseHz = 30.0;
        public const double MaxAmount = 1e6;

        /// <summary>Hedef yol (AnimPaths adı): "params.amplitude", "intensity", "transform.scale", kamerada "zoom"…</summary>
        public string Target { get; set; }
        /// <summary>beat | level | lfo | noise</summary>
        public string Source { get; set; }
        /// <summary>Sinyalin hedefe en çok ekleyeceği miktar (hedefin kendi biriminde; negatif olabilir = çıkarır).</summary>
        public double Amount { get; set; }

        // ---- beat: vuruş anında 1, decayMs içinde curve ile 0'a iner
        public int DecayMs { get; set; } = DefaultDecayMs;
        public string Curve { get; set; } = DefaultCurve;
        /// <summary>1 = her vuruş, 2 = her ikinci, 4 = her dördüncü (ilk downbeat'ten sayılır).</summary>
        public int Every { get; set; } = 1;
        public bool AccentsOnly { get; set; }
        /// <summary>true: tepe vuruşun şiddetiyle (0–1) çarpılır; false: her vuruş tam tepe.</summary>
        public bool UseStrength { get; set; }

        // ---- level
        public string Band { get; set; } = "full";
        public int SmoothMs { get; set; } = DefaultSmoothMs;

        // ---- beat ve level: hangi medyanın analizi (null = projedeki ilk ses taşıyan medya, müzik izi önce)
        public string Media { get; set; }

        // ---- lfo
        public double LfoHz { get; set; } = 1.0;
        public string LfoShape { get; set; } = "sine";
        /// <summary>Başlangıç evresi 0–1 (1 = tam bir tur).</summary>
        public double LfoPhase { get; set; }

        // ---- noise
        public double NoiseHz { get; set; } = 4.0;
        public int NoiseSeed { get; set; } = 1;

        public ModulatorSpec Clone()
        {
            return (ModulatorSpec)MemberwiseClone();
        }

        /// <summary>Beat/level kaynağı analiz (ses) ister.</summary>
        public bool NeedsAnalysis { get { return Source == Beat || Source == Level; } }

        // ---------------------------------------------------------------- Hedef kuralları

        /// <summary>Ses (volume) ve hız (speed) modüle EDİLEMEZ: dışa aktarmada ses ayrı karıştırılır, hız zaman çizgisinin uzunluğunu belirler.</summary>
        private static readonly string[] NotModulatable = { "speed", "volume" };

        /// <summary>Öğede modüle edilebilen yollar (keyframe'lenebilenlerden speed/volume çıkarılmış).</summary>
        public static List<string> ValidTargets(IAnimatable owner)
        {
            return AnimPaths.For(owner).Where(p => !NotModulatable.Contains(p)).ToList();
        }

        /// <summary>Kısa adlar: scale, rotation, opacity, x, y (klip/yazıda transform.*; kamerada scale = zoom).</summary>
        public static string ExpandAlias(IAnimatable owner, string target)
        {
            if (target == null) return null;
            bool camera = owner is CameraData;
            switch (target)
            {
                case "scale": return camera ? "zoom" : "transform.scale";
                case "rotation": return camera ? "rotationDeg" : "transform.rotationDeg";
                case "rotationDeg": return camera ? "rotationDeg" : "transform.rotationDeg";
                case "opacity": return camera ? target : "transform.opacity";
                case "x": return camera ? "x" : (owner is EffectItem ? target : "transform.x");
                case "y": return camera ? "y" : (owner is EffectItem ? target : "transform.y");
                case "zoom": return target;
            }
            if (owner is CameraData && target.StartsWith("camera.", StringComparison.Ordinal)) return target.Substring(7);
            return target;
        }

        /// <summary>Hedef bu öğede geçerli mi? Geçerliyse null, değilse Türkçe açıklama (+ "bunu mu demek istediniz" + geçerli yollar). canonical = kısa ad açılmış yol.</summary>
        public static string CheckTarget(IAnimatable owner, string target, out string canonical)
        {
            string hint;
            return CheckTarget(owner, target, out canonical, out hint);
        }

        /// <summary>hint: nasıl düzelir ("bunu mu demek istediniz" + geçerli hedefler).</summary>
        public static string CheckTarget(IAnimatable owner, string target, out string canonical, out string hint)
        {
            canonical = ExpandAlias(owner, target);
            List<string> valid = ValidTargets(owner);
            hint = null;
            if (canonical != null && valid.Contains(canonical)) return null;
            if (canonical != null && NotModulatable.Contains(canonical))
            {
                hint = "modüle edilebilen yollar: " + string.Join(", ", valid);
                return "'" + canonical + "' modüle edilemez (ses dışa aktarmada ayrı karıştırılır, hız klibin uzunluğunu belirler).";
            }
            hint = Suggest.Hint(canonical ?? "", valid, "geçerli hedefler");
            if (!hint.StartsWith("geçerli", StringComparison.Ordinal)) hint += " (geçerli hedefler: " + string.Join(", ", valid) + ")";
            return "'" + target + "' bu öğede modüle edilebilen bir sayı değil.";
        }

        // ---------------------------------------------------------------- Doğrulama (hedef dışındaki alanlar)

        /// <summary>Alanlar kurallı mı? Değilse Türkçe açıklama (ne yanlış + geçerli aralık), kurallıysa null. Yalnız kaynağın kendi alanları denetlenir.</summary>
        public string Validate()
        {
            string field, hint;
            return Validate(out field, out hint);
        }

        /// <summary>field: hatalı alanın yolu ("beat.every", "amount"); hint: geçerli değerler / "bunu mu demek istediniz".</summary>
        public string Validate(out string field, out string hint)
        {
            field = null;
            hint = null;
            if (Array.IndexOf(Sources, Source) < 0)
            {
                field = "source"; hint = "geçerli kaynaklar: " + string.Join(", ", Sources) + "." + NearHint(Source, Sources);
                return "source '" + Source + "' geçersiz.";
            }
            if (double.IsNaN(Amount) || double.IsInfinity(Amount) || Math.Abs(Amount) > MaxAmount)
            {
                field = "amount"; hint = "geçerli aralık -" + Suggest.Num(MaxAmount) + ".." + Suggest.Num(MaxAmount);
                return "amount sonlu bir sayı olmalı, verilen " + Suggest.Num(Amount) + ".";
            }
            switch (Source)
            {
                case Beat:
                    if (DecayMs < MinDecayMs || DecayMs > MaxDecayMs)
                    {
                        field = "beat.decayMs"; hint = "geçerli aralık " + MinDecayMs + ".." + MaxDecayMs + " ms (180 = kısa vuruş hissi)";
                        return "beat.decayMs " + MinDecayMs + ".." + MaxDecayMs + " ms arasında olmalı, verilen " + DecayMs + ". Vuruştan sonra sinyalin kaç ms'de sönüp 0'a ineceğidir.";
                    }
                    string ce;
                    if (!Easing.IsValid(Curve, out ce)) { field = "beat.curve"; hint = "eğri adları: listCurves"; return "beat.curve: " + ce; }
                    if (Array.IndexOf(EveryValues, Every) < 0)
                    {
                        field = "beat.every"; hint = "geçerli değerler: 1 (her vuruş), 2 (her ikinci), 4 (her dördüncü/downbeat)";
                        return "beat.every 1, 2 ya da 4 olmalı, verilen " + Every + ".";
                    }
                    break;
                case Level:
                    if (Array.IndexOf(Bands, Band) < 0)
                    {
                        field = "level.band"; hint = "geçerli bantlar: " + string.Join(", ", Bands) + " (bass ≤ 150 Hz, mid 150 Hz–2 kHz, high 2 kHz üstü)." + NearHint(Band, Bands);
                        return "level.band '" + Band + "' geçersiz.";
                    }
                    if (SmoothMs < 0 || SmoothMs > MaxSmoothMs)
                    {
                        field = "level.smoothMs"; hint = "geçerli aralık 0.." + MaxSmoothMs + " ms (0 = yumuşatma yok)";
                        return "level.smoothMs 0.." + MaxSmoothMs + " ms arasında olmalı, verilen " + SmoothMs + ".";
                    }
                    break;
                case Lfo:
                    if (!(LfoHz >= MinLfoHz && LfoHz <= MaxLfoHz))
                    {
                        field = "lfo.hz"; hint = "geçerli aralık " + Suggest.Num(MinLfoHz) + ".." + Suggest.Num(MaxLfoHz) + " Hz (saniyedeki salınım sayısı)";
                        return "lfo.hz " + Suggest.Num(MinLfoHz) + ".." + Suggest.Num(MaxLfoHz) + " arasında olmalı, verilen " + Suggest.Num(LfoHz) + ".";
                    }
                    if (Array.IndexOf(Shapes, LfoShape) < 0)
                    {
                        field = "lfo.shape"; hint = "geçerli şekiller: " + string.Join(", ", Shapes) + "." + NearHint(LfoShape, Shapes);
                        return "lfo.shape '" + LfoShape + "' geçersiz.";
                    }
                    if (!(LfoPhase >= 0 && LfoPhase <= 1))
                    {
                        field = "lfo.phase"; hint = "geçerli aralık 0..1 (1 = tam tur)";
                        return "lfo.phase 0..1 arasında olmalı, verilen " + Suggest.Num(LfoPhase) + ".";
                    }
                    break;
                case Noise:
                    if (!(NoiseHz >= MinNoiseHz && NoiseHz <= MaxNoiseHz))
                    {
                        field = "noise.hz"; hint = "geçerli aralık " + Suggest.Num(MinNoiseHz) + ".." + Suggest.Num(MaxNoiseHz) + " Hz (saniyedeki yeni değer sayısı)";
                        return "noise.hz " + Suggest.Num(MinNoiseHz) + ".." + Suggest.Num(MaxNoiseHz) + " arasında olmalı, verilen " + Suggest.Num(NoiseHz) + ".";
                    }
                    break;
            }
            return null;
        }

        private static string NearHint(string value, string[] valid)
        {
            string near = Suggest.Closest(value ?? "", valid);
            return near != null ? " bunu mu demek istediniz: '" + near + "'?" : "";
        }

        // ---------------------------------------------------------------- JSON

        private static readonly string[] BeatKeys = { "decayMs", "curve", "every", "accentsOnly", "useStrength", "media" };
        private static readonly string[] LevelKeys = { "band", "smoothMs", "media" };
        private static readonly string[] LfoKeys = { "hz", "shape", "phase" };
        private static readonly string[] NoiseKeys = { "hz", "seed" };
        private static readonly string[] TopKeys = { "target", "source", "amount", "beat", "level", "lfo", "noise" };

        /// <summary>Belge JSON'una yazılan biçim (alan sırası sabit; yalnız kaynağın kendi nesnesi yazılır).</summary>
        public JObject ToJson()
        {
            var o = new JObject { ["target"] = Target, ["source"] = Source, ["amount"] = Suggest.NumToken(Amount) };
            switch (Source)
            {
                case Beat:
                    var b = new JObject { ["decayMs"] = DecayMs, ["curve"] = Curve, ["every"] = Every, ["accentsOnly"] = AccentsOnly };
                    if (UseStrength) b["useStrength"] = true;
                    if (Media != null) b["media"] = Media;
                    o["beat"] = b;
                    break;
                case Level:
                    var l = new JObject { ["band"] = Band, ["smoothMs"] = SmoothMs };
                    if (Media != null) l["media"] = Media;
                    o["level"] = l;
                    break;
                case Lfo:
                    o["lfo"] = new JObject { ["hz"] = Suggest.NumToken(LfoHz), ["shape"] = LfoShape, ["phase"] = Suggest.NumToken(LfoPhase) };
                    break;
                case Noise:
                    o["noise"] = new JObject { ["hz"] = Suggest.NumToken(NoiseHz), ["seed"] = NoiseSeed };
                    break;
            }
            return o;
        }

        /// <summary>
        /// JSON'dan okur ve doğrular. Hata varsa errors'a yazar ve null döner. Hedef bu öğede geçerli olmalı (kısa adlar açılır).
        /// path = hata yolu ("tracks[0].items[2].modulators[0]").
        /// </summary>
        public static ModulatorSpec FromJson(JToken token, IAnimatable owner, string path, List<EngineError> errors)
        {
            var o = token as JObject;
            if (o == null) { errors.Add(new EngineError(ErrorCodes.BadType, "'" + path + "' nesne olmalı.", "{\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":0.3,\"lfo\":{\"hz\":1}}", path)); return null; }
            int before = errors.Count;
            foreach (JProperty p in o.Properties())
                if (Array.IndexOf(TopKeys, p.Name) < 0)
                    errors.Add(new EngineError(ErrorCodes.UnknownArg, "'" + path + "." + p.Name + "' bilinmeyen alan.", Suggest.Hint(p.Name, TopKeys, "geçerli alanlar"), path + "." + p.Name));
            var m = new ModulatorSpec();

            string target = o["target"] != null && o["target"].Type == JTokenType.String ? (string)o["target"] : null;
            if (target == null) errors.Add(new EngineError(ErrorCodes.MissingArg, "'" + path + ".target' eksik (metin olmalı).", "geçerli hedefler: " + string.Join(", ", ValidTargets(owner)), path + ".target"));
            else
            {
                string canon, thint;
                string terr = CheckTarget(owner, target, out canon, out thint);
                if (terr != null) errors.Add(new EngineError(ErrorCodes.UnknownPath, terr, thint, path + ".target"));
                else m.Target = canon;
            }
            string source = o["source"] != null && o["source"].Type == JTokenType.String ? (string)o["source"] : null;
            if (source == null) errors.Add(new EngineError(ErrorCodes.MissingArg, "'" + path + ".source' eksik.", "geçerli kaynaklar: " + string.Join(", ", Sources), path + ".source"));
            else m.Source = source;
            JToken am = o["amount"];
            if (am == null || (am.Type != JTokenType.Integer && am.Type != JTokenType.Float))
                errors.Add(new EngineError(ErrorCodes.MissingArg, "'" + path + ".amount' sayı olmalı.", "örn. \"amount\": 18", path + ".amount"));
            else m.Amount = Suggest.ToDouble(am);

            if (source != null && Array.IndexOf(Sources, source) >= 0)
            {
                JToken sub = o[source];
                if (sub != null && sub.Type != JTokenType.Null && !(sub is JObject))
                    errors.Add(new EngineError(ErrorCodes.BadType, "'" + path + "." + source + "' nesne olmalı.", null, path + "." + source));
                else
                {
                    var so = sub as JObject ?? new JObject();   // alt nesne yoksa hepsi varsayılan
                    string[] keys = source == Beat ? BeatKeys : source == Level ? LevelKeys : source == Lfo ? LfoKeys : NoiseKeys;
                    string sp = path + "." + source;
                    foreach (JProperty p in so.Properties())
                        if (Array.IndexOf(keys, p.Name) < 0)
                            errors.Add(new EngineError(ErrorCodes.UnknownArg, "'" + sp + "." + p.Name + "' bilinmeyen alan.", Suggest.Hint(p.Name, keys, "geçerli alanlar"), sp + "." + p.Name));
                    ReadSub(m, so, sp, errors);
                }
            }
            if (errors.Count == before)
            {
                string field, vhint;
                string verr = m.Validate(out field, out vhint);
                if (verr != null) errors.Add(new EngineError(ErrorCodes.InvalidValue, verr, vhint, path + "." + field));   // alan yolu: "<öğe>.beat.every"
            }
            return errors.Count == before ? m : null;
        }

        private static void ReadSub(ModulatorSpec m, JObject so, string sp, List<EngineError> errors)
        {
            switch (m.Source)
            {
                case Beat:
                    ReadInt(so, "decayMs", sp, errors, v => m.DecayMs = v);
                    ReadStr(so, "curve", sp, errors, v => m.Curve = v);
                    ReadInt(so, "every", sp, errors, v => m.Every = v);
                    ReadBool(so, "accentsOnly", sp, errors, v => m.AccentsOnly = v);
                    ReadBool(so, "useStrength", sp, errors, v => m.UseStrength = v);
                    ReadStr(so, "media", sp, errors, v => m.Media = v);
                    break;
                case Level:
                    ReadStr(so, "band", sp, errors, v => m.Band = v);
                    ReadInt(so, "smoothMs", sp, errors, v => m.SmoothMs = v);
                    ReadStr(so, "media", sp, errors, v => m.Media = v);
                    break;
                case Lfo:
                    ReadNum(so, "hz", sp, errors, v => m.LfoHz = v);
                    ReadStr(so, "shape", sp, errors, v => m.LfoShape = v);
                    ReadNum(so, "phase", sp, errors, v => m.LfoPhase = v);
                    break;
                case Noise:
                    ReadNum(so, "hz", sp, errors, v => m.NoiseHz = v);
                    ReadInt(so, "seed", sp, errors, v => m.NoiseSeed = v);
                    break;
            }
        }

        private static void ReadInt(JObject o, string name, string sp, List<EngineError> errors, Action<int> set)
        {
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null) return;
            double d;
            if (t.Type != JTokenType.Integer && !(t.Type == JTokenType.Float && (d = (double)t) == Math.Floor(d)))
            { errors.Add(new EngineError(ErrorCodes.BadType, "'" + sp + "." + name + "' tamsayı olmalı, verilen " + t.ToString(Newtonsoft.Json.Formatting.None) + ".", null, sp + "." + name)); return; }
            set((int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Suggest.ToDouble(t))));
        }

        private static void ReadNum(JObject o, string name, string sp, List<EngineError> errors, Action<double> set)
        {
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null) return;
            if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)
            { errors.Add(new EngineError(ErrorCodes.BadType, "'" + sp + "." + name + "' sayı olmalı, verilen " + t.ToString(Newtonsoft.Json.Formatting.None) + ".", null, sp + "." + name)); return; }
            set(Suggest.ToDouble(t));
        }

        private static void ReadStr(JObject o, string name, string sp, List<EngineError> errors, Action<string> set)
        {
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null) return;
            if (t.Type != JTokenType.String)
            { errors.Add(new EngineError(ErrorCodes.BadType, "'" + sp + "." + name + "' metin olmalı, verilen " + t.ToString(Newtonsoft.Json.Formatting.None) + ".", null, sp + "." + name)); return; }
            set((string)t);
        }

        private static void ReadBool(JObject o, string name, string sp, List<EngineError> errors, Action<bool> set)
        {
            JToken t = o[name];
            if (t == null || t.Type == JTokenType.Null) return;
            if (t.Type != JTokenType.Boolean)
            { errors.Add(new EngineError(ErrorCodes.BadType, "'" + sp + "." + name + "' true ya da false olmalı.", null, sp + "." + name)); return; }
            set((bool)t);
        }

        /// <summary>Okunabilir tek satır: "params.amplitude ← beat ×18 (decay 180 ms)". Arayüz ve belge özeti için.</summary>
        public string Describe()
        {
            string amt = Suggest.Num(Amount);
            switch (Source)
            {
                case Beat: return Target + " ← vuruş ×" + amt + " (" + DecayMs + " ms sönüm" + (Every > 1 ? ", her " + Every + ". vuruş" : "") + (AccentsOnly ? ", yalnız vurgular" : "") + ")";
                case Level: return Target + " ← ses düzeyi (" + Band + ") ×" + amt;
                case Lfo: return Target + " ← LFO " + LfoShape + " " + LfoHz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz ×" + amt;
                case Noise: return Target + " ← gürültü " + NoiseHz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz ×" + amt;
            }
            return Target + " ← " + Source;
        }
    }
}
