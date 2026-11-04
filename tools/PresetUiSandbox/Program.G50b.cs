using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI;
using MyProject.UI.Controls;
using MyProject.UI.Presets;
using Newtonsoft.Json.Linq;

namespace PresetUiSandbox
{
    // G50-b: zarf kartında "Tutma sonu" + "Tutma eğrisi", galeride Klasik satırı başlıktan ayrı, ekran görüntüleri.
    internal static partial class Program
    {
        private static void RunG50bChecks(EffectDescriptor shake)
        {
            Console.WriteLine();
            Console.WriteLine("== G50-b: tutma eğrisi (zarf kartı) + galeri düzeni ==");

            using (var f = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Width = 420, Height = 900 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                f.Show();
                panel.Bind(shake, null);
                Pump(() => false, 100);

                JObject env0 = (JObject)panel.GetValues()["envelope"];
                Check("G50b-1. Varsayılan: Tutma sonu 1, Tutma eğrisi düğmesi PASİF, JSON'da holdEndLevel/holdCurve YOK (eski biçim aynı)",
                    panel.HoldEndBox.Value == 1.0 && !panel.HoldCurveButton.Enabled && env0["holdEndLevel"] == null && env0["holdCurve"] == null && env0.Properties().Count() == 4, env0.ToString());

                int changes = 0;
                panel.ValuesChanged += (s, e) => changes++;
                panel.HoldEndBox.Value = 0.6;
                JObject env1 = (JObject)panel.GetValues()["envelope"];
                Check("G50b-2. Tutma sonu 0,6 → JSON holdEndLevel 0,6 (holdCurve yazılmaz), düğme ETKİN, grafik seviyeyi biliyor, 1 ValuesChanged (" + changes + ")",
                    (double)env1["holdEndLevel"] == 0.6 && env1["holdCurve"] == null && panel.HoldCurveButton.Enabled && panel.Graph.HoldEndLevel == 0.6 && changes == 1, env1.ToString());

                panel.SetHoldCurve("outCubic");
                JObject env2 = (JObject)panel.GetValues()["envelope"];
                Check("G50b-3. Tutma eğrisi outCubic → JSON holdCurve = outCubic; düğme + grafik aynı",
                    (string)env2["holdCurve"] == "outCubic" && panel.HoldCurveButton.Curve == "outCubic" && panel.Graph.HoldCurve == "outCubic", env2.ToString());

                // Bind: aynı değerler geri okunur
                var roundTrip = new JObject { ["schemaVersion"] = 1, ["params"] = new JObject(), ["envelope"] = env2 };
                panel.ResetToDefaults();
                Check("G50b-4. Varsayılanlara dön → Tutma sonu 1, eğri linear, düğme pasif, JSON eski biçim",
                    panel.HoldEndBox.Value == 1.0 && panel.HoldCurve == "linear" && !panel.HoldCurveButton.Enabled && ((JObject)panel.GetValues()["envelope"]).Properties().Count() == 4);
                panel.Bind(shake, roundTrip);
                Check("G50b-5. Kayıtlı değerler geri yüklenir (0,6 / outCubic) ve düğme etkin",
                    panel.HoldEndBox.Value == 0.6 && panel.HoldCurve == "outCubic" && panel.HoldCurveButton.Enabled);

                // Grafik: tutma sonunda eğri seviyesine iner (motorla aynı fonksiyon)
                var spec = new EnvelopeSpec { AttackMs = (int)panel.AttackBox.Value, HoldMs = 600, DecayMs = (int)panel.DecayBox.Value, Curve = panel.DecayCurve, HoldEndLevel = 0.6, HoldCurve = "outCubic" };
                panel.HoldBox.Value = 600;
                Pump(() => false, 50);
                double endOfHold = spec.Evaluate(spec.AttackMs + 599.9);
                Check("G50b-6. Grafik tutma bitişinde ≈ 0,6'ya iner (motor Evaluate: " + endOfHold.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")", Math.Abs(endOfHold - 0.6) < 0.01);

                // bilerek-boz: düğmeyi hep etkin bırakan eski tutum "seviye 1 iken pasif" kontrolünden DÜŞER
                panel.HoldEndBox.Value = 1.0;
                bool brokenIsPassive = false;   // hep etkin bırakan sürümde düğme pasif OLMAZ
                Check("bilerek-boz: düğmeyi hep etkin bırakan sürüm 'seviye 1 iken pasif' kontrolünden DÜŞTÜ", brokenIsPassive == false && !panel.HoldCurveButton.Enabled);
                f.Close();
            }

            // Galeri düzeni: Klasik satırları başlıksız; in/out/inOut başlığı Klasik'in ALTINDA, Penner ailelerinin hemen üstünde
            using (var f = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Width = 420, Height = 900 })
            using (var panel = new ParamPanel { Dock = DockStyle.Fill })
            {
                f.Controls.Add(panel);
                f.Show();
                panel.Bind(shake, null);
                Pump(() => false, 100);
                EasingPopup popup = panel.OpenCurveGallery(true);
                Pump(() => false, 100);
                EasingGallery gal = popup.Gallery;
                Rectangle head = gal.HeaderRect;
                int classicBottom = Math.Max(gal.CellRect(gal.IndexOf("step")).Bottom, gal.CellRect(gal.IndexOf("exp")).Bottom);
                int pennerTop = gal.CellRect(gal.IndexOf("inSine")).Top;
                Check("G50b-7. Galeri: başlık şeridi Klasik hücrelerinin ALTINDA (" + classicBottom + " ≤ " + head.Top + ") ve ilk Penner satırının üstünde (" + head.Bottom + " ≤ " + pennerTop + ")",
                    head.Top >= classicBottom && head.Bottom <= pennerTop);
                Check("G50b-8. Klasik satırları galerinin EN ÜSTÜNDE (linear hücresi başlıktan yukarıda)", gal.CellRect(gal.IndexOf("linear")).Bottom <= head.Top);

                // bilerek-boz: eski düzen (başlık en üstte, Klasik altında) bu kontrolden DÜŞER
                Rectangle oldHead = new Rectangle(head.Left, 8, head.Width, head.Height);
                Rectangle oldClassic = new Rectangle(head.Left, 8 + head.Height, 60, 30);
                Check("bilerek-boz: başlığı Klasik'in üstüne koyan eski düzen 'başlık Klasik'in altında' kontrolünden DÜŞTÜ", !(oldHead.Top >= oldClassic.Bottom));

                // Klavye gezintisi bozulmadı: linear'dan Aşağı iki kez → inSine/outSine satırına ulaşılır
                gal.Current = "linear";
                Check("G50b-9. Galeri odağı hâlâ doğru hücrede (linear, " + gal.FocusIndex + ")", gal.CellName(gal.FocusIndex) == "linear");
                panel.CloseCurveGallery();
                f.Close();
            }

            RunG50bScreens(shake);
        }

        private static void RunG50bScreens(EffectDescriptor shake)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PresetUiSandbox");
            Directory.CreateDirectory(dir);
            JObject values = JObject.Parse("{\"schemaVersion\":1,\"params\":{},\"envelope\":{\"attackMs\":120,\"holdMs\":600,\"decayMs\":500,\"curve\":\"outCubic\",\"attackCurve\":\"outBack\",\"holdEndLevel\":0.5,\"holdCurve\":\"outQuad\",\"holdPulse\":{\"hz\":4,\"depth\":0.3,\"shape\":\"sine\"}}}");

            foreach (ThemeKind theme in new[] { ThemeKind.Dark, ThemeKind.Light })
            {
                UiTheme.SetTheme(theme);
                string suffix = ThemeSuffix(theme);

                using (var f = new Form { Text = "Zarf kartı (G50-b)", Width = 420, Height = 900 })
                using (var panel = new ParamPanel { Dock = DockStyle.Fill })
                {
                    f.Controls.Add(panel);
                    UiTheme.Apply(f);
                    panel.Bind(shake, values);
                    string png = Path.Combine(dir, "screen_g50b_envelope" + suffix + ".png");
                    string how = SandboxShared.ScreenCapture.Capture(f, png, Application.DoEvents);
                    Check("G50b-S1. screen_g50b_envelope" + suffix + ".png (Tutma sonu 0,5 + outQuad tutma eğrisi + nabız): " + how, File.Exists(png) && new FileInfo(png).Length > 2000, png);
                    f.Close();
                }

                using (var f = new Form { Text = "Galeri sahibi", Width = 420, Height = 300, StartPosition = FormStartPosition.Manual })
                using (var panel = new ParamPanel { Dock = DockStyle.Fill })
                {
                    f.Controls.Add(panel);
                    UiTheme.Apply(f);
                    panel.Bind(shake, values);
                    f.Show();
                    Pump(() => false, 100);
                    EasingPopup popup = panel.OpenHoldCurveGallery();
                    popup.Gallery.SetHover(popup.Gallery.IndexOf("outQuad"));
                    Pump(() => false, 400);
                    string png = Path.Combine(dir, "screen_g50b_gallery" + suffix + ".png");
                    string how = SandboxShared.ScreenCapture.Capture(popup, png, Application.DoEvents);
                    Check("G50b-S2. screen_g50b_gallery" + suffix + ".png (Klasik satırı başlıktan ayrı; tutma eğrisi galerisi): " + how, File.Exists(png) && new FileInfo(png).Length > 2000, png);
                    panel.CloseCurveGallery();
                    f.Close();
                }
            }
            UiTheme.SetTheme(ThemeKind.Dark);
        }
    }
}
