using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Effects.Glsl
{
    /// <summary>Dönüştürme ayarları; boş alanlar için makul varsayılan kullanılır.</summary>
    public sealed class GlslConvertOptions
    {
        /// <summary>Efektin kalıcı kodu (^[a-z][a-z0-9_]*$). Boş ya da geçersizse "converted".</summary>
        public string Code { get; set; }
        /// <summary>Görünen ad. Boşsa "Dönüştürülmüş efekt".</summary>
        public string Name { get; set; }
        /// <summary>Bir cümle açıklama. Boşsa ISF DESCRIPTION ya da kalıp cümle.</summary>
        public string Description { get; set; }
        /// <summary>Kaynak adres (ör. ShaderToy bağlantısı). Boşsa "bilinmiyor" + uyarı.</summary>
        public string Source { get; set; }
        /// <summary>Lisans (ör. "MIT", "CC BY-NC-SA 3.0"). Boşsa "bilinmiyor" + uyarı.</summary>
        public string License { get; set; }
        /// <summary>Yazar / telif satırı (ör. "Copyright (c) 2020 Ad Soyad"). Doluysa üst bilgiye "author" olarak yazılır.</summary>
        public string Author { get; set; }
        /// <summary>Kategori (Darbe, Renk, Bozulma, Doku, Çerçeve, Işık, Genel). Boşsa "Genel".</summary>
        public string Category { get; set; }
        /// <summary>Karışım kipi (normal, add, screen, multiply). Boşsa "normal".</summary>
        public string Blend { get; set; }
        /// <summary>Sonucu EffectCompiler ile derleyip Compiled/CompileErrors doldurulsun mu (varsayılan evet).</summary>
        public bool Compile { get; set; } = true;
    }

    /// <summary>Dönüştürücünün otomatik çeviremediği ya da yaklaşık çevirdiği bir yer.</summary>
    public sealed class GlslWarning
    {
        /// <summary>GİRDİDEKİ 1 tabanlı satır; 0 = tüm dosya (ör. lisans eksik).</summary>
        public int Line { get; set; }
        /// <summary>Makinece okunur kısa kod: "IMOUSE", "TEXELFETCH", "LOOP_BOUND" ... (docs\GLSL_DONUSTURME.md).</summary>
        public string Code { get; set; }
        /// <summary>Ne oldu (Türkçe).</summary>
        public string Message { get; set; }
        /// <summary>Ne yapmalı (Türkçe); boş olabilir.</summary>
        public string Hint { get; set; }

        public override string ToString()
        {
            return (Line > 0 ? "Satır " + Line + ": " : "") + Message + (string.IsNullOrEmpty(Hint) ? "" : " İpucu: " + Hint);
        }
    }

    public sealed class GlslConversionResult
    {
        /// <summary>Üretilen tek dosya .sksl (üst bilgi dahil).</summary>
        public string Sksl { get; internal set; }
        public List<GlslWarning> Warnings { get; } = new List<GlslWarning>();
        /// <summary>"shadertoy" | "isf" | "glsl"</summary>
        public string DetectedDialect { get; internal set; }
        /// <summary>Üst bilgi + parametreler geçerli VE Skia derledi.</summary>
        public bool Compiled { get; internal set; }
        /// <summary>Derleme/üst bilgi hataları; Line = DÖNÜŞTÜRÜLMÜŞ dosyanın satırı (girdi satırı için SourceLineOf).</summary>
        public List<CompileError> CompileErrors { get; } = new List<CompileError>();

        internal int[] LineMap = new int[0];

        /// <summary>Dönüştürülmüş dosyanın 1 tabanlı satırı → girdinin satırı (0 = dönüştürücünün eklediği satır).</summary>
        public int SourceLineOf(int outputLine)
        {
            return outputLine >= 1 && outputLine <= LineMap.Length ? LineMap[outputLine - 1] : 0;
        }

        /// <summary>Girdinin satırı → o satırdan gelen ilk dönüştürülmüş satır (yoksa 0).</summary>
        public int OutputLineOf(int sourceLine)
        {
            for (int i = 0; i < LineMap.Length; i++) if (LineMap[i] == sourceLine) return i + 1;
            return 0;
        }
    }

    /// <summary>
    /// GLSL / ShaderToy / ISF parçasını bizim tek dosya .sksl biçimine (docs\EFEKT_YAZMA.md) YARI OTOMATİK çevirir.
    /// Jeton düzeyinde çalışır (GlslLexer): yorumlar ve boşluklar korunur, yalnız tam sözcükler değişir. Çeviremediği her yer
    /// satır numaralı bir uyarıdır. Ayrıntılar ve önce/sonra örnekleri: docs\GLSL_DONUSTURME.md.
    /// </summary>
    public static class GlslConverter
    {
        public static GlslConversionResult Convert(string source, GlslConvertOptions opt)
        {
            return new ConversionRun(source ?? "", opt ?? new GlslConvertOptions()).Run();
        }
    }

    /// <summary>Tek dönüştürmenin durumu (her Convert çağrısında yeni nesne; paylaşılan durum yok).</summary>
    internal sealed class ConversionRun
    {
        private static readonly Regex CodeRegex = new Regex(@"^[a-z][a-z0-9_]*$", RegexOptions.Compiled);
        private static readonly Regex IdentRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);
        private static readonly Regex NumberRegex = new Regex(@"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?[fF]?$", RegexOptions.Compiled);
        private static readonly Regex SatirRegex = new Regex(@"^Satır (\d+):\s*(.*)$", RegexOptions.Compiled | RegexOptions.Singleline);

        // GLSL tip adı → SkSL tip adı
        private static readonly Dictionary<string, string> TypeMap = new Dictionary<string, string>
        {
            { "vec2", "float2" }, { "vec3", "float3" }, { "vec4", "float4" },
            { "ivec2", "int2" }, { "ivec3", "int3" }, { "ivec4", "int4" },
            { "bvec2", "bool2" }, { "bvec3", "bool3" }, { "bvec4", "bool4" },
            { "mat2", "float2x2" }, { "mat3", "float3x3" }, { "mat4", "float4x4" },
            { "mat2x2", "float2x2" }, { "mat2x3", "float2x3" }, { "mat2x4", "float2x4" },
            { "mat3x2", "float3x2" }, { "mat3x3", "float3x3" }, { "mat3x4", "float3x4" },
            { "mat4x2", "float4x2" }, { "mat4x3", "float4x3" }, { "mat4x4", "float4x4" }
        };

        private static readonly HashSet<string> TypeNames = new HashSet<string>
        {
            "void", "float", "int", "bool", "vec2", "vec3", "vec4", "ivec2", "ivec3", "ivec4", "bvec2", "bvec3", "bvec4",
            "mat2", "mat3", "mat4", "mat2x2", "mat2x3", "mat2x4", "mat3x2", "mat3x3", "mat3x4", "mat4x2", "mat4x3", "mat4x4",
            "float2", "float3", "float4", "half", "half2", "half3", "half4", "int2", "int3", "int4", "bool2", "bool3", "bool4",
            "float2x2", "float3x3", "float4x4", "uint", "uvec2", "uvec3", "uvec4", "sampler2D"
        };

        // Bizim ürettiğimiz ya da motorun verdiği adlar: girdide aynı ad varsa girdidekini yeniden adlandırırız
        private static readonly HashSet<string> ReservedNames = new HashSet<string>
        {
            "hash12", "noise2", "rotate2", "sdCircle", "sdRing", "sdBox", "luma",          // hazır yardımcılar (prelude)
            "hash31", "noise3", "noiseTex2", "noiseTex3", "iChannelResolution_sk",         // G78 yardımcıları
            "image", "effectMain", "sampleUv", "samplePx",                                 // dönüştürücünün adları
            "uResolution", "uTime", "uDuration", "uProgress", "uEnv", "uIntensity", "uSeed", "uFrame", "uScale"
        };

        // SkSL'de anahtar sözcük olan ama GLSL'de değişken adı olabilen sözcükler
        private static readonly HashSet<string> SkslKeywords = new HashSet<string>
        {
            "half", "half2", "half3", "half4", "half2x2", "half3x3", "half4x4", "shader", "colorFilter", "blender"
        };

        private static readonly HashSet<string> TextureCalls = new HashSet<string>
        {
            "texture", "texture2D", "textureLod", "texture2DLod", "textureGrad", "texture2DGrad", "textureLodEXT", "texture2DLodEXT"
        };

        private static readonly HashSet<string> AssignOps = new HashSet<string> { "=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>=" };

        private readonly string _source;
        private readonly GlslConvertOptions _opt;
        private readonly GlslConversionResult _result = new GlslConversionResult();
        private readonly List<GlslToken> _t;
        private readonly string[] _repl;    // null = değişmedi, "" = silindi
        private readonly string[] _pre;     // jetondan önce eklenecek metin
        private readonly string[] _suf;     // jetondan sonra eklenecek metin
        private readonly List<int> _ci = new List<int>();   // kod jetonlarının _t içindeki konumları
        private int[] _depth;                               // _ci konumu → o jetondan ÖNCEKİ süslü parantez derinliği
        private readonly HashSet<int> _removedLines = new HashSet<int>();
        private readonly HashSet<string> _warned = new HashSet<string>();
        private readonly HashSet<string> _idents = new HashSet<string>();
        private readonly HashSet<string> _consts = new HashSet<string>();
        private readonly HashSet<string> _globals = new HashSet<string>();
        private readonly Dictionary<string, string> _identMap = new Dictionary<string, string>();     // tam sözcük → yerine yazılacak metin
        private readonly Dictionary<string, string> _macroRaw = new Dictionary<string, string>();     // nesne benzeri #define → ham gövde
        private readonly Dictionary<string, string> _macros = new Dictionary<string, string>();       // ... → çevrilmiş açılım (ilk kullanımda)
        private readonly HashSet<string> _expanding = new HashSet<string>();                          // kendine başvuran makroda sonsuz döngü olmasın
        private readonly HashSet<string> _textureSources = new HashSet<string> { "iChannel0", "iChannel1", "iChannel2", "iChannel3" };
        private readonly HashSet<string> _primarySources = new HashSet<string> { "iChannel0" };
        private readonly List<string> _paramLines = new List<string>();      // ISF INPUTS → kullanıcı parametresi satırları
        private readonly List<string> _constLines = new List<string>();      // ISF point2D/event gibi sabitler
        private readonly HashSet<string> _definedFunctions = new HashSet<string>();
        private readonly HashSet<string> _polyfillsUsed = new HashSet<string>();

        private string _dialect;
        private string _p = "p";            // effectMain'in konum parametresi
        private string _color;              // giriş fonksiyonunun renk değişkeni
        private int _entryOpen = -1, _entryClose = -1;   // giriş fonksiyonu gövdesinin { } _ci konumları
        private bool _usesTime, _usesFrame, _needSampleUv, _needSamplePx, _needChanRes;
        private string _hashLikeFunc;       // uint döndüren, adı hash/murmur/pcg/scramble gibi olan fonksiyon (ipucu için)
        private string _isfDescription;
        private string _isfCredit;

        public ConversionRun(string source, GlslConvertOptions opt)
        {
            _source = source.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('﻿');
            _opt = opt;
            // G78: önce önişlemci (#define/#if ... metin olarak açılır), sonra while / dış sayaçlı for → kanonik for. İkisi de satır sayısını korur.
            Action<int, string, string, string> warn = (l, c, m, h) => Warn(l, c, m, h);
            var intConsts = new Dictionary<string, long>();
            _source = GlslPreprocessor.Process(_source, warn, intConsts);
            _source = GlslLoopRewriter.Process(_source, intConsts, warn);
            _t = GlslLexer.Tokenize(_source);
            _repl = new string[_t.Count];
            _pre = new string[_t.Count];
            _suf = new string[_t.Count];
            for (int i = 0; i < _t.Count; i++)
            {
                if (_t[i].IsCode && _t[i].Kind != GlslTokenKind.Preprocessor) _ci.Add(i);   // önişlemci satırları ayrı ele alınır
                if (_t[i].Kind == GlslTokenKind.Identifier) _idents.Add(_t[i].Text);
            }
            ComputeDepth();
        }

        public GlslConversionResult Run()
        {
            _dialect = DetectDialect();
            _result.DetectedDialect = _dialect;
            ChooseNames();
            if (RejectCubemap()) return _result;

            if (_dialect == "isf") ConvertIsfHeader();
            ConvertPreprocessor();
            ScanTopLevel();
            ConvertEntry();
            ConvertTokens();
            Assemble();
            if (_opt.Compile) CompileOutput();
            return _result;
        }

        /// <summary>
        /// Küp doku (samplerCube / texture(…, vec3 yön)) çevrilemez: gökyüzü/ortam haritası 6 yüzlü bir görüntüdür, bizde tek girdi var.
        /// Yarım çıktı üretmeyiz: Sksl boş, CompileErrors'ta CUBEMAP hatası.
        /// </summary>
        private bool RejectCubemap()
        {
            for (int k = 0; k < _ci.Count; k++)
            {
                if (C(k).Kind != GlslTokenKind.Identifier || (C(k).Text != "samplerCube" && C(k).Text != "textureCube")) continue;
                const string msg = "CUBEMAP: Küp doku (samplerCube) kullanılıyor; çevrilemez (6 yüzlü ortam/gökyüzü haritası; bizde tek girdi video karesi).";
                const string hint = "Gökyüzü ya da yansımayı kodla (renk geçişi, gürültü) yazın ya da bu shader'ı ayrı render edip video olarak ekleyin.";
                Warn(C(k).Line, "CUBEMAP", msg, hint);
                _result.CompileErrors.Add(new CompileError { Line = C(k).Line, Message = msg + " " + hint });
                _result.Sksl = "";
                _result.Compiled = false;
                return true;
            }
            return false;
        }

        // ================================================================ Yardımcılar

        private void Warn(int line, string code, string message, string hint)
        {
            string key = code + "|" + line + "|" + message;
            if (!_warned.Add(key)) return;
            _result.Warnings.Add(new GlslWarning { Line = line, Code = code, Message = message, Hint = hint });
        }

        private GlslToken C(int k) { return _t[_ci[k]]; }

        private bool CodeIs(int k, string text) { return k >= 0 && k < _ci.Count && _t[_ci[k]].Text == text; }

        private void ComputeDepth()
        {
            _depth = new int[_ci.Count];
            int d = 0;
            for (int k = 0; k < _ci.Count; k++)
            {
                string s = C(k).Text;
                if (s == "}") d = Math.Max(0, d - 1);
                _depth[k] = d;
                if (s == "{") d++;
            }
        }

        /// <summary>_ci[k] açan parantezse ( "(" "[" "{" ) eşinin _ci konumu; yoksa -1.</summary>
        private int Match(int k)
        {
            string open = C(k).Text;
            string close = open == "(" ? ")" : open == "[" ? "]" : open == "{" ? "}" : null;
            if (close == null) return -1;
            int depth = 0;
            for (int j = k; j < _ci.Count; j++)
            {
                string s = C(j).Text;
                if (s == open) depth++;
                else if (s == close) { depth--; if (depth == 0) return j; }
            }
            return -1;
        }

        /// <summary>( ... ) içindeki argümanların [başlangıç, bitiş] _ci aralıkları ve aradaki virgüllerin konumları.</summary>
        private List<int[]> SplitArgs(int open, int close, List<int> commas)
        {
            var args = new List<int[]>();
            int depth = 0, start = open + 1;
            for (int j = open + 1; j < close; j++)
            {
                string s = C(j).Text;
                if (s == "(" || s == "[" || s == "{") depth++;
                else if (s == ")" || s == "]" || s == "}") depth--;
                else if (s == "," && depth == 0)
                {
                    args.Add(new[] { start, j - 1 });
                    if (commas != null) commas.Add(j);
                    start = j + 1;
                }
            }
            if (start <= close - 1) args.Add(new[] { start, close - 1 });
            return args;
        }

        /// <summary>Ham jetonları [from, to] siler (aradaki boşluk ve yorumlar dahil).</summary>
        private void RemoveRaw(int from, int to)
        {
            for (int i = from; i <= to; i++) _repl[i] = "";
        }

        /// <summary>Tüm satırı kaplayan bir yapı silindi: satır boş kalırsa çıktıdan da düşer.</summary>
        private void MarkLineRemoved(int rawIndex)
        {
            GlslToken t = _t[rawIndex];
            int lines = t.Text.Count(ch => ch == '\n');
            for (int l = t.Line; l <= t.Line + lines; l++) _removedLines.Add(l);
        }

        private bool PrevIsDot(int k) { return k > 0 && C(k - 1).Text == "."; }

        private string Unique(string wanted)
        {
            string name = wanted;
            for (int n = 2; _idents.Contains(name); n++) name = wanted + n;
            _idents.Add(name);
            return name;
        }

        private static string Num(double v) { return TextHelp.Num(v); }

        // ================================================================ Lehçe

        private string DetectDialect()
        {
            foreach (var t in _t)
            {
                if (t.Kind == GlslTokenKind.Whitespace || t.Kind == GlslTokenKind.Newline) continue;
                if (t.Kind == GlslTokenKind.BlockComment && t.Text.Substring(2).TrimStart().StartsWith("{")) return "isf";
                break;
            }
            return _idents.Contains("mainImage") ? "shadertoy" : "glsl";
        }

        private void ChooseNames()
        {
            // effectMain(float2 p): girdide 'p' adlı bir şey varsa çakışmasın
            _p = _idents.Contains("p") ? Unique("skPos") : "p";
            _idents.Add(_p);

            // Girdideki ad bizim/motorun adıyla ya da SkSL anahtar sözcüğüyle çakışıyorsa yeniden adlandır
            foreach (string name in _idents.ToList())
            {
                if (ReservedNames.Contains(name) || (SkslKeywords.Contains(name) && !TypeMap.ContainsKey(name)))
                {
                    if (!IsUsedAsIdentifier(name)) continue;
                    string renamed = Unique(name + "_glsl");
                    _identMap[name] = renamed;
                    int line = FirstLineOf(name);
                    Warn(line, "RENAMED", "'" + name + "' adı SkSL'de ya da motorda zaten var; '" + renamed + "' olarak yeniden adlandırıldı.",
                        "Davranış değişmez; isterseniz daha anlamlı bir ad verin.");
                }
            }
        }

        private bool IsUsedAsIdentifier(string name)
        {
            for (int k = 0; k < _ci.Count; k++)
                if (C(k).Kind == GlslTokenKind.Identifier && C(k).Text == name && !PrevIsDot(k)) return true;
            return false;
        }

        private int FirstLineOf(string name)
        {
            for (int k = 0; k < _ci.Count; k++) if (C(k).Text == name) return C(k).Line;
            return 0;
        }

        // ================================================================ ISF üst bilgisi

        private void ConvertIsfHeader()
        {
            _textureSources.Add("inputImage");
            _primarySources.Add("inputImage");

            int raw = _t.FindIndex(x => x.Kind == GlslTokenKind.BlockComment);
            GlslToken comment = _t[raw];
            string text = comment.Text;
            string json = text.Substring(2, text.Length - (text.EndsWith("*/") && text.Length >= 4 ? 4 : 2));
            _repl[raw] = "";
            MarkLineRemoved(raw);

            JObject o;
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(json)) { DateParseHandling = DateParseHandling.None })
                    o = JObject.Load(reader);
            }
            catch (JsonReaderException ex)
            {
                Warn(comment.Line + Math.Max(ex.LineNumber, 1) - 1, "ISF_JSON", "ISF üst bilgisindeki JSON okunamadı: " + ex.Message,
                    "Parametreler oluşturulamadı; JSON'u düzeltip yeniden dönüştürün.");
                return;
            }

            _isfDescription = o["DESCRIPTION"] != null && o["DESCRIPTION"].Type == JTokenType.String ? (string)o["DESCRIPTION"] : null;
            _isfCredit = o["CREDIT"] != null && o["CREDIT"].Type == JTokenType.String ? (string)o["CREDIT"] : null;

            var passes = o["PASSES"] as JArray;
            if (passes != null && passes.Count > 1)
                Warn(comment.Line, "MULTIPASS", "ISF dosyası " + passes.Count + " geçişli (PASSES); yalnız tek geçiş çevrilebilir.",
                    "Efekt büyük olasılıkla yanlış görünür; tek geçişli bir sürüm arayın.");
            if (o["IMPORTED"] != null)
                Warn(comment.Line, "ISF_IMAGE", "ISF 'IMPORTED' görüntüleri desteklenmiyor (tek girdi: video karesi).", null);

            var inputs = o["INPUTS"] as JArray;
            if (inputs == null) return;
            foreach (JToken inp in inputs)
            {
                var io = inp as JObject;
                if (io == null) continue;
                string name = io["NAME"] != null ? (string)io["NAME"] : null;
                string type = io["TYPE"] != null ? ((string)io["TYPE"] ?? "").ToLowerInvariant() : "";
                int line = LineInComment(comment, "\"" + name + "\"");
                if (name == null || !IdentRegex.IsMatch(name))
                {
                    Warn(line, "ISF_INPUT", "ISF girdisinin NAME alanı geçerli bir ad değil: '" + name + "'.", "NAME harfle başlamalı; yalnız harf, rakam, _ içermeli.");
                    continue;
                }
                string label = io["LABEL"] != null && io["LABEL"].Type == JTokenType.String ? (string)io["LABEL"] : name;
                label = label.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");

                // Standart uniform kalıbına (u + BüyükHarf) uyan ad kullanıcı parametresi sayılmaz → yeniden adlandır
                string pname = name;
                if (name.Length >= 2 && name[0] == 'u' && char.IsUpper(name[1])) pname = Unique("in_" + name);
                else if (_identMap.ContainsKey(name)) pname = _identMap[name];
                string use = pname;

                switch (type)
                {
                    case "float":
                    {
                        double min = Number(io["MIN"], 0), max = Number(io["MAX"], 1);
                        if (min > max) { double tmp = min; min = max; max = tmp; }
                        double def = Math.Max(min, Math.Min(max, Number(io["DEFAULT"], min)));
                        _paramLines.Add("uniform float " + pname + ";   // @label \"" + label + "\" @min " + Num(min) + " @max " + Num(max) + " @default " + Num(def) + " @desc \"ISF girdisi '" + name + "' (float).\"");
                        break;
                    }
                    case "color":
                    {
                        // ISF rengi vec4 (0–1); bizim renk parametremiz half3 → kodda float4(ad, 1.0) olarak kullanılır
                        _paramLines.Add("uniform half3 " + pname + ";   // @color @label \"" + label + "\" @default " + HexOf(io["DEFAULT"]) + " @desc \"ISF girdisi '" + name + "' (renk).\"");
                        use = "float4(" + pname + ", 1.0)";
                        break;
                    }
                    case "bool":
                    {
                        double def = Number(io["DEFAULT"], 0) > 0.5 || (io["DEFAULT"] != null && io["DEFAULT"].Type == JTokenType.Boolean && (bool)io["DEFAULT"]) ? 1 : 0;
                        _paramLines.Add("uniform float " + pname + ";   // @label \"" + label + "\" @min 0 @max 1 @default " + Num(def) + " @desc \"ISF girdisi '" + name + "' (açık/kapalı: 0 ya da 1).\"");
                        use = "(" + pname + " > 0.5)";   // bool yerine 0/1 kaydırıcı: 0,5'ten büyükse "açık"
                        break;
                    }
                    case "long":
                    {
                        var values = io["VALUES"] as JArray;
                        double min = values != null && values.Count > 0 ? values.Min(v => Number(v, 0)) : Number(io["MIN"], 0);
                        double max = values != null && values.Count > 0 ? values.Max(v => Number(v, 0)) : Number(io["MAX"], 1);
                        if (min > max) { double tmp = min; min = max; max = tmp; }
                        double def = Math.Max(min, Math.Min(max, Number(io["DEFAULT"], min)));
                        _paramLines.Add("uniform float " + pname + ";   // @label \"" + label + "\" @min " + Num(min) + " @max " + Num(max) + " @default " + Num(def) + " @desc \"ISF girdisi '" + name + "' (seçenek numarası).\"");
                        use = "int(" + pname + ")";
                        break;
                    }
                    case "image":
                    {
                        _textureSources.Add(name);
                        if (name != "inputImage")
                            Warn(line, "ISF_IMAGE", "ISF görüntü girdisi '" + name + "' desteklenmiyor: tek girdi (video karesi) var; onun yerine video karesi kullanıldı.",
                                "İkinci görüntü gerektiren efektler (maske, geçiş) doğru görünmez.");
                        continue;
                    }
                    case "point2d":
                    {
                        var arr = io["DEFAULT"] as JArray;
                        double x = arr != null && arr.Count > 0 ? Number(arr[0], 0) : 0, y = arr != null && arr.Count > 1 ? Number(arr[1], 0) : 0;
                        _constLines.Add("const float2 " + pname + " = float2(" + FloatLit(x) + ", " + FloatLit(y) + ");   // ISF point2D: şimdilik sabit (varsayılan değer)");
                        Warn(line, "ISF_INPUT", "ISF point2D girdisi '" + name + "' parametre olamıyor (yalnız float ve renk); varsayılan değerle sabit yapıldı.",
                            "Gerekirse iki ayrı float parametreye (x, y) bölün.");
                        break;
                    }
                    case "event":
                    {
                        _constLines.Add("const bool " + pname + " = false;   // ISF event: tetikleme yok");
                        Warn(line, "ISF_INPUT", "ISF event girdisi '" + name + "' desteklenmiyor; hep 'false'.", null);
                        break;
                    }
                    default:
                        Warn(line, "ISF_INPUT", "ISF girdi tipi '" + type + "' ('" + name + "') desteklenmiyor.", "Desteklenen: float, color, bool, long, image (yalnız inputImage).");
                        continue;
                }
                if (use != name) _identMap[name] = use;
            }
        }

        private static int LineInComment(GlslToken comment, string needle)
        {
            int idx = comment.Text.IndexOf(needle, StringComparison.Ordinal);
            if (idx < 0) return comment.Line;
            int line = comment.Line;
            for (int i = 0; i < idx; i++) if (comment.Text[i] == '\n') line++;
            return line;
        }

        private static double Number(JToken t, double fallback)
        {
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return t.Value<double>();
            if (t.Type == JTokenType.Boolean) return t.Value<bool>() ? 1 : 0;
            double d;
            if (t.Type == JTokenType.String && double.TryParse((string)t, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return fallback;
        }

        private static string HexOf(JToken t)
        {
            var arr = t as JArray;
            if (arr == null || arr.Count < 3) return "#FFFFFF";
            Func<int, int> ch = i => (int)Math.Round(Math.Max(0, Math.Min(1, Number(arr[i], 1))) * 255);
            return "#" + ch(0).ToString("X2") + ch(1).ToString("X2") + ch(2).ToString("X2");
        }

        private static string FloatLit(double v)
        {
            string s = Num(v);
            return s.Contains(".") || s.Contains("E") || s.Contains("e") ? s : s + ".0";
        }

        // ================================================================ Önişlemci (#version, #define, #if ...)

        private void ConvertPreprocessor()
        {
            for (int i = 0; i < _t.Count; i++)
            {
                GlslToken t = _t[i];
                if (t.Kind != GlslTokenKind.Preprocessor) continue;
                string body = t.Text.Substring(1).Replace("\\\n", " ").Trim();
                string directive = body.Split(new[] { ' ', '\t', '(' }, 2)[0];
                string rest = body.Length > directive.Length ? body.Substring(directive.Length) : "";

                switch (directive)
                {
                    case "version":
                    case "extension":
                    case "pragma":
                        _repl[i] = "";
                        MarkLineRemoved(i);
                        break;

                    case "define":
                        ConvertDefine(i, rest);
                        break;

                    default:
                        _repl[i] = "// " + t.Text.Replace("\n", "\n// ");
                        Warn(t.Line, "PREPROCESSOR", "Önişlemci yönergesi '#" + directive + "' SkSL'de yok; satır yoruma çevrildi.",
                            "#if/#ifdef bloklarının HER iki kolu da kodda kaldı: istemediğiniz kolu silin.");
                        break;
                }
            }
        }

        private void ConvertDefine(int i, string rest)
        {
            GlslToken t = _t[i];
            // "#define AD(x) ..." makro fonksiyonu: adın hemen ardından '(' gelir (boşluksuz)
            Match fn = Regex.Match(rest, @"^\s+([A-Za-z_]\w*)\(");
            if (fn.Success)
            {
                _repl[i] = "// " + t.Text.Replace("\n", "\n// ");
                Warn(t.Line, "MACRO_FUNCTION", "Makro fonksiyonu '#define " + fn.Groups[1].Value + "(...)' çevrilemedi (SkSL'de önişlemci yok); satır yoruma çevrildi.",
                    "Bunu gerçek bir fonksiyona çevirin, ör. float " + fn.Groups[1].Value + "(float x) { return ...; }");
                return;
            }

            Match m = Regex.Match(rest, @"^\s+([A-Za-z_]\w*)\s*(.*)$", RegexOptions.Singleline);
            if (!m.Success)
            {
                _repl[i] = "// " + t.Text;
                Warn(t.Line, "PREPROCESSOR", "#define satırı okunamadı; yoruma çevrildi.", null);
                return;
            }
            string name = m.Groups[1].Value;
            string value = StripComment(m.Groups[2].Value).Trim();
            string target = _identMap.ContainsKey(name) ? _identMap[name] : name;

            if (NumberRegex.IsMatch(value))
            {
                // Basit sayı sabiti → const. Ondalık noktası varsa float, yoksa int (döngü sınırında int gerekir)
                string v = value.TrimEnd('f', 'F');
                bool isFloat = v.Contains(".") || v.Contains("e") || v.Contains("E");
                _repl[i] = "const " + (isFloat ? "float" : "int") + " " + target + " = " + v + ";";
                _consts.Add(name);
                return;
            }

            if (value.Length == 0)
            {
                _repl[i] = "";
                MarkLineRemoved(i);
                _macroRaw[name] = "";
                return;
            }

            // Diğer nesne benzeri makrolar: kullanıldığı her yere parantez içinde açılır (jeton düzeyinde, yorumlara dokunmadan)
            _macroRaw[name] = value;
            _repl[i] = "// " + t.Text.Replace("\n", "\n// ") + "   (kullanıldığı yerlere açıldı)";
            if (IsConstantExpression(value)) _consts.Add(name);
            Warn(t.Line, "MACRO_EXPANDED", "'#define " + name + "' makrosu kullanıldığı her yere parantez içinde açıldı: (" + value + ").",
                "Sabitse 'const float " + name + " = ...;' yazmak daha okunur.");
        }

        private static string StripComment(string s)
        {
            int c = s.IndexOf("//", StringComparison.Ordinal);
            return c >= 0 ? s.Substring(0, c) : s;
        }

        private bool IsConstantExpression(string value)
        {
            foreach (var tok in GlslLexer.Tokenize(value))
                if (tok.Kind == GlslTokenKind.Identifier && !_consts.Contains(tok.Text) && !TypeNames.Contains(tok.Text)) return false;
            return true;
        }

        /// <summary>Makro gövdesi gibi küçük bir parçada yalnız sözcük eşlemesini uygular (tipler, iTime ...).</summary>
        private string ConvertFragment(string text)
        {
            var sb = new StringBuilder();
            List<GlslToken> toks = GlslLexer.Tokenize(text);
            for (int i = 0; i < toks.Count; i++)
            {
                GlslToken tok = toks[i];
                bool afterDot = false;
                for (int j = i - 1; j >= 0; j--) { if (toks[j].IsCode) { afterDot = toks[j].Text == "."; break; } }
                string mapped = tok.Kind == GlslTokenKind.Identifier && !afterDot ? MapIdentifier(tok.Text, tok.Line, false) : null;
                sb.Append(mapped ?? tok.Text);
            }
            return sb.ToString();
        }

        // ================================================================ Üst düzey bildirimler

        /// <summary>
        /// Derinlik 0'daki ifadeleri tarar: precision satırları, uniform/out/in/varying bildirimleri, sabitler, global değişkenler,
        /// fonksiyon tanımları.
        /// </summary>
        private void ScanTopLevel()
        {
            int k = 0;
            while (k < _ci.Count)
            {
                if (_depth[k] != 0 || C(k).Text == ";" || C(k).Text == "}") { k++; continue; }
                int start = k, end = k, paren = 0;
                while (end < _ci.Count)
                {
                    string s = C(end).Text;
                    if (s == "(" || s == "[") paren++;
                    else if (s == ")" || s == "]") paren--;
                    else if (paren == 0 && (s == ";" || s == "{")) break;
                    end++;
                }
                if (end >= _ci.Count) break;
                if (C(end).Text == "{")
                {
                    int close = Match(end);
                    HandleFunctionOrStruct(start, end, close);
                    k = close < 0 ? _ci.Count : close + 1;
                    // "struct S { ... } s;" → ardındaki ';' da atlanır
                    continue;
                }
                HandleDeclaration(start, end);
                k = end + 1;
            }

            // const bildirimleri (her derinlikte): döngü sınırı kontrolünde sabit sayılır
            for (int j = 0; j + 2 < _ci.Count; j++)
                if (C(j).Text == "const" && C(j + 2).Kind == GlslTokenKind.Identifier) _consts.Add(C(j + 2).Text);
        }

        private void HandleDeclaration(int start, int end)
        {
            string first = C(start).Text;
            int line = C(start).Line;

            if (first == "precision")
            {
                RemoveStatement(start, end);
                return;
            }

            // Hassasiyet niteleyicileri (lowp/mediump/highp) SkSL'de yok
            if (first == "uniform") { HandleUniform(start, end); return; }

            if (first == "out" || first == "in" || first == "varying" || first == "attribute")
            {
                string name = LastIdentifier(start, end);
                if (first == "out" && name != null)
                {
                    // ES3 tarzı "out vec4 fragColor;" → giriş fonksiyonunun renk değişkeni
                    _color = name;
                    RemoveStatement(start, end);
                    return;
                }
                Warn(line, "VARYING", "'" + first + "' bildirimi ('" + name + "') köşe gölgelendiriciden veri ister; tek geçişli efektte yok.",
                    "uv gerekiyorsa p / uResolution kullanın.");
                RemoveStatement(start, end);
                return;
            }

            if (first == "struct" || first == "const") return;

            // Global değişken: "TİP AD (= ...)? ;" (fonksiyon prototipi değil)
            if (TypeNames.Contains(first) || TypeMap.ContainsKey(first))
            {
                int nameAt = start + 1;
                if (nameAt <= end && C(nameAt).Kind == GlslTokenKind.Identifier && !CodeIs(nameAt + 1, "("))
                {
                    _globals.Add(C(nameAt).Text);
                    int paren = 0;
                    for (int j = nameAt + 1; j < end; j++)
                    {
                        string s = C(j).Text;
                        if (s == "(" || s == "[") paren++;
                        else if (s == ")" || s == "]") paren--;
                        else if (s == "," && paren == 0 && C(j + 1).Kind == GlslTokenKind.Identifier) _globals.Add(C(j + 1).Text);
                    }
                }
            }
        }

        private void HandleUniform(int start, int end)
        {
            int line = C(start).Line;
            string type = null, name = LastIdentifier(start, end);
            for (int j = start + 1; j < end; j++)
            {
                string s = C(j).Text;
                if (s == "lowp" || s == "mediump" || s == "highp") continue;
                type = s;
                break;
            }
            if (name == null || type == null) return;
            string lower = name.ToLowerInvariant();

            if (type == "sampler2D")
            {
                _textureSources.Add(name);
                if (_primarySources.Count == 1 && _primarySources.Contains("iChannel0") && _dialect != "shadertoy") _primarySources.Add(name);
                else if (!_primarySources.Contains(name))
                    Warn(line, "CHANNEL_EXTRA", "İkinci doku '" + name + "' desteklenmiyor (tek girdi: video karesi); onun yerine video karesi kullanılacak.", null);
                RemoveStatement(start, end);
                return;
            }
            if ((lower == "time" || lower == "u_time" || lower == "itime" || lower == "itimeglobal") && type == "float")
            {
                _identMap[name] = "uTime";
                _usesTime = true;
                RemoveStatement(start, end);
                return;
            }
            if (lower == "resolution" || lower == "u_resolution" || lower == "iresolution")
            {
                _identMap[name] = type == "vec3" ? "float3(uResolution, 1.0)" : "uResolution";
                RemoveStatement(start, end);
                return;
            }
            if (lower == "mouse" || lower == "u_mouse" || lower == "imouse")
            {
                string zero = type == "vec4" ? "float4(0.0)" : type == "vec3" ? "float3(0.0)" : "float2(0.0)";
                _identMap[name] = zero;
                Warn(line, "IMOUSE", "Fare konumu ('" + name + "') videoda yok; " + zero + " verildi.", "Fareye bağlı kısmı sabit bir değerle ya da parametreyle değiştirin.");
                RemoveStatement(start, end);
                return;
            }
            if (lower == "frame" || lower == "u_frame")
            {
                _identMap[name] = type == "int" ? "int(uFrame)" : "uFrame";
                _usesFrame = true;
                RemoveStatement(start, end);
                return;
            }

            // Bilinmeyen uniform: değeri olmayan bir sabit olur
            string mapped = TypeMap.ContainsKey(type) ? TypeMap[type] : type;
            string zeroValue = mapped == "int" ? "0" : mapped == "bool" ? "false" : mapped + "(0.0)";
            _repl[_ci[start]] = "const";
            int semi = _ci[end];
            _pre[semi] = (_pre[semi] ?? "") + " = " + zeroValue;
            _consts.Add(name);
            Warn(line, "UNIFORM_UNKNOWN", "Bilinmeyen uniform '" + name + "' sabite çevrildi (değeri " + zeroValue + ").",
                "Değeri elle yazın ya da @label/@min/@max işaretli bir parametre yapın (docs\\EFEKT_YAZMA.md §5).");
        }

        private string LastIdentifier(int start, int end)
        {
            for (int j = end - 1; j >= start; j--)
            {
                if (C(j).Text == "]") { while (j > start && C(j).Text != "[") j--; continue; }
                if (C(j).Kind == GlslTokenKind.Identifier) return C(j).Text;
            }
            return null;
        }

        private void RemoveStatement(int start, int end)
        {
            int from = _ci[start], to = _ci[end];
            // ';' sonrasındaki aynı satır boşluğu da gitsin
            while (to + 1 < _t.Count && _t[to + 1].Kind == GlslTokenKind.Whitespace) to++;
            RemoveRaw(from, to);
            for (int i = from; i <= to; i++) MarkLineRemoved(i);
        }

        private void HandleFunctionOrStruct(int start, int open, int close)
        {
            // "TİP AD ( ... ) {" → fonksiyon
            if (open - start < 3 || C(start).Text == "struct") return;
            int nameAt = -1;
            for (int j = start; j < open; j++)
                if (C(j).Text == "(") { nameAt = j - 1; break; }
            if (nameAt <= start) return;
            string name = C(nameAt).Text;
            _definedFunctions.Add(name);
            // uint/uvec döndüren ve adı hash gibi olan fonksiyon: Murmur / PCG / "scramble" türü bit işlemli rastgele sayı üreteci
            string retType = C(start).Text == "const" && start + 1 < nameAt ? C(start + 1).Text : C(start).Text;
            if (_hashLikeFunc == null && (retType == "uint" || retType.StartsWith("uvec", StringComparison.Ordinal))
                && Regex.IsMatch(name, "hash|murmur|pcg|scramble|rng|rand", RegexOptions.IgnoreCase))
                _hashLikeFunc = name;
            bool entry = (_dialect == "shadertoy" && name == "mainImage") || (_dialect != "shadertoy" && name == "main");
            if (entry && _entryOpen < 0)
            {
                _entryOpen = open;
                _entryClose = close;
            }
        }

        // ================================================================ Giriş fonksiyonu

        private void ConvertEntry()
        {
            if (_entryOpen < 0)
            {
                Warn(0, "NO_ENTRY", _dialect == "shadertoy"
                        ? "mainImage fonksiyonu bulunamadı."
                        : "Giriş fonksiyonu ('void main()' ya da ShaderToy 'void mainImage(out vec4, in vec2)') bulunamadı.",
                    "Tek geçişli bir parça yapıştırdığınızdan emin olun (ShaderToy'da 'Image' sekmesi).");
                if (_color == null) _color = Unique("fragColor");
                return;
            }

            // _entryOpen: '{'. Geriye doğru: ')' ... '(' AD TİP
            int closeParen = _entryOpen - 1;
            int openParen = closeParen;
            while (openParen > 0 && C(openParen).Text != "(") openParen--;
            int nameAt = openParen - 1, typeAt = openParen - 2;
            string coord = null;

            if (_dialect == "shadertoy")
            {
                // mainImage(out vec4 fragColor, in vec2 fragCoord): parametre adlarını oku
                foreach (int[] a in SplitArgs(openParen, closeParen, null))
                {
                    bool isOut = false;
                    string last = null;
                    for (int j = a[0]; j <= a[1]; j++)
                    {
                        if (C(j).Text == "out" || C(j).Text == "inout") isOut = true;
                        if (C(j).Kind == GlslTokenKind.Identifier) last = C(j).Text;
                    }
                    if (isOut) _color = last; else coord = last;
                }
            }
            if (_color == null) _color = _idents.Contains("fragColor") && _dialect != "shadertoy" ? Unique("fragColor") : "fragColor";

            if (typeAt >= 0) _repl[_ci[typeAt]] = "half4";
            _repl[_ci[nameAt]] = "effectMain";
            // Parametre listesinin tamamı → "float2 p"
            if (closeParen - openParen > 1) RemoveRaw(_ci[openParen] + 1, _ci[closeParen] - 1);
            _suf[_ci[openParen]] = "float2 " + _p;

            var init = new StringBuilder();
            init.Append("\n    float4 " + _color + " = float4(0.0);   // " + (_dialect == "shadertoy" ? "ShaderToy'un 'out' rengi" : "gl_FragColor") + " artık yerel değişken; sonda döndürülür");
            if (coord != null)
                init.Append("\n    float2 " + coord + " = float2(" + _p + ".x, uResolution.y - " + _p + ".y);   // ShaderToy'da y YUKARI, bizde AŞAĞI: y'yi çevir");
            // '{' ile gövde AYNI satırdaysa (tek satırlık shader) eklediğimiz '//' yorumları gövdeyi yutmasın: satır sonu ekle
            int after = _ci[_entryOpen] + 1;
            while (after < _t.Count && _t[after].Kind == GlslTokenKind.Whitespace) after++;
            if (after < _t.Count && _t[after].Kind != GlslTokenKind.Newline && _t[after].Kind != GlslTokenKind.LineComment) init.Append("\n    ");
            _suf[_ci[_entryOpen]] = init.ToString();
            if (_entryClose >= 0) _pre[_ci[_entryClose]] = "    return half4(" + _color + ");\n";

            _identMap["gl_FragColor"] = _color;
        }

        private bool InEntry(int k) { return _entryOpen >= 0 && k > _entryOpen && k < _entryClose; }

        // ================================================================ Jeton jeton çeviri

        private void ConvertTokens()
        {
            for (int k = 0; k < _ci.Count; k++)
            {
                int raw = _ci[k];
                if (_repl[raw] != null) continue;   // önceki adımda değiştirildi/silindi
                GlslToken t = _t[raw];

                if (t.Kind == GlslTokenKind.Identifier)
                {
                    if (PrevIsDot(k)) continue;     // .x, .rgb, yapı üyesi: dokunma
                    string s = t.Text;
                    bool call = CodeIs(k + 1, "(");

                    if (call && (TextureCalls.Contains(s) || s == "IMG_NORM_PIXEL")) { ConvertTextureCall(k, false); continue; }
                    if (call && s == "IMG_PIXEL") { ConvertTextureCall(k, true); continue; }
                    if (call && s == "texelFetch") { ConvertTexelFetch(k); continue; }
                    if (call && (s == "textureSize" || s == "IMG_SIZE")) { ReplaceCall(k, "int2(uResolution)", s == "IMG_SIZE" ? "uResolution" : null); continue; }
                    if (call && (s == "IMG_THIS_PIXEL" || s == "IMG_THIS_NORM_PIXEL"))
                    {
                        ReplaceCall(k, "float4(image.eval(" + _p + "))", null);
                        if (!InEntry(k)) Warn(t.Line, "ENTRY_ONLY", s + " giriş fonksiyonu dışında kullanılmış; '" + _p + "' orada tanımsız.", "Pikseli main içinde okuyup fonksiyona argüman olarak verin.");
                        continue;
                    }
                    if (s == "iChannelResolution" && call == false && CodeIs(k + 1, "[") && Match(k + 1) > 0)
                    {
                        // iChannelResolution[i] → yardımcı fonksiyon çağrısı (SkSL'de ShaderToy'un dizisi yok)
                        int cl = Match(k + 1);
                        _repl[raw] = "iChannelResolution_sk";
                        _repl[_ci[k + 1]] = "(";
                        _repl[_ci[cl]] = ")";
                        _needChanRes = true;
                        Warn(t.Line, "FIXED_VALUE", "iChannelResolution sabit verildi: iChannel0 = video karesi boyutu, öteki kanallar = 256×256 (kodla gürültü dokusu).", null);
                        continue;
                    }
                    if (s == "iChannelTime" && CodeIs(k + 1, "[") && Match(k + 1) > 0)
                    {
                        _repl[raw] = "0.0";
                        RemoveRaw(_ci[k + 1], _ci[Match(k + 1)]);
                        Warn(t.Line, "FIXED_VALUE", "iChannelTime (kanal zamanı) sabit 0.0 verildi.", null);
                        continue;
                    }
                    if (s == "for") { CheckLoop(k); continue; }
                    if (s == "while" || s == "do")
                    {
                        Warn(t.Line, "WHILE_LOOP", "'" + s + "' döngüsü SkSL efektlerinde desteklenmiyor.", "Sabit sınırlı bir for döngüsüne çevirin: for (int i = 0; i < 64; i++) { if (...) break; }");
                        continue;
                    }
                    if (s == "discard")
                    {
                        if (InEntry(k))
                        {
                            _repl[raw] = "return half4(image.eval(" + _p + "))";
                            Warn(t.Line, "DISCARD", "'discard' SkSL'de yok; pikselin girdideki rengini döndüren 'return' yapıldı.", null);
                        }
                        else Warn(t.Line, "DISCARD", "'discard' SkSL'de yok ve giriş fonksiyonu dışında çevrilemedi.", "Fonksiyondan bir bayrak döndürüp main içinde 'return' kullanın.");
                        continue;
                    }
                    if (s == "return" && InEntry(k) && CodeIs(k + 1, ";")) { _repl[raw] = "return half4(" + _color + ")"; continue; }
                    if (s == "lowp" || s == "mediump" || s == "highp")
                    {
                        _repl[raw] = "";
                        if (raw + 1 < _t.Count && _t[raw + 1].Kind == GlslTokenKind.Whitespace) _repl[raw + 1] = "";
                        continue;
                    }
                    if (s == "dFdx" || s == "dFdy" || s == "fwidth")
                        Warn(t.Line, "DERIVATIVE", "'" + s + "' (komşu piksel türevi) SkSL efektlerinde yok.", "Komşu pikseli kendiniz hesaplayın: f(p + float2(1, 0)) - f(p).");
                    if (s == "uint" || s == "uvec2" || s == "uvec3" || s == "uvec4")
                        Warn(t.Line, "UINT", "İşaretsiz tamsayı ('" + s + "') SkSL efektlerinde yok."
                            + (_hashLikeFunc != null ? " '" + _hashLikeFunc + "' bir hash fonksiyonu gibi görünüyor (bit işlemli rastgele sayı üreteci)." : ""),
                            HashHint);
                    if (_textureSources.Contains(s) && !call)
                        Warn(t.Line, "TEXTURE_UNKNOWN", "Doku '" + s + "' doku fonksiyonu dışında kullanılmış (ör. fonksiyona sampler2D argümanı); çevrilemedi.",
                            "Dokuyu fonksiyona vermek yerine fonksiyonun içinde sampleUv(uv) çağırın.");
                    if (_globals.Contains(s) && _depth[k] > 0 && IsAssigned(k))
                        Warn(t.Line, "GLOBAL_WRITE", "Global değişken '" + s + "' fonksiyon içinde değiştiriliyor; derleme başarısız olursa nedeni bu olabilir.",
                            "Yerel değişkene çevirip parametreyle geçirin: fonksiyon değeri döndürsün (cam = setup(cam);) ya da inout parametre alsın.");

                    if (call && Polyfills.ContainsKey(s) && !_definedFunctions.Contains(s))
                    {
                        _repl[raw] = s + "_sk";
                        if (_polyfillsUsed.Add(s))
                            Warn(t.Line, "POLYFILL", "'" + s + "' SkSL efektlerinde yok; dosyanın başına eklenen '" + s + "_sk' yardımcısıyla değiştirildi.", null);
                        continue;
                    }
                    if (call && (s == "determinant" || s == "inverse" || s == "transpose" || s == "outerProduct"))
                        Warn(t.Line, "UNSUPPORTED_FUNC", "'" + s + "' (matris fonksiyonu) SkSL efektlerinde yok.", "2x2 için elle yazın: determinant = a.x*b.y - a.y*b.x.");
                    if (TypeNames.Contains(s) && CodeIs(k + 1, "[") && CodeIs(k + 3, "]") && CodeIs(k + 4, "("))
                        Warn(t.Line, "ARRAY_CTOR", "Dizi kurucusu ('" + s + "[...](...)') SkSL efektlerinde yok.", "Diziyi bildirip elemanları tek tek atayın: float a[3]; a[0] = 1.0; ...");

                    string mapped = MapIdentifier(s, t.Line, InEntry(k));
                    if (mapped != null) _repl[raw] = mapped;
                }
                else if (t.Kind == GlslTokenKind.Punct)
                {
                    string s = t.Text;
                    if (s == "%" || s == "%=")
                        Warn(t.Line, "INT_OP", "'%' (kalan) işleci SkSL efektlerinde yok.", "mod(x, y) kullanın; tamsayıysa float'a çevirin: int(mod(float(a), float(b))).");
                    else if (s == "&" || s == "|" || s == "^" || s == "~" || s == "<<" || s == ">>" || s == "&=" || s == "|=" || s == "^=" || s == "<<=" || s == ">>=")
                        Warn(t.Line, "INT_OP", "Bit işleci '" + s + "' SkSL efektlerinde yok." + (_hashLikeFunc != null ? " '" + _hashLikeFunc + "' bir hash fonksiyonu gibi görünüyor." : ""),
                            HashHint + " 2'nin kuvvetiyle çarpma/bölme (x * 4.0) << yerine geçer.");
                }
            }
        }

        // SkSL efektlerinde (GLSL ES 1.0 düzeyi) olmayan ama sık kullanılan fonksiyonlar: aynı adla yardımcı ekleriz (+ "_sk")
        // T: float, float2, float3, float4 için ayrı ayrı yazılır (SkSL aşırı yüklemeyi destekler)
        private static readonly Dictionary<string, string> Polyfills = new Dictionary<string, string>
        {
            { "round", "T round_sk(T x) { return floor(x + 0.5); }   // en yakın tamsayı" },
            { "trunc", "T trunc_sk(T x) { return sign(x) * floor(abs(x)); }   // ondalığı at (sıfıra doğru)" },
            { "sinh", "T sinh_sk(T x) { return (exp(x) - exp(-x)) * 0.5; }" },
            { "cosh", "T cosh_sk(T x) { return (exp(x) + exp(-x)) * 0.5; }" },
            { "tanh", "T tanh_sk(T x) { T e = exp(-2.0 * abs(x)); return sign(x) * (1.0 - e) / (1.0 + e); }   // büyük x'te taşmasın diye |x| ile" }
        };

        /// <summary>Tek sözcüğün karşılığı (null = değişmez). Yan etki: kullanılan standart uniform'ları ve uyarıları kaydeder.</summary>
        private string MapIdentifier(string s, int line, bool inEntry)
        {
            string v;
            if (_macroRaw.TryGetValue(s, out v) && !_expanding.Contains(s))
            {
                string done;
                if (!_macros.TryGetValue(s, out done))
                {
                    _expanding.Add(s);
                    done = v.Length == 0 ? "" : "(" + ConvertFragment(v) + ")";
                    _expanding.Remove(s);
                    _macros[s] = done;
                }
                return done;
            }
            if (_identMap.TryGetValue(s, out v))
            {
                if (v.Contains("uTime")) _usesTime = true;
                if (v.Contains("uFrame")) _usesFrame = true;
                return v;
            }
            if (TypeMap.TryGetValue(s, out v)) return v;

            switch (s)
            {
                case "iTime":
                case "iGlobalTime":
                    _usesTime = true;
                    return "uTime";
                case "iFrame":
                    _usesFrame = true;
                    return "int(uFrame)";   // ShaderToy'da iFrame tamsayı; bizim uFrame float
                case "iResolution":
                    return "float3(uResolution, 1.0)";
                case "iMouse":
                    Warn(line, "IMOUSE", "iMouse (fare konumu) videoda yok; float4(0.0) verildi.", "Fareye bağlı kısmı sabit bir değerle ya da parametreyle değiştirin.");
                    return "float4(0.0)";
                case "iTimeDelta":
                    Warn(line, "FIXED_VALUE", "iTimeDelta sabit 1/30 sn verildi.", null);
                    return "(1.0 / 30.0)";
                case "iFrameRate":
                    Warn(line, "FIXED_VALUE", "iFrameRate sabit 30 verildi.", null);
                    return "30.0";
                case "iDate":
                    Warn(line, "FIXED_VALUE", "iDate (tarih/saat) desteklenmiyor; float4(0.0) verildi (belirlenimlilik: aynı video = aynı çıktı).", null);
                    return "float4(0.0)";
                case "iSampleRate":
                    Warn(line, "FIXED_VALUE", "iSampleRate (ses örnekleme hızı) sabit 44100.0 verildi.", null);
                    return "44100.0";
                case "iChannelResolution":
                case "iChannelTime":
                    Warn(line, "CHANNEL_EXTRA", "'" + s + "' desteklenmiyor.", "iChannelResolution[0].xy yerine uResolution kullanın.");
                    return null;
                case "gl_FragCoord":
                    return "float4(" + _p + ".x, uResolution.y - " + _p + ".y, 0.0, 1.0)";
            }

            if (_dialect == "isf")
            {
                switch (s)
                {
                    case "TIME":
                        _usesTime = true;
                        return "uTime";
                    case "RENDERSIZE":
                        return "uResolution";
                    case "FRAMEINDEX":
                        _usesFrame = true;
                        return "int(uFrame)";
                    case "TIMEDELTA":
                        Warn(line, "FIXED_VALUE", "TIMEDELTA sabit 1/30 sn verildi.", null);
                        return "(1.0 / 30.0)";
                    case "PASSINDEX":
                        Warn(line, "MULTIPASS", "PASSINDEX (çok geçiş) desteklenmiyor; 0 verildi.", null);
                        return "0";
                    case "DATE":
                        Warn(line, "FIXED_VALUE", "DATE desteklenmiyor; float4(0.0) verildi.", null);
                        return "float4(0.0)";
                    case "isf_FragNormCoord":
                    case "vv_FragNormCoord":
                        // ISF'te normalize koordinat 0–1 ve y YUKARI: bizim p (y aşağı) çevrilip kare boyutuna bölünür
                        return "(float2(" + _p + ".x, uResolution.y - " + _p + ".y) / uResolution)";
                }
            }
            return null;
        }

        private bool IsAssigned(int k)
        {
            if (CodeIs(k + 1, "++") || CodeIs(k + 1, "--") || CodeIs(k - 1, "++") || CodeIs(k - 1, "--")) return true;
            int j = k + 1;
            // a.x = ..., a[i] = ... da atamadır
            while (j < _ci.Count && (C(j).Text == "." || C(j).Text == "["))
            {
                if (C(j).Text == "[") { j = Match(j); if (j < 0) return false; j++; }
                else j += 2;
            }
            return j < _ci.Count && AssignOps.Contains(C(j).Text);
        }

        /// <summary>texture(iChannel0, uv[, bias]) / IMG_NORM_PIXEL(img, uv) → sampleUv(uv); IMG_PIXEL(img, c) → samplePx(c).</summary>
        private void ConvertTextureCall(int k, bool pixel)
        {
            GlslToken name = C(k);
            int open = k + 1, close = Match(open);
            if (close < 0) return;
            var commas = new List<int>();
            List<int[]> args = SplitArgs(open, close, commas);
            if (args.Count < 2) return;

            int[] src = args[0];
            string srcName = src[0] == src[1] ? C(src[0]).Text : null;
            if (srcName == null || !_textureSources.Contains(srcName))
            {
                Warn(name.Line, "TEXTURE_UNKNOWN", "'" + name.Text + "' bilinmeyen bir dokudan okuyor ('" + (srcName ?? "ifade") + "'); çevrilemedi.",
                    "Tek girdi video karesidir: iChannel0 (ShaderToy), inputImage (ISF) ya da sampler2D uniform'u.");
                return;
            }
            // G78: ShaderToy'un gürültü dokuları (iChannel1..3) ve 3B okunan iChannel0 → kodla gürültü
            bool is3D = _dialect == "shadertoy" && !pixel && args.Count >= 2 && IsVec3Coord(args[1]);
            if (IsNoiseChannel(srcName, is3D))
            {
                _repl[_ci[k]] = is3D ? "noiseTex3" : "noiseTex2";
                RemoveRaw(_ci[src[0]], _ci[args[1][0]] - 1);                       // "iChannelN, " sil
                if (args.Count > 2) RemoveRaw(_ci[commas[1]], _ci[close] - 1);     // lod / bias argümanı yok sayılır (gürültü dokusunda anlamsız)
                WarnTextureSubstitute(name.Line, srcName, is3D);
                return;
            }
            if (!_primarySources.Contains(srcName))
                Warn(name.Line, "CHANNEL_EXTRA", "'" + srcName + "' desteklenmiyor: tek girdi var (video karesi); onun yerine video karesi kullanıldı.",
                    "Çok kanallı (iChannel1..3) efektler doğru görünmeyebilir.");

            _repl[_ci[k]] = pixel ? "samplePx" : "sampleUv";
            if (pixel) _needSamplePx = true; else _needSampleUv = true;
            // "iChannel0, " sil
            RemoveRaw(_ci[src[0]], _ci[args[1][0]] - 1);
            if (args.Count > 2)
            {
                RemoveRaw(_ci[commas[1]], _ci[close] - 1);
                Warn(name.Line, "LOD_IGNORED", "'" + name.Text + "' çağrısındaki ek argümanlar (lod/bias/türev) yok sayıldı.", null);
            }
        }

        // ---------------------------------------------------------------- G78: gürültü dokusu yerine kod

        /// <summary>ShaderToy'da iChannel1..3 genelde gürültü/ahşap/taş dokusudur (bizde tek girdi var: video karesi). iChannel0 yalnız 3B okunursa gürültüdür.</summary>
        private bool IsNoiseChannel(string srcName, bool is3D)
        {
            if (_dialect != "shadertoy" || srcName == null || !Regex.IsMatch(srcName, "^iChannel[0-3]$")) return false;
            return srcName != "iChannel0" || is3D;
        }

        private void WarnTextureSubstitute(int line, string srcName, bool is3D)
        {
            Warn(line, "TEXTURE_SUBSTITUTE", srcName + " dokusu kodla gürültüyle değiştirildi; görüntü orijinalden farklı olabilir (ShaderToy'un gürültü dokuları gibi davranır).",
                is3D ? "3B okuma: noiseTex3(p) (32 tekrarlı 3B değer gürültüsü). Gerçek dokuya bağlı görünüm (ahşap, taş...) yerine rastgele leke görürsünüz."
                     : "2B okuma: noiseTex2(uv) (256×256 tekrarlı değer gürültüsü). Gerçek dokuya bağlı görünüm (ahşap, taş...) yerine rastgele leke görürsünüz.");
        }

        private const string HashHint = "Rastgele sayı (hash) için kullanılıyorsa hash12(p) / hash31(p) ile değiştirin; sayılar aynı olmaz, rastgelelik aynı kalır. "
            + "Neden? Skia'nın SkSL'i işaretsiz tamsayı ve bit işleçleri (<< >> ^ & |) desteklemez; GPU'larda her yerde aynı çalışan tek sayı türü float'tır.";

        private HashSet<string> _vec3Names;

        /// <summary>Doku koordinatı 3 bileşenli mi (vec3(...) kurucusu, .xyz benzeri 3 harfli seçici ya da vec3 olarak bildirilmiş ad)? Sezgisel.</summary>
        private bool IsVec3Coord(int[] arg)
        {
            if (_vec3Names == null)
            {
                _vec3Names = new HashSet<string>();
                for (int j = 0; j + 1 < _ci.Count; j++)
                {
                    if (C(j).Text != "vec3" && C(j).Text != "float3") continue;
                    int n = j + 1;
                    while (n < _ci.Count && C(n).Kind == GlslTokenKind.Identifier && !TypeNames.Contains(C(n).Text) && !TypeMap.ContainsKey(C(n).Text))
                    {
                        _vec3Names.Add(C(n).Text);
                        if (CodeIs(n + 1, ",") && n + 2 < _ci.Count && C(n + 2).Kind == GlslTokenKind.Identifier) n += 2; else break;
                    }
                }
            }
            if (C(arg[0]).Text == "vec3" || C(arg[0]).Text == "float3") return true;
            int depth = 0;
            for (int j = arg[0]; j <= arg[1]; j++)
            {
                string s = C(j).Text;
                if (s == "(" || s == "[") { depth++; continue; }
                if (s == ")" || s == "]") { depth--; continue; }
                if (depth != 0 || C(j).Kind != GlslTokenKind.Identifier) continue;
                if (j > arg[0] && C(j - 1).Text == ".")
                {
                    if (s.Length == 3 && Regex.IsMatch(s, "^[xyzwrgbastpq]{3}$") && (j == arg[1] || C(j + 1).Text != ".")) return true;   // .xyz .rgb
                    continue;
                }
                if (_vec3Names.Contains(s) && (j == arg[1] || C(j + 1).Text != ".")) return true;
            }
            return false;
        }

        /// <summary>texelFetch(iChannel0, ivec2 c, lod) → samplePx(float2(c) + 0.5) (tamsayı piksel → piksel merkezi; yaklaşık).</summary>
        private void ConvertTexelFetch(int k)
        {
            GlslToken name = C(k);
            int open = k + 1, close = Match(open);
            if (close < 0) return;
            var commas = new List<int>();
            List<int[]> args = SplitArgs(open, close, commas);
            string srcName = args.Count > 0 && args[0][0] == args[0][1] ? C(args[0][0]).Text : null;
            bool noise = args.Count >= 2 && srcName != null && IsNoiseChannel(srcName, false);
            if (noise)
                WarnTextureSubstitute(name.Line, srcName, false);
            else
                Warn(name.Line, "TEXELFETCH", "texelFetch yaklaşık çevrildi: tamsayı piksel → samplePx(float2(c) + 0.5).",
                    srcName == "iChannel0" || (srcName != null && _primarySources.Contains(srcName))
                        ? "Önceki kareyi (Buffer) okuyan efektler tek geçişte çalışmaz; girdi kare okunur."
                        : "Bu doku desteklenmiyor; video karesi okunur.");
            if (args.Count < 2 || srcName == null || !_textureSources.Contains(srcName)) return;

            // Gürültü dokusunda texel (c + 0.5) / 256 noktasına denk gelir (256 = gürültü dokusunun kenarı); video karesinde piksel okunur
            _repl[_ci[k]] = noise ? "noiseTex2((float2" : "samplePx(float2";
            string tail = noise ? ") + 0.5) / 256.0" : ") + 0.5";
            if (!noise) _needSamplePx = true;
            RemoveRaw(_ci[args[0][0]], _ci[args[1][0]] - 1);
            if (args.Count > 2)
            {
                _repl[_ci[commas[1]]] = tail;
                RemoveRaw(_ci[commas[1]] + 1, _ci[close] - 1);
            }
            else _pre[_ci[close]] = tail;
        }

        /// <summary>AD(...) çağrısının tamamını bir metinle değiştirir (argümanlar silinir).</summary>
        private void ReplaceCall(int k, string text, string overrideText)
        {
            int open = k + 1, close = Match(open);
            if (close < 0) return;
            _repl[_ci[k]] = overrideText ?? text;
            RemoveRaw(_ci[open], _ci[close]);
        }

        /// <summary>for (başlangıç; koşul; artış): koşulda döngü değişkeni ve sabitler dışında bir ad varsa uyarı.</summary>
        private void CheckLoop(int k)
        {
            if (!CodeIs(k + 1, "(")) return;
            int open = k + 1, close = Match(open);
            if (close < 0) return;
            var semis = new List<int>();
            int depth = 0;
            for (int j = open + 1; j < close; j++)
            {
                string s = C(j).Text;
                if (s == "(" || s == "[") depth++;
                else if (s == ")" || s == "]") depth--;
                else if (s == ";" && depth == 0) semis.Add(j);
            }
            if (semis.Count != 2) return;

            string loopVar = null;
            for (int j = open + 1; j < semis[0]; j++)
                if (C(j).Kind == GlslTokenKind.Identifier && CodeIs(j + 1, "=")) { loopVar = C(j).Text; break; }

            for (int j = semis[0] + 1; j < semis[1]; j++)
            {
                GlslToken t = C(j);
                if (t.Kind != GlslTokenKind.Identifier || PrevIsDot(j)) continue;
                string s = t.Text;
                if (s == loopVar || _consts.Contains(s) || TypeNames.Contains(s) || TypeMap.ContainsKey(s)) continue;
                Warn(t.Line, "LOOP_BOUND", "Döngü sınırı sabit değil ('" + s + "'); SkSL döngü sınırının derleme anında bilinmesini ister.",
                    "Sabit bir üst sınır koyup içeride çıkın: for (int i = 0; i < 64; i++) { if (i >= n) break; ... }");
                break;
            }
        }

        // ================================================================ Çıktı

        private sealed class OutLine
        {
            public readonly StringBuilder Text = new StringBuilder();
            public int Src = -1;
        }

        private void Assemble()
        {
            var lines = new List<OutLine>();
            Action<string> gen = text => { var l = new OutLine { Src = 0 }; l.Text.Append(text); lines.Add(l); };

            // 1) Üst bilgi
            foreach (string l in BuildHeader().Replace("\r\n", "\n").Split('\n')) gen(l);
            gen("// GLSL'den (" + _dialect + ") yarı otomatik dönüştürüldü; ayrıntı ve uyarı listesi: docs\\GLSL_DONUSTURME.md");
            gen("// Görsel: çevrilen shader'ın görüntüsünü effectMain() üretir; en alttaki main() onu zarfla (uEnv · uIntensity) girdi karenin üstüne karıştırır.");

            // 2) Standart uniform'lar + parametreler + yardımcılar
            gen("uniform shader image;");
            gen("uniform float2 uResolution;");
            if (_usesTime) gen("uniform float uTime;");
            if (_usesFrame) gen("uniform float uFrame;");
            gen("uniform float uEnv;");
            gen("uniform float uIntensity;");
            foreach (string p in _paramLines) gen(p);
            foreach (string c in _constLines) gen(c);
            if (_needSampleUv)
            {
                gen("// Doku okuma: GLSL'de uv 0–1 ve y YUKARI; image.eval ise PİKSEL ister ve y AŞAĞI → y'yi çevir (1 − y), kare boyutuyla çarp.");
                gen("float4 sampleUv(float2 uv) { return float4(image.eval(float2(uv.x, 1.0 - uv.y) * uResolution)); }");
            }
            if (_needSamplePx)
            {
                gen("// Piksel koordinatıyla okuma (GLSL'de y yukarı sayılır): y'yi kare yüksekliğinden çıkararak bizim düzene çevir.");
                gen("float4 samplePx(float2 c) { return float4(image.eval(float2(c.x, uResolution.y - c.y))); }");
            }
            if (_needChanRes)
            {
                gen("// ShaderToy'un iChannelResolution[i] dizisi yerine: kanal 0 = video karesi, ötekiler = 256x256 gürültü dokusu.");
                gen("float3 iChannelResolution_sk(int i) { return i == 0 ? float3(uResolution, 1.0) : float3(256.0, 256.0, 1.0); }");
            }
            gen("");

            // 3) Çevrilen gövde (jetonlar sırayla; satır eşlemesi tutulur)
            var cur = new OutLine();
            lines.Add(cur);
            for (int i = 0; i < _t.Count; i++)
            {
                GlslToken t = _t[i];
                if (_pre[i] != null) Write(lines, ref cur, _pre[i], t.Line, false);
                if (t.Kind == GlslTokenKind.Newline && _repl[i] == null)
                {
                    if (cur.Src < 0) cur.Src = t.Line;
                    cur = new OutLine();
                    lines.Add(cur);
                }
                else Write(lines, ref cur, _repl[i] ?? t.Text, t.Line, _repl[i] == null);
                if (_suf[i] != null) Write(lines, ref cur, _suf[i], t.Line, false);
            }
            if (cur.Src < 0) cur.Src = _t.Count > 0 ? _t[_t.Count - 1].Line : 0;

            // Silinen yapılardan boş kalan satırlar düşer; dosya sonundaki boş satırlar tek boşluğa iner
            lines.RemoveAll(l => l.Src > 0 && _removedLines.Contains(l.Src) && l.Text.ToString().Trim().Length == 0);
            while (lines.Count > 0 && lines[lines.Count - 1].Src != 0 && lines[lines.Count - 1].Text.ToString().Trim().Length == 0) lines.RemoveAt(lines.Count - 1);

            // 4) Sarmalayıcı (karışım kipine göre)
            string blend = string.IsNullOrWhiteSpace(_opt.Blend) ? "normal" : _opt.Blend.Trim().ToLowerInvariant();
            gen("");
            gen("// ===== Dönüştürücünün sarmalayıcısı =====");
            if (blend == "add" || blend == "screen")
            {
                gen("// Overlay (blend " + blend + "): çevrilen shader SİYAH zeminde ışık üretir, motor bunu kareye bindirir (docs\\EFEKT_YAZMA.md, Karışım modu).");
                gen("// Zarf kuralı: uEnv · uIntensity = 0 iken ışık 0 = SİYAH → bindirilince kare HİÇ değişmez.");
                gen("half4 main(float2 p) {");
                gen("    float k = clamp(uEnv * uIntensity, 0.0, 1.0);");
                gen("    if (k <= 0.0) return half4(0.0, 0.0, 0.0, 1.0);   // zarf kapalı: ışık yok");
                gen("    half4 fx = effectMain(p);");
                gen("    return half4(clamp(fx.rgb * half(k), half3(0.0), half3(1.0)), 1.0);   // ışığın gücü zarfla ölçeklenir");
                gen("}");
            }
            else if (blend == "multiply")
            {
                gen("// Çarpma (blend multiply): efekt beyaza (1) yakın yerlerde kareyi değiştirmez. uEnv · uIntensity = 0 → tam beyaz → kare aynen kalır.");
                gen("half4 main(float2 p) {");
                gen("    float k = clamp(uEnv * uIntensity, 0.0, 1.0);");
                gen("    if (k <= 0.0) return half4(1.0);");
                gen("    half4 fx = effectMain(p);");
                gen("    return half4(mix(half3(1.0), fx.rgb, half(k)), 1.0);");
                gen("}");
            }
            else
            {
                gen("// Zarf kuralı (docs\\EFEKT_YAZMA.md §7): uEnv · uIntensity = 0 iken kare HİÇ değişmez; 1'e çıktıkça efektin görüntüsü");
                gen("// girdinin üstüne karışır. mix(a, b, k) = a·(1 − k) + b·k → k = 0: yalnız girdi, k = 1: yalnız efekt.");
                gen("half4 main(float2 p) {");
                gen("    half4 src = image.eval(p);");
                gen("    float k = clamp(uEnv * uIntensity, 0.0, 1.0);");
                gen("    if (k <= 0.0) return src;          // zarf kapalı: girdi kare bayt bayt aynen geçer");
                gen("    half4 fx = effectMain(p);");
                gen("    fx.a = src.a;                       // kareler opak: alfayı girdiden al");
                gen("    return mix(src, fx, half(k));");
                gen("}");
            }

            var sb = new StringBuilder();
            _result.LineMap = new int[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(lines[i].Text.ToString().TrimEnd());
                _result.LineMap[i] = Math.Max(0, lines[i].Src);
            }
            sb.Append('\n');
            _result.Sksl = sb.ToString();
        }

        /// <summary>Metni çıktıya yazar. followSource: metin girdiden aynen geliyorsa içindeki her '\n' girdide de bir satır ilerler.</summary>
        private static void Write(List<OutLine> lines, ref OutLine cur, string text, int srcLine, bool followSource)
        {
            if (text.Length == 0) return;
            int line = srcLine;
            int start = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] != '\n') continue;
                string part = text.Substring(start, i - start);
                if (part.Length > 0)
                {
                    if (cur.Src < 0) cur.Src = line;
                    cur.Text.Append(part);
                }
                if (i < text.Length)
                {
                    if (cur.Src < 0) cur.Src = line;
                    cur = new OutLine();
                    lines.Add(cur);
                    if (followSource) line++;
                }
                start = i + 1;
            }
        }

        private string BuildHeader()
        {
            string code = (_opt.Code ?? "").Trim();
            if (code.Length == 0) code = "converted";
            else if (!CodeRegex.IsMatch(code))
            {
                Warn(0, "CODE_INVALID", "Kod '" + code + "' geçersiz; 'converted' kullanıldı.", "Kod küçük harfle başlamalı; yalnız a-z, 0-9 ve _ (ör. 'neon_dalga').");
                code = "converted";
            }
            string name = string.IsNullOrWhiteSpace(_opt.Name) ? "Dönüştürülmüş efekt" : _opt.Name.Trim();
            string desc = !string.IsNullOrWhiteSpace(_opt.Description) ? _opt.Description.Trim()
                : !string.IsNullOrWhiteSpace(_isfDescription) ? _isfDescription.Trim()
                : "GLSL'den (" + _dialect + ") yarı otomatik dönüştürülmüş efekt.";

            string source = (_opt.Source ?? "").Trim();
            if (source.Length == 0)
            {
                source = "bilinmiyor";
                Warn(0, "SOURCE_UNKNOWN", "Kaynak adresi boş; 'bilinmiyor' yazıldı.", "Efekti aldığınız sayfanın adresini (ör. ShaderToy bağlantısı) 'Kaynak' kutusuna yazın.");
            }
            string license = (_opt.License ?? "").Trim();
            if (license.Length == 0)
            {
                license = "bilinmiyor";
                Warn(0, "LICENSE_UNKNOWN", "Lisans boş; 'bilinmiyor' yazıldı.",
                    "ShaderToy'da açıkça yazılmadıysa lisans CC BY-NC-SA 3.0'dır (atıf zorunlu, ticari kullanım yok)." + (_isfCredit != null ? " ISF CREDIT: " + _isfCredit : ""));
            }

            var o = new JObject
            {
                ["schemaVersion"] = 1,
                ["code"] = code,
                ["name"] = name,
                ["category"] = "Genel",
                ["description"] = desc,
                ["blend"] = "normal",
                ["envelope"] = new JObject { ["attackMs"] = 30, ["holdMs"] = 400, ["decayMs"] = 300, ["curve"] = "smooth" },
                ["source"] = source,
                ["license"] = license
            };
            // "author": ayrıştırıcı tanımadığı anahtarları yok sayar; telif satırı dosyada okunur kalır
            if (!string.IsNullOrWhiteSpace(_opt.Author)) o["author"] = _opt.Author.Trim();
            // Kategori ve karışım kipi seçenekten (ışık/overlay efektleri blend add/screen ister)
            if (!string.IsNullOrWhiteSpace(_opt.Category)) o["category"] = _opt.Category.Trim();
            if (!string.IsNullOrWhiteSpace(_opt.Blend)) o["blend"] = _opt.Blend.Trim();
            // JSON içinde "*/" yorumu kapatır: "*\/" JSON'da aynı metindir
            return "/*" + o.ToString(Formatting.Indented).Replace("*/", "*\\/") + "*/";
        }

        // ================================================================ Derleme

        private void CompileOutput()
        {
            DescriptorResult parsed = EffectDescriptor.Parse(_result.Sksl);
            foreach (string e in parsed.Errors)
            {
                Match m = SatirRegex.Match(e);
                _result.CompileErrors.Add(m.Success
                    ? new CompileError { Line = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Message = m.Groups[2].Value }
                    : new CompileError { Line = 0, Message = e });
            }

            CompileResult compiled = EffectCompiler.Compile(_result.Sksl);
            if (compiled.Success) compiled.Effect.Dispose();
            else _result.CompileErrors.AddRange(compiled.Errors);
            _result.Compiled = parsed.Success && compiled.Success;
            // G78 ölçümü: Skia fonksiyon içinde değiştirilen global değişkeni DERLİYOR ve doğru çalıştırıyor; derlendiyse uyarı yanıltıcıdır, kaldır.
            if (compiled.Success) _result.Warnings.RemoveAll(w => w.Code == "GLOBAL_WRITE");
        }
    }
}
