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

### G43-b
**Durum: G43-b TAMAM (7/7 madde).** G43'ü devralan ikinci worker (Sonnet), 2026-11-06. `git commit` ATMADIM. Aynı anda G55 güvenlik worker'ı çalışıyordu (kendi dosyaları; ona dokunmadım). `check.ps1` G55'in SecuritySandbox'ı dahil **14 sandbox GEÇTİ, çıkış 0** (EditorUiSandbox 713 kontrol, EngineSandbox 498, TimelineSandbox 82 — eski, DEĞİŞMEDEN geçti).

**Değişen / yeni dosyalar (yalnız G43 sahipliği):**
- Engine: `MyProject.Engine\Commands\TimelineCommands.cs` (`TrimClip` + `ShiftClipAnimation`: `keepContentAnimation`), `CommandRegistry.Timeline.cs` (şema alanı + `BoolSchema`). Varsayılan `false` = eski davranış.
- UI YENİ: `Editor\ShortcutMap.cs` (kısayol tablosu + `shortcuts.json`), `Editor\ShortcutsDialog.cs` ("Kısayollar…" penceresi), `Editor\EditStripButton.cs` (şerit düğmesi), `Editor\Timeline\TimelineView.Shortcuts.cs` (kısayol eylemleri, dalgalı sil, Q/W, sesi ayır).
- UI DEĞİŞTİ: `EditorForm.cs` (şerit oynatıcının altında, `ProcessCmdKey` artık tablodan, üst çubuktan simge-düğmeler kalktı), `Timeline\TimelineView.{cs,Layout,Paint,Mouse,Actions}.cs` (ses bölümü, iz adları, soluk elmas + ipucu, `ResizeCommands` ayrıştırması, kısayol bağlama, sağ tık menüsü).
- Test/docs: `tools\EngineSandbox\Program.G43b.cs` (+Program.cs'e 1 satır), `tools\EditorUiSandbox\G43bTests.cs` (+Program.G43.cs'e `G43bAll(p)`, Program.cs'e 2 satır: `ShortcutMap.SettingsPathOverride` test klasörüne + eski dosyayı sil; eski G43 testlerinden 3 kontrol yeni sıraya göre güncellendi), `docs\{PROJE_BICIMI,VFXCLI,MCP}.md` (yalnız ekleme).

| # | Madde | Durum |
|---|---|---|
| 1 | Düzenleme şeridi oynatıcının HEMEN ALTINDA (TransportBar'ın altı, zaman çizgisinin üstü), yazılı düğmeler: **Medya ekle · Böl · Sil · Sığdır · Ses · Kısayollar…**; üst çubukta +, ✂, 🔍, ses simgesi yok; hepsi ikincil (birincil sayısı artmadı); ipuçlarında kısayol yazıyor ("Böl (S, Ctrl+B)"). Ses düğmesi panel açıkken vurgu çerçevesi (`EditStripButton.Checked`; AudioMixerPanel'e dokunulmadı) | ✅ |
| 2 | **Sil** düğmesi + Del; **Dalgalı sil** Shift+Del / sağ tık (sil + aynı izdeki sağdakileri boşluk kadar sola kaydır, tek Batch); **Sesi ayır** sağ tık (video klibinde): aynı medya/in-out/hız/startMs/ses düzeyi ile ses klibi — aralıkta boş ses izi yoksa Batch içinde `addTrack audio` — ve video klibinin `volume` 0'ı, tek Batch | ✅ |
| 3 | Ses izleri ekranda EN ALTTA, görüntü izlerinden "SES İZLERİ" bandı + vurgu çizgisiyle ayrı; yeni ses izi hep en altta (ses bölümü belge sırasıyla); başlık sürüklemesi izi yalnız KENDİ bölümünde taşır (belge sırası değişmez, yalnız ekran) | ✅ |
| 4 | `ShortcutMap` (eylem kimliği → tuş, tek yerde; 24 eylem; varsayılanlar istenen listeyle aynı), kullanıcı değişikliği `%APPDATA%\VideoEfektEditoru\shortcuts.json` (`schemaVersion`; yalnız varsayılandan farklılar; fark yoksa dosya silinir; bozuk dosya uygulamayı düşürmez → varsayılan + durum çubuğunda uyarı). "Kısayollar…" diyaloğu (kit + UiTheme): liste, Değiştir → tuşa bas, çakışmada "X zaten 'Böl' için; değiştirilsin mi?" (Değiştir/Vazgeç), sabit tuşlar (Ctrl+S/O/E, Tab, Enter…) reddedilir, "Varsayılana dön". Q/W = baştan/sondan kafaya kadar kırp. Yazı kutusu odaktayken tek tuşlar çalışmaz (Ctrl+Z/Y eskisi gibi her zaman çalışır) | ✅ |
| 5 | Anahtarı olan HER öğede soluk elmas (seçiliyken tam renk, düzenleme yalnız seçili öğede); tek seçili anahtarsız öğenin altında "Keyframe yok — denetçideki ◆ ile eklenecek (yakında)" ipucu | ✅ |
| 6 | Baş kırpmada animasyon içerikle kalır: `trimClip keepContentAnimation:true` (arayüz hep gönderir). Klip anahtarları −Δ kayar, 0'ın soluna düşenler `splitAt` kuralıyla sınırda tek anahtara iner (sınır değeri + taban değer korunur); klip içi efektler: tümüyle kırpılan silinir, sınırı aşanın kalanı 0'dan başlar (kimlik korunur), sağdakiler kayar; sola uzatmada +Δ. Hız ≠ 1'de Δ = Δkaynak/hız. Hızı anahtarlı klipte hata | ✅ |
| 7 | İz adları "Video 1 / Video 2 / Müzik 1 / Yazı 1 / Efektler" (türe göre belge sırası; birden çok efekt izinde "Efektler 2"), altında küçük gri dosya adı (kısaltılır; yazı izinde metnin başı), ipucunda okunur ad + tam dosya adı + iz kimliği | ✅ |

**Testler:** EngineSandbox "G43-b" 4 grup (keepContentAnimation: eski davranış bilerek-boz, anahtar sınırı, uzatma, hız 2, hız anahtarlı = hata, yanlış tür; klip içi efektler; dalgalı sil Batch + yanlış sıra bilerek-boz; sesi ayır Batch). EditorUiSandbox "G43b/1–9" (GERÇEK fare yolu: şerit düğmeleri `G42Click` = WM_LBUTTON, zaman çizgisinde pencere mesajı; tuşlar `ProcessCmdKey`): şerit konumu/yazı/ipucu, Sil + Del + Shift+Del + çoklu + efekt, Sesi ayır (yeni iz, tek geri al, görsel klipte red), ses en altta + ses izi sürükleme + "görüntü bölümüne geçemez" bilerek-boz'ları, kısayol: varsayılanlar, Ctrl+B, Q/W, diyalogla X atama + json içeriği + yeni tuşla Böl + eski tuş bölmez, çakışma uyarısı (Vazgeç/Evet), sabit tuş reddi, Varsayılana dön (dosya silinir), dosyadan yükleme, bozuk json, yazı kutusu odakta S bölmez, Ctrl+G/Ctrl+Shift+G/Esc; soluk elmas piksel kontrolü + ipucu (seçimsiz/çoklu bilerek-boz), baş kırpmada anahtar içerikle kalır (tek geri al; bayraksız eski yol bilerek-boz; sola uzatma), iz adları.
**Ekran görüntüleri:** `%TEMP%\EditorUiSandbox\screen_g43b_dark.png` / `screen_g43b_light.png` (gerçek pencere: şerit, ses bölümü, soluk elmaslar; bu koşuda CopyFromScreen yerine PrintWindow'a düştü ama içerik doğru, baktım) + `g43b_timeline_*.png` + `g43b_shortcuts_*.png` (Kısayollar penceresi).
**Ölçümler (paralel yükte — G55 ve başka süreçler açıktı; BM boş makinede yeniden ölçsün):** 61 öğe tam `OnPaint` 2,7 ms (hedef ≤ 16); şerit+dalga 2,0 ms. Uygulama açıldı (`MyProject.UI.exe` 6 sn açık kaldı, "Kullanıcı Girişi"; kendi sürecimi kapattım). Eski EditorUiSandbox ilk koşuda 2 sahte KALDI verdi (ModernSlider Ctrl+tekerlek ve G42 ekran görüntüsü; ekran/pencere durumuna bağlı) — ikinci ve check.ps1 koşusunda geçti.

**`git status --short` (benim dosyalarım; BLL/DAL/Helpers/Database/Login… satırları G55'in):**
```
 M MyProject.Engine/Commands/{CommandRegistry.Timeline,TimelineCommands}.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/Timeline/TimelineView.cs  (+ .Layout/.Paint/.Mouse/.Actions: G43'ten beri '??')
?? MyProject.UI/Editor/{ShortcutMap,ShortcutsDialog,EditStripButton}.cs
?? MyProject.UI/Editor/Timeline/TimelineView.Shortcuts.cs
?? tools/EditorUiSandbox/G43bTests.cs   ?? tools/EngineSandbox/Program.G43b.cs
 M tools/EditorUiSandbox/{Program,Program.G43}.cs   M tools/EngineSandbox/Program.cs
 M docs/{MCP,PROJE_BICIMI,VFXCLI}.md
```

**Sorunlar / tahmin yürüttüğüm noktalar:**
1. **Kısayol tablosu:** Boşluk/←/→/Shift+←→/Home/End/Ctrl+Z/Y da tabloda (istendiği gibi). Shift+←/→ artık **1 saniye** (eskiden TransportBar'da 10 kare; TransportBar.HandleKey'e dokunmadım, form tabloyu ÖNCE çözer). J/K/L/F oynatıcının sabit tuşu olarak kaldı (tabloda yok). Ctrl+S/O/E/Shift+S de sabit.
2. Bir eylemin tuşunu değiştirmek o eylemin TÜM eski tuşlarını siler (Böl: S + Ctrl+B → tek yeni tuş). "Varsayılana dön" yalnız hepsini sıfırlar (eylem başına sıfırlama motorda `Reset(id)` olarak var, diyalogda düğmesi yok).
3. Dalgalı silmede kayan miktar = silinenin, öğenin başından ÖNCEKİ kısmı (üst üste binen efektlerde birleşim bir kez sayılır). Kombo üyeleri tek tek kayar (grup olarak değil).
4. Sesi ayır: hızı ya da ses düzeyi anahtarlı klipte anlaşılır hatayla reddedilir; ayrılan ses klibine klibin kendi ses düzeyi/hız/sönme kopyalanır, keyframe/efekt kopyalanmaz.
5. Baş kırpmada UI'nin hesapladığı `startMs` ile motorun `Δkaynak/hız` yuvarlaması hız ≠ 1'de en çok ±1 ms ayrışabilir (hız 1'de birebir). Görüntü klibi ve yazı için `keepContentAnimation` yok (inMs yok; anahtarlar yerinde kalır — eski davranış).
6. Ses izi satırı 36 → 52 px (başlıkta ad + dosya adı + Sessiz/Solo sığsın). Ses izleri ekranda belge sırasıyla (yeni iz en altta) — görüntü izlerinin tersi; ikisini farklı yaptım çünkü "yeni ses izi en altta" isteniyordu.
7. İpucu "Keyframe yok…" çubuğun altına tüm satırlardan sonra çizilir (altındaki satırın üstüne biner, geçici). Tek seçimde ve sürükleme yokken görünür.
8. `ShortcutMap.SettingsPathOverride` test kancası: sandbox gerçek `%APPDATA%` dosyasına dokunmaz.

**BM'den istekler:** (a) boş makinede `VFX_PERF_STRICT=1 check.ps1`; (b) öğrenci gerçek fareyle şerit düğmelerini, Kısayollar penceresini (tuş yakalama), Sesi ayır'ı denesin; (c) karar: kombo üyeleri dalgalı silmede grup olarak kaysın mı; eylem başına "Varsayılana dön" düğmesi gerekir mi.

**Gerçek fareyle dene (her birinde Ctrl+Z):**
1. Oynatıcının altındaki şeritte **Medya ekle / Böl / Sil / Sığdır / Ses / Kısayollar…** düğmelerinin yazılı olduğunu gör; üzerine gelince ipucunda kısayol yazar. **Ses** panelin açıkken çerçeveli görünür.
2. Bir klip seç → **Sil** (ya da Del). Ctrl+Z. Aynı izde iki klip varken soldakini seç → **Shift+Del**: sağdaki sola kayar. Ctrl+Z.
3. Videoya sağ tık → **Sesi ayır**: altta yeni ses izinde ses klibi belirir, video sessizleşir. Ctrl+Z.
4. Müzik izleri en altta ("SES İZLERİ" bandının altında); yeni ses izi ekle → en alta gelir; başlığı sürükle (yalnız ses bölümünde taşınır).
5. **Kısayollar…** → Böl'ün **Değiştir**'ine bas, X'e bas → artık X böler. Sil'e X vermeyi dene → çakışma uyarısı. **Varsayılana dön**.
6. Kafayı klibin ortasına getir: **Q** (baştan kırp), **W** (sondan kırp). Ctrl+Z.
7. Keyframe'li klibin sol kenarını sağa çek: anahtarlar ◆ içerikle birlikte kalır (animasyon kaymaz). Seçili olmayan keyframe'li öğelerde soluk ◆'ler; anahtarsız bir klibi seçince altında "Keyframe yok" ipucu.
8. İz başlıklarında "Video 1 / Müzik 1 / Yazı 1" + altında dosya adı; başlığın üstüne gelince tam ad + iz kimliği.

**Ne öğrendik?**
- **Keyframe zamanı öğeye göre yereldir:** klibin anahtarı "klibin başından kaç ms". Başı kırpınca klip başlangıcı Δ ms sağa gider; anahtarlar aynı kalsaydı içerikten Δ ms "geç" kalırdı. Bu yüzden yerel zamanları Δ kadar geri çekeriz (`t_yeni = t_eski − Δ`). 0'ın soluna düşen anahtarları atmak yerine sınırdaki değeri (o andaki değer) yeni ilk anahtar yaparız: animasyon klibin başında yarım kalmasın.
- **Kaynak zamanı ↔ zaman çizgisi zamanı:** hız 2 ise kaynakta 2000 ms atlamak zaman çizgisinde yalnız 1000 ms yer kaplar: Δ = Δkaynak / hız.
- **Ekran sırası ≠ belge sırası:** belgede iz listesi çizim sırasıdır; ama ses izleri görüntüye girmez, o yüzden sadece ekranda altta gösteririz. "Gösterim" ile "veri" ayrı tutulunca belge biçimi değişmez.
- **Kısayol tablosu tek yerde:** eylem adı → tuş sözlüğü; kod "S'ye basıldı mı?" yerine "tuş hangi eylem?" diye sorar. Böylece kullanıcı tuşu değiştirince kodun hiçbir yeri değişmez. Ayar kullanıcıya özel olduğu için veritabanına değil `%APPDATA%` altındaki json dosyasına yazılır ve yalnız varsayılandan farklılar kaydedilir.

### G43-c
**Durum: G43-c TAMAM (8/8 madde).** G43-b'yi yapan oturum devam etti, 2026-11-08 gece. `git commit` ATMADIM. Aynı klasörde G44 çalışıyordu (ortak kural uygulandı: Compositor/ProjectModel/ProjectDocument.Json'a yalnız iz `locked`/`hidden` ekledim; G44'ün "Yazı" düğmesi araç yuvasında "Medya"nın sağında duruyor, kendisi koymuş). `check.ps1` ilk koşuda RenderSandbox / TimelineSandbox / VideoSandbox KALDI verdi: Timeline = beklenen 140 px başlık testi (aşağıda), Render + Video = paralel koşu sahte KALDI'sı (RenderSandbox `cache\*.mp4` bulunamadı, VideoSandbox iptal-ffmpeg kontrolü; G44 de aynı %TEMP% klasörlerini kullanıyor). Üçü TEK BAŞINA yeniden koşuldu ve geçti (Timeline 82, Render 445, Video). Öteki 11 sandbox (EditorUi 819+ dahil, Engine 520, Security…) ilk koşuda geçti; son derlemeden sonra tam check.ps1'i yeniden koşmadım (yalnız bu üçü) — BM boş makinede koşsun.

**Dosyalar:** Engine: `Commands\TrackLock.cs` (YENİ; kilit denetimi tek yerde, `EditorSession.RunOne` çağırır), `EngineError.cs` (`TRACK_LOCKED`), `ProjectDocument.cs` (Track.Locked/Hidden), `ProjectDocument.Json.cs` (okuma/yazma, yalnız true iken), `TimelineCommands.cs` + `CommandRegistry.Timeline.cs` (`setTrack locked/hidden`), `Render\Compositor.cs` (gizli izi atla + IsSimple'da gizli → basit değil). UI YENİ: `Timeline\TimelineView.{Tools,Clipboard,Nav,Menus}.cs`. UI DEĞİŞTİ: `EditorForm.cs`, `TransportBar.cs` (public `ToolSlot` / `AudioSlot`), `EditStripButton.cs` (simge+metin+bölünmüş düğme), `ShortcutMap.cs` (+9 eylem, `WheelMode`), `ShortcutsDialog.cs` (tekerlek modu), `ThinScrollBar.cs` (tutamak kalınlığı), `UiTheme.cs` (belirteçler), `UserSettings.cs` (LoadValue/SaveValue), TimelineView.{cs,Layout,Paint,Mouse,Actions,Shortcuts}. Test: `tools\EngineSandbox\Program.G43c.cs`, `tools\RenderSandbox\Program.G43c.cs`, `tools\EditorUiSandbox\G43cTests.cs` (+`G43_ONLY=1` hızlı yineleme dalı Program.cs'te; G43b testindeki şerit kontrolleri yeni yerleşime göre yazıldı), `tools\TimelineSandbox\Program.cs` (1 sayı: başlık 140 px olunca x=120 artık başlığın içinde → 160). docs: PROJE_BICIMI, VFXCLI, MCP (yalnız ekleme).

| # | Madde | Durum |
|---|---|---|
| 1 | Ayrı şerit kalktı, önizleme eski yüksekliğinde (orta bölgede yalnız önizleme + oynatma çubuğu). Araçlar oynatma satırında (`TransportBar.ToolSlot`): ⏮▶⏭ \| Böl ▾ · Sil ▾ · ◆ Keyframe · ◀◆ · ◆▶ · Medya (+) · (G44 Yazı) … Ses \| 🔊 ━━ \| ⛶. Simge + metin, kademeli: yer varsa hepsi, azalınca önce Ses/Medya, en sonunda yalnız simge (< 1100 px pencerede hep simge); ipucu kalır. Sığdır + Kısayollar yakınlaştırma çubuğuna taşındı. Birincil düğme artmadı | ✅ |
| 2 | **Böl ▾** (gövde = Böl, ok = menü): Böl (S) · Solu sil (Q) · Sağı sil (W) · Tüm izlerde böl (Shift+S; klip + yazı, kilitli iz atlanır). **Sil ▾**: Sil · Dalgalı sil · Boşluğu kapat (kafadaki boşluk, seçili/en üst izde). Menüde kısayol sağda yazar. Hepsi tek Batch | ✅ |
| 3 | **◆ Keyframe**: kafada anahtar varsa kaldır, yoksa ekle (görüntü/yazı → 5 dönüşüm yolu, ses → volume, efekt → intensity; değer = o andaki değer). Durum: ◇ boş / ◆ dolu+vurgu / gri + ipucu nedenini söyler. ◀◆ ◆▶. Kısayol K, Alt+←/→. İpucu: "Değeri değiştirmek: denetçi, yakında (G57-B)" (KODDA KONTROL ETTİM: ItemInspector'da keyframe güncelleme yok) | ✅ |
| 4 | Fareyle gezinme: tekerlek = yatay (adım görünür sürenin %10'u), Shift = dikey, Ctrl = yakınlaştır (fare altı sabit), Alt = iz yüksekliği, WM_MOUSEHWHEEL = yatay, `wheelMode` (shortcuts.json; Kısayollar penceresinde seçim, diyalogda "Fare tekerleği" satırı); orta tuşla her yöne kaydır; boşluğa tıkla = kafa oraya + seçim bırak; **alt satırda** `[Yakala][−]━●━[+][Sığdır][Kısayollar]` yakınlaştırma çubuğu (kaydırıcı logaritmik; Yakala durumu settings.json'da, Alt geçici ters); kaydırma çubukları 16 px, tutamak 10 / hover 14; sürüklerken kenara 24 px kala otomatik kaydırma (hayalet fareyi izler); iz başlığının alt kenarından yükseklik sürükleme (28–120, çift tık = varsayılan, türe göre, settings.json) | ✅ |
| 5 | Ctrl+X / C / V: uygulama içi pano, kafaya yapıştırır, göreli zaman korunur, kendi izine (yoksa yeni iz), çakışmada en yakın boş yer, TAM kopya (keyframe + maske + klip efekti; Ctrl+D'den farkı ipucunda), tek Batch | ✅ |
| 6 | İz kilidi 🔒 / gizle 👁 başlıkta (Sessiz/Solo'nun yanında; alçak yazı/efekt satırlarında sağ üstte). Motor: `setTrack locked/hidden`, yalnız true iken JSON'a yazılır (eski proje bayt aynı), kilitli izde değiştiren HER komut `TRACK_LOCKED` (Batch'te hepsi geri döner), Compositor gizli izi atlar (G44'ün yazı çizimi aynı döngüde → gizli yazı izi de atlanır). Kilitli iz çizgili soluk desen, gizli iz soluk örtü; kilitli öğe seçilir ama taşınamaz/kırpılamaz/silinemez/bölünemez | ✅ |
| 7 | Sağ tık menüleri: klip (Kes/Kopyala/Yapıştır · Böl/Solu sil/Sağı sil · Sil/Dalgalı sil · Keyframe · Hız ▸ 0,5/1/1,5/2× · Sesi ayır · Sessize al · Çoğalt · Kombo yap/çıkar · Kafaya taşı), boş alan (Yapıştır · Boşluğu kapat · İz ekle ▸), iz başlığı (Kilitle · Gizle · Sessiz · Solo · İz ekle ▸ · Bu boş izi sil). Kısayollar sağda, menü tema renginde | ✅ |
| 8 | Güzelleştirme: başlık 140 px; simge sütunu hizalı (▶ ♪ T fx); ara cetvel çentikleri (yakınlaştıkça sıklaşır); kafa tutamağı 12 px; üstündeki klip 1 px açık, seçili 2 px vurgu kenarlık; boş efekt izi ipucu MutedText; uzun durum mesajı tek satır + "…" (tamamı ipucunda, `StatusFullText`). Klip etiketi zaten genişliğe kırpılıyordu (EndEllipsis) | ✅ |

**Kendi kararım:** (1) Araç metinleri kademeli gizlenir; 1280 px varsayılan pencerede orta bölge ~635 px olduğu için orada çoğunlukla yalnız simge + ipucu görünür (metin geniş pencerede). (2) Hız ▸ yalnız seçili video/ses kliplerinde; hızı anahtarlı klipte motor hata verir. (3) Sessize al: eski düzey bellekte (oturum içi) hatırlanır, yoksa 1. (4) Yazı bölme (Tüm izlerde böl): motorda yazı splitAt yok → süre kısaltma + kalan kısım için `addText` (tek Batch). (5) Yapıştırmada klip efektinin kendi maskesi kopyalanmaz (öğe/klip maskesi kopyalanır). (6) İz yüksekliği yalnız video/ses/yazı; efekt satırı sabit. (7) `Ctrl+C` panosu uygulama içi, süreç kapanınca kaybolur. (8) Gizleme yalnız görüntü izlerinde (video/yazı/efekt). (9) Zaman çizgisi ↔ efekt listesi seçim senkronunda GİZLİ BİR HATA buldum ve düzelttim: bir efekt seçiliyken klibe tıklayınca liste seçimi temizleniyor, o da zaman çizgisine "seçimi bırak" gönderip klip seçimini siliyordu (`_syncingSelection` bayrağı). (10) Yakınlaştırma kaydırıcısının en yakın ucu `MaxPixelsPerSecond`=1000 ile sınırlı (1 sn ≈ 1000 px; ekran 1140 px ise tam dolmaz).

**Ekran görüntüleri** (`%TEMP%\EditorUiSandbox\`): `screen_g43c_dark.png` / `screen_g43c_light.png` (tam pencere: oynatma satırı araçları, yakınlaştırma çubuğu, kilitli iz, soluk elmaslar), `screen_g43c_menu_*.png`, **Böl ▾ menüsü**: `g43c_split_menu_dark.png` / `g43c_split_menu_light.png`. (Açık menü ayrı pencere olduğu için tam pencere görüntüsüne girmez; kendi çizimi ayrı PNG.) CopyFromScreen yerine PrintWindow kullanıldı; içeriklere baktım.
**Ölçüm (paralel yükte, G44 açıkken):** 61 öğe tam OnPaint ≈ 2,7–2,9 ms (hedef ≤ 16).
**Testler:** EngineSandbox G43-c (locked/hidden JSON, 8 komutta TRACK_LOCKED, Batch geri dönüşü, bilerek-boz'lar), RenderSandbox (aynı kare gizli/açık, gizleme kaldırılınca bayt bayt aynı), EditorUiSandbox G43c/1–9 (gerçek tık: düğmeler, Yakala, Sığdır, ◆, kilit/göz; pencere mesajı: WM_MOUSEWHEEL/HWHEEL/MBUTTON/LBUTTONDBLCLK; her hareket tek Ctrl+Z; bilerek-boz'lar: kilitsiz geçer, dar/geniş pencere, sınırda yükseklik, kenardan uzakta kaydırma yok, boş pano…).

**BM'den istekler:** boş makinede `VFX_PERF_STRICT=1 check.ps1`; öğrenci gerçek fareyle: Böl ▾ oku, ◆ düğmesi, tekerlek/orta tuş/dokunmatik yüzey, iz kilidi, sağ tık menüleri. Karar: 1280 px'te metinler yerine simge görünmesi yeterli mi (alternatif: sol/sağ panel daralt)?

**Gerçek fareyle dene (her birinde Ctrl+Z):** (1) Oynatma satırındaki ✂▾ oku → Solu sil / Sağı sil / Tüm izlerde böl; 🗑▾ → Dalgalı sil / Boşluğu kapat. (2) Yazı seç, kafayı içine getir, ◇ → ◆ (K); ◀◆ ◆▶ ile gez. (3) Tekerlek (yatay), Shift+tekerlek (dikey), Ctrl+tekerlek (yakınlaştır), orta tuşla sürükle, sağ altta kaydırıcı/Yakala/Sığdır. (4) Bir klibi sürüklerken kenara götür: kendiliğinden kayar. (5) İz başlığının alt kenarından aşağı çek (yükseklik). (6) Ctrl+C, kafayı taşı, Ctrl+V; Ctrl+X. (7) Başlıkta 🔒 → klibi taşımayı dene (reddedilir); 👁 ile izi gizle. (8) Klip / boş alan / başlığa sağ tık.

**Ne öğrendik?** Pencere mesajı ile fare: tekerlek `WM_MOUSEWHEEL` (dikey), dokunmatik yüzey yatay kaydırması `WM_MOUSEHWHEEL`; delta 120 = bir tık. Kenarda otomatik kaydırmada içerik fareden "kaçtığı" için sürüklemenin başlangıç noktası da aynı pikselle kaydırılır, yoksa hayalet fareyi izlemez. Logaritmik kaydırıcı: her adım aynı ÇARPANLA yakınlaştırır (orta nokta iki ucun geometrik ortasıdır). Kilit tek yerde (komut yürütücüde) denetlenince 20+ komutun hiçbirinde kod değişmez.

### G43-c2
**Durum: G43-c2 TAMAM (3/3).** Commit yok. `check.ps1`: 14 sandbox GEÇTİ, çıkış 0 (tam koşu, son kod değişikliğinden sonra).

1. **Araç satırında METİN (1280×800'de Böl, Sil, Keyframe, Medya, Yazı görünür) ✅.** Sırayla: (a) ses kaydırıcısı satırdan kalktı; 🔊'e TIKLAYINCA küçük açılır panel (kaydırıcı + "Sessiz/Sesi aç" düğmesi) açılır, tık sessiz aç/kapa DEĞİL (`TransportBar.ShowVolumePopup`, `ToggleMute()`, `MuteToggleButton`; satırdaki 🔊 sessizken Checked görünür). (b) `EditStripButton` içeriği sıkı dolguyla kendi çizilir (kenar dolgusu 6 px, simge-yazı arası 4 px, ▾ oku 14 px; düğme arası 2 px; oynatma satırı yan dolguları ve ⏮▶⏭/🔊/⛶ genişliği daraltıldı). (c) ◀◆ ◆▶ ve ⛶ yalnız simge. Yetmeyen yerde kademe: hepsi → Ses simge → Medya/Yazı simge → yalnız Böl/Sil/Keyframe → yalnız Böl/Sil → hepsi simge; **pencere < 1100 px'te hep yalnız simge** (kural aynen). **Kendi kararım:** 1280 px'e BEŞ yazı sığsın diye "Medya" ve "Yazı" düğmelerinde simge metinle birlikte gösterilmez (`HideGlyphWithText`: yazı görünürken yalnız yazı, dar durumda yalnız simge); Böl ▾, Sil ▾ ve Keyframe simge + metin kalır. Ses düğmesi simge-only (metin yer açma kademesinde ilk giden). Test: 1280×800'de beş Text dolu, 13 araç/oynatma denetimi birbirine DEĞMİYOR ve oynatma çubuğunun içinde; 🔊 tıkı paneli açıyor, kaydırıcı ses seviyesini, panelin "Sessiz"i sessizi değiştiriyor; bilerek-boz: 900 px'te metinler gizli (Böl='', Keyframe=''). G35 testindeki `MuteButton.PerformClick()` iki yerde `Transport.ToggleMute()` oldu (davranış değişti: 🔊 tıkı artık panel açar).
2. **Yazı kopyası `words`'ü korur ✅.** Motor: `addText`'e isteğe bağlı `words` [{text,startMs,durationMs}] (aynı TextWordRules doğrulaması; bozuk/örtüşen → hata; schema + PROJE_BICIMI'ne eklenmedi: `list_commands`'ta görünür). Ctrl+D (`AddTextCopy`) ve Ctrl+C/V (`AppendTextPaste`) `words`'ü yazıyor. `TextItem`'da G44'ün başka alanı yok (Words + Style + Transform + keyframe'ler: hepsi kopyalanıyor). Test: words'lü yazı Ctrl+D ve Ctrl+C/V ile aynı kelime/başlangıç/süre; bilerek-boz: kelimesiz yazı kopyasında Words null; örtüşen words addText'te reddedilir. **Bilinen sınır:** "Tüm izlerde böl" yazıyı bölerken kelime zamanlarını sağ/sol parçaya DAĞITMAZ (kelimeler gitmez ama yeni parça kelimesiz) — G44 isterse ayrı iş.
3. **İz başlığında alt yazı simgelere girmiyor ✅.** Yazı/efekt satırlarında alt yazı satırı Kilit/Göz simgelerinin soluna kadar kırpılır ("…"); testte simge dikdörtgeninin altında yazı pikseli yok.
Ek rötuş: yakınlaştırma çubuğundaki −/+ düğmeleri hem simge hem yazı çiziyordu (çift); yalnız simge oldu.

**Ekran görüntüleri (1280×800 düğme yerleşimi; test formu 1280×900):** `%TEMP%\EditorUiSandbox\screen_g43c_dark.png` / `screen_g43c_light.png` (araç satırında Böl ▾ Sil ▾ ◇ Keyframe ◀◆ ◆▶ Medya Yazı Ses 🔊 ⛶). **Testler:** EditorUiSandbox 878 + TimelineSandbox 82 tek başına geçti.

### G43-c3
1. İpucu metni: "Keyframe yok — ◆ Keyframe (K) ya da denetçideki ◆ ile ekle" (`TimelineView.Paint.cs`, `KeyframeHintTextForTest`).
2. İpucu artık yalnız seçili öğenin KENDİ çubuğunun alt şeridinde, izinin dikey sınırı içinde çizilir (`KeyframeHintBounds`; çubuğa/görünür alana kırpılır, sığmazsa "…"; seçili öğe yoksa boş = çizilmez). Komşu izlerin üstüne taşmaz.
3. Test (G43b/6'ya eklendi): ipucu dikdörtgeni cl_1 çubuğunun ve iz başlığının dikey aralığının içinde, yeni metin, bilerek-boz: seçim yokken boş. TimelineSandbox 82 + EditorUiSandbox 1020 tek başına GEÇTİ (check.ps1 koşmadım, commit yok).

---

## BAŞMÜHENDİS İNCELEMESİ
_(2026-11-05, BM)_
- BM strict (`VFX_PERF_STRICT=1`, tek başına): **13 sandbox GEÇTİ, EXIT 0.** Eski TimelineSandbox değişmeden geçti.
- screen_g43_dark.png: çok izli düzen doğru (2 video izi, görsel, müzik, yazı, 2 efekt satırı, kamera elması, seçili klipte tutamak + elmaslar).
- Gözlemler (öğrenci fare testinden sonra karar): (1) **"Medya ekle" araç şeridinde yalnız "+" simgesi** — C31 dersi (öğrenci stil kartlarını bulamadı): yazılı düğme olmalı. (2) Baş kırpmada klibin keyframe'leri içerikle birlikte kaymıyor (rapor madde 4) → kullanıcı açısından animasyon "kayar"; motor tarafında `trimClip` baş kırpmada anahtarları kaydırma seçeneği (splitAt'teki gibi sınır değeri korunarak). (3) Klip içi efektler zaman çizgisinde görünmüyor → G57-B ile birlikte. (4) İz adları medya dosya adından (karma adlarda okunmuyor) — rötuş.
- Kabul: SelectedItemId yalnız efekt + yeni `SelectedIds` (G57-B okuma listesine), kırpmada kare ızgarası, her hareketin ayrı Batch adımı.

---

### BM İNCELEMESİ — G43-b (2026-11-06)
- Eski G43 oturumu bulunamadı → yeni worker local_81fd0acd-96d1-401c-97a0-6513bf395872 devraldı. BM strict tek başına: EditorUiSandbox, EngineSandbox, TimelineSandbox GEÇTİ
  (tek KALDI G55'in SecuritySandbox hızı, güç kısması — G55 incelemesinde, düzeltildi).
- screen_g43b_dark/light bakıldı: şerit oynatıcının altında yazılı 6 düğme, "SES İZLERİ" bandı en altta, iz adları Video 1/2 · Yazı 1 · Efektler · Müzik 1 + gri dosya adı.
- Worker'ın kararları (öğrenciye sorulabilir): Shift+←/→ artık 1 sn (eskiden 10 kare); dalgalı silmede kombo üyeleri tek tek kayar; eylem başına "Varsayılana dön" yok.
- Öğrenci fare denemesi bekliyor → commit (G43 + G43-b).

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

---

## G43-c DÜZELTME TURU (öğrencinin G43-b fare denemesi, 2026-11-06) — G43-b oturumuna (local_81fd0acd-96d1-401c-97a0-6513bf395872) SendMessage ile gider
Öğrencinin sözleri: "İzlemeyi küçültmüşsün; bunu play'in, ses tuşunun yanına ekleyebilirdin. Sil'de sil simgesi, Böl'de böl simgesi, Medya ekle '+ Medya' olabilir. Keyframe de orada
olmalı, ekleme falan. Alttaki katmanlar daha iyi olabilir: fare ile neredeyse kontrolüm yok — kaydırma, yakınlaştırma, uzaklaştırma, aşağı inme, yukarı çıkma. Böl'de ekstra özellikler
olabilir: sağdan kes, soldan kes (sağı ya da solu tamamen siler). Olması gereken bir sürü şey var ama yok. Güzelleştir, eksik olanları ekleyelim."
BM kod bulgusu: tekerlek yalnız dikey çubuk görünürken iz kaydırıyor, yoksa HİÇBİR ŞEY yapmıyor; yatay = Shift+tekerlek, yakınlaştırma = Ctrl+tekerlek (ekranda hiçbir yerde yazmıyor);
dokunmatik yüzey yatay kaydırması (WM_MOUSEHWHEEL) ve orta tuşla sürükleme yok; görünür yakınlaştırma denetimi yok; Q/W yalnız kısayol (menüde/düğmede yok); Ctrl+C/X/V yok.
Kural: her madde ekranda YAZILI ya da simgeli bir yerde görünür (C31/C33 dersi); her eylem komut/Batch, her biri tek Ctrl+Z.

1. **Ayrı şerit satırı kalkar, önizleme eski yüksekliğine döner.** Düzenleme araçları oynatma satırına (TransportBar ile AYNI satır; EditorForm yerleşimiyle yan yana ya da TransportBar'a
   public "araç yuvası" ekleyerek): `[⏮ ▶ ⏭] | [✂ Böl ▾] [🗑 Sil ▾] [◆ Keyframe] [◀◆] [◆▶] [＋ Medya] … [Ses] [🔊 ━━] [⛶]`.
   Simge + kısa metin (Segoe Fluent/MDL2 glifleri; mevcut IconButton/EditStripButton kalıbı). Dar pencerede (< 1100 px) metin gizlenir, yalnız simge + ipucu.
   "Sığdır" ve "Kısayollar…" yakınlaştırma çubuğuna (madde 4) taşınır. Birincil düğme sayısı artmaz.
2. **Böl ▾ (bölünmüş düğme: gövde = Böl, ok = menü):** Böl (S) · **Solu sil** — kafanın solunu at (Q) · **Sağı sil** — kafanın sağını at (W) · **Tüm izlerde böl** (Shift+S: kafanın
   kestiği bütün klipler/yazılar, tek Batch). Kilitli izler (madde 6) atlanır. Seçim yoksa kafanın altındaki en üstteki klip.
   **Sil ▾:** Sil (Del) · Dalgalı sil (Shift+Del) · **Boşluğu kapat** (kafanın bulunduğu boşluğu seçili/en üstteki izde kapat; sağdakiler sola, tek Batch).
3. **◆ Keyframe (seçili tek öğe, kafanın anında):** o anda anahtar varsa kaldır, yoksa ekle (`setKeyframe` / `removeKeyframe`, tek Batch). Eklenen yollar: video/görsel klip ve yazı →
   `transform.x, transform.y, transform.scale, transform.rotationDeg, transform.opacity`; ses klibi → `volume`; efekt → `intensity`. Değer = o andaki hesaplanmış değer (görüntü değişmez).
   Düğme durumu: kafada anahtar varsa dolu ◆ (vurgu), yoksa boş ◇; öğe seçili değilse ya da kafa öğenin dışındaysa gri + ipucu nedenini söyler. **◀◆ / ◆▶** önceki/sonraki anahtara kafayı
   götürür. Kısayollar (ShortcutMap'e): K = ekle/kaldır, Alt+← / Alt+→ = önceki/sonraki. İpucuna değerin nasıl değiştirileceğini yaz: bugün efekt parametre panelinde kaydırıcı oynatınca
   kafadaki anahtar güncelleniyorsa onu yaz; güncellenmiyorsa "Değeri değiştirmek: denetçi, yakında (G57-B)" yaz (kodda kontrol et, tahmin etme; raporda belirt).
4. **Fareyle gezinme (zaman çizgisi):**
   - Tekerlek = **yatay** (zamanda ileri/geri, adım = görünür sürenin %10'u) · Shift+tekerlek = **dikey** (izler) · Ctrl+tekerlek = yakınlaştır (fare altındaki an sabit, bugünkü) ·
     Alt+tekerlek = iz yüksekliği. Dokunmatik yüzeyde iki parmak yatay (WM_MOUSEHWHEEL) = yatay. Kısayollar penceresinde "Fare tekerleği: Zamanda kaydır (varsayılan) / İzlerde kaydır"
     seçimi (shortcuts.json'a `wheelMode`; "İzlerde" seçilirse tekerlek dikey, Shift+tekerlek yatay).
   - **Orta tuşla sürükle** = her yöne kaydır (el imleci). Boşlukta **tıkla (sürüklemeden)** = kafa oraya + seçimi bırak (CapCut); boşlukta sürükle = dikdörtgen seçim (bugünkü).
   - **Görünür yakınlaştırma çubuğu** zaman çizgisinin sağ altında (yatay kaydırma çubuğuyla aynı satır): `[🧲 Yakala] [−] ━━●━━ [+] [⤢ Sığdır] [⌨ Kısayollar]` — kaydırıcı logaritmik
     (en yakın: 1 sn ekranı doldurur … en uzak: tüm proje + %10). 🧲 yakalamayı aç/kapa (durum kalıcı, settings.json; Alt basılıyken geçici ters).
   - Kaydırma çubukları kalın ve tutulabilir: en az 10 px (UiTheme belirteci), üzerine gelince 14 px; dikey çubuk izler taşınca hep görünür.
   - **Otomatik kaydırma:** sürüklerken (klip, kenar, dikdörtgen, elmas, kafa) fare görünür alanın kenarına 24 px yaklaşınca o yöne kayar (hız kenara yakınlıkla artar). Oynatırken kafa takibi bugünkü gibi.
   - **İz yüksekliği:** iz başlığının alt kenarından sürükle (imleç ↕; en az 28, en çok 120 px), çift tık = varsayılan. Belgeye yazılmaz (settings.json, iz kimliğine göre değil türe göre).
5. **Kes / Kopyala / Yapıştır:** Ctrl+X / Ctrl+C / Ctrl+V (ShortcutMap'e). Uygulama içi pano (Windows panosu değil): seçili öğelerin JSON'u; yapıştırma kafaya, aynı izlere (yoksa uygun yeni iz),
   göreli zamanlar korunur, tek Batch; çakışmada en yakın boş yer (bugünkü bırakma kuralı). Yapıştırma TAM kopyadır (keyframe, maske, klip efektleri dahil; Ctrl+D'den farkı bu — ipucunda yaz).
6. **İz kilidi ve gizleme (iz başlığında Sessiz/Solo'nun yanında simge düğmeler):** 🔒 Kilit — kilitli izde öğe seçilir ama taşınamaz/kırpılamaz/silinemez/bölünemez (motor `TRACK_LOCKED`
   hatası + arayüzde çizgili soluk desen); 👁 Gizle (yalnız görüntü izleri) — iz önizlemede ve dışa aktarmada çizilmez. Motor: `setTrack`'e `locked`, `hidden` (bool; yalnız true iken JSON'a yazılır →
   eski projeler bayt bayt aynı); Compositor gizli izi atlar; öğe değiştiren komutlar kilitli izde reddeder (okuma/seçim serbest). docs\PROJE_BICIMI.md, VFXCLI.md, MCP.md'ye ekle.
   (G44 henüz başlamadı: Compositor.cs'e bu iş için dokunabilirsin, yalnız gizli iz atlama.)
7. **Sağ tık menüleri tam:** klipte: Kes / Kopyala / Yapıştır · Böl / Solu sil / Sağı sil · Sil / Dalgalı sil · Keyframe ekle/kaldır · Hız ▸ 0,5× / 1× / 1,5× / 2× (`setClip` speed) ·
   Sesi ayır · Sessize al (ses 0 ↔ önceki) · Çoğalt · Kombo yap / çıkar · Oynatma kafasına taşı. Boş alanda: Yapıştır · Boşluğu kapat · İz ekle ▸. İz başlığında: Kilitle · Gizle · Sessiz · Solo ·
   İz ekle ▸ · Bu boş izi sil. Menü maddelerinde kısayol sağda yazar (`ShortcutKeyDisplayString`, ShortcutMap'ten); menüler tema renginde (koyu temada beyaz menü OLMAZ; ToolStrip renderer UiTheme'den).
8. **Güzelleştirme (UiTheme belirteçleri, sayıyla):** klip etiketi klip genişliğine kırpılır + "…" (taşma yok; ses klibinde de); fare üstündeki klip 1 px açık kenarlık, seçili klip 2 px vurgu
   kenarlığı; iz başlığı simgeleri hizalı (▶ video, T yazı, fx efekt, ♪ ses), başlık genişliği iz adını kesmeyecek kadar (gerekirse 140 px — eski TimelineSandbox x=120 testini güncelle, raporda yaz);
   cetvelde yakınlaştırmaya göre ara çentikler (etiketler arası en az 60 px); kafa tutamağı 12 px ve sürüklenebilir; boş efekt izindeki ipucu soluk (MutedText). Durum çubuğu mesajı
   pencereye sığmazsa tek satır + "…" ve ipucunda tamamı.
Testler: EditorUiSandbox G43-c grubu GERÇEK fare yolu (WM_MOUSEWHEEL / WM_MOUSEHWHEEL / WM_MBUTTON / WM_LBUTTON): tekerlek yatay + Shift dikey + Ctrl yakınlaştırma (fare altı sabit) + `wheelMode`
değişince dikey; orta tuş kaydırma; boşluk tıkı kafayı taşır; yakınlaştırma kaydırıcısı + Sığdır; otomatik kaydırma; iz yüksekliği sürükleme; Böl▾ dört madde + Sil▾ üç madde (her biri tek geri al);
◆ ekle/kaldır + ◀◆ ◆▶; Ctrl+C/V göreli zamanla + Ctrl+X; kilitli izde taşıma/silme/bölme reddi + bilerek-boz (kilitsiz geçer); sağ tık menü madde listeleri; önizleme yüksekliği G43 öncesine eşit
(± 4 px). EngineSandbox: setTrack locked/hidden + TRACK_LOCKED + gizli iz piksel karşılaştırması (aynı kare gizli/açık) + eski proje bayt aynı. Eski TimelineSandbox, G43 ve G43-b testleri geçer.
Ekran görüntüleri: `screen_g43c_dark/light.png` (tam pencere) + açık Böl▾ menüsü PNG'si. check.ps1 çıkış 0. Rapor: "WORKER RAPORU" altına "### G43-c" ekle. Commit yok.

