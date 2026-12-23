using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI;
using MyProject.UI.Home;
using MyProject.UI.Projects;

namespace HomeUiSandbox
{
    /// <summary>
    /// G93: ana ekran İngilizcede açılır; bütün sayfalar, yönetici rayı ve buradan açılan pencereler Türkçe harfli yazı göstermez.
    /// İstisnalar kullanıcı verisidir: test projelerinin adları, kullanıcının adı ve tablo hücreleri (yalnız sütun başlıkları toplanır).
    /// </summary>
    internal static partial class Program
    {
        private static void TestEnglish()
        {
            Section("G93) İngilizce ana ekran: boşluk taraması");
            Reset("Admin");
            SampleProjects();
            var userData = new[] { "Ara tatil özeti", "Kedi montajı", "Basketbol finali: son çeyrek ve kupa töreni", "Boğaz'da sabah", "Kapadokya gezisi", "Yıldız", "YILDIZ" };
            UiText.SetLanguage(UiLanguage.English);
            var seen = new List<string>();
            using (HomeForm f = Open())
            {
                foreach (var item in f.RailItems) G93Add(seen, item);
                foreach (HomePage page in new[] { HomePage.Projects, HomePage.Library, HomePage.Settings, HomePage.Account })
                {
                    Click(f.ItemFor(page));
                    Pump(() => false, 400);
                    var texts = new List<string> { f.Text };
                    G93Add(texts, f);
                    G93Check("sayfa " + page, texts, userData);
                    Save(f, Path.Combine(_dir, "png", "g93_home_" + page.ToString().ToLowerInvariant() + ".png"));
                }

                WithDialog<UserManagementForm>(d => { var t = new List<string> { d.Text }; G93Add(t, d); G93Check("Kullanıcılar penceresi", t, userData); d.Close(); }, () => Click(f.UsersItem));
                WithDialog<AuditLogForm>(d => { var t = new List<string> { d.Text }; G93Add(t, d); G93Check("İşlem kayıtları penceresi", t, userData); d.Close(); }, () => Click(f.LogsItem));
                Click(f.ItemFor(HomePage.Projects));
                WithDialog<NewProjectDialog>(d => { var t = new List<string> { d.Text }; G93Add(t, d); G93Check("Yeni proje penceresi", t, userData); d.Close(); }, () => Click(f.ProjectsPage.NewButton));
                f.Close();
            }
            UiText.SetLanguage(UiLanguage.Turkish);
        }

        private static void G93Add(List<string> into, Control root)
        {
            foreach (Control c in new[] { root }.Concat(All(root)))
            {
                if (!c.Visible || c is ScrollBar) continue;   // kaydırma çubuğunun erişilebilir adı .NET dil paketinden gelir, bizim metnimiz değil
                if (!(c is TextBox) && !(c is DateTimePicker) && !(c is ComboBox)) into.Add(c.Text);
                into.Add(c.AccessibleName);
                var grid = c as DataGridView;
                if (grid != null) into.AddRange(grid.Columns.Cast<DataGridViewColumn>().Where(x => x.Visible).Select(x => x.HeaderText));
                var combo = c as ComboBox;
                if (combo != null && combo.SelectedIndex >= 0) into.Add(combo.GetItemText(combo.SelectedItem));
            }
        }

        private static void G93Check(string name, List<string> texts, string[] userData)
        {
            var list = texts.Where(t => !string.IsNullOrEmpty(t)).ToList();
            var bad = list.Where(t => userData.Aggregate(t, (rest, data) => rest.Replace(data, "")).IndexOfAny("çğışöüÇĞİŞÖÜ".ToCharArray()) >= 0).Distinct().ToList();
            Check("G93 " + name + ": İngilizcede Türkçe harfli yazı yok (" + list.Count + " metin)", list.Count > 3 && bad.Count == 0, string.Join(" | ", bad.Take(10)));
        }
    }
}
