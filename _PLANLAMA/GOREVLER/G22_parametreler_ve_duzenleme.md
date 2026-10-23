# G22 · Parametreler paneli + preset/paket ekranları: yumuşak modern (kit ile)

| Alan | Değer |
|---|---|
| Dalga | 7 |
| Bağımlılık | G20 ✅, G21 ✅ |
| Boyut | büyük (effort high) |
| Durum | 📝 prompt hazır |

> K-030. Öğrenci: "ayarlar kısmı baya kötü" = sağdaki Parametreler (ItemInspector + ParamPanel) ve preset/paket düzenleme. G23 (editör) ve G24 (Efektlerim,
> shader editörü, dışa aktarma, kit düzeltmeleri) ile AYNI ANDA çalışır. Bu görev `Presets\` ve `Packs\` klasörlerinin TAMAMININ ve `Editor\ItemInspector.cs`'in sahibidir.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md (özellikle "Arayüz (WinForms) kuralları") ve C:\Proje\docs\TASARIM.md'yi oku. Bu promptla çelişirse bu prompt geçerlidir.
- Kit: MyProject.UI\Controls\ (RoundButton, CardPanel, ModernSlider, NumberBox, SegmentedTabs, ToggleSwitch, ColorSwatch, RoundRect) — oku ve KULLAN, değiştirme.
  Galeri örneği: tools\ThemeUiSandbox\Program.cs. Tema: UiTheme.cs (yalnız YENİ üye EKLEYEBİLİRSİN; düzenlemeden HEMEN önce yeniden oku).
- Sahibi olduğun dosyalar: MyProject.UI\Presets\ (ParamPanel, PresetEditForm, PresetManagerForm, PresetCard, ThumbBitmap), MyProject.UI\Packs\
  (PackEditForm, PackManagerForm, PackTiming), MyProject.UI\Editor\ItemInspector.cs, yeni MyProject.UI\Controls\EnvelopeGraph.cs;
  testler: tools\PresetUiSandbox, tools\PackUiSandbox, tools\EditorUiSandbox (YALNIZ ItemInspector/ParamPanel kontrolleri — aşağıda).
- AYNI ANDA iki worker daha çalışıyor:
  * G23 (editör): Editor\ altında ItemInspector DIŞINDAKİ her şey, Engine\Render\ThumbnailRenderer.cs, tools\EditorUiSandbox (sizin bölümünüz dışı), TimelineSandbox.
  * G24 (Efektlerim/shader/dışa aktarma + kit düzeltmeleri): MyProject.UI\Effects\, Export\, Controls\RoundButton.cs, Controls\CardPanel.cs, yeni
    Controls\RoundProgressBar.cs, tools\ShaderUiSandbox, tools\ExportUiSandbox, tools\ThemeUiSandbox.
  Bunlara DOKUNMA. EditorUiSandbox'ı G23 ile paylaşıyorsun: yalnız ItemInspector/ParamPanel'i sınayan kontrollerin satırlarını değiştir (bugün kabaca
  "NumericUpDown num = form.Inspector.ParamPanel.GetNumeric" ile başlayan bölüm, "her TrackBar ≥ 150 px" kontrolü, MixBox kontrolleri); düzenlemeden
  HEMEN önce yeniden oku. ShaderEditorForm (G24) ParamPanel'i kullanıyor: ParamPanel'in public API'si (Bind, GetValues, ValuesChanged, ResetToDefaults,
  GetNumeric, satır sayaçları) aynı adlarla kalsın; dönüş türü NumericUpDown → NumberBox olabilir (testler yalnız .Value kullanıyor).
- check.ps1'i diğerleri de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev
Ekranlar G21'den beri koyu/açık temada ama hâlâ Windows'un kare TrackBar/NumericUpDown/düz düğmeleriyle "dikdörtgen". Bunları kitle yeniden kur.
Davranış (komutlar, BLL çağrıları, geri al birleştirme, doğrulama) DEĞİŞMEZ; yalnız görünüm ve düzen.

### 1) ParamPanel (Presets\ParamPanel.cs) — efekt parametreleri
- Her parametre bir satır bloğu: üstte etiket (solda, Text) + değer kutusu (sağda, NumberBox; birim NumberBox.Unit'te: "px", "Hz"...), altta TAM GENİŞLİK
  ModernSlider. Açıklama (@desc) etiketin araç ipucunda + etiket yanında küçük "?" (MutedText). Renk parametresi: ColorSwatch.
- **Birim tekrarı düzeltmesi:** bugün etiket "Genlik (px)" iken panel " (px)" ekliyor → "Genlik (px) (px)". Kural: birim yalnız NumberBox'ta gösterilir;
  etiketin sonundaki " (birim)" kısmı (etiket "(px)" ya da "(Hz)" ile bitiyorsa) etiketten ATILIR. docs ve .sksl dosyalarına dokunma.
- Kaydırıcı çift tık / sağ tık menüsü "Varsayılana dön" → o parametre @default. Kaydırıcı sürüklenirken ValuesChanged (canlı), bırakınca tek geri al adımı
  (bugünkü birleştirme davranışı korunur).
- Zarf bölümü: "Zarf (ne zaman, ne kadar güçlü)" CardPanel'i: yükseliş/tutma/sönüm NumberBox ("ms"), eğri SegmentedTabs (exp · linear · smooth · bounce —
  geçerli değer listesini EnvelopeSpec'ten al), ÜSTÜNDE yeni EnvelopeGraph.
### 2) EnvelopeGraph (Controls\EnvelopeGraph.cs, IThemeAware) — öğrenci için zarfın görseli
- Yükseklik 64 px (UiTheme sabiti), tam genişlik; x = 0 … attack+hold+decay ms, y = uEnv 0…1. Eğriyi MyProject.Effects EnvelopeSpec.Evaluate ile örnekle
  (≥ 64 nokta; motorun kullandığı AYNI fonksiyon — çizilen eğri = gerçek zarf). Accent çizgi 2 px + altı Accent %20 dolgu, Border taban çizgisi,
  attack sonu ve hold sonu ince dikey çizgi + altında MutedText "40 ms" etiketleri. Değer değişince yeniden çizilir. Türkçe yorum: grafiğin gözle anlattığı.
### 3) ItemInspector (Editor\ItemInspector.cs) — sağdaki "Parametreler"
- Üç CardPanel: "Ortak ayarlar" (Başlangıç ms, Şiddet, Karışım, Tohum + "Yeni tohum" RoundButton(Ghost), Etiket), "Parametreler" (ParamPanel),
  "Zarf" (EnvelopeGraph + alanlar). Kartlar Collapsible; açık/kapalı durumu oturum boyunca korunur (seçim değişince sıfırlanmaz).
- Başlık: efekt adı (TitleFont küçük karşılığı/HeaderFont) + kategori rengi ince şerit + "fx_2" MutedText. "Preset olarak kaydet…" RoundButton(Primary),
  "Varsayılanlara dön" RoundButton(Secondary). Karışım 0 ipucu korunur (Warning rengi).
- Dar panelde (320 px) kaydırıcılar ≥ 150 px, sayı kutuları ≥ 70 px kalır (mevcut kontrol); hiçbir şey yatay taşmaz; dikey kaydırma çubuğu gerekirse.
- Public test özellikleri aynı adla kalır (StartBox, IntensityBox, MixBox, SeedBox, LabelBox, DefaultsButton, SavePresetButton, ParamPanel, RebindCount,
  MixHintVisible...); tür değişebilir (NumberBox, RoundButton).
### 4) PresetEditForm + PackEditForm
- PresetEditForm: solda ad (yuvarlak çerçeveli metin kutusu — NumberBox'ın çerçevesi gibi; gerekirse Controls'a DOKUNMADAN Presets\ içinde küçük bir
  RoundTextBox sarmalayıcı yaz ya da UiTheme'den çizilen bir InputFrame), efekt seçimi, ParamPanel; sağda 320x180 önizleme (G14) yuvarlak köşeli çerçevede;
  altta Kaydet (Primary) · Vazgeç (Secondary) · Varsayılanlara dön (Ghost). Boş kalan büyük alan olmasın: önizlemenin altına efekt açıklaması + EnvelopeGraph.
- PackEditForm: aynı dil — alanlar kitle, öğe listesi (DataGridView temada kalır) ama ekle/çıkar/yukarı/aşağı düğmeleri RoundButton(Secondary/Ghost),
  zaman kayması/şiddet NumberBox; paketin toplam süresini gösteren küçük zaman şeridi (her öğe kategori rengiyle bir çubuk; PackTiming'den).
### 5) PresetManagerForm + PackManagerForm (yalnız kabuk)
- Üst şerit: arama kutusu (yuvarlak), Yeni (Primary) · Düzenle · Kopyala (Secondary) · Sil (Danger) · Yenile (Ghost). Durum satırı MutedText.
  PresetCard'lar yuvarlak köşeli (Radius) ve seçili kart Accent kenar 2 px (zemin değil) — küçük resim okunsun. PackManagerForm'un listesi/ayrıntısı kitle aynı dil.

## Hedef değerler
Satır yüksekliği ≥ ControlHeight (32); kartlar arası Space2 (8), kart içi Space3 (12); yazı Text/MutedText dışında renk yok (vurgu yalnız Accent).
1280x800 ve sağ panel 320 px genişlikte hiçbir metin kesik değil.

## Testler (mevcut kontroller GEÇMEYE DEVAM etmeli; tür değişikliğinden etkilenen kontrolleri yalnız TÜRE uyarla, beklenen davranışı değiştirme)
- PresetUiSandbox'a: (a) "Genlik (px)" etiketli parametre → ekranda etiket "Genlik", NumberBox.Unit "px"; (b) EnvelopeGraph: attack 40/hold 0/decay 300 exp →
  grafiğin x=attack noktasında çizilen y ≈ 1 (±%3), x=0'da ≈ 0, son noktada ≈ 0 (EnvelopeSpec.Evaluate ile aynı); (c) ModernSlider çift tık → @default;
  (d) PNG: preset_edit.png (iki tema: _dark, _light), preset_cards.png (_dark, _light).
- PackUiSandbox: PNG pack_edit_dark/light.png; zaman şeridinde öğe sayısı kadar çubuk.
- EditorUiSandbox (sizin bölüm): "her TrackBar ≥ 150 px" → "her ModernSlider ≥ 150 px", "her NumericUpDown ≥ 70 px" → "her NumberBox ≥ 70 px";
  editor_params.png koyu ve açık (sizin ürettiğiniz ek PNG: editor_params_light.png).
- KENDİN BAK: tüm PNG'lerde köşeler yuvarlak, kare TrackBar/NumericUpDown kalmadı, "Genlik (px) (px)" yok, metin kesik değil. Raporda her PNG için 1 cümle.

## DOKUNMA
- G23 ve G24'ün dosyaları (yukarıda). Controls\ (yalnız yeni EnvelopeGraph.cs). Engine, Effects, Video, BLL, DAL, Entities. Hocanın formları. CLAUDE.md, docs\.
- _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (diğer görevlerin yarım hâli yüzünden kalırsa: kendi sandbox'ların tek tek GEÇTİ + açıklama)
- [ ] Yeni kontroller a–d + PackUiSandbox + EditorUiSandbox uyarlamaları GEÇTİ
- [ ] PNG'ler (≥ 8: iki temada preset_edit, preset_cards, pack_edit, editor_params) yolları + gözlemler raporda
- [ ] grep: Presets\, Packs\, ItemInspector.cs, EnvelopeGraph.cs içinde TrackBar / NumericUpDown / Color.FromArgb / new Font( yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, Bitti sayılır ✅/❌, PNG yolları ve gözlemler, `git status --short`, belirsiz noktalar,
ve öğrenciye "Ne öğrendik?" (3–5 cümle: zarf grafiğinin motorla aynı fonksiyondan çizilmesi neden önemli; görünümü değiştirip davranışı korumak için
testlerin "davranış" ve "tür" ayrımı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- PNG'ler iki temada: Parametreler kartları, zarf grafiği (attack noktası tepede), birim tekrarı yok, preset/paket düzenleme boş alan kalmamış.
- Elle: kaydırıcı sürükleme hissi, tek Geri Al; dar sağ panel.

---

## WORKER RAPORU

**Özet:** Parametreler paneli, ItemInspector, preset/paket düzenleme ve yönetici ekranları kitle yeniden kuruldu; TrackBar/NumericUpDown/kare düğme kalmadı. Davranış (komutlar, BLL, geri al birleştirme, doğrulama) değişmedi. `check.ps1` çıkış **0** (12 sandbox GEÇTİ; PresetUiSandbox 39, PackUiSandbox 18, EditorUiSandbox 168 kontrol).

### Değişen / eklenen dosyalar
- Yeni: `MyProject.UI\Controls\EnvelopeGraph.cs` (zarf grafiği, `EnvelopeSpec.Evaluate` ile örnekler), `Presets\ParamRow.cs` (etiket + `?` + değer kutusu + alt satır bloğu), `Presets\RoundTextBox.cs` (yuvarlak metin kutusu), `Presets\RoundSelect.cs` (yuvarlak açılır seçim kutusu), `Presets\PreviewFrame.cs` (yuvarlak canlı önizleme çerçevesi), `Packs\PackTimeStrip.cs` (paket zaman şeridi).
- Yeniden yazıldı: `Presets\ParamPanel.cs`, `Editor\ItemInspector.cs`.
- Değişti: `Presets\PresetEditForm.cs`, `PresetManagerForm.cs`, `PresetCard.cs`, `ThumbBitmap.cs` (+`DrawRounded`), `Packs\PackEditForm.cs`, `PackManagerForm.cs`.
- Ek (listede yoktu, gerekti): `UiTheme.cs` yalnız YENİ sabitler (`ValueBoxWidth`, `EnvelopeGraphHeight`, `EnvelopeLineWidth`, `EnvelopeFillOpacity`, `TimeStripHeight`, `TimeStripBarHeight`, `SelectedCardBorderWidth`); `MyProject.UI.csproj` → `InternalsVisibleTo` PresetUiSandbox + PackUiSandbox (iki temada PNG için `UiTheme.SetTheme`/`UserSettings.PathOverride`; ThemeUiSandbox/EditorUiSandbox'ta olan kalıbın aynısı).
- Testler: `tools\PresetUiSandbox`, `tools\PackUiSandbox` (iki temada PNG, yeni kontroller), `tools\EditorUiSandbox` (yalnız ParamPanel/ItemInspector bölümü: NumericUpDown→NumberBox, TrackBar→ModernSlider, + kart/zarf kontrolleri, `editor_params_light.png`).

### Bitti sayılır
- ✅ `check.ps1` → çıkış 0 (kendi çalıştırmamda başka bir oturum EditorUiSandbox'ı çalıştırırken bir derleme `MyProject.UI.exe` kilidi yüzünden bir kez düştü; kilit kalkınca yeniden derlenip hepsi geçti).
- ✅ Yeni kontroller a–d, PackUiSandbox, EditorUiSandbox uyarlamaları GEÇTİ: 14a ("Genlik (px)" → etiket `Genlik`, `NumberBox.Unit = "px"`; "Frekans (Hz)" → `Frekans` + `Hz`; 16 yerleşik efektin 36 parametresinde etiket sonunda birim parantezi yok), 14b/14b2 (dört eğri için her çizim noktası `EnvelopeSpec.Evaluate` ile aynı, ≥ 64 nokta; attack 40/hold 0/decay 300 exp: x=attack'ta y=1.000, x=0'da 0.000, son noktada 0.000; yükseklik 64), 14b3/14b4 (zarf kutuları/eğri sekmesi grafiği günceller), 14c (kaydırıcı↔kutu eşleşmesi, çift tık → @default 12), PackUiSandbox 12c (çubuk sayısı = öğe sayısı = 3, toplam 590 ms) + 12d (seçili öğe kutuları tabloyla iki yönlü), Editor 25 (her ModernSlider ≥ 150 px → en dar 271; her NumberBox ≥ 70 px → en dar 82; etiket kutusu 166 px; kare TrackBar/NumericUpDown yok; Parametreler kartı kapalıyken seçim değişince kapalı kalır).
- ✅ PNG'ler (≥ 8, hepsi `%TEMP%` altında): aşağıda.
- ✅ grep: `Presets\`, `Packs\`, `ItemInspector.cs`, `EnvelopeGraph.cs` içinde `TrackBar` / `NumericUpDown` / `Color.FromArgb` / `new Font(` YOK.

### PNG'ler ve gözlemler (hepsine bakıldı)
- `C:\Users\Gly\AppData\Local\Temp\PresetUiSandbox\preset_edit_dark.png` / `preset_edit_light.png` — solda ad (yuvarlak kutu), yuvarlak efekt seçimi, "Güç" kaydırıcısı + renk satırı, altında "Zarf" kartı (grafik, attack noktası tepede, 33 ms / 283 ms etiketleri, ms birimli kutular, eğri hapları); sağda yuvarlak köşeli 320x180 önizleme, "Efekt hakkında" ve "Zarf (zamana göre güç)" kartları; köşeler yuvarlak, metin kesik değil, boş büyük alan yok.
- `...\PresetUiSandbox\preset_cards_dark.png` / `preset_cards_light.png` — yuvarlak köşeli 7 kart, seçili kartın kenarı 2 px Accent (zemin değil), küçük resimler yuvarlak köşeli ve okunur, hata kartı Danger metinli, uzun ad "…" ile kısalmış; üst şeritte yuvarlak arama + Yeni (tek birincil) · Düzenle · Kopyala · Sil (Danger) · Yenile (Ghost).
- `...\PackUiSandbox\pack_edit_dark.png` / `pack_edit_light.png` — "Öğeler" kartı (başlıkta ekle/sil/yukarı/aşağı RoundButton, tablo, altında seçili öğenin 4 NumberBox'ı), "Zaman şeridi" kartı (3 öğe = 3 çubuk, kategori rengi, 0 … 0.590 sn), Kaydet birincil; köşeler yuvarlak, kesik metin yok.
- `...\EditorUiSandbox\editor_params.png` / `editor_params_light.png` — sağ panel 320 px: başlık şeridi (kategori şeridi + "Flaş" + "fx_2"), üç kart (Ortak ayarlar / Parametreler / Zarf), "Karışım 0 = efekt görünmez" Warning renginde, "Yeni tohum" ve tüm etiketler tam, "Preset olarak kaydet…" (birincil) + "Varsayılanlara dön" alt alta; "Genlik (px) (px)" biçimi yok, yatay taşma yok. (PNG için pencere dikeyde uzatılıp geri alınıyor; normal 800 px'te kartlar dikey kaydırmayla gezilir.)
- Ek: `...\PresetUiSandbox\preset_list.png`, `preset_edit_preview.png`, `...\PackUiSandbox\pack_list.png` (kart içinde listeler, yuvarlak arama, düğmeler RoundButton).

### Kararlar / sapmalar
- Zarf kartı `ParamPanel` içinde kalıcı (Bind yalnız değerleri günceller); ItemInspector `EnvelopeExternal=true` ile aynı kartı kendi "Zarf" kartı olarak yerleştiriyor, `FitToContent` ile Parametreler kartına sığdırıyor. Kartlar kalıcı → açık/kapalı durum seçim değişince korunur.
- Birim kuralı: etiket sonundaki boşluksuz " (…)" parçası atılır; `@unit` yoksa parantez içi sayı kutusunun birimi olur (`Hz`, `°`, `desen/sn`…). Sayı kutusu birim kadar genişler.
- Aynı şema ile tekrar `Bind` (geri al/yinele) satırları yeniden kurmadan yerinde günceller (titreme yok).
- Sağ tık "Varsayılana dön" menüsü `ThemeToolStripRenderer.Style` ile temalı (G23'ün dosyası, yalnız çağırdım). Menü için ayrı test yazmadım; çift tık testli.
- PresetEditForm'daki efekt `ComboBox`'ı da yuvarlak olsun diye `RoundSelect` yazdım (genel `RoundTextBox`/`RoundSelect` Presets\ içinde; Controls'a dokunulmadı). PackEditForm tablosundaki Preset sütunu `DataGridViewComboBoxColumn` kaldı (hücre düzenlenirken Windows açılır kutusu; düzenlenmeyen hücre düz metin).

### Belirsiz noktalar / not
- `Controls\RoundInputBox.cs` (G24) aynı işi yapan bir kit kontrolü; ben görevin izin verdiği gibi `Presets\RoundTextBox`'ı yazdım. İleride ikisi birleştirilebilir (başmühendis kararı).
- Geçerli eğri listesi (`exp·linear·smooth·bounce`) hâlâ `ParamPanel`'de sabit: `EnvelopeSpec`'te halka açık liste yok (motor tarafında `EffectCommands.Curves` private). Effects'e dokunmak yasak olduğundan kopya bıraktım.
- `CardPanel` başlık eylemleri başlık şeridi yüksekliğiyle (32) tam örtüşünce kartın yuvarlak üst kenarını eziyor; PackEditForm'daki başlık düğmelerini 24 px yaptım. Açık temada "Yukarı/Aşağı" (Ghost) düğmelerinin üstünde kart kenar çizgisinin 1 px'lik bir kesintisi kalıyor (G24'ün kit sahipliği).
- İlk EditorUiSandbox çalıştırmalarımda G23'ün bölümlerinden iki kontrol arada KALDI (`kütüphane ... form içinde`, `oynarken kaynak yenilenmedi`); sonraki çalıştırmalarda ve `check.ps1`'de GEÇTİ (zamanlama / yarım hâl; benim bölümümle ilgili değil).

### `git status --short` (çalışma ağacı, diğer görevlerin dosyaları da var)
Benim: `M MyProject.UI/Editor/ItemInspector.cs`, `M MyProject.UI/Presets/{ParamPanel,PresetCard,PresetEditForm,PresetManagerForm,ThumbBitmap}.cs`, `M MyProject.UI/Packs/{PackEditForm,PackManagerForm}.cs`, `M MyProject.UI/UiTheme.cs` (yalnız yeni sabitler), `M MyProject.UI/MyProject.UI.csproj` (InternalsVisibleTo ×2), `M tools/{PresetUiSandbox,PackUiSandbox,EditorUiSandbox}/Program.cs`, `?? MyProject.UI/Controls/EnvelopeGraph.cs`, `?? MyProject.UI/Presets/{ParamRow,PreviewFrame,RoundSelect,RoundTextBox}.cs`, `?? MyProject.UI/Packs/PackTimeStrip.cs`. Gerisi (G23/G24 dosyaları) bana ait değil. Commit atılmadı.

### Ne öğrendik?
Zarf grafiği, motorun render sırasında kullandığı `EnvelopeSpec.Evaluate` fonksiyonundan çiziliyor; ayrı bir "çizim formülü" yazsaydık ekrandaki şekil ile videodaki gerçek zarf zamanla birbirinden ayrışabilir, öğrenci yanlış şeyi öğrenirdi — tek kaynak olunca grafik her zaman doğrudur ve testte "çizilen y = Evaluate" diye kanıtlanabilir. Görünümü değiştirip davranışı korumak için testleri ikiye ayırdık: **davranış** kontrolleri (değer değişince ne olur: tek Geri Al, 0.70, varsayılana dön) aynen kaldı, **tür** kontrolleri (TrackBar→ModernSlider, NumericUpDown→NumberBox) yalnız tür adını güncelledi. Böylece "yeni görünüm eski işi hâlâ yapıyor mu" sorusuna sandbox'ın eski kontrolleri cevap veriyor; yeni kontroller yalnızca yeni özellikleri (birim tekrarı yok, çift tık varsayılan, çubuk sayısı) sınıyor.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-23 · ✅ ONAY (küçükler G25'e)**
- BM strict koşusu (tek başına): check.ps1 çıkış 0, 12 sandbox, 133 sn; hız etkilenmedi (1080p 51,5 ms, uzun koşu 0,998).
- PNG: editor_layout_dark/light'ta Parametreler üç kart, "(px) (px)" yok, NumberBox birimli, kaydırıcılar modern; preset_edit_dark: zarf grafiği tepe
  noktası attack'ta, eğri hapları, yuvarlak ad/efekt kutuları. Test 14b: çizilen y = EnvelopeSpec.Evaluate (≥ 64 nokta, 4 eğri).
- G25'e: (1) PresetEditForm'da zarf grafiği İKİ kez (sol Zarf kartı + sağ "Zarf (zamana göre güç)") — benim promptumdan; sağdakini kaldır.
  (2) Presets\RoundTextBox + RoundSelect ile G24'ün Controls\RoundInputBox'ı aynı iş → tek kit kontrolü. (3) CardPanel başlık eylemi köşeyi eziyor.
  (4) Eğri listesi ParamPanel'de kopya (EnvelopeSpec'te public liste yok) — M2'de Effects'e public liste.
