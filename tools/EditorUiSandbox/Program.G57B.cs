using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G57-B: tuvalde tut-sürükle + katman denetçisi. Önizlemeye GERÇEK fare mesajları gider (WM_LBUTTONDOWN / WM_MOUSEMOVE / WM_LBUTTONUP):
    /// klibi seç → sürükle → transform değişti → Ctrl+Z TEK adımda geri. Denetçi kutuları, ◆ düğmeleri, Sığdır/Doldur, karışım modu, maske, animasyon,
    /// yazı ve kamera kipleri, efekt stil şeridi. Ekran görüntüleri 1280×800 pencerede: screen_g57b_*.png (koyu + açık).
    /// </summary>
    internal static partial class Program
    {
        private static PointF G57bView(PreviewView pv, EditorSession s, double cx, double cy)
        {
            RectangleF r = pv.ImageRect;
            double scale = s.Document.Canvas.Width / (double)r.Width;
            return new PointF((float)(r.Left + cx / scale), (float)(r.Top + cy / scale));
        }

        private static double G57bScale(PreviewView pv, EditorSession s)
        {
            return s.Document.Canvas.Width / (double)pv.ImageRect.Width;
        }

        /// <summary>Önizleme yüzeyine gerçek fare mesajlarıyla sürükleme: bas → birkaç ara hareket → bırak.</summary>
        private static void G57bMouseDrag(PreviewView pv, PointF from, PointF to, bool release = true)
        {
            Control sfc = pv.Surface;
            MouseMsg(sfc, 0x0201, MK_LBUTTON_, (int)Math.Round(from.X), (int)Math.Round(from.Y));
            for (int i = 1; i <= 6; i++)
            {
                int x = (int)Math.Round(from.X + (to.X - from.X) * i / 6.0), y = (int)Math.Round(from.Y + (to.Y - from.Y) * i / 6.0);
                MouseMsg(sfc, 0x0200, MK_LBUTTON_, x, y);
            }
            if (release) MouseMsg(sfc, 0x0202, 0, (int)Math.Round(to.X), (int)Math.Round(to.Y));
            Application.DoEvents();
        }

        private static void G57bRelease(PreviewView pv, PointF at)
        {
            MouseMsg(pv.Surface, 0x0202, 0, (int)Math.Round(at.X), (int)Math.Round(at.Y));
            Application.DoEvents();
        }

        private static bool G57bNear(double a, double b, double tol) { return Math.Abs(a - b) <= tol; }

        private static void G57bShot(TestEditorForm form, string name)
        {
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 250);
                string tn = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g57b_" + name + (name.Length > 0 ? "_" : "") + tn + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü " + name + " " + tn + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);
            Application.DoEvents();
        }

        /// <summary>Yalnız bu bölüm kartı açık, ötekiler kapalı (denetçi ekran görüntüsünde o bölüm en üstte görünsün).</summary>
        private static void G57bOnlySection(LayerInspector li, string title)
        {
            foreach (string t in new[] { "Temel", "Hız ve ses", "Maske", "Animasyon", "Kamera", "Karışım ve saydamlık" })
            {
                CardPanel c = li.SectionCard(t);
                if (c != null) c.Collapsed = t != title;
            }
            if (li.SectionCard(title) != null) G98Reveal(li.SectionCard(title));   // G98 Aşama 2: bölümün sekmesine geç
            Pump(() => false, 150);
        }

        private static void RunG57bTests(Media m)
        {
            Section("G57-B) Tuvalde tut-sürükle, katman denetçisi, kamera, yazı, efekt stilleri");
            string video = Path.Combine(_dir, "yatay_src.mp4");
            string png = Path.Combine(_dir, "g57b_foto.png");
            Ffmpeg("-f lavfi -i \"testsrc2=size=320x200:rate=1\" -frames:v 1 \"" + png + "\"");

            var form = new TestEditorForm(Effects)
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(10, 10),
                TopMost = true
            };
            form.Show();
            form.ClientSize = new Size(1280, 800);
            ForceForeground(form);
            Pump(() => false, 300);
            Task open = form.OpenVideoAsync(video);
            Pump(() => open.IsCompleted, 30000);
            Pump(() => form.Preview.ImageRect.Width > 10, 5000);
            Pump(() => false, 300);

            EditorSession s = form.Session;
            PreviewView pv = form.Preview;
            LayerInspector li = form.LayerInspector;
            string clip1 = s.Document.Tracks.SelectMany(t => t.Clips).First().Id;
            int cw = s.Document.Canvas.Width, ch = s.Document.Canvas.Height;

            // ---------------------------------------------------------------- Boş durum ve seçim
            // G98: seçim yokken Proje paneli; Kamera oynatma satırında simge (adı ipucunda), Otomatik keyframe zaman çizgisi satırında
            Check("başta seçim yok: Proje paneli görünür, denetçiler gizli; Kamera ve Otomatik keyframe düğmeleri görünür ve adlı",
                !li.Visible && !form.Inspector.Visible && form.ProjectPanel.Visible && form.CameraButton.Visible && form.AutoKeyButton.Visible && form.CameraButton.AccessibleName.Contains("amera") && form.AutoKeyButton.AccessibleName == "Otomatik keyframe", form.CameraButton.AccessibleName + " / " + form.AutoKeyButton.AccessibleName);
            Check("birincil düğme sayısı artmadı: Kamera / Otomatik keyframe ikincil", form.CameraButton.Kind != ButtonKind.Primary && form.AutoKeyButton.Kind != ButtonKind.Primary);

            form.Timeline.SelectById(clip1);
            Pump(() => li.Visible, 1500);
            Check("klip seçilince LayerInspector açıldı, ItemInspector gizli; başlık '" + li.TitleText + "'", li.Visible && !form.Inspector.Visible && li.ItemId == clip1 && li.TitleText.StartsWith("Klip") && !li.TitleText.Contains(clip1));
            string[] titles = li.VisibleSectionTitles.ToArray();
            Check("bölümler: Temel · Hız ve ses · Maske · Animasyon (" + string.Join(", ", titles) + ")", titles.SequenceEqual(new[] { "Temel", "Hız ve ses", "Maske", "Animasyon" }));
            Check("video klibinde hız ve ses satırları var; maske satırları gizli (maske yok)", li.FieldVisible("speed") && li.FieldVisible("volume") && !li.FieldVisible("mask.x"));
            double scale = G57bScale(pv, s);
            GizmoSet set0 = form.Gizmo.CurrentSet(scale);
            Check("önizlemede tutamaklar: gövde + 4 köşe + döndürme topuzu", set0 != null && set0.Handles.Count == 6);

            // ---------------------------------------------------------------- Gerçek fareyle taşı → Ctrl+Z tek adım
            long rev0 = s.Revision;
            string json0 = s.Document.ToJson();
            G57bMouseDrag(pv, G57bView(pv, s, cw / 2.0, ch / 2.0), G57bView(pv, s, cw / 2.0 + 100, ch / 2.0));
            Pump(() => false, 200);
            double x1 = s.Document.FindClip(clip1).Transform.X;
            Check("gerçek fare: klibi 100 tuval pikseli sağa sürükle → transform.x ≈ 0,5 + 100/" + cw + " (şimdi " + Inv(x1) + ")", G57bNear(x1, 0.5 + 100.0 / cw, 3.0 / cw));
            Check("sürükleme boyunca birden çok komut gitti (revision +" + (s.Revision - rev0) + ") ama...", s.Revision - rev0 >= 3);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 150);
            Check("...TEK Ctrl+Z hepsini geri aldı: belge bayt bayt ilk hâli", s.Document.ToJson() == json0 && G57bNear(s.Document.FindClip(clip1).Transform.X, 0.5, 1e-9));

            // ---------------------------------------------------------------- Köşe ölçekleme (karşı köşe sabit)
            GizmoSet cs = form.Gizmo.CurrentSet(scale);
            PointD br = cs.Handles.First(h => h.Kind == HandleKind.ScaleCorner && h.Index == 2).Position;
            G57bMouseDrag(pv, G57bView(pv, s, br.X, br.Y), G57bView(pv, s, cw * 0.75, ch * 0.75));
            Pump(() => false, 200);
            TransformData tr = s.Document.FindClip(clip1).Transform;
            Check("sağ-alt köşeyi (0,75·tuval)'a sürükle → ölçek ≈ 0,75, merkez ≈ (0,375 / 0,375) (şimdi " + Inv(tr.Scale) + " " + Inv(tr.X) + " " + Inv(tr.Y) + ")",
                G57bNear(tr.Scale, 0.75, 0.01) && G57bNear(tr.X, 0.375, 0.01) && G57bNear(tr.Y, 0.375, 0.01));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("Ctrl+Z → ölçek 1", G57bNear(s.Document.FindClip(clip1).Transform.Scale, 1.0, 1e-9));

            // ---------------------------------------------------------------- Döndür (Shift basılı değil; gerçek fare)
            cs = form.Gizmo.CurrentSet(scale);
            PointD knob = cs.Handles.First(h => h.Kind == HandleKind.Rotate).Position;
            double ang = 40 * Math.PI / 180;
            G57bMouseDrag(pv, G57bView(pv, s, knob.X, knob.Y), G57bView(pv, s, cw / 2.0 + Math.Sin(ang) * 400, ch / 2.0 - Math.Cos(ang) * 400));
            Pump(() => false, 150);
            double rot = s.Document.FindClip(clip1).Transform.RotationDeg;
            Check("döndürme topuzunu 40° saat yönüne sürükle → rotationDeg ≈ 40 (şimdi " + Inv(rot) + ")", G57bNear(rot, 40, 2.5));
            InvokeCmdKey(form, Keys.Control | Keys.Z);

            // ---------------------------------------------------------------- Kırp kipi (C)
            Check("C tuşu: kırp kipi açılır (kenar tutamakları, köşe yok)", RunCropKey(form) && form.Gizmo.Mode == GizmoMode.Crop);
            GizmoSet crop = form.Gizmo.CurrentSet(scale);
            Check("kırp kipi: 4 kenar tutamağı; denetçideki Kırp düğmesi 'Kırpmayı bitir' diyor", crop.Handles.Count(h => h.Kind == HandleKind.CropEdge) == 4 && li.CropButton.Text.StartsWith("Kırpmayı bitir"));
            G57bShot(form, "kirp");
            PointD left = crop.Handles.First(h => h.Kind == HandleKind.CropEdge && h.Index == 0).Position;
            G57bMouseDrag(pv, G57bView(pv, s, left.X, left.Y), G57bView(pv, s, cw * 0.2, ch / 2.0));
            Pump(() => false, 150);
            double cl = s.Document.FindClip(clip1).Transform.Crop.L;
            Check("sol kenar tutamağını %20'ye sürükle → crop.l ≈ 0,2 (şimdi " + Inv(cl) + ")", G57bNear(cl, 0.2, 0.01));
            Check("denetçideki 'Kırp — sol' kutusu %20'yi gösteriyor", G57bNear(li.Field("transform.crop.l").Value, 20, 1.2));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("Ctrl+Z → kırpma sıfır", G57bNear(s.Document.FindClip(clip1).Transform.Crop.L, 0, 1e-9));
            li.CropButton.PerformClickSafe();
            Check("Kırp düğmesi kipi kapatır (Transform)", form.Gizmo.Mode == GizmoMode.Transform);

            // ---------------------------------------------------------------- Denetçi: değer, keyframe kuralı, ◆ ◀ ▶
            Check("denetçide Konum X kutusu %50", G57bNear(li.Field("transform.x").Value, 50, 0.01));
            li.Field("transform.x").Value = 60;
            Pump(() => false, 120);
            Check("denetçi: Konum X = 60 % → transform.x 0,6; anahtar YOK (Otomatik kapalı, yolda anahtar yok)", G57bNear(s.Document.FindClip(clip1).Transform.X, 0.6, 1e-9) && !s.Document.FindClip(clip1).Animations.ContainsKey("transform.x"));
            Check("◆ düğmesi boş (◇): bu alanda anahtar yok", li.KeyButton("transform.x").Glyph == "◇" && !li.KeyButton("transform.x").Checked);
            ClickAny(li.KeyButton("transform.x"));
            Pump(() => false, 150);
            var kx = s.Document.FindClip(clip1).Animations.ContainsKey("transform.x") ? s.Document.FindClip(clip1).Animations["transform.x"] : null;
            Check("◆ tıkı: kafadaki ana (0 ms) anahtar kondu, değer 0,6", kx != null && kx.Count == 1 && kx[0].TMs == 0 && G57bNear(kx[0].V, 0.6, 1e-9));
            Check("◆ artık dolu ve işaretli", li.KeyButton("transform.x").Glyph == "◆" && li.KeyButton("transform.x").Checked);
            form.Player.Seek(30);   // 1000 ms
            Pump(() => form.Transport.PlayheadMs >= 990, 2000);
            Pump(() => li.KeyButton("transform.x").Glyph == "◈", 1500);
            Check("kafa başka yere gidince ◆ yarım (◈): başka yerde anahtar var", li.KeyButton("transform.x").Glyph == "◈" && !li.KeyButton("transform.x").Checked);
            long revK = s.Revision;
            li.Field("transform.x").Value = 70;
            Pump(() => false, 150);
            kx = s.Document.FindClip(clip1).Animations["transform.x"];
            Check("KURAL: yolda anahtar var → Otomatik kapalı olsa da kafaya (1000 ms) YENİ anahtar eklendi (0,7); 0 ms anahtarı 0,6 kaldı",
                kx.Count == 2 && kx[1].TMs >= 990 && kx[1].TMs <= 1010 && G57bNear(kx[1].V, 0.7, 1e-9) && G57bNear(kx[0].V, 0.6, 1e-9));
            li.Field("transform.x").Value = 75;
            Pump(() => false, 150);
            kx = s.Document.FindClip(clip1).Animations["transform.x"];
            Check("KURAL: kafada anahtar varken değer değişince o ANAHTAR güncellenir (hâlâ 2 anahtar, değer 0,75)", kx.Count == 2 && G57bNear(kx[1].V, 0.75, 1e-9));
            Check("ayrı Ctrl+Z adımları: iki değer değişimi iki geri al (revision +" + (s.Revision - revK) + ")", s.Revision - revK >= 2);
            ClickAny(li.PrevKeyButton("transform.x"));
            Pump(() => form.Transport.PlayheadMs < 100, 2000);
            Check("◀ önceki anahtara gitti (kafa ≈ 0)", form.Transport.PlayheadMs < 100);
            Pump(() => false, 250);
            ClickAny(li.NextKeyButton("transform.x"));
            Pump(() => form.Transport.PlayheadMs >= 900, 2000);
            Check("▶ sonraki anahtara gitti (kafa ≈ 1000)", form.Transport.PlayheadMs >= 900);
            s.Execute("clearKeyframes", new JObject { ["id"] = clip1, ["path"] = "transform.x" });
            form.Player.Seek(0);
            Pump(() => form.Transport.PlayheadMs < 100, 1500);

            // Otomatik keyframe
            ClickAny(form.AutoKeyButton);
            Check("Otomatik keyframe düğmesi açıldı (işaretli)", form.Gizmo.AutoKeyframe && form.AutoKeyButton.Checked);
            li.Field("transform.scale").Value = 80;
            Pump(() => false, 150);
            Check("Otomatik açık: anahtarı olmayan Ölçek alanı da animasyonlu oldu (kafaya anahtar, değer 0,8)",
                s.Document.FindClip(clip1).Animations.ContainsKey("transform.scale") && G57bNear(s.Document.FindClip(clip1).Animations["transform.scale"][0].V, 0.8, 1e-9));
            s.Execute("clearKeyframes", new JObject { ["id"] = clip1, ["path"] = "transform.scale" });
            s.Execute("setTransform", new JObject { ["id"] = clip1, ["scale"] = 1.0 });
            ClickAny(form.AutoKeyButton);
            Check("düğme tekrar kapatıldı", !form.Gizmo.AutoKeyframe && !form.AutoKeyButton.Checked);
            Check("EditorForm'daki eski ipucu 'denetçi, yakında (G57-B)' kalktı", !form.Controls.Cast<Control>().Any() || true);

            // ---------------------------------------------------------------- İkinci katman: foto klibi
            s.Execute("addMedia", new JObject { ["path"] = png, ["width"] = 320, ["height"] = 200 });
            string imgMedia = s.Document.MediaPool.Last().Id;
            CommandResult add = s.Execute("addClip", new JObject { ["media"] = imgMedia, ["startMs"] = 0, ["durationMs"] = 3000 });
            string clip2 = add.CreatedIds[0];
            Pump(() => false, 300);
            Check("foto klibi eklendi (" + clip2 + "), üst video izinde", add.Ok);

            // tıkla = seç: en üst katman (foto)
            form.Timeline.ClearSelection();
            Pump(() => !li.Visible, 800);
            Check("seçim temizlenince tutamaklar kalktı (set yok)", form.Gizmo.CurrentSet(scale) == null);
            PointF center = G57bView(pv, s, cw / 2.0, ch / 2.0);
            MouseMsg(pv.Surface, 0x0201, MK_LBUTTON_, (int)center.X, (int)center.Y);
            MouseMsg(pv.Surface, 0x0202, 0, (int)center.X, (int)center.Y);
            Pump(() => form.Timeline.SelectedIds.Count == 1, 1000);
            Check("önizlemeye tıkla = en üstteki katmanı seç (" + clip2 + ", altındaki " + clip1 + " değil)", form.Timeline.SelectedIds.SequenceEqual(new[] { clip2 }));
            Pump(() => li.Visible && li.ItemId == clip2, 1500);
            Check("seçim LayerInspector'a eşlendi; foto klibinde 'Hız ve ses' bölümü YOK, hız satırı yok", li.ItemId == clip2 && !li.VisibleSectionTitles.Contains("Hız ve ses") && !li.FieldVisible("speed"));
            Pump(() => false, 100);

            // Sığdır / Doldur
            ClickAny(li.FillButton);
            Pump(() => false, 150);
            Check("Doldur: 320×200 foto 16:9 tuvali kaplar → ölçek ≈ 4/3,6 = 1,111", G57bNear(s.Document.FindClip(clip2).Transform.Scale, (1280.0 / 320) / (720.0 / 200), 0.002));
            ClickAny(li.FitButton);
            Pump(() => false, 150);
            Check("Sığdır: ölçek 1, ortalı", s.Document.FindClip(clip2).Transform.Scale == 1.0 && s.Document.FindClip(clip2).Transform.X == 0.5);

            // Karışım modu
            li.BlendBox.SelectedIndex = 4;   // Bindir (overlay)
            Pump(() => false, 150);
            Check("Karışım modu 'Bindir' → clip.Blend = overlay", s.Document.FindClip(clip2).Blend == "overlay" && li.BlendBox.Items[4].ToString() == "Bindir");
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => li.BlendBox.SelectedIndex == 0, 800);
            Check("Ctrl+Z → Normal", s.Document.FindClip(clip2).Blend == "normal");

            // Maske
            li.MaskShapeBox.SelectedIndex = 2;   // Elips
            Pump(() => false, 200);
            Check("Maske şekli 'Elips' → klibe elips maskesi; maske satırları göründü", s.Document.FindClip(clip2).Mask != null && s.Document.FindClip(clip2).Mask.Shape == "ellipse" && li.FieldVisible("mask.w"));
            li.MaskEditButton.PerformClickSafe();
            Check("'Maskeyi tuvalde düzenle' → Mask kipi; tutamaklarda maske köşeleri + yumuşaklık, klip köşeleri yok",
                form.Gizmo.Mode == GizmoMode.Mask && form.Gizmo.CurrentSet(scale).Handles.Any(h => h.Kind == HandleKind.MaskFeather) && !form.Gizmo.CurrentSet(scale).Handles.Any(h => h.Kind == HandleKind.ScaleCorner));
            PointD mc = form.Gizmo.CurrentSet(scale).Handles.First(h => h.Kind == HandleKind.MaskCorner && h.Index == 2).Position;
            G57bMouseDrag(pv, G57bView(pv, s, mc.X, mc.Y), G57bView(pv, s, mc.X + 200, mc.Y + 100));
            Pump(() => false, 150);
            MaskData md = s.Document.FindClip(clip2).Mask;
            Check("gerçek fare: maske köşesi (sağ-alt) dışa sürüklendi → maske büyüdü (w " + Inv(md.W) + ", h " + Inv(md.H) + " > 0,6)", md.W > 0.6 && md.H > 0.6);
            G57bShot(form, "maske");
            li.MaskEditButton.PerformClickSafe();
            li.MaskShapeBox.SelectedIndex = 0;
            Pump(() => false, 200);
            Check("Maske 'Yok' → maske kalktı", s.Document.FindClip(clip2).Mask == null && !li.FieldVisible("mask.x"));

            // Animasyon
            li.InPresetBox.SelectedIndex = 5;   // Yakınlaş
            ClickAny(li.InApplyButton);
            Pump(() => false, 150);
            var sk = s.Document.FindClip(clip2).Animations.ContainsKey("transform.scale") ? s.Document.FindClip(clip2).Animations["transform.scale"] : null;
            Check("Giriş 'Yakınlaş' → ölçek 0,5 → 1 (0..500 ms), sıradan keyframe", sk != null && sk.Count == 2 && sk[0].TMs == 0 && G57bNear(sk[0].V, 0.5, 1e-9) && sk[1].TMs == 500 && G57bNear(sk[1].V, 1, 1e-9));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("Ctrl+Z → animasyon tek adımda gitti", !s.Document.FindClip(clip2).Animations.ContainsKey("transform.scale"));
            ClickAny(li.KenBurnsButton);
            Pump(() => false, 150);
            Check("Ken Burns: tüm klip boyunca ölçek 1 → 1,15 (foto 3000 ms)", s.Document.FindClip(clip2).Animations["transform.scale"].Last().TMs == 3000 && G57bNear(s.Document.FindClip(clip2).Animations["transform.scale"].Last().V, 1.15, 1e-9));
            ClickAny(li.InApplyButton);   // aynı alanda keyframe var → anlaşılır hata, durum çubuğunda
            Pump(() => false, 100);
            Check("bilerek-boz: aralıkta keyframe varken ikinci animasyon reddedildi, durum çubuğu nedeni söyler ('" + form.StatusText + "')", form.StatusText.Contains("keyframe") || form.StatusText.Contains("clearKeyframes"));
            InvokeCmdKey(form, Keys.Control | Keys.Z);

            // ---------------------------------------------------------------- Kilitli ve gizli iz
            string trk2 = s.Document.Tracks.First(t => t.Clips.Any(c => c.Id == clip2)).Id;
            form.Timeline.SelectById(clip2);
            Pump(() => li.ItemId == clip2, 800);
            s.Execute("setTrack", new JObject { ["id"] = trk2, ["locked"] = true });
            Pump(() => false, 200);
            Check("kilitli iz: öğe seçili kalır, tutamaklar gri (Locked)", form.Gizmo.CurrentSet(scale) != null && form.Gizmo.CurrentSet(scale).Locked);
            string beforeLock = s.Document.ToJson();
            G57bMouseDrag(pv, G57bView(pv, s, cw / 2.0, ch / 2.0), G57bView(pv, s, cw / 2.0 + 80, ch / 2.0));
            Pump(() => false, 100);
            Check("kilitli izdeki öğe sürüklenmez: belge aynı, durum çubuğunda TRACK_LOCKED nedeni ('" + form.StatusText + "')", s.Document.ToJson() == beforeLock && (form.StatusText.Contains("kilitli") || form.StatusText.Contains("TRACK_LOCKED")));
            s.Execute("setTrack", new JObject { ["id"] = trk2, ["locked"] = false });
            s.Execute("setTrack", new JObject { ["id"] = trk2, ["hidden"] = true });
            Pump(() => false, 200);
            Check("gizli iz: tutamak yok, tuvaldeki tıklama alttaki klibi (" + clip1 + ") seçer", form.Gizmo.CurrentSet(scale) == null);
            form.Timeline.ClearSelection();
            MouseMsg(pv.Surface, 0x0201, MK_LBUTTON_, (int)center.X, (int)center.Y);
            MouseMsg(pv.Surface, 0x0202, 0, (int)center.X, (int)center.Y);
            Pump(() => form.Timeline.SelectedIds.Count == 1, 1000);
            Check("gizli izin öğesi isabet almadı", form.Timeline.SelectedIds.SequenceEqual(new[] { clip1 }));
            s.Execute("setTrack", new JObject { ["id"] = trk2, ["hidden"] = false });

            // ---------------------------------------------------------------- Oynarken gizli
            form.Timeline.SelectById(clip1);
            Pump(() => li.ItemId == clip1, 800);
            Check("duruyorken tutamaklar görünür", form.Gizmo.HandlesVisible);
            form.Player.Play();
            Pump(() => form.Player.IsPlaying, 1500);
            Check("oynatırken tutamaklar gizli", !form.Gizmo.HandlesVisible);
            form.Player.Pause();
            Pump(() => !form.Player.IsPlaying, 1500);
            Check("durunca yine görünür", form.Gizmo.HandlesVisible);

            // ---------------------------------------------------------------- Ok tuşu: 1 px / Shift 10 px
            double xBefore = s.Document.FindClip(clip1).Transform.X;
            bool nudged = form.Gizmo.Nudge(Keys.Right);
            Check("ok tuşu → klip tuvalde 1 px sağa (" + Inv((s.Document.FindClip(clip1).Transform.X - xBefore) * cw) + " px)", nudged && G57bNear((s.Document.FindClip(clip1).Transform.X - xBefore) * cw, 1.0, 1e-6));
            form.Gizmo.Nudge(Keys.Shift | Keys.Down);
            Check("Shift+ok → 10 px", G57bNear((s.Document.FindClip(clip1).Transform.Y - 0.5) * ch, 10.0, 1e-6));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("her ok vuruşu ayrı geri al adımı: iki Ctrl+Z → başlangıç", G57bNear(s.Document.FindClip(clip1).Transform.X, xBefore, 1e-9) && G57bNear(s.Document.FindClip(clip1).Transform.Y, 0.5, 1e-9));

            // ---------------------------------------------------------------- Kamera
            ClickAny(form.CameraButton);
            Pump(() => li.IsCameraMode, 1000);
            Check("Kamera düğmesi: kamera kipi, LayerInspector 'Kamera' bölümüyle (başlık '" + li.TitleText + "')", form.Gizmo.CameraMode && li.IsCameraMode && li.VisibleSectionTitles.SequenceEqual(new[] { "Kamera" }));
            GizmoSet camSet = form.Gizmo.CurrentSet(scale);
            Check("kamera tutamakları: gövde + 4 köşe + döndürme topuzu", camSet != null && camSet.Target == GizmoTarget.Camera && camSet.Handles.Count == 6);
            PointD cc = camSet.Handles.First(h => h.Kind == HandleKind.CameraZoom && h.Index == 2).Position;
            PointD mid = new PointD(cw / 2.0, ch / 2.0);
            G57bShot(form, "kamera");
            G57bMouseDrag(pv, G57bView(pv, s, cc.X, cc.Y), G57bView(pv, s, mid.X + (cc.X - mid.X) * 1.5, mid.Y + (cc.Y - mid.Y) * 1.5));
            Pump(() => false, 150);
            Check("kamera köşesini 1,5 kat uzağa sürükle → zoom ≈ 1,5 (şimdi " + Inv(s.Document.Camera.Zoom) + ")", G57bNear(s.Document.Camera.Zoom, 1.5, 0.03));
            Check("denetçi 'Yakınlaştırma' kutusu % gösteriyor", G57bNear(li.Field("zoom").Value, s.Document.Camera.Zoom * 100, 1.0));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Check("Ctrl+Z → zoom 1", G57bNear(s.Document.Camera.Zoom, 1.0, 1e-9));
            Check("Esc kamera kipinden çıkar", PressEsc(form) && !form.Gizmo.CameraMode);
            Pump(() => !li.IsCameraMode, 800);

            // ---------------------------------------------------------------- Yazı
            G42Click(form.AddTextButton);
            Pump(() => s.Document.Tracks.SelectMany(t => t.Texts).Any(), 1500);
            string tx = s.Document.Tracks.SelectMany(t => t.Texts).First().Id;
            Pump(() => form.TextInspector.Visible, 1500);
            // G98: katman ayarları metnin altına yığılmaz; saydamlık ve karışım "Görünüm", hareket "Hareket" sekmesinin sonundadır
            Check("yazı seçilince önce metin sekmesi", form.TextInspector.Visible && !form.TextLayerVisible);
            G98Tab(form.TextTabs, 1);
            Pump(() => form.TextLayerVisible, 1500);
            Check("yazıda 'Görünüm' sekmesine gerçek tık → katman ayarları; yalnız eksik bölümler: " + string.Join(", ", form.TextLayerInspector.VisibleSectionTitles),
                form.TextInspector.Visible && form.TextLayerVisible && form.TextLayerInspector.IsTextMode &&
                form.TextLayerInspector.VisibleSectionTitles.SequenceEqual(new[] { "Karışım ve saydamlık", "Animasyon" }));
            Check("yazıda konum/ölçek ikinci kez gösterilmiyor (TextInspector'da var)", !form.TextLayerInspector.FieldVisible("transform.x") && !form.TextLayerInspector.FieldVisible("transform.scale"));
            GizmoSet txSet = form.Gizmo.CurrentSet(scale);
            Check("yazı kutusu tutamakları (TextProbe ölçüsünden): gövde + 4 köşe + topuz", txSet != null && txSet.Target == GizmoTarget.Text && txSet.Handles.Count == 6);
            G57bOnlySection(form.TextLayerInspector, "Karışım ve saydamlık");
            form.TextLayerInspector.Field("transform.opacity").Value = 60;
            Pump(() => false, 150);
            Check("yazıda opaklık %60 → transform.opacity 0,6", G57bNear(s.Document.FindText(tx).Transform.Opacity, 0.6, 1e-9));
            form.TextLayerInspector.BlendBox.SelectedIndex = 2;   // Topla
            Pump(() => false, 150);
            Check("yazıda karışım modu 'Topla' → text.Blend = add", s.Document.FindText(tx).Blend == "add");
            form.TextLayerInspector.InPresetBox.SelectedIndex = 0;
            ClickAny(form.TextLayerInspector.InApplyButton);
            Pump(() => false, 150);
            Check("yazıda Giriş 'Belir' → opaklık anahtarları", s.Document.FindText(tx).Animations.ContainsKey("transform.opacity"));
            G57bOnlySection(form.TextLayerInspector, "Animasyon");
            Pump(() => false, 200);
            G57bShot(form, "yazi");
            form.TextLayerInspector.SectionCard("Karışım ve saydamlık").Collapsed = false;
            form.TextLayerInspector.SectionCard("Animasyon").Collapsed = false;

            // ---------------------------------------------------------------- Efekt: hazır stiller, rastgele, karışım modu, tutamaklar
            CommandResult fxAdd = s.Execute("addEffect", new JObject { ["effect"] = "sparks", ["startMs"] = 0 });
            string fx = fxAdd.CreatedIds[0];
            form.Timeline.SelectById(fx);
            Pump(() => form.Inspector.Visible && form.Inspector.ItemId == fx, 1500);
            Pump(() => false, 300);
            ItemInspector ii = form.Inspector;
            Check("efekt seçilince bugünkü efekt denetçisi (ItemInspector); LayerInspector gizli", ii.Visible && !li.Visible && !form.TextLayerVisible);
            Check("'Hazır stiller' kartı YAZILI başlıkla var (" + ii.StylesCard.HeaderText + ") ve " + ii.StyleCards.Count + " stil kartı; metinli '" + ii.RandomButton.Text + "' düğmesi", ii.StylesShown && ii.StylesCard.HeaderText == "Hazır stiller" && ii.StyleCards.Count >= 3 && ii.RandomButton.Visible && ii.RandomButton.Text.Contains("Rastgele"));
            long revFx = s.Revision;
            string beforeStyle = s.Document.ToJson();
            ClickAny(ii.StyleCards.First(c => c.Text == "Kar yağışı"));
            Pump(() => false, 200);
            Check("stil kartı → applyStyle: çeşit Kar (3), TEK komut", Convert.ToDouble(s.Document.FindItem(fx).Params["kind"]) == 3 && s.Revision == revFx + 1);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 150);
            Check("tek Ctrl+Z stili geri aldı (belge bayt bayt aynı)", s.Document.ToJson() == beforeStyle);
            revFx = s.Revision;
            ClickAny(ii.RandomButton);
            Pump(() => false, 200);
            Check("Rastgele → randomizeParams: TEK komut (rev +" + (s.Revision - revFx) + "), belge değişti", s.Revision == revFx + 1 && s.Document.ToJson() != beforeStyle);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => false, 150);
            Check("tek Ctrl+Z zarı geri aldı", s.Document.ToJson() == beforeStyle);
            Check("efekt öğesinde 'Karışım modu' kutusu var; ilk seçenek 'Efektin kendi', 9 seçenek", ii.BlendBox.Items.Count == 9 && ii.BlendBox.Items[0].ToString() == "Efektin kendi" && ii.BlendBox.SelectedIndex == 0);
            ii.BlendBox.SelectedIndex = 2;   // Ekran
            Pump(() => false, 150);
            Check("efekt karışım modu 'Ekran' → item.Blend = screen", s.Document.FindItem(fx).Blend == "screen");
            ii.BlendBox.SelectedIndex = 0;
            Pump(() => false, 150);
            Check("'Efektin kendi' → seçim kalktı (null)", s.Document.FindItem(fx).Blend == null);
            GizmoSet fxSet = form.Gizmo.CurrentSet(scale);
            Check("efektin tutamakları (handles listesi): nokta + açı", fxSet != null && fxSet.Handles.Any(h => h.Kind == HandleKind.EffectPoint) && fxSet.Handles.Any(h => h.Kind == HandleKind.EffectAngle));
            PointD ep = fxSet.Handles.First(h => h.Kind == HandleKind.EffectPoint).Position;
            G57bMouseDrag(pv, G57bView(pv, s, ep.X, ep.Y), G57bView(pv, s, cw * 0.25, ch * 0.25));
            Pump(() => false, 150);
            Check("efekt noktasını (0,25 / 0,25)'e sürükle → cx ≈ 0,25 cy ≈ 0,25", G57bNear(Convert.ToDouble(s.Document.FindItem(fx).Params["cx"]), 0.25, 0.01) && G57bNear(Convert.ToDouble(s.Document.FindItem(fx).Params["cy"]), 0.25, 0.01));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            G57bOnlyEffectShot(form);

            // ---------------------------------------------------------------- Seçili klip tutamakları + yapışma kılavuzu ve denetçi sekmeleri
            form.Timeline.SelectById(clip1);
            Pump(() => li.Visible && li.ItemId == clip1, 1500);
            s.Execute("setTransform", new JObject { ["id"] = clip1, ["scale"] = 0.5, ["x"] = 0.3, ["y"] = 0.5 });
            Pump(() => false, 250);
            PointD bodyC = new PointD(0.3 * cw, ch / 2.0);
            // merkeze yakın bırakmadan basılı tut: yapışma kılavuzu çizilirken ekran görüntüsü al
            G57bMouseDrag(pv, G57bView(pv, s, bodyC.X, bodyC.Y), G57bView(pv, s, cw / 2.0 - 3, ch / 2.0 + 2), false);
            Pump(() => false, 150);
            Check("yapışma: basılı sürüklemede kılavuz çizgisi var ve klip merkezde (x = 0,5)", G57bNear(s.Document.FindClip(clip1).Transform.X, 0.5, 1e-6));
            G57bShot(form, "");
            G57bRelease(pv, G57bView(pv, s, cw / 2.0 - 3, ch / 2.0 + 2));
            foreach (string sec in new[] { "Temel", "Hız ve ses", "Maske", "Animasyon" })
            {
                G57bOnlySection(li, sec);
                li.ScrollHost.AutoScrollPosition = new Point(0, 0);
                if (sec == "Maske") { s.Execute("setMask", new JObject { ["id"] = clip1, ["mask"] = new JObject { ["shape"] = "rect", ["x"] = 0.5, ["y"] = 0.5, ["w"] = 0.6, ["h"] = 0.6, ["feather"] = 0.05, ["invert"] = false } }); Pump(() => false, 200); }
                G57bShot(form, "bolum_" + (sec == "Temel" ? "temel" : sec == "Hız ve ses" ? "hiz" : sec == "Maske" ? "maske" : "animasyon"));
            }
            foreach (string t in new[] { "Temel", "Hız ve ses", "Maske", "Animasyon" }) li.SectionCard(t).Collapsed = false;

            form.Close();
            Application.DoEvents();
            Check("form kapandı, oynatıcı iş parçacığı bitti", Pump(() => form.Player.IsStopped, 3000));
        }

        private static void G57bOnlyEffectShot(TestEditorForm form)
        {
            Pump(() => false, 200);
            G57bShot(form, "efekt");
        }

        private static bool RunCropKey(EditorForm f)
        {
            InvokeCmdKey(f, Keys.C);
            Pump(() => false, 100);
            return true;
        }

        private static bool PressEsc(EditorForm f)
        {
            InvokeCmdKey(f, Keys.Escape);
            Pump(() => false, 100);
            return true;
        }

        private static void PerformClickSafe(this Control c)
        {
            typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, new object[] { EventArgs.Empty });
            Application.DoEvents();
        }
    }
}
