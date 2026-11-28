# G71 · Klip / yazı / kamera denetçisi eşliği (ses klibi, kamera sarsıntısı, yazı stili alanları, yazı ◆, Ken Burns, keyframe eğrisi, G69-b)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga D9 (düzeltme) |
| Bağımlılık | D8 ✅ (f7807da) |
| Tahmini boyut | büyük (çok sayıda küçük arayüz işi) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D9_ORTAK.txt (ortak kurallar + dosya sahipliği; içinde D1 ortak kurallarını da okutur). Senin satırın: "G71".
2. C:\Proje\CLAUDE.md (kurallar + tuzaklar).
3. C:\Proje\_PLANLAMA\MOTOR_ARAYUZ_ESLEME.md — yalnız "A2. Klip", "A3. Yazı", "A5. Kamera…", "B. Keyframe'lenebilir yollar" (klip/yazı/kamera satırları + ease + clearKeyframes)
   ve "C" sonundaki liste madde 5, 7, 8, 9, 11, 15, 16, 17.
Aynı anda G70 (efekt denetçisi) çalışıyor; onun dosyalarına (ItemInspector, ParamPanel, Modulation\, EffectListView, TimelineView.Tools.cs …) dokunma.

## Görev — neden
Motorda olup editörde olmayan (ya da yarım olan) klip/yazı/kamera yeteneklerini editöre getirmek. Öğrenci bunları bulamıyor; yalnız komut kutusu/vfxcli/MCP ile kullanılabiliyorlar.

## Yapılacaklar
A) Ses klibi denetçisi (madde 7)
   - Bugün yalnız-ses klibini seçince denetçi BOŞ: EditorForm.cs ~:822 LayerInspector yalnız `Transform != null` klipleri alıyor. Koşulu ses-only klipleri de kapsayacak şekilde genişlet (EditorForm'da yalnız bu satır).
   - LayerInspector'da ses-only klip için yalnız uygun kartlar: Ses (Düzey ◀◆▶ `volume`, "Yumuşak giriş (ms)" `fadeInMs`, "Yumuşak çıkış (ms)" `fadeOutMs`) ve Hız (`speed`). Dönüşüm/maske/kamera kartları gizli.
   - Test: müzik klibi seç → denetçi görünür; Yumuşak giriş 500 → belgede `fadeInMs: 500`; düzey ◆ iki anahtar → `volume` anahtarları.
B) Kamera sarsıntısı (madde 8)
   - LayerInspector Kamera kartına "Sarsıntı genliği" (`shake.amp` 0–1, ◀◆▶), "Sarsıntı sıklığı (Hz)" (`shake.freq` 0–60, ◀◆▶), "Sarsıntı tohumu" (`shake.seed`) → `setCamera` / `setKeyframe`.
   - Test: genlik 0,5 → 1000 ms render'ı sarsıntısız render'dan FARKLI; tohum değişince yine farklı; genlik 0 → sarsıntısız ile BAYT BAYT aynı.
C) Yazı stili eksik alanları (madde 9) — TextInspector
   - "Gelişmiş" katlanır bölüm: En geniş satır (`maxWidth`), Satır aralığı (`lineHeight`), Harf aralığı (`letterSpacingPx`),
     Gölge (renk ColorSwatch, opaklık, dx, dy), Kutu (renk, iç boşluk `paddingPx`, köşe `radiusPx`, satır başına `perLine`), Giriş/Çıkış eğrisi (`in/out.curve`, listCurves'tan), Vurgu kutusu (`highlight.box`).
     Hepsi `setTextStyle` yaması; alan adları/aralıklar A3 tablosundan ve CommandRegistry.Text şemasından. `sizePx` kaydırıcısını motor aralığına (4–1000) çek.
   - G69-b: "Çizgi roman" stili seçiliyken hale (`halo`) ve eğim (`tiltDeg`) kontrolleri (+ `popShake` varsa) — alan adlarını TextStyle.cs'den oku.
     CommandRegistry.Text.cs açıklamasına popShake/halo/tiltDeg ekle (yalnız açıklama metni).
   - Test: harf aralığı 8 → render farklı; gölge dx 10 → render farklı; değeri varsayılana döndür → eski render ile BAYT BAYT aynı.
D) Yazı konum/boyut/dönme ◆ (madde 11)
   - TextInspector x / y / ölçek satırlarını LayerInspector kalıbına geçir: ◀◆▶ + `PropertyEdit` kuralı (anahtar varsa kafadaki anahtarı güncelle/ekle; doğrudan `setTransform` anahtarlı alanda hata vermesin).
     "Döndürme (°)" satırı ekle (`transform.rotationDeg`, ◀◆▶).
   - Test: kafa 1000 → x ◆ 0,3; kafa 3000 → x 0,7 → belgede iki anahtar; 2000'de render ikisinden farklı.
E) Ken Burns + animasyon eğrileri (madde 15, 16)
   - Animasyon kartına "Miktar" (`amount` 1,0–2,0) ve "Yön" (İçe / Dışa, `direction`) → `applyAnimation`.
   - LayerInspector.cs:31 `EaseNames/EaseLabels` sabit listesini listCurves kataloğundan doldur (eğri galerisi varsa onu kullan).
F) Keyframe eğrisi + yol temizleme (madde 5, 17)
   - Zaman çizgisinde elmasa sağ tık → "Eğri ▸ <listCurves>" → `setKeyframe` `ease` (yalnız o anahtar; değer korunur). Elmas ipucu eğriyi zaten gösteriyor.
   - LayerInspector satır ◆'na sağ tık → "Bu alanın tüm anahtarlarını sil" → `clearKeyframes` (id + path), tek geri al.
   - Elmas sürüklemede Alt basılıyken yalnız o satırın yolu taşınsın (`moveKeyframe` `path`); Alt'sız eski davranış (o andaki bütün yollar).
   - Test: sağ tık → "easeOutCubic" → belgede o anahtarın `ease` alanı; 1500 ms render'ı linear'dan FARKLI.
G) Darbe karesi ayarları (G69-b)
   - freezeFrame'e isteğe bağlı `ripple` (varsayılan true = eski davranış). `ripple:false`: donmuş parça sonraki görüntüyü sağa itmez, üstüne yazar (klip süresi sabit kalır; müzik/yazı izi kaymaz).
     hitFrame `ripple` argümanını freezeFrame'e geçirebilsin (IntentCommands G69'undu; şemaya yalnız argüman geçişi EKLENİR — gerekiyorsa raporda "BM'den istek").
   - "♪ Vuruşlar ▾ → Darbe karesi…" küçük pencere: Donma süresi (ms, 100–10000), Görünüm (hitFrame'in `look` seçenekleri), "Müziği kaydırma" (ripple:false, varsayılan işaretli).
   - Test: ripple:false → proje süresi değişmez; true → durationMs kadar uzar.

## DOKUNMA
- Güvenlik/oturum kodu. _PLANLAMA'da yalnız bu dosyanın "WORKER RAPORU". git commit ATMA. Altın kareler değişmez; eski projeler bayt bayt aynı.

## Hedef değerler
- Ses klibi denetçisi ≤ 3 kart; yazı "Gelişmiş" bölümü varsayılan KAPALI (panel boyu mevcut boydan uzamasın).
- PNG (koyu + açık): ses klibi seçili, kamera kartı sarsıntı satırlarıyla, yazı Gelişmiş açık, elmas sağ tık menüsü, Darbe karesi penceresi.

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EngineSandbox, EditorUiSandbox, RenderSandbox, TimelineSandbox tek tek → TÜM KONTROLLER GEÇTİ (EditorUi kilitsiz ekranda; kilitliyse BİLGİ)
- [ ] A–G her biri için gerçek fare testi + PNG; tek geri al testleri
- [ ] Raporda eşlik satırları (ele alınan her MOTOR_ARAYUZ_ESLEME satırı → arayüz yolu → test)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, derleme özeti, `git status --short`,
sorunlar, "Kendi kararım:" satırları, öğrenciye 3–6 cümle "Ne öğrendik?" (özellikle: keyframe eğrisi iki anahtar arasında değeri nasıl ilerletir).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- D9-2'ye kalanlar: madde 10 (setWord), 13 (tuval rengi/boyut), 14 (vuruş/sessizlik ayarları), 18–22, G68-b ters klip eşlemesi (SignalProvider/ProjectAnalysis/IntentPlanners), D7 backlog, C26 tutamakları.
- İncelemede: EditorForm'da yalnız :822 satırı; TextInspector anahtarlı alanda setTransform hatası kalktı mı; Alt sürükleme eski davranışı bozmadı mı.

---

## WORKER RAPORU

A–G arayüze eklendi, gerçek fare/tuş mesajlarıyla test edildi (G71 UI testleri 120/120). **Ekran kilitliydi:** testler özel masaüstündeki çocuk süreçte koştu; PNG'ler formun kendi çiziminden (DrawToBitmap). BM kilitsiz koşsun.

### Değişen dosyalar
- MyProject.UI\Editor\LayerInspector.cs: ses klibi kartları (Ses, Hız), sarsıntı satırları, eğri galerisi, Ken Burns Miktar/Yön, ◆ sağ tık "tüm anahtarları sil", gizlenen satır düzeltmesi
- MyProject.UI\Editor\Text\TextInspector.cs + YENİ TextInspector.Keys.cs (x/y/ölçek/döndürme ◀◆▶) + YENİ TextInspector.Advanced.cs ("Gelişmiş")
- MyProject.UI\Editor\Timeline\TimelineView.Mouse.cs: elmas sağ tık "Eğri ▸", Alt+sürükle tek alan
- MyProject.UI\Editor\Beats\BeatDialogs.cs, BeatsToolbar.cs: "Darbe karesi…" penceresi
- MyProject.UI\Editor\EditorForm.cs: yalnız :822 satırı
- MyProject.Engine\Commands\ClipTimeCommands.cs, CommandRegistry.ClipTime.cs (freezeFrame ripple), CommandRegistry.Text.cs (açıklama), IntentCommands.cs (hitFrame ripple geçişi)
- docs\PROJE_BICIMI.md, VFXCLI.md, MCP.md (yalnız ekleme)
- YENİ tools\EngineSandbox\Program.G71.cs, tools\EditorUiSandbox\G71Tests.cs; EngineSandbox\Program.cs +1 satır, EditorUiSandbox\Program.cs +2 satır (çağrı + çocuk süreç/"--g71" yönlendirmesi)

### Bitti sayılır
- Derleme: `dotnet build MyProject.sln` ✅ 0 hata
- EngineSandbox ✅ (1641) · RenderSandbox ✅ (854) · TimelineSandbox ✅ (82) · McpSandbox ✅ (142) — hepsi paralel yükte, TEMP = scratchpad
- EditorUiSandbox: ❌ **depodaki hâliyle KALIYOR** (577 geçti, sonra G43/7'de durdu): bkz. "BM'den istek 1". Scratchpad kopyasında yalnız o satırlar uyarlanınca tam paket: 1676 geçti, 1 KALDI (G70-C "uzun pencerede … üç kart görünür alanda": G70'in testi); G71'in hepsi ✅
- A–G gerçek fare testi + PNG + tek geri al ✅ (kilitli ekran, özel masaüstü). PNG: %TEMP%\G71_png\screen_g71_*.png (audio, camera, text_advanced, text_comic, text_keys, animation, diamond_menu, hit_dialog; koyu + açık). Bu oturumun görüntüleri (geçici klasör): C:\Users\Gly\AppData\Local\Temp\claude\33f8a3a06b079938\5ed08c00-038c-4b32-a993-45ca2a51b061\scratchpad\t\G71_png

### Eşlik (satır → arayüz yolu → test: tools\EditorUiSandbox\G71Tests.cs)
| MOTOR_ARAYUZ_ESLEME | Arayüz yolu | Test |
|---|---|---|
| A2 setClip ses klibi speed/volume/fade; B volume ses klibi | katman denetçisi → "Ses" (Düzey ◆, Yumuşak giriş/çıkış) ve "Hız" | G71-A |
| A5 shake.amp/freq/seed; B shake.* | Kamera kartı → "Sarsıntı genliği / sıklığı (Hz) / tohumu" | G71-B |
| A3 maxWidth, lineHeight, letterSpacingPx, gölge, kutu, in/out.curve, highlight.box, sizePx 4–1000; G69-b halo/tiltDeg | yazı denetçisi → "Gelişmiş" (+ "Biçim") | G71-C |
| A3 rotationDeg; B yazı x/y/scale/rotationDeg ◆ | yazı denetçisi → "Metin" ◀◆▶ | G71-D |
| A2 kenBurns amount/direction; A2 eğri listesi | Animasyon kartı → "Miktar", "Yön", eğri galerisi | G71-E |
| B setKeyframe ease | elmasa sağ tık → "Eğri ▸" | G71-F |
| B clearKeyframes | ◆ sağ tık → "Bu alanın tüm anahtarlarını sil" | G71-A, G71-D |
| B moveKeyframe path | elmas Alt+sürükle | G71-F |
| G69-b freezeFrame/hitFrame ripple | "♪ Vuruşlar ▾ → Darbe karesi…" | G71-G + EngineSandbox G71-1..4 |

### Bulunan sorun (düzeltildi)
- WinForms'ta ebeveyn gizliyken `Visible = false` etkisiz: "gizli" satırlar görünüyor, yüksekliği sayılmadığı için alttaki satırlar kesiliyordu (PNG'de çıktı; testler ilk koşuda yakalamamıştı, şimdi yakalıyor). LayerInspector.SetOn artık yüksekliği de sıfırlıyor (eski maske satırlarında da aynı kusur vardı).

### BM'den istek / kontrol
1. **KARAR GEREKİYOR — `tools\EditorUiSandbox\G43Tests.cs` (G71'in dosyası değil, dokunmadım):** G43 testleri yapışmayı kapatmak için `ModifierOverride = Keys.Alt` kullanıyor ve G43/7'de iki alanlı elması Alt basılıyken sürükleyip İKİSİNİN taşınmasını bekliyor. Görevin "Alt = yalnız tek alan" kuralıyla çelişiyor. Önerim: `G43Diamonds` içinde `long rev = p.S.Revision;` (+200 ms sürüklemesi) satırından önce `tl.ModifierOverride = Keys.None;`, `// Del:` bloğundan önce `tl.ModifierOverride = Keys.Alt;` (kopyada böyle doğrulandı). Alt yerine başka tuş istenirse TimelineView.Mouse.cs'de tek satır.
2. `TimelineView.Menus.cs` (dosyam değil): zaman çizgisinde menü açıkken form kapanırsa `ShowMenu`'nün Closed işleyicisi tutamaksız denetimde `BeginInvoke` çağırıp istisna veriyor (eski kod; yukarıdaki kalan testin ardından görüldü). `IsHandleCreated` denetimi yeterli.
3. PropertyEdit.AddPlain (Engine\Gizmo, bu görevin dosyası değil) düz shake.* değerini yazamıyor; LayerInspector bu durumda setCamera {shake} gönderiyor. Dal PropertyEdit'e taşınabilir.
4. **Gerçek klavyeyle dene:** Alt+sürükle → Alt'ı bırak → alan menüsü açık kalmalı (Alt basılıyken menü açılmaz, bırakılınca açılır; testte Alt taklit edildiği için bu yol doğrulanmadı).
5. Renk kareleri sistem renk penceresi açtığı için testte renk koddan verildi (aynı ColorChanged yolu).

### Kendi kararım
- Ses klibinde Hız satırının ◀◆▶ düğmeleri yalnız hız anahtarı varsa görünür (anahtarlı hızda motor sesi çalmıyor). Ses klibinde Modülasyon kartı gizli.
- Sarsıntı genliği % olarak gösterilir (50 = belgede 0,5). "Kamerayı sıfırla" anahtarsız sarsıntıyı da 0 yapar.
- Yazı x/y aralığı katman denetçisiyle aynı (-200..300 %), boyut çarpanı 0,01..20 (sürükleme 5'e kadar).
- "Gelişmiş" kartı Animasyon ile Kelime kartları arasında; kapalıyken yalnız başlık kadar yer tutar.
- "Çizgi roman" satırları stilde hale, eğim ya da popShake varken görünür; popShake zaten Giriş listesinde ("Pop + titreme").
- AnimEaseBox ekrandan kalktı (public üye duruyor, katalogla dolu); görünen kontrol eğri galerisi düğmesi.
- Zaman çizgisinde alan başına satır yok (bir elmas = o andaki bütün alanlar): Alt+sürükle bırakılınca "Yalnız hangi alan taşınsın?" menüsü açılır; tek alan varsa doğrudan taşınır.
- Mevcut "Darbe karesi (kafada)" aynen kaldı; ayarlı olan ayrı "Darbe karesi…" maddesi.
- ripple:false donma klibin sonunu aşmaz (kısalır, uyarı); sonraki klibin üstüne yazmaz.
- TextInspector oynatma çizgisini FindForm() as EditorForm üzerinden okur (EditorForm'da başka satıra dokunmamak için).
- IntentCommands.cs'ye yalnız ripple geçişi + efekt/yazı süresini gerçek donma süresine uydurma eklendi.

### git status --short (G71 satırları)
M MyProject.Engine/Commands/{ClipTimeCommands, CommandRegistry.ClipTime, CommandRegistry.Text, IntentCommands}.cs
M MyProject.UI/Editor/{EditorForm, LayerInspector}.cs, Editor/Text/TextInspector.cs, Editor/Timeline/TimelineView.Mouse.cs, Editor/Beats/{BeatDialogs, BeatsToolbar}.cs
M docs/{MCP, PROJE_BICIMI, VFXCLI}.md, tools/EngineSandbox/Program.cs, tools/EditorUiSandbox/Program.cs
?? MyProject.UI/Editor/Text/TextInspector.{Advanced, Keys}.cs, tools/EngineSandbox/Program.G71.cs, tools/EditorUiSandbox/G71Tests.cs
(Öteki değişiklikler G70'in.)

### Ne öğrendik?
İki anahtar arasında değer şöyle ilerler: geçen sürenin oranı (0–1) eğriden geçirilir, değer = ilk + (ikinci − ilk) × eğri sonucu. "linear" sabit hızla gider; "outCubic" hızlı başlayıp yavaşlayarak oturur; "outBack" gibi eğriler hedefi biraz aşıp geri döner. Eğri ilk anahtarda saklanır ve yalnız ondan sonraki parçayı etkiler: eğriyi değiştirince iki uçtaki değerler aynı kalır, aradaki kareler değişir. Ayrıca WinForms'ta görünmeyen bir panelin içindeki kontrolü `Visible = false` ile gizlemek işe yaramayabilir; ekran görüntüsüne bakmak testin kaçırdığını yakaladı.

### G71-b (Alt → Shift)
BM kararı uygulandı: elmasta "yalnız tek alanı taşı" artık **Shift+sürükle** (yukarıdaki Alt+sürükle anlatımlarının yerine geçer). Alt+sürükle yine bütün alanları taşır.
- `TimelineView.Mouse.cs`: koşul `Shift`. Menü bırakınca hemen açılır. Bekleme yalnız Alt+Shift'te kaldı (`ShowAfterAlt`; `OnKeyUp` bastırması da): kaldırılsaydı Alt bırakılınca açık menü kapanırdı. Artık `Alt` özelliğini okuduğu için test edilebiliyor.
- Elmas sürüklemede yakalama zaten hiç yok; Alt'ın burada etkisi yok, Alt+Shift = Shift.
- `G71Tests.cs` G71-F: Shift'e çevrildi; yeni kontroller: Alt = iki alan birlikte, Alt+Shift = bekle → menü → tek alan, Shift = menü hemen, bilerek-boz.
- `docs\`, `ShortcutMap.cs`, kısayol penceresi: Alt+sürükle anlatımı yoktu, değişmedi. `G43Tests.cs` değişmedi.
- Test: `dotnet build MyProject.sln` 0 hata; EditorUiSandbox **TÜM KONTROLLER GEÇTİ (1683)**, çıkış 0 (G43/7 dahil). İlk derleme, aynı anda koşan başka EditorUiSandbox dosyayı kilitlediği için düştü; o bitince yinelendi. Ekran kilitli değildi, G71 gerçek masaüstünde koştu; başka gruplarda 3 `BİLGİ` satırı bazı gerçek fare yollarının atlandığını söylüyor.
- Doğrulanmadı: gerçek klavye (testte Shift/Alt `ModifierOverride` ile taklit edildi).

git status --short (G71-b'nin dokunduğu):
```
 M MyProject.UI/Editor/Timeline/TimelineView.Mouse.cs
?? tools/EditorUiSandbox/G71Tests.cs
?? _PLANLAMA/GOREVLER/G71_klip_yazi_kamera_esligi.md
```

### D9 rötuş
**1. Satır / kart sırası** (`MyProject.UI\Editor\LayerInspector.cs`, `LayoutSections`): görünen her kartta `DockOrder.Keep(s.Card, s.Items)`, ayrıca kartların
kendisi için `DockOrder.Keep(_scroll, …)`. Düzeltmeden önce test 6 kontrolde kaldı: maske satırları ters (ekran Y: 241 441 401 361 321 281 481 521) ve
ses klibinde "Hız" kartı "Ses"in üstünde. Kamera, Temel, Hız ve ses, Animasyon (Ken Burns) satırlarında o testte bozukluk çıkmadı.
- Test: `G71Tests.cs` → yeni bölüm G71-H (yeni formda, 'Şekil' listesinden gerçek fare mesajlarıyla maske; ekrandaki Y sırası; maske / ses / kamera / klip
  kartları; bilerek-boz: X ile Y yer değiştirince kontrol düşer).

**2. "Güç" etiketleri** (yalnız `@label`; uniform, shader kodu, varsayılan aynı; hazır stil ve testlerde bu etikete bağ bulunmadı):
vignette → Koyuluk · emboss → Kabartma derinliği · flash → Beyazlama oranı · lightleak → Işık parlaklığı · st_gokkusagi → Işık parlaklığı ·
sc_kademelibulanik → Bulanıklık miktarı · sc_solarize → Karışım oranı · sc_uzatma → Uzatma miktarı · strobe → Işık miktarı ·
swirl "Güç (radyan)" → Dönme açısı (radyan) · zoomblur → İz uzunluğu.

**Test sonuçları**
- `dotnet build MyProject.sln`: 0 hata.
- EffectsSandbox: **TÜM KONTROLLER GEÇTİ** (1432 geçti, 0 kaldı).
- `EditorUiSandbox -- --g71` (ekran kilitsizken): **TÜM KONTROLLER GEÇTİ (150)**.
- PNG (ekran kilitsizken alındı, bakıldı; sıra doğru): `%TEMP%\D9R_png\screen_d9r_maske_dark.png`, `screen_d9r_maske_light.png`.
- **Tam EditorUiSandbox kilitli ekran yüzünden doğrulanamadı — BM kilitsiz strict koşacak.** Üç deneme çıkış 1: (1) 11 kaldı, G64'te kesildi (günlükte kilit
  ekranı penceresi); (2) 18 kaldı, G60'ta kesildi (başta bilgisayar kullanımdaydı); (3) kilitli ekran: 15 kaldı, G60'ta kesildi. Kalanlar fare / hız
  kontrolleri; rötuşla ilgisiz oldukları kilitsiz koşuyla henüz kanıtlanmadı. 3. denemede G57-B (katman denetçisi) kalansız. Tam koşularda G60 kesilmesinden
  sonraki bölümler (G53, G47, G63, G59, G52, G69, G68, G71, G70) hiç koşmadı; bunlardan yalnız G71 ayrıca koştu (G70 koşmadı).
- Görülen, dokunulmayan: PNG'de "Kamera" düğmesinin simgesi boş kutu gibi çıkıyor.

git status --short (D9 rötuşun dokunduğu; `.sksl`'lerin bir kısmında G70'ten kalan commit'siz değişiklik de var):
```
 M MyProject.Effects/BuiltIn/emboss.sksl
 M MyProject.Effects/BuiltIn/flash.sksl
 M MyProject.Effects/BuiltIn/lightleak.sksl
 M MyProject.Effects/BuiltIn/sc_kademelibulanik.sksl
 M MyProject.Effects/BuiltIn/sc_solarize.sksl
 M MyProject.Effects/BuiltIn/sc_uzatma.sksl
 M MyProject.Effects/BuiltIn/st_gokkusagi.sksl
 M MyProject.Effects/BuiltIn/strobe.sksl
 M MyProject.Effects/BuiltIn/swirl.sksl
 M MyProject.Effects/BuiltIn/vignette.sksl
 M MyProject.Effects/BuiltIn/zoomblur.sksl
 M MyProject.UI/Editor/LayerInspector.cs
?? tools/EditorUiSandbox/G71Tests.cs
?? _PLANLAMA/GOREVLER/G71_klip_yazi_kamera_esligi.md
```

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
2026-11-28 · Sonuç: ✅ onay (strict tam koşu bekliyor). G71 testleri 120/120 (kilitli ekranda özel masaüstü; BM kilitsiz yeniden koşacak).
- BM hatası (prompt): elmas "tek alan taşı" için Alt seçmiştim; Alt zaten "yakalama kapalı" (TimelineView.Mouse.cs:148) → eski G43 testi kaldı. G71-b: Shift + sürükle; Alt eski anlamında. EditorUi 1683/1683.
- PNG'ler (BM baktı): ses klibi denetçisi (Ses + Hız, düzey ◆) ✅; yazı "Gelişmiş" çalışıyor ama yazı denetçisi ekranın üst yarısında çok dar bir kaydırma alanında (eski yerleşim) → **D10 tasarım:** yazı denetçisi + katman ayarları tek kaydırma.
- BM'den istek 1 (PropertyEdit.AddPlain shake.*) → D9-2. "Gerçek klavyeyle Alt" isteği G71-b ile ortadan kalktı (Shift'te menü kapanma sorunu yok).
