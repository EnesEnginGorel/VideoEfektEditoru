using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G50-b: (1) zaman çizgisinde zarf çizgisi yuvarlak çubuk gövdesine kırpılır; (2) fare tekerleği parametre panelini GERÇEK tekerlekle
    /// (SendInput MOUSEEVENTF_WHEEL) kaydırır, değer değiştirmez, Ctrl+tekerlek değer adımıdır; (3) tutma eğrisi (holdEndLevel / holdCurve).
    /// </summary>
    internal static partial class Program
    {
        // ---------------------------------------------------------------- SendInput (gerçek tekerlek)

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct INPUT
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public MOUSEINPUT mi;
        }

        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const byte VK_CONTROL_ = 0x11;

        /// <summary>İmleç ekran noktasında iken gerçek bir tekerlek adımı (delta: 120 = yukarı, −120 = aşağı). Ctrl basılı tutulabilir.</summary>
        private static bool RealWheel(Form owner, Point screen, int delta, bool ctrl)
        {
            // odak başka uygulamaya kaymış olabilir (tekerlek odaklı pencereye gider): her göndermeden önce ön plana al
            if (GetForegroundWindow() != owner.Handle && !ForceForeground(owner)) return false;
            SetCursorPos(screen.X, screen.Y);
            Pump(() => false, 50);
            // imlecin altındaki pencere gerçekten bu formun bir denetimi mi (üstüne başka pencere binmediyse)?
            Control under = Control.FromHandle(WindowFromPoint(screen));
            if (under == null || under.FindForm() != owner) return false;
            if (ctrl) keybd_event(VK_CONTROL_, 0, 0, UIntPtr.Zero);
            var inp = new INPUT[1];
            inp[0].type = 0;   // INPUT_MOUSE
            inp[0].mi.dwFlags = MOUSEEVENTF_WHEEL;
            inp[0].mi.mouseData = unchecked((uint)delta);
            // Gerçek giriş zaman zaman düşebilir (ön plan geçişi): mesaj sayacı artmadıysa aynı adımı yeniden gönder (en çok 4 kez).
            // Değer/kaydırma KONTROLLERİ gevşemez: yalnız "mesaj ulaştı" şartı aranır.
            bool delivered = false;
            for (int attempt = 0; attempt < 4 && !delivered; attempt++)
            {
                int seen = HoverWheel.WheelMessagesSeen;
                SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
                Pump(() => HoverWheel.WheelMessagesSeen > seen, 400);
                Pump(() => false, 100);
                delivered = HoverWheel.WheelMessagesSeen > seen;
                if (!delivered) { SetCursorPos(screen.X + 1, screen.Y); Pump(() => false, 50); SetCursorPos(screen.X, screen.Y); Pump(() => false, 50); }
            }
            if (ctrl) keybd_event(VK_CONTROL_, 0, 2, UIntPtr.Zero);
            Pump(() => false, 50);
            return delivered;
        }

        /// <summary>Gerçek imleç noktası hedef denetimin üstünde mi (ekran kilitli/başka pencere yok)?</summary>
        private static bool CursorReaches(Control target, Point screen)
        {
            IntPtr h = WindowFromPoint(screen);
            if (h == IntPtr.Zero) return false;
            Control c = Control.FromHandle(h);
            for (; c != null; c = c.Parent) if (ReferenceEquals(c, target)) return true;
            return false;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int n);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
        private static string WinInfo(IntPtr h)
        {
            IntPtr root = GetAncestor(h, 2);
            var cls = new System.Text.StringBuilder(256); var txt = new System.Text.StringBuilder(256);
            GetClassName(root, cls, 256); GetWindowText(root, txt, 256);
            return "[kök sınıf " + cls + ", başlık '" + txt + "']";
        }

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

        /// <summary>
        /// Pencereyi gerçekten ön plana alır: Windows tekerlek mesajını ODAKLI (ön plandaki) pencereye yollar; başka uygulama öndeyse
        /// gerçek tekerlek testi yanlış yere düşer. Başarısızsa false (test BİLGİ ile atlanır, KALDI vermez).
        /// </summary>
        private static bool ForceForeground(Form f)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                IntPtr fg = GetForegroundWindow();
                uint pid;
                uint fgThread = GetWindowThreadProcessId(fg, out pid);
                uint me = GetCurrentThreadId();
                bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
                f.Activate();
                SetForegroundWindow(f.Handle);
                f.BringToFront();
                if (attached) AttachThreadInput(me, fgThread, false);
                Pump(() => false, 200);
                if (GetForegroundWindow() == f.Handle) return true;
            }
            return false;
        }

        /// <summary>
        /// G98 Aşama 2: denetçi ayarları sekmelere ayrıldı. Kullanıcının yaptığı gibi önce ayarın sekmesine GERÇEK tık, sonra kapalı bölümü aç
        /// ("Gelişmiş", "Kırp", "Maske" kapalı başlar). Hedefin kendisi kartsa kart açılmaz.
        /// </summary>
        private static void G98Reveal(Control target)
        {
            for (Control p = target; p != null; p = p.Parent)
            {
                var tabbed = p as ITabbedInspector;
                int tab = tabbed == null ? -1 : tabbed.TabIndexOf(target);
                if (tab >= 0 && tabbed.TabBar.SelectedIndex != tab) G98Tab(tabbed.TabBar, tab);
            }
            for (Control p = target.Parent; p != null; p = p.Parent)
            {
                var card = p as CardPanel;
                if (card != null && card.Collapsed) { card.Collapsed = false; Application.DoEvents(); }
            }
        }

        /// <summary>Sekmeye gerçek tık.</summary>
        private static void G98Tab(SegmentedTabs bar, int index)
        {
            Rectangle r = bar.PillRect(index);
            G64Click(bar, r.X + r.Width / 2, r.Y + r.Height / 2);
            Pump(() => false, 60);
        }

        /// <summary>Hedef denetimi kaydırma alanında görünür yere getirir (üstten 60 px boşlukla).</summary>
        private static void BringIntoView(Panel scroll, Control target)
        {
            G98Reveal(target);
            scroll.AutoScrollPosition = new Point(0, 0);
            Application.DoEvents();
            Rectangle view = scroll.RectangleToScreen(scroll.ClientRectangle);
            if (!view.Contains(Center(target)))
            {
                int need = target.PointToScreen(Point.Empty).Y - view.Top - 60;
                scroll.AutoScrollPosition = new Point(0, Math.Max(0, need));
                Application.DoEvents();
            }
        }

        private static Point Center(Control c) { return c.PointToScreen(new Point(c.Width / 2, c.Height / 2)); }

        private static void RunG50bWheelTests(Media m)
        {
            string video = Path.Combine(_dir, "yatay_src.mp4");
            Point oldCursor = Cursor.Position;
            // Pencere gerçek ekranda (tekerlek gerçek imleçle gelsin); küçük yükseklik: sağ panel taşsın, kaydırma gerekli olsun
            var form = new TestEditorForm(Effects, new FakeLibrary())
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                TopMost = true
            };
            form.Show();
            form.ClientSize = new Size(1280, 800);
            form.TopMost = false;   // (bir kez kapatıp açmak Z sırasını yeniler)
            form.TopMost = true;
            bool fgOk = ForceForeground(form);
            Pump(() => false, 300);
            Console.WriteLine("   (ölçüm) editör formu TopMost=" + form.TopMost + " sınırlar=" + form.Bounds + " ekran=" + Screen.PrimaryScreen.Bounds);
            Application.DoEvents();
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Execute(form, "addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 500 });
            form.Tabs.SelectedIndex = 0;
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            Pump(() => false, 300);

            Section("G50-b/2) Tekerlek: GERÇEK tekerlek (SendInput) imleç kaydırıcı / eğri düğmesi / kart üstündeyken paneli kaydırır, değeri değiştirmez");
            ItemInspector insp = form.Inspector;
            Panel scroll = insp.ScrollHost;
            var panel = insp.ParamPanel;
            Check("sağ panel taşıyor (kaydırma gerekli): içerik " + scroll.AutoScrollMinSize.Height + " > görünen " + scroll.ClientSize.Height,
                scroll.AutoScrollMinSize.Height > scroll.ClientSize.Height);

            if (Environment.GetEnvironmentVariable("G50B_DEBUG") == "1") Application.AddMessageFilter(new WheelLogFilter());
            Control[] targets = { panel.AttackBox, panel.AttackCurveButton, panel.EnvelopeCard };
            string[] names = { "'Yükseliş' kaydırıcısı", "'Yükseliş eğrisi' düğmesi", "zarf kartı" };
            bool reachable = true;
            for (int i = 0; i < targets.Length; i++)
            {
                scroll.AutoScrollPosition = new Point(0, 0);
                Application.DoEvents();
                // hedef görünür alanın dışındaysa önce görünür yere kaydır
                Rectangle view = scroll.RectangleToScreen(scroll.ClientRectangle);
                Point c = Center(targets[i]);
                if (!view.Contains(c))
                {
                    int need = targets[i].PointToScreen(Point.Empty).Y - view.Top - 60;
                    scroll.AutoScrollPosition = new Point(0, Math.Max(0, need));
                    Application.DoEvents();
                    c = Center(targets[i]);
                }
                if (!fgOk || !view.Contains(c) || !CursorReaches(targets[i], c))
                {
                    IntPtr hw = WindowFromPoint(c);
                    Control hc = Control.FromHandle(hw);
                    Console.WriteLine("  BİLGİ  tekerlek testi atlandı (" + names[i] + "): ekran kilitli, hedef görünür değil ya da üstünde başka pencere var. [nokta " + c + ", görünür alan " + view + ", içinde=" + view.Contains(c) + ", noktadaki pencere=" + (hc != null ? hc.GetType().Name : hw.ToString() + " " + WinInfo(hw)) + ", form=" + form.Bounds + "]");
                    reachable = false;
                    continue;
                }
                double before = panel.AttackBox.Value;
                int y0 = -scroll.AutoScrollPosition.Y;
                form.Timeline.Focus();   // odak BAŞKA yerde (zaman çizgisi): tekerlek imlecin altındakine gitmeli
                Application.DoEvents();
                bool sent = RealWheel(form, c, -120, false) && RealWheel(form, c, -120, false);
                if (!sent) { Console.WriteLine("  BİLGİ  tekerlek testi atlandı (" + names[i] + "): pencere ön plana alınamadı."); continue; }
                int y1 = -scroll.AutoScrollPosition.Y;
                Check("gerçek tekerlek aşağı, imleç " + names[i] + " üstünde → panel kaydı (" + y0 + " → " + y1 + " px)", y1 > y0);
                Check("   ...ve 'Yükseliş' değeri DEĞİŞMEDİ (" + before + " → " + panel.AttackBox.Value + ")", panel.AttackBox.Value == before);
            }

            if (reachable && fgOk)
            {
                BringIntoView(scroll, panel.AttackBox);
                Point c = Center(panel.AttackBox);
                double before = panel.AttackBox.Value;
                int y0 = -scroll.AutoScrollPosition.Y;
                if (!RealWheel(form, c, 120, true)) { Console.WriteLine("  BİLGİ  Ctrl+tekerlek testi atlandı: pencere ön plana alınamadı."); goto afterCtrl; }
                Check("Ctrl+gerçek tekerlek yukarı → 'Yükseliş' değeri bir adım değişti (" + before + " → " + panel.AttackBox.Value + "), panel KAYMADI",
                    panel.AttackBox.Value > before && -scroll.AutoScrollPosition.Y == y0);
            }

            afterCtrl:
            SetCursorPos(oldCursor.X, oldCursor.Y);
            form.TopMost = false;
            form.Close();   // altındaki küçük sınama pencereleri editör formunun gölgesinde kalmasın
            Application.DoEvents();
            Section("G50-b/2b) ModernSlider kaydırılan panelin içinde: çıplak tekerlek kaydırır, değer değiştirmez; Ctrl+tekerlek değer adımı; tek başına eskisi gibi");
            var host = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(40, 640), Size = new Size(300, 200), TopMost = true, ShowInTaskbar = false };
            var sp = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var inner = new ModernSlider { Minimum = 0, Maximum = 100, Value = 50, SmallStep = 5, Location = new Point(10, 10), Size = new Size(200, 30) };
            sp.Controls.Add(inner);
            sp.AutoScrollMinSize = new Size(0, 900);
            host.Controls.Add(sp);
            HoverWheel.Register(sp);   // (testte kök kaydı: odaklı olmayan 'bad' kaydırıcıya da tekerlek gelsin)
            host.Show();
            bool fg1 = ForceForeground(host);
            Pump(() => false, 300);
            Point ic = Center(inner);
            if (fg1 && CursorReaches(inner, ic))
            {
                if (!RealWheel(host, ic, -120, false)) goto hostDone;
                Check("ModernSlider panel içinde: çıplak tekerlek → panel kaydı (" + (-sp.AutoScrollPosition.Y) + " px), değer sabit (" + inner.Value + ")",
                    -sp.AutoScrollPosition.Y > 0 && inner.Value == 50);
                sp.AutoScrollPosition = new Point(0, 0);
                Application.DoEvents();
                if (!RealWheel(host, Center(inner), 120, true)) goto hostDone;
                Check("ModernSlider panel içinde: Ctrl+tekerlek → değer bir adım arttı (" + inner.Value + ")", inner.Value == 55);

                // bilerek-boz: çıplak tekerlekle değer değiştiren eski davranış 'değer sabit' kontrolünden DÜŞMELİ
                var bad = new BadWheelSlider { Minimum = 0, Maximum = 100, Value = 50, Location = new Point(10, 60), Size = new Size(200, 30) };
                sp.Controls.Add(bad);
                sp.AutoScrollPosition = new Point(0, 0);
                Application.DoEvents();
                Point bc = Center(bad);
                if (CursorReaches(bad, bc))
                {
                    if (!RealWheel(host, bc, -120, false)) goto hostDone;
                    Check("bilerek-boz: çıplak tekerlekle değer değiştiren kaydırıcı 'değer sabit' kontrolünden DÜŞTÜ (50 → " + bad.Value + ", tekerlek " + bad.Hits + " kez geldi, odak=" + (host.ActiveControl != null ? host.ActiveControl.GetType().Name : "yok") + ")", !(bad.Value == 50));
                }
            }
            else Console.WriteLine("  BİLGİ  ModernSlider tekerlek testi atlandı: ekran kilitli ya da üstte başka pencere var.");
            hostDone:
            host.Close();
            host.Dispose();

            var host2 = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(40, 640), Size = new Size(300, 200), TopMost = true, ShowInTaskbar = false };
            var alone = new ModernSlider { Minimum = 0, Maximum = 100, Value = 50, SmallStep = 5, Location = new Point(10, 10), Size = new Size(200, 30) };
            host2.Controls.Add(alone);
            host2.Show();
            bool fg2 = ForceForeground(host2);
            Pump(() => false, 300);
            Point ac = Center(alone);
            if (fg2 && CursorReaches(alone, ac))
            {
                if (!RealWheel(host2, ac, 120, false)) { Console.WriteLine("  BİLGİ  tek başına ModernSlider testi atlandı: pencere ön plana alınamadı."); goto host2Done; }
                Check("ModernSlider kaydırılan panel DIŞINDA (taşıma çubuğundaki gibi): çıplak tekerlek değeri değiştirir (eski davranış; " + alone.Value + ")", alone.Value == 55);
            }
            else Console.WriteLine("  BİLGİ  tek başına ModernSlider tekerlek testi atlandı.");
            host2Done:
            host2.Close();
            host2.Dispose();

            SetCursorPos(oldCursor.X, oldCursor.Y);
        }

        private sealed class WheelLogFilter : IMessageFilter
        {
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg == 0x020A)
                {
                    Control c = Control.FromHandle(m.HWnd);
                    Console.WriteLine("   [hata ayıklama] WM_MOUSEWHEEL → " + (c != null ? c.GetType().Name + "(" + c.Name + ")" : m.HWnd.ToString()) + " wParam=" + m.WParam.ToInt64().ToString("X") + " odak=" + (Form.ActiveForm != null ? Form.ActiveForm.GetType().Name : "yok"));
                }
                return false;
            }
        }

        /// <summary>BİLEREK BOZUK kaydırıcı: çıplak tekerlekle değer değiştirir (G50-b öncesi ModernSlider davranışı).</summary>
        private sealed class BadWheelSlider : ModernSlider
        {
            public int Hits;
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                Hits++;
                Value = Value + (e.Delta > 0 ? 1 : -1);
            }
        }
    }
}
