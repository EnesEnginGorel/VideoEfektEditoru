# G10b · CapCut düzeni: kütüphane paneli + yerleşim + bırakma (efekt, preset, paket)

| Alan | Değer |
|---|---|
| Dalga | 4 |
| Bağımlılık | G10a ✅, G11 ✅, G07 ✅, G09 ✅ (commit 132174c) |
| Boyut | büyük |
| Durum | ✅ |

> K-029'un son parçası. Bitince editör "sol kütüphane · orta önizleme · sağ parametreler · alt zaman çizgisi" düzeninde olur ve paketler
> sürüklenerek zamana yerleştirilir (M1 akışının "paketi zaman çizgisine bırak" adımı). Tek başına çalışır.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — "Arayüz (WinForms) kuralları", "Test". Bu promptla çelişirse bu prompt geçerlidir.
- Değiştireceğin kod: C:\Proje\MyProject.UI\Editor\EditorForm.cs, EditorLibraryBridge.cs, EffectListView.cs (gerekirse), UiTheme.cs (ekleme serbest),
  test: tools\EditorUiSandbox\Program.cs, tools\TimelineSandbox\Program.cs.
- Kullanacağın hazır kod (oku, DEĞİŞTİRME): MyProject.UI\Editor\Timeline\TimelineView.cs + TimelineDropData.cs (DropRequested, TimelineDropData,
  TimelineDropKind), ItemInspector.cs, MyProject.BLL\PackService.cs (GetPacks, GetPackPlacementJson), EffectPresetService.cs, MyProject.Engine
  (placePack komutu: `tools\vfxcli\bin\Debug\net48\vfxcli.exe commands`), IEffectSource (Codes, Resolve → EffectDescriptor.Meta.Name/Category/Description).
- Şu an başka worker yok. MyProject.UI.exe açıksa (öğrenci deniyor olabilir) KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev
Editörü profesyonel editörlerin (CapCut, DaVinci Resolve, Premiere) ortak 4 bölgeli düzenine taşı ve kütüphaneden zaman çizgisine sürükle-bırakı
tamamla. Görsel güzellik ikincil (renk/yazı tipi/boşluk YALNIZ UiTheme'den; sabit Color.FromArgb / new Font / sihirli piksel YOK); hedef: düzen
tanıdık ve her şey ÇALIŞIR. İş mantığı formda YOK: bırakma/çift tık = EditorSession komutu (addEffect / placePack); DB işleri EditorLibraryBridge'de.

## 1) Yeni düzen (EditorForm)
  ┌ araç şeridi: Video Aç… · Geri Al · Yinele · Kareyi PNG Kaydet… ·························· Dışa Aktar… ┐
  │ SOL: LibraryPanel (genişlik UiTheme.SidePanelWidth) │ ORTA: önizleme + TransportBar │ SAĞ: sekmeler "Parametreler" (ItemInspector, varsayılan) · "Liste" (EffectListView) │
  ├──────────────────────────── Splitter ───────────────────────────────────────────────────────────────────────────────┤
  │ ALT: TimelineView (tam genişlik; Splitter ile yükseklik ayarlanır, varsayılan RowHeight × 8)                       │
  └ durum çubuğu ┘
  - Sol/sağ paneller ve alt zaman çizgisi Splitter'larla boyutlanabilir; en küçük boyutlar UiTheme katları. Pencere 1280x800'de hiçbir şey kesilmesin.
  - Önizleme boşken (video yok) ortada metin: "Başlamak için Video Aç… ya da bir video dosyasını buraya sürükle" (UiTheme.MutedText). Bir video
    DOSYASI (mp4/mov/mkv/avi) forma ya da önizlemeye sürüklenip bırakılırsa OpenVideoAsync(yol). Desteklenmeyen uzantıda durum çubuğunda açıklama.
  - EffectListView'daki efekt seçici + Ekle ve Preset + Uygula satırları artık "Liste" sekmesinde kalabilir ama ana yol kütüphane (çift tık/sürükle).
  - ItemInspector'da Karışım 0 iken altında ipucu: "Karışım 0 = efekt görünmez" (G07 notu).

## 2) MyProject.UI\Editor\Library\LibraryPanel.cs : UserControl (+ gerekirse LibraryCard.cs)
  - Üstte üç sekme: "Efektler", "Presetler", "Paketler"; her sekmede arama kutusu (yazdıkça süzer; büyük/küçük harf ve Türkçe karakter
    duyarsız: ToLowerInvariant + tr-TR "I/ı" tuzağına dikkat — CultureInfo("tr-TR") ile karşılaştır ya da ikisini de normalize et).
  - Efektler: IEffectSource.Codes → kategoriye göre gruplu (Darbe, Renk, Bozulma, Doku, Çerçeve, diğer; kullanıcı efektleri "Benim efektlerim"),
    her biri bir kart: ad + küçük kategori rengi şeridi (TimelineView'ın kullandığı UiTheme kategori renkleri — aynı renk, aynı anlam). Tooltip = açıklama.
  - Presetler: IEditorLibrary.GetPresets() — kart: preset adı + efekt adı. Paketler: IEditorLibrary.GetPacks() (YENİ, aşağıda) — kart: paket adı +
    "3 öğe · 0.59 sn". Kütüphane yoksa (DB'siz kurucu) Presetler/Paketler sekmesinde "Kütüphane bu modda kapalı".
  - Etkileşim: karta ÇİFT TIK → oynatma kafasına ekle; karttan SÜRÜKLE → DoDragDrop(TimelineDropData{Kind, EffectRef/PresetId/PackId, Title}, Copy).
    public event EventHandler<LibraryActivateEventArgs> Activated (çift tık) — EditorForm dinler.
  - Liste yenileme: public void Reload(); EditorForm açılışta ve "Preset olarak kaydet"ten sonra çağırır; Presetlerim/Paketlerim ekranları kapandığında
    da (EditorForm bu formları açmıyor; yalnız editör penceresi tekrar etkinleşince (Activated) Reload yeter).
  - Test için public: IList<string> VisibleTitles(string tab), void SetSearch(string tab, string text), TimelineDropData DataFor(string title).

## 3) Kütüphane köprüsü (EditorLibraryBridge.cs)
  - IEditorLibrary'e ekle: IList<PackChoice> GetPacks(); DataResult<JObject> GetPackPlacement(int packId) (PackService.GetPackPlacementJson → JObject,
    atMs HARİÇ). PackChoice { int PackId; string Name; int ItemCount; long TotalMs }. BllEditorLibrary bunları BLL ile uygular (TotalMs için
    MyProject.UI\Packs\PackTiming yardımcısını kullanabilirsin).
  - EditorUiSandbox'taki sahte kütüphaneyi yeni üyelerle güncelle (derleme kırılmasın).

## 4) Bırakma ve çift tık → komut (EditorForm; tek yer: private void PlaceFromLibrary(TimelineDropData data, long atMs, int? lane))
  - Effect → addEffect {effect, startMs, index: lane} (bugünkü OnTimelineDrop mantığı buraya taşınır).
  - Preset → addEffect {effect: EffectRef, startMs, params, envelope, label: preset adı, index: lane} (G07'deki Uygula ile AYNI kod yolu — tekrar yazma).
  - Pack → GetPackPlacement(packId) → args["atMs"] = atMs → placePack. Paket öğeleri belgenin SONUNA eklenir (lane yok sayılır; durum çubuğunda
    "Darbe paketi 3.200 sn'ye yerleştirildi (3 efekt)"). Tek komut → tek Geri Al.
  - Video yokken her bırakma: "Önce bir video açın." Komut hatası: EffectListView.ErrorText ile durum çubuğu. Başarıda yeni öğe(ler)in ilki seçilir.

## 5) Testler
tools\EditorUiSandbox'a (DB'siz kısım, sahte kütüphaneyle; mevcut kontroller GEÇMEYE DEVAM etmeli):
  26. Düzen: LibraryPanel solda, ItemInspector sağda, TimelineView altta (Bounds karşılaştırması); 1280x800'de hiçbir alt kontrol form dışına taşmıyor.
  27. Efektler sekmesi 16 yerleşik efekt + gruplar; SetSearch("efektler", "SARS") → "Sarsıntı" (Türkçe büyük harf); "dalg" → "Dalga".
  28. Efekt kartına çift tık → addEffect, startMs = oynatma kafası; tek Geri Al.
  29. Sahte kütüphane preset'i (wave, amplitude 30) → DataFor + PlaceFromLibrary yolu (DropRequested'i TimelineView test kancasıyla tetikle) → öğe amplitude 30, satır = lane.
  30. Sahte paket (shake@0, flash@0, shake@250) 2000 ms'ye bırak → 3 öğe, startMs 2000/2000/2250, sourcePackId dolu; TEK Geri Al hepsini kaldırır.
  31. Video yokken bırakma → belge değişmedi, durum "Önce bir video açın".
  32. Video dosyası sürükle-bırak (DragDrop olayını test kancasıyla FileDrop verisiyle tetikle) → OpenVideoAsync çağrıldı (video açıldı); .txt → açıklama, açılmadı.
  33. PNG: editor_layout.png (video açık, 3–4 efekt, bir öğe seçili, Parametreler görünür, kütüphane Efektler sekmesinde) ve editor_empty.png (video yok,
      boş durum metni). Kendin bak: dört bölge net, metinler kesik değil.
DB'li kısım (gerçek BllEditorLibrary; EditorUiSandbox'taki test kullanıcısı ve temizlik kalıbı):
  34. PackService ile 2 öğeli paket kur → GetPacks onu döner (ItemCount 2, TotalMs doğru) → Paketler sekmesinde görünür → bırak → placePack Ok.
- (İsteğe bağlı, yapabiliyorsan) export_progress.png'de ProgressBar dolgusu metinle uyuşmuyordu: ExportDialog'u değiştirme; yalnız raporda,
  gerçek uygulamada bunun görülüp görülmediğine dair gözlemini yaz.

## DOKUNMA
- Engine, Effects, Video, BLL, DAL; TimelineView.cs ve TimelineDropData.cs (eksik kanca gerekirse raporda yaz; çok küçük bir public test kancası
  eklemek zorunluysa yalnız EKLE, davranış değiştirme); Presets\, Packs\, Export\ (yalnız PackTiming'i KULLANMAK serbest); hocanın formları; MyProject.UI.csproj.
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (tüm sandbox'lar)
- [ ] EditorUiSandbox 26–34 GEÇTİ, ikinci çalıştırmada da (DB temizliği)
- [ ] editor_layout.png ve editor_empty.png yolları raporda
- [ ] grep: Library\ altında Color.FromArgb / new Font( / SQL yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, yeni test çıktıları, PNG yolları, `git status --short`,
tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle: sürükle-bırakta veri nesnesi ile bırakılan yerin ayrılması; paketin tek komutla — tek Geri Al —
yerleştirilmesi; Türkçe büyük/küçük harf aramasının tuzağı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- editor_layout.png / editor_empty.png'ye bak. Editörü kendim aç: kütüphaneden gerçek sürükle (DoDragDrop) → zaman çizgisi; paket bırak → tek Ctrl+Z.
- Bundan sonra M1'de kalan: G12 (shader editörü), G14 (preset kartları), G15 (cilalama/sunum). Thumbnail/dalga formu M2.

---

## WORKER RAPORU

**Durum: tamam. check.ps1 çıkış 0, art arda 2 koşu (10 sandbox, EditorUiSandbox 117 kontrol).**

**Eklenen/değişen dosyalar**
- YENİ `MyProject.UI\Editor\Library\LibraryPanel.cs` (Efektler/Presetler/Paketler sekmeleri, arama, kartlar, çift tık, DoDragDrop, test kancaları `VisibleTitles/SetSearch/DataFor/ActivateTitle/VisibleGroups/SelectTab/MessageText`).
- `EditorForm.cs`: 4 bölgeli düzen (sol kütüphane · orta önizleme+TransportBar · sağ "Parametreler"/"Liste" · alt zaman çizgisi; 3 Splitter), `PlaceFromLibrary(data, atMs, lane)` (Effect/Preset → addEffect, Pack → placePack), video dosyası sürükle-bırak (mp4/mov/mkv/avi), boş durum metni, `OnActivated` → kütüphane yenile. Eski `OnTimelineDrop` kalktı.
- `EditorLibraryBridge.cs`: `PackChoice`, `IEditorLibrary.GetPacks()/GetPackPlacement(id)`, `BllEditorLibrary` uygulaması (PackService + PackTiming).
- `EffectListView.cs`: `public static PresetArgs(preset, startMs)`; Uygula düğmesi ve kütüphane bırakması aynı kodu kullanıyor.
- `ItemInspector.cs`: Karışım 0 iken "Karışım 0 = efekt görünmez" ipucu (+ `MixHintVisible`).
- `UiTheme.cs`: `CategoryColor()`, `BoldFont`, `CardHeight`, `CardStripWidth`, kart seçim renkleri.
- Testler: `EditorUiSandbox` (yeni E bölümü 26–33, 34 DB'li; FakeLibrary genişledi; sekme indeksleri güncellendi: 0 = Parametreler, 1 = Liste), `TimelineSandbox` (test 10'daki eski "yakında" beklentisi → kütüphanesiz modda "Kütüphane" durum metni). Başmühendis isteğiyle 5 UI sandbox'ına (Editor, Timeline, ExportUi, PresetUi, PackUi) işlenmemiş istisna işleyicisi eklendi (pencere açmadan `KALDI  işlenmemiş istisna`, çıkış 1).

**Bitti sayılır:** ✅ check.ps1 çıkış 0 · ✅ EditorUiSandbox 26–34 GEÇTİ, ikinci koşuda da (DB temizliği çalışıyor) · ✅ PNG yolları aşağıda · ✅ `Library\` altında Color.FromArgb / new Font( / SQL yok (grep boş).

**Yeni test çıktısı (özet):** 26 düzen (istemci 1280x800: kütüphane x=0..320, önizleme 324..956, sağ 960..1280, zaman çizgisi y=554 tam genişlik; taşma yok) · 27 16 efekt, gruplar Darbe,Renk,Bozulma,Doku,Çerçeve; "SARS"→Sarsıntı, "dalg"→Dalga · 28 çift tık startMs 1033, tek Geri Al · 29 preset amplitude 30, etiket=preset adı, sıra=bırakılan satır · 30 paket 2000/2000/2250, sourcePackId 99, tek belge sürümü, tek Geri Al · 31 videosuz "Önce bir video açın." · 32 .txt reddedildi, .mp4 açıldı · 34 gerçek DB: ItemCount 2, TotalMs 590, Paketler sekmesinde, placePack Ok 1000/1250.

**PNG'ler:** `C:\Users\Gly\AppData\Local\Temp\EditorUiSandbox\editor_layout.png`, `...\editor_empty.png` (baktım: dört bölge net, metinler kesik değil; kütüphane listesinin altındaki kart kaydırma gereği yarım görünür).

**Asılı kalma / STA olayının KÖK NEDENİ:** Konsol sandbox'ında gerçek mesaj döngüsü yok; `SynchronizationContext` düz (`Application.DoEvents` WinForms bağlamını da düşürüyor), bu yüzden `OpenVideoAsync`'te `await Task.Run` sonrası devam **havuz (MTA) iş parçacığında** sürüyor. Önceden bu sessizce işliyordu (kontroller zaten yaratılmış, çapraz iş parçacığı denetimi yalnız hata ayıklayıcıda). Ben önizleme/boş-durum geçişi için `_preview.Visible` değiştirince, video açılınca ilk kez görünen `PreviewView` (AllowDrop=true UserControl) tutamağı havuz iş parçacığında yaratıldı → "DragDrop kaydı yapılamadı (STA)"; sonraki denemede `ShowBlockingError` o iş parçacığında `MessageBox` açıp süreci sessizce kilitledi (CPU 0, "deadlock" görünümü). Uygulamada (Application.Run) bu sorun yok. `.Wait()/.Result/GetAwaiter().GetResult()` UI kodunda YOK, `ConfigureAwait(false)` YOK, kontrol yaratan `Task.Run` YOK (grep temiz). Sandbox düzeltmesi: EditorUiSandbox testleri artık gerçek `Application.Run` mesaj döngüsü içinde (gizli ana form `Shown` → `RunAll`) çalışıyor; `TestEditorForm` `ShowBlockingError`'ı susturup KALDI yazıyor; 10 dk'lık bekçi zamanlayıcı eklendi. `SetSynchronizationContext` yaklaşımı işe yaramadı (WinForms bağlamı DoEvents'te siliyor), vazgeçildi. Diğer sandbox'lar yalnız istisna işleyicisi aldı.

**Bilinen eksikler / notlar**
- Zaman çizgisindeki boş-durum yazısı hâlâ "Efekt eklemek için sağdaki listeyi kullanın…" (TimelineView.cs'e dokunmak yasak; G10a metni artık eskidi, "soldaki kütüphaneyi kullanın" olmalı).
- Önizleme, video yokken gizlenip yerine etiket gösteriliyor (üst üste bindirilen etiket DrawToBitmap'te kayboluyordu).
- Gerçek sürükle-bırak (fare ile DoDragDrop) ekran dışı testlerde yapılamaz; veri nesnesi + OnDragDrop kancasıyla test edildi, elle bakılmalı. Başmühendis notu: Presetler/Paketler sekmesi pencere her etkinleştiğinde DB'den yeniden okunuyor (3 sorgu).
- export_progress.png'deki ProgressBar uyuşmazlığı: ExportDialog'a dokunmadım, gerçek uygulamada gözlemleyemedim (öğrencinin açık uygulamasını kapatmadım).
- İlk denemede işlediğim sürelerde yarım kalan check.ps1/EditorUiSandbox süreçlerini (yalnız kendi başlattıklarımı) sonlandırdım; öğrencinin MyProject.UI.exe'sine dokunmadım.

**git status --short:** `M` EditorForm.cs, EditorLibraryBridge.cs, EffectListView.cs, ItemInspector.cs, UiTheme.cs, tools\{EditorUi,ExportUi,PackUi,PresetUi,Timeline}Sandbox\Program.cs · `??` MyProject.UI\Editor\Library\ (+ `_PLANLAMA` dosyaları başmühendisin). Commit atılmadı.

**Tahminlerim:** Elle denemede muhtemel pürüzler: kart çift tık/sürükleme hissi (DragSize eşiği), kütüphane panelinin yeniden yüklenmesinin pencere etkinleşince kısa takılması (DB'li), çok dar pencerede (960) kütüphane+sağ panel 640 px yer kaplıyor, orta alan ~300 px.

**Ne öğrendik?** Sürükle-bırakta "ne bırakıldı" (kütüphane kartının `TimelineDropData` veri nesnesi) ile "nereye bırakıldı" (zaman çizgisinin hesapladığı an ve satır) ayrı tutulur; ikisini yalnız form `PlaceFromLibrary`'de birleştirir, bu yüzden çift tık (oynatma kafası) ve bırakma (fare konumu) aynı koddan geçer. Paket tek `placePack` komutudur: ya hepsi eklenir ya hiçbiri ve tek Geri Al hepsini kaldırır. Türkçe aramada `ToLowerInvariant` "I"yı "i" yapar ama Türkçede "I" küçüğü "ı"dır; bu yüzden tr-TR kültürüyle küçültüp ı/ş/ğ/ü/ö/ç'yi sadeleştirdik ("SARS" → "Sarsıntı"). Bir de: arayüz kodu yalnız arayüz iş parçacığında çalışmalı; mesaj döngüsü olmayan testte `await` sonrası devam başka iş parçacığına düşüp kontrol yaratımını bozabilir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY (küçük notlarla; BM check.ps1 koşusu öğrenci bilgisayarı kapattığı için YARIM kaldı — worker'ınki art arda 2 kez çıkış 0)**
- editor_layout.png / editor_empty.png'ye baktım: dört bölge net (sol kart kütüphanesi kategori şeritli, orta önizleme + oynatma, sağ Parametreler,
  alt zaman çizgisi), boş durum metni ortada, paket bırakma durum satırında. STA/kilitlenme kök nedeni raporda açık ve doğru (konsolda mesaj döngüsü
  yok → await sonrası havuz iş parçacığı); uygulama kodunda .Wait/.Result/ConfigureAwait(false) yok.
- Düzeltilecek küçükler (G10b-b ya da sağlamlaştırma günü):
  1. Zaman çizgisinde video izi çalışma kopyasının ADINI gösteriyor ("43eceab445f51c86.mp4") → görünen ad (EditorForm'daki video adı).
  2. Zaman çizgisi boş metni eskidi: "sağdaki listeyi kullanın" → "soldaki kütüphaneden sürükleyin".
  3. Varsayılan yakınlaştırmada kısa efekt çubukları çok dar ("Sa…", "F…"); açılışta ölçeği videonun süresine sığdır (PixelsPerSecond otomatik).
  4. Kütüphane her pencere etkinleşmesinde DB'den 3 sorgu — sorun olursa önbellek.
- Gerçek fareyle sürükle-bırak elle denenmedi → sağlamlaştırma gününe.
