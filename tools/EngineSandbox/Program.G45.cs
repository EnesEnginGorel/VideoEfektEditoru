using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Render;
using MyProject.Video;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G45: analiz katmanı — Engine tarafı (analysis.json + önbellek, proje zamanına çevirme, vuruşa yerleştirme, lint, moments).
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi kontrolden DÜŞER, bilinen İYİ geçer.
    internal static partial class Program
    {
        private static string _g45Dir;
        private static readonly BuiltInEffectSource G45Effects = new BuiltInEffectSource();

        private static void T_G45()
        {
            _g45Dir = Path.Combine(_outDir, "G45");
            Directory.CreateDirectory(_g45Dir);
            G45_JsonAndCache();
            G45_TimeMapping();
            G45_Placement();
            G45_LintStatic();
            G45_LintRendered();
            G45_Moments();
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static string G45Ffmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, "-v error -y " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using (Process p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + p.ExitCode + "): " + err);
                return err;
            }
        }

        private static void G45WriteWav(string path, float[] mono)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = mono.Length * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
                foreach (float f in mono)
                {
                    short s = (short)Math.Max(-32768, Math.Min(32767, Math.Round(f * 32767.0)));
                    w.Write(s); w.Write(s);
                }
            }
        }

        /// <summary>Tık izi (sabit tohumlu xorshift gürültü patlamaları, 10 ms): bpm vuruşu, ilk tık 300 ms.</summary>
        private static float[] G45Clicks(double bpm, double seconds)
        {
            var x = new float[(int)(seconds * 48000)];
            uint s = 12345;
            double period = 60000.0 / bpm;
            for (double t = 300; t < seconds * 1000 - 100; t += period)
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

        private static float[] G45Tone(double seconds, double dbfs)
        {
            var x = new float[(int)(seconds * 48000)];
            double amp = Math.Pow(10, dbfs / 20.0);
            for (int i = 0; i < x.Length; i++) x[i] = (float)(amp * Math.Sin(2 * Math.PI * 1000.0 * i / 48000.0));
            return x;
        }

        private static string G45Png()
        {
            string path = Path.Combine(_g45Dir, "renkli.png");
            if (!File.Exists(path)) G45Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=1\" -frames:v 1 \"" + path + "\"");
            return path;
        }

        private static EditorSession G45Videoless(long durationMs = 20000)
        {
            var errors = new List<EngineError>();
            ProjectDocument doc;
            if (!ProjectDocument.TryCreateVideoless("16:9", null, null, "30", durationMs, out doc, errors))
                throw new InvalidOperationException("videosuz proje: " + string.Join("; ", errors.Select(e => e.Message)));
            _now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            return new EditorSession(doc, G45Effects, () => _now, 42);
        }

        /// <summary>Görüntü klibi ekler (aynı medya yeniden kullanılır); kimliği döner.</summary>
        private static string G45ImageClip(EditorSession s, long startMs, long durationMs)
        {
            MediaRef m = s.Document.MediaPool.FirstOrDefault(x => x.Kind == MediaRef.ImageKind);
            if (m == null)
            {
                CommandResult am = s.Execute("addMedia", new JObject { ["path"] = G45Png(), ["kind"] = "image", ["width"] = 320, ["height"] = 180 });
                if (!am.Ok) throw new InvalidOperationException("addMedia: " + am.Errors[0]);
                m = s.Document.MediaPool.First(x => x.Kind == MediaRef.ImageKind);
            }
            CommandResult r = s.Execute("addClip", new JObject { ["media"] = m.Id, ["startMs"] = startMs, ["durationMs"] = durationMs });
            if (!r.Ok) throw new InvalidOperationException("addClip: " + r.Errors[0]);
            return r.CreatedIds[0];
        }

        private static void G45Effect(EditorSession s, string effect, long startMs)
        {
            CommandResult r = s.Execute("addEffect", new JObject { ["effect"] = effect, ["startMs"] = startMs });
            if (!r.Ok) throw new InvalidOperationException("addEffect " + effect + ": " + r.Errors[0]);
        }

        private static bool G45Has(List<LintFinding> f, string kind, string severity = null)
        {
            return f.Any(x => x.Kind == kind && (severity == null || x.Severity == severity));
        }

        // ---------------------------------------------------------------- analysis.json + önbellek

        private static void G45_JsonAndCache()
        {
            Section("G45-1 analysis.json: biçim, belirlenimlilik, önbellek");
            string wav = Path.Combine(_g45Dir, "tik120.wav");
            G45WriteWav(wav, G45Clicks(120, 20));

            MediaAnalysis a = AnalysisCache.Compute(wav, false);
            MediaAnalysis b = AnalysisCache.Compute(wav, false);
            string ja = a.ToJson();
            Check("G45 belirlenimli: aynı dosya iki kez → analysis.json bayt bayt aynı", ja == b.ToJson() && ja.Length > 500);
            JObject o = JObject.Parse(ja);
            Check("G45 biçim: schemaVersion, analyzerVersion, source{sizeBytes,modifiedUnixMs,durationMs}", (int)o["schemaVersion"] == 1 && o["analyzerVersion"] != null
                && (long)o.SelectToken("source.sizeBytes") > 0 && (long)o.SelectToken("source.modifiedUnixMs") > 0 && Math.Abs((long)o.SelectToken("source.durationMs") - 20000) <= 5, ja.Substring(0, 300));
            Check("G45 biçim: audio{bpm 120, confidence, beats[atMs,strength,downbeat,accent], onsets, silences, loudness{integratedLufs,lra,truePeakDbtp,shortTermLufs}}",
                Math.Abs((double)o.SelectToken("audio.bpm") - 120) <= 1 && o.SelectToken("audio.beats[0].atMs") != null && o.SelectToken("audio.beats[0].downbeat") != null
                && o.SelectToken("audio.onsets[0].strength") != null && o.SelectToken("audio.loudness.integratedLufs") != null && o.SelectToken("audio.loudness.shortTermLufs[0].atMs") != null);
            Check("G45 biçim: ses dosyasında video bölümü yok; zamanlar tamsayı ms", o["video"] == null && o.SelectToken("audio.beats[0].atMs").Type == JTokenType.Integer);
            MediaAnalysis back = MediaAnalysis.TryParse(ja);
            Check("G45 gidiş-dönüş: ToJson → TryParse → ToJson aynı", back != null && back.ToJson() == ja);
            Check("bilerek-boz: bozuk JSON ve yanlış şema sürümü TryParse'ta null", MediaAnalysis.TryParse("{ bozuk") == null
                && MediaAnalysis.TryParse(ja.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 99")) == null && MediaAnalysis.TryParse("{}") == null);
            string other = Path.Combine(_g45Dir, "tik90.wav");
            G45WriteWav(other, G45Clicks(90, 20));
            Check("bilerek-boz: farklı ses farklı analiz (90 BPM)", Math.Abs(AnalysisCache.Compute(other, false).Bpm - 90) <= 1 && AnalysisCache.Compute(other, false).ToJson() != ja);

            // Önbellek
            string sidecar = MediaAnalysis.SidecarPath(wav);
            if (File.Exists(sidecar)) File.Delete(sidecar);
            bool cached;
            MediaAnalysis first = AnalysisCache.GetOrCompute(wav, false, false, out cached);
            DateTime written = File.GetLastWriteTimeUtc(sidecar);
            byte[] bytes = File.ReadAllBytes(sidecar);
            Check("G45 önbellek: ilk çağrı hesaplar ve .analysis.json yazar (.part kalmadı)", !cached && File.Exists(sidecar) && !File.Exists(sidecar + ".part") && first.ToJson() == ja);
            var sw = Stopwatch.StartNew();
            MediaAnalysis second = AnalysisCache.GetOrCompute(wav, false, false, out cached);
            sw.Stop();
            Check("G45 önbellek: ikinci çağrı ≤ 200 ms, önbellekten, dosya yeniden yazılmadı (" + sw.ElapsedMilliseconds + " ms)", cached && sw.ElapsedMilliseconds <= 200
                && File.GetLastWriteTimeUtc(sidecar) == written && File.ReadAllBytes(sidecar).SequenceEqual(bytes) && second.ToJson() == ja);
            // kaynak değişince yeniden hesaplanır
            G45WriteWav(wav, G45Clicks(90, 20));
            MediaAnalysis changed = AnalysisCache.GetOrCompute(wav, false, false, out cached);
            Check("bilerek-boz: kaynak değişince (boyut/zaman) yeniden hesaplanır: 120 → 90 BPM", !cached && Math.Abs(changed.Bpm - 90) <= 1, "bpm " + changed.Bpm + " cached " + cached);
            // force
            AnalysisCache.GetOrCompute(wav, false, true, out cached);
            Check("G45 önbellek: force=true önbelleği yok sayar", !cached);
            // bozuk sidecar → yeniden hesaplanır ve onarılır
            File.WriteAllText(sidecar, "{ yarım yazılmış");
            MediaAnalysis healed = AnalysisCache.GetOrCompute(wav, false, false, out cached);
            Check("bilerek-boz: bozuk analysis.json önbellek sayılmaz, yeniden hesaplanır ve düzelir", !cached && MediaAnalysis.TryParse(File.ReadAllText(sidecar)) != null && Math.Abs(healed.Bpm - 90) <= 1);
            Check("G45 TryLoad: geçerli önbellek varsa ffmpeg'siz döner; olmayan dosyada null", AnalysisCache.TryLoad(wav) != null && AnalysisCache.TryLoad(Path.Combine(_g45Dir, "yok.wav")) == null);

            // Video: sahne kesmesi bölümü
            string vid = Path.Combine(_g45Dir, "sahne.mp4");
            G45Ffmpeg("-f lavfi -i \"color=c=red:s=320x180:r=30:d=2\" -f lavfi -i \"color=c=blue:s=320x180:r=30:d=2\" -filter_complex \"[0:v][1:v]concat=n=2:v=1:a=0\" -c:v libx264 -pix_fmt yuv420p \"" + vid + "\"");
            MediaAnalysis v = AnalysisCache.Compute(vid, true);
            Check("G45 video analizi: ses izi yok → hasAudio=false; sahne kesmesi 2000 ms civarında", !v.HasAudio && v.HasVideo && v.SceneCuts.Count == 1 && Math.Abs(v.SceneCuts[0].AtMs - 2000) <= 70,
                string.Join(",", v.SceneCuts.Select(c => c.AtMs)));
            JObject vj = JObject.Parse(v.ToJson());
            Check("G45 video: JSON'da video.sceneCuts[].atMs ve audio.hasAudio=false", (bool)vj.SelectToken("audio.hasAudio") == false && vj.SelectToken("video.sceneCuts[0].atMs") != null);
            Check("bilerek-boz: olmayan dosya FileNotFoundException", Throws(() => AnalysisCache.Compute(Path.Combine(_g45Dir, "yok.wav"), false)));
        }

        private static bool Throws(Action a)
        {
            try { a(); return false; }
            catch (Exception) { return true; }
        }

        // ---------------------------------------------------------------- Proje zamanına çevirme + kaynak seçimi

        private static MediaAnalysis G45FakeAnalysis(double confidence, params long[] beatMs)
        {
            var a = new MediaAnalysis { HasAudio = true, Bpm = 120, Confidence = confidence, SourceDurationMs = 20000 };
            for (int i = 0; i < beatMs.Length; i++)
                a.Beats.Add(new BeatInfo { AtMs = beatMs[i], Strength = 0.5 + 0.05 * (i % 4), Downbeat = i % 4 == 0, Accent = i == 4 });
            a.Silences.Add(new SilenceSpan { StartMs = 3000, EndMs = 5000 });
            return a;
        }

        private static void G45_TimeMapping()
        {
            Section("G45-2 kaynak zamanı → proje zamanı (klip başlangıcı, kırpma, hız)");
            var doc = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            doc.MediaPool.Add(new MediaRef { Id = "md_1", Kind = MediaRef.AudioKind, Path = "x.wav", DurationMs = 20000 });
            var track = new Track { Id = "trk_2", Kind = ProjectDocument.AudioKind };
            var clip = new ClipItem { Id = "cl_1", Media = "md_1", StartMs = 2000, InMs = 1000, OutMs = 9000, Speed = 1.0 };
            track.Clips.Add(clip);
            doc.Tracks.Add(track);

            Check("G45 hız 1: kaynak 1000 → proje 2000, 3000 → 4000, 9000 → 10000", ProjectAnalysis.SourceToProjectMs(clip, 1000) == 2000 && ProjectAnalysis.SourceToProjectMs(clip, 3000) == 4000
                && ProjectAnalysis.SourceToProjectMs(clip, 9000) == 10000);
            Check("bilerek-boz: kırpılan kısım (kaynak 500 ve 9500) null", ProjectAnalysis.SourceToProjectMs(clip, 500) == null && ProjectAnalysis.SourceToProjectMs(clip, 9500) == null);
            clip.Speed = 2.0;
            Check("G45 hız 2: kaynak 5000 → 2000 + 4000/2 = 4000; klip sonu 6000", ProjectAnalysis.SourceToProjectMs(clip, 5000) == 4000 && Timeline.ClipEndMs(clip) == 6000);
            clip.Speed = 1.0;

            var media = doc.MediaPool[0];
            var am = new AnalyzedMedia { Media = media, Analysis = G45FakeAnalysis(0.9, 500, 1000, 1500, 2000, 2500, 3000, 4000, 5000, 9000, 9500), CoverageMs = 8000 };
            List<ProjectBeat> beats = ProjectAnalysis.BeatsInProject(doc, am);
            Check("G45 proje vuruşları: yalnız [1000, 9000] içindekiler, +1000 kaymış (8 vuruş: 2000…10000)", beats.Count == 8 && beats.First().AtMs == 2000 && beats.Last().AtMs == 10000
                && beats.Select(b => b.AtMs).SequenceEqual(new long[] { 2000, 2500, 3000, 3500, 4000, 5000, 6000, 10000 }), string.Join(",", beats.Select(b => b.AtMs)));
            track.Muted = true;
            Check("bilerek-boz: sessiz izdeki klibin vuruşları sayılmaz", ProjectAnalysis.BeatsInProject(doc, am).Count == 0);
            track.Muted = false;
            List<SilenceSpan> sil = ProjectAnalysis.SilencesInProject(doc, am);
            Check("G45 sessizlik proje zamanında: kaynak 3000–5000 → proje 4000–6000", sil.Count == 1 && sil[0].StartMs == 4000 && sil[0].EndMs == 6000);

            // kaynak seçimi
            doc.MediaPool.Add(new MediaRef { Id = "md_2", Kind = MediaRef.AudioKind, Path = "y.wav", DurationMs = 20000 });
            var am2 = new AnalyzedMedia { Media = doc.MediaPool[1], Analysis = G45FakeAnalysis(0.1, 500, 1000), CoverageMs = 20000 };
            string err;
            AnalyzedMedia pick = ProjectAnalysis.PickAudioSource(new List<AnalyzedMedia> { am, am2 }, null, false, out err);
            Check("G45 kaynak seçimi: en çok yer kaplayan (md_2)", pick == am2);
            pick = ProjectAnalysis.PickAudioSource(new List<AnalyzedMedia> { am, am2 }, null, true, out err);
            Check("G45 vuruş için: en uzun medyanın güveni düşükse güvenilir olan (md_1) seçilir", pick == am);
            pick = ProjectAnalysis.PickAudioSource(new List<AnalyzedMedia> { am, am2 }, "md_2", true, out err);
            Check("G45 --media md_2 açıkça seçer", pick == am2);
            pick = ProjectAnalysis.PickAudioSource(new List<AnalyzedMedia> { am, am2 }, "md_9", true, out err);
            Check("bilerek-boz: olmayan medya kimliği hata + geçerli kimlikler", pick == null && err.Contains("md_1") && err.Contains("md_9"), err);
        }

        // ---------------------------------------------------------------- Vuruşlara yerleştirme

        private static void G45_Placement()
        {
            Section("G45-3 beats süzgeçleri ve tek Batch ile yerleştirme");
            var beats = new List<ProjectBeat>();
            for (int i = 0; i < 16; i++)
                beats.Add(new ProjectBeat { AtMs = 1000 + i * 500, Strength = i % 4 == 0 ? 0.9 : 0.4, Downbeat = (i + 1) % 4 == 0, Accent = i == 3 || i == 11 });
            // ilk downbeat i=3 → "her 4." = 3, 7, 11, 15
            List<ProjectBeat> every4 = BeatPlacement.Select(beats, new BeatPlacement.Filter { Every = 4 });
            Check("G45 every=4: ilk downbeat'ten başlayıp her 4. vuruş (4 vuruş, hepsi downbeat)", every4.Count == 4 && every4.All(b => b.Downbeat), string.Join(",", every4.Select(b => b.AtMs)));
            Check("G45 every=2: ilk downbeat'ten başlayıp her 2. (i=3,5,7…15 ve 1: 8 vuruş)", BeatPlacement.Select(beats, new BeatPlacement.Filter { Every = 2 }).Count == 8);
            Check("G45 minStrength 0.5: yalnız güçlü (i%4==0) 4 vuruş", BeatPlacement.Select(beats, new BeatPlacement.Filter { MinStrength = 0.5 }).Count == 4);
            Check("G45 accentsOnly: 2 vuruş", BeatPlacement.Select(beats, new BeatPlacement.Filter { AccentsOnly = true }).Count == 2);
            Check("bilerek-boz: every=0 ve every=99 ArgumentException", Throws(() => BeatPlacement.Select(beats, new BeatPlacement.Filter { Every = 0 })) && Throws(() => BeatPlacement.Select(beats, new BeatPlacement.Filter { Every = 99 })));

            // Batch yürütme: 4 downbeat'e flash + işaret; startMs = vuruş − 40; 0'a kıstırma
            EditorSession s = G45Videoless(20000);
            JArray batch = BeatPlacement.EffectBatch(every4, "flash", -40);
            foreach (JToken t in BeatPlacement.MarkerBatch(every4, "vuruş")) batch.Add(t);
            long revBefore = s.Revision;
            CommandResult r = s.ExecuteBatch(batch);
            Check("G45 tek Batch: 4 efekt + 4 işaret uygulandı, createdIds 8, revision +1 (tek geri alma adımı)", r.Ok && r.CreatedIds.Count == 8 && s.Revision == revBefore + 1, r.Ok ? r.CreatedIds.Count + " rev " + s.Revision : r.Errors[0].ToString());
            Check("G45 efektler vuruştan 40 ms önce: ilk efekt startMs = 2500 − 40", s.Document.AllItems().First().StartMs == every4[0].AtMs - 40 && s.Document.Markers.Count == 4);
            s.Undo();
            Check("G45 geri al: tek adımda hepsi gider", !s.Document.AllItems().Any() && s.Document.Markers.Count == 0);
            JArray clamp = BeatPlacement.EffectBatch(new[] { new ProjectBeat { AtMs = 10 } }, "flash", -40);
            Check("G45 negatif başlangıç 0'a kıstırılır", (long)clamp[0]["args"]["startMs"] == 0);
            EditorSession s2 = G45Videoless(20000);
            CommandResult bad = s2.ExecuteBatch(BeatPlacement.EffectBatch(every4, "flashh", -40));
            Check("bilerek-boz: bilinmeyen efekt → atomik hata, hiçbir efekt eklenmedi", !bad.Ok && bad.Errors[0].Code == ErrorCodes.UnknownEffect && !s2.Document.AllItems().Any());

            // AnalysisReports.Place: güven denetimi
            var docP = s2.Document;
            var media = new MediaRef { Id = "md_1", Kind = MediaRef.AudioKind, Path = "x.wav" };
            var input = new AnalysisInput { Doc = docP };
            var q = new BeatsQuery { Source = new AnalyzedMedia { Media = media, Analysis = G45FakeAnalysis(0.1, 500) }, All = beats, Selected = every4 };
            EditorSession outSession; JArray outBatch;
            CommandResult low = AnalysisReports.Place(input, q, G45Effects, null, "flash", -40, 0.3, out outSession, out outBatch);
            Check("bilerek-boz: düşük güvende (0,1 < 0,3) LOW_CONFIDENCE, komut üretilmedi", !low.Ok && low.Errors[0].Code == AnalysisReports.LowConfidenceCode && outBatch.Count == 0 && !docP.AllItems().Any());
            q.Source.Analysis.Confidence = 0.9;
            CommandResult good = AnalysisReports.Place(input, q, G45Effects, null, "flash", -40, 0.3, out outSession, out outBatch);
            Check("G45 yeterli güvende yerleştirme çalışır (4 efekt)", good.Ok && outBatch.Count == 4 && outSession.Document.AllItems().Count() == 4);
            CommandResult forced = AnalysisReports.Place(new AnalysisInput { Doc = G45Videoless(20000).Document }, new BeatsQuery { Source = new AnalyzedMedia { Media = media, Analysis = G45FakeAnalysis(0.05) }, Selected = every4 },
                G45Effects, "m", null, 0, 0.0, out outSession, out outBatch);
            Check("G45 minConfidence=0: düşük güvende de zorlanır (4 işaret)", forced.Ok && outSession.Document.Markers.Count == 4);
            CommandResult noProject = AnalysisReports.Place(new AnalysisInput(), q, G45Effects, null, "flash", -40, 0.3, out outSession, out outBatch);
            Check("bilerek-boz: tek dosya girdisinde (proje yok) yerleştirme reddedilir", !noProject.Ok);
        }

        // ---------------------------------------------------------------- Lint (render'sız)

        private static void G45_LintStatic()
        {
            Section("G45-4 lint: render'sız kontroller (her biri iyi/kötü çift)");
            // art arda aynı efekt
            EditorSession a = G45Videoless(); G45Effect(a, "shake", 1000); G45Effect(a, "shake", 1200);
            EditorSession a2 = G45Videoless(); G45Effect(a2, "shake", 1000); G45Effect(a2, "shake", 1400);
            Check("G45 lint stacked_effect: 200 ms arayla aynı efekt → uyarı", G45Has(ProjectLint.CheckStatic(a.Document), "stacked_effect", "warning"));
            Check("bilerek-boz: 400 ms arayla (≥ 300) uyarı YOK", !G45Has(ProjectLint.CheckStatic(a2.Document), "stacked_effect"));

            // 60 sn'de aynı efekt > 2
            EditorSession b = G45Videoless(60000); foreach (int t in new[] { 1000, 5000, 9000 }) G45Effect(b, "shake", t);
            EditorSession b2 = G45Videoless(60000); foreach (int t in new[] { 1000, 5000 }) G45Effect(b2, "shake", t);
            EditorSession b3 = G45Videoless(60000); foreach (int t in new[] { 1000, 5000, 9000, 13000, 17000 }) G45Effect(b3, "vignette", t);
            Check("G45 lint repeated_effect: 3 kez 'shake' / 60 sn → uyarı", G45Has(ProjectLint.CheckStatic(b.Document), "repeated_effect", "warning"));
            Check("bilerek-boz: 2 kez 'shake' → YOK", !G45Has(ProjectLint.CheckStatic(b2.Document), "repeated_effect"));
            Check("bilerek-boz: sürekli efekt 'vignette' 5 kez → YOK (muaf liste)", !G45Has(ProjectLint.CheckStatic(b3.Document), "repeated_effect"));

            // saniyede > 3 darbe
            EditorSession c5 = G45Videoless(); foreach (int t in new[] { 1000, 1200, 1400, 1600, 1800 }) G45Effect(c5, "flash", t);
            EditorSession c3 = G45Videoless(); foreach (int t in new[] { 1000, 1300, 1600 }) G45Effect(c3, "flash", t);
            EditorSession c4 = G45Videoless(); foreach (int t in new[] { 1000, 1400, 1800, 2200 }) G45Effect(c4, "flash", t);
            EditorSession cMix = G45Videoless(); G45Effect(cMix, "flash", 1000); G45Effect(cMix, "zoompunch", 1250); G45Effect(cMix, "shockring", 1500); G45Effect(cMix, "strobe", 1750);
            List<LintFinding> f5 = ProjectLint.CheckStatic(c5.Document);
            Check("G45 lint flash_rate: saniyede 5 flaş → warning (ışığa duyarlılık, 334 ms önerisi)", G45Has(f5, "flash_rate", "warning") && f5.First(x => x.Kind == "flash_rate").Message.Contains("334 ms"));
            Check("bilerek-boz: saniyede 3 flaş → YOK (sınır 'fazla')", !G45Has(ProjectLint.CheckStatic(c3.Document), "flash_rate"));
            Check("bilerek-boz: 400 ms aralıkla 4 flaş (saniyede en çok 3) → YOK", !G45Has(ProjectLint.CheckStatic(c4.Document), "flash_rate"));
            Check("G45 lint: flash + zoompunch + shockring + strobe karışık 4 darbe/sn → warning", G45Has(ProjectLint.CheckStatic(cMix.Document), "flash_rate"));

            // boş aralık
            EditorSession g = G45Videoless(); G45ImageClip(g, 0, 2000); G45ImageClip(g, 4000, 2000);
            EditorSession g2 = G45Videoless(4000); G45ImageClip(g2, 0, 2000); G45ImageClip(g2, 2000, 2000);
            List<LintFinding> gf = ProjectLint.CheckStatic(g.Document);
            Check("G45 lint gap: 2000–4000 arası boş → uyarı, atMs 2000", G45Has(gf, "gap", "warning") && gf.First(x => x.Kind == "gap").AtMs == 2000, string.Join("|", gf.Select(x => x.Kind + "@" + x.AtMs)));
            Check("bilerek-boz: bitişik klipler → boşluk YOK", !G45Has(ProjectLint.CheckStatic(g2.Document), "gap"));
            Check("bilerek-boz: görüntü öğesi hiç yoksa (videosuz boş proje) boşluk bildirilmez", !G45Has(ProjectLint.CheckStatic(G45Videoless().Document), "gap"));
            // ses klibi görüntüden uzunsa sonda boşluk
            EditorSession ga = G45Videoless(); G45ImageClip(ga, 0, 2000);
            string wav = Path.Combine(_g45Dir, "ton.wav"); if (!File.Exists(wav)) G45WriteWav(wav, G45Tone(6, -14));
            ga.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 6000 });
            ga.Execute("addClip", new JObject { ["media"] = ga.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind).Id, ["startMs"] = 0 });
            Check("G45 lint gap: ses 6 sn, görüntü 2 sn → 2000–6000 sonda boşluk", ProjectLint.CheckStatic(ga.Document).Any(x => x.Kind == "gap" && x.AtMs == 2000));

            // tekdüze
            EditorSession mono = G45Videoless(); for (int i = 0; i < 6; i++) G45ImageClip(mono, i * 2000, i == 2 ? 2100 : 2000);
            EditorSession varied = G45Videoless(); long cur = 0; foreach (long len in new long[] { 500, 3000, 1200, 4500, 800, 2500 }) { G45ImageClip(varied, cur, len); cur += len; }
            Check("G45 lint monotone: 6 klibin 6'sı ~2000 ms (±250) → uyarı", G45Has(ProjectLint.CheckStatic(mono.Document), "monotone", "warning"));
            Check("bilerek-boz: farklı süreli 6 klip → YOK", !G45Has(ProjectLint.CheckStatic(varied.Document), "monotone"));
            EditorSession few = G45Videoless(); for (int i = 0; i < 3; i++) G45ImageClip(few, i * 2000, 2000);
            Check("bilerek-boz: 3 klip (en az 5 gerekir) → YOK", !G45Has(ProjectLint.CheckStatic(few.Document), "monotone"));

            // sessizlikte darbe (analizle)
            EditorSession sp = G45Videoless(); G45ImageClip(sp, 0, 10000);
            sp.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 10000 });
            sp.Execute("addClip", new JObject { ["media"] = sp.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind).Id, ["startMs"] = 0 });
            G45Effect(sp, "flash", 4000); G45Effect(sp, "flash", 8500);
            var fake = G45FakeAnalysis(0.9, 500); fake.Silences.Clear(); fake.Silences.Add(new SilenceSpan { StartMs = 3000, EndMs = 6000 });
            var ams = new List<AnalyzedMedia> { new AnalyzedMedia { Media = sp.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind), Analysis = fake, CoverageMs = 10000 } };
            List<LintFinding> spf = ProjectLint.CheckStatic(sp.Document, ams);
            Check("G45 lint pulse_in_silence: uzun sessizlikte (3000–6000) başlayan flaş → bilgi; sessizlik dışındaki yok", spf.Count(x => x.Kind == "pulse_in_silence") == 1 && spf.First(x => x.Kind == "pulse_in_silence").AtMs == 4000);

            // sıralı çıktı + üst sınır
            EditorSession many = G45Videoless(60000); for (int i = 0; i < 40; i++) G45Effect(many, "shake", 1000 + i * 100);
            List<LintFinding> mf = ProjectLint.CheckStatic(many.Document);
            Check("G45 lint: çok bulguda tür başına en çok 20 + 've N daha' özeti", mf.Count(x => x.Kind == "stacked_effect") == 21 && mf.Last(x => x.Kind == "stacked_effect").Message.Contains("daha"));
            Check("G45 lint çıktısı makinece okunur: kind, severity ∈ {error,warning,info}, Türkçe message", f5.All(x => (x.Severity == "error" || x.Severity == "warning" || x.Severity == "info") && x.Message.Length > 20 && x.ToJObject()["kind"] != null));
            EditorSession big = G45Videoless(600000); for (int i = 0; i < 300; i++) G45Effect(big, i % 2 == 0 ? "flash" : "shake", 1000 + i * 1500);
            var sw = Stopwatch.StartNew();
            ProjectLint.CheckStatic(big.Document);
            sw.Stop();
            Check("G45 lint 300 efektli projede render'sız ≤ 200 ms (" + sw.ElapsedMilliseconds + " ms; yalnız lint ölçüldü)", sw.ElapsedMilliseconds <= 200);
        }

        // ---------------------------------------------------------------- Lint (render'lı)

        private static void G45_LintRendered()
        {
            Section("G45-5 lint: render'lı kontroller (≤ 480p, ilk/son kare, donmuş görüntü, çıktı sesi)");
            // siyah ilk kare
            EditorSession black = G45Videoless(3000);
            var sw = Stopwatch.StartNew();
            List<LintFinding> bf = ProjectLint.CheckRendered(black.Document, G45Effects);
            sw.Stop();
            Check("G45 lint: tamamen siyah proje → ERROR first_frame_black (ve last_frame_black uyarısı)", G45Has(bf, "first_frame_black", "error") && G45Has(bf, "last_frame_black", "warning"), string.Join("|", bf.Select(x => x.Kind)));
            Check("G45 first_frame_black mesajı Türkçe: ne yanlış + nasıl düzelir", bf.First(x => x.Kind == "first_frame_black").Message.Contains("siyah") && bf.First(x => x.Kind == "first_frame_black").Message.Contains("koyun"));

            // renkli ama durağan görüntü → donmuş
            EditorSession still = G45Videoless(4000); G45ImageClip(still, 0, 4000);
            List<LintFinding> sf = ProjectLint.CheckRendered(still.Document, G45Effects);
            Check("G45 lint: 4 sn durağan görüntü → frozen_frame uyarısı, ilk/son kare hatası YOK", G45Has(sf, "frozen_frame", "warning") && !G45Has(sf, "first_frame_black") && !G45Has(sf, "last_frame_black"), string.Join("|", sf.Select(x => x.Kind + "@" + x.AtMs)));

            // hareketli görüntü → temiz (bilerek-boz çifti)
            EditorSession moving = G45Videoless(4000); string clip = G45ImageClip(moving, 0, 4000);
            CommandResult ka = moving.Execute("applyAnimation", new JObject { ["id"] = clip, ["preset"] = "kenBurns" });
            List<LintFinding> mf = ProjectLint.CheckRendered(moving.Document, G45Effects);
            Check("bilerek-boz: kenBurns ile hareketli aynı görüntü → donmuş kare YOK, error YOK (" + sw.ElapsedMilliseconds + " ms siyah proje render'ı dahil)", ka.Ok && !G45Has(mf, "frozen_frame") && !mf.Any(x => x.Severity == "error"), string.Join("|", mf.Select(x => x.Kind)));

            // çıktı sesi: yüksek (tepe), sessiz, hedefte
            Func<double, List<LintFinding>> withTone = dbfs =>
            {
                string w = Path.Combine(_g45Dir, "ton_" + ((int)(dbfs * 10)).ToString(CultureInfo.InvariantCulture) + ".wav");
                G45WriteWav(w, G45Tone(4, dbfs));
                EditorSession s = G45Videoless(4000);
                string cl = G45ImageClip(s, 0, 4000);
                s.Execute("applyAnimation", new JObject { ["id"] = cl, ["preset"] = "kenBurns" });
                s.Execute("addMedia", new JObject { ["path"] = w, ["kind"] = "audio", ["durationMs"] = 4000 });
                s.Execute("addClip", new JObject { ["media"] = s.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind).Id, ["startMs"] = 0 });
                return ProjectLint.CheckRendered(s.Document, G45Effects);
            };
            List<LintFinding> loud = withTone(-0.3), quiet = withTone(-40), target = withTone(-14);
            Check("G45 lint: −0,3 dBFS ses → true_peak uyarısı (> −1 dBTP)", G45Has(loud, "true_peak", "warning"), string.Join("|", loud.Select(x => x.Kind)));
            Check("G45 lint: −40 dBFS ses → output_loudness bilgisi (−14 LUFS ±2 dışı)", G45Has(quiet, "output_loudness", "info") && !G45Has(quiet, "true_peak"), string.Join("|", quiet.Select(x => x.Kind)));
            Check("bilerek-boz: −14 dBFS ses (≈ −14 LUFS) → ne ses yüksekliği ne tepe bulgusu", !G45Has(target, "output_loudness") && !G45Has(target, "true_peak"), string.Join("|", target.Select(x => x.Kind + ":" + x.Message)));
            Check("bilerek-boz: ses yoksa (sessiz proje) ses bulgusu yok", !G45Has(mf, "output_loudness") && !G45Has(mf, "true_peak"));

            // geçici dosya temizliği
            int leftover = Directory.GetFiles(Path.GetTempPath(), "vfxlint_*.mp4").Length;
            Check("G45 lint geçici render dosyaları silindi (%TEMP%\\vfxlint_*.mp4 = " + leftover + ")", leftover == 0);

            // render edilemeyen proje: istisna değil bulgu
            var empty = ProjectDocument.CreateEmpty(new FrameRate(30, 1));
            List<LintFinding> ef = ProjectLint.CheckRendered(empty, G45Effects);
            Check("bilerek-boz: çizilecek şey yok → render_failed bulgusu (istisna yok)", G45Has(ef, "render_failed", "error"));

            // iptal
            using (var cts = new System.Threading.CancellationTokenSource())
            {
                cts.Cancel();
                Check("G45 lint iptali: önceden iptal edilmiş belirteç OperationCanceledException", Throws(() => ProjectLint.CheckRendered(still.Document, G45Effects, null, cts.Token)));
            }
        }

        // ---------------------------------------------------------------- Moments

        private static void G45_Moments()
        {
            Section("G45-6 moments: en önemli anlar");
            EditorSession s = G45Videoless(20000);
            G45ImageClip(s, 0, 20000);
            string wav = Path.Combine(_g45Dir, "ton.wav");
            s.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 6000 });
            s.Execute("addClip", new JObject { ["media"] = s.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind).Id, ["startMs"] = 1000 });
            G45Effect(s, "shake", 2000); G45Effect(s, "flash", 9000); G45Effect(s, "zoompunch", 15000);
            MediaRef audio = s.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind);
            var fake = G45FakeAnalysis(0.9, 500, 1000, 1500, 2000, 2500, 3000, 3500, 4000, 4500, 5000);   // accent: i == 4 (kaynak 2500 → proje 3500)
            fake.Loudness = new LoudnessResult { IntegratedLufs = -14, Lra = 3, TruePeakDbtp = -3 };
            fake.Loudness.ShortTerm.Add(new LoudnessPoint { AtMs = 1000, Lufs = -30 });
            fake.Loudness.ShortTerm.Add(new LoudnessPoint { AtMs = 4000, Lufs = -8 });   // en yüksek: kaynak 4000 → proje 5000
            var ams = new List<AnalyzedMedia> { new AnalyzedMedia { Media = audio, Analysis = fake, CoverageMs = 6000 } };

            List<Moment> m = Moments.Find(s.Document, ams, 6);
            Check("G45 moments: en güçlü accent vuruş (proje 3500) 'güçlü vuruş' nedeniyle listede", m.Any(x => Math.Abs(x.AtMs - 3500) <= 250 && x.Reasons.Any(r => r.Contains("güçlü vuruş"))), string.Join("|", m.Select(x => x.AtMs + ":" + string.Join("+", x.Reasons))));
            Check("G45 moments: en yüksek ses anı (−8 LUFS, ölçüm 5000'de biten 400 ms → 4600) listede", m.Any(x => x.Reasons.Any(r => r.Contains("en yüksek ses"))));
            Check("G45 moments: efekt başlangıçları (2000, 9000, 15000) kalan yeri doldurur", m.Count(x => x.Reasons.Any(r => r.Contains("efekt başlangıcı"))) >= 2);
            Check("G45 moments: zamana göre sıralı, en çok count tane, hepsinin nedeni var", m.Count <= 6 && m.Select(x => x.AtMs).SequenceEqual(m.Select(x => x.AtMs).OrderBy(t => t)) && m.All(x => x.Reasons.Count > 0));
            Check("G45 moments count=1: tek an (öncelik: accent vuruş)", Moments.Find(s.Document, ams, 1).Count == 1 && Moments.Find(s.Document, ams, 1)[0].Reasons.Any(r => r.Contains("güçlü vuruş")));
            Check("bilerek-boz: count=0 ArgumentException", Throws(() => Moments.Find(s.Document, ams, 0)));
            Check("bilerek-boz: analiz yoksa yalnız efekt anları (vuruş/ses nedeni YOK)", Moments.Find(s.Document, new List<AnalyzedMedia>(), 6).All(x => x.Reasons.All(r => r.Contains("efekt"))));
            // 250 ms'den yakın anlar birleşir
            EditorSession close = G45Videoless(); G45Effect(close, "shake", 3000); G45Effect(close, "flash", 3100);
            List<Moment> cm = Moments.Find(close.Document, new List<AnalyzedMedia>(), 6);
            Check("G45 moments: 100 ms arayla iki an birleşir, iki neden birlikte", cm.Count == 1 && cm[0].Reasons.Count == 2);
        }
    }
}
