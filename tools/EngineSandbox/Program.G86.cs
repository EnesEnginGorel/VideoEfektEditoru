using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G86 (T6-1): kalite denetçisi. Her grupta en az bir "bilerek-boz:" kontrolü vardır: bilinen KÖTÜ girdi yakalanır, bilinen İYİ geçer.
    internal static partial class Program
    {
        private static void T_G86()
        {
            if (_g45Dir == null) { _g45Dir = Path.Combine(_outDir, "G45"); Directory.CreateDirectory(_g45Dir); }
            G86_LintExtras();
            G86_Flash();
            G86_Cuts();
            G86_ClipScore();
            G86_Small();
        }

        // Her maddenin testi kendi dosyasında (Program.G86b.cs …); yazılmamışsa çağrı derlemede düşer.
        static partial void G86_Flash();
        static partial void G86_Cuts();
        static partial void G86_ClipScore();
        static partial void G86_Small();

        // ---------------------------------------------------------------- A: artık klip, orta siyah aralık, iç sessizlik

        private static string G86Png(string name, string color)
        {
            string path = Path.Combine(_g45Dir, name + ".png");
            if (!File.Exists(path)) G45Ffmpeg("-f lavfi -i \"color=c=" + color + ":size=320x180:rate=1\" -frames:v 1 \"" + path + "\"");
            return path;
        }

        /// <summary>Verilen görseli (havuzda yoksa ekleyip) klip olarak koyar.</summary>
        private static void G86Clip(EditorSession s, string png, long startMs, long durationMs)
        {
            MediaRef m = s.Document.MediaPool.FirstOrDefault(x => x.Path == png);
            if (m == null)
            {
                CommandResult am = s.Execute("addMedia", new JObject { ["path"] = png, ["kind"] = "image", ["width"] = 320, ["height"] = 180 });
                if (!am.Ok) throw new InvalidOperationException("addMedia: " + am.Errors[0]);
                m = s.Document.MediaPool.First(x => x.Path == png);
            }
            CommandResult r = s.Execute("addClip", new JObject { ["media"] = m.Id, ["startMs"] = startMs, ["durationMs"] = durationMs });
            if (!r.Ok) throw new InvalidOperationException("addClip: " + r.Errors[0]);
        }

        /// <summary>Ses medyasından [inMs, outMs) parçasını startMs'ye koyar.</summary>
        private static void G86AudioClip(EditorSession s, string wav, long mediaMs, long startMs, long inMs, long outMs)
        {
            MediaRef m = s.Document.MediaPool.FirstOrDefault(x => x.Path == wav);
            if (m == null)
            {
                s.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = mediaMs });
                m = s.Document.MediaPool.First(x => x.Path == wav);
            }
            CommandResult r = s.Execute("addClip", new JObject { ["media"] = m.Id, ["startMs"] = startMs, ["inMs"] = inMs, ["outMs"] = outMs });
            if (!r.Ok) throw new InvalidOperationException("addClip (ses): " + r.Errors[0]);
        }

        private static string G86Kinds(IEnumerable<LintFinding> f)
        {
            return string.Join("|", f.Select(x => x.Kind + "@" + x.AtMs + (x.EndMs.HasValue ? "-" + x.EndMs : "")));
        }

        private static void G86_LintExtras()
        {
            Section("G86-1 lint: artık klip (< 3 kare), orta siyah aralık, müzikli projede iç sessizlik");
            string color = G45Png(), black = G86Png("siyah", "black");

            EditorSession a = G45Videoless(2000);
            G86Clip(a, color, 0, 1000); G86Clip(a, color, 1000, 67); G86Clip(a, color, 1067, 933);
            List<LintFinding> sa = ProjectLint.CheckStatic(a.Document);
            Check("G86 lint short_clip: 67 ms (2 kare) klip → uyarı, anı 1000", sa.Count(x => x.Kind == "short_clip") == 1 && sa.Any(x => x.Kind == "short_clip" && x.AtMs == 1000 && x.Severity == "warning"), G86Kinds(sa));
            EditorSession a3 = G45Videoless(2000);
            G86Clip(a3, color, 0, 1000); G86Clip(a3, color, 1000, 100); G86Clip(a3, color, 1100, 900);
            Check("bilerek-boz: 100 ms (3 kare) klip → short_clip YOK", !G45Has(ProjectLint.CheckStatic(a3.Document), "short_clip"));

            EditorSession b = G45Videoless(3000);
            G86Clip(b, color, 0, 1000); G86Clip(b, black, 1000, 1000); G86Clip(b, color, 2000, 1000);
            List<LintFinding> rb = ProjectLint.CheckRendered(b.Document, G45Effects);
            LintFinding span = rb.FirstOrDefault(x => x.Kind == "black_span");
            Check("G86 lint black_span: ortada 1 sn siyah klip → tek uyarı, 1000–2000 ms", rb.Count(x => x.Kind == "black_span") == 1 && span != null && Math.Abs(span.AtMs.Value - 1000) <= 34 && Math.Abs(span.EndMs.Value - 2000) <= 34
                && span.Severity == "warning" && span.ToJObject()["endMs"] != null, G86Kinds(rb));
            Check("G86 aynı siyah aralık ayrıca frozen_frame olarak söylenmez; ilk/son kare bulgusu yok", !rb.Any(x => x.Kind == "frozen_frame" && x.AtMs >= 900 && x.AtMs < 2000) && !G45Has(rb, "first_frame_black") && !G45Has(rb, "last_frame_black"), G86Kinds(rb));
            EditorSession b2 = G45Videoless(2000);
            G86Clip(b2, color, 0, 1000); G86Clip(b2, black, 1000, 60); G86Clip(b2, color, 1060, 940);   // 30 fps: 1000 ve 1033 ms kareleri
            List<LintFinding> rb2 = ProjectLint.CheckRendered(b2.Document, G45Effects);
            Check("bilerek-boz: 2 karelik siyah → black_span YOK", !G45Has(rb2, "black_span"), G86Kinds(rb2));
            EditorSession bg = G45Videoless(3000);
            G86Clip(bg, color, 0, 1000); G86Clip(bg, color, 2000, 1000);
            List<LintFinding> rg = ProjectLint.CheckRendered(bg.Document, G45Effects);
            Check("G86 klipsiz boşluk yalnız 'gap' olur, black_span yazılmaz", !G45Has(rg, "black_span") && G45Has(ProjectLint.CheckStatic(bg.Document), "gap"), G86Kinds(rg));

            string music = Path.Combine(_g45Dir, "muzik12.wav"), sfx = Path.Combine(_g45Dir, "kisa4.wav");
            G45WriteWav(music, G45Tone(12, -14));
            G45WriteWav(sfx, G45Tone(4, -14));
            Func<string, long, long, List<LintFinding>> twoPieces = (wav, mediaMs, secondAt) =>
            {
                EditorSession s = G45Videoless(14000);
                G86Clip(s, color, 0, 14000);
                G86AudioClip(s, wav, mediaMs, 0, 0, 3000);
                G86AudioClip(s, wav, mediaMs, secondAt, 0, 3000);
                return ProjectLint.CheckRendered(s.Document, G45Effects);
            };
            List<LintFinding> q = twoPieces(music, 12000, 10000);
            LintFinding sil = q.FirstOrDefault(x => x.Kind == "long_silence");
            Check("G86 lint long_silence: müziğin ortasında 7 sn boşluk → BİLGİ, 3000–10000 ms (sondaki 1 sn sayılmaz)", q.Count(x => x.Kind == "long_silence") == 1 && sil.Severity == "info"
                && Math.Abs(sil.AtMs.Value - 3000) <= 60 && Math.Abs(sil.EndMs.Value - 10000) <= 60, G86Kinds(q));
            List<LintFinding> q4 = twoPieces(music, 12000, 7000);
            Check("bilerek-boz: 4 sn iç boşluk + 4 sn son sessizlik → long_silence YOK", !G45Has(q4, "long_silence"), G86Kinds(q4));
            List<LintFinding> qs = twoPieces(sfx, 4000, 10000);
            Check("bilerek-boz: müziksiz proje (yalnız 4 sn'lik ses efekti) → long_silence YOK", !G45Has(qs, "long_silence"), G86Kinds(qs));
        }
    }
}
