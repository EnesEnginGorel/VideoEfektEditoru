# G04 · Video katmanı (`MyProject.Video`) + VideoSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta–büyük |
| Durum | ✅ onaylandı (2 küçük iyileştirme G17'ye) |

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
**Değişen / eklenen dosyalar:**
- Yeni `MyProject.Video\` (net48, NuGet yok, proje referansı yok): `MyProject.Video.csproj`, `FfmpegLocator.cs`, `FrameRate.cs`, `FrameSize.cs`, `VideoInfo.cs`, `FfmpegProcess.cs` (internal), `ChildProcessJob.cs` (internal), `FrameReader.cs`, `FrameWriter.cs`
- Yeni `tools\VideoSandbox\` (net48 exe, x64): `VideoSandbox.csproj`, `Program.cs`
- Değişen: `MyProject.sln` ve `MyProject.slnx` (iki yeni proje eklendi, `dotnet sln add` ile).
- `MyProject.Video.csproj` içinde `InternalsVisibleTo VideoSandbox` var (Job Object testi internal `ChildProcessJob.IsAssigned` çağırıyor).
- Mevcut projelere (Entities/Helpers/DAL/BLL/UI) dokunmadım. Çalışma ağacındaki `UserService.cs`, `LoginForm*`, `MyProject.UI.csproj`, `RegisterForm*`, `G01_kayit_formu.md` değişiklikleri BENİM DEĞİL (aynı anda çalışan G01'in).

**Bitti sayılır:**
- ✅ `check.ps1` → derleme 0 hata / 0 uyarı, VideoSandbox GEÇTİ, çıkış kodu 0
- ✅ VideoSandbox "TÜM KONTROLLER GEÇTİ", çıkış kodu 0 (74 kontrol)
- ✅ `output.mp4`'ten kare PNG çıkarıldı (`%TEMP%\VideoSandbox\kare.png`) ve gözle bakıldı: renkler ters (cyan/magenta/mavi/sarı/yeşil/kırmızı şeritler), kaymış ya da bozuk değil
- ✅ InvariantCulture her yerde (ayrıştırma ve yazma; `FrameRate`, `VideoInfo`, `FrameReader` `-ss` biçimi, sandbox)
- ✅ Yeni projeler iki çözümde de var

**VideoSandbox çıktısı:**
```
Çalışma klasörü: C:\Users\Gly\AppData\Local\Temp\VideoSandbox
ffmpeg: C:\Users\Gly\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-8.1.2-full_build\bin\ffmpeg.exe

== 0. FrameRate matematiği ve hata mesajları ==
  GEÇTİ  Parse("30000/1001") Num/Den
  GEÇTİ  Parse("30") = 30/1
  GEÇTİ  NearestStandard(29.87) = 30/1
  GEÇTİ  NearestStandard(23.98) = 24000/1001
  GEÇTİ  NearestStandard(29.97) = 30000/1001
  GEÇTİ  FrameIndexAt(1.0) @30000/1001 = 30
  GEÇTİ  TimeOfFrame(30000) @30000/1001 = 1001 sn
  GEÇTİ  Geçersiz fps metni FormatException
  GEÇTİ  Olmayan dosya Probe -> FileNotFoundException
  GEÇTİ  Tek sayılı boyut FrameWriter -> ArgumentException
  GEÇTİ  Geçersiz crf -> ArgumentOutOfRangeException

== 1. Test videosu üret (1280x720, 30 fps, 5 sn, ses) ==
  GEÇTİ  input.mp4 oluştu

== 2. Probe: boyut, fps, süre, kare sayısı, ses ==
    Probe: 1280x720, fps=30/1 (30.000), süre=5.000 sn, kare=150, ses=True (aac)
  GEÇTİ  Boyut 1280x720
  GEÇTİ  Fps 30/1
  GEÇTİ  Süre ~5 sn
  GEÇTİ  Kare sayısı 150
  GEÇTİ  Ses var, aac
  GEÇTİ  VFR değil
  GEÇTİ  Rotasyon 0, SAR 1:1, görünen 1280x720
  GEÇTİ  HDR değil, pix_fmt yuv420p

== 3. FitWithin(854,480) ==
    FitWithin(854,480) = 854x480
  GEÇTİ  1280x720 -> 854x480
  GEÇTİ  Büyütmez: FitWithin(4000,3000) = 1280x720
  GEÇTİ  Sonuç hep çift ve kutuya sığar

== 4. Oku -> ters çevir -> yaz (ses kopyalanır) ==
  GEÇTİ  FrameSizeBytes = w*h*4
  GEÇTİ  Okuma sırasında ffmpeg hatası yok
  GEÇTİ  FramesRead = FramesWritten
    İşleme hızı (854x480, oku+ters çevir+yaz): 150 kare, 0.50 sn = 302.5 kare/sn
  GEÇTİ  150 kare işlendi (±1)

== 5. output.mp4 doğrulaması ==
    output.mp4: 854x480, fps=30/1, süre=5.000, kare=150, ses=True (aac), pix_fmt=yuv420p, renk=bt709/bt709/bt709
  GEÇTİ  Boyut 854x480
  GEÇTİ  Kare sayısı girdiyle aynı (±1)
  GEÇTİ  Süre ±0.1 sn
  GEÇTİ  Ses var (aac, kopya)
  GEÇTİ  BT.709 etiketli, yuv420p
  GEÇTİ  kare.png çıkarıldı

== 6. startSeconds=2.0 ile okuma ==
    startSeconds=2.0: ilk kare 107 ms'de geldi, toplam 90 kare = 3.00 sn
  GEÇTİ  Yaklaşık 3 sn'lik kare (90 ±2)

== 7. Renk testi (BT.709, turuncu 255,128,0) ==
    Giriş okuma (R,G,B) = 251,126,0  (beklenen 255,128,0)
  GEÇTİ  Giriş okuma R 255 ±6
  GEÇTİ  Giriş okuma G 128 ±6
  GEÇTİ  Giriş okuma B 0 ±6
    Yaz+oku (R,G,B) = 250,125,0
  GEÇTİ  Yaz+oku R 255 ±6
  GEÇTİ  Yaz+oku G 128 ±6
  GEÇTİ  Yaz+oku B 0 ±6
  GEÇTİ  Etiketsiz kaynak (color_space bilinmiyor)
    Etiketsiz kaynak okuma (R,G,B) = 250,125,0
  GEÇTİ  Etiketsiz R 255 ±6
  GEÇTİ  Etiketsiz G 128 ±6
  GEÇTİ  Etiketsiz B 0 ±6

== 8. VFR testi ==
    VFR: fps(avg)=675/31 (21.77), süre=4.133, kare=90, IsVariableFrameRate=True
  GEÇTİ  IsVariableFrameRate = true
    fps=30 ile okunan kare: 125 (beklenen ~124.0)
  GEÇTİ  Sabit fps okumada kare sayısı = süre x 30 (±2)

== 9. İptal testi (yarım dosya silinir) ==
  GEÇTİ  Yarım çıktı dosyası diskte yok
  GEÇTİ  İkinci Dispose güvenli
  GEÇTİ  FrameReader iki kez Dispose güvenli

== 10. Rotasyon testi (dikey telefon videosu) ==
    rot.mp4: kodlanmış 1280x720, Rotation=90, görünen 720x1280
  GEÇTİ  Kodlanmış boyut 1280x720
  GEÇTİ  Rotation = 90
  GEÇTİ  Görünen boyut 720x1280
  GEÇTİ  FitWithin(854,480) = 270x480
  GEÇTİ  Kare bayt sayısı 270*480*4
  GEÇTİ  Kare sayısı 150 (±1)
  GEÇTİ  İlk kare boş değil

== 11. SAR testi ==
    sar.mp4: SAR=32:27, kodlanmış 720x480, görünen 854x480
  GEÇTİ  SAR "32:27"
  GEÇTİ  Görünen 854x480
  GEÇTİ  FitWithin(854,480) = 854x480

== 12. FPS testi (30000/1001 korunur) ==
    ntsc.mp4: fps=30000/1001, kare=60
  GEÇTİ  Probe fps tam 30000/1001
  GEÇTİ  60 kare
  GEÇTİ  r_frame_rate gerçekten 30000/1001 (ffprobe ham)

== 13. HDR algı testi ==
    hdr.mp4: transfer=arib-std-b67, pix_fmt=yuv420p10le, IsHdr=True
  GEÇTİ  IsHdr = true
  GEÇTİ  ColorTransfer = arib-std-b67
  GEÇTİ  PixelFormat = yuv420p10le
  GEÇTİ  input.mp4 HDR değil

== 14. Türkçe yol testi ==
  GEÇTİ  Probe başarılı, Path aynen geri okunuyor
  GEÇTİ  FrameReader Türkçe yoldan ilk kareyi okudu
  GEÇTİ  Türkçe adlı çıktı + ses kaynağı yazıldı

== 15. Job Object testi ==
  GEÇTİ  FrameReader'ın ffmpeg süreci Job Object içinde
  GEÇTİ  Job Object hatası yok

== 16. A/V senkron testi ==
    İlk beyaz kare = 1.0000 sn, ses başlangıcı = 1.0026 sn, fark = 0.0026 sn
  GEÇTİ  Beyaz kare bulundu
  GEÇTİ  Ses başlangıcı bulundu
  GEÇTİ  |ses - görüntü| <= 0.034 sn

Toplam süre: 4.6 sn, geçen kontrol: 74
TÜM KONTROLLER GEÇTİ
```
Önizleme hızı: 854x480, oku + ters çevir + yaz = **~300 kare/sn** (hedef > 30).

**Derleme:** `dotnet build MyProject.sln` → 0 hata, 0 uyarı (check.ps1 içinde). `check.ps1` çıkış kodu 0: "SONUC: TUM KONTROLLER GECTI (1 sandbox)". Çalışma sırasında G01 de aynı çözümde değişiklik yapıyordu; "dosya kullanımda" sorunu yaşanmadı.

**git status --short:** (commit atılmadı)
```
 M MyProject.BLL/UserService.cs          <- G01 (benim değil)
 M MyProject.UI/LoginForm.Designer.cs    <- G01
 M MyProject.UI/LoginForm.cs             <- G01
 M MyProject.UI/MyProject.UI.csproj      <- G01
 M MyProject.sln                         <- benim (Video + VideoSandbox)
 M MyProject.slnx                        <- benim
 M _PLANLAMA/GOREVLER/G01_kayit_formu.md <- G01
?? MyProject.UI/RegisterForm.Designer.cs <- G01
?? MyProject.UI/RegisterForm.cs          <- G01
?? MyProject.Video/                      <- benim
?? tools/                                <- benim (tools\VideoSandbox)
```
(Bu rapor yazılırken G04 dosyası da değişmiş durumda.) Çalışma sonunda yetim ffmpeg süreci yok.

**Sorunlar / tahminler:**
1. **`FrameRate.NearestStandard` spec çelişkisi:** Metin "listedeki en yakın" diyor ama örnek 29.87 → 30/1 istiyor. Mutlak uzaklıkla 29.87'ye 30000/1001 (29.97, fark 0.10) 30'dan (fark 0.13) yakındır. Testin beklediği sonucu veren kural uyguladım: NTSC kesirleri (23.976/29.97/59.94) yalnız 0.05 fps içindeyse seçilir, yoksa en yakın TAM sayılı hız (24/25/30/50/60). 23.98 → 24000/1001, 29.87 → 30/1, 29.97 → 30000/1001.
2. **ffmpeg 8.1'de renk etiketi tuzağı:** `-color_primaries/-color_trc` çıktı seçenekleri tek başına işe yaramadı; kare özellikleri kodlayıcı seçeneklerini eziyor, ffprobe primaries/transfer'i "unknown" gösterdi (yalnız `color_space=bt709` doğruydu). Çözüm: FrameWriter filtre zincirine `setparams=colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv` eklendi; sandbox 5. adımda etiketleri denetliyor. Yazılan dosyada üçü de bt709, range tv.
3. **Fps seçimi:** `VideoInfo.Fps` sabit hızlı videoda `r_frame_rate` (tam kesir), değişken hızlıda `avg_frame_rate`. Spec "avg_frame_rate" diyordu ama fark ≤ 0.01 iken ikisi aynı değerdir; mp4'te avg bazen tuhaf kesir (ör. 2997/100) verebildiği için r tercih edildi. VFR örneğinde avg = 675/31 (21.77); çağıran sabit hız seçmeli (`FrameRate.NearestStandard` ya da kullanıcı).
4. **Etiketsiz kaynak BT.709:** FrameReader kurulurken ek bir ffprobe (`color_space`) çalıştırıyor (~50 ms); etiketsizse `in_color_matrix=bt709`, etiketliyse ffmpeg'in kendi etiketine güvenilir. Sandbox bunun gerçekten gerektiğini doğruluyor (etiketsiz akışta bayrak olmadan R=239/G=121/B=6, bayrakla 251/126/0 okundu). Her seek'te yeniden FrameReader açılacaksa bu ek ffprobe maliyeti not edilmeli (istenirse `VideoInfo` ya da matris bilgisi ctor'a parametre olarak verilebilir).
5. **Renk hassasiyeti:** Turuncu (255,128,0) giriş okumada 251,126,0; yaz+oku sonrası 250,125,0. ±6 sınırı içinde ama sınıra yakın (tv aralığı + 4:2:0 kantizasyon kaybı; lavfi `color` kaynağı da zaten kendi dönüşümüyle ~4 sapma getiriyor). Gerçek kayıp tekrarlı yazma/okumada birikir; efekt hattı tek geçiş.
6. **Console.InputEncoding:** Spec'teki gibi BOM'suz UTF-8 ayarlanıyor; konsolu olmayan WinForms'ta ayar IOException verebilir, yakalanıyor ve ham kareler yine `BaseStream`'den yazıldığı için etkilenmez. Yan etki: .NET, konsolun giriş kod sayfasını (65001) değiştirir.
7. **SAR + rotasyon:** Spec'e uygun olarak önce döndürme sonra SAR genişliğe uygulanıyor. Hem döndürülmüş hem kare olmayan pikselli video fiziksel olarak başka bir sonuç isteyebilir; telefon videolarında SAR zaten 1:1 olduğu için sandbox'ta bu kombinasyon test edilmedi.
8. **Test kapsamı dışı:** 1080p tampon yeniden kullanımı (yalnız 854x480 ve küçük kareler denendi), çok uzun video, ses kaynağı mp3/opus iken `-c:a aac` yolu (yalnız aac→copy denendi). VFR testi kısa; `fps` filtresi kare tekrarı/atlamasını sayıyla (125 ≈ 124) doğruladı, kare içeriğiyle değil.
9. FrameWriter, çıktı klasörü yoksa `Directory.CreateDirectory` ile oluşturuyor (spec'te yoktu); `Finish` hata verirse de yarım dosya Dispose'ta silinir.

**Ne öğrendik?**
Pipe (boru) ile ham kare aktarımı: ffmpeg videoyu çözüp kareleri sıkıştırmadan stdout'a "bayt akışı" olarak yazıyor, biz de her kareyi tam boyda okuyup değiştiriyoruz; BGRA'da her piksel 4 bayt (mavi, yeşil, kırmızı, alfa), yani 854x480 bir kare 854·480·4 ≈ 1,6 MB, 1080p ise 8,3 MB. stderr'i asenkron okumalıyız çünkü okunmayan hata mesajları borunun tamponunu doldurur ve ffmpeg yazarken kilitlenir; .NET'in StandardInput'u ilk yazımda akışın başına 3 baytlık UTF-8 BOM koyar, bu da ham videoyu 3 bayt kaydırıp kareleri bozar, bu yüzden BOM'suz kodlama seçtik. Boyutlar çift olmalı çünkü yuv420p renk bilgisini 2x2 piksel bloklarında paylaşır, tek sayı bu bloğu bozar. VFR (değişken kare hızı) telefon videolarında kareler eşit aralıklı gelmez, biz `fps` filtresiyle onları sabit aralığa oturtup efektlerin zamanlamasını kaymaz yapıyoruz. BT.601 ile BT.709, RGB'den YUV'a çevirirken kullanılan iki ayrı formül; yazarken bir diğerini kullanıp etiketi yanlış koyarsak renkler hafif kayar, bu yüzden dönüşümü ve etiketleri açıkça BT.709 yaptık (ffmpeg 8'de etiketi kareye `setparams` ile de yazmak gerekti). Telefon videosu "yan" kodlanıp "döndür" yan verisi taşır, ffmpeg bunu otomatik uygular ama ffprobe kodlanmış boyutu verir, biz de `DisplayWidth/Height` ile görünen boyutu hesaplıyoruz. 29,97'yi 30000/1001 kesri olarak tutarız çünkü ondalık yaklaşım her karede küçük hata biriktirip saatte yaklaşık 3,6 sn kaydırır. Job Object, çocuk süreçleri uygulamaya bağlayan bir Windows mekanizmasıdır; uygulama çökse bile Windows ffmpeg'i öldürür, yetim süreç kalmaz.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · Karar: ✅ ONAY** (iki küçük iyileştirme G17'ye taşındı)

İncelenen: tüm `MyProject.Video` kodu, `check.ps1` yeniden çalıştırıldı (74/74 ✅), ek olarak **WinForms (konsolsuz) exe** ile yazma+okuma denendi.
- ✅ stderr asenkron, Dispose idempotent, iptalde yarım dosya siliniyor, ham akışlarda `BaseStream`, InvariantCulture, tırnaklı yollar.
- ✅ Job Object x64 struct düzeni doğru; `IsProcessInJob` testi var. Rotasyon/SAR/HDR/rasyonel fps spec'e uygun.
- ✅ Worker'ın iki sapması doğru karar: `NearestStandard` kuralı (benim spec'im çelişkiliydi) ve ffmpeg 8'de `setparams` ile renk etiketi.
- ⚠️ **BOM yedeği (G17'ye):** WinForms'ta `Console.InputEncoding` ayarlanamıyor (yakalanıyor); bu makinede kodlama windows-1254
  (BOM'suz) olduğu için kareler doğru (denendi, 10/10). Ama "Beta: UTF-8" açık bir makinede varsayılan BOM'lu UTF-8 olur ve kareler
  3 bayt kayar. Çözüm: `Console.InputEncoding.GetPreamble().Length > 0` ise ffmpeg girişine `-skip_initial_bytes <n>`; test:
  `Console.InputEncoding = Encoding.UTF8` zorlanıp yazma+okuma.
- ⚠️ **Fazladan ffprobe (G17'ye):** `FrameReader` her açılışta `ProbeColorSpace` çağırıyor (~50 ms); her atlamada tekrarlanır.
  Çalışma kopyası hep BT.709 etiketli olacağı için ctor'a renk uzayı/`VideoInfo` verilebilen bir aşırı yükleme.
- Bilgi: önizleme okuma+yazma 854x480'de ~300 kare/sn.
