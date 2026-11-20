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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G45-b)
