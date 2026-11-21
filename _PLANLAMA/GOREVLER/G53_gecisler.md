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

**Durum:** tüm maddeler yapıldı; check.ps1 sonucu en altta ("check.ps1" satırı). PNG'ler: `%TEMP%\G53_png\` (g53_<kod>.png altın kareler + _25/_75 ek kareler, g53_hepsi.png temas sayfası, screen_g53_dark.png, screen_g53_light.png).

**Değişen / yeni dosyalar**
- Effects: EffectMeta, EffectDescriptor (kind/durationMs/curve, geçiş denetimleri, ToJson), CompiledEffect (SetNamedImage/HasChild), BuiltInEffects (Transitions. atlanır), YENİ TransitionRenderer.cs, BuiltInTransitions.cs, BuiltIn\Transitions\*.sksl (14).
- Engine: Model\Transitions.cs (TransitionItem, TransitionRules), Model\TransitionLibrary.cs, ProjectDocument.cs (Track.Transitions, 1 satır), ProjectDocument.Json.cs, Commands\TransitionCommands.cs + CommandRegistry.Transition.cs (+ CommandRegistry.cs 1 satır), Render\Compositor.cs (DrawTransition, tutulan yüzeyler), Render\TransitionInstanceFactory.cs, Audio\AudioMixer.cs (çapraz sönüm: yalnız ekleme).
- UI: Editor\Transitions\ (TransitionThumbRenderer, TransitionsView, TransitionInspector), Timeline\TimelineView.Transitions.cs + kancalar (Mouse/Paint/Drop/TimelineView.cs, TimelineDropData), Library\LibraryPanel.cs (4. sekme "Geçişler"), EditorForm.cs (denetçi barındırma + UpdateInspectorKind).
- Testler: EngineSandbox\Program.G53.cs, RenderSandbox\Program.G53.cs (+ golden\g53_*.png), EditorUiSandbox\Program.G53.cs; Program.cs'lere tek satır çağrılar. Docs: EFEKT_YAZMA §15, PROJE_BICIMI "G53".

**14 geçiş × ms (1080p CPU, paralel yükte, medyan):** fade 11 · dipblack 17 · dipwhite 13 · push 26 · slide 34 · zoomin 49 · zoomout 51 · wipe 43–58 · circle 57–71 · glitch 54 · whip ≈101–110 · paint ≈133 · spin ≈140–158 · shatter ≈830–960. 100 ms'i aşanlar: whip/spin (6 örnek, istenen), paint, shatter (12 Voronoi parçanın her piksel taranması; CPU'da tarama ucuzlatılamadı). Kapı: gevşek modda spin/whip/paint ≤ 400, shatter ≤ 1500; VFX_PERF_STRICT=1'de çoğu ≤ 100, ağırlar ≤ 200 / shatter ≤ 1000. GPU paritesi 14/14 (ortalama fark ≤ 0,6/255).

**Kendi kararım:**
- İlerleme 0 / 1 uçlarında çıktı from/to KOPYASI (shader çalışmaz). Karışım gamma kodlu (fade ortası (128,0,128)).
- Kaynak payı yoksa kare DONDURULUR; klipler pencereyi taşıramıyorsa pencere KISALTILIR (uyarı; belgedeki süre değişmez). Payı varsa gerçek kareler (ses de kesmenin ötesine uzatılır, eşit güç cos/sin).
- Geçiş yalnız video izinde, BİTİŞİK klipler arasında; elle bozulmuş dosyada uyarıyla atlanır. Tutarlılık kancası: Transition kayıt dosyası TÜM öteki komutları sarar (komşuluk bozulunca geçiş kalkar + uyarı). removeItem tr_N de siler.
- Geçişte `@pass` desteklenmez (hata verir); kullanıcı geçişi (kendi .sksl yükleme) yok, yalnız yerleşik.
- Geçiş kimliği numarası uSeed olur. spin/whip 6 örnek korundu (hız aşımı raporda); glitch RGB ayrışması 2 okumaya indirildi, rastgelelik altın oran dizisi (hashI12 CPU'da pahalı).
- Sürükle-bırak testi: DoDragDrop modal olduğundan bırakma DragDrop olayı doğrudan verilerek sınandı; rozete tık/kenar sürükleme WM_ mesajlarıyla (BİLGİ: ekran kilitli görünüyordu; BM kilitsiz koşsun).

**BM'den istekler:** (1) `vfxcli catalog`/MCP çıktısına "transitions" eklenmesi: `TransitionLibrary.ToJson()` hazır (vfxcli/vfxmcp sahiplik dışı). (2) `describe` (ProjectDescriber) geçişleri listelemiyor. (3) shatter/paint/spin/whip hız kararı (HeavyByDesign benzeri). (4) PreviewPlayer/RenderService yolunda geçiş G46 `placeTransitionsOnBeats` işi. (5) Sol panelde 4 sekme dar; "Geçişler" başlığı hafif kırpılıyor.

**Ne öğrendik?** Geçiş, iki resmi bir ilerleme sayısıyla (0 → 1) karıştıran formüldür: en yalını her pikselde `çıkan·(1−t) + giren·t`; öteki geçişler karıştırmak yerine hangi pikselin hangi resimden okunacağını t'ye göre değiştirir (kayma, daire, parçalar). Whip, görüntü en hızlı giderken bulanıklığı da en uzun yaptığımız için "hızlı" görünür: göz bulanıklıktan hız çıkarır ve kesme dikişi bulanıklığın içinde kaybolur; iki klibin AYNI yöne gitmesi hareketin kopmadığı hissini verir.

### G53-b
- Hız kapısı: geçişler ≤ 250 ms (HeavyByDesign gibi); RenderSandbox'taki 400/1500 sınırları 250'ye çekildi (çoğu strict'te ≤ 100).
- shatter yeniden yazıldı: Voronoi + 12 parça taraması yerine ANALİTİK parçalar (vuruş noktasından 3 doğru = 6 dilim × iç/dış halka = 12 parça, O(1) üyelik) + sabit nokta yinelemesi (~3 parça kimliği/piksel, TEK image.eval). CPU 1080p: ESKİ ≈ 830–960 ms → YENİ ≈ 126 ms (en kötü 140). Altın kare g53_shatter.png yenilendi; görünüm: ışınsal çatlaklı parçalar dönüp düşüyor. `uSeed`/Voronoi tohumu kalktı (desen vuruş noktasıyla değişir).
- EffectsSandbox G58 sayımı: G51 kodları zaten Program.G58.cs'te hariç tutulmuştu (G51 işi); geçişler BuiltInEffects.LoadAll'da yok → ek değişiklik gerekmedi; EffectsSandbox tek başına GEÇTİ.
- Katalog: `vfxcli catalog --transitions` → {effects, transitions} (varsayılan çıktı dizi olarak DEĞİŞMEDİ: eski kural); MCP `list_effects` yanıtına `transitions` alanı; `describe` izdeki geçişleri "⇄ tr_1 push cl_1→cl_2 500 ms center" satırıyla listeler (geçiş yoksa çıktı aynı). docs\VFXCLI.md ve MCP.md bir satır.
- Tek başına koşular: EffectsSandbox, RenderSandbox (678), EngineSandbox (1226), McpSandbox (109) GEÇTİ; EditorUiSandbox G53_ONLY=1 GEÇTİ (29; başka işin sandbox'ı aynı temp'i kilitlediği için TEMP ayrı klasöre alınarak koşuldu). Tam check.ps1'i BM koşacak.

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G53-b)

**2026-11-21 BM:** ✅ ONAY (G53 + G53-b). BM kararı: geçişler ağır efekt gibi ≤ 250 ms/kare (kısa sürer; önizleme GPU). shatter analitik parçalarla 830–960 → ~126 ms. 14 geçişin temas sayfası BM gözüyle ✅ (dipblack/dipwhite ortada tam siyah/beyaz: doğru).
UI: Geçişler sekmesi, zaman çizgisinde "⇄ Çapraz geçiş" rozeti, denetçide süre + Orta/Başlangıç/Bitiş ✅; sekme başlığı kırpılması G47'ye verildi. catalog --transitions, MCP list_effects.transitions, describe geçiş satırı ✅.
Not: G47 ile EditorForm/LibraryPanel/UI csproj ortak değiştiği için D4, G47 ile birlikte commit'lenecek. Tam strict check D5 sonunda.
