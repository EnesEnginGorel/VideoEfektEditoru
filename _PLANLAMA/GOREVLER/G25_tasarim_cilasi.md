# G25 · Tasarım cilası: koyu kaydırma çubukları, tek metin kutusu, küçükler + kategori listesinin tek kaynağı

| Alan | Değer |
|---|---|
| Dalga | 8 |
| Bağımlılık | G22, G23, G24 ✅ (commit 12a7f18) |
| Boyut | orta (effort high: çok dosya, görsel doğrulama) |
| Durum | 📝 prompt hazır |

> G22–G24 incelemesinden kalanlar + kategori tutarsızlığı (yerleşikler Darbe/Renk/Bozulma/Doku/Çerçeve; docs başka liste söylüyor).
> G15 ile AYNI ANDA çalışır; G15 YALNIZ belge (README, docs\SUNUM.md, docs\EFEKT_YAZMA.md §3) ve tools\demo\ betiği yazar, kod dosyasına dokunmaz.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md ("Arayüz (WinForms) kuralları", "Test") ve C:\Proje\docs\TASARIM.md'yi oku. Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA başka bir worker (G15) çalışıyor: README.md, docs\SUNUM.md, docs\EFEKT_YAZMA.md, tools\demo\ (yeni) dosyalarına yazıyor. Bunlara DOKUNMA.
  Kod dosyalarının hepsi bu görevde serbest (aşağıdaki DOKUNMA hariç). docs\TASARIM.md'yi sen güncelleyebilirsin.
- G15 vfxcli'yi ve check.ps1'i çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev
### 1) Koyu temada yerli kaydırma çubukları (en görünür kusur)
- Bugün koyu temada açık gri kalanlar: zaman çizgisinin HScrollBar/VScrollBar kontrolleri (Editor\Timeline\TimelineView.cs), shader editörünün kod kutusu
  (Effects\CodeEditorBox.cs, RichTextBox), dışa aktarma durum kutusu (Export\ExportDialog.cs, TextBox), kart ızgaralarının AutoScroll panelleri (kütüphane,
  Presetlerim). Önce NEDENİNİ ÖLÇ: DrawToBitmap PNG'si yerli kaydırma çubuğunun temasını doğru göstermeyebilir. Sandbox'ta formu ekranda gösterip
  Graphics.CopyFromScreen ile GERÇEK ekran görüntüsü al (screen_*.png) ve hangi çubukların gerçekten açık kaldığını raporla.
- Çözüm: (a) HScrollBar/VScrollBar kontrolleri (SetWindowTheme bunlarda etkisiz) → yeni kit kontrolü Controls\ThinScrollBar (IThemeAware; yatay/dikey;
  8 px kalınlık, iz yok ya da Surface, tutamak Border → fare üstünde MutedText, tam yuvarlak uçlar; Minimum/Maximum/LargeChange/SmallChange/Value, Scroll olayı,
  tekerlek ve sürükleme; HScrollBar API'sine yakın ki TimelineView değişikliği küçük kalsın). (b) RichTextBox/TextBox/AutoScroll panel: UiTheme.Apply'in
  SetWindowTheme("DarkMode_Explorer") çağrısının tutamak oluştuktan SONRA ve tema değişiminde yeniden yapıldığını doğrula/düzelt; Panel AutoScroll için de
  işe yaramıyorsa raporda yaz ve kart ızgaralarında AutoScroll yerine ThinScrollBar'lı kendi kaydırmasını kullan (kütüphane + Presetlerim).
### 2) Kit küçükleri
- RoundButton: devre dışıyken METİN de soluk (GDI TextRenderer alfayı yok sayar → UiTheme.Blend(metin, zemin, 0.45) gibi OPAK renk). Ghost "Geri Al/Yinele"
  devre dışıyken gözle ayırt edilir olmalı (kontrast metin/zemin 1.8–3.0 arası; testte ölç).
- Tek yuvarlak metin kutusu: Presets\RoundTextBox, Editor\Library\LibrarySearchBox ve Controls\RoundInputBox aynı işi yapıyor → Controls\RoundInputBox tek kit
  kontrolü olur (yer tutucu metin, çok satır, salt-okunur, odakta Accent kenar, Text/TextChanged/KeyDown olayları). Presets\RoundSelect → Controls\RoundComboBox
  (kit). Kullananları taşı, eski dosyaları SİL. Test kancaları (LibraryPanel.SetSearch vb.) aynı çalışır.
- CardPanel: başlık eylem düğmeleri kartın yuvarlak üst köşesini ezmesin (Radius/2 içeri; PackEditForm'daki 24 px geçici çözüm gereksizleşir).
- PresetEditForm: zarf grafiği iki kez görünüyor (sol "Zarf" kartı + sağ "Zarf (zamana göre güç)") → sağdakini kaldır; "Efekt hakkında" kartı alanı doldursun.
### 3) Kategori listesinin tek kaynağı
- MyProject.Effects\EffectCategories.cs (yeni, public static): sıralı liste Darbe, Renk, Bozulma, Doku, Çerçeve, Işık, Genel; bool IsKnown(string);
  string Normalize(string) (bilinmeyen/boş → "Genel"; büyük/küçük ve Türkçe karakter duyarsız eşleşme, ToLowerInvariant + tr eşlemesi). Türkçe yorum.
  Doğrulama EKLEME (bilinmeyen kategori hata değil; kullanıcı efekti bozulmasın).
- Kullanan yerler: LibraryPanel grup sırası ve "Benim efektlerim" dışındaki gruplama → EffectCategories sırası + Normalize; UiTheme.CategoryColor → aynı adlar
  (Işık: #B9832A, Genel: bugünkü "diğer" gri; mevcut 5 renk aynı; beyaz çubuk metniyle kontrast ≥ 3.0 — testte ölç); TimelineView kategori rengi aynı yoldan.
  EffectTemplates (şablon) category "Genel" kalır.
- EffectsSandbox'a: 16 yerleşik efektin kategorisi IsKnown; Normalize("darbe") = "Darbe", Normalize("IŞIK") = "Işık", Normalize("xyz") = "Genel".
- (Bilgi: G15 aynı anda docs\EFEKT_YAZMA.md §3'teki kategori satırını BU listeyle güncelliyor: `Darbe`, `Renk`, `Bozulma`, `Doku`, `Çerçeve`, `Işık`, `Genel`.)

## Testler
- ThemeUiSandbox: ThinScrollBar (Value sınırları, LargeChange, tekerlek, tutamak boyutu = görünür/toplam oranı ±1 px), RoundButton devre dışı metin kontrastı
  1.8–3.0, kategori renkleri beyaz metinle ≥ 3.0, RoundInputBox/RoundComboBox temel davranışı; galeri PNG'leri yenile.
- EditorUiSandbox / TimelineSandbox / PresetUiSandbox / PackUiSandbox / ShaderUiSandbox / ExportUiSandbox: mevcut kontroller GEÇMEYE DEVAM etmeli (tür
  değişiminden etkilenenleri yalnız türe uyarla). Zaman çizgisi kaydırma davranışı (Shift+tekerlek, yakınlaştırma, dikey kaydırma) aynı.
- GERÇEK ekran görüntüleri (CopyFromScreen; bilgi amaçlı, KALDI sayılmaz — pencere başka pencerenin altında kalırsa uyar): screen_editor_dark.png (video açık),
  screen_shader_dark.png, screen_export_dark.png. KENDİN BAK: koyu temada açık gri kaydırma çubuğu kaldı mı, başlık çubuğu koyu mu (DWM) — raporda 1'er cümle.
- DrawToBitmap PNG'leri de iki temada yenilensin (editor_layout_*, preset_edit_*, library_cards_*).

## DOKUNMA
- G15'in dosyaları (README.md, docs\SUNUM.md, docs\EFEKT_YAZMA.md, tools\demo\). Engine'in render/oynatma mantığı, BLL, DAL, Entities, Video. Hocanın formları.
  _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (12 sandbox)
- [ ] Gerçek ekran görüntülerinde koyu temada açık gri kaydırma çubuğu yok (yoksa hangisi ve neden — raporda)
- [ ] grep: Presets\RoundTextBox.cs, Presets\RoundSelect.cs, Library\LibrarySearchBox.cs SİLİNDİ; MyProject.UI içinde HScrollBar/VScrollBar yok
- [ ] EffectCategories kullanılıyor (LibraryPanel, UiTheme.CategoryColor, TimelineView); EffectsSandbox yeni kontrolleri GEÇTİ
- [ ] PNG yolları + her biri için 1 cümle gözlem

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen/silinen dosyalar, Bitti sayılır ✅/❌, ölçümler (kontrastlar), PNG yolları ve gözlemler,
`git status --short`, belirsiz noktalar, ve öğrenciye "Ne öğrendik?" (3–5 cümle: DrawToBitmap ile gerçek ekran görüntüsünün neden farklı olabildiği;
aynı işi yapan üç kontrolü tek kontrolde birleştirmenin bakım kazancı; kategori gibi bir listenin neden tek kaynakta durması gerektiği).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- screen_*.png'lere bak (gerçek görünüm). Elle: tema düğmesi, kaydırma çubukları, devre dışı düğmeler.
- G15 ile çakışma: EFEKT_YAZMA §3 listesi ikisinde aynı mı.

---

## WORKER RAPORU

**Sonuç:** check.ps1 çıkış 0 (12 sandbox GEÇTİ, KALDI yok; G15 bitmişti, çakışma olmadı). Commit atılmadı.

**Dosyalar**
- Yeni: `MyProject.Effects\EffectCategories.cs`, `MyProject.UI\Controls\ThinScrollBar.cs`, `Controls\RoundComboBox.cs` (RoundSelect'in kit'e taşınmış hâli), `tools\Shared\ScreenCapture.cs` (4 UI sandbox'a Link ile derlenir).
- Silinen: `Presets\RoundTextBox.cs`, `Presets\RoundSelect.cs`, `Editor\Library\LibrarySearchBox.cs`.
- Değişen (UI): `RoundInputBox` (tek metin kutusu: ipucu, Multiline, ReadOnly, MaxLength, KeyDown, SelectAll), `RoundButton` (devre dışı opak metin), `CardPanel` (başlık eylemi köşeyi ezmez), `UiTheme` (CategoryColor tek yerde + ScrollBar/Disabled sabitleri), `TimelineView` (ThinScrollBar), `LibraryPanel` (EffectCategories sırası + Normalize, "Diğer" grubu → "Genel"), `TransportBar` (iç içe kapsayıcıda odak denetimi), `ItemInspector`, `PackEditForm` (24 px geçici çözüm silindi), `PackManagerForm`, `PresetManagerForm`, `PresetEditForm` (sağdaki yinelenen zarf grafiği kaldırıldı, "Efekt hakkında" kalan alanı doldurur), `ExportDialog` (internal StatusBox). `docs\TASARIM.md` güncellendi.
- Sandbox'lar: ThemeUiSandbox (ThinScrollBar, devre dışı düğme, kategori renkleri, RoundInputBox, RoundComboBox, yerli çubuk ölçümü, galeri genişledi), EffectsSandbox (EffectCategories 7 kontrol), Editor/Shader/ExportUiSandbox (screen_*.png + ölçüm satırı), csproj'lara ScreenCapture Link.

**Bitti sayılır:** ✅ check.ps1=0 · ✅ gerçek görünümde koyu temada açık gri çubuk yok (aşağıda) · ✅ RoundTextBox/RoundSelect/LibrarySearchBox silindi; MyProject.UI'da HScrollBar/VScrollBar kullanımı yok (yalnız yorum satırlarında ad geçiyor) · ✅ EffectCategories LibraryPanel + UiTheme.CategoryColor + TimelineView'da kullanılıyor; EffectsSandbox GEÇTİ · ✅ PNG yolları aşağıda.

**Ölçümler**
- Kategori renkleri / beyaz metin kontrastı: Darbe 5.08, Renk 4.21, Bozulma 5.59, Doku 4.03, Çerçeve 4.82, Işık (#B9832A) 3.31, Genel 5.04 (hepsi ≥ 3.0; ilk 5 renk değişmedi).
- Devre dışı düğme metni/zemin: Koyu Ghost 2.88, Secondary 2.83; Açık Ghost 2.09, Secondary 2.12 (1.8–3.0 içinde). Primary/Danger zemin üstünde koyu yazı 1.80–1.82 (alt sınır 1.8 korunur). Çizimde devre dışı Ghost yazısı uç parlaklığı koyuda 100 (etkin 233), açıkta 171 (etkin 35).
- ThinScrollBar: tutamak boyu oranı ±1 px, Value sınırları, tekerlek (+3×SmallChange), iz tıklaması (±LargeChange), sürükleme, Scroll yalnız kullanıcı eyleminde — hepsi GEÇTİ. TimelineSandbox (Shift+tekerlek, yakınlaştırma, dikey kaydırma) değişmeden GEÇTİ.

**Neden ölçtük — bulgu:** `CopyFromScreen` bu oturumda pencereyi göremedi (yalnız masaüstü duvar kâğıdını yakaladı; ortalama fark 72–137). `ScreenCapture` bunu PrintWindow(PW_RENDERFULLCONTENT) ile karşılaştırıp otomatik yedeğe geçer ve yöntemi yazar; **screen_*.png'ler bu yüzden PrintWindow ile alındı** (DWM'in gerçek çizimi: başlık çubuğu, yerli çubuklar). Yerli çubuklar (RichTextBox, çok satırlı TextBox, AutoScroll panel, ListBox, hatta tek başına HScrollBar/VScrollBar) `DarkMode_Explorer` ile koyuda GERÇEKTEN koyu (parlaklık 23–38), açık temaya geçince açık (236), koyuya dönünce yine koyu (26–28): SetWindowTheme tutamak oluşunca ve tema değişince doğru yeniden yapılıyor, ThemeApplier'da düzeltme gerekmedi; AutoScroll kart ızgaralarında kendi kaydırmasına geçmeye gerek kalmadı. DrawToBitmap bu probede de koyu çıktı (fark yaratmadı); yine de zaman çizgisinin çubukları ThinScrollBar'a geçti (görev maddesi + tema uyumu).

**PNG'ler** (`%TEMP%` = C:\Users\Gly\AppData\Local\Temp)
- Gerçek görünüm: `EditorUiSandbox\screen_editor_dark.png` — koyu başlık çubuğu, kütüphane/parametre çubukları koyu ince, zaman çizgisinin ThinScrollBar'ları (yatay+dikey) koyu zeminde okunur; "Ara…" ipucu artık görünüyor. `ShaderUiSandbox\screen_shader_dark.png` — kod kutusunun yatay/dikey çubuğu koyu, başlık koyu. `ExportUiSandbox\screen_export_dark.png` — durum kutusu çubuğu koyu, başlık koyu. Ek: `ThemeUiSandbox\screen_scroll_probe*.png`, `scroll_probe_drawtobitmap.png`.
- DrawToBitmap (iki temada yenilendi): `EditorUiSandbox\editor_layout_dark/light.png`, `library_cards_dark/light.png`; `PresetUiSandbox\preset_edit_dark/light.png` (zarf grafiği tek, "Efekt hakkında" kartı sağ sütunu dolduruyor); `ThemeUiSandbox\theme_gallery_dark/light.png` (ThinScrollBar, RoundInputBox ipucu, RoundComboBox, devre dışı Ghost eklendi).

**Düzeltilen beklenmedik hatalar:** ipucu Label'ı TextBox'ın ALTINDA kalıyordu (gerçek ekranda "Ara…" görünmüyordu; DrawToBitmap yanıltıcı olarak gösteriyordu) → `BringToFront` + DrawToBitmap (WM_PRINT) için ipucunu çocuklardan sonra çizen WndProc. Çok satırlı kutuda boş ipucu Label'ı görünür kalıyordu → ctor'da UpdatePlaceholder.

**Belirsiz noktalar:** (1) Açık temada ThinScrollBar tutamağı (Border #D5D9E0, açık zeminde) soluk; görev metni "Border" dediği için öyle bıraktım, fare üstünde MutedText. (2) Dikkat: koyu temada ListBox/RichTextBox/TextBox'ın FixedSingle sistem kenarı parlak beyaz çiziliyor (shader/export dışındaki sınama formunda görüldü) — kaydırma çubuğu değil, bu görevin dışı. (3) "Diğer" grubu "Genel" oldu (görünür başlık değişikliği).

`git status --short` (G15 dosyaları dahil):
```
 M MyProject.UI/Controls/{CardPanel,RoundButton,RoundInputBox}.cs
 M MyProject.UI/Editor/{ItemInspector,TransportBar}.cs, Library/LibraryPanel.cs, Timeline/TimelineView.cs
 D MyProject.UI/Editor/Library/LibrarySearchBox.cs, Presets/RoundSelect.cs, Presets/RoundTextBox.cs
 M MyProject.UI/{UiTheme,Export/ExportDialog,Packs/PackEditForm,Packs/PackManagerForm,Presets/PresetEditForm,Presets/PresetManagerForm}.cs
 M docs/TASARIM.md ; tools/{Editor,Export,Shader,Theme}UiSandbox/{Program.cs,*.csproj}, tools/EffectsSandbox/Program.cs
?? MyProject.Effects/EffectCategories.cs, MyProject.UI/Controls/{RoundComboBox,ThinScrollBar}.cs, tools/Shared/
(G15: README.md, docs/SUNUM.md, docs/EFEKT_YAZMA.md, docs/img/, tools/demo/ — dokunulmadı)
```

**Ne öğrendik?** DrawToBitmap formu pencere sistemi yerine kontrollerin kendi çizimiyle yeniden üretir ve çocuk pencereleri ters z-sırasıyla boyar; bu yüzden ipucu Label'ı PNG'de görünürken gerçek ekranda TextBox'ın altında kalabiliyor, yerli parçalar (başlık/kaydırma çubuğu) da gerçeği yansıtmayabiliyor — gerçek görünüm için ekran (ya da PrintWindow) görüntüsü gerekir. Aynı işi yapan üç metin kutusunu tek kontrolde birleştirmek, bir hatanın (ipucunun gizli kalması) tek yerde düzeltilmesini sağladı ve tema/odak kuralını tek kopyada tuttu. Kategori gibi bir liste tek kaynakta durmazsa kütüphane, renk ve zaman çizgisi ayrı ayrı "Diğer"/"Genel" der ve yeni kategori eklemek dört dosyaya dokunmayı gerektirir; tek listede yazım (büyük/küçük harf, Türkçe karakter) de tek yerde çözülür.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-23 · ✅ ONAY**
- BM strict koşusu (tek başına): check.ps1 çıkış 0, 12 sandbox, 135 sn; 1080p 3 efekt 52,9 ms, uzun koşu 0,998.
- screen_editor_dark.png (PrintWindow = gerçek pencere): koyu başlık çubuğu, koyu ince kaydırma çubukları (kütüphane, parametreler, zaman çizgisi ThinScrollBar),
  "Ara…" ipucu görünüyor, beyaz/kare sistem parçası yok.
- Değerli bulgu: DrawToBitmap yanıltıcı (yerli çubuklar + z-sırası; ipucu gerçekte gizliydi) → BASMUHENDIS §9 pratik derslere işlendi; ScreenCapture
  (tools\Shared, PrintWindow yedekli) 4 UI sandbox'ında.
- Kontrastlar: kategori renkleri/beyaz 3,3–5,6; devre dışı metin 2,1–2,9. EffectCategories kütüphane/renk/zaman çizgisinde; EffectsSandbox 7 kontrol.
- docs\img ekran_goruntuleri.ps1 ile yenilendi (G25 sonrası görünüm).
- Notlar (sağlamlaştırma/M2): açık temada ThinScrollBar tutamağı soluk; koyu temada bazı yerli FixedSingle kenarlar beyaz (yalnız sınama formunda görüldü);
  README'nin editör görüntüsü DrawToBitmap'ten — istenirse screen_editor_dark.png ile değiştir (koyu başlık çubuklu).
