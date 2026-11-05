# G43 · Zaman çizgisi v2: çok izli kurgu (medya ekle, kes, kırp, taşı), kenar tutamakları, keyframe elmasları, kombo

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga C1 (G43 ‖ G44) |
| Bağımlılık | B4 ✅ commit edilmiş olmalı (G42 + G57-A); G37 model ✅, G40 Compositor ✅, G42 setTrack ✅ |
| Boyut | büyük |
| Durum | 📝 prompt hazır |
| Model | claude-sonnet-5-5, effort medium (K-034) |
| Kaynak | EKSIKLER C13 (P0: "videoyu kesemiyorum, ekstra video/görsel ekleyemiyorum"), C23 (kenar tutamakları), B10 (seçilenlerden kombo); MIMARI §8 C satırı; K-043 (editör önce) |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin. Türkçe çalış.
Önce C:\Proje\_PLANLAMA\GOREVLER\_DALGA_C1_ORTAK.txt dosyasını oku: ortak kurallar ve DOSYA SAHİPLİĞİ orada, bu promptun parçasıdır.
Sen G43'sün. Sonra oku: C:\Proje\CLAUDE.md, docs\PROJE_BICIMI.md (§1–§5 ve §7: izler, klip, yazı, grup, keyframe, komutlar, splitAt kuralı),
MyProject.UI\Editor\Timeline\TimelineView.cs (tamamı), MyProject.UI\Editor\EditorForm.cs (zaman çizgisi + video açma bölümleri),
MyProject.Engine\Model\{ProjectModel,Timeline}.cs, MyProject.Engine\Commands\CommandRegistry.Timeline.cs, MyProject.Video\{MediaStrips,MediaImporter}.cs.

## Durum (BM ölçtü)
- MOTOR HAZIR, ARAYÜZ YOK: belge şema 2 çok izli (video/ses/effects/yazı izleri, klipler, görüntü klibi, grup, keyframe) ve komutlar var:
  addMedia, addClip, moveClip (iz değiştirme dahil), trimClip, splitAt, removeItem, setClip, addTrack, moveTrack, setTrack, groupItems, ungroup, setKeyframe,
  removeKeyframe, addText, setText. Compositor ve G42 karıştırıcı hepsini çizer/çalar.
- Ama TimelineView eski tek-video düzeninde: efekt satırları + TEK video şeridi (tek medyanın küçük resimleri) + TEK ses şeridi (dalga formu).
  Kullanıcı ikinci video/görsel/müzik ekleyemiyor, klibi kesemiyor/kırpamıyor/taşıyamıyor (öğrencinin en çok tekrar ettiği istek, P0).
- Efekt çubuğunda yalnız sağ kenar, görünmez bir bölgeyle sürüklenebiliyor; sol kenar ve klip kenarları yok.

## Görev
### 1) Çok izli çizim (belgeyi olduğu gibi göster)
- `tracks` listesindeki HER iz bir satır; ekranda üstte görünen = çizimde üstte olan (listenin SONU en üstte; NLE alışkanlığı — yorumda yaz). İz türüne göre:
  - video izi: her klip kendi küçük resim şeridiyle (medya başına önbellek; MediaStrips'e yalnız ekleme), kırpılmış aralık doğru kısmı gösterir (inMs/outMs + hız).
    Görüntü klibi: tek küçük resim tekrarlanır. Klipte hız ≠ 1 ise köşede "2×" rozeti; keyframe'li hızda "~×".
  - ses izi ve videonun sesi: klip başına dalga formu (sessiz/solo iz soluk çizilir).
  - effects izi: bugünkü efekt çubukları (zarf çizgisi, renkler, satır sırası = zincir sırası; ESKİ davranış ve testler korunur).
  - yazı izi: yazı öğesi çubuğu, üstünde metnin ilk ~30 karakteri (G44 yazıyı ekrana çizer; sen yalnız zaman çizgisinde gösterir, taşır, kırparsın).
- Sol sütunda iz başlığı (yeni UserControl ya da çizim bölgesi): tür simgesi + ad (iz kimliği, ilk klibin dosya adı), video/ses izinde Sessiz ve Solo küçük düğmeleri
  (`setTrack`; G42 ses paneliyle aynı belge alanı), boş izde "Sil" (removeItem değilse yeni komut `removeTrack` — yalnız boş iz silinir, doluysa anlaşılır hata).
  İz başlığını sürükleyip bırakarak sıra değiştirme = `moveTrack` (geri al tek adım).
- Eski tek videolu proje (v1'den yükseltilmiş) ekranda bugünküyle aynı içerikte görünür (küçük resim + dalga formu + efekt satırları).

### 2) Medya ekleme (C13)
- Araç şeridinde "Medya ekle" (IconButton, birincil değil; birincil düğme sayısı artmaz): video, ses ya da görsel (png/jpg/webp/gif ilk kare) seç → oynatma kafasına yerleşir.
  Video: bugünkü içe aktarma yolu (çalışma kopyası, ilerleme + İptal) → `addMedia` + `addClip`. Görsel/ses: kopya YOK, doğrudan `addMedia` (süre/boyut ffprobe/MediaImporter'dan) + `addClip`
  (görselin varsayılan süresi 3000 ms). Tek Batch = tek geri al adımı.
- Hangi ize: aynı türde, oynatma kafasında boş olan EN ÜST iz; yoksa yeni iz (`addClip`'in track'siz davranışı). Projede hiç video yoksa ilk video bugünkü "Video aç" gibi
  davranır (tuval o videonun boyutu) — eski "Video aç" düğmesi ve akışı DEĞİŞMEZ.
- Explorer'dan dosya(lar)ı zaman çizgisine sürükle-bırak: bırakılan satır ve an (yakalama/snap dahil); birden çok dosya ardışık dizilir. Desteklenmeyen tür → durum çubuğunda
  anlaşılır hata + desteklenen uzantılar. Mevcut efekt/preset sürükle-bırakı (TimelineDropData) aynen çalışır.

### 3) Düzenleme hareketleri (her biri tek komut ya da tek Batch = tek geri al; sürüklerken komut YOK, hayalet çizilir — bugünkü ilke)
- Seç: tıkla; Ctrl+tık çoklu seçim; boş yerde sürükleyerek dikdörtgen seçim (birden çok iz). Seçili öğeler vurgu kenarlı. `SelectedItemChanged` eskisi gibi çalışır (tek seçimde).
- Taşı: klip/yazı/efekt çubuğunu sürükle → `moveClip` (iz değiştirme: yalnız aynı türdeki ize; başka türe bırakmaya izin verme, imleç "yasak"). Çoklu seçim ya da gruplu öğe
  birlikte taşınır (tek Batch). Binme reddedilirse hayalet kırmızı + ipucundaki "en yakın boş yer"e oturtma önerisi (Shift'e basmadan bırakırsa en yakın boş yere oturur).
- **Kenar tutamakları (C23):** seçili ya da üzerine gelinen çubuğun İKİ yanında görünür tutamak (6 px, vurgu rengi, imleç ↔):
  klip sol kenar = baş kırp (`trimClip inMs` + `moveClip startMs` tek Batch; ekranda sağ kenar yerinde kalır), klip sağ kenar = son kırp (`trimClip outMs`);
  görüntü klibi ve yazı = süre; efekt sol kenar = başlangıç (sağ kenar yerinde, zarf tutma süresi uyarlanır), efekt sağ kenar = bugünkü davranış.
  Kaynağın dışına uzatılamaz (sınırda durur, hayalet gösterir). En kısa öğe 1 kare.
- Kes: S tuşu ya da araç şeridi "Böl" → seçili klip(ler)i oynatma kafasında `splitAt`; seçim yoksa oynatma kafası altındaki en üst klip. Kafa klibin içinde değilse anlaşılır mesaj.
- Sil: Del → `removeItem` (çoklu seçimde tek Batch). Kopyala: Ctrl+D → hemen sağdaki ilk boş yere kopya (bugünkü DuplicateItem genişler: klip/yazı/efekt).
- Yakalama (snap, bugünkü Snap genişler): oynatma kafası, öteki öğelerin kenarları, işaretler, 0; Alt basılıyken kapalı. Kılavuz çizgisi bugünkü gibi.
- Yakınlaştır: Ctrl+tekerlek (bugünkü), "Sığdır" (tüm projeyi göster), klavye + / −.

### 4) Keyframe elmasları
- Seçili öğenin anahtarları çubuğun alt kenarında küçük ◆ (anahtarlı her yol için aynı satırda; aynı ms'de birden çok yol tek elmas). Üzerine gelince ipucu: yol adları + değer + eğri.
- Tıkla = oynatma kafası oraya; sürükle = anahtar(lar)ı zamanda taşı (tek Batch: removeKeyframe + setKeyframe, değer/eğri korunur; komut tek adımda yapılabiliyorsa yeni
  `moveKeyframe {id, path?, fromMs, toMs}` ekleyebilirsin — yalnız EKLE). Elmas seçiliyken Del = o anahtarları sil. Kamera anahtarları (id `camera`) cetvelin altında ince bir satırda.
- Denetçideki ◆ düğmeleri bu görevde YOK (G57-B).

### 5) Kombo / grup
- Çoklu seçim + sağ tık menüsü "Kombo yap" → `groupItems` (etiket sorulmaz: "Kombo N"); grup üyeleri çubuklarında aynı ince renkli alt çizgi; "Kombodan çıkar" → `ungroup`.
  Gruplu bir öğe taşınınca grup birlikte gider (tek Batch). (Paket olarak kaydetme BLL işidir — bu görevde YOK, menüde gösterme.)

### 6) Komutlar (gerekirse, yalnız EKLE) + belge
- `removeTrack {id}` (yalnız boş iz), `moveKeyframe` (yukarıda), gerekirse `trimItem` yerine mevcut komutların Batch'i yeterliyse yeni komut YAZMA. Her yeni komut: geri al/yinele,
  Batch, anlaşılır hata, `vfxcli commands`/MCP'de görünür. docs: PROJE_BICIMI §7, VFXCLI.md, MCP.md'ye yalnız ekle.

## Hedef değerler (sayıyla)
- Çizim: 4 iz × 15 öğe (60 öğe) + küçük resimler → OnPaint ≤ 16 ms (ortalama, 50 çizim; paralel yükte işaretle). Sürüklemede yalnız değişen bölge yeniden çizilir.
- Küçük resim şeritleri arka planda; UI iş parçacığı ≥ 50 ms bloklanmaz (bir medya eklenirken zaman çizgisi tepki verir).
- Kırpma doğruluğu: 30 fps projede kenarı bir kare sürüklemek kaynakta tam 1 kare (33/34 ms) değiştirir; yakalama açıkken kafaya 0 ms hatayla oturur.
- Medya ekle → klip zaman çizgisinde ≤ 1 sn (görsel/ses; video içe aktarma süresi hariç, ilerleme çubuğu görünür).
- Geri al: her hareket TEK Ctrl+Z ile tamamen geri gelir (çoklu taşıma, sol kırpma, elmas sürükleme, medya ekleme dahil).

## Testler (bitti sayılır)
- [ ] `tools\EngineSandbox\Program.G43.cs` (yeni komut yazdıysan): removeTrack (boş iz siler, dolu izde hata + bilerek-boz), moveKeyframe (değer/eğri korunur, çakışan ms'de hata), geri al/yinele.
- [ ] `tools\EditorUiSandbox\Program.G43.cs` (+ G43Tests.cs; gerçek fare yolu): 2 video + 1 görsel + 1 müzik + 1 yazı + 2 efektli projeyi KOMUTLA kur → zaman çizgisi her izi doğru
      satırda ve doğru x'te çizer (öğe sınırları ±1 px); sol kenar sürükle → inMs ve startMs doğru, sağ kenar yerinde; S → splitAt; Ctrl+tık + dikdörtgen seçim + çoklu taşıma tek Ctrl+Z;
      elmas sürükle → anahtar zamanı değişir, değer aynı; iz başlığı sürükle → moveTrack; Sessiz → setTrack; Explorer bırakma benzetimi (DragDrop FileDrop verisi) → klip eklenir.
      bilerek-boz: başka tür ize taşıma reddedilmeli; kaynağın dışına uzatma sınırda durmalı.
      `screen_g43_dark.png` / `screen_g43_light.png` (çok izli proje, bir klip seçili + tutamaklar + elmaslar görünür).
- [ ] Eski EditorUiSandbox ve TimelineView testleri değişmeden geçer (eski tek-video düzeni). check.ps1 çıkış 0.
- [ ] Uygulama açılıyor; eski bir proje açılınca zaman çizgisi bugünküyle aynı içeriği gösterir.

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, maddeler ✅/❌, check.ps1 özeti, `git status --short`, ölçümler (paralel yükte işaretli), sorunlar,
tahmin yürüttüğün noktalar, BM'den istekler, öğrenciye "Ne öğrendik?" (zaman ↔ piksel dönüşümü, kırpmada in/out ile start ilişkisi, neden sürüklerken komut gönderilmez, tek geri al adımı)
ve "Gerçek fareyle dene" listesi (iki video + görsel + müzik ekle, kes, kırp, taşı, kombo yap, elmas sürükle, her birinde Ctrl+Z).
```

---

## BM NOTLARI (worker'a gitmez)
- Başlatmadan önce: B4 (G42 + G57-A) commit edilmiş olsun (EditorForm, CommandRegistry, TimelineCommands B4'te değişti; temiz taban).
- İnceleme odakları: eski tek-video görünüm ve testler; sol kırpmada sağ kenarın yerinde kalması (in/start birlikte); çoklu taşıma tek geri al; 60 öğede çizim süresi; Explorer'dan bırakma gerçek uygulamada (sandbox benzetimi yetmez → öğrenci fareyle).
- Kasıtlı dışarıda: tuval tutamakları + katman denetçisi + ◆ denetçi (G57-B), geçişler (G53), paket kaydetme kısayolu (B10, BLL), dalgalı (ripple) silme, iz kilitleme/gizleme.
- G57-B'nin okuma listesi G43 bitince güncellenecek (K-041): yeni Timeline dosyaları + seçim modeli (çoklu seçim API'si).

---

## WORKER RAPORU

**Durum: G43 TAMAM.** Tek başıma çalıştım (G44 yoktu); hız ölçümleri "paralel yük" işaretsiz (ama başka süreçler açıktı: BM boş makinede yeniden ölçsün). `git commit` ATMADIM. 2026-11-05.

### Değişen / yeni dosyalar
**Engine (yalnız EKLE, eski davranış aynı):**
- `MyProject.Engine\Commands\TimelineCommands.cs` — yeni `RemoveTrack`, `MoveKeyframe`; yeni `public static class MediaFileKinds` (uzantıdan medya türü; "Medya ekle" ve sürükle-bırak aynı listeyi kullanır); `VideoExt/AudioExt/ImageExt` `private`→`internal` (davranış aynı).
- `MyProject.Engine\Commands\CommandRegistry.Timeline.cs` — `removeTrack`, `moveKeyframe` kayıtları (`vfxcli commands` ve MCP `list_commands`'ta kendiliğinden görünür; McpSandbox geçti).
- `MyProject.Video\MediaStrips.cs` — yalnız ekleme: `ProbeAudioDurationMs` (ses klibinin süresi).

**UI — `TimelineView` çok izli yeniden yazıldı, aynı sınıf `partial` dosyalara bölündü (public API korundu):**
- `Editor\Timeline\TimelineView.cs` (durum, API, geometri, seçim) · `.Layout.cs` (satırlar, isabet, başlık/elmas geometrisi, test API'leri) · `.Paint.cs` · `.Mouse.cs` (seç, taşı, kırp, dikdörtgen, elmas, iz sırası) · `.Actions.cs` (komutlar, klavye, menüler) · `.Drop.cs` · `.Strips.cs`
- yeni: `TimelineModel.cs` (ItemInfo/RowInfo/DiamondRef), `ClipStripCache.cs` (medya başına küçük resim + dalga formu önbelleği, arka plan), `MediaAdder.cs` (Medya ekle / bırakma → addMedia+addClip Batch'i)
- `Editor\EditorForm.cs` — yalnız: Medya ekle / Böl / Sığdır IconButton'ları, Explorer bırakma (`AddMediaFilesAsync`), S/Del/Ctrl+D form kısayolları, zaman çizgisi yüksekliği (RowHeight×11).

**Test + docs:** `tools\EngineSandbox\Program.G43.cs` (+Program.cs'e 1 satır), `tools\EditorUiSandbox\{Program.G43.cs, G43Tests.cs, G43Extras.cs}` (+Program.cs'e 1 satır), `docs\PROJE_BICIMI.md` §7, `docs\VFXCLI.md`, `docs\MCP.md` (yalnız ekleme).

### Maddeler
| # | Madde | Durum |
|---|---|---|
| 1 | Çok izli çizim: her iz bir satır, listenin SONU ekranda en üstte (kodda yorumlu); video klibi kendi küçük resimleriyle (in/out + hıza göre doğru kaynak karesi), görüntü klibi tek küçük resim tekrarı, hız rozeti `2×` / `~×`, klip başına dalga formu, sessiz/solo iz soluk, efekt çubukları eski çizim, yazı ilk 30 karakter; sol sütunda iz başlığı (tür simgesi + ad + id, Sessiz/Solo, boş izde Sil, sürükleyerek `moveTrack`, sağ tık "iz ekle") | ✅ |
| 2 | Medya ekleme: araç şeridinde Medya ekle (birincil değil), aynı türde boş EN ÜST iz (yoksa yeni iz), video = bugünkü içe aktarma (ilerleme + İptal), görsel/ses kopyasız, projede video yokken ilk video "Video aç" gibi, Explorer bırakma (satır + an + yakalama, ardışık dizme, desteklenmeyen tür → durum çubuğunda hata + uzantılar), TimelineDropData bırakması aynen | ✅ |
| 3 | Seç (tık / Ctrl+tık / boş yerde dikdörtgen), taşı (yalnız aynı türe iz değiştirme, çoklu + gruplu birlikte, binince kırmızı hayalet + ipucunda "en yakın boş yer", Shift'siz bırakınca oraya oturur), kenar tutamakları (klip baş/son, görüntü + yazı süre, efekt baş/son; kaynak/komşu sınırında durur, en kısa 1 kare), S / Böl, Del, Ctrl+D (klip/yazı/efekt), yakalama (kafa, kenarlar, işaret, 0; Alt = kapalı), Ctrl+tekerlek / Sığdır / + − | ✅ |
| 4 | Keyframe elmasları: seçili öğenin alt kenarında, aynı ms tek elmas, ipucu (yol + değer + eğri), tıkla = kafa, sürükle = `moveKeyframe`, Del = sil, kamera cetvelin altında ince satırda | ✅ |
| 5 | Kombo yap (`Kombo N`) / Kombodan çıkar, grup üyelerinde aynı renkli alt çizgi, gruplu taşıma tek Batch (paket kaydetme menüde YOK) | ✅ |
| 6 | `removeTrack`, `moveKeyframe` (geri al/yinele, Batch, anlaşılır hata, docs'a eklendi) | ✅ |

### Testler (hepsi ✅)
- EngineSandbox G43: removeTrack (boş siler, dolu izde hata = bilerek-boz, son efekt izi, geri al/yinele), moveKeyframe (değer/eğri korunur, çakışan ms'de hata = bilerek-boz, sıra + taban değer, kamera, geri al), MediaFileKinds, arayüzün Batch sıraları (baş kırp/uzat; **yanlış sıra komşuya biner → bilerek-boz**; medya ekle tek Batch; yanlış md kimliği Batch'i bütünüyle geri alır).
- EditorUiSandbox G43 (GERÇEK fare yolu = zaman çizgisi penceresine WM_MOUSEMOVE/LBUTTONDOWN/LBUTTONUP): 2 video + görsel + müzik + yazı + 2 efekt (+ keyframe'ler) KOMUTLA kurulur → her öğe doğru satırda/x'te (±1 px); sol kenar → inMs+startMs doğru, sağ kenar yerinde; ~1 kare sürükleme = kaynakta 33 ms; yakalama kafaya 0 ms; kaynak sonu/başı ve komşuda durur; S → splitAt (form kısayolu + Böl düğmesi + seçimsiz kafa altı); Del/Ctrl+D; Ctrl+tık + dikdörtgen + çoklu taşıma tek Ctrl+Z; kombo taşıma; elmas tıkla/sürükle/Del (+ kamera); iz başlığı sürükle → moveTrack; Sessiz/Solo/Sil; Explorer bırakma benzetimi (FileDrop) 68 ms; ikinci video içe aktarma; `.docx` bırakma reddi; v1'den yükseltilmiş proje eski düzende; yeni video eklenirken UI 3 ms; hız rozeti + soluk iz piksel kontrolü; Esc; +/−/Sığdır/Ctrl+A. Bilerek-boz'lar: ses klibini video izine bırakmak, hız anahtarlı klipte baş kırpma, elması başka anahtarın üstüne bırakmak, Shift'le oturtmama, dolu izi silme, .docx, seçimsiz Ctrl+D, kafa dışında S.
- Ekran görüntüleri: `%TEMP%\EditorUiSandbox\screen_g43_dark.png` / `screen_g43_light.png` (gerçek ekran; çok izli proje, cl_2 seçili + iki kenarda tutamak + 3 elmas; kamera elması üstte) ve ayrıca `g43_timeline_dark.png` / `g43_timeline_light.png` (denetimin kendi çizimi). Not: check.ps1 koşusunda ekran yakalama `PrintWindow`'a düştü (BİLGİ; kapıyı etkilemez); tek başına koşuda gerçek ekran görüntüsü alındı ve baktım.

### check.ps1
`SONUC: TUM KONTROLLER GECTI (13 sandbox)`, çıkış 0. EditorUiSandbox 607 (G43 dahil, 108 sn), EngineSandbox 474, TimelineSandbox 82 (**eski, DEĞİŞMEDEN geçti**), diğerleri geçti. Bilinen kırılgan testlerden (PresetUiSandbox 13e, G49 Kaydet/bağıl zaman) hiçbiri bu koşuda sahte KALDI vermedi.
Uygulama açılıyor: `MyProject.UI.exe` 6 sn açık kaldı, "Kullanıcı Girişi" penceresi geldi (kendi sürecimi kapattım; öğrencinin olası açık kopyasına dokunmadım). Eski proje açılışı: v1 → şema 2 belgesi zaman çizgisinde eski düzenle (efekt satırı üstte, altında şerit + ses bölümü, 8 küçük resim + 402 kova) görünüyor (EditorUiSandbox G43/10).

### `git status --short`
```
 M MyProject.Engine/Commands/CommandRegistry.Timeline.cs
 M MyProject.Engine/Commands/TimelineCommands.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/Timeline/TimelineView.cs
 M MyProject.Video/MediaStrips.cs
 M _PLANLAMA/SESSION_LOG.md        (benim değil; görev öncesinden vardı)
 M docs/MCP.md
 M docs/PROJE_BICIMI.md
 M docs/VFXCLI.md
 M tools/EditorUiSandbox/Program.cs
 M tools/EngineSandbox/Program.cs
?? MyProject.UI/Editor/Timeline/{ClipStripCache,MediaAdder,TimelineModel}.cs
?? MyProject.UI/Editor/Timeline/TimelineView.{Actions,Drop,Layout,Mouse,Paint,Strips}.cs
?? tools/EditorUiSandbox/{G43Extras,G43Tests,Program.G43}.cs
?? tools/EngineSandbox/Program.G43.cs
```

### Ölçümler (tek başıma; BM boş makinede VFX_PERF_STRICT=1 ile yeniden ölçsün)
- 4 iz × 15 öğe (61 öğe: görsel + ses + yazı + efekt + ana video) + küçük resimler + 3 seçili öğe (elmas/tutamak): ortalama tam `OnPaint` **2,4–2,6 ms** (50 çizim; hedef ≤ 16). Eski 50 efektli TimelineSandbox: 2,4 ms; şerit + dalga: 1,8 ms.
- Yeni (önbelleksiz) video eklenirken UI **3 ms**'de döndü (hedef < 50), şerit/dalga formu arka planda yüklendi (`StripsLoading`).
- Explorer bırakma → görsel + müzik klibi: 68 ms toplam (hedef ≤ 1 sn/dosya).
- Sürüklemede yalnız eski+yeni hayalet/rehber/dikdörtgen bölgesi geçersiz kılınır (`InvalidateDrag`) ve `OnPaint` kirli bölgenin dışındaki satırları atlar. (Bunu ölçmedim: yalnız kodla; sandbox'ta "kaç piksel yeniden çizildi" kontrolü yok.)

### Sorunlar / tahmin yürüttüğüm noktalar
1. **`SelectedItemId` yalnız tek EFEKT seçiliyken dolu** (klip/yazı seçiliyse ya da çoklu seçimde null). Efekt listesi ve parametre paneli efekt kimliği bekliyor; eski TimelineSandbox testi "video izine tıklama: seçim yok" bunu şart koşuyor. Tüm seçim için yeni `SelectedIds` (G57-B bunu kullansın), elmaslar için `SelectedKeyframes`. `SelectedItemChanged` seçim kümesi değişince tetiklenir.
2. **İz başlığı sütunu genişliği = `UiTheme.ButtonWidth` (110 px)**: eski test cetvelde x=120'de sürükleyip kafanın oraya gitmesini bekliyor (sütun 140 olunca KALDI verdi).
3. **Kırpmada kare ızgarası:** kenar sürüklemesi 1 kare (33,3 ms @30 fps) katlarına yuvarlanır (yalnız klip/yazı; efektte yok). Yakalama hedefine yapışınca yuvarlama yok → 0 ms.
4. **Baş kırpmada klibin keyframe'leri/klip efektleri KAYMAZ** (hepsi klibin başına göredir, motorun trimClip+moveClip anlamı); yani baş kırpınca içerik animasyonu kayar. Motoru değiştirmedim. **Hızı anahtarlı klipte baş kırpma yok** (hız integrali başa bağlı): sürükleme hiç başlamaz, durum çubuğunda açıklama; sağ kenar çalışır.
5. Kırpma/uzatma sırası: uzatırken önce `moveClip` sonra `trimClip`; kısaltırken önce `trimClip` (aksi halde ara durumda komşuya biner; EngineSandbox'ta bilerek-boz ile kanıtlı).
6. Yeni medyanın kimliği Batch içinde sayaçtan önceden bilinir (`md_` + sayaç + 1, çoğaltmada `cl_`); yanlışsa Batch tümden geri döner (test var).
7. Tek `moveClip`/`trimClip` komutunun 1 sn birleştirme anahtarı (CoalesceKey) arka arkaya iki hareketi TEK geri al adımına birleştirirdi; bu yüzden yeni hareketler hep `ExecuteBatch` (anahtarsız) → her hareket kendi adımı. Efektin eski `setItem/moveItem` yolu aynen (Send).
8. Ses klibini video izine (ya da tersine) bırakmak: hayalet kırmızı + imleç "yasak" + bırakınca **hiçbir şey olmaz** (yatay hareket de iptal; durum çubuğunda açıklama). "Yasak" yatay hareketi uygulamaz tercihi benim.
9. Kopyalama (Ctrl+D) klip için: medya/in-out/hız/ses/sönme/dönüşüm (taban değerler) kopyalanır; **keyframe, maske ve klip içi efektler kopyalanmaz**. Klip içi efektler (klibin kendi `effects`'i) zaman çizgisinde çubuk olarak görünmez (bu görevde yoktu).
10. Görsel boyutu `SkiaSharp` (SKCodec), ses süresi ffprobe (`ProbeAudioDurationMs`), video içe aktarma `MediaImporter` (hasAudio belgeye yazılır). Projede hiç video yokken görsel/ses eklemek mümkün (tuval varsayılan kalır); önizleme alanı yine "video yok" boş durumunu gösterir (EditorForm.UpdateButtons'a dokunmadım).
11. Zaman çizgisi varsayılan yüksekliği RowHeight×8 → ×11 (çok iz için); 800 px yüksek pencerede üst alan biraz küçülür, bölücüyle ayarlanır.
12. `Program.cs`'lere yalnız yeni adımı çağıran tek satır ekledim (hızlı yineleme için geçici eklediğim `G43_ONLY` dalını SİLDİM).
13. `ModifierOverride` (public, test kancası): Ctrl/Shift/Alt'ı gerçek klavye yerine verir; üretimde null.

### BM'den istekler
- Gerçek makinede (kilitsiz ekran, boş CPU) `VFX_PERF_STRICT=1 powershell … check.ps1`; ve öğrencinin **gerçek fareyle** sürükle-bırak, kenar tutamağı hissi, Explorer'dan dosya bırakma denemesi (sandbox yalnız pencere mesajı/DragDrop verisi benzetimi).
- G57-B okuma listesi: yeni `Timeline\*.cs` dosyaları; çoklu seçim API'si = `SelectedIds` / `SelectByIds`, elmas = `SelectedKeyframes`; `SelectedItemId` yalnız efekt.
- Karar: klip içi efektler (klibin kendi `effects`'i) zaman çizgisinde görünmeli mi (sonraki dalga)? Baş kırpmada keyframe kayması istenir mi (motor tarafı, `trimClip`'e `shiftKeyframes` gibi)?

### Öğrenciye: Ne öğrendik?
- **Zaman ↔ piksel:** `x = ContentLeft + (ms − ScrollMs) · pxPerSn / 1000`; tersi `ms = ScrollMs + (x − ContentLeft) · 1000 / pxPerSn`. Hepsi iki küçük fonksiyonda (`XAtMs`, `MsAtX`); çubuğun genişliği = süre × pxPerSn / 1000. Yakınlaştırınca yalnız `pxPerSn` değişir; fare altındaki anı sabit tutmak için kaydırma yeniden hesaplanır.
- **Kırpmada in/out ile start ilişkisi:** klip = kaynağın `[inMs, outMs)` parçası, zaman çizgisinde `startMs`'ten başlar. Sağ kenarı çekmek yalnız `outMs`'i değiştirir. Sol kenarı çekmek için `inMs` kadar kaynak atlanır VE klip aynı kadar sağa başlar (`startMs` artar): böylece sağ kenar ekranda YERİNDE kalır. Hız 2 ise zaman çizgisinde 1 ms = kaynakta 2 ms (hız integrali).
- **Neden sürüklerken komut gönderilmez:** her komut belgeyi değiştirir, geri al geçmişine adım ekler ve önizlemeyi yeniden çizer. Fare hareketinin her pikseli için bunu yapsak yüzlerce adım olur ve Ctrl+Z "sürüklemeyi" tek hareket olarak geri alamaz. Sürüklerken yalnız kesik çizgili hayalet çizilir; fare bırakılınca TEK komut ya da TEK Batch gider.
- **Tek geri al adımı:** Batch = "ya hepsi ya hiçbiri" + tek geri al adımı. Baş kırpma (trimClip + moveClip), çoklu taşıma, medya ekleme (addMedia + addClip) böyle: Ctrl+Z hepsini birden geri getirir; biri başarısız olursa hiçbiri uygulanmaz.

### Gerçek fareyle dene (her birinde Ctrl+Z)
1. Araç şeridinde **+ (Medya ekle)** ile ikinci bir video, bir görsel (png/jpg) ve bir müzik (mp3/wav) ekle → ilk kafa konumuna, dolu ise yeni izlere yerleşir. Ctrl+Z: hepsi tek adımda gider.
2. Explorer'dan aynı dosyaları zaman çizgisine **sürükle-bırak** (birden çok dosya art arda dizilir); bir `.docx` bırak → durum çubuğunda desteklenen uzantılar.
3. Oynatma kafasını bir klibin üstüne getir, **S** (ya da ✂ Böl) → ikiye bölünür.
4. Klibin **sol/sağ kenarına** git (imleç ↔, kenarlarda mavi tutamak) ve çek: baş/son kırpılır; kaynağın başında/sonunda durduğunu gör. Alt tuşuyla yakalamayı kapat/aç.
5. Klibi **sürükle**: yatay taşı; başka video izine at; ses klibini video izine bırakmayı dene (imleç "yasak"); başka klibin üstüne bırak (kırmızı hayalet, bırakınca en yakın boş yere oturur; Shift basılıyken reddedilir).
6. **Ctrl+tık** ya da boş yerden **dikdörtgen** ile birkaç öğe seç, birini sürükle (hepsi birlikte gider); sağ tık → **Kombo yap**, birini taşı (grup birlikte), **Kombodan çıkar**.
7. Seçili klibin alt kenarındaki **◆ elmasları**: üstüne gel (ipucu), tıkla (kafa oraya), sürükle (anahtar zamanda kayar, değer aynı), **Del** (anahtar silinir, klip kalır). Kamera anahtarları cetvelin altında ince satırda.
8. İz başlığında **Sessiz / Solo**; başlığı yukarı-aşağı sürükleyip izin sırasını değiştir; boş izde **Sil**; başlıkta sağ tık → iz ekle. **Ctrl+D** (kopyala), **Del** (sil), **Ctrl+tekerlek** / **Sığdır** / **+ −** (yakınlaştır).

---

## BAŞMÜHENDİS İNCELEMESİ
_(2026-11-05, BM)_
- BM strict (`VFX_PERF_STRICT=1`, tek başına): **13 sandbox GEÇTİ, EXIT 0.** Eski TimelineSandbox değişmeden geçti.
- screen_g43_dark.png: çok izli düzen doğru (2 video izi, görsel, müzik, yazı, 2 efekt satırı, kamera elması, seçili klipte tutamak + elmaslar).
- Gözlemler (öğrenci fare testinden sonra karar): (1) **"Medya ekle" araç şeridinde yalnız "+" simgesi** — C31 dersi (öğrenci stil kartlarını bulamadı): yazılı düğme olmalı. (2) Baş kırpmada klibin keyframe'leri içerikle birlikte kaymıyor (rapor madde 4) → kullanıcı açısından animasyon "kayar"; motor tarafında `trimClip` baş kırpmada anahtarları kaydırma seçeneği (splitAt'teki gibi sınır değeri korunarak). (3) Klip içi efektler zaman çizgisinde görünmüyor → G57-B ile birlikte. (4) İz adları medya dosya adından (karma adlarda okunmuyor) — rötuş.
- Kabul: SelectedItemId yalnız efekt + yeni `SelectedIds` (G57-B okuma listesine), kırpmada kare ızgarası, her hareketin ayrı Batch adımı.

---

## G43-b DÜZELTME TURU (öğrencinin fare denemesi, 2026-11-05) — worker'a SendMessage ile gider
Öğrencinin sözleri: "Yukarıda değil, oynatıcının altında play tuşları var ya, ses butonu falan orada olmalı; + işareti çok belirsiz, 'Medya ekle' olsun, silme tuşu da ekle…
Kısayollar da olmalı, mantıklı şekilde (silme, kırpma, kesme); kullanıcı isterse değiştirebilmeli. Müzik en alt katmanda olmalı. Elmas dedin, bulamadım; keyframe nerede?"
1. **Düzenleme şeridi oynatıcının ALTINA (zaman çizgisinin hemen üstü, TransportBar ile aynı satır ya da hemen altı):** yazılı düğmeler (simge + metin, IconButton/RoundButton kit):
   **Medya ekle** · **Böl** · **Sil** · **Sığdır** · **Ses** (G42 panelini aç/kapat — üst çubuktan buraya TAŞI) · **Kısayollar…**. Üst çubuktaki +, ✂, 🔍, ses simgeleri kalkar
   (EditorForm'da yalnız yerleşim; AudioMixerPanel'in içine dokunma). Birincil düğme sayısı artmaz. Düğme ipucunda kısayol yazar.
2. **Sil:** seçili öğe(ler)i sil (Del ile aynı). **Dalgalı sil** (Shift+Del): sil ve aynı izde sağdaki öğeleri boşluk kadar sola kaydır (tek Batch).
   **Sesi ayır** (sağ tık menüsü, video klibinde): aynı medya + in/out + hız ile bir ses klibi yeni/boş ses izine (aynı startMs), video klibinin `volume` 0 (tek Batch).
3. **Müzik en altta:** ekranda iz sırası = önce görsel izler (yazı, efekt, video; çizim sırası korunur, listenin sonu üstte), sonra ayırıcı çizgi, en altta SES izleri
   (ses izleri görüntüye girmediği için yalnız ekrandaki yer değişir, belgedeki sıra değil). Yeni ses izi hep en altta görünür. İz başlığı sürüklemesi ses izini yalnız ses bölümünde taşır.
4. **Kısayollar (varsayılanlar, yaygın editörlere yakın) + kullanıcı değiştirebilir:**
   Boşluk oynat/durdur · S ve Ctrl+B böl · Del sil · Shift+Del dalgalı sil · Q baştan kafaya kadar kırp · W kafadan sona kadar kırp · Ctrl+D kopyala · Ctrl+Z / Ctrl+Y ·
   Ctrl+A tümünü seç · Esc seçimi bırak · ← / → bir kare · Shift+← / → bir saniye · Home / End baş/son · M işaret ekle · Ctrl+G kombo yap · Ctrl+Shift+G kombodan çıkar ·
   Ctrl+I medya ekle · + / − yakınlaştır · Shift+Z sığdır · Alt (basılıyken) yakalamayı kapat.
   Kısayol tablosu tek yerde (`ShortcutMap`: eylem kimliği → tuş), kullanıcı değişikliği `%APPDATA%\VideoEfektEditoru\shortcuts.json` (schemaVersion; yalnız varsayılandan farklılar)
   — DB değil, kişisel ayar. "Kısayollar…" diyaloğu (kit + UiTheme): eylem listesi, tuşa basarak atama, çakışmada uyarı ("Ctrl+B zaten 'Böl' için; değiştirilsin mi?"),
   "Varsayılana dön". Metin kutusu odaktayken tek harf kısayolları çalışmaz.
5. **Keyframe görünürlüğü:** anahtarı olan HER öğenin çubuğunda elmaslar soluk görünür (seçiliyken tam renk, bugünkü gibi düzenlenir). Seçili öğede anahtar yoksa çubuğun
   altında bir kez ince ipucu: "Keyframe yok — denetçideki ◆ ile eklenecek (yakında)". (Denetçide ◆ ekleme G57-B'de.)
6. **Baş kırpmada animasyon içerikle kalsın:** sol kenar kırpılınca klibin keyframe'leri ve klip içi efektleri kaynak içeriğe göre yerinde kalır (yerel zamanları −Δ kayar;
   0'ın soluna düşen anahtarlar splitAt kuralıyla sınırda tek anahtara indirgenir: sınırdaki değer korunur). Motor: `trimClip`'e isteğe bağlı `keepContentAnimation: true`
   (varsayılan false = eski davranış, eski testler aynı); arayüz true gönderir. Uzatmada (sola açma) anahtarlar +Δ kayar.
7. **İz adları okunur:** iz başlığında dosya adı yerine "Video 1 / Video 2 / Müzik 1 / Yazı 1 / Efektler" (türe göre sıra numarası) + altında küçük gri dosya adı (kısaltılmış);
   ipucunda tam ad ve iz kimliği.
Testler: EditorUiSandbox'a G43-b grubu (gerçek fare yolu: şerit düğmeleri, Sil/dalgalı sil, Sesi ayır, ses izi en altta, kısayol değiştirip yeni tuşla Böl + json'a yazıldı +
çakışma uyarısı, soluk elmaslar, baş kırpmada anahtar içerikle kaldı; bilerek-boz: keepContentAnimation false iken eski davranış), EngineSandbox (trimClip keepContentAnimation,
dalgalı silme Batch'i, Sesi ayır Batch'i). Yeni ekran görüntüleri `screen_g43b_dark/light.png`. check.ps1 çıkış 0. Rapor: "WORKER RAPORU" altına "### G43-b" ekle. Commit yok.

