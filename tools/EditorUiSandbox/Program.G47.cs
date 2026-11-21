using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Engine;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using MyProject.UI.Effects;
using MyProject.UI.Library;
using MyProject.Video;

namespace EditorUiSandbox
{
    /// <summary>
    /// G47: Kütüphanem — ana menü düğmesi (gerçek fare mesajı) → tek pencere, 4 sekme (Efektler · Ayarlar · Kombolar · Geçişler), ortak arama,
    /// "Editörde kullan" (açık editöre ekler; editör yok / video yok durumları), arayüzde "Paket" kelimesi yok (derlenmiş UI içindeki
    /// kullanıcı metinlerinin taraması), editör sol panelinde 4 sekmenin 1280 px'te kırpılmaması. Gerçek veritabanı (test kullanıcısı, silinir).
    /// Tıklamalar WM_LBUTTONDOWN/UP gerçek fare mesajıdır (G35/G38 yöntemi; ekran kilitli olsa da çalışır).
    /// Ekran görüntüleri screen_g47_*.png (+ %TEMP%\G47_png).
    /// </summary>
    internal static partial class Program
    {
        private const string G47Email = "editorui.sandbox.g47@example.com";

        private static int G47EnsureUser()
        {
            object id = DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", G47Email) });
            if (id != null) return Convert.ToInt32(id);
            object roleId = DbConnectionFactory.ExecuteScalar("SELECT RoleId FROM Roles WHERE RoleName = @R;", new[] { new SqlParameter("@R", "User") });
            DbConnectionFactory.ExecuteNonQuery(@"
                INSERT INTO Users (Email, FirstName, LastName, BirthDate, PasswordHash, PasswordSalt, PasswordIterations, RoleId, IsActive, MustChangePassword, CreatedAt)
                VALUES (@Email, 'G47', 'Sandbox', NULL, @Hash, @Salt, 100000, @RoleId, 0, 1, SYSDATETIME());",
                new[] {
                    new SqlParameter("@Email", G47Email),
                    new SqlParameter("@Hash", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@Salt", Convert.ToBase64String(Guid.NewGuid().ToByteArray())),
                    new SqlParameter("@RoleId", Convert.ToInt32(roleId))
                });
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT UserId FROM Users WHERE Email = @Email;", new[] { new SqlParameter("@Email", G47Email) }));
        }

        private static void G47Cleanup(int uid)
        {
            string[] sql =
            {
                "DELETE FROM PackItems WHERE PackId IN (SELECT PackId FROM Packs WHERE UserId = @U);",
                "DELETE FROM Packs WHERE UserId = @U;",
                "DELETE FROM EffectPresets WHERE UserId = @U;",
                "DELETE FROM EffectDefinitions WHERE UserId = @U;"
            };
            foreach (string q in sql) DbConnectionFactory.ExecuteNonQuery(q, new[] { new SqlParameter("@U", uid) });
        }

        /// <summary>Gerçek fare: kontrolün tutamacına hareket + sol düğme bas/bırak mesajı (istemci koordinatı).</summary>
        private static void G47Click(Control c, Point clientPoint)
        {
            SendMessage(c.Handle, 0x0200, IntPtr.Zero, G53Lp(clientPoint));
            SendMessage(c.Handle, 0x0201, (IntPtr)1, G53Lp(clientPoint));
            SendMessage(c.Handle, 0x0202, IntPtr.Zero, G53Lp(clientPoint));
            Application.DoEvents();
        }

        private static Point G47Center(Control c) { return new Point(c.Width / 2, c.Height / 2); }

        // ---------------------------------------------------------------- "Paket" kelimesi taraması (derlenmiş IL içindeki metin sabitleri)

        /// <summary>MyProject.UI.dll içindeki bütün ldstr metin sabitleri (kullanıcıya görünebilecek her metin).</summary>
        private static List<string> G47UiStrings()
        {
            var table = new Dictionary<ushort, OpCode>();
            foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var oc = (OpCode)f.GetValue(null);
                table[(ushort)oc.Value] = oc;
            }
            Assembly asm = typeof(UiTerms).Assembly;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }

            var found = new List<string>();
            BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (Type t in types)
            {
                var methods = new List<MethodBase>();
                methods.AddRange(t.GetMethods(all));
                methods.AddRange(t.GetConstructors(all));
                foreach (MethodBase m in methods)
                {
                    MethodBody body;
                    try { body = m.GetMethodBody(); } catch (Exception) { continue; }
                    byte[] il = body == null ? null : body.GetILAsByteArray();
                    if (il == null) continue;
                    int i = 0;
                    while (i < il.Length)
                    {
                        ushort code = il[i++];
                        if (code == 0xFE && i < il.Length) code = (ushort)(0xFE00 | il[i++]);
                        OpCode oc;
                        if (!table.TryGetValue(code, out oc)) break;
                        switch (oc.OperandType)
                        {
                            case OperandType.InlineNone: break;
                            case OperandType.ShortInlineBrTarget:
                            case OperandType.ShortInlineI:
                            case OperandType.ShortInlineVar: i += 1; break;
                            case OperandType.InlineVar: i += 2; break;
                            case OperandType.InlineI8:
                            case OperandType.InlineR: i += 8; break;
                            case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                            case OperandType.InlineString:
                                int token = BitConverter.ToInt32(il, i);
                                i += 4;
                                try { found.Add(m.Module.ResolveString(token)); } catch (Exception) { }
                                break;
                            default: i += 4; break;
                        }
                    }
                }
            }
            return found;
        }

        /// <summary>"Kullanıcıya görünen metin"de 'paket' var mı? Anahtar/tanımlayıcı gibi (boşluksuz, küçük harf) sabitler sayılmaz (ör. sekme anahtarı "paketler").</summary>
        private static bool G47LooksLikeUserPackText(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.IndexOf("paket", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return !Regex.IsMatch(s, "^[a-z0-9_|/.-]+$");
        }

        // ---------------------------------------------------------------- Testler

        private static void RunG47Tests(Media video)
        {
            Section("G47) Kütüphanem: tek pencere, sekmeler, Kombo adı, Editörde kullan");
            try { DbConnectionFactory.ExecuteScalar("SELECT 1;"); }
            catch (Exception ex) { Console.WriteLine("  KALDI  veritabanına bağlanılamadı: " + ex.Message); _failed++; return; }

            int uid = G47EnsureUser();
            G47Cleanup(uid);
            CurrentSession.Start(uid, G47Email, "G47", "Sandbox", "User");
            var pngDir = Path.Combine(Path.GetTempPath(), "G47_png");
            Directory.CreateDirectory(pngDir);
            KutuphanemForm kut = null;
            UserMainForm main = null;
            EditorForm editor = null;
            try
            {
                // ---- Hazırlık: 1 kullanıcı efekti, 2 ayar (preset), 1 kombo (2 öğe)
                var effectSvc = new EffectLibraryService();
                var saved = effectSvc.SaveUserEffect(null, EffectTemplates.NewEffectText(new string[0]));
                Check("(hazırlık) kullanıcı efekti kaydedildi: " + saved.Message, saved.Success);
                int shakeId = effectSvc.GetEffects().First(e => e.UserId == null && e.Code == "shake").EffectDefinitionId;
                var presetSvc = new EffectPresetService();
                var pa = presetSvc.SavePreset(new EffectPreset { Name = "G47 Ayar A", EffectDefinitionId = shakeId, ParamValuesJson = "{\"schemaVersion\":1}" });
                var pb = presetSvc.SavePreset(new EffectPreset { Name = "G47 Ayar B", EffectDefinitionId = shakeId, ParamValuesJson = "{\"schemaVersion\":1}" });
                var pack = new PackService().SavePack(new Pack { Name = "G47 Kombo" }, new List<PackItem>
                {
                    new PackItem { EffectPresetId = pa.Data.EffectPresetId, OffsetMs = 0 },
                    new PackItem { EffectPresetId = pb.Data.EffectPresetId, OffsetMs = 300 }
                });
                Check("(hazırlık) 2 ayar + 1 kombo kaydedildi", pa.Success && pb.Success && pack.Success, pa.Message + " " + pb.Message + " " + pack.Message);
                MyProject.UI.Editor.EditorEffectSource.ReloadUserEffects();

                // ---- 1) Ana menü: "Kütüphanem" düğmesi (Projelerim'in yanında), eski düğmeler yerinde, gerçek fare ile açılır
                main = new UserMainForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
                main.Show();
                Application.DoEvents();
                var buttons = main.Controls.OfType<RoundButton>().OrderBy(b => b.Top).ToList();
                List<string> texts = buttons.Select(b => b.Text).ToList();
                Check("ana menü düğmeleri: " + string.Join(" | ", texts),
                    texts.Contains("Kütüphanem") && texts.Contains("Projelerim") && texts.Contains("Efektlerim") && texts.Contains("Presetlerim") && texts.Contains(UiTerms.MyCombos) && texts.Contains("Video Editörü"));
                Check("'Kütüphanem' düğmesi 'Projelerim'in hemen altında", texts.IndexOf("Kütüphanem") == texts.IndexOf("Projelerim") + 1);
                Check("bilerek-boz: ana menüde 'Paket' geçen düğme yok (eski 'Paketlerim' kalmadı)", !texts.Any(t => t.IndexOf("Paket", StringComparison.OrdinalIgnoreCase) >= 0));
                RoundButton libButton = buttons.First(b => b.Text == "Kütüphanem");
                G47Click(libButton, G47Center(libButton));
                kut = KutuphanemForm.Current;
                Check("'Kütüphanem'e gerçek fare tıkı → pencere açıldı", kut != null && kut.Visible && kut.Text == "Kütüphanem");
                if (kut == null) return;
                kut.Location = new Point(-32000, -32000);
                G47Click(libButton, G47Center(libButton));
                Check("ikinci tık yeni pencere açmaz (tek örnek)", ReferenceEquals(KutuphanemForm.Current, kut) && Application.OpenForms.OfType<KutuphanemForm>().Count() == 1);

                // ---- 2) Sekmeler ve içerik
                Check("4 sekme yazılı: " + string.Join(" · ", kut.TabTitles),
                    kut.TabTitles.SequenceEqual(new[] { "Efektler", "Ayarlar", "Kombolar", "Geçişler" }) && kut.HasTransitionsTab);
                Check("bilerek-boz: sekme başlıklarında 'Paket' yok", !kut.TabTitles.Any(t => t.IndexOf("paket", StringComparison.OrdinalIgnoreCase) >= 0));
                Pump(() => kut.EffectsView.RowCount >= 1, 5000);
                Check("Efektler sekmesi: kullanıcı efekti listede (1 satır)", kut.CurrentKey == "efektler" && kut.EffectsView.Visible && kut.EffectsView.RowCount == 1);

                kut.SearchBox.Text = "benim";   // gerçek yazma yolu: bekleme süresinden sonra süzülür
                Pump(() => false, 600);
                Check("arama 'benim' → efekt bulundu", kut.EffectsView.RowCount == 1);
                kut.SearchBox.Text = "yok_boyle_bir_sey";
                Pump(() => kut.EffectsView.RowCount == 0, 3000);
                Check("bilerek-boz: eşleşmeyen arama listeyi boşaltır (0 satır)", kut.EffectsView.RowCount == 0);
                kut.SetSearch("");
                Check("arama temizlenince efekt geri geldi", kut.EffectsView.RowCount == 1);

                // gerçek fare ile Ayarlar sekmesi
                var sw = Stopwatch.StartNew();
                Rectangle pill = kut.Tabs.PillRect(1);
                G47Click(kut.Tabs, new Point(pill.X + pill.Width / 2, pill.Y + pill.Height / 2));
                long switchMs = sw.ElapsedMilliseconds;
                Pump(() => kut.PresetsView.RowCount >= 2, 5000);
                Check("Ayarlar sekmesine gerçek fare tıkı (" + switchMs + " ms): 2 ayar kartı, Efektler gizlendi",
                    kut.CurrentKey == "ayarlar" && kut.PresetsView.Visible && !kut.EffectsView.Visible && kut.PresetsView.RowCount == 2);
                kut.SetSearch("ayar b");
                Check("arama 'ayar b' Ayarlar sekmesini süzdü (1 kart)", kut.PresetsView.RowCount == 1);
                kut.SetSearch("");

                pill = kut.Tabs.PillRect(2);
                G47Click(kut.Tabs, new Point(pill.X + pill.Width / 2, pill.Y + pill.Height / 2));
                Pump(() => kut.CombosView.RowCount >= 1, 5000);
                Check("Kombolar sekmesi: 1 kombo, öğe tablosu seçince dolar, CRUD düğmeleri yerinde",
                    kut.CurrentKey == "kombolar" && kut.CombosView.Visible && kut.CombosView.RowCount == 1 && kut.CombosView.ExportButton != null && kut.CombosView.ImportButton != null);
                kut.CombosView.SelectById(pack.Data.PackId);
                Check("seçilen kombonun 2 öğesi gösterilir", kut.CombosView.DetailRowCount == 2);

                pill = kut.Tabs.PillRect(3);
                G47Click(kut.Tabs, new Point(pill.X + pill.Width / 2, pill.Y + pill.Height / 2));
                Pump(() => kut.TransitionsView.ThumbnailCount > 0, 15000);
                Check("Geçişler sekmesi: salt okunur kartlar (" + kut.TransitionsView.VisibleCodes.Count + " geçiş), 'Editörde kullan' düğmesi gizli",
                    kut.CurrentKey == "gecisler" && kut.TransitionsView.Visible && kut.TransitionsView.VisibleCodes.Count == TransitionLibrary.Codes.Count && !kut.UseButton.Visible);
                kut.SetSearch("");

                // ---- 3) Editörde kullan
                string videoPath = video.Path;
                editor = new TestEditorForm(EditorEffectSource.Create(), new BllEditorLibrary()) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
                DialogsOf(editor);
                editor.Show();
                var open = editor.OpenVideoAsync(videoPath);
                Pump(() => open.IsCompleted, 30000);
                Pump(() => editor.Session.Document.Media != null, 5000);
                EditorForm theEditor = editor;
                kut.FindEditor = () => theEditor;
                int n0 = editor.Session.Document.EffectsTrack.Items.Count;

                kut.SelectTab("efektler");
                kut.SetSearch("yok_boyle_bir_sey");
                Check("hazırlık: seçilecek efekt yok", kut.EffectsView.SelectedEffectRef == null);
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                Check("seçim yokken 'Editörde kullan' → uyarı, belge değişmedi (" + kut.StatusText + ")",
                    kut.StatusText.Contains("Önce listeden bir efekt seçin") && editor.Session.Document.EffectsTrack.Items.Count == n0);
                kut.SetSearch("");
                kut.EffectsView.SelectById(saved.Data.EffectDefinitionId);
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                var items = editor.Session.Document.EffectsTrack.Items;
                Check("Efektler: 'Editörde kullan' → editörde yeni öğe user/" + saved.Data.Code + " (" + kut.StatusText + ")",
                    items.Count == n0 + 1 && items.Last().Effect == "user/" + saved.Data.Code && kut.StatusText.Contains("editöre eklendi"));
                editor.Session.Undo();
                Check("TEK Geri Al eklenen efekti kaldırır", editor.Session.Document.EffectsTrack.Items.Count == n0);

                kut.SelectTab("ayarlar");
                kut.PresetsView.SelectById(pa.Data.EffectPresetId);
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                items = editor.Session.Document.EffectsTrack.Items;
                Check("Ayarlar: 'Editörde kullan' → editörde 'shake' öğesi (" + kut.StatusText + ")",
                    items.Count == n0 + 1 && items.Last().Effect == "shake" && kut.StatusText.Contains("G47 Ayar A"));
                editor.Session.Undo();

                kut.SelectTab("kombolar");
                kut.CombosView.SelectById(pack.Data.PackId);
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                items = editor.Session.Document.EffectsTrack.Items;
                Check("Kombolar: 'Editörde kullan' → 2 efekt, hepsi kombodan (" + kut.StatusText + ")",
                    items.Count == n0 + 2 && items.Skip(n0).All(i => i.SourcePackId.HasValue));
                Check("durum satırında 'Kombo' yazılı (Paket değil): " + editor.StatusText, editor.StatusText.Contains("kombosu") && !editor.StatusText.Contains("paket"));
                editor.Session.Undo();
                Check("kombo ekleme TEK Geri Al ile geri alındı", editor.Session.Document.EffectsTrack.Items.Count == n0);

                // Editör yok: yeni proje önerilir
                kut.FindEditor = () => null;
                string asked = null;
                kut.AskOpenEditor = t => { asked = t; return false; };
                int before = Application.OpenForms.OfType<EditorForm>().Count();
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                Check("bilerek-boz: açık editör yok → soru soruldu, 'Hayır' ile hiçbir şey eklenmedi/açılmadı (" + kut.StatusText + ")",
                    asked != null && asked.Contains("Açık bir editör yok") && asked.Contains("G47 Kombo") && Application.OpenForms.OfType<EditorForm>().Count() == before
                    && editor.Session.Document.EffectsTrack.Items.Count == n0);
                EditorForm created = null;
                kut.AskOpenEditor = t => true;
                kut.EditorFactory = () =>
                {
                    created = new TestEditorForm(EditorEffectSource.Create(), new BllEditorLibrary()) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
                    DialogsOf(created);
                    return created;
                };
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                Check("'Evet' → yeni editör açıldı, kullanıcıya videoyu eklemesi söylendi (" + kut.StatusText + ")",
                    created != null && created.Visible && kut.StatusText.Contains("video"));

                // Editör var ama video yok
                kut.FindEditor = () => created;
                int createdBefore = created.Session.Document.EffectsTrack.Items.Count;
                G47Click(kut.UseButton, G47Center(kut.UseButton));
                Check("bilerek-boz: videosuz editörde eklenmez, 'önce bir video açın' denir (" + kut.StatusText + ")",
                    created.Session.Document.EffectsTrack.Items.Count == createdBefore && kut.StatusText.Contains("video"));

                // ---- 4) Ekran görüntüleri: her sekme, koyu + açık
                kut.FindEditor = () => theEditor;
                var order = new[] { Tuple.Create("efektler", 0), Tuple.Create("ayarlar", 1), Tuple.Create("kombolar", 2), Tuple.Create("gecisler", 3) };
                foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    UiTheme.SetTheme(theme);
                    foreach (var tab in order)
                    {
                        kut.SelectTab(tab.Item1);
                        kut.EffectsView.SelectById(saved.Data.EffectDefinitionId);
                        kut.PresetsView.SelectById(pa.Data.EffectPresetId);
                        kut.CombosView.SelectById(pack.Data.PackId);
                        Pump(() => false, tab.Item1 == "gecisler" ? 1500 : 900);
                        string themeName = theme == ThemeKind.Dark ? "dark" : "light";
                        string file = "screen_g47_" + tab.Item1 + "_" + themeName + ".png";
                        string png = Path.Combine(_dir, file);
                        string how = SandboxShared.ScreenCapture.Capture(kut, png, Application.DoEvents);
                        File.Copy(png, Path.Combine(pngDir, file), true);
                        if (tab.Item1 == "efektler") File.Copy(png, Path.Combine(pngDir, "screen_g47_" + themeName + ".png"), true);
                        Console.WriteLine("   PNG: " + png + " — " + how);
                        Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
                    }
                }
                UiTheme.SetTheme(ThemeKind.Dark);
                kut.Location = new Point(-32000, -32000);
            }
            finally
            {
                foreach (EditorForm f in Application.OpenForms.OfType<EditorForm>().ToList()) { try { f.Close(); f.Dispose(); } catch (Exception) { } }
                if (kut != null && !kut.IsDisposed) { kut.Close(); kut.Dispose(); }
                if (main != null && !main.IsDisposed) { main.Close(); main.Dispose(); }
                G47Cleanup(uid);
                CurrentSession.Clear();
            }

            // ---- 5) "Paket" kelimesi: derlenmiş arayüzdeki bütün kullanıcı metinleri
            List<string> strings = G47UiStrings();
            List<string> offenders = strings.Where(G47LooksLikeUserPackText).Distinct().ToList();
            Check("taramanın çalıştığı doğrulandı: UI içinde " + strings.Count + " metin sabiti okundu, 'Kombolarım' ve 'Kütüphanem' bulundu",
                strings.Count > 1000 && strings.Contains("Kombolarım") && strings.Contains("Kütüphanem"));
            Check("bilerek-boz: tarama bilinen KÖTÜ metni yakalar ('Paketlerim', 'Yeni paket')", G47LooksLikeUserPackText("Paketlerim") && G47LooksLikeUserPackText("Yeni paket"));
            Check("bilerek-boz: tarama bilinen İYİ metni geçirir ('Kombolarım', sekme anahtarı 'paketler')", !G47LooksLikeUserPackText("Kombolarım") && !G47LooksLikeUserPackText("paketler"));
            Check("arayüz metinlerinde 'Paket' geçen kullanıcı metni 0" + (offenders.Count == 0 ? "" : ": " + string.Join(" || ", offenders.Take(8))), offenders.Count == 0);

            Check("UiTerms.Localize: 'Paket kaydedildi.' → 'Kombo kaydedildi.'", UiTerms.Localize("Paket kaydedildi.") == "Kombo kaydedildi.");
            Check("UiTerms.Localize: ekler uyumlu (paketi→komboyu, paketten→kombodan, paketlerden→kombolardan)",
                UiTerms.Localize("paketi paketten paketlerden") == "komboyu kombodan kombolardan");
            Check("bilerek-boz: Localize tırnaktaki kullanıcı verisine dokunmaz ('Paketim' adı korunur)", UiTerms.Localize("'Paketim' paketi silindi") == "'Paketim' komboyu silindi");

            G47EditorTabs(video);
        }

        /// <summary>Editör sol panelinde dört sekme (Efektler · Presetler · Kombolar · Geçişler) 1280 px'te kırpılmadan okunur.</summary>
        private static void G47EditorTabs(Media video)
        {
            var form = new TestEditorForm(Effects) { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), TopMost = true };
            DialogsOf(form);
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task_Open(form, video);
            Application.DoEvents();

            FieldInfo tabsField = typeof(LibraryPanel).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic);
            var tabs = (SegmentedTabs)tabsField.GetValue(form.Library);
            Check("editör sol panel sekmeleri: " + string.Join(" · ", tabs.Items), tabs.Items.SequenceEqual(new[] { UiTerms.EditorTabEffects, UiTerms.EditorTabPresets, UiTerms.EditorTabCombos, UiTerms.EditorTabTransitions }));
            Check("4 sekme KIRPILMADAN sığar (gereken " + tabs.PreferredWidth + " px ≤ şerit " + tabs.Width + " px; panel " + form.Library.Width + " px = " + UiTheme.SidePanelWidth + ")",
                tabs.PreferredWidth <= tabs.Width && form.Library.Width == UiTheme.SidePanelWidth);
            var plural = new SegmentedTabs();
            foreach (string t in new[] { "Efektler", "Presetler", "Kombolar", "Geçişler" }) plural.Items.Add(t);
            Check("bilerek-boz: eski çoğul başlıklar (" + plural.PreferredWidth + " px) bu şeride SIĞMAZDI (" + tabs.Width + " px)", plural.PreferredWidth > tabs.Width);
            Check("1280 px'te orta alan hâlâ makul (önizleme ≥ 400 px: " + form.Preview.Width + ")", form.Preview.Width >= 400);

            string file = "screen_g47_editor_tabs.png";
            string png = Path.Combine(_dir, file);
            string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
            string pngDir = Path.Combine(Path.GetTempPath(), "G47_png");
            Directory.CreateDirectory(pngDir);
            if (File.Exists(png)) File.Copy(png, Path.Combine(pngDir, file), true);
            Console.WriteLine("   PNG: " + png + " — " + how);
            Check("ekran görüntüsü " + file + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            form.Close();
            form.Dispose();
        }

        private static void Task_Open(EditorForm form, Media video)
        {
            var open = form.OpenVideoAsync(video.Path);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);
        }
    }
}
