using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyProject.UI
{
    /// <summary>
    /// Hocanın ana ekranlarına (UserMainForm, AdminMainForm) tasarım dosyalarına dokunmadan düğme ekler:
    /// mevcut kontrollerin altına, onlarla aynı genişlikte yeni bir satır açar ve formu uzatır.
    /// </summary>
    internal static class MainMenuExtras
    {
        public static Button AddButton(Form form, string text, EventHandler onClick)
        {
            int left = int.MaxValue, right = 0, bottom = 0;
            foreach (Control c in form.Controls)
            {
                left = Math.Min(left, c.Left);
                right = Math.Max(right, c.Right);
                bottom = Math.Max(bottom, c.Bottom);
            }
            if (left == int.MaxValue) { left = UiTheme.Gap; right = form.ClientSize.Width - UiTheme.Gap; }

            var button = new Button
            {
                Text = text,
                Font = UiTheme.BodyFont,
                Left = left,
                Top = bottom + UiTheme.Gap,
                Width = right - left,
                Height = UiTheme.ButtonHeight + UiTheme.Gap
            };
            button.Click += onClick;
            form.Controls.Add(button);
            form.ClientSize = new Size(form.ClientSize.Width, button.Bottom + UiTheme.Gap * 2);
            return button;
        }
    }
}
