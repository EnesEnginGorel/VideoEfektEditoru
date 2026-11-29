using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Modulation;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G60: modülatör — model/JSON gidiş-dönüş, doğrulama hataları, dört kaynağın sayısal hedefleri, every/accentsOnly, analiz yok uyarısı,
    // belirlenimlilik, hız. Her grupta en az bir "bilerek-boz:" kontrolü vardır.
    internal static partial class Program
    {
        private static string _g60Dir;

        private static void T_G60()
        {
            _g60Dir = Path.Combine(_outDir, "G60");
            Directory.CreateDirectory(_g60Dir);
            G60_ModelAndJson();
            G60_Commands();
            G60_Validation();
            G60_Beat();
            G60_Level();
            G60_LfoNoise();
            G60_MissingAnalysis();
            G60_TimeMapping();
            G60_DeterminismAndSpeed();
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>Tık izi; accentEvery &gt; 0 ise her accentEvery'inci tık güçlü (1,0), ötekiler zayıf (0,3). İlk tık 300 ms.</summary>
        private static float[] G60Clicks(double bpm, double seconds, int accentEvery)
        {
            var x = new float[(int)(seconds * 48000)];
            uint s = 4242;
            double period = 60000.0 / bpm;
            int n = 0;
            for (double t = 300; t < seconds * 1000 - 100; t += period, n++)
            {
                double amp = accentEvery > 0 ? (n % accentEvery == 0 ? 1.0 : 0.3) : 0.5;
                int start = (int)Math.Round(t * 48.0);
                for (int i = 0; i < 480 && start + i < x.Length; i++)
                {
                    s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                    x[start + i] += (float)(amp * 0.7 * (s / 2147483648.0 - 1.0) * (1.0 - i / 480.0));
                }
            }
            return x;
        }

        /// <summary>İki bölümlü sinüs: ilk yarı lowHz, ikinci yarı highHz (örnek başına evre sürekliliği önemsiz).</summary>
        private static float[] G60TwoTones(double secondsEach, double lowHz, double highHz)
        {
            int half = (int)(secondsEach * 48000);
            var x = new float[half * 2];
            for (int i = 0; i < half; i++) x[i] = (float)(0.5 * Math.Sin(2 * Math.PI * lowHz * i / 48000.0));
            for (int i = 0; i < half; i++) x[half + i] = (float)(0.5 * Math.Sin(2 * Math.PI * highHz * i / 48000.0));
            return x;
        }

        private static string G60Wav(string name, float[] mono)
        {
            string path = Path.Combine(_g60Dir, name);
            G45WriteWav(path, mono);
            return path;
        }

        /// <summary>Müzikli oturum: 20 sn videosuz proje + ses klibi (audioStartMs'te) + shake efekti (fx_1, projenin sonuna kadar). Analiz önbelleğe yazılır.</summary>
        private static EditorSession G60Session(string wav, long audioStartMs = 0, long audioDurationMs = 20000)
        {
            AnalysisCache.GetOrCompute(wav, false, true, out bool _);   // analysis.json yazılır (render'da hesaplanmaz, yalnız okunur)
            EditorSession s = G45Videoless(20000);
            CommandResult am = s.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = audioDurationMs });
            if (!am.Ok) throw new InvalidOperationException("addMedia: " + am.Errors[0]);
            CommandResult ac = s.Execute("addClip", new JObject { ["media"] = s.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind).Id, ["startMs"] = audioStartMs });
            if (!ac.Ok) throw new InvalidOperationException("addClip: " + ac.Errors[0]);
            CommandResult fx = s.Execute("addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 0, ["untilEnd"] = true });
            if (!fx.Ok) throw new InvalidOperationException("addEffect: " + fx.Errors[0]);
            return s;
        }

        private static CommandResult G60Set(EditorSession s, string id, string target, string source, double amount, JObject sub = null)
        {
            var a = new JObject { ["id"] = id, ["target"] = target, ["source"] = source, ["amount"] = amount };
            if (sub != null) a[source] = sub;
            return s.Execute("setModulator", a);
        }

        private static string G60Ms(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        // ---------------------------------------------------------------- 1) Model + JSON

        private static void G60_ModelAndJson()
        {
            Section("G60-1 model: modulators JSON gidiş-dönüş, eski belge değişmez");
            EditorSession s = G45Videoless(8000);
            G45ImageClip(s, 0, 4000);
            G45Effect(s, "shake", 0);
            string clipId = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            string fxId = s.Document.AllItems().First().Id;
            s.Execute("addText", new JObject { ["text"] = "Merhaba", ["startMs"] = 0, ["durationMs"] = 2000 });
            string textId = s.Document.Tracks.SelectMany(t => t.Texts).First().Id;
            string before = s.Document.ToJson();
            Check("G60 modülatörsüz belge: JSON'da 'modulators' anahtarı yok (eski projeler bayt bayt aynı)", !before.Contains("modulators"));

            Check("G60 efekt: params.amplitude ← beat", G60Set(s, fxId, "params.amplitude", "beat", 18, new JObject { ["decayMs"] = 180, ["curve"] = "outQuad", ["every"] = 1, ["accentsOnly"] = false }).Ok);
            Check("G60 klip: scale ← level(bass) (kısa ad 'scale' → transform.scale)", G60Set(s, clipId, "scale", "level", 0.06, new JObject { ["band"] = "bass", ["smoothMs"] = 60 }).Ok);
            Check("G60 efekt: params.frequency ← lfo", G60Set(s, fxId, "params.frequency", "lfo", 12, new JObject { ["hz"] = 0.5, ["shape"] = "sine", ["phase"] = 0 }).Ok);
            Check("G60 efekt: intensity ← noise", G60Set(s, fxId, "intensity", "noise", 0.3, new JObject { ["hz"] = 4, ["seed"] = 7 }).Ok);
            Check("G60 yazı: rotation ← lfo (kısa ad)", G60Set(s, textId, "rotation", "lfo", 5).Ok);
            Check("G60 kamera: scale → zoom ← beat", G60Set(s, "camera", "scale", "beat", 0.05).Ok);

            ProjectDocument d = s.Document;
            EffectItem fx = d.AllItems().First();
            ClipItem clip = d.Tracks.SelectMany(t => t.Clips).First();
            Check("G60 hedefler kanonik yazıldı: transform.scale, zoom", clip.Modulators[0].Target == "transform.scale" && d.Camera.Modulators[0].Target == "zoom"
                && d.Tracks.SelectMany(t => t.Texts).First().Modulators[0].Target == "transform.rotationDeg");
            Check("G60 efektte 3 modülatör, sıra korunur", fx.Modulators.Count == 3 && fx.Modulators[0].Target == "params.amplitude" && fx.Modulators[2].Target == "intensity");

            string json = d.ToJson();
            Check("G60 JSON'da modulators yazıldı (efekt, klip, yazı, kamera)", json.Split(new[] { "\"modulators\"" }, StringSplitOptions.None).Length - 1 == 4);
            JObject root = JObject.Parse(json);
            JToken first = root.SelectTokens("tracks[*].items[*].modulators[*]").FirstOrDefault(x => (string)x["target"] == "params.amplitude");
            Check("G60 JSON biçimi: target/source/amount + kaynağın kendi nesnesi (beat.decayMs, curve, every, accentsOnly)", first != null && (string)first["target"] == "params.amplitude" && (string)first["source"] == "beat"
                && (double)first["amount"] == 18 && (int)first["beat"]["decayMs"] == 180 && (string)first["beat"]["curve"] == "outQuad" && (int)first["beat"]["every"] == 1 && (bool)first["beat"]["accentsOnly"] == false && first["level"] == null);
            ProjectLoadResult back = ProjectDocument.Parse(json);
            Check("G60 gidiş-dönüş: Parse → ToJson aynı", back.Success && back.Document.ToJson() == json, back.Success ? "fark var" : string.Join("; ", back.Errors.Select(e => e.Message)));
            Check("G60 Snapshot (JSON kopyası) modülatörleri korur", s.Snapshot().AllItems().First().Modulators.Count == 3);

            // BM'nin örnek JSON'u (kısa adlar ve media): okunur, kanonik yazılır
            string sample = json.Replace("\"target\": \"transform.scale\"", "\"target\": \"scale\"");
            Check("G60 kısa adlı hedef ('scale') okunur ve kanonik yazılır", ProjectDocument.Parse(sample).Success && ProjectDocument.Parse(sample).Document.ToJson() == json);

            // geri: hepsi temizlenince belge JSON'u ilk hâline bayt bayt döner
            foreach (string id in new[] { fxId, clipId, textId, "camera" }) s.Execute("clearModulators", new JObject { ["id"] = id });
            Check("G60 clearModulators sonrası JSON ilk hâliyle bayt bayt aynı", s.Document.ToJson() == before);
            Check("bilerek-boz: modülatörlü belge JSON'u modülatörsüzden FARKLI", json != before);
        }

        // ---------------------------------------------------------------- 2) Komutlar

        private static void G60_Commands()
        {
            Section("G60-2 komutlar: setModulator / removeModulator / clearModulators, geri al, listede");
            EditorSession s = G45Videoless(8000);
            G45Effect(s, "shake", 0);
            string fxId = s.Document.AllItems().First().Id;
            string list = CommandRegistry.ToJson();
            Check("G60 komut listesinde: setModulator, removeModulator, clearModulators (vfxcli commands / MCP kendiliğinden gösterir)",
                list.Contains("\"setModulator\"") && list.Contains("\"removeModulator\"") && list.Contains("\"clearModulators\""));
            JToken schema = JArray.Parse(list).First(c => (string)c["name"] == "setModulator")["argsSchema"];
            Check("G60 setModulator şeması: id, target, source, amount zorunlu; beat/level/lfo/noise alt nesneleri", schema["required"].Count() == 4 && schema["properties"]["beat"] != null && schema["properties"]["noise"] != null);

            long rev = s.Revision;
            int posBefore = s.HistoryPosition;
            CommandResult r = G60Set(s, fxId, "params.amplitude", "beat", 18);
            Check("G60 setModulator: tek geri al adımı (revision +1, geçmişe 1 satır)", r.Ok && s.Revision == rev + 1 && s.HistoryPosition == posBefore + 1);
            Check("G60 alt nesne verilmezse varsayılanlar: decayMs 180, outQuad, every 1", s.Document.AllItems().First().Modulators[0].DecayMs == 180 && s.Document.AllItems().First().Modulators[0].Curve == "outQuad" && s.Document.AllItems().First().Modulators[0].Every == 1);
            s.Undo();
            Check("G60 geri al: modülatör gitti", s.Document.AllItems().First().Modulators.Count == 0);
            s.Redo();
            Check("G60 yinele: geri geldi", s.Document.AllItems().First().Modulators.Count == 1);

            // aynı hedefe varsa değiştirir
            G60Set(s, fxId, "params.amplitude", "lfo", 5, new JObject { ["hz"] = 2 });
            EffectItem fx = s.Document.AllItems().First();
            Check("G60 aynı hedefe ikinci setModulator DEĞİŞTİRİR (hâlâ 1 tane, kaynak lfo)", fx.Modulators.Count == 1 && fx.Modulators[0].Source == "lfo" && fx.Modulators[0].LfoHz == 2);
            // art arda aynı hedef: tek geri al adımı (kaydırıcı sürüklemek gibi)
            Tick(3000);   // önceki adımdan ayrı bir adım başlasın (birleştirme penceresi 1 sn)
            int pos2 = s.HistoryPosition;
            for (int i = 1; i <= 5; i++) { Tick(100); G60Set(s, fxId, "params.amplitude", "lfo", 5 + i, new JObject { ["hz"] = 2 }); }
            Check("G60 art arda aynı hedef birleşir (5 çağrı → 1 geri al adımı)", s.HistoryPosition == pos2 + 1 && s.Document.AllItems().First().Modulators[0].Amount == 10, "geçmiş " + pos2 + "→" + s.HistoryPosition);
            s.Undo();
            Check("G60 birleşmiş adım tek Ctrl+Z ile geri gider (amount 5'e döner)", s.Document.AllItems().First().Modulators[0].Amount == 5);

            Check("G60 removeModulator", s.Execute("removeModulator", new JObject { ["id"] = fxId, ["target"] = "params.amplitude" }).Ok && s.Document.AllItems().First().Modulators.Count == 0);
            G60Set(s, fxId, "intensity", "noise", 0.2);
            G60Set(s, fxId, "mix", "lfo", 0.2);
            Check("G60 clearModulators hepsini siler", s.Execute("clearModulators", new JObject { ["id"] = fxId }).Ok && s.Document.AllItems().First().Modulators.Count == 0);

            // Batch içinde
            JArray batch = new JArray
            {
                new JObject { ["command"] = "setModulator", ["args"] = new JObject { ["id"] = fxId, ["target"] = "params.amplitude", ["source"] = "beat", ["amount"] = 10 } },
                new JObject { ["command"] = "setModulator", ["args"] = new JObject { ["id"] = fxId, ["target"] = "intensity", ["source"] = "noise", ["amount"] = 0.1 } }
            };
            long rev3 = s.Revision;
            Check("G60 Batch: iki modülatör tek adımda", s.ExecuteBatch(batch).Ok && s.Revision == rev3 + 1 && s.Document.AllItems().First().Modulators.Count == 2);
            JArray badBatch = new JArray
            {
                new JObject { ["command"] = "setModulator", ["args"] = new JObject { ["id"] = fxId, ["target"] = "mix", ["source"] = "lfo", ["amount"] = 0.1 } },
                new JObject { ["command"] = "setModulator", ["args"] = new JObject { ["id"] = fxId, ["target"] = "params.yok", ["source"] = "lfo", ["amount"] = 1 } }
            };
            CommandResult bb = s.ExecuteBatch(badBatch);
            Check("bilerek-boz: Batch'te ikinci adım hatalıysa ilki de uygulanmaz (atomik)", !bb.Ok && s.Document.AllItems().First().Modulators.Count == 2 && !s.Document.AllItems().First().Modulators.Any(m => m.Target == "mix"));

            // Keyframe + modülatör birlikte
            s.Execute("setKeyframe", new JObject { ["id"] = fxId, ["path"] = "params.frequency", ["tMs"] = 0, ["v"] = 10 });
            Check("G60 keyframe'li hedefe de modülatör bağlanır (keyframe taban olur)", G60Set(s, fxId, "params.frequency", "lfo", 3).Ok);
        }

        // ---------------------------------------------------------------- 3) Doğrulama

        private static void G60_Validation()
        {
            Section("G60-3 doğrulama: Türkçe hata + geçerli değerler + bunu mu demek istediniz");
            EditorSession s = G45Videoless(8000);
            G45Effect(s, "shake", 0);
            string fx = s.Document.AllItems().First().Id;
            ExpectError(s, "G60 geçersiz hedef: 'params.amplitud' → bunu mu demek istediniz amplitude", "setModulator",
                "{\"id\":\"" + fx + "\",\"target\":\"params.amplitud\",\"source\":\"beat\",\"amount\":1}", ErrorCodes.UnknownPath, "params.amplitude", "target");
            string img = G45ImageClip(s, 0, 2000);
            ExpectError(s, "G60 volume modüle edilemez (ses dışa aktarmada ayrı karıştırılır)", "setModulator",
                "{\"id\":\"" + img + "\",\"target\":\"volume\",\"source\":\"lfo\",\"amount\":1}", ErrorCodes.UnknownPath, "modüle edilebilen yollar", "target");
            ExpectError(s, "G60 speed de modüle edilemez", "setModulator",
                "{\"id\":\"" + img + "\",\"target\":\"speed\",\"source\":\"lfo\",\"amount\":1}", ErrorCodes.UnknownPath, null, "target");
            ExpectError(s, "G60 bilinmeyen öğe kimliği", "setModulator", "{\"id\":\"fx_9\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":1}", ErrorCodes.NotFound, "fx_1");
            ExpectError(s, "G60 bilinmeyen kaynak: 'bet' → beat", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"bet\",\"amount\":1}", ErrorCodes.InvalidValue, "beat");
            ExpectError(s, "G60 decayMs aralığı (5..: 3 ms)", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1,\"beat\":{\"decayMs\":3}}", ErrorCodes.OutOfRange, "10");
            ExpectError(s, "G60 every 3 geçersiz (1/2/4)", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1,\"beat\":{\"every\":3}}", ErrorCodes.InvalidValue, "her dördüncü", "beat.every");
            ExpectError(s, "G60 bilinmeyen eğri adı", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1,\"beat\":{\"curve\":\"outQuadd\"}}", ErrorCodes.InvalidValue, "listCurves", "beat.curve");
            ExpectError(s, "G60 band 'bas' → geçerli bantlar", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"level\",\"amount\":1,\"level\":{\"band\":\"bas\"}}", ErrorCodes.InvalidValue, "bass");
            ExpectError(s, "G60 lfo hz 50 (0,05–20)", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":1,\"lfo\":{\"hz\":50}}", ErrorCodes.OutOfRange, "20");
            ExpectError(s, "G60 noise hz 0 (0,1–30)", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"noise\",\"amount\":1,\"noise\":{\"hz\":0}}", ErrorCodes.OutOfRange, "30");
            ExpectError(s, "G60 source lfo ama beat ayarı verilmiş: sessizce yok sayılmaz", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":1,\"beat\":{\"decayMs\":100}}", ErrorCodes.InvalidValue, "source'u 'beat'", "beat");
            ExpectError(s, "G60 olmayan medya kimliği", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"beat\",\"amount\":1,\"beat\":{\"media\":\"md_7\"}}", ErrorCodes.NotFound, null, "media");
            ExpectError(s, "G60 bilinmeyen argüman", "setModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\",\"source\":\"lfo\",\"amount\":1,\"hz\":3}", ErrorCodes.UnknownArg, "lfo");
            ExpectError(s, "G60 removeModulator: bağlı olmayan hedef", "removeModulator", "{\"id\":\"" + fx + "\",\"target\":\"intensity\"}", ErrorCodes.NotFound, "setModulator", "target");
            ExpectError(s, "G60 clearModulators: hiç modülatör yok", "clearModulators", "{\"id\":\"" + fx + "\"}", ErrorCodes.NotFound, "setModulator", "id");
            Check("bilerek-boz: geçerli lfo (hz 20 sınırda) kabul edilir, 20,5 reddedilir",
                G60Set(s, fx, "intensity", "lfo", 0.1, new JObject { ["hz"] = 20 }).Ok && !G60Set(s, fx, "mix", "lfo", 0.1, new JObject { ["hz"] = 20.5 }).Ok);

            // Dosyadan okurken de doğrulanır
            string json = s.Document.ToJson();
            string bad = json.Replace("\"hz\": 20", "\"hz\": 99");
            ProjectLoadResult lr = ProjectDocument.Parse(bad);
            Check("G60 dosyada geçersiz hz → okuma hatası (yol modulators[0].lfo.hz), belge açılmaz", !lr.Success && lr.Errors.Any(e => e.Message.Contains("lfo.hz") && e.Path != null));
            ProjectLoadResult dup = ProjectDocument.Parse(json.Replace("\"modulators\": [", "\"modulators\": [ { \"target\": \"intensity\", \"source\": \"noise\", \"amount\": 1 },"));
            Check("G60 dosyada aynı hedefe iki modülatör → hata", !dup.Success && dup.Errors.Any(e => e.Message.Contains("zaten bir modülatör")));
            ProjectLoadResult unk = ProjectDocument.Parse(json.Replace("\"source\": \"lfo\"", "\"source\": \"lfo\", \"hızlı\": 1"));
            Check("G60 dosyada bilinmeyen alan → hata + geçerli alanlar", !unk.Success && unk.Errors.Any(e => e.Message.Contains("bilinmeyen alan")));
        }

        // ---------------------------------------------------------------- 4) beat

        private static void G60_Beat()
        {
            Section("G60-4 beat: 120 BPM tık izi, params.amplitude amount 18, decay 180 ms");
            string wav = G60Wav("tik120.wav", G45Clicks(120, 20));
            EditorSession s = G60Session(wav);
            string fxId = s.Document.AllItems().First().Id;
            MediaAnalysis an = AnalysisCache.TryLoad(wav);
            Check("G60 analiz yazıldı ve ses düzeyi zarfı içeriyor (levels: 10 ms adım, ~2000 örnek)", an != null && an.Levels != null && an.Levels.StepMs == 10 && Math.Abs(an.Levels.Count - 2001) <= 3, an == null ? "analiz yok" : an.Levels == null ? "levels yok" : "count " + an.Levels.Count);
            Check("G60 120 BPM: ~38 vuruş bulundu", an.Beats.Count >= 35 && an.Beats.Count <= 40, an.Beats.Count.ToString());
            Check("G60 eski sürüm önbelleği geçersiz", an.AnalyzerVersion == MyProject.Video.Analysis.AudioAnalyzer.Version && MediaAnalysis.TryParse(an.ToJson().Replace("\"analyzerVersion\": " + MyProject.Video.Analysis.AudioAnalyzer.Version, "\"analyzerVersion\": 2")) == null);

            G60Set(s, fxId, "params.amplitude", "beat", 18, new JObject { ["decayMs"] = 180, ["curve"] = "outQuad" });
            ProjectDocument doc = s.Document;
            SignalProvider sp = SignalProvider.Create(doc);
            ModulatorSpec m = doc.AllItems().First().Modulators[0];
            Check("G60 sağlayıcı kuruldu, uyarı yok", sp != null && sp.Warnings.Count == 0, sp == null ? "null" : string.Join("; ", sp.Warnings.Select(w => w.Message)));
            long b = an.Beats[8].AtMs;
            double baseAmp = 12;   // shake varsayılanı
            double atBeat = sp.Apply(doc.AllItems().First(), "params.amplitude", baseAmp, b);
            Check("G60 vuruş anında genlik = temel + 18 (" + G60Ms(atBeat) + ", ± 0,5)", Math.Abs(atBeat - (baseAmp + 18)) <= 0.5);
            double after = sp.Apply(doc.AllItems().First(), "params.amplitude", baseAmp, b + 180);
            Check("G60 vuruştan 180 ms sonra temel (" + G60Ms(after) + ", ± 0,5)", Math.Abs(after - baseAmp) <= 0.5);
            double before = sp.Apply(doc.AllItems().First(), "params.amplitude", baseAmp, b - 1);
            Check("G60 vuruştan 1 ms ÖNCE önceki vuruşun sönmüş hâli: temel (" + G60Ms(before) + ")", Math.Abs(before - baseAmp) <= 0.5);
            bool mono = true;
            double prev = double.MaxValue;
            for (int dt = 0; dt <= 500; dt += 5)
            {
                double v = sp.Value(m, b + dt);
                if (dt < 500 && v > prev + 1e-9) mono = false;
                prev = v;
            }
            Check("G60 iki vuruş arasında monoton azalır (0–495 ms, 5 ms adım)", mono);
            Check("bilerek-boz: vuruşlar arasının ortasında sinyal sıfır (tepe yalnız vuruşta)", sp.Value(m, b + 300) == 0.0);

            // zarf şekli: outQuad vs linear
            double mid = sp.Value(m, b + 90);
            Check("G60 outQuad: ortada (90 ms) (1−0,5)² · 18 = 4,5 (" + G60Ms(mid) + ")", Math.Abs(mid - 4.5) <= 0.01);
            G60Set(s, fxId, "params.amplitude", "beat", 18, new JObject { ["decayMs"] = 180, ["curve"] = "linear" });
            SignalProvider spLin = SignalProvider.Create(s.Document);
            Check("G60 linear: ortada 9 (" + G60Ms(spLin.Value(s.Document.AllItems().First().Modulators[0], b + 90)) + ")", Math.Abs(spLin.Value(s.Document.AllItems().First().Modulators[0], b + 90) - 9) <= 0.01);

            // every 2 / every 4
            var all = an.Beats.Select(x => new ProjectBeat { AtMs = x.AtMs, Strength = x.Strength, Downbeat = x.Downbeat, Accent = x.Accent }).ToList();
            foreach (int every in new[] { 2, 4 })
            {
                G60Set(s, fxId, "params.amplitude", "beat", 18, new JObject { ["decayMs"] = 180, ["every"] = every });
                SignalProvider se = SignalProvider.Create(s.Document);
                ModulatorSpec me = s.Document.AllItems().First().Modulators[0];
                var chosen = new HashSet<long>(BeatPlacement.Select(all, new BeatPlacement.Filter { Every = every }).Select(x => x.AtMs));
                int peaksOk = 0, offOk = 0, offTotal = 0;
                foreach (ProjectBeat pb in all)
                {
                    double v = se.Value(me, pb.AtMs);
                    if (chosen.Contains(pb.AtMs)) { if (Math.Abs(v - 18) <= 0.5) peaksOk++; }
                    else { offTotal++; if (v == 0.0) offOk++; }
                }
                Check("G60 every " + every + ": yalnız seçilen vuruşlarda tepe (" + peaksOk + "/" + chosen.Count + "), ötekilerde 0 (" + offOk + "/" + offTotal + ")", peaksOk == chosen.Count && offOk == offTotal && chosen.Count < all.Count && chosen.Count >= all.Count / every - 1);
            }

            // accentsOnly: her 4. tık güçlü
            string wavA = G60Wav("tik120_vurgu.wav", G60Clicks(120, 20, 4));
            EditorSession sa = G60Session(wavA);
            string fa = sa.Document.AllItems().First().Id;
            MediaAnalysis ana = AnalysisCache.TryLoad(wavA);
            int accents = ana.Beats.Count(x => x.Accent);
            Check("G60 vurgulu tık izinde analiz accent buldu (" + accents + " vurgu / " + ana.Beats.Count + " vuruş)", accents >= 1 && accents < ana.Beats.Count);
            G60Set(sa, fa, "params.amplitude", "beat", 18, new JObject { ["accentsOnly"] = true });
            SignalProvider sac = SignalProvider.Create(sa.Document);
            ModulatorSpec mac = sa.Document.AllItems().First().Modulators[0];
            int accOk = 0, nonOk = 0, nonTotal = 0;
            foreach (BeatInfo bi in ana.Beats)
            {
                double v = sac.Value(mac, bi.AtMs);
                if (bi.Accent) { if (Math.Abs(v - 18) <= 0.5) accOk++; }
                else { nonTotal++; if (v == 0.0) nonOk++; }
            }
            Check("G60 accentsOnly: yalnız accent'lerde tepe (" + accOk + "/" + accents + "), diğerlerinde 0 (" + nonOk + "/" + nonTotal + ")", accOk == accents && nonOk == nonTotal);

            // useStrength
            G60Set(sa, fa, "params.amplitude", "beat", 18, new JObject { ["useStrength"] = true });
            SignalProvider sst = SignalProvider.Create(sa.Document);
            ModulatorSpec mst = sa.Document.AllItems().First().Modulators[0];
            BeatInfo strong = ana.Beats.OrderByDescending(x => x.Strength).First(), weak = ana.Beats.OrderBy(x => x.Strength).First();
            double vs = sst.Value(mst, strong.AtMs), vw = sst.Value(mst, weak.AtMs);
            Check("G60 useStrength: güçlü vuruş = 18·şiddet (" + G60Ms(vs) + "), zayıf vuruş daha küçük (" + G60Ms(vw) + ")", Math.Abs(vs - 18 * strong.Strength) <= 0.01 && vw < vs);
        }

        // ---------------------------------------------------------------- 5) level

        private static void G60_Level()
        {
            Section("G60-5 level: 0–2 sn bas sinüs (60 Hz) + 2–4 sn tiz sinüs (5 kHz)");
            string wav = G60Wav("bas_tiz.wav", G60TwoTones(2.0, 60, 5000));
            EditorSession s = G60Session(wav, 0, 4000);
            string fxId = s.Document.AllItems().First().Id;
            G60Set(s, fxId, "intensity", "level", 1, new JObject { ["band"] = "bass", ["smoothMs"] = 60 });
            SignalProvider sp = SignalProvider.Create(s.Document);
            ModulatorSpec bass = s.Document.AllItems().First().Modulators[0];
            double minFirst = 1, maxSecond = 0;
            for (int t = 100; t <= 1900; t += 25) minFirst = Math.Min(minFirst, sp.Signal(bass, t));
            for (int t = 2300; t <= 3900; t += 25) maxSecond = Math.Max(maxSecond, sp.Signal(bass, t));
            Check("G60 bas sinyali ilk yarıda ≥ 0,8 (en küçük " + G60Ms(minFirst) + ")", minFirst >= 0.8);
            Check("G60 bas sinyali ikinci yarıda ≤ 0,1 (en büyük " + G60Ms(maxSecond) + ")", maxSecond <= 0.1);

            G60Set(s, fxId, "intensity", "level", 1, new JObject { ["band"] = "high", ["smoothMs"] = 0 });
            SignalProvider sh = SignalProvider.Create(s.Document);
            ModulatorSpec high = s.Document.AllItems().First().Modulators[0];
            double hMaxFirst = 0, hMinSecond = 1;
            for (int t = 100; t <= 1900; t += 25) hMaxFirst = Math.Max(hMaxFirst, sh.Signal(high, t));
            for (int t = 2100; t <= 3900; t += 25) hMinSecond = Math.Min(hMinSecond, sh.Signal(high, t));
            Check("G60 tiz sinyali (yumuşatmasız) tersi: ilk yarıda ≤ 0,1 (" + G60Ms(hMaxFirst) + "), ikinci yarıda ≥ 0,8 (" + G60Ms(hMinSecond) + ")", hMaxFirst <= 0.1 && hMinSecond >= 0.8);

            G60Set(s, fxId, "intensity", "level", 1, new JObject { ["band"] = "full", ["smoothMs"] = 0 });
            SignalProvider sf = SignalProvider.Create(s.Document);
            ModulatorSpec full = s.Document.AllItems().First().Modulators[0];
            Check("G60 full bandı iki yarıda da yüksek (≥ 0,8)", sf.Signal(full, 1000) >= 0.8 && sf.Signal(full, 3000) >= 0.8);

            // yumuşatma: ani düşüşten sonra 60 ms'lik süzgeç daha yavaş iner
            G60Set(s, fxId, "intensity", "level", 1, new JObject { ["band"] = "bass", ["smoothMs"] = 0 });
            SignalProvider s0 = SignalProvider.Create(s.Document);
            ModulatorSpec raw = s.Document.AllItems().First().Modulators[0];
            G60Set(s, fxId, "intensity", "level", 1, new JObject { ["band"] = "bass", ["smoothMs"] = 400 });
            SignalProvider s4 = SignalProvider.Create(s.Document);
            ModulatorSpec slow = s.Document.AllItems().First().Modulators[0];
            Check("G60 smoothMs: düşüşten 150 ms sonra yumuşatmasız ≈ 0 (" + G60Ms(s0.Signal(raw, 2150)) + "), 400 ms'lik süzgeç hâlâ yüksek (" + G60Ms(s4.Signal(slow, 2150)) + ")", s0.Signal(raw, 2150) <= 0.1 && s4.Signal(slow, 2150) >= 0.4);
            Check("bilerek-boz: bas bandı tiz kısımda yüksek DEĞİL (tiz sinüsü bas sanılmıyor)", s0.Signal(raw, 3000) <= 0.1);

            // JSON'daki zarf küçük ve gidiş-dönüşlü
            MediaAnalysis an = AnalysisCache.TryLoad(wav);
            string aj = an.ToJson();
            MediaAnalysis back = MediaAnalysis.TryParse(aj);
            Check("G60 analysis.json levels gidiş-dönüş bayt bayt aynı, dosya küçük (" + aj.Length + " bayt)", back != null && back.ToJson() == aj && aj.Length < 100000);
            Check("bilerek-boz: levels'i silinmiş analysis.json geçersiz sayılır (null)", MediaAnalysis.TryParse(JObject.Parse(aj).Also(o => ((JObject)o["audio"]).Remove("levels")).ToString()) == null);
        }

        // ---------------------------------------------------------------- 6) lfo + noise

        private static void G60_LfoNoise()
        {
            Section("G60-6 lfo ve noise sayısal hedefleri");
            EditorSession s = G45Videoless(8000);
            G45Effect(s, "shake", 0);
            string fx = s.Document.AllItems().First().Id;
            G60Set(s, fx, "params.amplitude", "lfo", 10, new JObject { ["hz"] = 1, ["shape"] = "sine" });
            EffectItem item = s.Document.AllItems().First();
            SignalProvider sp = SignalProvider.Create(s.Document);
            ModulatorSpec lfo = item.Modulators[0];
            Check("G60 lfo sine 1 Hz amount 10: t=0,25 sn'de +10 (" + G60Ms(sp.Value(lfo, 250)) + ")", Math.Abs(sp.Value(lfo, 250) - 10) <= 0.1);
            Check("G60 lfo sine: t=0,75 sn'de −10 (" + G60Ms(sp.Value(lfo, 750)) + ")", Math.Abs(sp.Value(lfo, 750) + 10) <= 0.1);
            Check("G60 lfo sine: t=0 ve t=0,5'te 0", Math.Abs(sp.Value(lfo, 0)) <= 0.1 && Math.Abs(sp.Value(lfo, 500)) <= 0.1);
            Check("bilerek-boz: lfo her yerde sabit DEĞİL (250 ms ile 750 ms farklı işaret)", sp.Value(lfo, 250) > 0 && sp.Value(lfo, 750) < 0);

            var shapes = new Dictionary<string, double[]>   // f = 0,125 · 0,25 · 0,5 · 0,75 · 0,875 evrelerinde beklenen sinyal
            {
                { "triangle", new[] { 0.5, 1, 0, -1, -0.5 } },
                { "square", new[] { 1.0, 1, -1, -1, -1 } },
                { "saw", new[] { 0.25, 0.5, -1, -0.5, -0.25 } }
            };
            double[] fs = { 0.125, 0.25, 0.5, 0.75, 0.875 };
            foreach (var kv in shapes)
            {
                G60Set(s, fx, "params.amplitude", "lfo", 1, new JObject { ["hz"] = 1, ["shape"] = kv.Key });
                SignalProvider ss = SignalProvider.Create(s.Document);
                ModulatorSpec ms = s.Document.AllItems().First().Modulators[0];
                bool ok = true;
                for (int i = 0; i < fs.Length; i++) if (Math.Abs(ss.Signal(ms, fs[i] * 1000) - kv.Value[i]) > 1e-9) ok = false;
                Check("G60 lfo " + kv.Key + ": 5 evrede beklenen değerler", ok);
            }
            G60Set(s, fx, "params.amplitude", "lfo", 1, new JObject { ["hz"] = 1, ["phase"] = 0.25 });
            SignalProvider sph = SignalProvider.Create(s.Document);
            Check("G60 lfo phase 0,25: t=0'da sine tepe (+1)", Math.Abs(sph.Signal(s.Document.AllItems().First().Modulators[0], 0) - 1) <= 1e-9);

            G60Set(s, fx, "intensity", "noise", 0.5, new JObject { ["hz"] = 4, ["seed"] = 7 });
            SignalProvider sn = SignalProvider.Create(s.Document);
            ModulatorSpec n7 = s.Document.AllItems().First().Modulators.First(x => x.Target == "intensity");
            G60Set(s, fx, "intensity", "noise", 0.5, new JObject { ["hz"] = 4, ["seed"] = 8 });
            SignalProvider sn8 = SignalProvider.Create(s.Document);
            ModulatorSpec n8 = s.Document.AllItems().First().Modulators.First(x => x.Target == "intensity");
            double lo = 9, hi = -9, jump = 0;
            int differ = 0;
            for (int t = 0; t < 8000; t++)
            {
                double v = sn.Signal(n7, t);
                lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                if (t > 0) jump = Math.Max(jump, Math.Abs(v - sn.Signal(n7, t - 1)));
                if (Math.Abs(v - sn8.Signal(n8, t)) > 1e-6) differ++;
            }
            Check("G60 noise −1..1 aralığında (" + G60Ms(lo) + " .. " + G60Ms(hi) + ") ve hareketli", lo >= -1 && hi <= 1 && hi - lo > 0.8);
            Check("G60 noise yumuşak: 1 ms'de en çok " + G60Ms(jump) + " değişir (< 0,02)", jump < 0.02);
            Check("G60 noise tohumlu: aynı tohum aynı değer, farklı tohum farklı dizi (" + differ + "/8000 farklı)", sn.Signal(n7, 1234) == SignalProvider.Create(s.Document) .Signal(n7, 1234) && differ > 6000);
            Check("bilerek-boz: noise sabit değil (bütün değerler aynı olsaydı hi−lo ≈ 0)", hi - lo > 0.5);

            // hedef aralığına kıstırma
            EditorSession c = G45Videoless(8000);
            G45ImageClip(c, 0, 4000);
            string clip = c.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            G60Set(c, clip, "scale", "lfo", 100, new JObject { ["hz"] = 1 });
            ClipItem ci = c.Document.Tracks.SelectMany(t => t.Clips).First();
            SignalProvider cp = SignalProvider.Create(c.Document);
            Check("G60 aralık kıstırma: scale 1 + 100·sinyal → en çok 20 (" + G60Ms(cp.Apply(ci, "transform.scale", 1.0, 250)) + "), en az 0,01 (" + G60Ms(cp.Apply(ci, "transform.scale", 1.0, 750)) + ")",
                cp.Apply(ci, "transform.scale", 1.0, 250) == 20.0 && cp.Apply(ci, "transform.scale", 1.0, 750) == 0.01);
            G60Set(c, clip, "opacity", "lfo", 0.5, new JObject { ["hz"] = 1 });
            ci = c.Document.Tracks.SelectMany(t => t.Clips).First();   // EditorSession her komutta belgeyi değiştirir: eski ci bayat
            SignalProvider cop = SignalProvider.Create(c.Document);
            Check("G60 opacity 0,8 + 0,5·sinyal → 0..1'e kıstırılır (1 ve 0,3)", cop.Apply(ci, "transform.opacity", 0.8, 250) == 1.0 && Math.Abs(cop.Apply(ci, "transform.opacity", 0.8, 750) - 0.3) < 1e-9);
            Check("G60 modülatörü olmayan yol değişmez (rotationDeg taban değerini döner)", cop.Apply(ci, "transform.rotationDeg", 7.0, 250) == 7.0);
        }

        // ---------------------------------------------------------------- 7) analiz yok

        private static void G60_MissingAnalysis()
        {
            Section("G60-7 analiz yokken: uyarı + sinyal 0, çökme yok");
            string wav = G60Wav("tik_yok.wav", G45Clicks(120, 20));
            EditorSession s = G60Session(wav);
            string fxId = s.Document.AllItems().First().Id;
            G60Set(s, fxId, "params.amplitude", "beat", 18);
            SignalProvider ok = SignalProvider.Create(s.Document);
            Check("G60 analiz varken uyarı yok", ok.Warnings.Count == 0);
            long b = AnalysisCache.TryLoad(wav).Beats[5].AtMs;
            ModulatorSpec m = s.Document.AllItems().First().Modulators[0];
            Check("G60 analiz varken vuruşta sinyal 1", Math.Abs(ok.Signal(m, b) - 1.0) < 1e-9);

            File.Delete(MediaAnalysis.SidecarPath(wav));   // bilerek-boz: analiz dosyası silinir
            SignalProvider none = null;
            bool threw = false;
            try { none = SignalProvider.Create(s.Document); } catch (Exception) { threw = true; }
            Check("bilerek-boz: analiz dosyası silinince uyarı ÇIKAR (kod MODULATOR_NO_ANALYSIS, 'analiz yok', 'vfxcli analyze')", !threw && none != null && none.Warnings.Count == 1
                && none.Warnings[0].Code == "MODULATOR_NO_ANALYSIS" && none.Warnings[0].Message.Contains("analiz yok") && none.Warnings[0].Hint.Contains("vfxcli analyze"),
                none == null ? "null" : string.Join("; ", none.Warnings.Select(w => w.Code + ": " + w.Message)));
            Check("G60 analiz yokken sinyal 0, değer = taban (çökme yok)", none.Signal(m, b) == 0.0 && none.Apply(s.Document.AllItems().First(), "params.amplitude", 12, b) == 12.0);
            Check("G60 aynı medya için uyarı tekrarlanmaz (iki modülatör → tek uyarı)", G60WarnCount(s, fxId) == 1);

            // lfo analiz istemez: uyarı yok
            EditorSession l = G45Videoless(8000);
            G45Effect(l, "shake", 0);
            G60Set(l, l.Document.AllItems().First().Id, "intensity", "lfo", 0.1);
            Check("G60 lfo/noise analiz istemez (medya yok, uyarı yok)", SignalProvider.Create(l.Document).Warnings.Count == 0);
            // medya hiç yokken beat
            EditorSession nm = G45Videoless(8000);
            G45Effect(nm, "shake", 0);
            G60Set(nm, nm.Document.AllItems().First().Id, "intensity", "beat", 0.1);
            SignalProvider npm = SignalProvider.Create(nm.Document);
            Check("G60 projede ses medyası yokken beat: uyarı MODULATOR_NO_AUDIO, sinyal 0", npm.Warnings.Count == 1 && npm.Warnings[0].Code == "MODULATOR_NO_AUDIO"
                && npm.Signal(nm.Document.AllItems().First().Modulators[0], 100) == 0.0);
            // modülatörsüz belge: sağlayıcı yok (ek maliyet sıfır)
            Check("G60 modülatörsüz belgede sağlayıcı kurulmaz (null)", SignalProvider.Create(G45Videoless(8000).Document) == null);
            // ses yok (sessiz video benzeri): ses taşımayan analiz
            Check("bilerek-boz: analiz yokken iyi-kötü ayrımı: analizli belge uyarısız, analizsiz belge uyarılı", ok.Warnings.Count == 0 && none.Warnings.Count > 0);
        }

        private static int G60WarnCount(EditorSession s, string fxId)
        {
            G60Set(s, fxId, "intensity", "level", 0.1);
            return SignalProvider.Create(s.Document).Warnings.Count;
        }

        // ---------------------------------------------------------------- 8) proje zamanına çevirme

        private static void G60_TimeMapping()
        {
            Section("G60-8 proje zamanına çevirme (klip başlangıcı, kırpma, hız)");
            string wav = G60Wav("tik120_kaydir.wav", G45Clicks(120, 20));
            AnalysisCache.GetOrCompute(wav, false, true, out bool _);
            MediaAnalysis an = AnalysisCache.TryLoad(wav);
            EditorSession s = G60Session(wav, 3000, 20000);
            string fxId = s.Document.AllItems().First().Id;
            G60Set(s, fxId, "params.amplitude", "beat", 18);
            SignalProvider sp = SignalProvider.Create(s.Document);
            ModulatorSpec m = s.Document.AllItems().First().Modulators[0];
            long b = an.Beats[3].AtMs;
            Check("G60 klip 3000 ms'te: vuruş kaynak " + b + " → proje " + (b + 3000) + " (tepe orada; kaynak anında değil)", Math.Abs(sp.Signal(m, b + 3000) - 1) < 1e-9 && sp.Signal(m, b) == 0.0);
            Check("G60 klibin ÖNCESİNDE (0–3000 ms, hiç vuruş yok) sinyal 0", sp.Signal(m, 1500) == 0.0 && sp.Signal(m, 2999) == 0.0);

            // hız 2: vuruşlar yarı sürede
            EditorSession fast = G60Session(wav, 0, 20000);
            string clipId = fast.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            fast.Execute("setClip", new JObject { ["id"] = clipId, ["speed"] = 2.0 });
            G60Set(fast, fast.Document.AllItems().First().Id, "params.amplitude", "beat", 18);
            SignalProvider sf = SignalProvider.Create(fast.Document);
            ModulatorSpec mf = fast.Document.AllItems().First().Modulators[0];
            long expected = ProjectAnalysis.SourceToProjectMs(fast.Document.Tracks.SelectMany(t => t.Clips).First(), an.Beats[6].AtMs).Value;
            Check("G60 hız 2: vuruş proje zamanında " + expected + " (≈ kaynak/2 = " + (an.Beats[6].AtMs / 2) + ")", Math.Abs(expected - an.Beats[6].AtMs / 2) <= 1 && Math.Abs(sf.Signal(mf, expected) - 1) < 1e-9);
            Check("bilerek-boz: hız 2'de KAYNAK anında (kaydırılmamış) tepe yok", sf.Signal(mf, an.Beats[6].AtMs) < 1.0);

            // level de aynı çeviriyi kullanır: 4 sn bas+tiz, klip 2000 ms'te başlar
            string tt = G60Wav("bas_tiz2.wav", G60TwoTones(2.0, 60, 5000));
            EditorSession lv = G60Session(tt, 2000, 4000);
            G60Set(lv, lv.Document.AllItems().First().Id, "intensity", "level", 1, new JObject { ["band"] = "bass", ["smoothMs"] = 0 });
            SignalProvider spl = SignalProvider.Create(lv.Document);
            ModulatorSpec ml = lv.Document.AllItems().First().Modulators[0];
            Check("G60 level klip kaymasını izler: bas proje 2500–3800'de yüksek, 4300–5800'de düşük, klip öncesi/sonrası 0",
                spl.Signal(ml, 2500) >= 0.8 && spl.Signal(ml, 3800) >= 0.8 && spl.Signal(ml, 4300) <= 0.1 && spl.Signal(ml, 5800) <= 0.1 && spl.Signal(ml, 1000) == 0.0 && spl.Signal(ml, 7000) == 0.0);
        }

        // ---------------------------------------------------------------- 9) belirlenimlilik + hız

        private static void G60_DeterminismAndSpeed()
        {
            Section("G60-9 belirlenimlilik ve hız");
            string wav = G60Wav("tik120_hiz.wav", G45Clicks(120, 20));
            EditorSession s = G60Session(wav);
            string fx = s.Document.AllItems().First().Id;
            G60Set(s, fx, "params.amplitude", "beat", 18);
            G60Set(s, fx, "params.frequency", "level", 4, new JObject { ["band"] = "bass" });
            G60Set(s, fx, "intensity", "lfo", 0.3, new JObject { ["hz"] = 3, ["shape"] = "triangle" });
            G60Set(s, fx, "mix", "noise", 0.1, new JObject { ["hz"] = 5, ["seed"] = 3 });
            ProjectDocument d1 = s.Snapshot(), d2 = s.Snapshot();
            SignalProvider a = SignalProvider.Create(d1), b = SignalProvider.Create(d2);
            EffectItem e1 = d1.AllItems().First(), e2 = d2.AllItems().First();
            bool same = true;
            for (int t = 0; t < 20000; t += 7)
                for (int i = 0; i < e1.Modulators.Count; i++)
                    if (BitConverter.DoubleToInt64Bits(a.Value(e1.Modulators[i], t)) != BitConverter.DoubleToInt64Bits(b.Value(e2.Modulators[i], t))) same = false;
            Check("G60 belirlenimli: iki bağımsız sağlayıcı 2857 anda 4 sinyalde BİT BİT aynı sayıyı verir", same);
            Check("G60 belirlenimli: aynı belge JSON'u iki kopyada aynı", d1.ToJson() == d2.ToJson());
            // bilerek-boz: tohum değişince dizi değişir
            ModulatorSpec altered = e1.Modulators[3].Clone();
            altered.NoiseSeed = 99;
            Check("bilerek-boz: tohum değişince noise farklı (kontrol gerçekten ölçüyor)", a.Signal(altered, 1234) != a.Signal(e1.Modulators[3], 1234) || a.Signal(altered, 777) != a.Signal(e1.Modulators[3], 777));

            // Hız: 10 modülatör, kare başına Apply (30 fps × 20 sn); ek ≤ 0,5 ms/kare; ayırma yok
            EditorSession p = G60Session(wav);
            string pf = p.Document.AllItems().First().Id;
            string[] targets = { "params.amplitude", "params.frequency", "intensity", "mix", "mask.x" };
            G60Set(p, pf, "params.amplitude", "beat", 18);
            G60Set(p, pf, "params.frequency", "level", 4, new JObject { ["band"] = "bass" });
            G60Set(p, pf, "intensity", "lfo", 0.3);
            G60Set(p, pf, "mix", "noise", 0.1);
            string clipImg = G45ImageClip(p, 0, 10000);
            foreach (string tgt in new[] { "scale", "rotation", "opacity", "x", "y" }) G60Set(p, clipImg, tgt, "lfo", 0.01);
            G60Set(p, "camera", "zoom", "beat", 0.05);
            ProjectDocument pd = p.Snapshot();
            int count = SignalProvider.Owners(pd).Sum(o => o.Modulators.Count);
            SignalProvider pp = SignalProvider.Create(pd);
            var owners = SignalProvider.Owners(pd).Where(o => o.Modulators.Count > 0).ToList();
            double sink = 0;
            for (int warm = 0; warm < 200; warm++) foreach (IAnimatable o in owners) foreach (ModulatorSpec ms in o.Modulators) sink += pp.Apply(o, ms.Target, 1.0, warm * 33.3);
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            const int frames = 3000;
            for (int f = 0; f < frames; f++)
            {
                double t = f * 1000.0 / 30.0 % 20000;
                foreach (IAnimatable o in owners)
                    for (int i = 0; i < o.Modulators.Count; i++) sink += pp.Apply(o, o.Modulators[i].Target, 1.0, t);
            }
            sw.Stop();
            long alloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            double perFrame = sw.Elapsed.TotalMilliseconds / frames;
            Check("G60 hız: " + count + " modülatörlü kare başına " + perFrame.ToString("0.0000", CultureInfo.InvariantCulture) + " ms ≤ 0,5 (paralel yükte)", count >= 10 && perFrame <= 0.5, "sink " + sink);
            Check("G60 kare başına bellek ayırma yok: " + frames + " karede " + alloc + " bayt (≤ 4 KB)", alloc <= 4096);
        }

        private static T Also<T>(this T value, Action<T> action)
        {
            action(value);
            return value;
        }
    }
}
