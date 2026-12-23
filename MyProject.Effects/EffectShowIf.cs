using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyProject.Effects
{
    /// <summary>
    /// G80: parametrenin "@showIf" koşulu: başka bir parametre belirli bir değerdeyken (ya da değilken) bu ayar görüntüyü değiştirir.
    /// Koşul YALNIZ arayüzü (kilit + not) ve komut uyarılarını etkiler; render, keyframe ve kayıtlı projeler aynen çalışır.
    /// Biçim: "shape=1", "shape=1|2", "angle!=0". Seçim (@choice) parametresinde değer 0'dan başlayan sıra numarasıdır.
    /// </summary>
    public sealed class ShowIfCondition
    {
        /// <summary>Kontrol eden parametrenin adı (aynı efekt).</summary>
        public string Param { get; internal set; }
        /// <summary>true: "!=" (değerlerin HİÇBİRİ değilse); false: "=" (değerlerden BİRİYSE).</summary>
        public bool NotEqual { get; internal set; }
        public double[] Values { get; internal set; }
        /// <summary>Dosyada yazıldığı hâliyle (katalog dökümü için).</summary>
        public string Text { get; internal set; }

        private const double Tolerance = 1e-4;

        /// <summary>Kontrol eden parametrenin bu değeriyle ayar etkin mi?</summary>
        public bool IsMet(double value)
        {
            bool listed = Values.Any(v => Math.Abs(v - value) <= Tolerance);
            return NotEqual ? !listed : listed;
        }

        /// <summary>Koşulu sağlayan bir değer (tarama testi kontrol eden parametreyi buna getirir).</summary>
        public double SatisfyingValue(EffectParam controller)
        {
            return Candidates(controller).First(IsMet);
        }

        /// <summary>Koşulu SAĞLAMAYAN değerler (seçim/tamsayıda hepsi; ondalıkta uçlar, varsayılan ve listedekiler arasından).</summary>
        public IEnumerable<double> UnsatisfyingValues(EffectParam controller)
        {
            return Candidates(controller).Where(v => !IsMet(v));
        }

        // Aranacak değerler: seçim ve küçük tamsayı aralığında hepsi; yoksa listedekiler + varsayılan + aralığın sekizde birleri
        internal IEnumerable<double> Candidates(EffectParam p)
        {
            if (p.IsDiscrete && p.Max - p.Min <= 64)
            {
                for (double v = p.Min; v <= p.Max + Tolerance; v += 1) yield return v;
                yield break;
            }
            var set = new List<double>(Values) { p.Default };
            for (int i = 0; i <= 8; i++) set.Add(p.IsInt ? Math.Round(p.Min + (p.Max - p.Min) * i / 8) : p.Min + (p.Max - p.Min) * i / 8);
            foreach (double v in set.Distinct().Where(v => v >= p.Min && v <= p.Max)) yield return v;
        }
    }

    /// <summary>@showIf ayrıştırma, doğrulama ve kullanıcıya gösterilen bütün G80 metinleri (tek yerde; İngilizcesi sonra).</summary>
    public static class ShowIf
    {
        /// <summary>Komut uyarısının kodu (uyarı metni bununla başlar; hata değildir).</summary>
        public const string InactiveWarningCode = "PARAM_INACTIVE";

        private static readonly Regex Syntax = new Regex(@"^\s*([A-Za-z_]\w*)\s*(!=|=)\s*([^=!]+?)\s*$", RegexOptions.Compiled);

        /// <summary>
        /// Bütün parametreler okunduktan sonra "@showIf" metinlerini çözer (koşul başka bir parametreye başvurur).
        /// lines: parametre adı → dosya satırı (hata mesajı için).
        /// </summary>
        internal static void Resolve(List<EffectParam> parameters, Dictionary<string, int> lines, List<string> errors)
        {
            foreach (EffectParam p in parameters)
            {
                if (p.ShowIfText == null) continue;
                int line;
                string prefix = (lines.TryGetValue(p.Name, out line) ? "Satır " + line + ": " : "") + "'" + p.Name + "' için @showIf \"" + p.ShowIfText + "\": ";

                Match m = Syntax.Match(p.ShowIfText);
                if (!m.Success)
                {
                    errors.Add(prefix + "biçim geçersiz. Yazım: @showIf \"parametre=değer\", birden çok değer \"parametre=1|2\", eşit değil \"parametre!=0\" (tek bir koşul).");
                    continue;
                }
                string name = m.Groups[1].Value;
                EffectParam target = parameters.FirstOrDefault(x => x.Name == name);
                if (target == null)
                {
                    string guess = TextHelp.Closest(name, parameters.Where(x => x != p).Select(x => x.Name).ToArray());
                    errors.Add(prefix + "'" + name + "' adlı bir parametre yok" + (guess != null ? " — bunu mu demek istediniz: '" + guess + "'?" : ".") +
                               " Koşulun sol tarafı bu efektin bir parametresi olmalı.");
                    continue;
                }
                if (ReferenceEquals(target, p)) { errors.Add(prefix + "parametre kendine başvuramaz."); continue; }
                if (target.Type == "color") { errors.Add(prefix + "'" + name + "' bir renk; koşul yalnız sayı ya da seçim parametresine bağlanır."); continue; }
                if (target.ShowIfText != null)
                {
                    errors.Add(prefix + "zincir olmaz: '" + name + "' parametresinin de @showIf koşulu var. Doğrudan asıl kontrol eden parametreye bağlayın.");
                    continue;
                }

                var values = new List<double>();
                bool ok = true;
                foreach (string raw in m.Groups[3].Value.Split('|'))
                {
                    string text = raw.Trim();
                    double v;
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v))
                    {
                        string hint = "";
                        if (target.Choices != null)
                        {
                            int at = Array.FindIndex(target.Choices, c => string.Equals(c, text, StringComparison.OrdinalIgnoreCase));
                            hint = " Seçimde ad değil sıra numarası yazılır: " + Options(target) + (at >= 0 ? " — bunu mu demek istediniz: " + at + "?" : ".");
                        }
                        errors.Add(prefix + "'" + text + "' geçerli bir sayı değil." + hint);
                        ok = false;
                    }
                    else if (v < target.Min || v > target.Max || (target.IsDiscrete && v != Math.Floor(v)))
                    {
                        errors.Add(prefix + "'" + name + "' " + (target.Choices != null
                            ? "bir seçim; geçerli sıralar: " + Options(target) + ", verilen " + TextHelp.Num(v) + "."
                            : "için geçerli değerler " + TextHelp.Num(target.Min) + ".." + TextHelp.Num(target.Max) + (target.IsInt ? " (tamsayı)" : "") + ", verilen " + TextHelp.Num(v) + "."));
                        ok = false;
                    }
                    else values.Add(v);
                }
                if (!ok) continue;

                var cond = new ShowIfCondition { Param = name, NotEqual = m.Groups[2].Value == "!=", Values = values.ToArray(), Text = p.ShowIfText };
                p.ShowIf = cond;
                if (!cond.Candidates(target).Any(cond.IsMet) || !cond.UnsatisfyingValues(target).Any())
                    errors.Add(prefix + "koşul her zaman aynı sonucu veriyor (ya hep doğru ya hep yanlış); gereksizse satırdan silin.");
            }
        }

        private static string Options(EffectParam p)
        {
            return string.Join(", ", p.Choices.Select((c, i) => i + " = " + c));
        }

        /// <summary>"Şekil = Işınsal ya da Yatay şerit" (kontrol eden parametrenin etiketi ve seçenek adlarıyla).</summary>
        public static string Condition(EffectDescriptor d, ShowIfCondition c)
        {
            return ConditionText(d, c).Text;
        }

        // Aynı cümle, "ve / ya da" bağlacı arayüz dilinde verilebilsin diye parçalı (etiket ve seçenek adları efekt dosyasından)
        private static MessageText ConditionText(EffectDescriptor d, ShowIfCondition c)
        {
            EffectParam target = d.Params.FirstOrDefault(x => x.Name == c.Param);
            if (target == null) return c.Text;
            string label = string.IsNullOrEmpty(target.Label) ? target.Name : target.Label;
            int paren = label.IndexOf(" (", StringComparison.Ordinal);
            if (paren > 0) label = label.Substring(0, paren);   // "Açı (°)" → "Açı"
            IEnumerable<string> names = c.Values.Select(v => target.Choices != null ? target.Choices[(int)v] : TextHelp.Num(v).Replace('.', ','));
            MessageText separator = c.NotEqual ? Msg.T("engine.common.and", " ve ") : Msg.T("engine.common.or", " ya da ");
            return Msg.Concat(label + (c.NotEqual ? " ≠ " : " = "), Msg.Join(separator, names.Select(n => (MessageText)n)));
        }

        /// <summary>Kilitli satırın altındaki not.</summary>
        public static string Note(EffectDescriptor d, ShowIfCondition c)
        {
            return "Yalnız " + Condition(d, c) + " iken çalışır";
        }

        /// <summary>check-effect uyarısı: taramada hiç ya da büyük bölümünde görüntüyü değiştirmeyen parametre (hata değildir).</summary>
        public static string SweepWarning(ParamSweepResult r)
        {
            if (r.Inactive)
                return "'" + r.Name + "' parametresi denenen hiçbir değerde görüntüyü değiştirmedi. Shader'da kullanılıyor mu? " +
                       "Yalnız bir biçim/modda çalışıyorsa satırına @showIf \"mod=1\" gibi bir koşul ekleyin.";
            return "'" + r.Name + "' aralığının yaklaşık %" + Math.Round(r.DeadShare * 100).ToString("0", CultureInfo.InvariantCulture) +
                   "'i etkisiz (baştan %" + Math.Round(r.DeadHead * 100).ToString("0", CultureInfo.InvariantCulture) +
                   ", sondan %" + Math.Round(r.DeadTail * 100).ToString("0", CultureInfo.InvariantCulture) +
                   "): @min/@max aralığını etkili bölgeye daraltın ya da açıklamada belirtin.";
        }

        /// <summary>Komut sonucundaki uyarı: parametre yazıldı ama şu anki ayarla görüntüyü değiştirmiyor.</summary>
        public static MessageText Warning(EffectDescriptor d, EffectParam p, string code)
        {
            return Msg.T("engine.effect.parameterInactive", "{0}: '{1}' efektinde '{2}' şu an etkisiz: yalnız {3} iken çalışır (koşul: {4}). Değer kaydedildi.",
                InactiveWarningCode, code, p.Name, ConditionText(d, p.ShowIf), p.ShowIf.Text);
        }
    }
}
