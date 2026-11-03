# Görsel tasarım temeli (G21)

Koyu + açık tema, yumuşak modern görünüm. Tek kaynak: `MyProject.UI\UiTheme.cs`. Kit: `MyProject.UI\Controls\`.
Tema motoru: `MyProject.UI\Theme\` (`ThemeApplier`, `NativeTheme`, `IThemeAware`). Kayıt: `%LOCALAPPDATA%\VideoEfektEditoru\settings.json`.

## Belirteçler (token) — rengin ANLAMI; formlar hex yazmaz, `UiTheme.Surface` gibi ad yazar
| Belirteç | Koyu | Açık | Ne için |
|---|---|---|---|
| Background | #1B1C20 | #F3F4F6 | pencere zemini |
| Surface | #23252B | #FFFFFF | panel / liste zemini |
| SurfaceRaised | #2C2F36 | #FFFFFF | kart, ikincil düğme |
| SurfaceHover | #353943 | #EEF0F3 | fare üstünde |
| InputBackground | #191A1E | #FFFFFF | metin / sayı kutusu |
| Border | #3E424C | #D5D9E0 | ince çerçeve, kaydırıcı izi |
| Text / MutedText | #E8E9ED / #A0A4AE | #1F2328 / #5F6672 | ana / ikincil metin |
| Accent / AccentHover / AccentText | #5B8CFF / #7AA2FF / #0B1020 | #2F5BD8 / #2449B8 / #FFFFFF | birincil düğme, seçim, dolgu / üstündeki metin |
| Danger / Success / Warning | #FF6B6B / #3CCB7F / #F5B841 | #C62F35 / #1A7F49 / #A86B00 | hata / başarı / uyarı |
| DangerText | #1A0B0B | #FFFFFF | Danger zeminli düğmenin yazısı (G24: koyu temada beyaz yazı zayıftı) |
Zaman çizgisi (`Timeline*`), `Gutter*`, `CardSelected*` da temaya göre değişir; kategori çubuk renkleri iki temada aynıdır.
Kontrast kapısı `ThemeUiSandbox`'ta: Text ≥ 7, MutedText ≥ 4,5, AccentText/Accent ≥ 4,5, DangerText/Danger ≥ 4,5, Danger/Surface ≥ 4,5, Accent/Surface ≥ 3 (WCAG).

## Ölçüler (96 dpi, `UiTheme` sabitleri)
Köşe: `RadiusSmall` 6 (giriş kutusu), `Radius` 8 (düğme, kart), `RadiusLarge` 12 (büyük panel). `ControlHeight` 32.
Boşluk: `Space1..5` = 4, 8, 12, 16, 24 (eski `Gap` 8, `SmallGap` 4 de geçerli). Yazı tipi: `BodyFont`, `BoldFont`, `TitleFont` (14), `CaptionFont` (8,25), `MonoFont`.
Kitin kendi ölçüleri de burada: `SliderTrackHeight`, `SliderThumbSize`, `ToggleWidth/Height`, `FocusRingWidth/Gap`, `DisabledOpacity`...

## Kit kontrolleri — ne zaman hangisi
| Kontrol | Yerine | Not |
|---|---|---|
| `RoundButton` (`Kind`: Primary/Secondary/Ghost/Danger) | Button | Birincil düğme ekranda EN FAZLA 1; silme = Danger |
| `CardPanel` (`HeaderText`, `Collapsible`, `AddHeaderAction`) | GroupBox / Panel | parametre bölümleri; içindekiler de temaya girer |
| `ModernSlider` (`ValueChanged` önizleme, `ValueCommitted` kayıt) | TrackBar | çift tık = `DefaultValue` |
| `NumberBox` (`Unit`, `DecimalPlaces`, `Increment`) | NumericUpDown | "12,5" ve "12.5" kabul; geçersizde eski değer + 1 sn kırmızı kenar |
| `SegmentedTabs` | TabControl başlıkları | içeriği değiştirmek kullananın işi |
| `ToggleSwitch` | CheckBox | "Ses" gibi aç/kapa |
| `ColorSwatch` | renk düğmesi + ColorDialog | `Color`, `ColorChanged`; hex MonoFont |
| `RoundProgressBar` (`Value` 0..100, `Indeterminate`) | ProgressBar | 8 px hap; iz Border, dolgu Accent. Belirsizde kayan parça, 30 fps zamanlayıcı yalnız görünürken. Yüzde yazısıyla AYNI sayıdan beslenir |
| `RoundInputBox` (`Text`, `PlaceholderText`, `Multiline`, `ReadOnly`, `MaxLength`) | TextBox (arama, ad, açıklama, dosya yolu) | kitin TEK metin kutusu: yuvarlak çerçeve + odakta Accent kenar; boşken soluk ipucu; `TextChanged`, `KeyDown`; iç kutu `InnerTextBox` |
| `RoundComboBox` (`Items`, `SelectedIndex`, `SelectedItem`) | ComboBox | kapalıyken seçili metin + ▾; tıklayınca temalı açılır menü; ↑ ↓ seçimi değiştirir |
| `ThinScrollBar` (`Orientation`, `Minimum`/`Maximum`/`LargeChange`/`SmallChange`/`Value`, `Scroll`) | HScrollBar / VScrollBar | 8 px'lik yuvarlak uçlu tutamak (Border; fare üstünde MutedText), iz yok; tekerlek + sürükleme + iz tıklaması. `Value` en çok `Maximum - LargeChange + 1` (HScrollBar kuralı) |
| `RoundRect.Path` | — | tüm yuvarlak çizimlerin ortak yolu (GraphicsPath + AntiAlias) |

`CardPanel` başlık eylemleri (`AddHeaderAction`) kartın yuvarlak üst köşesine binmez: kart eylemin yüksekliğini `HeaderHeight - Radius`'a kısar, yukarıdan `Radius/2` içeride durur.
`CardPanel`: açık temada kart zemini ile yüzey ikisi de beyaz olduğundan 1 px `Border` kenarı çizilir; koyu temada kenar yok.

## Arayüz kiti v2 (G38): simge düğmesi, kaydırma alanı, Göster, zarf
| Kontrol | Yerine | Not |
|---|---|---|
| `IconButton` (`Glyph`, `ToolTipText`, `Checked`, `Small`, `SetIcon`) | yazılı düğme (Oynat, Ses, Tam ekran…) | 32×32 (küçük 24×24), Ghost; glif Segoe Fluent Icons / MDL2 (`IconGlyphs` sabitleri, `UiTheme.IconFont`). İpucu ZORUNLU ve kısayolu yazar ("Oynat (Boşluk)"). `RoundButton`'dan türer → gerçek tık = 1 Click |
| `ScrubSlider` (`Label`, `Unit`, `Minimum`/`Maximum`/`SoftMaximum`, `Step`, `Decimals`, `IsInteger`, `DefaultValue`, `ValueChanged` canlı, `ValueCommitted` bırakınca) | NumberBox + oklar + ayrı kaydırıcı | satırın tamamı kontrol, 32 px. Sürükle = Δpx × aralık / genişlik; Shift = 1/10, Ctrl = adıma yapıştır; imleç gizlenir ve her harekette basılan noktaya geri konur ("sonsuz sürükleme"). Tıkla/çift tık = yaz ("12,5" ve "12.5"; Enter kaydeder, Esc vazgeçer). Sağ tık: Varsayılana dön / Değeri kopyala. Ctrl+tekerlek = adım; çıplak tekerlek paneli kaydırır, değeri değiştirmez |
| `ParamSweep` (UI\Editor) | — | "Göster" ▷: değer 2000 ms'de en küçük→en büyük→en küçük (`v = min + (max−min)(1−cos 2πt/T)/2`). Belgeye YAZILMAZ: oturum belgesinin kopyası önizleme oynatıcısına verilir; durunca (tekrar bas, Esc, seçim değişimi) eski değer ve kafa konumu döner |
| `EnvelopeGraph` (üç tutamak) | — | yükseliş tepesi, tutma sonu, sönüm sonu yatay sürüklenir (Shift ince); `ValueChanged` canlı, `ValueCommitted` bırakınca = tek geri al adımı |

Test kuralı: tık/sürükleme testleri pencereye gerçek fare mesajı (WM_LBUTTONDOWN/MOUSEMOVE/UP) gönderir; `PerformClick` yetmez (çift Click hatasını gizler).

## Yerli kaydırma çubukları ve kategori listesi (G25)
- Windows'un kendi çizdiği kaydırma çubukları (`ScrollableControl.AutoScroll` panelleri, `RichTextBox`, çok satırlı `TextBox`, `ListBox`, `DataGridView`) `ThemeApplier` tarafından
  `SetWindowTheme("DarkMode_Explorer" / "Explorer")` ile temalanır; kapsayıcıda bir kez **tutamak oluşunca** ve her tema değişiminde yinelenir. Ölçüm (gerçek görünüm,
  `PrintWindow`): koyu temada hepsi koyu, açıkta açık, geçişte geri dönüyor. **Dikkat:** `DrawToBitmap` ile alınan PNG yerli çubukları yanlış gösterebilir; görünümü
  `tools\Shared\ScreenCapture.cs` (gerçek ekran/PrintWindow) ile kontrol et.
- `HScrollBar`/`VScrollBar` kullanma: `SetWindowTheme` onlarda etkisiz kalabilir ve boyutları temaya uymaz; yerine `ThinScrollBar` (zaman çizgisi bunu kullanır).
- **Efekt kategorileri tek kaynaktan**: `MyProject.Effects\EffectCategories.cs` — sıra `Darbe, Renk, Bozulma, Doku, Çerçeve, Işık, Genel`. `Normalize` büyük/küçük harf ve
  Türkçe karakteri (ı/ş/ğ/ü/ö/ç) yok sayar, bilinmeyen/boş → `Genel`. Kütüphane grup sırası, `UiTheme.CategoryColor` ve zaman çizgisi çubuk rengi aynı listeyi kullanır;
  renk tablosu yalnız `UiTheme.CategoryColor`'da (iki temada aynı; hepsi beyaz çubuk metniyle ≥ 3 kontrast): Işık `#B9832A`, Genel gri.
- Devre dışı `RoundButton`: metin alfayla değil, **zeminle karışmış opak renkle** solar (GDI `TextRenderer` alfayı yok sayar); kontrast 1.8 ile 3.0 arasında kalır.

## Shader editörü (G24): kod renklendirme
`CodeEditorBox` yazmayı bıraktıktan 300 ms sonra (en çok 400 satır) metni tarar: yorumlar `MutedText`, `@label @min @max @default @unit @desc @color`
işaretleri `Accent`, anahtar sözcükler (`uniform half4 float … return if else for const`) `Warning`, sayılar `Success`, gerisi `Text`.
Boyama yalnız karakter rengidir; metin, imleç, seçim, kaydırma ve geri al yığını değişmez (RichEdit'in TOM `ITextDocument.Undo(tomSuspend)` ile geri alma
kaydı boyama sırasında durdurulur). Geçerli satırın numarası kenar sütununda `SurfaceHover` bandıyla işaretlenir.
Ağırlık "hapı" (`WeightPill`): hafif = Success, orta = Warning, ağır / çok ağır / hatalı = Danger; zemin o rengin %20'si, yazı aynı renk.

## Yeni form şablonu
```csharp
public MyForm()
{
    InitializeComponent();          // ya da elle kurulum
    // ... kontrolleri ekle (kit + sıradan: TextBox, ComboBox, DataGridView, Label ...)
    UiTheme.Apply(this);            // TÜM alt kontrolleri türüne göre boyar ve formu kaydeder (SetTheme yeniden boyar)
}
```
`Apply` sıradan kontrolleri kendisi boyar (zemin, metin, düz düğme, DataGridView stilleri, koyu başlık/kaydırma çubuğu).
Sonradan eklenen çocuklar da boyanır. Soluk metin için `label.ForeColor = UiTheme.MutedText` yaz; rol korunur, tema değişince yenisini alır.
Kendi çizen kontrol (`OnPaint` içinde UiTheme okuyan) `IThemeAware.ApplyTheme()` uygularsa Apply onu boyamaz ve çocuklarına inmez;
kapsayıcı kit kontrolü `IThemeContainer` uygularsa çocuklarına da iner. Kendi çizen kontrolde renk önbelleği tutma; çizim anında `UiTheme.X` oku
(tema değişince `SetTheme` formu `Invalidate(true)` eder; önbellek zorunluysa `UiTheme.ThemeChanged` olayını dinle ve `Dispose`'da bırak).

## Kurallar
- Sabit renk yok (`Color.FromArgb`, `SystemColors` yok), `new Font(...)` yok, sihirli piksel yok: hepsi `UiTheme`'den.
- Gölge yok, kalın kenarlık yok; düz yüzey + ince `Border`. Köşe 8 (giriş kutusu 6). Tek vurgu rengi: `Accent`.
- Köşe dışı ebeveyn rengiyle doldurulur (`RoundRect.ParentBack`), "kare leke" kalmasın. Çizimde `SmoothingMode.AntiAlias`.
- Klavye odağı görünür (Accent halka), her kontrol Tab ile gezilir, `AccessibleName` ayarlanır.
- Hocanın formları (Login, kullanıcı yönetimi, ana menüler) `Apply` çağırmaz → temaya girmez; ana menüdeki "Görünüm" düğmesi tema geçişidir.
- Tema değiştirme: `UiTheme.SetTheme(ThemeKind.Light)` (kaydeder, açık formları boyar); açılışta `UiTheme.LoadSaved()`.
