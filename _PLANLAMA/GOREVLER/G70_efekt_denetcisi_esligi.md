# G70 · Efekt denetçisi eşliği (Güç üst sınırı, parametre ◆, efekt maskesi, sona kadar, klibe efekt, modülatör ayrıntıları)

| Alan | Değer |
|---|---|
| Faz / Gün | Dalga D9 (düzeltme) |
| Bağımlılık | D8 ✅ (f7807da) |
| Tahmini boyut | büyük (çoğu arayüz; motor eki küçük) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Önce oku
1. C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D9_ORTAK.txt (ortak kurallar + dosya sahipliği; içinde D1 ortak kurallarını da okutur). Senin satırın: "G70".
2. C:\Proje\CLAUDE.md (kurallar + tuzaklar).
3. C:\Proje\_PLANLAMA\MOTOR_ARAYUZ_ESLEME.md — yalnız "A1. Efekt öğesi", "A6. Modülatör alt ayarları", "B. Keyframe'lenebilir yollar" (efekt satırları) ve "C" sonundaki liste madde 1, 2, 3, 4, 6, 12.
Aynı anda G71 (klip/yazı/kamera denetçisi) çalışıyor; onun dosyalarına dokunma.

## Görev — neden
Öğrenci editörü kullanırken üç "hata" buldu; BM kaynağını doğruladı:
- Bulgu 1 "Güç belli bir yerden sonra etki etmiyor" = GERÇEK, arayüz yanıltıcı. 93 yerleşik efektin ~50'sinde formül `clamp(uEnv * uIntensity, 0, 1)`
  (özgün→efekt karışımı; %100'ün üstü anlamsız) ama denetçideki "Güç" kaydırıcısı ve komut şeması her efekt için 0–4. Bu efektlerde Güç 1'den sonra hiçbir şey değiştirmiyor.
- Bulgu 2 "efekt parametresine keyframe koyamıyorum (2 sn'de derinlik 0,5, 5 sn'de 2)" = motor ÇALIŞIYOR (BM vfxcli ile ölçtü), arayüz gizliyor:
  parametre kartında satır başına ◆ yok, "◆ Keyframe"/K efekt seçiliyken yalnız Güç'e anahtar koyuyor, anahtarlı parametre panelde işaretlenmiyor.
- Bulgu 3 "efekte maske?" = motor VAR (`setMask` efekt öğesini kabul eder, Compositor çizer, tuval tutamağı maskeyi çizer `Gizmo\GizmoGeometry.cs:281`), efekt denetçisinde kart YOK.
Ek olarak eşleme tablosundan: efektte "Sona kadar" (untilEnd) + sayısal Süre yok; herhangi bir efekti seçili KLİBE ekleme yolu yok; modülatör alt ayarları eksik.

## Yapılacaklar
A) Güç üst sınırı (BM kararı: efekt üst bilgisinde açık alan, ölçümle doğrulanmış)
   - Efekt üst bilgisi JSON'una isteğe bağlı `"intensityMax": <sayı>` (varsayılan yoksa 4 = eski davranış). `EffectDescriptor`'a `IntensityMax` (double).
   - Hangi yerleşik efektlere `"intensityMax": 1` yazılacağını TAHMİNLE değil ÖLÇÜMLE bul: her BuiltIn efekt için aynı kareyi (varsayılan parametreler, uEnv=1 durumunda; geçişler/çok geçişliler dahil,
     uygun olmayanları raporda listele) intensity 1 ve 2 ile render et; BAYT BAYT aynıysa → `"intensityMax": 1`. Yalnız ÜST BİLGİ satırı eklenir, shader kodu değişmez.
   - EffectsSandbox Program.G70.cs: aynı ölçümü kalıcı test yap: intensityMax=1 olan her efektte 1 ve 2 aynı; intensityMax'ı OLMAYAN her efektte 1 ve 2 FARKLI (yoksa "intensityMax eksik: <kod>" KALDI).
     Bilerek-boz: intensityMax=1 olmayan bir efekte geçici olarak 1 yazılmış sahte tanım → KALDI vermeli.
   - Arayüz: ItemInspector "Güç" kaydırıcısının üst sınırı = efektin IntensityMax'ı. Sınır 1 olan efektte kaydırıcının yanında/altında kısa yazılı ipucu:
     "Bu efektte Güç en çok %100. Daha güçlü etki için parametreleri artır." (UiTheme.MutedText). Eski projede intensity > max ise kaydırıcı max'ta görünür, belge değeri DEĞİŞMEZ.
   - Motor: `setItem`/`addEffect` intensity > IntensityMax → hata DEĞİL (eski vfxcli/MCP çağrıları kırılmasın), sonuçta uyarı `INTENSITY_SATURATED` (Türkçe mesaj: efekt adı, max, "parametreleri artır" ipucu).
     list_effects / vfxcli effects çıktısına `intensityMax` alanı (yalnız 4'ten farklıysa). EFEKT_YAZMA.md'ye alanın bir satırlık tanımı.
B) Parametre ◆ (Bulgu 2) — efekt animasyonunun asıl yolu
   - YENİ `Editor\KeyframeRow.cs`: LayerInspector'daki satır kalıbının (private `KeyLine` + `EditStripButton` ◀ ◆ ▶, `ToggleKey` :652, `PropertyEdit` kuralı :525) paylaşılabilir kopyası.
     LayerInspector'a DOKUNMA (G71'in); yalnız oku ve taklit et.
   - ParamPanel'in her SAYI parametresi satırına ve ItemInspector'daki "Güç" ile "Görünürlük" satırlarına ◀ ◆ ▶. ◆: kafadaki anahtarı koy/kaldır (`setKeyframe`/`removeKeyframe`, yol `params.<ad>` / `intensity` / `mix`);
     ◀ ▶: o yolun önceki/sonraki anahtarına kafayı taşı. Anahtar varken kaydırıcıyı oynatmak kafadaki anahtarı günceller ya da ekler (PropertyEdit kuralı; Otomatik keyframe kapalı olsa da).
     Anahtarlı satır görünür biçimde işaretli (◆ dolu + UiTheme.Accent; kafa anahtarın üstündeyse ayrıca belli).
   - ParamPanel PresetUi'de de kullanılıyor: ◆ yalnız editörde (ör. `ShowKeyframes` özelliği, varsayılan false) → PresetUiSandbox değişmeden geçmeli.
   - TimelineView.Tools.cs `KeyframePathsOf`: efekt seçiliyken K / "◆ Keyframe" → intensity + mix + anahtarı ZATEN olan params.* yolları (anahtarsız parametre K ile eklenmez; ◆ satırdan eklenir). Davranışı raporda yaz.
   - Hedef senaryo (gerçek fare testi): tunnel efekti, kafa 2000 ms → "Derinlik" ◆ → değer 0,5; kafa 5000 ms → kaydırıcıyı 1,4'e sürükle →
     belgede `params.depth` anahtarları {2000: 0,5, 5000: 1,4}; 3500 ms render'ı sabit 0,5 ve sabit 1,4 render'larından FARKLI; Ctrl+Z son anahtar değişikliğini tek adımda geri alır.
C) Efekt maskesi (Bulgu 3)
   - YENİ `Editor\MaskCard.cs` (UserControl): LayerInspector "Maske" kartıyla aynı içerik — Şekil (Yok / Dikdörtgen / Elips), Ters, Yumuşaklık, X/Y/G/Y kaydırıcıları (◀◆▶ ile, `mask.*` yolları),
     "Maskeyi tuvalde düzenle". ItemInspector'a efekt için yerleştir. Komut: `setMask` efekt id'siyle (argümanlar şemadan).
   - "Maskeyi tuvalde düzenle" efekt seçiliyken tuval tutamaklarını efekt maskesine bağlar (Gizmo\ + PreviewView.cs yalnız bu bağlantı).
   - Test: vignette efekti + dikdörtgen maske (x 0,25 y 0,25 w 0,5 h 0,5, feather 0) → render'da maskenin DIŞINDAKİ bir piksel efektsiz kareyle aynı, İÇİNDEKİ farklı; Ters açılınca tersi.
D) Sona kadar + Süre
   - ItemInspector Ortak ayarlar: "Sona kadar" ToggleSwitch (`untilEnd`) ve "Süre (ms)" (`durationMs`; untilEnd açıkken pasif) → `setItem`. Komutun bu argümanları kabul ettiğini şemadan doğrula;
     kabul etmiyorsa EffectCommands'a küçük ek (sahipliğin var), eski davranış değişmez.
   - Test: vignette ekle → "Sona kadar" aç → efekt projenin son karesinde de aktif (render farklı), belge `untilEnd: true`.
E) Seçili klibe efekt ekle
   - Efekt listesinde (EffectListView) ve kitaplıktan bırakmada: seçili bir klip varken "Seçili klibe ekle" yazılı düğme/menü → `addEffect` `clip` argümanıyla. EditorForm.cs'de yalnız bağlantı satırı (~:1018).
   - Test: klip seç → vignette'i "Seçili klibe ekle" → belgede efekt klibe bağlı; klip taşınınca efekt de taşınır (mevcut motor davranışı).
F) Modülatör ayrıntıları (ModulationSection.cs)
   - LFO şekli + evre, gürültü tohumu, vuruş `every` / `accentsOnly` / `useStrength` / `curve`, ses `smoothMs`, `media` seçimi; "Hepsini kaldır" (`clearModulators`).
     Argüman adları ve aralıkları A6 tablosundan ve CommandRegistry şemasından. Mevcut `Send` birleştirme kalıbını kullan (:371).
   - Test: LFO modülatörü ekle → şekli "kare" yap, evre 0,25 → belgede alanlar; "Hepsini kaldır" → modülatör yok, tek geri al.

## DOKUNMA
- Güvenlik/oturum kodu (PasswordHasher, PasswordPolicyValidator, AuthService, CurrentSession). _PLANLAMA'da yalnız bu dosyanın "WORKER RAPORU". git commit ATMA.
- Shader KODU (yalnız üst bilgi JSON'una intensityMax satırı). Altın kareler değişmez.

## Hedef değerler
- Yeni kartlar mevcut kart ölçülerinde; ItemInspector dikey kaydırması bozulmaz (koyu + açık PNG: efekt seçili, Parametreler + Maske + Ortak ayarlar görünür).
- 1080p hız: render yolu değişmediği için hız kapıları aynı kalmalı (EffectsSandbox/RenderSandbox).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EffectsSandbox, EngineSandbox, EditorUiSandbox, PresetUiSandbox, RenderSandbox tek tek → TÜM KONTROLLER GEÇTİ (EditorUi kilitsiz ekranda; kilitliyse BİLGİ)
- [ ] A–F her biri için gerçek fare testi + PNG (koyu/açık)
- [ ] Raporda eşlik satırları (ele alınan her MOTOR_ARAYUZ_ESLEME satırı → arayüz yolu → test)
- [ ] intensityMax=1 alan efektlerin listesi + ölçüm dışı kalanlar (neden)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, derleme özeti, `git status --short`,
sorunlar, "Kendi kararım:" satırları, öğrenciye 3–6 cümle "Ne öğrendik?" (özellikle: neden Güç %100'de doyuyor — clamp formülünün gözle anlamı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Güç kararı BM'nin (öğrenci "sormadan ilerle" dedi): seçenek (b) ">1 aşırı sürme" 50 shader kodunu değiştirip altın kareleri bozardı; (a) dürüst arayüz seçildi. Öğrenci isterse sonra efekt başına aşırı sürme.
- İncelemede: intensityMax ölçümünün gerçekten render karşılaştırması olduğu; ParamPanel'in PresetUi'de değişmediği; K davranışı; tek geri al.

---

## WORKER RAPORU
TAMAMLANDI (2026-11-28; ilk worker kullanım sınırına takıldı, ikinci worker devraldı, test etti, bulduklarını düzeltti).

### Durum
| Madde | Kod | Test (gerçek fare + PNG koyu/açık) |
|---|---|---|
| A Güç üst sınırı | ✅ | ✅ EffectsSandbox ölçümü, EngineSandbox uyarı/katalog, EditorUi `screen_g70_a_guc_*` |
| B Parametre ◆ | ✅ | ✅ tunnel {2000: 0,5 · 5000: ≈1,4}, render farkı, tek geri al, K; `screen_g70_b_keyframe_*` |
| C Efekt maskesi | ✅ | ✅ iç/dış piksel, Ters, tuvalde sürükleme; `screen_g70_c_*` |
| D Sona kadar + Süre | ✅ | ✅ `screen_g70_d_sonakadar_*` |
| E Seçili klibe ekle | ✅ (düğme, preset düğmesi, klip efekt listesi ayarla/sil, bırakma menüsü) | ✅ `screen_g70_e_*` |
| F Modülatör ayrıntıları | ✅ | ✅ `screen_g70_f_*` |

### Devralınca bulunup düzeltilenler
1. **Maske kartı satırları ters diziliyordu** (Ters, Yumuşaklık, Y/G, Y, X): gizliyken penceresi oluşmamış satır ilk gösterilince WinForms Dock sırasını karıştırıyor. `DockOrder.Keep` (KeyframeRow.cs) → MaskCard + ItemInspector (Ortak ayarlar, renk anahtarı satırı). Teste sıra kontrolü eklendi.
2. "ayarla" ile açılan klip efekti denetçisi eski kaydırma konumunda kalıyordu ("← Klip ayarlarına dön" görünmüyordu) → EditorForm'daki kendi bağlantı satırımda `ScrollToTop()` + test.
3. Testler: uzun pencere görüntüsü 1500 → 1600 px (Maske kartı 51 px taşıyordu); `--g70-child --only` ileti döngüsüz koşunca zaman çizgisi "koleksiyon değiştirildi" ile çöküyordu (yalnız test düzeneği) → `Application.Run` içinde.

### intensityMax (ölçümle; 320x180, iki görüntü, 12 an, uEnv=1)
- **1 (54):** colorgrade, colorkey, crt, digitalnoise, dither, duotone, edges, emboss, halftone, hexmosaic, invert, kaleido, ledscreen, mirror, mono, oldfilm, pixelate, posterize, riso, sc_ascii, sc_egme, sc_filmbaski, sc_gravur, sc_halkadondur, sc_kabartmadoku, sc_kagit, sc_karatahta, sc_konturlar, sc_kosesabit, sc_kurelestir, sc_kutupsal, sc_oluklucam, sc_perspektif, sc_sikistirma, sc_solarize, sc_suluboya, sc_tritone, sc_uzatma, sc_yansima, sketch, st_palet, strobe, thermal, threshold, tiltshift, tint, tunnel, vhs, gradient, meshgrad, pattern, noise, plasma, solid
- **1,25:** glitchslice, rain · **1,5:** st_gokkusagi · **2:** radialburst
- **Ölçüm dışı:** 25 geçiş (uIntensity yok). flash ve bulge varsayılan ayarda erken doyuyor ama sınır parametreye bağlı: alan yazılmadı.

### Eşlik tablosu (MOTOR_ARAYUZ_ESLEME satırı → arayüz yolu → test)
Test sütunu: `UI` = EditorUiSandbox `G70Tests.cs` bölümü, `M` = EngineSandbox `Program.G70.cs`.

| Satır (bölüm / yetenek) | Arayüz yolu | Test |
|---|---|---|
| A1 addEffect `clip` · C-4 | Liste sekmesi → "Seçili klibe ekle (cl_N)" / "Preseti seçili klibe ekle"; kitaplıktan seçili klibin süresine bırak → menü; klip efekti satırları "… — ayarla" / "Sil" | UI G70-E · M G70-E |
| A1 addEffect `untilEnd` · setItem `untilEnd` · C-1 | Parametreler → Ortak ayarlar → "Sona kadar" | UI G70-D · M G70-D |
| A1 addEffect/setItem `durationMs` · C-1 | Ortak ayarlar → "Süre" (yazma / sürükleme) | UI G70-D · M G70-D |
| A1 setItem `intensity` 0–4 yalanı · C-3 | "Güç" sınırı = `intensityMax` + yazılı ipucu; komutta `INTENSITY_SATURATED` | UI G70-A · M G70-A · EffectsSandbox G70 |
| A1 setMask (efekt) · C-6 | Parametreler → "Maske" kartı: Şekil, Ters, X/Y/G/Y, Yumuşaklık, "Maskeyi tuvalde düzenle" | UI G70-C, G70-E (klip efekti) · M G70-C |
| B `intensity` satır ◆ · C-2 | "Güç" satırı ◀ ◆ ▶; K | UI G70-B |
| B `mix` ◆ ve K · C-2 | "Görünürlük" satırı ◀ ◆ ▶; K | UI G70-B |
| B `params.<ad>` (efekt) ◆ / ◀▶ · C-2 | ParamPanel sayı satırı ◆, anahtarlıyken ◀ ▶ + yazılı durum; K anahtarlı parametreyi de alır | UI G70-B · M G70-B |
| B `params.<ad>` (üretici) | Aynı satırlar (üretici ayarları denetçisi) | ortak kod yolu; üreticiye özel ◆ tıkı testi yok |
| B `mask.*` (efekt) · C-6 | Maske kartı satırlarında ◀ ◆ ▶ | UI G70-C · M G70-C |
| A6 beat `curve`, `every`, `accentsOnly`, `useStrength` · C-12 | Modülasyon → "Sönüm eğrisi", "Hangi vuruşlar", "Yalnız vurgular", "Şiddete göre" | UI G70-F · M G70-F (eğri: arayüzde galeri açılışı, alan değeri motor testinde) |
| A6 beat/level `media` · C-12 | "Ses kaynağı" kutusu ("Otomatik (ilk ses)" = alan yok) | UI G70-F (beat.media; level.media aynı satır kodu, ayrı tık testi yok) |
| A6 level `smoothMs` | "Yumuşatma" | UI G70-F |
| A6 lfo `shape`, `phase` | "Dalga şekli", "Evre" | UI G70-F · M G70-F |
| A6 noise `seed` | "Tohum" | UI G70-F · M G70-F |
| A6 clearModulators | "Hepsini kaldır" | UI G70-F · M G70-F |
| A1 addEffect `track`, grup silme (`?`) | ele alınmadı: görev listesinde yok | — |

Açılır kutular testte `SelectedIndex` ile seçildi (açılır listenin fare davranışı kit testlerinde); düğme, anahtar, ◆ ve kaydırıcılar gerçek fare iletisiyle.

### Değişen dosyalar (G70)
- Effects: `EffectDescriptor.cs` · `BuiltIn\*.sksl` + `Generators\*.sksl` 58 dosya (yalnız +1 üst bilgi satırı; `git diff --numstat` hepsi 1 ekleme 0 silme)
- Engine: `Commands\EffectCommands.cs`
- UI: `Editor\ItemInspector.cs`, `Editor\EffectListView.cs`, `Editor\Modulation\ModulationSection.cs`, `Editor\Gizmo\GizmoController.cs`, `Editor\Timeline\TimelineView.Tools.cs`, `Presets\ParamPanel.cs`, YENİ `Editor\KeyframeRow.cs`, `Editor\MaskCard.cs`, `Editor\EditorForm.cs` (yalnız G70 satırları: klip bölümü bağlantısı, sekme dönüşü, `PlaceFromLibrary` kancası; aynı dosyadaki `layerId` satırı G71'in)
- docs: `EFEKT_YAZMA.md` (1 satır), `VFXCLI.md` ve `MCP.md` (G70 bölümü eklendi; aynı dosyalardaki G71 satırları onun)
- tools: YENİ `EffectsSandbox\Program.G70.cs`, `EngineSandbox\Program.G70.cs`, `EditorUiSandbox\G70Tests.cs` + ilgili `Program.cs` çağrı satırları
- vfxcli / vfxmcp / PreviewView.cs değişmedi (katalog `EffectDescriptor.ToJson`'dan gelir; `vfxcli catalog` 52 efekt + ayrı listedeki 6 üretici = 58 alan, `describe-effect mono` → 1, `shake` → alan yok).

`git status`'taki diğer değişiklikler G71'in (ClipTime/Text/Intent komutları, LayerInspector, Text\, TimelineView.Mouse, Beats\, PROJE_BICIMI.md) ve BM'nin `_PLANLAMA` dosyaları. Commit atılmadı.

### Kendi kararım:
- Kendi kararım: formülü sabit 1,25 / 1,5 / 2'de doyan 4 efekte de o değer yazıldı.
- Kendi kararım: 6 üretici Güç'ü hiç okumuyor; ölçüm gereği 1 yazıldı, arayüzde Güç pasif ve "Güç etkisi yok" ipucu var.
- Kendi kararım: sürgü ≥ 200 px kalsın diye satırda yalnız ◆; ◀ ▶ ve yazılı durum, alan anahtarlıyken ikinci satırda.
- Kendi kararım: seçim (sekme) parametrelerine ◆ konmadı.
- Kendi kararım: tuval denetleyicisi EditorForm'a satır eklemeden `FindForm()` ile alınıyor.
- Kendi kararım: maske şekli / Ters değişince mask.* anahtarları aynı Batch'te geri yazılıyor; "Varsayılanlara dön" anahtarlı parametreyi atlıyor.
- K: efektte intensity + mix + anahtarı olan params.* (mask.* eklenmez).
- Kendi kararım: zaman çizgisi klip efektini seçemediği için Liste sekmesine seçili klibin efekt satırları ("ayarla" / "Sil") ve denetçiye "← Klip ayarlarına dön" kondu.
- Kendi kararım: kitaplıktan bırakmada menü yalnız seçili görsel klibin süresine denk gelen zaman çizgisi bırakmasında açılır; çift tık ve diğer bırakmalar eskisi gibi efekt izine ekler. Klip dışı anda "Seçili klibe ekle" klibin başından başlar.
- Kendi kararım: modülatörde sürükleme başına tek geri al, açılır kutu / anahtar değişikliği ayrı adım; "Otomatik (ilk ses)" belgeden `media` alanını siler.

### Bitti sayılır
- ✅ `dotnet build C:\Proje\MyProject.sln` → 0 hata (uyarılar yalnız sandbox projelerinde: TimelineSandbox CS0108, EditorUiSandbox CS0649; G70 dosyalarında yok)
- ✅ EffectsSandbox TÜM KONTROLLER GEÇTİ (1432 geçti, 0 kaldı; G70 ölçümü dahil: 102 efekt/üretici, yanlış 0)
- ✅ EngineSandbox TÜM KONTROLLER GEÇTİ (1641)
- ✅ EditorUiSandbox TÜM KONTROLLER GEÇTİ (1685), açık masaüstünde (LogonUI yok). Bir önceki tam koşuda tek KALDI: G64 hız eşiği (`shake` 31,07 ms, sınır < 30); tekrarında 27,73 ms ile geçti
- ✅ PresetUiSandbox TÜM KONTROLLER GEÇTİ (118; panel preset ekranında değişmedi)
- ✅ RenderSandbox TÜM KONTROLLER GEÇTİ (854)
- ✅ A–F gerçek fare testi + PNG koyu/açık: `%TEMP%\G70_png` (18 dosya). G70 tek başına: `--g70-child --only` → 104/104
- ✅ Eşlik satırları ve intensityMax listesi (yukarıda)
- check.ps1 koşulmadı (BM koşar). Hız kontrolleri strict bayrağıyla koşulmadı.

Not: ilk tam EditorUiSandbox koşusu G43/7'de durdu (G71'in Alt kuralı); G71-b (Alt → Shift) bittikten sonra sorun kalmadı.

### git status --short
`M MyProject.Effects/BuiltIn/…*.sksl` (58 dosya: 52 + Generators 6) ·
```
 M MyProject.Effects/EffectDescriptor.cs
 M MyProject.Engine/Commands/{ClipTimeCommands, CommandRegistry.ClipTime, CommandRegistry.Text, EffectCommands, IntentCommands}.cs
 M MyProject.UI/Editor/Beats/{BeatDialogs, BeatsToolbar}.cs
 M MyProject.UI/Editor/{EditorForm, EffectListView, ItemInspector, LayerInspector}.cs
 M MyProject.UI/Editor/{Gizmo/GizmoController, Modulation/ModulationSection, Text/TextInspector}.cs
 M MyProject.UI/Editor/Timeline/{TimelineView.Mouse, TimelineView.Tools}.cs
 M MyProject.UI/Presets/ParamPanel.cs
 M _PLANLAMA/{EKSIKLER_2026-10-28, SESSION_LOG, YOL_HARITASI}.md
 M docs/{EFEKT_YAZMA, MCP, PROJE_BICIMI, VFXCLI}.md
 M tools/{EditorUiSandbox, EffectsSandbox, EngineSandbox}/Program.cs
?? MyProject.UI/Editor/{KeyframeRow, MaskCard}.cs
?? MyProject.UI/Editor/Text/{TextInspector.Advanced, TextInspector.Keys}.cs
?? _PLANLAMA/GOREVLER/{G70_…, G71_…, _DALGA_D9_ORTAK.txt} · _PLANLAMA/YAPAY_ZEKA_YONU.md
?? tools/EditorUiSandbox/{G70Tests, G71Tests}.cs · tools/EffectsSandbox/Program.G70.cs · tools/EngineSandbox/{Program.G70, Program.G71}.cs
```

### BM'den istek / kontrol
1. **Klip maskesi kartında aynı ters sıra hatası var (G71'in dosyası, dokunmadım).** Geçici ölçüm: maske eklenince LayerInspector'da yukarıdan aşağıya Şekil, Yumuşaklık, yükseklik, genişlik, Y, X, Ters, düğme (beklenen: Şekil, X, Y, genişlik, yükseklik, Yumuşaklık, Ters). Çözüm hazır: satır görünürlüğü değiştikten sonra `DockOrder.Keep(kart, section.Items)` (KeyframeRow.cs).
2. G64 maliyet rozeti testi (`shake` < 30 ms) `VFX_PERF_STRICT` olmadan da kapı; yük altında düşebiliyor.
3. PNG'ler `CopyFromScreen` yerine `PrintWindow` ile alındı (ScreenCapture'ın kendi yedeği); gerçek ekranda gözle bir kez bakın.

### Ne öğrendik?
`clamp(uEnv * uIntensity, 0, 1)` "efektin ne kadarı karışsın" oranıdır: 0 özgün görüntü, 1 tamamen efekt. %100'den fazla efekt karıştırılamadığı için oran 1'de kesilir; Güç 2 yazmak aynı kareyi verir. Daha güçlü görünüm için efektin kendi parametresi (blok boyu, derinlik…) büyütülür. Bunu tahmin etmek yerine iki kareyi bayt bayt karşılaştırarak ölçtük. İkinci ders: testlerin hepsi geçse de ekran görüntüsüne bakmak gerekir; maske satırları doğru değerleri yazıyordu ama baş aşağı diziliydi, bunu ancak resim gösterdi (şimdi sıra da testte).

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
2026-11-28 · Sonuç: ✅ onay (strict tam koşu bekliyor). İlk worker kullanım sınırında ~760k bağlamla durduruldu; kalanı yeni oturum (g70c) devraldı — rapor taslağı devir notu olarak işe yaradı.
- Güç: intensityMax ölçümle (1 ve 2 render'ı bayt bayt aynı) → 54 efekt 1, 4 efekt 1,25/1,5/2; kalıcı test her iki yönü de sınıyor (eksik etiket de KALDI verir). Shader kodu değişmedi (58 dosya +1 satır). Motor hata değil `INTENSITY_SATURATED` uyarısı ✅.
- PNG'ler (BM baktı): tunnel Derinlik ◆ + "Buradaki anahtar 2/2", efekt Maske kartı doğru sırada, Güç/Görünürlük ◆ ✅.
- Gördüğüm kusur: vinyette iki "Güç" (genel Güç + efektin kendi parametre etiketi) → d9-rotus oturumu etiketleri ayırıyor. Klip maske kartı ters sıra (G70'in bulgusu, G71 dosyası) → d9-rotus.
- D9-2 / D10 notu: "Seçili klibe ekle" klip efekti zaman çizgisinde seçilemiyor (Liste sekmesinde "ayarla" ile); zaman çizgisinde klip efekti şeridi D10 tasarım adayı.
