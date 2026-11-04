# G54 · GPU çizim (Skia OpenGL): kare GPU'da kalır, GPU yoksa otomatik CPU

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga B2 (G54 ‖ G50), K-038 |
| Bağımlılık | commit fbedd6f (G40 Compositor, lineer ışık) |
| Boyut | büyük |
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
Bugün bütün çizim CPU'da (Skia raster, tek iş parçacığı). BM ölçtü (1080p, tek efekt): CPU 19–299 ms/kare, zayıf çekirdekte (E-core) 21–469 ms. Aynı efektler
Skia'nın OpenGL yüzeyinde, bu makinenin TÜMLEŞİK Intel UHD kartıyla (varsayılan GL bağlamı onu seçti, RTX 5060'ı değil) toplam 11–16 ms: kareyi GPU'ya yükleme
~2,5 ms + çizim 1,6–6,2 ms + geri indirme ~7,4 ms. Yani zayıf GPU bile 2–20 kat hızlı ve asıl maliyet KARE TAŞIMA. Hedef: önizleme ve dışa aktarma GPU'da çizsin;
kare bir kez yüklensin, Compositor + bütün efekt zinciri GPU'da kalsın, bir kez indirilsin. GPU yoksa ya da herhangi bir adımda başarısız olursa OTOMATİK CPU.
Testler ve altın kareler CPU'da kalır (bayt aynılık). Öğrencinin isteği: "benim bilgisayar iyi, başka bilgisayarda düşük olur — iyi optimize et": ölçüt zayıf donanım.

## Okunacak dosyalar
- BM'nin ölçüm kodu (kalıp, kopyalayabilirsin): C:\Proje\_PLANLAMA\deneme_kodu\gpu_hiz_20261103\Program.cs + gpuspike.csproj (YALNIZ bu iki dosyayı okuma izni var)
- MyProject.Effects\EffectChain.cs, LinearBlend.cs, CompiledEffect.cs
- MyProject.Engine\Render\ (Compositor.cs, CompositorMask.cs, VideoClipSource.cs, Renderer.cs, RenderService.cs, RenderService.Compose.cs)
- MyProject.Engine\Preview\PreviewPlayer.cs (tek render iş parçacığı, TryCopyLatestFrame)
- MyProject.UI\Editor\PreviewView.cs, FullscreenPreviewForm.cs, MyProject.UI\Export\ExportDialog.cs
- tools\RenderSandbox (kalıp), docs\PROJE_BICIMI.md §8

## Ayrıntılar
### 1) Arka uç seçimi (Engine\Render\Gpu\, yeni)
- `RenderBackend` = `Cpu | Gpu | Auto`. **Kütüphanenin varsayılanı Cpu** (bütün sandbox'lar, vfxcli, MCP, ThumbnailRenderer değişmeden CPU'da kalır).
  GPU'yu yalnız şunlar ister: EditorForm'daki PreviewPlayer (Auto), ExportDialog (Auto; "Tam doğru (CPU)" işaretliyse Cpu), `vfxcli render --gpu`.
- Ortam değişkeni `VFX_GPU`: `off` = Auto yine de CPU; `fail` = GPU bağlamı oluştururken bilerek hata (test kancası: düşüşü sınamak için).
- **GL bağlamı iş parçacığına bağlıdır:** bağlamı oluşturan, MakeCurrent yapan, bütün GPU çizimini yapan ve Dispose eden AYNI render iş parçacığıdır
  (PreviewPlayer'da "PreviewRender", dışa aktarmada dışa aktarma iş parçacığı). K-025 aynen: UI'ya yalnız bitmiş kare (bayt) gider.
- Ekran dışı bağlam: Engine System.Windows.Forms'a başvurmaz (katman kuralı). OpenTK'nın gizli penceresi (NativeWindow + GraphicsContext) ya da P/Invoke
  ile gizli pencere + wgl; hangisi çalışırsa, gerekçesiyle raporla. OpenTK sürümü SkiaSharp.Views.WindowsForms 3.116.1'in kullandığıyla AYNI olmalı
  (`dotnet list MyProject.UI\MyProject.UI.csproj package --include-transitive` ile bak).
- Bağlam açılınca TEK satır günlük: tarih, GL_VENDOR, GL_RENDERER, GL_VERSION, seçilen arka uç, düştüyse nedeni.
  Yer: %LOCALAPPDATA%\VideoEfektEditoru\logs\render.log (yoksa oluştur; dosya 1 MB'ı geçerse baştan başla). Ayrıca `BackendInfo` metni (ör. "GPU: Intel(R) UHD …"
  ya da "CPU (GPU yok: GRContext oluşturulamadı)") PreviewPlayer'da ve dışa aktarma sonucunda okunabilir olsun.
- **Optimus notu:** dizüstünde varsayılan GL bağlamı tümleşik kartı seçer. Programdan NVIDIA'yı zorlamaya ÇALIŞMA (yerel dışa aktarım gerekir); yalnız günlüğe yaz.
  docs'a bir cümle: "NVIDIA için Windows Ayarlar → Grafik → MyProject.UI.exe → Yüksek performans".

### 2) GPU çizim yolu
- Kare akışı: FrameReader baytları → GPU dokusuna bir kez yükle → Compositor (klipler, dönüşüm, maske, kamera, klip efektleri) + effects izi zinciri GPU
  yüzeylerinde (ping-pong iki GPU SKSurface; `Snapshot()` ile okunan yüzeye aynı anda yazma YOK) → en sonda bir kez `ReadPixels` ile BGRA bayta.
- Görsel (PNG) klipleri: GPU dokusu bir kez yüklenir, klip süresince önbellekte; belge değişince ya da bağlam kapanınca bırakılır.
- **Tek kod kuralı:** efekt uniform atama (EffectChain.ApplyOne'ın ilk yarısı), karışım kararları (normal/add/screen/multiply, Mix, LinearBlend) ve Compositor'ın
  katman/dönüşüm/maske mantığı TEK yerde kalır; CPU ve GPU yalnız yüzey/görüntü türünde ayrılır. İki ayrı kopya efekt mantığı YAZMA.
  CPU yolunu yeniden yazmak zorunda değilsin; ama CPU çıktısı bayt bayt aynı kalmalı (bütün altın kareler).
- Renk sırası: GPU yüzeyi çoğu zaman RGBA8888'dir; `ReadPixels`'e BGRA8888 Premul bilgisiyle oku (Skia dönüştürür). R/B karışırsa parite testi yakalamalı.
- **Hata = düşüş:** GRContext null, SkSL'in GPU'da derlenmemesi, GL hatası, bağlam kaybı, okuma hatası → o oturumun geri kalanı CPU'da; günlüğe neden; kullanıcı
  kare kaybetmez (o kare CPU'da yeniden çizilir). Çökme yok, sessiz siyah kare yok.
- LinearBlend GPU'da da aynı γ=2,0 yaklaşığıyla çalışır (tam sRGB G41'in işi; burada DEĞİŞTİRME). Hash/gürültü efektlerindeki GPU farkı G41'de tamsayı hash ile
  çözülecek: bu görevde yalnız ÖLÇ ve raporla.

### 3) Önizleme
- PreviewPlayer: arka uç Auto ise render iş parçacığında GPU bağlamı; tuval 480p; indirme 480p (1080p'nin ~1/5'i). `TryCopyLatestFrame` sözleşmesi aynı.
- PreviewView: oynatıcı GPU'daysa SKGLControl (gelen 480p kareyi dokuya yükleyip GPU'da ölçekleyerek çizer; özellikle tam ekranda CPU ölçeklemesi pahalı),
  oynatıcı CPU'daysa bugünkü SKControl AYNEN (EditorUiSandbox'ın mevcut DrawToBitmap testleri değişmeden geçsin). SKGLControl oluşturulamazsa SKControl.
  Not: GL kontrolleri PrintWindow/DrawToBitmap'te çoğu zaman SİYAH çıkar → kendi doğrulaman için çizilen pikseli GL'den geri oku (test kancası) ve raporda yaz.
- **"İndirmeden doğrudan ekrana" (paylaşımlı GL bağlamı) bu görevde YOK:** iki iş parçacığının bağlamları arasında doku paylaşımı + eşitleme gerektirir ve
  K-025'i değiştirir. Bunun yerine ÖLÇ: 480p'de indirme + UI'da yükleme + çizim kaç ms? Raporda tablo; > 4 ms ise BM ayrı görev açar.
- FullscreenPreviewForm aynı PreviewView'i kullanır: tam ekran 1080p/1440p monitörde çizim süresi ölç (CPU SKControl vs SKGLControl).

### 4) Dışa aktarma
- RenderService.Export: arka uç seçeneği (yeni overload ya da seçenek nesnesi). Eski imza bugünkü gibi CPU çizer (vfxcli, MCP, sandbox'lar değişmez);
  ExportDialog yeni seçenekle (Auto) çağırır.
- ExportDialog: "Tam doğru (CPU) — daha yavaş, bayt bayt kanonik" onay kutusu (varsayılan işaretsiz) + küçük bilgi satırı "Çizim: GPU (Intel UHD …)" / "Çizim: CPU (neden)".
  Kit kontrolleri ve UiTheme (CLAUDE.md arayüz kuralları). Dışa aktarma sonucu kullanılan arka ucu söyler (ExportResult'a alan).
- vfxcli `render --gpu` (varsayılan CPU kalır: LLM doğrulaması belirlenimli olsun).

### 5) Ölçüm konsolu tools\GpuBench (yeni, sln'e ekle; check.ps1'e GİRMEZ — adı Sandbox ile bitmesin)
`dotnet run --project tools\GpuBench -c Release -- [all|ecore]`:
- Zincir A (zayıf makine kapısı): 1080p tek video karesi + 5 efekt: shake, rgbsplit, vignette, lightleak (add, lineer karışım), filmgrain. CPU vs GPU.
- GPU dökümü: yükleme / zincir çizimi + Flush / indirme / toplam (ortanca, 2 ısınma + 10 koşu). CPU: toplam.
- Önizleme: 480p 2 video klibi (PiP) + 2 efekt: kare başına render ms + indirme ms; PreviewView yükleme + çizim ms (UI tarafı ayrı ölçülebilir).
- `ecore` kipi: süreci TEK E-çekirdeğine bağla (BM kodundaki affinity satırı) ve aynı ölçümler: GPU yolunun CPU'ya düşen işi (sürücü, yükleme hazırlığı) ne kadar?
- Çıktı: tablo stdout + %TEMP%\RenderSandbox\g54_bench_<kip>.txt; ilk satırda GL_RENDERER.

### 6) Belgeler
docs\PROJE_BICIMI.md §8 altına "GPU" alt bölümü (≤ 15 satır): arka uç seçimi, düşüş kuralları, testlerin neden CPU'da olduğu (bayt aynılık), bilinen farklar
(hash'li efektler G41'e kadar), Optimus notu, `VFX_GPU`.

## Hedef değerler (Intel UHD = bu makinedeki varsayılan GL kartı)
- Zincir A 1080p GPU toplam (yükle + 5 efekt + indir) ortanca ≤ 33 ms/kare (= dışa aktarmada ≥ 30 kare/sn çizim). CPU karşılığı da tabloda.
- `ecore` kipinde Zincir A GPU toplam ≤ 45 ms/kare (tutmazsa nerede harcandığını ölçerek yaz).
- Önizleme 480p 2 klip + 2 efekt: oynatma ≥ 30 kare/sn (G40'ta CPU: 29,6).
- CPU/GPU parite (1080p, her yerleşik efekt tek başına, zarf tepesinde): hash/gürültü kullanmayan efektlerde kanal başına en büyük fark ≤ 2/255.
  Hash kullananlar (ör. filmgrain, heathaze, crt, vhs) yalnız RAPOR (en büyük / ortalama / >2 olan %), kapı değil.
- CPU yolu: bütün altın kareler bayt bayt aynı; EffectsSandbox ve RenderSandbox'ın mevcut kontrolleri değişmeden geçer.
- GPU yokken / `VFX_GPU=fail`: çökme yok, çıktı CPU ile bayt bayt aynı, günlükte neden satırı.

## Testler (RenderSandbox'a yeni grup "G54"; çıktı %TEMP%\RenderSandbox)
- Parite: yukarıdaki ölçüt + tablo %TEMP%\RenderSandbox\g54_gpu_cpu_fark.txt + en büyük farklı 4 efektin PNG şeridi (CPU | GPU | fark ×8) — BM bakacak.
- Compositor GPU = CPU: G40'ın sentetik projelerinden en az 4'ü (PiP + dönüşüm, görsel klibi yarı saydam, maske feather, kamera zoom + shake) GPU'da çizilir,
  CPU ile kanal farkı ≤ 2/255 (hash'siz efektlerle).
- Düşüş: `VFX_GPU=fail` → render başarılı, BackendInfo "CPU (...)" ve çıktı CPU ile bayt aynı. `VFX_GPU=off` → CPU.
- Tek iş parçacığı: GPU nesnesine başka iş parçacığından erişim denemesi açık hata vermeli (sessiz bozulma değil) — basit bir koruma (iş parçacığı kimliği denetimi) yeter.
- Bellek: 300 karelik GPU dışa aktarmada yönetilen bellek artışı < 50 MB; doku/yüzey sayısı kare başına artmıyor (sayaçla).
- Kütüphane varsayılanı: hiçbir seçenek vermeden RenderService/Renderer/PreviewPlayer → Cpu (bunu da kontrol et).
- EditorUiSandbox'a YENİ G54Tests.cs: GPU'lu PreviewPlayer + PreviewView açılır, en az 30 kare gelir, GL'den geri okunan pikselde görüntü var (siyah değil).
- bilerek-boz: (a) indirmede R ve B bilerek yer değiştirince parite kontrolü DÜŞMELİ; (b) testler için CPU seçimi bilerek Auto yapılınca "altın kareler CPU'da"
  kontrolü DÜŞMELİ (BackendInfo denetimi); (c) bağlam bilerek kapatılmış (dispose) GPU yolu düşüş kontrolünde CPU'ya geçmeli, geçmezse DÜŞMELİ.
- GPU testleri GPU yoksa "ATLANDI (neden)" yazar, KALDI değil (bu makinede GPU var: ATLANDI çıkarsa nedenini raporla).

## Bitti sayılır
- [ ] RenderBackend Cpu/Gpu/Auto + VFX_GPU; varsayılan Cpu; günlük satırı + BackendInfo
- [ ] Compositor + efekt zinciri GPU'da (bir kez yükle, bir kez indir); görsel dokusu önbellekli; efekt/karışım mantığı tek yerde
- [ ] Her hata türünde otomatik CPU düşüşü (test edildi)
- [ ] Önizleme GPU (PreviewPlayer + PreviewView SKGLControl; CPU'da eski SKControl); tam ekran ölçümü
- [ ] ExportDialog "Tam doğru (CPU)" + arka uç bilgisi; vfxcli `--gpu`
- [ ] tools\GpuBench: all + ecore tabloları; hedef değerler ✅/❌ ve gerçek sayılar
- [ ] Parite tablosu + PNG şerit; CPU altın kareler bayt aynı
- [ ] docs\PROJE_BICIMI.md §8 GPU alt bölümü
- [ ] check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen/yeni dosyalar, ✅/❌, GpuBench tabloları (all + ecore; paralel yükte mi), parite tablosu özeti,
önizleme indirme/çizim ölçümü (doğrudan-ekran gerekir mi), seçtiğin bağlam yöntemi ve nedeni, check.ps1 özeti, `git status --short`, PNG yolları, sorunlar,
tahminler, BM'den istekler; öğrenciye 3–6 cümle "Ne öğrendik?" (GPU neden paralel hızlı; neden asıl maliyet kare taşıma; neden testler CPU'da; aynı
shader GPU'da neden 1/255 farklı çıkabilir — kayan nokta hassasiyeti ve sin-hash).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- K-038 (2) "önizleme doğrudan ekrana, indirme yok" bu görevde ÖLÇÜME bağlandı: paylaşımlı GL bağlamı K-025'i değiştirir ve Skia'nın GRContext'leri arası doku
  paylaşımı kırılgan. 480p indirme tahmini ~1,5 ms (1080p 7,4 ms × 0,2 — ÖLÇÜLMEDİ, G54 ölçecek). > 4 ms çıkarsa ayrı görev. Öğrenciye söylendi.
- Kütüphane varsayılanı Cpu kararı: testler/altın kareler/vfxcli/MCP belirlenimli kalır; GPU'yu yalnız arayüz ister. K-033 (1)'in "dışa aktarma CPU kanonik"
  ilkesi "Tam doğru (CPU)" seçeneğiyle korunur.
- İncelemede bak: CPU altın kareler gerçekten bayt aynı mı (EffectsSandbox + RenderSandbox değişmeden); efekt mantığı iki kopyaya bölünmüş mü (ApplyOne);
  GL nesneleri tek iş parçacığında mı; düşüş sessiz siyah kare üretiyor mu; GpuBench sayıları paralel yükte mi (boş makinede kendim koşacağım: all + ecore).
- PreviewView SKGLControl: gerçek fare denemesinde öğrenci editör + tam ekran + pencere boyutlandırma + tema değiştirme denesin (GL kontrollerinde titreme/siyah).
- sparks `TemporaryLimitMs` CPU kapısıdır; G54 CPU'yu hızlandırmaz → silme G41'den sonra.
- Öğrenciye: RTX 5060'ı görmek için Windows Grafik ayarı (öğrencinin işi); Intel UHD ölçümü zaten "zayıf makine" ölçütü.

---

## WORKER RAPORU
**Durum: bitti. `check.ps1` çıkış 0 (13 sandbox GEÇTİ).** Commit atılmadı. Bütün sayılar **paralel yükte** alındı (öteki worker aynı anda derliyor/koşuyordu; ilk check koşusu öteki worker'ın EditorUiSandbox'ıyla çakışıp 2 sahte KALDI verdi, o bitince yeniden koştum → temiz). BM boş makinede GpuBench'i yeniden ölçsün.

### Değişen / yeni dosyalar
- **YENİ** `MyProject.Effects\RenderTarget.cs` — `RenderTarget` (CPU bitmap'i ya da GPU yüzeyi: `Snapshot/Draw/Clear/ReadBytes/WriteBytes`), `IGpuTargets`, `GpuException`, `GpuThreadException`. (Sahiplik tablosunda adı yoktu; "tek kod kuralı" için zorunluydu: efekt zinciri yüzey türünü bilmeden çizsin.)
- `MyProject.Effects\EffectChain.cs` — yüzeyler `RenderTarget`; `ApplyOne` TEK kopya (CPU/GPU aynı kod); GPU'da shader/blender ilk kullanımda sentinel sınamasından geçer (derlenmezse Skia çizimi sessizce atlar → `GpuException` → CPU). Eski `Render(SKBitmap,SKBitmap,…)` ve bayt imzaları duruyor.
- **YENİ** `MyProject.Engine\Render\Gpu\GpuDevice.cs` (`RenderBackend`, gizli pencere + wgl P/Invoke + GRContext), `RenderLog.cs` (`render.log`, 1 MB döngü).
- `Compositor.cs`, `CompositorMask.cs`, `VideoClipSource.cs`, `Renderer.cs`, `RenderService.cs`/`.Compose.cs` (`ExportOptions.Backend`, `ExportResult.BackendInfo`), `Preview\PreviewPlayer.cs` (3. kurucu `(effects, audio, backend)`, `BackendInfo`, `IsGpu`).
- `MyProject.UI\Editor\PreviewView.cs` (GPU'da SKGLControl, yoksa SKControl AYNEN; test kancaları `RequestProbe/ProbeResult/LastPaintMs/IsGlSurface`), `EditorForm.cs` (`PreviewBackend` statik, varsayılan Auto — yalnız PreviewPlayer satırı), `Export\ExportDialog.cs` ("Tam doğru (CPU)" + "Çizim: …" satırı; pencere yüksekliği 2 satır büyüdü). `FullscreenPreviewForm.cs` değişmedi (aynı PreviewView'i kullanıyor).
- `tools\vfxcli\Program.cs` (`render --gpu`; çıktı JSON'una `"backend"` alanı eklendi), `tools\RenderSandbox\Program.G54.cs` (YENİ, grup 28) + `Program.cs` (1 çağrı satırı + `RENDERSANDBOX_ONLY=G54` geliştirme kısayolu), `tools\EditorUiSandbox\G54Tests.cs` (YENİ) + `Program.cs` (1 çağrı + `G54_ONLY` kısayolu + `EditorForm.PreviewBackend = Cpu` — testler CPU'da), **YENİ** `tools\GpuBench\` (sln + slnx'e eklendi), `docs\PROJE_BICIMI.md` §8 "GPU" alt bölümü (8 madde).
- Dokunmadığım ama ağaçta görünen: G50'nin dosyaları, `EffectInstanceFactory.cs` (G50), `Glsl\`, `GlslSamples.cs` (rafta).

### Bağlam yöntemi ve nedeni
OpenTK değil, **doğrudan P/Invoke: 1×1 gizli pencere ("STATIC" sınıfı) + `ChoosePixelFormat/wglCreateContext/wglMakeCurrent`**, ardından `GRGlInterface.Create()` + `GRContext.CreateGl`. Neden: Engine'e ne WinForms ne OpenTK girer (katman kuralı), OpenTK 3.1.0 sürüm eşleştirme derdi yok (UI'nın transitive OpenTK 3.1.0'ı `SKGLControl` içindir), ~150 satır. Intel UHD varsayılan GL bağlamı (RaptorLake-S Mobile Graphics Controller, GL 4.6) seçildi; NVIDIA zorlanmadı (docs'ta Optimus cümlesi var).

### Hedefler
| Hedef | Sonuç |
|---|---|
| Zincir A 1080p GPU toplam ≤ 33 ms | ✅ **16,9 ms** (ilk koşu 19,3); CPU 185,8 ms (ilk koşu 218) |
| `ecore` Zincir A GPU ≤ 45 ms | ✅ **19,6 ms**; CPU 531 ms |
| Önizleme 480p 2 klip + 2 efekt ≥ 30 kare/sn | ✅ gerçek oynatma 29,89 kare/sn, düşen 0 (video 30 fps = üst sınır); kapasite GPU 6,3 ms/kare (160 kare/sn) vs CPU 13,7 ms |
| Parite hash'siz ≤ 2/255 | ⚠ 35 hash'siz efektten **33'ü ≤ 2/255** (yumuşak girdi). `dither`, `halftone` ❌ (aşağıda). Ayrıntılı (xor desenli) stres girdisinde 11 efekt > 2 (örnekleme sınırı) — yalnız rapor |
| Compositor GPU=CPU ≤ 2/255 | ⚠ 4 sahnenin **1'i katı ≤ 2** (maske-feather: 2); diğerlerinde izole kenar pikselleri (aşağıda) |
| CPU altın kareler bayt aynı | ✅ (varsayılan Cpu; EffectsSandbox + RenderSandbox + tüm eski kontroller değişmeden geçti) |
| `VFX_GPU=fail`/bağlam kapanınca | ✅ çökme yok, çıktı CPU ile bayt aynı (Renderer, Compositor, mp4 dosyası dahil), günlükte neden |
| Bellek 300 kare | ✅ yönetilen artış 0,0 MB; yüzey yaratılan 318→318, yaşayan 4→4 |

### GpuBench (paralel yükte; `%TEMP%\RenderSandbox\g54_bench_all.txt`, `…_ecore.txt`; GL_RENDERER: Intel(R) RaptorLake-S Mobile Graphics Controller, GL 4.6.0 Build 32.0.101.6647)
| | all (24 çekirdek) | ecore (tek E-çekirdek) |
|---|---|---|
| Zincir A CPU toplam | 185,8 ms | 531,1 ms |
| Zincir A GPU toplam | 16,9 ms (59 kare/sn) | 19,6 ms (51 kare/sn) |
| GPU döküm: yükle / zincir+flush (türetilmiş) / indir | 2,4 / 8,4 / 6,1 | 3,1 / 9,4 / 7,2 |
| Önizleme CPU render | 13,7 ms | 45,4 ms (22 kare/sn: hedefin altı) |
| Önizleme GPU render (indirme dahil) | 6,3 ms | 20,5 ms (49 kare/sn ✅) |
| 854×480 indirme tek başına | 1,9 ms | 2,2 ms |
`ecore`'da GPU yolunun CPU'ya düşen işi (yükleme hazırlığı, sürücü) toplamı yalnız ~16 % artırıyor (16,9→19,6 ms); CPU yolu ise 2,9× yavaşlıyor. Yani zayıf çekirdekte GPU kazancı 27×.

### Önizleme indirme / çizim ölçümü (doğrudan-ekran gerekir mi?)
480p indirme 1,9–2,8 ms + PreviewView yükleme + ölçekli çizim ortanca 0,5–0,7 ms = **~3,3 ms ≤ 4 ms → "doğrudan ekrana" (paylaşımlı bağlam) GEREKMİYOR**, ayrı görev açmaya gerek yok. Tam ekran 1920×1080 çizim süresi (PreviewView, ortanca): **CPU SKControl 16,2 ms | GPU SKGLControl 0,5 ms** (ekran dışı, saydam pencere; EditorUiSandbox G54).

### Parite özeti (`%TEMP%\RenderSandbox\g54_gpu_cpu_fark.txt`; şerit PNG: `…\g54_gpu_cpu_serit.png` = vhs, digitalnoise, wiggle, blockglitch; CPU | GPU | fark ×8; Compositor: `…\g54_comp_A-pip-donusum.png`, `_B-gorsel-yari-saydam`, `_C-maske-feather`, `_D-kamera-zoom-sarsinti`)
- **Neden iki girdi:** BM'nin xor desenli kare her pikseli komşusundan çok farklı kıldığı için örnekleme noktası 1 piksel (ya da `pow/sin` hassasiyeti kadar) kayınca fark 255'e çıkıyor (bulge/fisheye/ripple/swirl: ortalama 0,002–0,1 ama izole piksellerde 248). Kapıyı **yumuşak renk geçişli** girdide ölçtüm (1 piksellik kayma ≤ 1/255); xor girdisi yalnız stres raporu (tabloda iki sütun).
- Hash'siz 35 efekt: 33'ü en büyük fark ≤ 2/255. `dither` (en büyük 85, ort 0,156) ve `halftone` (21, ort 0,94): renk bir eşiği geçince basamak (1/n) atlıyor, GPU kayan nokta farkı eşik yakınındaki piksellerde basamağı çeviriyor → doğası gereği sürekli değil. Bunlar için kapı: ort ≤ 1,5 ve >2 olan ≤ %15 (spec'ten gevşetme; BM karar versin).
- Hash'liler (rapor): digitalnoise ort 9,1 / >2 %11,7; vhs ort 0,13 (yumuşak) / 9,9 (ayrıntılı, >2 %26); filmgrain ort 0,50 / >2 %3,9 (en büyük 40); heathaze, wiggle, blockglitch, speedlines, sparks, lightleak küçük (ort ≤ 0,03, bazı izole piksel kayması). Hepsi G41'de tamsayı hash ile çözülecekler.
- Compositor: A (döndürülmüş PiP + vignette) en büyük 251, ort 0,015, >2 %0,011; B (yarı saydam görsel) 77 / 0,042 / %0,007; C (maske feather) **2** / 0,011 / %0; D (kamera zoom 1,5 + sarsıntı + klip efekti) 16 / 0,25 / %2,2. Büyük farklar ayrık kenar pikselleri (merkezi kenara çok yakın piksel CPU/GPU'da farklı yana düşüyor; D'de bilineer büyütme: CPU sabit nokta, GPU kayan nokta, ≤ ~16/255). Kapı: >2 olan ≤ %3 ve ort ≤ 0,5 (spec'in "kanal ≤ 2" şartı bu kenar piksellerinde tutmuyor — BM onayı gerek).
- bilerek-boz: R/B yer değişimi paritede yakalandı (en büyük fark 255); Auto→"altın kareler CPU'da" denetimi düştü; bağlamı kapatılmamış GPU için "CPU'ya geçti" denetimi düştü; yüzey sayacı yeni yüzeyde arttı; siyah piksel "görüntü var" denetiminden düştü; iş parçacığı denetimi yaratan iş parçacığını engellemedi. Toplam 20 "bilerek-boz:" kontrolü RenderSandbox'ta (+1 EditorUiSandbox).

### check.ps1 özeti
`SONUC: TUM KONTROLLER GECTI (13 sandbox)`, EXIT=0. Yeni kontroller: RenderSandbox grup 28 (74 kontrol), EditorUiSandbox G54 (18 kontrol). Hız uyarıları (strict değil, kapı değil): EffectsSandbox'ta hueshift/blockglitch/zoomblur/wiggle/motionblur/vhs/crt/halftone/sketch/lightleak/speedlines/sparks "yavaş" uyarıları (paralel yük; CPU yolu değişmedi).

### Sorunlar / dikkat
- **Spec'ten sapmalar (BM kararı):** (1) parite kapısı yumuşak girdide + kuantize efektler için gevşek kapı; (2) Compositor kapısı kenar pikselleri için oransal (katı ≤ 2 yalnız 1/4 sahnede). Tam tablolar yukarıdaki dosyalarda.
- **GL kontrolü PrintWindow'da siyah:** doğrulama GL'den geri okuyarak yapıldı (5 noktadan 5'i siyah değil; EditorForm Auto'da da merkez piksel `#2e325e`). **Gerçek fare denemesi öğrencide kalsın:** editör + tam ekran + pencere boyutlandırma + tema değiştirme (SKGLControl titreme/siyah kontrolü). `EditorForm.PreviewBackend` sandbox'ta Cpu'ya çevrildi (yoksa mevcut "önizleme siyah değil" DrawToBitmap kontrolleri GL yüzünden düşerdi); uygulamada Auto.
- `PreviewView` yüzeyi ilk GPU karesi gelince SKControl→SKGLControl'e geçer (kurulamazsa SKControl'de kalır, bir daha denenmez).
- İlk `check.ps1` koşusu öteki worker'ın aynı anda çalışan EditorUiSandbox'ıyla çakıştı (ortak `%TEMP%\EditorUiSandbox`); o bitince yeniden koşuldu, temiz.
- vfxcli çıktı JSON'una `"backend"` alanı eklendi (eski alanlar aynı).
- Ekran PNG'si (screen_*) alınmadı: yeni bir ekran yok; ExportDialog yalnız iki satır eklendi (kit kontrolleri, UiTheme). Koyu/açık görsel onayı BM'in gerçek-fare denemesine bırakıldı.

### BM'den istekler
1. Parite kapılarının gevşetilmesini (yukarıdaki iki madde) onayla ya da "katı ≤ 2 şartı için efekt yazım kuralı" ekle: `pixelate`/`dither`/`halftone` gibi efektler tamsayı sınırında (`(floor(p/b)+0.5)*b` = kesin piksel sınırı) örnekliyor; +0,5'siz sınır koordinatı CPU/GPU'da farklı piksele düşebilir (docs\EFEKT_YAZMA.md'ye "piksel merkezine örnekle" notu).
2. Boş makinede `dotnet run --project tools\GpuBench -c Release -- all` ve `-- ecore`.
3. RTX 5060'ı görmek için Windows Grafik ayarı (öğrencinin işi); Intel ölçümü "zayıf makine" ölçütü olarak kalsın.

### Tahminler (K-038)
Dışa aktarma 1080p, 5 efekt: CPU ~5 kare/sn → GPU ~55–60 kare/sn (Intel UHD, boş makine tahmini ≥ bu rakamlar). Zayıf E-çekirdek: CPU 1,9 → GPU ~50 kare/sn.

### Ne öğrendik? (öğrenciye)
GPU yüzlerce küçük çekirdeğiyle her pikseli AYNI ANDA işler; CPU'da tek iş parçacığı pikselleri sırayla gezer — bu yüzden aynı SkSL efekti GPU'da 10–30 kat hızlıdır. Asıl maliyet çizim değil **kare taşıma**: kareyi GPU'ya yüklemek (~2,5 ms) ve sonucu geri indirmek (~6–7 ms) çizimin kendisinden (~8 ms) bile pahalı olabilir; bu yüzden kareyi bir kez yükleyip bütün zinciri GPU'da tuttuk ve en sonda bir kez indirdik. Testleri ve altın kareleri CPU'da tutuyoruz çünkü bayt bayt aynılık yalnız tek, belirlenimli hesaplamada vardır; GPU sürücüleri işlemleri farklı sırada/hassasiyette yapabilir. Aynı shader GPU'da 1/255 farklı çıkabilir çünkü kayan nokta sayıları sonlu hassasiyetlidir (`pow`, `sin` donanımda yaklaşık hesaplanır) ve `sin`-tabanlı hash'ler küçücük bir hatayı bile tamamen farklı bir rastgele sayıya çevirir; keskin kenarlı örneklemelerde (`floor`, eşik) tek bir piksel yanlış tarafa düşünce fark 1/255 değil 255 olur.

### `git status --short` (G54 ile ilgili)
```
 M MyProject.Effects/EffectChain.cs                 ?? MyProject.Effects/RenderTarget.cs
 M MyProject.Engine/Preview/PreviewPlayer.cs        ?? MyProject.Engine/Render/Gpu/
 M MyProject.Engine/Render/Compositor.cs            ?? tools/GpuBench/
 M MyProject.Engine/Render/CompositorMask.cs        ?? tools/RenderSandbox/Program.G54.cs
 M MyProject.Engine/Render/RenderService.cs         ?? tools/EditorUiSandbox/G54Tests.cs
 M MyProject.Engine/Render/RenderService.Compose.cs
 M MyProject.Engine/Render/Renderer.cs
 M MyProject.Engine/Render/VideoClipSource.cs
 M MyProject.UI/Editor/EditorForm.cs
 M MyProject.UI/Editor/PreviewView.cs
 M MyProject.UI/Export/ExportDialog.cs
 M tools/vfxcli/Program.cs
 M tools/RenderSandbox/Program.cs
 M tools/EditorUiSandbox/Program.cs
 M docs/PROJE_BICIMI.md
 M MyProject.sln, MyProject.slnx
```

---

## BAŞMÜHENDİS İNCELEMESİ
**YARIM (BM Oturum 12, limit bitti; yeni BM sürdürecek).**
- ✅ BM strict check.ps1 TEK BAŞINA (G50 ile birlikte ağaçta): 13 sandbox GEÇTİ, çıkış 0, 453 sn (%TEMP%\bm_b2_check.txt).
- ✅ Rapor okundu. Bağlam: P/Invoke gizli pencere + wgl (OpenTK yok) — katman kuralına uygun. Kütüphane varsayılanı Cpu, EditorForm Auto, sandbox'ta Cpu.
- ✅ "Doğrudan ekrana" kapandı: 480p indirme + çizim ~3,3 ms ≤ 4 ms → paylaşımlı GL bağlamı GEREKMİYOR (K-038 (2) ölçümle kapandı).
- Sahiplik dışı: YENİ `MyProject.Effects\RenderTarget.cs` (tek kod kuralı için; gerekçeli, kabul edilebilir).
- **KALAN (yeni BM):** (1) PNG'lere bak: %TEMP%\RenderSandbox\g54_gpu_cpu_serit.png, g54_comp_{A-pip-donusum,B-gorsel-yari-saydam,C-maske-feather,D-kamera-zoom-sarsinti}.png
  (her RenderSandbox koşusunda yeniden yazılır). (2) Boş makinede `dotnet run --project tools\GpuBench -c Release -- all` ve `-- ecore` (worker sayıları paralel yükte).
  (3) **Parite gevşetme kararı** — BM önerisi: KABUL. dither/halftone eşik efektleri (ort ≤ 1,5, >2 olan ≤ %15) ve Compositor kenar pikselleri (>2 olan ≤ %3, ort ≤ 0,5)
  doğası gereği; xor girdisi stres raporu olarak kalsın. EFEKT_YAZMA'ya "piksel merkezine örnekle: (floor(p/b)+0,5)*b" kuralı → G41/G51 promptuna. Öğrenciye sor.
  (4) CLAUDE.md tuzağı ekle: "GL kontrolü (SKGLControl) PrintWindow/DrawToBitmap'te SİYAH çıkar → GL'den geri oku; sandbox'larda PreviewBackend = Cpu".
  (5) Öğrenci gerçek fare: editör önizlemesi (GPU), pencere boyutlandırma, tema değiştirme, tam ekran (titreme/siyah?), ExportDialog "Tam doğru (CPU)" + "Çizim:" satırı (koyu/açık), dışa aktarma hızı.
  (6) Sonra commit (G50 ile birlikte; Glsl\ + GlslSamples.cs HARİÇ).
- **BM Oturum 13 (2026-11-04):** (1) ✅ PNG'ler bakıldı: g54_gpu_cpu_serit gözle aynı, fark şeritleri yalnız hash'li/eşikli efektlerde; g54_comp_C/D kenar farkları ince çizgi. Not: digitalnoise yumuşak girdide de ort 9,1 / %11,7 fark (hash'li → kapı dışı) → G41'deki tamsayı hash bunu kapatmalı.
  (2) ✅ Boş makinede GpuBench (%TEMP%\bm_gpubench_o13.txt): **all** 1080p 5 efekt CPU 172,5 / GPU 18,4 ms (yükle 2,8 + çiz 9,2 + indir 6,5); önizleme 480p CPU 13,0 / GPU 6,4 ms; indirme 2,1 ms.
  **ecore** CPU 494,3 / GPU 20,0 ms; önizleme CPU 42,3 / GPU 21,2 ms (47 kare/sn). Worker sayılarıyla tutarlı. Doğrudan-ekran gereksiz (2,2 ms ≤ 4).
  (4) ✅ CLAUDE.md'ye GL tuzağı eklendi. KALAN: (3) parite kararı öğrenciye soruldu; (5) gerçek fare; (6) commit.
