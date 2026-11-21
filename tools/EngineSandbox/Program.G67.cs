using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.Engine.Analysis;
using MyProject.Video.Analysis;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G67: küçük işler. (1) splitAt modülatör kopyası, (2) tek kare uyarıları, (3) geçmiş etiketi niyet özeti, (4) dryRun geçmiş adımı açmaz,
    // (6) check-effect passCount. Her grupta en az bir "bilerek-boz:" kontrolü vardır.
    internal static partial class Program
    {
        private static string _g67Dir;

        private static void T_G67()
        {
            _g67Dir = Path.Combine(_outDir, "G67");
            Directory.CreateDirectory(_g67Dir);
            G67_SplitModulators();
            G67_FrameWarnings();
            G67_HistorySummary();
            G67_DryRun();
            G67_PassCount();
        }

        private static string G67Mods(IAnimatable owner)
        {
            return string.Join("|", owner.Modulators.Select(m => m.Target + ":" + m.Source + ":" + m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        // ---------------------------------------------------------------- 1) splitAt modülatör kopyası

        private static void G67_SplitModulators()
        {
            Section("G67-1 splitAt: modülatörler iki parçada da (derin kopya)");
            EditorSession s = G45Videoless(8000);
            string clip = G45ImageClip(s, 0, 4000);
            CommandResult fxr = s.Execute("addEffect", new JObject { ["effect"] = "shake", ["clip"] = clip, ["startMs"] = 500, ["durationMs"] = 3000 });
            string fx = fxr.CreatedIds[0];
            CommandResult m1 = s.Execute("setModulator", new JObject { ["id"] = fx, ["target"] = "intensity", ["source"] = "lfo", ["amount"] = 0.2 });
            CommandResult m2 = s.Execute("setModulator", new JObject { ["id"] = clip, ["target"] = "transform.scale", ["source"] = "lfo", ["amount"] = 0.1 });
            Check("kurulum: efekt ve klip modülatörleri eklendi", fxr.Ok && m1.Ok && m2.Ok, string.Join("; ", fxr.Errors.Concat(m1.Errors).Concat(m2.Errors).Select(e => e.ToString())));
            string expectFx = G67Mods(s.Document.FindAnimatable(fx));
            string expectClip = G67Mods(s.Document.FindAnimatable(clip));
            string before = s.Document.ToJson();
            int hist = s.History.Count;

            CommandResult sp = s.Execute("splitAt", new JObject { ["id"] = clip, ["atMs"] = 2000 });
            Check("splitAt başarılı (efekt kesimi aşıyor)", sp.Ok, sp.Ok ? "" : sp.Errors[0].ToString());
            List<ClipItem> clips = s.Document.Tracks.SelectMany(t => t.Clips).OrderBy(c => c.StartMs).ToList();
            Check("iki klip parçası, ikisinde de aynı klip modülatörü (" + expectClip + ")", clips.Count == 2 && G67Mods(clips[0]) == expectClip && G67Mods(clips[1]) == expectClip,
                string.Join(" / ", clips.Select(G67Mods)));
            List<EffectItem> effs = clips.SelectMany(c => c.Effects).ToList();
            Check("iki efekt parçası (kesimi aşan efekt bölündü), ikisinde de aynı efekt modülatörü (" + expectFx + ")",
                effs.Count == 2 && effs.All(e => G67Mods(e) == expectFx), effs.Count + " efekt: " + string.Join(" / ", effs.Select(G67Mods)));
            Check("derin kopya: sağ parçanın modülatör nesnesi soldakinin aynı nesnesi DEĞİL",
                !ReferenceEquals(effs[0].Modulators[0], effs[1].Modulators[0]) && !ReferenceEquals(clips[0].Modulators[0], clips[1].Modulators[0]));
            s.Execute("setModulator", new JObject { ["id"] = effs[1].Id, ["target"] = "intensity", ["source"] = "lfo", ["amount"] = 0.9 });
            Check("bilerek-boz: sağ efektin modülatörünü değiştirmek soldakini DEĞİŞTİRMEZ (kopya paylaşılmıyor)",
                G67Mods(s.Document.FindAnimatable(effs[0].Id)) == expectFx && G67Mods(s.Document.FindAnimatable(effs[1].Id)) != expectFx);
            s.Undo();   // setModulator
            s.Undo();   // splitAt
            Check("geri al: tek klip, tek efekt, belge bayt bayt ilk hâl, geçmiş sayısı aynı",
                s.Document.ToJson() == before && s.History.Count - s.History.Count(h => h.IsRedoable) == hist && s.Document.Tracks.SelectMany(t => t.Clips).Count() == 1
                && s.Document.Tracks.SelectMany(t => t.Clips).SelectMany(c => c.Effects).Count() == 1);

            // Bilerek-boz: modülatörsüz bölme eskisi gibi (belgeye modulators yazılmaz)
            EditorSession p = G45Videoless(8000);
            string pc = G45ImageClip(p, 0, 4000);
            p.Execute("addEffect", new JObject { ["effect"] = "shake", ["clip"] = pc, ["startMs"] = 500, ["durationMs"] = 3000 });
            p.Execute("splitAt", new JObject { ["id"] = pc, ["atMs"] = 2000 });
            Check("bilerek-boz: modülatörsüz projede bölme belgeye 'modulators' YAZMAZ (eski çıktı aynı)", !p.Document.ToJson().Contains("modulators"));
        }

        // ---------------------------------------------------------------- 2) Tek kare uyarıları

        private static void G67_FrameWarnings()
        {
            Section("G67-2 tek kare: MODULATOR_NO_ANALYSIS uyarısı RenderFrameResult.Warnings + vfxcli frame warnings");
            string wav = Path.Combine(_g67Dir, "tik.wav");
            G45WriteWav(wav, G60Clicks(120, 20, 0));
            AnalysisCache.GetOrCompute(wav, false, true, out bool _);
            EditorSession s = G45Videoless(20000);
            s.Execute("addMedia", new JObject { ["path"] = wav, ["kind"] = "audio", ["durationMs"] = 20000 });
            s.Execute("addClip", new JObject { ["media"] = s.Document.MediaPool.First(x => x.Kind == MediaRef.AudioKind).Id, ["startMs"] = 0 });
            s.Execute("addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 0, ["untilEnd"] = true });
            string fx = s.Document.AllItems().First().Id;
            CommandResult md = s.Execute("setModulator", new JObject { ["id"] = fx, ["target"] = "params.amplitude", ["source"] = "beat", ["amount"] = 18 });
            Check("kurulum: beat modülatörü eklendi", md.Ok, md.Ok ? "" : md.Errors[0].ToString());
            string png = Path.Combine(_g67Dir, "kare.png");

            RenderFrameResult ok = RenderService.RenderFrameToPng(s.Document, G45Effects, 5000, png, 90);
            Check("analiz varken Warnings boş", ok.Ok && ok.Warnings.Count == 0, string.Join("; ", ok.Warnings.Select(w => w.Code)));

            string proj = Path.Combine(_g67Dir, "kare.vfxproj");
            ProjectFile.Save(proj, s.Document);
            File.Delete(MediaAnalysis.SidecarPath(wav));   // bilerek-boz: analiz dosyası silinir
            RenderFrameResult bad = RenderService.RenderFrameToPng(s.Document, G45Effects, 5000, png, 90);
            Check("bilerek-boz: analiz silinince kare yine çizilir (Ok) ve Warnings'te MODULATOR_NO_ANALYSIS var (ipucunda 'vfxcli analyze')",
                bad.Ok && bad.Warnings.Count == 1 && bad.Warnings[0].Code == "MODULATOR_NO_ANALYSIS" && bad.Warnings[0].Hint.Contains("vfxcli analyze"),
                bad.Ok ? string.Join("; ", bad.Warnings.Select(w => w.Code)) : bad.Errors[0].ToString());
            Check("PrepareErrors uyarıyla karışmadı (hata değil)", bad.PrepareErrors.Count == 0);

            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe")))
            {
                Console.WriteLine("BİLGİ  vfxcli.exe bulunamadı, frame JSON testi atlandı");
                return;
            }
            G46CliResult cli = G46Cli("frame \"" + proj + "\" --at 5000 --out \"" + Path.Combine(_g67Dir, "cli_kare.png") + "\" --height 90");
            JObject j = null;
            try { j = JObject.Parse(cli.Out); } catch (Exception) { }
            JArray wj = j == null ? null : j["warnings"] as JArray;
            Check("vfxcli frame: çıkış 0, JSON warnings alanında MODULATOR_NO_ANALYSIS", cli.Code == 0 && wj != null && wj.Any(x => (string)x["code"] == "MODULATOR_NO_ANALYSIS"), cli.Out + cli.Err);
            AnalysisCache.GetOrCompute(wav, false, true, out bool _);   // analiz geri
            G46CliResult cli2 = G46Cli("frame \"" + proj + "\" --at 5000 --out \"" + Path.Combine(_g67Dir, "cli_kare2.png") + "\" --height 90");
            JObject j2 = null;
            try { j2 = JObject.Parse(cli2.Out); } catch (Exception) { }
            Check("vfxcli frame: analiz geri gelince warnings boş", cli2.Code == 0 && j2 != null && ((JArray)j2["warnings"]).Count == 0, cli2.Out + cli2.Err);
        }

        // ---------------------------------------------------------------- 3) Geçmiş etiketi: niyet özeti

        private static void G67_HistorySummary()
        {
            Section("G67-3 geçmiş etiketi: CommandResult.HistorySummary (args[\"id\"] hilesi yok)");
            string wav = Path.Combine(_g67Dir, "tik2.wav");
            G45WriteWav(wav, G45Clicks(120, 10));
            AnalysisCache.GetOrCompute(wav, false, true, out bool _);
            string clipId;
            EditorSession s = G46Session(10000, wav, 10000, out clipId);
            var args = new JObject { ["effect"] = "flash", ["every"] = 2 };
            string argsBefore = args.ToString();
            CommandResult r = s.Execute("placeOnBeats", args);
            int n = G46Effects(s, "flash").Count;
            Check("placeOnBeats: HistorySummary = 'N efekt'", r.Ok && r.HistorySummary == n + " efekt", r.HistorySummary);
            Check("geçmiş etiketi 'placeOnBeats · N efekt' (eski etiketle bayt bayt aynı)", s.History.Last().Label == "placeOnBeats · " + n + " efekt", s.History.Last().Label);
            Check("çağıranın argümanları değişmedi (eskiden args[\"id\"] doluyordu)", args.ToString() == argsBefore && args["id"] == null);
            CommandResult pl = s.Execute("setPlatform", new JObject { ["preset"] = "reels" });
            Check("setPlatform etiketi: 'setPlatform · Instagram Reels 1080×1920'", pl.Ok && s.History.Last().Label == "setPlatform · Instagram Reels 1080×1920", s.History.Last().Label);
            CommandResult plain = s.Execute("addMarker", new JObject { ["atMs"] = 1000 });
            Check("bilerek-boz: niyet olmayan komutta HistorySummary yok, etiket HistoryLabels'ınki ('addMarker · 1,0 sn'de')",
                plain.HistorySummary == null && s.History.Last().Label == "addMarker · 1,0 sn'de", plain.HistorySummary + " | " + s.History.Last().Label);
            string json = r.ToJson();
            Check("HistorySummary komut JSON çıktısına yazılmaz (vfxcli/MCP çıktısı değişmedi)", !json.Contains("historySummary") && !json.Contains(n + " efekt"));
            // Batch'te niyet: etiket Batch özeti (eski davranış)
            CommandResult b = s.ExecuteBatch(new JArray(
                new JObject { ["command"] = "placeOnBeats", ["args"] = new JObject { ["effect"] = "shake", ["every"] = 4 } },
                new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = 500 } }));
            Check("Batch içindeki niyet: etiket 'batch · 2 komut (placeOnBeats, addMarker)'", b.Ok && s.History.Last().Label == "batch · 2 komut (placeOnBeats, addMarker)", s.History.Last().Label);
        }

        // ---------------------------------------------------------------- 4) dryRun geçmiş adımı açmaz

        private static void G67_DryRun()
        {
            Section("G67-4 dryRun: belgeyi değiştirmeyen komut geri al adımı açmaz");
            string wav = Path.Combine(_g67Dir, "konusma.wav");
            var samples = new List<float>();
            samples.AddRange(G45Tone(3, -10));
            samples.AddRange(new float[2 * 48000]);
            samples.AddRange(G45Tone(3, -10));
            G45WriteWav(wav, samples.ToArray());
            AnalysisCache.GetOrCompute(wav, false, true, out bool _);
            string clipId;
            EditorSession s = G46Session(8000, wav, 8000, out clipId);
            int changed = 0;
            s.Changed += (a, e) => changed++;
            string before = s.Document.ToJson();
            int hist = s.History.Count;
            long rev = s.Revision;
            bool canUndo = s.CanUndo;

            CommandResult dry = s.Execute("cutSilences", new JObject { ["dryRun"] = true });
            Check("cutSilences dryRun: başarılı, kesilecek aralık uyarıda", dry.Ok && dry.Warnings.Any(w => w.Contains("dryRun")), dry.Ok ? "" : dry.Errors[0].ToString());
            Check("dryRun: History sayısı aynı, Revision aynı, Changed olayı yok, belge aynı",
                s.History.Count == hist && s.Revision == rev && changed == 0 && s.Document.ToJson() == before && dry.Revision == rev,
                "history " + hist + "→" + s.History.Count + ", revision " + rev + "→" + s.Revision + ", Changed " + changed);
            Check("dryRun: geri al yığını değişmedi (CanUndo aynı, Undo ilk komutu geri alır)", s.CanUndo == canUndo);

            CommandResult dryBatch = s.ExecuteBatch(new JArray(new JObject { ["command"] = "cutSilences", ["args"] = new JObject { ["dryRun"] = true } }));
            Check("yalnız dryRun'dan oluşan Batch da adım açmaz", dryBatch.Ok && s.History.Count == hist && s.Revision == rev && changed == 0);

            CommandResult mixed = s.ExecuteBatch(new JArray(
                new JObject { ["command"] = "cutSilences", ["args"] = new JObject { ["dryRun"] = true } },
                new JObject { ["command"] = "addMarker", ["args"] = new JObject { ["atMs"] = 500 } }));
            Check("dryRun + gerçek değişiklik içeren Batch adım AÇAR (tek adım)", mixed.Ok && s.History.Count == hist + 1 && s.Revision == rev + 1 && changed == 1,
                "history " + s.History.Count + ", revision " + s.Revision + ", Changed " + changed);
            s.Undo();

            int hist2 = s.HistoryPosition;   // Undo sonrası History yinelenebilir adımı da sayar: uygulanmış sayı HistoryPosition
            long rev2 = s.Revision;
            CommandResult real = s.Execute("cutSilences", new JObject());
            Check("bilerek-boz: dryRun OLMAYAN cutSilences adım açar ve Revision'ı artırır (kontrol yanlış beklentiyi yakalar)",
                real.Ok && s.HistoryPosition == hist2 + 1 && s.Revision == rev2 + 1 && s.Document.ToJson() != before, "history " + hist2 + "→" + s.HistoryPosition);
            Check("gerçek kesimin etiketi eskisi gibi ('cutSilences · 1 sessizlik kesildi')", s.History.Last().Label == "cutSilences · 1 sessizlik kesildi", s.History.Last().Label);
        }

        // ---------------------------------------------------------------- 6) check-effect passCount

        private static void G67_PassCount()
        {
            Section("G67-6 check-effect: passCount");
            if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vfxcli.exe")))
            {
                Console.WriteLine("BİLGİ  vfxcli.exe bulunamadı, check-effect testi atlandı");
                return;
            }
            string single = Path.Combine(_g67Dir, "tek.sksl");
            File.WriteAllText(single, G67Sksl("g67tek", false), new System.Text.UTF8Encoding(false));
            G46CliResult one = G46Cli("check-effect \"" + single + "\"");
            JObject j1 = null;
            try { j1 = JObject.Parse(one.Out); } catch (Exception) { }
            Check("tek geçişli efekt: ok, passCount = 1", one.Code == 0 && j1 != null && (bool)j1["ok"] && (int)j1["passCount"] == 1, one.Out + one.Err);

            // Bilerek-boz: gerçek çok geçişli yerleşik efektin kaynağı (gaussblur) passCount ≥ 2 vermeli
            string multi = Path.Combine(_g67Dir, "cok.sksl");
            string src = G67BuiltInSource("gaussblur");
            if (src == null) { Console.WriteLine("BİLGİ  gaussblur kaynağı bulunamadı, çok geçişli kontrol atlandı"); return; }
            File.WriteAllText(multi, src.Replace("\"code\": \"gaussblur\"", "\"code\": \"g67cok\""), new System.Text.UTF8Encoding(false));
            G46CliResult two = G46Cli("check-effect \"" + multi + "\"");
            JObject j2 = null;
            try { j2 = JObject.Parse(two.Out); } catch (Exception) { }
            Check("bilerek-boz: çok geçişli efekt (gaussblur kaynağı) passCount ≥ 2 (kontrol 1'de takılı kalmıyor)", j2 != null && j2["passCount"] != null && (int)j2["passCount"] >= 2, two.Out + two.Err);
        }

        private static string G67Sksl(string code, bool unused)
        {
            string text = G67BuiltInSource("flash");
            return text == null ? "" : text.Replace("\"code\": \"flash\"", "\"code\": \"" + code + "\"");
        }

        /// <summary>Gömülü yerleşik efekt kaynağı (MyProject.Effects kaynak kaynağı); bulunamazsa null.</summary>
        private static string G67BuiltInSource(string code)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "..", "MyProject.Effects", "BuiltIn", code + ".sksl");
            path = Path.GetFullPath(path);
            if (File.Exists(path)) return File.ReadAllText(path, new System.Text.UTF8Encoding(false));
            string alt = Path.Combine(Directory.GetCurrentDirectory(), "MyProject.Effects", "BuiltIn", code + ".sksl");
            return File.Exists(alt) ? File.ReadAllText(alt, new System.Text.UTF8Encoding(false)) : null;
        }
    }
}
