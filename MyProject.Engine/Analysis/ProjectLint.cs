using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine.Render;
using MyProject.Video;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine.Analysis
{
    /// <summary>Lint bulgusu: ne yanlış + nerede + nasıl düzelir. Severity: "error" | "warning" | "info".</summary>
    public sealed class LintFinding
    {
        public const string Error = "error", Warning = "warning", Info = "info";

        public string Kind { get; set; }
        public string Severity { get; set; }
        /// <summary>Proje zamanı (ms); zamanla ilgisiz bulguda null.</summary>
        public long? AtMs { get; set; }
        /// <summary>Bulgu bir aralıksa bitişi (ms; siyah aralık, sessizlik, ölçülen flaş); tek an ise null.</summary>
        public long? EndMs { get; set; }
        public string Message { get; set; }

        public JObject ToJObject()
        {
            var o = new JObject { ["kind"] = Kind, ["severity"] = Severity };
            if (AtMs.HasValue) o["atMs"] = AtMs.Value;
            if (EndMs.HasValue) o["endMs"] = EndMs.Value;
            o["message"] = Message;
            return o;
        }
    }

    /// <summary>Efektin proje zamanındaki bir kullanımı (klip efektlerinde klibin başına eklenmiş).</summary>
    public sealed class EffectOccurrence
    {
        public string Code { get; set; }
        public string Id { get; set; }
        public long StartMs { get; set; }
        public long EndMs { get; set; }
    }

    /// <summary>
    /// Proje denetimi (lint): çıktıda göze batacak hataları, sıkıcı/yorucu kurguyu ve ışığa duyarlılık risklerini bulur.
    /// <see cref="CheckStatic"/> saf fonksiyondur (proje belgesi + isteğe bağlı analiz; render yok, anında biter).
    /// <see cref="CheckRendered"/> projeyi ≤ 480p'de dışa aktarıp (RenderService.Export; FrameTap ile kareleri okur) ilk/son kareye,
    /// donmuş zamana ve çıktı ses yüksekliğine bakar.
    /// </summary>
    public static class ProjectLint
    {
        /// <summary>"Darbe" sayılan efektler (ışık/hareket patlaması): saniyede 3'ten fazlası ışığa duyarlı izleyicide risktir (WCAG 2.3.1).</summary>
        public static readonly string[] PulseEffects = { "flash", "strobe", "shockring", "zoompunch" };

        /// <summary>
        /// Uzun süre açık kalması NORMAL olan "görünüm" efektleri: "60 sn'de aynı efekt &gt; 2" kuralından muaf.
        /// </summary>
        public static readonly string[] ContinuousEffects =
        {
            "vignette", "colorgrade", "filmgrain", "letterbox", "tint", "duotone", "mono", "exposure", "hueshift",
            "crt", "scanline", "vhs", "dither", "posterize", "halftone", "sketch", "emboss", "threshold", "invert", "lightleak",
            "colorkey"   // G63: renk anahtarı klip boyunca açık kalır; "tekrar" sayılmaz
        };

        public const long StackedWithinMs = 300;
        public const long RepeatWindowMs = 60000;
        public const int RepeatLimit = 2;
        public const int PulsesPerSecondLimit = 3;
        public const long GapMinMs = 100;
        /// <summary>"Darbe sessizlikte" bilgisi için en kısa sessizlik (ms).</summary>
        public const long PulseSilenceMinMs = 2000;
        public const double MonotoneFraction = 0.6;
        public const long MonotoneToleranceMs = 250;
        public const int MonotoneMinClips = 5;
        private const int MaxPerKind = 20;

        // ------------------------------------------------------------------ Render'sız kontroller

        /// <summary>Efekt kullanımları (effects izleri + klip efektleri), başlangıca göre sıralı.</summary>
        public static List<EffectOccurrence> Occurrences(ProjectDocument doc)
        {
            var list = new List<EffectOccurrence>();
            foreach (Track t in doc.Tracks)
            {
                foreach (EffectItem e in t.Items) list.Add(Occ(e, 0));
                foreach (ClipItem c in t.Clips)
                    if (c.Effects != null) foreach (EffectItem e in c.Effects) list.Add(Occ(e, c.StartMs));
            }
            return list.OrderBy(o => o.StartMs).ThenBy(o => o.Id, StringComparer.Ordinal).ToList();
        }

        private static EffectOccurrence Occ(EffectItem e, long offset)
        {
            long total = e.Envelope != null ? e.Envelope.TotalMs : 0;
            return new EffectOccurrence { Code = e.Effect, Id = e.Id, StartMs = offset + e.StartMs, EndMs = offset + e.StartMs + total };
        }

        public static List<LintFinding> CheckStatic(ProjectDocument doc, IList<AnalyzedMedia> analyses = null)
        {
            var findings = new List<LintFinding>();
            List<EffectOccurrence> occ = Occurrences(doc);

            CheckStacked(occ, findings);
            CheckRepeated(occ, findings);
            CheckPulseRate(occ, findings);
            CheckGaps(doc, findings);
            CheckMonotone(doc, findings);
            if (analyses != null) CheckPulsesInSilence(doc, occ, analyses, findings);
            CheckColorKey(doc, findings);
            CheckGeneratorCover(doc, findings);   // G59
            CheckLongFreeze(doc, findings);   // G68
            CheckGlyphs(doc, findings);   // G82
            CheckShortClips(doc, findings);   // G86
            return findings.OrderBy(f => f.AtMs ?? long.MaxValue).ThenBy(f => f.Kind, StringComparer.Ordinal).ToList();
        }

        // G82: yazıda gömülü tiplerde olmayan harf: sistem yedeği başka bilgisayarda farklı görünür; hiç yoksa kutu çıkar
        private static void CheckGlyphs(ProjectDocument doc, List<LintFinding> findings)
        {
            var fallback = new List<LintFinding>();
            var missing = new List<LintFinding>();
            foreach (Track t in doc.Tracks)
            {
                if (t.Hidden) continue;
                foreach (TextItem x in t.Texts)
                    foreach (KeyValuePair<string, MessageText> w in GlyphFallback.Report(x))
                    {
                        bool none = w.Key == GlyphFallback.MissingWarning;
                        (none ? missing : fallback).Add(new LintFinding
                        {
                            Kind = none ? "missing_glyph" : "font_fallback", Severity = LintFinding.Warning, AtMs = x.StartMs,
                            Message = "'" + x.Id + "': " + w.Value.Text
                        });
                    }
            }
            AddCapped(findings, fallback.OrderBy(f => f.AtMs).ToList(), "font_fallback");
            AddCapped(findings, missing.OrderBy(f => f.AtMs).ToList(), "missing_glyph");
        }

        // Aynı efekt art arda: başlangıçlar arası < 300 ms
        private static void CheckStacked(List<EffectOccurrence> occ, List<LintFinding> findings)
        {
            var found = new List<LintFinding>();
            foreach (var group in occ.GroupBy(o => o.Code))
            {
                List<EffectOccurrence> g = group.OrderBy(o => o.StartMs).ToList();
                for (int i = 1; i < g.Count; i++)
                {
                    long gap = g[i].StartMs - g[i - 1].StartMs;
                    if (gap >= StackedWithinMs) continue;
                    found.Add(new LintFinding
                    {
                        Kind = "stacked_effect", Severity = LintFinding.Warning, AtMs = g[i].StartMs,
                        Message = "'" + g[i].Code + "' efekti " + gap + " ms arayla iki kez başlıyor (" + g[i - 1].Id + ", " + g[i].Id + "): üst üste binip etkisi iki kat olur ya da titreme gibi görünür. "
                            + "Birini silin ya da başlangıçlar arasını en az " + StackedWithinMs + " ms açın."
                    });
                }
            }
            AddCapped(findings, found.OrderBy(f => f.AtMs).ToList(), "stacked_effect");
        }

        // 60 sn'de aynı efekt > 2 (sürekli görünüm efektleri hariç)
        private static void CheckRepeated(List<EffectOccurrence> occ, List<LintFinding> findings)
        {
            foreach (var group in occ.GroupBy(o => o.Code).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                if (ContinuousEffects.Contains(group.Key)) continue;
                List<long> starts = group.Select(o => o.StartMs).OrderBy(s => s).ToList();
                int bestCount = 0; long bestAt = 0;
                for (int i = 0; i < starts.Count; i++)
                {
                    int n = 0;
                    for (int j = i; j < starts.Count && starts[j] < starts[i] + RepeatWindowMs; j++) n++;
                    if (n > bestCount) { bestCount = n; bestAt = starts[i]; }
                }
                if (bestCount > RepeatLimit)
                    findings.Add(new LintFinding
                    {
                        Kind = "repeated_effect", Severity = LintFinding.Warning, AtMs = bestAt,
                        Message = "'" + group.Key + "' efekti 60 sn içinde " + bestCount + " kez kullanılmış (en yoğun pencere " + bestAt + " ms'de başlıyor): aynı efekt art arda "
                            + "izleyiciyi yorar. Başka efektlerle çeşitlendirin ya da yalnız her 2.–4. vuruşa koyun (beats --every 2|4)."
                    });
            }
        }

        // Saniyede > 3 darbe (flaş/strobe/şok dalgası/zoom darbesi): ışığa duyarlılık
        private static void CheckPulseRate(List<EffectOccurrence> occ, List<LintFinding> findings)
        {
            List<long> starts = occ.Where(o => PulseEffects.Contains(o.Code)).Select(o => o.StartMs).OrderBy(s => s).ToList();
            var found = new List<LintFinding>();
            int i = 0;
            while (i < starts.Count)
            {
                int n = 0;
                for (int j = i; j < starts.Count && starts[j] < starts[i] + 1000; j++) n++;
                if (n > PulsesPerSecondLimit)
                {
                    found.Add(new LintFinding
                    {
                        Kind = "flash_rate", Severity = LintFinding.Warning, AtMs = starts[i],
                        Message = starts[i] + " ms'den başlayan 1 saniyede " + n + " flaş/darbe var (flash, strobe, shockring, zoompunch sayılır): saniyede 3'ten fazla ani parlama "
                            + "ışığa duyarlı izleyicilerde nöbet riski taşır (WCAG 2.3.1). Darbeler arasını en az 334 ms yapın ya da yalnız her 2. vuruşa koyun (beats --every 2)."
                    });
                    i += n;   // aynı kümeyi tekrar raporlama
                }
                else i++;
            }
            AddCapped(findings, found, "flash_rate");
        }

        // Görüntü öğesi olmayan aralıklar (siyah/arka plan görünür)
        private static void CheckGaps(ProjectDocument doc, List<LintFinding> findings)
        {
            AddCapped(findings, VisualGaps(doc).Select(g => Gap(g[0], g[1])).ToList(), "gap");
        }

        /// <summary>Görüntü öğesi (görünür video klibi ya da yazı) olmayan [from, to) aralıkları. Hiç görüntü öğesi yoksa boş liste.</summary>
        private static List<long[]> VisualGaps(ProjectDocument doc)
        {
            var spans = new List<long[]>();
            foreach (Track t in doc.Tracks)
            {
                if (t.Hidden) continue;
                if (t.Kind == ProjectDocument.VideoKind)
                    foreach (ClipItem c in t.Clips) spans.Add(new[] { c.StartMs, Timeline.ClipEndMs(c) });
                foreach (TextItem x in t.Texts) spans.Add(new[] { x.StartMs, x.StartMs + x.DurationMs });
            }
            var found = new List<long[]>();
            if (spans.Count == 0) return found;   // hiç görüntü öğesi yok: videosuz proje ya da boş belge; "boşluk" anlamsız
            long end = Timeline.ProjectDurationMs(doc);
            spans = spans.OrderBy(s => s[0]).ToList();
            long covered = 0;   // şimdiye kadar kaplanan son an
            foreach (long[] s in spans)
            {
                if (s[0] - covered >= GapMinMs) found.Add(new[] { covered, s[0] });
                covered = Math.Max(covered, s[1]);
            }
            if (end - covered >= GapMinMs) found.Add(new[] { covered, end });
            return found;
        }

        public const string ShortClip = "short_clip";
        /// <summary>G86: bundan az kare süren klip "artık parça" sayılır (kare).</summary>
        public const int MinClipFrames = 3;

        // G86: 3 kareden kısa klip: bölme/kırpmadan kalan artık; görüntüde bir göz kırpması, seste bir "çıt" olur
        private static void CheckShortClips(ProjectDocument doc, List<LintFinding> findings)
        {
            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid) return;
            var found = new List<LintFinding>();
            foreach (Track t in doc.Tracks)
            {
                if (t.Hidden) continue;
                foreach (ClipItem c in t.Clips)
                {
                    long length = Timeline.ClipLengthMs(c);
                    long frames = (long)Math.Round(length * fps.Value / 1000.0);
                    if (frames >= MinClipFrames) continue;
                    found.Add(new LintFinding
                    {
                        Kind = ShortClip, Severity = LintFinding.Warning, AtMs = c.StartMs,
                        Message = c.Id + " klibi yalnız " + length + " ms (" + frames + " kare; en az " + MinClipFrames + " kare beklenir): bölme ya da kırpmadan kalmış artık parça olabilir, "
                            + "göz kırpması gibi görünür. Silin (removeItem {\"id\":\"" + c.Id + "\"}) ya da uzatın (trimClip)."
                    });
                }
            }
            AddCapped(findings, found.OrderBy(f => f.AtMs).ToList(), ShortClip);
        }

        private static LintFinding Gap(long from, long to)
        {
            return new LintFinding
            {
                Kind = "gap", Severity = LintFinding.Warning, AtMs = from,
                Message = from + "–" + to + " ms arasında (" + (to - from) + " ms) hiçbir görüntü öğesi yok: ekranda yalnız arka plan (siyah) görünür. "
                    + "Boşluğu bir klip/görsel/yazıyla doldurun ya da sonraki klipleri öne kaydırın."
            };
        }

        // Klip sürelerinin %60'ından fazlası aynı (±250 ms): ritim tekdüze
        private static void CheckMonotone(ProjectDocument doc, List<LintFinding> findings)
        {
            var lengths = new List<long>();
            foreach (Track t in doc.Tracks)
                if (t.Kind == ProjectDocument.VideoKind && !t.Hidden)
                    foreach (ClipItem c in t.Clips) lengths.Add(Timeline.ClipLengthMs(c));
            if (lengths.Count < MonotoneMinClips) return;
            int bestCount = 0; long bestLen = 0;
            foreach (long l in lengths.OrderBy(x => x))
            {
                int n = lengths.Count(x => Math.Abs(x - l) <= MonotoneToleranceMs);
                if (n > bestCount) { bestCount = n; bestLen = l; }
            }
            double frac = bestCount / (double)lengths.Count;
            if (frac > MonotoneFraction)
                findings.Add(new LintFinding
                {
                    Kind = "monotone", Severity = LintFinding.Warning, AtMs = 0,
                    Message = lengths.Count + " klibin " + bestCount + "'i (%" + ((int)Math.Round(frac * 100)).ToString(CultureInfo.InvariantCulture) + ") yaklaşık aynı sürede (~" + bestLen
                        + " ms ±" + MonotoneToleranceMs + "): kesme ritmi tekdüze. Bazı klipleri kısaltıp uzatarak ritmi değiştirin (hızlı kesmeler gerilim, uzun planlar nefes verir)."
                });
        }

        // Darbe efekti müziğin sessiz olduğu yerde: vuruş yok, efekt havada kalır
        private static void CheckPulsesInSilence(ProjectDocument doc, List<EffectOccurrence> occ, IList<AnalyzedMedia> analyses, List<LintFinding> findings)
        {
            MessageText err;
            AnalyzedMedia src = ProjectAnalysis.PickAudioSourceText(analyses, null, false, out err);
            if (src == null) return;
            // yalnız UZUN sessizlikler (>= 2 sn): vuruşlar arası kısa boşluklar (vuruştan 40 ms önce başlayan efekt dahil) normaldir
            List<SilenceSpan> silences = ProjectAnalysis.SilencesInProject(doc, src).Where(s => s.EndMs - s.StartMs >= PulseSilenceMinMs).ToList();
            if (silences.Count == 0) return;
            var found = new List<LintFinding>();
            foreach (EffectOccurrence o in occ)
            {
                if (!PulseEffects.Contains(o.Code)) continue;
                SilenceSpan s = silences.FirstOrDefault(x => o.StartMs >= x.StartMs && o.StartMs < x.EndMs);
                if (s == null) continue;
                found.Add(new LintFinding
                {
                    Kind = "pulse_in_silence", Severity = LintFinding.Info, AtMs = o.StartMs,
                    Message = "'" + o.Code + "' (" + o.Id + ") müziğin sessiz olduğu yerde (" + s.StartMs + "–" + s.EndMs + " ms) başlıyor: eşlik eden ses yok, darbe havada kalabilir. Vuruşa ya da sesin geri geldiği ana taşıyın."
                });
            }
            AddCapped(findings, found, "pulse_in_silence");
        }

        // G63 renk anahtarı: üç tuzak. (1) efekt izine konmuş (tuvalin tamamı saydam → çıktı siyah), (2) Karışım % < 100 (alfa kaybolur),
        // (3) klibin altında başka görüntü yok (saydam alan siyah görünür; bilgi).
        public const string ColorKeyCode = "colorkey";

        private static void CheckColorKey(ProjectDocument doc, List<LintFinding> findings)
        {
            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track t = doc.Tracks[ti];
                foreach (EffectItem e in t.Items)
                    if (e.Effect == ColorKeyCode)
                        findings.Add(new LintFinding
                        {
                            Kind = "COLORKEY_ON_TRACK", Severity = LintFinding.Warning, AtMs = e.StartMs,
                            Message = "Renk anahtarı (" + e.Id + ") efekt izinde: zemin rengi tüm tuvalde saydam olur, çıktı siyah görünür. Renk anahtarını klibe ekleyin "
                                + "(editörde klibi seçip \"Arka planı kaldır\"; komutla addEffect {\"effect\":\"colorkey\",\"clip\":\"cl_1\"})."
                        });
                foreach (ClipItem c in t.Clips)
                {
                    if (c.Effects == null) continue;
                    foreach (EffectItem e in c.Effects)
                    {
                        if (e.Effect != ColorKeyCode) continue;
                        long from = c.StartMs + e.StartMs;
                        if (e.Mix < 1.0)
                            findings.Add(new LintFinding
                            {
                                Kind = "COLORKEY_MIX", Severity = LintFinding.Warning, AtMs = from,
                                Message = "Renk anahtarında (" + e.Id + ") Karışım % " + ((int)Math.Round(e.Mix * 100)).ToString(CultureInfo.InvariantCulture)
                                    + ": bu efektte etkisiz (saydamlık kaybolur). Karışımı 100 yapın; kenarı inceltmek/yumuşatmak için Tolerans ve Kenar yumuşaklığı'nı kullanın."
                            });
                        long to = Math.Min(Timeline.ClipEndMs(c), from + (e.Envelope != null ? e.Envelope.TotalMs : 0));
                        if (t.Kind == ProjectDocument.VideoKind && !HasImageBelow(doc, ti, from, to))
                            findings.Add(new LintFinding
                            {
                                Kind = "COLORKEY_NOTHING_BELOW", Severity = LintFinding.Info, AtMs = from,
                                Message = c.Id + " klibinin altında (" + from + "–" + to + " ms) başka video/foto yok: saydam alan siyah görünür. "
                                    + "Altına bir video/foto koyun (Medya ekle) ya da arka plan rengini ayarlayın."
                            });
                    }
                }
            }
        }

        // ti. izin ALTINDAKİ (belgede daha önce gelen) görünür video izlerinde [from,to) aralığıyla çakışan klip var mı
        private static bool HasImageBelow(ProjectDocument doc, int ti, long from, long to)
        {
            for (int i = 0; i < ti; i++)
            {
                Track b = doc.Tracks[i];
                if (b.Hidden || b.Kind != ProjectDocument.VideoKind) continue;
                foreach (ClipItem c in b.Clips)
                    if (c.StartMs < to && Timeline.ClipEndMs(c) > from) return true;
            }
            return false;
        }

        public const string LongFreeze = "long_freeze";
        /// <summary>G68: bundan uzun donmuş parça "uzun dondurma" bilgisi verir (ms).</summary>
        public const long LongFreezeMs = 5000;

        // G68: kare dondurma kısa vurguda etkilidir; 5 saniyeden uzun donma "video takıldı" gibi görünür (bilgi)
        private static void CheckLongFreeze(ProjectDocument doc, List<LintFinding> findings)
        {
            var found = new List<LintFinding>();
            foreach (Track t in doc.Tracks)
            {
                if (t.Hidden) continue;
                foreach (ClipItem c in t.Clips)
                {
                    if (!c.FreezeAtMs.HasValue || Timeline.ClipLengthMs(c) <= LongFreezeMs) continue;
                    found.Add(new LintFinding
                    {
                        Kind = LongFreeze, Severity = LintFinding.Info, AtMs = c.StartMs,
                        Message = "Uzun dondurma: " + c.Id + " " + Timeline.ClipLengthMs(c) + " ms boyunca aynı kareyi gösteriyor; " + LongFreezeMs + " ms'den uzun donma video takılmış gibi görünür. "
                            + "Kısaltın (trimClip {\"id\":\"" + c.Id + "\",\"durationMs\":1500}) ya da üstüne hareket (yazı, efekt, kamera) koyun."
                    });
                }
            }
            AddCapped(findings, found, LongFreeze);
        }

        public const string GeneratorHidesBelow = "GENERATOR_HIDES_BELOW";

        // G59: tuvali kaplayan, normal karışımlı, tam opak üretici en üstte ve altında video/foto varsa o görüntü hiç görünmez (bilgi).
        private static void CheckGeneratorCover(ProjectDocument doc, List<LintFinding> findings)
        {
            var found = new List<LintFinding>();
            for (int ti = 0; ti < doc.Tracks.Count; ti++)
            {
                Track t = doc.Tracks[ti];
                if (t.Hidden || t.Kind != ProjectDocument.VideoKind) continue;
                foreach (ClipItem g in t.Clips)
                {
                    if (g.Generator == null || !CoversOpaque(g)) continue;
                    long from = g.StartMs, to = Timeline.ClipEndMs(g);
                    // üstünde (sonraki video izlerinde) aynı aralıkta bir klip varsa "en üstte" değildir
                    bool somethingAbove = doc.Tracks.Skip(ti + 1).Any(a => !a.Hidden && a.Kind == ProjectDocument.VideoKind && a.Clips.Any(c => c.StartMs < to && Timeline.ClipEndMs(c) > from));
                    if (somethingAbove) continue;
                    ClipItem below = doc.Tracks.Take(ti).Where(b => !b.Hidden && b.Kind == ProjectDocument.VideoKind).SelectMany(b => b.Clips)
                        .Where(c => c.Generator == null && c.StartMs < to && Timeline.ClipEndMs(c) > from).OrderBy(c => c.StartMs).FirstOrDefault();
                    if (below == null) continue;
                    long at = Math.Max(from, below.StartMs);
                    found.Add(new LintFinding
                    {
                        Kind = GeneratorHidesBelow, Severity = LintFinding.Info, AtMs = at,
                        Message = "Üretici klip " + g.Id + " tuvali tamamen örtüyor (karışım normal, opaklık % 100): alttaki video görünmez (" + below.Id
                            + "). Karışımı Ekran/Topla yapın ya da opaklığı düşürün (setClip {\"id\":\"" + g.Id + "\",\"blend\":\"screen\"}); arka plan olacaksa üretici klibi videonun altındaki bir ize taşıyın."
                    });
                }
            }
            AddCapped(findings, found, GeneratorHidesBelow);
        }

        /// <summary>
        /// Klip her anında tuvali opak kaplıyor mu: normal karışım, opaklık ve karışım % 100 (animasyonsuz, modülatörsüz), maske ve kırpma yok,
        /// dönmesiz ve tuvali taşacak kadar büyük (ölçek ≥ 1 + merkez kayması × 2). Klip efekti varsa saydamlık üretebilir: sessiz kalınır.
        /// </summary>
        private static bool CoversOpaque(ClipItem c)
        {
            TransformData t = c.Transform;
            if (t == null || c.Mask != null || (c.Effects != null && c.Effects.Count > 0)) return false;
            if (c.Blend != null && c.Blend != BlendModes.Normal) return false;
            if (c.Animations.Keys.Any(k => k.StartsWith("transform.", StringComparison.Ordinal)) || c.Modulators.Count > 0) return false;
            if (c.Generator.Mix < 1.0 || c.Generator.Animations.ContainsKey("mix")) return false;
            if (t.Opacity < 1.0 || t.RotationDeg != 0) return false;
            if (t.Crop != null && (t.Crop.L != 0 || t.Crop.T != 0 || t.Crop.R != 0 || t.Crop.B != 0)) return false;
            double ox, oy;
            t.CenterOffset(1, 1, t.Scale, 0, out ox, out oy);   // odak noktası merkezi kaydırır
            return t.Scale >= 1.0 + 2.0 * Math.Max(Math.Abs(t.X + ox - 0.5), Math.Abs(t.Y + oy - 0.5)) - 1e-9;
        }

        private static void AddCapped(List<LintFinding> findings, List<LintFinding> found, string kind)
        {
            for (int i = 0; i < found.Count && i < MaxPerKind; i++) findings.Add(found[i]);
            if (found.Count > MaxPerKind)
                findings.Add(new LintFinding
                {
                    Kind = kind, Severity = LintFinding.Info, AtMs = found[MaxPerKind - 1].AtMs,
                    Message = "…ve aynı türden " + (found.Count - MaxPerKind) + " bulgu daha (liste " + MaxPerKind + " ile sınırlı)."
                });
        }

        // ------------------------------------------------------------------ Render gerektiren kontroller

        /// <summary>İlk/son kare "siyah ya da düz" eşikleri: ortalama parlaklık &lt; 8/255 ya da standart sapma &lt; 3.</summary>
        public const double BlackMean = 8.0, FlatStd = 3.0;
        /// <summary>Çıktı ses yüksekliği hedefi (YouTube/Reels) ve payı; gerçek tepe sınırı.</summary>
        public const double TargetLufs = -14.0, TargetTolerance = 2.0, TruePeakLimit = -1.0;
        public const int FrozenSampleMs = 100;
        public const long FrozenMinMs = 600;
        public const double FrozenDiff = 0.5;
        public const string BlackSpan = "black_span";
        /// <summary>G86: ortadaki siyah aralık bu kadar kareden UZUNSA bildirilir (1–2 kare geçiş/bölme payıdır).</summary>
        public const int BlackSpanMinFrames = 2;
        public const string LongSilence = "long_silence";
        /// <summary>G86: müzikli projede bundan uzun iç sessizlik bilgi verir (ms).</summary>
        public const long LongSilenceMs = 5000;
        /// <summary>G86: proje "müzikli" sayılır: sesi açık, en az bu uzunlukta bir ses medyasının klibi var (kısa ses efektleri sayılmaz).</summary>
        public const long MusicMinMs = 10000;
        /// <summary>G86: ÖLÇÜLEN flaş bulguları (kare kare parlaklıktan; <see cref="FlashMeter"/>).</summary>
        public const string FlashMeasured = "flash_measured", FlashRed = "flash_red";

        /// <summary>Kare özeti: ortalama parlaklık, standart sapma (0–255) ve 16×9 gri ızgara (kare farkı için).</summary>
        internal sealed class FrameStats
        {
            public double Mean, Std;
            public readonly double[] Grid = new double[16 * 9];
        }

        internal static FrameStats Measure(byte[] bgra, int width, int height)
        {
            var st = new FrameStats();
            var cellSum = new double[16 * 9];
            var cellCount = new int[16 * 9];
            double sum = 0, sum2 = 0; long n = 0;
            for (int y = 0; y < height; y += 4)
            {
                int cy = Math.Min(8, y * 9 / height);
                for (int x = 0; x < width; x += 4)
                {
                    int i = (y * width + x) * 4;
                    // gözün parlaklık algısı: 0,114 mavi + 0,587 yeşil + 0,299 kırmızı
                    double g = 0.114 * bgra[i] + 0.587 * bgra[i + 1] + 0.299 * bgra[i + 2];
                    sum += g; sum2 += g * g; n++;
                    int c = cy * 16 + Math.Min(15, x * 16 / width);
                    cellSum[c] += g; cellCount[c]++;
                }
            }
            if (n == 0) return st;
            st.Mean = sum / n;
            st.Std = Math.Sqrt(Math.Max(0, sum2 / n - st.Mean * st.Mean));
            for (int c = 0; c < st.Grid.Length; c++) st.Grid[c] = cellCount[c] == 0 ? 0 : cellSum[c] / cellCount[c];
            return st;
        }

        internal static double GridDiff(double[] a, double[] b)
        {
            double d = 0;
            for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - b[i]);
            return d / a.Length;
        }

        /// <summary>
        /// Projeyi geçici dosyaya ≤ 480p dışa aktarır; ilk/son karenin siyah-düzlüğü, donmuş zaman (10 kare/sn örnek) ve çıktı ses yüksekliği.
        /// Geçici dosya her durumda silinir. Dışa aktarma hatası "render_failed" bulgusu olur (istisna atmaz).
        /// </summary>
        public static List<LintFinding> CheckRendered(ProjectDocument doc, IEffectSource effects, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
        {
            var findings = new List<LintFinding>();
            string tmp = Path.Combine(Path.GetTempPath(), "vfxlint_" + Guid.NewGuid().ToString("N") + ".mp4");

            FrameRate fps;
            if (!FrameRate.TryParse(doc.Fps, out fps) || !fps.IsValid)
            {
                findings.Add(new LintFinding { Kind = "render_failed", Severity = LintFinding.Error, Message = "Projenin kare hızı anlaşılamadı: \"" + doc.Fps + "\"; render kontrolleri yapılamadı." });
                return findings;
            }
            FrameSize size;
            if (RenderService.UsesCompositor(doc)) size = RenderService.CanvasSize(doc, 480);
            else if (doc.Media != null) size = RenderService.FitHeight(doc.Media.Width, doc.Media.Height, 480);
            else
            {
                findings.Add(new LintFinding { Kind = "render_failed", Severity = LintFinding.Error, Message = "Projede çizilecek bir şey yok (video/klip yok); render kontrolleri yapılamadı. Önce vfxcli new ile video ekleyin ya da videosuz projede öğe ekleyin." });
                return findings;
            }

            FrameStats first = null, last = null, prevSample = null;
            long firstIdx = -1, lastIdx = -1, lastMs = 0;
            long nextSampleMs = 0, prevSampleMs = 0, runStart = -1;
            var frozen = new List<long[]>();   // [başlangıç, bitiş)
            var black = new List<long[]>();    // G86: siyah kare dizileri {ilk kare, son kare}
            FlashMeter meter = size.Width >= FlashMeter.Columns && size.Height >= FlashMeter.Rows ? new FlashMeter(size.Width, size.Height) : null;

            Action<long, byte[]> tap = (idx, buf) =>
            {
                long ms = (long)Math.Round(TimeMap.MsOfFrame(fps, idx));
                bool isFirst = first == null;
                bool sample = ms >= nextSampleMs;
                FrameStats st = Measure(buf, size.Width, size.Height);   // her kare ölçülür (son kare hangisi olduğu önceden bilinmez; ~0,3 ms)
                if (isFirst) { first = st; firstIdx = idx; }
                if (meter != null) meter.Add(ms, buf);
                if (st.Mean < BlackMean)
                {
                    if (black.Count > 0 && black[black.Count - 1][1] == idx - 1) black[black.Count - 1][1] = idx;
                    else black.Add(new[] { idx, idx });
                }
                if (sample)
                {
                    if (prevSample != null)
                    {
                        bool still = GridDiff(prevSample.Grid, st.Grid) < FrozenDiff;
                        if (still && runStart < 0) runStart = prevSampleMs;
                        else if (!still && runStart >= 0) { frozen.Add(new[] { runStart, ms }); runStart = -1; }
                    }
                    prevSample = st; prevSampleMs = ms;
                    nextSampleMs = ms + FrozenSampleMs;
                }
                last = st; lastIdx = idx; lastMs = ms;
            };

            try
            {
                var opt = new ExportOptions { OutputPath = tmp, MaxHeight = 480, IncludeAudio = true, Crf = 35, FrameTap = tap };
                ExportResult r = RenderService.Export(doc, effects, opt, progress, ct);
                if (!r.Ok)
                {
                    findings.Add(new LintFinding { Kind = "render_failed", Severity = LintFinding.Error, Message = "Proje çizilemedi, render kontrolleri yapılamadı: " + r.Errors[0] });
                    return findings;
                }
                long durationMs = RenderService.ProjectLengthMs(doc);

                if (first != null)
                {
                    string why = FlatReason(first);
                    if (why != null)
                        findings.Add(new LintFinding
                        {
                            Kind = "first_frame_black", Severity = LintFinding.Error, AtMs = 0,
                            Message = "İlk kare " + why + " (ortalama parlaklık " + first.Mean.ToString("0.0", CultureInfo.InvariantCulture) + "/255, çeşitlilik " + first.Std.ToString("0.0", CultureInfo.InvariantCulture)
                                + "): video siyah/boş başlıyor; paylaşım önizlemesi (kapak) boş görünür. İlk saniyeye görüntü koyun, siyahtan açılış isteniyorsa ilk kareden sonra başlatın."
                        });
                }
                if (last != null && lastIdx > firstIdx)
                {
                    string why = FlatReason(last);
                    if (why != null)
                        findings.Add(new LintFinding
                        {
                            Kind = "last_frame_black", Severity = LintFinding.Warning, AtMs = lastMs,
                            Message = "Son kare " + why + " (ortalama parlaklık " + last.Mean.ToString("0.0", CultureInfo.InvariantCulture)
                                + "/255): video siyah/boş bitiyor. Bilerek karartma değilse son klibi uzatın ya da sondaki boşluğu kaldırın."
                        });
                }
                int before = findings.Count;
                if (meter != null) AddFlashes(meter, findings);   // G86
                List<LintFinding> flashes = findings.Skip(before).Where(f => f.EndMs.HasValue).ToList();

                // G86: ortadaki siyah aralıklar (ilk/son kareye değenler yukarıdaki iki bulgunun konusu; görüntüsüz boşluk "gap" olarak zaten söylenir)
                List<long[]> gaps = VisualGaps(doc);
                long frameMs = (long)Math.Ceiling(TimeMap.MsOfFrame(fps, 1));
                var blackFound = new List<LintFinding>();
                foreach (long[] run in black)
                {
                    long frames = run[1] - run[0] + 1;
                    if (frames <= BlackSpanMinFrames || run[0] <= firstIdx || run[1] >= lastIdx) continue;
                    long from = (long)Math.Round(TimeMap.MsOfFrame(fps, run[0])), to = (long)Math.Round(TimeMap.MsOfFrame(fps, run[1] + 1));
                    if (gaps.Any(g => from >= g[0] - frameMs && to <= g[1] + frameMs)) continue;
                    if (flashes.Any(f => from <= f.EndMs + 200 && to >= f.AtMs - 200)) continue;   // yanıp sönmenin karanlık yarıları: flaş bulgusu zaten söylüyor
                    blackFound.Add(new LintFinding
                    {
                        Kind = BlackSpan, Severity = LintFinding.Warning, AtMs = from, EndMs = to,
                        Message = from + "–" + to + " ms arasında (" + frames + " kare) görüntü simsiyah: izleyici kopukluk sanabilir. Bilerek karartma değilse aradaki klibi/kaynağı kontrol edin, "
                            + "komşu klibi uzatın ya da siyah kısmı kırpın."
                    });
                }
                AddCapped(findings, blackFound, BlackSpan);

                if (runStart >= 0) frozen.Add(new[] { runStart, lastMs + 1000 / Math.Max(1, (int)Math.Round(fps.Value)) });
                foreach (long[] f in frozen)
                {
                    long end = Math.Min(f[1], durationMs - 1000);   // son 1 sn hariç (bilerek sabit bitiş)
                    if (end - f[0] > FrozenMinMs && !InsideFreeze(doc, f[0], end)   // G68: bilerek dondurulmuş parça "takılma" sayılmaz
                        && !blackFound.Any(b => f[0] >= b.AtMs - 2 * FrozenSampleMs && end <= b.EndMs + 2 * FrozenSampleMs))   // G86: siyah aralık bir kez söylenir
                        findings.Add(new LintFinding
                        {
                            Kind = "frozen_frame", Severity = LintFinding.Warning, AtMs = f[0],
                            Message = f[0] + "–" + end + " ms arasında (" + (end - f[0]) + " ms) görüntü hiç değişmiyor (donmuş kare gibi). Video takılmış ya da klip bitmiş olabilir; "
                                + "klibi uzatın/kaldırın ya da araya hareket (efekt, kamera) ekleyin."
                        });
                }

                // Çıktı sesi
                if (File.Exists(tmp) && AudioReader.HasAudioStream(tmp))
                {
                    if (HasMusic(doc)) CheckLongSilence(tmp, durationMs, findings, ct);   // G86
                    LoudnessResult l = LoudnessMeter.Measure(tmp, ct);
                    if (l != null)
                    {
                        if (l.IntegratedLufs < TargetLufs - TargetTolerance || l.IntegratedLufs > TargetLufs + TargetTolerance)
                            findings.Add(new LintFinding
                            {
                                Kind = "output_loudness", Severity = LintFinding.Info,
                                Message = "Çıktının ses yüksekliği " + l.IntegratedLufs.ToString("0.0", CultureInfo.InvariantCulture) + " LUFS; sosyal medya hedefi −14 LUFS (±2). "
                                    + (l.IntegratedLufs < TargetLufs ? "Sesi yükseltin (klip/iz volume)" : "Sesi kısın (klip/iz volume)") + "; telefonda çok sessiz ya da platform tarafından kısılmış çıkabilir."
                            });
                        if (l.TruePeakDbtp > TruePeakLimit)
                            findings.Add(new LintFinding
                            {
                                Kind = "true_peak", Severity = LintFinding.Warning,
                                Message = "Çıktının gerçek tepe seviyesi " + l.TruePeakDbtp.ToString("0.0", CultureInfo.InvariantCulture) + " dBTP (sınır −1): sesin tepeleri kırpılıp cızırdayabilir. "
                                    + "Sesi biraz kısın ya da dışa aktarırken tepe sınırlayıcıyı açın (render --limiter on)."
                            });
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return findings;
        }

        // G86: ölçülen flaşlar; kırmızı dönemle çakışan genel dönem ayrıca yazılmaz (aynı an tek bulgu)
        private static void AddFlashes(FlashMeter meter, List<LintFinding> findings)
        {
            List<FlashEpisode> red = meter.Red();
            var redFound = red.Select(e => Flash(e, true)).ToList();
            var general = meter.General().Where(e => !red.Any(r => e.StartMs <= r.EndMs && e.EndMs >= r.StartMs)).Select(e => Flash(e, false)).ToList();
            AddCapped(findings, redFound, FlashRed);
            AddCapped(findings, general, FlashMeasured);
        }

        private static LintFinding Flash(FlashEpisode e, bool red)
        {
            return new LintFinding
            {
                Kind = red ? FlashRed : FlashMeasured, Severity = LintFinding.Warning, AtMs = e.StartMs, EndMs = e.EndMs,
                Message = e.StartMs + "–" + e.EndMs + " ms arasında 1 saniyede " + e.FlashesPerSecond + (red ? " DOYGUN KIRMIZI flaş" : " flaş") + " ölçüldü (karenin %25'inden fazlası; sınır saniyede 3): "
                    + "ışığa duyarlı izleyicide nöbet riski (WCAG 2.3.1 / ITU-R BT.1702). Flaşların arasını açın, gücünü (intensity/mix) azaltın ya da etkilenen alanı küçültün"
                    + (red ? ", kırmızıyı daha az doygun yapın" : "") + ". Bu ölçüm resmî uygunluk testi değildir."
            };
        }

        /// <summary>
        /// G86: render'sız ve render'lı bulguları birleştirir. Ölçülen flaş (piksellerden) aynı ana denk gelen "flash_rate"
        /// (yalnız efekt başlangıcı sayımı) uyarısının yerine geçer: aynı sorun iki kez söylenmez.
        /// </summary>
        public static List<LintFinding> Combine(List<LintFinding> staticFindings, List<LintFinding> rendered)
        {
            List<LintFinding> measured = rendered.Where(f => (f.Kind == FlashMeasured || f.Kind == FlashRed) && f.EndMs.HasValue).ToList();
            var all = staticFindings.Where(s => !(s.Kind == "flash_rate" && s.Severity == LintFinding.Warning
                && measured.Any(m => m.AtMs < s.AtMs + 1000 && m.EndMs >= s.AtMs))).ToList();
            all.AddRange(rendered);
            return all;
        }

        // G86: sesi açık bir izde, kısa ses efekti olmayan (>= MusicMinMs) bir ses medyasının klibi var mı
        private static bool HasMusic(ProjectDocument doc)
        {
            foreach (Track t in doc.Tracks)
            {
                if (!ProjectAnalysis.IsAudible(doc, t)) continue;
                foreach (ClipItem c in t.Clips)
                {
                    MediaRef m = c.Media == null ? null : doc.FindMedia(c.Media);
                    if (m != null && m.Kind == MediaRef.AudioKind && m.DurationMs >= MusicMinMs) return true;
                }
            }
            return false;
        }

        // G86: çıktının sesinde ortada kalan uzun sessizlik (baştaki ve sondaki sessizlik sayılmaz: açılış/kapanış olabilir)
        private static void CheckLongSilence(string path, long durationMs, List<LintFinding> findings, CancellationToken ct)
        {
            var found = new List<LintFinding>();
            foreach (SilenceSpan s in SilenceDetector.Detect(path, SilenceDetector.DefaultThresholdDb, LongSilenceMs, durationMs, ct))
            {
                if (s.EndMs - s.StartMs <= LongSilenceMs || s.StartMs <= GapMinMs || s.EndMs >= durationMs - GapMinMs) continue;
                found.Add(new LintFinding
                {
                    Kind = LongSilence, Severity = LintFinding.Info, AtMs = s.StartMs, EndMs = s.EndMs,
                    Message = "Müzikli projede " + s.StartMs + "–" + s.EndMs + " ms arasında (" + (s.EndMs - s.StartMs) + " ms) ses yok: izleyici sesin koptuğunu sanabilir. "
                        + "Bilerek değilse müziği uzatın ya da boşluğu kapatın."
                });
            }
            AddCapped(findings, found, LongSilence);
        }

        // G68: [from, to) aralığının tamamı (uçlarda bir örnek payıyla) donmuş parçalarla kaplı mı
        private static bool InsideFreeze(ProjectDocument doc, long from, long to)
        {
            foreach (Track t in doc.Tracks)
                foreach (ClipItem c in t.Clips)
                    if (c.FreezeAtMs.HasValue && from >= c.StartMs - 2 * FrozenSampleMs && to <= Timeline.ClipEndMs(c) + 2 * FrozenSampleMs) return true;
            return false;
        }

        private static string FlatReason(FrameStats s)
        {
            if (s.Mean < BlackMean) return "siyah";
            if (s.Std < FlatStd) return "düz renk (hiç ayrıntı yok)";
            return null;
        }
    }
}
