# G04 · Video katmanı (`MyProject.Video`) + VideoSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır (v2: rotasyon/SAR/HDR algısı, rasyonel fps, Job Object, UTF-8, senkron testi — RISKLER A2–A8, B1–B2, C1, D3) |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G04 bitti" de.
> G05 ile aynı anda yürütme (ikisi de .sln'ye proje ekler). G02 veya G01 ile aynı anda olabilir.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (bunlar yeterli; C:\Proje\_PLANLAMA klasörünü OKUMA — tek istisna aşağıdaki referans kod)
- Önce C:\Proje\CLAUDE.md dosyasını oku (genel kod kuralları ve tuzaklar). Bu promptla çelişirse bu prompt geçerlidir.
- Konum: C:\Proje — WinForms, .NET Framework 4.8, MyProject.sln (+ MyProject.slnx). Mevcut csproj'lar SDK tarzı (bir tanesine bak).
- C# 7.3 (record, switch ifadesi, "using var", nullable reference types YOK).
- Kaynak dosyalar UTF-8. Dosya okuma/yazma için editör araçlarını kullan; PowerShell Set-Content/Out-File ile kaynak yazma.
- Kod tanımlayıcıları İngilizce, yorumlar Türkçe.
- ffmpeg 8.1 ve ffprobe PATH'te kurulu.

## Görev
Uygulama videoları kare kare okuyup her kareye efekt uygulayacak ve sonucu yeniden videoya yazacak ("Godot Movie Maker"
mantığı: gerçek zamanlı değil, kare kare, kusursuz). Bu görevde yalnızca ffmpeg ile konuşan VİDEO katmanını yaz.
Bu katman efektleri, Skia'yı ve veritabanını BİLMEZ; sadece ham BGRA bayt dizileriyle çalışır.

Yöntem (başmühendis tarafından bir denemede doğrulandı): ffmpeg'i System.Diagnostics.Process ile çalıştır,
ham kareleri stdout/stdin üzerinden pipe ile aktar. FFMpegCore gibi sarmalayıcı KULLANMA.
Referans deneme kodu (yalnızca oku, kopyalama, kendi temiz tasarımını yaz): C:\Proje\_PLANLAMA\deneme_kodu\PipelineSpike.cs

## Oluşturulacak proje: C:\Proje\MyProject.Video\MyProject.Video.csproj
- net48 class library, SDK tarzı, hiçbir NuGet paketi YOK, hiçbir proje referansı YOK.
- dotnet sln MyProject.sln add ... ve dotnet sln MyProject.slnx add ... ile iki çözüme de ekle.

### FfmpegLocator (static)
- string FfmpegPath, string FfprobePath: önce PATH'te "ffmpeg.exe"/"ffprobe.exe" arar; bulamazsa anlaşılır Türkçe
  mesajlı FileNotFoundException ("ffmpeg bulunamadı. Kurulum: winget install Gyan.FFmpeg").
- static void Override(string ffmpegPath, string ffprobePath) — ileride ayarlardan yol vermek için.

### FrameRate (struct) — fps HER YERDE rasyonel (29.97 = 30000/1001; double ile saklanırsa saatte 3,6 sn kayar)
- int Num, int Den; double Value => (double)Num / Den; override ToString() => "Num/Den" (ffmpeg'e bu verilir)
- static FrameRate Parse(string "30000/1001" | "30"); static FrameRate NearestStandard(double fps):
  {24000/1001, 24, 25, 30000/1001, 30, 50, 60000/1001, 60} içinden en yakını (VFR videonun ortalaması 29.87 → 30/1).
- long FrameIndexAt(double seconds) => (long)Math.Floor(seconds * Num / Den + 0.5); double TimeOfFrame(long i) => i * (double)Den / Num

### VideoInfo (sealed class)
- int Width, int Height (kodlanmış boyut), FrameRate Fps, TimeSpan Duration, long? FrameCount, bool HasAudio, string Path,
  bool IsVariableFrameRate, string AudioCodec,
  int Rotation (0/90/180/270), string SampleAspectRatio ("1:1" vb.), int DisplayWidth, int DisplayHeight,
  string PixelFormat, string ColorTransfer, string ColorPrimaries, string ColorSpace, bool IsHdr
- static VideoInfo Probe(string path):
  ffprobe -v error -select_streams v:0 -show_entries stream=width,height,r_frame_rate,avg_frame_rate,nb_frames,sample_aspect_ratio,pix_fmt,color_transfer,color_primaries,color_space:stream_side_data=rotation -show_entries format=duration -of default=noprint_wrappers=1 "<yol>"
  çıktısını key=value olarak ayrıştır (tam komutu sen ayarlayabilirsin; testler geçmeli). Kare hızları "30000/1001" gibi kesir → FrameRate.Parse.
  Fps = avg_frame_rate (0/0 ya da geçersizse r_frame_rate). IsVariableFrameRate = |r - avg| > 0.01.
- ROTASYON TUZAĞI (başmühendis denedi, ffmpeg 8.1): telefonla dikey çekilen video kodlanmış olarak 1280x720 + "rotation=90"
  yan verisi taşır. ffprobe width/height 1280x720 der AMA ffmpeg kareleri kendiliğinden döndürüp 720x1280 verir. Bunu
  hesaba katmazsan dikey video yatay kareye EZİLİR (hata vermeden). Rotation = |rotation| mod 360 (işaret önemsiz).
  90/270 ise en-boy takas edilir.
- SAR (kare olmayan piksel): DisplayWidth = round(enBoyTakasıSonrasıGenişlik × SAR), DisplayHeight = yükseklik; ikisi de çift sayıya yuvarlanır.
  SAR "0:1"/"N/A" ise 1:1 say.
- IsHdr = ColorTransfer "arib-std-b67" (HLG) ya da "smpte2084" (PQ). Bu görevde HDR'yi DÖNÜŞTÜRME, yalnız algıla
  (dönüştürme sonraki görevde, içe aktarmada yapılacak).
- Telefon videoları genelde VFR'dir: kare aralıkları eşit değildir. Biz her şeyi sabit kare hızında işleyeceğiz, bkz. FrameReader.
  nb_frames "N/A" olabilir → null. Sayıları CultureInfo.InvariantCulture ile ayrıştır (Türkçe Windows'ta ondalık virgül tuzağı!).
  Ses var mı: ayrı bir ffprobe çağrısı -select_streams a:0 -show_entries stream=codec_name -of csv=p=0 → boş değilse true, AudioCodec = o değer.
- static (int w, int h) yerine C# 7.3 uyumlu: public System.Drawing.Size yerine kendi küçük struct'ın FrameSize { int Width; int Height; }
  ve metot: FrameSize FitWithin(int maxWidth, int maxHeight) — DisplayWidth/DisplayHeight'i (rotasyon + SAR sonrası) en-boy
  oranını koruyarak sığdırır, büyütmez, sonuç genişlik ve yükseklik ÇİFT sayı olur (libx264 + yuv420p tek sayı kabul etmez).
  Dikey 720x1280 video FitWithin(854,480) → 270x480 (yatay kutuya ezilmez).

### FrameReader (sealed class, IDisposable)
- ctor FrameReader(string path, int outWidth, int outHeight, FrameRate fps, double startSeconds = 0)
  ffmpeg -v error [-ss <start>] -i "<yol>" -vf "fps=<Num/Den>,scale=<w>:<h>:flags=bilinear,setsar=1" -f rawvideo -pix_fmt bgra pipe:1
  (-ss girişten ÖNCE: hızlı ve — başmühendis ölçtü — kare olarak TAM doğru; 300 karelik GOP'ta bile ~130 ms.)
  Sayılar InvariantCulture ile yazılmalı. Rotasyonu ffmpeg kendiliğinden uygular (autorotate varsayılan açık; -noautorotate KULLANMA);
  outWidth/outHeight'i çağıran FitWithin'den (görüntü boyutundan) verir.
  fps filtresi kareleri SABİT aralığa oturtur (VFR videoda kare kare gezinme ve efekt zamanlaması kaymasın); n. kare = start + n·Den/Num sn.
- FrameRate Fps; double TimeOfFrame(long frameIndex) yardımcı metodu.
- int Width, int Height, int FrameSizeBytes (= w*h*4), long FramesRead
- bool ReadFrame(byte[] buffer): buffer'ı tam bir kareyle doldurur; akış bittiyse false. Kısmi okumayı döngüyle tamamla.
  Tamponu ÇAĞIRAN verir ve tekrar kullanır; okuyucu kare başına yeni byte[] AYIRMAZ (1080p kare 8,3 MB → her karede
  new byte[] büyük nesne yığınını parçalar, GC duraksar).
- stderr'i ASENKRON oku (BeginErrorReadLine + StringBuilder) — okunmazsa tampon dolar ve süreç kilitlenir. string LastError.
- Dispose: süreç hâlâ çalışıyorsa Kill, akışları kapat. İki kez Dispose güvenli olmalı.

### FrameWriter (sealed class, IDisposable)
- ctor FrameWriter(string outputPath, int width, int height, FrameRate fps, string audioSourcePath = null, int crf = 18)
  ffmpeg -v error -y -f rawvideo -pix_fmt bgra -s <w>x<h> -r <Num/Den> -i pipe:0 [-i "<ses kaynağı>" -map 0:v -map 1:a? <ses kodek> -shortest]
         -c:v libx264 -preset medium -crf <crf> -pix_fmt yuv420p <renk ayarları> "<çıktı>"
  Ses kodek: kaynağın sesi aac ise "-c:a copy" (yeniden kodlama yok, kalite kaybı yok), değilse "-c:a aac -b:a 192k".
  RENK KAYMASI TUZAĞI: ffmpeg RGB→YUV dönüşümünde etiketsiz kalırsa BT.601 kullanır, oynatıcılar HD videoyu BT.709 sanar →
  renkler hafif kayar (önizleme ≠ çıktı). Dönüşümü ve etiketleri AÇIKÇA BT.709 yap: scale filtresinde out_color_matrix=bt709:out_range=tv
  ve -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv. Okuma tarafında da (FrameReader) kaynak
  etiketsizse BT.709 varsay (scale ... in_color_matrix=bt709) — tam bayrakları sen belirle, aşağıdaki renk testi geçmeli.
  width/height tek sayıysa ArgumentException (Türkçe mesaj).
- ÖNEMLİ .NET 4.8 TUZAĞI: Process.StandardInput ilk kullanımda akışın başına UTF-8 BOM (3 bayt) yazar ve ham videoyu
  bozar (ffmpeg "Packet too small" der, kareler kayar). Süreci başlatmadan önce:
      Console.InputEncoding = new UTF8Encoding(false);
  Bunu açıklayan bir Türkçe yorum koy.
- void WriteFrame(byte[] bgra) — uzunluk w*h*4 değilse ArgumentException.
- long FramesWritten
- void Finish(): stdin'i kapatır, süreç bitene kadar bekler, çıkış kodu 0 değilse stderr metniyle InvalidOperationException.
- Dispose: Finish çağrılmadıysa (iptal/hata) süreci öldürür ve YARIM ÇIKTI DOSYASINI SİLER.
- stderr'i asenkron oku (FrameReader'daki gibi).

### Ortak
- Process başlatma için küçük bir internal yardımcı (FfmpegProcess) yazabilirsin: UseShellExecute=false, CreateNoWindow=true,
  ilgili Redirect'ler, stderr toplayıcı. Argümanlardaki dosya yollarını tırnak içine al.
- Metin okunan akışlarda (ffprobe stdout, tüm stderr) StandardOutputEncoding/StandardErrorEncoding = new UTF8Encoding(false)
  (Türkçe karakterli yol/meta veri bozulmasın; ffmpeg UTF-8 yazar, varsayılan kod sayfası makineye göre değişir).
  Ham kare akışlarında (rawvideo stdout/stdin) BaseStream kullan, metin okuyucu değil.
- YETİM SÜREÇ ÖNLEMİ — Job Object: uygulama çökerse ya da kapatılırsa arkada çalışan ffmpeg kalmasın (dosyayı kilitler, CPU yer).
  internal static class ChildProcessJob: ilk kullanımda CreateJobObject + SetInformationJobObject(JobObjectExtendedLimitInformation,
  LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE (0x2000)); başlatılan HER ffmpeg/ffprobe süreci AssignProcessToJobObject ile eklenir.
  Job tutamacı static alanda süreç ömrü boyunca açık kalır (kapanınca/çökünce Windows çocukları öldürür). P/Invoke kernel32,
  x64 struct düzenine dikkat (JOBOBJECT_EXTENDED_LIMIT_INFORMATION). Atama başarısızsa süreci durdurma, yalnız LastError'a yaz.

## Oluşturulacak proje: C:\Proje\tools\VideoSandbox\VideoSandbox.csproj
- net48 konsol uygulaması, PlatformTarget x64, MyProject.Video'ya ProjectReference. İki çözüme de ekle.
- Çalışınca (argümansız) şunları yapar ve sonuçları konsola yazar:
  1. Geçici klasörde (Path.GetTempPath()\VideoSandbox) test videosu üretir:
     ffmpeg -y -f lavfi -i testsrc2=size=1280x720:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 -t 5 -c:v libx264 -pix_fmt yuv420p -c:a aac input.mp4
  2. VideoInfo.Probe → genişlik, yükseklik, fps, süre, kare sayısı, ses var mı.
  3. FitWithin(854, 480) ile önizleme boyutu hesaplar (1280x720 → 854x480 beklenir; tek çıkarsa çifte yuvarlanmış olmalı).
  4. FrameReader (önizleme boyutu, fps = info.Fps) → her kareyi basit bir işlemle değiştirir (ör. renkleri ters çevir: 255 - değer, alfa hariç)
     → FrameWriter (aynı boyut, aynı fps, audioSourcePath = input.mp4) → output.mp4.
  5. output.mp4'ü Probe eder: kare sayısı girdiyle aynı mı (±1), süre ±0.1 sn, ses var mı.
  6. FrameReader'ı startSeconds = 2.0 ile açar ve ilk kareyi okur → okunan kare sayısını ve süreyi raporlar (yaklaşık 3 sn'lik kare beklenir).
  7. RENK TESTİ: düz renk video üret (ffmpeg -f lavfi -i color=c=0xFF8000:size=640x360:rate=30 -t 1 -c:v libx264 -pix_fmt yuv420p
     -colorspace bt709 -color_primaries bt709 -color_trc bt709 color.mp4). FrameReader ile orta pikseli oku → (R,G,B) ≈ (255,128,0) ±6.
     Bu kareyi DEĞİŞTİRMEDEN FrameWriter ile yaz, tekrar oku → yine ±6. Değerleri konsola yaz.
  8. VFR TESTİ: değişken kare hızlı kısa bir video üret (ör. testsrc2'yi -vf "setpts='N/30/TB+if(gt(N,30),0.02*(N-30)/TB,0)'" ile
     bozup -fps_mode vfr ile yaz; daha basit bir VFR üretme yolu bulursan onu kullan). Probe → IsVariableFrameRate=true;
     FrameReader(fps=30) ile okunan kare sayısı ≈ süre × 30 (±2).
  9. İPTAL TESTİ: FrameWriter'a 10 kare yaz, Finish çağırmadan Dispose → çıktı dosyası diskte YOK.
  10. ROTASYON TESTİ: input.mp4'ten "ffmpeg -y -display_rotation 90 -i input.mp4 -c copy rot.mp4" ile dikey telefon videosu taklidi üret.
      Probe → Width=1280, Height=720, Rotation=90, DisplayWidth=720, DisplayHeight=1280; FitWithin(854,480) → 270x480;
      FrameReader(270x480) ile okunan ilk karenin bayt sayısı 270*480*4 ve kare sayısı 150 (±1).
  11. SAR TESTİ: "ffmpeg -y -f lavfi -i testsrc2=size=720x480:rate=30 -t 1 -vf setsar=32/27 -c:v libx264 -pix_fmt yuv420p sar.mp4"
      → SampleAspectRatio "32:27", DisplayWidth=854 (720·32/27=853.3 → çift), DisplayHeight=480.
  12. FPS TESTİ: FrameRate.Parse("30000/1001") → Num=30000, Den=1001; NearestStandard(29.87) → 30/1, NearestStandard(23.98) → 24000/1001.
      FrameWriter'ı 30000/1001 ile 60 kare yaz → Probe r_frame_rate tam olarak 30000/1001.
  13. HDR ALGI TESTİ: "ffmpeg -y -f lavfi -i color=c=0xFF8000:size=640x360:rate=30 -t 1 -vf format=yuv420p10le -c:v libx265
      -x265-params log-level=error:colorprim=bt2020:transfer=arib-std-b67:colormatrix=bt2020nc -color_primaries bt2020
      -color_trc arib-std-b67 -colorspace bt2020nc hdr.mp4" → IsHdr=true, ColorTransfer="arib-std-b67", PixelFormat="yuv420p10le";
      input.mp4 için IsHdr=false.
  14. TÜRKÇE YOL TESTİ: input.mp4'ü "çekim_ğüşİ.mp4" adıyla kopyala → Probe başarılı, Path aynen geri okunuyor, FrameReader ilk kareyi okuyor.
  15. JOB OBJECT TESTİ: FrameReader açıkken ffmpeg sürecinin job'a atandığını IsProcessInJob (kernel32) ile doğrula → true.
  16. A/V SENKRON TESTİ: ffmpeg -y -f lavfi -i "color=c=black:size=640x360:rate=30,drawbox=c=white:t=fill:enable='between(t,1,1.03)'"
      -f lavfi -i "sine=frequency=1000:sample_rate=48000,volume=volume=0:enable='lt(t,1)'" -t 3 -c:v libx264 -pix_fmt yuv420p -c:a aac sync_in.mp4
      (t=1.000'de tek beyaz kare + aynı anda başlayan bip). FrameReader → FrameWriter(audioSourcePath = sync_in.mp4) → sync_out.mp4.
      Çıktıda: ilk beyaz karenin zamanı (FrameReader ile oku, ortalama parlaklık > 128 olan ilk kare / fps) ve ses başlangıcı
      (ffmpeg -i sync_out.mp4 -af silencedetect=n=-40dB:d=0.2 -f null - → stderr'deki ilk "silence_end: X").
      |ses − görüntü| ≤ 0.034 sn (1 kare). Başmühendis aynı hattı ffmpeg ile denedi: fark 0.0026 sn.
  17. Toplam süre ve kare/saniye işleme hızını yazar. Sonunda "TÜM KONTROLLER GEÇTİ" ya da hangi kontrolün kaldığını yazar,
     çıkış kodu 0/1.
  Gereksiz kütüphane yok; sadece konsol çıktısı. Argümansız çalışmalı ve kullanıcı girdisi beklememeli (check.ps1 otomatik çağırır).

## DOKUNMA
- Mevcut projeler (Entities, Helpers, DAL, BLL, UI) — hiçbirine referans ekleme, değiştirme
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G04_video_katmani.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- 1280x720 → FitWithin(854,480) = 854x480
- 5 sn @30fps girdi → çıktı 150 kare (±1), süre 5.0 sn (±0.1), ses VAR (aac → copy)
- Renk turu (giriş → okuma → yazma → okuma): her kanal ±6
- VFR: IsVariableFrameRate doğru; sabit fps okumada kare sayısı ±2
- İptal: yarım dosya kalmıyor
- Rotasyon: dikey video 270x480 okunuyor (ezilmiyor); SAR 32:27 → 854x480; 30000/1001 aynen korunuyor; HDR algılanıyor
- A/V senkron: ≤ 0.034 sn
- Önizleme okuma hızı (854x480, ters çevirme dahil, yazma dahil) konsola yazılsın; > 30 kare/sn beklenir (değilse raporla, hata sayılmaz)

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → derleme 0 hata, sandbox'lar GEÇTİ, çıkış kodu 0 (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] VideoSandbox çalıştırıldı, "TÜM KONTROLLER GEÇTİ", çıkış kodu 0
- [ ] output.mp4'ten bir kare PNG olarak çıkarılıp bakıldı (ffmpeg -ss 1 -i output.mp4 -frames:v 1 kare.png): renkleri ters, kaymış/bozuk değil
- [ ] Türkçe Windows'ta ondalık ayrıştırma sorunu yok (InvariantCulture her yerde)
- [ ] Yeni projeler iki çözüm dosyasında da var

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G04_video_katmani.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, VideoSandbox konsol çıktısının tamamı, derleme özeti, `git status --short`,
sorunlar/tahminler, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (pipe ile ham kare aktarımı nedir, BGRA'da bir kare kaç bayt,
neden stderr asenkron okunmalı, BOM tuzağı neden olur, neden çift boyut, VFR nedir, BT.601/709 renk kayması nedir,
telefon videosu neden "döndürülmüş" saklanır, 29.97 neden kesir olarak tutulur, Job Object ne işe yarar).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: stderr asenkron mu (kilitlenme riski), Dispose idempotent mi, BOM düzeltmesi FrameWriter'da, InvariantCulture,
  argümanlarda tırnak, -ss girişten önce.
  Job Object P/Invoke struct düzeni (x64), UTF-8 kodlamalar yalnız metin akışlarında, DisplayWidth hesabı.
- G16 (EditorForm) önizlemesi FrameReader'ı render iş parçacığında kullanacak (K-025); ileri sarma = Dispose + yeni FrameReader(startSeconds).
- G17 (çalışma kopyası, K-023) bu görevin VideoInfo alanlarına (Rotation, SAR, IsHdr, IsVariableFrameRate, FrameRate) dayanır.
- Doğrulanmış (B-005): rotasyon davranışı, -ss önce + fps filtresi kare-tam, senkron test tasarımı (0.0026 sn), Türkçe yol.

---

## WORKER RAPORU
_(worker dolduracak)_

**Değişen / eklenen dosyalar:**

**Bitti sayılır:**

**VideoSandbox çıktısı:**

**Derleme:**

**git status --short:**

**Sorunlar / tahminler:**

**Ne öğrendik?**

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
