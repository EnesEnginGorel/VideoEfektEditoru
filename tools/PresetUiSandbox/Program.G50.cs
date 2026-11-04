using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace PresetUiSandbox
{
    // G50: zarf kartı (iki eğri düğmesi + nabız), eğri galerisi (klavye/fare), Bezier düzenleyici, ekran görüntüleri.
    internal static partial class Program
    {
        private const int WM_KEYDOWN = 0x0100, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_MOUSEMOVE = 0x0200;

        private static void SendKey(Control c, Keys key)
        {
            SendMessage(c.Handle, WM_KEYDOWN, (IntPtr)(int)key, IntPtr.Zero);
        }

        private static void RunG50Checks(EffectDescriptor shake)
        {
            Console.WriteLine();
            Console.WriteLine("== G50: eğri kütüphanesi arayüzü ==");

            using (var f = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Width = 420, Height = 760 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                f.Show();
                panel.Bind(shake, null);
                Pump(() => false, 100);

                // --- Varsayılan görünüm: eski JSON ile aynı (yeni alan yok)
                JObject envDefault = (JObject)panel.GetValues()["envelope"];
                Check("G50-1. Varsayılan zarf: attackCurve = outQuad, sönüm exp; JSON'da attackCurve/holdPulse YOK (eski biçim aynı)",
                    panel.AttackCurve == "outQuad" && panel.DecayCurve == "exp" && envDefault["attackCurve"] == null && envDefault["holdPulse"] == null && envDefault.Properties().Count() == 4,
                    envDefault.ToString());
                Check("G50-2. İki eğri düğmesi: yükseliş 'outQuad', sönüm 'exp' gösteriyor; nabız kapalı, Hz/Derinlik satırları gizli",
                    panel.AttackCurveButton.Curve == "outQuad" && panel.DecayCurveButton.Curve == "exp" && !panel.PulseToggle.Checked);
                int heightOff = panel.EnvelopeCardHeight;

                // --- Eğri seçimi → değer JSON'u
                int changes = 0;
                panel.ValuesChanged += (s, e) => changes++;
                panel.SetCurve(true, "outElastic");
                JObject env2 = (JObject)panel.GetValues()["envelope"];
                Check("G50-3. Yükseliş eğrisi outElastic → GetValues.attackCurve + grafik + düğme aynı, 1 ValuesChanged (" + changes + ")",
                    (string)env2["attackCurve"] == "outElastic" && panel.Graph.AttackCurve == "outElastic" && panel.AttackCurveButton.Curve == "outElastic" && changes == 1);
                Check("G50-4. Aşmalı eğri: grafik dikey ölçeği 1,25'e uzadı (kırpma sınırı görünür), eski eğride 1,0 (" + panel.Graph.ValueMax + ")",
                    panel.Graph.ValueMax == EnvelopeSpec.MaxValue);
                panel.SetCurve(false, "outCubic");
                Check("G50-5. Sönüm eğrisi outCubic → JSON curve = outCubic (sönüm), attackCurve korunur",
                    (string)panel.GetValues()["envelope"]["curve"] == "outCubic" && (string)panel.GetValues()["envelope"]["attackCurve"] == "outElastic");
                panel.SetCurve(true, "outQuad");
                panel.SetCurve(false, "exp");
                Check("G50-6. Eğriler varsayılana dönünce JSON'dan attackCurve KALKAR; ölçek yine 1,0",
                    ((JObject)panel.GetValues()["envelope"])["attackCurve"] == null && panel.Graph.ValueMax == 1.0);

                // --- Nabız
                changes = 0;
                panel.PulseToggle.Checked = true;
                panel.PulseHzBox.Value = 6;
                panel.PulseDepthBox.Value = 0.4;
                JObject pulse = (JObject)panel.GetValues()["envelope"]["holdPulse"];
                Check("G50-7. Nabız açık: holdPulse {hz 6, depth 0,4, shape sine} JSON'a girer, grafik nabzı çizer",
                    pulse != null && (double)pulse["hz"] == 6 && Math.Abs((double)pulse["depth"] - 0.4) < 1e-9 && (string)pulse["shape"] == "sine"
                    && panel.Graph.HoldPulse != null && changes >= 1, pulse == null ? "yok" : pulse.ToString());
                Check("G50-8. Nabız açılınca kart uzar (" + heightOff + " → " + panel.EnvelopeCardHeight + " px)", panel.EnvelopeCardHeight > heightOff);
                Check("G50-9. Hz kaydırıcısı 0,5–15 aralığında (Nyquist sınırı)", panel.PulseHzBox.Minimum == 0.5 && panel.PulseHzBox.Maximum == 15);
                panel.PulseShapeTabs.SelectedIndex = 1;
                Check("G50-10. Dalga 'Kare' → JSON shape = square", (string)panel.GetValues()["envelope"]["holdPulse"]["shape"] == "square");

                // JSON ↔ panel gidiş-dönüş (yeni alanlarla)
                JObject src = JObject.Parse("{\"schemaVersion\":1,\"params\":{},\"envelope\":{\"attackMs\":60,\"holdMs\":300,\"decayMs\":400,\"curve\":\"inOutSine\",\"attackCurve\":\"cubic-bezier(0.3, -0.5, 0.7, 1.5)\",\"holdPulse\":{\"hz\":9,\"depth\":0.25,\"shape\":\"sine\"}}}");
                panel.Bind(shake, src);
                PresetValues back = PresetValues.Parse(panel.GetValues().ToString(), shake);
                PresetValues orig = PresetValues.Parse(src.ToString(), shake);
                Check("G50-11. Yeni alanlı JSON → Bind → GetValues → aynı zarf (Bezier yükseliş + nabız dahil)",
                    back.Envelope.AttackCurve == orig.Envelope.AttackCurve && back.Envelope.Curve == "inOutSine" && back.Envelope.HoldPulse != null
                    && back.Envelope.HoldPulse.Hz == 9 && Math.Abs(back.Envelope.HoldPulse.Depth - 0.25) < 1e-9 && panel.PulseToggle.Checked,
                    panel.GetValues().ToString());

                // Eski dört alanlı JSON → varsayılan eğri + nabız kapalı (bilerek-boz: yeni alansız girdi yeni durumu SIZDIRMAMALI)
                panel.Bind(shake, JObject.Parse("{\"schemaVersion\":1,\"params\":{},\"envelope\":{\"attackMs\":40,\"holdMs\":0,\"decayMs\":300,\"curve\":\"smooth\"}}"));
                Check("G50-12. bilerek-boz: eski 4 alanlı JSON Bind → outQuad + nabız KAPALI (önceki öğenin nabzı sızmadı)",
                    panel.AttackCurve == "outQuad" && panel.DecayCurve == "smooth" && !panel.PulseToggle.Checked && ((JObject)panel.GetValues()["envelope"]).Properties().Count() == 4);
                panel.Bind(shake, JObject.Parse("{\"schemaVersion\":1,\"params\":{},\"envelope\":{\"attackCurve\":\"outQuadd\"}}"));
                Check("G50-13. bilerek-boz: yanlış eğri adlı JSON paneli ÇÖKERTMEZ, varsayılana döner (outQuad)", panel.AttackCurve == "outQuad");

                // Eski API: CurveTabs hâlâ dört klasik sönüm eğrisini ayarlar
                panel.Bind(shake, null);
                panel.CurveTabs.SelectedIndex = 1;
                Check("G50-14. Eski API: CurveTabs = linear → sönüm eğrisi linear, düğme 'linear'", panel.DecayCurve == "linear" && panel.DecayCurveButton.Curve == "linear");
                f.Close();
            }

            RunG50Gallery(shake);
            RunG50Screens(shake);
        }

        private static void RunG50Gallery(EffectDescriptor shake)
        {
            using (var f = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(100, 100), Width = 420, Height = 760 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                f.Show();
                panel.Bind(shake, null);
                Pump(() => false, 100);

                EasingPopup popup = panel.OpenCurveGallery(true);
                Pump(() => false, 100);
                EasingGallery gal = popup.Gallery;
                Check("G50-15. Galeri açıldı: 36 hücre (5 klasik + 30 Penner + Özel…), son hücre 'Özel…'", gal.CellCount == 36 && gal.CellName(35) == null && gal.CellName(0) == "linear");
                Check("G50-16. Satırlar: 1. satır linear/smooth/exp, 2. satır bounce/step, sonra sine…bounce × in/out/inOut, en sonda Özel…",
                    gal.CellName(1) == "smooth" && gal.CellName(3) == "bounce" && gal.CellName(4) == "step" && gal.CellName(5) == "inSine" && gal.CellName(6) == "outSine"
                    && gal.CellName(7) == "inOutSine" && gal.CellName(34) == "inOutBounce" && gal.CellName(35) == null);

                // Seçili hücre: şimdiki eğri (outQuad)
                int cur = gal.IndexOf("outQuad");
                Check("G50-17. Şimdiki eğri 'outQuad' galeride odaklı hücre (" + cur + ")", cur >= 0 && gal.FocusIndex == cur);

                // Hücre üstüne gelince ipucu Describe
                gal.SetHover(gal.IndexOf("outBack"));
                Check("G50-18. Üstüne gelinen hücre: ipucu eğrinin Türkçe açıklaması ('outBack: ... aşıp ...')", gal.TipText.StartsWith("outBack:") && gal.TipText.Contains("aşıp"), gal.TipText);
                gal.SetHover(-1);

                // Klavye: Sağ ok → bir sonraki hücre, Enter → seç
                int before = gal.FocusIndex;
                gal.Focus();
                SendKey(gal, Keys.Right);
                int afterRight = gal.FocusIndex;
                string expected = gal.CellName(afterRight);
                SendKey(gal, Keys.Enter);
                Pump(() => panel.AttackCurve == expected, 500);
                Check("G50-19. Klavye: → odak " + before + "→" + afterRight + ", Enter → yükseliş eğrisi '" + expected + "'", afterRight == before + 1 && panel.AttackCurve == expected, panel.AttackCurve);
                Pump(() => panel.Popup == null || panel.Popup.IsDisposed, 1000);
                Check("G50-20. Seçimden sonra galeri kapandı", panel.Popup == null);

                // Fare: hücre ortasına tıkla
                popup = panel.OpenCurveGallery(false);
                Pump(() => false, 100);
                gal = popup.Gallery;
                int target = gal.IndexOf("inOutElastic");
                Rectangle r = gal.CellRect(target);
                SendMouse(gal, WM_LBUTTONDOWN, 1, r.Left + r.Width / 2, r.Top + r.Height / 2);
                SendMouse(gal, WM_LBUTTONUP, 0, r.Left + r.Width / 2, r.Top + r.Height / 2);
                Pump(() => false, 200);
                Check("G50-21. Fare: 'inOutElastic' hücresine tık → sönüm eğrisi (JSON curve) = inOutElastic",
                    panel.DecayCurve == "inOutElastic" && (string)panel.GetValues()["envelope"]["curve"] == "inOutElastic", panel.DecayCurve);

                // Esc: vazgeç
                popup = panel.OpenCurveGallery(true);
                Pump(() => false, 100);
                string kept = panel.AttackCurve;
                SendKey(popup.Gallery, Keys.Escape);
                Pump(() => panel.Popup == null || panel.Popup.IsDisposed, 1000);
                Check("G50-22. Esc: galeri kapanır, eğri DEĞİŞMEZ (" + kept + ")", panel.AttackCurve == kept && panel.Popup == null);

                // Özel… → BezierEditor
                popup = panel.OpenCurveGallery(true);
                Pump(() => false, 100);
                gal = popup.Gallery;
                gal.ChooseIndex(35);
                Pump(() => false, 100);
                BezierEditor bez = gal.Bezier;
                Check("G50-23. 'Özel…' → Bezier düzenleyici açıldı (iki tutamak, 4 sayı kutusu, 4 hazır düğme)",
                    gal.InBezierMode && bez != null && bez.NumberBoxes.Length == 4 && bez.PresetButtons.Length == 4);

                int live = 0, commits = 0;
                bez.ValueChanged += (s, e) => live++;
                bez.ValueCommitted += (s, e) => commits++;
                PointF p1 = bez.HandleCenter(0);
                SendMouse(bez, WM_LBUTTONDOWN, 1, (int)p1.X, (int)p1.Y);
                for (int i = 1; i <= 8; i++) SendMouse(bez, WM_MOUSEMOVE, 1, (int)p1.X + i * 4, (int)p1.Y - i * 6);
                SendMouse(bez, WM_LBUTTONUP, 0, (int)p1.X + 32, (int)p1.Y - 48);
                Pump(() => false, 100);
                Check("G50-24. Tutamak P1 sürüklendi: " + live + " canlı değişim, TAM 1 ValueCommitted (" + commits + "); metin '" + bez.Value + "'",
                    live >= 2 && commits == 1 && bez.Value.StartsWith("cubic-bezier(") && bez.X1 > 0.25 && bez.Y1 > 0.1);
                Check("G50-25. Panel eğrisi = Bezier metni, sayı kutuları ve metin kutusu aynı değer",
                    panel.AttackCurve == bez.Value && bez.TextField.Text == bez.Value && Math.Abs((double)bez.NumberBoxes[0].Value - bez.X1) < 1e-9
                    && (string)panel.GetValues()["envelope"]["attackCurve"] == bez.Value, panel.AttackCurve + " | " + bez.Value);

                // x kıstırma: tutamağı çok sağa ve çok yukarı sürükle
                p1 = bez.HandleCenter(0);
                SendMouse(bez, WM_LBUTTONDOWN, 1, (int)p1.X, (int)p1.Y);
                SendMouse(bez, WM_MOUSEMOVE, 1, (int)p1.X + 500, (int)p1.Y - 900);
                SendMouse(bez, WM_LBUTTONUP, 0, (int)p1.X + 500, (int)p1.Y - 900);
                Check("G50-26. bilerek-boz: tutamak alanın dışına sürüklenince x1 ≤ 1 ve y1 ≤ 2'ye KIRPILIR (x1=" + bez.X1 + ", y1=" + bez.Y1 + ")", bez.X1 == 1.0 && bez.Y1 == 2.0);
                string err;
                Check("G50-27. bilerek-boz: x1 = 1,5 yazan geçersiz metin Easing'te REDDEDİLİR; düzenleyicinin ürettiği metin KABUL",
                    !Easing.IsValid("cubic-bezier(1.5, 0, 0.5, 1)", out err) && Easing.IsValid(bez.Value, out err), err);

                bez.PresetButtons[3].PerformClick();
                Check("G50-28. Hazır 'ease-in-out' → cubic-bezier(0.42, 0, 0.58, 1)", bez.Value == "cubic-bezier(0.42, 0, 0.58, 1)" && panel.AttackCurve == bez.Value, bez.Value);
                Check("G50-29. Eğri düğmesi özel eğriyi 'Özel Bezier' olarak gösterir", panel.AttackCurveButton.DisplayName == "Özel Bezier");

                panel.CloseCurveGallery();
                Pump(() => false, 100);
                f.Close();
            }
        }

        private static void RunG50Screens(EffectDescriptor shake)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PresetUiSandbox");
            Directory.CreateDirectory(dir);
            JObject values = JObject.Parse("{\"schemaVersion\":1,\"params\":{},\"envelope\":{\"attackMs\":120,\"holdMs\":420,\"decayMs\":500,\"curve\":\"outCubic\",\"attackCurve\":\"outElastic\",\"holdPulse\":{\"hz\":6,\"depth\":0.4,\"shape\":\"sine\"}}}");

            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                string suffix = ThemeSuffix(theme);

                // 1) zarf kartı, nabız açık
                using (var f = new Form { Text = "Zarf kartı (G50)", Width = 420, Height = 780 })
                using (var panel = new ParamPanel { Dock = DockStyle.Fill })
                {
                    f.Controls.Add(panel);
                    UiTheme.Apply(f);
                    panel.Bind(shake, values);
                    string png = Path.Combine(dir, "screen_g50_envelope" + suffix + ".png");
                    string how = SandboxShared.ScreenCapture.Capture(f, png, Application.DoEvents);
                    Check("G50-S1. screen_g50_envelope" + suffix + ".png (nabız açık, outElastic yükseliş): " + how, File.Exists(png) && new FileInfo(png).Length > 2000, png);
                    f.Close();
                }

                // 2) galeri açık, üstüne gelinmiş hücre (outBack)
                using (var f = new Form { Text = "Galeri sahibi", Width = 420, Height = 300, StartPosition = FormStartPosition.Manual })
                using (var panel = new ParamPanel { Dock = DockStyle.Fill })
                {
                    f.Controls.Add(panel);
                    UiTheme.Apply(f);
                    panel.Bind(shake, values);
                    f.Show();
                    Pump(() => false, 100);
                    EasingPopup popup = panel.OpenCurveGallery(true);
                    popup.Gallery.SetHover(popup.Gallery.IndexOf("outBack"));
                    Pump(() => false, 520);   // nokta animasyonu yolun ortasında
                    string png = Path.Combine(dir, "screen_g50_gallery" + suffix + ".png");
                    string how = SandboxShared.ScreenCapture.Capture(popup, png, Application.DoEvents);
                    Check("G50-S2. screen_g50_gallery" + suffix + ".png (outBack hücresine gelinmiş): " + how, File.Exists(png) && new FileInfo(png).Length > 2000, png);
                    panel.CloseCurveGallery();
                    f.Close();
                }

                // 3) Bezier düzenleyici
                using (var f = new Form { Text = "Bezier düzenleyici (G50)", Width = 420, Height = 300, StartPosition = FormStartPosition.Manual })
                using (var panel = new ParamPanel { Dock = DockStyle.Fill })
                {
                    f.Controls.Add(panel);
                    UiTheme.Apply(f);
                    panel.Bind(shake, null);
                    f.Show();
                    Pump(() => false, 100);
                    EasingPopup popup = panel.OpenCurveGallery(true);
                    popup.Gallery.ShowBezier("cubic-bezier(0.3, -0.5, 0.7, 1.5)");
                    popup.Gallery.Bezier.SetValue("cubic-bezier(0.3, -0.5, 0.7, 1.5)");
                    Pump(() => false, 200);
                    string png = Path.Combine(dir, "screen_g50_bezier" + suffix + ".png");
                    string how = SandboxShared.ScreenCapture.Capture(popup, png, Application.DoEvents);
                    Check("G50-S3. screen_g50_bezier" + suffix + ".png (özel eğri): " + how, File.Exists(png) && new FileInfo(png).Length > 2000, png);
                    panel.CloseCurveGallery();
                    f.Close();
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }
    }
}
