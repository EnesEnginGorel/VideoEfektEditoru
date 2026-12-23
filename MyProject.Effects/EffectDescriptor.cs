using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects
{
    public sealed class DescriptorResult
    {
        public bool Success { get { return Descriptor != null && Errors.Count == 0; } }
        public EffectDescriptor Descriptor { get; internal set; }
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Bir .sksl efekt dosyasının "anlamı": üst bilgi (meta) + kullanıcı parametreleri + dosyanın tamamı.
    /// Biçimin tek tanımı docs\EFEKT_YAZMA.md'dir.
    /// </summary>
    public sealed class EffectDescriptor
    {
        public const int SupportedSchemaVersion = 1;

        /// <summary>"Güç" (uIntensity) için motorun kabul ettiği en büyük değer: üst bilgide "intensityMax" yoksa budur.</summary>
        public const double DefaultIntensityMax = 4.0;
        /// <summary>
        /// G70: üst bilgideki "intensityMax": bu efektte Güç'ün görüntüyü hâlâ değiştirdiği en büyük değer (1..4). Çoğu "renk" efekti
        /// karışım oranını clamp(uEnv · uIntensity, 0, 1) ile hesaplar: oran 1 (= %100 efekt) olunca daha fazlası yoktur → 1.
        /// Arayüz "Güç" kaydırıcısını bu sınıra kadar açar; komutlar daha büyük değeri yine kabul eder (yalnız uyarır).
        /// </summary>
        public double IntensityMax { get; set; } = DefaultIntensityMax;

        public EffectMeta Meta { get; set; }
        /// <summary>Dosyanın tamamı (üst bilgi dahil) — derlenen metin budur, hata satırları dosya satırlarıdır.</summary>
        public string Sksl { get; set; }
        public List<EffectParam> Params { get; set; } = new List<EffectParam>();
        /// <summary>Üst bilgideki "handles": önizlemede sürüklenebilir noktalar (nokta/yarıçap/açı). Yoksa boş liste.</summary>
        public List<EffectHandle> Handles { get; set; } = new List<EffectHandle>();
        /// <summary>Üst bilgideki "styles": hızlı stil kartları. Yoksa boş liste.</summary>
        public List<EffectStyle> Styles { get; set; } = new List<EffectStyle>();
        /// <summary>G58: "// @pass" bölümleri (çok geçişli efekt). Boş liste = klasik tek geçiş. docs\EFEKT_YAZMA.md §14.</summary>
        public List<EffectPassSpec> Passes { get; set; } = new List<EffectPassSpec>();
        public bool IsMultiPass { get { return Passes.Count > 0; } }
        /// <summary>G53: dosya bir klip arası GEÇİŞ mi ("kind": "transition")? Değilse klasik efekt.</summary>
        public bool IsTransition { get { return Meta != null && Meta.Kind == EffectMeta.TransitionKind; } }
        /// <summary>G59: dosya bir ÜRETİCİ mi ("kind": "generator")? Girdi görüntüsü yoktur; zaman çizgisinde klip olarak durur.</summary>
        public bool IsGenerator { get { return Meta != null && Meta.Kind == EffectMeta.GeneratorKind; } }

        private static readonly Regex HeaderRegex = new Regex(@"\A\s*/\*\s*(\{.*?\})\s*\*/", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex UniformRegex = new Regex(@"^\s*uniform\s+(\w+)\s+(\w+)\s*;\s*(//(.*))?$", RegexOptions.Compiled);
        private static readonly Regex CodeRegex = new Regex(@"^[a-z][a-z0-9_]*$", RegexOptions.Compiled);
        // @etiket + isteğe bağlı değer: "tırnaklı metin" ya da boşluksuz sözcük (sonraki @etiketi değer saymaz)
        private static readonly Regex TagRegex = new Regex("@(\\w+)(?:\\s+(\"(?:[^\"\\\\]|\\\\.)*\"|[^\\s@\"]+))?", RegexOptions.Compiled);

        private static readonly string[] KnownTags = { "label", "min", "max", "default", "desc", "unit", "color", "choice", "int", "group", "dice", "showIf" };
        // @dice <min> <max>: iki sayı (TagRegex tek değer okuduğu için ayrı desen)
        private static readonly Regex DiceRegex = new Regex(@"@dice\s+([^\s@]+)\s+([^\s@]+)", RegexOptions.Compiled);
        private static readonly string[] KnownGroups = { "advanced" };
        // normal: efekt kareyi değiştirir; add/screen/multiply: efektin çıktısı (siyah zeminde ışık/renk) kareye bindirilir (EffectChain.ApplyOne)
        private static readonly string[] KnownBlends = { "normal", "add", "screen", "multiply" };

        /// <summary>
        /// Efekt dosyasını ayrıştırır. İstisna fırlatmaz; bulunan TÜM hataları satır numarasıyla toplar.
        /// </summary>
        public static DescriptorResult Parse(string sksl)
        {
            var result = new DescriptorResult();
            if (sksl == null) { result.Errors.Add("Efekt metni boş (null)."); return result; }
            sksl = sksl.TrimStart('﻿');

            var m = HeaderRegex.Match(sksl);
            if (!m.Success)
            {
                result.Errors.Add("Efekt dosyası /*{ ... }*/ üst bilgisiyle başlamalı. Örnek: /*{ \"schemaVersion\": 1, \"code\": \"benim_efektim\", \"name\": \"Adı\", ... }*/ (docs\\EFEKT_YAZMA.md §3).");
                return result;
            }

            JObject headerObject;
            var meta = ParseHeader(m.Groups[1].Value, LineOf(sksl, m.Groups[1].Index), result.Errors, out headerObject);
            // G58: @pass bölümleri (yoksa boş liste → eskisi gibi tek geçiş)
            var passErrors = new List<CompileError>();
            List<EffectPassSpec> passes = EffectPassSpec.ParseAll(sksl, passErrors);
            foreach (CompileError pe in passErrors) result.Errors.Add("Satır " + pe.Line + ": " + pe.Message);
            var parameters = ParseParams(sksl, m.Index + m.Length, result.Errors, passes);
            if (meta != null && meta.Kind == EffectMeta.TransitionKind) CheckTransitionBody(sksl, passes, result.Errors);   // G53
            if (meta != null && meta.Kind == EffectMeta.GeneratorKind)   // G59
            {
                CheckGeneratorBody(sksl, m.Index + m.Length, result.Errors);
                if (result.Errors.Count == 0) sksl = DeclareGeneratorInput(sksl, m.Index + m.Length, passes);
            }

            double intensityMax = headerObject != null && meta != null && meta.Kind != EffectMeta.TransitionKind
                ? ParseIntensityMax(headerObject["intensityMax"], result.Errors) : DefaultIntensityMax;   // G70 (geçişte Güç yoktur)

            // G57-A: handles ve styles parametrelere başvurur, bu yüzden parametrelerden sonra denetlenir
            List<EffectHandle> handles = new List<EffectHandle>();
            List<EffectStyle> styles = new List<EffectStyle>();
            if (headerObject != null && meta != null)
            {
                handles = EffectHandle.Parse(headerObject["handles"], parameters, result.Errors);
                styles = EffectStyle.Parse(headerObject["styles"], parameters, meta.Envelope, result.Errors);
            }

            if (result.Errors.Count == 0)
            {
                result.Descriptor = new EffectDescriptor { Meta = meta, Sksl = sksl, Params = parameters, Handles = handles, Styles = styles, Passes = passes, IntensityMax = intensityMax };
            }
            return result;
        }

        // G70: "intensityMax" isteğe bağlıdır. En az 1 (varsayılan Güç 1 her efektte geçerli kalsın), en çok 4 (komutların kabul ettiği üst sınır).
        private static double ParseIntensityMax(JToken t, List<string> errors)
        {
            if (t == null || t.Type == JTokenType.Null) return DefaultIntensityMax;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float)
            {
                double v = t.Value<double>();
                if (v >= 1.0 && v <= DefaultIntensityMax) return v;
            }
            errors.Add("Üst bilgi: 'intensityMax' = " + t.ToString(Formatting.None) + " geçersiz; 1..4 aralığında bir sayı olmalı (ör. \"intensityMax\": 1). " +
                       "Güç'ün bu değerden sonrası görüntüyü değiştirmiyorsa yazın; emin değilseniz satırı silin (varsayılan 4).");
            return DefaultIntensityMax;
        }

        /// <summary>Üst bilginin bittiği satır (1 tabanlı); üst bilgi yoksa 0. @pass satırları bundan sonra aranır.</summary>
        internal static int HeaderEndLine(string sksl)
        {
            Match m = HeaderRegex.Match(sksl.TrimStart('﻿'));
            return m.Success ? LineOf(sksl.TrimStart('﻿'), m.Index + m.Length) : 0;
        }

        /// <summary>Metindeki bir konumun 1 tabanlı satır numarası.</summary>
        private static int LineOf(string text, int index)
        {
            int line = 1;
            for (int i = 0; i < index && i < text.Length; i++) if (text[i] == '\n') line++;
            return line;
        }

        // ---------- Üst bilgi ----------

        private static EffectMeta ParseHeader(string json, int jsonStartLine, List<string> errors, out JObject o)
        {
            o = null;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                {
                    o = JObject.Load(reader);
                }
            }
            catch (JsonReaderException ex)
            {
                errors.Add("Satır " + (jsonStartLine + Math.Max(ex.LineNumber, 1) - 1) + ": üst bilgideki JSON geçersiz: " + ex.Message);
                return null;
            }

            var meta = new EffectMeta();
            int before = errors.Count;

            // schemaVersion: yoksa 1; desteklenenden büyükse reddet
            JToken sv = o["schemaVersion"];
            if (sv != null)
            {
                if (sv.Type != JTokenType.Integer) errors.Add("Üst bilgi: 'schemaVersion' tamsayı olmalı (şimdilik " + SupportedSchemaVersion + ").");
                else
                {
                    meta.SchemaVersion = sv.Value<int>();
                    if (meta.SchemaVersion > SupportedSchemaVersion)
                        errors.Add("Üst bilgi: schemaVersion " + meta.SchemaVersion + " desteklenmeyen sürüm (bu uygulama en çok " + SupportedSchemaVersion + " okur). Uygulamayı güncelleyin ya da dosyayı sürüm " + SupportedSchemaVersion + " biçimine çevirin.");
                    else if (meta.SchemaVersion < 1)
                        errors.Add("Üst bilgi: schemaVersion en az 1 olmalı.");
                }
            }

            meta.Code = RequiredString(o, "code", errors);
            if (meta.Code != null && !CodeRegex.IsMatch(meta.Code))
                errors.Add("Üst bilgi: 'code' (\"" + meta.Code + "\") geçersiz. Küçük harfle başlamalı; yalnız a-z, 0-9 ve _ içermeli (ör. \"shake\", \"film_grain\").");
            meta.Name = RequiredString(o, "name", errors);
            meta.Category = RequiredString(o, "category", errors);
            meta.Description = RequiredString(o, "description", errors);

            // G53: "kind" yoksa klasik efekt (aşağıdaki eski yol bayt bayt aynı); "transition" ise iki girdili geçiş
            string kind = OptionalString(o, "kind", errors);
            bool isTransition = false, isGenerator = false;
            if (kind != null && kind != "effect")
            {
                if (kind == EffectMeta.TransitionKind) isTransition = true;
                else if (kind == EffectMeta.GeneratorKind) isGenerator = true;   // G59
                else
                {
                    string guess = TextHelp.Closest(kind, new[] { "effect", "transition", "generator" });
                    errors.Add("Üst bilgi: 'kind' değeri \"" + kind + "\" geçersiz. Geçerli değerler: effect (varsayılan; yazmayabilirsiniz), transition, generator." +
                               (guess != null ? " Bunu mu demek istediniz: " + guess + "?" : ""));
                }
            }

            if (isTransition)
            {
                meta.Kind = EffectMeta.TransitionKind;
                meta.Blend = "normal";   // geçiş çıktısı karenin yerine geçer
                meta.Source = OptionalString(o, "source", errors);
                meta.License = OptionalString(o, "license", errors);
                ReadTransitionFields(o, meta, errors);
                return errors.Count == before ? meta : null;
            }

            meta.Blend = RequiredString(o, "blend", errors);
            if (meta.Blend != null && !KnownBlends.Contains(meta.Blend))
                errors.Add("Üst bilgi: 'blend' değeri \"" + meta.Blend + "\" desteklenmiyor. Geçerli değerler: " + string.Join(", ", KnownBlends) +
                           " (normal = efekt kareyi değiştirir; add/screen = siyah zeminde ışık ekler; multiply = karartır/renk filtresi).");

            meta.Source = OptionalString(o, "source", errors);
            meta.License = OptionalString(o, "license", errors);
            if (isGenerator)
            {
                // G59: üreticinin zarfı yoktur (klip boyunca tam güç); eski kodlar Envelope'un null olmamasına güvendiği için sentetik zarf atanır
                meta.Kind = EffectMeta.GeneratorKind;
                if (o["envelope"] != null) errors.Add("Üst bilgi: üretici dosyasında 'envelope' olmaz (üretici klip boyunca tam güçtedir; süresini klip belirler).");
                meta.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = GeneratorPreviewMs, DecayMs = 0, Curve = "linear" };
            }
            else meta.Envelope = ParseEnvelopeHeader(o["envelope"], errors);

            return errors.Count == before ? meta : null;
        }

        // ---------------------------------------------------------------- G59: üretici dosyası

        /// <summary>Üreticinin sentetik zarf süresi (ms): yalnız küçük resim / maliyet ölçümü gibi klibi olmayan yerlerde kullanılır.</summary>
        public const int GeneratorPreviewMs = 5000;

        private static readonly Regex BlockCommentRegex = new Regex(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex LineCommentRegex = new Regex(@"//[^\n]*", RegexOptions.Compiled);
        private static readonly Regex ShaderImageRegex = new Regex(@"\buniform\s+shader\s+image\s*;", RegexOptions.Compiled);
        private static readonly Regex ImageWordRegex = new Regex(@"\bimage\b", RegexOptions.Compiled);

        /// <summary>Yorumları atılmış kod (üst bilgi ve // satırları içinde geçen "image" sözcüğü kural ihlali sayılmasın).</summary>
        private static string StripComments(string code)
        {
            return LineCommentRegex.Replace(BlockCommentRegex.Replace(code, " "), "");
        }

        /// <summary>Üretici kuralı: kaynağı yoktur, bu yüzden 'image' girdisini okuyamaz (bildirmesine gerek yok, bildirse de okuyamaz).</summary>
        private static void CheckGeneratorBody(string sksl, int bodyStart, List<string> errors)
        {
            string code = ShaderImageRegex.Replace(StripComments(sksl.Substring(bodyStart)), "");
            if (ImageWordRegex.IsMatch(code))
                errors.Add("Üretici dosyası 'image' girdisini okuyamaz: üreticinin kaynağı yoktur (boş tuvalde çalışır). 'image' satırlarını kaldırıp rengi p ve uTime'dan hesaplayın. " +
                           "Var olan görüntüyü değiştirmek istiyorsanız bu bir efekttir: üst bilgideki \"kind\": \"generator\" alanını silin (docs\\EFEKT_YAZMA.md §17).");
        }

        /// <summary>
        /// Motorun efekt zinciri tek geçişli shader'a her zaman bir 'image' girdisi bağlar (boş/saydam kare); bildirim yoksa Skia hata verir.
        /// Yazar bununla uğraşmasın: bildirim üst bilginin bittiği satıra eklenir (satır numaraları DEĞİŞMEZ; derleme hataları yine doğru satırı gösterir).
        /// Çok geçişli (@pass) üreticide gerekmez: motor yalnız bildirilen girdileri bağlar.
        /// </summary>
        private static string DeclareGeneratorInput(string sksl, int headerEnd, List<EffectPassSpec> passes)
        {
            if (passes.Count > 0 || ShaderImageRegex.IsMatch(StripComments(sksl.Substring(headerEnd)))) return sksl;
            return sksl.Substring(0, headerEnd) + " uniform shader image;" + sksl.Substring(headerEnd);
        }

        // ---------- G53: geçiş dosyası ----------

        /// <summary>Geçişin en kısa ve en uzun süresi (ms).</summary>
        public const int MinTransitionMs = 50, MaxTransitionMs = 10000;

        private static readonly Regex ShaderFromRegex = new Regex(@"^\s*uniform\s+shader\s+from\s*;", RegexOptions.Multiline | RegexOptions.Compiled);
        private static readonly Regex ShaderToRegex = new Regex(@"^\s*uniform\s+shader\s+to\s*;", RegexOptions.Multiline | RegexOptions.Compiled);

        /// <summary>Geçişin üst bilgi alanları: durationMs (zorunlu), curve (isteğe bağlı). Zarf yoktur: sabit süreli sentetik zarf atanır (eski kodlar Envelope'un null olmamasına güvenir).</summary>
        private static void ReadTransitionFields(JObject o, EffectMeta meta, List<string> errors)
        {
            JToken dt = o["durationMs"];
            int dur = 0;
            if (dt == null) errors.Add("Üst bilgi: geçiş dosyasında 'durationMs' (varsayılan süre, tamsayı ms, " + MinTransitionMs + ".." + MaxTransitionMs + ") zorunlu. Örnek: \"durationMs\": 500");
            else if (dt.Type != JTokenType.Integer) errors.Add("Üst bilgi: 'durationMs' tamsayı milisaniye olmalı (ondalık değil), örn. 500.");
            else
            {
                long v = dt.Value<long>();
                if (v < MinTransitionMs || v > MaxTransitionMs) errors.Add("Üst bilgi: 'durationMs' = " + v + " geçersiz; " + MinTransitionMs + ".." + MaxTransitionMs + " ms aralığında olmalı.");
                else dur = (int)v;
            }
            meta.DurationMs = dur;

            JToken ct = o["curve"];
            if (ct != null)
            {
                string cerr;
                if (ct.Type != JTokenType.String) errors.Add("Üst bilgi: 'curve' metin olmalı (ilerleme eğrisi: inOutCubic, linear, outBack … ya da cubic-bezier(...)).");
                else if (!Easing.IsValid(ct.Value<string>(), out cerr)) errors.Add("Üst bilgi: curve: " + cerr);
                else meta.TransitionCurve = ct.Value<string>();
            }
            if (o["envelope"] != null) errors.Add("Üst bilgi: geçiş dosyasında 'envelope' olmaz (süreyi 'durationMs' belirler; ilerleme eğrisi için 'curve').");

            // Sentetik zarf: klasik efekt kodunun (liste, katalog) varsayılan süreyi okuyabilmesi için
            meta.Envelope = new EnvelopeSpec { AttackMs = 0, HoldMs = dur, DecayMs = 0, Curve = "linear" };
        }

        /// <summary>Geçiş gövdesi: 'uniform shader from;' ve 'uniform shader to;' bildirilmeli; @pass (çok geçişli) bu sürümde desteklenmez.</summary>
        private static void CheckTransitionBody(string sksl, List<EffectPassSpec> passes, List<string> errors)
        {
            if (passes.Count > 0)
                errors.Add("Geçiş dosyasında '// @pass' bölümü kullanılamaz (geçiş tek shader'dır; iki girdisi from ve to'dur). Çok geçişli efekt için docs\\EFEKT_YAZMA.md §14'e bakın.");
            if (!ShaderFromRegex.IsMatch(sksl))
                errors.Add("Geçiş dosyası 'uniform shader from;' (çıkan klibin karesi) bildirmeli. Gövde: half4 main(float2 p) { ... from.eval(p) ... to.eval(p) ... uProgress ... } (docs\\EFEKT_YAZMA.md §15).");
            if (!ShaderToRegex.IsMatch(sksl))
                errors.Add("Geçiş dosyası 'uniform shader to;' (giren klibin karesi) bildirmeli. Gövde: half4 main(float2 p) { ... from.eval(p) ... to.eval(p) ... uProgress ... } (docs\\EFEKT_YAZMA.md §15).");
        }

        private static string RequiredString(JObject o, string key, List<string> errors)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null)
            {
                errors.Add("Üst bilgi: '" + key + "' alanı eksik (zorunlu, docs\\EFEKT_YAZMA.md §3).");
                return null;
            }
            if (t.Type != JTokenType.String || string.IsNullOrWhiteSpace(t.Value<string>()))
            {
                errors.Add("Üst bilgi: '" + key + "' boş olmayan bir metin olmalı.");
                return null;
            }
            return t.Value<string>();
        }

        private static string OptionalString(JObject o, string key, List<string> errors)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type != JTokenType.String) { errors.Add("Üst bilgi: '" + key + "' metin olmalı."); return null; }
            return t.Value<string>();
        }

        private static EnvelopeSpec ParseEnvelopeHeader(JToken t, List<string> errors)
        {
            if (t == null || t.Type == JTokenType.Null)
            {
                errors.Add("Üst bilgi: 'envelope' alanı eksik. Örnek: \"envelope\": { \"attackMs\": 40, \"holdMs\": 0, \"decayMs\": 300, \"curve\": \"exp\" }");
                return null;
            }
            var eo = t as JObject;
            if (eo == null) { errors.Add("Üst bilgi: 'envelope' bir nesne olmalı: { \"attackMs\": ..., \"holdMs\": ..., \"decayMs\": ..., \"curve\": ... }"); return null; }

            var env = new EnvelopeSpec();
            int before = errors.Count;
            env.AttackMs = ReadMs(eo, "attackMs", true, errors);
            env.HoldMs = ReadMs(eo, "holdMs", false, errors);
            env.DecayMs = ReadMs(eo, "decayMs", true, errors);
            JToken c = eo["curve"];
            if (c != null)
            {
                if (c.Type != JTokenType.String) errors.Add("Üst bilgi: envelope.curve metin olmalı (sönüm eğrisi: exp, linear, smooth, bounce, inQuad … ya da cubic-bezier(...)).");
                else
                {
                    string cerr = EnvelopeSpec.CheckCurve(c.Value<string>());
                    if (cerr != null) errors.Add("Üst bilgi: envelope.curve: " + cerr);
                    else env.Curve = c.Value<string>();
                }
            }
            EnvelopeSpec.ReadExtras(eo, env, "Üst bilgi: envelope.", errors);
            return errors.Count == before ? env : null;
        }

        private static int ReadMs(JObject eo, string key, bool required, List<string> errors)
        {
            JToken t = eo[key];
            if (t == null)
            {
                if (required) errors.Add("Üst bilgi: envelope." + key + " eksik (tamsayı milisaniye).");
                return 0;
            }
            if (t.Type != JTokenType.Integer)
            {
                errors.Add("Üst bilgi: envelope." + key + " tamsayı milisaniye olmalı (ondalık değil), örn. 300.");
                return 0;
            }
            long v = t.Value<long>();
            if (v < 0 || v > 600000)
            {
                errors.Add("Üst bilgi: envelope." + key + " = " + v + " geçersiz; 0..600000 ms aralığında olmalı.");
                return 0;
            }
            return (int)v;
        }

        // ---------- Parametreler ----------

        private static List<EffectParam> ParseParams(string sksl, int startIndex, List<string> errors, List<EffectPassSpec> passes)
        {
            var list = new List<EffectParam>();
            string[] lines = sksl.Replace("\r\n", "\n").Split('\n');
            int firstLine = LineOf(sksl, startIndex); // üst bilginin bittiği satır; parametreler ondan sonra aranır
            // G58: çok geçişte aynı uniform birkaç bölümde bildirilebilir (her geçiş kendi uniform'larını bildirir); parametre TEK listede toplanır
            var firstSeen = new Dictionary<string, KeyValuePair<int, string>>();   // ad → (satır, tür)
            var bare = new Dictionary<string, bool>();                              // ad → ilk bildirimde hiç @işaret yok mu

            for (int i = firstLine - 1; i < lines.Length; i++)
            {
                var um = UniformRegex.Match(lines[i]);
                if (!um.Success) continue;
                string type = um.Groups[1].Value;
                string name = um.Groups[2].Value;
                int lineNo = i + 1;

                // Standart uniform'lar (u + BüyükHarf...) ve shader tipleri kullanıcı parametresi değildir
                if (type == "shader") continue;
                if (name.Length >= 2 && name[0] == 'u' && char.IsUpper(name[1])) continue;

                string comment = um.Groups[4].Success ? um.Groups[4].Value : "";
                bool isBare = comment.IndexOf('@') < 0;

                int existing = list.FindIndex(x => x.Name == name);
                if (existing >= 0 && passes.Count > 0)
                {
                    // Aynı ad başka bölümde yeniden bildirildi: yalnız TÜR ve (varsa) TANIM aynıysa geçerli
                    KeyValuePair<int, string> first = firstSeen[name];
                    string secName = SectionName(passes, lineNo), firstName = SectionName(passes, first.Key);
                    if (first.Value != type)
                        errors.Add("Satır " + lineNo + ": '" + name + "' parametresi '" + firstName + "' geçişinde " + first.Value + ", '" + secName + "' geçişinde " + type + " bildirilmiş (satır " + first.Key + "); tür aynı olmalı.");
                    else if (isBare) { /* yalın yeniden bildirim: ilk tanımı kullanır */ }
                    else if (bare[name])
                    {
                        // ilk bildirimde işaret yoktu, bu tam tanım: tam tanım geçerli olur
                        var np = ParseOneParam(type, name, comment, lineNo, errors);
                        if (np != null) { list[existing] = np; bare[name] = false; firstSeen[name] = new KeyValuePair<int, string>(lineNo, type); }
                    }
                    else
                    {
                        var np = ParseOneParam(type, name, comment, lineNo, errors);
                        if (np != null && !SameDefinition(list[existing], np))
                            errors.Add("Satır " + lineNo + ": '" + name + "' parametresi '" + secName + "' geçişinde '" + firstName + "' geçişindekinden (satır " + first.Key + ") FARKLI tanımlanmış. " +
                                       "Aynı tanımı kopyalayın ya da ikinci geçişte yalnız 'uniform " + type + " " + name + ";' yazın (işaretsiz).");
                    }
                    continue;
                }

                var p = ParseOneParam(type, name, comment, lineNo, errors);
                if (p == null) continue;
                if (existing >= 0) { errors.Add("Satır " + lineNo + ": '" + p.Name + "' parametresi iki kez tanımlanmış."); continue; }
                firstSeen[name] = new KeyValuePair<int, string>(lineNo, type);
                bare[name] = isBare;
                list.Add(p);
            }
            // G80: @showIf koşulları başka parametrelere başvurur → hepsi okunduktan sonra çözülür
            ShowIf.Resolve(list, firstSeen.ToDictionary(kv => kv.Key, kv => kv.Value.Key), errors);
            return list;
        }

        private static string SectionName(List<EffectPassSpec> passes, int lineNo)
        {
            int k = EffectPassSpec.SectionOf(passes, lineNo);
            return k < 0 ? "(ortak bölüm)" : passes[k].Name;
        }

        /// <summary>İki parametre tanımı aynı mı (ad, tür, aralık, varsayılan, birim, seçenekler, grup, zar)?</summary>
        private static bool SameDefinition(EffectParam a, EffectParam b)
        {
            if (a.Type != b.Type || a.Unit != b.Unit || a.Group != b.Group || a.IsInt != b.IsInt || a.HasDice != b.HasDice || a.ShowIfText != b.ShowIfText) return false;
            if (a.Label != b.Label || a.Description != b.Description) return false;
            if (a.Type == "color") return a.DefaultColor == b.DefaultColor;
            if (a.Min != b.Min || a.Max != b.Max || a.Default != b.Default || a.DiceMin != b.DiceMin || a.DiceMax != b.DiceMax) return false;
            if ((a.Choices == null) != (b.Choices == null)) return false;
            return a.Choices == null || a.Choices.SequenceEqual(b.Choices);
        }

        private static EffectParam ParseOneParam(string type, string name, string comment, int lineNo, List<string> errors)
        {
            string prefix = "Satır " + lineNo + ": ";
            int before = errors.Count;

            // Etiketleri topla
            var tags = new Dictionary<string, string>();
            foreach (Match tm in TagRegex.Matches(comment))
            {
                string tag = tm.Groups[1].Value;
                string value = tm.Groups[2].Success ? tm.Groups[2].Value : null;
                if (!KnownTags.Contains(tag))
                {
                    string guess = TextHelp.Closest(tag, KnownTags);
                    errors.Add(prefix + "'" + name + "' parametresinde bilinmeyen işaret '@" + tag + "'" +
                               (guess != null ? " — bunu mu demek istediniz: '@" + guess + "'?" : ".") +
                               " Geçerli işaretler: " + string.Join(", ", KnownTags.Select(k => "@" + k)) + ".");
                    continue;
                }
                if (value != null && value.StartsWith("\""))
                    value = value.Substring(1, value.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
                tags[tag] = value;
            }

            bool isColor = tags.ContainsKey("color");
            bool floatType = type == "float";
            bool vec3Type = type == "half3" || type == "float3";

            if (!floatType && !vec3Type)
            {
                errors.Add(prefix + "'" + name + "' parametresinin tipi (" + type + ") henüz desteklenmiyor. Desteklenen: float, half3/float3 + @color");
                return null;
            }
            if (vec3Type && !isColor)
            {
                errors.Add(prefix + "'" + name + "' parametresi " + type + " tipinde; renk seçici için satır sonuna @color ekleyin (ör. // @color @label \"Renk\" @default #FFFFFF).");
                return null;
            }
            if (floatType && isColor)
            {
                errors.Add(prefix + "'" + name + "' parametresi float ama @color işaretli; renk için half3 ya da float3 kullanın.");
                return null;
            }

            var p = new EffectParam { Name = name, Label = name, Description = "" };
            string v;
            if (tags.TryGetValue("label", out v)) { if (string.IsNullOrWhiteSpace(v)) errors.Add(prefix + "'" + name + "' için @label bir metin bekler: @label \"Genlik\""); else p.Label = v; }
            if (tags.TryGetValue("desc", out v)) { if (v == null) errors.Add(prefix + "'" + name + "' için @desc bir metin bekler: @desc \"Ne işe yarar\""); else p.Description = v; }

            if (tags.TryGetValue("unit", out v))
            {
                if (v != "px") errors.Add(prefix + "'" + name + "' için @unit değeri '" + v + "' geçersiz. Geçerli: px");
                else if (isColor) errors.Add(prefix + "'" + name + "' renk parametresinde @unit kullanılamaz.");
                else p.Unit = "px";
            }

            if (isColor)
            {
                p.Type = "color";
                p.DefaultColor = "#FFFFFF";
                string dc;
                if (tags.TryGetValue("default", out dc))
                {
                    if (dc == null || !TextHelp.HexColor.IsMatch(dc))
                        errors.Add(prefix + "'" + name + "' için @default \"" + dc + "\" geçerli bir renk değil. Biçim: #RRGGBB (ör. #FFF2C0).");
                    else p.DefaultColor = dc.ToUpperInvariant();
                }
                foreach (string bad in new[] { "min", "max", "choice", "int" })
                    if (tags.ContainsKey(bad)) errors.Add(prefix + "'" + name + "' renk parametresinde @" + bad + " anlamsız; kaldırın.");
            }
            else
            {
                p.Type = "float";
                p.Min = 0; p.Max = 1;
                double d;
                bool isChoice = tags.ContainsKey("choice");
                bool isInt = tags.ContainsKey("int");

                if (isChoice && isInt)
                    errors.Add(prefix + "'" + name + "' hem @choice hem @int işaretli; seçim zaten tamsayı sırasıdır, @int'i kaldırın.");
                if (isChoice)
                {
                    // Seçim: değer = 0'dan başlayan sıra; aralık seçenek sayısından kendiliğinden gelir
                    string raw = tags["choice"];
                    string[] opts = raw == null ? new string[0] : raw.Split('|').Select(s => s.Trim()).ToArray();
                    if (raw == null || opts.Length < 2 || opts.Any(s => s.Length == 0))
                        errors.Add(prefix + "'" + name + "' için @choice en az iki seçenek ister, '|' ile ayrılmış ve tırnaklı: @choice \"Kıvılcım|Konfeti|Yıldız\" (boş seçenek olamaz).");
                    else if (opts.Length > MaxChoices)
                        errors.Add(prefix + "'" + name + "' için @choice en çok " + MaxChoices + " seçenek alabilir, " + opts.Length + " verilmiş.");
                    else if (opts.Distinct(StringComparer.OrdinalIgnoreCase).Count() != opts.Length)
                        errors.Add(prefix + "'" + name + "' için @choice seçenek adları eşsiz olmalı: " + string.Join(" | ", opts) + ".");
                    else
                    {
                        p.Choices = opts;
                        p.Min = 0; p.Max = opts.Length - 1;
                        if (tags.ContainsKey("min") && ReadNumber(tags["min"], "min", name, prefix, errors, out d) && d != 0)
                            errors.Add(prefix + "'" + name + "' @choice ile @min çelişiyor: seçimde en küçük değer her zaman 0'dır (@min " + TextHelp.Num(d) + " kaldırılmalı).");
                        if (tags.ContainsKey("max") && ReadNumber(tags["max"], "max", name, prefix, errors, out d) && d != opts.Length - 1)
                            errors.Add(prefix + "'" + name + "' @choice ile @max çelişiyor: " + opts.Length + " seçenekle en büyük değer " + (opts.Length - 1) + " olmalı (@max " + TextHelp.Num(d) + " kaldırılmalı).");
                    }
                }
                else
                {
                    p.IsInt = isInt;
                    if (tags.ContainsKey("min") && ReadNumber(tags["min"], "min", name, prefix, errors, out d)) p.Min = d;
                    if (tags.ContainsKey("max") && ReadNumber(tags["max"], "max", name, prefix, errors, out d)) p.Max = d;
                    if (p.Min > p.Max)
                        errors.Add(prefix + "'" + name + "' için @min (" + TextHelp.Num(p.Min) + ") @max'tan (" + TextHelp.Num(p.Max) + ") büyük olamaz.");
                    if (isInt)
                        foreach (var kv in new[] { new KeyValuePair<string, double>("min", p.Min), new KeyValuePair<string, double>("max", p.Max) })
                            if (tags.ContainsKey(kv.Key) && kv.Value != Math.Floor(kv.Value))
                                errors.Add(prefix + "'" + name + "' @int işaretli; @" + kv.Key + " tamsayı olmalı (verilen " + TextHelp.Num(kv.Value) + ").");
                }

                p.Default = p.Min;
                if (tags.ContainsKey("default"))
                {
                    string dt = tags["default"];
                    int byName = -1;
                    if (p.Choices != null && dt != null) byName = Array.FindIndex(p.Choices, c => string.Equals(c, dt, StringComparison.OrdinalIgnoreCase));
                    if (byName >= 0) p.Default = byName;   // @default Konfeti → sıra numarası
                    else if (ReadNumber(dt, "default", name, prefix, errors, out d))
                    {
                        p.Default = d;
                        if (d < p.Min || d > p.Max)
                            errors.Add(prefix + "'" + name + "' için @default (" + TextHelp.Num(d) + ") @min..@max aralığının (" + TextHelp.Num(p.Min) + ".." + TextHelp.Num(p.Max) + ") dışında.");
                        else if ((p.IsInt || p.Choices != null) && d != Math.Floor(d))
                            errors.Add(prefix + "'" + name + "' " + (p.Choices != null ? "@choice" : "@int") + " işaretli; @default tamsayı olmalı (verilen " + TextHelp.Num(d) + ")" +
                                       (p.Choices != null ? ", seçenek sırası 0.." + (p.Choices.Length - 1) + " ya da seçenek adı." : "."));
                    }
                }
            }

            // @group
            if (tags.TryGetValue("group", out v))
            {
                if (v == null || !KnownGroups.Contains(v))
                    errors.Add(prefix + "'" + name + "' için @group değeri '" + v + "' geçersiz. Geçerli: " + string.Join(", ", KnownGroups) + " (örn. @group advanced → denetçide \"Gelişmiş\" altında).");
                else p.Group = v;
            }

            // @showIf "shape=1" (koşul sonradan, ShowIf.Resolve'da çözülür)
            if (tags.TryGetValue("showIf", out v))
            {
                if (string.IsNullOrWhiteSpace(v)) errors.Add(prefix + "'" + name + "' için @showIf bir koşul bekler: @showIf \"shape=1\" (birden çok değer \"shape=1|2\", eşit değil \"angle!=0\").");
                else p.ShowIfText = v;
            }

            // @dice min max
            if (tags.ContainsKey("dice"))
            {
                Match dm = DiceRegex.Match(comment);
                double lo, hi;
                if (isColor) errors.Add(prefix + "'" + name + "' renk parametresinde @dice desteklenmez; renk için hızlı stil kullanın.");
                else if (!dm.Success ||
                         !ReadNumber(dm.Groups[1].Value, "dice", name, prefix, errors, out lo) ||
                         !ReadNumber(dm.Groups[2].Value, "dice", name, prefix, errors, out hi))
                {
                    if (!dm.Success) errors.Add(prefix + "'" + name + "' için @dice iki sayı bekler: @dice 0.2 0.8 (en küçük ve en büyük).");
                }
                else
                {
                    lo = double.Parse(dm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    hi = double.Parse(dm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    if (lo > hi) errors.Add(prefix + "'" + name + "' için @dice en küçüğü (" + TextHelp.Num(lo) + ") en büyüğünden (" + TextHelp.Num(hi) + ") büyük olamaz.");
                    else if (lo < p.Min || hi > p.Max)
                        errors.Add(prefix + "'" + name + "' için @dice aralığı (" + TextHelp.Num(lo) + ".." + TextHelp.Num(hi) + ") @min..@max'ın (" + TextHelp.Num(p.Min) + ".." + TextHelp.Num(p.Max) + ") dışına taşıyor.");
                    else if (p.IsDiscrete && Math.Ceiling(lo - 1e-9) > Math.Floor(hi + 1e-9))
                        errors.Add(prefix + "'" + name + "' tamsayı/seçim parametresi; @dice aralığında (" + TextHelp.Num(lo) + ".." + TextHelp.Num(hi) + ") hiç tamsayı yok.");
                    else { p.HasDice = true; p.DiceMin = lo; p.DiceMax = hi; }
                }
            }
            return errors.Count == before ? p : null;
        }

        private const int MaxChoices = 16;

        private static bool ReadNumber(string text, string tag, string name, string prefix, List<string> errors, out double value)
        {
            if (text == null ||
                !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
            {
                string hint = text != null && text.Contains(",") ? " Ondalık ayırıcı virgül değil NOKTA olmalı (ör. " + text.Replace(',', '.') + ")." : "";
                errors.Add(prefix + "'" + name + "' için @" + tag + " değeri '" + text + "' geçerli bir sayı değil." + hint);
                value = 0;
                return false;
            }
            return true;
        }

        // ---------- Dışa döküm ----------

        /// <summary>
        /// Meta + parametreleri JSON olarak döker (veritabanında DescriptorJson önbelleği; yapay zekâ için katalog dökümü).
        /// Shader kodunu içermez.
        /// </summary>
        public string ToJson()
        {
            var env = Meta.Envelope;
            var envObj = new JObject
            {
                ["attackMs"] = env.AttackMs,
                ["holdMs"] = env.HoldMs,
                ["decayMs"] = env.DecayMs,
                ["curve"] = env.Curve
            };
            env.WriteExtras(envObj);
            var o = new JObject
            {
                ["schemaVersion"] = Meta.SchemaVersion,
                ["code"] = Meta.Code,
                ["name"] = Meta.Name,
                ["category"] = Meta.Category,
                ["description"] = Meta.Description,
                ["blend"] = Meta.Blend,
                ["envelope"] = envObj
            };
            if (IsTransition)   // G53: yalnız geçişte (klasik efeklerin dökümü değişmez); geçişte zarf sentetiktir, anlamlı alanlar bunlar
            {
                o.Remove("envelope");
                o.Remove("blend");
                o["kind"] = EffectMeta.TransitionKind;
                o["durationMs"] = Meta.DurationMs;
                o["curve"] = Meta.TransitionCurve;
            }
            if (IsGenerator)   // G59: üreticide zarf yok; 'blend' klibin varsayılan karışım modudur
            {
                o.Remove("envelope");
                o["kind"] = EffectMeta.GeneratorKind;
            }
            if (IntensityMax != DefaultIntensityMax) o["intensityMax"] = IntensityMax == Math.Floor(IntensityMax) ? (JToken)(long)IntensityMax : IntensityMax;   // G70: yalnız 4'ten farklıysa (eski dökümler değişmez)
            if (Meta.Source != null) o["source"] = Meta.Source;
            if (Meta.License != null) o["license"] = Meta.License;

            var arr = new JArray();
            foreach (var p in Params)
            {
                var po = new JObject { ["name"] = p.Name, ["label"] = p.Label, ["type"] = p.Type };
                if (p.Type == "color") po["default"] = p.DefaultColor;
                else
                {
                    po["min"] = p.Min;
                    po["max"] = p.Max;
                    po["default"] = p.Default;
                    if (p.Unit != null) po["unit"] = p.Unit;
                }
                po["description"] = p.Description;
                // G57-A: yeni alanlar yalnız doluysa yazılır (eski efektlerin dökümü değişmez)
                if (p.Choices != null) po["choices"] = new JArray(p.Choices);
                if (p.IsInt) po["isInt"] = true;
                if (p.Group != null) po["group"] = p.Group;
                if (p.HasDice) po["dice"] = new JArray(p.DiceMin, p.DiceMax);
                if (p.ShowIf != null) po["showIf"] = p.ShowIf.Text;   // G80
                arr.Add(po);
            }
            o["params"] = arr;
            if (Handles.Count > 0) o["handles"] = new JArray(Handles.Select(h => (JToken)h.ToJson()));
            if (Passes.Count > 0)   // G58: yalnız çok geçişli efektte yazılır (eski efektlerin dökümü değişmez)
                o["passes"] = new JArray(Passes.Select(ps => (JToken)new JObject { ["name"] = ps.Name, ["scale"] = ps.Scale, ["in"] = new JArray(ps.Inputs) }));
            if (Styles.Count > 0) o["styles"] = new JArray(Styles.Select(s => (JToken)s.ToJson(this)));
            return o.ToString(Formatting.Indented);
        }
    }
}
