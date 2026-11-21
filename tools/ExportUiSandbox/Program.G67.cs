using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI;
using MyProject.UI.Controls;

namespace ExportUiSandbox
{
    /// <summary>
    /// G67: dışa aktarma iletişiminde "Hazır ayar" (Özel · Instagram Reels · TikTok · YouTube Shorts · YouTube).
    /// Tıklamalar GERÇEK fare yolundan: WM_LBUTTONDOWN/UP doğrudan sekme kontrolüne gönderilir (kontrolün OnMouseDown'ı çalışır);
    /// ekran kilitli olsa da çalışır. Ekran görüntüsü (CopyFromScreen) kilitliyken PrintWindow yedeğine düşer, bilgi olarak yazılır.
    /// </summary>
    internal static partial class Program
    {

        private static IntPtr G67Lp(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); }

        /// <summary>Sekmenin i. hapına gerçek fare tıklaması (hareket + bas + bırak).</summary>
        private static void G67ClickPill(SegmentedTabs tabs, int index)
        {
            Rectangle r = tabs.PillRect(index);
            Point c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            SendMessage(tabs.Handle, 0x0200, IntPtr.Zero, G67Lp(c));        // WM_MOUSEMOVE
            SendMessage(tabs.Handle, 0x0201, (IntPtr)1, G67Lp(c));          // WM_LBUTTONDOWN
            SendMessage(tabs.Handle, 0x0202, IntPtr.Zero, G67Lp(c));        // WM_LBUTTONUP
            Application.DoEvents();
        }

        private static void T14_G67(Media m, ProjectDocument doc)
        {
            Section("14) G67 dışa aktarma hazır ayarları (Özel · Instagram Reels · TikTok · YouTube Shorts · YouTube)");
            string pngDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "G67_png");
            Directory.CreateDirectory(pngDir);

            using (var d = new TestDialog(doc, "g67"))
            {
                d.Show();
                Application.DoEvents();
                string[] expected = { "Özel", "Instagram Reels", "TikTok", "YouTube Shorts", "YouTube" };
                Check("Hazır ayar sekmeleri yazılı: " + string.Join(" · ", d.PresetTabs.Items), d.PresetTabs.Items.SequenceEqual(expected));
                Check("proje platformu yok → varsayılan Özel", d.PresetTabs.SelectedIndex == 0 && d.PresetNoteText == "");
                Check("sekmelerin hepsi iletişim genişliğine sığıyor (kırpılma yok)", d.PresetTabs.PreferredWidth <= d.PresetTabs.Width,
                    d.PresetTabs.PreferredWidth + " > " + d.PresetTabs.Width);

                ExportOptions custom = d.BuildOptions();
                Check("Özel = bugünkü davranış: CRF 18, kaynak boyutu, sınırlayıcı kapalı, ses yeniden kodlama yok",
                    custom.Crf == 18 && custom.MaxHeight == null && !custom.Limiter && !custom.ForceAudioReencode);
                Check("Özel'de çözünürlük ve kalite sekmeleri açık", d.ResolutionTabs.Enabled && d.QualityTabs.Enabled);

                // Gerçek tıklamalarla her hazır ayar: tablo (ExportPresets) ile aynı sayılar
                var want = new[] { new { I = 1, Name = "reels", H = 1920, Crf = 20 }, new { I = 2, Name = "tiktok", H = 1920, Crf = 20 },
                                   new { I = 3, Name = "tiktok", H = 1920, Crf = 20 }, new { I = 4, Name = "youtube", H = 1080, Crf = 18 } };
                foreach (var w in want)
                {
                    G67ClickPill(d.PresetTabs, w.I);
                    ExportOptions o = d.BuildOptions();
                    ExportPresets.Preset table = ExportPresets.Find(w.Name);
                    Check("tık '" + expected[w.I] + "': MaxHeight " + w.H + ", CRF " + w.Crf + ", sınırlayıcı açık, ses AAC 192k (tablodan)",
                        d.PresetTabs.SelectedIndex == w.I && o.MaxHeight == w.H && o.Crf == w.Crf && o.Limiter && o.ForceAudioReencode && table != null && table.MaxHeight == w.H && table.Crf == w.Crf,
                        "seçili " + d.PresetTabs.SelectedIndex + ", " + o.MaxHeight + ", crf " + o.Crf);
                    Check("  '" + expected[w.I] + "' seçiliyken çözünürlük/kalite kapalı, özet satırı '" + w.H + "' ve 'CRF " + w.Crf + "' yazıyor",
                        !d.ResolutionTabs.Enabled && !d.QualityTabs.Enabled && d.PresetNoteText.Contains(w.H.ToString()) && d.PresetNoteText.Contains("CRF " + w.Crf), d.PresetNoteText);
                }
                G67ClickPill(d.PresetTabs, 0);
                ExportOptions back = d.BuildOptions();
                Check("tekrar Özel: sekmeler yeniden açık, seçenekler yine bugünkü (CRF 18, sınırlayıcı kapalı)",
                    d.ResolutionTabs.Enabled && d.QualityTabs.Enabled && back.Crf == 18 && !back.Limiter && back.MaxHeight == null && d.PresetNoteText == "");
                // Bilerek-boz: YouTube ile Reels AYNI olamaz (kontrol yanlış beklentiyi yakalar), Özel ile Reels da aynı olamaz
                G67ClickPill(d.PresetTabs, 4);
                ExportOptions yt = d.BuildOptions();
                G67ClickPill(d.PresetTabs, 1);
                ExportOptions rl = d.BuildOptions();
                Check("bilerek-boz: YouTube (1080) ve Reels (1920) farklı yükseklik verir; Reels Özel'den farklı (sınırlayıcı)",
                    yt.MaxHeight == 1080 && rl.MaxHeight == 1920 && yt.MaxHeight != rl.MaxHeight && rl.Limiter && !custom.Limiter);

                // Ekran görüntüleri: Reels seçili
                string darkPng = System.IO.Path.Combine(_dir, "screen_g67_export_dark.png");
                UiTheme.SetTheme(ThemeKind.Dark);
                string how = SandboxShared.ScreenCapture.Capture(d, darkPng, Application.DoEvents);
                Console.WriteLine("   screen_g67_export_dark.png (" + how + ")");
                UiTheme.SetTheme(ThemeKind.Light);
                string lightPng = System.IO.Path.Combine(_dir, "screen_g67_export_light.png");
                how = SandboxShared.ScreenCapture.Capture(d, lightPng, Application.DoEvents);
                Console.WriteLine("   screen_g67_export_light.png (" + how + ")");
                UiTheme.SetTheme(ThemeKind.Dark);
                if (how.StartsWith("PrintWindow", StringComparison.Ordinal))
                    Console.WriteLine("BİLGİ  ekran kilitli/pencere örtülü: CopyFromScreen yerine PrintWindow görüntüsü kaydedildi; BM kilitsiz koşsun.");
                foreach (string f in new[] { darkPng, lightPng })
                {
                    File.Copy(f, System.IO.Path.Combine(pngDir, System.IO.Path.GetFileName(f)), true);
                    Console.WriteLine("   PNG: " + System.IO.Path.Combine(pngDir, System.IO.Path.GetFileName(f)));
                }
                Check("ekran görüntüleri yazıldı (koyu + açık)", File.Exists(darkPng) && File.Exists(lightPng) && new FileInfo(darkPng).Length > 5000);
            }

            // Proje platformu varsayılan olur (G46)
            ProjectDocument tt = MakeDoc(m, "{\"command\":\"setPlatform\",\"args\":{\"preset\":\"shorts\"}}");
            using (var d = new TestDialog(tt, "g67"))
                Check("proje platformu 'shorts' → varsayılan 'YouTube Shorts' (indeks 3), özet satırı dolu",
                    tt.Platform == "shorts" && d.PresetTabs.SelectedIndex == 3 && d.PresetNoteText.Contains("1920") && d.BuildOptions().MaxHeight == 1920,
                    tt.Platform + " / " + d.PresetTabs.SelectedIndex);
            ProjectDocument sq = MakeDoc(m, "{\"command\":\"setPlatform\",\"args\":{\"preset\":\"square\"}}");
            using (var d = new TestDialog(sq, "g67"))
                Check("bilerek-boz: platform 'square' (hazır ayarı yok) → Özel kalır", sq.Platform == "square" && d.PresetTabs.SelectedIndex == 0 && d.BuildOptions().Crf == 18);

            // Gerçek dışa aktarma: TikTok hazır ayarıyla (kaynak 720p, büyütmez)
            string mp4 = System.IO.Path.Combine(_dir, "g67_tiktok.mp4");
            using (var d = new TestDialog(doc, "g67"))
            {
                d.OutputPath = mp4;
                d.Show();
                Application.DoEvents();
                G67ClickPill(d.PresetTabs, 2);
                ExportResult r = Pump(Start(d), null);
                Check("TikTok hazır ayarıyla dışa aktarma başarılı, dosya var, durum 'Bitti'", r.Ok && File.Exists(mp4) && d.StatusText.Contains("Bitti"),
                    string.Join("; ", r.Errors.Select(e => e.ToString())));
                if (File.Exists(mp4))
                {
                    MyProject.Video.VideoInfo vi = MyProject.Video.VideoInfo.Probe(mp4);
                    Check("çıktı kaynaktan büyütülmedi (" + vi.DisplayWidth + "x" + vi.DisplayHeight + " ≤ 1280x720)", vi.DisplayHeight <= m.Height && vi.DisplayWidth <= m.Width);
                }
            }
        }
    }
}
