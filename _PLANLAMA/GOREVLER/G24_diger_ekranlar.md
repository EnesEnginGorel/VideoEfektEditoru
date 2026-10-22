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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G24-b)
