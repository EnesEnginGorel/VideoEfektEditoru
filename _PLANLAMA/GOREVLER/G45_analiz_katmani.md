# G45 · Analiz katmanı v1 ("anlama katmanı"): vuruş, sessizlik, ses yüksekliği, lint

| Alan | Değer |
|---|---|
| Faz / Dalga | M2 / Dalga D2 (G45 ‖ G64) |
| Bağımlılık | G65 ✅ (vfxcli/MCP deseni, contact-sheet, kısmi render) |
| Tahmini boyut | büyük |
| Kaynak | MIMARI §8 (anlama katmanı, G45), EKSIKLER C41 (+M4 şiddet formülü, P9), C46 (lint, M1/M2), C47, C48, C10 |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.
ÖNCE C:\Proje\_PLANLAMA\GOREVLER\_DALGA_D2_ORTAK.txt dosyasını oku (o da _DALGA_D1_ORTAK.txt'in "Ortak kurallar" bölümünü okutur). Sonra C:\Proje\CLAUDE.md'yi baştan sona oku.

## Görev
Yapay zekâ (ve kullanıcı) videoyu "duyamaz": müziğin vuruşu nerede, nerede sessizlik var, ses ne kadar yüksek, çıktıda göze batan hata var mı — bunları bilmeden
"her vuruşa flaş" gibi kurgu yapılamaz. Bu görev, sesi ve görüntüyü bir kez analiz edip makinece okunur bir `analysis.json` üreten katmanı ve bunu kullanan
komut satırı/MCP araçlarını kurar. Sunumdaki demo: LLM'e "müziğin her vuruşuna flaş + sarsıntı" dedirtmek → bu görev vuruşları verir; G46 niyet komutu sonra.
Bütün analiz BELİRLENİMLİ: aynı dosya → bayt bayt aynı analysis.json (System.Random yok; float toplama sırası sabit).

### 1. Ses analizi (MyProject.Video\Analysis\) — Skia/efekt bilmez
- Sesi mevcut `AudioReader` ile 48 kHz stereo okur → mono → analiz için 22050 Hz ya da 48 kHz (seçimin; hız ve doğruluk için yaz). Dosya boyutunda bellek ayırma yok: blok blok işle (10 dk müzik ≤ 200 MB tepe bellek).
- **Onset (ani ses artışı):** kendi yazdığın FFT (radix-2, 2048 pencere, 512 adım, Hann) → logaritmik genlik → frekans bandı başına pozitif fark toplamı (spectral flux) → yerel ortalama + eşikle tepe seçimi.
  Her onset: atMs, strength (0–1). Yorumda GÖZLE/KULAKLA ne olduğunu anlat ("davul vuruşu = birden çok frekansta aynı anda enerji sıçraması").
- **Tempo + vuruş ızgarası:** onset zarfının öz-ilinti (autocorrelation) ile tempo (60–200 BPM, 120 civarına hafif öncelik), sonra vuruşları onsetlere hizalayan basit dinamik programlama ya da faz arama.
  Çıktı: bpm (1 ondalık), beats [{atMs, strength, downbeat(bool, 4/4 varsay, en güçlü faz)}], confidence (0–1). Düşük güvende uyarı metni.
- **Vuruş şiddeti (C41-M4):** strength = 0,45·onset + 0,25·spektral kontrast + 0,20·RMS + 0,10·bas enerji (her biri 0–1'e normalize; ağırlıklar sabit, belgeye yaz). En güçlü %10 vuruş `"accent": true` ("drop" adayları).
- **Sessizlik (C48):** ffmpeg `silencedetect` (eşik −35 dB, en kısa 400 ms; seçenekle değişir) çıktısı InvariantCulture ile ayrıştırılır → [{startMs, endMs}].
- **Ses yüksekliği (C10/C46):** ffmpeg `ebur128=peak=true` → entegre LUFS, LRA, gerçek tepe dBTP; ayrıca 1 sn'lik kısa dönem LUFS dizisi (grafik ve "en yüksek an" için).
- ffmpeg süreçleri mevcut deseniyle (Job Object, BeginErrorReadLine, UTF-8). Ses izi yoksa anlaşılır sonuç ("ses yok"), hata değil.

### 2. analysis.json + önbellek (MyProject.Engine\Analysis\)
- Dosya: çalışma kopyasının yanında `<çalışma kopyası adı>.analysis.json`; `schemaVersion`, `analyzerVersion`, kaynak boyut + değişiklik zamanı + süre (eşleşmezse yeniden hesapla), tüm zamanlar tamsayı ms ve alan adında birim.
  İçerik: audio {bpm, confidence, beats[], onsets[], silences[], loudness {integratedLufs, lra, truePeakDbtp, shortTermLufs[] (1 sn adımla)}}, video {sceneCuts[] (mevcut SceneDetector'dan)}.
  `.part` → doğrula → taşı (CLAUDE.md). Biçimi docs\ANALIZ.md'de tablo + örnek ile belgele; docs\PROJE_BICIMI.md'ye bir satır atıf.
- Proje düzeyi: projedeki her ses/video medyası için analiz alınır; proje zamanına çevirme (klip başlangıcı, inMs, hız) yardımcısı Engine'de (yeniden hesaplama gerekmez).

### 3. Lint v1 (C46) — `ProjectLint` (Engine\Analysis\), saf fonksiyon + render gereken kontroller ayrı
Çıktı: [{kind, severity: "error"|"warning"|"info", atMs, message (Türkçe, ne yanlış + nasıl düzelir)}], makinece okunur.
- Render'sız (proje JSON'u + analysis.json): aynı efekt/paket art arda (aralarında < 300 ms, aynı code), 60 sn'de aynı efekt > 2 (ışık `vignette/colorgrade/filmgrain` gibi sürekli efektler hariç; liste belgede),
  saniyede > 3 flaş/strobe (C10 ışığa duyarlılık uyarısı; flash, strobe, shockring, zoompunch "darbe" sayılır), boş aralık (hiçbir görüntü öğesi yok), sürelerin %60'tan fazlası aynı (±250 ms) → "tekdüze" uyarısı.
- Render gerektiren (RenderService.RenderFrameToPng / kısmi render yolunu kullan, ≤ 480p): ilk kare siyah/düz (ortalama parlaklık < 8/255 ya da std < 3), son kare siyah, donmuş zaman
  (10 kare/sn örnek, gri kare farkı ≈ 0 olan aralık > 600 ms; son 1 sn hariç), çıktı ses yüksekliği (−14 LUFS ± 2 dışı → bilgi; gerçek tepe > −1 dBTP → uyarı).
- `--fast` yalnız render'sız kontroller.

### 4. vfxcli + MCP (aynı Engine kodunu çağırır)
- `vfxcli analyze <video|proje> [--force]` → analysis.json yolunu + özeti yazar.
- `vfxcli beats <video|proje> [--json] [--min-strength 0.3] [--accents-only]`; `--add-markers [--label vuruş]` ve `--place <efekt> [--offset-ms -40] [--every 2|4]` (scenes'in aynı seçenekleri; tek Batch, kaydeder; `--every 4` = yalnız her 4. vuruş / downbeat).
- `vfxcli silence <video|proje> [--threshold-db -35] [--min-ms 400] [--json]` (yalnız öneri listesi; kesme UYGULAMAZ — o G46/öğrenci onayı).
- `vfxcli loudness <video|proje>`; `vfxcli lint <proje> [--fast] [--json]` (çıkış kodu: error varsa 1, yoksa 0).
- `vfxcli moments <proje> [--count 6] [--sheet out.png]` (C47 ilk parça): en riskli/ilginç N an (en güçlü accent vuruşlar, en büyük sahne kesmesi, en yüksek kısa dönem ses, efekt başlangıçları) → zaman + neden; `--sheet` verilirse G65 contact-sheet ile tek PNG.
- MCP: `analyze`, `beats`, `silence`, `loudness`, `lint`, `moments` araçları (mevcut snake_case deseni; araç sayısı kontrolünü McpSandbox'ta güncelle). Açıklamaları LLM'in doğru seçeceği kadar net (ör. beats: "müziğin vuruşları; her vuruşa efekt koymak için place").
- docs\VFXCLI.md ve docs\MCP.md: her alt komut + örnek; "her vuruşa flaş" uçtan uca örnek (analyze → beats --place flash --every 2 → lint → contact-sheet).

## Okunacak dosyalar (yalnızca bunlar + gerektikçe çağrılanlar)
- MyProject.Video\AudioReader.cs, SceneDetector.cs, FfmpegProcess.cs, MediaImporter.cs (çalışma kopyası yolu/sidecar deseni)
- MyProject.Engine\Render\RenderService.cs + RenderService.Range.cs + RenderService.ContactSheet.cs, Model\Timeline.cs, ProjectDocument.cs
- tools\vfxcli\Program.cs (özellikle CmdScenes: --add-markers/--place deseni), tools\vfxmcp\VfxTools.cs + ToolArgs.cs
- docs\VFXCLI.md, docs\MCP.md; tools\VideoSandbox\Program.cs, tools\EngineSandbox\Program.G65.cs (test deseni)

## DOKUNMA
- _DALGA_D2_ORTAK.txt sahiplik dışı her şey (Engine\Commands\, Engine\Render\, MyProject.UI\, MyProject.Effects\, EditorSession.cs = G64'ün). Arayüz bu görevde YOK.
- Güvenlik kodu; _PLANLAMA\ (yalnız bu dosyanın WORKER RAPORU); git commit ATMA.

## Hedef değerler (testler sentetik seslerle; ffmpeg ile `aevalsrc`/`sine` üret, %TEMP%\VideoSandbox\G45\ altında)
- Tık izi 120 BPM (her 500 ms'de 10 ms'lik geniş bantlı tık, 30 sn): bpm 120 ± 1, vuruşların %95'i gerçeğe ± 20 ms, confidence ≥ 0,7.
  Aynı iz 90 BPM ve 150 BPM: ± 1 BPM. Bilerek-boz: beyaz gürültü (vuruşsuz) → confidence ≤ 0,3 ve uyarı.
- Tık izinde her 4. tık 2× güçlü → downbeat'ler onlar (≥ %90).
- Sessizlik: 3 sn ton + 2 sn sessizlik + 3 sn ton → tek sessizlik [3000 ± 50, 5000 ± 50].
- Ses yüksekliği: −20 dBFS 1 kHz sinüs → entegre LUFS ffmpeg ebur128'in kendi değeriyle aynı (±0,1) — yani doğru ayrıştırma; gerçek tepe ≈ −20 dBTP ± 0,5.
- Belirlenimlilik: analiz iki kez → analysis.json bayt bayt aynı. Önbellek: ikinci çağrı ≤ 200 ms ve dosya yeniden yazılmaz; kaynak değişince yeniden hesaplanır.
- Hız: 3 dk stereo müzik analizi ≤ 15 sn (CPU, paralel yükte işaretle).
- Lint: siyah ilk kareli proje → error "ilk kare siyah"; saniyede 5 flaşlı proje → warning; temiz proje → error yok (bilerek-boz çifti).

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] VideoSandbox (Program.G45.cs) + EngineSandbox (Program.G45.cs) + McpSandbox: yukarıdaki hedefler GEÇTİ, her grupta bilerek-boz
- [ ] vfxcli uçtan uca gerçek exe ile (%TEMP% altında): tık izli video → analyze → beats --place flash --every 2 → lint → moments --sheet; çıkış kodları ve JSON alanları kontrol
- [ ] docs\ANALIZ.md (biçim + algoritmaların "kulakla ne yapar" anlatımı + sınırlar), docs\VFXCLI.md, docs\MCP.md güncel
- [ ] Eski testler ve altın kareler değişmeden GEÇTİ; check.ps1 çıkış 0 (paralel KALDI'lar tek başına yeniden koşuldu ve raporda)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, maddeler ✅/❌, ölçülen değerler (bpm hataları, ms), `git status --short`, sorunlar, "Kendi kararım:" listesi,
öğrenciye 3–6 cümlelik "Ne öğrendik?" (FFT neyi gösterir; onset neden "ani artış"; tempo neden öz-ilintiyle bulunur).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: belirlenimlilik (float toplama sırası), bellek (blok blok), ffmpeg stderr asenkron; lint render kontrolleri kısmi render yolunu mu kullanıyor; MCP açıklamaları.
- Gerçek müzikle (testdata) BM kendisi bir deneme yapsın: bpm makul mü, accent'ler drop'a denk mi.
- Sonra: G60 modülatör (parametre ← analysis.json beat zarfı / RMS) + G46 niyet komutları ve editörde "Vuruşları bul" düğmesi + zaman çizgisinde vuruş işaretleri.

---

## WORKER RAPORU

**Durum: tamamlandı.** check.ps1: derleme 0 hata; 13 sandbox'tan 12'si GEÇTİ (VideoSandbox, EngineSandbox 989 kontrol, McpSandbox 109 kontrol dahil). `EditorUiSandbox` ilk koşuda tek kontrolde KALDI
(`shake (ucuz) YEŞİL: < 30 ms … (43.37 ms)`, G64.ün arayüz hız kontrolü). Tek başına yeniden koşusunda (başka sandbox yokken) 6 kontrol KALDI: SendInput gerçek fare tıkı, ses saati farkı 47.67 ms (≤ 40), "Göster" yeniden basış, 🔊 tık ve yine shake hız kontrolü (35 ms) — hepsi arayüz/gerçek fare/zamanlama (G64.ün çalışma alanı ve CLAUDE.md.deki bilinen kırılgan sınıf); benim kodum Editor arayüzüne dokunmaz. BM kilitsiz ekranda ve G64 bittikten sonra yeniden koşsun. Not: check.ps1'in ilk koşusu başka bir sürecin açık `EffectsSandbox`'ı yüzünden
dll kilidiyle DERLEME BAŞARISIZ verdi (sahte); süreç bitince yeniden koşuldu.

### Değişen / eklenen dosyalar
- YENİ `MyProject.Video\Analysis\`: `Fft.cs` (radix-2), `AnalysisTypes.cs`, `AudioAnalyzer.cs` (akışlı okuma, spectral flux, onset, vuruş şiddeti, downbeat, accent), `BeatTracker.cs` (öz-ilinti tempo + ızgara + doğru uydurma + güven), `FfmpegAudioFilters.cs` (`SilenceDetector`, `LoudnessMeter`, `AudioFilterRunner`).
- YENİ `MyProject.Engine\Analysis\`: `MediaAnalysis.cs` (analysis.json biçimi), `AnalysisCache.cs`, `ProjectAnalysis.cs` (+ `BeatPlacement`), `ProjectLint.cs`, `Moments.cs`, `AnalysisReports.cs` (vfxcli ve MCP'nin ORTAK iş kodu + JSON biçimleri).
- `tools\vfxcli\Program.cs` (`partial`, 6 alt komut kaydı, yardım) + YENİ `Program.Analysis.cs`; `tools\vfxmcp\VfxTools.cs` (`partial`, `All` listesine 6 araç eklendi), `ToolArgs.cs` (`Double`), `Program.cs` (yönerge metni), YENİ `VfxTools.Analysis.cs`.
- Testler: YENİ `tools\VideoSandbox\Program.G45.cs`, `tools\EngineSandbox\Program.G45.cs`, `tools\McpSandbox\Program.G45.cs`; ortak dosyalarda yalnız ekleme: `VideoSandbox\Program.cs` (G45 adımı + `VFX_ONLY=G45` geliştirme kısayolu, 5 satır), `EngineSandbox\Program.cs` (`T_G45();` tek satır), `McpSandbox\Program.cs` (`partial`, araç listesi/sayısı 11→17, `RunG45(c);`).
- Belgeler: YENİ `docs\ANALIZ.md`; `docs\VFXCLI.md`, `docs\MCP.md` (alt komut/araç satırları + uçtan uca "her vuruşa flaş" örneği), `docs\PROJE_BICIMI.md` (analysis.json atfı). `SceneDetector.cs`'e DOKUNULMADI (gerek olmadı). `*.csproj` değişmedi (SDK stili, dosyalar otomatik).
- Dokunulmayanlar: Engine\Commands, Engine\Render, EditorSession, UI, Effects, güvenlik kodu, G64 dosyaları. Lint'in render kontrolleri `RenderService.Export` + `ExportOptions.FrameTap` (mevcut herkese açık yol) ve `UsesCompositor/CanvasSize/FitHeight/ProjectLengthMs` (aynı derleme biriminde) kullanır.

### Maddeler
- ✅ `dotnet build MyProject.sln` → 0 hata (kendi dosyalarımda 0 uyarı).
- ✅ VideoSandbox G45 + EngineSandbox G45 + McpSandbox G45: hepsi GEÇTİ, her grupta "bilerek-boz:" kontrolleri var (Video 19, Engine 29, Mcp 7 kontrol).
- ✅ vfxcli uçtan uca gerçek exe ile (tık izli 30 sn video, %TEMP% altında): `new` → `analyze` (çıkış 0; bpm 120.0, güven 0.978, 60 vuruş) → `beats --json --every 2` → `beats --place flash --every 2` (30 efekt, TEK adım, `revision 1`) → `lint --fast` (çıkış 0) → `lint` (render'lı, 3,2 sn) → `moments --count 6 --sheet` (232 KB PNG) → `silence`, `loudness`. Hata yolları: sesiz videoda `beats` NO_AUDIO (1), `--place flsh` UNKNOWN_EFFECT + 'flash' önerisi (1), tek dosyada `--place` kullanım hatası (2), `--every 0` (2), olmayan proje/dosya NOT_FOUND (1); siyah boş projede `lint` error → çıkış 1.
- ✅ docs\ANALIZ.md, VFXCLI.md, MCP.md güncel.
- ✅ Eski testler ve altın kareler değişmeden GEÇTİ (Render/Effects/Engine/Preset…); tek KALDI yukarıda (EditorUiSandbox hız kontrolü, paralel yük).

### Ölçülen değerler (sentetik sesler; paralel yükte)
| Hedef | Ölçülen |
|---|---|
| 120 / 90 / 150 BPM tık izi, bpm ±1 | 120.0 / 90.0 / 150.0 (hata 0.0 BPM) |
| Vuruşların %95'i gerçeğe ±20 ms | %100; en kötü sapma **2 ms** (üçünde de) |
| 120 BPM güven ≥ 0,7 | 0.98 (uyarı yok) |
| Her 4. tık 2× güçlü → downbeat ≥ %90 | 15/15 (%100) |
| Beyaz gürültü: güven ≤ 0,3 + uyarı | 0.05, uyarı metni var |
| Sessizlik 3 sn ton + 2 sn boşluk + 3 sn ton | tek aralık [3000, 5000] (hata 0 ms) |
| −20 dBFS sinüs: LUFS = ffmpeg'in kendi değeri ±0,1; tepe −20 ± 0,5 | −20.0 = −20.0; −20.0 dBTP |
| Belirlenimlilik | analiz iki kez → analysis.json bayt bayt aynı (Engine) ve onset/vuruş özeti aynı (Video) |
| Önbellek | ikinci çağrı 0 ms (≤ 200), dosya yeniden yazılmadı; kaynak değişince (120 → 90 BPM) yeniden hesaplandı; bozuk json onarıldı |
| 3 dk stereo "müzik" (128 BPM, davul+hi-hat+bas) | 128.0 BPM, güven 0.98, **~2,0 sn** (hedef ≤ 15 sn; paralel yükte) |
| 9 dk müzik, bellek | tepe çalışma kümesi **83 MB** (hedef ≤ 200 MB), 5,8 sn |
| Lint çiftleri | siyah ilk kare → error `first_frame_black`; saniyede 5 flaş → warning `flash_rate`; temiz proje → error yok |
| Gerçek video akışı (aac) üstünde analiz | tık izi aac'ye çevrilince de 120.0 BPM, 0.95–0.98 güven |

`git status --short` (benim dosyalarım): `M docs/MCP.md, docs/PROJE_BICIMI.md, docs/VFXCLI.md, tools/EngineSandbox/Program.cs, tools/McpSandbox/Program.cs, tools/VideoSandbox/Program.cs, tools/vfxcli/Program.cs, tools/vfxmcp/{Program,ToolArgs,VfxTools}.cs`;
`?? MyProject.Engine/Analysis/, MyProject.Video/Analysis/, docs/ANALIZ.md, tools/{Engine,Mcp,Video}Sandbox/Program.G45.cs, tools/vfxcli/Program.Analysis.cs, tools/vfxmcp/VfxTools.Analysis.cs` (öteki satırlar D1/G64'ün).

### Sorunlar
- Gerçek (kayıtlı) müzikle denenmedi: elimde müzik dosyası yok; bütün testler sentetik. BM'nin gerçek müzik denemesi şart (bpm makul mü, accent'ler drop'a denk mi). Beklenen zayıflıklar docs\ANALIZ.md §5'te.
- check.ps1 ilk koşusu başka sürecin açık `EffectsSandbox`'ı (dll kilidi) yüzünden derlenemedi; süreç kapanınca yeniden koşuldu.
- MCP SDK ile ilgili yeni sorun yok (binding redirect aynı).

### Kendi kararım:
- **Araç adları** spec'teki gibi kısa: `analyze, beats, silence, loudness, lint, moments` (list_commands gibi `fiil_isim` değil). İstenirse `find_beats` vb. olarak yeniden adlandırılır.
- **Test sesleri C# ile** üretildi (sabit tohumlu xorshift WAV; ffmpeg aevalsrc yerine) — belirlenimli ve hızlı; yalnız McpSandbox'ta (ayrı süreç) ffmpeg `aevalsrc` kullanıldı.
- **Ses 48 kHz'te** analiz edilir (22,05 kHz'e indirmedi): AudioReader zaten 48 kHz verir, 3 dk ≈ 2 sn sürdü; blok blok (1 sn) okunur, kare başına yalnız birkaç `float` saklanır.
- **Onset zamanı ince ayarı:** flux karesi 10,7 ms'lik ızgaradır; vuruşun başladığı an 1 ms'lik "örnek farkı enerjisi" zarfında en sert yükselişe göre bulunur (sapma 2 ms). Yükseliş belirgin değilse pencere ortası.
- **`shortTermLufs`** = 1 sn adımlı 400 ms ANLIK (momentary) değer (ebur128 `M`); EBU'nun 3 sn'lik short-term'ü değil (alan adı şemada böyle istendi; ANALIZ.md'de açıkça yazıldı).
- **Güven formülü:** onset gücünün ızgaraya oturan oranının rastgele ızgara payı üstü ile öz-ilinti tepesinin geometrik ortalaması. Güven < 0,3 → uyarı; `beats --place/--add-markers` bu eşikte `LOW_CONFIDENCE` ile durur (`--min-confidence`, MCP `minConfidence`; 0 = zorla).
- **Accent** yalnız ortancanın ≥ 0,15 üstündeyse (düz tık izinde sahte accent çıkmasın); %10'luk dilim alt sınırı 1 vuruş.
- **`--every N`** ilk downbeat'e göre sayılır, önce uygulanır; sonra `--min-strength`/`--accents-only`. `--offset-ms` varsayılanı −40 (scenes ile aynı).
- **analysis.json adı:** `<çalışma kopyası dosya adı uzantılı>.analysis.json`; önbellek geçerliliği boyut + değişiklik zamanı (süre bilgi olarak saklanır, kontrol için ffprobe çağrılmaz — ikinci çağrı ≤ 200 ms kalsın).
- **Lint "art arda aynı efekt (< 300 ms)":** BAŞLANGIÇLAR arası < 300 ms (bitiş-başlangıç değil): vuruş başına flaş (500 ms aralık) uyarı üretmesin. "60 sn'de aynı efekt > 2" ise her vuruşa flaş koyan projede uyarı verir (kasıtlı: çeşitlendirme/`--every` önerir).
- **Render'lı lint** projeyi geçici mp4'e ≤ 480p dışa aktarıp `FrameTap` ile kareleri okur (kare başına ffmpeg süreci açmaz); sesi de aynı dosyadan ölçer. Sürekli efekt muaf listesi ANALIZ.md'de. İlk kare siyah = error; son kare siyah = warning.
- **`pulse_in_silence`** (analizi kullanan tek render'sız kural) yalnız ≥ 2 sn sessizlikte; vuruşlar arası kısa boşlukta (−40 ms önce başlayan efekt dahil) bildirmez.
- **`lint` çıkış kodu** yalnız `error` varsa 1; MCP `lint` aracı çalıştıysa `isError:false`, JSON'da `ok:false`.
- Analiz paralel çalışır (ses analizi + silencedetect + ebur128 + sahne taraması ayrı ffmpeg süreçleri); sonuç belirlenimli kalır.
- `VideoSandbox\Program.cs`'e `VFX_ONLY=G45` kısayolu ekledim (yalnız G45 adımını koşturur; geliştirme kolaylığı, check.ps1'i etkilemez).

### BM'den istekler
- Gerçek bir müzik klibiyle (testdata) `analyze` + `beats --json` denemesi: BPM makul mü, accent'ler drop'a denk mi, güven değeri ne? Gerekirse `AudioAnalyzer.Version` artırılıp eşikler (onset `0.8σ`, accent `+0.15`) ayarlanır.
- Boş makinede `VFX_PERF_STRICT=1` ile 3 dk müzik hızının (≤ 15 sn) yeniden ölçümü (benimki paralel yükte ≈ 2 sn).
- G46 için: `AnalysisReports.QueryBeats/Place` doğrudan çağrılabilir (niyet komutu "her vuruşa flaş"); G60 modülatör için `MediaAnalysis.Onsets/Beats` + `Loudness.ShortTerm` hazır.
- İstenirse MCP araç adlarının `fiil_isim` biçimine alınması (yukarıdaki karar).

### Ne öğrendik?
FFT, bir sesi "hangi frekansta ne kadar enerji var" listesine çevirir: bas davul 60 Hz civarında, hi-hat 8 kHz üstünde görünür. Onset "ani artış"tır çünkü vuruş, birçok frekans bandında AYNI ANDA enerjinin bir önceki ana göre sıçramasıdır; biz yalnız artışları topluyoruz (spectral flux), sürekli bir sesin enerjisi yüksek olsa da artmadığı için sayılmaz.
Tempo öz-ilintiyle bulunur çünkü müzik tekrarlıdır: vuruş sinyalini bir vuruş süresi kadar kaydırınca tepecikler yeniden üst üste biner ve çarpımları büyür; hangi kaydırma en büyükse vuruş aralığı odur (BPM = 60000 / aralık).
Güven ölçüsü "bu bulduğum ızgara, tesadüfen bulunacak bir ızgaradan ne kadar iyi?" sorusuna cevap verir: gürültüde cevap "hiç", düzenli tıkta "neredeyse tamamen".

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G45-b)

**2026-11-20 BM:** ✅ ONAY. Rapor: sentetik tık izinde bpm hatası 0, vuruş sapması ≤ 2 ms, güven 0,98; gürültüde 0,05; analysis.json belirlenimli; 3 dk ≈ 2 sn. EngineSandbox/McpSandbox/VideoSandbox BM koşusunda GEÇTİ.
MCP adları (analyze, beats, silence, loudness, lint, moments) kabul; LOW_CONFIDENCE durdurma kabul.
**Açık iş:** gerçek müzik klibiyle analyze + beats denemesi (testdata'da müzik yok → öğrenciden bir mp3 iste); accent payı gerekirse G46'da ayarlanır.
