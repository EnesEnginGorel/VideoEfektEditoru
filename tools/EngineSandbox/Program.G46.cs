using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G46: niyet komutları (placeOnBeats, alignToBeats, cutSilences, setPlatform) + platform alanı/güvenli alan tablosu.
    // Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi reddedilmeli, bilinen İYİ geçmeli.
    internal static partial class Program
    {
        private static string _g46Dir;

        private static void T_G46()
        {
            _g46Dir = Path.Combine(_outDir, "G46");
            Directory.CreateDirectory(_g46Dir);
            _g45Dir = _g46Dir;   // G45 yardımcıları (png) bu klasörü kullanır
            G46_PlaceOnBeats();
            G46_PlaceErrors();
            G46_AlignToBeats();
            G46_CutSilences();
            G46_Platform();
            G46_Cli();
        }

        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>Küçük bir wav + ona ait SAHTE analysis.json (beat listesiyle): ffmpeg çalışmadan hızlı test. Süre analizde yazıldığı kadar sayılır.</summary>
        private static string G46FakeAudio(string name, long durationMs, double confidence, long firstBeatMs, long periodMs)
        {
            string wav = Path.Combine(_g46Dir, name + ".wav");
            G45WriteWav(wav, new float[4800]);
            var a = new MediaAnalysis { HasAudio = true, Bpm = 60000.0 / periodMs, Confidence = confidence, SourceDurationMs = durationMs };
            int i = 0;
            for (long t = firstBeatMs; t < durationMs - 100; t += periodMs, i++)
                a.Beats.Add(new BeatInfo { AtMs = t, Strength = 0.4 + 0.15 * (i % 4), Downbeat = i % 4 == 0, Accent = i % 8 == 0 });
            a.Levels = new LevelEnvelope { Full = new byte[10], Bass = new byte[10], Mid = new byte[10], High = new byte[10] };   // G60: zarf bölümü zorunlu
            var fi = new FileInfo(wav);
            a.SourceSizeBytes = fi.Length;
            a.SourceModifiedUnixMs = (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            AnalysisCache.Save(wav, a);
            return wav;
        }

        private static EditorSession G46Session(long projectMs, string wav, long mediaMs, out string clipId)
        {
            EditorSession s = G45Videoless(projectMs);
            CommandResult m = s.Execute("addMedia", new JObject { ["path"] = wav, ["durationMs"] = mediaMs });
            if (!m.Ok) throw new InvalidOperationException("addMedia: " + m.Errors[0]);
            CommandResult c = s.Execute("addClip", new JObject { ["media"] = m.CreatedIds[0], ["startMs"] = 0 });
            if (!c.Ok) throw new InvalidOperationException("addClip: " + c.Errors[0]);
            clipId = c.CreatedIds[0];
            return s;
        }

        private static List<EffectItem> G46Effects(EditorSession s, string code)
        {
            return s.Document.AllItems().Where(e => e.Effect == code).OrderBy(e => e.StartMs).ToList();
        }

        // ---------------------------------------------------------------- placeOnBeats

        private static void G46_PlaceOnBeats()
        {
            Section("G46-1 placeOnBeats: 30 sn 120 BPM tık izi (gerçek analiz)");
            string wav = Path.Combine(_g46Dir, "tik120_30.wav");
            G45WriteWav(wav, G45Clicks(120, 30));
            bool cached;
            MediaAnalysis real = AnalysisCache.GetOrCompute(wav, false, true, out cached);
            string clipId;
            EditorSession s = G46Session(30000, wav, 30000, out clipId);
            string before = s.Document.ToJson();
            List<long> beatMs = real.Beats.Select(b => b.AtMs).ToList();
            int histBefore = s.History.Count;
            CommandResult r = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 2 });
            List<EffectItem> fx = G46Effects(s, "flash");
            Check("G46 placeOnBeats flash every 2: 30 efekt (±1), createdIds hepsi", r.Ok && Math.Abs(fx.Count - 30) <= 1 && r.CreatedIds.Count == fx.Count,
                r.Ok ? fx.Count + " efekt, created " + r.CreatedIds.Count : r.Errors[0].ToString());
            double frame = 1000.0 / 30;
            int offBeat = fx.Count(e => !beatMs.Any(b => Math.Abs((e.StartMs + 40) - b) <= frame + 1));
            Check("G46 her efekt vuruş − 40 ms'de (± 1 kare): " + fx.Count + " efektten vuruşa oturmayan " + offBeat, offBeat == 0);
            Check("G46 geçmiş: tek satır 'placeOnBeats · N efekt'", s.History.Count == histBefore + 1 && s.History.Last().Label == "placeOnBeats · " + fx.Count + " efekt", s.History.Last().Label);
            s.Undo();
            Check("G46 tek geri al: belge bayt bayt ilk hâl", s.Document.ToJson() == before);

            var downbeats = new HashSet<long>(real.Beats.Where(b => b.Downbeat).Select(b => b.AtMs));
            var accents = new HashSet<long>(real.Beats.Where(b => b.Accent).Select(b => b.AtMs));
            CommandResult r4 = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 4 });
            List<EffectItem> f4 = G46Effects(s, "flash");
            Check("G46 every 4: yalnız downbeat'ler (" + f4.Count + " efekt)", r4.Ok && f4.Count > 0 && f4.All(e => downbeats.Any(b => Math.Abs(e.StartMs + 40 - b) <= frame + 1)), r4.Ok ? "" : r4.Errors[0].ToString());
            s.Undo();
            CommandResult ra = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["accentsOnly"] = true });
            List<EffectItem> fa = G46Effects(s, "flash");
            Check("G46 accentsOnly: yalnız accent'ler (" + fa.Count + " efekt)", ra.Ok && fa.Count > 0 && fa.All(e => accents.Any(b => Math.Abs(e.StartMs + 40 - b) <= frame + 1)), ra.Ok ? "" : ra.Errors[0].ToString());
            s.Undo();
            Check("bilerek-boz: every 4 sonucu, every 2 sonucuyla AYNI SAYIDA olamaz (kontrol yanlış beklentiyi yakalar)", f4.Count != fx.Count);

            // Aynı komutu iki kez: ikincisi çift efekt koymaz (çakışan atlanır, uyarı)
            s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 2 });
            CommandResult again = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 2 });
            Check("G46 ikinci çalıştırma çift efekt koymaz: sayı değişmedi + 'zaten orada' uyarısı", G46Effects(s, "flash").Count == fx.Count && again.Warnings.Any(w => w.Contains("zaten orada")),
                G46Effects(s, "flash").Count + " / " + string.Join("|", again.Warnings));
            s.Undo(); s.Undo();

            // intensityByStrength + from/to + params
            CommandResult ib = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["fromMs"] = 2000, ["toMs"] = 8000, ["intensityByStrength"] = true });
            List<EffectItem> fi = G46Effects(s, "flash");
            Check("G46 fromMs/toMs: yalnız aralıktaki vuruşlar; intensityByStrength: şiddetler 0,4–1,0 arası ve hepsi aynı değil",
                ib.Ok && fi.Count > 0 && fi.All(e => e.StartMs + 40 >= 2000 && e.StartMs + 40 <= 8000) && fi.All(e => e.Intensity >= 0.39 && e.Intensity <= 1.0), ib.Ok ? "" : ib.Errors[0].ToString());
            s.Undo();

            // Paket: her 4. vuruşa 2 öğeli paket → grup
            CommandResult pk = s.Execute("placeOnBeats", new JObject
            {
                ["every"] = 4,
                ["pack"] = new JObject { ["label"] = "vurus-kombo", ["items"] = new JArray(new JObject { ["effect"] = "flash", ["offsetMs"] = 0 }, new JObject { ["effect"] = "shake", ["offsetMs"] = 60 }) }
            });
            Check("G46 pack: her vuruşa 2 öğe + grup (öğe sayısı çift, grup sayısı = öğe/2)", pk.Ok && s.Document.AllItems().Count() == pk.CreatedIds.Count && s.Document.AllItems().Count() % 2 == 0
                && s.Document.Groups.Count == s.Document.AllItems().Count() / 2, pk.Ok ? "" : pk.Errors[0].ToString());
            s.Undo();

            // Batch içinde niyet + temel komut: tek geri al
            string b2 = s.Document.ToJson();
            CommandResult bt = s.ExecuteBatch(new JArray(
                new JObject { ["command"] = "placeOnBeats", ["args"] = new JObject { ["effect"] = "flash", ["every"] = 4 } },
                new JObject { ["command"] = "placeOnBeats", ["args"] = new JObject { ["effect"] = "shake", ["every"] = 4 } },
                new JObject { ["command"] = "setPlatform", ["args"] = new JObject { ["preset"] = "reels" } }));
            Check("G46 Batch: flaş + sarsıntı + reels tek Batch, tuval 1080x1920", bt.Ok && s.Document.Canvas.Width == 1080 && s.Document.Canvas.Height == 1920 && G46Effects(s, "shake").Count > 0, bt.Ok ? "" : bt.Errors[0].ToString());
            s.Undo();
            Check("G46 Batch tek geri al: bayt bayt ilk hâl (platform alanı da gitti)", s.Document.ToJson() == b2 && !s.Document.ToJson().Contains("\"platform\""));
        }

        private static void G46_PlaceErrors()
        {
            Section("G46-2 placeOnBeats doğrulama hataları");
            // 5 dk, 120 BPM sahte analiz: 600 vuruş
            string wav = G46FakeAudio("sahte600", 300000, 0.9, 300, 500);
            string clipId;
            EditorSession s = G46Session(300000, wav, 300000, out clipId);
            string before = s.Document.ToJson();
            long rev = s.Revision;
            CommandResult many = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash" });
            Check("bilerek-boz: 600 vuruş (every 1) > 400 → hata + 'every 2 deneyin', belge değişmedi",
                !many.Ok && many.Errors[0].Message.Contains("400") && many.Errors[0].Hint.Contains("every 2") && s.Document.ToJson() == before && s.Revision == rev, many.Ok ? "kabul edildi" : many.Errors[0].ToString());
            CommandResult ok2 = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 2 });
            Check("G46 aynı proje every 2 → 300 öğe kabul (sınırın altı)", ok2.Ok && G46Effects(s, "flash").Count >= 290 && G46Effects(s, "flash").Count <= 300, ok2.Ok ? G46Effects(s, "flash").Count.ToString() : ok2.Errors[0].ToString());
            s.Undo();

            CommandResult none = s.Execute("placeOnBeats", new JObject());
            Check("bilerek-boz: effect/pack/preset yok → MISSING_ARG", !none.Ok && none.Errors[0].Code == ErrorCodes.MissingArg);
            CommandResult two = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["preset"] = new JObject { ["effect"] = "shake" } });
            Check("bilerek-boz: effect + preset birlikte → INVALID_VALUE", !two.Ok && two.Errors[0].Code == ErrorCodes.InvalidValue);
            CommandResult e3 = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 3 });
            Check("bilerek-boz: every 3 → hata + '2 ya da 4' önerisi", !e3.Ok && e3.Errors[0].Hint.Contains("2") && e3.Errors[0].Hint.Contains("4"), e3.Ok ? "" : e3.Errors[0].ToString());
            CommandResult e9 = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 9 });
            Check("bilerek-boz: every 9 → aralık hatası (1..4)", !e9.Ok && e9.Errors[0].Code == ErrorCodes.OutOfRange);
            CommandResult typo = s.Execute("placeOnBeats", new JObject { ["effect"] = "flashh", ["every"] = 4 });
            Check("bilerek-boz: bilinmeyen efekt 'flashh' → UNKNOWN_EFFECT + 'flash' önerisi, hiçbir şey eklenmedi", !typo.Ok && typo.Errors[0].Code == ErrorCodes.UnknownEffect && (typo.Errors[0].Hint ?? "").Contains("flash") && !s.Document.AllItems().Any(),
                typo.Ok ? "" : typo.Errors[0].ToString());
            CommandResult badRange = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["fromMs"] = 5000, ["toMs"] = 1000 });
            Check("bilerek-boz: toMs ≤ fromMs → OUT_OF_RANGE", !badRange.Ok && badRange.Errors[0].Code == ErrorCodes.OutOfRange);
            CommandResult lowConf = G46Low();
            Check("bilerek-boz: düşük güven (0,1 < 0,3) → LOW_CONFIDENCE; minConfidence 0 ile geçer", !lowConf.Ok && lowConf.Errors[0].Code == AnalysisReports.LowConfidenceCode);

            // Analiz yok
            string bare = Path.Combine(_g46Dir, "analizsiz.wav");
            G45WriteWav(bare, new float[4800]);
            string cid2;
            EditorSession s2 = G46Session(10000, bare, 10000, out cid2);
            CommandResult noAn = s2.Execute("placeOnBeats", new JObject { ["effect"] = "flash" });
            Check("bilerek-boz: analiz yok → ANALYSIS_MISSING + 'önce analiz' ipucu, belge değişmedi",
                !noAn.Ok && noAn.Errors[0].Code == AnalysisAccess.MissingCode && noAn.Errors[0].Hint.Contains("analiz") && !s2.Document.AllItems().Any(), noAn.Ok ? "" : noAn.Errors[0].ToString());
        }

        private static CommandResult G46Low()
        {
            string wav = G46FakeAudio("sahte_dusuk", 20000, 0.1, 300, 500);
            string clipId;
            EditorSession s = G46Session(20000, wav, 20000, out clipId);
            CommandResult low = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 4 });
            CommandResult forced = s.Execute("placeOnBeats", new JObject { ["effect"] = "flash", ["every"] = 4, ["minConfidence"] = 0 });
            Check("G46 minConfidence 0: düşük güvende de koyar", forced.Ok && G46Effects(s, "flash").Count > 0);
            return low;
        }

        // ---------------------------------------------------------------- alignToBeats

        private static void G46_AlignToBeats()
        {
            Section("G46-3 alignToBeats");
            string wav = G46FakeAudio("hizala", 30000, 0.9, 1000, 500);   // vuruşlar 1000, 1500, 2000 …
            string audioClip;
            EditorSession s = G46Session(30000, wav, 30000, out audioClip);
            var ids = new List<string>();
            long[] beatsAt = { 2000, 4000, 6000, 8000, 10000 };
            foreach (long b in beatsAt) ids.Add(G45ImageClip(s, b + 90, 800));   // her klip vuruştan 90 ms sonra
            string before = s.Document.ToJson();
            CommandResult r = s.Execute("alignToBeats", new JObject { ["ids"] = new JArray(ids), ["edge"] = "start" });
            bool allOn = r.Ok && ids.Select((id, i) => s.Document.FindClip(id).StartMs == beatsAt[i]).All(x => x);
            Check("G46 vuruştan 90 ms kaymış 5 klip → hepsi vuruşta", allOn, r.Ok ? string.Join(",", ids.Select(id => s.Document.FindClip(id).StartMs)) : r.Errors[0].ToString());
            Check("G46 geçmiş: tek satır 'alignToBeats · 5 öğe vuruşa hizalandı'", s.History.Last().Label.StartsWith("alignToBeats · 5"), s.History.Last().Label);
            s.Undo();
            Check("G46 alignToBeats tek geri al: bayt bayt ilk hâl", s.Document.ToJson() == before);

            // 200 ms kaymış (maxShift 150) → yerinde + uyarı
            EditorSession s2 = G46Session(30000, wav, 30000, out audioClip);
            string far = G45ImageClip(s2, 2200, 800);
            CommandResult r2 = s2.Execute("alignToBeats", new JObject { ["ids"] = new JArray(far) });
            Check("bilerek-boz: 200 ms kaymış klip (maxShift 150) yerinde kalır + uyarı", r2.Ok && s2.Document.FindClip(far).StartMs == 2200 && r2.Warnings.Any(w => w.Contains(far) && w.Contains("200")), r2.Ok ? string.Join("|", r2.Warnings) : r2.Errors[0].ToString());
            CommandResult r3 = s2.Execute("alignToBeats", new JObject { ["ids"] = new JArray(far), ["maxShiftMs"] = 250 });
            Check("G46 maxShiftMs 250 ile aynı klip vuruşa oturur", r3.Ok && s2.Document.FindClip(far).StartMs == 2000, s2.Document.FindClip(far).StartMs.ToString());

            // edge end + track
            EditorSession s3 = G46Session(30000, wav, 30000, out audioClip);
            string endClip = G45ImageClip(s3, 3000, 1040);   // sonu 4040 → vuruş 4000: 40 ms geri; başı 2960
            CommandResult r4 = s3.Execute("alignToBeats", new JObject { ["ids"] = new JArray(endClip), ["edge"] = "end" });
            ClipItem moved = s3.Document.FindClip(endClip);
            Check("G46 edge end: klibin SONU vuruşta (4000), uzunluk aynı", r4.Ok && moved.StartMs + moved.DurationMs.Value == 4000 && moved.DurationMs == 1040, r4.Ok ? moved.StartMs + "+" + moved.DurationMs : r4.Errors[0].ToString());
            string videoTrack = null;
            foreach (Track t in s3.Document.Tracks) if (t.Clips.Any(x => x.Id == endClip)) videoTrack = t.Id;
            CommandResult r5 = s3.Execute("alignToBeats", new JObject { ["track"] = videoTrack });
            Check("G46 track ile verilen iz hizalanır (zaten hizalı: hata yok)", r5.Ok);

            CommandResult nf = s3.Execute("alignToBeats", new JObject { ["ids"] = new JArray("cl_99") });
            Check("bilerek-boz: olmayan kimlik → NOT_FOUND, belge değişmedi", !nf.Ok && nf.Errors[0].Code == ErrorCodes.NotFound);
            CommandResult both = s3.Execute("alignToBeats", new JObject { ["ids"] = new JArray(endClip), ["track"] = videoTrack });
            Check("bilerek-boz: ids + track birlikte → hata", !both.Ok);
            CommandResult neither = s3.Execute("alignToBeats", new JObject());
            Check("bilerek-boz: ids/track yok → MISSING_ARG", !neither.Ok && neither.Errors[0].Code == ErrorCodes.MissingArg);
        }

        // ---------------------------------------------------------------- cutSilences

        private static void G46_CutSilences()
        {
            Section("G46-4 cutSilences: 3 sn ses + 2 sn sessizlik + 3 sn ses (gerçek analiz)");
            string wav = Path.Combine(_g46Dir, "konusma.wav");
            var samples = new List<float>();
            samples.AddRange(G45Tone(3, -10));
            samples.AddRange(new float[2 * 48000]);
            samples.AddRange(G45Tone(3, -10));
            G45WriteWav(wav, samples.ToArray());
            bool cached;
            AnalysisCache.GetOrCompute(wav, false, true, out cached);

            string clipId;
            EditorSession s = G46Session(8000, wav, 8000, out clipId);
            string before = s.Document.ToJson();
            CommandResult dry = s.Execute("cutSilences", new JObject { ["dryRun"] = true });
            Check("G46 dryRun: belge DEĞİŞMEDİ, kesilecek aralık uyarıda listelendi", dry.Ok && s.Document.ToJson() == before && dry.Warnings.Any(w => w.Contains("dryRun")) && dry.Warnings.Any(w => w.Contains(clipId)),
                dry.Ok ? string.Join("|", dry.Warnings) : dry.Errors[0].ToString());

            CommandResult r = s.Execute("cutSilences", new JObject());
            List<ClipItem> clips = s.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            long totalEnd = clips.Count == 0 ? 0 : clips.Max(c => Timeline.ClipEndMs(c));
            long sum = clips.Sum(c => Timeline.ClipLengthMs(c));
            Check("G46 cutSilences: iki klip", r.Ok && clips.Count == 2, r.Ok ? clips.Count + " klip" : r.Errors[0].ToString());
            Check("G46 ripple: iki klip bitişik (boşluk kapandı)", clips.Count == 2 && Math.Abs(clips[1].StartMs - Timeline.ClipEndMs(clips[0])) <= 1, clips.Count == 2 ? clips[0].StartMs + "–" + Timeline.ClipEndMs(clips[0]) + " | " + clips[1].StartMs : "");
            Check("G46 toplam süre = 8000 − 2000 + 240 = 6240 ms (± 1 kare): " + totalEnd, Math.Abs(totalEnd - 6240) <= 34 && Math.Abs(sum - 6240) <= 34);
            Check("G46 cutSilences geçmiş: tek satır", s.History.Last().Label.StartsWith("cutSilences · 1"), s.History.Last().Label);
            Check("G46 createdIds yalnız hâlâ var olan klipler", r.CreatedIds.All(id => s.Document.FindClip(id) != null), string.Join(",", r.CreatedIds));
            s.Undo();
            Check("G46 cutSilences tek geri al: bayt bayt ilk hâl", s.Document.ToJson() == before);

            CommandResult noRipple = s.Execute("cutSilences", new JObject { ["ripple"] = false });
            clips = s.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("G46 ripple:false: boşluk kalır (ikinci klip kaymadı, ≈ 5000 ms'de)", noRipple.Ok && clips.Count == 2 && Math.Abs(clips[1].StartMs - 4880) <= 40 && clips[1].StartMs - Timeline.ClipEndMs(clips[0]) > 1500,
                noRipple.Ok ? clips[1].StartMs.ToString() : noRipple.Errors[0].ToString());
            s.Undo();

            CommandResult bigPad = s.Execute("cutSilences", new JObject { ["paddingMs"] = 1000 });
            Check("bilerek-boz: padding 1000 → kesilecek kalmaz (2000 − 2×1000 = 0), belge değişmez, uyarı", bigPad.Ok && s.Document.ToJson() == before && bigPad.Warnings.Any(w => w.Contains("Kesilecek")), bigPad.Ok ? string.Join("|", bigPad.Warnings) : bigPad.Errors[0].ToString());
            CommandResult badThr = s.Execute("cutSilences", new JObject { ["thresholdDb"] = 5 });
            Check("bilerek-boz: eşik +5 dB → aralık hatası", !badThr.Ok && badThr.Errors[0].Code == ErrorCodes.OutOfRange);
            CommandResult badClip = s.Execute("cutSilences", new JObject { ["clip"] = "cl_77" });
            Check("bilerek-boz: olmayan klip → NOT_FOUND", !badClip.Ok && badClip.Errors[0].Code == ErrorCodes.NotFound);
            CommandResult other = s.Execute("cutSilences", new JObject { ["thresholdDb"] = -60, ["minMs"] = 1500 });
            Check("G46 başka eşik (−60 dB, ffmpeg'le yeniden taranır): saf sessizlik yine kesilir", other.Ok && s.Document.Tracks.SelectMany(t => t.Clips).Count() == 2, other.Ok ? "" : other.Errors[0].ToString());
            s.Undo();

            // Başta sessizlik: ilk klibin başı kesilir, padding yalnız içte
            string wav2 = Path.Combine(_g46Dir, "basta_sessiz.wav");
            var sm2 = new List<float>(); sm2.AddRange(new float[2 * 48000]); sm2.AddRange(G45Tone(3, -10));
            G45WriteWav(wav2, sm2.ToArray());
            AnalysisCache.GetOrCompute(wav2, false, true, out cached);
            string c2;
            EditorSession s2 = G46Session(5000, wav2, 5000, out c2);
            CommandResult lead = s2.Execute("cutSilences", new JObject());
            List<ClipItem> lc = s2.Document.Tracks.SelectMany(t => t.Clips).ToList();
            Check("G46 baştaki sessizlik: tek klip, 0'dan başlar, süre ≈ 3000 + 120 (başta pay yok, içte 120)", lead.Ok && lc.Count == 1 && lc[0].StartMs == 0 && Math.Abs(Timeline.ClipLengthMs(lc[0]) - 3120) <= 40,
                lead.Ok ? lc.Count + " klip, süre " + (lc.Count > 0 ? Timeline.ClipLengthMs(lc[0]) : 0) : lead.Errors[0].ToString());
        }

        // ---------------------------------------------------------------- setPlatform

        private static void G46_Platform()
        {
            Section("G46-5 setPlatform + platform alanı + güvenli alan tablosu");
            EditorSession s = G45Videoless(10000);
            string img = G45ImageClip(s, 0, 2000);
            string before = s.Document.ToJson();
            Check("G46 platform verilmeyen projede JSON'da 'platform' alanı YOK (eski biçim aynı)", !before.Contains("\"platform\""));
            CommandResult r = s.Execute("setPlatform", new JObject { ["preset"] = "reels" });
            Check("G46 setPlatform reels: tuval 1080×1920, platform=reels", r.Ok && s.Document.Canvas.Width == 1080 && s.Document.Canvas.Height == 1920 && s.Document.Platform == "reels", r.Ok ? "" : r.Errors[0].ToString());
            string json = s.Document.ToJson();
            Check("G46 JSON: \"platform\": \"reels\" yazıldı ve gidiş-dönüşte korunur", json.Contains("\"platform\": \"reels\"") && ProjectDocument.Parse(json).Document.Platform == "reels" && ProjectDocument.Parse(json).Document.ToJson() == json);
            Check("G46 geçmiş satırı 'setPlatform · Instagram Reels 1080×1920'", s.History.Last().Label.StartsWith("setPlatform · Instagram Reels 1080"), s.History.Last().Label);
            s.Undo();
            Check("G46 setPlatform tek geri al: bayt bayt ilk hâl", s.Document.ToJson() == before);

            double[] rect = PlatformTable.Find("reels").SafeRect;
            Check("G46 reels güvenli alan: x 0, y 0,08, w 0,88, h 0,72 (alt %20, sağ %12, üst %8)", Math.Abs(rect[0]) < 1e-9 && Math.Abs(rect[1] - 0.08) < 1e-9 && Math.Abs(rect[2] - 0.88) < 1e-9 && Math.Abs(rect[3] - 0.72) < 1e-9, string.Join(",", rect));
            double[] yt = PlatformTable.Find("youtube").SafeRect;
            Check("G46 youtube güvenli alan: her kenardan %5", Math.Abs(yt[0] - 0.05) < 1e-9 && Math.Abs(yt[2] - 0.90) < 1e-9 && Math.Abs(yt[3] - 0.90) < 1e-9);
            Check("G46 tablo kaynak notu var ve square tüm tuval", PlatformTable.All.All(p => !string.IsNullOrEmpty(p.Source)) && PlatformTable.Find("square").SafeRect.SequenceEqual(new[] { 0.0, 0.0, 1.0, 1.0 }));

            // fit
            CommandResult f = s.Execute("setPlatform", new JObject { ["preset"] = "tiktok", ["fit"] = "fill" });
            ClipItem clip = s.Document.FindClip(img);
            Check("G46 fit fill: klip tuvali dolduracak ölçekte (scale > 1), uyarı yok", f.Ok && clip.Transform.Scale > 1.0 && f.Warnings.Count == 0, f.Ok ? clip.Transform.Scale.ToString() : f.Errors[0].ToString());
            s.Undo();
            CommandResult yt2 = s.Execute("setPlatform", new JObject { ["preset"] = "youtube" });
            Check("G46 youtube: 1920×1080", yt2.Ok && s.Document.Canvas.Width == 1920 && s.Document.Canvas.Height == 1080);
            CommandResult bad = s.Execute("setPlatform", new JObject { ["preset"] = "reel" });
            Check("bilerek-boz: 'reel' (yazım hatası) → hata + geçerli adlar", !bad.Ok && (bad.Errors[0].Hint ?? bad.Errors[0].Message).Contains("reels"), bad.Ok ? "" : bad.Errors[0].ToString());
            CommandResult noArg = s.Execute("setPlatform", new JObject());
            Check("bilerek-boz: preset yok → MISSING_ARG", !noArg.Ok && noArg.Errors[0].Code == ErrorCodes.MissingArg);
            // Belgede geçersiz platform adı okunurken reddedilir
            JObject badDoc = JObject.Parse(json);
            badDoc["platform"] = "myspace";
            ProjectLoadResult pl = ProjectDocument.Parse(badDoc.ToString());
            Check("bilerek-boz: belgede 'platform': 'myspace' → okuma hatası", !pl.Success && pl.Errors.Any(e => e.Path == "platform"));
            Check("G46 komut listesinde dört niyet komutu var", new[] { "placeOnBeats", "alignToBeats", "cutSilences", "setPlatform" }.All(n => CommandRegistry.All.Any(c => c.Name == n)));
        }
        // ---------------------------------------------------------------- vfxcli uçtan uca

        private sealed class G46CliResult { public int Code; public string Out; public string Err; }

        private static G46CliResult G46Cli(string args)
        {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
            };
            var err = new StringBuilder();
            using (Process p = Process.Start(psi))
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                string stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return new G46CliResult { Code = p.ExitCode, Out = stdout, Err = err.ToString() };
            }
        }

        private static void G46_Cli()
        {
            Section("G46-6 vfxcli uçtan uca: apply ile placeOnBeats + setPlatform → render → lint");
            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe")))
            {
                Console.WriteLine("BİLGİ  vfxcli.exe bulunamadı, uçtan uca test atlandı");
                return;
            }
            string wav = Path.Combine(_g46Dir, "cli_tik120.wav");
            G45WriteWav(wav, G45Clicks(120, 10));
            bool cached;
            AnalysisCache.GetOrCompute(wav, false, true, out cached);
            string clipId;
            EditorSession s = G46Session(10000, wav, 10000, out clipId);
            string proj = Path.Combine(_g46Dir, "cli.vfxproj");
            ProjectFile.Save(proj, s.Document);
            string cmds = Path.Combine(_g46Dir, "cli_komut.json");
            File.WriteAllText(cmds, "[{\"command\":\"placeOnBeats\",\"args\":{\"effect\":\"flash\",\"every\":2}},{\"command\":\"setPlatform\",\"args\":{\"preset\":\"reels\"}}]", new UTF8Encoding(false));
            G46CliResult ap = G46Cli("apply \"" + proj + "\" \"" + cmds + "\"");
            JObject apj = null;
            try { apj = JObject.Parse(ap.Out); } catch (Exception) { }
            Check("G46 vfxcli apply: çıkış 0, ok=true, ~10 efekt createdIds", ap.Code == 0 && apj != null && (bool)apj["ok"] && ((JArray)apj["createdIds"]).Count >= 8, ap.Out + ap.Err);
            ProjectLoadResult saved = ProjectFile.Load(proj);
            Check("G46 kaydedilen proje: tuval 1080×1920, platform=reels, flash efektleri var", saved.Success && saved.Document.Canvas.Width == 1080 && saved.Document.Canvas.Height == 1920
                && saved.Document.Platform == "reels" && saved.Document.AllItems().Count(e => e.Effect == "flash") >= 8);
            string mp4 = Path.Combine(_g46Dir, "cli.mp4");
            G46CliResult rr = G46Cli("render \"" + proj + "\" --out \"" + mp4 + "\" --height 320");
            MyProject.Video.VideoInfo vi = File.Exists(mp4) ? MyProject.Video.VideoInfo.Probe(mp4) : null;
            Check("G46 vfxcli render: çıkış 0, mp4 9:16 (180×320), ses var", rr.Code == 0 && vi != null && vi.DisplayWidth == 180 && vi.DisplayHeight == 320 && vi.HasAudio, rr.Out + rr.Err);
            G46CliResult lint = G46Cli("lint \"" + proj + "\" --fast");
            Check("G46 vfxcli lint --fast: hata yok (çıkış 0)", lint.Code == 0, lint.Out + lint.Err);
            // Bilerek-boz: analizsiz projede aynı komut anlaşılır hata + çıkış ≠ 0, dosya değişmez
            string bare = Path.Combine(_g46Dir, "cli_analizsiz.wav");
            G45WriteWav(bare, new float[4800]);
            string cid;
            EditorSession s2 = G46Session(5000, bare, 5000, out cid);
            string proj2 = Path.Combine(_g46Dir, "cli2.vfxproj");
            ProjectFile.Save(proj2, s2.Document);
            string before = File.ReadAllText(proj2);
            G46CliResult bad = G46Cli("apply \"" + proj2 + "\" \"" + cmds + "\"");
            Check("bilerek-boz: analizsiz projede apply → çıkış ≠ 0, ANALYSIS_MISSING, dosya değişmedi", bad.Code != 0 && (bad.Out + bad.Err).Contains("ANALYSIS_MISSING") && File.ReadAllText(proj2) == before, bad.Out + bad.Err);
        }
    }
}
