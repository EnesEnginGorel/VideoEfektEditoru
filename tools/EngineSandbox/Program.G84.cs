using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G84: vuruş birimi ("beat:3.5", "bar:4", "beats:2"). Sentetik tık izleri (120 ve 90 BPM) gerçekten analiz edilir;
    // beklenen anlar analysis.json'daki vuruşlardan hesaplanır (birebir eşitlik aranır).
    internal static partial class Program
    {
        private static string _g84Dir, _g84Wav120, _g84Wav90, _g84Tone;
        private static List<BeatInfo> _g84Beats, _g84Beats90;

        private static void T_G84()
        {
            _g84Dir = Path.Combine(_outDir, "G84");
            Directory.CreateDirectory(_g84Dir);
            _g84Wav120 = Path.Combine(_g84Dir, "muzik120.wav");
            _g84Wav90 = Path.Combine(_g84Dir, "muzik90.wav");
            _g84Tone = Path.Combine(_g84Dir, "ton.wav");
            G45WriteWav(_g84Wav120, G84Clicks(120, 20));
            G45WriteWav(_g84Wav90, G84Clicks(90, 20));
            G45WriteWav(_g84Tone, G45Tone(6, -14));
            bool cached;
            _g84Beats = AnalysisCache.GetOrCompute(_g84Wav120, false, true, out cached).Beats;
            _g84Beats90 = AnalysisCache.GetOrCompute(_g84Wav90, false, true, out cached).Beats;
            AnalysisCache.GetOrCompute(_g84Tone, false, true, out cached);

            G84_Instants();
            G84_ClipPlacement();
            G84_TwoMusics();
            G84_Errors();
            G84_Durations();
            G84_LocalTimes();
            G84_BatchAndHistory();
            G84_Schema();
        }

        /// <summary>G45Clicks ile aynı tık, ama ilk tık 0 ms'de. Analizci tam 0'daki tıkı bulmayabilir: "vuruş 0" ilk BULUNAN vuruştur.</summary>
        private static float[] G84Clicks(double bpm, double seconds)
        {
            var x = new float[(int)(seconds * 48000)];
            uint s = 12345;
            double period = 60000.0 / bpm;
            for (double t = 0; t < seconds * 1000 - 100; t += period)
            {
                int start = (int)Math.Round(t * 48.0);
                for (int i = 0; i < 480 && start + i < x.Length; i++)
                {
                    s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                    x[start + i] += (float)(0.5 * (s / 2147483648.0 - 1.0) * (1.0 - i / 480.0));
                }
            }
            return x;
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>Komut çalışmalı; değilse test durur (kurulum adımları).</summary>
        private static CommandResult G84Ok(EditorSession s, string command, string argsJson)
        {
            CommandResult r = s.Execute(command, JObject.Parse(argsJson));
            if (!r.Ok) throw new InvalidOperationException(command + " " + argsJson + ": " + r.Errors[0]);
            return r;
        }

        /// <summary>Müzik medyasını havuza ekler ve klip olarak koyar; klip kimliği döner.</summary>
        private static string G84Music(EditorSession s, string wav, long startMs, string extra = "")
        {
            MediaRef m = s.Document.MediaPool.FirstOrDefault(x => x.Path == wav);
            if (m == null)
            {
                CommandResult am = s.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 20000 });
                if (!am.Ok) throw new InvalidOperationException("addMedia: " + am.Errors[0]);
                m = s.Document.MediaPool.First(x => x.Path == wav);
            }
            return G84Ok(s, "addClip", "{\"media\":\"" + m.Id + "\",\"startMs\":" + startMs + extra + "}").CreatedIds[0];
        }

        private static EditorSession G84Project()
        {
            EditorSession s = G45Videoless(40000);
            G84Music(s, _g84Wav120, 0);
            return s;
        }

        /// <summary>beat:n → addMarker ile çevrilen an (işaret eklenir ve geri alınır).</summary>
        private static long G84At(EditorSession s, string beat)
        {
            CommandResult r = G84Ok(s, "addMarker", "{\"atMs\":\"" + beat + "\"}");
            long at = s.Document.FindMarker(r.CreatedIds[0]).AtMs;
            s.Undo();
            return at;
        }

        private static long G84Round(double v) { return (long)Math.Round(v, MidpointRounding.AwayFromZero); }

        /// <summary>Hata beklenen komut: kod + ileti/ipucunda geçmesi gereken metin; belge değişmez.</summary>
        private static void G84Error(EditorSession s, string label, string command, string argsJson, string code, params string[] contains)
        {
            string before = s.Document.ToJson();
            CommandResult r = s.Execute(command, JObject.Parse(argsJson));
            string text = r.Ok ? "komut başarılı oldu" : r.Errors[0].Code + " | " + r.Errors[0].Message + " | " + r.Errors[0].Hint;
            Check(label, !r.Ok && r.Errors[0].Code == code && contains.All(c => text.Contains(c)) && s.Document.ToJson() == before, text);
        }

        // ---------------------------------------------------------------- an: beat / bar

        private static void G84_Instants()
        {
            Section("G84-1 beat:n / bar:n → analizdeki vuruşlar");
            Check("G84 kurulum: 120 BPM tık izinde en az 30 vuruş, ilk vuruş ilk 500 ms içinde", _g84Beats.Count >= 30 && _g84Beats[0].AtMs <= 540,
                _g84Beats.Count + " vuruş, ilk " + (_g84Beats.Count > 0 ? _g84Beats[0].AtMs.ToString() : "-"));
            EditorSession s = G84Project();
            long b4 = G84At(s, "beat:4");
            Check("G84 beat:4 = analizdeki 5. vuruş (birebir) ≈ ilk vuruş + 2000 ms", b4 == _g84Beats[4].AtMs && Math.Abs(b4 - _g84Beats[0].AtMs - 2000) <= 40, b4 + " / " + _g84Beats[4].AtMs);
            EditorSession zero = G45Videoless(40000);
            G84Music(zero, _g84Wav120, 0, ",\"inMs\":" + _g84Beats[0].AtMs);
            Check("G84 ilk vuruşu 0'a oturan klipte 120 BPM beat:4 = 2000 ms", G84At(zero, "beat:0") == 0 && Math.Abs(G84At(zero, "beat:4") - 2000) <= 40, G84At(zero, "beat:4").ToString());
            Check("G84 beat:0 = ilk bulunan vuruş", G84At(s, "beat:0") == _g84Beats[0].AtMs);
            long mid = G84At(s, "beat:3.5");
            Check("G84 beat:3.5 = 3. ile 4. vuruşun ortası", mid == G84Round(_g84Beats[3].AtMs + 0.5 * (_g84Beats[4].AtMs - _g84Beats[3].AtMs)) && mid > _g84Beats[3].AtMs && mid < _g84Beats[4].AtMs, mid.ToString());
            Check("G84 boşluk ve büyük harf hoş görülür (\" Beat : 4 \")", G84At(s, " Beat : 4 ") == b4);
            List<BeatInfo> downs = _g84Beats.Where(b => b.Downbeat).ToList();
            Check("G84 bar:2 = 3. ölçü başı (downbeat)", downs.Count > 3 && G84At(s, "bar:2") == downs[2].AtMs && G84At(s, "bar:0") == downs[0].AtMs,
                string.Join(",", downs.Take(4).Select(b => b.AtMs)));
            int last = _g84Beats.Count - 1;
            Check("G84 son vuruş kabul: beat:" + last, G84At(s, "beat:" + last) == _g84Beats[last].AtMs);

            CommandResult r = G84Ok(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":\"beat:4\"}");
            EffectItem fx = s.Document.FindItem(r.CreatedIds[0]);
            Check("G84 addEffect startMs beat:4 → belgede tamsayı ms", fx.StartMs == _g84Beats[4].AtMs);
            Check("G84 belgede vuruş metni yok, startMs tamsayı", !s.Document.ToJson().Contains("beat") && JObject.Parse(s.Document.ToJson()).SelectTokens("$..startMs").All(t => t.Type == JTokenType.Integer));
            string clipId = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            G84Ok(s, "moveClip", "{\"id\":\"" + clipId + "\",\"startMs\":700}");
            Check("G84 müzik sonradan kayınca öğe kaymaz (ms yazıldı)", s.Document.FindItem(fx.Id).StartMs == _g84Beats[4].AtMs && G84At(s, "beat:4") == _g84Beats[4].AtMs + 700);
        }

        // ---------------------------------------------------------------- klibin yeri, kırpma, hız

        private static void G84_ClipPlacement()
        {
            Section("G84-2 klibin yeri, kırpması, hızı");
            EditorSession s = G45Videoless(40000);
            G84Music(s, _g84Wav120, 5000, ",\"inMs\":2200,\"outMs\":12000");
            List<BeatInfo> inside = _g84Beats.Where(b => b.AtMs >= 2200 && b.AtMs <= 12000).ToList();
            Check("G84 kaydırılmış+kırpılmış klip: beat:0 = duyulan ilk vuruş (5000 + b − 2200)", G84At(s, "beat:0") == 5000 + inside[0].AtMs - 2200 && G84At(s, "beat:3") == 5000 + inside[3].AtMs - 2200);
            G84Error(s, "bilerek-boz: kırpılan kısmın ötesi sayılmaz (beat:" + inside.Count + " hata)", "addMarker", "{\"atMs\":\"beat:" + inside.Count + "\"}", ErrorCodes.OutOfRange, "beat:" + (inside.Count - 1));

            EditorSession s2 = G45Videoless(40000);
            string cl = G84Music(s2, _g84Wav120, 1000);
            G84Ok(s2, "setClip", "{\"id\":\"" + cl + "\",\"speed\":2}");
            Check("G84 2× hızlı klip: beat:4 = 1000 + b4/2", G84At(s2, "beat:4") == 1000 + (long)Math.Round(_g84Beats[4].AtMs / 2.0), G84At(s2, "beat:4").ToString());

            EditorSession s3 = G84Project();
            long six = _g84Beats[6].AtMs;
            G84Ok(s3, "splitAt", "{\"id\":\"cl_1\",\"atMs\":\"beat:4\"}");
            Check("G84 müzik tam vuruşta bölününce numaralar kaymaz (beat:6 aynı)", G84At(s3, "beat:6") == six, G84At(s3, "beat:6") + " / " + six);
        }

        // ---------------------------------------------------------------- iki müzik, analiz yok

        private static void G84_TwoMusics()
        {
            Section("G84-3 birden çok müzik / analiz yok");
            EditorSession s = G84Project();
            string second = G84Music(s, _g84Wav90, 0);
            G84Error(s, "G84 iki müzik: hangisi belirsiz → hata + klip listesi", "addMarker", "{\"atMs\":\"beat:3\"}", ErrorCodes.InvalidValue, "cl_1", second, "beat:3@cl_1", "BPM");
            Check("G84 beat:3@cl_2 = 90 BPM müziğin vuruşu", G84At(s, "beat:3@" + second) == _g84Beats90[3].AtMs && G84At(s, "beat:3@cl_1") == _g84Beats[3].AtMs);
            G84Error(s, "bilerek-boz: olmayan klip @cl_9", "addMarker", "{\"atMs\":\"beat:3@cl_9\"}", ErrorCodes.NotFound, "cl_1");

            EditorSession s2 = G84Project();
            G84Music(s2, _g84Tone, 0);
            Check("G84 vuruşu olmayan ikinci ses (düz ton) belirsizlik yaratmaz", G84At(s2, "beat:3") == _g84Beats[3].AtMs);

            string raw = Path.Combine(_g84Dir, "analizsiz.wav");
            G45WriteWav(raw, G84Clicks(120, 4));
            EditorSession s3 = G45Videoless(20000);
            G84Music(s3, raw, 0, ",\"outMs\":4000");
            G84Error(s3, "G84 analiz yok → ANALYSIS_MISSING + 'önce analiz edin'", "addMarker", "{\"atMs\":\"beat:1\"}", AnalysisAccess.MissingCode, "analiz");
            Check("bilerek-boz: komut içinde analiz çalıştırılmadı (sidecar oluşmadı)", !File.Exists(MediaAnalysis.SidecarPath(raw)));
            G84Error(G45Videoless(20000), "G84 müzik yokken beat → anlaşılır hata", "addMarker", "{\"atMs\":\"beat:1\"}", AnalysisAccess.MissingCode, "müzik");

            EditorSession s4 = G84Project();
            G84Ok(s4, "setTrack", "{\"id\":\"" + s4.Document.Tracks.First(t => t.Clips.Count > 0).Id + "\",\"muted\":true}");
            G84Error(s4, "bilerek-boz: sessiz izdeki müzik sayılmaz", "addMarker", "{\"atMs\":\"beat:1\"}", ErrorCodes.InvalidValue, "sesi açık");
        }

        // ---------------------------------------------------------------- yazım ve sınır hataları

        private static void G84_Errors()
        {
            Section("G84-4 yazım ve sınır hataları");
            EditorSession s = G84Project();
            int last = _g84Beats.Count - 1;
            G84Error(s, "G84 beat:-1 hata", "addMarker", "{\"atMs\":\"beat:-1\"}", ErrorCodes.OutOfRange, "negatif", "beat:0");
            G84Error(s, "G84 son vuruştan sonrası hata (uydurma yok)", "addMarker", "{\"atMs\":\"beat:" + last + ".5\"}", ErrorCodes.OutOfRange, "beat:" + last);
            G84Error(s, "bilerek-boz: beat:5000 sınır dışı", "addMarker", "{\"atMs\":\"beat:5000\"}", ErrorCodes.OutOfRange, "beat:0..beat:" + last);
            G84Error(s, "bilerek-boz: bar:500 sınır dışı", "addMarker", "{\"atMs\":\"bar:500\"}", ErrorCodes.OutOfRange, "bar:0..bar:");
            G84Error(s, "G84 \"bead:3\" → öneri beat:3", "addMarker", "{\"atMs\":\"bead:3\"}", ErrorCodes.InvalidValue, "bunu mu demek istediniz", "\"beat:3\"");
            G84Error(s, "G84 an yerine beats: hata", "addMarker", "{\"atMs\":\"beats:2\"}", ErrorCodes.InvalidValue, "beat:n");
            G84Error(s, "G84 süre yerine beat: hata", "addText", "{\"text\":\"a\",\"startMs\":0,\"durationMs\":\"beat:2\"}", ErrorCodes.InvalidValue, "\"beats:2\"");
            G84Error(s, "G84 bar:1.5 hata", "addMarker", "{\"atMs\":\"bar:1.5\"}", ErrorCodes.InvalidValue, "tam sayı");
            G84Error(s, "bilerek-boz: \"beat:\" sayısız", "addMarker", "{\"atMs\":\"beat:\"}", ErrorCodes.InvalidValue, "sayı");
            G84Error(s, "bilerek-boz: \"beat\" iki noktasız", "addMarker", "{\"atMs\":\"beat3\"}", ErrorCodes.InvalidValue, "beat:3.5");
            G84Error(s, "bilerek-boz: düz metin \"3000\" eskisi gibi tür hatası", "addMarker", "{\"atMs\":\"3000\"}", ErrorCodes.BadType, "tamsayı");
            G84Error(s, "G84 kaynak zamanı kabul etmez (addClip.inMs)", "addClip", "{\"media\":\"md_1\",\"startMs\":30000,\"inMs\":\"beat:2\"}", ErrorCodes.InvalidValue, "kaynak");
            G84Error(s, "G84 vuruş başına uygulanan değer kabul etmez (placeOnBeats.offsetMs)", "placeOnBeats", "{\"effect\":\"flash\",\"offsetMs\":\"beats:1\"}", ErrorCodes.InvalidValue, "her vuruşa");

            CultureInfo old = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
                long mid = G84At(s, "beat:3.5");
                Check("G84 Türkçe kültürde \"beat:3.5\" = 3,5. vuruş (35. değil)", mid == G84Round(_g84Beats[3].AtMs + 0.5 * (_g84Beats[4].AtMs - _g84Beats[3].AtMs)), mid.ToString());
                Check("G84 Türkçe kültürde \"BEAT:4\"", G84At(s, "BEAT:4") == _g84Beats[4].AtMs);
                G84Error(s, "G84 Türkçe kültürde \"beat:3,5\" → nokta önerisi", "addMarker", "{\"atMs\":\"beat:3,5\"}", ErrorCodes.InvalidValue, "beat:3.5");
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        // ---------------------------------------------------------------- süre: beats:n

        private static void G84_Durations()
        {
            Section("G84-5 beats:n süreleri");
            EditorSession s = G84Project();
            long b4 = _g84Beats[4].AtMs, len = _g84Beats[5].AtMs - _g84Beats[4].AtMs;   // 4. vuruşta başlayan yerel aralık ≈ 500

            CommandResult r = G84Ok(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":\"beat:4\",\"durationMs\":\"beats:2\"}");
            EffectItem fx = s.Document.FindItem(r.CreatedIds[0]);
            Check("G84 addEffect durationMs beats:2 = yerel aralık × 2", fx.Envelope.TotalMs == 2 * len && Math.Abs(len - 500) <= 30, fx.Envelope.TotalMs + " / " + len);
            r = G84Ok(s, "addEffect", "{\"effect\":\"flash\",\"startMs\":\"beat:4\",\"envelope\":{\"attackMs\":\"beats:0.5\",\"holdMs\":\"beats:1\",\"decayMs\":\"beats:0.25\"}}");
            fx = s.Document.FindItem(r.CreatedIds[0]);
            Check("G84 zarf beats: (attack/hold/decay)", fx.Envelope.AttackMs == G84Round(len * 0.5) && fx.Envelope.HoldMs == len && fx.Envelope.DecayMs == G84Round(len * 0.25));
            G84Ok(s, "setItem", "{\"id\":\"" + fx.Id + "\",\"durationMs\":\"beats:3\"}");
            Check("G84 setItem durationMs beats:3: startMs verilmeyince öğenin kendi başlangıcı", s.Document.FindItem(fx.Id).Envelope.TotalMs == 3 * len);

            r = G84Ok(s, "addText", "{\"text\":\"bir iki\",\"startMs\":\"beat:4\",\"durationMs\":\"beats:4\"}");
            string tx = r.CreatedIds[0];
            Check("G84 addText startMs+durationMs vuruşla", s.Document.FindText(tx).StartMs == b4 && s.Document.FindText(tx).DurationMs == 4 * len);
            G84Ok(s, "setText", "{\"id\":\"" + tx + "\",\"durationMs\":\"beats:2\"}");
            Check("G84 setText durationMs beats:2 (yazının başına göre)", s.Document.FindText(tx).DurationMs == 2 * len);

            G84Ok(s, "setClip", "{\"id\":\"cl_1\",\"fadeInMs\":\"beats:2\",\"fadeOutMs\":\"beats:4\"}");
            ClipItem music = s.Document.FindClip("cl_1");
            Check("G84 setClip fadeInMs/fadeOutMs beats: (klip başı ve sonu; sonda son aralık)", Math.Abs(music.FadeInMs - 1000) <= 60 && Math.Abs(music.FadeOutMs - 2000) <= 120, music.FadeInMs + "/" + music.FadeOutMs);

            r = G84Ok(s, "placePack", "{\"atMs\":\"beat:4\",\"items\":[{\"effect\":\"flash\",\"offsetMs\":0},{\"effect\":\"shake\",\"offsetMs\":\"beats:1\",\"envelope\":{\"attackMs\":\"beats:1\"}}]}");
            EffectItem second = s.Document.FindItem(r.CreatedIds[1]);
            Check("G84 placePack offsetMs/zarf beats:", second.StartMs == b4 + len && second.Envelope.AttackMs == _g84Beats[6].AtMs - _g84Beats[5].AtMs, second.StartMs + " " + second.Envelope.AttackMs);

            r = G84Ok(s, "addSfx", "{\"kind\":\"riser\",\"atMs\":\"beat:8\",\"params\":{\"durationMs\":\"beats:4\"}}");
            ClipItem sfx = s.Document.FindClip(r.CreatedIds.First(id => id.StartsWith("cl_", StringComparison.Ordinal)));
            Check("G84 addSfx atMs beat: + params.durationMs beats:", sfx.StartMs == _g84Beats[8].AtMs && Math.Abs(Timeline.ClipLengthMs(sfx) - 4 * len) <= 40, sfx.StartMs + " " + Timeline.ClipLengthMs(sfx));

            r = G84Ok(s, "addGenerator", "{\"generator\":\"gradient\",\"startMs\":\"beat:4\",\"durationMs\":\"beats:4\"}");
            Check("G84 addGenerator vuruşla", s.Document.Tracks.SelectMany(t => t.Clips).Any(c => c.IsGenerator && c.StartMs == b4 && c.DurationMs == 4 * len));
            G84Error(s, "G84 startMs yokken beats: → hangi an belirsiz", "addGenerator", "{\"generator\":\"gradient\",\"durationMs\":\"beats:4\"}", ErrorCodes.InvalidValue, "belli değil", "startMs");
            G84Error(s, "bilerek-boz: müziğin çok dışında bir anda beats: ölçülemez", "addText", "{\"text\":\"a\",\"startMs\":35000,\"durationMs\":\"beats:1\"}", ErrorCodes.OutOfRange, "vuruşu yok");
            G84Error(s, "bilerek-boz: beats:0 süre şema alt sınırına takılır", "addText", "{\"text\":\"a\",\"startMs\":0,\"durationMs\":\"beats:0\"}", ErrorCodes.OutOfRange, "durationMs");
        }

        // ---------------------------------------------------------------- öğeye göre zamanlar

        private static void G84_LocalTimes()
        {
            Section("G84-6 öğenin/klibin başına göre zamanlar");
            EditorSession s = G84Project();
            string img = G45ImageClip(s, 1200, 6000);
            CommandResult r = G84Ok(s, "addEffect", "{\"effect\":\"flash\",\"clip\":\"" + img + "\",\"startMs\":\"beat:4\"}");
            string fx = r.CreatedIds[0];
            Check("G84 klip efekti: beat:4 klibin başına göre yazılır (b4 − 1200)", s.Document.FindItem(fx).StartMs == _g84Beats[4].AtMs - 1200);
            G84Error(s, "bilerek-boz: klip başlamadan önceki vuruş", "addEffect", "{\"effect\":\"flash\",\"clip\":\"" + img + "\",\"startMs\":\"beat:1\"}", ErrorCodes.OutOfRange, "başından");

            G84Ok(s, "setKeyframe", "{\"id\":\"" + fx + "\",\"path\":\"intensity\",\"tMs\":\"beat:5\",\"v\":0.4}");
            Check("G84 setKeyframe tMs: öğe başına göre (klip + efekt başlangıcı düşülür)", s.Document.FindItem(fx).Animations["intensity"][0].TMs == _g84Beats[5].AtMs - _g84Beats[4].AtMs);
            G84Ok(s, "moveKeyframe", "{\"id\":\"" + fx + "\",\"fromMs\":\"beat:5\",\"toMs\":\"beat:5.5\"}");
            long half = G84Round(_g84Beats[5].AtMs + 0.5 * (_g84Beats[6].AtMs - _g84Beats[5].AtMs));
            Check("G84 moveKeyframe fromMs/toMs vuruşla", s.Document.FindItem(fx).Animations["intensity"][0].TMs == half - _g84Beats[4].AtMs);
            G84Ok(s, "removeKeyframe", "{\"id\":\"" + fx + "\",\"path\":\"intensity\",\"tMs\":\"beat:5.5\"}");
            Check("G84 removeKeyframe tMs vuruşla", !s.Document.FindItem(fx).Animations.ContainsKey("intensity"));
            G84Ok(s, "setKeyframe", "{\"id\":\"camera\",\"path\":\"zoom\",\"tMs\":\"beat:6\",\"v\":1.2}");
            Check("G84 kamera anahtarı proje zamanında", s.Document.Camera.Animations["zoom"][0].TMs == _g84Beats[6].AtMs);
            G84Error(s, "bilerek-boz: olmayan öğede vuruşlu keyframe", "setKeyframe", "{\"id\":\"fx_99\",\"path\":\"intensity\",\"tMs\":\"beat:5\",\"v\":1}", ErrorCodes.NotFound, fx);

            string tx = G84Ok(s, "addText", "{\"text\":\"bir iki\",\"startMs\":\"beat:2\",\"durationMs\":\"beats:8\"}").CreatedIds[0];
            G84Ok(s, "splitWords", "{\"id\":\"" + tx + "\"}");
            G84Ok(s, "setWord", "{\"id\":\"" + tx + "\",\"index\":1,\"startMs\":\"beat:6\",\"durationMs\":\"beats:1\"}");
            TextWord w = s.Document.FindText(tx).Words[1];
            Check("G84 setWord startMs yazıya göre + durationMs beats:", w.StartMs == _g84Beats[6].AtMs - _g84Beats[2].AtMs && w.DurationMs == _g84Beats[7].AtMs - _g84Beats[6].AtMs, w.StartMs + " " + w.DurationMs);

            G84Ok(s, "placeOnBeats", "{\"effect\":\"shake\",\"fromMs\":\"beat:10\",\"toMs\":\"beat:13\",\"offsetMs\":0}");
            List<long> placed = s.Document.AllItems().Where(i => i.Effect == "shake").Select(i => i.StartMs).OrderBy(x => x).ToList();
            Check("G84 placeOnBeats fromMs/toMs vuruşla: 10..13. vuruşlar", placed.Count == 4 && placed.First() == _g84Beats[10].AtMs && placed.Last() == _g84Beats[13].AtMs, string.Join(",", placed));
        }

        // ---------------------------------------------------------------- batch, geri al, geçmiş, sayısal aynılık

        private static void G84_BatchAndHistory()
        {
            Section("G84-7 batch, geri al, geçmiş metni, sayısal kullanım");
            EditorSession s = G45Videoless(40000);
            string before = s.Document.ToJson();
            // Müzik aynı Batch'te ekleniyor: sonraki komutlar onun vuruşlarını görür
            CommandResult r = s.Execute("[{\"command\":\"addMedia\",\"as\":\"m\",\"args\":{\"path\":" + JToken.FromObject(_g84Wav120).ToString(Newtonsoft.Json.Formatting.None) + ",\"kind\":\"audio\",\"durationMs\":20000}},"
                + "{\"command\":\"addClip\",\"args\":{\"media\":\"$m\",\"startMs\":1000}},"
                + "{\"command\":\"addEffect\",\"args\":{\"effect\":\"flash\",\"startMs\":\"beat:4\"}},"
                + "{\"command\":\"addText\",\"args\":{\"text\":\"a\",\"startMs\":\"bar:1\",\"durationMs\":\"beats:2\"}}]");
            Check("G84 Batch: müzik + vuruşlu komutlar birlikte çalışır", r.Ok && s.Document.AllItems().First().StartMs == _g84Beats[4].AtMs + 1000, r.Ok ? "" : r.Errors[0].ToString());
            HistoryEntry h = s.History.Last();
            Check("G84 batch geçmiş metni vuruşu söyler", h.Summary.Contains("vuruş 4") && h.Summary.Contains("ölçü 1") && h.Summary.Contains("2 vuruş") && h.Summary.Contains(" sn"), h.Summary);
            Check("G84 batch belgesinde yalnız tamsayı ms", !s.Document.ToJson().Contains("beat:") && !s.Document.ToJson().Contains("beats:") && !s.Document.ToJson().Contains("bar:"));
            s.Undo();
            Check("G84 batch tek geri al adımı", s.Document.ToJson() == before);
            Check("G84 yinele aynı belgeyi getirir", s.Redo() && s.Document.AllItems().First().StartMs == _g84Beats[4].AtMs + 1000);

            EditorSession s2 = G84Project();
            string before2 = s2.Document.ToJson();
            r = s2.Execute("[{\"command\":\"addMarker\",\"args\":{\"atMs\":\"beat:2\"}},{\"command\":\"addMarker\",\"args\":{\"atMs\":\"beat:999\"}}]");
            Check("bilerek-boz: Batch'te tek hatalı vuruş → hiçbiri uygulanmaz, hata yolu batch[1]", !r.Ok && s2.Document.ToJson() == before2 && r.Errors[0].Path.StartsWith("batch[1].args.atMs", StringComparison.Ordinal), r.Ok ? "" : r.Errors[0].Path);

            G84Ok(s2, "addEffect", "{\"effect\":\"flash\",\"startMs\":\"beat:4\"}");
            string sec = (_g84Beats[4].AtMs / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture).Replace('.', ',');
            Check("G84 geçmiş: \"flash " + sec + " sn'de · vuruş 4\"", s2.History.Last().Summary == "flash " + sec + " sn'de · vuruş 4", s2.History.Last().Summary);
            G84Ok(s2, "setKeyframe", "{\"id\":\"camera\",\"path\":\"zoom\",\"tMs\":\"beat:4\",\"v\":1.1}");
            Check("G84 geçmiş: özette saniye yoksa eklenir (\"… " + sec + " sn · vuruş 4\")", s2.History.Last().Summary.Contains(sec + " sn · vuruş 4"), s2.History.Last().Summary);

            // Sayısal kullanım: vuruşla yazılan ile aynı ms sayıyla yazılan bayt bayt aynı
            EditorSession viaBeat = G84Project(), viaMs = G84Project();
            G84Ok(viaBeat, "addEffect", "{\"effect\":\"shake\",\"startMs\":\"beat:6\",\"durationMs\":\"beats:2\"}");
            G84Ok(viaMs, "addEffect", "{\"effect\":\"shake\",\"startMs\":" + _g84Beats[6].AtMs + ",\"durationMs\":" + 2 * (_g84Beats[7].AtMs - _g84Beats[6].AtMs) + "}");
            Check("G84 vuruşla ve sayıyla yazılan belge bayt bayt aynı", viaBeat.Document.ToJson() == viaMs.Document.ToJson());
            var args = new JObject { ["atMs"] = "beat:2" };
            G84Ok(viaBeat, "addMarker", args.ToString(Newtonsoft.Json.Formatting.None));
            viaBeat.Execute("addMarker", args);
            Check("G84 çağıranın argüman nesnesi değiştirilmez", args["atMs"].Type == JTokenType.String);
        }

        // ---------------------------------------------------------------- yayınlanan şema

        private static void G84_Schema()
        {
            Section("G84-8 komut şeması");
            JArray all = JArray.Parse(CommandRegistry.ToJson());
            Func<string, JToken> props = name => all.First(c => (string)c["name"] == name)["argsSchema"]["properties"];
            Check("G84 şema: addEffect.startMs integer|string ve \"beat:3.5\" anlatılır", props("addEffect")["startMs"]["type"] is JArray && ((string)props("addEffect")["startMs"]["description"]).Contains("beat:3.5"));
            Check("G84 şema: durationMs ve items[].offsetMs \"beats:2\" anlatır", ((string)props("addEffect")["durationMs"]["description"]).Contains("beats:2")
                && ((string)props("placePack")["items"]["items"]["properties"]["offsetMs"]["description"]).Contains("beats:2"));
            Check("G84 şema: serbest nesneler de not alır (addSfx.params, addText.words)", ((string)props("addSfx")["params"]["description"]).Contains("beats:2")
                && ((string)props("addText")["words"]["description"]).Contains("beat:3.5"));
            Check("bilerek-boz: kaynak zamanı alanları değişmedi (addClip.inMs integer)", (string)props("addClip")["inMs"]["type"] == "integer" && !((string)props("addClip")["inMs"]["description"]).Contains("beat"));
            CommandInfo add = CommandRegistry.All.First(c => c.Name == "addEffect");
            Check("G84 iç şema değişmedi (doğrulama tamsayı görür)", (string)add.ArgsSchema["properties"]["startMs"]["type"] == "integer");
            Check("G84 ToJson iki kez aynı (süsleme birikmez)", CommandRegistry.ToJson() == CommandRegistry.ToJson());
        }
    }
}
