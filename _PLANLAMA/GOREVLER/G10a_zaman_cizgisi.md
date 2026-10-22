# G10a · Zaman çizgisi bileşeni (`TimelineView`) — katmanlı, sürükle-bırak

| Alan | Değer |
|---|---|
| Dalga | 4 |
| Bağımlılık | G07 ✅ (G07-b), G16 ✅ |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

> K-029: CapCut tarzı editörün alt bölgesi. G11 (dışa aktarma diyaloğu) ile aynı anda yürür. Sol kütüphane paneli ve yeni düzen G10b'de.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku — özellikle "Arayüz (WinForms) kuralları" ve "Test". Bu promptla çelişirse bu prompt geçerlidir.
- Üstüne kuracağın kod (oku): C:\Proje\MyProject.UI\Editor\EditorForm.cs, TransportBar.cs, EffectListView.cs (seçim olayı: SelectedItemId,
  SelectById, SelectedItemChanged), ItemInspector.cs; MyProject.UI\UiTheme.cs. Komutlar: MyProject.Engine\EditorSession.cs ve
  `tools\vfxcli\bin\Debug\net48\vfxcli.exe commands` çıktısı (addEffect, removeItem, setItem, moveItem, addMarker, removeMarker, placePack).
  Belge: MyProject.Engine\ProjectDocument.cs (EffectItem: StartMs, Envelope; Marker; Media.DurationMs). Zarf eğrisi: MyProject.Effects\EnvelopeSpec.cs (Evaluate).
- Aynı anda G11 worker'ı çalışıyor: MyProject.UI\Export\, tools\ExportUiSandbox, EditorForm araç şeridine TEK düğme. EditorForm.cs'i ikiniz de
  değiştiriyorsunuz: yalnız aşağıda tarif edilen küçük eklemeyi yap, düzenlemeden HEMEN önce dosyayı yeniden oku, onun eklediğini silme/taşıma.
  sln'ye proje eklerken önce/sonra `dotnet sln MyProject.sln list` (G11 de ekliyor; hiçbir projeyi silme). Derleme ya da check.ps1 onun yarım işi
  yüzünden kalırsa raporda belirt. MyProject.UI.exe açıksa (öğrenci deniyor olabilir) KAPATMA; derleme kilitlenirse bekle ve raporda yaz.

## Görev
Editörün altına, profesyonel editörlerdeki (CapCut, DaVinci Resolve, Premiere) gibi KATMANLI bir zaman çizgisi: her efekt öğesi bir çubuk,
fareyle taşınır, uzatılır, sıralanır; işaretler ve oynatma kafası görünür. Bu bileşen kendi başına çizer (GDI+ özel çizim — burada fonksiyon
gereği), ama İŞ MANTIĞI YOK: her fare eylemi tek bir EditorSession komutuna dönüşür; bileşen belgeyi yalnız OKUR ve çizer.
Görsel güzellik ikincil: sade, okunur, renkler YALNIZ UiTheme'den (gerekenleri UiTheme'e EKLE — bu görevde UiTheme'e üye ekleme iznin var;
G11 UiTheme'e dokunmuyor).

## 1) MyProject.UI\Editor\Timeline\TimelineView.cs : UserControl (çift tamponlu, ResizeRedraw)
public API:
  void Attach(EditorSession session, IEffectSource effects, Func<long> playheadMs, Action<long> seekMs)
  string SelectedItemId { get; } · void SelectById(string id) · event EventHandler SelectedItemChanged
  double PixelsPerSecond { get; set; } (varsayılan 100, aralık 10..1000) · long ScrollMs { get; set; }
  event EventHandler<TimelineDropEventArgs> DropRequested   // dışarıdan sürüklenen kütüphane öğesi bırakıldı (G10b dinleyecek)
  void RefreshFromDocument()   // Session.Changed'de çağrılır; kendi komutundan gelen değişimde sürükleme durumunu BOZMAZ
  Test için: Rectangle GetItemBounds(string id); long MsAtX(int x); int XAtMs(long ms); int LaneOf(string id); int LaneCount
Düzen (yukarıdan aşağı):
  - Cetvel (yükseklik UiTheme.RowHeight): ölçeğe göre uygun aralıkla etiket (0.1/0.5/1/2/5/10/30 sn'den ekranda ≥ 60 px aralık verenin ilki),
    "0:03.0" biçimi. Cetvele tıkla/sürükle → seekMs.
  - İşaret satırı: her Marker küçük bayrak + etiket. Bayrağa çift tık → removeMarker (onaysız; Geri Al var).
  - Efekt satırları: belgedeki öğe SIRASI = satır sırası (satır 0 = zincirin ilki = en üst; tooltip: "üstteki önce uygulanır"). Her öğe kendi
    satırında bir çubuk: x = startMs, genişlik = zarf toplamı (attack+hold+decay). Çubuk içinde: efekt adı (+ etiket varsa) ve zarf eğrisi
    (EnvelopeSpec.Evaluate ile 0..1 → çubuk yüksekliğinin %70'i, ince çizgi) — öğrenci uEnv'in şeklini görsün. Renk efekt kategorisine göre
    (Darbe / Renk / Bozulma / Doku / Çerçeve / diğer → UiTheme'e TimelineCategory* renkleri ekle). Seçili çubuğun çerçevesi kalın (UiTheme.Accent).
    sourcePackId'li öğelerin çubuğunun altında ince çizgi (aynı paketten geldiği belli olsun).
  - Video izi (en alt): media varsa 0..DurationMs boyunca düz çubuk + dosya adı; yoksa "Video yok".
  - Oynatma kafası: tüm yükseklikte dikey çizgi (UiTheme.Danger rengi), 150 ms'lik zamanlayıcıyla playheadMs()'den güncellenir; oynatırken
    kafa görünür alandan çıkarsa ScrollMs kayar.
  - Satır sayısı yüksekliği aşarsa dikey kaydırma; yatay kaydırma ScrollMs ile (alt kaydırma çubuğu ya da Shift+tekerlek).
Etkileşimler → komutlar (her biri TEK komut; sürükleme bırakılınca gönderilir, sürükleme sırasında yalnız hayalet çubuk çizilir):
  - Çubuğa tıkla → seç (SelectedItemChanged); boş alana tıkla → seçim kalkar + seekMs(tıklanan ms).
  - Çubuğu yatay sürükle → setItem {id, startMs} (≥ 0; medya varsa < DurationMs).
  - Çubuğun sağ kenarını (6 px tutamak, imleç SizeWE) sürükle → setItem {id, envelope:{...attack, hold = yeni toplam − attack − decay, decay, curve}};
    hold < 0 olamaz (en kısa = attack+decay). Tooltip'te anlık süre.
  - Çubuğu dikey sürükle (başka satıra) → moveItem {id, toIndex}. Yatay+dikey birlikte sürüklenirse önce moveItem sonra setItem TEK Batch'te.
  - Yapışma: sürüklenen başlangıç/bitiş, oynatma kafasına, işaretlere ve diğer çubukların kenarlarına 8 px içinde yapışır (Alt basılıyken kapalı);
    yapışınca dikey ince kılavuz çizgisi.
  - Delete → seçili öğe removeItem. M → oynatma kafasına addMarker. Ctrl+tekerlek → PixelsPerSecond ×1.25 / ÷1.25, fare altındaki an sabit kalır.
  - Sağ tık menüsü: "Sil", "Oynatma kafasına taşı" (setItem startMs = playhead), "Çoğalt" (aynı alanlarla addEffect, yeni tohum değil AYNI tohum, startMs = bitiş).
  - Dış sürükle-bırak: DragEnter/DragOver'da veri TimelineDropData ise kopya imleci + bırakılacak ms'te hayalet çizgi; DragDrop → DropRequested
    (veri + ms + satır). Bileşen bırakılanı KENDİ eklemez (ne ekleneceğine EditorForm/G10b karar verir).
  - Komut sonucu Ok değilse hayalet temizlenir, bileşen belgeyi yeniden çizer, hata metni StatusChanged olayıyla yukarı verilir
    (EffectListView.StatusChanged ile aynı imza).
- Seçim, EditorForm'da EffectListView ve ItemInspector ile SENKRON: birinde seçilen öğe diğerlerinde de seçili (döngüye girmeden).

## 2) MyProject.UI\Editor\Timeline\TimelineDropData.cs (G10b'nin kütüphane paneli bunu üretecek — adlar BAĞLAYICI)
  public sealed class TimelineDropData { public TimelineDropKind Kind; public string EffectRef; public int PresetId; public int PackId; public string Title; }
  public enum TimelineDropKind { Effect, Preset, Pack }
  public sealed class TimelineDropEventArgs : EventArgs { public TimelineDropData Data; public long AtMs; public int Lane; }
  Bu görevde EditorForm DropRequested'i şöyle bağlar: Kind == Effect → addEffect {effect: EffectRef, startMs: AtMs, index: Lane}. Preset/Pack
  bağlantısı G10b'de (şimdilik durum çubuğuna "yakında" yaz).

## 3) EditorForm'a yerleştirme (küçük ekleme)
TimelineView'ı önizlemenin altına, TransportBar'ın ÜSTÜNE yerleştir (yükseklik UiTheme katları, ör. RowHeight × 8; kullanıcı Splitter ile
büyütebilsin). Attach + Session.Changed → RefreshFromDocument + seçim senkronu. EffectListView'daki efekt seçicinin yanına kısa ipucu: "ya da
zaman çizgisine sürükle" (Ekle düğmesi kalsın). public TimelineView Timeline { get; } özelliği ekle. Bunun dışında EditorForm düzenini değiştirme
(büyük yeniden yerleşim G10b'de).

## 4) tools\TimelineSandbox (YENİ konsol, net48 x64, argümansız, [STAThread]; iki çözüme ekle)
DB YOK. TimelineView'ı bir test formunda (Opacity 0, Show) EditorSession + BuiltInEffectSource ile kur; medya için setMedia (sahte yol, durationMs
12000, 1920x1080, 30/1 — dosya gerekmez, çizim yalnız belgeyi okur). Fare olaylarını korumalı OnMouseDown/Move/Up'ı çağıran küçük test alt sınıfı
ya da public test kancalarıyla sür (gerçek imleç YOK). Kontroller (GEÇTİ/KALDI; sonda "TÜM KONTROLLER GEÇTİ"; çıkış 0/1):
  1. XAtMs/MsAtX gidiş-dönüş (100 px/sn, ScrollMs 0 ve 2000) ±1 ms.
  2. 3 öğe (shake@1000, flash@1000, wave@3000) → LaneCount 3; GetItemBounds genişliği = zarf toplamı × px/sn (±1 px).
  3. Çubuğu 50 px sağa sürükle-bırak → startMs +500 (±10); Geri Al → eski; TEK komut (revision +1).
  4. Sağ kenarı 30 px sürükle → toplam süre +300 ms, attack ve decay değişmedi; hold < 0 olacak kadar sola → en kısa = attack+decay.
  5. fx_3'ü satır 0'a dikey sürükle → belge sırası [fx_3, fx_1, fx_2]; yatay+dikey birlikte → tek Batch, tek Geri Al.
  6. Yapışma: flash'ın başlangıcını oynatma kafasına (2000 ms) 5 px yakına bırak → startMs tam 2000; Alt basılıyken → yapışmaz.
  7. Delete → removeItem; M → işaret oynatma kafasında; işarete çift tık → silinir.
  8. Ctrl+tekerlek: yakınlaşınca fare altındaki ms sabit (±1 px); PixelsPerSecond sınırları 10..1000.
  9. Seçim senkronu (EditorForm(IEffectSource) ile, video açmadan setMedia ile): zaman çizgisinde seç → EffectListView.SelectedItemId aynı;
     listede seç → zaman çizgisi aynı; döngü yok (olay sayacı ≤ 2).
 10. DropRequested: TimelineDropData{Effect, "vignette"} bırak (DragDrop'ı test kancasıyla tetikle) → EditorForm üzerinden addEffect, startMs = bırakılan ms.
 11. Hatalı komut (startMs negatif olacak sürükleme) → belge değişmedi, StatusChanged hata metni verdi.
 12. Çizim PNG'leri (DrawToBitmap): timeline.png (3–5 öğe, 1 işaret, seçili öğe, oynatma kafası, zarf eğrileri görünür) ve editor_timeline.png
     (EditorForm tamamı). Boş değil (std sapma > 5). Yollarını bas. Kendin bak: etiketler okunur, çubuklar üst üste binmiyor.
 13. Başarım (bilgi; VFX_PERF_STRICT=1 değilse yalnız UYARI): 50 öğede tam yeniden çizim ms (hedef < 16).

## DOKUNMA
- Engine, Effects, Video, BLL, DAL — eksik komut bulursan raporda yaz, ekleme.
- MyProject.UI\Presets\, MyProject.UI\Packs\, MyProject.UI\Export\ (G11), MainMenuExtras.cs, hocanın formları, MyProject.UI.csproj.
- EditorForm'da yukarıdaki küçük eklemenin dışı (G11'in araç şeridi düğmesi dahil).
- _PLANLAMA\ içinde yalnız bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Bitti sayılır
- [ ] check.ps1 → çıkış 0 (TimelineSandbox dahil; EditorUiSandbox hâlâ GEÇTİ)
- [ ] TimelineSandbox 1–13 GEÇTİ; timeline.png ve editor_timeline.png yolları raporda
- [ ] grep: Timeline\ altında Color.FromArgb / new Font( / SQL yok (renkler UiTheme'den)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: eklenen/değişen dosyalar, Bitti sayılır ✅/❌, TimelineSandbox çıktısı, PNG yolları,
`git status --short`, tahminlerin, ve öğrenciye "Ne öğrendik?" (3–6 cümle: piksel ↔ zaman dönüşümü ve yakınlaştırmada fare altındaki anın
nasıl sabit tutulduğu; neden sürükleme sırasında komut gönderilmeyip bırakınca tek komut gönderildiği; satır sırası = efekt zinciri sırası).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- timeline.png / editor_timeline.png'ye bak; editörü kendim açıp sürükle → tek Ctrl+Z dene.
- Satır = zincir sırası kararı (K-029) öğrenciye anlatılacak: "üstteki önce uygulanır" (CapCut'ta tersi olabilir — görsel üst katman sonra çizilir;
  bizde zincir sırası; tooltip yeterli, G10b'de gerekirse ters çevir).
- G10b: kütüphane paneli TimelineDropData üretir; Preset → addEffect (G07 PresetChoice), Pack → GetPackPlacementJson + atMs → placePack.

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G10a-b)
