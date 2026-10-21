# G04 · Video katmanı (`MyProject.Video`) + VideoSandbox

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | orta |
| Durum | 📝 prompt hazır |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G04 bitti" de.
> G05 ile aynı anda yürütme (ikisi de .sln'ye proje ekler). G02 veya G01 ile aynı anda olabilir.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (bunlar yeterli; C:\Proje\_PLANLAMA klasörünü OKUMA — tek istisna aşağıdaki referans kod)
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

### VideoInfo (sealed class)
- int Width, int Height, double Fps, TimeSpan Duration, long? FrameCount, bool HasAudio, string Path
- static VideoInfo Probe(string path):
  ffprobe -v error -select_streams v:0 -show_entries stream=width,height,r_frame_rate,nb_frames -show_entries format=duration -of default=noprint_wrappers=1 "<yol>"
  çıktısını key=value olarak ayrıştır. r_frame_rate "30000/1001" gibi kesir olabilir → double'a çevir.
  nb_frames "N/A" olabilir → null. Sayıları CultureInfo.InvariantCulture ile ayrıştır (Türkçe Windows'ta ondalık virgül tuzağı!).
  Ses var mı: ayrı bir ffprobe çağrısı -select_streams a -show_entries stream=index -of csv=p=0 → boş değilse true.
- static (int w, int h) yerine C# 7.3 uyumlu: public System.Drawing.Size yerine kendi küçük struct'ın FrameSize { int Width; int Height; }
  ve metot: FrameSize FitWithin(int maxWidth, int maxHeight) — en-boy oranını koruyarak sığdırır, büyütmez,
  sonuç genişlik ve yükseklik ÇİFT sayı olur (libx264 + yuv420p tek sayı kabul etmez).

### FrameReader (sealed class, IDisposable)
- ctor FrameReader(string path, int outWidth, int outHeight, double startSeconds = 0)
  ffmpeg -v error [-ss <start>] -i "<yol>" -vf scale=<w>:<h>:flags=bilinear -f rawvideo -pix_fmt bgra pipe:1
  (-ss girişten ÖNCE: hızlı arama). startSeconds de InvariantCulture ile yazılmalı.
- int Width, int Height, int FrameSizeBytes (= w*h*4), long FramesRead
- bool ReadFrame(byte[] buffer): buffer'ı tam bir kareyle doldurur; akış bittiyse false. Kısmi okumayı döngüyle tamamla.
- stderr'i ASENKRON oku (BeginErrorReadLine + StringBuilder) — okunmazsa tampon dolar ve süreç kilitlenir. string LastError.
- Dispose: süreç hâlâ çalışıyorsa Kill, akışları kapat. İki kez Dispose güvenli olmalı.

### FrameWriter (sealed class, IDisposable)
- ctor FrameWriter(string outputPath, int width, int height, double fps, string audioSourcePath = null, int crf = 18)
  ffmpeg -v error -y -f rawvideo -pix_fmt bgra -s <w>x<h> -r <fps> -i pipe:0 [-i "<ses kaynağı>" -map 0:v -map 1:a? -c:a aac -shortest] -c:v libx264 -preset medium -crf <crf> -pix_fmt yuv420p "<çıktı>"
  width/height tek sayıysa ArgumentException (Türkçe mesaj).
- ÖNEMLİ .NET 4.8 TUZAĞI: Process.StandardInput ilk kullanımda akışın başına UTF-8 BOM (3 bayt) yazar ve ham videoyu
  bozar (ffmpeg "Packet too small" der, kareler kayar). Süreci başlatmadan önce:
      Console.InputEncoding = new UTF8Encoding(false);
  Bunu açıklayan bir Türkçe yorum koy.
- void WriteFrame(byte[] bgra) — uzunluk w*h*4 değilse ArgumentException.
- long FramesWritten
- void Finish(): stdin'i kapatır, süreç bitene kadar bekler, çıkış kodu 0 değilse stderr metniyle InvalidOperationException.
- Dispose: Finish çağrılmadıysa süreci öldürür (yarım dosya kalabilir; yorumda belirt).
- stderr'i asenkron oku (FrameReader'daki gibi).

### Ortak
- Process başlatma için küçük bir internal yardımcı (FfmpegProcess) yazabilirsin: UseShellExecute=false, CreateNoWindow=true,
  ilgili Redirect'ler, stderr toplayıcı. Argümanlardaki dosya yollarını tırnak içine al.

## Oluşturulacak proje: C:\Proje\tools\VideoSandbox\VideoSandbox.csproj
- net48 konsol uygulaması, PlatformTarget x64, MyProject.Video'ya ProjectReference. İki çözüme de ekle.
- Çalışınca (argümansız) şunları yapar ve sonuçları konsola yazar:
  1. Geçici klasörde (Path.GetTempPath()\VideoSandbox) test videosu üretir:
     ffmpeg -y -f lavfi -i testsrc2=size=1280x720:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 -t 5 -c:v libx264 -pix_fmt yuv420p -c:a aac input.mp4
  2. VideoInfo.Probe → genişlik, yükseklik, fps, süre, kare sayısı, ses var mı.
  3. FitWithin(854, 480) ile önizleme boyutu hesaplar (1280x720 → 854x480 beklenir; tek çıkarsa çifte yuvarlanmış olmalı).
  4. FrameReader (önizleme boyutu) → her kareyi basit bir işlemle değiştirir (ör. renkleri ters çevir: 255 - değer, alfa hariç)
     → FrameWriter (aynı boyut, aynı fps, audioSourcePath = input.mp4) → output.mp4.
  5. output.mp4'ü Probe eder: kare sayısı girdiyle aynı mı (±1), süre ±0.1 sn, ses var mı.
  6. FrameReader'ı startSeconds = 2.0 ile açar ve ilk kareyi okur → okunan kare sayısını ve süreyi raporlar (yaklaşık 3 sn'lik kare beklenir).
  7. Toplam süre ve kare/saniye işleme hızını yazar. Sonunda "TÜM KONTROLLER GEÇTİ" ya da hangi kontrolün kaldığını yazar,
     çıkış kodu 0/1.
  Gereksiz kütüphane yok; sadece konsol çıktısı.

## DOKUNMA
- Mevcut projeler (Entities, Helpers, DAL, BLL, UI) — hiçbirine referans ekleme, değiştirme
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G04_video_katmani.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Hedef değerler
- 1280x720 → FitWithin(854,480) = 854x480
- 5 sn @30fps girdi → çıktı 150 kare (±1), süre 5.0 sn (±0.1), ses VAR
- Önizleme okuma hızı (854x480, ters çevirme dahil, yazma dahil) konsola yazılsın; > 30 kare/sn beklenir (değilse raporla, hata sayılmaz)

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] VideoSandbox çalıştırıldı, "TÜM KONTROLLER GEÇTİ", çıkış kodu 0
- [ ] output.mp4'ten bir kare PNG olarak çıkarılıp bakıldı (ffmpeg -ss 1 -i output.mp4 -frames:v 1 kare.png): renkleri ters, kaymış/bozuk değil
- [ ] Türkçe Windows'ta ondalık ayrıştırma sorunu yok (InvariantCulture her yerde)
- [ ] Yeni projeler iki çözüm dosyasında da var

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G04_video_katmani.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen/eklenen dosyalar, "Bitti sayılır" ✅/❌, VideoSandbox konsol çıktısının tamamı, derleme özeti, `git status --short`,
sorunlar/tahminler, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (pipe ile ham kare aktarımı nedir, BGRA'da bir kare kaç bayt,
neden stderr asenkron okunmalı, BOM tuzağı neden olur, neden çift boyut).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: stderr asenkron mu (kilitlenme riski), Dispose idempotent mi, BOM düzeltmesi FrameWriter'da, InvariantCulture,
  argümanlarda tırnak, -ss girişten önce.
- G06 (EditorForm) önizlemesi FrameReader'ı arka plan thread'inde kullanacak; ileri sarma = Dispose + yeni FrameReader(startSeconds).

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
