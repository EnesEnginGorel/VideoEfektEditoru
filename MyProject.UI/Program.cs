using System;
using System.Windows.Forms;

namespace MyProject.UI
{
    static class Program
    {
        /// <summary>
        /// Uygulamanın ana giriş noktası.
        /// </summary>
        [STAThread]
        static void Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            UiTheme.LoadSaved();   // kayıtlı koyu/açık tema (dosya yok/bozuksa koyu)
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Yerleşik efektleri veritabanıyla eşitle; başarısız olsa da giriş ekranı açılır
            try
            {
                var sync = new MyProject.BLL.EffectLibraryService().SyncBuiltIns();
                if (!sync.Success) MyProject.Helpers.MessageHelper.Error(sync.Message);
            }
            catch (Exception ex)
            {
                MyProject.Helpers.MessageHelper.Error("Yerleşik efektler eşitlenemedi: " + ex.Message);
            }

            // İlk kurulum (yönerge §3.1, §4.5): hiç Admin yoksa Admin + User hesapları açılır; geçici parolalar bir kez gösterilir
            try
            {
                var setup = new MyProject.BLL.SetupService().EnsureInitialAccounts();
                if (!setup.Success) MyProject.Helpers.MessageHelper.Error(setup.Message);
                else if (setup.Data != null)
                    using (var f = new InitialAccountsForm(setup.Data)) f.ShowDialog();
            }
            catch (Exception ex)
            {
                MyProject.Helpers.MessageHelper.Error("Başlangıç hesapları kontrol edilemedi: " + ex.Message);
            }

            Application.Run(new LoginForm());
        }
    }
}
