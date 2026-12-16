using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace MyProject.Effects
{
    public sealed class CompileError
    {
        /// <summary>Kullanıcının dosyasındaki 1 tabanlı satır. 0 = satıra bağlanamadı (ya da yardımcı kütüphanede).</summary>
        public int Line { get; set; }
        public string Message { get; set; }
        public override string ToString() { return Line > 0 ? "Satır " + Line + ": " + Message : Message; }
    }

    public sealed class CompileResult
    {
        public bool Success { get { return Effect != null; } }
        public CompiledEffect Effect { get; internal set; }
        public List<CompileError> Errors { get; } = new List<CompileError>();
        /// <summary>Skia'nın ham hata metni (satır numaraları prelude dahil, düzeltilmemiş).</summary>
        public string RawError { get; internal set; }
    }

    /// <summary>SkSL kodunu (başına hazır yardımcılar eklenerek) derler ve hata satırlarını kullanıcının dosyasına çevirir.</summary>
    public static class EffectCompiler
    {
        private static readonly object Gate = new object();
        private static string _prelude;
        private static int _preludeLines;

        // Skia hatası: "error: 34: unknown identifier 'x'"
        private static readonly Regex ErrorLine = new Regex(@"^error:\s*(\d+):\s*(.*)$", RegexOptions.Multiline | RegexOptions.Compiled);

        /// <summary>Her efektin başına eklenen yardımcı kod (gömülü _prelude.sksl); her zaman "\n" ile biter.</summary>
        public static string Prelude
        {
            get { EnsureLoaded(); return _prelude; }
        }

        /// <summary>Prelude'un satır sayısı — DOSYADAN hesaplanır (hata satırlarını düzeltmek için).</summary>
        public static int PreludeLineCount
        {
            get { EnsureLoaded(); return _preludeLines; }
        }

        private static void EnsureLoaded()
        {
            if (_prelude != null) return;
            lock (Gate)
            {
                if (_prelude != null) return;
                string text = BuiltInEffects.ReadResourceText("_prelude.sksl");
                text = text.Replace("\r\n", "\n");
                // Son satır '\n' ile bitmezse kullanıcı dosyasının ilk satırıyla birleşir ve /*{ yorum içinde kalır
                if (!text.EndsWith("\n")) text += "\n";
                _preludeLines = text.Count(c => c == '\n');
                _prelude = text;
            }
        }

        public static CompileResult Compile(string sksl)
        {
            var result = new CompileResult();
            if (sksl == null) { result.Errors.Add(new CompileError { Message = "Efekt metni boş (null)." }); return result; }

            string text = sksl.TrimStart('﻿');

            // G58: "// @pass" bölümleri varsa çok geçişli derleme; yoksa AŞAĞIDAKİ eski tek geçişli yol (bayt bayt aynı)
            var passErrors = new List<CompileError>();
            List<EffectPassSpec> specs = EffectPassSpec.ParseAll(text, passErrors);
            if (passErrors.Count > 0) { result.Errors.AddRange(passErrors); return result; }
            if (specs.Count > 0) return CompileMulti(text, specs, result);

            string full = Prelude + sksl.TrimStart('﻿');
            string errorText;
            SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(full, out errorText);
            if (effect == null)
            {
                result.RawError = errorText ?? "(Skia hata metni vermedi)";
                FillErrors(result, text);
                return result;
            }
            result.Effect = new CompiledEffect(effect);
            return result;
        }

        /// <summary>
        /// Çok geçişli derleme: her bölüm AYRI bir shader olarak derlenir (başına prelude). Bölüm metni dosyanın aynısıdır, yalnız öteki
        /// bölümlerin satırları boştur (EffectPassSpec.MaskedSource) → hata satırı doğrudan dosya satırıdır; mesaja geçiş adı eklenir.
        /// </summary>
        private static CompileResult CompileMulti(string text, List<EffectPassSpec> specs, CompileResult result)
        {
            var effects = new List<SKRuntimeEffect>();
            var raws = new List<string>();
            for (int k = 0; k < specs.Count; k++)
            {
                string err;
                SKRuntimeEffect fx = SKRuntimeEffect.CreateShader(Prelude + EffectPassSpec.MaskedSource(text, specs, k), out err);
                if (fx == null)
                {
                    var one = new CompileResult { RawError = err ?? "(Skia hata metni vermedi)" };
                    FillErrors(one, EffectPassSpec.MaskedSource(text, specs, k));
                    foreach (CompileError e in one.Errors)
                    {
                        string msg = "[geçiş '" + specs[k].Name + "'] " + e.Message;
                        // ortak bölümdeki hata her geçişte tekrarlanır: aynı satır+metni bir kez göster
                        if (!result.Errors.Any(x => x.Line == e.Line && x.Message.EndsWith(e.Message))) result.Errors.Add(new CompileError { Line = e.Line, Message = msg });
                    }
                    raws.Add(one.RawError);
                }
                effects.Add(fx);
            }
            if (result.Errors.Count > 0)
            {
                foreach (SKRuntimeEffect fx in effects) if (fx != null) fx.Dispose();   // builder henüz yok: efekt doğrudan bırakılabilir
                result.RawError = string.Join("\n", raws);
                return result;
            }
            result.Effect = new CompiledEffect(specs, effects);
            return result;
        }

        private static readonly Regex LoopBound = new Regex(@"\bfor\s*\(\s*int\s+\w+\s*=\s*-?\d+\s*;\s*\w+\s*(<|<=)\s*(\d+)\s*;", RegexOptions.Compiled);

        /// <summary>Kullanıcı kodunda en çok adımlı (sabit sınırlı) for döngüsünün satırı; bulunamazsa 0.</summary>
        private static int LargestLoopLine(string userSource)
        {
            if (string.IsNullOrEmpty(userSource)) return 0;
            int bestLine = 0, best = -1, line = 1, last = 0;
            foreach (Match m in LoopBound.Matches(userSource))
            {
                for (int i = last; i < m.Index; i++) if (userSource[i] == '\n') line++;
                last = m.Index;
                int bound = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) + (m.Groups[1].Value == "<=" ? 1 : 0);
                if (bound > best) { best = bound; bestLine = line; }
            }
            return bestLine;
        }

        private static void FillErrors(CompileResult result, string userSource)
        {
            int pre = PreludeLineCount;
            // G78: "program is too large" → anlaşılır Türkçe (Skia döngüleri açar: adım sayısı × içerideki işlem = program boyutu)
            if (result.RawError.IndexOf("too large", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                int loopLine = LargestLoopLine(userSource);
                result.Errors.Add(new CompileError
                {
                    Line = loopLine,
                    Message = "Shader çok büyük: Skia döngüleri açıyor (adım sayısı × iç fonksiyonlar). Döngü sınırını (ör. MAX_ITER) düşürün, "
                        + "iç döngüleri ve gürültü katmanlarını azaltın; 3B ışın yürüyüşü (raymarching) sahneleri genelde efekt olarak çalışmaz — "
                        + "ayrı render edip video olarak ekleyin. (Skia: program is too large)"
                });
                return;
            }
            foreach (Match m in ErrorLine.Matches(result.RawError))
            {
                int n = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                string msg = m.Groups[2].Value.Trim();
                int line = n - pre;
                if (line <= 0)
                    result.Errors.Add(new CompileError { Line = 0, Message = "(yardımcı kütüphanede, satır " + n + ") " + msg });
                else
                    result.Errors.Add(new CompileError { Line = line, Message = msg });
            }
            if (result.Errors.Count == 0)
                result.Errors.Add(new CompileError { Line = 0, Message = result.RawError.Trim() });
        }
    }
}
