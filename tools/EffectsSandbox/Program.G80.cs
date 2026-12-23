using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using MyProject.Effects;

namespace EffectsSandbox
{
    /// <summary>
    /// G80: etkisiz ayarlar. (1) "@showIf" ayrıştırma, (2) bütün yerleşik efekt/üretici/geçiş sayı parametrelerinin aralık taraması
    /// (hiç etkisiz ya da %35'inden fazlası ölü → KALDI; gerekçeli istisna listesi), (3) her koşulun doğruluğu (koşul sağlanmayınca
    /// parametre gerçekten etkisiz mi), (4) bilerek-boz.
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Taramada bilinen ölü aralıklar: "kod:parametre" → neden düzeltilmedi (aralık/formül değişirse kayıtlı projeler farklı görünürdü).</summary>
        private static readonly Dictionary<string, string> G80Exceptions = new Dictionary<string, string>
        {
            { "flash:cx", "Tam ekran'da yalnız doygun renkte fark eder (varsayılan açık renkte ışık doyar): çalışan ayar kilitlenmez (açıklamada yazılı)" },
            { "flash:cy", "Tam ekran'da yalnız doygun renkte fark eder (varsayılan açık renkte ışık doyar): çalışan ayar kilitlenmez (açıklamada yazılı)" },
            { "mirror:axis", "aç/kapa anahtarı: 0,5 altı dikey, üstü yatay (açıklamada yazılı); seçime çevirmek 0,5 üstü eski değerleri bozardı" },
            { "sharpen:limit", "güvenlik sınırı: ayrıntı farkı sınırdan küçükse sınır işlemez (açıklamada yazılı)" },
            { "strobe:strength", "0,1 altı görünmez, 0,7 üstü doyar (açıklamada yazılı); formül/aralık değişirse eski videolar farklı olurdu" },
            { "gradient:centerY", "Doğrusal türde yalnız açı 0°/180° iken etkisiz: iki koşullu (tür ve açı), @showIf tek koşul (açıklamada yazılı)" },
        };

        private const string G80Fake = "/*{ \"schemaVersion\": 1, \"code\": \"g80_sahte\", \"name\": \"Sahte\", \"category\": \"Test\", \"description\": \"test\", \"blend\": \"normal\",\n" +
            "  \"envelope\": { \"attackMs\": 0, \"holdMs\": 1000, \"decayMs\": 0 } }*/\n" +
            "uniform shader image;\n" +
            "uniform float2 uResolution;\n" +
            "uniform float uEnv;\n" +
            "uniform float uIntensity;\n" +
            "uniform float good;     // @label \"İyi\" @min 0 @max 1 @default 0.5\n" +
            "uniform float unused;   // @label \"Boşa\" @min 0 @max 1 @default 0.5\n" +
            "uniform float clipped;  // @label \"Kırpık\" @min 0 @max 1 @default 0.1\n" +
            "uniform float mode;     // @choice \"A|B\" @default 0\n" +
            "uniform float onlyB;    // @label \"Yalnız B\" @min 0 @max 1 @default 0.5 @showIf \"mode=1\"\n" +
            "half4 main(float2 p) {\n" +
            "    half4 c = image.eval(p);\n" +
            "    float k = good * uEnv * uIntensity * 0.4 + min(clipped, 0.2);\n" +
            "    if (mode > 0.5) k += onlyB * 0.3;\n" +
            "    return half4(mix(c.rgb, half3(1.0, 0.0, 1.0), k), c.a);\n" +
            "}\n";

        private static void StepG80ShowIfParse()
        {
            // Geçerli biçimler
            foreach (string ok in new[] { "mode=1", "mode = 1", "mode!=0", "mode=0|2", "amount!=0|0.5", "amount=1", "count=3|4" })
                G80ParseCheck("geçerli: @showIf \"" + ok + "\"", ok, null);
            // Geçersiz biçimler: hata mesajı beklenen parçayı içermeli
            G80ParseCheck("geçersiz: bilinmeyen parametre (bunu mu demek istediniz)", "mdoe=1", "bunu mu demek istediniz: 'mode'");
            G80ParseCheck("geçersiz: seçim sırası aralık dışı", "mode=7", "geçerli sıralar: 0 = Bir");
            G80ParseCheck("geçersiz: seçimde ad yazılmış", "mode=İki", "sıra numarası");
            G80ParseCheck("geçersiz: sayı değil", "amount=abc", "geçerli bir sayı değil");
            G80ParseCheck("geçersiz: aralık dışı sayı", "amount=5", "0..1");
            G80ParseCheck("geçersiz: tamsayıda ondalık", "count=2.5", "tamsayı");
            G80ParseCheck("geçersiz: kendine başvuru", "x=1", "kendine başvuramaz");
            G80ParseCheck("geçersiz: zincir", "chained=1", "zincir olmaz");
            G80ParseCheck("geçersiz: renk parametresine koşul", "tone=1", "bir renk");
            G80ParseCheck("geçersiz: biçim (==)", "mode==1", "biçim geçersiz");
            G80ParseCheck("geçersiz: işleçsiz", "mode", "biçim geçersiz");
            G80ParseCheck("geçersiz: hep yanlış/doğru koşul", "mode!=0|1|2", "her zaman aynı sonucu");
            G80ParseCheck("geçersiz: boş koşul", "", "bir koşul bekler");

            EffectDescriptor gravur = Descriptor("sc_gravur");
            EffectParam angle = gravur.Params.First(p => p.Name == "angleDeg");
            Check("sc_gravur.angleDeg koşulu çözüldü (kind=0|1) ve katalog dökümünde 'showIf' var",
                angle.ShowIf != null && angle.ShowIf.Param == "kind" && angle.ShowIf.IsMet(0) && angle.ShowIf.IsMet(1) && !angle.ShowIf.IsMet(2)
                && gravur.ToJson().Contains("\"showIf\": \"kind=0|1\""), angle.ShowIfText);
            Check("koşul notu Türkçe ve seçenek adlarıyla", ShowIf.Note(gravur, angle.ShowIf) == "Yalnız Teknik = Tek çizgi ya da Çapraz tarama iken çalışır", ShowIf.Note(gravur, angle.ShowIf));
        }

        /// <summary>
        /// Koşul doğruluğu renk takımları: null = efektin kendi varsayılan renkleri. Bir ayar açık renkte etkisiz görünüp doygun renkte fark
        /// edebilir (flash merkez noktası) → renkli efektlerde her koşul doygun / koyu / karışık takımlarla da ölçülür.
        /// </summary>
        private static List<string[]> G80ColorSets(int colorCount)
        {
            var sets = new List<string[]> { null };
            if (colorCount == 0) return sets;
            foreach (string c in new[] { "#FF0000", "#00FF00", "#0000FF", "#2040FF", "#000000", "#FFFFFF" })
                sets.Add(Enumerable.Repeat(c, colorCount).ToArray());
            var mix = new[] { "#FF0000", "#0000FF", "#00FF00", "#000000" };
            sets.Add(Enumerable.Range(0, colorCount).Select(i => mix[i % mix.Length]).ToArray());
            sets.Add(Enumerable.Range(0, colorCount).Select(i => mix[(i + 1) % mix.Length]).ToArray());
            return sets;
        }

        // flash merkez noktası "Tam ekran"da da çalışır (doygun renkte): bu yüzden @showIf YOK
        private static void StepG80FlashCentre()
        {
            EffectDescriptor flash = Descriptor("flash");
            using (CompiledEffect fx = EffectCompiler.Compile(flash.Sksl).Effect)
            using (var sweeper = new ParamSweeper(flash, fx, 640, 360))
            {
                sweeper.Fixed["shape"] = 0;
                sweeper.Colors["color"] = "#FF0000";
                foreach (string name in new[] { "cx", "cy" })
                {
                    EffectParam p = flash.Params.First(x => x.Name == name);
                    double max = sweeper.Sweep(p).Diffs.Max();
                    Check("flash Tam ekran + #FF0000: '" + name + "' değişince görüntü değişiyor (kilit yok)", p.ShowIf == null && max > 0.5, "en büyük ort. fark " + F(max));
                }
            }
        }

        // Sahte efekt: "x" parametresinin @showIf'i değişir; errorPart null ise hatasız ayrıştırılmalı
        private static void G80ParseCheck(string name, string showIf, string errorPart)
        {
            string sksl = "/*{ \"schemaVersion\": 1, \"code\": \"g80_ayristir\", \"name\": \"a\", \"category\": \"b\", \"description\": \"c\", \"blend\": \"normal\",\n" +
                "  \"envelope\": { \"attackMs\": 0, \"holdMs\": 100, \"decayMs\": 0 } }*/\n" +
                "uniform float mode;    // @choice \"Bir|İki|Üç\" @default 0\n" +
                "uniform float amount;  // @min 0 @max 1\n" +
                "uniform float count;   // @int @min 1 @max 8\n" +
                "uniform float chained; // @min 0 @max 1 @showIf \"mode=1\"\n" +
                "uniform half3 tone;    // @color @default #FFFFFF\n" +
                "uniform float x;       // @min 0 @max 1 @showIf \"" + showIf + "\"\n" +
                "half4 main(float2 p) { return half4(mode + amount + count + chained + tone.r + x); }\n";
            DescriptorResult r = EffectDescriptor.Parse(sksl);
            if (errorPart == null)
                Check("@showIf " + name, r.Success && r.Descriptor.Params.First(p => p.Name == "x").ShowIf != null, string.Join(" / ", r.Errors));
            else
                Check("@showIf " + name, !r.Success && r.Errors.Any(e => e.Contains(errorPart)), string.Join(" / ", r.Errors));
        }

        private static void StepG80Sweep()
        {
            var clock = Stopwatch.StartNew();
            var all = BuiltInEffects.LoadAll().Concat(BuiltInGenerators.LoadAll()).Concat(BuiltInTransitions.LoadAll()).ToList();
            var problems = new List<string>[all.Count];
            var truth = new List<string>[all.Count];
            var excused = new List<string>[all.Count];
            int swept = 0, conditions = 0;

            Parallel.For(0, all.Count, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                EffectDescriptor d = all[i].Descriptor;
                problems[i] = new List<string>();
                truth[i] = new List<string>();
                excused[i] = new List<string>();
                using (CompiledEffect fx = EffectCompiler.Compile(d.Sksl).Effect)
                {
                    bool timedOut;
                    foreach (ParamSweepResult r in ParamSweeper.FindProblems(d, fx, 1920, 1080, TimeSpan.FromMinutes(5), out timedOut))
                    {
                        string key = d.Meta.Code + ":" + r.Name;
                        string text = key + " → " + (r.Inactive ? "hiç etkisiz" : "%" + Math.Round(r.DeadShare * 100) + " ölü");
                        (G80Exceptions.ContainsKey(key) ? excused[i] : problems[i]).Add(text);
                    }
                    if (timedOut) problems[i].Add(d.Meta.Code + ": tarama süre bütçesini aştı");
                    System.Threading.Interlocked.Add(ref swept, d.Params.Count(ParamSweeper.IsSweepable));

                    // Koşul doğru mu? Kontrol eden parametre koşulu SAĞLAMAYAN değerdeyken ayar görüntüyü değiştirmemeli
                    foreach (EffectParam p in d.Params.Where(x => x.ShowIf != null))
                    {
                        EffectParam ctrl = d.Params.First(x => x.Name == p.ShowIf.Param);
                        List<double> off = p.ShowIf.UnsatisfyingValues(ctrl).ToList();
                        if (p.ShowIf.NotEqual) off = p.ShowIf.Values.ToList();
                        string[] colorNames = d.Params.Where(x => x.Type == "color").Select(x => x.Name).ToArray();
                        foreach (double v in off)
                        foreach (string[] set in G80ColorSets(colorNames.Length))
                        {
                            using (var sweeper = new ParamSweeper(d, fx, 320, 180))
                            {
                                sweeper.Fixed[ctrl.Name] = v;
                                for (int c = 0; set != null && c < colorNames.Length; c++) sweeper.Colors[colorNames[c]] = set[c];
                                double max = p.Type == "color" ? sweeper.ColorDifference(p)
                                    : p.Choices != null ? 0 : sweeper.Sweep(p).Diffs.Max();
                                System.Threading.Interlocked.Increment(ref conditions);
                                // Açıların sinüs/kosinüs serisi yaklaşıktır: 90°/270°'de görünmeyecek kadar, 180°'de birkaç piksellik sapma kalır (sc_uzatma / sc_kademelibulanik)
                                double limit = p.ShowIf.NotEqual && v == 180 ? 0.5 : 0.01;
                                if (max > limit) truth[i].Add(d.Meta.Code + ":" + p.Name + " (" + ctrl.Name + "=" + F(v) + (set == null ? "" : ", renk " + string.Join("/", set)) + " iken fark " + F(max) + ")");
                            }
                        }
                    }
                }
            });
            clock.Stop();

            var bad = problems.SelectMany(x => x).ToList();
            var known = excused.SelectMany(x => x).ToList();
            var lies = truth.SelectMany(x => x).ToList();
            foreach (string k in known) Console.WriteLine("  istisna " + k + " — " + G80Exceptions[k.Substring(0, k.IndexOf(' '))]);
            Check("tarama: " + all.Count + " dosyada " + swept + " sayı parametresi; hiç etkisiz ya da %35'ten fazlası ölü olan yok", bad.Count == 0,
                bad.Count == 0 ? known.Count + " gerekçeli istisna" : string.Join("; ", bad));
            var stale = G80Exceptions.Keys.Where(key => !known.Any(x => x.StartsWith(key + " ", StringComparison.Ordinal))).ToList();
            Check("tarama: istisna listesinde artık gereksiz girdi yok", stale.Count == 0, string.Join(", ", stale));
            Check("koşul doğruluğu: @showIf sağlanmadığında parametre gerçekten etkisiz (" + conditions + " durum)", lies.Count == 0, string.Join("; ", lies));
            Check("tarama süresi ≤ 90 sn", clock.Elapsed.TotalSeconds <= 90, F(clock.Elapsed.TotalSeconds, "0.0") + " sn");
            StepG80FlashCentre();

            // bilerek-boz: etkisiz ve kırpık parametreli sahte efekt yakalanmalı; koşullu ve iyi parametre yakalanmamalı
            EffectDescriptor fake = EffectDescriptor.Parse(G80Fake).Descriptor;
            using (CompiledEffect fx = EffectCompiler.Compile(fake.Sksl).Effect)
            {
                bool timedOut;
                List<ParamSweepResult> found = ParamSweeper.FindProblems(fake, fx, 640, 360, TimeSpan.FromMinutes(1), out timedOut);
                Check("bilerek-boz: etkisiz parametre KALDI üretir", found.Any(r => r.Name == "unused" && r.Inactive), string.Join(", ", found.Select(r => r.Name)));
                Check("bilerek-boz: aralığının %80'i ölü parametre KALDI üretir", found.Any(r => r.Name == "clipped" && !r.Inactive && r.DeadShare > 0.7),
                    string.Join(", ", found.Select(r => r.Name + " " + F(r.DeadShare, "0.00"))));
                Check("bilerek-boz: iyi ve koşulu sağlanan parametre yakalanmaz", found.All(r => r.Name != "good" && r.Name != "onlyB"), string.Join(", ", found.Select(r => r.Name)));
            }
        }
    }
}
