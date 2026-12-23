using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Audio.Sfx
{
    /// <summary>Ses efekti parametresi: ad, açıklama, aralık, varsayılan.</summary>
    public sealed class SfxParam
    {
        public string Name { get; internal set; }
        public string Description { get; internal set; }
        public double Min { get; internal set; }
        public double Max { get; internal set; }
        public double Default { get; internal set; }
        public bool IsInt { get; internal set; }
        /// <summary>"ms", "yarım ton" vb. (yalnız bilgi).</summary>
        public string Unit { get; internal set; }
    }

    /// <summary>Katalogdaki bir ses efekti türü. Placement: placeSfxOnCuts'ın sesi kesmeye göre nereye koyacağı.</summary>
    public sealed class SfxKind
    {
        public const string PlaceCentered = "centered";      // kesmenin / geçişin ortasına ortalanır (whoosh)
        public const string PlaceAtCut = "atCut";            // kesme anında başlar (darbe, bas düşüşü, deklanşör, glitch)
        public const string PlaceEndsAtCut = "endsAtCut";    // kesme anında BİTER (yükseliş: süresi kadar önce başlar)
        public const string PlaceStartsAtCut = "startsAtCut"; // kesmeden başlayıp söner (alçalış)

        public string Code { get; internal set; }
        public string Name { get; internal set; }
        /// <summary>Kulağa ne gibi gelir + hangi matematik yapar (öğrenci için).</summary>
        public string Description { get; internal set; }
        public int DefaultDurationMs { get; internal set; }
        public string Placement { get; internal set; }
        public IReadOnlyList<SfxParam> Params { get; internal set; }

        internal Func<SfxContext, double[], double[], int> Renderer;   // (bağlam, sol, sağ) → kullanılmaz (0)
    }

    /// <summary>
    /// G76: KODLA ses efekti üretici. Telifli kitaplık yerine her ses bir TOHUMDAN formülle üretilir: telifsiz, sonsuz çeşit, belirlenimli
    /// (aynı tür + ayar + tohum = bayt bayt aynı örnekler), telefona taşınabilir (saf C#). Çıktı 48 kHz stereo, araya geçmeli (L R L R …) kayan nokta.
    /// Her tür ortak beş ayar alır: durationMs, pitch (yarım ton), tone (karanlık↔parlak), intensity (şiddet), pan (sol↔sağ).
    /// Kanal başına tepe ≤ −1 dBFS (sınırlayıcı) ve baş/son 5 ms yumuşak kenar vardır (tık yok).
    /// </summary>
    public static class SfxLibrary
    {
        public const int SampleRate = 48000;
        /// <summary>Üretim algoritması sürümü: ses formülleri değişirse artırılır (önbellek dosya adına girer; eski dosyayla karışmaz).</summary>
        public const int Version = 1;
        /// <summary>Tepe sınırı: −1 dBFS = 10^(−1/20) ≈ 0,8913.</summary>
        public const double PeakLimit = 0.8912;
        public const int EdgeFadeMs = 5;
        public const int MinDurationMs = 60;
        public const int MaxDurationMs = 10000;

        public static readonly IReadOnlyList<SfxKind> Kinds;
        private static readonly Dictionary<string, SfxKind> ByCode;

        static SfxLibrary()
        {
            var list = new List<SfxKind>
            {
                Make("whoosh", "Whoosh (geçiş vınlaması)", 900, SfxKind.PlaceCentered, SfxKinds.Whoosh,
                    "Rüzgârın yanından geçişi gibi duyulur. Beyaz gürültü bir bant geçiren süzgeçten geçirilir; süzgecin merkez frekansı 300 → 6000 Hz süpürülür " +
                    "(ses karanlıktan parlağa kayar) ve ses seviyesi çan biçimli bir zarfla şişip söner; konum soldan sağa kayar (eşit güçlü kaydırma). Geçişlerde kullanılır."),
                Make("impact", "Darbe (gümleme)", 1500, SfxKind.PlaceAtCut, SfxKinds.Impact,
                    "Sinemadaki \"dum\" vuruşu. Üç katman: (1) 60 → 35 Hz'e hızla inen sinüs (perde düşerken gümleme hissi verir) ve yavaş sönen zarf, " +
                    "(2) ilk 15 ms'lik alçak geçirilmiş gürültü patlaması (vuruşun \"çarpma\" kısmı), (3) 0,5 sn'de sönen çok alçak uğultu. Kesme anına konur."),
                Make("riser", "Yükseliş (gerilim)", 2000, SfxKind.PlaceEndsAtCut, SfxKinds.Riser,
                    "Gerilim artıyormuş gibi tırmanan ses. Gürültü bandı 200 → 8000 Hz süpürülür, üstüne perdesi 2,5 oktav yükselen iki ton (hafif detune) biner; " +
                    "ses seviyesi u^2,2 eğrisiyle artar (sonda en yüksek) ve kıpırtı (tremolo) 3 → 20 Hz hızlanır. Düşüşten/kesmeden hemen ÖNCE biter."),
                Make("downlifter", "Alçalış (gerilim boşalması)", 1500, SfxKind.PlaceStartsAtCut, SfxKinds.Downlifter,
                    "Yükselişin tersi: süzgeç 8000 → 200 Hz iner, ton alçalır, ses seviyesi baştan başlayıp söner. Darbeden sonra gerilimi boşaltır."),
                Make("bassdrop", "Bas düşüşü (808)", 1800, SfxKind.PlaceAtCut, SfxKinds.BassDrop,
                    "Hip-hop/elektronik \"bom\" sesi. Sinüsün frekansı 160 → 38 Hz'e üstel süzülür (phase += 2π·f/fs ile faz birikir, frekans değişirken ses kopmaz); " +
                    "tanh ile hafifçe doyurulunca harmonikler eklenir (küçük hoparlörde de duyulur). Başta kısa bir tık, sonra yavaş sönüş."),
                Make("glitch", "Glitch (bozulma)", 700, SfxKind.PlaceAtCut, SfxKinds.Glitch,
                    "Bozuk dijital sesin kekelemesi. Perdesi sıçrayan testere dalgası kısa dilimlere kesilir; her dilim 1-4 kez tekrarlanır (kekeleme), bazıları susturulur; " +
                    "sonra bit azaltma (örnekler 4-8 bite yuvarlanır: kaba, cızırtılı ses) ve örnek tutma (her N. örnek tekrarlanır: demir gibi tiz) uygulanır."),
                Make("shutter", "Deklanşör (fotoğraf tıkı)", 260, SfxKind.PlaceAtCut, SfxKinds.Shutter,
                    "Fotoğraf makinesinin \"tık-tık\"ı: iki kısa tık (ayna kalkar, perde kapanır). Her tık: bant geçirilmiş gürültü patlaması (üstel sönen zarf, ~5 ms) + " +
                    "190 Hz'lik kısa gümleme + 3,4 ve 5,1 kHz'lik kısa metalik çınlama. İkinci tık daha tiz ve yumuşaktır."),
                Make("swoosh_rev", "Ters ses (ters çevrilmiş zil hissi)", 1400, SfxKind.PlaceEndsAtCut, SfxKinds.SwooshRev,
                    "Sessizlikten yükselip birden kesilen \"ssshh-t\". Geniş bantlı (Q≈0,8) gürültü, merkezi 1,2 → 8 kHz süpürülen süzgeçten geçer; seviye u³ ile yavaş yavaş, " +
                    "sonra hızla yükselir ve en yüksekteyken kesilir (zarf zili ters çalmak gibi: önce sessiz, en sonda vuruş). Sağ/sol gürültü ayrı: geniş duyulur.")
            };
            Kinds = list;
            ByCode = list.ToDictionary(k => k.Code, StringComparer.Ordinal);
        }

        private static SfxKind Make(string code, string name, int durationMs, string placement, Func<SfxContext, double[], double[], int> renderer, string description)
        {
            return new SfxKind
            {
                Code = code, Name = name, Description = description, DefaultDurationMs = durationMs, Placement = placement, Renderer = renderer,
                Params = new List<SfxParam>
                {
                    new SfxParam { Name = "durationMs", Description = "Süre, milisaniye.", Min = MinDurationMs, Max = MaxDurationMs, Default = durationMs, IsInt = true, Unit = "ms" },
                    new SfxParam { Name = "pitch", Description = "Perde kaydırma, yarım ton (12 = bir oktav yukarı; frekanslar 2^(pitch/12) ile çarpılır).", Min = -12, Max = 12, Default = 0, Unit = "yarım ton" },
                    new SfxParam { Name = "tone", Description = "Ton rengi: 0 karanlık/boğuk, 0,5 olduğu gibi, 1 parlak/tiz (süzgeç frekansları 0,5×..2× çarpılır).", Min = 0, Max = 1, Default = 0.5 },
                    new SfxParam { Name = "intensity", Description = "Şiddet: 0 hafif, 1 en gür (tepe seviyesi −1 dBFS'in altında kalır; 0'da yaklaşık %35'i).", Min = 0, Max = 1, Default = 0.8 },
                    new SfxParam { Name = "pan", Description = "Sol-sağ konum: −1 sol, 0 orta, +1 sağ. (whoosh'ta süpürmenin kayması.)", Min = -1, Max = 1, Default = 0 }
                }
            };
        }

        public static SfxKind Find(string kind)
        {
            SfxKind k;
            return kind != null && ByCode.TryGetValue(kind, out k) ? k : null;
        }

        public static IEnumerable<string> Codes { get { return Kinds.Select(k => k.Code); } }

        // ---------------------------------------------------------------- Doğrulama

        /// <summary>Tür ve ayarlar geçerliyse null; değilse anlaşılır hata (ne yanlış + geçerli değerler + "bunu mu demek istediniz").</summary>
        public static EngineError Validate(string kind, IDictionary<string, double> prms, string path)
        {
            SfxKind k = Find(kind);
            if (k == null)
                return new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.sfx.unknownSoundEffectKindValidKinds", "Bilinmeyen ses efekti türü: '{0}'. Geçerli türler: {1}.", kind, string.Join(", ", Codes)),
                    Suggest.Hint(kind, Codes, Msg.T("engine.label.validKinds", "geçerli türler")), path == null ? null : path + ".kind");
            if (prms == null) return null;
            foreach (KeyValuePair<string, double> kv in prms)
            {
                SfxParam sp = k.Params.FirstOrDefault(x => x.Name == kv.Key);
                string pp = (path == null ? "params" : path + ".params") + "." + kv.Key;
                if (sp == null)
                    return new EngineError(ErrorCodes.UnknownParam, Msg.T("engine.sfx.soundEffectHasNoSetting", "'{0}' ses efektinde '{1}' ayarı yok.", kind, kv.Key),
                        Suggest.Hint(kv.Key, k.Params.Select(x => x.Name), Msg.T("engine.label.validSettings", "geçerli ayarlar")), pp);
                double lo = sp.Min, hi = sp.Max;
                if (double.IsNaN(kv.Value) || kv.Value < lo || kv.Value > hi)
                    return new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.effect.mustBeInGot", "'{0}' {1}..{2} aralığında olmalı, verilen {3}.", kv.Key, Fmt(lo), Fmt(hi), Fmt(kv.Value)),
                        Msg.T("engine.sfx.validRangeDefault", "geçerli aralık {0}..{1} (varsayılan {2})", Fmt(lo), Fmt(hi), Fmt(sp.Default)), pp);
                if (sp.IsInt && kv.Value != Math.Floor(kv.Value))
                    return new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.effect.mustBeAWholeNumberGot", "'{0}' tamsayı olmalı, verilen {1}.", kv.Key, Fmt(kv.Value)), Msg.T("engine.music.eG", "ör. {0}", Fmt(Math.Round(kv.Value))), pp);
            }
            return null;
        }

        private static string Fmt(double d) { return d.ToString("R", CultureInfo.InvariantCulture); }

        /// <summary>Verilen ayarlar + varsayılanlar: bütün ayarların değeri (belgede ve önbellek adında bu tam küme kullanılır).</summary>
        public static SortedDictionary<string, double> Resolve(string kind, IDictionary<string, double> prms)
        {
            SfxKind k = Find(kind);
            if (k == null) throw new ArgumentException("Bilinmeyen ses efekti türü: '" + kind + "'.");
            var full = new SortedDictionary<string, double>(StringComparer.Ordinal);
            foreach (SfxParam sp in k.Params)
            {
                double v;
                full[sp.Name] = prms != null && prms.TryGetValue(sp.Name, out v) ? v : sp.Default;
            }
            return full;
        }

        /// <summary>Ayarlarla verilen süre (yoksa türün varsayılanı), ms.</summary>
        public static int DurationMsOf(string kind, IDictionary<string, double> prms)
        {
            return (int)Resolve(kind, prms)["durationMs"];
        }

        /// <summary>Tür + tam ayar + tohum + sürüm → kısa, dosya adına uygun sabit kimlik (FNV-1a 64 bit, onaltılık).</summary>
        public static string CacheKey(string kind, IDictionary<string, double> prms, int seed)
        {
            var sb = new StringBuilder();
            sb.Append("v").Append(Version).Append('|').Append(kind).Append('|').Append(seed.ToString(CultureInfo.InvariantCulture));
            foreach (KeyValuePair<string, double> kv in Resolve(kind, prms))
                sb.Append('|').Append(kv.Key).Append('=').Append(kv.Value.ToString("R", CultureInfo.InvariantCulture));
            ulong h = 14695981039346656037UL;
            foreach (char ch in sb.ToString())
            {
                h ^= ch;
                h *= 1099511628211UL;
            }
            return kind + "_" + h.ToString("x16", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Üretim

        /// <summary>
        /// Sesi üretir: stereo, araya geçmeli (L,R,L,R…), 48 kHz. Uzunluk = round(durationMs × sampleRate / 1000) çerçeve.
        /// Geçersiz tür/ayar ArgumentException atar (komutlar önce <see cref="Validate"/> çağırır).
        /// </summary>
        public static float[] Render(string kind, IDictionary<string, double> prms, int seed, int sampleRate = SampleRate)
        {
            EngineError bad = Validate(kind, prms, null);
            if (bad != null) throw new ArgumentException(bad.Message + (bad.Hint != null ? " (" + bad.Hint + ")" : ""));
            SfxKind k = Find(kind);
            SortedDictionary<string, double> p = Resolve(kind, prms);

            int n = (int)Math.Round(p["durationMs"] * sampleRate / 1000.0);
            var ctx = new SfxContext
            {
                Rate = sampleRate, N = n, Seed = unchecked((uint)seed),
                Pitch = SfxMath.Semitones(p["pitch"]),
                ToneFactor = Math.Pow(2.0, 2.0 * (p["tone"] - 0.5)),
                Tone = p["tone"], Intensity = p["intensity"], Pan = p["pan"]
            };
            var left = new double[n];
            var right = new double[n];
            k.Renderer(ctx, left, right);
            return Finish(left, right, ctx);
        }

        /// <summary>
        /// Son işlem: (1) baş ve sondaki 5 ms yarım kosinüs yumuşak kenar (örnek 0'dan başlayıp 0'a biter: hoparlörde "tık" olmaz),
        /// (2) NaN/sonsuz temizliği, (3) sınırlayıcı: iki kanalın ortak en büyük tepesi hedef seviyeye ölçeklenir (sol/sağ dengesi bozulmaz),
        /// hedef = −1 dBFS × (0,35 + 0,65·şiddet); ayrıca her örnek −1 dBFS'e sıkıştırılır.
        /// </summary>
        private static float[] Finish(double[] left, double[] right, SfxContext ctx)
        {
            int n = left.Length;
            int fade = Math.Min(ctx.Rate * EdgeFadeMs / 1000, n / 2);
            double peak = 0;
            for (int i = 0; i < n; i++)
            {
                double l = left[i], r = right[i];
                if (double.IsNaN(l) || double.IsInfinity(l)) l = 0;
                if (double.IsNaN(r) || double.IsInfinity(r)) r = 0;
                if (i < fade || i >= n - fade)
                {
                    int d = i < fade ? i : n - 1 - i;   // kenara uzaklık: 0 → fade-1
                    double w = 0.5 - 0.5 * Math.Cos(Math.PI * d / fade);   // 0 → 1 yarım kosinüs
                    l *= w; r *= w;
                }
                left[i] = l; right[i] = r;
                double a = Math.Max(Math.Abs(l), Math.Abs(r));
                if (a > peak) peak = a;
            }
            double target = PeakLimit * (0.35 + 0.65 * ctx.Intensity);
            double gain = peak > 1e-12 ? target / peak : 0;
            var outp = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                outp[i * 2] = (float)SfxMath.Clamp(left[i] * gain, -PeakLimit, PeakLimit);
                outp[i * 2 + 1] = (float)SfxMath.Clamp(right[i] * gain, -PeakLimit, PeakLimit);
            }
            return outp;
        }

        // ---------------------------------------------------------------- Katalog JSON

        public static string ToJson()
        {
            var arr = new JArray();
            foreach (SfxKind k in Kinds)
            {
                var ps = new JArray();
                foreach (SfxParam sp in k.Params)
                {
                    var po = new JObject { ["name"] = sp.Name, ["description"] = sp.Description, ["min"] = Suggest.NumToken(sp.Min), ["max"] = Suggest.NumToken(sp.Max), ["default"] = Suggest.NumToken(sp.Default) };
                    if (sp.Unit != null) po["unit"] = sp.Unit;
                    ps.Add(po);
                }
                arr.Add(new JObject
                {
                    ["code"] = k.Code, ["name"] = k.Name, ["description"] = k.Description, ["defaultDurationMs"] = k.DefaultDurationMs,
                    ["placement"] = k.Placement, ["params"] = ps
                });
            }
            return arr.ToString(Newtonsoft.Json.Formatting.Indented);
        }
    }

    /// <summary>Bir üretimin ortak değerleri (türlerin ortak girdisi).</summary>
    internal sealed class SfxContext
    {
        public int Rate, N;
        public uint Seed;
        /// <summary>Frekans çarpanı (yarım ton kaydırma).</summary>
        public double Pitch;
        /// <summary>Süzgeç frekans çarpanı 0,5..2 (ton ayarı).</summary>
        public double ToneFactor;
        public double Tone, Intensity, Pan;

        public double Sec { get { return N / (double)Rate; } }
        public SfxRng Stream(uint layer) { return new SfxRng(Seed, layer); }
    }
}
