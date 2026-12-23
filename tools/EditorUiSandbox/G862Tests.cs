using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G86-2: denetçiler, kütüphane, efekt listesi ve efekt/parametre adlarının İngilizcesi. Yalnız gösterim çevrilir; belgeye giden
    /// değerler her dilde aynıdır. Eksik çeviri KALDI değil UYARI olarak listelenir. PNG'ler %TEMP%\G862_png altında (koyu + açık, 1280).
    /// </summary>
    internal static partial class Program
    {
        private static void RunG862Tests(Media video)
        {
            Section("G86-2) Efekt, parametre, stil ve kategori adlarının İngilizcesi");
            List<EffectDescriptor> all = BuiltInEffects.LoadAll().Concat(BuiltInTransitions.LoadAll()).Concat(BuiltInGenerators.LoadAll())
                .Select(b => b.Descriptor).ToList();
            G862Dictionary(all);
            UiText.SetLanguage(UiLanguage.English);
            try
            {
                G862Names(all);
                G862Editor(video);
            }
            finally
            {
                UiTheme.SetTheme(ThemeKind.Dark);
                UiText.SetLanguage(UiLanguage.Turkish);
            }
        }

        /// <summary>Bir efektin sözlükte bulunması beklenen anahtarları.</summary>
        private static IEnumerable<string> G862Keys(EffectDescriptor d)
        {
            string c = d.Meta.Code;
            yield return c;
            if (!string.IsNullOrEmpty(d.Meta.Description)) yield return c + ".desc";
            yield return "@category." + EffectCategories.Normalize(d.Meta.Category);
            foreach (EffectParam p in d.Params)
            {
                string k = c + "." + p.Name;
                yield return k;
                if (!string.IsNullOrEmpty(p.Description)) yield return k + ".desc";
                for (int i = 0; p.Choices != null && i < p.Choices.Length; i++) yield return k + "." + i;
            }
            foreach (EffectStyle s in d.Styles) yield return c + ".style." + s.Name;
        }

        private static List<string> G862Missing(IEnumerable<EffectDescriptor> list)
        {
            return list.SelectMany(G862Keys).Concat(TextStyles.All.Select(p => "@textstyle." + p.Name)).Distinct()
                .Where(k => !EffectText.Has(k)).ToList();
        }

        private static void G862Dictionary(List<EffectDescriptor> all)
        {
            Check("G862 gömülü sözlük dolu (" + EffectText.Keys.Count() + " anahtar, " + all.Count + " efekt)", EffectText.Keys.Count() > 1000);
            List<string> missing = G862Missing(all);
            if (missing.Count > 0)
                Console.WriteLine("  UYARI  effects.en.json içinde İngilizcesi eksik " + missing.Count + " anahtar (Türkçe görünür): " + string.Join(", ", missing.Take(20)));
            // bilerek-boz: sözlükte olmayan uydurma bir efekt eksik listesine düşmeli (denetim gerçekten bakıyor)
            DescriptorResult fake = EffectDescriptor.Parse(BuiltInEffects.LoadAll().First(b => b.Code == "shake").Sksl.Replace("shake", "g862yok"));
            Check("G862 bilerek-boz: sözlükte olmayan efekt eksik listesinde görünür", fake.Success && G862Missing(new[] { fake.Descriptor }).Contains(fake.Descriptor.Meta.Code));

            Check("G862 Türkçede adlar ve etiketler efekt dosyasındakiyle aynı", all.All(d => EffectText.Name(d) == d.Meta.Name
                && EffectText.Description(d) == d.Meta.Description
                && d.Params.All(p => EffectText.Label(d, p) == (string.IsNullOrEmpty(p.Label) ? p.Name : p.Label) && EffectText.Description(d, p) == p.Description)
                && d.Styles.All(s => EffectText.Style(d, s) == s.Name)));
        }

        /// <summary>İngilizcede hiçbir yerleşik adda/açıklamada Türkçe harf ve Türkçe birim kalmaz; kullanıcının aynı kodlu efekti kendi adını korur.</summary>
        private static void G862Names(List<EffectDescriptor> all)
        {
            var bad = new List<string>();
            var units = new List<string>();
            var turkishUnit = new System.Text.RegularExpressions.Regex("(^|/)(sn|tur|ekran|desen|devir|radyan)(²|/|$)");
            foreach (EffectDescriptor d in all)
            {
                var texts = new List<string> { EffectText.Name(d), EffectText.Description(d), EffectText.Category(EffectCategories.Normalize(d.Meta.Category)) };
                foreach (EffectParam p in d.Params)
                {
                    texts.Add(EffectText.Label(d, p));
                    texts.Add(EffectText.Description(d, p));
                    for (int i = 0; p.Choices != null && i < p.Choices.Length; i++) texts.Add(EffectText.Choice(d, p, i));
                    if (p.ShowIf != null) texts.Add(EffectText.ConditionNote(d, p.ShowIf));
                    string label, unit;
                    ParamPanel.SplitUnit(EffectText.Label(d, p), p.Unit, out label, out unit);
                    if (turkishUnit.IsMatch(unit)) units.Add(d.Meta.Code + "." + p.Name + "=" + unit);
                }
                texts.AddRange(d.Styles.Select(s => EffectText.Style(d, s)));
                bad.AddRange(texts.Where(t => t != null && G86Turkish.IsMatch(t)).Select(t => d.Meta.Code + ": " + t));
            }
            Check("G862 İngilizcede yerleşik efekt metinlerinde Türkçe harf yok", bad.Count == 0, string.Join(" | ", bad.Take(8)));
            Check("G862 İngilizcede parametre birimleri Türkçe değil", units.Count == 0, string.Join(", ", units.Take(8)));

            BuiltInEffect shake = BuiltInEffects.LoadAll().First(b => b.Code == "shake");
            DescriptorResult user = EffectDescriptor.Parse(shake.Sksl + "\n// kullanıcının değiştirdiği kopya\n");
            Check("G862 kullanıcının aynı kodlu efekti kendi adını korur", user.Success && EffectText.Name(user.Descriptor) == shake.Descriptor.Meta.Name);
        }

        private static void G862Editor(Media video)
        {
            var form = new TestEditorForm(Effects, new FakeLibrary()) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            form.Transport.CloseVolumePopup();
            EditorSession s = form.Session;
            LibraryPanel lib = form.Library;

            // ---------- kütüphane: adlar, kategori başlıkları, iki dilde arama
            EffectDescriptor shake = Effects.Resolve("shake");
            lib.SelectTab("efektler");
            Pump(() => false, 300);
            Check("G862 kütüphanede efekt adı ve kategori başlığı İngilizce", lib.VisibleTitles("efektler").Contains("Shake")
                && !lib.VisibleTitles("efektler").Contains(shake.Meta.Name)
                && lib.VisibleGroups("efektler").Any(g => lib.HeaderFor("efektler", g).Text == "Impact"));
            Check("G862 kütüphane kartı komuta efekt kodunu verir", lib.DataFor("Shake") != null && lib.DataFor("Shake").EffectRef == "shake");
            lib.SetSearch("efektler", shake.Meta.Name);
            bool foundTurkish = lib.VisibleTitles("efektler").Contains("Shake");
            lib.SetSearch("efektler", "shake");
            bool foundEnglish = lib.VisibleTitles("efektler").Contains("Shake");
            lib.SetSearch("efektler", "g862bulunmaz");
            bool none = lib.VisibleTitles("efektler").Count == 0;
            lib.SetSearch("efektler", "");
            Check("G862 arama hem Türkçe hem İngilizce adla bulur (bilerek-boz: uydurma metin bulmaz)", foundTurkish && foundEnglish && none);
            EffectDescriptor circle = TransitionLibrary.Resolve("circle");
            lib.SelectTab(LibraryPanel.TabTransitions);   // gizli sekmedeki kart "görünür" sayılmaz
            Pump(() => false, 300);
            lib.Transitions.SetSearch(circle.Meta.Name);
            bool transitionTurkish = lib.Transitions.VisibleCodes.Contains("circle");
            lib.Transitions.SetSearch(EffectText.Name(circle));
            bool transitionEnglish = lib.Transitions.VisibleCodes.Contains("circle");
            lib.Transitions.SetSearch("");
            Check("G862 geçiş araması iki dilde de bulur", transitionTurkish && transitionEnglish && EffectText.Name(circle) != circle.Meta.Name);

            // ---------- efekt denetçisi: seçenekli, koşullu ve stilli efektler
            lib.SelectTab("efektler");   // efekt görüntülerinde kütüphanenin İngilizce kartları da görünsün
            string leak = G70Add(form, "lightleak");
            form.Timeline.SelectById(leak);
            form.Tabs.SelectedIndex = 0;
            Pump(() => false, 600);
            EffectDescriptor leakD = Effects.Resolve("lightleak");
            EffectParam choice = leakD.Params.First(p => p.Choices != null);
            var combos = G83All(form.Inspector).OfType<SegmentedTabs>().SelectMany(t => t.Items)
                .Concat(G83All(form.Inspector).OfType<RoundComboBox>().SelectMany(c => c.Items.Cast<object>().Select(x => x.ToString()))).ToList();
            Check("G862 seçim satırının seçenekleri İngilizce", combos.Contains(EffectText.Choice(leakD, choice, 1)) && !combos.Contains(choice.Choices[1]));
            G862Texts(form, "efekt denetçisi");
            G862Shots(form, "g862_editor_effect");

            string shakeId = G70Add(form, "shake");
            form.Timeline.SelectById(shakeId);
            Pump(() => false, 600);
            var card = form.Inspector.StyleCards.Cast<StyleCard>().FirstOrDefault();
            EffectStyle style = shake.Styles.FirstOrDefault();
            Check("G862 hızlı stil kartında İngilizce ad, komutta asıl ad", card != null && style != null && card.StyleName == style.Name && card.Text == EffectText.Style(shake, style) && card.Text != style.Name);
            if (card != null)
            {
                string before = s.Document.ToJson();
                G64Click(card, card.Width / 2, card.Height / 2);
                Pump(() => s.Document.ToJson() != before, 2000);
                Check("G862 İngilizce stil kartına tıklamak stili uygular (belge değişti)", s.Document.ToJson() != before);
            }

            // ---------- efekt listesi
            form.Tabs.SelectedIndex = 1;
            Pump(() => false, 400);
            G862Texts(form, "efekt listesi");
            G862Shots(form, "g862_editor_list");
            form.Tabs.SelectedIndex = 0;

            // ---------- katman denetçisi, geçiş denetçisi + Geçişler sekmesi
            string clip = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            form.Timeline.SelectById(clip);
            Pump(() => false, 600);
            G862Texts(form, "katman denetçisi");
            G862Shots(form, "g862_editor_layer");
            G79Run(form, "splitAt", new JObject { ["id"] = clip, ["atMs"] = 4000 });
            var clips = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).ToList();
            G79Run(form, "addTransition", new JObject { ["fromClip"] = clips[0].Id, ["toClip"] = clips[1].Id, ["transition"] = "circle", ["durationMs"] = 1000 });
            form.Timeline.SelectById(s.Document.Tracks.SelectMany(t => t.Transitions).First().Id);
            lib.SelectTab(LibraryPanel.TabTransitions);
            Pump(() => false, 900);
            G862Texts(form, "geçiş denetçisi ve Geçişler sekmesi");
            G862Shots(form, "g862_editor_transition");

            // ---------- yazı denetçisi, presetler ve kombolar
            G79Run(form, "addText", new JObject { ["text"] = "Hello", ["startMs"] = 500, ["durationMs"] = 2000 });
            string text = s.Document.Tracks.SelectMany(t => t.Texts).First().Id;
            form.Timeline.SelectById(text);
            lib.SelectTab("presetler");
            Pump(() => false, 900);
            G862Texts(form, "yazı denetçisi ve presetler");
            G862Shots(form, "g862_editor_text");
            lib.SelectTab("paketler");
            Pump(() => false, 500);
            G862Texts(form, "kombolar");

            form.Close();
            Application.DoEvents();
            form.Dispose();
        }

        /// <summary>O anda formda duran bütün yazılarda (etiket, erişilebilir ad, sekme, seçenek, kaydırıcı açıklaması) Türkçe harf yok.
        /// Kütüphanedeki kullanıcı kayıtları (sahte preset/kombo) veridir; adlarında Türkçe harf yoktur.</summary>
        private static void G862Texts(EditorForm form, string where)
        {
            var texts = new List<string>();
            foreach (Control c in G83All(form))
            {
                if (!c.Visible) continue;
                if (!string.IsNullOrEmpty(c.Text) && !(c is TextBoxBase)) texts.Add(c.Text);
                if (!string.IsNullOrEmpty(c.AccessibleName)) texts.Add(c.AccessibleName);
                var slider = c as ScrubSlider;
                if (slider != null) { texts.Add(slider.Label); texts.Add(slider.Description); }
                var tabs = c as SegmentedTabs;
                if (tabs != null) texts.AddRange(tabs.Items);
                var combo = c as RoundComboBox;
                if (combo != null) texts.AddRange(combo.Items.Cast<object>().Select(x => x.ToString()));
            }
            List<string> bad = texts.Where(t => !string.IsNullOrEmpty(t) && G86Turkish.IsMatch(t))
                .Where(t => !PlatformTable.All.Any(p => t.StartsWith(p.Title, StringComparison.Ordinal))).Distinct().ToList();
            Check("G862 " + where + ": Türkçe harfli yazı yok (" + texts.Count + " metin)", texts.Count > 40 && bad.Count == 0, string.Join(" | ", bad.Take(12)));
        }

        private static void G862Shots(Form form, string name)
        {
            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                Pump(() => false, 500);
                string dir = Path.Combine(Path.GetTempPath(), "G862_png");
                Directory.CreateDirectory(dir);
                string png = Path.Combine(dir, name + "_" + theme.ToString().ToLowerInvariant() + ".png");
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(png, ImageFormat.Png);
                }
                Check("ekran görüntüsü " + Path.GetFileName(png) + " yazıldı", new FileInfo(png).Length > 5000);
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }
    }
}
