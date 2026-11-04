# G50 · Eğri kütüphanesi + zarf v2 (yükseliş / tutma / sönüm ayrı eğri, ~30 Penner + özel Bezier, nabız)

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga B2 (G54 ‖ G50), K-037 (1), EKSIKLER C14 |
| Bağımlılık | commit fbedd6f (G37 Animatable, G38 sürüklenebilir zarf) |
| Boyut | orta-büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Ortak kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız kendi görev dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, katmanlar, tuzaklar, test düzeni). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA 1 worker daha aynı klasörde çalışıyor (Dalga B2: G54 GPU çizim, G50 eğri kütüphanesi + zarf v2). Dosya sahipliği aşağıdaki tabloda.
  Başkasının dosyasına DOKUNMA. "Ortak" dosyalarda yalnız EKLE (başkasının satırını değiştirme/silme) ve her düzenlemeden HEMEN ÖNCE dosyayı yeniden oku.
- Derleme öteki worker'ın yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse): 2–3 dk bekle, yeniden dene; onu düzeltmeye kalkma, raporda yaz.
  Kendi projeni ayrı derleyebilirsin: `dotnet build <proje.csproj>`.
- check.ps1'i yalnız işin sonunda çalıştır. Paralel koşular ortak %TEMP% klasörleri ve aynı anda ffmpeg yüzünden sahte KALDI verebilir: KALDI görürsen
  ilgili sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda belirt. Hız uyarıları (strict değil) kapı değildir.
  Hız ÖLÇÜMLERİN öteki worker çalışırken alınır: raporda "paralel yükte" diye işaretle (BM boş makinede yeniden ölçer).
- MyProject.UI.exe açıksa KAPATMA (öğrencinin olabilir); derleme kilitlenirse `-p:OutDir=<scratch>` ile derle ve raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA. Ağaçta commit dışı `MyProject.Effects\Glsl\` ve
  `tools\ShaderUiSandbox\GlslSamples.cs` var (rafta bir görev): dokunma, silme.
- Bilerek-boz kuralı: yazdığın her yeni kontrol grubunda en az bir "bilerek-boz" kontrolü olsun (bilinen KÖTÜ girdi kontrolden DÜŞMELİ, bilinen İYİ
  GEÇMELİ). Çıktıda adı "bilerek-boz:" ile başlasın.
- Eski davranış korunur: bugünkü bütün altın kareler (EffectsSandbox, RenderSandbox) ve eski proje/preset JSON'ları DEĞİŞMEDEN geçer/açılır.
  Bir altın kareyi güncellemen gerekiyorsa DUR, nedenini raporda "BM'den istek" olarak yaz; kendin güncelleme.
- Oturum sınırına takılırsan yarım iş ağaçta kalır; BM aynı oturuma "kaldığın yerden devam" der. Bu yüzden büyük adımlar arasında derlenebilir durumda kal.
- Arayüz işinde onayı PNG ile ver: `tools\Shared\ScreenCapture` (PrintWindow) ile koyu + açık temada `screen_*.png` (DrawToBitmap gerçek ekranı göstermeyebilir).

## Dosya sahipliği (Dalga B2)
| Görev | Yalnız o yazar |
|---|---|
| G54 GPU çizim | MyProject.Engine\Render\ (yeni Gpu\ alt klasörü dahil; EffectInstanceFactory.cs'in zarf satırları HARİÇ, aşağıya bak), MyProject.Engine\Preview\, MyProject.Engine\MyProject.Engine.csproj (yalnız paket başvurusu), MyProject.Effects\EffectChain.cs, MyProject.Effects\LinearBlend.cs, MyProject.Effects\CompiledEffect.cs (gerekirse), MyProject.UI\Editor\PreviewView.cs, MyProject.UI\Editor\FullscreenPreviewForm.cs, MyProject.UI\Export\ExportDialog.cs (yalnız "Tam doğru (CPU)" seçeneği + arka uç bilgisi), MyProject.UI\Editor\EditorForm.cs (yalnız PreviewPlayer'ı GPU tercihli oluşturan satır), tools\RenderSandbox, tools\vfxcli\ (yalnız `--gpu` bayrağı), YENİ tools\GpuBench\ (ölçüm konsolu; Sandbox DEĞİL, check.ps1'e girmez) |
| G50 eğriler + zarf v2 | MyProject.Effects\EnvelopeSpec.cs, YENİ MyProject.Effects\Easing.cs + CubicBezier.cs, MyProject.Effects\PresetValues.cs (zarf kısmı), MyProject.Effects\EffectDescriptor.cs (zarf kısmı), MyProject.Engine\Model\Animatable.cs (yalnız eğri: Eases/Progress/Validate), MyProject.Engine\ProjectDocument.cs (yalnız EnvelopeData), MyProject.Engine\ProjectDocument.Json.cs (yalnız zarf okuma/yazma), MyProject.Engine\ProjectDescriber.cs, MyProject.Engine\Commands\ (EffectCommands, TimelineCommands, CommandRegistry.Timeline: yalnız zarf/eğri şeması + yeni `listCurves` sorgusu), MyProject.UI\Presets\ParamPanel.cs (zarf kartı), MyProject.UI\Controls\EnvelopeGraph.cs, YENİ MyProject.UI\Controls\EasingGallery.cs + BezierEditor.cs, MyProject.UI\Editor\ItemInspector.cs (yalnız zarf JSON'u), MyProject.UI\Editor\Timeline\TimelineView.cs (yalnız EnvelopeJson + zarf alanlarının taşınması), MyProject.UI\Editor\EditorLibraryBridge.cs (zarf), docs\EFEKT_YAZMA.md (zarf bölümü), YENİ docs\LISANSLAR.md, tools\EffectsSandbox, tools\EngineSandbox, tools\PresetUiSandbox, tools\McpSandbox, tools\LibrarySandbox, tools\TimelineSandbox, tools\PackUiSandbox (bu dördü yalnız geri uyum düzeltmesi gerekirse) |
| **Ortak (yalnız ekle, hemen önce yeniden oku)** | MyProject.Engine\EngineError.cs (yeni hata kodu sabitleri), MyProject.UI\UiTheme.cs (yeni belirteç), MyProject.UI\Controls\IconButton.cs (yalnız yeni glif sabiti), docs\PROJE_BICIMI.md (G50: §4 "Eğriler" + zarf; G54: §8 "Çizim" altına yeni "GPU" alt bölümü — başkasının bölümüne dokunma), tools\EditorUiSandbox (her görev YENİ dosya ekler: G54Tests.cs / G50Tests.cs + Program.cs'e tek çağrı satırı; mevcut testleri değiştirme), MyProject.Engine\Render\EffectInstanceFactory.cs (yalnız G50, yalnız zarf JSON'unu kuran satırlar ~30–37; G54 bu satırlara dokunmaz) |
- Burada adı geçmeyen dosyaya (README.md, CLAUDE.md, check.ps1, Effects\BuiltIn\, Effects\_prelude, Engine\Model\Timeline.cs, hocanın/öğrencinin giriş formları,
  PasswordHasher/AuthService/CurrentSession, Database\, BLL\, DAL\ …) DOKUNMA; gerekirse raporda "BM'den istek" olarak yaz.
- Public imzalar korunur: `RenderService.RenderFrameToPng(...)`, `RenderService.Export(...)`, `PreviewPlayer(IEffectSource)`, `EnvelopeSpec.Evaluate(double)`,
  `Animatable.Progress(string,double)`, `Animatable.Evaluate(...)`. Yeni seçenekler aşırı yükleme (overload) ya da özellik olarak eklenir.

## Görev
Öğrencinin şikâyeti (aynen): "Zarfta başlangıç tipi değişmiyor, tutma hep düz; çok az eğri var, video editörlerinde çok daha fazlası var."
Bugün: EnvelopeSpec'te yükseliş sabit `1−(1−x)²`, tutma düz 1, yalnız sönüm eğrisi seçilebiliyor (exp/linear/smooth/bounce). Animatable (keyframe) 5 eğri
(linear/smooth/exp/step/bounce) ve onları EnvelopeSpec'ten ödünç alıyor. Hedef: TEK eğri kütüphanesi (Effects\Easing), zarfın yükselişi ve sönümü ayrı ayrı
seçilebilir eğri, tutmada isteğe bağlı nabız; ~30 Penner eğrisi + CSS tarzı özel Bezier; keyframe aynı kütüphaneyi kullanır; arayüzde eğri galerisi + Bezier
tutamakları. Eski projeler ve presetler bayt bayt aynı görünür ve aynı JSON'la kaydedilir.

## Okunacak dosyalar
- MyProject.Effects\EnvelopeSpec.cs, PresetValues.cs (zarf), EffectDescriptor.cs (zarf), TextHelp.cs (Closest: "bunu mu demek istediniz")
- MyProject.Engine\Model\Animatable.cs, MyProject.Engine\ProjectDocument.cs (EnvelopeData), ProjectDocument.Json.cs (zarf), Commands\EffectCommands.cs, CommandRegistry.Timeline.cs (setKeyframe)
- MyProject.UI\Presets\ParamPanel.cs (zarf kartı ~satır 500–590), MyProject.UI\Controls\EnvelopeGraph.cs, MyProject.UI\Controls\ScrubSlider.cs + SegmentedTabs.cs (kalıp)
- docs\EFEKT_YAZMA.md §3 "Zarf eğrileri", docs\PROJE_BICIMI.md §4

## Ayrıntılar
### 1) Effects\Easing.cs (+ CubicBezier.cs) — tek kütüphane
- `Easing.Progress(string name, double u)`: 0..1 ilerleme (u ≤ 0 → 0, u ≥ 1 → 1). `Easing.IsValid(name, out string error)`, `Easing.Names` (galeri sırası),
  `Easing.Describe(name)` (Türkçe tek cümle "gözle ne yapar").
- Penner ailesi: sine, quad, cubic, quart, quint, expo, circ, back, elastic, bounce × `in` / `out` / `inOut` → adlar `inQuad`, `outQuad`, `inOutQuad`, …
  (30 ad, küçük-büyük harf duyarlı, `ToLowerInvariant` ile kıyas YAPMA — ad tam eşleşir; yanlışta TextHelp.Closest ile öneri). Formüller glsl-easings (MIT) ile
  aynı matematik; back için s = 1,70158, elastic için kaynaktaki sabitler. Her formülün yanında Türkçe "gözle" yorumu (öğrenci öğreniyor: ör. "back = hedefi
  %10 aşıp geri döner, yaylı kapı gibi").
- Eski adlar AYNEN kalır ve aynı sonucu verir: `linear`, `smooth` (smoothstep), `exp` (bugünkü sönüm: E(x) = (e^(−ln100·x) − 0,01)/0,99; ilerleme = 1 − E),
  `bounce` (bugünkü: ilerleme = 1 − E(u)·|cos 3πu|), `step` (parça boyunca 0, sonda 1). Not: eski `bounce` ≠ Penner `outBounce`; ikisi de kalır, Describe farkı söyler.
- Özel Bezier: ad metni `cubic-bezier(x1, y1, x2, y2)` (CSS ile aynı yazım; InvariantCulture; boşluklar serbest). x1, x2 ∈ [0, 1]; y1, y2 ∈ [−1, 2].
  Çözücü gre/bezier-easing (MIT) algoritması C#'a: örnek tablo (11 nokta) + Newton–Raphson (eğim yeterliyse) + ikiye bölme; SABİT yineleme sayısı → belirlenimli.
  Ayrıştırılan eğri önbelleğe alınır (aynı metin her karede yeniden ayrıştırılmaz; önbellek iş parçacığı güvenli olmalı — render iş parçacığı + UI aynı anda çağırabilir).
- docs\LISANSLAR.md (yeni): glsl-easings ve bezier-easing için depo adresi, lisans (MIT), telif satırı ve MIT metni; dosya başında "bu projeye alınan açık kaynaklar" açıklaması.
  Kaynak dosyaların başına da tek satır `// Kaynak: <depo>, MIT (docs\LISANSLAR.md)`.

### 2) Zarf v2 (EnvelopeSpec + JSON)
JSON (efekt üst bilgisi, preset, proje öğesi — üçü de aynı biçim):
`"envelope": { "attackMs": 40, "holdMs": 120, "decayMs": 300, "curve": "exp", "attackCurve": "outQuad", "holdPulse": { "hz": 6, "depth": 0.4, "shape": "sine" } }`
- `curve` = SÖNÜM eğrisi (eski ad; anlamı değişmez). `attackCurve` yeni; yoksa `outQuad` (= bugünkü 1−(1−x)², aynı sonuç). `holdPulse` yeni; yoksa düz tutma.
  Üçü de Easing adlarından herhangi birini alır (cubic-bezier dahil).
- **Yazarken:** yeni alanlar YALNIZ varsayılandan farklıysa yazılır → eski belge aç-kaydet = bayt bayt aynı JSON.
- Değer: yükseliş = P_a(u); tutma = nabızsız 1, nabızlı `1 − depth·(0,5 − 0,5·cos(2π·hz·t))` (sine: tepeden başlar, depth kadar iner) ya da
  `1 − depth·(frac(hz·t) ≥ 0,5 ? 1 : 0)` (square: yanıp sönme); sönüm = v_son · (1 − P_d(u)), v_son = tutmanın son değeri (nabız ortasında bitse de sönüm
  SIÇRAMADAN başlar; nabızsızda v_son = 1 → bugünkü sonuç).
- Sınırlar: hz ∈ [0,5, 15], depth ∈ [0, 1], shape ∈ {sine, square}. Yorumda öğrenciye: "30 kare/sn'de saniyede 15'ten hızlı nabız görünmez, kareler arasına
  düşer (Nyquist: örnekleme hızının yarısı)". Sınır dışında Türkçe hata + geçerli aralık (PresetValues, EffectDescriptor ve proje okuyucusu aynı mesaj).
- Aşma: back/elastic zarfı 1'in üstüne/0'ın altına taşıyabilir. Zarf değeri (uEnv) sonda [0, 1,25] aralığına kırpılır (vuruşta en çok %25 "fazla" — punch).
  Keyframe'de kırpma YOK (transform.x'in hedefi aşıp dönmesi istenen şey) — TEK istisna: `speed` yolu değerlendirmede ≥ 0,1'e kırpılır (hız integrali
  "hız ≥ 0,1" varsayar; aşmalı eğri bunu bozmasın — test et).
- **Bayt aynılık:** eski 4 sönüm eğrisi + varsayılan yükseliş + nabızsız tutma için EnvelopeSpec.Evaluate BUGÜNKÜ ifadeleri AYNEN hesaplamalı (ör. sönümü
  1 − (1 − E(u)) diye çift çevirme: son bitte fark yapıp uEnv'i değiştirebilir). Yeni eğriler yeni dallardan geçer.

### 3) Keyframe (Animatable) — ORTAK kütüphane
- `Animatable.Progress` → `Easing.Progress`; `Animatable.Eases` bugünkü 5 adı tutar (geri uyum) ama `Validate` artık `Easing.IsValid` kullanır (30 Penner + cubic-bezier geçerli).
- Hız integrali: linear/step dışındaki her eğri bugünkü gibi 1 ms'lik şerit toplamıyla (değiştirme; yalnız yeni eğrilerle de doğru çalıştığını test et).
- Komutlar: setKeyframe `ease` şeması S.Enum yerine metin + açıklamada ad listesi ve `cubic-bezier(...)` örneği; yanlış adda hata + "bunu mu demek istediniz".
  setItem/addEffect zarf şemasına `attackCurve`, `holdPulse`. Yeni SORGU komutu `listCurves`: `[{ "name", "family", "kind": "in|out|inOut|classic|custom", "description" }]`
  (LLM/MCP eğri adlarını buradan öğrenir). McpSandbox komut sayısını/listesini sabit tutuyorsa güncelle.

### 4) Arayüz (ParamPanel zarf kartı) — CLAUDE.md arayüz kuralları, kit kontrolleri, UiTheme
- Kart düzeni: Yükseliş (ms) + [yükseliş eğrisi düğmesi], Tutma (ms) + Nabız (ToggleSwitch; açıkken Hz ve Derinlik ScrubSlider), Sönüm (ms) + [sönüm eğrisi düğmesi].
  Eğri düğmesi küçük eğri resmi + adını gösterir (bugünkü SegmentedTabs `DrawCurveIcon` fikri), tıklayınca galeri açılır.
- EasingGallery (yeni UserControl, açılır panel): satırlar = aile (Klasik: linear/smooth/exp/bounce/step, sonra 10 Penner ailesi), sütunlar = in / out / inOut;
  her hücrede eğri resmi; üstüne gelince hücrede küçük bir nokta eğri boyunca 1 sn'de kayar (hareketi gözle görmek için) + ipucu = Describe. Son hücre "Özel…" → BezierEditor.
  Klavye: oklar + Enter + Esc. Seçim anında ParamPanel değer değişikliği olayı (bugünkü OnEnvelopeChanged yolu).
- BezierEditor (yeni UserControl): kare alanda eğri, iki sürüklenebilir tutamak (P1, P2; x 0–1'e kıstırılır, y −1..2), dört sayı kutusu, `cubic-bezier(...)` metni
  (kopyalanabilir), hazır düğmeler: ease, ease-in, ease-out, ease-in-out (CSS değerleri). Sürükleme sırasında önizleme anında; bırakınca TEK geri al adımı.
- EnvelopeGraph: üç parçayı da gerçek eğrileriyle çizer (yükseliş eğrisi + nabızlı tutma + sönüm; aşmalı eğride 1'in üstü kırpma sınırıyla görünür);
  mevcut sürükleme tutamakları (G38) çalışmaya devam eder.
- TimelineView: tutma sürüklenince zarf JSON'u `attackCurve` ve `holdPulse`'ı KAYBETMEMELİ (bugün EnvelopeJson yalnız 4 alan taşıyor — düzelt). ItemInspector'ın
  zarf karşılaştırması/varsayılanları da yeni alanları kapsar. EditorLibraryBridge: preset kaydetme yeni alanları taşır.
- Ekran PNG'leri (koyu + açık): zarf kartı nabız açık, galeri açık (üstüne gelinmiş hücre), BezierEditor → %TEMP%\PresetUiSandbox\screen_g50_*.png (BM bakacak).

### 5) Belgeler
- docs\EFEKT_YAZMA.md "Zarf eğrileri": yeni alanlar, 35 adın tablosu (ad | formül kısa | gözle ne yapar), cubic-bezier yazımı, nabız, [0, 1,25] kırpma.
- docs\PROJE_BICIMI.md §4 "Eğriler": keyframe `ease` artık aynı listeden + cubic-bezier; `listCurves`. (§8'e dokunma: G54'ün.)

## Hedef değerler (testlerde sayıyla)
- Her eğri: P(0) = 0, P(1) = 1 (±1e-12). Her inOut: P(0,5) = 0,5 (±1e-12). in(u) = 1 − out(1 − u) (±1e-12, 200 örnek, her aile).
- Bilinen değerler: outCubic(0,5) = 0,875; inOutQuad(0,25) = 0,125; outBounce(0,5) = 0,765625; outBack(0,5) = 1,0876975 (±1e-6).
- cubic-bezier(0.25, 0.1, 0.25, 1) (CSS "ease") x = 0,5'te ≈ 0,8024 (±0,001); cubic-bezier(0,0,1,1) = linear (±1e-6, 200 örnek); cubic-bezier(0.42,0,0.58,1)(0,5) = 0,5 (±1e-6).
- Geri uyum: eski EnvelopeSpec.Evaluate'in kopyası testte referans; 4 eski eğri × 3 zarf × 10 000 örnekte yeni Evaluate ile BİT BİT eşit (double ==).
  Eski Animatable 5 eğrisi de aynı şekilde.
- Eski biçimli proje + preset + efekt üst bilgisi: aç → kaydet → bayt bayt aynı JSON. EffectsSandbox + RenderSandbox altın kareleri değişmeden geçer.
- Nabız: hz 6, depth 0,4, sine → tutma içinde en küçük 0,6 (±0,001), periyot 166,7 ms; hz 16 → hata "0,5–15".
- Bütün yerleşik efektler uEnv = 1,25'te küçük karede (160×90) sonlu, tamamen siyah olmayan çıktı verir (aşmalı zarf bir efekti bozmasın).

## Testler
- EffectsSandbox: Easing (yukarıdaki sayılar), EnvelopeSpec v2 (yükseliş eğrisi, nabız, v_son sıçramasızlık: sönümün ilk değeri tutmanın son değerine eşit ±1e-9,
  kırpma), JSON okuma/yazma + hata mesajları, uEnv 1,25 taraması.
- EngineSandbox: Animatable yeni eğrilerle, cubic-bezier keyframe, speed + outBack ≥ 0,1 kırpması ve SolveTime/Integrate tutarlılığı, setKeyframe yanlış ad → öneri,
  listCurves, eski belge aç-kaydet bayt aynı.
- PresetUiSandbox: zarf kartı (eğri seçimi → değer JSON'u), galeri klavye, BezierEditor sürükle → cubic-bezier metni, TEK geri al; screen_g50_*.png.
- EditorUiSandbox'a YENİ G50Tests.cs: zaman çizgisinde tutma sürükle → attackCurve/holdPulse korunuyor.
- bilerek-boz: (a) inOut simetrisi bilerek bozulmuş bir eğri (ör. inOutCubic'te yarı nokta kaydırılmış) simetri kontrolünden DÜŞMELİ; (b) eski sönümü 1−(1−E) diye
  hesaplayan sürüm (ya da başka küçük fark) bit-eşitlik kontrolünden DÜŞMELİ — kontrolün gerçekten bit yakaladığını göster; (c) TimelineView'in eski 4 alanlı
  EnvelopeJson'u "alan kaybı" kontrolünden DÜŞMELİ; (d) varsayılan alanları da yazan kaydedici "bayt aynı JSON" kontrolünden DÜŞMELİ.

## Bitti sayılır
- [ ] Easing: 30 Penner + 5 klasik + cubic-bezier; Describe Türkçe; LISANSLAR.md + kaynak satırları
- [ ] EnvelopeSpec v2: attackCurve, holdPulse, curve = sönüm; [0, 1,25] kırpma; eski sonuçlar bit bit aynı
- [ ] JSON: efekt üst bilgisi + preset + proje; yeni alanlar yalnız varsayılandan farklıysa; hata mesajları + öneri
- [ ] Animatable ortak kütüphanede; speed kırpması; komut şemaları + listCurves
- [ ] Arayüz: zarf kartı (iki eğri düğmesi + nabız), EasingGallery, BezierEditor, EnvelopeGraph üç parça; TimelineView/ItemInspector/Bridge alan kaybetmiyor
- [ ] screen_g50_*.png (koyu + açık)
- [ ] docs\EFEKT_YAZMA.md + docs\PROJE_BICIMI.md §4
- [ ] check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen/yeni dosyalar, ✅/❌, sayısal test sonuçları, geri uyum kanıtı (bit eşitlik + bayt aynı JSON),
check.ps1 özeti, `git status --short`, PNG yolları, sorunlar, tahminler, BM'den istekler; öğrenciye 3–6 cümle "Ne öğrendik?" (eğri = zamanın şekli: "in" yavaş başlar,
"out" yavaş biter; Bezier'in iki tutamağı neden eğriyi çeker; elastic/back neden aşar; Nyquist: neden çok hızlı nabız görünmez).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- BM kararları (öğrenciye söylendi): `curve` adı = sönüm olarak KALIR (alias yerine; en az değişiklik, eski okuyucular bozulmaz); yeni `attackCurve` + `holdPulse`;
  uEnv kırpma [0, 1,25]; keyframe'de kırpma yok (speed ≥ 0,1 hariç); eğri adları `inQuad/outQuad/inOutQuad` (easings.net'in "easeInQuad"inden "ease" atılmış; LLM tanır).
- Tutmada "titreşim" (tohumlu rastgele) YOK: EnvelopeSpec tohum bilmiyor; gerekirse G41'de efekt tarafında. Nabız yalnız sine/square.
- Penner eğrileri SkSL prelude'a bu görevde girmiyor (prelude G41'in).
- İncelemede bak: bit eşitlik testi gerçekten eski kodun KOPYASIYLA mı; aç-kaydet bayt aynı (TimelineSandbox/LibrarySandbox/PackUiSandbox değişmeden geçti mi);
  galeri PNG'si iki temada okunur mu (eğri çizgisi kontrastı); sürükleme tek geri al; McpSandbox listCurves.
- Öğrenci gerçek fareyle: preset ekranında yükseliş eğrisini outElastic yap → zaman çizgisinde oynat (vuruşta "zıplama"), nabız 6 Hz, Bezier tutamağı sürükle.

---

## WORKER RAPORU
_Worker raporu (G50):_

**Durum:** ✅ tüm maddeler yapıldı. check.ps1 çıkış 1 → tek KALAN EditorUiSandbox, nedeni sahte: ilk saniyede `...mp4` dosyasına "başka işlem kullanıyor" (G54 paralel koşu). Tek başına yeniden koşuldu: **TÜM KONTROLLER GEÇTİ (452)**. Öteki sandbox'lar check.ps1 içinde geçti (EffectsSandbox, EngineSandbox, PresetUiSandbox, RenderSandbox, TimelineSandbox, LibrarySandbox, PackUiSandbox, McpSandbox, VideoSandbox… hepsi; ayrıntı /tmp). Hız uyarıları (strict değil) kapı değil; ölçümler paralel yükte.

**Yeni dosyalar:** Effects\Easing.cs, CubicBezier.cs; UI\Controls\EasingGallery.cs (+EasingPopup), BezierEditor.cs, CurveButton.cs, CurveDrawing.cs; docs\LISANSLAR.md; tools\EffectsSandbox\Program.G50.cs, EngineSandbox\Program.G50.cs, PresetUiSandbox\Program.G50.cs, EditorUiSandbox\G50Tests.cs.
**Değişenler:** EnvelopeSpec (PulseSpec dahil), PresetValues, EffectDescriptor, Animatable, ProjectDocument(.Json), EffectInstanceFactory (zarf satırı → EnvelopeData.ToJson), EffectCommands, TimelineCommands, CommandRegistry.Timeline (+ListCurves), ParamPanel, EnvelopeGraph, ItemInspector, EditorLibraryBridge, TimelineView, ParamSweep, UiTheme (G50 belirteçleri), docs\EFEKT_YAZMA.md, PROJE_BICIMI.md §4, PresetUiSandbox.csproj (ScreenCapture linki), sandbox Program.cs'lere tek çağrı satırı.

**Sayılar:** Easing 35 ad; P(0)=0/P(1)=1 (±1e-12), inOut(0,5)=0,5, in=1−out(1−u) (199×10 aile) geçti; outCubic .875, inOutQuad(.25)=.125, outBounce(.5)=.765625, outBack(.5)=1,0876975, CSS ease(.5)≈0,8024, bezier(0,0,1,1)=linear. Nabız hz6/0,4 sine min 0,6±0,001; hz16 → "0,5–15"; v_son sıçramasız (64 durum); uEnv=1,25 taraması: bütün yerleşik efektler sonlu + siyah değil.
**Geri uyum kanıtı:** eski EnvelopeSpec.Evaluate kopyası ↔ yeni, 4 eğri×3 zarf×10 001 örnek **double == eşit**; eski Animatable 5 eğrisi 50 005 örnek bit eşit; eski belge/preset aç-kaydet bayt aynı JSON; altın kareler (Effects/Render) değişmedi.
**Bilerek-boz:** (a) bozuk inOutCubic simetriden düştü; (b) 1−(1−E) sürümü bit-eşitlikten düştü; (c) eski 4 alanlı EnvelopeJson alan kaybından düştü; (d) varsayılanı da yazan kaydedici bayt-aynıdan düştü; ek: 1e-15 kaydırılmış keyframe eğrisi, kırpmasız hız integrali, Bezier dışı sürükleme kırpması, eski JSON'dan nabız sızması.
**PNG:** %TEMP%\PresetUiSandbox\screen_g50_{envelope,gallery,bezier}_{dark,light}.png

**Sapmalar / BM'den istekler:**
1. Eğri düğmeleri ms satırının YANINDA değil hemen ALTINDAKİ satırda: yanına koyunca ScrubSlider 147 px'e düşüyor, mevcut EditorUiSandbox kapısı (≥200 px) kalıyordu.
2. `listCurves` komut listesinde değil: komutlar geri-al adımı açtığından `CommandRegistry.ListCurves()/ListCurvesJson()` statik sorgu olarak yazıldı. MCP/vfxcli'ye bağlamak (EditorSession / toolsfxmcp bana ait değildi) BM isteği; McpSandbox'a dokunulmadı.
3. Bilinmeyen sönüm eğrisi adı artık hata (eskiden sessizce exp).
4. docs\LISANSLAR.md glsl-easings telif satırı doğrulanamadı (ağ yok); depodaki LICENSE ile karşılaştırılsın.
5. Eski API korumak için ParamPanel.CurveTabs kartta görünmez kısa yol olarak kaldı (EditorUiSandbox'ın mevcut kontrolü için).
6. Nabız şekli arayüzde "Sinüs/Kare" sekmesi (görev yalnız Hz+Derinlik istemişti).
7. Öğrenci gerçek fareyle denemeli: yükseliş outElastic, nabız 6 Hz, Bezier tutamağı.

**git status --short:** G50 dosyaları + G54'ün dosyaları + planlama dosyaları (commit atılmadı).

**Ne öğrendik?** Eğri, zamanın şeklidir: "in" yavaş başlar ve hızlanır, "out" hızlı başlar ve yavaş biter. Bezier'de iki tutamak eğriyi kendilerine doğru çeker; tutamağı uzağa alırsan eğri o yöne daha çok bükülür. back ve elastic hedefi aşar çünkü formüllerinde geri çekme/salınım terimi var; bu yüzden zarfı 1,25'te kırpıyoruz. Nyquist: 30 kare/sn'de saniyede 15'ten hızlı nabız kareler arasına düşer, görünmez olur.

---

## BAŞMÜHENDİS İNCELEMESİ
**YARIM (BM Oturum 12, limit bitti; yeni BM sürdürecek).**
- ✅ BM strict check.ps1 TEK BAŞINA (G54 ile birlikte ağaçta): 13 sandbox GEÇTİ, çıkış 0, 453 sn. Worker'ın EditorUiSandbox KALDI'sı paralel koşu kaynaklıydı (sahte).
- ✅ Rapor okundu: geri uyum bit eşitliği eski kodun kopyasıyla; aç-kaydet bayt aynı; 4 bilerek-boz + ekleri.
- Sapma 3 ("bilinmeyen sönüm eğrisi artık hata, eskiden sessizce exp"): BM DB'ye baktı → EffectPresets 0 satır, kullanıcı efekti 0 → risk yalnız diskteki eski .vfxproj/.sksl dosyalarında.
  BM önerisi: KABUL (Türkçe hata + öneri, LLM için daha iyi); yeni BM bir eski .vfxproj'u açarak doğrulasın.
- Sahiplik dışı küçük: `MyProject.UI\Editor\ParamSweep.cs` değişti (zarf alanları; zararsız görünüyor — diff'e bak).
- **KALAN (yeni BM):** (1) PNG'lere bak: %TEMP%\PresetUiSandbox\screen_g50_{envelope,gallery,bezier}_{dark,light}.png (eğri çizgisi kontrastı iki temada, sıkışma).
  (2) `listCurves` yalnız statik `CommandRegistry.ListCurves()`; vfxcli (`curves`) + vfxmcp (`list_curves`) bağlantısı YOK → küçük G50-b ya da G46'ya.
  (3) docs\LISANSLAR.md: glsl-easings telif satırını depo LICENSE'ıyla doğrula (github.com/glslify/glsl-easings); Penner'ın özgün denklemleri BSD — teşekkür satırı ekle.
  (4) Sapma 1 (eğri düğmesi ms satırının altında) ve 6 (Sinüs/Kare sekmesi): kabul edilebilir, öğrencinin gerçek fare denemesinde sor.
  (5) Öğrenci gerçek fare: preset ekranında yükseliş outElastic → zaman çizgisinde oynat; nabız 6 Hz; Bezier tutamağı sürükle + Ctrl+Z tek adım; tutma sürükleyince eğri kaybolmuyor mu.
  (6) Sonra commit (G54 ile birlikte).
- **BM Oturum 13 (2026-11-04):** (1) ✅ screen_g50_* iki temada bakıldı: eğri kontrastı iki temada iyi, sıkışma yok. Küçük: galerinin "Klasik" satırı in/out/inOut sütun başlıklarının altında (5 hücre) → kafa karıştırabilir, §D cila.
  (3) ✅ LISANSLAR: bezier-easing telif satırı birebir doğru; glsl-easings LICENSE.md'de telif satırı YOK → belge düzeltildi (yazar Hugh Kennedy, package.json), Penner BSD teşekkürü eklendi.
  Eski proje: öğrencinin gerçek .vfxproj'ları yalnız `"curve": "exp"` içeriyor → sorunsuz açılıyor (vfxcli describe). Bilinmeyen ad (`expo_yanlis`) → INVALID_VALUE + path + geçerli adlar, çıkış 1 ✅.
  G50-b adayı (küçük): hata mesajında "bunu mu demek istediniz" yok ve "'expo_yanlis' Geçerli" arasında nokta eksik; + listCurves'ü vfxcli `curves` / vfxmcp `list_curves`'e bağla.
  KALAN: (4)(5) gerçek fare, (6) commit.

## G50-b KAPSAMI (BM Oturum 13, 2026-11-04 — öğrenci "başlat" deyince aynı oturuma SendMessage; K-039 parite kabul edildi)
1. **C22 taşan zarf çizgisi:** TimelineView efekt çubuğunda zarf çizgisi yuvarlak çubuk yoluyla kırpılsın (GraphicsPath + SetClip, sonra eski klibi geri koy); değer [0, 1,25] dışına çıkmasın.
   Seçim çerçevesi çizginin ÜSTÜNDE kalsın. Test: EditorUiSandbox'ta çubuğun yuvarlak köşe dışındaki piksellerinin şerit rengi olduğunu doğrula (outElastic, inBack, exp).
2. **C21 tekerlek:** ItemInspector ve ParamPanel'de imleç bir kaydırıcının/eğri düğmesinin/kartın üstündeyken de çıplak tekerlek paneli kaydırsın; Ctrl+tekerlek = değer adımı (ScrubSlider).
   ModernSlider panel içinde kullanılıyorsa çıplak tekerlekle DEĞER değiştirmesin (kaydırırken yanlışlıkla ayar bozulur). Kök nedeni GERÇEK tekerlekle bul (SendInput MOUSEEVENTF_WHEEL; PerformClick/OnMouseWheel çağırmak yetmez, bkz. ui-click-testing dersi).
   Test: EditorUiSandbox'ta SendInput tekerleği → AutoScrollPosition değişti + değer değişmedi.
3. **C20 tutma eğrisi:** `holdEndLevel` (0–1,25, varsayılan 1) + `holdCurve` (aynı eğri adları; varsayılan linear). Tutma boyunca güç 1 → holdEndLevel; sönüm holdEndLevel'den 0'a.
   holdEndLevel = 1 iken eski sonuçla BİT EŞİT. Nabız bu taban seviyesinin üstüne biner. Arayüz: Tutma satırının altında "Tutma sonu" kaydırıcı + "Tutma eğrisi" düğmesi (yalnız holdEndLevel ≠ 1 iken etkin).
   EFEKT_YAZMA + PROJE_BICIMI güncelle; EngineSandbox: geri uyum + aç-kaydet bayt aynı.
4. Hata mesajı: "bilinmeyen eğri 'x'." (nokta) + "bunu mu demek istediniz: outExpo?" (Levenshtein / büyük-küçük harf duyarsız eşleşme).
5. `listCurves` → vfxcli `curves` + vfxmcp `list_curves` (docs\VFXCLI.md, docs\MCP.md).
6. Galeri "Klasik" satırı: in/out/inOut başlıklarından ayrı dursun (başlık satırı Penner ailelerinin üstüne).

---

## WORKER RAPORU (G50-b)
**Durum:** ✅ 6 madde yapıldı. `check.ps1` çıkış 0 (13 sandbox GEÇTİ; EditorUiSandbox 482, EngineSandbox 333, PresetUiSandbox 91). Commit YOK. Hız uyarıları (strict değil) paralel yük yok ama strict ölçüm BM'de.

**Yapılanlar**
1. **C22 taşan çizgi:** TimelineView çubuk çizgisi yuvarlak gövde yoluna (1 px içeride) kırpılıyor (Save/SetClip/Restore), değer [0, 1,25]'e kıstırılıyor, seçim çerçevesi çizgiden sonra çiziliyor. Test: köşe pikselleri (outElastic/inBack/exp) şerit rengi; bilerek-boz: kırpmasız çizim köşe kontrolünden düştü.
2. **C21 tekerlek:** Kök neden: Windows tekerleği imlecin altındaki denetime değil ODAKLI pencereye yollar (ModernSlider deneyinde tekerlek odaktaki kaydırıcıya gitti, imleç altındakine gitmedi). Yeni `MyProject.UI\Controls\HoverWheel.cs` (IMessageFilter): kayıtlı köklerde (ItemInspector, ParamPanel) tekerleği imleç altındaki denetime yönlendirir. ScrubSlider: çıplak tekerlek bubbles→panel kayar, Ctrl+tekerlek değer adımı. ModernSlider: kaydırılan panel içindeyse çıplak tekerlek değer değiştirmez (Ctrl ile değiştirir); panel dışında eski davranış. Test: SendInput gerçek tekerlek (kaydırıcı / eğri düğmesi / kart üstünde panel kaydı, değer sabit, Ctrl+tekerlek adım); girdi düşerse yeniden gönderir, ekran kilitliyse BİLGİ ile atlar. 6 ardışık koşuda kararlı. Not: düzeltmesiz sürümün temiz ortamda KALDI verdiğini ayrıca gösteremedim (Claude penceresi ön plan kapıyordu); kanıt ModernSlider deneyi.
3. **C20 tutma eğrisi:** `holdEndLevel` (0–1,25, vars. 1) + `holdCurve` (vars. linear): EnvelopeSpec, EnvelopeData, JSON okuma/yazma (yalnız varsayılandan farklıysa), EffectDescriptor/PresetValues/proje, komut şemaları, ItemInspector, TimelineView.EnvelopeJson, EnvelopeGraph (tutma tutamağı seviyede), ParamPanel ("Tutma sonu" kaydırıcı + "Tutma eğrisi" düğmesi, seviye 1 iken pasif). Nabız tabanın üstüne biner (taban×nabız), sönüm tutma son seviyesinden başlar. Geri uyum: holdEndLevel=1 → eski Evaluate ile double == eşit (4 eğri×3 zarf×10 001); aç-kaydet bayt aynı. Bilerek-boz: 0,999999999999 seviyesi bit kontrolünden düştü; sönümü 1'den başlatan sürüm sıçramasızlıktan düştü; varsayılanı yazan kaydedici bayt kontrolünden düştü.
4. **Hata mesajı:** `bilinmeyen eğri 'x'. Bunu mu demek istediniz: outExpo? Geçerli adlar: …` (büyük/küçük harf yanlışı da öneri alır). Eski mesaja bakan 6 test güncellendi.
5. **listCurves:** `vfxcli curves`, `vfxmcp list_curves` (McpSandbox 9 araç + list_curves kontrolü). docs\VFXCLI.md, MCP.md.
6. **Galeri:** Klasik 2 satır başlıksız en üstte, in/out/inOut başlığı Klasik'in altında, Penner ailelerinin hemen üstünde (`HeaderRect`).
Belgeler: EFEKT_YAZMA.md zarf bölümü, PROJE_BICIMI.md §4.

**Sapmalar / sahiplik dışı dokunuşlar:** `HoverWheel.cs` (yeni), `ModernSlider.cs`, `EasingGallery.cs` (CurveButton/EnvelopeGraph ek alan), `tools\McpSandbox\Program.cs` (araç sayısı), `ItemInspector.ScrollHost` (test erişimcisi). Sınırlama: efekt tutma ortasından BÖLÜNÜRSE sağ kopyada tutma eğrisi baştan başlar (alanlar taşınır, faz kaymaz). `listCurves` hâlâ statik sorgu (komut listesinde değil).

**Yeni test dosyaları:** EditorUiSandbox `G50bTests.cs`, `G50bClipHold.cs` (hızlı yineleme: `G50B_ONLY=1 [G50B_PART=clip|hold|wheel]`), EffectsSandbox/EngineSandbox/PresetUiSandbox `Program.G50b.cs`.
**PNG:** `%TEMP%\PresetUiSandbox\screen_g50b_{envelope,gallery}_{dark,light}.png`, `%TEMP%\EditorUiSandbox\screen_g50b_timeline_Dark.png`.

**Öğrenci gerçek fareyle denesin:** (a) Tutma sonu 0,5 + tutma eğrisi outQuad → grafikte tutma tutamağı iner, oynatınca vuruş "yaslanır"; (b) outElastic/inBack yükselişli efekt zaman çizgisinde köşeden taşmıyor, seçince çerçeve üstte; (c) odak zaman çizgisindeyken imleç parametre panelinde (kaydırıcı/eğri düğmesi/kart) tekerlek → panel kayar, değer değişmez, Ctrl+tekerlek değer adımı; (d) galeride Klasik satırı başlıksız üstte; (e) `vfxcli curves`.

## BAŞMÜHENDİS İNCELEMESİ (G50-b, Oturum 13, 2026-11-04)
- BM strict check.ps1 TEK BAŞINA (%TEMP%\bm_g50b_check.txt): 12/13 GEÇTİ; tek KALDI PresetUiSandbox 13e (ThumbnailRenderer birleştirme: 20 istek → Ready 4, sınır ≤ 3).
  ThumbnailRenderer G50-b'de değişmedi; PresetUiSandbox tek başına 4 koşunun 4'ü GEÇTİ (Ready 2) → **zamanlamaya bağlı kırılgan test, G50-b'den değil.** Küçük iş: 13e'yi sağlamlaştır (sınır ya da beklemeli birleştirme ölçümü) → G39-b listesine.
- Rapor + HoverWheel okundu: yalnız kayıtlı köklerin altına yönlendiriyor, başka süreç/pencereye dokunmuyor ✅. Kök neden açıklaması (tekerlek odaklı pencereye gider) doğru.
- PNG: screen_g50b_envelope iki tema ✅ (tutma 1→0,5 iniyor, sönüm oradan), gallery ✅ (Klasik ayrı), timeline ✅ (çizgi yuvarlak gövdede kırpılı, çerçeve üstte). Cila (§D): eğri efekt adı yazısının altından geçiyor.
- KALAN: öğrenci gerçek fare (G54 + G50 + G50-b listeleri) → commit (Glsl\ + GlslSamples.cs HARİÇ).
