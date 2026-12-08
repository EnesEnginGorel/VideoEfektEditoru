using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MyProject.Engine;
using MyProject.Engine.Audio;
using MyProject.Effects;
using MyProject.Engine.Audio.Sfx;
using MyProject.Engine.Render;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G76: kodla ses efekti üretici (8 tür) + addSfx / placeSfxOnCuts / listSfx + iki küçük düzeltme (efekt sınırı = zaman çizgisi, check-effect geçiş/üretici).
    // Hepsi saf C#: ffmpeg yok (WavFileAudioSource). WAV'lar %TEMP%\G76\ altına yazılır (öğrenci dinleyecek).
    internal static partial class Program
    {
        private const double G76PeakLimit = 0.89125094;   // 10^(-1/20): −1 dBFS

        // ---------------------------------------------------------------- Ölçüm yardımcıları

        private static float[] G76Render(string kind, string paramsJson, int seed)
        {
            var prms = new Dictionary<string, double>();
            if (paramsJson != null)
                foreach (JProperty p in JObject.Parse(paramsJson).Properties()) prms[p.Name] = (double)p.Value;
            return SfxLibrary.Render(kind, prms, seed);
        }

        private static double G76Rms(float[] st, long fromMs, long toMs, int channel = -1)
        {
            long a = Math.Max(0, fromMs * 48), b = Math.Min(st.Length / 2, toMs * 48);
            double sum = 0; long n = 0;
            for (long i = a; i < b; i++)
            {
                if (channel < 0) { sum += (double)st[i * 2] * st[i * 2] + (double)st[i * 2 + 1] * st[i * 2 + 1]; n += 2; }
                else { sum += (double)st[i * 2 + channel] * st[i * 2 + channel]; n++; }
            }
            return n == 0 ? 0 : Math.Sqrt(sum / n);
        }

        private static double G76Energy(float[] st, long fromSample, long toSample)
        {
            double sum = 0;
            for (long i = fromSample; i < Math.Min(toSample, st.Length / 2); i++) sum += (double)st[i * 2] * st[i * 2] + (double)st[i * 2 + 1] * st[i * 2 + 1];
            return sum;
        }

        /// <summary>Radix-2 FFT (yerinde). re/im uzunluğu 2'nin kuvveti.</summary>
        private static void G76Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int u = i + k, v = i + k + len / 2;
                        double xr = re[v] * cr - im[v] * ci, xi = re[v] * ci + im[v] * cr;
                        re[v] = re[u] - xr; im[v] = im[u] - xi;
                        re[u] += xr; im[u] += xi;
                        double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                    }
                }
            }
        }

        /// <summary>Hann pencereli güç spektrumu (sol kanal): [bin] = güç; bin aralığı 48000/size Hz.</summary>
        private static double[] G76Spectrum(float[] st, long startSample, int size)
        {
            var re = new double[size];
            var im = new double[size];
            for (int i = 0; i < size; i++)
            {
                long s = startSample + i;
                double x = s >= 0 && s < st.Length / 2 ? st[s * 2] : 0;
                re[i] = x * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (size - 1)));
            }
            G76Fft(re, im);
            var p = new double[size / 2];
            for (int i = 0; i < p.Length; i++) p[i] = re[i] * re[i] + im[i] * im[i];
            return p;
        }

        private static double G76Centroid(float[] st, long startSample, int size)
        {
            double[] p = G76Spectrum(st, startSample, size);
            double num = 0, den = 0;
            for (int i = 1; i < p.Length; i++) { num += p[i] * i * 48000.0 / size; den += p[i]; }
            return den > 0 ? num / den : 0;
        }

        private static double G76DominantHz(float[] st, long startSample, int size)
        {
            double[] p = G76Spectrum(st, startSample, size);
            int best = 1;
            for (int i = 2; i < p.Length; i++) if (p[i] > p[best]) best = i;
            return best * 48000.0 / size;
        }

        private static byte[] G76Bytes(float[] a)
        {
            var b = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, b, 0, b.Length);
            return b;
        }

        private static float[] G76ReadWav(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            int pos = 12;
            while (pos + 8 <= b.Length)
            {
                int size = BitConverter.ToInt32(b, pos + 4);
                if (b[pos] == 'd' && b[pos + 1] == 'a' && b[pos + 2] == 't' && b[pos + 3] == 'a')
                {
                    int n = Math.Min(size, b.Length - pos - 8) / 2;
                    var s = new float[n];
                    for (int i = 0; i < n; i++) s[i] = BitConverter.ToInt16(b, pos + 8 + i * 2) / 32768f;
                    return s;
                }
                pos += 8 + size + (size & 1);
            }
            return new float[0];
        }

        /// <summary>Video medyası için sessiz-hafif sinüs, kodla üretilen ses için WAV: tek karıştırıcı kaynağı (ffmpeg yok).</summary>
        private sealed class G76Source : IAudioSource
        {
            private readonly WavFileAudioSource _wav = new WavFileAudioSource();
            public int WavOpens;
            public bool HasAudio(MediaRef media) { return media.Kind == MediaRef.AudioKind || media.Kind == MediaRef.VideoKind; }

            public IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error)
            {
                if (media.Kind == MediaRef.AudioKind) { WavOpens++; return _wav.Open(media, sourceStartMs, tempo, out error); }
                error = null;
                return new G76Tone(media.DurationMs, sourceStartMs);
            }
        }

        private sealed class G76Tone : IAudioStream
        {
            private readonly long _total; private readonly double _start; private long _pos;
            public G76Tone(long durMs, double startMs) { _total = (long)((durMs - startMs) * 48); _start = startMs / 1000.0; }
            public int Read(float[] dst, int frameOffset, int frames)
            {
                int n = (int)Math.Min(frames, _total - _pos);
                for (int i = 0; i < n; i++)
                {
                    float x = (float)(0.03 * Math.Sin(2 * Math.PI * 220 * (_start + (_pos + i) / 48000.0)));
                    dst[(frameOffset + i) * 2] = x; dst[(frameOffset + i) * 2 + 1] = x;
                }
                _pos += n;
                return n;
            }
            public string Problem() { return null; }
            public void Cancel() { }
            public void Dispose() { }
        }

        private static string G76Err(CommandResult r) { return r.Errors.Count > 0 ? r.Errors[0].ToString() : "(hata yok)"; }

        // ---------------------------------------------------------------- Ana test

        private static void T_G76()
        {
            Section("G76) kodla ses efekti: üretici, belirlenimlilik, imzalar, addSfx, placeSfxOnCuts, mixdown, C-1/C-2");
            string dir = Path.Combine(Path.GetTempPath(), "G76");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            SfxFiles.CacheDirectory = Path.Combine(dir, "cache");

            G76_Kinds(dir);
            G76_Determinism();
            G76_Signatures();
            G76_AddSfx(dir);
            G76_PlaceOnCuts();
            G76_Mixdown(dir);
            G76_Fixes();
            G76_BreakOnPurpose();
        }

        // 1) Her tür: uzunluk, tepe, kenar, NaN ------------------------------------------------

        private static void G76_Kinds(string dir)
        {
            Check("G76-1 katalog 8 tür (whoosh, impact, riser, downlifter, bassdrop, glitch, shutter, swoosh_rev)",
                SfxLibrary.Kinds.Count == 8 && new[] { "whoosh", "impact", "riser", "downlifter", "bassdrop", "glitch", "shutter", "swoosh_rev" }.All(c => SfxLibrary.Find(c) != null));
            foreach (SfxKind k in SfxLibrary.Kinds)
            {
                float[] x = SfxLibrary.Render(k.Code, null, 7);
                int frames = x.Length / 2;
                long expect = k.DefaultDurationMs * 48L;
                bool len = Math.Abs(frames - expect) <= 1;
                double peak = 0; bool nan = false;
                foreach (float f in x) { if (float.IsNaN(f) || float.IsInfinity(f)) nan = true; else peak = Math.Max(peak, Math.Abs(f)); }
                // kenar: ilk/son 5 ms'de |x| ≤ yarım kosinüs yumuşak kenar × tepe (tık yok), uçlarda tam sessiz
                int fade = 240;
                bool edge = Math.Abs(x[0]) < 1e-6 && Math.Abs(x[1]) < 1e-6 && Math.Abs(x[x.Length - 1]) < 1e-3 && Math.Abs(x[x.Length - 2]) < 1e-3;
                for (int i = 0; i < fade && edge; i++)
                {
                    double w = 0.5 - 0.5 * Math.Cos(Math.PI * i / fade);
                    double bound = G76PeakLimit * w + 1e-6;
                    int tail = frames - 1 - i;
                    if (Math.Abs(x[i * 2]) > bound || Math.Abs(x[i * 2 + 1]) > bound || Math.Abs(x[tail * 2]) > bound || Math.Abs(x[tail * 2 + 1]) > bound) edge = false;
                }
                Check("G76-1 " + k.Code + ": uzunluk " + frames + " ≈ " + expect + " (±1), tepe " + peak.ToString("0.000") + " ≤ −1 dBFS, NaN yok, baş/son 5 ms'de tık yok, sessiz değil",
                    len && peak <= G76PeakLimit && peak > 0.2 && !nan && edge, "len=" + len + " peak=" + peak + " nan=" + nan + " edge=" + edge);
                SfxFiles.WriteWav(Path.Combine(dir, k.Code + ".wav"), x);
            }
            // uç ayarlar: en kısa/en uzun süre, perde ±12, ton 0/1, şiddet 0/1, pan ±1: hepsinde sınır ve NaN
            bool extremeOk = true; string why = null;
            foreach (SfxKind k in SfxLibrary.Kinds)
                foreach (string pj in new[] { "{\"durationMs\":60}", "{\"pitch\":12,\"tone\":1,\"intensity\":1,\"pan\":1}", "{\"pitch\":-12,\"tone\":0,\"intensity\":0,\"pan\":-1}", "{\"durationMs\":4000,\"intensity\":1}" })
                {
                    float[] x = G76Render(k.Code, pj, 3);
                    double peak = 0; bool nan = false;
                    foreach (float f in x) { if (float.IsNaN(f) || float.IsInfinity(f)) nan = true; else peak = Math.Max(peak, Math.Abs(f)); }
                    if (nan || peak > G76PeakLimit || x.Length == 0) { extremeOk = false; why = k.Code + " " + pj + " peak=" + peak + " nan=" + nan; }
                }
            Check("G76-1 uç ayarlarda (60 ms, ±12 yarım ton, ton/şiddet/pan uçları) tepe ≤ −1 dBFS ve NaN yok", extremeOk, why);
            Check("G76-1 durationMs verilince uzunluk ona uyar (whoosh 1234 ms → 59232 çerçeve)", G76Render("whoosh", "{\"durationMs\":1234}", 1).Length / 2 == 1234 * 48);
            Console.WriteLine("BİLGİ  WAV'lar: " + dir);
        }

        // 2) Belirlenimlilik ------------------------------------------------------------------

        private static void G76_Determinism()
        {
            bool same = true, diff = true; string why = null;
            foreach (SfxKind k in SfxLibrary.Kinds)
            {
                byte[] a = G76Bytes(G76Render(k.Code, "{\"pitch\":2,\"tone\":0.3}", 11));
                byte[] b = G76Bytes(G76Render(k.Code, "{\"pitch\":2,\"tone\":0.3}", 11));
                byte[] c = G76Bytes(G76Render(k.Code, "{\"pitch\":2,\"tone\":0.3}", 12));
                if (!a.SequenceEqual(b)) { same = false; why = k.Code + " aynı tohum farklı"; }
                if (a.SequenceEqual(c)) { diff = false; why = k.Code + " farklı tohum aynı"; }
            }
            Check("G76-2 aynı tür + ayar + tohum iki kez = bayt bayt aynı (8 tür)", same, why);
            Check("G76-2 farklı tohum = farklı ses (8 tür)", diff, why);
            Check("G76-2 önbellek adı: aynı girdi aynı ad, farklı tohum/ayar farklı ad",
                SfxLibrary.CacheKey("whoosh", null, 1) == SfxLibrary.CacheKey("whoosh", new Dictionary<string, double> { { "tone", 0.5 } }, 1)
                && SfxLibrary.CacheKey("whoosh", null, 1) != SfxLibrary.CacheKey("whoosh", null, 2)
                && SfxLibrary.CacheKey("whoosh", null, 1) != SfxLibrary.CacheKey("whoosh", new Dictionary<string, double> { { "tone", 0.6 } }, 1));
        }

        // 3) Türün imzası ----------------------------------------------------------------------

        private static void G76_Signatures()
        {
            // whoosh: spektral merkez artar, ses soldan sağa geçer
            float[] w = SfxLibrary.Render("whoosh", null, 5);
            int n = w.Length / 2;
            double c1 = G76Centroid(w, (long)(n * 0.15) - 2048, 4096), c2 = G76Centroid(w, (long)(n * 0.5) - 2048, 4096), c3 = G76Centroid(w, (long)(n * 0.85) - 2048, 4096);
            Check("G76-3 whoosh: spektral merkez zamanla artıyor (%15: " + (int)c1 + " Hz < %50: " + (int)c2 + " Hz < %85: " + (int)c3 + " Hz)", c1 < c2 && c2 < c3);
            double lFirst = G76Rms(w, 0, 300, 0), rFirst = G76Rms(w, 0, 300, 1), lLast = G76Rms(w, 600, 900, 0), rLast = G76Rms(w, 600, 900, 1);
            Check("G76-3 whoosh: L/R dengesi soldan sağa geçiyor (ilk üçte L " + lFirst.ToString("0.000") + " > R " + rFirst.ToString("0.000") + "; son üçte R " + rLast.ToString("0.000") + " > L " + lLast.ToString("0.000") + ")",
                lFirst > rFirst * 1.5 && rLast > lLast * 1.5);

            // impact: en yüksek enerji ilk 30 ms, 200 Hz altı
            float[] im = SfxLibrary.Render("impact", null, 5);
            double first = G76Energy(im, 0, 1440), maxLater = 0;
            for (long s = 1440; s + 1440 <= im.Length / 2; s += 1440) maxLater = Math.Max(maxLater, G76Energy(im, s, s + 1440));
            Check("G76-3 impact: en yüksek enerji ilk 30 ms'de (ilk pencere " + first.ToString("0.0") + " ≥ sonrakilerin en büyüğü " + maxLater.ToString("0.0") + ")", first >= maxLater);
            double[] sp = G76Spectrum(im, 0, 16384);
            double low = 0, total = 0;
            for (int i = 1; i < sp.Length; i++) { total += sp[i]; if (i * 48000.0 / 16384 < 200) low += sp[i]; }
            Check("G76-3 impact: enerjinin " + (100 * low / total).ToString("0") + "%'i 200 Hz altında (≥ 60%)", low / total >= 0.6);

            // riser / downlifter: RMS son çeyrek ≥ 4× ilk çeyrek ve tersi
            float[] ri = SfxLibrary.Render("riser", null, 5);
            long rm = ri.Length / 2 / 48;
            double r1 = G76Rms(ri, 0, rm / 4), r4 = G76Rms(ri, rm * 3 / 4, rm);
            Check("G76-3 riser: RMS son çeyrek " + r4.ToString("0.000") + " ≥ 4 × ilk çeyrek " + r1.ToString("0.000"), r4 >= 4 * r1);
            float[] dl = SfxLibrary.Render("downlifter", null, 5);
            long dm = dl.Length / 2 / 48;
            double d1 = G76Rms(dl, 0, dm / 4), d4 = G76Rms(dl, dm * 3 / 4, dm);
            Check("G76-3 downlifter: RMS ilk çeyrek " + d1.ToString("0.000") + " ≥ 4 × son çeyrek " + d4.ToString("0.000"), d1 >= 4 * d4);

            // bassdrop: baskın frekans düşüyor
            float[] bd = SfxLibrary.Render("bassdrop", null, 5);
            int bn = bd.Length / 2;
            double f1 = G76DominantHz(bd, (long)(bn * 0.1) - 4096, 8192), f2 = G76DominantHz(bd, (long)(bn * 0.5) - 4096, 8192), f3 = G76DominantHz(bd, (long)(bn * 0.9) - 4096, 8192);
            Check("G76-3 bassdrop: baskın frekans düşüyor (%10: " + f1.ToString("0") + " Hz > %50: " + f2.ToString("0") + " Hz > %90: " + f3.ToString("0") + " Hz)", f1 > f2 && f2 > f3);

            // shutter: iki tık (6 ms ve 101 ms), arası sessiz
            float[] sh = SfxLibrary.Render("shutter", null, 5);
            double click1 = G76Rms(sh, 6, 20), gap = G76Rms(sh, 60, 95), click2 = G76Rms(sh, 101, 115);
            Check("G76-3 shutter: iki tık (" + click1.ToString("0.000") + ", " + click2.ToString("0.000") + ") arası sessiz (" + gap.ToString("0.0000") + ")", click1 > 5 * gap && click2 > 5 * gap);

            // swoosh_rev: sessizden yükselip ani kesilir
            float[] sr = SfxLibrary.Render("swoosh_rev", null, 5);
            long sm = sr.Length / 2 / 48;
            double s1 = G76Rms(sr, 0, sm / 4), sEnd = G76Rms(sr, sm * 9 / 10, sm - 10);
            Check("G76-3 swoosh_rev: sonu (" + sEnd.ToString("0.000") + ") ilk çeyreğin (" + s1.ToString("0.0000") + ") ≥ 20 katı; son 5 ms'de kesilir", sEnd >= 20 * s1 && Math.Abs(sr[sr.Length - 1]) < 1e-3);

            // glitch: kısa dilimlerin tekrarı → özilinti (aynı dilim art arda): tohumlar arası farklı ama her biri bit azaltılmış (değerler az sayıda seviye)
            float[] gl = G76Render("glitch", "{\"intensity\":1}", 5);
            var levels = new HashSet<float>();
            for (int i = 2000; i < 30000 && i < gl.Length; i += 2) levels.Add(Math.Abs(gl[i]));
            Check("G76-3 glitch: bit azaltma var (az sayıda farklı genlik: " + levels.Count + " seviye ≤ 80)", levels.Count <= 80 && levels.Count >= 2);
        }

        // 4) addSfx ----------------------------------------------------------------------------

        private static void G76_AddSfx(string dir)
        {
            EditorSession s = NewSession();
            string empty = s.Document.ToJson();
            Check("G76-4 sfx'siz belgede 'synth' alanı yok (eski projeler bayt bayt aynı)", !empty.Contains("synth"));
            int stepsBefore = s.History.Count;
            CommandResult r = Run(s, "addSfx", "{\"kind\":\"whoosh\",\"atMs\":1000,\"seed\":5,\"params\":{\"pitch\":-2},\"volume\":0.8}");
            Check("G76-4 addSfx Ok, createdIds [medya, klip]", r.Ok && r.CreatedIds.Count == 2 && r.CreatedIds[0].StartsWith("md_") && r.CreatedIds[1].StartsWith("cl_"), G76Err(r));
            ProjectDocument d = s.Document;
            MediaRef m = d.MediaPool.FirstOrDefault();
            ClipItem clip = d.Tracks.SelectMany(t => t.Clips).FirstOrDefault();
            Track tr = d.Tracks.FirstOrDefault(t => t.Clips.Count > 0);
            Check("G76-4 medya: audio türü, süre 900 ms, synth {whoosh, tohum 5, pitch -2}, dosya var",
                m != null && m.Kind == MediaRef.AudioKind && m.DurationMs == 900 && m.Synth != null && m.Synth.Kind == "whoosh" && m.Synth.Seed == 5 && m.Synth.Params["pitch"] == -2 && File.Exists(m.Path), m == null ? "medya yok" : m.Path);
            Check("G76-4 klip: ses izinde, 1000 ms'de başlar, ses düzeyi 0,8", clip != null && tr != null && tr.Kind == ProjectDocument.AudioKind && clip.StartMs == 1000 && Math.Abs(clip.Volume - 0.8) < 1e-9);
            Check("G76-4 tek geri al adımı (+1)", s.History.Count == stepsBefore + 1);
            Check("G76-4 geri al → belge eskisiyle bayt bayt aynı; yinele → geri gelir",
                s.Undo() && s.Document.ToJson() == empty && s.Redo() && s.Document.MediaPool.Count == 1 && s.Document.Tracks.Any(t => t.Clips.Count == 1));

            // kayıt + yeniden yükleme
            string json = s.Document.ToJson();
            ProjectLoadResult lr = ProjectDocument.Parse(json);
            Check("G76-4 proje kaydı + yeniden yükleme: synth korunur, JSON bayt bayt aynı", lr.Success && lr.Document.MediaPool[0].Synth != null && lr.Document.MediaPool[0].Synth.SameAs(m.Synth) && lr.Document.ToJson() == json,
                lr.Errors.Count > 0 ? lr.Errors[0].ToString() : null);

            // WAV silinince: yeniden üretilir, karışım aynı
            var src = new G76Source();
            float[] before = G42Render(s.Document, src, 0, 48000 * 3);
            File.Delete(m.Path);
            float[] after = G42Render(lr.Document, src, 0, 48000 * 3);
            Check("G76-4 WAV silindi → karıştırma dosyayı synth tarifinden yeniden üretti", File.Exists(m.Path));
            Check("G76-4 yeniden üretilen sesle karışım bayt bayt aynı (karışım karmaşası yok)", G76Bytes(before).SequenceEqual(G76Bytes(after)) && G42Peak(after) > 0.05);

            // aynı tarifli ikinci ses: medya havuzu çoğalmaz
            CommandResult r2 = Run(s, "addSfx", "{\"kind\":\"whoosh\",\"atMs\":5000,\"seed\":5,\"params\":{\"pitch\":-2}}");
            Check("G76-4 aynı tür+ayar+tohum ikinci kez: aynı medya kullanılır (havuz 1), yeni klip", r2.Ok && s.Document.MediaPool.Count == 1 && s.Document.Tracks.SelectMany(t => t.Clips).Count() == 2, G76Err(r2));
            CommandResult r3 = Run(s, "addSfx", "{\"kind\":\"impact\",\"atMs\":1200}");
            Check("G76-4 tohum verilmeyince rastgele seçilir ve belgede saklanır; üst üste binen ses yeni iz alır", r3.Ok && s.Document.MediaPool.Last().Synth.Seed >= 1 && s.Document.Tracks.Count(t => t.Kind == ProjectDocument.AudioKind) == 2, G76Err(r3));

            // sorgu
            JObject cat = CommandRegistry.ListSfx();
            Check("G76-4 listSfx: 8 tür, her birinin açıklaması + 5 ayarı", ((JArray)cat["kinds"]).Count == 8 && ((JArray)cat["kinds"]).All(k => ((JArray)k["params"]).Count == 5 && ((string)k["description"]).Length > 40));
            Check("G76-4 addSfx ve placeSfxOnCuts komut listesinde", CommandRegistry.All.Any(c => c.Name == "addSfx") && CommandRegistry.All.Any(c => c.Name == "placeSfxOnCuts"));
        }

        // 5) placeSfxOnCuts --------------------------------------------------------------------

        private static EditorSession G76CutProject()
        {
            EditorSession s = NewSession();
            string md = G76Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\kesik.mp4\",\"durationMs\":8000,\"width\":640,\"height\":360,\"hasAudio\":false}").CreatedIds[0];
            string cl = G76Run(s, "addClip", "{\"media\":\"" + md + "\",\"startMs\":0}").CreatedIds[0];
            string right = cl;
            foreach (int at in new[] { 2000, 4000, 6000 })
                right = G76Run(s, "splitAt", "{\"id\":\"" + right + "\",\"atMs\":" + at + "}").CreatedIds[0];   // sağ parça yeni kimlik alır
            return s;
        }

        private static CommandResult G76Run(EditorSession s, string command, string argsJson)
        {
            CommandResult r = s.Execute(command, JObject.Parse(argsJson));
            if (!r.Ok) Check("kurulum komutu " + command, false, G76Err(r));
            return r;
        }

        private static void G76_PlaceOnCuts()
        {
            EditorSession s = G76CutProject();
            int steps = s.History.Count;
            string before = s.Document.ToJson();
            long[] cuts = { 2000, 4000, 6000 };
            Check("G76-5 kurulum: 4 klip, 3 kesme (2000, 4000, 6000)", s.Document.Tracks.SelectMany(t => t.Clips).Count() == 4);

            CommandResult rw = Run(s, "placeSfxOnCuts", "{\"kind\":\"whoosh\",\"on\":\"cuts\",\"seed\":10}");
            var whooshClips = s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("G76-5 whoosh: 3 ses, kesmenin ORTASINA ortalı (başlangıç + süre/2 = kesme ± 1)", rw.Ok && whooshClips.Count == 3 && Enumerable.Range(0, 3).All(i => Math.Abs(whooshClips[i].StartMs + 450 - cuts[i]) <= 1), G76Err(rw) + " " + string.Join(",", whooshClips.Select(c => c.StartMs)));
            Check("G76-5 tek geri al adımı", s.History.Count == steps + 1 && s.Undo() && s.Document.ToJson() == before);

            Run(s, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"cuts\",\"seed\":20}");
            var impacts = s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("G76-5 impact: 3 ses, kesme anının TAM kendisinde başlar", impacts.Count == 3 && Enumerable.Range(0, 3).All(i => impacts[i].StartMs == cuts[i]));
            Check("G76-5 tohumlar farklı (seed + i): 3 ayrı medya, tohumlar 20, 21, 22",
                s.Document.MediaPool.Where(m => m.Synth != null).Select(m => m.Synth.Seed).OrderBy(x => x).SequenceEqual(new[] { 20, 21, 22 }));
            Check("G76-5 üç ayrı WAV dosyası, içerikleri birbirinden farklı",
                s.Document.MediaPool.Where(m => m.Synth != null).Select(m => Convert.ToBase64String(System.Security.Cryptography.MD5.Create().ComputeHash(File.ReadAllBytes(m.Path)))).Distinct().Count() == 3);
            s.Undo();

            // riser: kesmeden ÖNCE biter (kare = 33 ms; ±1 kare)
            CommandResult rr = Run(s, "placeSfxOnCuts", "{\"kind\":\"riser\",\"on\":\"cuts\",\"params\":{\"durationMs\":1500},\"seed\":30}");
            var risers = s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("G76-5 riser: 3 ses, her biri kesmede BİTER (±1 kare = 34 ms)", rr.Ok && risers.Count == 3 && Enumerable.Range(0, 3).All(i => Math.Abs(Timeline.ClipEndMs(risers[i]) - cuts[i]) <= 34), G76Err(rr) + " " + string.Join(",", risers.Select(c => c.StartMs + "→" + Timeline.ClipEndMs(c))));
            s.Undo();

            // sığmayan: riser 3000 ms ilk kesmede (2000) başlangıcı < 0 → atlanır + uyarı, diğer ikisi konur
            CommandResult rs = Run(s, "placeSfxOnCuts", "{\"kind\":\"riser\",\"on\":\"cuts\",\"params\":{\"durationMs\":3000}}");
            Check("G76-5 başa sığmayan ses atlanır (uyarı), diğerleri konur", rs.Ok && s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).Count() == 2 && rs.Warnings.Any(w => w.Contains("atlandı")), G76Err(rs));
            s.Undo();

            // every / offsetMs / markers
            Run(s, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"cuts\",\"every\":2,\"offsetMs\":-40}");
            var ev = s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).OrderBy(c => c.StartMs).Select(c => c.StartMs).ToList();
            Check("G76-5 every:2 + offsetMs −40: kesme 1 ve 3'e, 40 ms önce", ev.SequenceEqual(new long[] { 1960, 5960 }), string.Join(",", ev));
            s.Undo();
            Run(s, "addMarker", "{\"atMs\":1500}");
            Run(s, "addMarker", "{\"atMs\":7000}");
            Run(s, "placeSfxOnCuts", "{\"kind\":\"shutter\",\"on\":\"markers\"}");
            var mk = s.Document.Tracks.Where(t => t.Kind == ProjectDocument.AudioKind).SelectMany(t => t.Clips).OrderBy(c => c.StartMs).Select(c => c.StartMs).ToList();
            Check("G76-5 markers: her işarete bir ses", mk.SequenceEqual(new long[] { 1500, 7000 }), string.Join(",", mk));

            // hatalar / boş sonuç
            ExpectError(G76CutProject(), "G76-5 beats: ses/analiz yoksa anlaşılır hata (önce analiz ipucu)", "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"beats\"}", ErrorCodes.NoMedia, "analyze");
            EditorSession e2 = NewSession();
            CommandResult re = Run(e2, "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"cuts\"}");
            Check("G76-5 kesme yoksa: Ok, uyarı, belge değişmez, geri al adımı yok", re.Ok && re.Warnings.Count > 0 && e2.History.Count == 0, G76Err(re));
        }

        // 6) Mixdown ---------------------------------------------------------------------------

        private static void G76_Mixdown(string dir)
        {
            EditorSession s = NewSession();
            string md = G76Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\ses.mp4\",\"durationMs\":4000,\"width\":640,\"height\":360,\"hasAudio\":true}").CreatedIds[0];
            G76Run(s, "addClip", "{\"media\":\"" + md + "\",\"startMs\":0}");
            G76Run(s, "addSfx", "{\"kind\":\"impact\",\"atMs\":2000,\"seed\":3}");
            string wav = Path.Combine(dir, "mixdown.wav");
            AudioMixdownResult r = AudioMixdown.WriteWav(s.Document, new G76Source(), wav, 4 * 48000, CancellationToken.None, null);
            float[] mix = r.Error == null ? G76ReadWav(wav) : new float[0];
            double quiet = G76Rms(mix, 1800, 1900), loud = G76Rms(mix, 2000, 2100);
            Check("G76-6 mixdown: SFX anında enerji artışı (RMS " + quiet.ToString("0.0000") + " → " + loud.ToString("0.0000") + ", ≥ 5 kat)", r.Error == null && mix.Length >= 4 * 48000 * 2 && loud >= 5 * quiet, r.Error);
        }

        // C-1 / C-2 ----------------------------------------------------------------------------

        private static void G76_Fixes()
        {
            // C-1: efekt sınırı = zaman çizgisi (3 sn video + sonrasında 5 sn üretici → 6000 ms'ye efekt konabilir)
            EditorSession s = NewSession();
            string md = G76Run(s, "addMedia", "{\"path\":\"C:\\\\v\\\\a.mp4\",\"durationMs\":3000,\"width\":640,\"height\":360,\"hasAudio\":false}").CreatedIds[0];
            G76Run(s, "addClip", "{\"media\":\"" + md + "\",\"startMs\":0}");
            G76Run(s, "addGenerator", "{\"generator\":\"solid\",\"startMs\":3000,\"durationMs\":5000}");
            CommandResult e1 = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":6000}");
            Check("G76-C1 3 sn video + sonrasında 5 sn üretici: 6000 ms'ye efekt konabiliyor", e1.Ok, G76Err(e1));
            CommandResult e2 = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":7999}");
            Check("G76-C1 son ms'ye (7999) de konabiliyor", e2.Ok, G76Err(e2));
            CommandResult e3 = Run(s, "addEffect", "{\"effect\":\"shake\",\"startMs\":8000}");
            EngineError ee = e3.Errors.FirstOrDefault();
            Check("G76-C1 zaman çizgisi dışına (8000 ≥ son) hâlâ hata; metin yeni sınırı söyler (8000 ms, 0..7999)",
                !e3.Ok && ee != null && ee.Code == ErrorCodes.OutOfRange && ee.Message.Contains("zaman çizgisi") && ee.Message.Contains("8000") && ee.Hint.Contains("7999"), G76Err(e3));

            EditorSession blank = NewSession();
            CommandResult e4 = Run(blank, "addEffect", "{\"effect\":\"shake\",\"startMs\":50000}");
            Check("G76-C1 boş projede eski davranış (sınır yok)", e4.Ok, G76Err(e4));

            // C-2: geçiş / üretici dosyası check-effect: yığın izi yok, anlaşılır not
            EffectDescriptor td = TransitionLibrary.Resolve("push");
            EffectTrialResult tr = EffectTrial.Check(td.Sksl);
            Check("G76-C2 geçiş dosyası: istisna yok, ayrıştırma+derleme geçti, tür 'transition' ve açıklayıcı not", tr.Ok && tr.Kind == "transition" && tr.Note != null && tr.Note.Contains("GEÇİŞ"), string.Join("; ", tr.Problems.Select(p => p.ToString())));
            EffectDescriptor gd = GeneratorLibrary.Resolve(new BuiltInEffectSource(), "plasma");
            EffectTrialResult gr = EffectTrial.Check(gd.Sksl);
            Check("G76-C2 üretici dosyası: istisna yok, tür 'generator' ve not", gr.Ok && gr.Kind == "generator" && gr.Note != null && gr.Note.Contains("ÜRETİCİ"), string.Join("; ", gr.Problems.Select(p => p.ToString())));
            var ef = new BuiltInEffectSource();
            EffectDescriptor fd = ef.Resolve(ef.Codes.First());
            EffectTrialResult fr = EffectTrial.Check(fd.Sksl);
            Check("G76-C2 sıradan efekt davranışı değişmedi: tür 'effect', not yok, ağırlık ölçülüyor", fr.Ok && fr.Kind == "effect" && fr.Note == null && fr.Weight.Length > 0);
        }

        // 7) Bilerek boz ------------------------------------------------------------------------

        private static void G76_BreakOnPurpose()
        {
            EditorSession s = NewSession();
            ExpectError(s, "G76-7 bilinmeyen tür 'whosh' → 'bunu mu demek istediniz: whoosh'", "addSfx", "{\"kind\":\"whosh\",\"atMs\":0}", ErrorCodes.InvalidValue, "whoosh", "kind");
            ExpectError(s, "G76-7 aralık dışı pitch 20 → aralığı söyler (-12..12)", "addSfx", "{\"kind\":\"whoosh\",\"atMs\":0,\"params\":{\"pitch\":20}}", ErrorCodes.OutOfRange, "-12..12", "params.pitch");
            ExpectError(s, "G76-7 bilinmeyen ayar 'tonee' → 'bunu mu demek istediniz: tone'", "addSfx", "{\"kind\":\"whoosh\",\"atMs\":0,\"params\":{\"tonee\":0.5}}", ErrorCodes.UnknownParam, "tone", "params.tonee");
            ExpectError(s, "G76-7 süre çok kısa (10 ms) → geçerli aralık", "addSfx", "{\"kind\":\"impact\",\"atMs\":0,\"params\":{\"durationMs\":10}}", ErrorCodes.OutOfRange, "60..10000", "durationMs");
            ExpectError(s, "G76-7 ayar sayı değil → BAD_TYPE", "addSfx", "{\"kind\":\"impact\",\"atMs\":0,\"params\":{\"pan\":\"sol\"}}", ErrorCodes.BadType, "pan", "params.pan");
            ExpectError(s, "G76-7 atMs eksik → MISSING_ARG", "addSfx", "{\"kind\":\"impact\"}", ErrorCodes.MissingArg, null);
            ExpectError(s, "G76-7 placeSfxOnCuts bilinmeyen 'on'", "placeSfxOnCuts", "{\"kind\":\"impact\",\"on\":\"cut\"}", ErrorCodes.InvalidValue, "cuts");
            ExpectError(s, "G76-7 bilinmeyen iz kimliği", "addSfx", "{\"kind\":\"impact\",\"atMs\":0,\"track\":\"yok_iz\"}", ErrorCodes.NotFound, null);
            // bozuk synth alanı yüklemede anlaşılır hata
            EditorSession ok = NewSession();
            G76Run(ok, "addSfx", "{\"kind\":\"impact\",\"atMs\":0,\"seed\":2}");
            string good = ok.Document.ToJson();
            ProjectLoadResult bad = ProjectDocument.Parse(good.Replace("\"kind\": \"impact\"", "\"kind\": \"impakt\"").Replace("\"kind\":\"impact\"", "\"kind\":\"impakt\""));
            Check("G76-7 bozuk synth.kind ile yükleme: anlaşılır hata (bunu mu demek istediniz)", !bad.Success && bad.Errors.Any(e => e.Hint != null && e.Hint.Contains("impact")), bad.Errors.Count > 0 ? bad.Errors[0].ToString() : "hata yok");
        }
    }
}
