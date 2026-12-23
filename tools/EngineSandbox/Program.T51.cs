using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using MyProject.Engine.Audio.Music;
using MyProject.Engine.Audio.Sfx;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // T5-1: kodla müzik (phonk / trap). WAV'lar %TEMP%\T51\ altına yazılır.
    internal static partial class Program
    {
        private static Dictionary<string, double> T51Params(params object[] pairs)
        {
            var p = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < pairs.Length; i += 2) p[(string)pairs[i]] = Convert.ToDouble(pairs[i + 1]);
            return p;
        }

        /// <summary>[from, to) örnek aralığında, verilen işaretin (mid: L+R, side: L−R) [loHz, hiHz) bandındaki güç toplamı.</summary>
        private static double T51BandPower(float[] st, long from, long to, bool side, double loHz, double hiHz)
        {
            const int size = 32768;
            var re = new double[size]; var im = new double[size];
            double total = 0;
            for (long at = from; at + size <= Math.Min(to, st.Length / 2); at += size)
            {
                for (int i = 0; i < size; i++)
                {
                    double l = st[(at + i) * 2], r = st[(at + i) * 2 + 1];
                    double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / size);   // Hann penceresi
                    re[i] = (side ? 0.5 * (l - r) : 0.5 * (l + r)) * w;
                    im[i] = 0;
                }
                G76Fft(re, im);
                for (int k = 1; k < size / 2; k++)
                {
                    double hz = k * 48000.0 / size;
                    if (hz >= loHz && hz < hiHz) total += re[k] * re[k] + im[k] * im[k];
                }
            }
            return total;
        }

        private static void T_T51()
        {
            Section("T5-1) kodla müzik: üretici (phonk / trap)");
            string dir = Path.Combine(Path.GetTempPath(), "T51");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            T51_Synth(dir);
            T51_Score();
            T51_Voices();
            T51_Analysis(dir);
            T51_Tracker(dir);
            T51_Command(dir);
        }

        // A) Ses: belirlenimlilik, ölçüm sınırları, bas mono, sidechain, hız --------------------

        private static void T51_Synth(string dir)
        {
            foreach (string style in new[] { "phonk", "trap" })
            {
                MusicTrack a = MusicSynth.Render(style, T51Params(), 3);
                MusicTrack b = MusicSynth.Render(style, T51Params(), 3);
                MusicTrack c = MusicSynth.Render(style, T51Params(), 4);
                string pa = Path.Combine(dir, style + "_a.wav"), pb = Path.Combine(dir, style + "_b.wav");
                SfxFiles.WriteWav(pa, a.Samples);
                SfxFiles.WriteWav(pb, b.Samples);
                Check("T51-A " + style + ": aynı girdi → bayt bayt aynı WAV; farklı tohum → farklı",
                    File.ReadAllBytes(pa).SequenceEqual(File.ReadAllBytes(pb)) && !a.Samples.SequenceEqual(c.Samples));

                float[] s = a.Samples;
                int n = s.Length / 2;
                double meanL = 0, meanR = 0;
                for (int i = 0; i < n; i++) { meanL += s[i * 2]; meanR += s[i * 2 + 1]; }
                meanL /= n; meanR /= n;
                LoudnessResult ff = FfmpegLoudnessReference.Measure(pa);   // bağımsız ölçüm: ffmpeg ebur128
                Console.WriteLine("       " + style + " 30 sn: iç ölçüm " + a.IntegratedLufs + " LUFS / " + a.TruePeakDbtp + " dBTP; ffmpeg " + ff.IntegratedLufs + " LUFS / " + ff.TruePeakDbtp
                    + " dBTP; DC " + meanL.ToString("0.0E+0") + " / " + meanR.ToString("0.0E+0"));
                Check("T51-A " + style + ": uzunluk 30 sn × 48 kHz stereo", n == 30 * 48000);
                Check("T51-A " + style + ": −14 LUFS ± 1 (ffmpeg ebur128 ile)", Math.Abs(ff.IntegratedLufs + 14) <= 1, ff.IntegratedLufs.ToString());
                Check("T51-A " + style + ": gerçek tepe ≤ −1 dBTP (ffmpeg ebur128 ile)", ff.TruePeakDbtp <= -1.0, ff.TruePeakDbtp.ToString());
                Check("T51-A " + style + ": DC yok (|ortalama| < 0,001)", Math.Abs(meanL) < 1e-3 && Math.Abs(meanR) < 1e-3);
                Check("T51-A " + style + ": sıfırdan başlar, sıfırda biter", Math.Abs(s[0]) < 1e-4 && Math.Abs(s[1]) < 1e-4 && Math.Abs(s[s.Length - 1]) < 1e-3 && Math.Abs(s[s.Length - 2]) < 1e-3);

                double side = T51BandPower(s, 0, n, true, 20, 120), mid = T51BandPower(s, 0, n, false, 20, 120);
                double wide = T51BandPower(s, 0, n, true, 1000, 12000) / T51BandPower(s, 0, n, false, 1000, 12000);
                double sideDb = 10 * Math.Log10(side / mid + 1e-20);
                Check("T51-A " + style + ": bas mono (120 Hz altında yan/orta " + sideDb.ToString("0.0") + " dB < −30), tizde stereo var (" + (10 * Math.Log10(wide)).ToString("0.0") + " dB)",
                    sideDb < -30 && wide > 0.005);

                // bas 40–100 Hz'de mi: drop bölümünde 40–100 Hz gücü, 100–200 Hz'den büyük
                MusicPart drop = a.Score.Parts.First(x => x.Kind == "drop");
                long from = a.Score.SampleAt(drop.StartBar * 4), to = a.Score.SampleAt(drop.EndBar * 4);
                double low = T51BandPower(s, from, to, false, 40, 100), above = T51BandPower(s, from, to, false, 100, 200);
                Check("T51-A " + style + ": drop'ta bas 40–100 Hz'de (100–200 Hz'in " + (low / above).ToString("0.0") + " katı)", low > 2 * above);

                // bölümler duyulur fark: drop RMS'i giriş ve aradan yüksek
                Func<MusicPart, double> rms = p => G76Rms(s, a.Score.MsAt(p.StartBar * 4), a.Score.MsAt(p.EndBar * 4));
                double dropRms = a.Score.Parts.Where(x => x.Kind == "drop").Average(rms);
                double intro = rms(a.Score.Parts[0]), brk = rms(a.Score.Parts.First(x => x.Kind == "break")), outro = rms(a.Score.Parts.Last());
                Console.WriteLine("       " + style + " bölüm RMS: giriş " + intro.ToString("0.000") + ", drop " + dropRms.ToString("0.000") + ", ara " + brk.ToString("0.000") + ", çıkış " + outro.ToString("0.000"));
                Check("T51-A " + style + ": drop, giriş ve aradan en az 1,4 kat gür", dropRms > 1.4 * intro && dropRms > 1.4 * brk);
            }

            // sınır ayarları
            foreach (var edge in new[]
            {
                new { Style = "phonk", P = T51Params("bpm", 170, "energy", 1, "durationMs", 12000) },
                new { Style = "trap", P = T51Params("bpm", 110, "energy", 0, "durationMs", 17455) },
                new { Style = "trap", P = T51Params("bpm", 180, "energy", 1, "durationMs", 95000, "key", 11) }
            })
            {
                MusicTrack t = MusicSynth.Render(edge.Style, edge.P, 7);
                float peak = 0;
                foreach (float v in t.Samples) peak = Math.Max(peak, Math.Abs(v));
                Check("T51-A uç ayar " + edge.Style + " " + string.Join(" ", edge.P.Select(kv => kv.Key + "=" + kv.Value)) + " → " + t.IntegratedLufs + " LUFS, " + t.TruePeakDbtp + " dBTP",
                    Math.Abs(t.IntegratedLufs + 14) <= 1 && t.TruePeakDbtp <= -1.0 && peak < 1 && t.Samples.Length == (int)edge.P["durationMs"] * 96);
            }

            // hız
            var sw = Stopwatch.StartNew();
            MusicSynth.Render("phonk", T51Params("durationMs", 60000), 1);
            long phonkMs = sw.ElapsedMilliseconds;
            sw.Restart();
            MusicSynth.Render("trap", T51Params("durationMs", 60000), 1);
            long trapMs = sw.ElapsedMilliseconds;
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            Check("T51-A hız: 60 sn phonk " + phonkMs + " ms, trap " + trapMs + " ms (hedef ≤ 3000" + (strict ? "" : "; yalnız VFX_PERF_STRICT=1 iken kapı") + ")",
                !strict || (phonkMs <= 3000 && trapMs <= 3000));
        }

        // A) Beste: bölümler ölçü başında, sıra, bas aralığı, doğrulama --------------------------

        private static void T51_Score()
        {
            foreach (string style in new[] { "phonk", "trap" })
                for (int seed = 1; seed <= 6; seed++)
                {
                    MusicScore sc = MusicScore.Compose(style, T51Params("durationMs", 30000 + seed * 7000), seed);
                    bool order = string.Join(",", sc.Parts.Select(p => p.Kind)) == "intro,build,drop,break,drop,outro";
                    bool contiguous = sc.Parts[0].StartBar == 0 && sc.Parts.Last().EndBar == sc.Bars
                                      && Enumerable.Range(1, sc.Parts.Count - 1).All(i => sc.Parts[i].StartBar == sc.Parts[i - 1].EndBar && sc.Parts[i].EndBar > sc.Parts[i].StartBar);
                    var bass = sc.Notes.Where(x => x.Instrument == MusicInstrument.Bass808).ToList();
                    bool bassRange = bass.Count > 0 && bass.All(x => x.Midi >= 28 && x.Midi <= 43);
                    bool inside = sc.Notes.All(x => x.Beat >= 0 && sc.SampleAt(x.Beat) < sc.TotalSamples);
                    if (seed == 1 || !order || !contiguous || !bassRange || !inside)
                        Check("T51-A beste " + style + " tohum " + seed + ": bölümler sırayla, ölçü başında, boşluksuz; 808 MIDI 28–43 (41–98 Hz)",
                            order && contiguous && bassRange && inside, string.Join(" ", sc.Parts.Select(p => p.Kind + "[" + p.StartBar + "-" + p.EndBar + "]")));
                }
            MusicScore sixteen = MusicScore.Compose("phonk", T51Params("bpm", 120, "durationMs", 32000), 1);
            Check("T51-A 16 ölçüde dağılım 2-2-4-2-4-2", string.Join("-", sixteen.Parts.Select(p => p.EndBar - p.StartBar)) == "2-2-4-2-4-2");

            var cases = new[]
            {
                new { Style = "phonkk", P = T51Params(), Code = ErrorCodes.InvalidValue, Text = "phonk" },
                new { Style = "phonk", P = T51Params("bpm", 200), Code = ErrorCodes.OutOfRange, Text = "110..170" },
                new { Style = "trap", P = T51Params("bpm", 120.5), Code = ErrorCodes.InvalidValue, Text = "tamsayı" },
                new { Style = "trap", P = T51Params("durationMs", 9000, "bpm", 110), Code = ErrorCodes.OutOfRange, Text = "17455" },
                new { Style = "trap", P = T51Params("energi", 0.5), Code = ErrorCodes.UnknownParam, Text = "energy" }
            };
            foreach (var x in cases)
            {
                EngineError e = MusicCatalog.Validate(x.Style, x.P, "args");
                Check("T51-A geçersiz ayar " + x.Style + " " + string.Join(" ", x.P.Select(kv => kv.Key + "=" + kv.Value)) + " → " + x.Code + " (\"" + x.Text + "\")",
                    e != null && e.Code == x.Code && (e.Message + " " + e.Hint).Contains(x.Text), e == null ? "hata yok" : e.ToString());
            }
            Check("T51-A ton yazımları: Am=9, f#=6, Bbm=10, C=0, 'H' ve 'C major' geçersiz",
                MusicCatalog.ParseKey("Am") == 9 && MusicCatalog.ParseKey("f#") == 6 && MusicCatalog.ParseKey("Bbm") == 10 && MusicCatalog.ParseKey("C") == 0
                && MusicCatalog.ParseKey("H") == null && MusicCatalog.ParseKey("C major") == null);
        }

        // A) Sesler: tık yok, sidechain ----------------------------------------------------------

        private static void T51_Voices()
        {
            var note = new MusicNote { Instrument = MusicInstrument.Bass808, Midi = 31, GlideFrom = 38, OctaveSlide = true, Velocity = 1, Beats = 2 };
            float[] padL, padR;
            MusicVoices.Pad(48000, 57, out padL, out padR);
            var waves = new Dictionary<string, float[]>
            {
                { "kick", MusicVoices.Kick(true, new SfxRng(1, 1)) }, { "808", MusicVoices.Bass808(48000, note, true, 1) },
                { "cowbell", MusicVoices.Cowbell(76, 0) }, { "clap", MusicVoices.Clap(new SfxRng(1, 2)) }, { "snare", MusicVoices.Snare(new SfxRng(1, 3)) },
                { "hat", MusicVoices.Hat(false, new SfxRng(1, 4)) }, { "hat açık", MusicVoices.Hat(true, new SfxRng(1, 5)) },
                { "pluck", MusicVoices.Pluck(72, 0) }, { "pad", padL }, { "riser", MusicVoices.Riser(48000, 1, new SfxRng(1, 6)) },
                { "darbe", MusicVoices.Impact(new SfxRng(1, 7)) }
            };
            var clicks = waves.Where(kv => Math.Abs(kv.Value[0]) > 0.02 || Math.Abs(kv.Value[kv.Value.Length - 1]) > 0.005 || kv.Value.Any(v => float.IsNaN(v)))
                .Select(kv => kv.Key + " (" + kv.Value[0] + " … " + kv.Value[kv.Value.Length - 1] + ")").ToList();
            Check("T51-A tık yok: " + waves.Count + " sesin her biri 0'dan başlayıp 0'da biter", clicks.Count == 0, string.Join(", ", clicks));
            float[] bass = waves["808"];
            double step = 0;
            for (int i = 1; i < bass.Length; i++) step = Math.Max(step, Math.Abs(bass[i] - bass[i - 1]));
            Check("T51-A kayan 808'de süreksizlik yok (en büyük örnek farkı " + step.ToString("0.000") + " < 0,1)", step < 0.1);

            // sidechain: sabit bas + tek kick → bas kick anında kısılır, sonra geri gelir
            MusicScore score = MusicScore.Compose("trap", T51Params(), 1);
            var buses = new MusicBuses(48000 * 2);
            for (int i = 0; i < buses.N; i++) buses.Bass[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 60 * i / 48000.0));
            float[] mix = MusicSynth.Mix(score, buses, new List<long> { 48000 });
            double before = G76Rms(mix, 800, 990), at = G76Rms(mix, 1003, 1053), after = G76Rms(mix, 1600, 1690);
            Check("T51-A sidechain: kick anında bas " + (at / before).ToString("0.00") + " katına iner, 0,6 sn sonra " + (after / before).ToString("0.00") + " katı",
                at < 0.45 * before && after > 0.95 * before);
        }

        // B) Kesin zaman bilgisi: analiz besteden yazılır ---------------------------------------

        private static MediaRef T51Media(string path, string style, IDictionary<string, double> prms, int seed)
        {
            return new MediaRef
            {
                Id = "md_1", Kind = MediaRef.AudioKind, Path = path, DurationMs = (long)prms["durationMs"],
                Synth = new SynthSpec { Kind = style, Seed = seed, Params = MusicCatalog.Resolve(style, prms, seed) }
            };
        }

        private static void T51_Analysis(string dir)
        {
            SfxFiles.CacheDirectory = Path.Combine(dir, "cache");
            var prms = MusicCatalog.Resolve("trap", T51Params("bpm", 150, "durationMs", 30000), 2);
            string error;
            string path = MusicFiles.Ensure("trap", prms, 2, out error);
            MediaAnalysis a = path == null ? null : AnalysisCache.TryLoad(path);
            Check("T51-B üretimde WAV + geçerli analysis.json yazıldı (önbellekten okunuyor)", a != null && File.Exists(MediaAnalysis.SidecarPath(path)), error);
            if (a == null) return;
            MusicScore sc = MusicScore.Compose("trap", prms, 2);
            var beats = a.Beats.Select(b => b.AtMs).ToList();
            Check("T51-B vuruşlar besteden: 75 vuruş, k·400 ms; ölçü başı her 4.; bpm 150, güven 1",
                a.Bpm == 150 && a.Confidence == 1 && beats.SequenceEqual(Enumerable.Range(0, 75).Select(k => (long)(k * 400)))
                && a.Beats.Select((b, k) => b.Downbeat == (k % 4 == 0)).All(x => x), a.Bpm + " / " + beats.Count);
            var drops = sc.Parts.Where(p => p.Kind == "drop").Select(p => sc.MsAt(p.StartBar * 4)).ToList();
            Check("T51-B drop anları ve vurgulu vuruşlar = drop bölümlerinin ilk ölçü başı (" + string.Join(", ", drops) + " ms)",
                a.Structure.Drops.Select(d => d.AtMs).SequenceEqual(drops) && a.Beats.Where(b => b.Accent).Select(b => b.AtMs).SequenceEqual(drops));
            Check("T51-B bölümler: intro…outro, ölçü başında (1600 ms katı), boşluksuz, son = süre",
                string.Join(",", a.Structure.Sections.Select(x => x.Kind)) == "intro,build,drop,break,drop,outro"
                && a.Structure.Sections.All(x => x.StartMs % 1600 == 0) && a.Structure.Sections.Last().EndMs == 30000
                && Enumerable.Range(1, 5).All(i => a.Structure.Sections[i].StartMs == a.Structure.Sections[i - 1].EndMs));
            Check("T51-B ölçülen alanlar dolu: onset'ler sıralı ve ≥ 30 ms aralı, 10 ms zarf, −14 LUFS",
                a.Onsets.Count > 100 && Enumerable.Range(1, a.Onsets.Count - 1).All(i => a.Onsets[i].AtMs - a.Onsets[i - 1].AtMs >= 30)
                && a.Levels != null && a.Levels.Count >= 3000 && Math.Abs(a.Loudness.IntegratedLufs + 14) <= 1, a.Onsets.Count + " onset");

            // proje analizi: kodla müzikte tahmin yok (force ile bile); dosya/analiz silinirse aynısı yeniden yazılır
            string json = File.ReadAllText(MediaAnalysis.SidecarPath(path));
            MediaRef media = T51Media(path, "trap", prms, 2);
            AnalyzedMedia am = ProjectAnalysis.AnalyzeOne(media, true, false, null, CancellationToken.None);
            Check("T51-B analyze --force tahmin etmez: aynı kesin vuruşlar", am.Analysis != null && am.Analysis.Bpm == 150 && am.Analysis.Beats.Count == 75, am.Error);

            // M0-1: DOSYA olarak verilen üretilmiş müzikte de (vfxcli analyze parca.wav --force) kesin analiz ezilmez
            string sidecar = MediaAnalysis.SidecarPath(path);
            AnalysisInput forced = AnalysisInput.Open(path, true, false, null, CancellationToken.None);
            Check("M0-1 analyze <wav> --force: kesin analiz dosyası bayt bayt aynı + neden korunduğu uyarıda yazılı",
                File.ReadAllText(sidecar) == json && forced.Media[0].Analysis != null && forced.Media[0].Analysis.Exact
                && forced.Warnings.Any(w => w.Contains("kesin analizi korundu")), string.Join(" | ", forced.Warnings));
            // bilerek-boz: "exact" işareti silinince force gerçekten sesten yeniden hesaplar (yani koruma sınanıyor, force ölü değil)
            File.WriteAllText(sidecar, json.Replace("\"exact\"", "\"eskiExact\""), new System.Text.UTF8Encoding(false));
            bool cachedFlag;
            MediaAnalysis guessed = AnalysisCache.GetOrCompute(path, false, true, out cachedFlag);
            Check("M0-1 bilerek-boz: işaret yoksa --force tahmin yazar (kesin değil, dosya değişir)", !cachedFlag && !guessed.Exact && File.ReadAllText(sidecar) != json);
            MusicFiles.Ensure("trap", prms, 2, out error);
            // Geri yazım sesi 16 bit WAV'dan ölçer (ilk yazım kayan nokta örneklerden): ölçülen alanlar son basamakta oynayabilir, besteden gelenler aynıdır
            MediaAnalysis healed = AnalysisCache.TryLoad(path);
            Check("M0-1 işaretsiz (eski ya da ezilmiş) analiz parça yeniden istenince besteden düzelir (kesin, aynı vuruşlar)",
                healed != null && healed.Exact && healed.Bpm == 150 && healed.Beats.Select(b => b.AtMs).SequenceEqual(beats), error);

            byte[] wav = File.ReadAllBytes(path);
            File.Delete(path);
            File.Delete(MediaAnalysis.SidecarPath(path));
            string restore = SfxFiles.Restore(media);
            MediaAnalysis again = AnalysisCache.TryLoad(path);
            Check("T51-B WAV silindi → synth tarifinden bayt bayt aynı WAV ve analiz yeniden yazılır",
                restore == null && File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(wav) && again != null
                && again.Beats.Select(b => b.AtMs).SequenceEqual(beats), restore);
            File.Delete(MediaAnalysis.SidecarPath(path));
            am = ProjectAnalysis.AnalyzeOne(media, false, true, null, CancellationToken.None);
            Check("T51-B yalnız analiz dosyası silindi → önbellekten okumada da besteden yeniden yazılır",
                am.Analysis != null && File.ReadAllText(MediaAnalysis.SidecarPath(path)).Length == json.Length, am.Error);
        }

        // B) Var olan vuruş bulucu aynı dosyada aynı ızgarayı buluyor mu ------------------------

        private static void T51_Tracker(string dir)
        {
            Console.WriteLine("       vuruş bulucu karşılaştırması (30 sn, 140 BPM; sapma = bulunan vuruş − kesin vuruş):");
            foreach (string style in new[] { "phonk", "trap" })
                for (int seed = 1; seed <= 3; seed++)
                {
                    MusicTrack t = MusicSynth.Render(style, T51Params(), seed);
                    string path = Path.Combine(dir, "tracker_" + style + seed + ".wav");
                    SfxFiles.WriteWav(path, t.Samples);
                    AudioAnalysisResult r = AudioAnalyzer.Analyze(path);
                    var truth = Enumerable.Range(0, t.Score.BeatCount).Select(k => t.Score.MsAt(k)).ToList();
                    var dev = r.Beats.Select(b => truth.Min(x => Math.Abs(x - b.AtMs))).OrderBy(x => x).ToList();
                    int near = truth.Count(x => r.Beats.Any(b => Math.Abs(b.AtMs - x) <= 20));
                    int off = dev.Count(x => x > 20);
                    Console.WriteLine("       " + style + " tohum " + seed + ": bpm " + r.Bpm + " güven " + r.Confidence.ToString("0.00") + "; " + truth.Count + " vuruşun "
                        + near + "'i ≤ 20 ms; bulunan " + r.Beats.Count + " vuruşun " + off + "'i ızgara dışı; ortanca " + (dev.Count > 0 ? dev[dev.Count / 2] : -1) + " ms");
                    if (style == "phonk")
                        Check("T51-B phonk tohum " + seed + ": var olan vuruş bulucu aynı ızgarayı buluyor (140 BPM, bulunanların hepsi ≤ 20 ms, gerçeklerin ≥ %85'i)",
                            r.Bpm == 140 && off == 0 && near >= truth.Count * 0.85, r.Bpm + " / " + off + " / " + near);
                }
        }

        // C) addMusic komutu --------------------------------------------------------------------

        private static void T51_Command(string dir)
        {
            SfxFiles.CacheDirectory = Path.Combine(dir, "cache_cmd");
            EditorSession s = NewSession();
            string empty = s.Document.ToJson();
            int steps = s.History.Count;
            CommandResult r = Run(s, "addMusic", "{\"style\":\"phonk\",\"seed\":5,\"atMs\":2000,\"volume\":0.7,\"key\":\"F#\"}");
            MediaRef m = s.Document.MediaPool.FirstOrDefault();
            ClipItem clip = s.Document.Tracks.SelectMany(t => t.Clips).FirstOrDefault();
            Track tr = s.Document.Tracks.FirstOrDefault(t => t.Clips.Count > 0);
            Check("T51-C addMusic Ok, createdIds [medya, klip]; boş projede varsayılan 30 sn, 140 BPM", r.Ok && r.CreatedIds.Count == 2 && m != null && m.DurationMs == 30000
                && m.Synth.Kind == "phonk" && m.Synth.Seed == 5 && m.Synth.Params["bpm"] == 140 && m.Synth.Params["key"] == 6 && File.Exists(m.Path), r.Ok ? "" : r.Errors[0].ToString());
            if (!r.Ok) return;
            Check("T51-C klip ses izinde, 2000 ms'de, ses düzeyi 0,7", clip != null && tr.Kind == ProjectDocument.AudioKind && clip.StartMs == 2000 && Math.Abs(clip.Volume - 0.7) < 1e-9);
            Check("T51-C TEK geri al adımı; geri al → eski belge bayt bayt, yinele → geri", s.History.Count == steps + 1 && s.Undo() && s.Document.ToJson() == empty && s.Redo() && s.Document.MediaPool.Count == 1);

            string json = s.Document.ToJson();
            ProjectLoadResult lr = ProjectDocument.Parse(json);
            Check("T51-C proje kaydı + yeniden yükleme: synth korunur, JSON aynı", lr.Success && lr.Document.MediaPool[0].Synth.SameAs(m.Synth) && lr.Document.ToJson() == json,
                lr.Errors.Count > 0 ? lr.Errors[0].ToString() : null);
            ProjectLoadResult broken = ProjectDocument.Parse(json.Replace("\"bpm\": 140", "\"bpm\": 999"));
            Check("T51-C bozuk synth (bpm 999) yüklemede anlaşılır hata", !broken.Success && broken.Errors.Any(e => e.Message.Contains("110..170")), string.Join("; ", broken.Errors));

            // ayrı analyze OLMADAN vuruş komutları: proje zamanında vuruş = 2000 + k·60000/140
            CommandResult mk = Run(s, "addMarker", "{\"atMs\":\"beat:8\"}");
            Check("T51-C analyze çalıştırmadan \"beat:8\" → 2000 + 3429 = 5429 ms", mk.Ok && s.Document.Markers.Count == 1 && s.Document.Markers[0].AtMs == 5429,
                mk.Ok ? s.Document.Markers.Select(x => x.AtMs.ToString()).FirstOrDefault() : mk.Errors[0].ToString());
            CommandResult sfx = Run(s, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"beats\",\"every\":16,\"seed\":3}");
            Check("T51-C placeSfxOnCuts on=beats kesin vuruşlarla çalışır", sfx.Ok && sfx.CreatedIds.Count > 0, sfx.Ok ? "" : sfx.Errors[0].ToString());

            // aynı tarif ikinci kez: medya çoğalmaz
            int media = s.Document.MediaPool.Count(x => x.Synth != null && x.Synth.Kind == "phonk");
            CommandResult again = Run(s, "addMusic", "{\"style\":\"phonk\",\"seed\":5,\"atMs\":40000,\"key\":\"F#\",\"durationMs\":30000}");
            Check("T51-C aynı tarif: aynı medya kullanılır, yeni klip", again.Ok && s.Document.MediaPool.Count(x => x.Synth != null && x.Synth.Kind == "phonk") == media,
                again.Ok ? "" : again.Errors[0].ToString());

            // süre verilmezse atMs'ten çizginin sonuna kadar
            EditorSession s2 = NewSession();
            Run(s2, "addGenerator", "{\"generator\":\"solid\",\"startMs\":0,\"durationMs\":20000}");
            CommandResult fit = Run(s2, "addMusic", "{\"style\":\"trap\",\"seed\":1,\"atMs\":4000}");
            Check("T51-C süre verilmezse atMs'ten zaman çizgisinin sonuna (16000 ms)", fit.Ok && s2.Document.MediaPool.Any(x => x.Synth != null && x.DurationMs == 16000),
                fit.Ok ? string.Join(",", s2.Document.MediaPool.Select(x => x.DurationMs)) : fit.Errors[0].ToString());
            EditorSession s3 = NewSession();
            CommandResult noSeed = Run(s3, "addMusic", "{\"style\":\"trap\",\"durationMs\":15000}");
            Check("T51-C tohum verilmezse rastgele seçilir ve belgede saklanır", noSeed.Ok && s3.Document.MediaPool[0].Synth.Seed >= 1, noSeed.Ok ? "" : noSeed.Errors[0].ToString());

            // hatalar (belge değişmez)
            ExpectError(NewSession(), "T51-C bilinmeyen tarz → öneri", "addMusic", "{\"style\":\"phonkk\"}", ErrorCodes.InvalidValue, "phonk", "style");
            ExpectError(NewSession(), "T51-C bpm aralık dışı", "addMusic", "{\"style\":\"trap\",\"bpm\":90}", ErrorCodes.OutOfRange, "110..180", "bpm");
            ExpectError(NewSession(), "T51-C ton anlaşılamadı", "addMusic", "{\"style\":\"trap\",\"key\":\"H\"}", ErrorCodes.InvalidValue, "Am", "key");
            ExpectError(NewSession(), "T51-C süre çok kısa", "addMusic", "{\"style\":\"trap\",\"durationMs\":9000,\"bpm\":110}", ErrorCodes.OutOfRange, "17455", "durationMs");
            ExpectError(NewSession(), "T51-C bilinmeyen argüman", "addMusic", "{\"style\":\"trap\",\"tempo\":120}", ErrorCodes.UnknownArg, null, "tempo");
            Check("T51-C addMusic komut listesinde; katalogda 2 tarz", CommandRegistry.All.Any(c => c.Name == "addMusic") && ((JArray)CommandRegistry.ListMusic()["styles"]).Count == 2);

            // vfxcli: liste + render (yanına analiz)
            string cli = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe");
            string outWav = Path.Combine(dir, "cli_trap.wav");
            var psi = new ProcessStartInfo(cli, "music render trap --seed 2 --bpm 150 --durationMs 15000 --key Bbm --out \"" + outWav + "\"")
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            string stdout;
            int exit;
            using (Process proc = Process.Start(psi))
            {
                stdout = proc.StandardOutput.ReadToEnd();
                proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                exit = proc.ExitCode;
            }
            MediaAnalysis a = AnalysisCache.TryLoad(outWav);
            Check("T51-C vfxcli music render: çıkış 0, WAV + kesin analiz (150 BPM)", exit == 0 && File.Exists(outWav) && a != null && a.Bpm == 150 && a.Confidence == 1 && stdout.Contains("A#m"), stdout);
        }
    }
}
