using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Audio;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace RenderSandbox
{
    // G42: ses karıştırıcı — gerçek ffmpeg ile uçtan uca dışa aktarma (seviye, hız/perde, senkron, uyarılar), basit proje eski yol,
    // önizleme gecikmeleri (sentetik kaynak + gerçek zamanlı sahte çıkış) ve karıştırma hızı.
    internal static partial class Program
    {
        // ---------------------------------------------------------------- Yardımcılar

        /// <summary>Dosyanın sesini 48 kHz stereo okuyup SOL kanalı float (−1..1) olarak verir.</summary>
        private static float[] G42ReadAudio(string path)
        {
            var left = new List<float>();
            using (var r = new AudioReader(path, 0))
            {
                var buf = new byte[AudioReader.BytesPerFrame * 4800];
                int have = 0;
                while (true)
                {
                    int n = r.Read(buf, have, buf.Length - have);
                    if (n <= 0) break;
                    have += n;
                    int whole = have - have % AudioReader.BytesPerFrame;
                    for (int i = 0; i < whole; i += AudioReader.BytesPerFrame)
                        left.Add((short)(buf[i] | (buf[i + 1] << 8)) / 32768f);
                    Buffer.BlockCopy(buf, whole, buf, 0, have - whole);
                    have -= whole;
                }
            }
            return left.ToArray();
        }

        /// <summary>Hann pencereli tek frekans GENLİĞİ (sinüsün tepe değeri): 2·|Σ x·w·e^(−jωn)| / Σ w.</summary>
        private static double G42Amp(float[] x, int from, int count, double hz)
        {
            double re = 0, im = 0, sw = 0;
            for (int i = 0; i < count; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (count - 1));
                double ph = 2 * Math.PI * hz * (from + i) / 48000.0;
                re += x[from + i] * w * Math.Cos(ph);
                im -= x[from + i] * w * Math.Sin(ph);
                sw += w;
            }
            return 2 * Math.Sqrt(re * re + im * im) / sw;
        }

        private static double G42Hz(float[] x, int from, int count, double lo, double hi)
        {
            double best = lo, bestA = -1;
            for (double hz = lo; hz <= hi; hz += 0.5)
            {
                double a = G42Amp(x, from, count, hz);
                if (a > bestA) { bestA = a; best = hz; }
            }
            return best;
        }

        private static double G42Db(double ratio) { return 20 * Math.Log10(ratio); }

        private static Media G42VideoWithTone(string name, string color, int seconds, int hz)
        {
            string src = System.IO.Path.Combine(_dir, name + "_src.mp4");
            Ffmpeg("-f lavfi -i \"color=c=" + color + ":size=320x180:rate=30:duration=" + seconds + "\" -f lavfi -i \"sine=frequency=" + hz + ":duration=" + seconds
                + "\" -c:a aac -shortest -vf " + Bt709Scale + " -c:v libx264 -pix_fmt yuv420p" + Bt709Tags + " \"" + src + "\"");
            return Import(src);
        }

        private static string G42AudioFile(EditorSession s, string path, long durationMs)
        {
            return Cmd(s, "addMedia", new JObject { ["path"] = path, ["durationMs"] = durationMs }.ToString());
        }

        private static EditorSession G42NewSession()
        {
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            Cmd(s, "setCanvas", "{\"width\":320,\"height\":180,\"background\":\"#000000\"}");
            return s;
        }

        private static string[] G42TempMixFiles()
        {
            return Directory.GetFiles(System.IO.Path.GetTempPath(), "vfx_mix_*");
        }

        private static ExportResult G42Export(ProjectDocument doc, string mp4, IProgress<double> progress = null, CancellationToken? ct = null)
        {
            return RenderService.Export(doc, Effects, new ExportOptions { OutputPath = mp4, MaxHeight = 180 }, progress, ct ?? CancellationToken.None);
        }

        // ---------------------------------------------------------------- Ana test

        private static void T_G42_Render()
        {
            Section("G42-R1) İki videolu + müzikli proje: ses dışa aktarılır, seviye, süre, iz ayarı");
            Media vA = G42VideoWithTone("g42_a", "red", 3, 440);
            Media vB = G42VideoWithTone("g42_b", "blue", 3, 880);
            string musicPath = System.IO.Path.Combine(_dir, "g42_music.wav");
            Ffmpeg("-f lavfi -i \"sine=frequency=1320:duration=6\" -ar 48000 -ac 2 \"" + musicPath + "\"");

            EditorSession s = G42NewSession();
            string mA = AddMediaCmd(s, vA), mB = AddMediaCmd(s, vB);
            string clA = AddClipCmd(s, mA, 0, 0, 3000);
            string vtrack = VideoTrackOf(s, clA);
            AddClipCmd(s, mB, 3000, 0, 3000, vtrack);
            string mMusic = G42AudioFile(s, musicPath, 6000);
            string atrack = Cmd(s, "addTrack", "{\"kind\":\"audio\"}");
            AddClipCmd(s, mMusic, 0, 0, 6000, atrack);
            Cmd(s, "setTrack", "{\"id\":\"" + atrack + "\",\"volume\":0.5}");
            ProjectDocument doc = s.Snapshot();

            string mp4 = System.IO.Path.Combine(_dir, "g42_multi.mp4");
            ExportResult r = G42Export(doc, mp4);
            Check("Export başarılı", r.Ok && File.Exists(mp4), string.Join("; ", r.Errors));
            Check("AUDIO_NOT_EXPORTED YOK (ses artık yazılıyor)", !r.Warnings.Any(w => w.Code == "AUDIO_NOT_EXPORTED"), string.Join("; ", r.Warnings.Select(w => w.Code)));
            VideoInfo vi = File.Exists(mp4) ? VideoInfo.Probe(mp4) : null;
            Check("çıktıda ses akışı var, 180 kare", vi != null && vi.HasAudio && r.FramesWritten == 180, vi == null ? "" : "HasAudio=" + vi.HasAudio + " kare=" + r.FramesWritten);
            float[] a = vi != null ? G42ReadAudio(mp4) : new float[0];
            double srcRef = 0.088;   // placeholder
            double seconds = a.Length / 48000.0;
            Check("ses süresi ≈ 6,0 sn (±0,1): " + Inv(seconds), Math.Abs(seconds - 6.0) < 0.1);

            if (a.Length >= 48000 * 6)
            {
                // Başvuru: aynı kaynak dosyaları AudioReader ile (aynı 48 kHz stereo dönüşümüyle; mono → stereo −3 dB) ölç. sine süzgeci 1/8 genlikli.
                double Src = G42Amp(G42ReadAudio(vA.Path), 24000, 96000, 440);
                double Src880 = G42Amp(G42ReadAudio(vB.Path), 24000, 96000, 880);
                double SrcMusic = G42Amp(G42ReadAudio(musicPath), 24000, 96000, 1320);
                srcRef = Src;
                double a440 = G42Amp(a, 24000, 96000, 440), a880late = G42Amp(a, 24000 + 48000 * 3, 96000, 880);
                double m1 = G42Amp(a, 24000, 96000, 1320), m2 = G42Amp(a, 24000 + 48000 * 3, 96000, 1320);
                Check("A klibi 440 Hz, tam seviye: " + a440.ToString("0.0000") + " (kaynak " + Src.ToString("0.0000") + "; ±1 dB)", Math.Abs(G42Db(a440 / Src)) < 1.0);
                Check("B klibi 880 Hz ikinci yarıda, tam seviye: " + a880late.ToString("0.0000") + " (kaynak " + Src880.ToString("0.0000") + ")", Math.Abs(G42Db(a880late / Src880)) < 1.0);
                Check("müzik (iz volume 0,5): 1320 Hz iki yarıda da −6 dB: " + m1.ToString("0.0000") + " / " + m2.ToString("0.0000"),
                    Math.Abs(G42Db(m1 / (SrcMusic * 0.5))) < 1.0 && Math.Abs(G42Db(m2 / (SrcMusic * 0.5))) < 1.0);
                double a880early = G42Amp(a, 24000, 96000, 880), a440late = G42Amp(a, 24000 + 48000 * 3, 96000, 440);
                Check("B klibi ilk yarıda, A klibi ikinci yarıda SESSİZ (kaçak yok): " + a880early.ToString("0.0000") + " / " + a440late.ToString("0.0000"), a880early < 0.005 && a440late < 0.005);
            }
            else Check("ses okunabildi", false, "yalnız " + a.Length + " örnek");

            // iz sessiz → çıktıda müzik yok
            Cmd(s, "setTrack", "{\"id\":\"" + atrack + "\",\"muted\":true}");
            string mp4m = System.IO.Path.Combine(_dir, "g42_multi_muted.mp4");
            ExportResult rm = G42Export(s.Snapshot(), mp4m);
            float[] am = rm.Ok ? G42ReadAudio(mp4m) : new float[0];
            Check("müzik izi sessiz → 1320 Hz yok, 440 Hz var", rm.Ok && am.Length > 48000 * 3 && G42Amp(am, 24000, 96000, 1320) < 0.002 && G42Amp(am, 24000, 96000, 440) > srcRef * 0.8, string.Join("; ", rm.Errors));
            Cmd(s, "setTrack", "{\"id\":\"" + atrack + "\",\"muted\":false,\"solo\":true}");
            string mp4s = System.IO.Path.Combine(_dir, "g42_multi_solo.mp4");
            ExportResult rs = G42Export(s.Snapshot(), mp4s);
            float[] asolo = rs.Ok ? G42ReadAudio(mp4s) : new float[0];
            Check("müzik izi solo → yalnız 1320 Hz (videoların sesi susar)", rs.Ok && asolo.Length > 48000 * 3 && G42Amp(asolo, 24000, 96000, 1320) > srcRef * 0.3 && G42Amp(asolo, 24000, 96000, 440) < 0.002, string.Join("; ", rs.Errors));
            Check("geçici karışım dosyası (vfx_mix_*) kalmadı", G42TempMixFiles().Length == 0, string.Join(", ", G42TempMixFiles()));

            // vfxcli render aynı yolu kullanır
            string proj = System.IO.Path.Combine(_dir, "g42_cli.vfxproj");
            Cmd(s, "setTrack", "{\"id\":\"" + atrack + "\",\"solo\":false}");
            File.WriteAllText(proj, s.Document.ToJson(), new UTF8Encoding(false));
            string cliOut = System.IO.Path.Combine(_dir, "g42_cli.mp4");
            CliResult cr = Cli("render " + Q(proj) + " --out " + Q(cliOut) + " --height 180");
            VideoInfo cvi = File.Exists(cliOut) ? VideoInfo.Probe(cliOut) : null;
            Check("vfxcli render çok klipli projede seslidir (çıkış 0, ses var)", cr.Code == 0 && cvi != null && cvi.HasAudio, cr.Out + cr.Err);
            CliResult cmds = Cli("commands");
            Check("vfxcli commands setTrack'i listeler", cmds.Code == 0 && cmds.Out.Contains("\"setTrack\""));

            Section("G42-R2) Hız 2 (atempo): perde korunur, süre yarıya iner");
            Media vH = G42VideoWithTone("g42_h", "green", 4, 440);
            EditorSession h = G42NewSession();
            string mh = AddMediaCmd(h, vH);
            string ch = AddClipCmd(h, mh, 0, 0, 4000);
            Cmd(h, "setClip", "{\"id\":\"" + ch + "\",\"speed\":2}");
            string hmp4 = System.IO.Path.Combine(_dir, "g42_speed2.mp4");
            ExportResult hr = G42Export(h.Snapshot(), hmp4);
            Check("hız 2 Export başarılı, 60 kare (±1)", hr.Ok && Math.Abs(hr.FramesWritten - 60) <= 1, string.Join("; ", hr.Errors) + " kare=" + hr.FramesWritten);
            float[] ha = hr.Ok ? G42ReadAudio(hmp4) : new float[0];
            double hs = ha.Length / 48000.0;
            Check("ses süresi ≈ 2,0 sn (±1 kare): " + Inv(hs), Math.Abs(hs - 2.0) <= 1.0 / 30 + 0.02);
            double hz = ha.Length > 81600 ? G42Hz(ha, 9600, 72000, 420, 460) : 0;
            Check("hız 2'de ton hâlâ 440 Hz (±2): " + Inv(hz) + " Hz", Math.Abs(hz - 440) <= 2.0);
            // bilerek-boz: atempo yerine "naif hızlandırma" (örnekleme hızını iki katına çıkar) perdeyi 880 Hz'e kaydırır: kontrol bunu yakalamalı
            string naive = System.IO.Path.Combine(_dir, "g42_naive.m4a");
            Ffmpeg("-i \"" + vH.Path + "\" -vn -af asetrate=96000,aresample=48000 -c:a aac \"" + naive + "\"");
            float[] na = G42ReadAudio(naive);
            double nhz = na.Length > 81600 ? G42Hz(na, 9600, 72000, 420, 920) : 0;
            Check("bilerek-boz: perdesi kayan (naif 2× hızlandırma → " + Inv(nhz) + " Hz) ses perde kontrolünden DÜŞER", !(Math.Abs(nhz - 440) <= 2.0));

            Section("G42-R3) Senkron: 2000 ms'de bip + aynı karede beyaz kare");
            string syncSrc = System.IO.Path.Combine(_dir, "g42_sync_src.mp4");
            Ffmpeg("-f lavfi -i \"color=c=black:size=320x180:rate=30:duration=4\" -f lavfi -i \"sine=frequency=1000:duration=0.1\""
                + " -vf \"drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable=eq(n\\,60)\" -af \"adelay=2000|2000,apad=whole_dur=4\""
                + " -c:a aac -c:v libx264 -pix_fmt yuv420p -t 4 \"" + syncSrc + "\"");
            Media sm = Import(syncSrc);
            Media tail = ColorMedia("g42_tail", "blue", 2);
            EditorSession sy = G42NewSession();
            string msy = AddMediaCmd(sy, sm), mtail = AddMediaCmd(sy, tail);
            string csy = AddClipCmd(sy, msy, 0, 0, 4000);
            AddClipCmd(sy, mtail, 4000, 0, 1000, VideoTrackOf(sy, csy));
            string smp4 = System.IO.Path.Combine(_dir, "g42_sync.mp4");
            ExportResult sr = G42Export(sy.Snapshot(), smp4);
            Check("senkron projesi dışa aktarıldı", sr.Ok, string.Join("; ", sr.Errors));
            if (sr.Ok)
            {
                double whiteMs = -1;
                for (int f = 50; f < 72; f++)
                {
                    int[] px = Px(ReadFrame(smp4, 320, 180, new FrameRate(30, 1), f), 160, 90, 320);
                    if (px[0] > 200 && px[1] > 200 && px[2] > 200) { whiteMs = f * 1000.0 / 30; break; }
                }
                double beepMs = G42FirstBeepMs(G42ReadAudio(smp4));
                double diff = Math.Abs(beepMs - whiteMs);
                Check("bip " + Inv(beepMs) + " ms, beyaz kare " + Inv(whiteMs) + " ms → fark " + Inv(diff) + " ms ≤ 33", whiteMs >= 0 && beepMs >= 0 && diff <= 33.4);

                // bilerek-boz: sesi 100 ms (3 kare) geciktirilmiş kopya aynı ölçümden DÜŞMELİ
                string shifted = System.IO.Path.Combine(_dir, "g42_sync_shifted.m4a");
                Ffmpeg("-i \"" + smp4 + "\" -vn -af adelay=100|100 -c:a aac \"" + shifted + "\"");
                double shiftedBeep = G42FirstBeepMs(G42ReadAudio(shifted));
                Check("bilerek-boz: sesi 3 kare (100 ms) kaydıran sürüm senkron kontrolünden DÜŞER (fark " + Inv(Math.Abs(shiftedBeep - whiteMs)) + " ms)",
                    Math.Abs(shiftedBeep - whiteMs) > 33.4);
            }

            Section("G42-R4) Basit proje: eski yol (kaynak sesi bayt bayt kopyalanır), ayar varsa karıştırıcı");
            Media mainM = MakeMedia("g42_simple", "testsrc2=size=320x180:rate=30:duration=4", true);
            ProjectDocument simple = MakeDoc(mainM);
            Check("basit belge: karıştırıcı GEREKMEZ (eski yol)", Compositor.IsSimple(simple) && !RenderService.AudioNeedsMixer(simple));
            string sp1 = System.IO.Path.Combine(_dir, "g42_simple1.mp4"), sp2 = System.IO.Path.Combine(_dir, "g42_simple2.mp4");
            ExportResult s1 = G42Export(simple, sp1), s2 = G42Export(simple, sp2);
            Check("basit proje iki kez dışa aktarma: çıktı dosyaları BAYT BAYT aynı", s1.Ok && s2.Ok && File.ReadAllBytes(sp1).SequenceEqual(File.ReadAllBytes(sp2)), string.Join("; ", s1.Errors));
            string srcAac = System.IO.Path.Combine(_dir, "g42_src_audio.aac"), outAac = System.IO.Path.Combine(_dir, "g42_out_audio.aac");
            Ffmpeg("-i \"" + mainM.Path + "\" -vn -c:a copy -f adts \"" + srcAac + "\"");
            Ffmpeg("-i \"" + sp1 + "\" -vn -c:a copy -f adts \"" + outAac + "\"");
            Check("basit proje: çıktının ses akışı kaynağınkiyle bayt bayt aynı (kopya)", File.Exists(outAac) && File.ReadAllBytes(srcAac).SequenceEqual(File.ReadAllBytes(outAac)));

            ProjectDocument simpleHalf = simple.Clone();
            simpleHalf.Tracks.First(t => t.Kind == "video").Volume = 0.5;
            Check("basit projede iz volume 0,5 → karıştırıcı gerekir", RenderService.AudioNeedsMixer(simpleHalf));
            string sph = System.IO.Path.Combine(_dir, "g42_simple_half.mp4");
            ExportResult shr = G42Export(simpleHalf, sph);
            float[] full = G42ReadAudio(sp1), half = shr.Ok ? G42ReadAudio(sph) : new float[0];
            double ratio = full.Length > 96000 && half.Length > 96000 ? G42Amp(half, 24000, 72000, 440) / G42Amp(full, 24000, 72000, 440) : 0;
            Check("basit projede iz volume 0,5 → çıktı ses −6 dB (" + G42Db(Math.Max(ratio, 1e-9)).ToString("0.0") + " dB)", shr.Ok && Math.Abs(G42Db(ratio) + 6.02) < 0.8, string.Join("; ", shr.Errors));

            Section("G42-R5) Keyframe'li hız → klip susar + uyarı, görüntü tamam; kesik ses kaynağı");
            EditorSession k = G42NewSession();
            string mk = AddMediaCmd(k, vH);
            string ck = AddClipCmd(k, mk, 0, 0, 4000);
            Cmd(k, "setKeyframe", "{\"id\":\"" + ck + "\",\"path\":\"speed\",\"tMs\":0,\"v\":1}");
            Cmd(k, "setKeyframe", "{\"id\":\"" + ck + "\",\"path\":\"speed\",\"tMs\":2000,\"v\":2}");
            string kmp4 = System.IO.Path.Combine(_dir, "g42_kspeed.mp4");
            ExportResult kr = G42Export(k.Snapshot(), kmp4);
            Check("keyframe'li hız: Export başarılı + AUDIO_SPEED_KEYFRAMED uyarısı + kare var",
                kr.Ok && kr.FramesWritten > 0 && kr.Warnings.Any(w => w.Code == "AUDIO_SPEED_KEYFRAMED" && w.Message.Contains("sabit hız verin")), string.Join("; ", kr.Errors) + " | " + string.Join("; ", kr.Warnings.Select(w => w.Code)));
            Check("keyframe'li hız: AUDIO_NOT_EXPORTED YOK (yazılabildi: sessizlik)", !kr.Warnings.Any(w => w.Code == "AUDIO_NOT_EXPORTED"));
            float[] ka = kr.Ok ? G42ReadAudio(kmp4) : new float[0];
            Check("keyframe'li hız: klibin sesi susturuldu (ses tepe < 0,001)", ka.Length > 48000 && ka.Max(Math.Abs) < 0.001f);

            string cutM4a = System.IO.Path.Combine(_dir, "g42_cut_full.m4a");
            Ffmpeg("-f lavfi -i \"sine=frequency=700:duration=6\" -c:a aac -movflags +faststart \"" + cutM4a + "\"");
            string cutPath = System.IO.Path.Combine(_dir, "g42_cut.m4a");
            byte[] cb = File.ReadAllBytes(cutM4a);
            File.WriteAllBytes(cutPath, cb.Take((int)(cb.Length * 0.5)).ToArray());
            EditorSession c = G42NewSession();
            string mcv = AddMediaCmd(c, vA);
            string ccl = AddClipCmd(c, mcv, 0, 0, 3000);
            string mcut = G42AudioFile(c, cutPath, 6000);
            string catr = Cmd(c, "addTrack", "{\"kind\":\"audio\"}");
            AddClipCmd(c, mcut, 0, 0, 6000, catr);   // dosya yarıda kesik: ~3 sn'den sonrası yok
            string cmp4 = System.IO.Path.Combine(_dir, "g42_cutsrc.mp4");
            ExportResult cr2 = G42Export(c.Snapshot(), cmp4);
            Check("kesik ses kaynağı: dışa aktarma BİTER (Ok), 180 kare", cr2.Ok && cr2.FramesWritten == 180, string.Join("; ", cr2.Errors));
            Check("kesik ses kaynağı: uyarı MEDIA_DECODE_WARNING, o klip adıyla", cr2.Warnings.Any(w => w.Code == "MEDIA_DECODE_WARNING" && w.Message.Contains("klibinin sesi okunamadı")), string.Join("; ", cr2.Warnings.Select(w => w.Code + ":" + w.Message)));
            float[] ca = cr2.Ok ? G42ReadAudio(cmp4) : new float[0];
            Check("kesik klip kesimden sonra susar (4–5,5 sn'de 700 Hz yok), baştaki kısmı çalar (700 Hz var), video sesi (440 Hz) sürer",
                ca.Length > 48000 * 6 - 4800 && G42Amp(ca, 24000, 48000, 700) > 0.03 && G42Amp(ca, 48000 * 4, 72000, 700) < 0.003 && G42Amp(ca, 24000, 48000, 440) > srcRef * 0.8, ca.Length.ToString());

            Section("G42-R6) İptal: geçici karışım dosyası kalmaz");
            using (var cts = new CancellationTokenSource())
            {
                var prog = new ListProgress { OnReport = v => { if (v > 0.35) cts.Cancel(); } };
                string cancelMp4 = System.IO.Path.Combine(_dir, "g42_cancel.mp4");
                bool cancelled = false;
                try { G42Export(doc, cancelMp4, prog, cts.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                Check("iptal → OperationCanceledException, yarım mp4 yok, vfx_mix_* yok", cancelled && !File.Exists(cancelMp4) && G42TempMixFiles().Length == 0, string.Join(", ", G42TempMixFiles()));
            }
        }

        private static double G42FirstBeepMs(float[] a)
        {
            for (int i = 0; i < a.Length; i++)
                if (Math.Abs(a[i]) > 0.02f) return i / 48.0;
            return -1;
        }

        // ---------------------------------------------------------------- Karıştırma hızı

        private sealed class TableSource : IAudioSource
        {
            private readonly float[] _table = new float[48000];
            public TableSource(double hz, double amp) { for (int i = 0; i < _table.Length; i++) _table[i] = (float)(amp * Math.Sin(2 * Math.PI * hz * i / 48000.0)); }
            public bool HasAudio(MediaRef media) { return true; }
            public IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error)
            {
                error = null;
                return new TableStream(_table, (long)(sourceStartMs * 48 / 1) % 48000, (long)Math.Max(0, (media.DurationMs - sourceStartMs) / tempo * 48));
            }
        }

        private sealed class TableStream : IAudioStream
        {
            private readonly float[] _t; private long _pos; private readonly long _total; private long _i;
            public TableStream(float[] t, long start, long total) { _t = t; _pos = start; _total = total; }
            public int Read(float[] dst, int off, int frames)
            {
                int n = (int)Math.Min(frames, _total - _i);
                for (int k = 0; k < n; k++) { float x = _t[_pos]; if (++_pos == _t.Length) _pos = 0; dst[(off + k) * 2] = x; dst[(off + k) * 2 + 1] = x; }
                _i += n;
                return n;
            }
            public string Problem() { return null; }
            public void Cancel() { }
            public void Dispose() { }
        }

        private static void T_G42_MixSpeed()
        {
            Section("G42-R7) Karıştırma hızı: 10 dk, 4 izli (2 video + 2 müzik), CPU");
            var s = new EditorSession(ProjectDocument.CreateEmpty(new FrameRate(30, 1)), Effects, null, 1);
            var src = new TableSource(440, 0.2);
            Func<string, string> media = name => Cmd(s, "addMedia", "{\"path\":\"C:\\\\v\\\\" + name + "\",\"durationMs\":600000" + (name.EndsWith(".mp4") ? ",\"width\":320,\"height\":180,\"hasAudio\":true" : "") + "}");
            string v1 = media("v1.mp4"), v2 = media("v2.mp4"), m1 = media("m1.m4a"), m2 = media("m2.m4a");
            string t1 = Cmd(s, "addTrack", "{\"kind\":\"video\"}"), t2 = Cmd(s, "addTrack", "{\"kind\":\"video\"}");
            string t3 = Cmd(s, "addTrack", "{\"kind\":\"audio\"}"), t4 = Cmd(s, "addTrack", "{\"kind\":\"audio\"}");
            AddClipCmd(s, v1, 0, 0, 600000, t1);
            AddClipCmd(s, v2, 0, 0, 600000, t2);
            string c3 = AddClipCmd(s, m1, 0, 0, 600000, t3);
            AddClipCmd(s, m2, 0, 0, 600000, t4);
            Cmd(s, "setClip", "{\"id\":\"" + c3 + "\",\"volume\":0.5,\"fadeInMs\":2000,\"fadeOutMs\":5000}");
            ProjectDocument doc = s.Snapshot();
            long frames = 600L * 48000;
            string wav = System.IO.Path.Combine(_dir, "g42_perf.wav");
            var sw = Stopwatch.StartNew();
            AudioMixdownResult r = AudioMixdown.WriteWav(doc, src, wav, frames, CancellationToken.None, null);
            sw.Stop();
            double x = 600.0 / sw.Elapsed.TotalSeconds;
            Check("10 dk / 4 iz karıştırma başarılı, WAV boyutu doğru", r.Path != null && new FileInfo(wav).Length == 44 + frames * 4, r.Error);
            Console.WriteLine("   karıştırma süresi " + Inv(sw.Elapsed.TotalSeconds) + " sn = gerçek zamanın " + Inv(x) + " katı (paralel yükte olabilir; ffmpeg çözme dahil DEĞİL: sentetik kaynak)");
            Check("gerçek zamandan ≥ 20× hızlı (" + Inv(x) + "×)", x >= 20.0);
            try { File.Delete(wav); } catch (IOException) { }
        }

        // ---------------------------------------------------------------- Önizleme gecikmeleri

        /// <summary>Gerçek zamanlı tüketen sahte çıkış: kuyruk 12000 örnek (250 ms), her yazı parçasının DUYULACAĞI an kaydedilir.</summary>
        private sealed class RtOutput : IAudioOutput
        {
            public const int Capacity = 12000;
            private readonly object _lock = new object();
            private double _queued;                  // kuyruktaki örnek
            private long _lastTicks = Stopwatch.GetTimestamp();
            private long _played;
            public readonly List<Chunk> Chunks = new List<Chunk>();
            public int Resets;
            public float Volume { get; set; }

            public sealed class Chunk { public long WrittenTicks; public long AudibleTicks; public float Peak; public int ResetsBefore; }

            public bool Open(out string error) { error = null; return true; }

            private void Drain()
            {
                long now = Stopwatch.GetTimestamp();
                double drained = (now - _lastTicks) / (double)Stopwatch.Frequency * 48000.0;
                _lastTicks = now;
                double d = Math.Min(drained, _queued);
                _queued -= d;
                _played += (long)d;
            }

            public bool Write(byte[] data, int count, Func<bool> cancel)
            {
                int frames = count / 4;
                while (true)
                {
                    lock (_lock)
                    {
                        Drain();
                        if (_queued + frames <= Capacity) break;
                    }
                    if (cancel != null && cancel()) return false;
                    Thread.Sleep(2);
                }
                float peak = 0;
                for (int i = 0; i + 1 < count; i += 2) peak = Math.Max(peak, Math.Abs((short)(data[i] | (data[i + 1] << 8))) / 32768f);
                lock (_lock)
                {
                    Drain();
                    long audible = Stopwatch.GetTimestamp() + (long)(_queued / 48000.0 * Stopwatch.Frequency);
                    Chunks.Add(new Chunk { WrittenTicks = Stopwatch.GetTimestamp(), AudibleTicks = audible, Peak = peak, ResetsBefore = Resets });
                    _queued += frames;
                }
                return true;
            }

            public void Pause() { }
            public void Resume() { }
            public void Reset() { lock (_lock) { _queued = 0; _played = 0; _lastTicks = Stopwatch.GetTimestamp(); Resets++; } }
            public long PlayedFrames { get { lock (_lock) { Drain(); return _played; } } }
            public bool HasQueued { get { lock (_lock) { Drain(); return _queued > 0; } } }
            public void Dispose() { }
        }

        private sealed class DcSource : IAudioSource
        {
            public bool HasAudio(MediaRef media) { return true; }
            public IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error) { error = null; return new DcStream(); }
        }

        private sealed class DcStream : IAudioStream
        {
            public int Read(float[] dst, int off, int frames) { for (int i = 0; i < frames * 2; i++) dst[off * 2 + i] = 0.2f; return frames; }
            public string Problem() { return null; }
            public void Cancel() { }
            public void Dispose() { }
        }

        private static void T_G42_PreviewLatency()
        {
            Section("G42-R8) Önizleme: atlama sonrası ilk ses ≤ 150 ms, ses düzeyi değişikliği ≤ 200 ms'de duyulur");
            Media v1 = ColorMedia("g42_pv1", "red", 6), v2 = ColorMedia("g42_pv2", "blue", 6);
            EditorSession s = G42NewSession();
            string m1 = AddMediaCmd(s, v1), m2 = AddMediaCmd(s, v2);
            string c1 = AddClipCmd(s, m1, 0, 0, 6000);
            AddClipCmd(s, m2, 0, 0, 6000, Cmd(s, "addTrack", "{\"kind\":\"video\"}"));
            Cmd(s, "setClip", "{\"id\":\"" + c1 + "\",\"volume\":1}");
            string atr = VideoTrackOf(s, c1);

            Func<IAudioSource> old = PreviewPlayer.DefaultAudioSource;
            PreviewPlayer.DefaultAudioSource = () => new DcSource();
            var output = new RtOutput();
            var player = new PreviewPlayer(Effects, () => output, RenderBackend.Cpu);
            try
            {
                player.SetDocument(s.Snapshot());
                SpinUntil(() => player.FrameCount > 1, 5000);
                player.Play();
                SpinUntil(() => output.Chunks.Count > 4, 5000);
                Check("karıştırıcı çalma başladı (ses saati kullanılıyor)", output.Chunks.Count > 4 && player.AudioStarts >= 1, "chunk=" + output.Chunks.Count);
                Check("çalarken iz ölçümleri geliyor (Levels): tepe ≈ 0,4 (iki klip × 0,2)", WaitLevels(player, 0.35f, 0.45f));

                var seekMs = new List<double>();
                for (int round = 0; round < 3; round++)
                {
                    int resetsBefore = output.Resets;
                    long t0 = Stopwatch.GetTimestamp();
                    player.Seek(60 + round * 30);
                    SpinUntil(() => output.Chunks.Any(c => c.ResetsBefore > resetsBefore && c.WrittenTicks > t0 && c.Peak > 0.1f), 3000);
                    RtOutput.Chunk first = output.Chunks.FirstOrDefault(c => c.ResetsBefore > resetsBefore && c.WrittenTicks > t0 && c.Peak > 0.1f);
                    seekMs.Add(first == null ? 9999 : (first.WrittenTicks - t0) * 1000.0 / Stopwatch.Frequency);
                    Thread.Sleep(300);
                }
                double seekMax = seekMs.Max();
                Console.WriteLine("   atlama → ilk sesli blok (ms): " + string.Join(", ", seekMs.Select(Inv)) + "   (paralel yükte; sentetik kaynak, ffmpeg süreci yok)");
                Check("atlama → ilk sesli blok en çok " + Inv(seekMax) + " ms ≤ 150", seekMax <= 150);

                // ses düzeyi: izin ses düzeyini 0,5'e çek; çalma kuyruğuna giren ilk yarım seviyeli blok ne zaman duyulur?
                var volMs = new List<double>();
                for (int round = 0; round < 3; round++)
                {
                    float expect = round % 2 == 0 ? 0.3f : 0.4f;       // iz 0,5 iken 0,1 + 0,2 = 0,3; 1 iken 0,2 + 0,2 = 0,4
                    Thread.Sleep(400);
                    int before = output.Chunks.Count;
                    long t0 = Stopwatch.GetTimestamp();
                    Cmd(s, "setTrack", "{\"id\":\"" + atr + "\",\"volume\":" + (round % 2 == 0 ? "0.5" : "1") + "}");
                    player.SetDocument(s.Snapshot());
                    SpinUntil(() => output.Chunks.Skip(before).Any(c => Math.Abs(c.Peak - expect) < 0.03f && c.WrittenTicks > t0), 3000);
                    RtOutput.Chunk hit = output.Chunks.Skip(before).FirstOrDefault(c => Math.Abs(c.Peak - expect) < 0.03f && c.WrittenTicks > t0);
                    volMs.Add(hit == null ? 9999 : (hit.AudibleTicks - t0) * 1000.0 / Stopwatch.Frequency);
                }
                double volMax = volMs.Max();
                Console.WriteLine("   ses düzeyi değişikliği → duyulma (ms): " + string.Join(", ", volMs.Select(Inv)) + "   (paralel yükte)");
                Check("ses düzeyi değişikliği en çok " + Inv(volMax) + " ms'de duyulur ≤ 200", volMax <= 200);
            }
            finally
            {
                player.Dispose();
                PreviewPlayer.DefaultAudioSource = old;
            }
        }

        private static bool WaitLevels(PreviewPlayer p, float lo, float hi)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 2000)
            {
                AudioLevels lv = p.AudioLevels;
                if (lv != null && lv.MasterPeak >= lo && lv.MasterPeak <= hi && lv.TrackIds.Length >= 2) return true;
                Thread.Sleep(20);
            }
            return false;
        }

        private static void SpinUntil(Func<bool> cond, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (!cond() && sw.ElapsedMilliseconds < timeoutMs) Thread.Sleep(5);
        }
    }
}
