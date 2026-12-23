# Görsel tasarım temeli (G21)

Koyu + açık tema, yumuşak modern görünüm. Tek kaynak: `MyProject.UI\UiTheme.cs`. Kit: `MyProject.UI\Controls\`.
Tema motoru: `MyProject.UI\Theme\` (`ThemeApplier`, `NativeTheme`, `IThemeAware`). Kayıt: `%LOCALAPPDATA%\VideoEfektEditoru\settings.json`.

## Belirteçler (token) — rengin ANLAMI; formlar hex yazmaz, `UiTheme.Surface` gibi ad yazar
| Belirteç | Koyu | Açık | Ne için |
|---|---|---|---|
| Background | #15161A | #EEF0F4 | pencere zemini |
| Surface | #1E2026 | #FFFFFF | panel / liste zemini |
| SurfaceRaised | #282B33 | #FFFFFF | kart, ikincil düğme |
| SurfaceHover | #323640 | #E9ECF1 | fare üstünde |
| InputBackground | #15161A | #FFFFFF | metin / sayı kutusu |
| Border | #434857 | #D5D9E0 | ince çerçeve, kaydırıcı izi |
| Text / MutedText | #ECEDF1 / #A6ABB8 | #1F2328 / #5F6672 | ana / ikincil metin |
| Accent / AccentHover / AccentText | #5B8CFF / #7AA2FF / #0B1020 | #2F5BD8 / #2449B8 / #FFFFFF | birincil düğme, seçim, dolgu / üstündeki metin |
| Danger / Success / Warning | #FF6B6B / #3CCB7F / #F5B841 | #C62F35 / #1A7F49 / #A86B00 | hata / başarı / uyarı |
| DangerText | #1A0B0B | #FFFFFF | Danger zeminli düğmenin yazısı (G24: koyu temada beyaz yazı zayıftı) |
Zaman çizgisi (`Timeline*`), `Gutter*`, `CardSelected*` da temaya göre değişir; kategori çubuk renkleri iki temada aynıdır.
`TimelineReach` (#F5B841, iki temada aynı): seçili efektin etkilediği kliplerin çerçevesi; küçük resmin üstünde durduğu için temaya göre değişmez.
Katman başlığı 212 px (`TimelineHeaderWidth`): ad solda, M · S · Kilit · Göz · "+" TEK satırda ve bütün satırlarda aynı hizada; dosya adı başlıkta değil klibin üstünde. "+ …" davetleri kesik çizgili kutudur; fareyle üstüne gelince Accent olur.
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

## Ana ekran (G88) — `MyProject.UI\Home\`
Girişten sonraki tek pencere `HomeForm`: solda `HomeRailWidth` (184) ray, sağda sayfa. Yönetici ve kullanıcı aynı formu görür; yöneticinin rayında "Yönetim" başlığı
altında Kullanıcılar ve İşlem kayıtları da vardır (var olan pencereleri açar). Editör buradan projeyle açılır, ayrı bir "Video Editörü" düğmesi yoktur.

| Sayfa | Sınıf | İçerik |
|---|---|---|
| Projelerim | `HomeProjectsPage` (`ProjectsView`'dan türer) | üstte devam kartı (`ProjectCardStyle.Hero`) + "Sıfırdan başla" kartı (oran karoları, Yeni proje, Video seç); altında arama ve ızgara (`Grid`). Hiç proje yoksa davet |
| Kütüphanem | `LibraryView` | Efektler · Ayarlar · Kombolar · Geçişler; `KutuphanemForm` penceresi de aynı görünümü gösterir |
| Ayarlar | `HomeSettingsPage` | tema ve dil karoları; seçim hemen uygulanır, "Kaydet" yok. Dil değişince ana ekran yerinde yeniden kurulur, ileti yalnız açık editör varsa |
| Hesabım | `HomeAccountPage` | ad, e-posta, yetki, Parola değiştir, Çıkış yap |

- **Ortak parça kopyalanmaz:** proje eylemleri `ProjectsView`'da, kütüphane `LibraryView`'da; eski pencereler (`ProjectsForm`, `KutuphanemForm`) ince kabuktur.
- **Proje kartı:** önce görüntü, sonra ad, en altta tek soluk satır ("Dün · 00:31 · 16:9"). Dikey videonun boşluğu görüntünün kendi bulanık, karartılmış kopyasıyla dolar.
- **`OptionTiles`** (kit): resimli tek seçim karoları. Seçili karo Accent kenarlıdır, dolgulu değildir: birincil düğmeyle yarışmaz. ← → ile gezilir.
- **`RoundButton.LeadingGlyph`**: yazının solunda simge. Sayfa başlığı `UiTheme.PageTitleFont` (18).
- **Klavye:** Tab = ray → devam kartı → oran → Yeni proje → Video seç → arama → kartlar; Enter açar, Ctrl+N yeni proje, Ctrl+F arama, Esc aramayı temizler, PageUp/PageDown/Home/End kaydırır.
- **Kaydırılan kart listesi:** düz `Panel`/`FlowLayoutPanel` + `AutoScroll` KULLANMA, `SmoothScrollPanel`/`SmoothFlowPanel` kullan: düz olanda hızlı kaydırınca çizim kuyrukta
  geride kalır ve kartların izi ekranda çoğalır. Kart çiziminde ölçeklenmiş resmi önbellekle. Bu hata `DrawToBitmap`/`PrintWindow` ile GÖRÜNMEZ (ikisi yeniden çizer).
- **Devam kartı** dosyası duran en yeni videolu projedir; boş deneme projesi öne geçmez.
- **Hız:** ekrana sığan kartlar hemen, kalanlar 12'lik gruplarla; küçük resimler arka planda gelir.
- **Eski menüye dönüş:** `%LOCALAPPDATA%\VideoEfektEditoru\settings.json` içine `"classicMenu": true` yazılırsa girişten sonra eski `UserMainForm` / `AdminMainForm` açılır.
  Bilerek arayüzde yoktur. Eski formlar ve `MainMenuExtras` silinmez.
- Test: `tools\HomeUiSandbox` (bölüm adıyla tek bölüm koşar: `-- video`, `-- shots <klasör>`).

## Editör düzeni "Sakin" (G98) — `MyProject.UI\Editor\Shell\`

Beş alan: üst çubuk · sol şerit + bölüm paneli · önizleme + oynatma satırı · sağ kart · zaman çizgisi kartı. Kartların arası `ShellGap`.

| Alan | İçinde ne var |
|---|---|
| Üst çubuk | geri, proje adı ▾ (proje menüsü), Kaydet, aramayı açan kutu (Ctrl+K), geri al / yinele / geçmiş, oran, **Dışa aktar** (tek birincil düğme) |
| Sol şerit (`RailButton`) | Medya, Efekt, Geçiş, Kombo, Yazı, Ses, Vuruş. Açık bölüme ikinci tık paneli kapatır |
| Oynatma satırı | süre (tek satır), ses, oynatma düğmeleri, Önce/Sonra, Kamera, Kırp, Güvenli alan, Tam ekran |
| Sağ kart (`ShellPage`) | seçilinin ayarları; seçim yoksa Proje. "Projedeki efektler" ve "Geçmiş" aynı kartta sayfa olarak açılır |
| Zaman çizgisi araç satırı | Böl ▾, Sil ▾, Çoğalt, İşaret, keyframe'ler, Eğri, Otomatik; ortada ileti; sağda Yakala ve yakınlaştırma |

- **Kullanıcıya iç kimlik gösterilmez** (`fx_2`, `cl_1`): ad + tür + zaman yazılır (`InspectorHeader`). Kimlik yalnız komut kutusunda ve JSON'dadır.
- **Kesik yazı yok:** sığmayan ad önce incelir, sonra küçülür (`FitText`). Yarım kalacak ipucu hiç çizilmez.
- **Yatay kaydırma çubuğu yok.** Dikey kaydırma ince tutamaktır (`ThinScrollSkin`): 12 px tıklama alanı, 8 px görünen tutamak; kaydırılan panel `SmoothScrollPanel` / `SmoothFlowPanel` olur.
- **Durum ile eylem ayrı görünür:** kaydedilecek değişiklik varken "Kaydet" çerçeveli düğmedir, yokken yalnız soluk "Kaydedildi" yazısı. İkisi aynı genişliktedir, öteki düğmeler oynamaz.
- Bilgi iletisi `StatusVisibleMs` sonra çekilir; hata kalır.
- ◀ ▶ yalnız ayarın anahtarı varken görünür; ◆'nin yeri değişmez.
- Zemini `Surface` olan kapsayıcı `IThemeSurface` uygular (açık temada `Surface` ile `SurfaceRaised` aynı beyazdır; işaret olmazsa koyuya dönünce içi başka renkte kalır).
- Efekt kartının durağan resmi en belirgin andan, biraz güçlendirilmiş ayarla çizilir (`ThumbEffectIntensity`, `ThumbPixelBoost`); video karesi çok karanlıksa örnek kare kullanılır. Fareyle üstüne gelince gerçek ayarla oynar.

### Sağ panel sekmeleri (G98 Aşama 2)

Denetçiler `ITabbedInspector`dır; şerit `InspectorTabs`. Seçilen türün son açık sekmesi hatırlanır, yeni öğe seçilince sayfa başa döner.

| Seçili | Sekmeler |
|---|---|
| Efekt | **Ayarlar** (hızlı stiller, Güç, Görünürlük, efektin kendi ayarları, kapalı "Gelişmiş": karışım modu, etiket, tohum) · **Zaman** (başlangıç, süre, sona kadar, zarf) · **Müzik** (müziğe bağla, modülasyon) · **Bölge** (maske) |
| Klip | **Görüntü** (ölçek, konum, dönme, opaklık, ayna, karışım, kırp, arka plan, maske) · **Hız ve ses** (yalnız videoda) · **Hareket** (animasyon, hareket bulanıklığı, odak noktası, modülasyon) · **Efektler** |
| Yazı | **Metin** (metin, hazır stiller, biçim) · **Görünüm** (konum, efektler, gelişmiş, opaklık ve karışım) · **Hareket** (giriş/çıkış, bulanıklık, modülasyon) · **Kelime** |

- **Kutu içinde kutu yok:** panelde kart `CardPanel.Flat`tır; bölümü yalnız başlığı ayırır. Tek bölümlü sekmede başlık da yazılmaz.
- **Ayar satırı** iki satırlıdır (`ScrubSlider.Stacked`, 40 px): üstte ad, ▷ ◀ ◆ ▶ ve değer; altta ince çizgi. Değere tıkla = yaz, çizgiye bas = oraya git, çift tık = varsayılan, ok tuşları = adım. Düğmeleri `ScrubSide` dizer.
- **Çizgi olağan aralığı gösterir** (`SoftMinimum`/`SoftMaximum`); yazarak gerçek sınıra kadar gidilir. Güç yüzdedir (`Percent`) ve %100 yeri işaretlidir (`Mark`).
- **Anahtar işaretleri çizilir**, yazı tipinden yazılmaz: ◆ ve ◈ yazı tipinde ◇'den çok küçük çıkar.
- **"Ağır efekt" rozeti** yalnız kare başına 100 ms'yi aşan efektte çıkar; ms ve ne yapılacağı ipucundadır.
- **Önizleme:** yuvarlak köşe ve siyah zemin tuvalin kendisindedir; çevresi panelin rengidir. Döndürme topuzu hep tuvalin içindedir.
- **Zaman çizgisi:** oynatma çizgisi adların üstünde kesilir. Kendi efekti olan klipte sağ üstte `fx N`. Boş projede Yazı / Video / Ses yerleri çizilir; belgede katman yoktur, basınca açılır.

### Ekleme, vuruş paneli ve arama (G98 Aşama 3–4)

- **"Medya" ile eklenen video ve görsel ana videonun sonuna gelir**; yeni katman açılmaz, var olan dosya değişmez. "Bu projede" kartı ve pencereye bırakma da aynıdır. Üst üste koymak isteyen klibi yukarı sürükler. Ses oynatma çizgisinin olduğu yere gelir.
- **"Video Aç…" yoktur.** Dosyayı değiştirmek: klibe sağ tık → "Değiştir…". Kayıp video da buradan bağlanır.
- **Vuruş paneli** (`BeatSetupView`): ayar değiştikçe motorun planı sorulur; konacak yerler zaman çizgisinde `TimelineReach` sarısı çizgidir, düğme "Koy (N yer)" yazar. Panel vuruş hesabı yapmaz. Yarım kalan ayar bölüm değiştirince kaybolmaz.
- **Sonuç** (`BeatGroupPanel`): konanlar tek grup, tek katmandır (katman adı "Flaş ×12"). Seçim grubun tamamıysa sağda ne kondu, nerelere kondu, sıklık, Güç, ayır ve kaldır görünür. Elle değiştirilmiş parça varsa yeniden dizmeden önce sorulur.
- **Tempo** (`TempoSection`, G107): vuruş çözümlemesi varsa panelin üstünde durur; BPM kutusu, altında ÷2 · ×2 · ×3/2. "Yarım kaydır", "Otomatiğe dön" ve "Yeniden diz" yalnız işe yarayacakları anda görünür.
- **Kelime sekmesi** (G107): kelimeler çip olarak durur, tıklanınca oynatma çizgisi oraya gider ve altında o kelimenin yazısı, başlangıcı, süresi açılır. Bitişik kelimenin sınırı birlikte kayar, arada boşluk ya da çakışma oluşmaz.
- **Bütün öğeleri etkileyen ayar** (varsayılan hareket bulanıklığı) Proje panelindedir; öğenin kendi değeri varsa o geçerlidir.
- **Bir panelin son adımı** `ButtonKind.Strong`dur (seçili çip gibi yazı renginde dolu). Vurgu mavisi "Dışa aktar"da kalır.
- **Ctrl+K** (`EditorSearch`) ortada açılır, arkası kararır. Kutu boşken bütün özellikler listelenir (ad · bölüm · kısayol); efekt, geçiş, arka plan, ayar ve kombo adları yalnız yazınca katılır. Yeni bir eylem eklenince `EditorForm.SearchEntries`'e satırı ve eş anlamlıları da yazılır.

## Kurallar
- Sabit renk yok (`Color.FromArgb`, `SystemColors` yok), `new Font(...)` yok, sihirli piksel yok: hepsi `UiTheme`'den.
- Gölge yok, kalın kenarlık yok; düz yüzey + ince `Border`. Köşe 8 (giriş kutusu 6). Tek vurgu rengi: `Accent`.
- Köşe dışı ebeveyn rengiyle doldurulur (`RoundRect.ParentBack`), "kare leke" kalmasın. Çizimde `SmoothingMode.AntiAlias`.
- Klavye odağı görünür (Accent halka), her kontrol Tab ile gezilir, `AccessibleName` ayarlanır.
- Hocanın formları (Login, kullanıcı yönetimi, ana menüler) `Apply` çağırmaz → temaya girmez; tema ana ekranın Ayarlar sayfasından (klasik menüde "Görünüm" düğmesinden) değişir.
- Tema değiştirme: `UiTheme.SetTheme(ThemeKind.Light)` (kaydeder, açık formları boyar); açılışta `UiTheme.LoadSaved()`.
