# G17 · İçe aktarma: çalışma kopyası (`MediaImporter`) + G04 iyileştirmeleri

| Alan | Değer |
|---|---|
| Dalga | 2 |
| Bağımlılık | G04 ✅ |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G17 bitti" de.
> G03 ve G06 ile aynı anda yürütülebilir. Telefon videoların varsa önce `C:\Proje\testdata\` klasörüne koy (dikey, HDR, uzun, alkış);
> görev onlarla da dener.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku (kurallar, tuzaklar, check.ps1). Bu promptla çelişirse bu prompt geçerlidir.
- Çalışacağın proje: C:\Proje\MyProject.Video (G04'te yazıldı; önce tüm dosyalarını oku: FfmpegProcess, FfmpegLocator, VideoInfo,
  FrameRate, FrameReader, FrameWriter, ChildProcessJob) ve testleri C:\Proje\tools\VideoSandbox\Program.cs.
- Aynı anda başka worker'lar çalışıyor olabilir (G03: DAL/BLL, G06: yeni MyProject.Engine). Çözüm dosyalarına (.sln/.slnx) DOKUNMA
  (yeni proje yok); check.ps1 onların yarım işi yüzünden kalırsa raporda belirt.

## Görev
Kullanıcı bir video açtığında onu BİR KEZ, temiz bir "çalışma kopyasına" çeviren MediaImporter'ı yaz. Önizleme, render ve dışa
aktarma yalnız bu kopyayı okuyacak. Böylece telefon videolarının bütün tuhaflıkları TEK yerde çözülür ve geri kalan kod temiz girdi
görür (Kdenlive/Shotcut'ın "edit-friendly" dönüştürmesi ile aynı fikir):
- VFR (değişken kare hızı) → sabit kare hızı (CFR): yoksa efektler yanlış karede, ses giderek kayar.
- Döndürme metaverisi → pikseller gerçekten döndürülür (ffmpeg otomatik yapar), çıktıda rotasyon 0.
- Kare olmayan piksel (SAR ≠ 1) → kare piksel, görünen boyut.
- HDR (HLG/PQ, 10-bit BT.2020) → SDR BT.709 (yoksa renkler soluk/gri görünür).
- 4K → en fazla 1920x1080 (CPU ile efekt çizimi 4K'da çok yavaş olurdu).
- Uzun GOP → kısa GOP (yarım saniyede bir anahtar kare: geri sarma/kaydırma hızlı).
- Ses → tek AAC 48 kHz stereo (yoksa ses yok).
Ayrıca G04 incelemesinden çıkan iki iyileştirmeyi yap (aşağıda "G04 iyileştirmeleri").

## 1) FfmpegCapabilities (static, yeni dosya)
- bool HasFilter(string name): "ffmpeg -hide_banner -filters" çıktısını bir kez çalıştırıp önbelleğe al; her satırı boşluklara böl,
  İKİNCİ sözcük filtre adıdır (satır biçimi: " .S zscale            V->V       ..."). HasFilter("zscale"), HasFilter("tonemap").
- string Version: "ffmpeg -version" ilk satırı (sidecar'a yazılacak).

## 2) ImportPlan + MediaImporter (yeni dosyalar)
- static ImportPlan MediaImporter.Plan(VideoInfo info): hiçbir şey çalıştırmadan kararları verir (test edilebilir, saf):
  ImportPlan { FrameRate TargetFps; int Width, Height; bool ToneMap; bool HasAudio; string Reason (Türkçe, LLM/insan için tek satır özet:
               "VFR 29,87 → 30/1; döndürme 90°; HDR (HLG) → SDR; 3840x2160 → 1920x1080") }
  - TargetFps: kaynak VFR ise FrameRate.NearestStandard(info.Fps.Value); CFR ise kaynak fps standart listedeyse (24000/1001, 24, 25,
    30000/1001, 30, 50, 60000/1001, 60) AYNEN, değilse NearestStandard.
  - Boyut: info.DisplayWidth x DisplayHeight'i 1920x1080 kutusuna sığdır (dikey video için 1080x1920 kutusu: uzun kenar ≤ 1920,
    kısa kenar ≤ 1080), büyütme yok, çift sayı (VideoInfo.FitWithin'i kullanabilirsin).
  - ToneMap = info.IsHdr.
- ImportResult Import(string sourcePath, IProgress<double> progress = null, CancellationToken ct = default(CancellationToken))
  (ImportResult { string WorkingCopyPath; VideoInfo WorkingInfo; ImportPlan Plan; bool FromCache; TimeSpan Elapsed })
  - Önbellek klasörü: MediaImporter.CacheDirectory (varsayılan %LOCALAPPDATA%\VideoEfektEditoru\media; değiştirilebilir static özellik).
  - Anahtar: SHA-1(tam yol küçük harf (ToLowerInvariant) + "|" + boyut + "|" + son yazma zamanı UTC ticks + "|" + PipelineVersion)
    → ilk 16 hex karakter. PipelineVersion = 1 (sabit; dönüşüm kuralları değişirse artırılır → eski kopyalar geçersiz olur).
  - <anahtar>.mp4 ve <anahtar>.json (sidecar: sourcePath, plan özeti, ffmpeg sürümü, oluşturma zamanı UTC, pipelineVersion) ikisi de
    varsa ve sidecar okunabiliyorsa → ffmpeg ÇALIŞTIRMADAN FromCache = true döner.
  - HDR ise ve HasFilter("zscale") false ise → anlaşılır Türkçe hata: "Bu video HDR; dönüştürmek için ffmpeg'in 'full' derlemesi
    gerekir (zscale yok). Kurulum: winget install Gyan.FFmpeg".
  - Önce <anahtar>.part.mp4'e yaz; bitince doğrula; sonra File.Move ile <anahtar>.mp4 yap, en son sidecar'ı yaz. Önbellekte ASLA yarım dosya olmaz.
  - İptal (ct) ya da hata → ffmpeg süreci öldürülür, .part dosyası silinir, OperationCanceledException / anlaşılır hata.
  - İlerleme: ffmpeg'e "-progress pipe:1 -nostats" ver; stdout'u satır satır oku (metin, UTF-8), "out_time_us=<mikrosaniye>" →
    progress.Report(min(1, out_time / süre)); "progress=end" gelince Report(1.0). stderr her zamanki gibi asenkron (FfmpegProcess).
    İlerleme değerleri azalmamalı.
  - ffmpeg komutu (başmühendis bu parçaları ffmpeg 8.1.2 full ile denedi; tam birleşimi sen kur, testler geçmeli):
    ffmpeg -nostdin -v error -y -i "<kaynak>" -map 0:v:0 -map 0:a:0? -vf "<FİLTRE>" -c:v libx264 -preset veryfast -crf 16
           -g <G> -bf 0 -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv
           [-c:a aac -b:a 192k -ar 48000 -ac 2 | -an] -movflags +faststart -progress pipe:1 -nostats "<anahtar>.part.mp4"
    G = round(TargetFps / 2) (en az 1).
    FİLTRE = [HDR ise: zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p,]
             fps=<Num/Den>,scale=<W>:<H>:flags=bicubic,setsar=1,format=yuv420p,
             setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv
    Döndürmeyi ffmpeg kendiliğinden uygular (-noautorotate KULLANMA). Kaynak etiketsiz SDR ise scale'e in_color_matrix=bt709 ekle
    (G04 FrameReader'daki gibi; ColorSpace null).
  - Doğrulama (kopya bittikten sonra Probe): IsVariableFrameRate false, Fps == TargetFps, Rotation 0, SAR 1:1, IsHdr false,
    boyut == plan, kare sayısı ≈ süre × fps (±2), ses planla uyumlu. Uymazsa .part sil + hata (hangi kontrolün tutmadığını yaz).

## 3) G04 iyileştirmeleri
a) BOM YEDEĞİ (FrameWriter): WinForms'ta (konsolu olmayan uygulamada) Console.InputEncoding AYARLANAMIYOR (FfmpegProcess.UseStdinWithoutBom
   IOException'ı yutuyor). O zaman .NET, stdin yazıcısını Console.InputEncoding ile kurar; makinede "Beta: UTF-8" açıksa bu kodlama
   BOM'lu UTF-8 olur ve Process.Start, StandardInput'u kurarken akışın başına 3 bayt BOM yazar → tüm kareler 3 bayt kayar.
   Çözüm: UseStdinWithoutBom'dan SONRA int preamble = Console.InputEncoding.GetPreamble().Length; > 0 ise ffmpeg'e girişten önce
   "-skip_initial_bytes <preamble>" ekle (rawvideo demuxer'ı bu baytları atlar). Açıklayan Türkçe yorum yaz.
   Test edilebilirlik: internal static bool SkipStdinBomFix (varsayılan false) — true ise UseStdinWithoutBom çağrılmaz.
b) FAZLADAN FFPROBE (FrameReader): her açılışta VideoInfo.ProbeColorSpace çalışıyor (~50 ms; önizlemede her atlamada tekrarlanır).
   Yeni aşırı yükleme: FrameReader(string path, int outWidth, int outHeight, FrameRate fps, double startSeconds, string sourceColorSpace)
   — sourceColorSpace verilirse ffprobe çalışmaz (null/boş = etiketsiz → in_color_matrix=bt709). Eski ctor aynen çalışmaya devam eder.
   Çalışma kopyası hep "bt709" etiketlidir; ImportResult.WorkingInfo.ColorSpace ile bu ctor çağrılabilir.

## 4) VideoSandbox'a yeni bölümler (mevcut 0–16'yı BOZMA; 17'den itibaren ekle)
  17. Plan (saf): VideoInfo'ları sandbox içinde ffprobe'suz kurmak zorsa, gerçek küçük test videoları üretip Probe et. Beklenen planlar:
      input.mp4 (1280x720 30/1 CFR) → 30/1, 1280x720, ToneMap false; VFR videosu (G04 testi 8) → NearestStandard(avg);
      rot.mp4 → 720x1280; sar.mp4 → 854x480; hdr.mp4 → ToneMap true; 3840x2160 1 sn → 1920x1080;
      dikey 2160x3840 → 1080x1920; 30000/1001 CFR → 30000/1001 aynen.
  18. Import + doğrulama (CacheDirectory = %TEMP%\VideoSandbox\cache): VFR, rot, sar, hdr, 4K ve sessiz bir video için Import →
      hepsi doğrulamadan geçer; her kopyanın ffprobe özeti konsola. Kopyada anahtar kareler ≤ 0,5 sn arayla
      (ffprobe -skip_frame nokey -show_entries frame=pts_time) — başmühendis denedi: 0.0, 0.5, 1.0, 1.5.
  19. Önbellek: aynı dosyayı ikinci kez Import → FromCache true, süre < 300 ms, ffmpeg çalışmadı. Kaynağın değişme zamanı değişince → yeni kopya.
  20. İptal: 10 sn'lik 1920x1080 kaynak; ilerleme ~%20'yi geçince iptal → OperationCanceledException; cache klasöründe .part yok, .mp4 yok,
      .json yok; yetim ffmpeg yok.
  21. İlerleme: değerler azalmıyor, son değer 1.0, en az 5 farklı değer raporlandı (10 sn'lik videoda).
  22. A/V senkron (içe aktarma sonrası): G04 testi 16'daki sync_in.mp4'ü içe aktar → kopyada |ses − beyaz kare| ≤ 0.034 sn.
  23. HDR görsel: hdr.mp4 çalışma kopyasından orta kareyi PNG'ye yaz (%TEMP%\VideoSandbox\hdr_wc.png) — yalnız bilgi, başmühendis bakacak.
  24. BOM yedeği: Console.InputEncoding = new UTF8Encoding(true) yap, FrameWriter.SkipStdinBomFix = true → 10 kare (her biri farklı düz
      renk) yaz, FrameReader ile oku → 10/10 kare renkleri ±6 doğru. Ardından InputEncoding'i ve bayrağı eski hâline getir.
      (Eğer .NET bu durumda yine de BOM yazmıyorsa testin bunu tespit ettiğini ve neden GEÇTİ saydığını raporla.)
  25. FrameReader yeni ctor: sourceColorSpace "bt709" ile açılış ffprobe çalıştırmıyor (süreyi ölç ve eski ctor ile karşılaştır),
      okunan ilk kare iki ctor'da bayt bayt aynı.
  26. Gerçek klipler: C:\Proje\testdata\ altında *.mp4 / *.mov varsa her biri için Import (cache = %TEMP%\VideoSandbox\cache_real) →
      kaynak Probe özeti, Plan.Reason, süre, sonuç; kopyanın orta karesi %TEMP%\VideoSandbox\real_<ad>.png. Klasör yoksa "atlandı"
      yaz (KALDI değil). Gerçek kliplerdeki hata KALDI sayılır.

## DOKUNMA
- MyProject.Effects, Engine, Entities, Helpers, DAL, BLL, UI, docs, CLAUDE.md, check.ps1, .sln/.slnx
- G04'ün mevcut public API'sini KIRMA (yalnız ekle); mevcut VideoSandbox testleri 0–16 geçmeye devam etmeli
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G17_calisma_kopyasi.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- 1080p 10 sn CFR kaynak → içe aktarma < 10 sn (ölç, raporla; paralel görev varsa yanıltıcı olabilir, belirt).
- Önbellekten açma < 300 ms.  A/V ≤ 0.034 sn.  Anahtar kare aralığı ≤ 0,5 sn.

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → derleme 0 hata, VideoSandbox GEÇTİ, çıkış 0
- [ ] VideoSandbox 0–26 "TÜM KONTROLLER GEÇTİ"
- [ ] hdr_wc.png ve (varsa) real_*.png yolları raporda; görüntüye bakabiliyorsan renkler doğal mı yaz
- [ ] Çalışma sonunda yetim ffmpeg süreci yok (tasklist | findstr ffmpeg)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, VideoSandbox çıktısının
17–26. bölümleri (tamamı), gerçek klip sonuçları, derleme özeti, `git status --short`, sorunlar/tahminler, ve öğrenciye 4–6 cümle
"Ne öğrendik?" (çalışma kopyası neden, VFR→CFR ne yapar, ton eşleme (tone mapping) HDR'yi SDR'ye nasıl sığdırır, kısa GOP neden
geri sarmayı hızlandırır, neden .part dosyası + taşıma).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- Doğrulanmış (B-005 + bu oturum): HDR zinciri `tonemap=tonemap=hable` ile çalışıyor, çıktı bt709/30/1/48 kHz stereo; 4K→1920x1080;
  `-g 15` ile anahtar kareler 0,5 sn arayla; `out_time_us` + `progress=end` okunuyor.
- İncele: .part → Move sırası, sidecar en son; iptalde temizlik; ilerleme ayrıştırma (out_time_us vs out_time_ms); HDR PNG'ye bak;
  BOM testi gerçekten BOM üretti mi (raporda).
- K-023'e eklenen karar: çalışma kopyası en fazla 1920x1080 (dikeyde 1080x1920).

---

## WORKER RAPORU
**Değişen/eklenen dosyalar** (hepsi `C:\Proje` altında; commit atılmadı):
- Yeni: `MyProject.Video\FfmpegCapabilities.cs`, `ImportPlan.cs`, `MediaImporter.cs` (ImportResult de burada), `tools\VideoSandbox\Program.Import.cs` (adımlar 17–26)
- Değişen: `MyProject.Video\FrameWriter.cs` (BOM yedeği + `internal static bool SkipStdinBomFix`), `FrameReader.cs` (yeni `sourceColorSpace` ctor'u; eski ctor aynen), `MyProject.Video.csproj` (**Newtonsoft.Json 13.0.3 PackageReference eklendi**: sidecar .json için; görev dosyasında listelenmemişti, tek sebep bu), `tools\VideoSandbox\Program.cs` (sınıf `partial` yapıldı, 17–26 kayıtları eklendi). .sln/.slnx'e dokunmadım.

**Bitti sayılır**
- ❌ `check.ps1` çıkış 1: derleme aşamasında `tools\LibrarySandbox` (G03'ün yarım işi, CS5001 "Main yok") kırıyor; benim projelerimden hata yok. `dotnet build tools\VideoSandbox` 0 uyarı/0 hata; VideoSandbox tek başına çalıştırıldı → çıkış 0. G03 bitince check.ps1 yeniden denenmeli.
- ✅ VideoSandbox 0–26 "TÜM KONTROLLER GEÇTİ" (125 kontrol, 18 sn)
- ✅ hdr_wc.png: `C:\Users\Gly\AppData\Local\Temp\VideoSandbox\hdr_wc.png`. Gerçek klip yok (`C:\Proje\testdata` yok → adım 26 "atlandı", KALDI değil). Görüntü düz doygun KIRMIZI (255,0,0): kaynak, sandbox'ın ürettiği "turuncu 0xFF8000, BT.2020/HLG etiketli" sentetik klip; BT.2020 turuncusu BT.709'a çevrilince gamut dışı kalıp kırpılıyor. Zincir hatasız çalışıyor ve çıktı bt709 etiketli; "renkler doğal mı" yargısı için gerçek HDR telefon klibi gerekir.
- ✅ Yetim ffmpeg yok (adım 20 içinde ve sonunda `tasklist | grep ffmpeg` boş).

**Ölçümler:** 1080p 10 sn CFR içe aktarma 1,74 sn (hedef <10). Önbellekten açma ~116 ms (hedef <300; içinde iki ffprobe var). A/V farkı 0,0027 sn. Yeni FrameReader ctor'u ilk kareye 64 ms, eski 102 ms.

**Sapmalar/kararlar**
- G (GOP) = `floor(fps/2)`, spec'teki `round` değil: 25 fps'te round(12,5)=13 kare = 0,52 sn olup "≤0,5 sn" şartını bozuyordu (sessiz.mp4 testi yakaladı).
- Komuta `-fps_mode cfr` ve `-stats_period 0.1` ekledim (kısa videoda ≥5 farklı ilerleme değeri için).
- Doğrulamada beklenen kare sayısı kaynağın `format duration`'ından hesaplanıyor; ses akışı görüntüden belirgin uzun olan gerçek kliplerde ±2 sınırı yanlış alarm verebilir (gerçek klip olmadığından denenmedi).
- BOM testi (24): `Console.InputEncoding = UTF8Encoding(true)` ayarlanabildi, GetPreamble()=3 bayt; yedek `-skip_initial_bytes 3` ile 10/10 kare doğru geldi. BOM'un yedeksiz yolda gerçekten yazıldığını ayrıca ispatlamadım (yalnız yedekli yolun doğru çalıştığı kanıtlı).
- İptal (20) testi ilerleme %20'yi geçince (0,28'de) iptal etti; ffmpeg süreç sayımı paralel görevlerce yanıltılabilir.

**git status --short** (benimkiler): M MyProject.Video/{FrameReader.cs, FrameWriter.cs, MyProject.Video.csproj}, M tools/VideoSandbox/Program.cs, ?? MyProject.Video/{FfmpegCapabilities,ImportPlan,MediaImporter}.cs, ?? tools/VideoSandbox/Program.Import.cs. Kalanlar G03/G06/başmühendis.

**Ne öğrendik?**
Çalışma kopyası: telefon videolarının tuhaflıklarını (VFR, döndürme metaverisi, kare olmayan piksel, HDR, 4K) tek seferde temiz bir videoya çevirir; geri kalan kod hep aynı sade girdiyi görür. VFR→CFR kareleri sabit aralığa oturtur (fps filtresi kare tekrarlar ya da atar); yoksa efekt yanlış karede çalışır ve ses kayar. Ton eşleme, HDR'nin geniş parlaklık aralığını önce doğrusal ışığa çevirip Hable eğrisiyle SDR'nin dar aralığına yumuşakça sıkıştırır; yapılmazsa renkler soluk görünür. Kısa GOP: her yarım saniyede bir bağımsız anahtar kare var; geri sarmada en fazla yarım saniyelik kare çözülür, uzun GOP'ta onlarca kare. .part dosyası + taşıma: iş yarım kalırsa (çökme/iptal) dosya hiç ".mp4" adını almaz; aynı sürücüde File.Move anlıktır ve sidecar en son yazılır, böylece önbellekte yarım dosya asla "tamam" sayılmaz.

**VideoSandbox çıktısı, bölüm 17–26 (tamamı):**
```
== 17. Plan (saf karar) ==
    input.mp4: dönüşüm gerekmedi (1280x720, 30/1); yalnız standart çalışma biçimine çevrildi
  GEÇTİ  input.mp4 -> 30/1, 1280x720, ToneMap false
  GEÇTİ  input.mp4 ses var
    vfr.mp4: VFR 21,77 → 24/1; ses yok
  GEÇTİ  vfr.mp4 -> NearestStandard(avg)
  GEÇTİ  Reason "VFR" ile başlıyor
    rot.mp4: döndürme 90°
  GEÇTİ  rot.mp4 -> 720x1280
  GEÇTİ  Reason döndürmeyi anlatıyor
    sar.mp4: SAR 32:27 → kare piksel; ses yok
  GEÇTİ  sar.mp4 -> 854x480
    hdr.mp4: HDR (HLG) → SDR; ses yok
  GEÇTİ  hdr.mp4 -> ToneMap true
  GEÇTİ  Reason HDR (HLG) diyor
    uhd.mp4: 3840x2160 → 1920x1080; ses yok
  GEÇTİ  3840x2160 -> 1920x1080
    uhd_dikey.mp4: 2160x3840 → 1080x1920; ses yok
  GEÇTİ  2160x3840 -> 1080x1920
  GEÇTİ  30000/1001 CFR -> 30000/1001 aynen

== 18. Import + doğrulama + anahtar kareler ==
    FfmpegCapabilities: zscale=True, tonemap=True, yok-filtre=False
    ffmpeg version 8.1.2-full_build-www.gyan.dev Copyright (c) 2000-2026 the FFmpeg developers
  GEÇTİ  HasFilter("zscale") ve ("tonemap") true, olmayan false
    vfr: VFR 21,77 → 24/1; ses yok  [0.41 sn, önbellek=False]
      kopya: 320x180 (görünen 320x180), fps=24/1, süre=4.167 sn, kare=100, rot=0, SAR=1:1, yuv420p, renk=bt709/bt709/bt709, ses=yok
  GEÇTİ  vfr: kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)
      anahtar kareler: 0.00, 0.50, 1.00, 1.50, 2.00, 2.50, 3.00, 3.50, 4.00
  GEÇTİ  vfr: anahtar kareler <= 0,5 sn arayla
    rot: döndürme 90°  [0.87 sn, önbellek=False]
      kopya: 720x1280 (görünen 720x1280), fps=30/1, süre=5.013 sn, kare=150, rot=0, SAR=1:1, yuv420p, renk=bt709/bt709/bt709, ses=aac
  GEÇTİ  rot: kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)
      anahtar kareler: 0.00, 0.50, 1.00, 1.50, 2.00, 2.50, 3.00, 3.50, 4.00, 4.50
  GEÇTİ  rot: anahtar kareler <= 0,5 sn arayla
    sar: SAR 32:27 → kare piksel; ses yok  [0.41 sn, önbellek=False]
      kopya: 854x480 (görünen 854x480), fps=30/1, süre=1.000 sn, kare=30, rot=0, SAR=1:1, yuv420p, renk=bt709/bt709/bt709, ses=yok
  GEÇTİ  sar: kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)
      anahtar kareler: 0.00, 0.50
  GEÇTİ  sar: anahtar kareler <= 0,5 sn arayla
    hdr: HDR (HLG) → SDR; ses yok  [0.38 sn, önbellek=False]
      kopya: 640x360 (görünen 640x360), fps=30/1, süre=1.000 sn, kare=30, rot=0, SAR=1:1, yuv420p, renk=bt709/bt709/bt709, ses=yok
  GEÇTİ  hdr: kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)
      anahtar kareler: 0.00, 0.50
  GEÇTİ  hdr: anahtar kareler <= 0,5 sn arayla
    uhd: 3840x2160 → 1920x1080; ses yok  [0.63 sn, önbellek=False]
      kopya: 1920x1080 (görünen 1920x1080), fps=30/1, süre=1.000 sn, kare=30, rot=0, SAR=1:1, yuv420p, renk=bt709/bt709/bt709, ses=yok
  GEÇTİ  uhd: kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)
      anahtar kareler: 0.00, 0.50
  GEÇTİ  uhd: anahtar kareler <= 0,5 sn arayla
    sessiz: ses yok  [0.39 sn, önbellek=False]
      kopya: 640x360 (görünen 640x360), fps=25/1, süre=2.000 sn, kare=50, rot=0, SAR=1:1, yuv420p, renk=bt709/bt709/bt709, ses=yok
  GEÇTİ  sessiz: kopya doğrulamadan geçti (bt709, CFR, rot 0, SAR 1:1, boyut)
      anahtar kareler: 0.00, 0.48, 0.96, 1.44, 1.92
  GEÇTİ  sessiz: anahtar kareler <= 0,5 sn arayla
  GEÇTİ  sessiz kopyada ses yok
  GEÇTİ  vfr kopyası: sabit kare hızı hedefte

== 19. Önbellek ==
    ikinci Import: FromCache=True, 73 ms (Elapsed 73 ms)
  GEÇTİ  İkinci Import FromCache = true
  GEÇTİ  Önbellekten açma < 300 ms
  GEÇTİ  Aynı kopya yolu
  GEÇTİ  Önbellekte plan geri geldi
  GEÇTİ  Sidecar var ve anahtar 16 hex
    sidecar: {   "schemaVersion": 1,   "pipelineVersion": 1,   "sourcePath": "C:\\Users\\Gly\\AppData\\Local\\Temp\\VideoSandbox\\rot.mp4",   "ffmpegVersion": "ffmpeg version 8.1.2-full_build-www.gyan.dev Copyright (c) 2000-2026 the FFmpeg developers",   "createdUtc": "2026-10-22T06:48:47.4541017Z",   "plan": {     "targetFps": "30/1",     "width": 720,     "height": 1280,     "toneMap": false,     "hasAudio": true,     "reason": "döndürme 90°"   } }
  GEÇTİ  Sidecar sourcePath, ffmpegVersion, pipelineVersion içeriyor
  GEÇTİ  Yazma zamanı değişince FromCache = false ve yeni yol
  GEÇTİ  Bozuk sidecar önbellek sayılmaz (yeniden üretildi)
  GEÇTİ  Önbellekte .part dosyası kalmadı

== 20. İptal ==
    iptal anındaki ilerleme >= 0.29
  GEÇTİ  OperationCanceledException fırlatıldı
  GEÇTİ  Önbellek klasöründe .part/.mp4/.json yok
  GEÇTİ  Yetim ffmpeg süreci yok
  GEÇTİ  Önceden iptal edilmiş belirteç -> OperationCanceledException

== 21. İlerleme ==
    10 rapor, 10 farklı değer; ilk=0.027 son=1.000
  GEÇTİ  İlerleme azalmıyor
  GEÇTİ  Son değer 1.0
  GEÇTİ  En az 5 farklı değer
    1080p 10 sn CFR içe aktarma süresi: 1.57 sn
  GEÇTİ  1080p kopya 1920x1080, 300 kare (±2)

== 22. İçe aktarma sonrası A/V senkron ==
    İlk beyaz kare = 1.0000 sn, ses başlangıcı = 1.0027 sn, fark = 0.0027 sn
  GEÇTİ  Beyaz kare ve ses başlangıcı bulundu
  GEÇTİ  |ses - görüntü| <= 0.034 sn

== 23. HDR görsel (yalnız bilgi) ==
  GEÇTİ  hdr_wc.png yazıldı
    hdr_wc.png: C:\Users\Gly\AppData\Local\Temp\VideoSandbox\hdr_wc.png  (orta piksel R,G,B = 255,0,0)

== 24. BOM yedeği ==
    InputEncoding BOM'lu: preamble=3 bayt (BOM yazılırsa yedeğin atlaması gereken bayt sayısı)
    10/10 kare rengi doğru
  GEÇTİ  10/10 kare renkleri ±6 doğru (BOM yedeği)

== 25. FrameReader yeni ctor (ffprobe'suz) ==
    ilk kareye kadar ortalama: eski ctor (ffprobe'lu) 107 ms, yeni ctor 64 ms
  GEÇTİ  İlk kare iki ctor'da bayt bayt aynı
  GEÇTİ  Yeni ctor eski ctor'dan hızlı (ffprobe çalışmıyor)
  GEÇTİ  sourceColorSpace null ile açılıyor

== 26. Gerçek klipler (testdata) ==
    atlandı: C:\Proje\testdata yok (gerçek klip testi yapılmadı)

Toplam süre: 18.0 sn, geçen kontrol: 125
TÜM KONTROLLER GEÇTİ
```

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- `check.ps1` BM tarafından yeniden çalıştırıldı: çıkış 0, VideoSandbox 0–26 GEÇTİ (raporundaki çıkış 1, G03'ün o an yarım sandbox'ındandı).
- Kod: `.part.mp4` → doğrula → `File.Move` → sidecar en son; hata/iptalde `.part` ve taşınmışsa mp4+sidecar silinir. İlerleme `out_time_us` + `progress=end`.
- BOM yedeği: `UTF8Encoding(true)` ile 10/10 kare doğru geldi; `-skip_initial_bytes 3` BOM yazılmasaydı kareleri 3 bayt kaydırırdı → test BOM'un
  gerçekten yazıldığını dolaylı olarak kanıtlıyor. `floor(fps/2)` GOP sapması doğru karar.
- hdr_wc.png: düz (255,0,0). Hesapla doğrulandı: sentetik turuncu BT.2020/HLG'de G=0.5 → doğrusal ≈0.083; BT.2020→709 matrisinde G709 ≈ −0.03 → 0'a kırpılır.
  Yani zincir doğru, test görüntüsü kötü seçilmiş. **Doğallık yargısı gerçek HDR telefon klibine kaldı** (`testdata\` hâlâ yok).
- Not: `FrameWriter.cs` `_ffmpeg =FfmpegProcess` boşluk eksik (kozmetik).
