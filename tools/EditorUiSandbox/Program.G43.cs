using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G43: çok izli zaman çizgisi. 2 video + 1 görsel + 1 müzik + 1 yazı + 2 efektli proje KOMUTLA kurulur; sonra GERÇEK fare yolundan
    /// (WM_MOUSEMOVE / WM_LBUTTONDOWN / WM_LBUTTONUP mesajları zaman çizgisinin penceresine) kırp, taşı, kes, çoklu seç, elmas sürükle,
    /// iz başlığı sürükle, Sessiz/Solo, Explorer bırakma benzetimi; her hareket TEK Ctrl+Z ile geri gelir. Eski tek-video düzeni
    /// TimelineSandbox'ta (değişmeden) sınanır.
    /// </summary>
    internal static partial class Program
    {
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr G43SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        private const int G43_WM_MOUSEMOVE = 0x0200, G43_WM_LBUTTONDOWN = 0x0201, G43_WM_LBUTTONUP = 0x0202;

        private static IntPtr G43Lp(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
        private static void TlDown(TimelineView t, int x, int y) { G43SendMessage(t.Handle, G43_WM_LBUTTONDOWN, (IntPtr)1, G43Lp(x, y)); }
        private static void TlMove(TimelineView t, int x, int y) { G43SendMessage(t.Handle, G43_WM_MOUSEMOVE, (IntPtr)1, G43Lp(x, y)); }
        private static void TlUp(TimelineView t, int x, int y) { G43SendMessage(t.Handle, G43_WM_LBUTTONUP, IntPtr.Zero, G43Lp(x, y)); }

        /// <summary>(x0,y0)'dan (x1,y1)'e sürükler: basma, iki ara hareket, bırakma — hepsi pencere mesajı.</summary>
        private static void TlDrag(TimelineView t, int x0, int y0, int x1, int y1)
        {
            TlDown(t, x0, y0);
            TlMove(t, x0 + (x1 - x0) / 3, y0 + (y1 - y0) / 3);
            TlMove(t, x0 + (x1 - x0) * 2 / 3, y0 + (y1 - y0) * 2 / 3);
            TlMove(t, x1, y1);
            TlUp(t, x1, y1);
            Application.DoEvents();
        }

        private static void TlClick(TimelineView t, int x, int y) { TlDown(t, x, y); TlUp(t, x, y); Application.DoEvents(); }

        private static void TlKey(TimelineView t, Keys key, bool ctrl = false)
        {
            MethodInfo mi = typeof(TimelineView).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
            mi.Invoke(t, new object[] { new KeyEventArgs(key | (ctrl ? Keys.Control : Keys.None)) });
            Application.DoEvents();
        }

        private static void TlDropFiles(TimelineView t, string[] files, int x, int y)
        {
            var obj = new DataObject();
            obj.SetData(DataFormats.FileDrop, files);
            Point screen = t.PointToScreen(new Point(x, y));
            var args = new DragEventArgs(obj, 0, screen.X, screen.Y, DragDropEffects.Copy, DragDropEffects.Copy);
            BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(TimelineView).GetMethod("OnDragEnter", f).Invoke(t, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragOver", f).Invoke(t, new object[] { args });
            typeof(TimelineView).GetMethod("OnDragDrop", f).Invoke(t, new object[] { args });
            Application.DoEvents();
        }

        private static void Must43(CommandResult r, string what)
        {
            if (!r.Ok) throw new InvalidOperationException("G43 kurulum: " + what + " → " + string.Join("; ", r.Errors.Select(e => e.Message + " (" + e.Hint + ")")));
        }

        /// <summary>Proje düğümleri (testler kimlikleri buradan okur).</summary>
        private sealed class G43Project
        {
            public TestEditorForm Form;
            public Media VideoA, VideoB;
            public string Png, Wav;
            public string TrackA, TrackB, TrackAudio, TrackText;
            public TimelineView Tl { get { return Form.Timeline; } }
            public EditorSession S { get { return Form.Session; } }
        }

        /// <summary>
        /// cl_1 video A (0–4 sn, ana iz) · cl_2 video B (1–4 sn, ikinci video izi) · cl_3 görsel (4,5–7,5 sn, B ile aynı iz) ·
        /// cl_4 müzik (0,5–4,5 sn, ses izi) · tx_1 yazı (1,5–3,5 sn) · fx_1 shake@1000, fx_2 flash@2000 · B'de transform.x anahtarları.
        /// </summary>
        private static G43Project G43Build(Media a, bool withKeyframes = true)
        {
            var p = new G43Project { VideoA = a };
            p.VideoB = MakeMedia("g43b", "testsrc2=size=640x360:rate=30:duration=3", true);
            p.Png = Path.Combine(_dir, "g43_resim.png");
            p.Wav = Path.Combine(_dir, "g43_muzik.wav");
            if (!File.Exists(p.Png)) Ffmpeg("-f lavfi -i \"testsrc2=size=320x200:rate=1\" -frames:v 1 \"" + p.Png + "\"");
            if (!File.Exists(p.Wav)) Ffmpeg("-f lavfi -i \"sine=frequency=880:duration=4\" -ar 48000 -ac 2 \"" + p.Wav + "\"");

            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10)
            };
            form.Show();
            form.ClientSize = new Size(1280, 900);
            p.Form = form;
            EditorSession s = form.Session;
            Must43(s.Execute("setMedia", new JObject { ["path"] = a.Path, ["fps"] = a.Fps.ToString(), ["durationMs"] = a.DurationMs, ["width"] = a.Width, ["height"] = a.Height }), "setMedia");
            Must43(s.Execute("addMedia", new JObject { ["path"] = p.VideoB.Path, ["durationMs"] = p.VideoB.DurationMs, ["width"] = p.VideoB.Width, ["height"] = p.VideoB.Height, ["hasAudio"] = true }), "addMedia B");
            CommandResult cb = s.Execute("addClip", new JObject { ["media"] = "md_2", ["startMs"] = 1000 });
            Must43(cb, "addClip B");
            Track tb;
            s.Document.FindClip("cl_2", out tb);
            p.TrackB = tb.Id;
            Track ta;
            s.Document.FindClip("cl_1", out ta);
            p.TrackA = ta.Id;
            Must43(s.Execute("addMedia", new JObject { ["path"] = p.Png, ["kind"] = "image", ["width"] = 320, ["height"] = 200 }), "addMedia png");
            Must43(s.Execute("addClip", new JObject { ["media"] = "md_3", ["track"] = p.TrackB, ["startMs"] = 4500, ["durationMs"] = 3000 }), "addClip png");
            Must43(s.Execute("addMedia", new JObject { ["path"] = p.Wav, ["kind"] = "audio", ["durationMs"] = 4000 }), "addMedia wav");
            Must43(s.Execute("addClip", new JObject { ["media"] = "md_4", ["startMs"] = 500 }), "addClip wav");
            Track tau;
            s.Document.FindClip("cl_4", out tau);
            p.TrackAudio = tau.Id;
            CommandResult tx = s.Execute("addText", new JObject { ["text"] = "Merhaba dünya, bu bir deneme yazısı", ["startMs"] = 1500, ["durationMs"] = 2000 });
            Must43(tx, "addText");
            Track tt;
            s.Document.FindText("tx_1", out tt);
            p.TrackText = tt.Id;
            Must43(s.Execute(Shake(1000)), "shake");
            Must43(s.Execute(Flash(2000, 0.8)), "flash");
            if (withKeyframes)
            {
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "cl_2", ["path"] = "transform.x", ["tMs"] = 0, ["v"] = 0.3 }), "kf");
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "cl_2", ["path"] = "transform.x", ["tMs"] = 600, ["v"] = 0.7, ["ease"] = "smooth" }), "kf");
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "cl_2", ["path"] = "transform.x", ["tMs"] = 1200, ["v"] = 0.5 }), "kf");
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "cl_2", ["path"] = "transform.scale", ["tMs"] = 600, ["v"] = 1.2 }), "kf");
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "fx_1", ["path"] = "params.amplitude", ["tMs"] = 0, ["v"] = 10 }), "kf");
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "fx_1", ["path"] = "params.amplitude", ["tMs"] = 300, ["v"] = 40 }), "kf");
                Must43(s.Execute("setKeyframe", new JObject { ["id"] = "camera", ["path"] = "zoom", ["tMs"] = 800, ["v"] = 1.4 }), "kf");
            }
            form.Timeline.Height = 440;
            form.Timeline.PixelsPerSecond = 100;
            form.Timeline.ScrollMs = 0;
            form.Timeline.ModifierOverride = Keys.Alt;   // varsayılan: yapışma kapalı (kesin sayılar); yapışma testleri kendisi açar
            Pump(() => !form.Timeline.StripsLoading, 20000);
            Pump(() => false, 200);
            return p;
        }

        private static void RunG43Tests(Media landscape)
        {
            Section("G43) Çok izli zaman çizgisi");
            G43Project p = G43Build(landscape);
            try
            {
                G43Layout(p);
                G43Screens(p);
                G43Trim(p);
                G43MoveAndTracks(p);
                G43SplitDeleteDuplicate(p);
                G43Selection(p);
                G43Diamonds(p);
                G43TrackHeaders(p);
                G43AddMedia(p);
                G43Extras(p, landscape);
                G43bAll(p);
                G43cAll(p);
                G43Perf(p);
            }
            finally
            {
                p.Form.Close();
                Application.DoEvents();
            }
        }
    }
}
