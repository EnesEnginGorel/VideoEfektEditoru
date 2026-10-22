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

            string full = Prelude + sksl.TrimStart('﻿');
            string errorText;
            SKRuntimeEffect effect = SKRuntimeEffect.CreateShader(full, out errorText);
            if (effect == null)
            {
                result.RawError = errorText ?? "(Skia hata metni vermedi)";
                FillErrors(result);
                return result;
            }
            result.Effect = new CompiledEffect(effect);
            return result;
        }

        private static void FillErrors(CompileResult result)
        {
            int pre = PreludeLineCount;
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
