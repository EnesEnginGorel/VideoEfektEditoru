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
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
