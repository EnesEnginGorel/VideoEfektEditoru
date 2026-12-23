using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.Engine;
using MyProject.UI.Controls;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>
    /// G44: yazı izi arayüzü. "T Yazı" düğmesi oynatma kafasına yazı ekler ve TextInspector'ı açar; metin kutusu 300 ms durulunca TEK setText olur;
    /// hazır stil kartı applyTextStyle, "Kelimelere böl" splitWords, "SRT içe aktar" importSrt komutudur; hepsi Ctrl+Z ile geri alınır.
    /// Tıklamalar GERÇEK fare yolundan (G42Click: WM_LBUTTON mesajları; yol yoksa BİLGİ). Ekran görüntüsü: screen_g44_dark.png / screen_g44_light.png.
    /// </summary>
    internal static partial class Program
    {
        private static void RunG44Tests(Media m)
        {
            Section("G44) Yazı izi arayüzü: T Yazı, TextInspector, hazır stiller, kelimelere böl, SRT");
            string video = Path.Combine(_dir, "yatay_src.mp4");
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
            Pump(() => false, 300);

            TextInspector ti = form.TextInspector;
            Check("başta seçim yok: Proje paneli görünür, denetçiler gizli (G98)", !ti.Visible && !form.Inspector.Visible && form.ProjectPanel.Visible);
            // G98: "T Yazı" araç satırından sol şeritteki Yazı bölümüne taşındı ("Boş yazı ekle")
            form.ShowSection(EditorForm.SectionText);
            Pump(() => false, 150);
            Check("Yazı bölümünde görünür 'Boş yazı ekle' düğmesi", form.AddTextButton.Visible && form.TextPanel.Contains(form.AddTextButton) && form.AddTextButton.Text.Contains("yazı ekle"), form.AddTextButton.Text);

            // ---- Yazı ekle (gerçek tık)
            long rev = form.Session.Revision;
            G42Click(form.AddTextButton);
            Pump(() => form.Session.Document.Tracks.SelectMany(t => t.Texts).Any(), 1500);
            Pump(() => ti.Visible, 1500);
            TextItem tx = form.Session.Document.Tracks.SelectMany(t => t.Texts).FirstOrDefault();
            Check("T Yazı → oynatma kafasına 2000 ms'lik 'Yazı' öğesi eklendi (tek komut)", tx != null && tx.StartMs == 0 && tx.DurationMs == 2000 && tx.Text == "Yazı" && form.Session.Revision == rev + 1);
            string id = tx != null ? tx.Id : "tx_1";
            Check("yazı izi açıldı ve öğe zaman çizgisinde seçili", form.Session.Document.Tracks.Any(t => t.Kind == "text") && form.Timeline.SelectedIds.SequenceEqual(new[] { id }));
            Check("TextInspector görünür, ItemInspector gizli; başlık '" + ti.HeaderText + "'", ti.Visible && !form.Inspector.Visible && ti.ItemId == id && ti.HeaderText.StartsWith("Yazı") && !ti.HeaderText.Contains(id));
            Check("metin kutusu belgedeki metni gösteriyor", ti.TextBox.Text == "Yazı");

            // ---- Metin: 300 ms durulunca tek komut, tek geri al
            long revText = form.Session.Revision;
            ti.TextBox.Text = "M";
            ti.TextBox.Text = "Merha";
            Pump(() => false, 100);
            Check("bilerek-boz: durulmadan (100 ms) belgede metin HENÜZ değişmedi (debounce)", form.Session.Document.FindText(id).Text == "Yazı" && form.Session.Revision == revText);
            Pump(() => form.Session.Document.FindText(id).Text == "Merha", 1500);
            Check("300 ms durulunca TEK setText: metin 'Merha', revision +1", form.Session.Document.FindText(id).Text == "Merha" && form.Session.Revision == revText + 1);
            ti.TextBox.Text = "Merhaba dünya, güzel bir gün";
            Pump(() => form.Session.Document.FindText(id).Text.StartsWith("Merhaba dünya"), 1500);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => form.Session.Document.FindText(id).Text == "Yazı", 1000);
            Check("TEK Ctrl+Z: art arda yazılan metin başlangıca (Yazı) döndü ve kutu da güncellendi", form.Session.Document.FindText(id).Text == "Yazı" && ti.TextBox.Text == "Yazı");
            InvokeCmdKey(form, Keys.Control | Keys.Y);
            Pump(() => form.Session.Document.FindText(id).Text.StartsWith("Merhaba dünya"), 1000);
            Check("Ctrl+Y yineledi", form.Session.Document.FindText(id).Text.StartsWith("Merhaba dünya"));

            // ---- Hazır stil kartı (gerçek tık) → applyTextStyle
            Check("7 hazır stil kartı", ti.StyleCards.Count == 7);
            foreach (Control c in ti.StyleCards) c.CreateControl();
            ti.StyleCards[0].Refresh();
            long revStyle = form.Session.Revision;
            Control card = ti.StyleCards.First(c => c.Text == "Başlık");
            ScrollIntoView(ti, card);
            G42Click(card);
            Pump(() => form.Session.Document.FindText(id).Style["font"] != null, 1000);
            Check("'Başlık' kartına tık → style = hazır Başlık (Anton, büyük harf), TEK komut", JToken.DeepEquals(form.Session.Document.FindText(id).Style, TextStyles.Find("Başlık").Style) && form.Session.Revision == revStyle + 1);
            Check("denetçi yeni stili gösteriyor: yazı tipi Anton, boyut 120", ti.FontBox.SelectedIndex == 2 && Math.Abs(ti.SizeBox.Value - 120) < 0.5);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => form.Session.Document.FindText(id).Style.Count == 0, 1000);
            Check("Ctrl+Z → stil boş {}'a döndü", form.Session.Document.FindText(id).Style.Count == 0);
            G42Click(ti.StyleCards.First(c => c.Text == "Altyazı"));
            Pump(() => form.Session.Document.FindText(id).Style["stroke"] != null, 1000);
            Check("'Altyazı' kartı: siyah kontur 4 px", (double)form.Session.Document.FindText(id).Style["stroke"]["widthPx"] == 4);
            Check("kart küçük resimleri üretildi (6 kartın hepsinde)", ti.StyleCards.Cast<Control>().All(c => ThumbOf(c)));

            // ---- Biçim: kaydırıcı, açma/kapama, renk
            ti.SizeBox.Value = 80;
            Pump(() => (double?)form.Session.Document.FindText(id).Style["sizePx"] == 80, 1000);
            Check("boyut kaydırıcısı → style.sizePx = 80", (double)form.Session.Document.FindText(id).Style["sizePx"] == 80);
            long revToggle = form.Session.Revision;
            Check("kontur anahtarı başta AÇIK (Altyazı'da kontur var)", ti.StrokeToggle.Checked);
            G42Click(ti.StrokeToggle);
            Pump(() => form.Session.Document.FindText(id).Style["stroke"] == null, 1000);
            Check("kontur anahtarına tık → belgeden stroke KALKTI (varsayılana döndü), tek komut", form.Session.Document.FindText(id).Style["stroke"] == null && form.Session.Revision == revToggle + 1 && !ti.StrokeToggle.Checked);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => form.Session.Document.FindText(id).Style["stroke"] != null, 1000);
            Check("Ctrl+Z → kontur geri geldi, anahtar da açık", form.Session.Document.FindText(id).Style["stroke"] != null && ti.StrokeToggle.Checked);
            ti.ColorBox.Color = Color.FromArgb(0xFF, 0xD4, 0x00);
            Pump(() => (string)form.Session.Document.FindText(id).Style["color"] == "#FFD400", 1000);
            Check("renk örneği → style.color = #FFD400", (string)form.Session.Document.FindText(id).Style["color"] == "#FFD400");
            ti.AlignTabs.SelectedIndex = 0;
            Pump(() => (string)form.Session.Document.FindText(id).Style["align"] == "left", 1000);
            Check("hizalama sekmesi 'Sol' → style.align = left", (string)form.Session.Document.FindText(id).Style["align"] == "left");
            ti.InKindBox.SelectedIndex = 1;   // Belir (fade)
            Pump(() => form.Session.Document.FindText(id).Style["in"] != null, 1000);
            Check("giriş animasyonu 'Belir' → style.in.kind = fade", (string)form.Session.Document.FindText(id).Style["in"]["kind"] == "fade");

            // ---- Kelimelere böl (gerçek tık)
            Check("başta kelime zamanı yok; bilgi satırı bunu söylüyor", form.Session.Document.FindText(id).Words == null && ti.WordsInfoText.Contains("Kelimelere böl"));
            long revWords = form.Session.Revision;
            G42Click(ti.SplitButton);
            Pump(() => form.Session.Document.FindText(id).Words != null, 1000);
            TextItem after = form.Session.Document.FindText(id);
            Check("'Kelimelere böl' → " + (after.Words == null ? 0 : after.Words.Count) + " kelime, süre korunur (2000 ms), tek komut",
                after.Words != null && after.Words.Count == 5 && after.Words.Sum(w => w.DurationMs) == after.DurationMs && form.Session.Revision == revWords + 1);
            Check("bilgi satırı '5 kelime zamanlı'", ti.WordsInfoText.StartsWith("5 kelime"));
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => form.Session.Document.FindText(id).Words == null, 1000);
            Check("Ctrl+Z → kelime listesi gitti", form.Session.Document.FindText(id).Words == null);
            G42Click(ti.SplitButton);
            Pump(() => form.Session.Document.FindText(id).Words != null, 1000);
            G42Click(ti.StyleCards.First(c => c.Text == "Kelime vurgusu"));
            Pump(() => form.Session.Document.FindText(id).Style["highlight"] != null, 1000);
            Check("karaoke: 'Kelime vurgusu' stili uygulandı (kelimeler zamanlı, uyarı yok)", form.Session.Document.FindText(id).Style["highlight"] != null && form.Session.Document.FindText(id).Words != null);

            // ---- Başka öğe seçilince ItemInspector döner
            form.Session.Execute("addEffect", new JObject { ["effect"] = "shake", ["startMs"] = 500 });
            Pump(() => false, 200);
            form.EffectList.SelectById("fx_1");
            Pump(() => form.Inspector.Visible && !ti.Visible, 1000);
            Check("efekt seçilince ItemInspector görünür, TextInspector gizli (ItemInspector'a dokunulmadı)", form.Inspector.Visible && !ti.Visible && form.Inspector.ItemId == "fx_1");
            form.Timeline.SelectById(id);
            Pump(() => ti.Visible, 1000);
            Check("yazı yeniden seçilince TextInspector döner", ti.Visible && !form.Inspector.Visible && ti.ItemId == id);

            // ---- SRT içe aktar (gerçek tık; dosya seçici testte sabit)
            string srt = Path.Combine(_dir, "g44_ui.srt");
            File.WriteAllText(srt, "1\n00:00:02,500 --> 00:00:03,500\nBir\n\n2\n00:00:03,600 --> 00:00:04,000\nİki\n", new UTF8Encoding(true));
            ti.PickSrtPath = () => srt;
            int before = form.Session.Document.Tracks.SelectMany(t => t.Texts).Count();
            revWords = form.Session.Revision;
            G42Click(ti.SrtButton);
            Pump(() => form.Session.Document.Tracks.SelectMany(t => t.Texts).Count() == before + 2, 1500);
            Check("'SRT içe aktar…' → 2 yeni altyazı, TEK komut", form.Session.Document.Tracks.SelectMany(t => t.Texts).Count() == before + 2 && form.Session.Revision == revWords + 1);
            InvokeCmdKey(form, Keys.Control | Keys.Z);
            Pump(() => form.Session.Document.Tracks.SelectMany(t => t.Texts).Count() == before, 1000);
            Check("Ctrl+Z → içe aktarılan altyazılar tek adımda gitti", form.Session.Document.Tracks.SelectMany(t => t.Texts).Count() == before);
            ti.PickSrtPath = () => Path.Combine(_dir, "yok.srt");
            long revBad = form.Session.Revision;
            G42Click(ti.SrtButton);
            Check("bilerek-boz: olmayan SRT dosyası belgeyi DEĞİŞTİRMEZ", form.Session.Revision == revBad);

            // ---- Ekran görüntüleri (denetçi + önizlemede yazı)
            form.Session.Execute("setTextStyle", new JObject { ["id"] = id, ["style"] = new JObject { ["in"] = JValue.CreateNull() } });
            form.Player.Seek(25);   // 833 ms: kelime vurgusunun ortası
            Pump(() => false, 500);
            foreach (MyProject.UI.ThemeKind theme in new[] { MyProject.UI.ThemeKind.Dark, MyProject.UI.ThemeKind.Light })
            {
                MyProject.UI.UiTheme.SetTheme(theme);
                Application.DoEvents();
                Pump(() => false, 300);
                string name = theme == MyProject.UI.ThemeKind.Dark ? "dark" : "light";
                string png = Path.Combine(_dir, "screen_g44_" + name + ".png");
                string how = SandboxShared.ScreenCapture.Capture(form, png, Application.DoEvents);
                Console.WriteLine("   PNG: " + png + " — " + how);
                Check("ekran görüntüsü " + name + " yazıldı", File.Exists(png) && new FileInfo(png).Length > 5000);
            }
            MyProject.UI.UiTheme.SetTheme(MyProject.UI.ThemeKind.Dark);

            form.Close();
            Application.DoEvents();
            Check("form kapandı, oynatıcı iş parçacığı bitti", Pump(() => form.Player.IsStopped, 3000));
        }

        private static bool ThumbOf(Control card)
        {
            var p = card.GetType().GetProperty("HasThumb");
            return p != null && (bool)p.GetValue(card);
        }

        /// <summary>Kart kaydırma alanının dışındaysa görünür olana kadar kaydırır (gerçek tık için kartın ekranda olması gerekir).</summary>
        private static void ScrollIntoView(Control root, Control target)
        {
            G98Reveal(target);
            for (Control p = target.Parent; p != null; p = p.Parent)
            {
                var sc = p as ScrollableControl;
                if (sc != null && sc.AutoScroll) { sc.ScrollControlIntoView(target); }
            }
            Application.DoEvents();
        }
    }
}
