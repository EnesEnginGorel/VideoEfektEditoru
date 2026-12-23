using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G77: snapCutsToBeats (kesmeleri vuruşa hizala) + müzik yapısı (analiz JSON'u, işaret koyma).
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi reddedilmeli, bilinen İYİ geçmeli.
    internal static partial class Program
    {
        private static void T_G77()
        {
            _g46Dir = Path.Combine(_outDir, "G77");
            Directory.CreateDirectory(_g46Dir);
            _g45Dir = _g46Dir;
            G77_SnapMoves();
            G77_SnapLimits();
            G77_SnapSpeed();
            G77_SnapErrors();
            G77_Structure();
        }

        // ---------------------------------------------------------------- yardımcılar

        /// <summary>Sahte 60 sn'lik video medyası + vuruşları 500 ms aralıklı (ilk 500 ms) sahte müzik klibi (0'da, 30 sn).</summary>
        private static EditorSession G77Session(out string videoMedia)
        {
            EditorSession s = G45Videoless(30000);
            CommandResult m = s.Execute("addMedia", new JObject { ["path"] = Path.Combine(_g46Dir, "video.mp4"), ["durationMs"] = 60000, ["width"] = 1920, ["height"] = 1080 });
            if (!m.Ok) throw new InvalidOperationException("addMedia: " + m.Errors[0]);
            videoMedia = m.CreatedIds[0];
            string wav = G46FakeAudio("g77_vurus", 30000, 0.9, 500, 500);
            CommandResult am = s.Execute("addMedia", new JObject { ["path"] = wav, ["durationMs"] = 30000 });
            if (!am.Ok) throw new InvalidOperationException("addMedia (ses): " + am.Errors[0]);
            CommandResult ac = s.Execute("addClip", new JObject { ["media"] = am.CreatedIds[0], ["startMs"] = 0 });
            if (!ac.Ok) throw new InvalidOperationException("addClip (ses): " + ac.Errors[0]);
            Tick(5000);
            return s;
        }

        private static string G77Clip(EditorSession s, string media, long start, long inMs, long outMs, double speed = 1.0)
        {
            CommandResult c = s.Execute("addClip", new JObject { ["media"] = media, ["startMs"] = start, ["inMs"] = inMs, ["outMs"] = outMs });
            if (!c.Ok) throw new InvalidOperationException("addClip: " + c.Errors[0]);
            if (speed != 1.0)
            {
                CommandResult sp = s.Execute("setClip", new JObject { ["id"] = c.CreatedIds[0], ["speed"] = speed });
                if (!sp.Ok) throw new InvalidOperationException("setClip: " + sp.Errors[0]);
            }
            return c.CreatedIds[0];
        }

        private static List<ClipItem> G77Video(EditorSession s)
        {
            return s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).ToList();
        }

        /// <summary>İzde boşluk ya da bindirme yok: her klibin başı öncekinin sonu.</summary>
        private static bool G77Seamless(EditorSession s)
        {
            List<ClipItem> cl = G77Video(s);
            for (int i = 1; i < cl.Count; i++) if (cl[i].StartMs != Timeline.ClipEndMs(cl[i - 1])) return false;
            return true;
        }

        private static string G77Cuts(EditorSession s)
        {
            return string.Join(",", G77Video(s).Skip(1).Select(c => c.StartMs));
        }

        // ---------------------------------------------------------------- 1. kesmeler vuruşa oturur

        private static void G77_SnapMoves()
        {
            Section("G77-1 snapCutsToBeats: 4 klip, 3 kesme, vuruşlar 500 ms aralıkla (500, 1000, …)");
            string vm;
            EditorSession s = G77Session(out vm);
            string c1 = G77Clip(s, vm, 0, 1000, 5060);        // 0–4060
            string c2 = G77Clip(s, vm, 4060, 20000, 22990);   // 4060–7050
            string c3 = G77Clip(s, vm, 7050, 30000, 36000);   // 7050–13050
            string c4 = G77Clip(s, vm, 13050, 5000, 10000);   // 13050–18050
            CommandResult tr = s.Execute("addTransition", new JObject { ["fromClip"] = c1, ["toClip"] = c2, ["transition"] = "push", ["durationMs"] = 200 });
            Check("G77 kurulum: ilk kesmede geçiş var", tr.Ok && G77Video(s)[0].Id == c1, tr.Ok ? "" : tr.Errors[0].ToString());
            long endBefore = Timeline.ProjectDurationMs(s.Document);
            string before = s.Document.ToJson();
            int hist = s.History.Count;

            CommandResult r = s.Execute("snapCutsToBeats", new JObject());
            List<ClipItem> cl = G77Video(s);
            Check("G77 üç kesme de vuruşta (4000, 7000, 13000): " + G77Cuts(s), r.Ok && G77Cuts(s) == "4000,7000,13000", r.Ok ? string.Join("|", r.Warnings) : r.Errors[0].ToString());
            Check("G77 izde boşluk/bindirme yok, proje süresi aynı (" + endBefore + ")", G77Seamless(s) && Timeline.ProjectDurationMs(s.Document) == endBefore && Timeline.ClipEndMs(cl[3]) == 18050);
            Check("G77 kaynak payı Δ kadar kaydı: c1 out 5060→5000, c2 in 20000→19940 / out 22990→22940, c3 in 30000→29950 / out 36000→35950, c4 in 5000→4950",
                cl[0].OutMs == 5000 && cl[0].InMs == 1000 && cl[1].InMs == 19940 && cl[1].OutMs == 22940 && cl[2].InMs == 29950 && cl[2].OutMs == 35950 && cl[3].InMs == 4950 && cl[3].OutMs == 10000,
                string.Join(" ", cl.Select(c => c.InMs + "–" + c.OutMs)));
            Check("G77 aynı kaynak karesi aynı yerde: vuruş anında (4000) c2'nin kaynak anı, eski kesme anındaki (4060) kaynak anıyla aynı",
                Math.Abs(Timeline.SourceMs(cl[1], 4000) - 19940) < 1e-6 && Math.Abs(Timeline.SourceMs(cl[1], 4060) - 20000) < 1e-6);
            TransitionItem ti = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Transitions.FirstOrDefault();
            Check("G77 kesmedeki geçiş kesmeyle birlikte kaydı (silinmedi, hâlâ komşu)", ti != null && ti.FromClip == c1 && ti.ToClip == c2 && TransitionRules.AreAdjacent(cl[0], cl[1]) && !r.Warnings.Any(w => w.Contains("geçiş")),
                string.Join("|", r.Warnings));
            Check("G77 geçmiş: tek satır 'snapCutsToBeats · 3 kesme vuruşa hizalandı'", s.History.Count == hist + 1 && s.History.Last().Label == "snapCutsToBeats · 3 kesme vuruşa hizalandı", s.History.Last().Label);
            string after = s.Document.ToJson();
            s.Undo();
            Check("G77 tek geri al: belge BAYT BAYT ilk hâl", s.Document.ToJson() == before);
            s.Redo();
            Check("G77 yinele: BAYT BAYT aynı sonuç", s.Document.ToJson() == after);

            CommandResult again = s.Execute("snapCutsToBeats", new JObject());
            Check("G77 ikinci çalıştırma: zaten vuruşta, belge değişmedi + uyarı", again.Ok && s.Document.ToJson() == after && again.Warnings.Any(w => w.Contains("zaten")), string.Join("|", again.Warnings));
            Check("bilerek-boz: hizalanmamış kesme (4060) vuruşta değildi: 'önce' ile 'sonra' farklı", before != after && !before.Contains("\"startMs\": 4000"));

            // ids: yalnız seçilen GİREN klibin kesmesi
            s.Undo(); s.Undo();
            CommandResult one = s.Execute("snapCutsToBeats", new JObject { ["ids"] = new JArray(c3) });
            Check("G77 ids ile yalnız c3'ün kesmesi (7050→7000) kaydı, ötekiler yerinde: " + G77Cuts(s), one.Ok && G77Cuts(s) == "4060,7000,13050" && G77Seamless(s), one.Ok ? "" : one.Errors[0].ToString());
            s.Undo();
            CommandResult byTrack = s.Execute("snapCutsToBeats", new JObject { ["track"] = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Id });
            Check("G77 track ile hepsi: " + G77Cuts(s), byTrack.Ok && G77Cuts(s) == "4000,7000,13000", byTrack.Ok ? "" : byTrack.Errors[0].ToString());
        }

        // ---------------------------------------------------------------- 2. sınırlar: uzak vuruş, tutamak

        private static void G77_SnapLimits()
        {
            Section("G77-2 sınırlar: maxShiftMs dışı kesme ve tutamaksız kesme taşınmaz + uyarı");
            string vm;
            EditorSession s = G77Session(out vm);
            string c1 = G77Clip(s, vm, 0, 1000, 8140);        // 0–7140: en yakın vuruş 7000 (−140: 120'den uzak)
            string c2 = G77Clip(s, vm, 7140, 20000, 23960);   // 7140–11100: en yakın vuruş 11000 (−100)
            string c3 = G77Clip(s, vm, 11100, 0, 3000);       // c3 inMs = 0: sola uzatmak için kaynakta pay YOK
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            CommandResult r = s.Execute("snapCutsToBeats", new JObject());
            Check("G77 hiçbir kesme taşınmadı, belge BAYT BAYT aynı (diğer niyet komutları gibi geçmişte boş bir adım açılır)", r.Ok && s.Document.ToJson() == before, r.Ok ? "" : r.Errors[0].ToString());
            Check("G77 uzak kesme: uyarı 'vuruş 140 ms uzakta (en çok 120 ms ...maxShiftMs'", r.Warnings.Any(w => w.Contains("140 ms uzakta") && w.Contains("120") && w.Contains("maxShiftMs")), string.Join("|", r.Warnings));
            Check("G77 tutamaksız kesme: uyarı kaynakta yeterli malzeme (tutamak) yok", r.Warnings.Any(w => w.Contains(c3) && w.Contains("tutamak")), string.Join("|", r.Warnings));

            CommandResult wide = s.Execute("snapCutsToBeats", new JObject { ["maxShiftMs"] = 200 });
            Check("G77 maxShiftMs 200: uzak kesme taşındı (7140→7000), tutamaksız yerinde (11100→11100 kalır): " + G77Cuts(s),
                wide.Ok && G77Cuts(s) == "7000,11100" && G77Seamless(s) && wide.Warnings.Any(w => w.Contains("tutamak")), wide.Ok ? string.Join("|", wide.Warnings) : wide.Errors[0].ToString());

            // Kaynağın SONUNDA biten klip: sağa uzatmak için pay yok
            EditorSession e = G77Session(out vm);
            G77Clip(e, vm, 0, 54040, 60000);     // 0–5960, kaynak 60000'de bitiyor; en yakın vuruş 6000 (+40) → sonu 60040'a uzanmalı
            G77Clip(e, vm, 5960, 1000, 4000);
            string endBefore = e.Document.ToJson();
            CommandResult er = e.Execute("snapCutsToBeats", new JObject());
            Check("G77 kaynağın sonunda biten klip sağa uzatılamaz: taşınmadı, uyarıda eksik 40 ms yazar", er.Ok && e.Document.ToJson() == endBefore && er.Warnings.Any(w => w.Contains("sonda 40 ms eksik")), string.Join("|", er.Warnings));
        }

        // ---------------------------------------------------------------- 3. hız

        private static void G77_SnapSpeed()
        {
            Section("G77-3 hızlı klip: kaynak payı = proje Δ × hız");
            string vm;
            EditorSession s = G77Session(out vm);
            string a = G77Clip(s, vm, 0, 1000, 5060);                 // 0–4060, hız 1
            string b = G77Clip(s, vm, 4060, 20000, 26200, 2.0);       // 4060–7160: 6200 ms kaynak / 2
            string c = G77Clip(s, vm, 7160, 40000, 44000);            // 7160–11160
            long endBefore = Timeline.ProjectDurationMs(s.Document);
            CommandResult r = s.Execute("snapCutsToBeats", new JObject { ["ids"] = new JArray(b) });
            List<ClipItem> cl = G77Video(s);
            Check("G77 hızlı klip (2×): kesme 4060→4000 (Δ −60), klibin kaynak başı 120 ms geri (20000→19880), sonu aynı, uzunluk 3160: " + cl[1].InMs + "–" + cl[1].OutMs,
                r.Ok && cl[1].StartMs == 4000 && cl[1].InMs == 19880 && cl[1].OutMs == 26200 && Timeline.ClipLengthMs(cl[1]) == 3160, r.Ok ? string.Join("|", r.Warnings) : r.Errors[0].ToString());
            Check("G77 hızlı klipte de boşluk/bindirme yok, proje süresi aynı", G77Seamless(s) && Timeline.ProjectDurationMs(s.Document) == endBefore && cl[0].OutMs == 5000);
            // Hız anahtarlı klip: kaynak payı hesaplanamaz → taşınmaz + uyarı (b son klip: anahtar uzunluğu değiştirse de bindirme olmaz)
            EditorSession k = G77Session(out vm);
            G77Clip(k, vm, 0, 1000, 5060);
            string kb = G77Clip(k, vm, 4060, 20000, 26200, 2.0);
            CommandResult kf1 = k.Execute("setKeyframe", new JObject { ["id"] = kb, ["path"] = "speed", ["tMs"] = 0, ["v"] = 2.0 });
            CommandResult kf = k.Execute("setKeyframe", new JObject { ["id"] = kb, ["path"] = "speed", ["tMs"] = 500, ["v"] = 3.0 });
            if (kf1.Ok && kf.Ok)
            {
                string before = k.Document.ToJson();
                CommandResult rk = k.Execute("snapCutsToBeats", new JObject());
                Check("bilerek-boz: hızı anahtarlı klibin kesmesi taşınmaz, uyarı 'hızı anahtarlı'", rk.Ok && k.Document.ToJson() == before && rk.Warnings.Any(w => w.Contains("hızı anahtarlı")), rk.Ok ? string.Join("|", rk.Warnings) : rk.Errors[0].ToString());
            }
            else Check("G77 hız anahtarı konabildi (kurulum)", false, (kf1.Ok ? kf : kf1).Errors[0].Message);
        }

        // ---------------------------------------------------------------- 4. hatalar

        private static void G77_SnapErrors()
        {
            Section("G77-4 hatalar: analiz yok, kilitli iz, bilinmeyen kimlik, yanlış iz türü");
            string vm;
            EditorSession s = G77Session(out vm);
            G77Clip(s, vm, 0, 1000, 5060);
            string c2 = G77Clip(s, vm, 4060, 20000, 22990);
            string vtrack = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Id;
            string atrack = s.Document.Tracks.First(t => t.Kind == ProjectDocument.AudioKind).Id;

            string before = s.Document.ToJson();
            ExpectError(s, "G77 olmayan klip: NOT_FOUND + yakın kimlik önerisi", "snapCutsToBeats", "{\"ids\":[\"cl_99\"]}", ErrorCodes.NotFound, "cl_", "ids");
            ExpectError(s, "G77 olmayan iz: NOT_FOUND + video izleri", "snapCutsToBeats", "{\"track\":\"trk_99\"}", ErrorCodes.NotFound, vtrack, "track");
            ExpectError(s, "G77 ses izi verilirse: video izi iste", "snapCutsToBeats", "{\"track\":\"" + atrack + "\"}", ErrorCodes.InvalidValue, vtrack, "track");
            Check("G77 hatalarda belge değişmedi", s.Document.ToJson() == before);

            s.Execute("setTrack", new JObject { ["id"] = vtrack, ["locked"] = true });
            ExpectError(s, "G77 kilitli iz: TRACK_LOCKED + kilidi açma ipucu", "snapCutsToBeats", "{\"track\":\"" + vtrack + "\"}", ErrorCodes.TrackLocked, "locked", null);
            ExpectError(s, "G77 kilitli izdeki klip (ids): TRACK_LOCKED", "snapCutsToBeats", "{\"ids\":[\"" + c2 + "\"]}", ErrorCodes.TrackLocked, "locked", null);
            CommandResult implicitLock = s.Execute("snapCutsToBeats", new JObject());
            Check("G77 kapsam verilmediyse kilitli iz atlanır + uyarı (hata değil)", implicitLock.Ok && implicitLock.Warnings.Any(w => w.Contains("kilitli")), implicitLock.Ok ? "" : implicitLock.Errors[0].ToString());
            s.Execute("setTrack", new JObject { ["id"] = vtrack, ["locked"] = false });

            // Analiz yok: ses klibi kaldırılınca (ya da hiç eklenmeyince) anlaşılır hata
            EditorSession bare = G45Videoless(30000);
            CommandResult m = bare.Execute("addMedia", new JObject { ["path"] = Path.Combine(_g46Dir, "video.mp4"), ["durationMs"] = 60000, ["width"] = 1920, ["height"] = 1080 });
            G77Clip(bare, m.CreatedIds[0], 0, 1000, 5060);
            G77Clip(bare, m.CreatedIds[0], 4060, 20000, 22990);
            string bareBefore = bare.Document.ToJson();
            CommandResult none = bare.Execute("snapCutsToBeats", new JObject());
            Check("bilerek-boz: analiz/ses yokken anlaşılır hata + ipucu (önce analiz), belge değişmez",
                !none.Ok && !string.IsNullOrEmpty(none.Errors[0].Message) && (none.Errors[0].Hint ?? "").Length > 0 && bare.Document.ToJson() == bareBefore, none.Ok ? "başarılı oldu" : none.Errors[0].Code + ": " + none.Errors[0].Message + " | " + none.Errors[0].Hint);
        }

        // ---------------------------------------------------------------- 5. yapı: JSON ve işaret

        private static void G77_Structure()
        {
            Section("G77-5 müzik yapısı: analiz JSON'u gidiş-dönüş, sürüm 5, işaret koyma (tek Batch, proje zamanı)");
            Check("G77/G99 analiz sürümü 6 (önbellek yenilenir)", AudioAnalyzer.Version == 6, AudioAnalyzer.Version.ToString());

            var a = new MediaAnalysis { HasAudio = true, Bpm = 120, Confidence = 0.9, SourceDurationMs = 40000 };
            a.Beats.Add(new BeatInfo { AtMs = 500, Strength = 0.5, Downbeat = true });
            a.Levels = new LevelEnvelope { Full = new byte[10], Bass = new byte[10], Mid = new byte[10], High = new byte[10] };
            a.Structure = new MusicStructure();
            a.Structure.Sections.Add(new MusicSection { StartMs = 0, EndMs = 8000, Kind = "intro", Energy = 0.05 });
            a.Structure.Sections.Add(new MusicSection { StartMs = 8000, EndMs = 16000, Kind = "build", Energy = 0.2 });
            a.Structure.Sections.Add(new MusicSection { StartMs = 16000, EndMs = 32000, Kind = "drop", Energy = 0.6 });
            a.Structure.Sections.Add(new MusicSection { StartMs = 32000, EndMs = 40000, Kind = "outro", Energy = 0.1 });
            a.Structure.Drops.Add(new MusicDrop { AtMs = 16000, Strength = 0.9 });
            string json = a.ToJson();
            MediaAnalysis back = MediaAnalysis.TryParse(json);
            Check("G77 analiz JSON'u gidiş-dönüş: bölüm/drop alanları aynı, BAYT BAYT aynı yazım", back != null && back.Structure != null && back.Structure.Sections.Count == 4 && back.Structure.Drops.Count == 1
                && back.Structure.Sections[2].Kind == "drop" && back.Structure.Drops[0].AtMs == 16000 && back.ToJson() == json);
            Check("G77 JSON'da audio.structure.sections[].startMs/endMs/kind/energy ve drops[].atMs/strength var",
                JObject.Parse(json)["audio"]["structure"]["sections"][0]["kind"] != null && JObject.Parse(json)["audio"]["structure"]["drops"][0]["strength"] != null);
            JObject old = JObject.Parse(json); old["analyzerVersion"] = 4;
            Check("bilerek-boz: eski sürüm (4) analiz dosyası geçersiz sayılır (yeniden hesaplanır)", MediaAnalysis.TryParse(old.ToString()) == null);
            a.Structure = null;
            MediaAnalysis noStruct = MediaAnalysis.TryParse(a.ToJson());
            Check("G77 elle kurulmuş (yapısız) analiz okunur, Structure null (eski sandbox'lar bozulmaz)", noStruct != null && noStruct.Structure == null);
            a.Structure = back.Structure;

            // Proje: ses klibi 2000 ms'de başlıyor → işaretler +2000
            EditorSession s = G45Videoless(60000);
            string wav = Path.Combine(_g46Dir, "g77_yapi.wav");
            G45WriteWav(wav, new float[4800]);
            var fi = new FileInfo(wav);
            a.SourceSizeBytes = fi.Length;
            a.SourceModifiedUnixMs = (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            AnalysisCache.Save(wav, a);
            CommandResult am = s.Execute("addMedia", new JObject { ["path"] = wav, ["durationMs"] = 40000 });
            s.Execute("addClip", new JObject { ["media"] = am.CreatedIds[0], ["startMs"] = 2000 });
            string proj = Path.Combine(_g46Dir, "yapi.vfxproj");
            ProjectFile.Save(proj, s.Document);

            AnalysisInput input = AnalysisInput.Open(proj, false, true, null, CancellationToken.None);
            StructureQuery q = StructureReports.Query(input, null);
            Check("G77 sorgu: bölümler PROJE zamanında (+2000): intro 2000–10000, drop 18000–34000; drop 18000", q.Error == null && q.Sections.Count == 4 && q.Sections[0].StartMs == 2000 && q.Sections[2].StartMs == 18000
                && q.Sections[2].EndMs == 34000 && q.Drops.Count == 1 && q.Drops[0].AtMs == 18000, q.Error != null ? q.Error.Message : string.Join(",", q.Sections.Select(x => x.StartMs)));
            JObject report = StructureReports.Report(input, q);
            Check("G77 rapor JSON: ok, timeBase=project, sectionCount 4, dropCount 1", (bool)report["ok"] && (string)report["timeBase"] == "project" && (int)report["sectionCount"] == 4 && (int)report["dropCount"] == 1);

            EditorSession session;
            JArray batch;
            CommandResult placed = StructureReports.PlaceMarkers(input, q, G45Effects, out session, out batch);
            var marks = session.Document.Markers.OrderBy(m => m.AtMs).Select(m => m.AtMs + ":" + m.Label).ToList();
            Check("G77 işaretler doğru anlarda: " + string.Join(" ", marks), placed.Ok && string.Join(" ", marks) == "2000:giriş 10000:yükseliş 18000:drop 34000:çıkış", placed.Ok ? "" : placed.Errors[0].ToString());
            Check("G77 tek Batch = tek geri al adımı (komut sayısı 4)", batch.Count == 4 && session.History.Count == 1 && session.Undo() && session.Document.Markers.Count == 0);

            // Yapısız analiz: anlaşılır hata
            string wav2 = Path.Combine(_g46Dir, "g77_yapisiz.wav");
            G45WriteWav(wav2, new float[4800]);
            var a2 = new MediaAnalysis { HasAudio = true, Bpm = 120, Confidence = 0.9, SourceDurationMs = 40000 };
            a2.Levels = a.Levels;
            var fi2 = new FileInfo(wav2);
            a2.SourceSizeBytes = fi2.Length;
            a2.SourceModifiedUnixMs = (long)(fi2.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            AnalysisCache.Save(wav2, a2);
            EditorSession s2 = G45Videoless(60000);
            CommandResult am2 = s2.Execute("addMedia", new JObject { ["path"] = wav2, ["durationMs"] = 40000 });
            s2.Execute("addClip", new JObject { ["media"] = am2.CreatedIds[0], ["startMs"] = 0 });
            string proj2 = Path.Combine(_g46Dir, "yapisiz.vfxproj");
            ProjectFile.Save(proj2, s2.Document);
            StructureQuery q2 = StructureReports.Query(AnalysisInput.Open(proj2, false, true, null, CancellationToken.None), null);
            Check("bilerek-boz: yapısı olmayan (eski) analizde anlaşılır hata + 'analizi yenileyin' ipucu", q2.Error != null && q2.Error.Message.Contains("yapısı yok") && (q2.Error.Hint ?? "").Contains("--force"),
                q2.Error == null ? "hata yok" : q2.Error.Message);
        }
    }
}
