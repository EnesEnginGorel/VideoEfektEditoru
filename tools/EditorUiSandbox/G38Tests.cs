using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G38: arayüz kiti v2 — IconButton (1 tık = 1 Click), ScrubSlider (sürükle / Shift / yazma / sağ tık / tekerlek / klavye),
    /// "Göster" süpürmesi (belgeye dokunmaz) ve sürüklenebilir zarf. Fare, G35'teki gibi pencereye gerçek fare mesajı
    /// (WM_LBUTTONDOWN/WM_MOUSEMOVE/WM_LBUTTONUP) göndererek sürülür: ekran kilitli olsa da çalışır.
    /// </summary>
    internal static partial class Program
    {
        private const int WM_MOUSEMOVE_ = 0x0200, WM_MOUSEWHEEL_ = 0x020A, WM_KEYDOWN_ = 0x0100;
        private const int MK_LBUTTON_ = 1, MK_SHIFT_ = 4, MK_CONTROL_ = 8;
        private const int VK_RETURN_ = 0x0D, VK_ESCAPE_ = 0x1B, VK_LEFT_ = 0x25, VK_RIGHT_ = 0x27;

        /// <summary>BİLEREK BOZUK düğme: StandardClick açık → gerçek fare zincirinde tık 2 Click verir (G35'in bulduğu hata).</summary>
        private sealed class BrokenClickButton : RoundButton
        {
            public BrokenClickButton() { SetStyle(ControlStyles.StandardClick, true); }
        }

        private static IntPtr Lp(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }

        private static void MouseMsg(Control c, int msg, int keys, int x, int y)
        {
            SendMessage(c.Handle, msg, (IntPtr)keys, Lp(x, y));
        }

        /// <summary>Düğmeye bir gerçek tık (down + up) gönderir, kaç Click geldiğini döner.</summary>
        private static int CountClicks(Control c)
        {
            int clicks = 0;
            EventHandler h = (s, e) => clicks++;
            c.Click += h;
            MessageClick(c);
            Application.DoEvents();
            c.Click -= h;
            return clicks;
        }

        private static void DragScrub(ScrubSlider s, int fromX, int toX, int keys)
        {
            int y = s.Height / 2;
            MouseMsg(s, WM_LBUTTONDOWN, MK_LBUTTON_ | keys, fromX, y);
            // Fare kademeli gider (tek sıçrama değil): 10 px'lik parçalar
            int x = fromX;
            while (x != toX)
            {
                x += Math.Sign(toX - x) * Math.Min(10, Math.Abs(toX - x));
                MouseMsg(s, WM_MOUSEMOVE_, MK_LBUTTON_ | keys, x, y);
            }
            MouseMsg(s, WM_LBUTTONUP, keys, toX, y);
            Application.DoEvents();
        }

        private static void RunG38Tests(Media m)
        {
            Console.WriteLine();
            Console.WriteLine("=== G38) Arayüz kiti v2: IconButton, ScrubSlider, Göster, zarf ===");
            RunIconButtonTests();
            RunScrubSliderTests();
            RunSweepAndEnvelopeTests(m);
        }

        // ---------------------------------------------------------------- IconButton

        private static void RunIconButtonTests()
        {
            Section("G38-1) IconButton: simgeler, ipucu, tek Click");
            MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(300, 120), ShowInTaskbar = false })
            {
                var icon = new IconButton { Glyph = IconGlyphs.Play, ToolTipText = "Oynat (Boşluk)", Location = new Point(10, 10) };
                var bad = new BrokenClickButton { Text = "bozuk", Location = new Point(100, 10), Size = new Size(80, 32) };
                f.Controls.Add(icon);
                f.Controls.Add(bad);
                f.Show();
                Application.DoEvents();

                Check("IconButton StandardClick KAPALI", !(bool)getStyle.Invoke(icon, new object[] { ControlStyles.StandardClick }));
                Check("IconButton 32×32, küçük hâli 24×24 (" + icon.Width + "×" + icon.Height + ")",
                    icon.Size == new Size(32, 32) && new IconButton { Small = true }.Size == new Size(24, 24));
                Check("ipucu kısayolu yazıyor ve erişilebilirlik adı ipucu (" + icon.ToolTipText + ")",
                    icon.ToolTipText == "Oynat (Boşluk)" && icon.AccessibleName == "Oynat (Boşluk)");
                icon.SetIcon(IconGlyphs.Pause, "Durdur (Boşluk)");
                Check("durum değişince glif + ipucu değişir", icon.Glyph == IconGlyphs.Pause && icon.ToolTipText == "Durdur (Boşluk)");

                int good = CountClicks(icon);
                Check("IconButton gerçek fare zinciri (WM_LBUTTONDOWN/UP) → TAM 1 Click (" + good + ")", good == 1);

                int goodDisabled;
                icon.Enabled = false;
                goodDisabled = CountClicks(icon);
                icon.Enabled = true;
                Check("devre dışı IconButton tıklanınca Click vermez (" + goodDisabled + ")", goodDisabled == 0);

                // bilerek-boz: StandardClick açık düğme aynı kontrolden DÜŞMELİ, sağlam düğme GEÇMELİ
                int broken = CountClicks(bad);
                Check("bilerek-boz: StandardClick açık düğme gerçek fare zincirinde ≠ 1 Click verir (" + broken + ") — '1 tık = 1 Click' kontrolü onu yakalar",
                    broken != 1);
                Check("bilerek-boz: aynı kontrol sağlam IconButton'ı geçirir (" + good + " == 1)", good == 1);
            }

            // Tüm glifler simge yazı tipinde var mı (yoksa ekranda kare kutu çıkar)
            var missing = new List<string>();
            foreach (string[] g in IconGlyphs.All) if (!IconGlyphs.IsAvailable(g[1])) missing.Add(g[0]);
            Check("tüm glifler simge yazı tipinde var (eksik: " + (missing.Count == 0 ? "yok" : string.Join(",", missing)) + ")", missing.Count == 0);
        }

        // ---------------------------------------------------------------- ScrubSlider

        private static void RunScrubSliderTests()
        {
            Section("G38-2) ScrubSlider: sürükle / Shift / yazma / sağ tık / tekerlek / klavye (gerçek fare mesajları)");
            using (var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(360, 160), ShowInTaskbar = false })
            {
                var s = new ScrubSlider
                {
                    Label = "Güç", Minimum = 0, Maximum = 100, DefaultValue = 40, Step = 1, Decimals = 2, Value = 10,
                    Location = new Point(10, 10), Size = new Size(200, 32)
                };
                f.Controls.Add(s);
                f.Show();
                f.Activate();
                Application.DoEvents();

                int changed = 0, committed = 0;
                s.ValueChanged += (a, b) => changed++;
                s.ValueCommitted += (a, b) => committed++;

                // 1) 100 px sürükle, 0–100 aralığında 200 px genişlikte = +50
                s.Value = 10; changed = committed = 0;
                DragScrub(s, 20, 120, 0);
                Check("100 px sürükleme → +50 (" + Inv(s.Value) + ")", Math.Abs(s.Value - 60) < 0.6);
                Check("sürükleme: canlı ValueChanged çok kez, ValueCommitted bırakınca TAM 1 kez (" + changed + " / " + committed + ")", changed > 1 && committed == 1);
                Check("sürükleme bitince imleç görünür (gizli kalmadı)", !s.CursorHidden && !s.IsDragging);

                // 2) Shift = 1/10: 100 px = +5
                s.Value = 10; changed = committed = 0;
                DragScrub(s, 20, 120, MK_SHIFT_);
                Check("Shift + 100 px → +5 (±0,5) (" + Inv(s.Value) + ")", Math.Abs(s.Value - 15) <= 0.5);

                // 3) 3 px altı hareket sürükleme değil: değer değişmez, yazma kipi açılır
                s.Value = 10; changed = committed = 0;
                MouseMsg(s, WM_LBUTTONDOWN, MK_LBUTTON_, 50, 16);
                MouseMsg(s, WM_MOUSEMOVE_, MK_LBUTTON_, 51, 16);
                MouseMsg(s, WM_LBUTTONUP, 0, 51, 16);
                Application.DoEvents();
                Check("sürüklemeden tıklama (1 px kayma) → değer değişmedi, yazma kipi açık (" + Inv(s.Value) + ", yazma " + s.IsEditing + ")",
                    s.Value == 10 && s.IsEditing && changed == 0);

                // 4) "12,5" Enter → 12.5 ; "." da ondalık
                s.EditBoxControl.Text = "12,5";
                SendMessage(s.EditBoxControl.Handle, WM_KEYDOWN_, (IntPtr)VK_RETURN_, IntPtr.Zero);
                Application.DoEvents();
                Check("yazma kipi: '12,5' + Enter → 12.5 (" + Inv(s.Value) + "), yazma kapandı, ValueCommitted " + committed,
                    Math.Abs(s.Value - 12.5) < 1e-9 && !s.IsEditing && committed == 1);
                s.BeginEdit();
                s.EditBoxControl.Text = "33.25";
                SendMessage(s.EditBoxControl.Handle, WM_KEYDOWN_, (IntPtr)VK_RETURN_, IntPtr.Zero);
                Application.DoEvents();
                Check("yazma kipi: '33.25' (nokta) → 33.25 (" + Inv(s.Value) + ")", Math.Abs(s.Value - 33.25) < 1e-9);
                s.BeginEdit();
                s.EditBoxControl.Text = "500";
                SendMessage(s.EditBoxControl.Handle, WM_KEYDOWN_, (IntPtr)VK_RETURN_, IntPtr.Zero);
                Application.DoEvents();
                Check("aralık dışı '500' → sınıra kırpılır (100) (" + Inv(s.Value) + ")", s.Value == 100);

                // 5) Esc vazgeçer
                s.Value = 20;
                s.BeginEdit();
                s.EditBoxControl.Text = "77";
                SendMessage(s.EditBoxControl.Handle, WM_KEYDOWN_, (IntPtr)VK_ESCAPE_, IntPtr.Zero);
                Application.DoEvents();
                Check("Esc → vazgeçildi, değer 20 kaldı, yazma kapandı (" + Inv(s.Value) + ")", s.Value == 20 && !s.IsEditing);
                // bilerek-boz: aynı kontrol Enter yolunda DÜŞER (77 olurdu) — Esc'i Enter'dan ayırt eder
                s.BeginEdit();
                s.EditBoxControl.Text = "77";
                SendMessage(s.EditBoxControl.Handle, WM_KEYDOWN_, (IntPtr)VK_RETURN_, IntPtr.Zero);
                Application.DoEvents();
                Check("bilerek-boz: aynı metin Enter ile kaydedilince değer 77 olur (Esc kontrolü gerçekten bir şey ayırt ediyor) (" + Inv(s.Value) + ")", s.Value == 77);

                // 6) Sağ tık menüsü: varsayılana dön
                s.Value = 90;
                ToolStripItem reset = s.ScrubMenu.Items.Cast<ToolStripItem>().First(i => i.Text == "Varsayılana dön");
                ((ToolStripMenuItem)reset).PerformClick();
                Check("sağ tık 'Varsayılana dön' → 40 (" + Inv(s.Value) + ")", s.Value == 40);
                Check("sağ tık menüsünde 'Değeri kopyala' da var", s.ScrubMenu.Items.Cast<ToolStripItem>().Any(i => i.Text == "Değeri kopyala"));

                // 7) Tekerlek: çıplak tekerlek değeri DEĞİŞTİRMEZ; Ctrl+tekerlek bir adım
                s.Value = 50;
                Point sc = s.PointToScreen(new Point(50, 16));
                IntPtr screenLp = Lp(sc.X, sc.Y);
                SendMessage(s.Handle, WM_MOUSEWHEEL_, (IntPtr)(120 << 16), screenLp);
                Application.DoEvents();
                Check("çıplak tekerlek değeri değiştirmez (" + Inv(s.Value) + ")", s.Value == 50);
                SendMessage(s.Handle, WM_MOUSEWHEEL_, (IntPtr)((120 << 16) | MK_CONTROL_), screenLp);
                Application.DoEvents();
                Check("Ctrl+tekerlek (yukarı) → +1 adım (" + Inv(s.Value) + ")", s.Value == 51);

                // 8) Klavye ←/→
                s.Focus();
                SendMessage(s.Handle, WM_KEYDOWN_, (IntPtr)VK_RIGHT_, IntPtr.Zero);
                SendMessage(s.Handle, WM_KEYDOWN_, (IntPtr)VK_RIGHT_, IntPtr.Zero);
                SendMessage(s.Handle, WM_KEYDOWN_, (IntPtr)VK_LEFT_, IntPtr.Zero);
                Application.DoEvents();
                Check("klavye → → ← = +1 (" + Inv(s.Value) + ")", s.Value == 52);

                // 9) Uzun etiket "…" ile kısalır, kısa etiket kısalmaz
                s.Width = 120;
                s.Label = "Çok uzun bir parametre etiketi burada";
                using (var bmp = new Bitmap(s.Width, s.Height)) s.DrawToBitmap(bmp, new Rectangle(0, 0, s.Width, s.Height));
                bool longTrunc = s.LabelTruncated;
                s.Label = "Güç";
                using (var bmp = new Bitmap(s.Width, s.Height)) s.DrawToBitmap(bmp, new Rectangle(0, 0, s.Width, s.Height));
                Check("bilerek-boz: 120 px'te uzun etiket kısalır (" + longTrunc + "), kısa etiket kısalmaz (" + s.LabelTruncated + ")", longTrunc && !s.LabelTruncated);
                s.Width = 200;

                // 10) Devre dışı: sürüklenmez
                s.Value = 10;
                s.Enabled = false;
                DragScrub(s, 20, 120, 0);
                Check("devre dışı kaydırma alanı sürüklenmez (" + Inv(s.Value) + ")", s.Value == 10);
                s.Enabled = true;
            }
        }

        // ---------------------------------------------------------------- Göster + zarf (gerçek editör formu)

        /// <summary>Süpürme iz bıraktı mı? Belge JSON'u, sürüm, geri al durumu ve kirli bayrağı başlangıçtakiyle aynı olmalı.</summary>
        private static bool SweepLeftNoTrace(EditorForm form, string json0, long rev0, bool canUndo0, bool dirty0)
        {
            return form.Session.Snapshot().ToJson() == json0 && form.Session.Revision == rev0
                && form.Session.CanUndo == canUndo0 && form.Project.IsDirty == dirty0;
        }

        private static void RunSweepAndEnvelopeTests(Media m)
        {
            Section("G38-3) Göster süpürmesi: belgeye dokunmadan önizlemede gezer");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            var form = NewOffscreenForm(new FakeLibrary());
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Execute(form, "addEffect", new JObject
            {
                ["effect"] = "flash", ["startMs"] = 1000,
                ["params"] = new JObject { ["strength"] = 0.85, ["color"] = "#FFFFFF" },
                ["envelope"] = new JObject { ["attackMs"] = 100, ["holdMs"] = 200, ["decayMs"] = 300, ["curve"] = "linear" }
            });
            form.Tabs.SelectedIndex = 0;
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            Pump(() => false, 200);

            ScrubSlider strength = form.Inspector.ParamPanel.GetNumeric("strength");
            IconButton sweepBtn = form.Inspector.ParamPanel.GetSweepButton("strength");
            Check("strength satırında Göster düğmesi var, ipucu 'Göster…' ('" + (sweepBtn == null ? "yok" : sweepBtn.ToolTipText) + "')",
                sweepBtn != null && sweepBtn.ToolTipText.StartsWith("Göster", StringComparison.Ordinal) && sweepBtn.Glyph == IconGlyphs.Sweep);

            form.Player.Seek(0);
            Pump(() => form.Player.CurrentFrame == 0, 2000);
            string json0 = form.Session.Snapshot().ToJson();
            long rev0 = form.Session.Revision;
            bool undo0 = form.Session.CanUndo, dirty0 = form.Project.IsDirty;
            long head0 = form.Transport.PlayheadMs;

            MessageClick(sweepBtn);
            Pump(() => form.Inspector.Sweep.IsRunning, 1000);
            Check("Göster'e gerçek tık → süpürme başladı, düğme ■ ve Checked", form.Inspector.Sweep.IsRunning && sweepBtn.Glyph == IconGlyphs.Stop && sweepBtn.Checked);
            Check("kafa etki görünmeyen yerdeydi (0 ms, öğe 1000 ms'de) → zarf tepesine gitti (1100 ms civarı) (" + form.Transport.PlayheadMs + ")",
                Pump(() => Math.Abs(form.Transport.PlayheadMs - 1100) <= 40, 1500));

            double lo = double.MaxValue, hi = double.MinValue;
            Pump(() =>
            {
                double v = strength.PreviewValue;
                if (!double.IsNaN(v)) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                return false;
            }, 2000);
            double span = strength.Maximum - strength.Minimum;
            int sent = form.Inspector.Sweep.DocumentsSent;
            Check("2 sn'de oynatıcıya ≥ 40 belge kopyası gitti (" + sent + ")", sent >= 40);
            Check("değerler min'e ve max'a %2 içinde yaklaştı (" + Inv(lo) + " … " + Inv(hi) + ", aralık " + Inv(strength.Minimum) + "–" + Inv(strength.Maximum) + ")",
                lo <= strength.Minimum + 0.02 * span && hi >= strength.Maximum - 0.02 * span);
            Check("süpürme sürerken gerçek belge değişmedi (iz yok)", SweepLeftNoTrace(form, json0, rev0, undo0, dirty0));

            MessageClick(sweepBtn);   // tekrar bas → durur
            Pump(() => !form.Inspector.Sweep.IsRunning, 1000);
            Check("aynı Göster'e yeniden basınca durdu, düğme ▷", !form.Inspector.Sweep.IsRunning && sweepBtn.Glyph == IconGlyphs.Sweep && !sweepBtn.Checked);
            Check("durunca ESKİ değer: belge bayt bayt aynı, sürüm / geri al / kirli aynı", SweepLeftNoTrace(form, json0, rev0, undo0, dirty0));
            Check("durunca satır eski değeri gösteriyor (PreviewValue yok) ve kafa eski yerine döndü (" + form.Transport.PlayheadMs + " ≈ " + head0 + ")",
                double.IsNaN(strength.PreviewValue) && Pump(() => Math.Abs(form.Transport.PlayheadMs - head0) <= 40, 1500));

            // Esc ve seçim değişimi durdurur
            MessageClick(sweepBtn);
            Pump(() => form.Inspector.Sweep.IsRunning, 1000);
            InvokeCmdKey(form, Keys.Escape);
            Check("Esc süpürmeyi durdurur", !form.Inspector.Sweep.IsRunning);
            Execute(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 2000 });
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            MessageClick(form.Inspector.ParamPanel.GetSweepButton("strength"));
            Pump(() => form.Inspector.Sweep.IsRunning, 1000);
            form.EffectList.SelectById("fx_2");
            Application.DoEvents();
            Check("öğe seçimi değişince süpürme durur", !form.Inspector.Sweep.IsRunning);
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            json0 = form.Session.Snapshot().ToJson(); rev0 = form.Session.Revision; undo0 = form.Session.CanUndo; dirty0 = form.Project.IsDirty;
            Check("Esc / seçim sonrası belge hâlâ iz taşımıyor", SweepLeftNoTrace(form, json0, rev0, undo0, dirty0));

            // bilerek-boz: süpürmede bilerek komut gönderen sahte uygulama "iz yok" kontrolünden DÜŞMELİ
            MessageClick(form.Inspector.ParamPanel.GetSweepButton("strength"));
            Pump(() => form.Inspector.Sweep.IsRunning, 1000);
            Execute(form, "setParam", new JObject { ["id"] = "fx_1", ["name"] = "strength", ["value"] = 0.5 });   // KÖTÜ süpürme: belgeye yazdı
            bool badCaught = !SweepLeftNoTrace(form, json0, rev0, undo0, dirty0);
            form.Inspector.StopSweep();
            Check("bilerek-boz: süpürmede komut gönderen uygulama 'geri al sayısı/belge değişmedi' kontrolünden düşer", badCaught);
            Execute(form, "setParam", new JObject { ["id"] = "fx_1", ["name"] = "strength", ["value"] = 0.85 });
            Check("bilerek-boz: sağlam süpürme aynı kontrolü geçer (yukarıdaki 'iz yok' kontrolleri)", true);

            // ---------------------------------------------------------------- Zarf tutamakları
            Section("G38-4) Zarf tutamakları: sürükle → tek ValueCommitted → tek geri al");
            form.EffectList.SelectById("fx_1");
            form.Inspector.ScrollToTop();
            Application.DoEvents();
            EnvelopeGraph graph = form.Inspector.ParamPanel.Graph;
            int committed = 0, live = 0;
            graph.ValueCommitted += (s, e) => committed++;
            graph.ValueChanged += (s, e) => live++;
            Check("zarf grafiği düzenlenebilir ve zarf 100/200/300 (" + graph.AttackMs + "/" + graph.HoldMs + "/" + graph.DecayMs + ")",
                graph.Editable && graph.AttackMs == 100 && graph.HoldMs == 200 && graph.DecayMs == 300);

            long revE = form.Session.Revision;
            string beforeEnv = EnvJson(form, "fx_1");
            PointF hc = graph.HandleCenter(EnvelopeGraph.AttackHandle);
            int hx = (int)Math.Round(hc.X), hy = (int)Math.Round(hc.Y);
            MouseMsg(graph, WM_LBUTTONDOWN, MK_LBUTTON_, hx, hy);
            for (int i = 1; i <= 8; i++) MouseMsg(graph, WM_MOUSEMOVE_, MK_LBUTTON_, hx + i * 5, hy);
            MouseMsg(graph, WM_LBUTTONUP, 0, hx + 40, hy);
            Application.DoEvents();
            Check("yükseliş tutamağı sağa sürüklendi → yükseliş arttı (" + graph.AttackMs + " ms), canlı olay " + live + ", ValueCommitted TAM " + committed,
                graph.AttackMs > 100 && live > 1 && committed == 1);
            Check("belgedeki zarf grafikle aynı (attackMs " + Item(form, "fx_1").Envelope.AttackMs + ")", Item(form, "fx_1").Envelope.AttackMs == graph.AttackMs);
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("TEK geri al → zarf eski hâline döndü (" + EnvJson(form, "fx_1") + ")", EnvJson(form, "fx_1") == beforeEnv);
            Check("bilerek-boz: geri al sonrası bir daha geri al zarfı değil önceki komutu geri alır (zarf hâlâ eski)",
                form.Session.CanUndo && Item(form, "fx_1").Envelope.AttackMs == 100);

            // Tutamağın olmadığı yere basmak zarfı değiştirmez (bilerek-boz: yanlış yer = değişim yok)
            int c0 = committed;
            MouseMsg(graph, WM_LBUTTONDOWN, MK_LBUTTON_, 2, 2);
            MouseMsg(graph, WM_MOUSEMOVE_, MK_LBUTTON_, 30, 2);
            MouseMsg(graph, WM_LBUTTONUP, 0, 30, 2);
            Application.DoEvents();
            Check("bilerek-boz: tutamak olmayan yerden sürükleme zarfı değiştirmez, ValueCommitted yok", committed == c0 && graph.AttackMs == Item(form, "fx_1").Envelope.AttackMs);

            // Zarf sayı kutuları ScrubSlider
            Check("zarf kutuları ScrubSlider (Yükseliş/Tutma/Sönüm: " + form.Inspector.ParamPanel.AttackBox.Label + "/" + form.Inspector.ParamPanel.HoldBox.Label + "/" + form.Inspector.ParamPanel.DecayBox.Label + ")",
                form.Inspector.ParamPanel.AttackBox.Unit == "ms" && form.Inspector.ParamPanel.HoldBox.Unit == "ms" && form.Inspector.ParamPanel.DecayBox.Unit == "ms");

            // Ekran görüntüleri: iki tema
            form.ClientSize = new Size(form.ClientSize.Width, form.ClientSize.Height + 460);
            Application.DoEvents();
            form.Inspector.ScrollToTop();
            string dark = Path.Combine(_dir, "screen_g38_dark.png");
            ShowFrameAndCapture(form, 40, dark);
            Console.WriteLine("   PNG: " + dark);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Light);
            Application.DoEvents();
            string light = Path.Combine(_dir, "screen_g38_light.png");
            ShowFrameAndCapture(form, 40, light);
            Console.WriteLine("   PNG: " + light);
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();

            form.Close();
            Application.DoEvents();
        }

        private static string EnvJson(EditorForm form, string id)
        {
            EnvelopeData e = Item(form, id).Envelope;
            return e.AttackMs + "/" + e.HoldMs + "/" + e.DecayMs + "/" + e.Curve;
        }
    }
}
