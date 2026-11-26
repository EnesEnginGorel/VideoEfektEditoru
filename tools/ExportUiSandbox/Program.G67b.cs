using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Render;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Editor;

namespace ExportUiSandbox
{
    /// <summary>
    /// G67-b: (a) hazır ayar seçilince Kalite/Çözünürlük hazır ayarın DEĞERİNİ gösterir ve kilitlenir, Özel'e dönünce elle seçim geri gelir;
    /// (e) geçiş küçük resimlerinde ad etiketi 14 geçişin hepsinde WCAG ≥ 4,5:1; (f) SegmentedTabs hap iç boşluğu belirteçten.
    /// Tıklamalar gerçek fare yolundan (WM_LBUTTONDOWN/UP doğrudan sekmeye; ekran kilitliyken de çalışır).
    /// </summary>
    internal static partial class Program
    {
        private static void T15_G67b(Media m, ProjectDocument doc)
        {
            Section("15) G67-b (a) hazır ayar → Kalite/Çözünürlük değerleri görünür, kilitli; Özel'e dönünce seçim geri gelir");
            string pngDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "G67b_png");
            Directory.CreateDirectory(pngDir);

            using (var d = new TestDialog(doc, "g67b"))
            {
                d.Show();
                Application.DoEvents();
                List<string> resBefore = new List<string>(d.ResolutionTabs.Items);
                List<string> qualBefore = new List<string>(d.QualityTabs.Items);
                Check("başlangıç (Özel): ipucu görünmez, kalite 3 + çözünürlük ≥ 1 seçenek", !d.PresetHintsVisible && qualBefore.Count == 3 && resBefore.Count >= 1);

                // Kullanıcının ÖZEL seçimi: kalite = "Küçük dosya (CRF 28)" (indeks 2), çözünürlük = ilk sekme
                G67ClickPill(d.QualityTabs, 2);
                G67ClickPill(d.ResolutionTabs, 0);
                ExportOptions custom = d.BuildOptions();
                Check("kurulum: Özel seçim CRF 28 ve ilk çözünürlük", custom.Crf == 28 && d.QualityTabs.SelectedIndex == 2 && d.ResolutionTabs.SelectedIndex == 0);

                G67ClickPill(d.PresetTabs, 1);   // Instagram Reels (CRF 20, ≤ 1920)
                ExportOptions reels = d.BuildOptions();
                Check("Reels: kalite sekmesi 'CRF 20 (hazır ayar)', çözünürlük '≤ 1920p (hazır ayar)' gösteriyor",
                    d.QualityTabs.Items.Count == 1 && d.QualityTabs.Items[0] == "CRF 20 (hazır ayar)"
                    && d.ResolutionTabs.Items.Count == 1 && d.ResolutionTabs.Items[0] == "≤ 1920p (hazır ayar)",
                    string.Join("|", d.QualityTabs.Items) + " / " + string.Join("|", d.ResolutionTabs.Items));
                Check("Reels: sekmeler kilitli (soluk) ve 'Hazır ayardan' ipucu görünür", !d.QualityTabs.Enabled && !d.ResolutionTabs.Enabled && d.PresetHintsVisible);
                Check("Reels: ses satırı AAC 192k + sınırlayıcıyı yazıyor", d.AudioNoteText.Contains("AAC 192k") && d.AudioNoteText.Contains("sınırlayıcı"), d.AudioNoteText);
                Check("Reels: gönderilen ExportOptions DEĞİŞMEDİ (MaxHeight 1920, CRF 20, sınırlayıcı, ses yeniden kodlama)",
                    reels.MaxHeight == 1920 && reels.Crf == 20 && reels.Limiter && reels.ForceAudioReencode);

                // Kilitliyken gerçek tık sekmeyi değiştirmemeli
                G67ClickPill(d.QualityTabs, 0);
                Check("kilitli kalite sekmesine tık seçimi/öğeyi bozmaz", d.QualityTabs.Items.Count == 1 && d.BuildOptions().Crf == 20);

                // Hazır ayardan hazır ayara: eski elle seçim bozulmadan saklı kalır
                G67ClickPill(d.PresetTabs, 4);   // YouTube: CRF 18, ≤ 1080
                Check("YouTube: 'CRF 18 (hazır ayar)' ve '≤ 1080p (hazır ayar)'", d.QualityTabs.Items[0] == "CRF 18 (hazır ayar)" && d.ResolutionTabs.Items[0] == "≤ 1080p (hazır ayar)");

                // PNG: Reels seçili (koyu + açık)
                G67ClickPill(d.PresetTabs, 1);
                UiTheme.SetTheme(ThemeKind.Dark);
                string darkPng = System.IO.Path.Combine(_dir, "screen_g67b_export_reels_dark.png");
                string how = SandboxShared.ScreenCapture.Capture(d, darkPng, Application.DoEvents);
                UiTheme.SetTheme(ThemeKind.Light);
                string lightPng = System.IO.Path.Combine(_dir, "screen_g67b_export_reels_light.png");
                how = SandboxShared.ScreenCapture.Capture(d, lightPng, Application.DoEvents);
                UiTheme.SetTheme(ThemeKind.Dark);
                G67bCopyPngs(pngDir, how, darkPng, lightPng);

                G67ClickPill(d.PresetTabs, 0);   // Özel'e dön
                ExportOptions back = d.BuildOptions();
                Check("Özel'e dönünce çözünürlük/kalite öğeleri eski haline geldi",
                    d.QualityTabs.Items.SequenceEqual(qualBefore) && d.ResolutionTabs.Items.SequenceEqual(resBefore));
                Check("Özel'e dönünce kullanıcının son seçimi geri geldi (kalite CRF 28, çözünürlük ilk sekme)",
                    d.QualityTabs.SelectedIndex == 2 && d.ResolutionTabs.SelectedIndex == 0 && back.Crf == 28 && !back.Limiter);
                Check("Özel'e dönünce sekmeler açık, ipucu gizli, ses notu eski", d.QualityTabs.Enabled && d.ResolutionTabs.Enabled && !d.PresetHintsVisible && !d.AudioNoteText.Contains("AAC"));
                // bilerek-boz: elle seçim varsayılana (0) sıfırlansaydı bu kontrol kalırdı → seçim gerçekten 2 ve varsayılandan farklı
                Check("bilerek-boz: geri gelen seçim varsayılandan (Yüksek, indeks 0) FARKLI olduğu için 'geri geldi' kontrolü ayırt edici", d.QualityTabs.SelectedIndex != 0 && qualBefore.Count == 3);
            }

            T15b_Transitions(pngDir);
            T15c_PillPadding();
        }

        private static void G67bCopyPngs(string pngDir, string how, params string[] files)
        {
            foreach (string f in files)
            {
                Console.WriteLine("   " + System.IO.Path.GetFileName(f) + " (" + how + ")");
                File.Copy(f, System.IO.Path.Combine(pngDir, System.IO.Path.GetFileName(f)), true);
            }
            if (how.StartsWith("PrintWindow", StringComparison.Ordinal))
                Console.WriteLine("BİLGİ  ekran kilitli/pencere örtülü: CopyFromScreen yerine PrintWindow görüntüsü kaydedildi; BM kilitsiz koşsun.");
            Check("PNG yazıldı: " + string.Join(", ", files.Select(System.IO.Path.GetFileName)), files.All(f => File.Exists(f) && new FileInfo(f).Length > 5000));
        }

        // ---------------------------------------------------------------- (e) geçiş küçük resmi etiketi

        private static void T15b_Transitions(string pngDir)
        {
            Section("15b) G67-b (e) geçiş küçük resmi: ad etiketi her geçişte okunur (WCAG ≥ " + UiTheme.ThumbLabelMinContrast + ":1)");
            string[] codes = TransitionLibrary.Codes.ToArray();
            Check("eski 14 geçiş eski sırasıyla başta, toplam ≥ 14", codes.Length >= 14 && codes.Take(14).SequenceEqual(new[] { "fade", "dipblack", "dipwhite", "push", "slide", "wipe", "circle", "zoomin", "zoomout", "spin", "whip", "glitch", "paint", "shatter" }), codes.Length.ToString());
            double worstAll = double.MaxValue; string worstCode = "";
            foreach (string code in codes)
            {
                double c = TransitionThumbRenderer.MeasureWorstLabelContrast(code, UiTheme.ThumbWidth, UiTheme.ThumbHeight);
                if (c < worstAll) { worstAll = c; worstCode = code; }
                Check("etiket kontrastı '" + code + "' (ilerleme 0…1 en kötüsü) = " + c.ToString("0.0", CultureInfo.InvariantCulture) + ":1 ≥ " + UiTheme.ThumbLabelMinContrast, c >= UiTheme.ThumbLabelMinContrast);
            }
            Console.WriteLine("   en düşük kontrast: " + worstAll.ToString("0.00", CultureInfo.InvariantCulture) + ":1 (" + worstCode + ")");

            // bilerek-boz: şerit olmasaydı (saydamlık 0) beyaz yazı beyaz zeminde kaybolur → kontrast ≈ 1:1, kapıyı GEÇEMEZ
            int w = UiTheme.ThumbWidth, h = UiTheme.ThumbHeight;
            byte[] white = new byte[w * h * 4];
            for (int i = 0; i < white.Length; i++) white[i] = 255;
            double without = TransitionThumbRenderer.LabelContrast(white, w, h, 0.0);
            double with = TransitionThumbRenderer.LabelContrast(white, w, h);
            Check("bilerek-boz: beyaz resimde ŞERİTSİZ etiket kontrastı " + without.ToString("0.0", CultureInfo.InvariantCulture) + ":1 < 4,5 (dipwhite sorunu tekrarlanır)", without < UiTheme.ThumbLabelMinContrast);
            Check("beyaz resimde ŞERİTLİ etiket kontrastı " + with.ToString("0.0", CultureInfo.InvariantCulture) + ":1 ≥ 4,5", with >= UiTheme.ThumbLabelMinContrast);

            // Çizilen piksel: beyaz resmin alt şeridi gerçekten koyulaştı, üst kısım beyaz kaldı
            byte[] drawn = (byte[])white.Clone();
            TransitionThumbRenderer.DrawNameBand(drawn, w, h, "Beyaza Geçiş");
            int bottom = ((h - 2) * w + 2) * 4, top = (2 * w + 2) * 4;
            Check("DrawNameBand: alt şerit koyulaştı, üst kısım beyaz kaldı", drawn[bottom] < 120 && drawn[bottom + 1] < 120 && drawn[top] == 255 && drawn[top + 1] == 255);

            // PNG: Geçişler sekmesi koyu + açık
            using (var f = new Form { ClientSize = new Size(UiTheme.SidePanelWidth + UiTheme.LabelWidth, 640), StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = false })
            {
                var view = new TransitionsView();
                f.Controls.Add(view);
                UiTheme.Apply(f);
                view.Visible = true;
                f.Show();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (view.ThumbnailCount < codes.Length && sw.Elapsed.TotalSeconds < 60) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                Check("bütün geçiş küçük resimleri geldi (≥ 14)", view.ThumbnailCount >= 14 && view.ThumbnailCount == codes.Length, view.ThumbnailCount + "/" + codes.Length);
                string how = "";
                var files = new List<string>();
                foreach (ThemeKind kind in new[] { ThemeKind.Dark, ThemeKind.Light })
                {
                    UiTheme.SetTheme(kind);
                    UiTheme.Apply(f);
                    Application.DoEvents();
                    string png = System.IO.Path.Combine(_dir, "screen_g67b_transitions_" + (kind == ThemeKind.Dark ? "dark" : "light") + ".png");
                    how = SandboxShared.ScreenCapture.Capture(f, png, Application.DoEvents);
                    files.Add(png);
                }
                UiTheme.SetTheme(ThemeKind.Dark);
                G67bCopyPngs(pngDir, how, files.ToArray());
            }
        }

        // ---------------------------------------------------------------- (f) hap iç boşluğu

        private static void T15c_PillPadding()
        {
            Section("15c) G67-b (f) SegmentedTabs: hap iç boşluğu UiTheme.PillPaddingX belirtecinden; editör sol panel metinleri kırpılmaz");
            string[] items = { "Efekt", "Ayar", "Kombo", "Geçiş" };
            using (var f = new Form { ClientSize = new Size(UiTheme.SidePanelWidth, 80), ShowInTaskbar = false })
            {
                var tabs = new SegmentedTabs { Dock = DockStyle.Top };
                foreach (string s in items) tabs.Items.Add(s);
                f.Controls.Add(tabs);
                f.Show();
                Application.DoEvents();
                bool padOk = true;
                for (int i = 0; i < items.Length; i++)
                {
                    int textW = TextRenderer.MeasureText(items[i], UiTheme.BoldFont, new Size(int.MaxValue, tabs.Height),
                        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                    padOk &= tabs.PillRect(i).Width == textW + 2 * UiTheme.PillPaddingX;
                }
                Check("hap genişliği = metin + 2 × PillPaddingX (" + UiTheme.PillPaddingX + " px)", padOk);
                Check("Efekt · Ayar · Kombo · Geçiş haplarının hepsi sol panel genişliğinde sığıyor (kırpılma yok)", tabs.PreferredWidth <= UiTheme.SidePanelWidth,
                    tabs.PreferredWidth + " > " + UiTheme.SidePanelWidth);
                // bilerek-boz: belirteç iki katı olsaydı hap daha geniş olurdu → ölçüt belirteçle bağlı
                int textW0 = TextRenderer.MeasureText(items[0], UiTheme.BoldFont, new Size(int.MaxValue, tabs.Height),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                Check("bilerek-boz: belirteç yerine sabit 2×(PillPaddingX×2) varsayımı tutmaz", tabs.PillRect(0).Width != textW0 + 4 * UiTheme.PillPaddingX);
            }
        }
    }
}
