# G21 · Görsel tasarım temeli: koyu/açık tema + yumuşak modern kontrol kiti

| Alan | Değer |
|---|---|
| Dalga | 6 |
| Bağımlılık | G12 ✅, G14 ✅ (commit d614d6a) |
| Boyut | büyük (effort high) |
| Durum | 📝 prompt hazır |

> K-030: görsel tasarım aşaması başladı. Öğrenci: "çok dikdörtgen gibi; yumuşak modern olsun", tema **koyu + açık, seçilebilir**.
> G21 yalnız TEMEL: tema sistemi + kontrol kiti + otomatik (özyinelemeli) tema uygulama. Ekranların kitle yeniden yapılması sonraki görevlerde:
> G22 Parametreler + preset/paket düzenleme, G23 editör (kütüphane kartlarında açık videonun karesi), G24 diğer ekranlar. G20 ile AYNI ANDA çalışır.
> Renkler BM tarafından WCAG kontrastıyla denendi (scratchpad `contrast.ps1`): koyu metin/zemin 14,0, soluk 6,8; açık 14,4 / 5,3.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi oku ("Arayüz (WinForms) kuralları", "Test"). Bu promptla çelişirse bu prompt geçerlidir.
- Okuyacağın kod: MyProject.UI\UiTheme.cs (TÜM görünüm değerlerinin tek kaynağı), Program.cs, MainMenuExtras.cs, UserMainForm.cs, AdminMainForm.cs
  (yalnız MainMenuExtras satırları); örnek ekranlar (yalnız OKU, değiştirme): Presets\PresetManagerForm.cs, Presets\PresetCard.cs,
  Editor\Library\LibraryPanel.cs, Editor\Timeline\TimelineView.cs (UiTheme kullanımı); test kalıbı: tools\PresetUiSandbox\Program.cs.
- AYNI ANDA başka bir worker (G20 · oynatma kafası) çalışıyor. Onun dosyaları: MyProject.Engine\Preview\PreviewPlayer.cs, Editor\TransportBar.cs,
  Editor\Timeline\TimelineView.cs, Editor\EditorForm.cs, tools\RenderSandbox, tools\TimelineSandbox. Bunlara DOKUNMA. EditorUiSandbox'a o da
  dokunabilir: düzenlemeden HEMEN önce yeniden oku, yalnız gerekeni değiştir.
- check.ps1'i G20 de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev (neden)
Ekranlar "çok dikdörtgen" görünüyor (Windows'un düz gri kontrolleri). Hedef: CapCut/modern uygulamalar gibi YUMUŞAK ve MODERN — yuvarlak köşeler, düz
(gölgesiz/kenarlıksız) yüzeyler, tek vurgu rengi, tutarlı boşluk; KOYU ve AÇIK tema, kullanıcı seçer. Mimari zaten hazır (K-028): formlar renk/yazı
tipi/boşluğu yalnız UiTheme'den alıyor. Bu görev: (1) UiTheme'i iki temalı yap, (2) mevcut ekranları DEĞİŞTİRMEDEN otomatik temaya sok,
(3) sonraki görevlerin kullanacağı kontrol kitini yaz, (4) bir galeri ekranıyla iki temada göster.

## 1) Tema modeli — MyProject.UI\UiTheme.cs (+ gerekirse Theme\ThemePalette.cs)
- enum ThemeKind { Dark, Light }; UiTheme.Current (varsayılan Dark — video editörlerinde önizleme öne çıksın).
- Mevcut TÜM renk üyeleri ADLARIYLA kalır (Background, Surface, Text, MutedText, Accent, Danger, PreviewBackground, Timeline*, CardSelected*, Gutter*...)
  ama `static readonly` alan yerine o anki paletten dönen `static` ÖZELLİK olur (okuyan kod değişmeden derlenir). Sabitler (Gap, ButtonHeight...) ve
  yazı tipleri AYNI kalır (mevcut düzenler bunlara göre ölçülü; testler genişlik kontrol ediyor).
- Yeni belirteçler (token) ve değerleri:
  | Belirteç        | Koyu     | Açık     | Ne için |
  | Background      | #1B1C20  | #F3F4F6  | pencere zemini |
  | Surface         | #23252B  | #FFFFFF  | panel / liste zemini |
  | SurfaceRaised   | #2C2F36  | #FFFFFF  | kart, düğme (ikincil) |
  | SurfaceHover    | #353943  | #EEF0F3  | fare üstünde |
  | InputBackground | #191A1E  | #FFFFFF  | metin/sayı kutusu |
  | Border          | #3E424C  | #D5D9E0  | ince ayırıcı/çerçeve |
  | Text            | #E8E9ED  | #1F2328  | ana metin |
  | MutedText       | #A0A4AE  | #5F6672  | ikincil metin |
  | Accent          | #5B8CFF  | #2F5BD8  | birincil düğme, seçim, kaydırıcı dolgusu |
  | AccentHover     | #7AA2FF  | #2449B8  | |
  | AccentText      | #0B1020  | #FFFFFF  | vurgu zemini üstündeki metin |
  | Danger          | #FF6B6B  | #C62F35  | hata, sil |
  | Success         | #3CCB7F  | #1A7F49  | başarı |
  | Warning         | #F5B841  | #A86B00  | uyarı |
  | PreviewBackground | #000000 | #000000 | |
  Zaman çizgisi renkleri: koyu temada BUGÜNKÜ değerler; açık temada aynı anlamda açık karşılıklar (zemin #E9EBEF, şerit #F4F5F7/#EDEFF2, cetvel #DEE1E6,
  cetvel yazısı #3A3F47, ızgara #C9CED6, video çubuğu #8C9AB3); kategori renkleri iki temada aynı (beyaz yazı üstünde okunur). Gutter*, CardSelected*
  da temaya göre (CardSelectedBackground = Accent, CardSelectedText = AccentText).
- Yeni ölçüler: RadiusSmall 6 (giriş kutuları), Radius 8 (düğme, kart), RadiusLarge 12 (büyük panel); ControlHeight 32; Space1..5 = 4, 8, 12, 16, 24.
  Yeni yazı tipleri: TitleFont (Segoe UI 14, Semibold yoksa Bold), CaptionFont (Segoe UI 8.25).
- Kontrast kapısı (testte hesapla, WCAG formülü): her temada Text/Background ve Text/SurfaceRaised ≥ 7.0; MutedText/Background ve MutedText/SurfaceRaised
  ≥ 4.5; AccentText/Accent ≥ 4.5; Danger/Surface ≥ 4.5; Accent/Surface ≥ 3.0. (Yukarıdaki değerler bunları sağlıyor; değiştirirsen yeniden sağla.)

## 2) Tema değiştirme ve saklama
- UiTheme.SetTheme(ThemeKind): Current değişir → kaydedilir → UiTheme.Apply ile kaydolmuş AÇIK formların hepsine yeniden uygulanır (Apply + Invalidate(true))
  → public static event EventHandler ThemeChanged (kendi çizen kontroller önbellek tutuyorsa dinler).
- Kayıt: %LOCALAPPDATA%\VideoEfektEditoru\settings.json → {"schemaVersion":1,"theme":"dark"} (Newtonsoft, atomik yaz: .tmp → Replace/Move). Okunamazsa ya da
  bozuksa varsayılan Dark, çökme YOK. MyProject.UI\Settings\UserSettings.cs (UI katmanında; makineye özgü görünüm tercihi, DB'ye gitmez).
- Program.Main: LoginForm'dan önce tek satır UiTheme.LoadSaved().
- Ana menü: UserMainForm ve AdminMainForm'a MainMenuExtras ile "Görünüm: Koyu ↔ Açık" düğmesi (tek satır; metin geçerli temayı söyler; tıklayınca
  diğerine geçer). Editör araç şeridindeki düğme G23'te.

## 3) Otomatik tema uygulama — UiTheme.Apply(Control root) özyinelemeli
- Apply bugünkü gibi formun kökünde çağrılır; artık TÜM alt kontrollere iner ve türüne göre boyar (formları DEĞİŞTİRMEDEN):
  Form/Panel/UserControl/TableLayoutPanel/FlowLayoutPanel → Background (ya da kontrol zaten Surface kullanıyorsa Surface); Label → Text (MutedText kullanan
  etiketler korunsun: renk "eski MutedText" ise yeni MutedText); TextBox/RichTextBox/NumericUpDown/ComboBox → InputBackground + Text, FlatStyle.Flat (ComboBox);
  Button (kit dışı) → FlatStyle.Flat, BackColor SurfaceRaised, FlatAppearance.BorderColor Border, MouseOverBackColor SurfaceHover; DataGridView →
  BackgroundColor Surface, satır/başlık stilleri (seçim Accent/AccentText, ızgara çizgisi Border, EnableHeadersVisualStyles=false); ListBox/ListView/
  TreeView → Surface + Text; TabControl → zemini Background (başlıklar kitteki SegmentedTabs gelene kadar sistem çizer — kabul); TrackBar → BackColor.
- Bir kontrol kendi rengini bilinçli seçmişse (ör. TimelineView kendisi çiziyor, PreviewView siyah) dokunma: Control.Tag ya da bir arabirim (ör. IThemeAware
  { void ApplyTheme(); }) ile "beni atla / kendim boyarım" de; kit kontrolleri IThemeAware olur.
- Koyu temada pencere başlık çubuğu da koyu: DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE = 20, 1) (Win11; başarısızsa sessiz). Kaydırma çubukları:
  SetWindowTheme(handle, "DarkMode_Explorer", null) koyuda, (handle, "Explorer", null) açıkta — kaydırılabilir kontrollerde (Panel AutoScroll, DataGridView,
  ListBox, RichTextBox). P/Invoke'lar MyProject.UI\Theme\NativeTheme.cs içinde, ChildProcessJob/PowerThrottling kalıbında (sessiz false).
- Hocanın formları (LoginForm, UserMainForm, AdminMainForm, kullanıcı yönetimi...) Apply çağırmaz → TEMAYA GİRMEZ, dokunma. SetTheme yalnız Apply ile
  kaydolmuş formları gezer (zayıf başvuru listesi; kapanan form tutulmaz).

## 4) Kontrol kiti — MyProject.UI\Controls\ (hepsi IThemeAware, DoubleBuffered, renk/ölçü YALNIZ UiTheme'den, AntiAlias, Türkçe XML yorumlu)
  - RoundRect.cs: static GraphicsPath Path(RectangleF r, float radius) — tüm yuvarlak çizimler bunu kullanır.
  - RoundButton : Button — Kind { Primary, Secondary, Ghost, Danger }; köşe Radius; durumlar: normal / hover (SurfaceHover ya da AccentHover) / basılı (%10 koyu) /
    devre dışı (%40 saydam) / klavye odağı (2 px Accent halka, 2 px boşlukla); yükseklik ControlHeight; metin ortada, isteğe bağlı solda ikon (Image).
    Ebeveyn zemini köşelerde görünsün (köşe dışını ebeveyn BackColor ile doldur ya da şeffaf zemin).
  - CardPanel : Panel — SurfaceRaised zemin, Radius köşe, iç boşluk Space3; isteğe bağlı başlık (HeaderText, BoldFont) ve sağda başlık eylemleri; Collapsible
    (başlığa tıklayınca içerik gizlenir, ok işareti döner). G22 Parametreler bölümleri bunu kullanacak.
  - ModernSlider : Control — Minimum, Maximum, Value (double), SmallStep, LargeStep, DefaultValue; 4 px yuvarlak iz (Border), Accent dolgu (Minimum→Value),
    14 px daire tutamak (hover'da 16 px); fare sürükleme, tıklanan yere atlama, tekerlek (SmallStep), ← → (SmallStep), PageUp/PageDown (LargeStep),
    Home/End; çift tık → DefaultValue; olaylar ValueChanged (her değişim) ve ValueCommitted (fare bırakılınca / tuş). TrackBar'ın yerine geçecek (G22).
  - NumberBox : UserControl — yuvarlak çerçeve (RadiusSmall, InputBackground; odakta 1.5 px Accent kenar) içinde kenarlıksız TextBox + sağda birim yazısı
    (Unit, ör. "px", MutedText) + küçük ▲▼ (tıkla/basılı tut tekrarı); Value (decimal), Minimum, Maximum, DecimalPlaces, Increment; "12,5" ve "12.5"
    ikisini de kabul (tr-TR + Invariant), geçersiz girişte eski değere döner ve kenar 1 sn Danger; ← yok, ↑↓ tuşu Increment; ValueChanged. NumericUpDown'ın yerine.
  - SegmentedTabs : Control — yan yana "hap" düğmeler (seçili: Accent zemin + AccentText; diğerleri Ghost); Items, SelectedIndex, SelectedIndexChanged.
    (TabControl başlıklarının yerine; içerik değişimi kullananın işi.)
  - ToggleSwitch : CheckBox — 36x20 hap, kayan daire; Checked Accent. (Dışa aktarmada "Ses" gibi.)
  - ColorSwatch : Control — RadiusSmall yuvarlak renk karesi + hex metni (MonoFont); tıklayınca ColorDialog; Color, ColorChanged.
  Her kontrol: klavye odağı görünür (Tab ile gezilebilir), AccessibleName ayarlanabilir, DPI'de ölçüler UiTheme sabitlerinden (sihirli piksel yok —
  kitin kendi ölçüleri de UiTheme'de: SliderTrackHeight 4, SliderThumbSize 14, ToggleWidth 36, ToggleHeight 20...).

## 5) docs\TASARIM.md (kısa, ≤ 80 satır; insan ve LLM için)
  Belirteç tablosu (iki tema), ölçüler, kit kontrolleri ve ne zaman hangisi, "yeni form şablonu" (UiTheme.Apply + kit), kurallar (sabit renk yok, gölge yok,
  köşe 8, tek vurgu rengi, birincil düğme ekranda en fazla 1). CLAUDE.md'ye DOKUNMA (başmühendis güncelleyecek).

## 6) Testler — YENİ tools\ThemeUiSandbox (PresetUiSandbox kalıbı: argümansız, GEÇTİ/KALDI, sonda TÜM KONTROLLER GEÇTİ, çıkış 0/1, gerçek Application.Run
mesaj döngüsü, işlenmemiş istisnada pencere açmadan KALDI, çıktı %TEMP%\ThemeUiSandbox, PlatformTarget x64; MyProject.sln VE .slnx'e ekle — önce/sonra
`dotnet sln list`). DB GEREKMEZ. MyProject.UI internal türlerine erişim için mevcut sandbox'lar nasıl yapıyorsa öyle (InternalsVisibleTo vb.).
  1. Kontrast kapısı (yukarıdaki 6 oran × 2 tema) — değerleri yazdır.
  2. SetTheme(Light) → UiTheme.Background == #F3F4F6; settings.json yazıldı ve "light"; LoadSaved → Light. Bozuk settings.json → LoadSaved Dark, istisna yok.
     (Testte LOCALAPPDATA yerine geçici klasör kullanılabilmeli: UserSettings'e test için yol verilebilsin.)
  3. Apply özyinelemeli: TextBox, ComboBox, DataGridView, Button, Label, NumericUpDown içeren bir form → koyuda TextBox.BackColor == InputBackground, DataGridView
     BackgroundColor == Surface, Button FlatStyle.Flat; SetTheme(Light) → aynı form yeniden boyandı (Light değerleri). IThemeAware işaretli kontrol atlandı.
     Apply çağırmayan form (hocanın formu benzetimi) SetTheme sonrası DEĞİŞMEDİ.
  4. ModernSlider: Min 0 Max 80 Default 12 → klavye → +SmallStep, PageUp, Home/End, çift tık → 12; fare ile %50'ye tıklama → 40 (±1 adım); ValueCommitted bir kez.
  5. NumberBox: "12,5" ve "12.5" → 12.5 (DecimalPlaces 1); "abc" → eski değer + hata durumu; Maximum aşımı → Maximum; ↑ → +Increment.
  6. RoundButton: Click olayı; Enabled=false → tıklama yok. SegmentedTabs: tık → SelectedIndexChanged doğru dizinle. ToggleSwitch: tık → Checked değişti.
  7. PNG (KENDİN BAK): theme_gallery_dark.png ve theme_gallery_light.png — tek bir galeri formunda: 4 düğme türü (+ devre dışı + odaklı), CardPanel (başlıklı,
     içinde NumberBox + ModernSlider + ColorSwatch + ToggleSwitch), SegmentedTabs (3 sekme), bir TextBox, ComboBox, küçük DataGridView (3 satır, biri seçili),
     MutedText açıklama satırı. Köşeler gerçekten yuvarlak ve kenarları yumuşak (AntiAlias), köşelerde "kare leke" yok, metinler kesik değil.
  8. Mevcut 11 sandbox Dark varsayılanla GEÇMEYE DEVAM etmeli (renk karşılaştıran eski kontrol varsa: davranışı değil yalnız beklenen rengi güncelle ve raporda yaz).
     Ayrıca editor_layout.png (EditorUiSandbox) ve preset_cards.png (PresetUiSandbox) koyu temada ÜRETİLİYOR — kendin bak ve raporda 2 cümleyle durumu yaz
     (ör. "kartlar koyu, sekmeler hâlâ sistem çizimi"): bu, G22–G24'e girdi olacak.

## DOKUNMA
- G20'nin dosyaları (yukarıda). Engine, Effects, Video, BLL, DAL, Entities. Mevcut ekranların kendisi (Presets\, Packs\, Effects\, Export\, Editor\ altındaki
  formlar/UserControl'ler): bu görevde yalnız Apply'in özyinelemeli boyaması onları etkiler; içlerine kit YERLEŞTİRME (G22–G24'ün işi). Kendi çizen
  kontrollerde (TimelineView, PresetCard, LibraryPanel kartları) Apply'in onları bozmaması için gerekirse YALNIZ IThemeAware/atla işareti ekleyebilirsin
  (tek satır) — TimelineView G20'de: ona işaret gerekiyorsa EKLEME, raporda yaz.
- Hocanın formları (yalnız MainMenuExtras tek satırı). CLAUDE.md. MyProject.UI.csproj (SDK tarzı; gerekirse raporda yaz).
- _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (12 sandbox: 11 + ThemeUiSandbox; G20'nin yarım hâli yüzünden kalırsa kendi sandbox'ların tek tek GEÇTİ + açıklama)
- [ ] ThemeUiSandbox 1–8 GEÇTİ; kontrast değerleri raporda
- [ ] theme_gallery_dark.png ve theme_gallery_light.png yolları raporda; kendin baktın (3 cümle)
- [ ] grep: Controls\ ve Theme\ altında UiTheme dışında Color.FromArgb / new Font( yok (UiTheme.cs'in kendisi hariç)
- [ ] docs\TASARIM.md yazıldı (≤ 80 satır)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, kontrast tablosu, PNG yolları ve gözlemlerin,
koyu temada mevcut ekranların durumu (G22–G24 için: neler iyi, neler hâlâ "sistem gri"), `git status --short`, belirsiz noktalar, ve öğrenciye
"Ne öğrendik?" (3–5 cümle: tasarım belirteci (token) fikri ve neden formlara renk yazmadık; WinForms'ta yuvarlak köşe nasıl çizilir (GraphicsPath + AntiAlias);
kontrast oranı neden sayıyla ölçülür).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İki galeri PNG'sine bak: köşe yumuşaklığı, odak halkası, koyu/açık okunabilirlik. Mevcut ekranların koyu temadaki PNG'leri (editor_layout, preset_cards,
  effect_manager, export_dialog) → G22–G24 promptlarının girdisi.
- Riskler: UiTheme readonly → özellik değişimi derlemeyi kırmaz ama `const`/öznitelik içinde kullanım varsa kırar; DataGridView koyu tema seçim renkleri;
  NumericUpDown/TrackBar koyu temada çirkin kalır (G22'de kitle değişecek).
- Sonraki dalga (G20 ‖ G21 ✅ olunca): G22 (Parametreler: ItemInspector + ParamPanel kart bölümleri, ModernSlider/NumberBox, "Genlik (px) (px)" düzeltmesi,
  zarf eğrisi mini grafiği; PresetEditForm + PackEditForm) ‖ G23 (editör: araç şeridi RoundButton + tema düğmesi, SegmentedTabs, kütüphane kartlarında
  açık videonun karesinde efekt küçük resmi — ThumbnailRenderer'a kaynak kare; video yoksa SampleFrame; TransportBar, TimelineView temaya) ‖
  G24 (Presetlerim/Paketlerim/Efektlerim/Shader editörü/Dışa aktarma kitle). Dosya kümeleri ayrık olmalı.

---

## WORKER RAPORU

**Özet:** Tema sistemi (koyu/açık, kayıtlı), özyinelemeli otomatik boyama, 7 kontrolük kit, galeri ve `ThemeUiSandbox` tamam. `check.ps1` → çıkış 0, 12 sandbox GEÇTİ (derleme + ThemeUiSandbox 74 kontrol). Commit atılmadı.

### Eklenen / değişen dosyalar
- **Değişen:** `MyProject.UI\UiTheme.cs` (iki temalı; renkler `static` özellik, sabitler/yazı tipleri aynı; yeni belirteç/ölçü/`TitleFont`/`CaptionFont`; yardımcılar `Darken/WithOpacity/Blend/Opaque/Contrast`; `SetTheme/LoadSaved/ThemeChanged`; `ThemePalette` sınıfı da bu dosyada — `Theme\` altında `Color.FromArgb` olmasın diye), `Program.cs` (+1 satır `UiTheme.LoadSaved()`), `MainMenuExtras.cs` (+`AddThemeToggle`), `UserMainForm.cs` / `AdminMainForm.cs` (+1 satır `MainMenuExtras.AddThemeToggle(this)`), `MyProject.UI.csproj` (**+`InternalsVisibleTo Include="ThemeUiSandbox"`** — sandbox internal `UiTheme/ThemePalette/UserSettings`'e erişsin; başka değişiklik yok), `MyProject.sln` + `MyProject.slnx` (ThemeUiSandbox; `dotnet sln list`: 22 → 23 satır).
- **Yeni:** `Theme\IThemeAware.cs` (+`IThemeContainer`), `Theme\NativeTheme.cs` (DwmSetWindowAttribute 20/19, SetWindowTheme; sessiz false), `Theme\ThemeApplier.cs` (özyinelemeli boyama + zayıf başvurulu kayıt), `Settings\UserSettings.cs` (settings.json, atomik, `PathOverride`), `Controls\` : `RoundRect, RoundButton, CardPanel, ModernSlider, NumberBox, SegmentedTabs, ToggleSwitch, ColorSwatch`; `docs\TASARIM.md` (59 satır); `tools\ThemeUiSandbox\`.
- **G20 dosyalarına / hocanın formlarına / Presets-Packs-Effects-Export-Editor ekranlarına DOKUNULMADI** (`git status`'taki PreviewPlayer, EditorForm, TimelineView, TransportBar, Editor/Render/TimelineSandbox değişiklikleri G20'nin). Hiçbir mevcut ekrana `IThemeAware` işareti eklemek gerekmedi.

### Bitti sayılır
- ✅ `check.ps1` → çıkış 0 (12 sandbox; G20 aynı anda çalışıyordu ama çakışma/sahte KALDI olmadı)
- ✅ ThemeUiSandbox 1–8 GEÇTİ (74 kontrol)
- ✅ Galeri PNG'leri üretildi ve bakıldı (aşağıda)
- ✅ `grep "Color.FromArgb|new Font(" Controls\ Theme\` → boş
- ✅ `docs\TASARIM.md` 59 satır

### Kontrast tablosu (WCAG)
| Çift | Koyu | Açık | Eşik |
|---|---|---|---|
| Text / Background | 14,0 | 14,4 | ≥ 7 |
| Text / SurfaceRaised | 11,0 | 15,8 | ≥ 7 |
| MutedText / Background | 6,8 | 5,3 | ≥ 4,5 |
| MutedText / SurfaceRaised | 5,4 | 5,8 | ≥ 4,5 |
| AccentText / Accent | 6,0 | 5,8 | ≥ 4,5 |
| Danger / Surface | 5,5 | 5,4 | ≥ 4,5 |
| Accent / Surface | 4,8 | 5,8 | ≥ 3 |

### PNG'ler (`%TEMP%\ThemeUiSandbox\`)
- `C:\Users\Gly\AppData\Local\Temp\ThemeUiSandbox\theme_gallery_dark.png`
- `C:\Users\Gly\AppData\Local\Temp\ThemeUiSandbox\theme_gallery_light.png`

Baktım: Köşeler gerçekten yuvarlak ve pürüzsüz (düğmeler, kart, hap sekmeler, sayı kutusu, renk karesi, anahtar); kart köşe pikseli ebeveyn rengi çıkıyor (testle de doğrulandı), "kare leke" yok. Odak halkası ("Odaklı" düğmesi) 2 px boşlukla net görünüyor; devre dışı düğme/kaydırıcı/anahtar %40 soluk; metinler kesik değil. Açıkta kontrast iyi; koyuda "Devre dışı" birincil düğme çok soluk (kasıtlı %40). Galerideki ham `TextBox` (ince sistem kenarlığı, kare) ve `ComboBox`/`DataGridView` yuvarlak kitin yanında hâlâ dikdörtgen duruyor — G22–G24'te NumberBox/kit ile değişecek.

### Koyu temada mevcut ekranlar (G22–G24 girdisi) — `editor_layout.png`, `preset_cards.png`, `shader_editor.png` baktım
`preset_cards`: zemin, kartlar, seçili kart (Accent), düz düğmeler koyu ve tutarlı — iyi; düğmeler hâlâ kare/ince çerçeveli `Button`. `editor_layout`: paneller, kütüphane kartları, ortak ayarlar, zaman çizgisi koyu ve okunaklı; hâlâ "sistem gri/kare": üstteki **sekmeler** (kütüphane Efektler/Presetler/Paketler, Parametreler/Liste — TabControl başlıkları sistem çizimi, beyaz), **NumericUpDown** okları, **TrackBar** (açık gri iz), "Seç…/Yeni tohum" düğmeleri, ComboBox, aktarım çubuğu düğmeleri, menü şeridi (ToolStrip: koyu ama kare). `shader_editor`: kod kutusu iyi; **hata listesi ListView'ı** başlığı ve ızgara çizgileri hâlâ beyaz (sistem çizimi), TrackBar'lar/NumericUpDown aynı sorun. Başlık çubuğu: koyuda DWM koyu bayrağı atılıyor (DrawToBitmap PNG'de görünmüyor; gerçek pencerede doğrulanmadı).

### Uygulama notları / sapmalar
- **Rol tabanlı boyama:** `Apply` rengi türe göre ezmez; kontrolün şimdiki rengi hangi belirtece denk geliyorsa (Surface/MutedText/Danger/Accent…) o **rol** saklanır ve tema değişince yeni renk o rolden verilir (açıkta Surface/SurfaceRaised/InputBackground hepsi beyaz olduğu için rol kontrole bağlı saklanır). Bilinmeyen özel renkler (ör. siyah önizleme) dokunulmaz.
- `IThemeAware` = "kendim boyarım, çocuklarıma inme"; ek olarak `IThemeContainer` (CardPanel) = kendini boyar ama çocuklarına inilir. Sonradan eklenen çocuklar `ControlAdded` ile boyanır (denetçi paneli yeniden kurulunca işe yarar).
- **Odak halkası:** gövde odakta 2 px içeri çekilir (halka 2 px + boşluk 2 px), böylece kontrol boyutu değişmiyor; gövde normalde 2 px içeride. `RoundButton.ForceFocusRing` (galeri/test için; normalde `Focused && ShowFocusCues`).
- **Slider yüksekliği** 24 (`SliderHeight`): 16 px tutamak + halka sığsın. NumberBox/diğerleri `ControlHeight` 32.
- **Test ortamı:** WinForms `Click`/`DoubleClick` ekran noktasındaki pencereye (WindowFromPoint) bakıyor; sandbox penceresi başka uygulamanın altında kalınca ham fare mesajı Click üretmiyor. Bu yüzden: RoundButton/ToggleSwitch tıklaması `PerformClick`/`OnClick` (reflection) ile, slider çift tık `OnMouseDown(Clicks≥2)` ile (kontrol de bu yoldan çalışıyor), fare yolu kaydırıcı/sekme/kartta `SendMessage(WM_LBUTTON*)` ile sınandı. Form `TopMost` açılıyor.
- Mevcut 11 sandbox'ta renk karşılaştıran eski kontrol yoktu; beklenen renk güncellemesi gerekmedi.
- Henüz yapılmayan/doğrulanmayan: gerçek pencerede koyu başlık çubuğu ve koyu kaydırma çubukları gözle bakılmadı (yalnız çağrılar kodlandı, hata fırlatmıyor); DPI ölçekleme için sabitler 96 dpi, kitte ayrıca `Scale` yok (mevcut ekranlarla aynı).

### `git status --short`
```
 M MyProject.Engine/Preview/PreviewPlayer.cs      (G20)
 M MyProject.UI/AdminMainForm.cs
 M MyProject.UI/Editor/EditorForm.cs              (G20)
 M MyProject.UI/Editor/Timeline/TimelineView.cs   (G20)
 M MyProject.UI/Editor/TransportBar.cs            (G20)
 M MyProject.UI/MainMenuExtras.cs
 M MyProject.UI/MyProject.UI.csproj
 M MyProject.UI/Program.cs
 M MyProject.UI/UiTheme.cs
 M MyProject.UI/UserMainForm.cs
 M MyProject.sln
 M MyProject.slnx
 M tools/EditorUiSandbox/Program.cs               (G20)
 M tools/RenderSandbox/Program.cs                 (G20)
 M tools/TimelineSandbox/Program.cs               (G20)
?? MyProject.UI/Controls/
?? MyProject.UI/Settings/
?? MyProject.UI/Theme/
?? docs/TASARIM.md
?? tools/ThemeUiSandbox/
```

### Belirsiz noktalar
1. `InternalsVisibleTo` için `MyProject.UI.csproj`'a dokunmak zorunda kaldım (alternatif UiTheme'i public yapmaktı; tek satır tercih edildi).
2. `ThemePalette` `Theme\` yerine `UiTheme.cs` içinde (grep kuralı yüzünden).
3. Açık temada Surface = SurfaceRaised = InputBackground (hepsi #FFFFFF) — kartlar açıkta zeminden yalnız Background (#F3F4F6) farkıyla ayrılıyor; istenirse Raised'a hafif gölgeli kenar (Border) eklenebilir.

### Öğrenciye: Ne öğrendik?
**Tasarım belirteci (token)** rengin kendisini değil *anlamını* adlandırır: formlara "#23252B" değil "Surface" yazdık, çünkü hangi rengin Surface olduğunu tek bir tablo (UiTheme) söylüyor — koyu/açık tema, hatta yarın yeni bir tema yalnız o tabloyu değiştirir, yüzlerce form satırına dokunulmaz. **WinForms'ta yuvarlak köşe**: dikdörtgenin dört köşesine yay ekleyen bir `GraphicsPath` (kalıp) kurarız, `FillPath` ile içini boyarız; `SmoothingMode.AntiAlias` kenar piksellerini zemin rengiyle harmanlar (bu yüzden köşelerin dışını önce ebeveyn renginle doldurmak gerekir, yoksa "kare leke" kalır). **Kontrast oranı sayıyla ölçülür**, çünkü "okunuyor gibi" bir göz kanaatidir ve ekrana, yaşa, ışığa göre değişir; WCAG formülü iki rengin parlaklık oranını verir (metin için ≥ 4,5, rahat okuma için ≥ 7) ve renk seçimini tartışmasız, test edilebilir bir kapıya çevirir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- BM strict koşusu: check.ps1 çıkış 0, **12 sandbox** (ThemeUiSandbox dahil), 128 sn; hız etkilenmedi (1080p 3 efekt 53,2 ms, uzun koşu 0,99).
- theme_gallery_dark/light.png: köşeler yumuşak, köşe dışı ebeveyn rengi (leke yok), odak halkası net, hap sekmeler/anahtarlar düzgün; kontrast 7/7 kapı.
- editor_layout.png koyu: paneller/kartlar/zaman çizgisi koyu ve okunaklı; kalan "sistem çizimi": TabControl başlıkları (beyaz), NumericUpDown, TrackBar,
  ToolStrip kare düğmeler → G22/G23/G24 girdisi.
- Notlar (G22–G24'e): (1) koyuda Danger düğmesinde beyaz yazı / #FF6B6B zemin zayıf → Danger düğmesi metni AccentText gibi koyu ya da zemin koyulaştırılmış
  Danger; Primary düğme metninin AccentText (#0B1020) olduğunu doğrula. (2) Açıkta Surface = SurfaceRaised = beyaz: kartlara 1 px Border.
  (3) Koyu başlık çubuğu/kaydırma çubukları gerçek pencerede gözle doğrulanmadı → sağlamlaştırma günü.
- Görev dışı ama gerekli: MyProject.UI.csproj'a InternalsVisibleTo (ThemeUiSandbox) — kabul.
