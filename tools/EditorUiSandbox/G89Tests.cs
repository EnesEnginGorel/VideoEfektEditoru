using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Audio.Sfx;
using MyProject.Entities;
using MyProject.UI;
using MyProject.UI.Combos;
using MyProject.UI.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G89: kombo editörün içinde: seç → sağ tık "Kombo olarak kaydet…" → canlı kart → yeni projede karttan bırak. Fare işleri gerçek fare mesajıdır.
    /// G89_ONLY=1 → yalnız bu bölüm ("--parca 5" ile kendi masaüstünde).
    /// </summary>
    internal static partial class Program
    {
        /// <summary>Komboları bellekte tutan kütüphane (veritabanı yok): kaydet, üzerine yaz, listele.</summary>
        private sealed class ComboLibrary : IEditorLibrary
        {
            private readonly FakeLibrary _inner = new FakeLibrary();
            public readonly List<PackChoice> Saved = new List<PackChoice>();
            public bool HasColumn = true;
            public Func<string, string> FailWith;

            public bool CanSaveCombos { get { return HasColumn; } }
            public bool ComboExists(string name) { return Saved.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)); }
            public DataResult<int> SaveCombo(string name, JObject content, bool overwrite)
            {
                if (FailWith != null) return DataResult<int>.Fail(FailWith(name));
                PackChoice old = Saved.FirstOrDefault(p => p.Name == name);
                if (old != null && !overwrite) return DataResult<int>.Fail("dolu ad");
                if (old == null) Saved.Add(old = new PackChoice { PackId = 200 + Saved.Count, Name = name });
                old.Content = JObject.Parse(content.ToString(Formatting.None));   // veritabanındaki gibi metinden geçer
                return DataResult<int>.Ok(old.PackId);
            }
            public IList<PresetChoice> GetPresets() { return _inner.GetPresets(); }
            public DataResult<EffectPreset> SaveItemAsPreset(EffectItem item, string name) { return _inner.SaveItemAsPreset(item, name); }
            public EffectDefinition FindEffect(string effectRef) { return null; }
            public IList<PackChoice> GetPacks() { return Saved.Concat(_inner.GetPacks()).ToList(); }
            public DataResult<JObject> GetPackPlacement(int packId)
            {
                PackChoice p = Saved.FirstOrDefault(x => x.PackId == packId);
                return p == null ? _inner.GetPackPlacement(packId)
                    : DataResult<JObject>.Ok(new JObject { ["sourcePackId"] = packId, ["label"] = p.Name, ["content"] = p.Content.DeepClone() });
            }
        }

        private static void RunG89Tests(Media video)
        {
            Section("G89) Kombo editörün içinde: kaydet, canlı kart, bırak");
            SfxFiles.CacheDirectory = Path.Combine(_dir, "g89_sfx");
            var library = new ComboLibrary();
            string[] source = G89Save(video, library);
            G89Place(video, library, source);
            G89Sabotage(video, library);
            G89Many(video);
            G89English(video, library);
        }

        private static TestEditorForm G89Form(Media video, IEditorLibrary library)
        {
            var form = new TestEditorForm(Effects, library) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 720);
            Pump(() => false, 200);
            System.Threading.Tasks.Task open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            return form;
        }

        private static void G89Close(EditorForm form) { form.Close(); Application.DoEvents(); }

        /// <summary>Öğelerin kimliksiz hali, tür + zaman sırasıyla (iki projenin aynı kombo parçalarını taşıdığını gösterir).</summary>
        private static string[] G89Bare(ProjectDocument doc, IEnumerable<string> ids)
        {
            var set = new HashSet<string>(ids);
            var list = new List<string>();
            foreach (JObject t in JObject.Parse(doc.ToJson())["tracks"])
                foreach (JObject o in t["items"].OfType<JObject>().Where(i => set.Contains((string)i["id"])))
                {
                    o.Remove("id"); o.Remove("sourcePackId"); o.Remove("media");
                    list.Add(o.ToString(Formatting.None));
                }
            return list.OrderBy(s => s, StringComparer.Ordinal).ToArray();
        }

        private static void G89RealClick(Control c) { MouseMsg(c, 0x0200, 0, c.Width / 2, c.Height / 2); T2bClick(c); }

        private static string[] G89Save(Media video, ComboLibrary library)
        {
            TestEditorForm form = G89Form(video, library);
            LibraryPanel lib = form.Library;
            lib.SelectTab(LibraryPanel.TabPacks);
            Pump(() => false, 200);
            Check("G89 seçim yokken düğme kapalı, nedeni ipucunda", !lib.NewComboButton.Enabled && lib.NewComboTip.StartsWith("Önce zaman çizgisinde"));

            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"shake\",\"startMs\":1000,\"seed\":11,\"envelope\":{\"attackMs\":60,\"holdMs\":200,\"decayMs\":500,\"curve\":\"exp\"}}"));
            Execute(form, "setKeyframe", JObject.Parse("{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":0,\"v\":60}"));
            Execute(form, "setKeyframe", JObject.Parse("{\"id\":\"fx_1\",\"path\":\"params.amplitude\",\"tMs\":500,\"v\":5}"));
            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":1000,\"seed\":12}"));
            Execute(form, "addSfx", JObject.Parse("{\"kind\":\"bassdrop\",\"atMs\":1000,\"seed\":5}"));
            Execute(form, "addText", JObject.Parse("{\"text\":\"DARBE\",\"startMs\":1050,\"durationMs\":900,\"transform\":{\"x\":0.5,\"y\":0.5},\"style\":{\"sizePx\":200}}"));
            string sfx = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.AudioKind).Clips[0].Id;
            string clip = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            string[] parts = { "fx_1", "fx_2", sfx, "tx_1" };
            form.Timeline.SelectByIds(parts.Concat(new[] { clip }));
            Pump(() => false, 100);
            Check("G89 seçim yapılınca düğme açılır, ipucu kalkar", lib.NewComboButton.Enabled && string.IsNullOrEmpty(lib.NewComboTip));

            string before = form.Session.Document.ToJson();
            long rev = form.Session.Revision;
            ContextMenuStrip menu = G68RightClick(form, "fx_1");
            bool opened = T2bModal<ComboSaveDialog>(() => { if (menu != null) G68ClickItem(menu, "Kombo olarak kaydet"); }, dlg =>
            {
                Check("G89 pencere: ad kutusu odakta ve öneri dolu (" + dlg.ComboName + ")", dlg.NameBox.InnerTextBox.Focused && dlg.ComboName.Contains(" + ") && dlg.NameBox.InnerTextBox.SelectionLength == dlg.ComboName.Length);
                Check("G89 pencere: içindekiler ve \"1 klip\" notu sade dille", G83All(dlg).OfType<ComboChipFlow>().Single().AccessibleName.Contains("Yazı") && dlg.MessageText == "Komboya alınmayacak: 1 klip.", dlg.MessageText);
                Check("G89 pencere: ms, tohum, tablo yok; kesilen kontrol yok", !G83All(dlg).Any(c => c is DataGridView || c.Text.Contains(" ms") || c.Text.ToLowerInvariant().Contains("tohum")) && T2bClipped(dlg).Count == 0, string.Join(";", T2bClipped(dlg)));
                Pump(() => dlg.Preview.FrameCount >= 20, 8000);
                int f0 = dlg.Preview.ShownFrameIndex;
                Pump(() => dlg.Preview.ShownFrameIndex != f0, 1000);
                Check("G89 pencere: canlı önizleme döngüsü oynuyor (" + dlg.Preview.FrameCount + " kare)", dlg.Preview.IsPlaying && dlg.Preview.ShownFrameIndex != f0);
                T2bShot(dlg, "g89_kaydet_koyu.png");
                UiTheme.SetTheme(ThemeKind.Light);
                Pump(() => false, 150);
                T2bShot(dlg, "g89_kaydet_acik.png");
                UiTheme.SetTheme(ThemeKind.Dark);
                dlg.NameBox.Text = "";
                G89RealClick(dlg.SaveButton);
                Check("G89 bilerek-boz: boş adla Kaydet kapanmaz, ad ister", dlg.Visible && dlg.DialogResult == DialogResult.None && dlg.MessageText.Length > 0);
                dlg.NameBox.Text = "Sert darbe";
                G89RealClick(dlg.SaveButton);
                Check("G89 Kaydet'e gerçek tık: tek kayıt, pencere kapanır", dlg.DialogResult == DialogResult.OK && library.Saved.Count == 1);
            });
            Check("G89 sağ tık menüsünde \"Kombo olarak kaydet…\" var ve pencereyi açar", opened);
            Check("G89 kaydetmek belgeyi değiştirmez (geçmişe adım eklenmez)", form.Session.Document.ToJson() == before && form.Session.Revision == rev);
            LibraryCard card = lib.CardFor(LibraryPanel.TabPacks, "Sert darbe");
            Check("G89 Kombo sekmesi açık, yeni kart seçili ve vurgulu", lib.SelectedTabKey == LibraryPanel.TabPacks && card != null && card.Selected && card.HighlightStrength > 0);
            T2bShot(form, "g89_editor_vurgu.png");

            Pump(() => card.HasStill, 5000);
            Check("G89 kart: durağan kare geldi, çipler var (" + ComboChips.Line(card.Chips) + ")", card.HasStill && card.Chips.Count == 4);
            LibraryCard oldCard = lib.CardFor(LibraryPanel.TabPacks, "Sahte Darbe");
            Pump(() => oldCard.HasStill, 5000);
            Check("G89 eski tür kombonun kartı da canlı", oldCard.HasStill && oldCard.Chips.Count == 2);
            var sw = Stopwatch.StartNew();
            card.SimulateHover(true);   // gerçek imleç kartta olmadığından Windows hemen "çıktı" iletisi yollar: üstüne gelme taklit edilir
            Pump(() => card.IsAnimating, 3000);
            long first = sw.ElapsedMilliseconds;
            Check("G89 üstüne gelince döngü oynar; ilk kare ≤ 500 ms: " + first + " ms", card.IsAnimating && first <= 500);
            Pump(() => card.ShownFrameIndex >= 8, 4000);
            Check("G89 döngü ilk parçadan sonra kesintisiz sürer", card.ShownFrameIndex >= 8);
            T2bShot(form, "g89_editor_koyu.png");
            card.SimulateHover(false);
            Check("G89 fare çıkınca durur", !card.IsAnimating);
            G81StarClick(card);
            Check("G89 kombo favorilenir: \"Favoriler\" ve \"Tüm kombolar\" başlıkları", card.Favorite && lib.VisibleGroups(LibraryPanel.TabPacks).SequenceEqual(new[] { "Favoriler", "Tüm kombolar" }), string.Join("|", lib.VisibleGroups(LibraryPanel.TabPacks)));
            string[] bare = G89Bare(form.Session.Document, parts);
            G89Close(form);
            return bare;
        }

        private static void G89Place(Media video, ComboLibrary library, string[] source)
        {
            TestEditorForm form = G89Form(video, library);   // YENİ proje
            LibraryPanel lib = form.Library;
            lib.SelectTab(LibraryPanel.TabPacks);
            Pump(() => lib.CardFor(LibraryPanel.TabPacks, "Sert darbe").HasStill, 5000);
            string clean = form.Session.Document.ToJson();
            form.Player.Seek(30);   // 1000 ms: özgündeki an
            Pump(() => form.Transport.PlayheadMs == 1000, 3000);
            LibraryCard card = lib.CardFor(LibraryPanel.TabPacks, "Sert darbe");
            int x = card.ThumbRect.Left + 30, y = card.ThumbRect.Bottom - 20;
            MouseMsg(card, 0x0201, MK_LBUTTON_, x, y); MouseMsg(card, 0x0202, 0, x, y);
            MouseMsg(card, 0x0203, MK_LBUTTON_, x, y); MouseMsg(card, 0x0202, 0, x, y);
            Pump(() => form.Session.Document.Groups.Count > 0, 1500);
            ProjectDocument d = form.Session.Document;
            Check("G89 UÇTAN UCA: yeni projede karta çift tık → 4 öğe, keyframe'ler ve zamanlar özgünle aynı", d.Groups.Count == 1 && G89Bare(d, d.Groups[0].Items).SequenceEqual(source),
                d.Groups.Count == 0 ? form.StatusText : string.Join("\n", G89Bare(d, d.Groups[0].Items)) + "\n≠\n" + string.Join("\n", source));
            Check("G89 bırakılan öğeler seçili, durum satırı sade: " + form.StatusText, form.Timeline.SelectedIds.Count == 4 && form.StatusText.Contains("Sert darbe eklendi") && !form.StatusText.Contains("fx_"));
            T2bShot(form, "g89_yeni_proje.png");
            form.Session.Undo();
            Pump(() => false, 100);
            Check("G89 TEK Ctrl+Z hepsini siler", form.Session.Document.ToJson() == clean);

            form.Timeline.PixelsPerSecond = 100;
            form.Timeline.ScrollMs = 0;
            DropOnTimeline(form.Timeline, lib.DataFor("Sert darbe"), 2000, 0);
            DropOnTimeline(form.Timeline, lib.DataFor("Sert darbe"), 2300, 0);   // yazı ve ses izi bu aralıkta dolu
            d = form.Session.Document;
            Check("G89 sürükle-bırak iki kez, çakışan yazı/ses yeni ize gider, zaman kaymaz", d.Groups.Count == 2 && d.Tracks.Where(t => t.Kind == ProjectDocument.TextKind).SelectMany(t => t.Texts).Select(t => t.StartMs).OrderBy(t => t).SequenceEqual(new long[] { 2050, 2350 })
                && d.Tracks.Count(t => t.Kind == ProjectDocument.TextKind) == 2 && d.Tracks.Count(t => t.Kind == ProjectDocument.AudioKind) == 2, form.StatusText);
            DropOnTimeline(form.Timeline, lib.DataFor("Sahte Darbe"), 500, 0);
            Check("G89 eski tür kombo aynen bırakılır (placePack)", form.Session.Document.EffectsTrack.Items.Count(i => i.SourcePackId == 99) == 3);
            string json = form.Session.Document.ToJson();
            DropOnTimeline(form.Timeline, lib.DataFor("Sert darbe"), 20000, 0);
            Check("G89 videonun sonundan sonraya bırakma: sade uyarı, belge değişmez: " + form.StatusText, form.Session.Document.ToJson() == json && form.StatusText.Contains("sığmıyor"));
            G89Close(form);
        }

        private static void G89Sabotage(Media video, ComboLibrary library)
        {
            TestEditorForm form = G89Form(video, library);
            form.Timeline.ClearSelection();
            Check("G89 bilerek-boz: boş seçimde kısayol pencere açmaz, ne yapılacağını söyler", !form.SaveSelectionAsCombo() && form.StatusText.StartsWith("Önce zaman çizgisinde"));
            string clip = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            form.Timeline.SelectById(clip);
            Check("G89 bilerek-boz: yalnız klip seçili → Kombo sekmesinin düğmesi kapalı", !form.Library.CanSaveCombo);
            T2bModal<ComboSaveDialog>(() => form.Timeline.RunShortcutAction(ShortcutMap.SaveCombo), dlg =>
            {
                Check("G89 bilerek-boz: yalnız klip → Kaydet kapalı, nedeni yazılı", !dlg.SaveButton.Enabled && dlg.MessageText.StartsWith("Seçimde komboya girebilecek"), dlg.MessageText);
                T2bShot(dlg, "g89_kaydet_bos.png");
            });
            Check("G89 kısayol Ctrl+Shift+K, Kısayollar listesinde", form.Shortcuts.Resolve(Keys.Control | Keys.Shift | Keys.K) == ShortcutMap.SaveCombo && ShortcutMap.Actions.Any(a => a.Id == ShortcutMap.SaveCombo && a.Label.Contains("kombo")));

            Execute(form, "addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":500}"));
            form.Timeline.SelectById("fx_1");
            T2bModal<ComboSaveDialog>(() => form.SaveSelectionAsCombo(), dlg =>
            {
                dlg.NameBox.Text = "Sert darbe";
                JObject old = (JObject)library.Saved[0].Content.DeepClone();
                G89RealClick(dlg.SaveButton);
                Check("G89 dolu ad: ilk tık yazmaz, sorar; düğme \"Üzerine yaz\" olur", dlg.DialogResult == DialogResult.None && dlg.SaveButton.Text == "Üzerine yaz" && JToken.DeepEquals(library.Saved[0].Content, old), dlg.MessageText);
                T2bShot(dlg, "g89_kaydet_uzerine.png");
                dlg.NameBox.Text = "Sert darbe 2";
                Check("G89 ad değişince soru kalkar", dlg.SaveButton.Text == "Kaydet" && dlg.MessageText == "");
                dlg.NameBox.Text = "Sert darbe";
                G89RealClick(dlg.SaveButton);
                library.FailWith = n => "Paket kaydedilirken veritabanı hatası oluştu.";
                G89RealClick(dlg.SaveButton);
                Check("G89 bilerek-boz: kayıt hatası pencereyi kapatmaz, nedeni yazar", dlg.DialogResult == DialogResult.None && dlg.MessageText.StartsWith("Kombo kaydedilirken"), dlg.MessageText);
                library.FailWith = null;
                G89RealClick(dlg.SaveButton);
                Check("G89 ikinci tık üzerine yazar", dlg.DialogResult == DialogResult.OK && library.Saved.Count == 1 && ((JArray)library.Saved[0].Content["items"]).Count == 1);
            });
            library.HasColumn = false;
            T2bModal<ComboSaveDialog>(() => form.SaveSelectionAsCombo(), dlg => Check("G89 veritabanı eski: Kaydet kapalı, \"veritabanı güncellenmeli\" yazar", !dlg.SaveButton.Enabled && dlg.MessageText.Contains("veritabanı güncellenmeli"), dlg.MessageText));
            library.HasColumn = true;

            // silinmiş kullanıcı efekti içeren kombo
            JObject broken = JObject.Parse(library.Saved[0].Content.ToString());
            var gone = (JObject)broken["items"][0].DeepClone();
            gone["effect"] = "user/silinen_parlama";
            ((JArray)broken["items"]).Add(gone);
            library.Saved.Add(new PackChoice { PackId = 300, Name = "Eksik parçalı", Content = broken });
            form.Library.Reload();
            form.Timeline.PixelsPerSecond = 100;
            int count = form.Session.Document.EffectsTrack.Items.Count;
            DropOnTimeline(form.Timeline, form.Library.DataFor("Eksik parçalı"), 1500, 0);
            Check("G89 bilerek-boz: silinmiş efektli kombo: kalanı bırakılır, uyarı adıyla: " + form.StatusText, form.Session.Document.EffectsTrack.Items.Count == count + 1 && form.StatusText.Contains("Silinmiş efekt atlandı: silinen_parlama"));
            library.Saved.RemoveAt(1);
            G89Close(form);
        }

        /// <summary>50 kombo: liste kurulur, kaydırma sırasında arayüz takılmaz (en uzun boya + kaydırma adımı ölçülür).</summary>
        private static void G89Many(Media video)
        {
            var library = new ComboLibrary();
            string[] fx = { "shake", "flash", "zoomblur", "rgbsplit", "glow", "wave" };
            for (int i = 0; i < 50; i++)
            {
                var items = new JArray();
                for (int k = 0; k < 1 + i % 5; k++)
                {
                    string code = fx[(i + k) % fx.Length];
                    if (Effects.Resolve(code) == null) code = "shake";
                    items.Add(JObject.Parse("{\"type\":\"effect\",\"lane\":0,\"effect\":\"" + code + "\",\"startMs\":" + k * 150 + ",\"seed\":" + (i + 1) + ",\"params\":{},\"envelope\":{\"attackMs\":60,\"holdMs\":80,\"decayMs\":400,\"curve\":\"exp\"}}"));
                }
                library.Saved.Add(new PackChoice { PackId = 200 + i, Name = "Kombo " + (i + 1).ToString("00"), Content = new JObject { ["schemaVersion"] = 1, ["lanes"] = JArray.Parse("[{\"kind\":\"effects\"}]"), ["items"] = items } });
            }
            TestEditorForm form = G89Form(video, library);
            var sw = Stopwatch.StartNew();
            form.Library.SelectTab(LibraryPanel.TabPacks);
            Pump(() => form.Library.ThumbnailCount(LibraryPanel.TabPacks) >= 51, 30000);
            Console.WriteLine("   51 kartın durağan karesi: " + sw.ElapsedMilliseconds + " ms");
            Check("G89 51 kombo kartının hepsinin karesi geldi", form.Library.ThumbnailCount(LibraryPanel.TabPacks) == 51);
            LibraryCard first = form.Library.CardFor(LibraryPanel.TabPacks, "Kombo 01");
            var host = (ScrollableControl)first.Parent;
            var steps = new List<double>();
            int max = host.VerticalScroll.Maximum - host.VerticalScroll.LargeChange;
            for (int i = 0; i <= 60; i++)
            {
                sw.Restart();
                host.AutoScrollPosition = new Point(0, max * i / 60);
                form.Library.Refresh();
                Application.DoEvents();
                steps.Add(sw.Elapsed.TotalMilliseconds);
            }
            steps.Sort();
            Console.WriteLine("   kaydırma adımı: ortanca " + Inv(steps[30]) + " ms, %95 " + Inv(steps[57]) + " ms, en uzun " + Inv(steps[60]) + " ms");
            Check("G89 50 komboyla kaydırma takılmıyor (%95 ≤ 50 ms): " + Inv(steps[57]) + " ms", steps[57] <= 50);
            host.AutoScrollPosition = Point.Empty;
            // 8 kartın üstünden geçilince bellekte en çok 6 döngü kalır
            for (int i = 1; i <= 8; i++)
            {
                LibraryCard c = form.Library.CardFor(LibraryPanel.TabPacks, "Kombo " + i.ToString("00"));
                c.SimulateHover(true);
                Pump(() => c.HasLoop && c.ShownFrameIndex >= 5, 4000);
                c.SimulateHover(false);
            }
            int loops = Enumerable.Range(1, 50).Count(i => form.Library.CardFor(LibraryPanel.TabPacks, "Kombo " + i.ToString("00")).HasLoop);
            Check("G89 bellekte en çok 6 kombo döngüsü kalır: " + loops, loops > 0 && loops <= 6);
            foreach (var size in new[] { new Size(1280, 720), new Size(1920, 1080) })
                foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    UiTheme.SetTheme(theme);
                    form.ClientSize = size;
                    Pump(() => false, 700);
                    T2bShot(form, "g89_izgara_" + (theme == ThemeKind.Dark ? "koyu_" : "acik_") + size.Height + ".png");
                }
            UiTheme.SetTheme(ThemeKind.Dark);
            G89Close(form);
        }

        private static void G89English(Media video, ComboLibrary library)
        {
            UiText.SetLanguage(UiLanguage.English);
            try
            {
                TestEditorForm form = G89Form(video, library);
                Execute(form, "addEffect", JObject.Parse("{\"effect\":\"flash\",\"startMs\":500}"));
                Execute(form, "addEffect", JObject.Parse("{\"effect\":\"shake\",\"startMs\":500}"));
                Execute(form, "addText", JObject.Parse("{\"text\":\"HIT\",\"startMs\":500,\"durationMs\":800}"));
                string clip = form.Session.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
                form.Library.SelectTab(LibraryPanel.TabPacks);
                Pump(() => false, 600);
                T2bShot(form, "g89_editor_en.png");
                form.Timeline.SelectByIds(new[] { "fx_1", "fx_2", "tx_1", clip });
                T2bModal<ComboSaveDialog>(() => form.SaveSelectionAsCombo(), dlg =>
                {
                    Pump(() => dlg.Preview.FrameCount >= 20, 5000);
                    List<string> turkish = G83All(dlg).Where(c => c.Visible && c.Text.IndexOfAny("çğıöşüÇĞİÖŞÜ".ToCharArray()) >= 0).Select(c => c.Text).ToList();
                    Check("G89 İngilizce pencere: Türkçe harf yok, kesilen yazı yok", turkish.Count == 0 && T2bClipped(dlg).Count == 0, string.Join("|", turkish.Concat(T2bClipped(dlg))));
                    T2bShot(dlg, "g89_kaydet_en.png");
                });
                G89Close(form);
            }
            finally { UiText.SetLanguage(UiLanguage.Turkish); }
        }
    }
}
