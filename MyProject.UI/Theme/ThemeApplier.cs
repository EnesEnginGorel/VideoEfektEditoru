using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MyProject.UI.Theme
{
    /// <summary>
    /// UiTheme.Apply'ın özyinelemeli boyama motoru. Formu DEĞİŞTİRMEDEN, her alt kontrolü TÜRÜNE göre boyar.
    /// Püf noktası "rol": bir kontrolün şimdiki rengi hangi belirtece (Surface? MutedText?) karşılık geliyorsa o ROL korunur,
    /// tema değişince rolün yeni renginden boyanır. Böylece formun bilinçli seçtiği MutedText etiketi ya da Surface zemin,
    /// koyu ↔ açık geçişte de aynı anlamda kalır. Rol kontrole bağlı saklanır (açık temada Surface/SurfaceRaised/Input hepsi
    /// beyaz olduğundan renge bakarak ayırt edilemez).
    /// </summary>
    internal static class ThemeApplier
    {
        private enum BackRole { None, System, Background, Surface, Raised, Hover, Input, Gutter, Accent }
        private enum ForeRole { None, System, Text, Muted, Accent, AccentText, Danger, Success, Warning, GutterText }

        /// <summary>Boyadığımız kontrolün rolleri ve verdiğimiz renkler (başkası değiştirdiyse yeniden algılanır).</summary>
        private sealed class Painted
        {
            public BackRole Back; public int BackArgb;
            public ForeRole Fore; public int ForeArgb;
        }

        private static readonly List<WeakReference<Control>> Roots = new List<WeakReference<Control>>();
        private static readonly ConditionalWeakTable<Control, Painted> PaintedTable = new ConditionalWeakTable<Control, Painted>();
        private static readonly ConditionalWeakTable<Control, object> AddedHooked = new ConditionalWeakTable<Control, object>();
        private static readonly ConditionalWeakTable<Control, object> HandleHooked = new ConditionalWeakTable<Control, object>();
        /// <summary>Yalnız renk boyanan kökler (hocanın formları): yazı tipi ve kenarlık stili korunur, yerleşim değişmez.</summary>
        private static readonly ConditionalWeakTable<Control, object> ColorsOnlyRoots = new ConditionalWeakTable<Control, object>();

        /// <summary>
        /// Test anahtarı: false iken ApplyColorsOnly hiçbir şey yapmaz. ThemeUiSandbox temasız "referans" form kurup
        /// kontrol konumlarını (Bounds) temalı formla karşılaştırmak için kullanır. Uygulamada hep true.
        /// </summary>
        internal static bool ColorsOnlyEnabled = true;

        // ---------------------------------------------------------------- Giriş noktaları

        /// <summary>Kökü kaydeder (SetTheme yeniden boyasın) ve ağacı boyar.</summary>
        public static void Apply(Control root)
        {
            if (root == null) throw new ArgumentNullException("root");
            Register(root);
            root.Font = UiTheme.BodyFont;
            PaintTree(root);
            root.Invalidate(true);
        }

        /// <summary>
        /// Hocanın formları için: yalnız renkleri boyar (zemin, yazı rengi, düz düğme, tablo stilleri, koyu başlık çubuğu).
        /// Yazı tipine ve metin kutusu kenarlığına DOKUNMAZ: bu formlar AutoScaleMode.Font kullanır, form yazı tipi değişirse
        /// Windows tüm kontrolleri yeni yazı tipine göre ölçekler ve yerleşim kayar. Kök kaydolur, tema değişince yeniden boyanır.
        /// </summary>
        public static void ApplyColorsOnly(Control root)
        {
            if (root == null) throw new ArgumentNullException("root");
            if (!ColorsOnlyEnabled) return;
            ColorsOnlyRoots.GetValue(root, key => new object());
            Register(root);
            PaintTree(root);
            root.Invalidate(true);
        }

        /// <summary>Kontrol, ApplyColorsOnly ile boyanan bir kökün altında mı (kendisi dahil)?</summary>
        private static bool InColorsOnlyTree(Control c)
        {
            object dummy;
            for (Control p = c; p != null; p = p.Parent)
                if (ColorsOnlyRoots.TryGetValue(p, out dummy)) return true;
            return false;
        }

        /// <summary>Kaydolmuş, hâlâ yaşayan tüm kökleri yeniden boyar (tema değişti).</summary>
        public static void ReapplyAll()
        {
            var live = new List<Control>();
            lock (Roots)
            {
                for (int i = Roots.Count - 1; i >= 0; i--)
                {
                    Control c;
                    if (Roots[i].TryGetTarget(out c) && !c.IsDisposed) live.Insert(0, c);
                    else Roots.RemoveAt(i);   // kapanan form tutulmaz
                }
            }
            foreach (Control c in live)
            {
                PaintTree(c);
                c.Invalidate(true);
            }
        }

        /// <summary>Kayıtlı (yaşayan) kök sayısı — test için.</summary>
        public static int RegisteredCount
        {
            get
            {
                int n = 0;
                lock (Roots)
                {
                    foreach (var r in Roots)
                    {
                        Control c;
                        if (r.TryGetTarget(out c) && !c.IsDisposed) n++;
                    }
                }
                return n;
            }
        }

        private static void Register(Control root)
        {
            lock (Roots)
            {
                for (int i = Roots.Count - 1; i >= 0; i--)
                {
                    Control c;
                    if (!Roots[i].TryGetTarget(out c) || c.IsDisposed) { Roots.RemoveAt(i); continue; }
                    if (ReferenceEquals(c, root)) return;
                }
                Roots.Add(new WeakReference<Control>(root));
            }
        }

        // ---------------------------------------------------------------- Ağaç gezintisi

        private static void PaintTree(Control c)
        {
            if (c.IsDisposed) return;
            bool descend = PaintOne(c);
            if (!descend) return;

            // Sonradan eklenen çocuklar da (ör. denetçi paneli yeniden kurulunca) boyansın
            bool hooked = true;
            AddedHooked.GetValue(c, key => { hooked = false; return new object(); });
            if (!hooked) c.ControlAdded += OnControlAdded;

            foreach (Control child in c.Controls) PaintTree(child);
        }

        private static void OnControlAdded(object sender, ControlEventArgs e)
        {
            PaintTree(e.Control);
        }

        /// <summary>Kontrolü boyar. Çocuklarına inilsin mi?</summary>
        private static bool PaintOne(Control c)
        {
            var aware = c as IThemeAware;
            if (aware != null)
            {
                aware.ApplyTheme();
                if (!(c is IThemeContainer)) return false;

                // Kit kapsayıcısı (CardPanel): çocukları üstün rolünü miras alsın. Açık temada Surface/Raised ikisi de beyaz
                // olduğundan kapsayıcının zemini Raised sayılır (kartlar yüzeyin üstünde "kalkık" durur).
                var rec = PaintedTable.GetOrCreateValue(c);
                rec.Back = c is IThemeSurface ? BackRole.Surface : c.BackColor.ToArgb() == UiTheme.SurfaceRaised.ToArgb() ? BackRole.Raised : DetectBack(c.BackColor);
                rec.BackArgb = c.BackColor.ToArgb();
                rec.Fore = ForeRole.Text;
                rec.ForeArgb = c.ForeColor.ToArgb();
                return true;
            }

            bool dark = UiTheme.Current == ThemeKind.Dark;

            if (c is ScrollBar) { HookNative(c, dark, false); return false; }

            if (c is Form)
            {
                PaintColors(c, BackRole.Background, ForeRole.Text);
                HookNative(c, dark, false);
                return true;
            }

            if (c is TextBoxBase)
            {
                var tb = (TextBoxBase)c;
                PaintColors(c, BackRole.Input, ForeRole.Text, keepBackRoles: true);
                // Kenarlık değişirse tek satırlı kutunun yüksekliği 2 px kısalır: hocanın formlarında yerleşim aynı kalsın
                if (tb.BorderStyle == BorderStyle.Fixed3D && !InColorsOnlyTree(c)) tb.BorderStyle = BorderStyle.FixedSingle;
                HookNative(c, dark, false);
                return false;
            }
            if (c is ComboBox)
            {
                var cb = (ComboBox)c;
                PaintColors(c, BackRole.Input, ForeRole.Text);
                cb.FlatStyle = FlatStyle.Flat;
                HookNative(c, dark, true);
                return false;
            }
            if (c is UpDownBase)
            {
                var ud = (UpDownBase)c;
                PaintColors(c, BackRole.Input, ForeRole.Text);
                if (ud.BorderStyle == BorderStyle.Fixed3D && !InColorsOnlyTree(c)) ud.BorderStyle = BorderStyle.FixedSingle;
                HookNative(c, dark, false);
                return true;   // içindeki metin kutusu/ok düğmeleri de rengi miras alsın
            }
            if (c is CheckBox || c is RadioButton)
            {
                PaintColors(c, BackRole.None, ForeRole.Text);
                return false;
            }
            if (c is Button)
            {
                PaintButton((Button)c);
                return false;
            }
            if (c is DateTimePicker)
            {
                // Tarih seçici zemin/yazı rengini yok sayar (Windows çizer); boyamak yalnız açılır takvimi bozar
                return false;
            }
            if (c is LinkLabel)
            {
                // Bağlantı metni LinkColor ile çizilir (ForeColor değil): varsayılan saf mavi koyu zeminde okunmaz → Accent
                var link = (LinkLabel)c;
                PaintColors(c, BackRole.None, ForeRole.Text);
                link.LinkColor = UiTheme.Accent;
                link.VisitedLinkColor = UiTheme.Accent;
                link.ActiveLinkColor = UiTheme.AccentHover;
                return false;
            }
            if (c is Label || c is GroupBox)
            {
                PaintColors(c, BackRole.None, ForeRole.Text);
                // GroupBox başlığını görsel stil çizicisi yalnız AÇIKÇA atanmış ForeColor ile çizer; formdan miras renkte
                // siyah çizer (koyu temada okunmaz). Aynı değeri yeniden atamak rengi "açıkça atanmış" yapar.
                if (c is GroupBox) c.ForeColor = c.ForeColor;
                return c is GroupBox;
            }
            if (c is DataGridView)
            {
                PaintGrid((DataGridView)c);
                HookNative(c, dark, false);
                return false;
            }
            if (c is ListBox || c is ListView || c is TreeView)
            {
                PaintColors(c, BackRole.Surface, ForeRole.Text, keepBackRoles: true);
                HookNative(c, dark, false);
                return false;
            }
            if (c is TabPage)
            {
                ((TabPage)c).UseVisualStyleBackColor = false;
                PaintColors(c, BackRole.None, ForeRole.Text);
                return true;
            }
            if (c is TrackBar)
            {
                PaintColors(c, BackRole.None, ForeRole.None);
                return false;
            }
            if (c is ToolStrip)
            {
                PaintColors(c, BackRole.Surface, ForeRole.Text);
                return false;
            }
            if (c is ProgressBar || c is PictureBox)
            {
                return false;
            }

            // Panel / FlowLayoutPanel / TableLayoutPanel / UserControl / SplitContainer / TabControl / bilinmeyen kapsayıcılar
            PaintColors(c, BackRole.None, ForeRole.Text);
            var scroll = c as ScrollableControl;
            if (scroll != null && scroll.AutoScroll) HookNative(c, dark, false);
            return true;
        }

        private static void PaintButton(Button b)
        {
            // Bilinçli Accent zeminli düğme (birincil) vurgu olarak kalır; diğerleri ikincil yüzey
            bool accent = ResolveBack(b, BackRole.Raised, false) == BackRole.Accent;

            if (accent)
            {
                // Yazı rengi formdan miras (Text) görünür; vurgulu zeminde her zaman AccentText olmalı (yoksa kontrast ~2.6)
                PaintColors(b, BackRole.Accent, ForeRole.None);
                var rec = PaintedTable.GetOrCreateValue(b);
                if (b.ForeColor.ToArgb() != UiTheme.AccentText.ToArgb()) b.ForeColor = UiTheme.AccentText;
                rec.Fore = ForeRole.AccentText; rec.ForeArgb = UiTheme.AccentText.ToArgb();
            }
            else PaintColors(b, BackRole.Raised, ForeRole.Text);

            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.FlatAppearance.BorderColor = UiTheme.Border;
            b.FlatAppearance.MouseOverBackColor = accent ? UiTheme.AccentHover : UiTheme.SurfaceHover;
            b.FlatAppearance.MouseDownBackColor = UiTheme.Darken(accent ? UiTheme.Accent : UiTheme.SurfaceHover, UiTheme.PressedDarken);
        }

        private static void PaintGrid(DataGridView g)
        {
            g.BackgroundColor = UiTheme.Surface;
            g.GridColor = UiTheme.Border;
            g.BorderStyle = BorderStyle.None;
            g.EnableHeadersVisualStyles = false;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;

            var cell = g.DefaultCellStyle;
            cell.BackColor = UiTheme.Surface;
            cell.ForeColor = UiTheme.Text;
            cell.SelectionBackColor = UiTheme.Accent;
            cell.SelectionForeColor = UiTheme.AccentText;

            foreach (var head in new[] { g.ColumnHeadersDefaultCellStyle, g.RowHeadersDefaultCellStyle })
            {
                head.BackColor = UiTheme.SurfaceRaised;
                head.ForeColor = UiTheme.Text;
                head.SelectionBackColor = UiTheme.SurfaceRaised;
                head.SelectionForeColor = UiTheme.Text;
            }

            // Formun kendi koyduğu zebra rengi varsa anlamını koruyarak yeni temaya çevir
            var alt = g.AlternatingRowsDefaultCellStyle;
            if (!alt.BackColor.IsEmpty)
            {
                BackRole r = DetectBack(alt.BackColor);
                alt.BackColor = r == BackRole.None || r == BackRole.System ? UiTheme.Surface : ColorOf(r);
            }
        }

        // ---------------------------------------------------------------- Rol çözümleme ve boyama

        /// <summary>
        /// Zemin ve yazı rengini rolüne göre boyar. defBack None = "üst kontrolden miras" (kapsayıcı/etiket).
        /// keepBackRoles: metin kutusu/liste, formun bilinçli seçtiği Surface/Background/Gutter zeminini korusun.
        /// </summary>
        private static void PaintColors(Control c, BackRole defBack, ForeRole defFore, bool keepBackRoles = false)
        {
            BackRole back = ResolveBack(c, defBack, keepBackRoles);
            ForeRole fore = ResolveFore(c, defFore);

            var rec = PaintedTable.GetOrCreateValue(c);
            if (back != BackRole.None && back != BackRole.System)
            {
                Color want = ColorOf(back);
                if (c.BackColor.ToArgb() != want.ToArgb()) c.BackColor = want;
                rec.Back = back; rec.BackArgb = want.ToArgb();
            }
            if (fore != ForeRole.None && fore != ForeRole.System)
            {
                Color want = ForeColorOf(fore);
                if (c.ForeColor.ToArgb() != want.ToArgb()) c.ForeColor = want;
                rec.Fore = fore; rec.ForeArgb = want.ToArgb();
            }
        }

        private static BackRole ResolveBack(Control c, BackRole def, bool keepBackRoles = false)
        {
            int argb = c.BackColor.ToArgb();
            Painted rec;
            // Daha önce biz boyadıysak ve kimse değiştirmediyse rol bellidir
            if (PaintedTable.TryGetValue(c, out rec) && rec.Back != BackRole.None && rec.BackArgb != 0 && rec.BackArgb == argb)
                return rec.Back;

            // Üst kontrolün rengini miras alan (ambient) kapsayıcı/etiket: üstün rolü
            if (def == BackRole.None && c.Parent != null && c.BackColor.ToArgb() == c.Parent.BackColor.ToArgb())
            {
                Painted parent;
                if (PaintedTable.TryGetValue(c.Parent, out parent) && parent.Back != BackRole.None && parent.BackArgb == c.Parent.BackColor.ToArgb())
                    return parent.Back;
            }

            BackRole seen = DetectBack(c.BackColor);
            // Giriş/liste kontrolünün varsayılan beyazı (SystemColors.Window) açık temada Surface belirteciyle aynı renktir: sistem varsayılanı say
            if (def != BackRole.None && c.BackColor.ToArgb() == SystemColors.Window.ToArgb()) seen = BackRole.System;
            if (seen == BackRole.None) return BackRole.None;   // formun bilinçli özel rengi (ör. siyah önizleme): dokunma
            if (seen == BackRole.System) return def == BackRole.None ? BackRole.Background : def;
            if (def == BackRole.None || keepBackRoles) return seen;                 // bilinçli belirteç seçimi korunur
            if (def == BackRole.Raised && seen == BackRole.Accent) return BackRole.Accent;   // birincil (vurgulu) düğme
            return def;
        }

        private static ForeRole ResolveFore(Control c, ForeRole def)
        {
            if (def == ForeRole.None) return ForeRole.None;
            int argb = c.ForeColor.ToArgb();
            Painted rec;
            if (PaintedTable.TryGetValue(c, out rec) && rec.Fore != ForeRole.None && rec.ForeArgb != 0 && rec.ForeArgb == argb)
                return rec.Fore;

            if (c.Parent != null && argb == c.Parent.ForeColor.ToArgb())
            {
                Painted parent;
                if (PaintedTable.TryGetValue(c.Parent, out parent) && parent.Fore != ForeRole.None && parent.ForeArgb == argb)
                    return parent.Fore;
            }

            ForeRole seen = DetectFore(c.ForeColor);
            if (seen == ForeRole.None) return ForeRole.None;   // bilinçli özel renk
            if (seen == ForeRole.System) return def;
            return seen;
        }

        private static BackRole DetectBack(Color c)
        {
            // Sıra önemli: önce şimdiki temanın belirteçleri, sonra sistem renkleri, en son öteki tema. Açık temada belirteçler beyazdır
            // (SystemColors.Window ile aynı); öteki temanın beyazı sistem rengini gölgelemesin diye en sona konur.
            ThemeKind other = UiTheme.Current == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark;
            BackRole r = MatchBack(c, UiTheme.PaletteOf(UiTheme.Current));
            if (r != BackRole.None) return r;
            int a = c.ToArgb();
            if (a == SystemColors.Window.ToArgb() || a == SystemColors.Control.ToArgb() || a == SystemColors.ControlLight.ToArgb() || a == SystemColors.ControlLightLight.ToArgb())
                return BackRole.System;
            if (a == SystemColors.Highlight.ToArgb()) return BackRole.Accent;
            return MatchBack(c, UiTheme.PaletteOf(other));
        }

        private static BackRole MatchBack(Color c, ThemePalette p)
        {
            int a = c.ToArgb();
            if (a == p.Surface.ToArgb()) return BackRole.Surface;
            if (a == p.SurfaceRaised.ToArgb()) return BackRole.Raised;
            if (a == p.Background.ToArgb()) return BackRole.Background;
            if (a == p.SurfaceHover.ToArgb()) return BackRole.Hover;
            if (a == p.InputBackground.ToArgb()) return BackRole.Input;
            if (a == p.GutterBackground.ToArgb()) return BackRole.Gutter;
            if (a == p.Accent.ToArgb()) return BackRole.Accent;
            return BackRole.None;
        }

        private static ForeRole DetectFore(Color c)
        {
            int a = c.ToArgb();
            foreach (ThemePalette p in new[] { UiTheme.PaletteOf(UiTheme.Current), UiTheme.PaletteOf(UiTheme.Current == ThemeKind.Dark ? ThemeKind.Light : ThemeKind.Dark) })
            {
                if (a == p.Text.ToArgb()) return ForeRole.Text;
                if (a == p.MutedText.ToArgb()) return ForeRole.Muted;
                if (a == p.Accent.ToArgb()) return ForeRole.Accent;
                if (a == p.AccentText.ToArgb()) return ForeRole.AccentText;
                if (a == p.Danger.ToArgb()) return ForeRole.Danger;
                if (a == p.Success.ToArgb()) return ForeRole.Success;
                if (a == p.Warning.ToArgb()) return ForeRole.Warning;
                if (a == p.GutterText.ToArgb()) return ForeRole.GutterText;
            }
            if (a == SystemColors.ControlText.ToArgb() || a == SystemColors.WindowText.ToArgb()) return ForeRole.System;
            if (a == SystemColors.GrayText.ToArgb()) return ForeRole.Muted;
            if (a == SystemColors.HighlightText.ToArgb()) return ForeRole.AccentText;
            return ForeRole.None;
        }

        private static Color ColorOf(BackRole r)
        {
            switch (r)
            {
                case BackRole.Surface: return UiTheme.Surface;
                case BackRole.Raised: return UiTheme.SurfaceRaised;
                case BackRole.Hover: return UiTheme.SurfaceHover;
                case BackRole.Input: return UiTheme.InputBackground;
                case BackRole.Gutter: return UiTheme.GutterBackground;
                case BackRole.Accent: return UiTheme.Accent;
                default: return UiTheme.Background;
            }
        }

        private static Color ForeColorOf(ForeRole r)
        {
            switch (r)
            {
                case ForeRole.Muted: return UiTheme.MutedText;
                case ForeRole.Accent: return UiTheme.Accent;
                case ForeRole.AccentText: return UiTheme.AccentText;
                case ForeRole.Danger: return UiTheme.Danger;
                case ForeRole.Success: return UiTheme.Success;
                case ForeRole.Warning: return UiTheme.Warning;
                case ForeRole.GutterText: return UiTheme.GutterText;
                default: return UiTheme.Text;
            }
        }

        // ---------------------------------------------------------------- Windows'un kendi çizdikleri

        /// <summary>
        /// Form → koyu/açık başlık çubuğu; kaydırılabilir kontroller → koyu/açık kaydırma çubuğu (combo: açılır liste).
        /// Pencere tutamacı henüz yoksa oluşunca bir kez bağlanır; o anki temayı okur.
        /// </summary>
        private static void HookNative(Control c, bool dark, bool combo)
        {
            if (c.IsHandleCreated) ApplyNative(c, dark, combo);

            bool hooked = true;
            HandleHooked.GetValue(c, key => { hooked = false; return new object(); });
            if (!hooked)
            {
                c.HandleCreated += (s, e) => ApplyNative((Control)s, UiTheme.Current == ThemeKind.Dark, combo);
            }
        }

        private static void ApplyNative(Control c, bool dark, bool combo)
        {
            if (c is Form) NativeTheme.SetDarkTitleBar(c.Handle, dark);
            else if (combo) NativeTheme.SetComboTheme(c.Handle, dark);
            else NativeTheme.SetScrollTheme(c.Handle, dark);
        }
    }
}
