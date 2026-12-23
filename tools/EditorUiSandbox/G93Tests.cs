using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyProject.UI;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace EditorUiSandbox
{
    /// <summary>G93: İngilizce editörde hata iletisi ve geçmiş satırları Türkçe harf içermez; hata görüntüsü PNG olur.</summary>
    internal static partial class Program
    {
        private static void RunG93Tests(Media video)
        {
            Section("G93) İngilizcenin kalanı: hata iletisi ve geçmiş");
            UiText.SetLanguage(UiLanguage.English);
            try
            {
                TestEditorForm form = G79NewForm(video, Effects);
                form.ClientSize = new Size(1280, 800);
                string fx = G70Add(form, "flash");
                form.Session.Execute("addText", new JObject { ["text"] = "Hello", ["startMs"] = 500, ["durationMs"] = 2000 });
                form.Session.Execute("addMarker", new JObject { ["atMs"] = 1500 });
                form.Session.Execute("setParam", new JObject { ["id"] = fx, ["name"] = "intensity", ["value"] = 0.5 });
                Pump(() => false, 300);

                var history = G83All(form).OfType<HistoryListView>().FirstOrDefault();
                var rows = history == null ? new string[0] : Enumerable.Range(0, history.RowCount).Select(i => history.RowCommand(i) + " " + history.RowSummary(i)).ToArray();
                Check("G93 geçmiş satırları İngilizce (" + rows.Length + " satır)", rows.Length > 3 && !rows.Any(r => G86Turkish.IsMatch(r)) && rows.Any(r => r.Contains(" at ")),
                    string.Join(" | ", rows));

                var box = G83All(form).OfType<CommandBox>().FirstOrDefault();
                Check("G93 komut kutusu bulundu", box != null);
                if (box != null)
                {
                    box.Input.Text = "{\"command\":\"addEffect\",\"args\":{\"effect\":\"flashh\",\"startMs\":0}}";
                    box.Run();
                    Pump(() => false, 300);
                    Check("G93 hata iletisi İngilizce: " + box.ResultText, box.ResultIsError == true && box.ResultText.Length > 10 && !G86Turkish.IsMatch(box.ResultText));
                }
                form.ShowPage(2);   // G98: Geçmiş sayfası
                Pump(() => false, 500);
                Check("G93 hata görüntüsünde geçmiş sekmesi açık", form.Tabs.SelectedIndex == 2 && box != null && box.Visible);
                G86Shot(form, "g93_editor_error.png");
                form.Close();
                Application.DoEvents();
                form.Dispose();
            }
            finally
            {
                UiText.SetLanguage(UiLanguage.Turkish);
            }
        }
    }
}
