using System;
using System.Drawing;
using System.Windows.Forms;
using MyProject.UI.Controls;

namespace MyProject.UI.Home
{
    /// <summary>Ayarlar sayfası: tema ve dil, resimli karolarla. Seçim hemen uygulanır ve kaydedilir; "Kaydet" düğmesi yok.</summary>
    public class HomeSettingsPage : UserControl
    {
        private readonly Label _title = new Label { AutoSize = true, Font = UiTheme.PageTitleFont };
        private readonly HomeCard _themeCard = new HomeCard();
        private readonly HomeCard _languageCard = new HomeCard();
        private readonly Label _notice = new Label { AutoSize = false, TextAlign = ContentAlignment.TopLeft };

        public OptionTiles ThemeTiles { get; private set; }
        public OptionTiles LanguageTiles { get; private set; }

        /// <summary>Dil karosu seçildi (ana ekran kendini yeni dille kurar).</summary>
        public event Action<UiLanguage> LanguageRequested;

        /// <summary>Dil değişti ama açık editör eski dilde kaldıysa gösterilen satır (yoksa boş).</summary>
        public string Notice { get { return _notice.Text; } set { _notice.Text = value ?? string.Empty; } }

        public HomeSettingsPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            _title.Text = UiText.T("home.settings");

            ThemeTiles = new OptionTiles(PaintTheme) { AccessibleName = UiText.T("home.theme") };
            ThemeTiles.Add(UiText.T("home.themeDark"));
            ThemeTiles.Add(UiText.T("home.themeLight"));
            ThemeTiles.SelectedIndex = UiTheme.Current == ThemeKind.Dark ? 0 : 1;
            ThemeTiles.SelectedIndexChanged += (s, e) => UiTheme.SetTheme(ThemeTiles.SelectedIndex == 0 ? ThemeKind.Dark : ThemeKind.Light);

            UiTheme.ThemeChanged += OnThemeChanged;   // tema editörden de değişebilir: seçili karo geride kalmasın

            // Karodaki TR / EN kısaltması dilden bağımsızdır: yanlış dile geçen kullanıcı geri dönebilsin
            LanguageTiles = new OptionTiles(PaintLanguage) { AccessibleName = UiText.T("home.language") };
            LanguageTiles.Add(UiText.T("home.languageTurkish"));
            LanguageTiles.Add(UiText.T("home.languageEnglish"));
            LanguageTiles.SelectedIndex = UiText.Language == UiLanguage.English ? 1 : 0;
            LanguageTiles.SelectedIndexChanged += (s, e) =>
            {
                var h = LanguageRequested;
                if (h != null) h(LanguageTiles.SelectedIndex == 1 ? UiLanguage.English : UiLanguage.Turkish);
            };

            Fill(_themeCard, UiText.T("home.theme"), UiText.T("home.themeText"), ThemeTiles);
            Fill(_languageCard, UiText.T("home.language"), UiText.T("home.languageText"), LanguageTiles);
            _notice.ForeColor = UiTheme.MutedText;
            _themeCard.TabIndex = 0;
            _languageCard.TabIndex = 1;
            Controls.AddRange(new Control[] { _title, _themeCard, _languageCard, _notice });
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (!IsDisposed) ThemeTiles.SelectedIndex = UiTheme.Current == ThemeKind.Dark ? 0 : 1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) UiTheme.ThemeChanged -= OnThemeChanged;
            base.Dispose(disposing);
        }

        private static void Fill(HomeCard card, string title, string text, OptionTiles tiles)
        {
            card.Controls.Add(new Label { Text = title, Font = UiTheme.TitleFont, AutoSize = true, Location = new Point(UiTheme.Space5 - UiTheme.LabelInset, UiTheme.Space4) });
            card.Controls.Add(new Label { Text = text, ForeColor = UiTheme.MutedText, AutoSize = true, Location = new Point(UiTheme.Space5 - UiTheme.LabelInset, UiTheme.Space4 + UiTheme.TitleFont.Height + UiTheme.Space1) });
            card.Controls.Add(tiles);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (ThemeTiles == null) return;
            int pad = UiTheme.HomePagePadding, w = Math.Min(UiTheme.HomeFormWidth, ClientSize.Width - 2 * pad), ring = UiTheme.FocusRingWidth + UiTheme.FocusRingGap;
            int y = UiTheme.Space5 + AutoScrollPosition.Y;
            _title.Location = new Point(pad - UiTheme.LabelInset, y);
            y += UiTheme.HomeActionHeight + UiTheme.Space3;
            int tilesTop = UiTheme.Space4 + UiTheme.TitleFont.Height + UiTheme.Space1 + UiTheme.CardTextLineHeight + UiTheme.Space2;
            foreach (HomeCard card in new[] { _themeCard, _languageCard })
            {
                OptionTiles tiles = card == _themeCard ? ThemeTiles : LanguageTiles;
                int tileH = card == _themeCard ? UiTheme.HomePreviewTileHeight : UiTheme.HomeTileHeight;
                card.SetBounds(pad, y, w, tilesTop + tileH + 2 * ring + UiTheme.Space4);
                tiles.SetBounds(UiTheme.Space5 - ring, tilesTop, w - 2 * UiTheme.Space5 + 2 * ring, tileH + 2 * ring);
                y = card.Bottom + UiTheme.Space4;
            }
            _notice.SetBounds(pad, y, w, UiTheme.CardTextLineHeight * 2);
        }

        /// <summary>Temanın minik penceresi: kendi paletinin renkleriyle ray, başlık çizgisi, iki kart ve bir vurgu.</summary>
        private static void PaintTheme(Graphics g, int index, Rectangle area, Color color)
        {
            ThemePalette p = UiTheme.PaletteOf(index == 0 ? ThemeKind.Dark : ThemeKind.Light);
            int w = Math.Min(area.Width, area.Height * 16 / 9);
            var r = new Rectangle(area.Left + (area.Width - w) / 2, area.Top, w, area.Height);
            RoundRect.Fill(g, r, UiTheme.Space1, p.Background);
            int rail = w / 5, u = UiTheme.Space1;
            RoundRect.Fill(g, new Rectangle(r.Left, r.Top, rail, r.Height), UiTheme.Space1, p.Surface);
            RoundRect.Fill(g, new Rectangle(r.Left + rail + 2 * u, r.Top + 2 * u, w / 4, u), u / 2f, p.Text);
            int cardW = (w - rail - 5 * u) / 2, cardTop = r.Top + 5 * u, cardH = r.Height - 7 * u;
            for (int i = 0; i < 2; i++)
            {
                var c = new Rectangle(r.Left + rail + 2 * u + i * (cardW + u), cardTop, cardW, cardH);
                RoundRect.Fill(g, c, u, p.SurfaceRaised);
                RoundRect.Stroke(g, c, u, p.Border, UiTheme.InputBorderWidth);
            }
            RoundRect.Fill(g, new Rectangle(r.Left + rail + 3 * u, cardTop + cardH - 3 * u, cardW - 2 * u, 2 * u), u, p.Accent);
            RoundRect.Stroke(g, r, UiTheme.Space1, UiTheme.Border, UiTheme.InputBorderWidth);
        }

        private static void PaintLanguage(Graphics g, int index, Rectangle area, Color color)
        {
            TextRenderer.DrawText(g, index == 0 ? "TR" : "EN", UiTheme.TitleFont, area, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
