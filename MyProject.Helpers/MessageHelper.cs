using System.Windows.Forms;

namespace MyProject.Helpers
{
    public static class MessageHelper
    {
        public static void Info(string message) =>
            MessageBox.Show(message, "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);

        public static void Warning(string message) =>
            MessageBox.Show(message, "Uyarı", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        public static void Error(string message) =>
            MessageBox.Show(message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);

        public static bool Confirm(string message, string title = "Onay") =>
            MessageBox.Show(message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }
}
