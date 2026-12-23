using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G81: "Göster" her denetçide (efekt, üretici, geçiş, klip, yazı), favoriler, katlanan kategoriler ve küçük arayüz düzeltmeleri.
    /// Düğmelere pencereye gerçek fare iletisiyle tıklanır. Ayar dosyası geçici klasöre yönlendirilir (gerçek kullanıcı ayarına dokunulmaz).
    /// </summary>
    internal static partial class Program
    {
        private static void RunG81Tests(Media unused)
        {
            Section("G81) Göster her yerde, favoriler, katlanan kategoriler, küçük düzeltmeler");
            string settings = Path.Combine(_dir, "settings_g81.json");
            if (File.Exists(settings)) File.Delete(settings);
            MyProject.UI.Settings.UserSettings.PathOverride = settings;
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            try
            {
                Media video = MakeMedia("g81", "testsrc2=size=640x360:rate=30:duration=8", false);
                TestEditorForm form = G79NewForm(video, Effects);
                G81SweepClip(form);
                G81SweepTransition(form);
                G81SweepGenerator(form);
                G81SweepText(form);
                G81Favorites(form);
                G81Collapse(form);
                G81KeyTips(form);
                G81Duplicate(form);
                G81TimelineBar(form);
                G81PlayheadStays(form);
                form.Close();
                Application.DoEvents();
                form.Dispose();
            }
            finally
            {
                MyProject.UI.Settings.UserSettings.PathOverride = Path.Combine(_dir, "settings.json");   // Program.Main'in kurduğu değer
                MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            }
        }

        // ---------------------------------------------------------------- B: favoriler

        private static void G81StarClick(LibraryCard card)
        {
            Point p = new Point(card.StarRect.X + card.StarRect.Width / 2, card.StarRect.Y + card.StarRect.Height / 2);
            MouseMsg(card, 0x0200, 0, p.X, p.Y);
            G64Click(card, p.X, p.Y);
            Pump(() => false, 150);
        }

        private static string G81SavedFavorites()
        {
            var arr = MyProject.UI.Settings.UserSettings.PathOverride != null && File.Exists(MyProject.UI.Settings.UserSettings.PathOverride)
                ? JObject.Parse(File.ReadAllText(MyProject.UI.Settings.UserSettings.PathOverride))["favorites"] as JArray : null;
            return arr == null ? "" : string.Join(",", arr.Select(t => (string)t));
        }

        private static void G81Favorites(TestEditorForm form)
        {
            Section("G81-B) Favoriler: ★ gerçek tıkla, en üstte grup, ayar dosyasında kalıcı; silinmiş kod sessizce atlanır");
            LibraryPanel lib = form.Library;
            lib.Attach(Effects, new FakeLibrary());
            lib.SelectTab(LibraryPanel.TabEffects);
            Pump(() => false, 400);
            string first = lib.VisibleTitles("efektler")[0];
            string title = lib.VisibleTitles("efektler")[2];
            LibraryCard card = lib.CardFor("efektler", title);
            int total = lib.VisibleTitles("efektler").Count;
            Check("favori yokken 'Favoriler' başlığı yok, yıldız gizli", !lib.VisibleGroups("efektler").Contains("Favoriler") && !card.Favorite && !card.StarVisible);
            card.SimulateHover(true);
            Check("fare kartın üstünde → yıldız görünür, en az 24 px: " + card.StarRect.Width + "x" + card.StarRect.Height,
                card.StarVisible && card.StarRect.Width >= 24 && card.StarRect.Height >= 24 && card.ClientRectangle.Contains(card.StarRect));
            card.SimulateHover(false);

            long revision = form.Session.Revision;
            G81StarClick(card);
            Check("yıldıza gerçek tık → favori; dosyada '" + G81SavedFavorites() + "'", card.Favorite && G81SavedFavorites() == card.Key);
            Check("'Favoriler' grubu en üstte ve kart orada", lib.VisibleGroups("efektler").First() == "Favoriler" && lib.VisibleTitles("efektler")[0] == title);
            Check("kart taşındı, kopyalanmadı (" + lib.VisibleTitles("efektler").Count + " kart)", lib.VisibleTitles("efektler").Count == total);
            Check("favori kartta yıldız fare olmadan da görünür", card.StarVisible);
            G81Shots(form, "g81_favoriler_efektler");

            MouseMsg(card, 0x0203, MK_LBUTTON_, card.StarRect.X + 12, card.StarRect.Y + 12);
            MouseMsg(card, 0x0202, 0, card.StarRect.X + 12, card.StarRect.Y + 12);
            Pump(() => false, 200);
            Check("bilerek-boz: yıldıza çift tık efekti EKLEMEZ", form.Session.Revision == revision);
            if (!card.Favorite) G81StarClick(card);

            lib.SetSearch("efektler", title);
            Check("aramada favori yine grubunda", lib.VisibleGroups("efektler").SequenceEqual(new[] { "Favoriler" }) && lib.VisibleTitles("efektler").SequenceEqual(new[] { title }));
            lib.SetSearch("efektler", "");

            MyProject.UI.Settings.UserSettings.SaveValue("favorites", new JArray("efektler|yok_boyle_bir_efekt", card.Key));
            lib.Reload();
            Pump(() => false, 300);
            Check("bilerek-boz: yeniden yüklemede favori kalır; silinmiş kod sessizce atlanır",
                lib.VisibleTitles("efektler")[0] == title && lib.VisibleTitles("efektler").Count == total && lib.CardFor("efektler", title).Favorite);

            card = lib.CardFor("efektler", title);
            card.Focus();
            var msg = new Message();
            typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(card, new object[] { msg, Keys.Shift | Keys.F });
            Pump(() => false, 150);
            Check("Shift+F odaktaki kartın favorisini kaldırır; grup kaybolur, sıra eski hâline döner",
                !card.Favorite && !lib.VisibleGroups("efektler").Contains("Favoriler") && lib.VisibleTitles("efektler")[0] == first);

            lib.SelectTab(LibraryPanel.TabPresets);
            Pump(() => false, 400);
            LibraryCard preset = lib.CardFor("presetler", "Sahte Dalga");
            G81StarClick(preset);
            Check("preset kartı favorilendi: 'Favoriler' başlığı", preset.Favorite && lib.VisibleGroups("presetler").First() == "Favoriler");
            G81Shots(form, "g81_favoriler_presetler");

            lib.SelectTab(LibraryPanel.TabPacks);
            Pump(() => false, 300);
            Check("G89'dan beri kombo kartında da yıldız var", lib.CardFor("paketler", lib.VisibleTitles("paketler")[0]).CanFavorite);

            lib.SelectTab(LibraryPanel.TabTransitions);
            Pump(() => lib.Transitions.VisibleCodes.Count > 0, 3000);
            Pump(() => false, 400);
            string code = lib.Transitions.VisibleCodes[3];
            LibraryCard tc = lib.Transitions.CardFor(code);
            G81StarClick(tc);
            Check("geçiş kartı favorilendi ve en üste geçti: " + code,
                tc.Favorite && lib.Transitions.FavoriteCodes.SequenceEqual(new[] { code }) && tc.Top <= lib.Transitions.CardFor(lib.Transitions.VisibleCodes.First(c => c != code)).Top);
            Pump(() => false, 800);
            G81Shots(form, "g81_favoriler_gecisler");
            G81StarClick(tc);
            Check("ikinci tık geri alır", !tc.Favorite && lib.Transitions.FavoriteCodes.Count == 0);
            lib.SelectTab(LibraryPanel.TabEffects);
        }

        // ---------------------------------------------------------------- C: katlanan kategoriler

        private static void G81Key(Control c, Keys key)
        {
            var msg = new Message();
            typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { msg, key });
            Pump(() => false, 120);
        }

        private static void G81Collapse(TestEditorForm form)
        {
            Section("G81-C) Kategori başlıkları katlanır (fare + klavye), durum hatırlanır, aramada hepsi açık");
            MyProject.UI.Settings.UserSettings.SaveValue("favorites", new JArray());
            MyProject.UI.Settings.UserSettings.SaveValue("collapsedCategories", new JArray());
            LibraryPanel lib = form.Library;
            lib.Reload();
            lib.SelectTab(LibraryPanel.TabEffects);
            Pump(() => false, 400);
            List<string> groups = lib.VisibleGroups("efektler").ToList();
            List<string> titles = lib.VisibleTitles("efektler").ToList();
            string group = groups[0];
            CategoryHeader header = lib.HeaderFor("efektler", group);
            Check("başlık açık: '" + header.DisplayText + "'", !header.Collapsed && header.DisplayText.StartsWith("▾", StringComparison.Ordinal));

            G64Click(header, 10, header.Height / 2);
            Pump(() => false, 200);
            List<string> closed = lib.VisibleTitles("efektler").ToList();
            Check("gerçek tık katlar: '" + header.DisplayText + "', " + (titles.Count - closed.Count) + " kart gizlendi",
                header.Collapsed && header.DisplayText.StartsWith("▸", StringComparison.Ordinal) && closed.Count < titles.Count);
            Check("gizlenen kart ekranda görünmüyor", !lib.CardFor("efektler", titles[0]).Visible);
            Check("öteki başlıklar yerinde", lib.VisibleGroups("efektler").SequenceEqual(groups));
            G81Shots(form, "g81_katli_efektler");

            lib.Reload();
            Pump(() => false, 300);
            header = lib.HeaderFor("efektler", group);
            Check("yeniden yüklemede katlı kalır (ayar dosyası)", header.Collapsed && lib.VisibleTitles("efektler").Count == closed.Count);

            lib.SetSearch("efektler", titles[0]);
            Check("aramada katlı grup da açık ve kart görünür", lib.VisibleTitles("efektler").Contains(titles[0]) && !lib.HeaderFor("efektler", group).Collapsed);
            G64Click(lib.HeaderFor("efektler", group), 10, 5);
            Pump(() => false, 150);
            Check("bilerek-boz: aramada tık durumu değiştirmez", !lib.HeaderFor("efektler", group).Collapsed);
            lib.SetSearch("efektler", "");
            Check("arama silinince eski hâl döner", lib.HeaderFor("efektler", group).Collapsed && lib.VisibleTitles("efektler").Count == closed.Count);

            header = lib.HeaderFor("efektler", group);
            header.Focus();
            Check("başlık klavyeyle odaklanabilir", header.Focused && header.TabStop);
            G81Key(header, Keys.Right);
            Check("→ açar, odak başlıkta kalır", !header.Collapsed && header.Focused && lib.VisibleTitles("efektler").Count == titles.Count);
            G81Key(header, Keys.Right);
            Check("bilerek-boz: açıkken → bir şey yapmaz", !header.Collapsed);
            G81Key(header, Keys.Left);
            Check("← katlar", header.Collapsed);
            bool playing = form.Player.IsPlaying;
            G81Key(header, Keys.Space);
            Check("Boşluk açar (oynatmayı başlatmaz)", !header.Collapsed && form.Player.IsPlaying == playing);
            G81Key(header, Keys.Enter);
            Check("Enter katlar", header.Collapsed);
            G81Key(header, Keys.Enter);

            // Geçişler: başlık yalnız favori varken; katlanınca kartları gizler
            lib.SelectTab(LibraryPanel.TabTransitions);
            Pump(() => lib.Transitions.VisibleCodes.Count > 0, 3000);
            Pump(() => false, 300);
            Check("bilerek-boz: geçişlerde favori yokken başlık yok", !lib.Transitions.FavoritesHeader.Visible && !lib.Transitions.RestHeader.Visible);
            int all = lib.Transitions.VisibleCodes.Count;
            G81StarClick(lib.Transitions.CardFor(lib.Transitions.VisibleCodes[1]));
            G64Click(lib.Transitions.RestHeader, 10, 5);
            Pump(() => false, 200);
            Check("'Tüm geçişler' katlanınca yalnız favori görünür", lib.Transitions.VisibleCodes.Count == 1 && lib.Transitions.RestHeader.Collapsed);
            G64Click(lib.Transitions.RestHeader, 10, 5);
            Pump(() => false, 200);
            Check("yeniden açılınca hepsi görünür", lib.Transitions.VisibleCodes.Count == all);
            MyProject.UI.Settings.UserSettings.SaveValue("favorites", new JArray());
            MyProject.UI.Settings.UserSettings.SaveValue("collapsedCategories", new JArray());
            lib.Reload();
            lib.SelectTab(LibraryPanel.TabEffects);
            Pump(() => false, 300);
        }

        // ---------------------------------------------------------------- D1: kapalı ◇ neden kapalı?

        private static bool G81KeyTipShown(EditorForm form)
        {
            return (bool)typeof(EditorForm).GetField("_keyTipShown", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        }

        private static void G81KeyTips(TestEditorForm form)
        {
            Section("G81-D1) Kapalı ◇ düğmesinin ipucu nedenini söyler (gerçek fare iletisi; araç çubuğu ve koşullu ayar satırı)");
            form.Timeline.ClearSelection();
            EditStripButton key = form.KeyframeButton;
            Pump(() => !key.Enabled, 2000);
            var tip = (ToolTip)typeof(EditorForm).GetField("_toolTip", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            Control slot = form.Tools;
            // Durum iletiden HEMEN sonra okunur: gerçek imleç orada olmadığı için Windows birazdan "fare ayrıldı" gönderir
            MouseMsg(slot, 0x0200, 0, key.Left + key.Width / 2, key.Top + key.Height / 2);
            bool keyTip = G81KeyTipShown(form);
            Check("seçim yokken ◇ soluk; üstüne gelince neden görünür: " + tip.GetToolTip(key),
                !key.Enabled && keyTip && tip.GetToolTip(key).StartsWith("Keyframe — kapalı:", StringComparison.Ordinal));
            G81Shots(form, "g81_kapali_keyframe");
            Check("D4: 1280 px'te 'Eğri' düğmesi en az 24 px (" + form.EaseButton.Width + "), ◀◆ ◆▶ ile binmiyor",
                form.ClientSize.Width == 1280 && form.EaseButton.Width >= 24 && form.EaseButton.Visible
                && !form.EaseButton.Bounds.IntersectsWith(key.Bounds) && form.EaseButton.Right <= form.Tools.Width);
            MouseMsg(slot, 0x0200, 0, 0, 0);
            Pump(() => false, 150);
            Check("bilerek-boz: fare çekilince ipucu kapanır", !G81KeyTipShown(form));

            string clip = G80OpenGenerator(form, "gradient");
            ItemInspector ii = form.Inspector;
            G80ClickPill(ii.ScrollHost, ii.ParamPanel.GetChoiceTabs("kind"), 1);
            KeyframeRow row = ii.ParamPanel.GetKeyRow("angleDeg");
            Check("bilerek-boz: kilitli 'Açı' satırında ◇ kapalı", row != null && !row.KeyButton.Enabled);
            if (row != null)
            {
                BringIntoView(ii.ScrollHost, row);
                Pump(() => false, 100);
                MouseMsg(row, 0x0200, 0, row.KeyButton.Left + row.KeyButton.Width / 2, row.KeyButton.Top + row.KeyButton.Height / 2);
                bool rowTip = row.ReasonShown;
                Check("kapalı ◇ üstünde neden gösterilir: " + row.DisabledReason,
                    rowTip && row.DisabledReason.StartsWith("Anahtar eklenemez: ", StringComparison.Ordinal) && row.DisabledReason.Length > 25);
                G81Shots(form, "g81_kapali_keyframe_satir");
                MouseMsg(row, 0x0200, 0, 2, 2);
                Pump(() => false, 150);
                Check("düğmeden ayrılınca kapanır", !row.ReasonShown);
                G80ClickPill(ii.ScrollHost, ii.ParamPanel.GetChoiceTabs("kind"), 0);
                Check("koşul sağlanınca ◇ açılır, neden silinir", row.KeyButton.Enabled && row.DisabledReason == null);
            }
            G80CloseGenerator(form, clip);
        }

        // ---------------------------------------------------------------- D2: çoğaltma keyframe ve maskeyi de kopyalar

        private static void G81Duplicate(TestEditorForm form)
        {
            Section("G81-D2) Efekt çoğaltınca (Ctrl+D) keyframe ve maske de kopyalanır");
            string fx = G70Add(form, "shake", new JObject { ["startMs"] = 500, ["durationMs"] = 1000 });
            G79Run(form, "setKeyframe", new JObject { ["id"] = fx, ["path"] = "intensity", ["tMs"] = 0, ["v"] = 0.3 });
            G79Run(form, "setKeyframe", new JObject { ["id"] = fx, ["path"] = "intensity", ["tMs"] = 400, ["v"] = 1.4 });
            G79Run(form, "setMask", new JObject { ["id"] = fx, ["mask"] = G79Mask() });
            form.Timeline.SelectById(fx);
            Pump(() => false, 200);
            List<string> before = form.Session.Document.EffectsTrack.Items.Select(i => i.Id).ToList();
            InvokeCmdKey(form, Keys.Control | Keys.D);
            Pump(() => false, 200);
            EffectItem copy = form.Session.Document.EffectsTrack.Items.FirstOrDefault(i => !before.Contains(i.Id));
            EffectItem source = form.Session.Document.FindItem(fx);
            Check("Ctrl+D kopyası: 2 keyframe aynı ve maske var",
                copy != null && copy.Mask != null && copy.Mask.Shape == source.Mask.Shape && copy.Animations.ContainsKey("intensity")
                && copy.Animations["intensity"].Select(k => k.TMs + "/" + k.V).SequenceEqual(source.Animations["intensity"].Select(k => k.TMs + "/" + k.V)));
            if (copy != null) G70Remove(form, copy.Id);
            G70Remove(form, fx);
        }

        // ---------------------------------------------------------------- D3: açık temada zaman çizgisinin altı

        private static void G81TimelineBar(TestEditorForm form)
        {
            Section("G81-D3) Tema değişince zaman çizgisinin alt satırı da değişir (açık temada koyu şerit kalmaz)");
            Control bar = form.Timeline.BarRow;
            foreach (var theme in new[] { MyProject.UI.ThemeKind.Light, MyProject.UI.ThemeKind.Dark })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Pump(() => false, 400);
                Color ruler = MyProject.UI.UiTheme.TimelineRuler;
                using (var bmp = new Bitmap(bar.Width, bar.Height))
                {
                    bar.DrawToBitmap(bmp, new Rectangle(Point.Empty, bar.Size));
                    Color left = bmp.GetPixel(2, 1), right = bmp.GetPixel(bmp.Width - 2, 1);
                    Check(theme + ": alt satırın iki ucu cetvel renginde (" + left.Name + ", " + right.Name + ")",
                        left.ToArgb() == ruler.ToArgb() && right.ToArgb() == ruler.ToArgb() && bar.BackColor.ToArgb() == ruler.ToArgb());
                }
            }
        }

        // ---------------------------------------------------------------- D5: oynatma kafası kendiliğinden 0'a atlamaz

        private static void G81PlayheadStays(TestEditorForm form)
        {
            Section("G81-D5) Birleştirici yoldan basit yola dönerken (maske kaldır, geri al) kafa yerinde kalır");
            string fx = G70Add(form, "shake", new JObject { ["startMs"] = 0, ["durationMs"] = 3000 });
            form.Timeline.ClearSelection();
            G79Run(form, "setMask", new JObject { ["id"] = fx, ["mask"] = G79Mask() });
            G70Seek(form, 45);
            G79Run(form, "setMask", new JObject { ["id"] = fx, ["mask"] = null });
            Pump(() => false, 700);
            Check("maske kaldırıldı: kare 45'te kaldı (" + form.Player.CurrentFrame + ", " + form.Transport.PlayheadMs + " ms)",
                form.Player.CurrentFrame == 45 && Math.Abs(form.Transport.PlayheadMs - 1500) <= 40);
            G70Undo(form);
            Pump(() => false, 500);
            form.Session.Redo();
            Pump(() => false, 700);
            Check("geri al + yinele sonrası da 45 (" + form.Player.CurrentFrame + ")", form.Player.CurrentFrame == 45);
            G70Remove(form, fx);
            Pump(() => false, 300);
        }

        /// <summary>Pencerenin koyu ve açık tema görüntüsü: %TEMP%\EditorUiSandbox\&lt;ad&gt;_dark.png / _light.png.</summary>
        private static void G81Shots(TestEditorForm form, string name)
        {
            foreach (var theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                ForceForeground(form);
                Pump(() => false, 350);
                SandboxShared.ScreenCapture.Capture(form, Path.Combine(_dir, name + (theme == MyProject.UI.ThemeKind.Dark ? "_dark" : "_light") + ".png"), Application.DoEvents);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Pump(() => false, 200);
        }

        // ---------------------------------------------------------------- A: "Göster"

        /// <summary>
        /// Ortak "Göster" denetimi: gerçek tık başlatır, satırda değer gezer, oynatıcıya kopya gider, belge/geri al değişmez,
        /// ikinci tık durdurur ve satır eski hâline döner. Başlatılmış süpürmeyi bitirir.
        /// </summary>
        private static void G81CheckSweep(TestEditorForm form, Panel scroll, IconButton button, ScrubSlider slider, string what)
        {
            ParamSweep sweep = form.Inspector.Sweep;
            Check(what + ": Göster düğmesi var, açık ve ipucu 'Göster…'",
                button != null && button.Enabled && button.ToolTipText.StartsWith("Göster", StringComparison.Ordinal));
            if (button == null || !button.Enabled) return;

            string json = form.Session.Snapshot().ToJson();
            long revision = form.Session.Revision;
            int history = form.Session.HistoryPosition;
            double value = slider.Value;

            G70Click(scroll, button);
            Check(what + ": gerçek tık → süpürme başladı, düğme ■ ve Checked", sweep.IsRunning && button.Glyph == IconGlyphs.Stop && button.Checked);
            double lo = double.MaxValue, hi = double.MinValue;
            Pump(() =>
            {
                double v = slider.PreviewValue;
                if (!double.IsNaN(v)) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                return false;
            }, 1500);
            Check(what + ": değer geziyor (" + Inv(lo) + " … " + Inv(hi) + "), oynatıcıya kopya gitti (" + sweep.DocumentsSent + ")",
                hi - lo > 0 && sweep.DocumentsSent >= 10);
            Check(what + ": bilerek-boz: sürerken belge, sürüm ve geri al DEĞİŞMEDİ",
                form.Session.Snapshot().ToJson() == json && form.Session.Revision == revision && form.Session.HistoryPosition == history && slider.Value == value);

            G70Click(scroll, button);
            Check(what + ": ikinci tık durdurur, satır eski hâline döner",
                !sweep.IsRunning && button.Glyph == IconGlyphs.Sweep && !button.Checked && double.IsNaN(slider.PreviewValue) && slider.Value == value);
        }

        /// <summary>
        /// Oynatıcının son karesi (BGRA kopyası). Süpürme sürerken her tikte belge yenilenir ve çizim bitene kadar kare "yok" görünür:
        /// çizilmiş kare yakalanana kadar (en çok 3 sn) beklenir.
        /// </summary>
        private static byte[] G81Frame(EditorForm form)
        {
            byte[] frame = null;
            Pump(() =>
            {
                long n;
                var buffer = new byte[form.Player.Width * form.Player.Height * 4];
                if (form.Player.TryCopyLatestFrame(buffer, out n)) frame = buffer;
                return frame != null;
            }, 3000);
            return frame;
        }

        private static void G81SweepClip(TestEditorForm form)
        {
            Section("G81-A1) Klip denetçisi: Göster (ölçek), Esc, seçim değişimi, oynatma, kafanın başa atlamaması");
            EditorSession s = form.Session;
            string clip = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            form.Tabs.SelectedIndex = 0;
            form.Timeline.SelectById(clip);
            LayerInspector li = form.LayerInspector;
            Pump(() => li.Visible && li.ItemId == clip, 3000);
            Pump(() => false, 150);
            G70Seek(form, 45);

            IconButton button = li.SweepButton("transform.scale");
            G81CheckSweep(form, li.ScrollHost, button, li.Field("transform.scale"), "klip ölçeği");
            BringIntoView(li.ScrollHost, button);
            G81Shots(form, "g81_goster_klip");
            Check("bilerek-boz: ses ve hız satırlarında Göster yok", li.SweepButton("volume") == null && li.SweepButton("speed") == null);
            Check("süpürme bitince kafa 1,5 sn'de kaldı (başa atlamadı): " + form.Transport.PlayheadMs, Math.Abs(form.Transport.PlayheadMs - 1500) <= 40);

            byte[] before = G81Frame(form);
            ParamSweep sweep = form.Inspector.Sweep;
            double clock = 0;
            sweep.ClockOverride = () => clock;
            clock = 0;
            G70Click(li.ScrollHost, button);   // t = 0 → ölçek %50
            Pump(() => false, 500);
            byte[] small = G81Frame(form);
            Check("ölçek %50'de önizleme değişti (kare " + (before != null) + "/" + (small != null) + ")", before != null && small != null && !before.SequenceEqual(small));
            InvokeCmdKey(form, Keys.Escape);
            Pump(() => !sweep.IsRunning, 1000);
            Pump(() => false, 500);
            byte[] after = G81Frame(form);
            Check("Esc durdurur; önizleme eski kareye döner", !sweep.IsRunning && after != null && before.SequenceEqual(after));
            Check("kafa yine 1,5 sn (oynatıcı basit yola dönerken 0'a atlamadı): " + form.Transport.PlayheadMs, Math.Abs(form.Transport.PlayheadMs - 1500) <= 40);
            sweep.ClockOverride = null;

            G70Click(li.ScrollHost, button);
            Check("yeniden başladı", sweep.IsRunning);
            form.Timeline.ClearSelection();
            Pump(() => false, 150);
            Check("seçim değişimi durdurur", !sweep.IsRunning);

            form.Timeline.SelectById(clip);
            Pump(() => li.Visible && li.ItemId == clip, 3000);
            Pump(() => false, 150);
            G70Click(li.ScrollHost, button);
            Check("yeniden başladı (2)", sweep.IsRunning);
            form.Transport.HandleKey(Keys.Space);   // boşluk tuşunun yolu
            Pump(() => form.Player.IsPlaying, 3000);
            Check("oynatma başlayınca durur", !sweep.IsRunning && form.Player.IsPlaying && double.IsNaN(li.Field("transform.scale").PreviewValue));
            form.Player.Pause();
            Pump(() => !form.Player.IsPlaying, 3000);

            G70Click(li.ScrollHost, button);
            form.Player.Play();   // düğme dışı yoldan oynatma: zamanlayıcı yakalar
            Pump(() => !sweep.IsRunning, 2000);
            Check("başka yoldan başlayan oynatma da durdurur", !sweep.IsRunning);
            form.Player.Pause();
            Pump(() => !form.Player.IsPlaying, 3000);
            G70Seek(form, 45);
        }

        private static void G81SweepTransition(TestEditorForm form)
        {
            Section("G81-A2) Geçiş denetçisi: Göster; kafa geçişin dışındaysa ortasına gider ve geri döner");
            EditorSession s = form.Session;
            string clip = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips[0].Id;
            G79Run(form, "splitAt", new JObject { ["id"] = clip, ["atMs"] = 4000 });
            var clips = s.Document.Tracks.First(t => t.Kind == ProjectDocument.VideoKind).Clips.OrderBy(c => c.StartMs).ToList();
            // Bölünen iki parça aynı kaynağın aynı anlarını gösterir: ikinciyi aynala ki geçişte iki görüntü farklı olsun
            G79Run(form, "setTransform", new JObject { ["id"] = clips[1].Id, ["flipH"] = true });
            G79Run(form, "addTransition", new JObject { ["fromClip"] = clips[0].Id, ["toClip"] = clips[1].Id, ["transition"] = "circle", ["durationMs"] = 1000 });
            string tr = s.Document.Tracks.SelectMany(t => t.Transitions).First().Id;
            form.Tabs.SelectedIndex = 0;
            form.Timeline.SelectById(tr);
            var ti = form.TransitionInspectorForTest;
            Pump(() => ti.Visible && ti.ItemId == tr, 3000);
            Pump(() => false, 150);
            G70Seek(form, 30);   // 1000 ms: geçişin (3500–4500) dışında

            IconButton button = ti.Params.GetSweepButton("cx");
            ScrubSlider slider = ti.Params.GetNumeric("cx");
            Check("geçiş parametresinde Göster var", button != null && button.Enabled);
            if (button != null)
            {
                G70Click(null, button);
                Pump(() => Math.Abs(form.Transport.PlayheadMs - 4000) <= 40, 3000);
                Check("kafa geçişin ortasına gitti: " + form.Transport.PlayheadMs, Math.Abs(form.Transport.PlayheadMs - 4000) <= 40);
                byte[] a = G81Frame(form);
                Pump(() => false, 700);
                byte[] b = G81Frame(form);
                Check("önizleme geçiş parametresiyle değişiyor (kare " + (a != null) + "/" + (b != null) + ")", a != null && b != null && !a.SequenceEqual(b));
                G70Click(null, button);
                Pump(() => Math.Abs(form.Transport.PlayheadMs - 1000) <= 40, 3000);
                Check("durunca kafa eski yerine döndü: " + form.Transport.PlayheadMs, Math.Abs(form.Transport.PlayheadMs - 1000) <= 40);
                G81CheckSweep(form, null, button, slider, "geçiş (daire merkezi)");
            }
            G79Run(form, "removeTransition", new JObject { ["id"] = tr });
            G70Seek(form, 45);
        }

        private static void G81SweepGenerator(TestEditorForm form)
        {
            Section("G81-A3) Üretici ayarları: Göster; kafa klibin dışındaysa klibin ortasına gider");
            EditorSession s = form.Session;
            CommandResult r = s.Execute("addGenerator", new JObject { ["generator"] = GeneratorLibrary.Codes[0], ["startMs"] = 5000, ["durationMs"] = 2000 });
            Check("üretici klip eklendi", r.Ok);
            if (!r.Ok) return;
            string clip = r.CreatedIds[0];
            string fx = s.Document.FindClip(clip).Generator.Id;
            form.Timeline.SelectById(clip);
            LayerInspector li = form.LayerInspector;
            Pump(() => li.Visible && li.ItemId == clip, 3000);
            Pump(() => false, 150);
            G70Click(li.ScrollHost, li.GeneratorSettingsButton);
            ItemInspector ii = form.Inspector;
            Pump(() => ii.Visible && ii.ItemId == fx, 3000);
            Pump(() => false, 200);
            G70Seek(form, 30);   // 1000 ms: üretici klibinin (5000–7000) dışında

            string name = ii.ParamPanel.FloatParamNames.FirstOrDefault(n => ii.ParamPanel.GetSweepButton(n) != null && ii.ParamPanel.GetSweepButton(n).Enabled);
            Check("üreticide Göster'i açık bir parametre var: " + name, name != null);
            if (name != null)
            {
                IconButton button = ii.ParamPanel.GetSweepButton(name);
                G70Click(ii.ScrollHost, button);
                Pump(() => Math.Abs(form.Transport.PlayheadMs - 6000) <= 40, 3000);
                Check("kafa üretici klibinin ortasına gitti (eskiden 0 sn'ye gidiyordu): " + form.Transport.PlayheadMs, Math.Abs(form.Transport.PlayheadMs - 6000) <= 40);
                G70Click(ii.ScrollHost, button);
                Pump(() => Math.Abs(form.Transport.PlayheadMs - 1000) <= 40, 3000);
                Check("durunca kafa geri döndü", Math.Abs(form.Transport.PlayheadMs - 1000) <= 40);
                G81CheckSweep(form, ii.ScrollHost, button, ii.ParamPanel.GetNumeric(name), "üretici " + name);
            }
            G79Run(form, "removeItem", new JObject { ["id"] = clip });
            form.Timeline.ClearSelection();
            G70Seek(form, 45);
        }

        private static void G81SweepText(TestEditorForm form)
        {
            Section("G81-A4) Yazı denetçisi: boyut / konum / döndürmede Göster; koşulu olmayan satırda düğme kapalı");
            EditorSession s = form.Session;
            CommandResult r = s.Execute("addText", new JObject { ["text"] = "GÖSTER", ["startMs"] = 1000, ["durationMs"] = 2000 });
            Check("yazı eklendi", r.Ok);
            if (!r.Ok) return;
            string tx = r.CreatedIds[0];
            form.Tabs.SelectedIndex = 0;
            form.Timeline.SelectById(tx);
            TextInspector ti = form.TextInspector;
            Pump(() => ti.Visible && ti.ItemId == tx, 3000);
            Pump(() => false, 200);
            G70Seek(form, 45);

            G81CheckSweep(form, ti.ScrollHost, ti.SweepButton(ti.SizeBox), ti.SizeBox, "yazı boyutu");
            BringIntoView(ti.ScrollHost, ti.SweepButton(ti.SizeBox));
            G81Shots(form, "g81_goster_yazi");
            G81CheckSweep(form, ti.ScrollHost, ti.SweepButton(ti.XBox), ti.XBox, "yazı yatay konumu");
            G81CheckSweep(form, ti.ScrollHost, ti.SweepButton(ti.RotationBox), ti.RotationBox, "yazı döndürme");
            Check("bilerek-boz: kelime zamanı yokken 'Vurgu büyüklüğü' Göster'i kapalı", !ti.SweepButton(ti.HighlightScaleBox).Enabled);
            Check("bilerek-boz: giriş animasyonu yokken 'Giriş süresi' Göster'i kapalı", !ti.SweepButton(ti.InMsBox).Enabled);
            G79Run(form, "removeItem", new JObject { ["id"] = tx });
            form.Timeline.ClearSelection();
        }
    }
}
