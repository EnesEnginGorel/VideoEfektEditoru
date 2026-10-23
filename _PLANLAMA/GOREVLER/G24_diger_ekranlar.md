# G24 · Efektlerim, shader editörü, dışa aktarma: yumuşak modern + kit düzeltmeleri

| Alan | Değer |
|---|---|
| Dalga | 7 |
| Bağımlılık | G20 ✅, G21 ✅ |
| Boyut | orta-büyük (effort high) |
| Durum | 📝 prompt hazır |

> K-030. G21 incelemesinden: koyu temada Danger düğmesinde beyaz yazı zayıf; açık temada kartlar zeminden zor ayrılıyor (Surface = SurfaceRaised = beyaz).
> G22 (Parametreler + Presets\/Packs\) ve G23 (editör) ile AYNI ANDA çalışır.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md (özellikle "Arayüz (WinForms) kuralları") ve C:\Proje\docs\TASARIM.md'yi oku. Bu promptla çelişirse bu prompt geçerlidir.
- Sahibi olduğun dosyalar: MyProject.UI\Effects\ (EffectManagerForm, ShaderEditorForm, CodeEditorBox, EffectTemplates), MyProject.UI\Export\ (ExportDialog,
  ExportEta), MyProject.UI\Controls\RoundButton.cs, Controls\CardPanel.cs, yeni Controls\RoundProgressBar.cs, docs\TASARIM.md (yalnız kendi eklemelerin);
  testler: tools\ShaderUiSandbox, tools\ExportUiSandbox, tools\ThemeUiSandbox. UiTheme.cs: yalnız YENİ üye EKLE; düzenlemeden HEMEN önce yeniden oku.
- AYNI ANDA iki worker daha çalışıyor:
  * G22: Presets\ (ParamPanel dahil), Packs\, Editor\ItemInspector.cs, Controls\EnvelopeGraph.cs, PresetUiSandbox, PackUiSandbox.
  * G23: Editor\ (ItemInspector hariç), Engine\Render\ThumbnailRenderer.cs (yalnız ekleme yapıyor; mevcut Request API'si aynı), Theme\ThemeToolStripRenderer.cs
    (yeni), ModernSlider'a küçük ekleme, EditorUiSandbox, TimelineSandbox, RenderSandbox.
  Bunlara DOKUNMA. ShaderEditorForm ParamPanel'i KULLANIR: G22 onun görünümünü değiştiriyor, public API'si (Bind, GetValues, ValuesChanged…) aynı kalıyor —
  sen ParamPanel'e dokunma. RoundButton/CardPanel'i diğer ikisi KULLANIYOR: public API'yi KORU (yalnız ekleme ve görünüm düzeltmesi).
- check.ps1'i diğerleri de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev
### 1) Kit düzeltmeleri (önce bunları yap — diğer iki görev de bu kontrolleri kullanıyor)
- RoundButton Danger: koyu temada #FF6B6B zemin + beyaz yazı kontrastı zayıf. Yeni belirteç DangerText (koyu: #1A0B0B, açık: #FFFFFF) — Danger düğmesinin metni.
  Primary düğmenin metni AccentText mi, doğrula. ThemeUiSandbox kontrast kapısına ekle: DangerText/Danger ≥ 4.5 ve AccentText/Accent ≥ 4.5 (iki tema).
- CardPanel: açık temada 1 px Border kenar (Surface = SurfaceRaised = beyaz olduğu için kart zeminden ayrılsın); koyuda kenar yok (bugünkü gibi).
- Yeni RoundProgressBar (IThemeAware): 8 px yükseklik, tam yuvarlak uçlar, iz Border, dolgu Accent, Value 0..100, isteğe bağlı Indeterminate (kayan parça, 30 fps
  zamanlayıcı yalnız görünürken). ThemeUiSandbox galerisine ekle; galeri PNG'lerini yeniden üret.
### 2) Efektlerim (Effects\EffectManagerForm.cs)
- Üst şerit: yuvarlak arama kutusu + Yeni (Primary) · Düzenle · Yerleşikten kopyala… (Secondary) · Sil (Danger) · Yenile (Ghost).
- Sağda ayrıntı paneli (CardPanel): seçili efektin 320x180 DÖNGÜ önizlemesi (ThumbnailRenderer, mevcut Request API'si, SampleFrame; Loop=true, varsayılan değerler),
  altında ad, user/<code>, kategori, açıklama, parametre sayısı ve EffectTrial ağırlık etiketi ("hafif · ~15 ms/kare 1080p"; seçim değişince arka planda,
  son istek kazanır). Liste solda kalır (DataGridView temada). Form kapanınca ThumbnailRenderer Dispose.
### 3) Shader editörü (Effects\ShaderEditorForm.cs, CodeEditorBox.cs)
- Araç şeridi RoundButton: Derle (F5) (Secondary) · Kaydet (Ctrl+S) (Primary) · Kapat (Ghost); ağırlık etiketi hap biçiminde (hafif = Success, orta = Warning,
  ağır/çok ağır/hatalı = Danger zemin %20 + aynı renk yazı).
- Hata listesi: ListView (beyaz başlık) yerine temaya giren bir liste (DataGridView ya da kendi çizdiğin liste): Satır · Tür · Mesaj; çift tık → satıra git (aynı).
- CodeEditorBox: zemin InputBackground, yazı Text, kenar sütunu GutterBackground/GutterText (iki temada), geçerli satır SurfaceHover. **Basit sözdizimi renklendirme**
  (öğrenci için okunurluk): yorumlar MutedText; `// @label @min @max @default @unit @desc @color` işaretleri Accent; anahtar sözcükler (uniform, half4, float,
  float2, float3, half3, int, bool, return, if, else, for, const) Warning; sayılar Success. Yazmayı bıraktıktan 300 ms sonra, en fazla 400 satır (üstü renklendirilmez);
  imleç/kaydırma/geri al bozulmasın (SuspendLayout + seçim kaydet/geri yükle; RichTextBox geri al yığınını renklendirme kirletmesin — raporda yöntemini yaz).
- Önizleme 320x180 yuvarlak köşeli (RadiusLarge), zaman kaydırıcısı ModernSlider.
### 4) Dışa aktarma (Export\ExportDialog.cs)
- Hedef dosya yuvarlak kutu + "Gözat…" (Secondary); çözünürlük SegmentedTabs (480p · 720p · 1080p · Kaynak — bugünkü seçeneklerle aynı değerler); "Ses" ve
  "Bitince klasörü aç" ToggleSwitch; ilerleme RoundProgressBar + "%37 · 12 kare/sn · kalan 0:14" (MutedText); Başlat (Primary) · İptal (Secondary/Danger iptal sırasında).
  G10b notu: ilerleme dolgusu metinle uyuşmuyordu → RoundProgressBar.Value ile metin AYNI kaynaktan (aynı yüzde).
- Test kancaları ve davranış (StatusText, iptal, yarım dosya silme, ETA) AYNEN.

## Testler (mevcut kontroller GEÇMEYE DEVAM etmeli; tür değişikliğinden etkilenenleri yalnız TÜRE uyarla)
- ThemeUiSandbox: DangerText/Danger ve AccentText/Accent kontrastları (iki tema); CardPanel açıkta köşe dışı ebeveyn rengi + 1 px Border pikseli; RoundProgressBar
  Value 50 → dolgu genişliği izin %50'si (±2 px); galeri PNG'leri yeniden (theme_gallery_dark/light.png).
- ShaderUiSandbox: renklendirme — "uniform" sözcüğünün rengi Warning, "// @label" Accent, yorum MutedText; renklendirme sonrası Text değişmedi, CaretLine aynı,
  Ctrl+Z son KULLANICI düzenlemesini geri alıyor (renk değişimini değil); 400+ satırda renklendirme atlanıyor (süre < 50 ms). EffectManagerForm: seçim → ayrıntı
  panelinde ≤ 3 sn içinde döngü kareleri + ağırlık etiketi. PNG: shader_editor_dark/light.png, shader_editor_error_dark.png, effect_manager_dark/light.png.
- ExportUiSandbox: ilerleme yüzdesi ile RoundProgressBar.Value eşit (birkaç örnekte); ToggleSwitch "Ses" → seçenek; SegmentedTabs → çözünürlük seçeneği.
  PNG: export_dialog_dark/light.png, export_progress_dark.png.
- KENDİN BAK: her PNG için 1 cümle (kare/beyaz sistem parçası kaldı mı, köşeler, okunabilirlik).

## DOKUNMA
- G22 ve G23'ün dosyaları (yukarıda). Engine, Effects, Video, BLL, DAL, Entities. Hocanın formları. CLAUDE.md.
- _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (diğer görevlerin yarım hâli yüzünden kalırsa: kendi sandbox'ların tek tek GEÇTİ + açıklama)
- [ ] Yeni kontroller (ThemeUi, ShaderUi, ExportUi) GEÇTİ; kontrast tablosu (DangerText dahil) raporda
- [ ] PNG yolları + gözlemler (≥ 9 PNG)
- [ ] grep: Effects\, Export\ içinde ListView / ProgressBar (WinForms) / NumericUpDown / TrackBar / Color.FromArgb / new Font( yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, Bitti sayılır ✅/❌, PNG yolları ve gözlemler, `git status --short`, belirsiz noktalar,
ve öğrenciye "Ne öğrendik?" (3–5 cümle: sözdizimi renklendirmenin nasıl çalıştığı (metni taramak, aralıkları boyamak) ve neden geri al yığınını ayrı tuttuk;
ilerleme çubuğu ile metnin neden tek kaynaktan beslenmesi gerektiği).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Kit düzeltmeleri diğer ikisinin PNG'lerine de yansır (Danger düğmeleri, açık kart kenarı) — G22/G23 incelemesinde son hâline bak.
- Elle: shader editöründe hızlı yazma + renklendirme gecikmesi, Ctrl+Z; dışa aktarma sırasında yüzde/dolgu uyumu.

---

## WORKER RAPORU

**Özet:** G24 tamam; üç kaynak sandbox'ım (ThemeUi 89, ShaderUi 51, ExportUi 45 kontrol) GEÇTİ. `check.ps1` çıkış 0 DEĞİL — kalan iki sandbox paralel görev yüzünden kaldı (aşağıda).

### Değişen dosyalar
- Kit: `UiTheme.cs` (yalnız YENİ üyeler: `DangerText` + palet alanı, `ProgressHeight`, `ProgressIndeterminate*`, `PillTint`, `SyntaxDelayMs`, `SyntaxMaxLines`, `LoopPreviewMs`), `Controls\RoundButton.cs` (Danger metni = `DangerText`; Primary zaten `AccentText` ✔), `Controls\CardPanel.cs` (açıkta 1 px Border), **yeni** `Controls\RoundProgressBar.cs`, **yeni** `Controls\RoundInputBox.cs` (yuvarlak metin kutusu + ipucu; bkz. belirsiz nokta 1).
- Efektlerim / editör: `Effects\EffectManagerForm.cs` (baştan), `Effects\ShaderEditorForm.cs`, `Effects\CodeEditorBox.cs` (baştan; renklendirme + `CodeSyntax` + `RichEdit` yardımcıları aynı dosyada), **yeni** `Effects\RoundImageBox.cs` (içinde `RoundImageBox` + `WeightPill`), **yeni** `Effects\WeightText.cs`.
- Dışa aktarma: `Export\ExportDialog.cs` (baştan; ExportEta aynı).
- Testler: `tools\ThemeUiSandbox`, `tools\ShaderUiSandbox`, `tools\ExportUiSandbox`. Belge: `docs\TASARIM.md` (kendi eklemelerim: DangerText satırı, RoundProgressBar/RoundInputBox, CardPanel kenarı, renklendirme bölümü).
- **Listede olmayan tek dokunuş:** `MyProject.UI.csproj` → `InternalsVisibleTo` ShaderUiSandbox + ExportUiSandbox (UiTheme `internal`; koyu/açık PNG ve renk kontrolü için şart). G23 de aynı bloğa kendi iki satırını eklemiş, çakışma yok.

### Bitti sayılır
- ❌/⚠ **check.ps1 → çıkış 1**, ama sebep benim değil: `EditorUiSandbox` ("yatay_src.mp4 başka işlem tarafından kullanılıyor" — paralel G23 aynı `%TEMP%\EditorUiSandbox`'ı kullanıyordu) ve `VideoSandbox` ("Yetim ffmpeg süreci yok → önce 0, sonra 1 — paralel görev ffmpeg çalıştırıyorsa yanıltıcı"). İkisini **tek başına yeniden çalıştırdım: ikisi de TÜM KONTROLLER GEÇTİ** (VideoSandbox 127, EditorUiSandbox 168). check.ps1'deki öteki 10 sandbox (Effects, Engine, ExportUi, Library, PackUi, PresetUi, Render, ShaderUi, ThemeUi, Timeline) GEÇTİ. Derleme: 0 hata, 0 uyarı. (Son derlemeden sonra yalnız EffectManagerForm'a `OnFormClosed` eklendi; Theme/Shader/Export sandbox'ları o sürümle yeniden koşuldu, GEÇTİ.)
- ✅ Yeni kontroller GEÇTİ. Kontrast tablosu (≥ eşik, hepsi GEÇTİ):

  | Oran | Koyu | Açık |
  |---|---|---|
  | Text/Background (≥7) | 14,0 | 14,4 |
  | Text/SurfaceRaised (≥7) | 11,0 | 15,8 |
  | MutedText/Background (≥4,5) | 6,8 | 5,3 |
  | MutedText/SurfaceRaised (≥4,5) | 5,4 | 5,8 |
  | AccentText/Accent (≥4,5) | 6,0 | 5,8 |
  | **DangerText/Danger (≥4,5) — YENİ** | **6,9** (#1A0B0B / #FF6B6B) | **5,4** (#FFFFFF / #C62F35) |
  | Danger/Surface (≥4,5) | 5,5 | 5,4 |
  | Accent/Surface (≥3) | 4,8 | 5,8 |
- ✅ PNG'ler (11, hepsi `%TEMP%` altında — bkz. aşağıda) ve gözlemler.
- ✅ grep: `MyProject.UI\Effects\` ve `Export\` içinde `ListView`, WinForms `ProgressBar`, `NumericUpDown`, `TrackBar`, `Color.FromArgb`, `new Font(` YOK (yeni kontrollerde de yok; `Controls\RoundProgressBar/RoundInputBox/RoundButton/CardPanel` temiz).

### Ne yapıldı (kısa)
- **Kit:** Danger düğme yazısı `DangerText`; açık temada kart 1 px Border (koyuda yok); `RoundProgressBar` (8 px hap, iz Border, dolgu Accent, `Value` 0–100 kırpılır, `Indeterminate` kayan parça; 30 fps zamanlayıcı yalnız görünürken ve `Step` içinde gizliyse kendini durdurur).
- **Efektlerim:** üst şerit (arama `RoundInputBox` + Yeni Primary · Düzenle · Yerleşikten kopyala… · Sil Danger · Yenile Ghost); sağda `CardPanel` ayrıntı kartı: 320x180 döngü önizleme (`ThumbnailRenderer`, `Loop=true`, varsayılan değerler), ad, `user/<code>`, kategori · parametre sayısı, ağırlık hapı, açıklama. Seçimde sıra: bilgiler hemen → `EffectTrial.Check` arka planda (`Task.Run`) → çok ağır/hatalı değilse döngü istenir. **Son istek kazanır:** her seçimde sayaç artar, `CancelPending()` çağrılır, eski sonuç anahtar/sayaç uyuşmazlığıyla atılır. Kapanınca `ThumbnailRenderer.Dispose` (`OnFormClosed` + `Dispose`). Yerleşik seçme diyaloğu da `RoundButton`'a geçti.
- **Shader editörü:** araç şeridi `RoundButton` (Derle Secondary · Kaydet Primary · Kapat Ghost), ağırlık `WeightPill` (hafif Success, orta Warning, ağır/çok ağır/hatalı Danger; zemin %20 + aynı renk yazı); hata listesi `DataGridView` (Satır · Tür · Mesaj, çift tık/Enter → satıra git); önizleme `RoundImageBox` (RadiusLarge kırpma + Border); zaman `ModernSlider`.
- **CodeEditorBox:** zemin `InputBackground`, yazı `Text`, kenar sütunu Gutter*, geçerli satırın numarası `SurfaceHover` bandında. Renklendirme: yorum `MutedText` (`//` ve `/* */`, üst bilgi bloğu dahil), `@label @min @max @default @unit @desc @color` `Accent`, anahtar sözcükler `Warning`, sayılar `Success`; 300 ms gecikme, ≤ 400 satır (üstünde renk silinir/atlanır).
- **Dışa aktarma:** dosya `RoundInputBox` + Gözat… (Secondary); çözünürlük `SegmentedTabs` (480p · 720p · 1080p · Kaynak; kaynaktan büyükler yok, varsayılan Kaynak); kalite de `SegmentedTabs`; "Ses" ve "Bitince klasörü aç" `ToggleSwitch` (klasör varsayılan KAPALI); `RoundProgressBar` + "%49 · 119,1 kare/sn · kalan 00:00"; Başlat Primary; İptal Secondary, çalışırken Danger. StatusText/iptal/yarım dosya silme/ETA davranışı aynı.

### Renklendirme yöntemi (geri al yığını)
1. **Tarama:** tek düzenli ifade metni soldan sağa gezer; her eşleşme bir jeton (yorum → sayı → anahtar sözcük; yorumun içinde ayrıca `@işaret` aranır) ve `(başlangıç, uzunluk, renk)` aralığı üretir. Metne dokunulmaz, yalnız aralık listesi çıkar (`CodeSyntax.Scan`, saf fonksiyon).
2. **Boyama:** önce tüm metin `Text` rengine (`EM_SETCHARFORMAT`, `SCF_ALL`), sonra her aralık için `EM_EXSETSEL` + `EM_SETCHARFORMAT(SCF_SELECTION, yalnız renk)`. `RichTextBox.SelectionColor` yerine doğrudan mesaj: her çağrıda biçim sorgusu yok, hızlı. Boyamadan önce seçim (`EM_EXGETSEL`) ve kaydırma (`EM_GETSCROLLPOS`) kaydedilir, `WM_SETREDRAW` kapatılır, sonra geri konur. Boyama sürerken `_busy` bayrağı `TextChanged`/`SelectionChanged` olaylarını yutar (kullanıcı eylemi sanılmasın).
3. **Geri al yığını:** RichEdit renk değişimini de "geri alınabilir işlem" sayar → karıştırırsak Ctrl+Z yazıyı değil rengi geri alır. Çözüm: RichEdit'in TOM arayüzü (`EM_GETOLEINTERFACE` → `ITextDocument.Undo(tomSuspend)`) ile boyama süresince geri alma KAYDI askıya alınır, sonra `tomResume`. **Kanıt (negatif kontrol):** `SuspendUndo` satırını geçici yorumlayınca `8c11` (Ctrl+Z) KALDI; geri koyunca GEÇTİ. TOM alınamazsa yığını bozmamak için boyama hiç yapılmaz. `Code` atanınca (kodla, kullanıcı değil) `ClearUndo()`.
4. Tema değişince `UiTheme.ThemeChanged` ile yeniden boyanır (testte açık/koyu `uniform` rengi doğrulandı).

### PNG yolları ve gözlemler (hepsine KENDİM baktım)
`%TEMP%` = `C:\Users\Gly\AppData\Local\Temp`
1. `ThemeUiSandbox\theme_gallery_dark.png` — Sil düğmesi artık koyu yazılı ve okunuyor, ilerleme çubukları (%60 + kayan parça) ve "Yüzeyin üstünde kart" doğru; köşeler yumuşak, beyaz sistem parçası yok (TextBox/ComboBox/DataGridView sistem görünümlü kare köşeli — kit dışı, beklenen).
2. `ThemeUiSandbox\theme_gallery_light.png` — kartlar artık 1 px kenarla yüzeyden ayrılıyor (özellikle Surface zeminli panelin üstündeki kart), Sil düğmesi beyaz yazılı ve okunur.
3. `ShaderUiSandbox\shader_editor_dark.png` — kod renkleri (turuncu anahtar sözcük, mavi `@işaret`, yeşil sayı, soluk yorum) net; ağırlık hapı yeşil, 320x180 önizleme yuvarlak köşeli, kare/beyaz parça yok; geçerli satır numarası (1) bantlı.
4. `ShaderUiSandbox\shader_editor_light.png` — aynı ekran açıkta okunaklı (Warning açıkta koyu amber); kenar sütunu ve kod zemini temaya uyuyor; geçerli satır bandı açıkta çok soluk (SurfaceHover açıkta #EEF0F3, beklenen).
5. `ShaderUiSandbox\shader_editor_error_dark.png` — hata listesi temalı DataGridView (beyaz başlık yok), satır "20 · Derleme · unknown identifier…" seçili, hap "hatalı · 1 hata" Danger tonunda, durum satırı Danger.
6. `ShaderUiSandbox\effect_manager_dark.png` — arama kutusu ipucu "Ara…", tek Primary (Yeni), Sil Danger koyu yazılı; ayrıntı kartında 320x180 önizleme tam sığıyor (ilk denemede sağ kenar kırpılıyordu, kart sütunu genişletilerek düzeltildi), ad, `user/shake_kopya`, "Darbe · 2 parametre", hafif hapı, açıklama.
7. `ShaderUiSandbox\effect_manager_light.png` — aynı yerleşim açıkta; kart 1 px kenarla görünür, seçili satır Accent.
8. `ExportUiSandbox\export_dialog_dark.png` — dosya kutusu yuvarlak + Gözat…, çözünürlük/kalite hapları, iki ToggleSwitch, düğmeler tek Primary (Başlat); beyaz sistem parçası yok, durum kutusunda her zaman görünen dikey kaydırma çubuğu hafif şık değil (kenarlıksız TextBox, kit dışı).
9. `ExportUiSandbox\export_dialog_light.png` — aynı ekran açıkta okunaklı, köşeler yumuşak.
10. `ExportUiSandbox\export_progress_dark.png` — dışa aktarma ortasında (%49): çubuk dolgusu yazıyla aynı yüzde, İptal Danger (koyu yazı), Başlat/seçenekler soluk (devre dışı).
- (Yeni) `Temp\ExportUiSandbox\export_dialog_light.png` ve `...\ShaderUiSandbox\*` dosyalarının hepsi `%TEMP%\<SandboxAdı>\` altında.

### git status --short (son hâl; bir kısmı G22/G23'ün)
Bana ait: `MyProject.UI\UiTheme.cs`, `Controls\{RoundButton,CardPanel}.cs`, **`Controls\RoundProgressBar.cs`**, **`Controls\RoundInputBox.cs`**, `Effects\{EffectManagerForm,ShaderEditorForm,CodeEditorBox}.cs`, **`Effects\{RoundImageBox,WeightText}.cs`**, `Export\ExportDialog.cs`, `MyProject.UI.csproj`, `docs\TASARIM.md`, `tools\{ThemeUiSandbox,ShaderUiSandbox,ExportUiSandbox}\Program.cs`. Gerisi (Editor\*, Presets\*, Packs\*, Controls\EnvelopeGraph, ThumbnailRenderer, ModernSlider, Theme\ThemeToolStripRenderer, öteki sandbox'lar…) başka worker'ların.

### Belirsiz noktalar / dikkat
1. **İsim çakışması (çözüldü):** G22 aynı anda `Presets\RoundTextBox` yazdı; benim `Controls\RoundTextBox` ile belirsiz başvuru derleme hatası verdi (G22'nin ItemInspector'ını da kırıyordu). Benimkini hemen `RoundInputBox`'a çevirdim. İşlevleri örtüşüyor (ben ipucu yazısı ekledim, onlar çok satırlı destekliyor); G22/G23 incelemesinde tek kitte birleştirmeye değer.
2. **Etiket değişikliği:** çözünürlükte "Orijinal (1280x720)" → "Kaynak" (görev metni böyle istedi); boyut özet satırına taşındı ("kaynak 1280x720"). Sandbox'ta çözünürlük/kalite testleri `ComboBox` → `SegmentedTabs`'a uyarlandı; `ResolutionBox/QualityBox` public özellikleri `ResolutionTabs/QualityTabs` oldu (tür değişikliği).
3. **Geçerli satır bandı** yalnız kenar sütununda (numara hücresi `SurfaceHover`): RichTextBox satır arka planını güvenli boyayamıyor (karakter arka planı seçimi bozup geri al yığınına karışırdı). Metin alanında bant yok — istenirse G24-b.
4. **ExportUiSandbox** WinForms `SynchronizationContext`'ini her diyalogtan önce geri koyuyor: pencereler kapanınca bağlam düşüp `Progress<T>` raporları havuz iş parçacığına kayıyor ve çubuk/yazı "yarım güncel" okunuyordu (test yarışı; gerçek uygulamada `Application.Run` bağlamı var, sorun yok).
5. `RoundProgressBar.Indeterminate` dışa aktarmada ilk gerçek ilerleme gelene kadar (ffmpeg hazırlanırken) açık.
6. `shader_editor` PNG'sinde "hafif/orta" ağırlık metni makine yüküne göre değişir (~15–31 ms); kapı değil.

### Ne öğrendik?
Sözdizimi renklendirme, metni soldan sağa **tarayıp** (burada tek bir düzenli ifade) "şu aralık yorum, şu aralık sayı" diye aralık listesi çıkarmak, sonra yalnız o aralıkların **karakter rengini boyamaktır**; metnin kendisine hiç dokunulmaz, bu yüzden yazı, imleç ve seçim aynı kalır. RichTextBox renk değişimini de "geri alınabilir düzenleme" saydığı için boyamayı geri al yığınından ayrı tuttuk (boyama sırasında kaydı askıya aldık): yoksa Ctrl+Z yazıyı değil rengi geri alırdı ve kullanıcı neden hiçbir şey olmadığını anlamazdı. İlerleme çubuğu ile "%49" yazısı **aynı yuvarlanmış yüzdeden** beslenmeli: çubuğa 48,6'yı, yazıya yuvarlanmış 49'u verirsek iki farklı gerçek ortaya çıkar ve ekran kendi kendiyle çelişir; tek kaynak, iki gösterimi hep uyumlu tutar.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-23 · ✅ ONAY (küçükler G25'e)**
- Worker'ın check.ps1 KALDI'ları paralel %TEMP%/ffmpeg çakışmasıydı; BM'nin tek başına strict koşusu çıkış 0, 12 sandbox.
- DangerText kontrastı 6,9 / 5,4; açıkta kart kenarı; RoundProgressBar. Renklendirmede geri al yığını TOM tomSuspend ile ayrı — negatif kontrolle kanıtlı.
- PNG: shader_editor_dark (anahtar sözcük/işaret/sayı/yorum renkleri, yeşil ağırlık hapı, yuvarlak önizleme), export_progress_dark (dolgu %57 = yazı %57,
  İptal Danger koyu yazılı, tek Primary). 
- G25'e: (1) CodeEditorBox ve dışa aktarma durum kutusunun yerli kaydırma çubukları koyuda açık; (2) RoundInputBox ↔ Presets\RoundTextBox birleşimi;
  (3) geçerli satır bandı yalnız kenar sütununda — kabul.
