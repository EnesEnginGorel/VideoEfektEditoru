# G23 · Editör tasarımı + efekt kartlarında açık videonun karesi

| Alan | Değer |
|---|---|
| Dalga | 7 |
| Bağımlılık | G20 ✅, G21 ✅ |
| Boyut | büyük (effort high) |
| Durum | 📝 prompt hazır |

> K-030. Öğrenci: "çok dikdörtgen", "efektlerin tanıtım görseli kötü" → kütüphane kartları küçük resimli, efekt AÇIK VİDEONUN karesinde (video yoksa
> SampleFrame). G22 (Parametreler + Presets\/Packs\) ve G24 (Efektlerim/shader/dışa aktarma + kit düzeltmeleri) ile AYNI ANDA çalışır.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md (özellikle "Arayüz (WinForms) kuralları", "İş parçacığı", "Telefon videosu rotasyonu", "Kare tamponları") ve
  C:\Proje\docs\TASARIM.md'yi oku. Bu promptla çelişirse bu prompt geçerlidir.
- Kit: MyProject.UI\Controls\ — oku ve KULLAN. ModernSlider'a yalnız gerekirse küçük bir public salt-okunur özellik EKLEYEBİLİRSİN (ör. IsDragging);
  RoundButton.cs ve CardPanel.cs G24'ün, EnvelopeGraph.cs G22'nin: onlara DOKUNMA. UiTheme.cs: yalnız YENİ üye EKLE; düzenlemeden HEMEN önce yeniden oku.
- Sahibi olduğun dosyalar: MyProject.UI\Editor\ altında ItemInspector.cs DIŞINDAKİ her şey (EditorForm, TransportBar, PreviewView, EffectListView,
  EditorLibraryBridge, EditorEffectSource, Library\*, Timeline\*), MyProject.Engine\Render\ThumbnailRenderer.cs (yalnız EKLEME — mevcut davranış ve
  PresetUiSandbox'taki 13a–n kontrolleri değişmeden geçmeli), yeni MyProject.UI\Theme\ThemeToolStripRenderer.cs; testler: tools\EditorUiSandbox
  (ItemInspector/ParamPanel bölümü HARİÇ), tools\TimelineSandbox, tools\RenderSandbox (yeni bölüm).
- AYNI ANDA iki worker daha çalışıyor:
  * G22: Presets\, Packs\, Editor\ItemInspector.cs, Controls\EnvelopeGraph.cs, tools\PresetUiSandbox, tools\PackUiSandbox, EditorUiSandbox'ın
    ItemInspector/ParamPanel kontrolleri (GetNumeric / "her TrackBar ≥ 150 px" / MixBox satırları).
  * G24: Effects\, Export\, Controls\RoundButton.cs, Controls\CardPanel.cs, Controls\RoundProgressBar.cs, tools\ShaderUiSandbox, ExportUiSandbox, ThemeUiSandbox.
  Bunlara DOKUNMA. EditorUiSandbox'ı G22 ile paylaşıyorsun: düzenlemeden HEMEN önce yeniden oku, yalnız kendi bölümlerini değiştir.
- G20'nin oynatma kafası mantığı (PreviewPlayer.TargetFrame, "son istek kazanır", TransportBar kaydırıcısı tutulurken koddan atanmaz, oynarken 33 ms)
  KORUNUR; RenderSandbox 16 ve TimelineSandbox 15 geçmeye devam etmeli.
- check.ps1'i diğerleri de çalıştırabilir: aynı anda iki check.ps1 ortak %TEMP% klasörlerini silip sahte KALDI üretebilir. KALDI görürsen önce tek başına
  ilgili sandbox'ı yeniden çalıştır; raporda belirt. MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev
Editör (EditorForm) G21'den beri koyu/açık temada ama hâlâ Windows'un kare araç şeridi, beyaz sekme başlıkları, düz düğmeleri var; kütüphane kartları yalnız
metin. Kitle yeniden kur ve kartlara efektin GERÇEK görüntüsünü koy. Davranış (komutlar, sürükle-bırak, kısayollar, geri al) DEĞİŞMEZ.

### 1) Efekt/preset küçük resimleri açık videonun karesinde (Engine + Library)
- ThumbnailRequest'e isteğe bağlı kaynak: ThumbnailSource { string VideoPath; FrameRate Fps; long AtMs; int MediaWidth; int MediaHeight } (null = SampleFrame,
  bugünkü davranış). ThumbnailRenderer kaynak kareyi KENDİ iş parçacığında FrameReader ile okur (çalışma kopyası "bt709"; boyut = VideoInfo DisplayWidth/Height
  mantığı — CLAUDE.md rotasyon tuzağı), istek boyutuna "cover" kırpar (16:9 karta dikey 9:16 video ortadan kırpılır, siyah şerit YOK). Okunan kaynak kare
  (path, atMs, w, h) anahtarıyla saklanır, en son 2 tanesi tutulur; aynı kaynaklı istekler yeniden okumaz. Okuma hatası → Error dolu sonuç (istisna yok),
  kart SampleFrame'e düşer.
- Editörde kaynak: video açılınca an = min(1000 ms, süre/3); sonra oynatma kafası (TargetFrame) DURURKEN ≥ 1 sn aynı yerde kalırsa ve önceki kaynaktan
  ≥ 500 ms uzaktaysa o an. Oynarken kaynak DEĞİŞMEZ. Kaynak değişince görünen kartların durağan küçük resimleri yeniden istenir (son istek kazanır).
- Tek ThumbnailRenderer'ın sahibi EditorForm (efekt kaynağıyla kurar, kapanınca Dispose); LibraryPanel.Attach'e verilir (LibraryPanel DB bilmez, kural aynı).
### 2) Kütüphane paneli (Library\LibraryPanel.cs + yeni Library\LibraryCard.cs)
- Sekmeler (Efektler/Presetler/Paketler) → SegmentedTabs; arama kutusu yuvarlak çerçeveli, solda "Ara…" yer tutucu metni.
- Efektler ve Presetler: 2 sütunlu kart ızgarası (panel 320 px'te; daha genişte 3 sütun). Kart: 16:9 küçük resim (genişlik sütuna göre, ~144x81), Radius köşe,
  altında ad (BoldFont, AutoEllipsis) + sol üstte kategori rengi küçük nokta/şerit; fare üstünde küçük resim DÖNGÜDE oynar (G14 PresetCard'daki gibi, 67 ms),
  seçili kart Accent 2 px kenar. Gruplar (Darbe, Renk… "Benim efektlerim") başlık satırı MutedText. "+ Yeni efekt…" RoundButton(Secondary) en üstte.
- Paketler: kart = ad + "3 öğe · 0.59 sn" + mini zaman şeridi (öğeler kategori rengi çubuklar, PackChoice'tan gelen öğe bilgisiyle; yoksa yalnız metin).
- Sürükle-bırak, çift tık, sağ tık menüsü (Kodu düzenle…/Kopyasını düzenle…), arama (Türkçe duyarsız) ve test kancaları (VisibleTitles, SetSearch, DataFor,
  ActivateTitle, VisibleGroups, SelectTab, MessageText, olaylar) AYNEN çalışır.
### 3) Editör kabuğu (EditorForm, TransportBar, PreviewView)
- Araç şeridi: ToolStrip yerine UiTheme.Surface zeminli şerit + RoundButton'lar: "Video Aç…" (Secondary), Geri Al / Yinele (Ghost; devre dışıyken soluk),
  "Kareyi PNG Kaydet…" (Ghost), tema düğmesi (Ghost; metin "Koyu tema"/"Açık tema" — tıklayınca UiTheme.SetTheme ile diğerine), sağda "Dışa Aktar…" (Primary).
  UndoButton/RedoButton test özellikleri kalır (tür değişebilir; testler Enabled/PerformClick kullanıyorsa uyarla).
- Sağ sekmeler (Parametreler/Liste): TabControl SINIFI KALIR (testler TabPages kullanıyor) ama başlıkları gizlenir (Appearance FlatButtons + ItemSize(0,1) +
  SizeMode Fixed) ve üstüne SegmentedTabs konur; SelectedIndex iki yönlü eşlenir. Aynısı gerekiyorsa kütüphane sekmelerine.
- TransportBar: ◀ kare / Oynat-Durdur (Primary) / kare ▶ RoundButton; konum kaydırıcısı ModernSlider (G20 kuralı: kullanıcı sürüklerken koddan değer atanmaz);
  zaman etiketi MonoFont. Kısayollar (Space, ←/→, Shift, J/K/L, Home/End) aynı.
- PreviewView: video yokken ortada boş durum: büyük metin "Başlamak için bir video açın" + altında "Video Aç…" RoundButton(Primary) + MutedText "ya da bir video
  dosyasını buraya sürükleyin". Önizleme yuvarlak köşeli (RadiusLarge) siyah alan.
- Splitter'lar Border renginde 4 px; durum çubuğu ve tüm ContextMenuStrip'ler (zaman çizgisi, kütüphane) için Theme\ThemeToolStripRenderer (düz, UiTheme renkleri,
  seçili öğe SurfaceHover, köşe RadiusSmall).
### 4) Zaman çizgisi (Timeline\TimelineView.cs) — görünüm
- Efekt çubukları ve video çubuğu yuvarlak köşeli (RadiusSmall), çubuk metni kategori renginde beyaz (iki temada okunur). Oynatma kafası: cetvelde yuvarlak
  "tutamak" (10 px) + 2 px çizgi Accent ya da Danger (tutarlı seç, raporda yaz). Açık temada G21'in açık zaman çizgisi renkleri kullanılır.
  Sürükleme/yapışma/G20 kafa mantığı DEĞİŞMEZ.

## Testler
- RenderSandbox — yeni bölüm "17) Küçük resim kaynağı": (a) ThumbnailSource'lu istek → kare, SampleFrame'li istekten FARKLI ve videodaki o anın ölçeklenmiş
  karesine yakın (efektsiz "Karışım 0" ya da invert ile doğrula); (b) 720x1280 (dikey) test videosu → 160x90 küçük resimde sol/sağ sütunlar siyah DEĞİL (cover);
  (c) aynı kaynakla 16 efektin durağanı: tek okuma (sayaç), toplam ≤ 1000 ms (VFX_PERF_STRICT=1 değilse UYARI); (d) bozuk yol → Error dolu, sonraki istek çalışıyor.
- EditorUiSandbox (sizin bölüm): (e) video yokken efekt kartlarında ≤ 5 sn içinde küçük resim (SampleFrame); (f) video açılınca kaynak değişti ve küçük resimler
  yeniden istendi; (g) kafa 1 sn durunca bir kez daha yenilendi, oynarken yenilenmedi; (h) kart hover → döngü oynuyor; (i) DataFor/sürükle verisi aynı;
  (j) tema düğmesi → UiTheme.Current değişti, form zemini yeni Background; (k) mevcut düzen kontrolleri (26–34) ve Tabs/TabPages kontrolleri geçiyor.
- PNG (KENDİN BAK): editor_layout_dark.png, editor_layout_light.png (video açık, 3–4 efekt, öğe seçili), editor_empty_dark.png, editor_empty_light.png,
  library_cards_dark.png (kütüphane paneli tek başına, küçük resimler dolu). Kare/beyaz sistem başlığı kalmadı mı, köşeler yuvarlak mı, metin kesik mi —
  her PNG için 1 cümle. TimelineSandbox: timeline.png iki temada.

## DOKUNMA
- G22 ve G24'ün dosyaları (yukarıda). Engine'de yalnız ThumbnailRenderer.cs (ekleme). Effects, Video, BLL, DAL, Entities. Hocanın formları. CLAUDE.md, docs\.
- _PLANLAMA\ içinde yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (diğer görevlerin yarım hâli yüzünden kalırsa: kendi sandbox'ların tek tek GEÇTİ + açıklama)
- [ ] RenderSandbox 17a–d, EditorUiSandbox e–k GEÇTİ; RenderSandbox 16, TimelineSandbox 15, PresetUiSandbox 13a–n hâlâ GEÇTİ
- [ ] PNG yolları + gözlemler raporda (≥ 7 PNG)
- [ ] grep: Editor\ (ItemInspector hariç) içinde ToolStripButton / TrackBar / Color.FromArgb / new Font( yok (ContextMenuStrip serbest)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, Bitti sayılır ✅/❌, ölçümler (kaynak okuma ms, 16 küçük resim ms), PNG yolları ve
gözlemler, `git status --short`, belirsiz noktalar, ve öğrenciye "Ne öğrendik?" (3–5 cümle: küçük resmi neden kullanıcının kendi videosunda göstermek
daha dürüst bir önizleme; "cover" kırpmanın matematiği; görünümü değiştirirken test kancalarını koruyarak davranışın bozulmadığını nasıl kanıtladık).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- PNG'ler: kütüphane küçük resimleri videonun karesinde mi, kare/beyaz başlık kalmış mı, iki tema. Elle: tema düğmesi, kafa durunca kartlar yenileniyor mu,
  hover döngüsü akıcı mı, CPU.
- Risk: LibraryPanel ListBox → kart ızgarası büyük değişiklik; test kancaları korunmalı. ThumbnailRenderer'da kaynak okuma render iş parçacığında (ffmpeg
  ~100 ms) — kartlar bu sürede eski resmi göstermeli.

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G23-b)
