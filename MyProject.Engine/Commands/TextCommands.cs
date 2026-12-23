using MyProject.Effects;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    /// <summary>
    /// G44 yazı komutları: stil birleştirme, kelimelere bölme, kelime zamanı, SRT içe aktarma, hazır stil.
    /// Argümanlar şema doğrulamasından GEÇMİŞ gelir; burada anlamsal kurallar denetlenir. Hepsi tek geri al adımıdır.
    /// </summary>
    internal static class TextCommands
    {
        private const int MaxSrtItems = 20000;

        // ---------------------------------------------------------------- Ortak

        private static TextItem FindText(CommandContext c, string id, string path, out Track track)
        {
            TextItem text = c.Doc.FindText(id, out track);
            if (text == null)
                c.Err(ErrorCodes.NotFound, Msg.T("engine.text.noTextWithId", "'{0}' kimlikli yazı bulunamadı.", id), Suggest.Hint(id, c.Doc.Tracks.SelectMany(t => t.Texts).Select(x => x.Id), Msg.T("engine.label.existingTexts", "mevcut yazılar")), path);
            return text;
        }

        /// <summary>Stil nesnesini denetler (addText/setText/setTextStyle ortak); hata c'ye yazılır.</summary>
        internal static bool CheckStyle(CommandContext c, JObject style, string path)
        {
            int before = c.Errors.Count;
            TextStyleSpec.Parse(style, path, c.Errors);
            return c.Errors.Count == before;
        }

        /// <summary>Kelime listesini öğenin süresine göre denetler.</summary>
        private static bool CheckWords(CommandContext c, TextItem text, string path)
        {
            if (text.Words == null) return true;
            int before = c.Errors.Count;
            TextWordRules.Check(text.Words, text.DurationMs, path, c.Errors);
            return c.Errors.Count == before;
        }

        /// <summary>
        /// Birleştirme: src'deki her alan dst'ye yazılır; değeri null olan alan dst'den SİLİNİR (varsayılana döner);
        /// ikisi de nesneyse alt alanlar tek tek birleşir (stroke:{widthPx:6} yalnız kalınlığı değiştirir, rengi korur).
        /// </summary>
        internal static void Merge(JObject dst, JObject src)
        {
            foreach (JProperty p in src.Properties())
            {
                if (p.Value.Type == JTokenType.Null) { dst.Remove(p.Name); continue; }
                var so = p.Value as JObject;
                var d = dst[p.Name] as JObject;
                if (so != null && d != null) Merge(d, so);
                else dst[p.Name] = p.Value.DeepClone();
            }
        }

        // ---------------------------------------------------------------- setTextStyle

        public static void SetTextStyle(CommandContext c, JObject a, string p)
        {
            Track track;
            TextItem text = FindText(c, (string)a["id"], p + ".id", out track);
            if (text == null) return;
            var patch = (JObject)a["style"];
            if (patch.Count == 0)
            {
                c.Err(ErrorCodes.MissingArg, Msg.T("engine.text.styleOfSettextstyleMustCarryAt", "'setTextStyle' için 'style' en az bir alan taşımalı."), Msg.T("engine.text.fieldsGiveNullToSetA", "alanlar: {0}; alanı varsayılana döndürmek için değerini null verin", string.Join(", ", TextStyleSpec.Keys)), p + ".style");
                return;
            }
            var merged = text.Style == null ? new JObject() : (JObject)text.Style.DeepClone();
            Merge(merged, patch);
            if (!CheckStyle(c, merged, p + ".style")) return;
            text.Style = merged;
        }

        // ---------------------------------------------------------------- applyTextStyle

        public static void ApplyTextStyle(CommandContext c, JObject a, string p)
        {
            Track track;
            TextItem text = FindText(c, (string)a["id"], p + ".id", out track);
            if (text == null) return;
            string name = (string)a["style"];
            TextStyles.Preset preset = TextStyles.Find(name);
            if (preset == null)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.intent.thereIsNoReadyTextStyle", "'{0}' adlı hazır yazı stili yok.", name), Msg.Concat(Suggest.Hint(name, TextStyles.Names, Msg.T("engine.label.readyStyles", "hazır stiller")), Msg.T("engine.common.seeListTextStyles", " (ayrıntı: listTextStyles)")), p + ".style");
                return;
            }
            // Hazır stil, öğenin stilini TÜMÜYLE değiştirir (önceki gölge/kontur artığı kalmasın). Ayrıntı ayarı için sonra setTextStyle.
            text.Style = (JObject)preset.Style.DeepClone();
            if (preset.Style["highlight"] != null && (text.Words == null || text.Words.Count == 0))
                c.Warnings.Add(Msg.T("engine.text.styleNeedsWordTimingFirstRun", "'{0}' stili kelime zamanı ister: önce {{\"command\":\"splitWords\",\"args\":{{\"id\":\"{1}\",\"mode\":\"even\"}}}} verin.", preset.Name, text.Id));
        }

        // ---------------------------------------------------------------- splitWords

        /// <summary>
        /// Metni boşluklardan kelimelere böler ve öğe süresini kelimelere dağıtır. Sınırlar [0, süre] aralığını kesintisiz doldurur
        /// (toplam süre korunur): "even" = her kelime eşit; "chars" = süre harf sayısıyla orantılı (uzun kelime uzun kalır).
        /// Her kelimeye en az 1 ms ayrılır. Metindeki satır sonları kaybolur (kelimeler tek akıştır; satırları yerleşim kırar).
        /// </summary>
        internal static List<TextWord> SplitWords(string text, long durationMs, string mode)
        {
            string[] parts = (text ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int n = parts.Length;
            var words = new List<TextWord>(n);
            if (n == 0) return words;

            var bounds = new long[n + 1];   // bounds[i] = i. kelimenin başlangıcı, bounds[n] = durationMs
            double total = 0;
            var cum = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                total += mode == "chars" ? parts[i].Length : 1.0;
                cum[i + 1] = total;
            }
            for (int i = 0; i <= n; i++) bounds[i] = (long)Math.Round(durationMs * cum[i] / total, MidpointRounding.AwayFromZero);
            bounds[0] = 0;
            bounds[n] = durationMs;
            // her kelime ≥ 1 ms: soldan ileri it, sonra sağdan geri çek
            for (int i = 1; i <= n; i++) if (bounds[i] < bounds[i - 1] + 1) bounds[i] = bounds[i - 1] + 1;
            if (bounds[n] > durationMs)
            {
                bounds[n] = durationMs;
                for (int i = n - 1; i >= 0; i--) if (bounds[i] > bounds[i + 1] - 1) bounds[i] = bounds[i + 1] - 1;
            }
            for (int i = 0; i < n; i++)
                words.Add(new TextWord { Text = parts[i], StartMs = bounds[i], DurationMs = bounds[i + 1] - bounds[i] });
            return words;
        }

        public static void SplitWordsCommand(CommandContext c, JObject a, string p)
        {
            Track track;
            TextItem text = FindText(c, (string)a["id"], p + ".id", out track);
            if (text == null) return;
            string mode = a["mode"] != null ? (string)a["mode"] : "even";
            int count = (text.Text ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
            if (count == 0)
            {
                c.Err(ErrorCodes.InvalidValue, Msg.T("engine.text.theTextOfIsEmptyThere", "'{0}' yazısının metni boş: bölünecek kelime yok.", text.Id), Msg.T("engine.text.giveATextWithSettextFirst", "önce setText ile bir metin verin"), p + ".id");
                return;
            }
            if (count > text.DurationMs)
            {
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.text.hasWordsButLastsOnlyMs", "'{0}' {1} kelime ama süresi yalnız {2} ms: her kelimeye en az 1 ms gerekir.", text.Id, count, text.DurationMs),
                    Msg.T("engine.text.setDurationmsToAtLeastWith", "setText ile durationMs'i en az {0} yapın", count), p + ".id");
                return;
            }
            text.Words = SplitWords(text.Text, text.DurationMs, mode);
        }

        // ---------------------------------------------------------------- setWord

        public static void SetWord(CommandContext c, JObject a, string p)
        {
            Track track;
            TextItem text = FindText(c, (string)a["id"], p + ".id", out track);
            if (text == null) return;
            if (text.Words == null || text.Words.Count == 0)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.text.textHasNoWordList", "'{0}' yazısının kelime listesi yok.", text.Id), Msg.T("engine.text.firstRunCommandSplitwordsArgsId", "önce {{\"command\":\"splitWords\",\"args\":{{\"id\":\"{0}\",\"mode\":\"even\"}}}} verin", text.Id), p + ".id");
                return;
            }
            int index = (int)CommandContext.Long(a, "index");
            if (index < 0 || index >= text.Words.Count)
            {
                c.Err(ErrorCodes.OutOfRange, Msg.T("engine.text.wordIndexIsInvalidTextHas", "Kelime sırası {0} geçersiz: '{1}' yazısında {2} kelime var.", index, text.Id, text.Words.Count), Msg.T("engine.text.validIndex0", "geçerli sıra: 0..{0}", (text.Words.Count - 1)), p + ".index");
                return;
            }
            if (!a.Properties().Any(x => x.Name != "id" && x.Name != "index"))
            {
                c.Err(ErrorCodes.MissingArg, Msg.T("engine.text.setwordNeedsAtLeastOneOf", "'setWord' için startMs, durationMs, text alanlarından en az biri gerekir."), Msg.T("engine.text.eGIdIndex0Startms", "örn. {{\"id\":\"{0}\",\"index\":0,\"startMs\":120}}", text.Id), p);
                return;
            }
            TextWord w = text.Words[index];
            if (a["startMs"] != null) w.StartMs = CommandContext.Long(a, "startMs");
            if (a["durationMs"] != null) w.DurationMs = CommandContext.Long(a, "durationMs");
            if (a["text"] != null)
            {
                // Kelimenin içindeki boşluk bölünmez boşluk olur: yoksa metin yeniden bölününce iki kelime çıkardı
                string word = string.Join("\u00A0", ((string)a["text"]).Split(WordGaps, StringSplitOptions.RemoveEmptyEntries));
                text.Text = ReplaceWord(text.Text, text.Words, index, word) ?? text.Text;
                w.Text = word;
            }
            CheckWords(c, text, "words");
        }

        private static readonly char[] WordGaps = { ' ', '\t', '\r', '\n' };

        /// <summary>
        /// Ana metindeki index'inci kelimeyi değiştirir; satır sonları ve boşluklar durur. Metin kelime listesiyle aynı değilse (dışarıdan gelen liste)
        /// hangi kelimenin değişeceği bilinemez: null.
        /// </summary>
        private static string ReplaceWord(string text, IList<TextWord> words, int index, string value)
        {
            text = text ?? "";
            var result = new StringBuilder();
            int seen = 0, i = 0;
            while (i < text.Length)
            {
                if (Array.IndexOf(WordGaps, text[i]) >= 0) { result.Append(text[i++]); continue; }
                int from = i;
                while (i < text.Length && Array.IndexOf(WordGaps, text[i]) < 0) i++;
                string token = text.Substring(from, i - from);
                if (seen >= words.Count || token != words[seen].Text) return null;
                result.Append(seen == index ? value : token);
                seen++;
            }
            return seen == words.Count ? result.ToString() : null;
        }

        // ---------------------------------------------------------------- importSrt

        private static readonly Regex TimeLine = new Regex(
            @"^\s*(\d{1,2}):(\d{2}):(\d{2})[,.](\d{1,3})\s*-->\s*(\d{1,2}):(\d{2}):(\d{2})[,.](\d{1,3})", RegexOptions.Compiled);
        private static readonly Regex TagRegex = new Regex(@"</?[a-zA-Z][^>]*>", RegexOptions.Compiled);

        internal sealed class SrtCue
        {
            public int Line;
            public long StartMs, EndMs;
            public string Text;
        }

        private static long ToMs(string h, string m, string s, string frac)
        {
            // kesir kısmı sağdan 0'la tamamlanır: ",5" = 500 ms, ",50" = 500 ms, ",500" = 500 ms (SRT standardı üç hane)
            long f = long.Parse(frac.PadRight(3, '0'), CultureInfo.InvariantCulture);
            return ((long.Parse(h, CultureInfo.InvariantCulture) * 60 + long.Parse(m, CultureInfo.InvariantCulture)) * 60 + long.Parse(s, CultureInfo.InvariantCulture)) * 1000 + f;
        }

        /// <summary>SRT metnini ayrıştırır; bozuk satırda kaç numaralı satır olduğunu söyler. Ok ise cue listesi döner.</summary>
        internal static bool ParseSrt(string content, List<SrtCue> cues, List<EngineError> errs, string path)
        {
            string[] lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int i = 0;
            while (i < lines.Length)
            {
                string raw = lines[i];
                if (raw.Trim().Length == 0) { i++; continue; }
                int cueLine = i + 1;
                // isteğe bağlı sıra numarası satırı
                int dummy;
                if (int.TryParse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out dummy))
                {
                    i++;
                    if (i >= lines.Length) { errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.text.srtLineThereIsNoTime", "SRT satır {0}: sıra numarasından sonra zaman satırı yok.", cueLine), Msg.T("engine.text.expectedFormat000001500", "beklenen biçim: 00:00:01,500 --> 00:00:03,000"), path)); return false; }
                    raw = lines[i];
                }
                Match m = TimeLine.Match(raw);
                if (!m.Success)
                {
                    errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.text.srtLineCouldNotReadThe", "SRT satır {0}: zaman satırı anlaşılamadı: \"{1}\".", (i + 1), Trunc(raw)),
                        Msg.T("engine.text.expectedFormat0000015002", "beklenen biçim: 00:00:01,500 --> 00:00:03,000 (virgül ya da nokta kabul)"), path));
                    return false;
                }
                long start = ToMs(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
                long end = ToMs(m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value);
                if (end <= start)
                {
                    errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.text.srtLineTheEndMsMust", "SRT satır {0}: bitiş ({1} ms) başlangıçtan ({2} ms) sonra olmalı.", (i + 1), end, start), Msg.T("engine.text.fixTheTimeLine", "zaman satırını düzeltin"), path));
                    return false;
                }
                int timeLine = i + 1;
                i++;
                var sb = new StringBuilder();
                while (i < lines.Length && lines[i].Trim().Length > 0)
                {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(lines[i].Trim());
                    i++;
                }
                string text = TagRegex.Replace(sb.ToString(), "").Trim();
                if (text.Length == 0) continue;   // boş altyazı atlanır
                cues.Add(new SrtCue { Line = timeLine, StartMs = start, EndMs = end, Text = text });
                if (cues.Count > MaxSrtItems)
                {
                    errs.Add(new EngineError(ErrorCodes.OutOfRange, Msg.T("engine.text.atMostSubtitlesAreImportedFrom", "SRT dosyasında en çok {0} altyazı içe aktarılır.", MaxSrtItems), Msg.T("engine.text.splitTheFile", "dosyayı bölün"), path));
                    return false;
                }
            }
            if (cues.Count == 0)
            {
                errs.Add(new EngineError(ErrorCodes.InvalidValue, Msg.T("engine.text.theSrtFileHasNoSubtitles", "SRT dosyasında hiç altyazı yok."), Msg.T("engine.text.expectedFormatSequenceNumber0000", "beklenen biçim: sıra numarası, \"00:00:01,500 --> 00:00:03,000\", metin, boş satır"), path));
                return false;
            }
            return true;
        }

        private static string Trunc(string s)
        {
            s = s.Trim();
            return s.Length > 40 ? s.Substring(0, 40) + "…" : s;
        }

        /// <summary>Dosyayı okur: UTF-8 (BOM'lu ya da BOM'suz); UTF-8 değilse Windows-1254'e (Türkçe) düşer ve uyarı verir.</summary>
        internal static string ReadSrtFile(string path, WarningList warnings)
        {
            byte[] bytes = File.ReadAllBytes(path);
            int skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes, skip, bytes.Length - skip);
            }
            catch (DecoderFallbackException)
            {
                warnings.Add(Msg.T("engine.text.srtReadAsWindows1254", "SRT dosyası UTF-8 değil; Windows-1254 (Türkçe) olarak okundu. Harfler bozuksa dosyayı UTF-8 olarak kaydedin."));
                return Encoding.GetEncoding(1254).GetString(bytes);
            }
        }

        public static void ImportSrt(CommandContext c, JObject a, string p)
        {
            string path = (string)a["path"];
            if (!File.Exists(path))
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.text.srtFileNotFound", "SRT dosyası bulunamadı: {0}", path), Msg.T("engine.text.checkThePathAndTheExtension", "yolu ve uzantıyı (.srt) denetleyin"), p + ".path");
                return;
            }
            JObject style = a["style"] as JObject;
            if (style != null && !CheckStyle(c, style, p + ".style")) return;
            string words = a["words"] != null ? (string)a["words"] : null;

            Track track = null;
            if (a["track"] != null)
            {
                track = c.Doc.FindTrack((string)a["track"]);
                if (track == null)
                {
                    c.Err(ErrorCodes.NotFound, Msg.T("engine.text.thereIsNoTrackWithId", "'{0}' kimlikli iz yok.", (string)a["track"]), Suggest.Hint((string)a["track"], c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.TextKind).Select(t => t.Id), Msg.T("engine.label.textTracks", "yazı izleri")), p + ".track");
                    return;
                }
                if (track.Kind != ProjectDocument.TextKind)
                {
                    c.Err(ErrorCodes.InvalidValue, Msg.T("engine.text.textCanOnlyGoOnA", "Yazı yalnız \"text\" türünde bir ize konur; '{0}' {1} izi.", track.Id, track.Kind),
                        Msg.Concat(Suggest.Hint("", c.Doc.Tracks.Where(t => t.Kind == ProjectDocument.TextKind).Select(t => t.Id), Msg.T("engine.label.textTracks", "yazı izleri")), Msg.T("engine.common.orOmitTrackNewTextTrack", " (ya da 'track' vermeyin: yeni yazı izi açılır)")), p + ".track");
                    return;
                }
            }

            string content;
            try { content = ReadSrtFile(path, c.Warnings); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                c.Err(ErrorCodes.NotFound, Msg.T("engine.text.couldNotReadTheSrtFile", "SRT dosyası okunamadı: {0}", ex.Message), Msg.T("engine.text.theFileMayBeOpenIn", "dosya başka bir programda açık olabilir"), p + ".path");
                return;
            }
            var cues = new List<SrtCue>();
            if (!ParseSrt(content, cues, c.Errors, p + ".path")) return;

            // Üst üste binen altyazı: öncekinin bitişi sonrakinin başına kısaltılır (aynı izde öğeler örtüşemez)
            cues.Sort((x, y) => x.StartMs != y.StartMs ? x.StartMs.CompareTo(y.StartMs) : x.Line.CompareTo(y.Line));
            for (int i = 0; i + 1 < cues.Count; i++)
            {
                if (cues[i].EndMs > cues[i + 1].StartMs)
                {
                    if (cues[i + 1].StartMs <= cues[i].StartMs)
                    {
                        c.Err(ErrorCodes.Overlap, Msg.T("engine.text.srtLineTheSubtitleOverlapsThe", "SRT satır {0}: altyazı aynı anda başlayan öncekiyle (satır {1}) çakışıyor.", cues[i + 1].Line, cues[i].Line),
                            Msg.T("engine.text.twoTextsCannotBeOnThe", "aynı izde iki yazı aynı anda olamaz; başlangıçlardan birini kaydırın"), p + ".path");
                        return;
                    }
                    cues[i].EndMs = cues[i + 1].StartMs;
                    c.Warnings.Add(Msg.T("engine.text.srtLineItsEndWasShortened", "SRT satır {0}: sonraki altyazıyla örtüştüğü için bitişi {1} ms'ye kısaltıldı.", cues[i].Line, cues[i].EndMs));
                }
            }

            bool newTrack = track == null;
            if (newTrack)
            {
                track = new Track { Kind = ProjectDocument.TextKind, Id = c.Doc.NextTrackId(ProjectDocument.TextKind) };
                TimelineCommands.InsertTrack(c.Doc, track);
                c.Warnings.Add(Msg.T("engine.text.newTrackCreatedText", "Yeni iz oluşturuldu: '{0}' (text).", track.Id));
            }
            foreach (SrtCue cue in cues)
            {
                long dur = cue.EndMs - cue.StartMs;
                if (!newTrack && !TimelineCommands.CheckFree(c, track, cue.StartMs, dur, null, p + ".track")) return;
                var item = new TextItem { Text = cue.Text, StartMs = cue.StartMs, DurationMs = dur, Id = c.Doc.NextId("tx") };
                if (style != null) item.Style = (JObject)style.DeepClone();
                if (words == "even" && dur >= cue.Text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length)
                    item.Words = SplitWords(cue.Text, dur, "even");
                track.Texts.Add(item);
                c.Created.Add(item.Id);
            }
        }
    }
}
