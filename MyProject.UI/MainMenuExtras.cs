using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;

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

            // Kit düğmesi: kendi çizer, iki temada okunur; konum/boyut eski Button ile aynı
            var button = new RoundButton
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

        /// <summary>"Projelerim": kullanıcının projeleri (küçük resimli kartlar); tıkla = editör kaldığın yerden açılır. Pencere tek örnektir.</summary>
        public static Button AddProjectsButton(Form form)
        {
            MyProject.UI.Projects.ProjectsForm window = null;
            return AddButton(form, UiText.T("menu.projects"), (s, e) =>
            {
                if (window != null && !window.IsDisposed) { window.Activate(); return; }
                window = new MyProject.UI.Projects.ProjectsForm();
                window.Show();
            });
        }

        /// <summary>
        /// "Kütüphanem" (G47): Efektler · Ayarlar · Kombolar · Geçişler tek pencerede. Pencere tek örnektir (tekrar basınca öne gelir).
        /// Eski ayrı düğmeler (Efektlerim, Presetlerim, Kombolarım) yerinde kalır; ikisi aynı içeriği (UserControl) gösterir.
        /// </summary>
        public static Button AddLibraryButton(Form form)
        {
            return AddButton(form, MyProject.UI.UiTerms.LibraryWindow, (s, e) => MyProject.UI.Library.KutuphanemForm.Open());
        }

        /// <summary>
        /// "Görünüm: Koyu / Açık" düğmesi: tıklayınca diğer temaya geçer (kaydedilir, açık formlar yeniden boyanır).
        /// Metin geçerli temayı söyler; tema başka yoldan değişirse de güncellenir.
        /// </summary>
        public static Button AddThemeToggle(Form form)
        {
            AddProjectsButton(form);   // hocanın formlarına dokunmadan: tema düğmesinden hemen önce "Projelerim" satırı
            AddLibraryButton(form);    // G47: "Projelerim"in hemen altında "Kütüphanem"
            var button = AddButton(form, string.Empty, null);
            EventHandler refresh = (s, e) => button.Text = UiTheme.Current == ThemeKind.Dark ? UiText.T("menu.themeDark") : UiText.T("menu.themeLight");
            refresh(null, EventArgs.Empty);
            button.Click += (s, e) => UiTheme.SetTheme(UiTheme.Current == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark);
            UiTheme.ThemeChanged += refresh;
            form.Disposed += (s, e) => UiTheme.ThemeChanged -= refresh;
            AddLanguageToggle(form);   // G85: tema düğmesinin hemen altında dil düğmesi
            return button;
        }

        /// <summary>Test için: dil değişince gösterilen bilgi (varsayılan: iki dilli ileti kutusu).</summary>
        internal static Action<string> ShowLanguageNotice = text => MessageBox.Show(text, "Dil / Language", MessageBoxButtons.OK, MessageBoxIcon.Information);

        /// <summary>
        /// "Dil: Türkçe / Language: English" düğmesi: tıklayınca diğer dile geçer ve kaydeder.
        /// Açık pencereler yeniden yazılmaz (yalnız bu düğmenin yazısı yenilenir); iki dilde bilgi verilir.
        /// </summary>
        public static Button AddLanguageToggle(Form form)
        {
            var button = AddButton(form, string.Empty, null);
            EventHandler refresh = (s, e) => button.Text = UiText.T("menu.language");
            refresh(null, EventArgs.Empty);
            button.Click += (s, e) =>
            {
                UiText.SetLanguage(UiText.Language == UiLanguage.English ? UiLanguage.Turkish : UiLanguage.English);
                ShowLanguageNotice("Dil değişti; açık pencereler yeniden açılınca güncellenir.\n\n"
                    + "Language changed; open windows update when you reopen them.");
            };
            UiText.LanguageChanged += refresh;
            form.Disposed += (s, e) => UiText.LanguageChanged -= refresh;
            return button;
        }
    }
}
