using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace McpSandbox
{
    // G45: analiz araçları (analyze, beats, silence, loudness, lint, moments) — gerçek stdio üzerinden.
    internal static partial class Program
    {
        private static void RunG45(McpClient c)
        {
            Section("12b) G45 analiz araçları: test medyası (tık izi 120 BPM, gürültü, ton+sessizlik, siyah ilk kare)");
            string cache = Path.Combine(_dir, "cache");
            string click = Path.Combine(_dir, "g45_tik.mp4");
            string noise = Path.Combine(_dir, "g45_gurultu.mp4");
            string gap = Path.Combine(_dir, "g45_ton_bosluk.mp4");
            string black = Path.Combine(_dir, "g45_siyah.mp4");
            // 120 BPM: her 500 ms'de 10 ms'lik geniş bantlı patlama (ffmpeg'in kendi rastgelesi; yalnız test sesi)
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=12\" -f lavfi -i \"aevalsrc=(random(0)*2-1)*0.7*lt(mod(t+0.2\\,0.5)\\,0.01):s=48000:d=12\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"" + click + "\"");
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=10\" -f lavfi -i \"aevalsrc=(random(0)*2-1)*0.2:s=48000:d=10\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"" + noise + "\"");
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x180:rate=30:duration=8\" -f lavfi -i \"aevalsrc=sin(2*PI*440*t)*0.1*(lt(t\\,3)+gt(t\\,5)):s=48000:d=8\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"" + gap + "\"");
            Ffmpeg("-f lavfi -i \"color=c=black:s=320x180:r=30:d=3\" -f lavfi -i \"anullsrc=r=48000:cl=stereo\" -t 3 -c:v libx264 -pix_fmt yuv420p -c:a aac \"" + black + "\"");
            Check("dört test videosu üretildi", File.Exists(click) && File.Exists(noise) && File.Exists(gap) && File.Exists(black));

            string pClick = NewG45Project(c, "g45_tik.vfxproj", click, cache);
            string pNoise = NewG45Project(c, "g45_gurultu.vfxproj", noise, cache);
            string pGap = NewG45Project(c, "g45_bosluk.vfxproj", gap, cache);
            string pBlack = NewG45Project(c, "g45_siyah.vfxproj", black, cache);

            Section("12c) analyze");
            ToolCall an = c.Call("analyze", new JObject { ["input"] = pClick }, null, 120000);
            Check("analyze başarılı", an.Ok, an.Raw);
            double bpm = an.Json == null ? 0 : (double?)an.Json.SelectToken("media[0].bpm") ?? 0;
            double conf = an.Json == null ? 0 : (double?)an.Json.SelectToken("media[0].confidence") ?? 0;
            Check("tık izi: bpm 120 ±1 (" + bpm.ToString("F1", CultureInfo.InvariantCulture) + "), güven ≥ 0,7 (" + conf.ToString("F2", CultureInfo.InvariantCulture) + ")", Math.Abs(bpm - 120) <= 1 && conf >= 0.7, an.Raw);
            string ap = an.Json == null ? null : (string)an.Json.SelectToken("media[0].analysisPath");
            Check("analysis.json çalışma kopyasının yanına yazıldı ve geçerli JSON", ap != null && File.Exists(ap) && JObject.Parse(File.ReadAllText(ap))["schemaVersion"] != null, ap);
            DateTime stamp = ap != null && File.Exists(ap) ? File.GetLastWriteTimeUtc(ap) : DateTime.MinValue;
            ToolCall an2 = c.Call("analyze", new JObject { ["input"] = pClick });
            Check("ikinci çağrı önbellekten (fromCache) ve dosya yeniden yazılmadı", an2.Ok && (bool?)an2.Json.SelectToken("media[0].fromCache") == true && File.GetLastWriteTimeUtc(ap) == stamp, an2.Raw);
            ToolCall typo = c.Call("analyze", new JObject { ["input"] = pClick, ["forse"] = true });
            Check("bilerek-boz: yazım hatalı argüman (forse) UNKNOWN_ARG + 'force' önerisi", !typo.Ok && typo.ErrorCode() == "UNKNOWN_ARG" && typo.ErrorHint().Contains("force"), typo.Raw);

            Section("12d) beats: listele, süz, efekt koy");
            ToolCall b = c.Call("beats", new JObject { ["input"] = pClick });
            int total = b.Json == null ? 0 : (int?)b.Json["totalBeats"] ?? 0;
            Check("beats: bpm 120 ±1, 20+ vuruş (" + total + "), lowConfidence=false", b.Ok && Math.Abs((double)b.Json.SelectToken("source.bpm") - 120) <= 1 && total >= 20 && (bool)b.Json.SelectToken("source.lowConfidence") == false, b.Raw);
            ToolCall b4 = c.Call("beats", new JObject { ["input"] = pClick, ["every"] = 4 });
            int n4 = b4.Json == null ? 0 : (int?)b4.Json["count"] ?? 0;
            Check("every=4: vuruşların ~dörtte biri (" + n4 + "/" + total + ")", b4.Ok && Math.Abs(n4 - total / 4.0) <= 1.5, b4.Raw);
            ToolCall bAcc = c.Call("beats", new JObject { ["input"] = pClick, ["accentsOnly"] = true, ["minStrength"] = 0.0 });
            Check("accentsOnly: en çok %10 (+1) vuruş", bAcc.Ok && (int)bAcc.Json["count"] <= total / 10 + 1, bAcc.Raw);

            string beforeBytes = File.ReadAllText(pClick);
            ToolCall bad = c.Call("beats", new JObject { ["input"] = pClick, ["place"] = "flashh" });
            Check("bilerek-boz: bilinmeyen efekt 'flashh' UNKNOWN_EFFECT, proje DEĞİŞMEDİ", !bad.Ok && bad.ErrorCode() == "UNKNOWN_EFFECT" && File.ReadAllText(pClick) == beforeBytes, bad.Raw);
            ToolCall placeFlash = c.Call("beats", new JObject { ["input"] = pClick, ["place"] = "flash", ["every"] = 2 });
            int created = placeFlash.Json == null ? 0 : ((JArray)placeFlash.Json["createdIds"]).Count;
            Check("place=flash every=2: " + created + " efekt tek adımda eklendi ve kaydedildi", placeFlash.Ok && created >= 10 && (bool)placeFlash.Json["saved"] && Math.Abs(created - total / 2.0) <= 1.5, placeFlash.Raw);
            ToolCall dp = c.Call("describe_project", new JObject { ["project"] = pClick });
            Check("projede " + created + " flash efekti var (describe_project)", dp.Ok && ((JArray)dp.Json["items"]).Count == created && ((JArray)dp.Json["items"]).All(i => (string)i["effect"] == "flash"), dp.Raw);
            long first = dp.Json == null ? -1 : (long)dp.Json.SelectToken("items[0].startMs");
            Check("efekt vuruştan 40 ms önce başlıyor (ilk efekt startMs % 10 ∈ ... ve vuruş listesinde karşılığı var)", first >= 0
                && ((JArray)b.Json["beats"]).Any(x => Math.Abs((long)x["atMs"] - 40 - first) <= 1), "ilk efekt " + first);

            ToolCall bn = c.Call("beats", new JObject { ["input"] = pNoise });
            Check("gürültü: güven ≤ 0,3 ve lowConfidence=true", bn.Ok && (double)bn.Json.SelectToken("source.confidence") <= 0.3 && (bool)bn.Json.SelectToken("source.lowConfidence"), bn.Raw);
            string noiseBefore = File.ReadAllText(pNoise);
            ToolCall low = c.Call("beats", new JObject { ["input"] = pNoise, ["place"] = "flash" });
            Check("bilerek-boz: vuruşsuz seste place LOW_CONFIDENCE ile reddedilir, proje DEĞİŞMEDİ", !low.Ok && low.ErrorCode() == "LOW_CONFIDENCE" && File.ReadAllText(pNoise) == noiseBefore, low.Raw);
            ToolCall forced = c.Call("beats", new JObject { ["input"] = pNoise, ["addMarkers"] = true, ["minConfidence"] = 0.0, ["every"] = 8 });
            Check("minConfidence=0 ile zorlanınca işaretler konur (addMarkers)", forced.Ok && ((JArray)forced.Json["createdIds"]).Count > 0, forced.Raw);

            Section("12e) silence, loudness");
            ToolCall sil = c.Call("silence", new JObject { ["input"] = pGap });
            bool silOk = sil.Ok && (int)sil.Json["count"] == 1 && Math.Abs((long)sil.Json.SelectToken("silences[0].startMs") - 3000) <= 60 && Math.Abs((long)sil.Json.SelectToken("silences[0].endMs") - 5000) <= 60;
            Check("silence: 3 sn ton + 2 sn sessizlik + 3 sn ton → [3000±60, 5000±60]", silOk, sil.Raw);
            Check("silence: yalnız öneri notu var (kesme uygulanmaz)", sil.Json != null && ((string)sil.Json["note"] ?? "").Contains("kesme uygulanmadı"), sil.Raw);
            ToolCall sil2 = c.Call("silence", new JObject { ["input"] = pGap, ["minMs"] = 3000 });
            Check("silence minMs=3000: 2 sn'lik aralık listelenmez", sil2.Ok && (int)sil2.Json["count"] == 0, sil2.Raw);
            ToolCall silBad = c.Call("silence", new JObject { ["input"] = pGap, ["thresholdDb"] = 5 });
            Check("bilerek-boz: thresholdDb=+5 OUT_OF_RANGE", !silBad.Ok && silBad.ErrorCode() == "OUT_OF_RANGE", silBad.Raw);
            ToolCall ld = c.Call("loudness", new JObject { ["input"] = pGap });
            Check("loudness: entegre LUFS sayı (−70..0), gerçek tepe < 0 dBTP, seri var", ld.Ok && (double)ld.Json["integratedLufs"] < 0 && (double)ld.Json["integratedLufs"] > -70 && (double)ld.Json["truePeakDbtp"] < 0
                && ((JArray)ld.Json["shortTermLufs"]).Count >= 6, ld.Raw);

            Section("12f) lint");
            ToolCall cleanLint = c.Call("lint", new JObject { ["project"] = pGap, ["fast"] = true });
            Check("lint --fast temiz proje: error yok (ok=true)", cleanLint.Ok && (int)cleanLint.Json["errorCount"] == 0, cleanLint.Raw);
            string pStrobe = NewG45Project(c, "g45_strobe.vfxproj", gap, cache);
            var cmds = new JArray();
            foreach (int t in new[] { 1000, 1200, 1400, 1600, 1800 })
                cmds.Add(new JObject { ["command"] = "addEffect", ["args"] = new JObject { ["effect"] = "flash", ["startMs"] = t } });
            ToolCall ap2 = c.Call("apply_commands", new JObject { ["project"] = pStrobe, ["commands"] = cmds });
            Check("saniyede 5 flaşlı proje hazırlandı", ap2.Ok, ap2.Raw);
            ToolCall strobeLint = c.Call("lint", new JObject { ["project"] = pStrobe, ["fast"] = true });
            bool hasFlashRate = strobeLint.Json != null && ((JArray)strobeLint.Json["findings"]).Any(f => (string)f["kind"] == "flash_rate" && (string)f["severity"] == "warning");
            Check("bilerek-boz: saniyede 5 flaş → flash_rate uyarısı (temiz projede yok)", hasFlashRate && !((JArray)cleanLint.Json["findings"]).Any(f => (string)f["kind"] == "flash_rate"), strobeLint.Raw);
            Check("uyarı metni Türkçe: ne yanlış + nasıl düzelir", hasFlashRate && ((string)((JArray)strobeLint.Json["findings"]).First(f => (string)f["kind"] == "flash_rate")["message"]).Contains("334 ms"), strobeLint.Raw);

            ToolCall blackLint = c.Call("lint", new JObject { ["project"] = pBlack }, null, 120000);
            bool firstBlack = blackLint.Json != null && ((JArray)blackLint.Json["findings"]).Any(f => (string)f["kind"] == "first_frame_black" && (string)f["severity"] == "error");
            Check("bilerek-boz: siyah ilk kareli proje → error first_frame_black, ok=false", firstBlack && blackLint.Json["ok"].Value<bool>() == false, blackLint.Raw);
            ToolCall goodLint = c.Call("lint", new JObject { ["project"] = pGap }, null, 120000);
            Check("render'lı lint: renkli test videosu → error yok", goodLint.Json != null && (int)goodLint.Json["errorCount"] == 0 && goodLint.Json["fast"].Value<bool>() == false, goodLint.Raw);

            Section("12g) moments");
            ToolCall mo = c.Call("moments", new JObject { ["project"] = pClick, ["count"] = 5, ["sheet"] = true, ["height"] = 120 }, null, 120000);
            Check("moments: ≤ 5 an, nedenleri var", mo.Ok && (int)mo.Json["count"] >= 1 && (int)mo.Json["count"] <= 5 && ((JArray)mo.Json["moments"]).All(m => ((JArray)m["reasons"]).Count > 0), mo.Raw);
            Check("moments sheet=true: contact sheet PNG görüntü olarak döndü", !string.IsNullOrEmpty(mo.ImageBase64) && mo.ImageMime == "image/png", mo.Raw);
            ToolCall mo2 = c.Call("moments", new JObject { ["project"] = pClick, ["count"] = 0 });
            Check("bilerek-boz: count=0 OUT_OF_RANGE", !mo2.Ok && mo2.ErrorCode() == "OUT_OF_RANGE", mo2.Raw);
        }

        private static string NewG45Project(McpClient c, string name, string video, string cache)
        {
            string proj = Path.Combine(_dir, name);
            ToolCall np = c.Call("new_project", new JObject { ["project"] = proj, ["video"] = video, ["cacheDir"] = cache, ["force"] = true }, null, 120000);
            Check("new_project " + name, np.Ok, np.Raw);
            return proj;
        }
    }
}
