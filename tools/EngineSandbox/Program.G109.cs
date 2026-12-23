using System;
using System.IO;
using System.Linq;
using MyProject.Engine;
using Newtonsoft.Json.Linq;

namespace EngineSandbox
{
    // G109: setWord ana metni de düzeltir, setTempo geçmişte kimlik göstermez, efektsiz kombo konabilir.
    internal static partial class Program
    {
        private static void T_G109()
        {
            _g45Dir = _g46Dir = Path.Combine(_outDir, "G109");
            Directory.CreateDirectory(_g46Dir);
            G109_SetWordText();
            G109_TempoHistory();
            G109_ComboWithoutEffects();
        }

        private static void G109_SetWordText()
        {
            Section("G109-3 setWord text: ana metin de düzelir");
            EditorSession s = G45Videoless(6000);
            G94Ok(s, "addText", new JObject { ["text"] = "Bir  ikii\nüç ikii", ["startMs"] = 1000, ["durationMs"] = 4000 });
            G94Ok(s, "splitWords", "{\"id\":\"tx_1\",\"mode\":\"chars\"}");
            Func<TextItem> item = () => G106Text(s, "tx_1");
            Func<string> times = () => string.Join(" ", item().Words.Select(w => w.StartMs + "+" + w.DurationMs));
            string was = times(), before = s.Document.ToJson();
            int steps = s.History.Count;
            CommandResult r = G94Ok(s, "setWord", "{\"id\":\"tx_1\",\"index\":1,\"text\":\"iki\"}");
            Check("G109 yalnız o kelime değişir; satır sonu ve çift boşluk durur", item().Text == "Bir  iki\nüç ikii" && item().Words[1].Text == "iki" && item().Words[3].Text == "ikii", item().Text);
            Check("G109 zamanlar aynı, uyarı yok, tek adım; geri al", times() == was && r.Warnings.Count == 0 && s.History.Count == steps + 1 && s.Undo() && s.Document.ToJson() == before, times() + " " + string.Join(" | ", r.Warnings));

            G94Ok(s, "setWord", "{\"id\":\"tx_1\",\"index\":0,\"text\":\" New  York \"}");
            Check("G109 kelimenin içindeki boşluk bölünmez boşluk olur, dört kelime kalır", item().Words[0].Text == "New\u00A0York" && item().Text == "New\u00A0York  ikii\nüç ikii", item().Text);
            G94Ok(s, "splitWords", "{\"id\":\"tx_1\"}");
            Check("G109 yeniden bölünce de tek kelime", item().Words.Count == 4 && item().Words[0].Text == "New\u00A0York");
            string text = item().Text;
            G94Ok(s, "setWord", "{\"id\":\"tx_1\",\"index\":0,\"durationMs\":900}");
            Check("G109 yalnız zaman verilince metin aynı", item().Text == text && item().Words[0].DurationMs == 900);
            ExpectError(s, "G109 bilerek-boz: boşluktan ibaret kelime", "setWord", "{\"id\":\"tx_1\",\"index\":0,\"text\":\"  \"}", ErrorCodes.InvalidValue, "Merhaba", "text");

            EditorSession other = G45Videoless(6000);
            G94Ok(other, "addText", "{\"text\":\"BAŞLIK\",\"startMs\":0,\"durationMs\":2000,\"words\":[{\"text\":\"bir\",\"startMs\":0,\"durationMs\":500},{\"text\":\"iki\",\"startMs\":500,\"durationMs\":500}]}");
            G94Ok(other, "setWord", "{\"id\":\"tx_1\",\"index\":1,\"text\":\"üç\"}");
            Check("G109 metin kelime listesiyle örtüşmüyorsa yalnız kelime değişir", G106Text(other, "tx_1").Text == "BAŞLIK" && G106Text(other, "tx_1").Words[1].Text == "üç");
        }

        private static void G109_TempoHistory()
        {
            Section("G109-4 setTempo geçmişte kimlik göstermez");
            EditorSession s = G99Session("gecmis");
            string md = s.Document.MediaPool.Single().Id;
            G94Ok(s, "setTempo", new JObject { ["media"] = md, ["bpm"] = 128.5, ["firstBeatMs"] = 300 });
            Check("G109 'Tempo: 128,5 BPM'", s.History.Last().Summary == "Tempo: 128,5 BPM", s.History.Last().Summary);
            G94Ok(s, "setTempo", new JObject { ["media"] = md, ["clear"] = true });
            Check("G109 'Tempo: otomatik'", s.History.Last().Summary == "Tempo: otomatik", s.History.Last().Summary);
        }

        private static void G109_ComboWithoutEffects()
        {
            Section("G109-5 yalnız yazıdan ya da sesten oluşan kombo");
            EditorSession s = G45Videoless(6000);
            G94Ok(s, "addText", "{\"text\":\"BİR\",\"startMs\":1000,\"durationMs\":800}");
            G94Ok(s, "addText", "{\"text\":\"İKİ\",\"startMs\":1500,\"durationMs\":1000,\"style\":{\"sizePx\":120}}");
            ComboExtract x = ComboContent.FromSelection(s.Document, new[] { "tx_1", "tx_2" });
            Check("G109 seçimden süre de çıkar (1500 ms)", (long)x.Content["durationMs"] == 1500, x.Content.ToString());
            foreach (string layer in new[] { null, "free" })
            {
                EditorSession k = G45Videoless(8000);
                string before = k.Document.ToJson();
                var args = new JObject { ["atMs"] = 2000, ["label"] = "Yazılar", ["content"] = x.Content.DeepClone() };
                if (layer != null) args["layer"] = layer;
                CommandResult r = k.Execute("placeCombo", args);
                TextItem[] texts = k.Document.Tracks.SelectMany(t => t.Texts).OrderBy(t => t.StartMs).ToArray();
                Check("G109 yazı kombosu kondu (" + (layer ?? "layer yok") + "): yerler, stil, tek grup", r.Ok && texts.Length == 2 && texts[0].StartMs == 2000 && texts[1].StartMs == 2500 && texts[1].Text == "İKİ" && (int)texts[1].Style["sizePx"] == 120
                    && k.Document.Groups.Single().Items.Count == 2, r.ToJson());
                Check("G109 fazladan efekt izi açılmadı, tek geri al", k.Document.Tracks.Count(t => t.Kind == ProjectDocument.EffectsKind) == ProjectDocument.Parse(before).Document.Tracks.Count(t => t.Kind == ProjectDocument.EffectsKind)
                    && k.Undo() && k.Document.ToJson() == before);
            }
            G94Ok(s, "addSfx", "{\"kind\":\"impact\",\"atMs\":500,\"seed\":7}");
            string sfx = s.Document.Tracks.SelectMany(t => t.Clips).Single().Id;
            EditorSession only = G45Videoless(8000);
            CommandResult put = only.Execute("placeCombo", new JObject { ["atMs"] = 1000, ["content"] = ComboContent.FromSelection(s.Document, new[] { sfx }).Content });
            Check("G109 yalnız ses efektinden kombo da konur", put.Ok && only.Document.Tracks.SelectMany(t => t.Clips).Single().StartMs == 1000, put.ToJson());
        }
    }
}
