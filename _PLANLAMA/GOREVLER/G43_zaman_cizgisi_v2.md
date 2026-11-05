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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(BM dolduracak)_
