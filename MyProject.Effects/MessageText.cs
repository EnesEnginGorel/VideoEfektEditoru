using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MyProject.Effects
{
    /// <summary>
    /// Kullanıcıya gösterilecek motor/efekt metni (G87): Türkçe hazır hâli (<see cref="Text"/>) + çeviri için anahtar ve değerler.
    /// Motor arayüz sözlüğünü bilmez; arayüz anahtarı etkin dilde bulursa çevirir, bulamazsa Text'i gösterir.
    /// Düz metinden örtük dönüşür (anahtarsız = çevrilmez).
    /// </summary>
    public sealed class MessageText
    {
        /// <summary>Sözlük anahtarı ("engine.…"); null = tek başına çevrilmez (parçalıysa parçaları çevrilir).</summary>
        public string Key { get; private set; }
        /// <summary>Yer tutucu değerleri ({0}, {1}…); içinde başka MessageText olabilir.</summary>
        public IReadOnlyList<object> Args { get; private set; }
        /// <summary>Art arda eklenen parçalar (yalnız Join/Concat); yoksa null.</summary>
        public IReadOnlyList<MessageText> Parts { get; private set; }
        /// <summary>Parçaların arasına konan ayraç (çevrilebilir: " ya da ").</summary>
        public MessageText Separator { get; private set; }
        /// <summary>Türkçe metin (arayüz Türkçeyken, vfxcli ve MCP'de gösterilen).</summary>
        public string Text { get; private set; }

        private MessageText() { }

        public override string ToString() { return Text; }

        public static implicit operator MessageText(string text)
        {
            return text == null ? null : new MessageText { Text = text };
        }

        internal static MessageText Keyed(string key, string turkish, object[] args)
        {
            // Değersiz metin biçimlenmez (içindeki { } olduğu gibi kalır). CurrentCulture: "a" + sayı ile aynı sonuç.
            string text = args == null || args.Length == 0 ? turkish : string.Format(CultureInfo.CurrentCulture, turkish, args);
            return new MessageText { Key = key, Args = args ?? new object[0], Text = text };
        }

        internal static MessageText Composite(MessageText separator, IEnumerable<MessageText> parts)
        {
            List<MessageText> list = parts.Where(p => p != null).ToList();
            return new MessageText { Parts = list, Separator = separator, Text = string.Join(separator.Text, list.Select(p => p.Text)) };
        }
    }

    /// <summary>
    /// Metin kurucuları. Türkçe kalıp YALNIZ burada (çağrı yerinde) yazılır; arayüzün tr.json'u onun kopyasıdır (EngineSandbox ikisini karşılaştırır).
    /// Anahtar çağrı yerinde düz yazılır: test, kaynak dosyalarını tarar.
    /// </summary>
    public static class Msg
    {
        public static MessageText T(string key, string turkish, params object[] args)
        {
            return MessageText.Keyed(key, turkish, args);
        }

        /// <summary>
        /// Arayüzün kendi ad sözlüğünden çevirdiği ad ("sfx:whoosh", "effect:solid"): kalıp değil, başvuru. Türkçesi motordaki addır.
        /// </summary>
        public static MessageText Name(string kind, string code, string turkish)
        {
            return MessageText.Keyed("@" + kind + ":" + code, turkish, null);
        }

        /// <summary>Parçaları uç uca ekler (her parça ayrı çevrilir).</summary>
        public static MessageText Concat(params MessageText[] parts)
        {
            return MessageText.Composite("", parts);
        }

        /// <summary>Parçaları ayraçla birleştirir.</summary>
        public static MessageText Join(MessageText separator, IEnumerable<MessageText> parts)
        {
            return MessageText.Composite(separator, parts);
        }

        /// <summary>Özet satırındaki ondalıklı sayı: Türkçede hep virgüllü ("2,4"), arayüz başka dildeyse o dilin ayracıyla.</summary>
        public static DecimalArg Dec(double value, string format)
        {
            return new DecimalArg(value, format);
        }
    }

    /// <summary><see cref="Msg.Dec"/> değeri. ToString() (sağlayıcısız) ve Türkçe kalıp virgüllü yazar.</summary>
    public sealed class DecimalArg : IFormattable
    {
        private readonly double _value;
        private readonly string _format;

        internal DecimalArg(double value, string format)
        {
            _value = value;
            _format = format;
        }

        public override string ToString()
        {
            return _value.ToString(_format, CultureInfo.InvariantCulture).Replace('.', ',');
        }

        /// <summary>Verilen kültürün ayracıyla (arayüz bunu kullanır).</summary>
        public string Localized(CultureInfo culture)
        {
            return _value.ToString(_format, culture);
        }

        // string.Format bunu çağırır: Türkçe metin her makinede aynı olsun diye sağlayıcıya bakılmaz
        string IFormattable.ToString(string format, IFormatProvider formatProvider)
        {
            return ToString();
        }
    }
}
