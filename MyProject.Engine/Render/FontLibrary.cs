using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SkiaSharp;

namespace MyProject.Engine.Render
{
    /// <summary>
    /// Yazı tipleri PROJEYLE GELİR (MyProject.Engine.dll'in içine gömülü, SIL OFL 1.1 lisanslı): sistem yazı tipi KULLANILMAZ.
    /// Neden: yazı tipi makineden makineye değişir; sistem yazı tipiyle "aynı belge = bayt bayt aynı kare" sözü tutmaz
    /// (başka bilgisayarda Arial farklı sürüm, Inter hiç yok). Gömülü dosya her yerde aynı glifleri verir.
    /// Tek istisna (G82): gömülü tiplerde HİÇ olmayan harfler (Çince, emoji…) <see cref="GlyphFallback"/> ile sistemden alınır ve kullanıcı uyarılır.
    /// Tipler bir kez yüklenir ve süreç boyunca saklanır (SKTypeface'i dispose ETME: paylaşılıyor).
    /// </summary>
    public static class FontLibrary
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, SKTypeface> Cache = new Dictionary<string, SKTypeface>(StringComparer.Ordinal);

        /// <summary>Gömülü dosya adları (uzantısız): "Inter-Regular", "Inter-Bold", …</summary>
        public static readonly string[] FileNames =
        {
            "Inter-Regular", "Inter-Bold", "NotoSans-Regular", "NotoSans-Bold", "Anton-Regular", "BebasNeue-Regular"
        };

        /// <summary>Bu yazı tipinin kalın dosyası var mı? (Anton ve Bebas Neue tek kalınlıkta; kalın isteyince normal olan kullanılır — yapay kalınlaştırma YOK.)</summary>
        public static bool HasBold(string font)
        {
            return font == "Inter" || font == "NotoSans";
        }

        public static string FileFor(string font, bool bold)
        {
            switch (font)
            {
                case "Inter": return bold ? "Inter-Bold" : "Inter-Regular";
                case "NotoSans": return bold ? "NotoSans-Bold" : "NotoSans-Regular";
                case "Anton": return "Anton-Regular";
                case "BebasNeue": return "BebasNeue-Regular";
                default:
                    throw new ArgumentException("Bilinmeyen yazı tipi '" + font + "'. Geçerli adlar: " + string.Join(", ", TextStyleSpec.Fonts) + ".", "font");
            }
        }

        public static SKTypeface Get(string font, bool bold)
        {
            return Load(FileFor(font, bold));
        }

        /// <summary>Gömülü dosyayı adıyla yükler (testler her dosyanın Türkçe glif kapsamını buradan denetler).</summary>
        public static SKTypeface Load(string fileName)
        {
            lock (Gate)
            {
                SKTypeface tf;
                if (Cache.TryGetValue(fileName, out tf)) return tf;
                string res = "MyProject.Engine.Fonts." + fileName + ".ttf";
                using (Stream s = typeof(FontLibrary).Assembly.GetManifestResourceStream(res))
                {
                    if (s == null) throw new FileNotFoundException("Gömülü yazı tipi bulunamadı: " + res + ".");
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    using (SKData data = SKData.CreateCopy(ms.ToArray()))
                        tf = SKTypeface.FromData(data);
                }
                if (tf == null) throw new InvalidOperationException("Yazı tipi yüklenemedi: " + res + ".");
                Cache[fileName] = tf;
                return tf;
            }
        }
    }
}
