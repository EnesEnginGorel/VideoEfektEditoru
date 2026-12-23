using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// C61: Batch içinde takma ad. Bir komuta "as":"c1" yazılırsa, o komutun ürettiği İLK kimlik (createdIds[0]) "c1" adıyla anılır;
    /// sonraki komutların args'ında TAM DEĞER olarak "$c1" yazılan her yer o kimlikle değiştirilir.
    /// Böylece yapay zekâ "klip ekle → ona efekt koy → yazı koy" işini kimlikleri beklemeden TEK Batch'te kurar.
    ///
    /// Kurallar: yalnız tam eşleşen metin değerleri değişir ("$c1x" ya da "merhaba $c1" dokunulmaz); "$$x" = düz "$x" metni (kaçış).
    /// Batch'te hiç "as" yoksa hiçbir değer işlenmez (eski Batch'ler bayt bayt aynı; içinde "$5" gibi metin geçenler bozulmaz).
    /// </summary>
    internal sealed class BatchAliases
    {
        private static readonly Regex NamePattern = new Regex("^[A-Za-z][A-Za-z0-9_]{0,31}$", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();

        /// <summary>Batch'te en az bir komut "as" taşıyor mu? (yoksa hiçbir değiştirme yapılmaz)</summary>
        public static bool AnyAlias(JArray commands)
        {
            foreach (JToken t in commands)
            {
                var o = t as JObject;
                if (o != null && o["as"] != null) return true;
            }
            return false;
        }

        /// <summary>Komut nesnesindeki "as" adını okur (yoksa null) ve adı doğrular; hatayı errors'a yazar.</summary>
        public static bool TryReadName(JObject command, string prefix, List<EngineError> errors, out string name)
        {
            name = null;
            JToken t = command["as"];
            if (t == null) return true;
            if (t.Type != JTokenType.String)
            {
                errors.Add(new EngineError(ErrorCodes.BadType, Msg.T("engine.command.asMustBeTextEG", "'as' metin olmalı (ör. \"as\":\"c1\")."), null, prefix + "as"));
                return false;
            }
            string s = (string)t;
            if (!NamePattern.IsMatch(s))
            {
                errors.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.command.invalidAlias", "Geçersiz takma ad: '{0}'.", s),
                    Msg.T("engine.command.aNameStartsWithALetter", "ad bir harfle başlar, harf/rakam/alt çizgi içerir, en çok 32 karakter olur (ör. c1, klip_1)"), prefix + "as"));
                return false;
            }
            name = s;
            return true;
        }

        public bool IsDefined(string name) { return _values.ContainsKey(name); }

        public void Define(string name, string id)
        {
            _values[name] = id;
            _order.Add(name);
        }

        /// <summary>args'ın DERİN KOPYASINDA "$ad" değerlerini kimlikle değiştirir (çağıranın nesnesine dokunmaz). Hata varsa null.</summary>
        public JObject Substitute(JObject args, string argsPath, List<EngineError> errors)
        {
            JObject copy = (JObject)args.DeepClone();
            int before = errors.Count;
            Walk(copy, argsPath, errors);
            return errors.Count == before ? copy : null;
        }

        private void Walk(JToken token, string path, List<EngineError> errors)
        {
            var obj = token as JObject;
            if (obj != null)
            {
                foreach (JProperty p in obj.Properties().ToList())
                    ReplaceOrWalk(p.Value, path + "." + p.Name, v => p.Value = v, errors);
                return;
            }
            var arr = token as JArray;
            if (arr != null)
                for (int i = 0; i < arr.Count; i++)
                {
                    int index = i;
                    ReplaceOrWalk(arr[i], path + "[" + i + "]", v => arr[index] = v, errors);
                }
        }

        private void ReplaceOrWalk(JToken value, string path, Action<JToken> set, List<EngineError> errors)
        {
            if (value.Type != JTokenType.String) { Walk(value, path, errors); return; }
            string s = (string)value;
            if (s.Length < 2 || s[0] != '$') return;
            if (s[1] == '$') { set(new JValue(s.Substring(1))); return; }   // "$$x" → "$x" (düz metin)
            string name = s.Substring(1);
            string id;
            if (_values.TryGetValue(name, out id)) { set(new JValue(id)); return; }
            // "$" ile başlayıp ad kuralına uymayan metin ("$5", "$ fiyat") takma ad değildir: dokunulmaz
            if (!NamePattern.IsMatch(name)) return;
            errors.Add(new EngineError(ErrorCodes.InvalidValue,
                _order.Count == 0 ? Msg.T("engine.command.aliasNotDefinedNoneYet", "'{0}' tanımlı değil; bu noktaya kadar hiçbir komut 'as' ile ad almadı.", s) : Msg.T("engine.command.aliasNotDefinedKnownNames", "'{0}' tanımlı değil; tanımlı adlar: {1}.", s, string.Join(", ", _order)),
                Msg.T("engine.command.firstGiveTheNameWithAs", "adı önce bir ekleme komutunda \"as\":\"{0}\" ile verin (komut sırası önemli); düz '${1}' metni istiyorsanız '$${2}' yazın", name, name, name), path));
        }
    }
}
