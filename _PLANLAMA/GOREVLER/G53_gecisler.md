# G53 · Klip arası geçişler (model + motor + arayüz + 14 yerleşik geçiş)

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D4 (G51 ‖ G53) |
| Bağımlılık | G43 zaman çizgisi ✅, G58 `@pass` + çocuk doku bağlama ✅, G60 modülatör ✅ |
| Tahmini boyut | büyük |
| Kaynak | MIMARI §8 D (G53), EKSIKLER C33, C45-3 (AMV geçişleri), C51 (kesme dikişi kuralları), C56 (boyayla belirme, cam kırılması) |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D4_ORTAK.txt dosyasını oku. Sonra C:\Proje\CLAUDE.md'yi ve docs\EFEKT_YAZMA.md (§3, §4, §12, §13, §14), docs\PROJE_BICIMI.md'yi oku.

## Görev
Bugün iki klip arasında yalnız sert kesme var. CapCut/AMV kurgusunun temel aracı GEÇİŞ: A klibi biterken B klibi belirir (kayarak, yakınlaşarak, flaşla, kırılarak …).
Geçiş = İKİ girdili (from, to) bir shader + ilerleme (0→1). Tek .sksl dosyası (efekt biçiminin kardeşi), modelde iki komşu klibin arasındaki bağlantı.

### 1. Biçim (docs\EFEKT_YAZMA.md YENİ §15 "Geçiş yazma")
- Üst bilgide `"kind": "transition"`, `"durationMs"` (varsayılan süre), category "Geçiş". Shader: `uniform shader from; uniform shader to; uniform float uProgress;` (+ standart uniform'lar, kullanıcı parametreleri, `@pass` serbest).
  `uProgress` 0 → çıktı from ile bayt bayt aynı, 1 → to ile aynı (motor bunu sınırda zaten kopyayla garanti edebilir; seçimini yaz). Eğri (`"curve"` üst bilgide, vars. inOutCubic) ilerlemeye motor uygular.
- Efekt yolu bayt bayt değişmez: `kind` yoksa eski efekt. Geçiş dosyası efekt listesinde (katalog "effects") görünmez, ayrı "transitions" listesinde.

### 2. Model + komutlar
- İz üzerindeki iki KOMŞU klip arasında geçiş: `{ "id":"tr_1", "transition":"push", "fromClip":"cl_2", "toClip":"cl_3", "durationMs":500, "params":{…}, "align":"center" }`.
  Hizalama: `center` (kesme anının iki yanına süre/2; iki klipten de kesme dışı kare gerekir — klibin kaynakta payı yoksa süre kısaltılır ya da kare dondurulur: seçimini yaz, belgeye yaz),
  `end` (A'nın sonunda biter), `start`. Klipler taşınınca/kırpılınca geçiş ya güncellenir ya da komşuluk bozulduysa kaldırılır + uyarı.
- Komutlar: `addTransition {fromClip, toClip | track+atMs, transition, durationMs, params, align}`, `setTransition`, `removeTransition`, `setTransitionAll {track, transition, durationMs}` (izdeki her kesmeye; AMV için).
  Doğrulama + Türkçe hata + "bunu mu demek istediniz" (geçiş adları listesi). Tek geri al. `vfxcli transitions` gibi ayrı alt komut GEREKMEZ ama `catalog` çıktısına "transitions" listesi EKLE (G65 dosyası değil: EffectCatalog nerede üretiliyorsa — sahiplik dışıysa BM'den istek).
- JSON: geçişsiz projeler bayt bayt aynı.

### 3. Motor (Compositor)
- Geçiş aralığında from ve to kliplerinin karelerini (kendi dönüşüm/efekt/modülatörleriyle) ayrı hedeflere çiz, geçiş shader'ına iki çocuk doku olarak bağla (G58'in çocuk bağlama kodunu kullan/genişlet), sonucu iz katmanı olarak bileşime koy.
  Ara hedefler yeniden kullanılır (kare başına ayırma yok). CPU ve GPU. Geçiş yokken ek maliyet ≈ 0.
- Ses: geçiş süresince iki klibin sesi çapraz sönümle (eşit güç); AudioMixer'da sahiplik yoksa en küçük EKLEME ve raporda listele.

### 4. 14 yerleşik geçiş (MyProject.Effects\BuiltIn\Transitions\, kendi kodumuz; GLSL/gl-transitions'tan kopya YOK)
fade (çapraz geçiş), dipblack (siyaha kararıp aç), dipwhite (flaşla), push (yön: sol/sağ/yukarı/aşağı — `@choice`), slide (B üstten kayar), zoomin (A büyüyerek B'ye), zoomout,
spin (dönerek, hareket bulanıklığı 6 örnek), whip (savrulma: yönlü hareket bulanıklığı + kayma; AMV klasiği), glitch (dilim + RGB), circle (dairesel açılma, merkez `handles`), wipe (yönlü sert/yumuşak kenar),
paint (C56a boyayla belirme: ızgara hücresinde döndürülmüş fırça darbesi, boya cephesi geçince uzayarak belirir), shatter (C56b cam kırılması: 12 Voronoi parça, parça başına sabit dönüş + düşüş, tohumlu).
- C51 kuralları whip/push/zoom için yorumda: kesme anı en yüksek hızda, iki tarafta yön aynı.
- Her biri CPU 1080p ≤ 100 ms (iki girdi → maliyet efektin ~iki katı olabilir; ölç); hashI12, belirlenimli, GPU=CPU.

### 5. Arayüz (YAZILI)
- Sol panele **"Geçişler"** sekmesi (Efektler / Presetler / Paketler'in yanına): küçük resimli kartlar (G34 deseni: A=kırmızı, B=mavi test karesiyle ilerleme 0,5 anı), ad yazılı.
- Kartı zaman çizgisinde iki klibin birleştiği yere sürükle-bırak → addTransition. Kesme noktasının üstünde geçiş varken küçük **"⇄ ad"** yazılı rozet; kenarından sürükleyerek süre; çift tık / sağ tık → "Geçişi değiştir…", "Sil", "Bu izdeki tüm kesmelere uygula".
- Seçili geçişte sağ panel denetçisi: süre (NumberBox, ms), hizalama, parametreler (mevcut parametre paneli bileşenini kullan).
- Klip kesmesi yoksa (tek klip) bırakma reddedilir: durum çubuğunda Türkçe ipucu.

## Okunacak dosyalar
- MyProject.Effects\EffectDescriptor.cs, EffectMeta.cs, EffectCompiler.cs, CompiledEffect.cs (çocuk bağlama), EffectChain.cs, EffectPass.cs, BuiltInEffects.cs
- MyProject.Engine\Render\Compositor.cs, Model\ProjectModel.cs + Timeline.cs, ProjectDocument.Json.cs, Commands\TimelineCommands.cs (moveClip/trimClip/splitAt/removeItem: geçiş güncelleme kancası), CommandRegistry*.cs, ArgsValidator.cs, Audio\AudioMixer.cs (yalnız oku)
- MyProject.UI\Editor\EditorForm.cs (sol panel sekmeleri), Timeline\ (bırakma, rozet, sağ tık), ItemInspector.cs (parametre paneli), Library\ (kart deseni)
- tools\RenderSandbox\Program.G58.cs, tools\EngineSandbox\Program.G46.cs (yoksa G45), tools\EditorUiSandbox\Program.G64.cs (test desenleri)

## DOKUNMA
- _DALGA_D4_ORTAK.txt sahiplik dışı her şey (BuiltIn\ kökündeki yeni efektler = G51'in). Mevcut .sksl dosyaları. Güvenlik kodu. _PLANLAMA\ (yalnız WORKER RAPORU). git commit ATMA.

## Hedef değerler
- İki düz renk klip (A kırmızı 0–3000 ms, B mavi 3000–6000 ms), fade 1000 ms center: 2500 ms'de saf kırmızı, 3000 ms'de ≈ (128,0,128) ± 3 (gamma'da doğrusal karışım — ya da lineer ışıkta, seçimini yaz), 3500 ms'de saf mavi; ses çapraz sönümde eşit güç (−3 dB ± 0,5 ortada).
- push sağa 500 ms: 3000 ms'de kare tam yarı kırmızı/yarı mavi (sınır x = W/2 ± 2 px).
- Geçişsiz proje → bütün altın kareler bayt bayt aynı. Geçiş yokken kare süresi değişmez (± %2).
- 14 geçiş × RenderSandbox altın kare g53_<code>.png (ilerleme 0,5, A/B test karesi). Hız: hepsi ≤ 100 ms/kare (CPU 1080p, "paralel yükte").
- Klip taşınınca komşuluk bozulursa geçiş kalkar + uyarı; geri al geçişi de geri getirir (bilerek-boz).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] EngineSandbox G53 (model/JSON, komutlar, komşuluk, hizalama, ses), RenderSandbox G53 (sayısal hedefler + 14 altın kare + CPU/GPU paritesi), EditorUiSandbox G53 ("Geçişler" sekmesi yazılı, sürükle-bırak gerçek fareyle (kilitliyse BİLGİ), rozet, denetçi) GEÇTİ; her grupta bilerek-boz
- [ ] screen_g53_{dark,light}.png (Geçişler sekmesi + zaman çizgisinde rozet) — PNG'leri %TEMP%\G53_png\'ye de kopyala
- [ ] docs\EFEKT_YAZMA.md §15, docs\PROJE_BICIMI.md geçiş bölümü; eski testler değişmeden GEÇTİ; check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, 14 geçiş × ms, `git status --short`, sorunlar, "Kendi kararım:",
öğrenciye 3–6 cümlelik "Ne öğrendik?" (geçiş = iki resmi ilerlemeyle karıştıran formül; whip neden bulanıklıkla "hızlı" görünür).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: efekt yolu bayt bayt aynı mı; center hizalamada kaynak payı yoksa ne yapıldı; ses çapraz sönümü; UI yazılı mı. Sonra G46'ya `placeTransitionsOnBeats`/setTransitionAll + vuruş (AMV).

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G53-b)
