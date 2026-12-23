using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MyProject.Effects;
using MyProject.UI.Settings;
using MyProject.UI.Theme;

namespace MyProject.UI
{
    /// <summary>Uygulamanın iki teması.</summary>
    public enum ThemeKind { Dark, Light }

    /// <summary>
    /// Bir temanın tüm renk belirteçleri (token). Belirteç = rengin KENDİSİ değil ANLAMI ("Surface = panel zemini"):
    /// formlar hex yazmaz, belirteç adı yazar; tema değişince yalnız bu tablo değişir.
    /// </summary>
    internal sealed class ThemePalette
    {
        public Color Background, Surface, SurfaceRaised, SurfaceHover, InputBackground, Border;
        public Color Text, MutedText, Accent, AccentHover, AccentText, Danger, DangerText, Success, Warning, PreviewBackground;
        public Color TimelineBackground, TimelineLane, TimelineLaneAlt, TimelineRuler, TimelineRulerText, TimelineGrid;
        public Color TimelineBarText, TimelineVideoBar, TimelineMarker, TimelineSnapGuide, TimelinePlayhead, TimelineGhost, TimelinePackLine;
        public Color GutterBackground, GutterText;
        // G57-B: önizleme tutamakları (videonun üstüne çizilir: dolgu iki temada da açık, çizgi vurgu rengi)
        public Color GizmoHandleFill, GizmoLocked;

        public static readonly ThemePalette Dark = new ThemePalette
        {
            Background = UiTheme.Hex("#15161A"), Surface = UiTheme.Hex("#1E2026"), SurfaceRaised = UiTheme.Hex("#282B33"),
            SurfaceHover = UiTheme.Hex("#323640"), InputBackground = UiTheme.Hex("#15161A"), Border = UiTheme.Hex("#434857"),
            Text = UiTheme.Hex("#ECEDF1"), MutedText = UiTheme.Hex("#A6ABB8"),
            Accent = UiTheme.Hex("#5B8CFF"), AccentHover = UiTheme.Hex("#7AA2FF"), AccentText = UiTheme.Hex("#0B1020"),
            Danger = UiTheme.Hex("#FF6B6B"), DangerText = UiTheme.Hex("#1A0B0B"), Success = UiTheme.Hex("#3CCB7F"), Warning = UiTheme.Hex("#F5B841"),
            PreviewBackground = UiTheme.Hex("#000000"),
            // Zaman çizgisi: G98'de kartın kendisiyle aynı yüzey (cetvel ve başlık ayrı renkli şerit değil); satırları yalnız ince çizgi ayırır
            TimelineBackground = UiTheme.Hex("#1E2026"), TimelineLane = UiTheme.Hex("#21232A"), TimelineLaneAlt = UiTheme.Hex("#1E2026"),
            TimelineRuler = UiTheme.Hex("#1E2026"), TimelineRulerText = UiTheme.Hex("#B9BDC9"), TimelineGrid = UiTheme.Hex("#30343E"),
            TimelineBarText = Color.White, TimelineVideoBar = Color.FromArgb(70, 80, 100), TimelineMarker = Color.FromArgb(240, 190, 40),
            TimelineSnapGuide = Color.FromArgb(255, 255, 255), TimelinePlayhead = UiTheme.Hex("#FFFFFF"), TimelineGhost = Color.FromArgb(200, 255, 255, 255), TimelinePackLine = Color.FromArgb(240, 190, 40),
            GutterBackground = UiTheme.Hex("#1F2025"), GutterText = UiTheme.Hex("#8A8E98"),
            GizmoHandleFill = UiTheme.Hex("#FFFFFF"), GizmoLocked = UiTheme.Hex("#9AA0AB")
        };

        public static readonly ThemePalette Light = new ThemePalette
        {
            Background = UiTheme.Hex("#EEF0F4"), Surface = UiTheme.Hex("#FFFFFF"), SurfaceRaised = UiTheme.Hex("#FFFFFF"),
            SurfaceHover = UiTheme.Hex("#E9ECF1"), InputBackground = UiTheme.Hex("#FFFFFF"), Border = UiTheme.Hex("#D5D9E0"),
            Text = UiTheme.Hex("#1F2328"), MutedText = UiTheme.Hex("#5F6672"),
            Accent = UiTheme.Hex("#2F5BD8"), AccentHover = UiTheme.Hex("#2449B8"), AccentText = UiTheme.Hex("#FFFFFF"),
            Danger = UiTheme.Hex("#C62F35"), DangerText = UiTheme.Hex("#FFFFFF"), Success = UiTheme.Hex("#1A7F49"), Warning = UiTheme.Hex("#A86B00"),
            PreviewBackground = UiTheme.Hex("#000000"),
            // Zaman çizgisi: koyu temanın aynı anlamdaki açık karşılıkları
            TimelineBackground = UiTheme.Hex("#FFFFFF"), TimelineLane = UiTheme.Hex("#F7F8FA"), TimelineLaneAlt = UiTheme.Hex("#FFFFFF"),
            TimelineRuler = UiTheme.Hex("#FFFFFF"), TimelineRulerText = UiTheme.Hex("#4A505A"), TimelineGrid = UiTheme.Hex("#DDE1E8"),
            TimelineBarText = Color.White, TimelineVideoBar = UiTheme.Hex("#8C9AB3"), TimelineMarker = UiTheme.Hex("#C98A00"),
            TimelineSnapGuide = UiTheme.Hex("#1F2328"), TimelinePlayhead = UiTheme.Hex("#1F2328"), TimelineGhost = Color.FromArgb(200, 31, 35, 40), TimelinePackLine = UiTheme.Hex("#C98A00"),
            GutterBackground = UiTheme.Hex("#E9EBEF"), GutterText = UiTheme.Hex("#5F6672"),
            GizmoHandleFill = UiTheme.Hex("#FFFFFF"), GizmoLocked = UiTheme.Hex("#7B818C")
        };
    }

    /// <summary>
    /// Ekranların TEK görünüm kaynağı (K-028): renk, yazı tipi, boşluk. Formlarda sabit Color/Font/piksel yazılmaz;
    /// görsel tasarım aşamasında yalnız bu dosya değişir. Renkler o anki temanın (koyu/açık) paletinden okunur.
    /// </summary>
    internal static class UiTheme
    {
        // ---------------------------------------------------------------- Tema seçimi

        private static ThemeKind _current = ThemeKind.Dark;
        private static ThemePalette _palette = ThemePalette.Dark;

        /// <summary>Etkin tema. Değiştirmek için SetTheme kullanılır (kaydeder ve açık formları boyar).</summary>
        public static ThemeKind Current { get { return _current; } }

        /// <summary>Tema değişince (SetTheme/LoadSaved) tetiklenir; kendi çizen kontroller önbellek tutuyorsa dinler.</summary>
        public static event EventHandler ThemeChanged;

        /// <summary>Temayı değiştirir → kaydeder → Apply ile kaydolmuş açık formların hepsini yeniden boyar.</summary>
        public static void SetTheme(ThemeKind kind)
        {
            Switch(kind);
            UserSettings.SaveTheme(kind);
        }

        /// <summary>Kayıtlı temayı yükler (dosya yok/bozuksa Dark). Program açılışında LoginForm'dan önce çağrılır.</summary>
        public static void LoadSaved()
        {
            Switch(UserSettings.LoadTheme());
        }

        private static void Switch(ThemeKind kind)
        {
            _current = kind;
            _palette = kind == ThemeKind.Light ? ThemePalette.Light : ThemePalette.Dark;
            ThemeApplier.ReapplyAll();
            var handler = ThemeChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        internal static ThemePalette PaletteOf(ThemeKind kind) { return kind == ThemeKind.Light ? ThemePalette.Light : ThemePalette.Dark; }

        /// <summary>"#RRGGBB" → Color (tek yerde, kültürden bağımsız).</summary>
        internal static Color Hex(string hex) { return ColorTranslator.FromHtml(hex); }

        // ---------------------------------------------------------------- Renkler (o anki paletten)

        public static Color Background { get { return _palette.Background; } }
        public static Color Surface { get { return _palette.Surface; } }
        public static Color SurfaceRaised { get { return _palette.SurfaceRaised; } }
        public static Color SurfaceHover { get { return _palette.SurfaceHover; } }
        public static Color InputBackground { get { return _palette.InputBackground; } }
        public static Color Border { get { return _palette.Border; } }
        public static Color Text { get { return _palette.Text; } }
        public static Color MutedText { get { return _palette.MutedText; } }
        public static Color Accent { get { return _palette.Accent; } }
        public static Color AccentHover { get { return _palette.AccentHover; } }
        public static Color AccentText { get { return _palette.AccentText; } }
        public static Color Danger { get { return _palette.Danger; } }
        /// <summary>Danger zeminli düğmenin yazısı (koyu temada koyu, açık temada beyaz: iki temada da ≥ 4,5 kontrast).</summary>
        public static Color DangerText { get { return _palette.DangerText; } }
        public static Color Success { get { return _palette.Success; } }
        public static Color Warning { get { return _palette.Warning; } }
        // G64: efekt maliyet rozeti renkleri (anlamı belirteçle: hızlı / orta / ağır)
        public static Color CostFast { get { return _palette.Success; } }
        public static Color CostMedium { get { return _palette.Warning; } }
        public static Color CostSlow { get { return _palette.Danger; } }
        public static Color PreviewBackground { get { return _palette.PreviewBackground; } }

        // G57-B: tuvaldeki tutamaklar. Çizgi/kılavuz = Accent, maske/efekt çerçevesi = Warning; dolgu açık, kilitli iz gri.
        public static Color GizmoLine { get { return _palette.Accent; } }
        public static Color GizmoHandleFill { get { return _palette.GizmoHandleFill; } }
        public static Color GizmoLocked { get { return _palette.GizmoLocked; } }
        // G96: seçili efektin etkilediği kliplerin çerçevesi. Küçük resmin üstünde durduğu için temadan bağımsız AYNI parlak sarı (açık temadaki Warning hardal kalıyordu)
        public static readonly Color TimelineReach = Hex("#F5B841");
        public static Color GizmoMask { get { return _palette.Warning; } }
        public static Color GizmoGuide { get { return _palette.Accent; } }

        // Zaman çizgisi (G10a): kategori renkleri çubuk rengidir; beyaz yazı üstünde okunacak kadar koyu seçildi (iki temada aynı)
        public static Color TimelineBackground { get { return _palette.TimelineBackground; } }
        public static Color TimelineLane { get { return _palette.TimelineLane; } }
        public static Color TimelineLaneAlt { get { return _palette.TimelineLaneAlt; } }
        public static Color TimelineRuler { get { return _palette.TimelineRuler; } }
        public static Color TimelineRulerText { get { return _palette.TimelineRulerText; } }
        public static Color TimelineGrid { get { return _palette.TimelineGrid; } }
        public static Color TimelineBarText { get { return _palette.TimelineBarText; } }
        public static Color TimelineVideoBar { get { return _palette.TimelineVideoBar; } }
        public static Color TimelineMarker { get { return _palette.TimelineMarker; } }
        public static Color TimelineSnapGuide { get { return _palette.TimelineSnapGuide; } }
        /// <summary>Oynatma kafası: G98'de kırmızı değil yazı kadar açık/koyu (kırmızı yalnız hata ve silme).</summary>
        public static Color TimelinePlayhead { get { return _palette.TimelinePlayhead; } }
        public static Color TimelineGhost { get { return _palette.TimelineGhost; } }
        public static Color TimelinePackLine { get { return _palette.TimelinePackLine; } }

        // Kütüphane paneli (G10b): seçili kart rengi
        public static Color CardSelectedBackground { get { return _palette.Accent; } }
        public static Color CardSelectedText { get { return _palette.AccentText; } }

        // Shader editörü (G12): kod kutusunun satır numarası sütunu
        public static Color GutterBackground { get { return _palette.GutterBackground; } }
        public static Color GutterText { get { return _palette.GutterText; } }

        /// <summary>
        /// Efekt kategorisinin rengi (zaman çizgisi çubuğu, kütüphane kartı ve paket şeridi aynı rengi kullanır; iki temada aynı).
        /// Adlar EffectCategories listesindendir; bilinmeyen/boş ad "Genel" sayılır. Hepsi çubuktaki beyaz yazıyla ≥ 3 kontrastlıdır.
        /// </summary>
        public static Color CategoryColor(string category)
        {
            // G67: "Geçiş" geçiş şablonlarının kategorisidir; efekt listesinde (EffectCategories.All) değil, o yüzden Normalize "Genel" yapardı: önce ayrı bakılır
            if (category != null && category.Trim().ToLowerInvariant() == "geçiş") return Hex("#5A5FC0");   // çivit: Çerçeve mavisinden ayrışır
            switch (EffectCategories.Normalize(category))
            {
                case "Darbe": return Color.FromArgb(190, 70, 60);       // kırmızımsı
                case "Renk": return Color.FromArgb(40, 140, 90);        // yeşil
                case "Bozulma": return Color.FromArgb(130, 80, 180);    // mor
                case "Doku": return Color.FromArgb(160, 120, 40);       // kahve-sarı
                case "Çerçeve": return Color.FromArgb(40, 120, 170);    // mavi
                case "Işık": return Hex("#B9832A");                     // amber
                case "Stil": return Hex("#B0487F");                     // G67: gül (sinematik görünüm/stil)
                case "Doğa": return Hex("#5F8A3A");                     // G67: zeytin yeşili (Renk'in yeşilinden sarıya yakın)
                default: return Color.FromArgb(110, 110, 120);          // Genel: nötr gri
            }
        }

        /// <summary>G89: tür renkleri (kombo çipleri): yazı ve ses; zaman çizgisindeki yazı/ses çubuğuyla aynı hesap.</summary>
        public static Color TextItemColor { get { return Hex("#7B56AD"); } }   // G98: yazı mor (efektin kategori renklerinden ve videodan ayrışır); beyaz yazıyla ≥ 4,5
        public static Color SoundItemColor { get { return Blend(Success, TimelineVideoBar, 0.55); } }

        // ---------------------------------------------------------------- Renk yardımcıları (kit kontrolleri için)

        /// <summary>Rengi karartır: amount 0.10 = %10 daha koyu (basılı düğme).</summary>
        public static Color Darken(Color c, double amount)
        {
            double k = 1.0 - amount;
            return Color.FromArgb(c.A, (int)Math.Round(c.R * k), (int)Math.Round(c.G * k), (int)Math.Round(c.B * k));
        }

        /// <summary>Rengi opaklığıyla çarpar: opacity 0.4 = %40 görünür (devre dışı).</summary>
        public static Color WithOpacity(Color c, double opacity)
        {
            return Color.FromArgb((int)Math.Round(c.A * opacity), c.R, c.G, c.B);
        }

        /// <summary>Rengin alfasını atıp opak yapar.</summary>
        public static Color Opaque(Color c)
        {
            return Color.FromArgb(255, c.R, c.G, c.B);
        }

        /// <summary>İki rengi karıştırır (t = 0 → a, t = 1 → b).</summary>
        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb((int)Math.Round(a.A + (b.A - a.A) * t), (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>WCAG 2.x kontrast oranı (1…21). Metin için ≥ 4,5 (büyük metin 3), "çok okunaklı" için ≥ 7.</summary>
        public static double Contrast(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
            return (hi + 0.05) / (lo + 0.05);
        }

        private static double Luminance(Color c)
        {
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        private static double Linear(int channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        // ---------------------------------------------------------------- Yazı tipleri

        public static readonly Font BoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        public static readonly Font BodyFont = new Font("Segoe UI", 9f);
        public static readonly Font HeaderFont = new Font("Segoe UI", 11f, FontStyle.Bold);
        public static readonly Font MonoFont = new Font("Consolas", 9f);
        /// <summary>Kart / bölüm başlığı: Segoe UI Semibold 14 (yoksa Bold).</summary>
        public static readonly Font TitleFont = MakeTitleFont();
        /// <summary>Küçük açıklama yazısı.</summary>
        public static readonly Font CaptionFont = new Font("Segoe UI", 8.25f);

        private static Font MakeTitleFont(float size = 14f)
        {
            try
            {
                var semibold = new Font("Segoe UI Semibold", size);
                if (semibold.Name == "Segoe UI Semibold") return semibold;
                semibold.Dispose();
            }
            catch (ArgumentException) { }
            return new Font("Segoe UI", size, FontStyle.Bold);
        }

        // ---------------------------------------------------------------- Boşluklar ve boyutlar (piksel, 96 dpi)

        public const int Gap = 8;
        public const int SmallGap = 4;
        public const int ButtonHeight = 30;
        public const int ButtonWidth = 110;
        public const int RowHeight = 28;
        public const int LabelWidth = 140;
        public const int SidePanelWidth = 320;
        public const int CardHeight = 44;
        public const int CardStripWidth = 6;

        // Yumuşak modern ölçüler (G21)
        public const int RadiusSmall = 6;     // giriş kutuları
        public const int Radius = 8;          // düğme, kart
        public const int RadiusLarge = 12;    // büyük panel
        public const int ControlHeight = 32;
        public const int Space1 = 4;
        public const int Space2 = 8;
        public const int Space3 = 12;
        public const int Space4 = 16;
        public const int Space5 = 24;

        // G57-B: tuvaldeki tutamak ölçüleri (görünüm pikseli)
        public const int GizmoHandleSize = 8;        // köşe karesi
        public const int GizmoKnobRadius = 6;        // döndürme/yumuşaklık/efekt topuzu
        public const int GizmoKnobOffset = 26;       // döndürme topuzunun kutudan uzaklığı
        public const float GizmoLineWidth = 1.5f;
        public const int GizmoSnapPx = 6;            // yapışma eşiği

        // G64: önce/sonra perdesi (önizleme üstünde sürüklenebilir dikey çizgi)
        public const float CompareLineWidth = 2f;
        public const int CompareHandleRadius = 12;   // çizginin ortasındaki tutamak
        public const int CompareGrabPx = 10;         // çizgiyi yakalama toleransı (çizginin iki yanı)
        public const int CompareLabelPad = 6;        // "Önce"/"Sonra" etiketinin iç boşluğu

        // G64: Geçmiş paneli ve komut kutusu
        public const int HistoryRowHeight = 36;      // iki satırlı geçmiş satırı (komut adı + özet)
        public const double HistoryRedoOpacity = 0.45;   // geri alınmış (yinelenebilir) satırların yazı görünürlüğü
        public const double HistoryCurrentOpacity = 0.22;   // şu anki konum satırının Accent zemini
        public const int HistoryTimeWidth = 64;      // "14:02:31" sütunu

        // G64: efekt maliyet rozeti (1080p kare başına tahmini ms): < Fast yeşil, < Medium sarı, aksi halde kırmızı
        public const double CostFastMs = 30.0;
        public const double CostMediumMs = 100.0;

        // G57-A: hızlı stil kartı (küçük resim 96×54, 16:9)
        public const int StyleCardWidth = 96;
        public const int StyleCardImageHeight = 54;

        // G89: kombo kartları ve kaydetme penceresi
        public const int ComboCardWidth = 240;        // Kütüphanem › Kombolar ızgarasında en küçük kart genişliği
        public const int ComboPreviewWidth = 480;     // kaydetme penceresindeki canlı önizleme (16:9)
        public const int ComboPreviewHeight = 270;
        public const int ComboHighlightMs = 1800;     // yeni kaydedilen kartın vurgulandığı süre

        // Kontrol kitinin kendi ölçüleri
        public const int FocusRingWidth = 2;          // klavye odağı halkası kalınlığı
        public const int FocusRingGap = 2;            // halka ile kontrol arası boşluk
        public const float InputBorderWidth = 1f;
        public const float InputFocusBorderWidth = 1.5f;
        public const double PressedDarken = 0.10;     // basılı düğme: %10 koyu
        public const double DisabledOpacity = 0.40;   // devre dışı: %40 görünür
        public const double DisabledTextMix = 0.65;   // devre dışı düğme yazısı: metnin %65'i zemine karışır (opak renk; GDI alfayı yok sayar)
        public const double DisabledTextMinContrast = 1.8;   // ... ama yazı zeminden en az bu kadar ayırt edilir kalır
        public const int SliderHeight = 24;      // tutamak (16) + odak halkası (2 + 2) iki yanda
        public const int SliderTrackHeight = 4;
        public const int SliderThumbSize = 14;
        public const int SliderThumbHoverSize = 16;
        public const int ToggleWidth = 36;
        public const int ToggleHeight = 20;
        public const int ToggleKnobGap = 2;
        public const int SpinnerWidth = 16;
        public const int SpinnerRepeatDelayMs = 400;
        public const int SpinnerRepeatIntervalMs = 70;
        public const int ErrorFlashMs = 1000;
        public const int CollapseArrowSize = 8;
        public const int IconGap = 6;                 // düğmede ikon ile metin arası
        public const int SwatchChipWidth = 28;
        public const int PillPaddingX = Space3;       // G67-b: SegmentedTabs hapında metnin iki yanındaki yatay iç boşluk (seçili hap ile metin arası)
        // G67-b: geçiş küçük resminin altındaki ad şeridi. Resmin rengi ne olursa olsun (beyaza geçen dipwhite dahil) yazı okunsun diye
        // resmin üstüne koyu, yarı saydam bir şerit çizilir; şerit ve yazı temadan bağımsız sabittir (arkasındaki resim temaya bağlı değil).
        public static readonly Color ThumbLabelBand = Color.FromArgb(12, 12, 16);
        public static readonly Color ThumbLabelText = Color.FromArgb(255, 255, 255);
        public const double ThumbLabelBandOpacity = 0.72;      // şerit rengi %72, arkadaki resim %28 görünür
        public const double ThumbLabelBandHeightRatio = 0.24;  // şerit yüksekliği = küçük resim yüksekliğinin %24'ü
        public const double ThumbLabelMinContrast = 4.5;       // WCAG AA: normal yazı için en az 4,5:1

        // Parametre paneli, zarf grafiği, paket zaman şeridi (G22)
        public const int ValueBoxWidth = ButtonWidth * 3 / 4;   // dar panelde sayı kutusu (birim yazısı kadar genişler)
        public const int EnvelopeGraphHeight = 64;
        public const float EnvelopeLineWidth = 2f;
        public const double EnvelopeFillOpacity = 0.20;       // eğrinin altındaki Accent dolgu
        public const int TimeStripHeight = 56;
        public const int TimeStripBarHeight = 12;
        public const float SelectedCardBorderWidth = 2f;     // seçili preset kartının Accent kenarı

        // Ses karıştırıcı paneli (G42)
        public const int MeterHeight = 10;                   // tepe göstergesi çubuğunun yüksekliği
        public const int MeterDecayMs = 300;                 // tepe göstergesi tam ölçekten sıfıra bu sürede söner
        public const int MeterPollMs = 33;                   // göstergeler oynarken ~30 kez/sn yenilenir
        public const double MeterFloorDb = -60.0;            // göstergenin en altı (dB)
        public const int MixerPanelWidth = 280;              // Ses panelinin genişliği

        // Preset kartları (G14): küçük resim 16:9; canlı önizleme küçük resmin iki katı
        public const int ThumbWidth = 160;
        public const int ThumbHeight = 90;
        public const int PreviewThumbWidth = 320;
        public const int PreviewThumbHeight = 180;
        /// <summary>Preset kartının altındaki bir metin satırının yüksekliği (ad, efekt adı).</summary>
        public const int CardTextLineHeight = 20;

        // Shader editörü (G12): örnek kare önizlemesi 16:9; kod kutusunun sol kenar sütunu (satır numaraları)
        public const int ShaderPreviewWidth = 320;
        public const int ShaderPreviewHeight = 180;
        public const int GutterWidth = 48;
        public const int ErrorListHeight = 160;
        public const int CodeTabSpaces = 4;

        // G24: ilerleme çubuğu, hap etiket, kod renklendirme
        public const int ProgressHeight = 8;               // RoundProgressBar yüksekliği (tam yuvarlak uç)
        public const int ProgressIndeterminateMs = 33;     // belirsiz modda kayan parçanın zamanlayıcısı (~30 fps)
        public const double ProgressIndeterminateStep = 0.03;   // her adımda iz uzunluğunun kesri
        public const double ProgressIndeterminateWidth = 0.3;   // kayan parçanın iz içindeki oranı
        public const double PillTint = 0.20;               // hap etiket zemini: renk %20 yüzey rengine karışır
        public const int SyntaxDelayMs = 300;              // yazmayı bıraktıktan sonra renklendirme gecikmesi
        public const int SyntaxMaxLines = 400;             // bundan uzun metin renklendirilmez
        public const int LoopPreviewMs = 67;               // Efektlerim ayrıntı önizlemesi kare aralığı (ThumbnailRenderer 15 fps)

        // G23: editör kabuğu ve kütüphane kartları
        public const int ToolbarHeight = 48;               // üst araç şeridi
        public const int SplitterThickness = 4;            // bölücüler (Border renginde)
        public const int PlayheadHandleSize = 12;          // zaman çizgisi cetvelindeki yuvarlak tutamak
        public const int MiniStripHeight = 18;             // paket kartındaki mini zaman şeridi
        public const int LibraryThreeColumnWidth = 480;    // kütüphane bu kadar genişse 3 sütun
        public const int ScrollBarAllowance = 18;          // dikey kaydırma çubuğuna ayrılan genişlik

        // G25: ThinScrollBar (kendi çizdiğimiz ince kaydırma çubuğu)
        // G43-c: zaman çizgisinin kaydırma çubukları kalın ve tutulabilir
        public const int CompactToolbarWidth = 1100;         // pencere bundan darsa araç metinleri gizlenir (yalnız simge)
        public const int TimelineHeaderWidth = 212;        // katman başlığı sütunu: ad + M, S, Kilit, Göz, "+" TEK satırda (G98; G96'da 176 ve iki satırdı)
        public const int TimelineRulerHeight = 24;         // cetvel satırı (G98: işaret satırıyla birlikte 56 → 42 px, yer katmanlara kalır)
        public const int TimelineMarkerHeight = 18;        // cetvelin altındaki işaret adları satırı
        public const int TimelineScrollBarSize = 16;       // çubuğun kalınlığı (tıklama alanı)
        public const int TimelineScrollThumb = 10;         // tutamak (en az 10 px)
        public const int TimelineScrollThumbHover = 14;    // üzerine gelince / sürüklerken
        public const int TimelineBarHeight = 28;           // zaman çizgisinin alt satırı: kaydırma + yakınlaştırma çubuğu
        public const int TimelineEdgeScrollZone = 24;      // sürüklerken kenara bu kadar yaklaşınca otomatik kayar
        public const int TimelineMinTrackHeight = 28;      // iz yüksekliği sürüklemesinin alt/üst sınırı
        public const int TimelineMaxTrackHeight = 120;
        public const int ScrollBarSize = 12;               // kontrolün kalınlığı (tıklama alanı)
        public const int ScrollBarThickness = 8;           // çizilen tutamağın kalınlığı (tam yuvarlak uç)
        public const int ScrollBarEndPad = 2;              // izin iki ucunda boşluk
        public const int ScrollBarMinThumb = 24;           // tutamak bundan kısa olmaz
        public const int ScrollBarWheelLines = 3;          // bir tekerlek adımı = 3 × SmallChange
        public const int LoopHoverFrameMs = 67;            // kart üstündeyken döngü kare aralığı (ThumbnailRenderer 15 fps)
        public const double ThumbEffectIntensity = 1.6;    // efekt kartının durağan resmi: etki, küçük resimde seçilsin diye biraz güçlü
        public const double ThumbPixelBoost = 3;           // ve piksel ayarları (kayma, titreme) bu kadar büyük: küçük resimde de görünsün
        public const int ThumbDarkLimit = 28;              // video karesinin ortalama parlaklığı (0–255) bunun altındaysa kartlar örnek kareyle çizilir
        public const int ThumbStillSeconds = 1;            // oynatma kafası bu kadar sn durursa küçük resim kaynağı yenilenir
        public const int ThumbSourceMinDistanceMs = 500;   // ... ve önceki kaynaktan en az bu kadar uzaksa
        public const int ThumbSourceFirstMs = 1000;        // video açılınca ilk kaynak an (süre/3 ile küçüğü)

        // G38: simge düğmesi, kaydırma alanı (ScrubSlider), "Göster" süpürmesi, zarf tutamakları
        public const int IconButtonSize = 32;              // simge düğmesi (kare)
        public const int IconButtonSmallSize = 24;         // satır içi küçük simge düğmesi (Göster, zar)
        public const float IconGlyphSize = 12f;            // simge yazı tipi boyu (pt) → 16 px glif
        public const int InputGlyphWidth = 20;             // kutunun başındaki simge + boşluğu (arama büyüteci)
        public const float IconGlyphSmallSize = 9f;        // küçük düğmede 12 px glif
        public const int ScrubHeight = 32;                 // kaydırma alanı satırı
        public const int ScrubStackedHeight = 40;          // iki satırlı ayar: üstte ad + değer, altta ince çizgi
        public const int ScrubTopLine = 24;                // üst satır
        public const int ScrubValueWidth = 60;             // sağdaki değer sütunu (en az)
        public const int ScrubDragThresholdPx = 3;         // fare bu kadar kayınca tıklama değil sürükleme
        public const double ScrubFillOpacity = 0.25;       // değer dolgusu: Accent %25
        public const double ScrubFineFactor = 0.1;         // Shift: 1/10 hassasiyet
        public const int ScrubKeyFastFactor = 10;          // Shift + ok: 10 adım
        public const int SweepPeriodMs = 2000;             // Göster: en küçük → en büyük → en küçük bir tur
        public const int SweepIntervalMs = 25;             // ~30 Hz (Windows zamanlayıcısı 15,6 ms katına yuvarlar → ~31 ms)
        public const double SweepVisibleEnvelope = 0.05;   // kafadaki zarf bundan küçükse "etki görünmüyor" sayılır
        public const int EnvelopeHandleSize = 10;          // zarf grafiğindeki sürüklenebilir nokta (çap)
        public const int EnvelopeHandleHitPx = 8;          // noktayı yakalama yarıçapı
        public const int CurveIconWidth = 24;              // eğri seçimindeki minik çizim
        public const int CurveIconHeight = 16;

        // G50: eğri düğmesi, eğri galerisi, Bezier düzenleyici
        public const int CurveButtonWidth = 168;           // zarfın "Yükseliş eğrisi / Sönüm eğrisi" satırındaki "eğri resmi + ad" düğmesi
        public const int GalleryCellWidth = 60;            // galeri hücresi (eğri resmi)
        public const int GalleryCellHeight = 32;
        public const int GalleryLabelWidth = 64;           // satır başındaki aile adı sütunu
        public const int GalleryHeaderHeight = 20;         // in / out / inOut başlık şeridi
        public const int GalleryDotSize = 6;               // üstüne gelinen hücrede eğri boyunca kayan nokta
        public const int GalleryDotTravelMs = 1000;        // noktanın eğriyi gezme süresi
        public const int GalleryDotHoldMs = 300;           // varınca bekleme
        public const int GalleryFrameMs = 33;              // ~30 Hz canlandırma
        public const int BezierPlotSize = 176;             // Bezier düzenleyicinin kare alanı (y -1..2 görünür)
        public const int BezierHandleSize = 12;            // P1 / P2 tutamağı (çap)
        public const int BezierHandleHitPx = 10;

        // G49: Projelerim kartları
        public const int ProjectCardWidth = 220;           // kart genişliği
        public const int ProjectThumbHeight = 160;         // küçük resim kutusu (16:9 ya da 9:16 buna sığdırılır)
        public const int ProjectCardTextLines = 3;         // ad · "2 saat önce düzenlendi" · süre ve tuval
        public const int ProjectMenuButtonSize = 24;       // kartın sağ üstündeki ⋯ menü alanı
        // G98 "Sakin" editör kabuğu
        public const int InspectorTabHeight = 36;          // sağ paneldeki sekme çubuğu (odak halkasına yer kalsın diye ControlHeight'tan uzun)
        public const int ShellTopBarHeight = 54;           // geri, ad, arama, geri al, oran, Dışa aktar
        public const int ShellGap = 8;                     // kartların arası ve pencere kenarı
        public const int ShellCardPadding = 12;
        public const int RailWidth = 66;                   // sol şerit
        public const int RailItemMaxHeight = 54;
        public const int RailItemMinTextHeight = 36;       // bundan alçak öğede yalnız simge kalır
        public const int RailCapacity = 9;                 // şerit 1280×720'de bu kadar öğeyi yazısıyla sığdırır
        public const int ShellLeftWidth = 292, ShellRightWidth = 324;             // ≥ 1360 px
        public const int ShellLeftWidthMedium = 268, ShellRightWidthMedium = 320; // 1280 px dolayı
        public const int ShellLeftWidthNarrow = 232, ShellRightWidthNarrow = 276; // en küçük pencere
        public const int ShellMediumWidth = 1360, ShellNarrowWidth = 1160;        // bu genişliklerin ALTINDA orta / dar ölçü
        public const int StatusVisibleMs = 6000;           // bilgi iletisi araç satırında bu kadar durur (hata kalıcıdır)
        public const int TimelineToolbarHeight = 42;
        public const int TransportHeight = 52;
        public const int PlayButtonSize = 40;              // yuvarlak oynat düğmesi
        public const int SearchBoxWidth = 400;
        public const int SearchRowHeight = 40;
        public const int SearchCardWidth = 620, SearchCardHeight = 516, SearchCardBoxHeight = 38;   // Ctrl+K: ortada açılan arama
        public const int SearchKeysWidth = 96;             // sağdaki kısayol sütunu
        public const double SearchDim = 0.55;              // arama açıkken arkasındaki karartma
        public const int ToolCardHeight = 48;              // başlık + alt yazı (Vuruş araçları, "Ne yapalım?" adımları)
        public const int ChipHeight = 28;
        /// <summary>Tuvalin hazır arka plan renkleri: projeye yazılan VERİ (temayla değişmez).</summary>
        public static readonly string[] CanvasSwatches = { "#000000", "#FFFFFF", "#F5B841", "#FF6B6B", "#5B8CFF", "#3CCB7F" };
        public const int ProjectNameMaxWidth = 165;        // editör araç şeridindeki proje adı düğmesi en çok bu kadar

        // G88: ana ekran (sol ray + içerik)
        public const int HomeRailWidth = 184;              // sol ray: simge + yazı
        public const int HomeRailItemHeight = 40;
        public const int HomeRailMarkWidth = 3;            // seçili satırın solundaki Accent çizgi
        public const int HomePagePadding = 32;             // içeriğin sol/sağ boşluğu
        public const int HomeTopCardHeight = 216;          // "Kaldığın yerden devam et" ve "Yeni proje" kartları (geniş pencerede uzar)
        public const int HomeTopCardMaxHeight = 280;
        public const int HomeNewCardWidth = 344;           // en az; geniş pencerede satırın HomeNewCardShare kadarı, en çok HomeNewCardMaxWidth
        public const int HomeNewCardMaxWidth = 520;
        public const double HomeNewCardShare = 0.30;
        public const int HomeCardMinWidth = 224;           // ızgara kartı bundan dar olmaz; kalan genişlik kartlara bölünür
        public const int LabelInset = 3;                   // AutoSize etiketin yazıdan önce bıraktığı boşluk: yazı karta hizalansın diye geri alınır
        public const int HomeActionHeight = 40;            // büyük düğmeler
        public const int HomeTileHeight = 72;              // oran karoları
        public const int HomeRatioIconSize = 40;           // oran karosundaki çerçevenin uzun kenarı
        public const int HomePreviewTileHeight = 112;      // tema / dil karoları
        public const int HomeFormWidth = 560;              // Ayarlar ve Hesabım kartlarının en çok genişliği
        public const int HomeAvatarSize = 64;
        public const float HomeIconSize = 24f;             // boş durum ve küçük resimsiz kart simgesi (pt)
        public const double HomeBackdropDim = 0.55;        // küçük resmin kutuyu dolduran bulanık kopyası bu kadar karartılır
        public const int HomeCardBatch = 12;               // ekran dışındaki kartlar bu kadarlık gruplarla sonradan kurulur
        /// <summary>Sayfa başlığı: Segoe UI Semibold 18.</summary>
        public static readonly Font PageTitleFont = MakeTitleFont(18f);

        private static readonly Dictionary<float, Font> IconFonts = new Dictionary<float, Font>();

        /// <summary>
        /// Simge yazı tipi: Windows 11 "Segoe Fluent Icons", yoksa Windows 10 "Segoe MDL2 Assets" (ikisi de sistemle gelir; dosya/telif yok).
        /// Glif = yazı tipindeki bir karakter (ör. U+E768 = oynat üçgeni): resim dosyası yerine yazı gibi çizilir, her boyda keskin.
        /// </summary>
        public static Font IconFont(float size)
        {
            lock (IconFonts)
            {
                Font f;
                if (IconFonts.TryGetValue(size, out f)) return f;
                f = MakeIconFont("Segoe Fluent Icons", size) ?? MakeIconFont("Segoe MDL2 Assets", size) ?? new Font("Segoe UI Symbol", size);
                IconFonts[size] = f;
                return f;
            }
        }

        /// <summary>Simge yazı tipinin adı (rapor/test için).</summary>
        public static string IconFontName { get { return IconFont(IconGlyphSize).Name; } }

        private static Font MakeIconFont(string family, float size)
        {
            try
            {
                var f = new Font(family, size);
                if (f.Name == family) return f;   // yazı tipi yoksa GDI+ sessizce başka aileye düşer
                f.Dispose();
            }
            catch (ArgumentException) { }
            return null;
        }

        // ---------------------------------------------------------------- Uygulama

        /// <summary>
        /// Formu (ve TÜM alt kontrollerini, özyinelemeli) o anki temaya boyar ve kaydeder: SetTheme sonradan bu formu yeniden boyar.
        /// Formu değiştirmek gerekmez; kendi çizen kontroller IThemeAware ile "kendim boyarım" der.
        /// </summary>
        public static void Apply(Control root)
        {
            ThemeApplier.Apply(root);
        }

        /// <summary>
        /// Hocanın formları (giriş, kayıt, ana ekranlar, kullanıcı yönetimi) için: YALNIZ renkler temaya girer, yazı tipi ve yerleşim
        /// tasarımcıdaki gibi kalır (form yazı tipi değişseydi AutoScaleMode.Font tüm kontrolleri yeniden ölçeklerdi). Tema değişince yeniden boyanır.
        /// </summary>
        public static void ApplyColorsOnly(Control root)
        {
            ThemeApplier.ApplyColorsOnly(root);
        }
    }
}
