using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using MyProject.Engine.Audio.Sfx;

namespace MyProject.Engine.Audio.Music
{
    /// <summary>Bir müzik tarzı: ad, açıklama ve izin verilen tempo aralığı.</summary>
    public sealed class MusicStyle
    {
        public string Code { get; internal set; }
        public string Name { get; internal set; }
        /// <summary>Kulağa ne gibi gelir + hangi sesler kullanılır (öğrenci için).</summary>
        public string Description { get; internal set; }
        public int MinBpm { get; internal set; }
        public int MaxBpm { get; internal set; }
        public int DefaultBpm { get; internal set; }
    }

    /// <summary>
    /// T5-1: KODLA müzik üreticinin kataloğu (tarzlar, ayarlar, doğrulama, önbellek kimliği). Üretim <see cref="MusicSynth"/>'te.
    /// Örnek ses dosyası kullanılmaz: bütün sesler formülle üretilir, gerçek bir şarkı/melodi taklit edilmez (telifsiz).
    /// Aynı tarz + ayar + tohum = bayt bayt aynı ses.
    /// </summary>
    public static class MusicCatalog
    {
        /// <summary>Üretim algoritması sürümü: beste ya da ses formülleri değişirse artırılır (önbellek dosya adına girer).</summary>
        public const int Version = 2;   // 2: phonk girişi duyulur seviyede, 2. drop çeşitlemesi
        public const int MinDurationMs = 8000;
        public const int MaxDurationMs = 180000;
        public const int DefaultDurationMs = 30000;
        public const double DefaultEnergy = 0.7;
        /// <summary>En kısa parça: giriş 1 + yükseliş 1 + drop 2 + ara 1 + drop 2 + çıkış 1 = 8 ölçü.</summary>
        public const int MinBars = 8;

        public static readonly IReadOnlyList<MusicStyle> Styles = new List<MusicStyle>
        {
            new MusicStyle
            {
                Code = "phonk", Name = "Phonk", MinBpm = 110, MaxBpm = 170, DefaultBpm = 140,
                Description = "Cowbell (çan) melodisi, distorsiyonlu 808 bas, sert kick, 2. ve 4. vuruşta clap, sekizlik hat. Cowbell iki kare dalgadır (frekans oranı 1,48); "
                    + "808 doyurulmuş (tanh) sinüstür; kick perdesi 180 Hz'ten 50 Hz'e hızla iner."
            },
            new MusicStyle
            {
                Code = "trap", Name = "Trap", MinBpm = 110, MaxBpm = 180, DefaultBpm = 140,
                Description = "Kayan 808 bas (nota notaya süzülür), hızlanan hat ruloları, ölçünün 3. vuruşunda clap, seyrek ve yankılı melodi (FM sentezi), alçak sesli yaylı zemin."
            }
        };

        private static readonly string[] KeyNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        public static IEnumerable<string> Codes { get { return Styles.Select(s => s.Code); } }

        public static MusicStyle Find(string style)
        {
            return Styles.FirstOrDefault(s => s.Code == style);
        }

        public static bool IsStyle(string style) { return Find(style) != null; }

        // ---------------------------------------------------------------- Ton

        public static string KeyName(int key) { return KeyNames[((key % 12) + 12) % 12] + "m"; }

        /// <summary>"A", "Am", "F#", "Bbm", "c#min" → 0..11 (C = 0). Yalnız minör vardır; anlaşılmazsa null.</summary>
        public static int? ParseKey(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string t = text.Trim().Replace('♯', '#').Replace('♭', 'b');
            foreach (string suffix in new[] { "minor", "min", "m" })
                if (t.Length > suffix.Length && t.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    t = t.Substring(0, t.Length - suffix.Length).Trim();
                    break;
                }
            if (t.Length == 0 || t.Length > 2) return null;
            int index = "C.D.EF.G.A.B".IndexOf(char.ToUpperInvariant(t[0]));
            if (index < 0 || t[0] == '.') return null;
            if (t.Length == 2)
            {
                if (t[1] == '#') index += 1;
                else if (t[1] == 'b') index -= 1;
                else return null;
            }
            return (index + 12) % 12;
        }

        /// <summary>Ton verilmezse tohumdan seçilir: 808 için rahat tonlar (E, F, F#, G, G#, A, C#, D).</summary>
        public static int KeyForSeed(int seed)
        {
            int[] pool = { 4, 5, 6, 7, 8, 9, 1, 2 };
            var rng = new SfxRng(unchecked((uint)seed), 9001);
            return pool[rng.Int(pool.Length)];
        }

        // ---------------------------------------------------------------- Ayarlar

        private static readonly string[] ParamNames = { "bpm", "key", "durationMs", "energy" };

        private static string Fmt(double d) { return d.ToString("R", CultureInfo.InvariantCulture); }

        /// <summary>Tarz ve ayarlar geçerliyse null; değilse anlaşılır hata (ne yanlış + geçerli değerler).</summary>
        public static EngineError Validate(string style, IDictionary<string, double> prms, string path)
        {
            MusicStyle s = Find(style);
            if (s == null)
                return new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.music.unknownMusicStyleValidStyles", "Bilinmeyen müzik tarzı: '{0}'. Geçerli tarzlar: {1}.", style, string.Join(", ", Codes)),
                    Suggest.Hint(style, Codes, Msg.T("engine.label.validStyles", "geçerli tarzlar")), path == null ? null : path + ".style");
            double bpm = s.DefaultBpm, duration = DefaultDurationMs;
            if (prms != null)
                foreach (KeyValuePair<string, double> kv in prms)
                {
                    string pp = (path == null ? "" : path + ".") + kv.Key;
                    double lo, hi;
                    bool isInt = true;
                    switch (kv.Key)
                    {
                        case "bpm": lo = s.MinBpm; hi = s.MaxBpm; bpm = kv.Value; break;
                        case "key": lo = 0; hi = 11; break;
                        case "durationMs": lo = MinDurationMs; hi = MaxDurationMs; duration = kv.Value; break;
                        case "energy": lo = 0; hi = 1; isInt = false; break;
                        default:
                            return new EngineError(ErrorCodes.UnknownParam, Msg.T("engine.music.theMusicHasNoSetting", "Müzikte '{0}' ayarı yok.", kv.Key), Suggest.Hint(kv.Key, ParamNames, Msg.T("engine.label.validSettings", "geçerli ayarlar")), pp);
                    }
                    if (double.IsNaN(kv.Value) || kv.Value < lo || kv.Value > hi)
                        return new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.effect.mustBeInGot", "'{0}' {1}..{2} aralığında olmalı, verilen {3}.", kv.Key, Fmt(lo), Fmt(hi), Fmt(kv.Value)),
                            Msg.T("engine.timeline.validRange", "geçerli aralık {0}..{1}", Fmt(lo), Fmt(hi)), pp);
                    if (isInt && kv.Value != Math.Floor(kv.Value))
                        return new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.effect.mustBeAWholeNumberGot", "'{0}' tamsayı olmalı, verilen {1}.", kv.Key, Fmt(kv.Value)), Msg.T("engine.music.eG", "ör. {0}", Fmt(Math.Round(kv.Value))), pp);
                }
            long min = MinDurationFor((int)bpm);
            if (duration < min)
                return new EngineError(ErrorCodes.OutOfRange,
                    Msg.T("engine.music.theTrackIsTooShortAn", "Parça çok kısa: {0} BPM'de giriş–drop–çıkış yapısı için en az {1} ölçü ({2} ms) gerekir, verilen {3} ms.", Fmt(bpm), MinBars, min, Fmt(duration)),
                    Msg.T("engine.music.setDurationmsToAtLeastOr", "durationMs'i en az {0} yapın ya da bpm'i yükseltin", min), path == null ? "durationMs" : path + ".durationMs");
            return null;
        }

        /// <summary>Verilen tempoda en kısa geçerli süre (ms): 8 ölçü × 4 vuruş.</summary>
        public static long MinDurationFor(int bpm)
        {
            return Math.Max(MinDurationMs, (long)Math.Ceiling(MinBars * 4 * 60000.0 / bpm));
        }

        /// <summary>Verilen ayarlar + varsayılanlar (ton verilmezse tohumdan): belgede ve önbellek adında bu tam küme kullanılır.</summary>
        public static SortedDictionary<string, double> Resolve(string style, IDictionary<string, double> prms, int seed)
        {
            MusicStyle s = Find(style);
            if (s == null) throw new ArgumentException("Bilinmeyen müzik tarzı: '" + style + "'.");
            var full = new SortedDictionary<string, double>(StringComparer.Ordinal)
            {
                { "bpm", s.DefaultBpm }, { "key", KeyForSeed(seed) }, { "durationMs", DefaultDurationMs }, { "energy", DefaultEnergy }
            };
            if (prms != null)
                foreach (KeyValuePair<string, double> kv in prms) full[kv.Key] = kv.Value;
            return full;
        }

        /// <summary>Tarz + tam ayar + tohum + sürüm → dosya adına uygun sabit kimlik (FNV-1a 64 bit).</summary>
        public static string CacheKey(string style, IDictionary<string, double> prms, int seed)
        {
            var sb = new StringBuilder();
            sb.Append("m").Append(Version).Append('|').Append(style).Append('|').Append(seed.ToString(CultureInfo.InvariantCulture));
            foreach (KeyValuePair<string, double> kv in Resolve(style, prms, seed))
                sb.Append('|').Append(kv.Key).Append('=').Append(Fmt(kv.Value));
            ulong h = 14695981039346656037UL;
            foreach (char ch in sb.ToString())
            {
                h ^= ch;
                h *= 1099511628211UL;
            }
            return style + "_" + h.ToString("x16", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Katalog JSON

        public static JObject ToJObject()
        {
            var styles = new JArray();
            foreach (MusicStyle s in Styles)
                styles.Add(new JObject
                {
                    ["code"] = s.Code, ["name"] = s.Name, ["description"] = s.Description,
                    ["minBpm"] = s.MinBpm, ["maxBpm"] = s.MaxBpm, ["defaultBpm"] = s.DefaultBpm
                });
            var ps = new JArray
            {
                new JObject { ["name"] = "bpm", ["description"] = "Tempo (dakikadaki vuruş), tamsayı; aralık tarza göre (minBpm..maxBpm)." },
                new JObject { ["name"] = "key", ["description"] = "Ton (yalnız minör): \"Am\", \"F#\", \"Bb\"… Verilmezse tohumdan seçilir. Belgede 0..11 (C = 0) olarak saklanır." },
                new JObject { ["name"] = "durationMs", ["description"] = "Parça süresi, ms; en az 8 ölçü (tempoya göre).", ["min"] = MinDurationMs, ["max"] = MaxDurationMs, ["default"] = DefaultDurationMs },
                new JObject { ["name"] = "energy", ["description"] = "Enerji: 0 sakin (seyrek hat, yumuşak 808), 1 yoğun (sık rulo, sert distorsiyon).", ["min"] = 0, ["max"] = 1, ["default"] = DefaultEnergy }
            };
            return new JObject
            {
                ["styles"] = styles,
                ["params"] = ps,
                ["sections"] = new JArray("intro", "build", "drop", "break", "drop", "outro")
            };
        }

        public static string ToJson()
        {
            return ToJObject().ToString(Newtonsoft.Json.Formatting.Indented);
        }
    }
}
