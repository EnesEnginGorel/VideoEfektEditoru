using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MyProject.Effects;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G44 · yazı stili. Belgede stil serbest bir JObject olarak SAKLANIR (yalnız varsayılandan farklı alanlar; eski boş {} aynen kalır);
    // çizim ve doğrulama için bu dosyadaki TextStyleSpec'e çözülür. Biçimin tek tanımı: docs\PROJE_BICIMI.md §3.

    /// <summary>Kelime kelime altyazıda tek kelime. Zamanlar ÖĞENİN BAŞINA göredir (öğe taşınınca kelimeler de gider).</summary>
    public sealed class TextWord
    {
        public string Text { get; set; }
        public long StartMs { get; set; }
        public long DurationMs { get; set; }

        public TextWord Clone() { return new TextWord { Text = Text, StartMs = StartMs, DurationMs = DurationMs }; }
    }

    public sealed class TextStrokeSpec
    {
        public uint Rgb = 0x000000;
        public double WidthPx = 4;
    }

    public sealed class TextShadowSpec
    {
        public uint Rgb = 0x000000;
        public double Opacity = 0.6;
        public double BlurPx = 8;
        public double DxPx;
        public double DyPx = 4;
    }

    /// <summary>G69: konturun DIŞINDA ikinci bir halka (çizgi roman beyaz halesi).</summary>
    public sealed class TextHaloSpec
    {
        public uint Rgb = 0xFFFFFF;
        public double WidthPx = 6;
    }

    public sealed class TextBoxSpec
    {
        public uint Rgb = 0x000000;
        public double Opacity = 0.7;
        public double PaddingPx = 12;
        public double RadiusPx = 8;
        /// <summary>true = her satırın kendi kutusu; false = tüm blok tek kutu.</summary>
        public bool PerLine = true;
    }

    public sealed class TextAnimSpec
    {
        public string Kind;
        public double Ms;
        public string Curve;
    }

    public sealed class TextHighlightSpec
    {
        /// <summary>null = renk değişmez.</summary>
        public uint? Rgb;
        public double Scale = 1.0;
        public TextBoxSpec Box;
    }

    /// <summary>Çözülmüş (doğrulanmış) yazı stili. Tüm piksel değerleri 1080p referanslıdır.</summary>
    public sealed class TextStyleSpec
    {
        public const string DefaultFont = "Inter";

        public static readonly string[] Fonts = { "Inter", "NotoSans", "Anton", "BebasNeue" };
        public static readonly string[] Weights = { "regular", "bold" };
        public static readonly string[] Aligns = { "left", "center", "right" };
        public static readonly string[] Cases = { "none", "upper", "lower" };
        public static readonly string[] InKinds = { "fade", "pop", "slideUp", "slideDown", "typewriter", "wordPop", "popShake" };
        public static readonly string[] OutKinds = { "fade", "pop", "slideUp", "slideDown", "typewriter" };

        public static readonly string[] Keys =
        {
            "font", "weight", "sizePx", "color", "stroke", "shadow", "box", "align", "maxWidth", "lineHeight",
            "letterSpacingPx", "case", "in", "out", "highlight", "upcomingOpacity", "halo", "tiltDeg"
        };

        public string Font = DefaultFont;
        public bool Bold = true;
        public double SizePx = 64;
        public uint Rgb = 0xFFFFFF;
        public TextStrokeSpec Stroke;
        public TextShadowSpec Shadow;
        public TextBoxSpec Box;
        public string Align = "center";
        public double MaxWidth = 0.9;
        public double LineHeight = 1.15;
        public double LetterSpacingPx;
        public string Case = "none";
        public TextAnimSpec In;
        public TextAnimSpec Out;
        public TextHighlightSpec Highlight;
        public double UpcomingOpacity = 1.0;
        /// <summary>G69: dış hale (null = yok).</summary>
        public TextHaloSpec Halo;
        /// <summary>G69: stilin kendi eğimi, derece (artı = saat yönü); öğenin transform.rotationDeg değerine EKLENİR.</summary>
        public double TiltDeg;

        private static readonly Regex ColorRegex = new Regex(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        /// <summary>
        /// Kullanıcı METNİNİ büyük/küçük harfe çevirir — TÜRKÇE kurala göre (tr-TR: i→İ, ı→I). Bu bilerek CurrentCulture/Invariant DEĞİL,
        /// sabit tr-TR'dir: ekranda görünen metin kullanıcının dilindedir ("istanbul" → "İSTANBUL"). CLAUDE.md'deki ToLowerInvariant kuralı
        /// KİMLİKLER (efekt kodu, dosya adı, anahtar) içindir; orada tr-TR tuzağı "I".ToLower() = "ı" yüzünden Invariant şarttır.
        /// Ama görünen yazıda Invariant kullanmak "istanbul" → "ISTANBUL" (noktasız I) verirdi, yani yanlış olurdu.
        /// </summary>
        public static string ApplyCase(string text, string mode)
        {
            if (text == null) return "";
            CultureInfo tr = CultureInfo.GetCultureInfo("tr-TR");
            if (mode == "upper") return text.ToUpper(tr);
            if (mode == "lower") return text.ToLower(tr);
            return text;
        }

        public static string ColorText(uint rgb)
        {
            return "#" + (rgb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Doğrulama + çözme

        /// <summary>
        /// Stil nesnesini denetler ve çözer. Hata varsa errs'e anlaşılır Türkçe + geçerli değerler/aralık yazar ve null döner.
        /// Eksik alanlar varsayılandır; bilinmeyen alan hata (yanlış yazılmış alan sessizce yutulmaz).
        /// </summary>
        public static TextStyleSpec Parse(JObject style, string path, List<EngineError> errs)
        {
            var spec = new TextStyleSpec();
            if (style == null) return spec;
            int before = errs.Count;

            foreach (JProperty p in style.Properties())
                if (!Keys.Contains(p.Name))
                    errs.Add(new EngineError(ErrorCodes.UnknownArg, Msg.T("engine.textStyle.unknownTextStyleField", "Bilinmeyen yazı stili alanı '{0}'.", p.Name), Suggest.Hint(p.Name, Keys, Msg.T("engine.label.validFields", "geçerli alanlar")), path + "." + p.Name));

            string s;
            double d;
            if (Str(style, "font", path, errs, Fonts, out s)) spec.Font = s;
            if (Str(style, "weight", path, errs, Weights, out s)) spec.Bold = s == "bold";
            if (Num(style, "sizePx", path, errs, 4, 1000, out d)) spec.SizePx = d;
            uint rgb;
            if (Color(style, "color", path, errs, out rgb)) spec.Rgb = rgb;
            if (Str(style, "align", path, errs, Aligns, out s)) spec.Align = s;
            if (Num(style, "maxWidth", path, errs, 0.05, 1, out d)) spec.MaxWidth = d;
            if (Num(style, "lineHeight", path, errs, 0.5, 3, out d)) spec.LineHeight = d;
            if (Num(style, "letterSpacingPx", path, errs, -20, 200, out d)) spec.LetterSpacingPx = d;
            if (Str(style, "case", path, errs, Cases, out s)) spec.Case = s;
            if (Num(style, "upcomingOpacity", path, errs, 0, 1, out d)) spec.UpcomingOpacity = d;
            if (Num(style, "tiltDeg", path, errs, -45, 45, out d)) spec.TiltDeg = d;

            JObject o;
            if (Obj(style, "stroke", path, errs, new[] { "color", "widthPx" }, out o))
            {
                var st = new TextStrokeSpec();
                string pp = path + ".stroke";
                if (Color(o, "color", pp, errs, out rgb)) st.Rgb = rgb;
                if (Num(o, "widthPx", pp, errs, 0, 100, out d)) st.WidthPx = d;
                spec.Stroke = st;
            }
            if (Obj(style, "halo", path, errs, new[] { "color", "widthPx" }, out o))
            {
                var ha = new TextHaloSpec();
                string pp = path + ".halo";
                if (Color(o, "color", pp, errs, out rgb)) ha.Rgb = rgb;
                if (Num(o, "widthPx", pp, errs, 0, 100, out d)) ha.WidthPx = d;
                spec.Halo = ha;
            }
            if (Obj(style, "shadow", path, errs, new[] { "color", "opacity", "blurPx", "dxPx", "dyPx" }, out o))
            {
                var sh = new TextShadowSpec();
                string pp = path + ".shadow";
                if (Color(o, "color", pp, errs, out rgb)) sh.Rgb = rgb;
                if (Num(o, "opacity", pp, errs, 0, 1, out d)) sh.Opacity = d;
                if (Num(o, "blurPx", pp, errs, 0, 200, out d)) sh.BlurPx = d;
                if (Num(o, "dxPx", pp, errs, -300, 300, out d)) sh.DxPx = d;
                if (Num(o, "dyPx", pp, errs, -300, 300, out d)) sh.DyPx = d;
                spec.Shadow = sh;
            }
            if (Obj(style, "box", path, errs, BoxKeys, out o)) spec.Box = ParseBox(o, path + ".box", errs);
            if (Anim(style, "in", path, errs, InKinds, out o)) spec.In = ParseAnim(o, path + ".in", errs, InKinds, true);
            if (Anim(style, "out", path, errs, OutKinds, out o)) spec.Out = ParseAnim(o, path + ".out", errs, OutKinds, false);
            if (Obj(style, "highlight", path, errs, new[] { "color", "scale", "box" }, out o))
            {
                var h = new TextHighlightSpec();
                string pp = path + ".highlight";
                if (Color(o, "color", pp, errs, out rgb)) h.Rgb = rgb;
                if (Num(o, "scale", pp, errs, 0.5, 3, out d)) h.Scale = d;
                JObject bo;
                if (Obj(o, "box", pp, errs, BoxKeys, out bo)) h.Box = ParseBox(bo, pp + ".box", errs);
                spec.Highlight = h;
            }
            return errs.Count == before ? spec : null;
        }

        private static readonly string[] BoxKeys = { "color", "opacity", "paddingPx", "radiusPx", "perLine" };

        private static TextBoxSpec ParseBox(JObject o, string path, List<EngineError> errs)
        {
            var b = new TextBoxSpec();
            uint rgb;
            double d;
            if (Color(o, "color", path, errs, out rgb)) b.Rgb = rgb;
            if (Num(o, "opacity", path, errs, 0, 1, out d)) b.Opacity = d;
            if (Num(o, "paddingPx", path, errs, 0, 200, out d)) b.PaddingPx = d;
            if (Num(o, "radiusPx", path, errs, 0, 200, out d)) b.RadiusPx = d;
            JToken t = o["perLine"];
            if (t != null)
            {
                if (t.Type != JTokenType.Boolean) errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.textStyle.perlineMustBeTrueFalse", "'{0}.perLine' true/false olmalı.", path), Msg.T("engine.textStyle.eGTrueASeparateBox", "örn. true (her satıra ayrı kutu) ya da false (tüm bloğa tek kutu)"), path + ".perLine"));
                else b.PerLine = (bool)t;
            }
            return b;
        }

        private static bool Anim(JObject parent, string key, string path, List<EngineError> errs, string[] kinds, out JObject o)
        {
            return Obj(parent, key, path, errs, new[] { "kind", "ms", "curve" }, out o);
        }

        private static TextAnimSpec ParseAnim(JObject o, string path, List<EngineError> errs, string[] kinds, bool isIn)
        {
            var a = new TextAnimSpec();
            string kind;
            if (!Str(o, "kind", path, errs, kinds, out kind))
            {
                if (o["kind"] == null) errs.Add(new EngineError(ErrorCodes.MissingArg, Msg.T("engine.textStyle.kindIsRequired", "'{0}.kind' zorunlu.", path), Msg.T("engine.textStyle.validKinds", "geçerli türler: {0}", string.Join(", ", kinds)), path + ".kind"));
                return a;
            }
            a.Kind = kind;
            double ms;
            a.Ms = Num(o, "ms", path, errs, 0, 10000, out ms) ? ms : DefaultMs(kind);
            string curve = null;
            JToken ct = o["curve"];
            if (ct != null)
            {
                if (ct.Type != JTokenType.String) errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.textStyle.curveMustBeACurveName", "'{0}.curve' eğri adı (metin) olmalı.", path), Msg.T("engine.textStyle.eGOutbackInoutcubicListListcurves", "örn. outBack, inOutCubic; liste: listCurves"), path + ".curve"));
                else
                {
                    curve = (string)ct;
                    string err;
                    if (!Easing.IsValid(curve, out err))
                    {
                        errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.textStyle.curve", "'{0}.curve': {1}", path, err), Msg.Concat(Suggest.Hint(curve, Easing.Names, Msg.T("engine.label.validCurves", "geçerli eğriler")), Msg.T("engine.common.fullCurveList", " (tam liste: listCurves)")), path + ".curve"));
                        curve = null;
                    }
                }
            }
            a.Curve = curve ?? DefaultCurve(kind, isIn);
            return a;
        }

        public static double DefaultMs(string kind) { return kind == "wordPop" ? 150 : kind == "typewriter" ? 600 : kind == "popShake" ? 220 : 300; }

        public static string DefaultCurve(string kind, bool isIn)
        {
            switch (kind)
            {
                case "pop":
                case "popShake":
                case "wordPop": return isIn ? "outBack" : "inBack";
                case "slideUp":
                case "slideDown": return isIn ? "outCubic" : "inCubic";
                default: return "linear";
            }
        }

        // ---------------------------------------------------------------- Küçük okuyucular

        private static bool Obj(JObject parent, string key, string path, List<EngineError> errs, string[] allowed, out JObject o)
        {
            o = null;
            JToken t = parent[key];
            if (t == null) return false;
            string p = path + "." + key;
            o = t as JObject;
            if (o == null)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.textStyle.mustBeAnObjectGot", "'{0}' nesne olmalı, verilen {1}.", p, t.ToString(Newtonsoft.Json.Formatting.None)), Msg.T("engine.textStyle.fields", "alanlar: {0}", string.Join(", ", allowed)), p));
                return false;
            }
            foreach (JProperty pr in o.Properties())
                if (!allowed.Contains(pr.Name))
                    errs.Add(new EngineError(ErrorCodes.UnknownArg, Msg.T("engine.textStyle.unknownField", "Bilinmeyen alan '{0}.{1}'.", p, pr.Name), Suggest.Hint(pr.Name, allowed, Msg.T("engine.label.validFields", "geçerli alanlar")), p + "." + pr.Name));
            return true;
        }

        private static bool Num(JObject o, string key, string path, List<EngineError> errs, double min, double max, out double v)
        {
            v = 0;
            JToken t = o[key];
            if (t == null) return false;
            string p = path + "." + key;
            if (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.effect.mustBeANumberGot", "'{0}' sayı olmalı, verilen {1}.", p, t.ToString(Newtonsoft.Json.Formatting.None)), Msg.T("engine.textStyle.range", "aralık: {0}..{1}", Suggest.Num(min), Suggest.Num(max)), p));
                return false;
            }
            v = Suggest.ToDouble(t);
            if (double.IsNaN(v) || v < min || v > max)
            {
                errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.textStyle.isOutOfRange", "'{0}' {1} aralık dışı.", p, Suggest.Num(v)), Msg.T("engine.textStyle.validRange", "geçerli aralık: {0}..{1}", Suggest.Num(min), Suggest.Num(max)), p));
                return false;
            }
            return true;
        }

        private static bool Str(JObject o, string key, string path, List<EngineError> errs, string[] valid, out string v)
        {
            v = null;
            JToken t = o[key];
            if (t == null) return false;
            string p = path + "." + key;
            if (t.Type != JTokenType.String)
            {
                errs.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.textStyle.mustBeTextGot", "'{0}' metin olmalı, verilen {1}.", p, t.ToString(Newtonsoft.Json.Formatting.None)), Msg.T("engine.textStyle.validValues", "geçerli değerler: {0}", string.Join(", ", valid)), p));
                return false;
            }
            v = (string)t;
            if (!valid.Contains(v))
            {
                errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.textStyle.isInvalidFor", "'{0}' için '{1}' geçersiz.", p, v), Suggest.Hint(v, valid, Msg.T("engine.label.validValues", "geçerli değerler")), p));
                v = null;
                return false;
            }
            return true;
        }

        private static bool Color(JObject o, string key, string path, List<EngineError> errs, out uint rgb)
        {
            rgb = 0;
            JToken t = o[key];
            if (t == null) return false;
            string p = path + "." + key;
            string text = t.Type == JTokenType.String ? (string)t : null;
            if (text == null || !ColorRegex.IsMatch(text))
            {
                errs.Add(new EngineError(ErrorCodes.InvalidColor, Msg.T("engine.textStyle.mustBeAColorRrggbbGot", "'{0}' renk \"#RRGGBB\" olmalı, verilen {1}.", p, t.ToString(Newtonsoft.Json.Formatting.None)), Msg.T("engine.textStyle.eGFfffffFfd400", "örn. \"#FFFFFF\", \"#FFD400\""), p));
                return false;
            }
            rgb = uint.Parse(text.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return true;
        }
    }

    /// <summary>Hazır yazı stilleri (applyTextStyle / listTextStyles). Sabit liste; her biri bir style nesnesidir.</summary>
    public static class TextStyles
    {
        public sealed class Preset
        {
            public string Name { get; set; }
            public string Description { get; set; }
            public JObject Style { get; set; }
        }

        private static readonly List<Preset> List = Build();

        public static IList<Preset> All { get { return List.AsReadOnly(); } }

        public static IEnumerable<string> Names { get { return List.Select(p => p.Name); } }

        /// <summary>G69: "Çizgi roman" stilinin adı; kısa takma adı "comic" (hitFrame'in varsayılanı).</summary>
        public const string ComicName = "Çizgi roman";
        public const string ComicAlias = "comic";

        /// <summary>Ad büyük/küçük harf duyarsız (kimlik karşılaştırması: Invariant).</summary>
        public static Preset Find(string name)
        {
            if (name == null) return null;
            if (string.Equals(name, ComicAlias, StringComparison.OrdinalIgnoreCase)) name = ComicName;
            return List.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public static JArray ToJson()
        {
            var arr = new JArray();
            foreach (Preset p in List)
                arr.Add(new JObject { ["name"] = p.Name, ["description"] = p.Description, ["style"] = p.Style.DeepClone() });
            return arr;
        }

        private static List<Preset> Build()
        {
            var l = new List<Preset>();
            l.Add(new Preset
            {
                Name = "Altyazı",
                Description = "Klasik altyazı: Inter kalın 54 px, beyaz, siyah kontur, alt orta.",
                Style = JObject.Parse("{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":54,\"color\":\"#FFFFFF\",\"stroke\":{\"color\":\"#000000\",\"widthPx\":4}}")
            });
            l.Add(new Preset
            {
                Name = "Başlık",
                Description = "Büyük başlık: Anton 120 px, BÜYÜK HARF, yumuşak gölge, belirerek gelir.",
                Style = JObject.Parse("{\"font\":\"Anton\",\"sizePx\":120,\"case\":\"upper\",\"shadow\":{\"color\":\"#000000\",\"opacity\":0.6,\"blurPx\":12,\"dxPx\":0,\"dyPx\":6},\"in\":{\"kind\":\"fade\",\"ms\":300},\"out\":{\"kind\":\"fade\",\"ms\":300}}")
            });
            l.Add(new Preset
            {
                Name = "Kelime vurgusu",
                Description = "Karaoke: konuşulan kelime sarı (#FFD400) ve %15 büyük; gelecek kelimeler soluk. Önce 'splitWords' ile kelimelere bölün.",
                Style = JObject.Parse("{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":72,\"color\":\"#FFFFFF\",\"stroke\":{\"color\":\"#000000\",\"widthPx\":4},\"upcomingOpacity\":0.5,\"highlight\":{\"color\":\"#FFD400\",\"scale\":1.15},\"in\":{\"kind\":\"wordPop\",\"ms\":150}}")
            });
            l.Add(new Preset
            {
                Name = "Kutulu",
                Description = "Noto Sans kalın 48 px, arkasında %70 siyah yuvarlak kutu (köşe 12 px).",
                Style = JObject.Parse("{\"font\":\"NotoSans\",\"weight\":\"bold\",\"sizePx\":48,\"color\":\"#FFFFFF\",\"box\":{\"color\":\"#000000\",\"opacity\":0.7,\"paddingPx\":16,\"radiusPx\":12}}")
            });
            l.Add(new Preset
            {
                Name = "Neon",
                Description = "Bebas Neue 110 px, parlak camgöbeği renk ve aynı renkte bulanık gölge (parlama).",
                Style = JObject.Parse("{\"font\":\"BebasNeue\",\"sizePx\":110,\"color\":\"#7DF9FF\",\"letterSpacingPx\":4,\"shadow\":{\"color\":\"#00E5FF\",\"opacity\":1,\"blurPx\":24,\"dxPx\":0,\"dyPx\":0}}")
            });
            l.Add(new Preset
            {
                Name = "Alt bant",
                Description = "Sol hizalı alt bant: Inter kalın 44 px, yarı saydam kutu, aşağıdan kayarak gelir.",
                Style = JObject.Parse("{\"font\":\"Inter\",\"weight\":\"bold\",\"sizePx\":44,\"align\":\"left\",\"maxWidth\":0.6,\"box\":{\"color\":\"#000000\",\"opacity\":0.55,\"paddingPx\":18,\"radiusPx\":8,\"perLine\":false},\"in\":{\"kind\":\"slideUp\",\"ms\":350},\"out\":{\"kind\":\"fade\",\"ms\":250}}")
            });
            l.Add(new Preset
            {
                Name = ComicName,
                Description = "Çizgi roman: Anton 220, BÜYÜK HARF, sarı (#FFD400), 8 px siyah kontur + dışta beyaz hale, −8° eğik; zıplayarak gelir ve iki kare titrer (takma ad: comic).",
                Style = JObject.Parse("{\"font\":\"Anton\",\"sizePx\":220,\"color\":\"#FFD400\",\"case\":\"upper\",\"stroke\":{\"color\":\"#000000\",\"widthPx\":8},\"halo\":{\"color\":\"#FFFFFF\",\"widthPx\":7},\"tiltDeg\":-8,\"in\":{\"kind\":\"popShake\",\"ms\":220},\"out\":{\"kind\":\"fade\",\"ms\":120}}")
            });
            return l;
        }
    }
}

namespace MyProject.Engine
{
    /// <summary>Kelime listesi kuralları (belge açılırken ve komutlarda aynı denetim).</summary>
    public static class TextWordRules
    {
        public static void Check(IList<TextWord> words, long itemDurationMs, string path, List<EngineError> errs)
        {
            long prevEnd = 0;
            for (int i = 0; i < words.Count; i++)
            {
                TextWord w = words[i];
                string p = path + "[" + i + "]";
                if (string.IsNullOrEmpty(w.Text))
                    errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.textStyle.textCannotBeEmpty", "'{0}.text' boş olamaz.", p), Msg.T("engine.textStyle.giveTheWordEGHello", "kelimenin yazısını verin, örn. \"Merhaba\""), p + ".text"));
                if (w.StartMs < 0)
                    errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.textStyle.startmsCannotBeNegative", "'{0}.startMs' negatif olamaz ({1}).", p, w.StartMs), Msg.T("engine.textStyle.wordTimesAreRelativeToThe", "kelime zamanları öğenin başına göredir: 0 = öğenin ilk anı"), p + ".startMs"));
                if (w.DurationMs < 1)
                    errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.textStyle.durationmsMustBeAtLeast1", "'{0}.durationMs' en az 1 olmalı ({1}).", p, w.DurationMs), Msg.T("engine.textStyle.aPositiveWholeNumberInMs", "ms cinsinden pozitif tamsayı"), p + ".durationMs"));
                if (w.StartMs < prevEnd)
                    errs.Add(new EngineError(ErrorCodes.Overlap, Msg.T("engine.textStyle.wordOverlapsThePreviousOneOr", "Kelime {0} ('{1}') bir öncekiyle örtüşüyor ya da sırasız: başlangıç {2} ms < önceki bitiş {3} ms.", i, w.Text, w.StartMs, prevEnd),
                        Msg.T("engine.textStyle.wordsMustBeInAscendingOrder", "kelimeler artan sırada ve örtüşmemeli; bu kelime en erken {0} ms'de başlayabilir", prevEnd), p + ".startMs"));
                if (w.StartMs + w.DurationMs > itemDurationMs)
                    errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.textStyle.wordGoesPastTheItemEnd", "Kelime {0} ('{1}') öğenin süresini aşıyor: bitiş {2} ms > öğe süresi {3} ms.", i, w.Text, (w.StartMs + w.DurationMs), itemDurationMs),
                        Msg.T("engine.textStyle.shortenTheWordOrLengthenThe", "kelimeyi kısaltın ya da setText ile öğenin süresini uzatın"), p + ".durationMs"));
                prevEnd = Math.Max(prevEnd, w.StartMs + w.DurationMs);
            }
        }
    }
}
