using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G86-2 C: çoğaltma (Ctrl+D) ve yapıştırma (Ctrl+C/V) klibin ve yazının HER ŞEYİNİ taşımalı: keyframe, maske, karışım,
    /// modülatör ve (klipte) klip efektleri. Kopya özgünle belge JSON'unda alan alan karşılaştırılır (yalnız kimlik ve başlangıç farklı).
    /// </summary>
    internal static partial class Program
    {
        private static void RunG862CopyTests(Media video)
        {
            Section("G86-2 C) Çoğaltma ve yapıştırma: keyframe, maske, karışım, modülatör, klip efektleri");
            TestEditorForm form = G79NewForm(video, Effects);
            EditorSession s = form.Session;
            string clip = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            G79Run(form, "trimClip", new JObject { ["id"] = clip, ["outMs"] = 2000 });
            G79Run(form, "setTransform", new JObject { ["id"] = clip, ["scale"] = 0.8, ["flipH"] = true });
            G79Run(form, "setMask", new JObject { ["id"] = clip, ["mask"] = new JObject { ["shape"] = "ellipse", ["x"] = 0.4, ["y"] = 0.5, ["w"] = 0.6, ["h"] = 0.7, ["feather"] = 0.1, ["invert"] = false } });
            G79Run(form, "setClip", new JObject { ["id"] = clip, ["blend"] = "screen" });
            G79Run(form, "setKeyframe", new JObject { ["id"] = clip, ["path"] = "transform.rotationDeg", ["tMs"] = 0, ["v"] = 0 });
            G79Run(form, "setKeyframe", new JObject { ["id"] = clip, ["path"] = "transform.rotationDeg", ["tMs"] = 1000, ["v"] = 20 });
            G79Run(form, "setModulator", new JObject { ["id"] = clip, ["target"] = "transform.opacity", ["source"] = "lfo", ["amount"] = 0.2, ["lfo"] = new JObject { ["hz"] = 2 } });
            CommandResult added = s.Execute("addEffect", new JObject { ["effect"] = "shake", ["clip"] = clip, ["startMs"] = 100, ["durationMs"] = 800, ["seed"] = 7 });
            string fx = added.CreatedIds[0];
            G79Run(form, "setKeyframe", new JObject { ["id"] = fx, ["path"] = "params.amplitude", ["tMs"] = 0, ["v"] = 5 });
            G79Run(form, "setKeyframe", new JObject { ["id"] = fx, ["path"] = "params.amplitude", ["tMs"] = 500, ["v"] = 40 });
            G79Run(form, "setMask", new JObject { ["id"] = fx, ["mask"] = new JObject { ["shape"] = "rect", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.5, ["h"] = 0.5, ["feather"] = 0, ["invert"] = true } });
            G79Run(form, "setItem", new JObject { ["id"] = fx, ["blend"] = "add" });
            G79Run(form, "setModulator", new JObject { ["id"] = fx, ["target"] = "intensity", ["source"] = "lfo", ["amount"] = 0.3, ["lfo"] = new JObject { ["hz"] = 3 } });

            string text = s.Execute("addText", new JObject { ["text"] = "Kopya", ["startMs"] = 200, ["durationMs"] = 1200 }).CreatedIds[0];
            G79Run(form, "setText", new JObject { ["id"] = text, ["blend"] = "multiply" });
            G79Run(form, "setKeyframe", new JObject { ["id"] = text, ["path"] = "transform.x", ["tMs"] = 0, ["v"] = 0.2 });
            G79Run(form, "setKeyframe", new JObject { ["id"] = text, ["path"] = "transform.x", ["tMs"] = 900, ["v"] = 0.8 });
            G79Run(form, "setModulator", new JObject { ["id"] = text, ["target"] = "transform.scale", ["source"] = "lfo", ["amount"] = 0.1, ["lfo"] = new JObject { ["hz"] = 1 } });

            string clipBefore = G862Shape(s, clip), textBefore = G862Shape(s, text);
            Check("G862 kurulum: özgün klipte maske, karışım, keyframe, modülatör ve efekt var",
                new[] { "mask", "screen", "rotationDeg\":{\"keys", "modulators", "shake", "amplitude\":{\"keys", "\"add\"" }.All(x => clipBefore.Contains(x)), clipBefore);

            foreach (string kind in new[] { "çoğaltma", "yapıştırma" })
                foreach (string source in new[] { clip, text })
                {
                    var before = G862Ids(s);
                    form.Timeline.SelectById(source);
                    bool sent;
                    if (kind == "çoğaltma") sent = form.Timeline.DuplicateSelection();
                    else sent = form.Timeline.CopySelection() && form.Timeline.PasteAtPlayhead();
                    Application.DoEvents();
                    string copy = G862Ids(s).Except(before).FirstOrDefault();
                    string name = source == clip ? "klip" : "yazı";
                    string expected = source == clip ? clipBefore : textBefore;
                    string actual = copy == null ? "" : G862Shape(s, copy);
                    Check("G862 " + name + " " + kind + ": kopya özgünle aynı", sent && actual == expected, "özgün=" + expected + "  kopya=" + actual);
                    Check("G862 " + name + " " + kind + " tek geri al adımı", copy != null && s.Undo() && !G862Ids(s).Contains(copy));
                }

            // efekt izindeki öğe: çoğaltma (copyFrom) ve yapıştırma maskeyi, karışımı, modülatörü de taşır
            string loose = s.Execute("addEffect", new JObject { ["effect"] = "flash", ["startMs"] = 0, ["durationMs"] = 600, ["seed"] = 3 }).CreatedIds[0];
            G79Run(form, "setMask", new JObject { ["id"] = loose, ["mask"] = new JObject { ["shape"] = "rect", ["x"] = 0.3, ["y"] = 0.3, ["w"] = 0.4, ["h"] = 0.4, ["feather"] = 0.2, ["invert"] = false } });
            G79Run(form, "setItem", new JObject { ["id"] = loose, ["blend"] = "screen" });
            G79Run(form, "setModulator", new JObject { ["id"] = loose, ["target"] = "intensity", ["source"] = "lfo", ["amount"] = 0.2, ["lfo"] = new JObject { ["hz"] = 4 } });
            foreach (string kind in new[] { "çoğaltma", "yapıştırma" })
            {
                var before = G862EffectIds(s);
                form.Timeline.SelectById(loose);
                bool sent = kind == "çoğaltma" ? form.Timeline.DuplicateSelection() : form.Timeline.CopySelection() && form.Timeline.PasteAtPlayhead();
                Application.DoEvents();
                string copy = G862EffectIds(s).Except(before).FirstOrDefault();
                string expected = G862Shape(s, loose), actual = copy == null ? "" : G862Shape(s, copy);
                Check("G862 efekt " + kind + ": kopya özgünle aynı", sent && actual == expected, "özgün=" + expected + "  kopya=" + actual);
                if (copy != null) s.Undo();
            }

            // üç tür birlikte (kimlik tahmini aynı Batch içinde kaymamalı)
            var all = G862Ids(s).Concat(G862EffectIds(s)).ToList();
            form.Timeline.SelectByIds(new[] { loose, clip, text });
            bool together = form.Timeline.DuplicateSelection();
            Application.DoEvents();
            var copies = G862Ids(s).Except(all).ToList();
            Check("G862 efekt + klip + yazı birlikte çoğalır, kopyalar özgünleriyle aynı", together && copies.Count == 2
                && copies.Any(c => G862Shape(s, c) == clipBefore) && copies.Any(c => G862Shape(s, c) == textBefore), string.Join(",", copies));

            G862EmptyHeaders(form);

            form.Close();
            Application.DoEvents();
            form.Dispose();
        }

        /// <summary>D: boş izde "Sil" düğmesi adın altındaki yazının üstüne binmez (yazı, efekt, ses ve video izi; iki dil, iki tema).</summary>
        private static void G862EmptyHeaders(EditorForm form)
        {
            Section("G86-2 D) Boş iz başlığı: \"Sil\" düğmesi alt yazının üstüne binmiyor");
            var ids = new List<string>();
            foreach (string kind in new[] { "text", "effects", "audio", "video" })
                ids.Add(form.Session.Execute("addTrack", new JObject { ["kind"] = kind }).CreatedIds[0]);
            form.ClientSize = new Size(1280, 1000);   // görüntüde yeni izler de görünsün
            foreach (UiLanguage language in new[] { UiLanguage.Turkish, UiLanguage.English })
            {
                UiText.SetLanguage(language);
                Pump(() => false, 200);
                var bad = new List<string>();
                foreach (string id in ids)
                {
                    Rectangle del = form.Timeline.GetTrackButtonBounds(id, "delete"), name = form.Timeline.GetTrackNameBounds(id);
                    Rectangle lockButton = form.Timeline.GetTrackButtonBounds(id, "lock"), header = form.Timeline.GetTrackHeaderBounds(id);
                    int needed = TextRenderer.MeasureText(UiText.T("common.delete"), UiTheme.CaptionFont).Width;
                    if (del.IsEmpty || name.IsEmpty || del.IntersectsWith(name) || del.IntersectsWith(lockButton) || del.Width < needed || !header.Contains(del)) bad.Add(id + " sil=" + del + " ad=" + name);
                }
                Check("G862 " + language + ": boş izde Sil düğmesi var, sığıyor, katman adıyla ve Kilit'le çakışmıyor", bad.Count == 0, string.Join(" | ", bad));
                G862Shots(form, "d_bos_iz_" + (language == UiLanguage.English ? "en_yalniz_zaman_cizgisi" : "tr"));   // açık formda dil değişti: yalnız yeniden çizilen yerler İngilizce
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }

        private static List<string> G862EffectIds(EditorSession s)
        {
            return s.Document.AllItems().Select(x => x.Id).ToList();
        }

        private static List<string> G862Ids(EditorSession s)
        {
            return s.Document.Tracks.SelectMany(t => t.Clips.Select(c => c.Id).Concat(t.Texts.Select(x => x.Id))).ToList();
        }

        /// <summary>Öğenin belge JSON'u; kopyada doğal olarak farklı olan kimlikler ve öğenin kendi başlangıcı atılır.</summary>
        private static string G862Shape(EditorSession s, string id)
        {
            JObject item = JObject.Parse(s.Document.ToJson()).Descendants().OfType<JObject>().First(o => (string)o["id"] == id);
            item.Remove("startMs");
            foreach (JProperty p in item.Descendants().OfType<JProperty>().Where(p => p.Name == "id").ToList()) p.Remove();
            item.Remove("id");
            return item.ToString(Newtonsoft.Json.Formatting.None);
        }
    }
}
