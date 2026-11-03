# G40 · Compositor: çok klip + görsel + dönüşüm + tuval + keyframe + maske + kamera; ışık lineer uzayda

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga B1 (G40 ‖ G49), K-033, K-036 |
| Bağımlılık | commit c164fe5 (G37 şema 2) |
| Boyut | büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Ortak kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız kendi görev dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, katmanlar, tuzaklar, test düzeni). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA 1 worker daha aynı klasörde çalışıyor (Dalga B1: G40 çok klipli çizim, G49 Projelerim + Kaydet). Dosya sahipliği aşağıdaki tabloda.
  Başkasının dosyasına DOKUNMA. "Ortak" dosyalarda yalnız EKLE (başkasının satırını değiştirme/silme) ve her düzenlemeden HEMEN ÖNCE dosyayı yeniden oku.
- Derleme öteki worker'ın yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse): 2–3 dk bekle, yeniden dene; onu düzeltmeye kalkma, raporda yaz.
  Kendi projeni ayrı derleyebilirsin: `dotnet build <proje.csproj>`.
- check.ps1'i yalnız işin sonunda çalıştır. Paralel koşular ortak %TEMP% klasörleri ve aynı anda ffmpeg yüzünden sahte KALDI verebilir: KALDI görürsen
  ilgili sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda belirt. Hız uyarıları (strict değil) kapı değildir.
- MyProject.UI.exe açıksa KAPATMA (öğrencinin olabilir); derleme kilitlenirse `-p:OutDir=<scratch>` ile derle ve raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA. Ağaçta commit dışı `MyProject.Effects\Glsl\` ve
  `tools\ShaderUiSandbox\GlslSamples.cs` var (rafta bir görev): dokunma, silme.
- Bilerek-boz kuralı: yazdığın her yeni kontrol grubunda en az bir "bilerek-boz" kontrolü olsun (bilinen KÖTÜ girdi kontrolden DÜŞMELİ, bilinen İYİ
  GEÇMELİ). Çıktıda adı "bilerek-boz:" ile başlasın.
- Oturum sınırına takılırsan yarım iş ağaçta kalır; BM aynı oturuma "kaldığın yerden devam" der. Bu yüzden büyük adımlar arasında derlenebilir durumda kal.

## Dosya sahipliği (Dalga B1)
| Görev | Yalnız o yazar |
|---|---|
| G40 Compositor | MyProject.Engine\Render\ (yeni Compositor dosyaları dahil), MyProject.Engine\Preview\ (PreviewPlayer.cs, PreviewAudio.cs), MyProject.Effects\EffectChain.cs (yalnız karışım/blend kısmı), MyProject.Video\ (gerekirse; ör. görsel okuma yoksa), tools\RenderSandbox, tools\EffectsSandbox (yalnız add/screen ışık efektlerinin altın kareleri: lightleak, shockring, sparks, speedlines), tools\VideoSandbox, tools\vfxcli\, docs\PROJE_BICIMI.md (yalnız yeni "Çizim (render)" bölümü) |
| G49 Projelerim + Kaydet | Database\ (yeni script), MyProject.Entities\, MyProject.DAL\, MyProject.BLL\, MyProject.UI\Editor\EditorForm.cs, MyProject.UI\Editor\Project\, MyProject.UI\Settings\, MyProject.UI\MainMenuExtras.cs, MyProject.UI\ altında YENİ Projects\ klasörü, tools\LibrarySandbox, tools\EditorUiSandbox, tools\ThemeUiSandbox |
| **Ortak (yalnız ekle, hemen önce yeniden oku)** | MyProject.Engine\EngineError.cs (yeni hata kodu sabitleri), MyProject.UI\UiTheme.cs (yeni belirteç), MyProject.UI\Controls\IconButton.cs (yalnız yeni glif sabiti) |
- Burada adı geçmeyen dosyaya (README.md, CLAUDE.md, check.ps1, MyProject.Engine'in Model\/Commands\/ProjectDocument*.cs'i, Effects\BuiltIn\, hocanın/öğrencinin
  giriş formları, PasswordHasher/AuthService/CurrentSession …) DOKUNMA; gerekirse raporda "BM'den istek" olarak yaz.
- G40, `RenderService.RenderFrameToPng(doc, effects, atMs, pngPath, maxHeight)` ve `RenderService.Export(...)` imzalarını DEĞİŞTİRMEZ (G49 küçük resim için çağırır).

## Görev
G37 proje belgesini şema 2'ye çıkardı (medya havuzu, video/ses/yazı izleri, klipler, tuval, Animatable keyframe, maske, kamera, grup) ama ÇİZİM hâlâ eski:
yalnız ilk videoyu baştan sona okuyup effects izini uyguluyor. Şimdi motor belgeyi gerçekten çizsin: bir anda etkin olan bütün klipler (video VE görsel/PNG),
dönüşümleriyle tuvale, alttan üste; klip efektleri; ayar katmanı (effects izi) altındaki her şeye; maske; kamera; keyframe'li değerler. Önizleme ve dışa aktarma
AYNI Compositor'u kullanır. Ayrıca ışık efektlerinin (blend add/screen) karışımı lineer ışık uzayında yapılır. Öğrenci bunları sonra zaman çizgisinden
(G43) kullanacak; bu görevde arayüz YOK, her şey komutlar (vfxcli/test) ile sınanır.

## Okunacak dosyalar
- docs\PROJE_BICIMI.md (şema 2'nin TEK tanımı: iz sırası, klip, Animatable, hız integrali, maske, kamera)
- MyProject.Engine\Model\ (Timeline.cs: ActiveAt, SourceMs, ClipEndMs, ProjectDurationMs; Animatable.cs; AnimPaths.cs; ProjectModel.cs), MyProject.Engine\ProjectDocument.cs
- MyProject.Engine\Render\ (Renderer.cs, RenderService.cs, EffectCache.cs, ThumbnailRenderer.cs), MyProject.Engine\Preview\PreviewPlayer.cs
- MyProject.Effects\EffectChain.cs (blend kısmı), MyProject.Effects\EnvelopeSpec.cs
- MyProject.Video\FrameReader.cs, FrameReadOutcome.cs, FrameWriter.cs (ses girdisi)
- tools\RenderSandbox (kalıp), tools\vfxcli (render/frame komutları)

## Ayrıntılar
### 1) Compositor (Engine\Render\, yeni)
Bir kare (ms) için sıra — tuval boyutu = belgenin `canvas`'ı (önizlemede ölçekli):
1. Tuvali `canvas.background` ile doldur.
2. `tracks` listesini baştan sona (ALTTAN ÜSTE) gez:
   - **video izi:** o anda etkin klip(ler) — `Timeline.SourceMs` ile kaynak kare (hız dahil) → klibin `effects`'i (klip efekti, yalnız o klibin pikselleri) →
     `crop` → `transform` (x,y = klip merkezinin tuvaldeki yeri 0–1; scale 1 = klip tuvale "sığdır" ölçeğinde; rotationDeg; flipH/V) → `opacity` ile SrcOver bindirme.
     `mask` varsa: bindirme alfası × maske(p).
   - **görsel klibi (media.kind = "image"):** PNG/JPG bir kez çözülür (Skia), klip süresince aynı kare; şeffaflık korunur (premultiplied alfa: kenarda koyu/açık hale OLMAMALI — test et).
   - **effects izi (ayar katmanı):** o ana kadar oluşmuş tuvale efekt zinciri (bugünkü Renderer mantığı). Öğenin `mask`'ı varsa: sonuç = mix(girdi, efektli, maske(p)).
   - ses ve yazı izleri: atla (ses G42, yazı G44).
3. **Kamera** en son: tüm tuvale tek matris (x,y kaydırma, zoom, rotationDeg; shake.amp>0 ise tohumlu, belirlenimli sarsıntı: `hash(kare, shake.seed)`, System.Random YOK).
4. Keyframe'li her sayı `Animatable` ile o ana göre değerlendirilir (öğenin yerel zamanı); efekt parametresi = keyframe değeri, zarf (uEnv) yine çarpan.
- Maske şekilleri: rect, ellipse; feather = kenar yumuşaklığı (smoothstep ile), invert. Maske SDF'i tek küçük SkSL (prelude'daki sdBox/sdCircle fikri) — yorumla: "SDF negatif = içeri, feather kadar yumuşak geçiş".
- **Çözünürlük:** dönüşüm ve px parametreleri tuval yüksekliğine göre (K-018 uScale); önizleme 480p ile dışa aktarma aynı GÖRÜNMELİ (oranlar).
- **Okuyucular:** her video klibi için ayrı FrameReader (aynı medya iki klipte kullanılırsa iki okuyucu olabilir). Sıralı ilerlemede okuyucu kare kare sürer;
  atlama/klip başlangıcında `-ss` ile yeniden açılır. Kare tamponları YENİDEN KULLANILIR (CLAUDE.md: döngüde kare boyutlu new byte[] yok). Bitince her okuyucu
  `Finish(expected)` ile denetlenir (G39 kuralı).
- **Hızlı yol (ZORUNLU):** belge "tek video klibi, 0'dan süre sonuna, speed 1, varsayılan transform, tuval = medya boyutu, kamera varsayılan, keyframe/maske yok" ise
  çıktı BUGÜNKÜ Renderer ile bayt bayt AYNI olmalı (bütün eski altın kareler ve RenderSandbox kontrolleri değişmeden geçer). En kolayı: Compositor bu durumda
  bugünkü yolu kullansın.

### 2) Işık efektleri lineer uzayda (EffectChain blend kısmı)
Bugün add/screen karışımı gamma (sRGB/BT.709 kodlu) değerlerle yapılıyor: 0,5 + 0,5 = 1,0 → orta tonlar fazla parlak, sert beyaz patlama. Doğrusu: iki katmanı
lineer ışığa aç (yaklaşık sRGB EOTF: c ≤ 0,04045 ? c/12,92 : ((c+0,055)/1,055)^2,4), topla/screen, geri kodla. Yorumda öğrenciye anlat: "0,5 gri gerçekte ~0,21 ışık;
0,21+0,21 = 0,43 → ekranda ~0,69: yumuşak parıltı, patlama değil".
- İki yöntemi ÖLÇ ve seç: (a) karışımı yapan küçük bir SkSL bileştirme shader'ı, (b) Skia'nın lineer renk uzaylı yüzeyi. Ölçüt: 1080p'de ışık efekti başına ek süre
  (hedef ≤ 15 ms/kare) ve belirlenimlilik. Ölçüm tablosunu rapora yaz.
- Yalnız add ve screen değişir; normal/multiply AYNI kalır. lightleak, shockring, sparks, speedlines altın karelerini güncelle (YALNIZ bu dört kod:
  `--update-golden lightleak,shockring,sparks,speedlines`) ve önce/sonra PNG'lerini %TEMP%\RenderSandbox\g40_linear_once_sonra_*.png olarak yan yana kaydet (BM bakacak).
- Yumuşak tavan (c/(1+k·c)) ve sıcaklık rampası BU görevde DEĞİL (G41).

### 3) Bağlantılar
- `Renderer`/`RenderService.RenderFrame*`/`Export`/`ThumbnailRenderer`/`PreviewPlayer` Compositor'u kullanır. Public imzalar aynı kalır.
- Dışa aktarma süresi = `Timeline.ProjectDurationMs`; boyut = tuval (dikey 1080x1920 dahil, çift sayı).
- **Ses (ara çözüm, G42'ye kadar):** belge "basit" ise (hızlı yol koşulu) bugünkü gibi kaynağın sesi kopyalanır. Değilse ses YAZILMAZ ve ExportResult.Warnings'e
  Türkçe uyarı: "Kesilmiş/çok klipli projede ses henüz dışa aktarılmıyor (ses karıştırıcı sonraki sürümde)". Önizleme sesi: basitse bugünkü gibi, değilse sessiz.
- PreviewPlayer: bugünkü tek okuyucu yerine Compositor (480p tuval). Tek render iş parçacığı kuralı (K-025) aynı. Oynatma hızı ölç: 2 video klibi + 2 efekt 480p'de
  ≥ 25 fps hedef (makinede ölç, rapora yaz; tutmazsa nedenini ölçerek yaz).
- vfxcli: `render`/`frame` şema 2 belgelerini çizer (ek komut gerekmez); docs\PROJE_BICIMI.md'ye kısa "Çizim (render)" bölümü: katman sırası, dönüşüm anlamı,
  maske formülü, kamera, lineer karışım, ses ara çözümü.

## Hedef değerler
- Hızlı yol: eski altın kareler bayt bayt aynı.
- Dönüşüm doğruluğu: 0,5/0,5 merkezli scale 0,5 klip tuvalin ortasında yarı boyutta (±1 px); rotationDeg 90 doğru yön; flipH ayna.
- Görsel: yarı saydam PNG kenarında hale yok (kenar piksellerinde koyu/açık şerit ≤ 2/255).
- Lineer karışım: 0,5 gri zemin + 0,5 gri add ışık → sonuç 0,69 civarı (±0,02); eski yol 1,0.
- Önizleme 2 klip + 2 efekt 480p ≥ 25 fps (ölçülen değer raporda).

## Testler (RenderSandbox ağırlıklı; çıktı %TEMP%\RenderSandbox)
- Şema 2 sentetik projeler (vfxcli ya da EditorSession komutlarıyla kur): iki video klibi art arda (kesme), üst üste (PiP, transform), görsel klibi, split + trim,
  speed 2, keyframe'li transform.x ve efekt parametresi, maske (rect/ellipse/feather/invert), kamera zoom + shake, klip efekti yalnız o klibe, effects izi altındaki her şeye.
  Her biri için beklenen piksel kontrolü (ham kare üzerinde, mp4 değil) + bir PNG şerit (BM bakacak).
- Belirlenimlilik: aynı belge iki kez → bayt bayt aynı kareler; kamera shake tohumlu.
- Okuyucu tamponları: 300 karelik dışa aktarmada yönetilen bellek artışı < 50 MB (GC.GetTotalMemory ile ölç).
- bilerek-boz: (a) yanlış katman sırası (ters gezinti) kontrolden DÜŞMELİ, (b) premultiplied alfa yanlış (straight sanılan) görsel hale kontrolünden DÜŞMELİ,
  (c) gamma uzayında toplama lineer kontrolden DÜŞMELİ.
- Eski RenderSandbox, EffectsSandbox (4 ışık hariç altın kareler değişmeden), EngineSandbox, EditorUiSandbox, McpSandbox geçer.

## Bitti sayılır
- [ ] Compositor: çok klip, görsel, dönüşüm, tuval, klip efekti, ayar katmanı, maske, kamera, keyframe — testli
- [ ] Hızlı yol bayt bayt aynı (eski altın kareler)
- [ ] Lineer ışık karışımı: ölçüm tablosu, 4 altın kare güncellendi, önce/sonra PNG
- [ ] Önizleme + dışa aktarma + küçük resim + vfxcli aynı Compositor'u kullanıyor; ses ara çözümü + uyarı
- [ ] docs\PROJE_BICIMI.md "Çizim (render)" bölümü
- [ ] check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, ölçüm tabloları (lineer yöntem, önizleme fps, bellek), check.ps1 özeti,
`git status --short`, PNG yolları, sorunlar, tahminler, BM'den istekler; öğrenciye 3–6 cümle "Ne öğrendik?" (katman sırası + dönüşüm matrisi; ışık neden lineer uzayda toplanır;
premultiplied alfa neden hale önler).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Hızlı yol gerçekten bayt bayt mı? (EffectsSandbox altın kareleri 4 ışık hariç değişmemeli.)
- Önce/sonra lineer PNG'lerine bak: parıltı yumuşadı mı, ışık kaybolmadı mı (çok sönükse G41'de yoğunluk ayarı).
- Önizleme fps ölçümü paralel yükte mi alındı? Strict check tek başına.
- Ses ara çözümü kullanıcıyı şaşırtmasın: G43 gelene kadar kullanıcı klip kesemiyor zaten.

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G40-b)
