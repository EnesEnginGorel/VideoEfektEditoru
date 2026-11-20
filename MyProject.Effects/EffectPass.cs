using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyProject.Effects
{
    /// <summary>
    /// Çok geçişli efektin bir bölümü ("// @pass ad scale=0.5 in=onceki" satırıyla başlar). Biçimin tek tanımı docs\EFEKT_YAZMA.md §14.
    /// Bölüm = ayrı bir SkSL shader'ı (kendi main'i); ara sonuçlar küçük dokulara çizilir, SON bölüm efektin çıktısıdır.
    /// </summary>
    public sealed class EffectPassSpec
    {
        public const int MaxPasses = 8;
        public const int MaxInputs = 3;
        /// <summary>Geçerli ölçekler: 1 = tam çözünürlük, 0.5 = yarı, 0.25 = çeyrek, 0.125 = sekizde bir (her kenarda).</summary>
        public static readonly float[] ValidScales = { 1f, 0.5f, 0.25f, 0.125f };

        public string Name { get; set; }
        public float Scale { get; set; } = 1f;
        /// <summary>Bu geçişin okuyacağı ÖNCEKİ geçişlerin adları (en çok 3). "image" her geçişte zaten okunabilir.</summary>
        public string[] Inputs { get; set; } = new string[0];
        /// <summary>"// @pass" satırının dosyadaki 1 tabanlı satırı.</summary>
        public int Line { get; set; }
        /// <summary>Bölümün son satırı (dahil): bir sonraki @pass satırından önceki satır ya da dosyanın sonu.</summary>
        public int EndLine { get; set; }

        /// <summary>Ara doku genişliği = ceil(kare genişliği × ölçek), en az 1.</summary>
        public int WidthFor(int frameWidth) { return Math.Max(1, (int)Math.Ceiling(frameWidth * (double)Scale)); }
        public int HeightFor(int frameHeight) { return Math.Max(1, (int)Math.Ceiling(frameHeight * (double)Scale)); }

        private static readonly Regex PassLine = new Regex(@"^\s*//\s*@pass\b(.*)$", RegexOptions.Compiled);
        private static readonly Regex ShaderDecl = new Regex(@"^\s*uniform\s+shader\s+(\w+)\s*;", RegexOptions.Compiled);
        private static readonly Regex NameRegex = new Regex(@"^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.Compiled);
        private static readonly string[] KnownKeys = { "scale", "in" };

        /// <summary>
        /// Dosyadaki @pass bölümlerini okur ve doğrular. @pass satırı yoksa BOŞ liste (dosya eskisi gibi tek geçiştir).
        /// Hatalar errors'a "Satır N" numarasıyla (CompileError.Line) eklenir; hata varsa dönen liste güvenilmez.
        /// </summary>
        internal static List<EffectPassSpec> ParseAll(string sksl, List<CompileError> errors)
        {
            var specs = new List<EffectPassSpec>();
            if (sksl == null) return specs;
            string[] lines = sksl.Replace("\r\n", "\n").Split('\n');
            int from = EffectDescriptor.HeaderEndLine(sksl);   // üst bilginin bittiği satır; @pass ondan sonra aranır

            var raw = new List<string>();
            for (int i = Math.Max(from, 1) - 1; i < lines.Length; i++)
            {
                Match m = PassLine.Match(lines[i]);
                if (!m.Success) continue;
                specs.Add(new EffectPassSpec { Line = i + 1 });
                raw.Add(m.Groups[1].Value);
            }
            if (specs.Count == 0) return specs;

            for (int k = 0; k < specs.Count; k++)
                specs[k].EndLine = k + 1 < specs.Count ? specs[k + 1].Line - 1 : lines.Length;

            if (specs.Count > MaxPasses)
                errors.Add(new CompileError { Line = specs[MaxPasses].Line, Message = "Bir efekt en çok " + MaxPasses + " geçişten oluşabilir, " + specs.Count + " bulundu. Gereksiz ara geçişleri atın ya da birleştirin." });

            // ileri başvuruyu tanımak için önce BÜTÜN adlar okunur (doğrulama aşağıda)
            for (int k = 0; k < specs.Count; k++)
            {
                string[] pre = raw[k].Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries);
                specs[k].Name = pre.Length > 0 && !pre[0].Contains("=") ? pre[0] : "geçiş" + (k + 1);
            }

            var seen = new List<string>();
            for (int k = 0; k < specs.Count; k++)
            {
                EffectPassSpec s = specs[k];
                string at = "Geçiş " + (k + 1) + ": ";
                string[] tokens = raw[k].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

                if (tokens.Length == 0 || tokens[0].Contains("="))
                {
                    errors.Add(new CompileError { Line = s.Line, Message = at + "'// @pass' satırında geçiş adı yok. Örnek: // @pass blurH scale=0.25 in=bright" });
                    s.Name = "geçiş" + (k + 1);
                }
                else
                {
                    s.Name = tokens[0];
                    if (!NameRegex.IsMatch(s.Name))
                        errors.Add(new CompileError { Line = s.Line, Message = at + "geçiş adı '" + s.Name + "' geçersiz: harfle başlamalı, yalnız harf/rakam/_ içermeli (ör. bright, blurH)." });
                    else if (s.Name == "image")
                        errors.Add(new CompileError { Line = s.Line, Message = at + "'image' adı efektin girdi karesine ayrılmıştır; geçişe başka ad verin (ör. bright)." });
                    else if (seen.Contains(s.Name))
                        errors.Add(new CompileError { Line = s.Line, Message = at + "'" + s.Name + "' adlı geçiş iki kez tanımlanmış; her geçişin adı eşsiz olmalı." });
                }
                string where = "Geçiş '" + s.Name + "': ";
                seen.Add(s.Name);

                var inputs = new List<string>();
                for (int t = 1; t < tokens.Length; t++)
                {
                    int eq = tokens[t].IndexOf('=');
                    if (eq <= 0 || eq == tokens[t].Length - 1)
                    {
                        errors.Add(new CompileError { Line = s.Line, Message = where + "'" + tokens[t] + "' anlaşılamadı; biçim anahtar=değer olmalı (scale=0.5 ya da in=bright,blurH)." });
                        continue;
                    }
                    string key = tokens[t].Substring(0, eq);
                    string val = tokens[t].Substring(eq + 1);
                    if (key == "scale")
                    {
                        double d;
                        if (!double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || !ValidScales.Any(v => Math.Abs(v - d) < 1e-9))
                        {
                            double nearest = double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d)
                                ? ValidScales.OrderBy(v => Math.Abs(v - d)).First() : 1;
                            errors.Add(new CompileError { Line = s.Line, Message = where + "scale='" + val + "' geçersiz. Geçerli değerler: 1, 0.5, 0.25, 0.125 (bunu mu demek istediniz: " + nearest.ToString(CultureInfo.InvariantCulture) + "?). Ondalık ayırıcı NOKTA olmalı." });
                        }
                        else s.Scale = (float)d;
                    }
                    else if (key == "in")
                    {
                        foreach (string nm in val.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) inputs.Add(nm);
                    }
                    else
                    {
                        string guess = TextHelp.Closest(key, KnownKeys);
                        errors.Add(new CompileError { Line = s.Line, Message = where + "bilinmeyen anahtar '" + key + "'" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") + " Geçerli: scale, in." });
                    }
                }

                if (inputs.Count > MaxInputs)
                    errors.Add(new CompileError { Line = s.Line, Message = where + "in= en çok " + MaxInputs + " ad alabilir, " + inputs.Count + " verilmiş." });
                var cleanInputs = new List<string>();
                var earlier = specs.Take(k).Select(x => x.Name).ToList();
                foreach (string nm in inputs)
                {
                    if (nm == "image") continue;   // image her geçişte zaten okunabilir
                    if (cleanInputs.Contains(nm)) { errors.Add(new CompileError { Line = s.Line, Message = where + "in= listesinde '" + nm + "' iki kez yazılmış." }); continue; }
                    if (earlier.Contains(nm)) { cleanInputs.Add(nm); continue; }
                    bool laterOrSelf = specs.Skip(k).Any(x => x.Name == nm);
                    if (laterOrSelf)
                        errors.Add(new CompileError { Line = s.Line, Message = where + "in=" + nm + " ileri başvuru: '" + nm + "' bu geçişten SONRA (ya da bu geçiş) tanımlı. Bir geçiş yalnız ÖNCEKİ geçişleri okuyabilir (döngü olmaz). Önceki geçişler: " + (earlier.Count == 0 ? "(yok)" : string.Join(", ", earlier)) + "." });
                    else
                    {
                        string guess = TextHelp.Closest(nm, earlier);
                        errors.Add(new CompileError { Line = s.Line, Message = where + "in=" + nm + ": böyle bir geçiş yok. Önceki geçişler: " + (earlier.Count == 0 ? "(yok — bu ilk geçiş, yalnız 'image' okuyabilir)" : string.Join(", ", earlier)) + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") });
                    }
                }
                s.Inputs = cleanInputs.ToArray();
            }

            // Son bölüm efektin çıktısıdır: tam çözünürlükte olmalı
            EffectPassSpec last = specs[specs.Count - 1];
            if (Math.Abs(last.Scale - 1f) > 1e-6f)
                errors.Add(new CompileError { Line = last.Line, Message = "Geçiş '" + last.Name + "': SON geçiş efektin çıktısıdır, tam çözünürlükte (scale=1) olmalı; scale yazmayın ya da son geçişi ekleyin." });

            // Her bölümün okuduğu 'uniform shader' adları: image ya da in= listesindekiler
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = ShaderDecl.Match(lines[i]);
                if (!m.Success) continue;
                int lineNo = i + 1;
                string nm = m.Groups[1].Value;
                EffectPassSpec owner = specs.FirstOrDefault(x => lineNo >= x.Line && lineNo <= x.EndLine);
                if (owner == null)
                {
                    if (lineNo >= from)
                        errors.Add(new CompileError { Line = lineNo, Message = "'uniform shader " + nm + ";' ilk '// @pass' satırından ÖNCE bildirilmiş. Girdi dokuları ilgili geçişin bölümünde bildirilir." });
                    continue;
                }
                if (nm == "image" || owner.Inputs.Contains(nm)) continue;
                var allowed = new List<string> { "image" };
                allowed.AddRange(owner.Inputs);
                string g = TextHelp.Closest(nm, allowed.Concat(specs.Take(Math.Max(0, specs.IndexOf(owner))).Select(x => x.Name)));
                errors.Add(new CompileError { Line = lineNo, Message = "Geçiş '" + owner.Name + "': '" + nm + "' dokusu bu geçişin girdisi değil. Bu geçişin okuyabildikleri: " + string.Join(", ", allowed) +
                    (owner.Inputs.Length == 0 ? " (başka bir geçişi okumak için '// @pass " + owner.Name + " in=ad' yazın)" : "") + (g != null ? " — bunu mu demek istediniz: '" + g + "'?" : ".") });
            }
            return specs;
        }

        /// <summary>
        /// k. geçişin derlenecek metni: dosyanın AYNISI, yalnız öteki bölümlerin satırları BOŞ satırla değiştirilir.
        /// Satır sayısı değişmediği için derleyici hata satırı doğrudan dosya satırıdır.
        /// </summary>
        internal static string MaskedSource(string sksl, IList<EffectPassSpec> specs, int k)
        {
            string[] lines = sksl.Replace("\r\n", "\n").Split('\n');
            int firstPass = specs[0].Line;
            for (int i = 0; i < lines.Length; i++)
            {
                int lineNo = i + 1;
                bool keep = lineNo < firstPass || (lineNo >= specs[k].Line && lineNo <= specs[k].EndLine);
                if (!keep) lines[i] = "";
            }
            return string.Join("\n", lines);
        }

        /// <summary>Satır numarasının ait olduğu bölüm (ortak ön kısım = -1).</summary>
        internal static int SectionOf(IList<EffectPassSpec> specs, int lineNo)
        {
            for (int k = 0; k < specs.Count; k++)
                if (lineNo >= specs[k].Line && lineNo <= specs[k].EndLine) return k;
            return -1;
        }
    }
}
