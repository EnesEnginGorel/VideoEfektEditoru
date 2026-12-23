using System.Threading.Tasks;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.UI.Settings;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Setup
{
    /// <summary>
    /// G108: giriş formundan önce veritabanını hazırlar. Her şey yolundaysa hiçbir pencere görünmez.
    /// Çalışan sunucu settings.json'da hatırlanır: "dbServer": {"configured": App.config'deki sunucu, "server": bulunan}.
    /// </summary>
    internal static class StartupDatabase
    {
        private const string SettingKey = "dbServer";
        private const int QuietWaitMs = 1500;   // bundan uzun sürerse "aranıyor" penceresi açılır

        /// <summary>false = kullanıcı pencereyi kapattı; uygulama veritabanısız açılmaz.</summary>
        public static bool Ensure()
        {
            var service = new DatabaseSetupService();
            Task<DatabaseStatus> search = Task.Run(() => service.Find(Load()));
            bool ready = search.Wait(QuietWaitMs) && search.Result.State == DatabaseState.Ready;
            DatabaseStatus status = ready ? search.Result : null;
            if (!ready)
                using (var form = new DatabaseSetupForm(service, search))
                {
                    if (form.ShowDialog() != DialogResult.OK) return false;
                    status = form.Status;
                }
            Save(service.ConfiguredServer, status.Server);
            return true;
        }

        internal static RememberedServer Load()
        {
            var o = UserSettings.LoadValue(SettingKey) as JObject;
            if (o == null) return null;
            return new RememberedServer { Configured = Text(o["configured"]), Server = Text(o["server"]) };
        }

        private static string Text(JToken t) { return t != null && t.Type == JTokenType.String ? (string)t : null; }

        private static void Save(string configured, string server)
        {
            RememberedServer old = Load();
            if (old != null && old.Configured == configured && old.Server == server) return;   // her açılışta diske yazma
            UserSettings.SaveValue(SettingKey, new JObject { ["configured"] = configured, ["server"] = server });
        }
    }
}
