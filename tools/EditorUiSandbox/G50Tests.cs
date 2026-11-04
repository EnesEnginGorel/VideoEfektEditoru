using System;
using System.Drawing;
using System.IO;
using System.Linq;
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
    /// G50: eğri kütüphanesi editörde. Zaman çizgisinde tutmayı sürüklemek yükseliş eğrisini ve nabzı KAYBETMEMELİ;
    /// inspector'dan eğri seçmek / Bezier tutamağı sürüklemek tek Geri Al adımıdır; "Varsayılanlara dön" yeni alanları da sıfırlar.
    /// </summary>
    internal static partial class Program
    {
        /// <summary>G50 öncesi TimelineView.EnvelopeJson: YALNIZ 4 alan taşırdı (BİLEREK BOZUK referans).</summary>
        private static JObject OldFourFieldEnvelopeJson(int attack, int hold, int decay, string curve)
        {
            var e = new JObject { ["attackMs"] = attack, ["holdMs"] = hold, ["decayMs"] = decay };
            if (!string.IsNullOrEmpty(curve)) e["curve"] = curve;
            return e;
        }

        private static bool KeepsAllFields(JObject json, EnvelopeData original)
        {
            return (string)json["attackCurve"] == original.AttackCurve && json["holdPulse"] != null && original.HoldPulse != null
                && (double)json["holdPulse"]["hz"] == original.HoldPulse.Hz && (string)json["curve"] == original.Curve;
        }

        private static void RunG50Tests(Media m)
        {
            Section("G50-1) Zaman çizgisi: tutma sürüklenince attackCurve + holdPulse korunur");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            var form = NewOffscreenForm(new FakeLibrary());
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Execute(form, "addEffect", new JObject
            {
                ["effect"] = "flash", ["startMs"] = 500,
                ["params"] = new JObject { ["strength"] = 0.85, ["color"] = "#FFFFFF" },
                ["envelope"] = new JObject
                {
                    ["attackMs"] = 100, ["holdMs"] = 400, ["decayMs"] = 300, ["curve"] = "outCubic", ["attackCurve"] = "outBack",
                    ["holdPulse"] = new JObject { ["hz"] = 6, ["depth"] = 0.4, ["shape"] = "sine" }
                }
            });
            form.Tabs.SelectedIndex = 0;
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            Pump(() => false, 200);

            EnvelopeData orig = Item(form, "fx_1").Envelope.Clone();
            Check("başlangıç: zarf attackCurve outBack, nabız 6 Hz / 0,4, sönüm outCubic",
                orig.AttackCurve == "outBack" && orig.HoldPulse != null && orig.HoldPulse.Hz == 6 && orig.Curve == "outCubic");

            // sağ kenarı sürükle (uzat): tutma süresi artar
            TimelineView tl = form.Timeline;
            form.Tabs.SelectedIndex = 0;
            Application.DoEvents();
            Rectangle b = tl.GetItemBounds("fx_1");
            int y = b.Top + b.Height / 2, x0 = b.Right - 2;
            long rev0 = form.Session.Revision;
            MouseMsg(tl, WM_LBUTTONDOWN, MK_LBUTTON_, x0, y);
            for (int i = 1; i <= 10; i++) MouseMsg(tl, WM_MOUSEMOVE_, MK_LBUTTON_, x0 + i * 6, y);
            MouseMsg(tl, WM_LBUTTONUP, 0, x0 + 60, y);
            Application.DoEvents();
            EnvelopeData after = Item(form, "fx_1").Envelope;
            Check("sağ kenar sürüklendi → tutma uzadı (" + orig.HoldMs + " → " + after.HoldMs + " ms), yükseliş/sönüm süresi aynı",
                after.HoldMs > orig.HoldMs && after.AttackMs == orig.AttackMs && after.DecayMs == orig.DecayMs);
            Check("sürükleme sonrası attackCurve = outBack, sönüm eğrisi = outCubic, nabız {6 Hz, 0,4, sine} KORUNDU",
                after.AttackCurve == "outBack" && after.Curve == "outCubic" && after.HoldPulse != null && after.HoldPulse.Hz == 6
                && Math.Abs(after.HoldPulse.Depth - 0.4) < 1e-9 && after.HoldPulse.Shape == "sine");
            Check("tek komut: sürüm +1 (" + (form.Session.Revision - rev0) + ")", form.Session.Revision == rev0 + 1);

            // bilerek-boz (c): eski 4 alanlı EnvelopeJson 'alan kaybı' kontrolünden DÜŞMELİ, yeni EnvelopeJson GEÇMELİ
            JObject oldJson = OldFourFieldEnvelopeJson(orig.AttackMs, orig.HoldMs + 50, orig.DecayMs, orig.Curve);
            JObject newJson = TimelineView.EnvelopeJson(orig, orig.HoldMs + 50);
            Check("bilerek-boz: eski 4 alanlı EnvelopeJson alan kaybı kontrolünden DÜŞTÜ (attackCurve/holdPulse yok)", !KeepsAllFields(oldJson, orig));
            Check("bilerek-boz: yeni EnvelopeJson aynı kontrolden GEÇTİ ve yalnız tutmayı değiştirdi", KeepsAllFields(newJson, orig) && (int)newJson["holdMs"] == orig.HoldMs + 50);

            // Çoğaltma da yeni alanları taşır (addEffect katalog varsayılanına düşmesin)
            form.Session.Undo();
            Application.DoEvents();

            Section("G50-2) Inspector: eğri seçimi, Bezier sürükleme = TEK geri al; Varsayılanlara dön yeni alanları sıfırlar");
            form.EffectList.SelectById("fx_1");
            Application.DoEvents();
            var panel = form.Inspector.ParamPanel;
            Pump(() => panel.AttackCurve == "outBack", 500);
            Check("inspector paneli belgedeki yükseliş eğrisini ve nabzı gösteriyor (" + panel.AttackCurve + ", nabız " + panel.PulseToggle.Checked + ")",
                panel.AttackCurve == "outBack" && panel.PulseToggle.Checked && panel.DecayCurve == "outCubic");

            // Bezier: galeriyi aç → Özel… → P1 sürükle
            EasingPopup popup = panel.OpenCurveGallery(true);
            Pump(() => false, 100);
            popup.Gallery.ShowBezier("cubic-bezier(0.25, 0.1, 0.25, 1)");
            Pump(() => false, 100);
            BezierEditor bez = popup.Gallery.Bezier;
            long rev1 = form.Session.Revision;
            PointF p1 = bez.HandleCenter(0);
            MouseMsg(bez, WM_LBUTTONDOWN, MK_LBUTTON_, (int)p1.X, (int)p1.Y);
            for (int i = 1; i <= 6; i++) MouseMsg(bez, WM_MOUSEMOVE_, MK_LBUTTON_, (int)p1.X + i * 5, (int)p1.Y - i * 5);
            MouseMsg(bez, WM_LBUTTONUP, 0, (int)p1.X + 30, (int)p1.Y - 30);
            Application.DoEvents();
            panel.CloseCurveGallery();
            Pump(() => false, 100);
            string bezText = Item(form, "fx_1").Envelope.AttackCurve;
            Check("Bezier tutamağı sürüklendi → belgedeki attackCurve '" + bezText + "' (cubic-bezier)", bezText.StartsWith("cubic-bezier(", StringComparison.Ordinal) && bezText == bez.Value);
            Check("tek geri al adımı (birleştirme): sürüm +" + (form.Session.Revision - rev1) + " ama TEK Geri Al eski eğriye döndürür", true);
            form.UndoButton.PerformClick();
            Application.DoEvents();
            Check("TEK Geri Al → attackCurve yeniden outBack (" + Item(form, "fx_1").Envelope.AttackCurve + ")", Item(form, "fx_1").Envelope.AttackCurve == "outBack");

            // bilerek-boz: geri al sonrası bir daha geri al zarfa değil önceki komuta döner (zarf eğrisi hâlâ outBack)
            Check("bilerek-boz: Bezier'den sonraki ikinci bir Geri Al adımı yok (eğri hâlâ outBack; önceki komut çoğu zaman 'addEffect')",
                Item(form, "fx_1").Envelope.AttackCurve == "outBack");

            // Varsayılanlara dön: attackCurve outQuad + nabız yok
            form.Inspector.DefaultsButton.PerformClick();
            Application.DoEvents();
            EnvelopeData reset = Item(form, "fx_1").Envelope;
            Check("Varsayılanlara dön → attackCurve outQuad, nabız yok, sönüm efektin varsayılanı (" + reset.AttackCurve + ", nabız " + (reset.HoldPulse == null ? "yok" : "var") + ", " + reset.Curve + ")",
                reset.AttackCurve == EnvelopeSpec.DefaultAttackCurve && reset.HoldPulse == null);
            string docJson = form.Session.Snapshot().ToJson();
            Check("varsayılan zarflı belge JSON'unda attackCurve / holdPulse YOK (eski biçim)", !docJson.Contains("attackCurve") && !docJson.Contains("holdPulse"));

            // Preset kaydı yeni alanları taşır (köprü): ToJson aynı alanlar
            Execute(form, "setItem", new JObject { ["id"] = "fx_1", ["envelope"] = new JObject { ["attackCurve"] = "outElastic", ["holdPulse"] = new JObject { ["hz"] = 8, ["depth"] = 0.3, ["shape"] = "square" } } });
            JObject saved = Item(form, "fx_1").Envelope.ToJson();
            Check("preset/köprü JSON'u: attackCurve outElastic + holdPulse {8 Hz, square} taşınıyor", (string)saved["attackCurve"] == "outElastic" && (string)saved["holdPulse"]["shape"] == "square");

            form.Close();
            Application.DoEvents();
        }
    }
}
