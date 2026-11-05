using System;
using System.Collections.Generic;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Audio;
using MyProject.Video;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G42: ses karıştırıcı çekirdeği (ffmpeg'siz, sentetik IAudioSource) + iz alanları + setTrack komutu.
    internal static partial class Program
    {
        // ---------------------------------------------------------------- Sentetik kaynak

        private sealed class Voice
        {
            public double Freq = 440;
            public double Amp = 0.4;
            public bool Dc;                 // true: sabit değer (kazanç/sönme ölçümü kolay)
            public long CutAtSourceMs = -1; // >= 0: kaynak bu ms'de erken biter ve Problem döner (kesik dosya)
            public string Problem;
        }

        private sealed class OpenRecord { public string Media; public double SourceMs; public double Tempo; }

        private sealed class SynthSource : IAudioSource
        {
            public readonly Dictionary<string, Voice> Voices = new Dictionary<string, Voice>();
            public readonly List<OpenRecord> Opens = new List<OpenRecord>();
            public int HasAudioCalls;
            private readonly object _gate = new object();

            public bool HasAudio(MediaRef media) { HasAudioCalls++; return media.Kind == MediaRef.AudioKind || media.Kind == MediaRef.VideoKind; }

            public IAudioStream Open(MediaRef media, double sourceStartMs, double tempo, out string error)
            {
                error = null;
                lock (_gate) Opens.Add(new OpenRecord { Media = media.Id, SourceMs = sourceStartMs, Tempo = tempo });
                Voice v;
                if (!Voices.TryGetValue(media.Id, out v)) v = new Voice();
                return new SynthStream(v, media.DurationMs, sourceStartMs, tempo);
            }
        }

        private sealed class SynthStream : IAudioStream
        {
            private readonly Voice _v;
            private readonly long _total;     // akışın verebileceği çerçeve sayısı
            private readonly double _startSec;
            private long _pos;
            private bool _atEnd;

            public SynthStream(Voice v, long mediaDurationMs, double sourceStartMs, double tempo)
            {
                _v = v;
                _startSec = sourceStartMs / 1000.0;
                double endMs = v.CutAtSourceMs >= 0 ? v.CutAtSourceMs : mediaDurationMs;
                _total = (long)Math.Max(0, (endMs - sourceStartMs) / tempo * 48);
            }

            public int Read(float[] dst, int frameOffset, int frames)
            {
                int n = (int)Math.Min(frames, _total - _pos);
                for (int i = 0; i < n; i++)
                {
                    float x = _v.Dc ? (float)_v.Amp : (float)(_v.Amp * Math.Sin(2 * Math.PI * _v.Freq * (_startSec + (_pos + i) / 48000.0)));
                    dst[(frameOffset + i) * 2] = x;
                    dst[(frameOffset + i) * 2 + 1] = x;
                }
                _pos += n;
                if (n < frames) _atEnd = true;
                return n;
            }

            public string Problem() { return _atEnd ? _v.Problem : null; }
            public void Cancel() { }
            public void Dispose() { }
        }

        // ---------------------------------------------------------------- Yardımcılar

        private static string G42Media(EditorSession s, SynthSource src, string file, long durMs, Voice v, bool video = false, bool? hasAudio = true)
        {
            string args = video
                ? "{\"path\":\"C:\\\\v\\\\" + file + "\",\"durationMs\":" + durMs + ",\"width\":640,\"height\":360" + (hasAudio.HasValue ? ",\"hasAudio\":" + (hasAudio.Value ? "true" : "false") : "") + "}"
                : "{\"path\":\"C:\\\\v\\\\" + file + "\",\"durationMs\":" + durMs + "}";
            CommandResult r = Run(s, "addMedia", args);
            string id = r.CreatedIds[0];
            src.Voices[id] = v;
            return id;
        }

        private static string G42Track(EditorSession s, string kind) { return Run(s, "addTrack", "{\"kind\":\"" + kind + "\"}").CreatedIds[0]; }

        private static string G42Clip(EditorSession s, string media, string track, long start, long inMs, long outMs)
        {
            CommandResult r = Run(s, "addClip", "{\"media\":\"" + media + "\",\"track\":\"" + track + "\",\"startMs\":" + start + ",\"inMs\":" + inMs + ",\"outMs\":" + outMs + "}");
            if (!r.Ok) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Message)));
            return r.CreatedIds[0];
        }

        private static float[] G42Render(ProjectDocument doc, IAudioSource src, long startMs, int frames, int block = 4800, AudioMixer reuse = null)
        {
            var all = new float[frames * 2];
            var buf = new float[block * 2];
            AudioMixer m = reuse ?? new AudioMixer(src);
            try
            {
                long s0 = startMs * 48;
                int done = 0;
                while (done < frames)
                {
                    int n = Math.Min(block, frames - done);
                    m.RenderSamples(doc, s0 + done, n, buf);
                    Array.Copy(buf, 0, all, done * 2, n * 2);
                    done += n;
                }
            }
            finally { if (reuse == null) m.Dispose(); }
            return all;
        }

        private static double G42Rms(float[] stereo, int fromFrame, int frames)
        {
            double sum = 0;
            for (int i = fromFrame; i < fromFrame + frames; i++) sum += (double)stereo[i * 2] * stereo[i * 2];
            return Math.Sqrt(sum / frames);
        }

        private static double G42Db(double ratio) { return 20 * Math.Log10(ratio); }

        private static double G42Peak(float[] stereo) { double p = 0; foreach (float x in stereo) p = Math.Max(p, Math.Abs(x)); return p; }

        /// <summary>Hann pencereli tek frekans genliği (Goertzel/DFT): kaba harmonik ölçümü için yeter.</summary>
        private static double G42Tone(float[] stereo, int fromFrame, int frames, double hz)
        {
            double re = 0, im = 0;
            for (int i = 0; i < frames; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (frames - 1));
                double ph = 2 * Math.PI * hz * (fromFrame + i) / 48000.0;
                double x = stereo[(fromFrame + i) * 2] * w;
                re += x * Math.Cos(ph);
                im += x * Math.Sin(ph);
            }
            return Math.Sqrt(re * re + im * im);
        }

        /// <summary>3. harmonik (3×440) temel tona göre −20 dB'den küçük mü? (kare dalgada ≈ −9,5 dB.)</summary>
        private static bool G42ThirdHarmonicLow(float[] y, out double db)
        {
            double f1 = G42Tone(y, 9600, 19200, 440), f3 = G42Tone(y, 9600, 19200, 1320);
            db = G42Db(Math.Max(f3, 1e-12) / Math.Max(f1, 1e-12));
            return db < -20.0;
        }

        // ---------------------------------------------------------------- Testler

        private static void T_G42_Mixer()
        {
            Section("G42-1) Kazanç: klip volume, sönme, iz volume / sessiz / solo");

            var src = new SynthSource();
            EditorSession s = NewSession();
            string md = G42Media(s, src, "ton.m4a", 4000, new Voice { Amp = 0.25 });
            string ta = G42Track(s, "audio");
            string cl = G42Clip(s, md, ta, 0, 0, 4000);

            float[] base1 = G42Render(s.Document, src, 500, 24000);
            double rms1 = G42Rms(base1, 0, 24000);
            Check("volume 1: sinüs RMS = genlik/√2 (0,177)", Math.Abs(rms1 - 0.25 / Math.Sqrt(2)) < 0.002, rms1.ToString("0.0000"));

            Run(s, "setClip", "{\"id\":\"" + cl + "\",\"volume\":0.5}");
            float[] half = G42Render(s.Document, src, 500, 24000);
            double dbHalf = G42Db(G42Rms(half, 0, 24000) / rms1);
            Check("volume 0,5 → RMS −6,02 dB (±0,1): " + dbHalf.ToString("0.00"), Math.Abs(dbHalf + 6.02) < 0.1);

            Run(s, "setClip", "{\"id\":\"" + cl + "\",\"volume\":2}");
            float[] dbl = G42Render(s.Document, src, 500, 24000);
            double dbDbl = G42Db(G42Rms(dbl, 0, 24000) / rms1);
            Check("volume 2 → RMS +6,02 dB (±0,1), sınırlayıcı devrede değil: " + dbDbl.ToString("0.00"), Math.Abs(dbDbl - 6.02) < 0.1);
            Run(s, "setClip", "{\"id\":\"" + cl + "\",\"volume\":1}");

            // iz volume
            Run(s, "setTrack", "{\"id\":\"" + ta + "\",\"volume\":0.5}");
            double dbTrack = G42Db(G42Rms(G42Render(s.Document, src, 500, 24000), 0, 24000) / rms1);
            Check("iz volume 0,5 → −6,02 dB (klip × iz çarpımı): " + dbTrack.ToString("0.00"), Math.Abs(dbTrack + 6.02) < 0.1);
            Run(s, "setClip", "{\"id\":\"" + cl + "\",\"volume\":0.5}");
            double dbBoth = G42Db(G42Rms(G42Render(s.Document, src, 500, 24000), 0, 24000) / rms1);
            Check("klip 0,5 × iz 0,5 → −12,04 dB: " + dbBoth.ToString("0.00"), Math.Abs(dbBoth + 12.04) < 0.15);
            Run(s, "setClip", "{\"id\":\"" + cl + "\",\"volume\":1}");
            Run(s, "setTrack", "{\"id\":\"" + ta + "\",\"volume\":1,\"muted\":true}");
            Check("iz sessiz → çıkış tamamen 0", G42Peak(G42Render(s.Document, src, 500, 4800)) == 0.0);
            Run(s, "setTrack", "{\"id\":\"" + ta + "\",\"muted\":false}");

            // solo: iki iz
            string md2 = G42Media(s, src, "ton2.m4a", 4000, new Voice { Freq = 1000, Amp = 0.25 });
            string tb = G42Track(s, "audio");
            G42Clip(s, md2, tb, 0, 0, 4000);
            float[] both = G42Render(s.Document, src, 500, 24000);
            Check("iki iz birlikte: 440 Hz da 1000 Hz de var", G42Tone(both, 0, 24000, 440) > 100 && G42Tone(both, 0, 24000, 1000) > 100);
            Run(s, "setTrack", "{\"id\":\"" + tb + "\",\"solo\":true}");
            float[] solo = G42Render(s.Document, src, 500, 24000);
            Check("B izi solo → yalnız 1000 Hz duyulur (440 Hz yok)", G42Tone(solo, 0, 24000, 1000) > 100 && G42Tone(solo, 0, 24000, 440) < 1.0);
            Run(s, "setTrack", "{\"id\":\"" + ta + "\",\"solo\":true}");
            float[] solo2 = G42Render(s.Document, src, 500, 24000);
            Check("iki iz solo → ikisi de duyulur", G42Tone(solo2, 0, 24000, 1000) > 100 && G42Tone(solo2, 0, 24000, 440) > 100);
            Run(s, "setTrack", "{\"id\":\"" + tb + "\",\"solo\":true,\"muted\":true}");
            float[] soloMuted = G42Render(s.Document, src, 500, 24000);
            Check("solo + sessiz: sessiz kazanır (B susar, A solo duyulur)", G42Tone(soloMuted, 0, 24000, 1000) < 1.0 && G42Tone(soloMuted, 0, 24000, 440) > 100);

            Section("G42-2) Sönme (fadeIn / fadeOut, eğri smooth)");
            var src2 = new SynthSource();
            EditorSession f = NewSession();
            string md3 = G42Media(f, src2, "dc.m4a", 4000, new Voice { Dc = true, Amp = 0.5 });
            string tf = G42Track(f, "audio");
            string cf = G42Clip(f, md3, tf, 1000, 0, 2000);
            Run(f, "setClip", "{\"id\":\"" + cf + "\",\"fadeInMs\":500,\"fadeOutMs\":400}");
            float[] full = G42Render(f.Document, src2, 0, 4000 * 48, 4800);
            Func<long, double> at = ms => full[ms * 48 * 2];
            Check("fadeIn: klip başında (1000 ms) kazanç 0", Math.Abs(at(1000)) < 1e-6, at(1000).ToString("0.0000"));
            Check("fadeIn 500: 250 ms'de kazanç smooth(0,5)=0,5 → 0,25 (±0,005)", Math.Abs(at(1250) - 0.25) < 0.005, at(1250).ToString("0.0000"));
            Check("fadeIn 500: 500 ms'de tam seviye (0,5)", Math.Abs(at(1500) - 0.5) < 1e-5, at(1500).ToString("0.0000"));
            Check("fadeIn: smooth doğrusal DEĞİL (125 ms'de doğrusal 0,125 olurdu, smooth ≈ 0,0781 → 0,039)", Math.Abs(at(1125) - 0.5 * (0.25 * 0.25 * (3 - 2 * 0.25))) < 0.003, at(1125).ToString("0.0000"));
            Check("fadeOut 400: bitişe 200 ms kala kazanç 0,5 → 0,25", Math.Abs(at(2800) - 0.25) < 0.005, at(2800).ToString("0.0000"));
            Check("klibin dışı sessiz (kayıt öncesi 500 ms, bitiş sonrası 3200 ms)", at(500) == 0 && at(3200) == 0);
            // sönme sırasında örnek-örnek sıçrama yok (1 ms'lik düğümler arası doğrusal geçiş)
            double maxStep = 0;
            for (long i = 1000 * 48; i < 1500 * 48; i++) maxStep = Math.Max(maxStep, Math.Abs(full[i * 2] - full[(i - 1) * 2]));
            Check("fadeIn sırasında ardışık örnekler arası en büyük adım < 0,001 (cızırtı yok): " + maxStep.ToString("0.00000"), maxStep < 0.001);

            Section("G42-3) Keyframe'li volume geçişi (1 ms'lik adımlar, sıçrama yok)");
            var src3 = new SynthSource();
            EditorSession k = NewSession();
            string md4 = G42Media(k, src3, "dc2.m4a", 4000, new Voice { Dc = true, Amp = 0.5 });
            string tk = G42Track(k, "audio");
            string ck = G42Clip(k, md4, tk, 0, 0, 3000);
            Run(k, "setKeyframe", "{\"id\":\"" + ck + "\",\"path\":\"volume\",\"tMs\":0,\"v\":0.2,\"ease\":\"step\"}");   // 0,2'de durur, 1000'de bir anda 1'e atlar
            Run(k, "setKeyframe", "{\"id\":\"" + ck + "\",\"path\":\"volume\",\"tMs\":1000,\"v\":1}");
            Run(k, "setKeyframe", "{\"id\":\"" + ck + "\",\"path\":\"volume\",\"tMs\":2000,\"v\":0.4}");
            float[] kf = G42Render(k.Document, src3, 0, 3000 * 48, 4800);
            double jump = 0; long jumpAt = 0;
            for (int i = 1; i < kf.Length / 2; i++) { double dd = Math.Abs(kf[i * 2] - kf[(i - 1) * 2]); if (dd > jump) { jump = dd; jumpAt = i; } }
            Check("step eğrisinde (0,2→1 anlık atlama) en büyük örnek adımı ≤ 0,5·0,8/48 ≈ 0,0084 (1 ms'lik rampa): " + jump.ToString("0.00000"), jump <= 0.0084 + 1e-4);
            Check("rampa 1000 ms civarında (" + jumpAt / 48 + " ms)", Math.Abs(jumpAt / 48 - 1000) <= 1);
            Check("0 ms: 0,2·0,5 = 0,1; 500 ms: 0,1 (step ilk parçada sabit)", Math.Abs(kf[0] - 0.1f) < 1e-5 && Math.Abs(kf[500 * 48 * 2] - 0.1f) < 1e-5);
            Check("1500 ms: 1→0,4 doğrusal inişin ortası 0,7 → 0,35", Math.Abs(kf[1500 * 48 * 2] - 0.35f) < 1e-4, kf[1500 * 48 * 2].ToString("0.0000"));
            Check("2500 ms: son anahtar 0,4 → 0,2", Math.Abs(kf[2500 * 48 * 2] - 0.2f) < 1e-4, kf[2500 * 48 * 2].ToString("0.0000"));

            Section("G42-4) Yumuşak sınırlayıcı");
            Check("SoftCeiling: 0,5 aynen, 0,89 aynen, −0,7 aynen", AudioMixer.SoftCeiling(0.5f) == 0.5f && AudioMixer.SoftCeiling(0.89f) == 0.89f && AudioMixer.SoftCeiling(-0.7f) == -0.7f);
            float c1 = AudioMixer.SoftCeiling(1.0f), c2 = AudioMixer.SoftCeiling(2.0f), c3 = AudioMixer.SoftCeiling(50f);
            Check("SoftCeiling: sürekli ve artan (0,89 < f(1) < f(2) ≤ f(50) ≤ 0,999), işaret simetrik",
                c1 > 0.89f && c1 < c2 && c2 <= c3 && c3 <= 0.99901f && AudioMixer.SoftCeiling(-2.0f) == -c2, c1 + " " + c2 + " " + c3);

            var src4 = new SynthSource();
            EditorSession l = NewSession();
            string mdA = G42Media(l, src4, "a.m4a", 3000, new Voice { Amp = 1.0 });
            string mdB = G42Media(l, src4, "b.m4a", 3000, new Voice { Amp = 1.0 });
            string tA = G42Track(l, "audio"), tB = G42Track(l, "audio");
            G42Clip(l, mdA, tA, 0, 0, 3000);
            G42Clip(l, mdB, tB, 0, 0, 3000);
            float[] lim = G42Render(l.Document, src4, 0, 3 * 48000, 4800);
            double peakLim = G42Peak(lim);
            double thd;
            bool thdOk = G42ThirdHarmonicLow(lim, out thd);
            Check("iki 0 dBFS sinüs üst üste: çıkış tepesi ≤ 0,999 (" + peakLim.ToString("0.0000") + ")", peakLim <= 0.999 + 1e-6);
            Check("sınırlanmış çıkış kare dalga değil: 3. harmonik " + thd.ToString("0.0") + " dB < −20", thdOk);
            var hard = new float[lim.Length];
            for (int i = 0; i < hard.Length; i += 2)
            {
                double raw = 2.0 * Math.Sin(2 * Math.PI * 440 * (i / 2) / 48000.0);
                hard[i] = hard[i + 1] = (float)Math.Max(-0.999, Math.Min(0.999, raw));
            }
            double thdHard;
            Check("bilerek-boz: sert kırpan sınırlayıcı THD kontrolünden DÜŞER (3. harmonik " + (G42ThirdHarmonicLow(hard, out thdHard) ? "?" : thdHard.ToString("0.0")) + " dB)", !G42ThirdHarmonicLow(hard, out thdHard));
            Check("sınırlayıcı seviyesi bildirir: Levels.Limiting", LimitingReported(l.Document, src4));

            // dizinin altı: bit bit aynen
            var src5 = new SynthSource();
            EditorSession q = NewSession();
            string mdq = G42Media(q, src5, "q.m4a", 1000, new Voice { Amp = 0.8 });
            G42Clip(q, mdq, G42Track(q, "audio"), 0, 0, 1000);
            float[] quiet = G42Render(q.Document, src5, 0, 48000);
            var direct = new float[48000 * 2];
            var vs = new SynthStream(src5.Voices[mdq], 1000, 0, 1);
            vs.Read(direct, 0, 48000);
            bool same = true;
            for (int i = 0; i < direct.Length; i++) if (quiet[i] != direct[i]) { same = false; break; }
            Check("0,89'un altındaki ses sınırlayıcıdan BİT BİT aynen geçer (genlik 0,8)", same);

            Section("G42-5) Belirlenimlilik ve startMs");
            var srcD = new SynthSource();
            EditorSession d = NewSession();
            string mdd = G42Media(d, srcD, "d.m4a", 5000, new Voice { Amp = 0.4 });
            string mdd2 = G42Media(d, srcD, "d2.m4a", 5000, new Voice { Freq = 700, Amp = 0.3 });
            string td1 = G42Track(d, "audio"), td2 = G42Track(d, "audio");
            string cd1 = G42Clip(d, mdd, td1, 0, 0, 4000);
            string cd2 = G42Clip(d, mdd2, td2, 500, 0, 4000);
            Run(d, "setClip", "{\"id\":\"" + cd1 + "\",\"fadeInMs\":300,\"fadeOutMs\":600}");
            ProjectDocument ddoc = d.Snapshot();
            float[] r1 = G42Render(ddoc, srcD, 0, 4500 * 48, 4800);
            float[] r2 = G42Render(ddoc, srcD, 0, 4500 * 48, 4800);
            Check("aynı belge iki kez → bayt bayt aynı PCM", r1.SequenceEqual(r2));
            float[] r3 = G42Render(ddoc, srcD, 0, 4500 * 48, 1234);
            Check("blok boyutundan bağımsız (1234 ↔ 4800 çerçeve) → bayt bayt aynı", r1.SequenceEqual(r3));
            // sınırlayıcı devredeyken de (iki tam genlikli sinüs) aynı: sınırlayıcı durumu bloklar arası sürer
            float[] l1 = G42Render(l.Document, src4, 0, 2 * 48000, 4800), l2 = G42Render(l.Document, src4, 0, 2 * 48000, 1000);
            Check("sınırlayıcı devredeyken de blok boyutundan bağımsız ve belirlenimli", l1.SequenceEqual(l2));

            // startMs'e saygı: 2000 ms'den render = tam render'ın 2000 ms'den sonrası
            Func<ProjectDocument, long, int, float[]> good = (doc, startMs, frames) => G42Render(doc, srcD, startMs, frames, 4800);
            Func<ProjectDocument, long, int, float[]> ignoresStart = (doc, startMs, frames) => G42Render(doc, srcD, 0, frames, 4800);
            Func<Func<ProjectDocument, long, int, float[]>, bool> startHonored = render =>
            {
                float[] part = render(ddoc, 2000, 48000);
                for (int i = 0; i < part.Length; i++) if (Math.Abs(part[i] - r1[2000 * 48 * 2 + i]) > 1e-6f) return false;
                return true;
            };
            Check("startMs=2000'den render, tam render'ın aynı kesitiyle aynı", startHonored(good));
            Check("bilerek-boz: startMs'i yok sayan karıştırıcı bu kontrolden DÜŞER", !startHonored(ignoresStart));

            Section("G42-6) Hız (atempo), kaynak zamanı, atlama, kaynak akışı yeniden kullanımı");
            var srcH = new SynthSource();
            EditorSession h = NewSession();
            string mdh = G42Media(h, srcH, "h.m4a", 20000, new Voice { Amp = 0.3 });
            string th = G42Track(h, "audio");
            string ch = G42Clip(h, mdh, th, 1000, 500, 8500);       // 8000 ms kaynak
            Run(h, "setClip", "{\"id\":\"" + ch + "\",\"speed\":2}");
            ProjectDocument hdoc = h.Document;
            Check("hız 2: klip süresi 4000 ms (8000/2)", Timeline.ClipLengthMs(hdoc.FindClip(ch)) == 4000);
            G42Render(hdoc, srcH, 0, 6000 * 48, 4800);
            OpenRecord o0 = srcH.Opens.FirstOrDefault();
            Check("hız 2: kaynak tek akışla açıldı (ardışık bloklarda yeniden açılmadı): " + srcH.Opens.Count, srcH.Opens.Count == 1);
            Check("hız 2: akış kaynakta 500 ms'den, tempo 2 ile açıldı", o0 != null && Math.Abs(o0.SourceMs - 500) < 1e-6 && o0.Tempo == 2.0, o0 == null ? "" : o0.SourceMs + " / " + o0.Tempo);
            srcH.Opens.Clear();
            using (var mx = new AudioMixer(srcH))
            {
                var buf = new float[4800 * 2];
                mx.Render(hdoc, 3000, 4800, buf);       // klip 1000'de başlıyor: 2000 ms yerel → kaynakta 500 + 2000·2 = 4500
                OpenRecord o1 = srcH.Opens.FirstOrDefault();
                Check("ortadan başlayınca kaynak yeri = in + yerel·hız (500 + 2000·2 = 4500 ms)", o1 != null && Math.Abs(o1.SourceMs - 4500) < 1e-6, o1 == null ? "açılmadı" : o1.SourceMs.ToString());
                int before = srcH.Opens.Count;
                mx.Render(hdoc, 3100, 4800, buf);       // ardışık (3000+100 ms): yeniden açma YOK
                Check("ardışık blok akışı yeniden açmaz", srcH.Opens.Count == before);
                mx.Render(hdoc, 4500, 4800, buf);       // atlama
                Check("atlama (ardışık olmayan konum) akışı yeniden açar", srcH.Opens.Count == before + 1);
            }

            var srcK = new SynthSource();
            EditorSession hk = NewSession();
            string mdk = G42Media(hk, srcK, "hk.m4a", 20000, new Voice { Amp = 0.3 });
            string thk = G42Track(hk, "audio");
            string chk = G42Clip(hk, mdk, thk, 0, 0, 5000);
            Run(hk, "setKeyframe", "{\"id\":\"" + chk + "\",\"path\":\"speed\",\"tMs\":0,\"v\":1}");
            Run(hk, "setKeyframe", "{\"id\":\"" + chk + "\",\"path\":\"speed\",\"tMs\":2000,\"v\":2}");
            float[] hkOut;
            List<EngineError> hkWarn;
            using (var mx = new AudioMixer(srcK))
            {
                hkOut = G42Render(hk.Document, srcK, 0, 2 * 48000, 4800, mx);
                hkWarn = mx.GetWarnings();
            }
            Check("keyframe'li hız: o klibin sesi susar (çıkış 0)", G42Peak(hkOut) == 0.0 && srcK.Opens.Count == 0);
            Check("keyframe'li hız: AUDIO_SPEED_KEYFRAMED uyarısı, Türkçe metin",
                hkWarn.Count == 1 && hkWarn[0].Code == "AUDIO_SPEED_KEYFRAMED" && hkWarn[0].Message.Contains("Hızı değişen (keyframe'li) klipte ses henüz çalınmıyor"), string.Join("; ", hkWarn.Select(w => w.Code)));

            Section("G42-7) Kaynak seçimi: hasAudio, görüntü, yazı, kesik kaynak");
            var srcS = new SynthSource();
            EditorSession sel = NewSession();
            string vNo = G42Media(sel, srcS, "sessiz.mp4", 3000, new Voice(), true, false);       // hasAudio:false
            string vUnk = G42Media(sel, srcS, "bilinmez.mp4", 3000, new Voice { Freq = 600 }, true, null);   // bilinmiyor
            string tv = G42Track(sel, "video");
            G42Clip(sel, vNo, tv, 0, 0, 3000);
            string tv2 = G42Track(sel, "video");
            G42Clip(sel, vUnk, tv2, 0, 0, 3000);
            Run(sel, "addText", "{\"text\":\"yazı\",\"startMs\":0,\"durationMs\":2000}");
            float[] so = G42Render(sel.Document, srcS, 0, 48000, 4800);
            Check("hasAudio:false video klibi sessiz (kaynak hiç açılmadı)", !srcS.Opens.Any(x => x.Media == vNo));
            Check("hasAudio bilinmeyen video: kaynağa sorulup çalındı (600 Hz)", srcS.HasAudioCalls >= 1 && G42Tone(so, 0, 48000, 600) > 100);
            Check("hasAudio belgeye YAZILMADI (bilinmeyen kaldı)", !sel.Document.FindMedia(vUnk).HasAudio.HasValue);

            var srcT = new SynthSource();
            EditorSession cut = NewSession();
            string mc1 = G42Media(cut, srcT, "kesik.m4a", 4000, new Voice { Freq = 440, Amp = 0.3, CutAtSourceMs = 1000, Problem = "dosya kesik" });
            string mc2 = G42Media(cut, srcT, "saglam.m4a", 4000, new Voice { Freq = 900, Amp = 0.3 });
            G42Clip(cut, mc1, G42Track(cut, "audio"), 0, 0, 4000);
            G42Clip(cut, mc2, G42Track(cut, "audio"), 0, 0, 4000);
            List<EngineError> cw;
            float[] co;
            using (var mx = new AudioMixer(srcT))
            {
                co = G42Render(cut.Document, srcT, 0, 3 * 48000, 4800, mx);
                cw = mx.GetWarnings();
            }
            Check("kesik kaynak: uyarı MEDIA_DECODE_WARNING + kesik klip adı", cw.Count == 1 && cw[0].Code == "MEDIA_DECODE_WARNING" && cw[0].Message.Contains("dosya kesik"), string.Join("; ", cw.Select(w => w.Code + ":" + w.Message)));
            Check("kesik klip kesimden sonra susar, sağlam klip sürer (900 Hz hep var, 440 Hz 1,5–3 sn arası yok)",
                G42Tone(co, 72000, 48000, 440) < 1.0 && G42Tone(co, 72000, 48000, 900) > 100 && G42Tone(co, 0, 24000, 440) > 100);
        }

        private static bool LimitingReported(ProjectDocument doc, IAudioSource src)
        {
            using (var m = new AudioMixer(src))
            {
                var buf = new float[4800 * 2];
                m.Render(doc, 0, 4800, buf);
                AudioLevels lv = m.Levels;
                return lv != null && lv.Limiting && lv.MasterPeak <= 0.999f + 1e-6f && lv.TrackIds.Length == 2 && lv.TrackPeaks.All(p => p > 0.9f);
            }
        }

        private static void T_G42_Track()
        {
            Section("G42-8) İz alanları (volume / muted / solo) ve setTrack komutu");

            EditorSession s = NewSession();
            string ta = G42Track(s, "audio");
            string baseJson = s.Document.ToJson();
            Check("varsayılan iz ayarı JSON'a YAZILMAZ", !baseJson.Contains("\"volume\"") && !baseJson.Contains("\"muted\"") && !baseJson.Contains("\"solo\""));
            Check("eski biçim: aç → kaydet bayt bayt aynı", ProjectDocument.Parse(baseJson).Document.ToJson() == baseJson);

            long rev = s.Revision;
            CommandResult r = Run(s, "setTrack", "{\"id\":\"" + ta + "\",\"volume\":0.6,\"solo\":true}");
            Check("setTrack kabul", r.Ok && s.Revision == rev + 1, string.Join("; ", r.Errors.Select(e => e.Message)));
            Track t = s.Document.FindTrack(ta);
            Check("belgeye işlendi (0,6 / solo / sessiz değil)", t.Volume == 0.6 && t.Solo && !t.Muted);
            string saved = s.Document.ToJson();
            Check("JSON'da volume 0.6 + solo yazıldı, muted yok", saved.Contains("\"volume\": 0.6") && saved.Contains("\"solo\": true") && !saved.Contains("\"muted\""));
            Check("yeni alanlı belge aç → kaydet bayt bayt aynı", ProjectDocument.Parse(saved).Document.ToJson() == saved);

            s.Undo();
            Check("geri al: iz varsayılana döndü, JSON eskisiyle aynı", s.Document.ToJson() == baseJson);
            s.Redo();
            Check("yinele: 0,6 / solo geri geldi", s.Document.FindTrack(ta).Volume == 0.6 && s.Document.FindTrack(ta).Solo && s.Document.ToJson() == saved);

            // Batch tek geri alma adımı
            long before = s.Revision;
            CommandResult b = s.ExecuteBatch(JArray.Parse("[{\"command\":\"setTrack\",\"args\":{\"id\":\"" + ta + "\",\"muted\":true}},{\"command\":\"setTrack\",\"args\":{\"id\":\"" + ta + "\",\"volume\":1.5}}]"));
            Check("Batch (iki setTrack) kabul", b.Ok && s.Document.FindTrack(ta).Muted && s.Document.FindTrack(ta).Volume == 1.5, string.Join("; ", b.Errors.Select(e => e.Message)));
            s.Undo();
            Check("Batch TEK geri alma adımı", !s.Document.FindTrack(ta).Muted && s.Document.FindTrack(ta).Volume == 0.6);

            // kaydırıcı sürüklemesi birleşir (CoalesceKey), tıklama birleşmez
            EditorSession c = NewSession();
            string tc = G42Track(c, "audio");
            Tick(1000);
            Run(c, "setTrack", "{\"id\":\"" + tc + "\",\"volume\":0.9}");
            Tick(50); Run(c, "setTrack", "{\"id\":\"" + tc + "\",\"volume\":0.8}");
            Tick(50); Run(c, "setTrack", "{\"id\":\"" + tc + "\",\"volume\":0.7}");
            c.Undo();
            Check("kaydırıcı sürüklemesi (3 setTrack volume) TEK geri al adımı", c.Document.FindTrack(tc).Volume == 1.0);
            Tick(1000);
            Run(c, "setTrack", "{\"id\":\"" + tc + "\",\"muted\":true}");
            Tick(10); Run(c, "setTrack", "{\"id\":\"" + tc + "\",\"muted\":false}");
            c.Undo();
            Check("Sessiz tıklamaları birleşmez (ikinci tıklama ayrı adım)", c.Document.FindTrack(tc).Muted);

            // hatalar
            ExpectError(s, "setTrack yanlış iz (effects) → INVALID_VALUE + geçerli izler", "setTrack", "{\"id\":\"trk_1\",\"muted\":true}", "INVALID_VALUE", ta);
            ExpectError(s, "setTrack olmayan iz → NOT_FOUND", "setTrack", "{\"id\":\"trk_zz\",\"muted\":true}", "NOT_FOUND", null);
            ExpectError(s, "setTrack alan yok → MISSING_ARG", "setTrack", "{\"id\":\"" + ta + "\"}", "MISSING_ARG", "volume");
            CommandResult big = Run(s, "setTrack", "{\"id\":\"" + ta + "\",\"volume\":3}");
            Check("volume 3 → hata + '0..2' aralığı", !big.Ok && big.Errors[0].Message.Contains("2") && (big.Errors[0].Hint ?? big.Errors[0].Message).Contains("0"), string.Join("; ", big.Errors.Select(e => e.Code + ": " + e.Message + " | " + e.Hint)));

            // belge okuyucu: yanlış izde alan
            JObject doc = JObject.Parse(saved);
            JObject fx = (JObject)((JArray)doc["tracks"]).First(tr => (string)tr["kind"] == "effects");
            fx["volume"] = 0.5;
            ProjectLoadResult bad = ProjectDocument.Parse(doc.ToString());
            Check("effects izinde volume → belge açılmaz, hata 'yalnız video ve audio'", !bad.Success && bad.Errors.Any(e => e.Message.Contains("ses ayarı")) && bad.Errors.Any(e => (e.Hint ?? "").Contains("video")), string.Join("; ", bad.Errors.Select(e => e.Message)));
            JObject doc2 = JObject.Parse(saved);
            ((JObject)((JArray)doc2["tracks"]).First(tr => (string)tr["kind"] == "audio"))["volume"] = 2.5;
            ProjectLoadResult bad2 = ProjectDocument.Parse(doc2.ToString());
            Check("iz volume 2,5 → belge açılmaz (0–2)", !bad2.Success && bad2.Errors.Any(e => e.Path != null && e.Path.Contains("volume")));
            // bilerek-boz: iz volume'unu yok sayan karıştırıcı (iz ayarı varsayılana çekilmiş belge) seviye kontrolünden DÜŞMELİ
            var srcV = new SynthSource();
            EditorSession v = NewSession();
            string mv = G42Media(v, srcV, "v.m4a", 2000, new Voice { Amp = 0.25 });
            string tv = G42Track(v, "audio");
            G42Clip(v, mv, tv, 0, 0, 2000);
            double refRms = G42Rms(G42Render(v.Document, srcV, 0, 48000), 0, 48000);
            Run(v, "setTrack", "{\"id\":\"" + tv + "\",\"volume\":0.5}");
            Func<ProjectDocument, bool> halfOk = dx => Math.Abs(G42Db(G42Rms(G42Render(dx, srcV, 0, 48000), 0, 48000) / refRms) + 6.02) < 0.1;
            ProjectDocument ignoring = v.Snapshot();
            ignoring.FindTrack(tv).Volume = 1.0;     // "iz volume'unu yok sayan" sürüm
            Check("iz volume 0,5 → −6,02 dB (gerçek karıştırıcı)", halfOk(v.Document));
            Check("bilerek-boz: iz volume'unu yok sayan sürüm seviye kontrolünden DÜŞER", !halfOk(ignoring));

            // vfxcli / MCP listesi: komut kaydı yeterli
            Check("komut listesinde setTrack var, şeması id zorunlu", CommandRegistry.All.Any(i => i.Name == "setTrack") && ((JArray)CommandRegistry.All.First(i => i.Name == "setTrack").ArgsSchema["required"]).Any(x => (string)x == "id"));
        }
    }
}
