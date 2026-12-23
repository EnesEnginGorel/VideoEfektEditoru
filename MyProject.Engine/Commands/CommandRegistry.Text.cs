using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G44 yazı komutları (kayıt). Uygulama: TextCommands.cs. CommandRegistry'nin statik kurucusu AddTextCommands()'ı çağırır.
    public static partial class CommandRegistry
    {
        private static void AddTextCommands()
        {
            Add("setTextStyle",
                "Yazının stilini BİRLEŞTİRİR: verilen alanlar yazılır, verilmeyenler değişmez; bir alanın değeri null ise o alan varsayılana döner. " +
                "İç içe nesneler (stroke, shadow, box, in, out, highlight) alt alan alt alan birleşir. " +
                "Alanlar: font (Inter|NotoSans|Anton|BebasNeue), weight (regular|bold), sizePx (4..1000, 1080p referanslı), color (#RRGGBB), " +
                "stroke {color, widthPx 0..100}, shadow {color, opacity 0..1, blurPx 0..200, dxPx, dyPx}, box {color, opacity, paddingPx 0..200, radiusPx 0..200, perLine}, " +
                "align (left|center|right), maxWidth (0.05..1, tuval genişliğine oran; aşınca satır kayar), lineHeight (0.5..3), letterSpacingPx (-20..200), case (none|upper|lower; Türkçe kurala göre), " +
                "in/out {kind fade|pop|slideUp|slideDown|typewriter (+ giriş için wordPop), ms 0..10000, curve (listCurves)}, " +
                "highlight {color, scale 0.5..3, box} (etkin kelime), upcomingOpacity (0..1, gelecek kelimeler). " +
                "Çizgi roman alanları: halo {color, widthPx 0..100} (konturun dışında ikinci halka), tiltDeg (-45..45, stilin eğimi), in.kind \"popShake\" (pop + iki kare titreme; yalnız giriş). " +
                "Tek geri al adımı; kaydırıcı sürüklemesi birleşir.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Yazı kimliği, ör. \"tx_1\"."),
                    ["style"] = S.FreeObj("Birleştirilecek stil alanları; null değer alanı varsayılana döndürür. Örn. {\"color\":\"#FFD400\",\"stroke\":{\"widthPx\":6}}.")
                }, new[] { "id", "style" }, null),
                TextCommands.SetTextStyle,
                a => a["id"] != null ? "setTextStyle|" + (string)a["id"] : null);

            Add("applyTextStyle",
                "Hazır yazı stillerinden birini uygular (Altyazı, Başlık, Kelime vurgusu, Kutulu, Neon, Alt bant). Yazının stilini TÜMÜYLE değiştirir; ayrıntı için sonra setTextStyle. " +
                "Stil adları listTextStyles sorgusunda. Adı yanlışsa geçerli adlar ve en yakın ad önerilir. 'Kelime vurgusu' için önce splitWords gerekir. Tek geri al adımı.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Yazı kimliği, ör. \"tx_1\"."),
                    ["style"] = S.Str("Hazır stil adı, ör. \"Altyazı\". Büyük/küçük harf önemsiz.")
                }, new[] { "id", "style" }, null),
                TextCommands.ApplyTextStyle, null);

            Add("splitWords",
                "Yazının metnini kelimelere böler ve öğenin süresini kelimelere kesintisiz dağıtır (toplam süre korunur): mode 'even' = eşit, 'chars' = harf sayısıyla orantılı. " +
                "Kelime kelime altyazı (karaoke) için ilk adım; zamanları sonra setWord ile inceltin. Yazının satır sonları kaybolur. Mevcut kelime listesinin yerine geçer. Tek geri al adımı.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Yazı kimliği, ör. \"tx_1\"."),
                    ["mode"] = S.Enum("Dağıtım: even (eşit, varsayılan) | chars (harf sayısıyla orantılı).", "even", "chars")
                }, new[] { "id" }, null),
                TextCommands.SplitWordsCommand, null);

            Add("setWord",
                "Bir kelimenin zamanını ya da yazısını değiştirir; yazı değişince öğenin metnindeki o kelime de düzelir, kelime zamanları kalır. Zamanlar YAZI ÖĞESİNİN BAŞINA göredir. Kelimeler artan sırada, örtüşmeden ve öğe süresi içinde kalmalı. Önce splitWords gerekir.",
                S.Obj(new JObject
                {
                    ["id"] = S.Str("Yazı kimliği."),
                    ["index"] = S.Int("Kelimenin sırası, 0 tabanlı.", 0),
                    ["startMs"] = S.Int("Yeni başlangıç, ms (öğenin başına göre).", 0),
                    ["durationMs"] = S.Int("Yeni süre, ms.", 1),
                    ["text"] = S.Str("Yeni kelime yazısı (içindeki boşluk bölünmez boşluk olur: tek kelime kalır).")
                }, new[] { "id", "index" }, null),
                TextCommands.SetWord,
                a => a["id"] != null && a["index"] != null ? "setWord|" + (string)a["id"] + "|" + (string)a["index"] : null);

            Add("importSrt",
                "Bir .srt altyazı dosyasını içe aktarır: her altyazı bir yazı öğesi olur (hepsi tek geri al adımı). Dosya UTF-8 (BOM'lu/BOM'suz) beklenir; zaman '00:00:01,500' (virgül ya da nokta). " +
                "Bozuk satırda kaçıncı satır olduğu söylenir. Üst üste binen altyazının bitişi kısaltılır. 'track' verilmezse yeni yazı izi açılır. 'words':'even' her altyazıyı kelimelere böler. Kimlikler (tx_N) createdIds'te döner.",
                S.Obj(new JObject
                {
                    ["path"] = S.Str(".srt dosyasının yolu."),
                    ["track"] = S.Str("İsteğe bağlı yazı izi kimliği (yoksa yeni iz)."),
                    ["style"] = S.FreeObj("İsteğe bağlı: her altyazıya verilecek stil (setTextStyle alanları)."),
                    ["words"] = S.Enum("'even' = her altyazıyı kelimelere böl (karaoke için).", "even")
                }, new[] { "path" }, null),
                TextCommands.ImportSrt, null);
        }

        /// <summary>
        /// listTextStyles SORGUSU (belgeyi değiştirmez; komut listesinde değil): hazır yazı stilleri
        /// [{ "name", "description", "style" }] + yazı tipleri. LLM/MCP stil adlarını ve alan biçimini buradan öğrenir.
        /// </summary>
        public static JObject ListTextStyles()
        {
            return new JObject
            {
                ["styles"] = TextStyles.ToJson(),
                ["fonts"] = new JArray(TextStyleSpec.Fonts),
                ["styleFields"] = new JArray(TextStyleSpec.Keys)
            };
        }

        public static string ListTextStylesJson()
        {
            return ListTextStyles().ToString(Formatting.Indented);
        }
    }
}
