using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MyProject.Effects;
using MyProject.Engine;

namespace MyProject.UI
{
    /// <summary>
    /// Motorun hata, uyarı ve özet metinlerini arayüz diline çevirir (G87). Motor sözlüğü bilmez: her metin Türkçe hâlini ve
    /// (varsa) anahtarını + değerlerini taşır; anahtar etkin dilde varsa oradan yazılır, yoksa Türkçesi gösterilir.
    /// Türkçe arayüzde motorun metni AYNEN döner.
    /// </summary>
    internal static class EngineText
    {
        /// <summary>Metnin etkin dildeki hâli (null → boş).</summary>
        public static string Of(MessageText text)
        {
            if (text == null) return string.Empty;
            return UiText.Language == UiLanguage.Turkish ? text.Text : Translate(text);
        }

        public static string Message(EngineError error)
        {
            return Of(error.MessageText);
        }

        /// <summary>İpucu; yoksa boş metin.</summary>
        public static string Hint(EngineError error)
        {
            return Of(error.HintText);
        }

        /// <summary>"mesaj (ipucu)" — hata satırlarının ortak biçimi.</summary>
        public static string Line(EngineError error)
        {
            string hint = Hint(error);
            return Message(error) + (hint.Length == 0 ? "" : " (" + hint + ")");
        }

        /// <summary>Komut sonucunun uyarıları, etkin dilde.</summary>
        public static List<string> Warnings(CommandResult result)
        {
            return result.WarningItems.Count == result.Warnings.Count
                ? result.WarningItems.Select(Of).ToList()
                : result.Warnings.ToList();
        }

        /// <summary>Proje yükleme uyarıları, etkin dilde.</summary>
        public static List<string> Warnings(ProjectLoadResult result)
        {
            return result.WarningItems.Count == result.Warnings.Count
                ? result.WarningItems.Select(Of).ToList()
                : result.Warnings.ToList();
        }

        /// <summary>Kullanıcıyı ilgilendiren uyarılar: "yeni iz açıldı" olağan bir bilgidir, atlanır.</summary>
        public static List<string> Notes(CommandResult result)
        {
            return result.WarningItems.Where(w => !IsNewTrack(w)).Select(Of).ToList();
        }

        // Uyarının NE olduğu metninden değil anahtarından anlaşılır: metin dile göre değişir
        public static bool IsNewTrack(MessageText warning)
        {
            return warning.Key != null && warning.Key.IndexOf(".newTrackCreated", StringComparison.Ordinal) >= 0;
        }

        /// <summary>Kesme kaydırma komutunun "bu kesme yerinde kaldı" uyarısı (atlananlar bununla sayılır).</summary>
        public static bool IsSkippedCut(MessageText warning)
        {
            return warning.Key != null && warning.Key.StartsWith("engine.intent.stayedInPlace", StringComparison.Ordinal);
        }

        /// <summary>Uyarı "komut hiçbir şeyi değiştirmedi" mi diyor.</summary>
        public static bool IsNothingDone(MessageText warning)
        {
            switch (warning.Key)
            {
                case "engine.intent.noBeatsSelectedFiltersTooStrict":
                case "engine.intent.noBeatsSelectedNoBeatsIn":
                case "engine.intent.thereIsNoSilenceToCut":
                case "engine.intent.noItemsWerePlacedTheProject":
                case "engine.intent.noItemsWerePlacedNoPlaceToCut":
                    return true;
                default:
                    return false;
            }
        }

        private static string Translate(MessageText text)
        {
            if (text.Parts != null) return string.Join(Translate(text.Separator), text.Parts.Select(Translate));
            if (text.Key != null && text.Key.Length > 0 && text.Key[0] == '@') return NameOf(text);
            string template;
            if (text.Key == null || !UiText.TryGet(text.Key, out template)) return text.Text;
            if (text.Args.Count == 0) return template;   // Msg.T ile aynı kural: değersiz kalıp biçimlenmez
            try { return string.Format(UiText.Culture, template, text.Args.Select(Value).ToArray()); }
            catch (FormatException) { return text.Text; }
        }

        // "@sfx:whoosh", "@effect:solid": ad arayüzün kendi sözlüklerinden (SfxText, effects.en.json)
        private static string NameOf(MessageText text)
        {
            int colon = text.Key.IndexOf(':');
            string kind = text.Key.Substring(1, colon - 1), code = text.Key.Substring(colon + 1);
            return kind == "sfx" ? Editor.Sfx.SfxText.Name(code) : EffectText.NameByCode(code, text.Text);
        }

        private static object Value(object arg)
        {
            var nested = arg as MessageText;
            if (nested != null) return Translate(nested);
            var number = arg as DecimalArg;
            if (number != null) return number.Localized(UiText.Culture);
            return arg;
        }
    }
}
