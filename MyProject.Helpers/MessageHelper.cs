using System.Windows.Forms;

namespace MyProject.Helpers
{
    public static class MessageHelper
    {
        /// <summary>Gösterilmeden önce başlık ve iletiye uygulanan çeviri; arayüz açılışta verir (bu katman sözlüğü bilmez).</summary>
        public static System.Func<string, string> Localize { get; set; } = text => text;

        public static void Info(string message) =>
            MessageBox.Show(Localize(message), Localize("Bilgi"), MessageBoxButtons.OK, MessageBoxIcon.Information);

        public static void Warning(string message) =>
            MessageBox.Show(Localize(message), Localize("Uyarı"), MessageBoxButtons.OK, MessageBoxIcon.Warning);

        public static void Error(string message) =>
            MessageBox.Show(Localize(message), Localize("Hata"), MessageBoxButtons.OK, MessageBoxIcon.Error);

        public static bool Confirm(string message, string title = "Onay") =>
            MessageBox.Show(Localize(message), Localize(title), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }
}
