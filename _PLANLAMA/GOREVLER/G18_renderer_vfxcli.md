# G18 · Renderer + dışa aktarma + `tools\vfxcli`

| Alan | Değer |
|---|---|
| Dalga | 2 (son) |
| Bağımlılık | G06 ✅, G17 ✅ (commit f5746e9) |
| Boyut | büyük |
| Durum | ✅ |

> Video → efekt → mp4 ince yolunun son halkası (RISKLER G1 "dikey dilim"). G16 editör ekranı bunun üstüne kurulur.
> Bu görev tek başına çalışır; aynı anda başka worker yok.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu görev dosyasının rapor bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md dosyasını oku (kurallar, tuzaklar, check.ps1). Bu promptla çelişirse bu prompt geçerlidir.
  Özellikle: SkiaSharp builder-dispose tuzağı, ffmpeg stderr/stdin tuzakları, kare tamponu yeniden kullanımı, Türkçe kültür, belirlenimlilik.
- Okunacak hazır kod (DEĞİŞTİRME, aşağıdaki iki küçük istisna hariç):
  - C:\Proje\MyProject.Effects: EffectChain.cs, EffectInstance.cs, CompiledEffect.cs, EffectCompiler.cs, PresetValues.cs, EffectDescriptor.cs (yalnız public üyeler)
  - C:\Proje\MyProject.Video: FrameReader.cs, FrameWriter.cs, VideoInfo.cs, FrameRate.cs, MediaImporter.cs (yalnız public üyeler)
  - C:\Proje\MyProject.Engine: ProjectDocument.cs, EditorSession.cs, IEffectSource.cs, TimeMap.cs, EngineError.cs, ProjectFile.cs, Commands\CommandRegistry.cs
  - Örnek sandbox stili: C:\Proje\tools\EngineSandbox\Program.cs (yalnız ilk ~80 satır: Check/çıktı kalıbı)
- Engine'de izin verilen iki küçük düzeltme:
  (a) Commands\EffectCommands.cs (ya da şemanın yazıldığı yer): placePack items açıklamasındaki "Pakettaki" → "Paketteki".
  (b) ProjectDescriber.cs: efekt kodu sütunu uzun kodlarda (ör. "user/e2edalga") hizayı bozuyor; sütun genişliğini o belgedeki en uzun
      koda göre hesapla (en az 10). EngineSandbox'taki birebir metin testleri (bölüm 12 ve 16) GEÇMEYE devam etmeli; gerekirse yalnız
      beklenen metni değil KODU uyarlayarak sağla (kısa kodlarda çıktı bugünküyle aynı kalmalı).

## Görev
ProjectDocument'tan görüntü üreten katmanı yaz: (1) belge → efekt zinciri kurulumu ve tek kare render, (2) tam video dışa aktarma
(ilerleme, iptal, ses), (3) bunların komut satırı yüzü tools\vfxcli. Neden: worker'lar ve öğrencinin LLM'leri WinForms'a tıklayamaz;
her özellik (efekt ekle, paketi yerleştir, dışa aktar) önce vfxcli ile uçtan uca doğrulanır, sonra forma bağlanır. Editör ekranı (G16)
aynı Renderer'ı kullanacak: ÖNİZLEME ile ÇIKTI aynı koddan geçer, bu yüzden aynı görünür.

## 1) MyProject.Engine\Render\ (yeni klasör, MyProject.Engine projesine)
Engine zaten Effects ve Video'ya başvuruyor. UI ve DB bilmez (System.Windows.Forms / SqlClient YOK).

### EffectCache.cs — derlenmiş efekt önbelleği
- Anahtar: efekt başvurusu ("shake", "user/dalga") + Sksl metninin SHA-256'sı (kullanıcı efekti değişince yeniden derlenir).
- Değer: EffectCompiler.Compile(descriptor.Sksl) sonucu. CompiledEffect'i önbellek SAHİPLENİR; Dispose()'ta hepsini bırakır.
  Bir CompiledEffect asla ikinci kez derlenmez ya da önbellek yaşarken dispose edilmez (CLAUDE.md builder tuzağı).
- Derleme hatası da önbelleğe alınır (aynı bozuk efekt her karede yeniden derlenmesin).
- Tanı için: public int CompileCount (gerçek derleme sayısı).

### Renderer.cs
public sealed class Renderer : IDisposable
- Renderer(IEffectSource effects)  — EffectCache ve EffectChain'in sahibi. YALNIZ oluşturulduğu iş parçacığında kullanılır
  (sınıf yorumuna yaz; K-025: tek render iş parçacığı).
- RenderPrepareResult Prepare(ProjectDocument snapshot)
  - Çağıran DEĞİŞMEZ kopya verir (EditorSession.Snapshot()); Renderer belgeyi saklamaz, yalnız ondan zinciri kurar.
  - fps = FrameRate.Parse(snapshot.Fps); chain.Fps = fps.Value.
  - EffectsTrack.Items SIRASIYLA (zincir sırası = belge sırası) her öğe için EffectInstance:
      descriptor = effects.Resolve(item.Effect); yoksa hata UNKNOWN_EFFECT (path "tracks[0].items[i].effect", hint: en yakın kod).
      values = PresetValues.TryParse({"schemaVersion":1,"params":item.Params,"envelope":{attackMs,holdMs,decayMs,curve}}, descriptor)
        → başarısızsa INVALID_VALUE (path ...items[i].params), Errors metinleri message'a.
      compiled = cache'ten; derleme hatasıysa COMPILE_ERROR, message satır numaralı ("Satır 12: ..."), path ...items[i].effect.
      StartSeconds = item.StartMs / 1000.0; Intensity = (float)item.Intensity; Mix = (float)item.Mix; Seed = item.Seed.
  - Hatalı öğe zincire EKLENMEZ, ama diğerleri eklenir; sonuç Errors listesini taşır (render yine çalışır — editör bozuk bir
    kullanıcı efekti yüzünden kararmasın). RenderPrepareResult { bool Ok; List<EngineError> Errors; int ActiveItemCount; FrameRate Fps }.
  - Hata kodları EngineError'daki mevcut sabitleri kullansın; COMPILE_ERROR yoksa ErrorCodes'a ekle (yalnız ekleme).
- void RenderFrame(byte[] bgraIn, byte[] bgraOut, int width, int height, long frameIndex)
  - Zaman = kare dizininden: seconds = TimeMap.MsOfFrame(fps, frameIndex) / 1000.0 (K-024; ms→double→kare yolu kullanılmaz).
  - chain.Render(bgraIn, bgraOut, width, height, seconds). Prepare çağrılmadıysa InvalidOperationException (Türkçe, ne yapılmalı).
  - Kare başına new byte[] YOK; tamponları çağıran verir.
- Prepare her belge değişiminde çağrılabilir (önizleme): önbellek ısındıktan sonra 50 öğeli belgede Prepare < 5 ms olmalı.

### FrameSource / tek kare: RenderService.cs (statik yardımcılar)
- static RenderFrameResult RenderFrameToPng(ProjectDocument doc, IEffectSource effects, long atMs, string pngPath, int? maxHeight = null)
  - doc.Media null → hata NO_MEDIA (hint: "önce setMedia"). Media dosyası yoksa NOT_FOUND.
  - Boyut: maxHeight verilirse VideoInfo.FitWithin mantığıyla (çift sayılar) küçült; yoksa media.width x media.height.
  - frame = TimeMap.FrameAtMs(fps, atMs); FrameReader(path, w, h, fps, startSeconds: TimeMap.MsOfFrame(fps, frame)/1000.0, sourceColorSpace: "bt709")
    ile TEK kare oku (medya çalışma kopyasıdır, renk etiketi bt709 — ffprobe çalıştırma), Renderer ile işle, PNG yaz
    (SKBitmap + SKImage.Encode(Png, 100); PeekPixels/SKImage/SKData hepsi using ile dispose).
  - Sonuç: { Ok, Errors, FrameIndex, Width, Height, PrepareErrors } (Prepare hataları render'ı durdurmaz, sonuçta raporlanır).
- static ExportResult Export(ProjectDocument doc, IEffectSource effects, ExportOptions opt, IProgress<double> progress, CancellationToken ct)
  - ExportOptions { string OutputPath; int? MaxHeight; bool IncludeAudio = true; int Crf = 18 }.
  - Okuyucu media'yı baştan okur (startSeconds 0, sourceColorSpace "bt709"); döngü: ReadFrame(inBuf) → RenderFrame(inBuf, outBuf, ..., frameIndex)
    → writer.WriteFrame(outBuf). İki tampon döngüden ÖNCE bir kez ayrılır.
  - Ses: IncludeAudio ise FrameWriter'a audioSourcePath = media.path (yoksa sessiz; FrameWriter sessiz kaynağı zaten idare ediyor mu oku).
  - İlerleme: frameIndex / beklenen kare sayısı (beklenen = TimeMap.FrameAtMs(fps, media.durationMs)); azalmaz, sonda tam 1.0;
    en çok her 0,1 sn'de bir raporla.
  - İptal: ct her karede kontrol edilir → OperationCanceledException fırlatılır; FrameWriter Dispose yarım dosyayı siler, okuyucu kapanır,
    yetim ffmpeg kalmaz (using bloklarıyla).
  - ExportResult { Ok; Errors; long FramesWritten; TimeSpan Elapsed; double FramesPerSecond; List<EngineError> PrepareErrors }.
    Prepare hatası varsa dışa aktarma YAPILMAZ (Ok=false; çıktıda bozuk efekt sessizce eksik kalmasın) — önizlemeden farkı bu.

### DirectoryEffectSource.cs (vfxcli için kullanıcı efektleri, DB'siz)
- Bir klasördeki *.sksl dosyaları → EffectDescriptor.Parse → "user/<meta.code>" olarak (UserEffectSource'u kullanarak).
  Ayrıştırılamayan dosya atlanır ve LoadErrors listesine "dosya: hata" eklenir (vfxcli bunları uyarı olarak yazar).

## 2) tools\vfxcli\vfxcli.csproj (YENİ exe, net48, x64, LangVersion 7.3, AssemblyName vfxcli)
- ProjectReference: MyProject.Engine. NuGet Newtonsoft.Json 13.0.3. Çözümlere ekle: dotnet sln MyProject.sln add / dotnet sln MyProject.slnx add.
- stdout UTF-8 BOM'suz (Console.OutputEncoding = new UTF8Encoding(false)). Makine çıktısı stdout'a JSON; ilerleme ve uyarılar stderr'e.
- Çıkış kodu: 0 başarı, 1 komut/doğrulama hatası (stdout'ta {"ok":false,"errors":[{code,message,hint,path}]}), 2 kullanım hatası.
- Bilinmeyen alt komut → kullanım hatası + "bunu mu demek istediniz" (Levenshtein; Engine'deki Suggest yardımcısını kullan/çoğalt).
- Ortak seçenek: --effects-dir <klasör> (kullanıcı efektleri; yoksa yalnız yerleşikler). Kaynak = Composite(BuiltIn, DirectoryEffectSource).
Alt komutlar (her birinin tek satırlık yardımı `vfxcli help` ve argümansız çağrıda listelenir):
  commands                       → CommandRegistry.ToJson()
  catalog                        → EffectCatalog.ToJson(kaynak)
  import <video>                 → MediaImporter.Import (ilerleme stderr'e) → {"workingCopyPath","fromCache","width","height","fps","durationMs","hasAudio"}
  new <proje.vfxproj> <video>    → import + boş belge + setMedia(çalışma kopyası yolu) + ProjectFile.Save. Dosya varsa --force olmadan hata.
  apply <proje> <komut.json|->   → ProjectFile.Load → EditorSession.Execute(metin) → Ok ise ProjectFile.Save (atomik). Sonuç = CommandResult.ToJson().
                                   --dry-run: kaydetmez. "-" = stdin'den oku (stdin UTF-8).
  describe <proje>               → DescribeProject metni (stdout, JSON değil)
  frame <proje> --at <ms> --out <png> [--height N]  → RenderFrameToPng; Prepare hataları stderr'e uyarı, sonuç JSON
  render <proje> --out <mp4> [--height N] [--no-audio] → Export; ilerleme stderr'e "%37" satırları; Ctrl+C → iptal (Console.CancelKeyPress
                                   → CancellationTokenSource.Cancel, e.Cancel = true), yarım dosya kalmaz, çıkış 1 + CANCELLED hatası.
- Sayı argümanları InvariantCulture ile ayrıştırılır; geçersiz sayı → kullanım hatası (ne verildi, örnek).

## 3) docs\VFXCLI.md (YENİ, ≤ 80 satır, Türkçe)
LLM ve insan için: alt komutlar, çıkış kodları, hata JSON biçimi, uçtan uca örnek oturum
(new → apply ile shake+flash ekle → describe → frame → render). docs\EFEKT_YAZMA.md'ye bağlantı ver (efekt yazıp --effects-dir ile denemek).

## 4) tools\RenderSandbox\ (YENİ, net48 x64 exe; argümansız; check.ps1 kendiliğinden bulur)
- ProjectReference: MyProject.Engine VE tools\vfxcli (vfxcli.exe sandbox'ın bin klasörüne kopyalanır; ona AppDomain.CurrentDomain.BaseDirectory'den ulaş).
- Çalışma klasörü %TEMP%\RenderSandbox (başta temizle). Test videosu ffmpeg lavfi ile üretilir; MediaImporter ile çalışma kopyası alınır
  (cache klasörünü %TEMP%\RenderSandbox\cache yapabiliyorsan yap; yapamıyorsan varsayılan kalsın ve raporda yaz).
- Kontroller (her biri GEÇTİ/KALDI, sonda "TÜM KONTROLLER GEÇTİ", çıkış 0/1):
  1. Boş belge: RenderFrame çıktısı girdiyle BAYT BAYT aynı.
  2. Belirlenimlilik: shake(amplitude 30, seed 4242) + flash belgesi, kare 31; iki AYRI Renderer ile iki render → bayt bayt aynı.
  3. Zamanlama (testsrc2 1280x720, 30/1, 4 sn): shake startMs 1000 (zarf 40/0/300 exp):
     kare 29 (≈967 ms) girdiyle aynı; kare 31 (≈1033 ms) girdiden FARKLI (ortalama mutlak fark > 1.0 / 255 ölçeğinde);
     kare 42 (1400 ms, zarf bitti) girdiyle aynı.
  4. Flash strength 0.85 #FFFFFF startMs 1000 (zarf 33/0/250): kare 31'de ortalama luma girdiye göre en az +40 (0–255).
  5. Mix 0 olan öğe → çıktı girdiyle aynı.
  6. Sıra önemli: [shake, flash] ile [flash, shake] kare 31'de FARKLI (moveItem anlamı render'a yansıyor).
  7. Önbellek: aynı belgeyle 2. Prepare → CompileCount artmaz; 50 öğeli belgede ısınmış Prepare < 5 ms (ortalama, 20 tekrar).
  8. Hatalar: elle düzenlenmiş JSON'da "effect":"shak" → Prepare Errors'ta UNKNOWN_EFFECT, hint "shake", diğer öğe yine render edilir.
     --effects-dir klasörüne bozuk bir .sksl (derlenmeyen satır) koy → COMPILE_ERROR, message'da doğru satır numarası (kullanıcının dosyasına göre).
  9. RenderFrameToPng: PNG var, boyut 1280x720; --height 360 eşdeğeriyle 640x360.
 10. Export (shake+flash, 4 sn): mp4 var; VideoInfo.Probe → 1280x720, 30/1, kare sayısı 120 ±1, ses var; ilerleme azalmaz, son 1.0, ≥ 5 farklı değer.
 11. Önizleme = çıktı: dışa aktarılan mp4'ün kare 31'i (FrameReader ile okunur) ile RenderFrame çıktısı arasında ortalama mutlak fark < 3.0
     (x264 kaybı payı) — aynı karede aynı efekt.
 12. A/V senkronu (RISKLER B2): lavfi ile t=1.000'de beyaz kare + aynı anda bip içeren 3 sn klip → efektsiz Export → çıktıda ilk beyaz karenin
     zamanı ile ses başlangıcı arası ≤ 0,034 sn. (Ses başlangıcını ffmpeg silencedetect ya da ham PCM okumasıyla bul; yöntemi raporda yaz.)
 13. İptal: Export'u %25 civarında iptal et → OperationCanceledException; çıktı dosyası YOK; yetim ffmpeg yok (iptalden önce/sonra
     bu sürecin başlattığı ffmpeg PID'lerini izle — paralel başka ffmpeg'ler sayımı bozmasın).
 14. vfxcli uçtan uca (Process ile, stdout UTF-8 okunur): new → apply (shake + flash, iki komutluk JSON dizisi) çıkış 0 ve createdIds [fx_1, fx_2]
     → describe "fx_1 shake" içeriyor → frame --at 1033 --out ... çıkış 0, PNG var → render --height 360 çıkış 0, mp4 640x360
     → apply ile "shak" çıkış 1, stdout JSON'da code UNKNOWN_EFFECT ve hint içinde "shake" → bilinmeyen alt komut "rendr" çıkış 2, "render" önerisi
     → commands çıktısı geçerli JSON dizi (9 komut) → catalog --effects-dir (geçerli kullanıcı efekti) içinde "user/<kod>".
 15. Başarım (BİLGİ; yalnız bariz hatada KALDI): 1920x1080, 3 efekt, ms/kare (ortalama 30 kare) — 150 ms'yi aşarsa KALDI; Export fps'i yaz.
- Gerekli PNG'leri %TEMP%\RenderSandbox'a yaz: frame31_fx.png (shake+flash kare 31), export_frame31.png. Yollarını çıktıda bas.

## DOKUNMA
- MyProject.Effects ve MyProject.Video'nun HİÇBİR dosyası (eksik bir şey bulursan raporda yaz, kendin değiştirme).
- MyProject.Engine'de yalnız: yeni Render\ klasörü, DirectoryEffectSource.cs, ErrorCodes'a ekleme, yukarıdaki (a)(b) düzeltmeleri.
- BLL, DAL, UI, Database, hocanın güvenlik/oturum kodu.
- _PLANLAMA\ içinde yalnızca bu görev dosyasının "WORKER RAPORU" bölümü. git commit ATMA.

## Hedef değerler
- 1080p, 3 efekt, boş makinede ≈ 15–30 ms/kare beklenir (paralel yükte daha yavaş olabilir; sınır 150 ms yalnız bariz hata için).
- Isınmış Prepare (50 öğe) < 5 ms. A/V farkı ≤ 34 ms. Önizleme–çıktı farkı ortalama < 3.0/255.

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1 → çıkış 0 (derleme 0 hata; RenderSandbox dahil 5 sandbox GEÇTİ)
- [ ] RenderSandbox 1–15 GEÇTİ; EngineSandbox hâlâ GEÇTİ
- [ ] vfxcli ve RenderSandbox iki çözümde (dotnet sln list ile kontrol)
- [ ] docs\VFXCLI.md var, örnek oturumu elle bir kez çalıştırıp çıktısını rapora koy
- [ ] grep: MyProject.Engine içinde System.Windows.Forms / SqlClient yok; render yolunda System.Random yok; render döngüsünde new byte[] yok

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: eklenen/değişen dosyalar, "Bitti sayılır" ✅/❌, RenderSandbox çıktısının tamamı,
VFXCLI.md örnek oturumunun gerçek çıktısı, `git status --short`, tahmin yürüttüğün noktalar, ve öğrenciye 3–6 cümlelik "Ne öğrendik?"
(özellikle: önizleme ile çıktının neden aynı kodu kullanması gerektiği; zamanın neden kare dizininden hesaplandığı; derlenmiş efekt önbelleği).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: EffectCache sahipliği/dispose (builder tuzağı); RenderFrame'de zaman kaynağı kare dizini mi; Export döngüsünde tampon ayırma;
  iptalde yarım dosya + ffmpeg; Prepare hatalı öğeyi atlıyor mu, Export'ta durduruyor mu; vfxcli çıkış kodları.
- Hız ölçümünü boş makinede kendim tekrarla (RISKLER G4). frame31_fx.png ve export_frame31.png'ye bak.
- Bilinçli dışarıda bırakılanlar: önizleme iş parçacığı/kare kuyruğu ve efektsiz kare önbelleği (D5) → G16'da Engine sınıfı olarak.
  `media.sourcePath` (orijinal dosya yolu, K-023) belgede yok; M1'de media.path = çalışma kopyası. M2'de proje kaydetme ile şemaya eklenir.
- Sonraki: G16 (EditorForm) — en geç 27–28 Ekim başlamalı. G13 (yerleşik efektler) G18 ile paralel verilebilirdi ama Effects/BuiltIn'e dokunur,
  RenderSandbox testleri shake/flash'a dayandığı için çakışmaz; G18 incelemesinden sonra G16 ‖ G13 ‖ G08 düşün.

---

## WORKER RAPORU
**Sonuç: tamamlandı.** `check.ps1` çıkış 0 (derleme 0 hata; 5 sandbox GEÇTİ: Effects, Engine, Library, Render, Video). Commit atılmadı.

### Eklenen / değişen dosyalar
Yeni: `MyProject.Engine\Render\` → `EffectCache.cs`, `Renderer.cs`, `RenderService.cs` (RenderFrameToPng, Export, FitHeight, WritePng), `DirectoryEffectSource.cs`;
`tools\vfxcli\` (`vfxcli.csproj`, `Program.cs`); `tools\RenderSandbox\` (`RenderSandbox.csproj`, `Program.cs`); `docs\VFXCLI.md` (≈45 satır).
Değişen: `MyProject.Engine\EngineError.cs` (ErrorCodes'a yalnız ekleme: `COMPILE_ERROR`, `NO_MEDIA`, `CANCELLED`, `RENDER_FAILED`),
`MyProject.Engine\Commands\CommandRegistry.cs` (a: "Paketteki"), `MyProject.Engine\ProjectDescriber.cs` (b: kod sütunu = max(10, en uzun kod)),
`MyProject.sln` + `MyProject.slnx` (vfxcli ve RenderSandbox; `dotnet sln list` ile doğrulandı, slnx'te de var).
`_PLANLAMA\SESSION_LOG.md` ve `YOL_HARITASI.md` `git status`'ta değişik görünüyor: bunlara ben dokunmadım (başmühendisin).

### Bitti sayılır
- ✅ check.ps1 → 0 · ✅ RenderSandbox 1–15 GEÇTİ (52 kontrol), EngineSandbox hâlâ GEÇTİ (bölüm 12 ve 16 birebir metinleri dahil) · ✅ iki çözümde
- ✅ docs\VFXCLI.md var, örnek oturum elle çalıştırıldı (aşağıda)
- ✅ grep: Engine'de System.Windows.Forms / SqlClient yok; render yolunda System.Random yok (tek `new Random` `EditorSession.cs:40`, eski komut-tohum kodu, render değil); `Render\` içinde `new byte[]` yalnız döngüden ÖNCE (RenderService 2 yerde ikişer kez) — döngüde yok.

### RenderSandbox çıktısı (tam)
```
Çalışma klasörü: C:\Users\Gly\AppData\Local\Temp\RenderSandbox  (çalışma kopyası önbelleği: ...\RenderSandbox\cache)
== 1) Boş belge: GEÇTİ  boş belge → RenderFrame çıktısı = girdi
== 2) GEÇTİ iki Renderer, kare 31 → bayt bayt aynı · GEÇTİ efektli çıktı girdiden farklı · GEÇTİ frame31_fx.png yazıldı
   PNG: C:\Users\Gly\AppData\Local\Temp\RenderSandbox\frame31_fx.png
== 3) GEÇTİ kare 29 = girdi · GEÇTİ kare 31 FARKLI (MAD=6.034 > 1.0) · GEÇTİ kare 42 = girdi
== 4) GEÇTİ kare 31 ortalama luma +109.13 (en az +40)
== 5) GEÇTİ mix=0 → girdiyle aynı
== 6) [shake, rgbsplit] ≠ [rgbsplit, shake]: GEÇTİ moveItem sonrası [fx_2, fx_1] · GEÇTİ FARKLI (114064 bayt, MAD=1.979)
   (bilgi) shake+flash çifti sıradan bağımsız mı: evet, bayt bayt aynı
== 7) GEÇTİ CompileCount artmadı (2 → 2) · GEÇTİ 50 öğeli ısınmış Prepare 0.378 ms (< 5) · GEÇTİ 50 öğe yalnız 2 derleme
== 8) GEÇTİ ayrıştırma · GEÇTİ UNKNOWN_EFFECT (hint 'shake', path tracks[0].items[0].effect) · GEÇTİ ActiveItemCount=1 · GEÇTİ hatalı belge yine render edildi
      GEÇTİ DirectoryEffectSource (bad yüklendi, broken LoadErrors'ta) · GEÇTİ COMPILE_ERROR 'Satır 12' · GEÇTİ hata önbellekte · GEÇTİ Export hatalı belgede yapılmadı
== 9) GEÇTİ PNG 1280x720 · GEÇTİ --height 360 → 640x360 · GEÇTİ medya yok → NO_MEDIA
== 10) GEÇTİ Export · GEÇTİ mp4 1280x720 @ 30/1 · GEÇTİ kare sayısı 119 (yazılan 120) · GEÇTİ ses var · GEÇTİ ilerleme azalmıyor, son 1.0, 13 farklı değer
   Export hızı: 79.437 kare/sn (1.511 sn)
== 11) GEÇTİ önizleme/mp4 MAD=1.051 (< 3.0)   PNG: C:\Users\Gly\AppData\Local\Temp\RenderSandbox\export_frame31.png
== 12) GEÇTİ ilk beyaz kare t=1 sn, ses başlangıcı t=1 sn, fark 0.083 ms (≤ 34)
== 13) GEÇTİ ffmpeg çocuğu yok · GEÇTİ OperationCanceledException · GEÇTİ iptal anında 2 ffmpeg · GEÇTİ yarım dosya silindi · GEÇTİ yetim ffmpeg yok (0)
== 14) GEÇTİ new · GEÇTİ new --force'suz çıkış 1 · GEÇTİ apply [fx_1,fx_2] · GEÇTİ describe · GEÇTİ frame · GEÇTİ render 640x360 · GEÇTİ stderr %NN
      GEÇTİ apply 'shak' UNKNOWN_EFFECT · GEÇTİ --dry-run · GEÇTİ 'rendr' çıkış 2 + 'render' · GEÇTİ commands 9 komut · GEÇTİ catalog user/e2e_tint
== 15) 1920x1080, 3 efekt: 62.073 ms/kare (RenderFrame; okuma/yazma hariç) · 1080p Export (okuma+efekt+x264+ses): 12.043 kare/sn
TÜM KONTROLLER GEÇTİ (52)
```
(Satırlar okunaklı olsun diye birleştirildi; konsolda her kontrol ayrı `GEÇTİ` satırıdır.) PNG'ler: `%TEMP%\RenderSandbox\frame31_fx.png`, `export_frame31.png`.

### VFXCLI.md örnek oturumu (gerçek çıktı, 720p 4 sn test klibi)
```
$ vfxcli new proje.vfxproj klip.mp4        → {"workingCopyPath":"...","fromCache":false,"width":1280,"height":720,"fps":"30/1","durationMs":4017,"hasAudio":true,"ok":true,"project":"...proje.vfxproj"}
$ vfxcli apply proje.vfxproj -             → {"ok":true,"revision":1,"createdIds":["fx_1","fx_2"],"warnings":[],"errors":[]}
$ vfxcli describe proje.vfxproj
Proje · v1 · 30/1 fps · medya: bf78e6c0935ec826.mp4 (4.017 sn, 1280x720)
Efekt zinciri (2):
  1. fx_1 shake      1.000–1.340 sn  amplitude=12 frequency=14  int=1 mix=1 seed=4576399
  2. fx_2 flash      1.000–1.283 sn  strength=0.85 color=#FFF2C0  int=1 mix=1 seed=13620177
İşaretler (0): —
$ vfxcli frame proje.vfxproj --at 1033 --out kare.png   → {"ok":true,"frameIndex":31,"width":1280,"height":720,"warnings":[],"errors":[]}
$ vfxcli render proje.vfxproj --out cikti.mp4 --height 360   → stderr: %0 %26 %60 %100 · stdout {"ok":true,"framesWritten":120,"elapsedMs":548,"framesPerSecond":219.0,"errors":[]}
```

### `git status --short`
```
 M MyProject.Engine/Commands/CommandRegistry.cs
 M MyProject.Engine/EngineError.cs
 M MyProject.Engine/ProjectDescriber.cs
 M MyProject.sln
 M MyProject.slnx
 M _PLANLAMA/SESSION_LOG.md        (başmühendis; ben dokunmadım)
 M _PLANLAMA/YOL_HARITASI.md       (başmühendis; ben dokunmadım)
?? MyProject.Engine/Render/
?? _PLANLAMA/GOREVLER/G18_renderer_vfxcli.md
?? docs/VFXCLI.md
?? tools/RenderSandbox/
?? tools/vfxcli/
```

### Tahmin yürüttüğüm / prompttan ayrıldığım noktalar
1. **Test 6 (sıra):** `[shake, flash]` ile `[flash, shake]` kare 31'de BAYT BAYT AYNI çıkıyor: shake yalnız konum kaydırır (örnekleme en yakın komşu), flash yalnız piksel rengini karıştırır; ikisi matematiksel olarak yer değiştirebilir. Testi `shake`+`rgbsplit` çiftiyle yaptım (rgbsplit kanal ofsetini shake'in büyütmesi sıraya bağlı; 114064 bayt farklı). Shake+flash'ın değişmeli olduğunu bilgi satırı olarak bastım. Eski çift istenirse test anlamsız olur.
2. **Test 10 kare sayısı:** ffprobe 119 saydı (yazılan 120); ±1 içinde. Çalışma kopyası 4.017 sn (ses süresi yüzünden), beklenen kare = FrameAtMs(4017) = 121 ama okuyucu 120 kare verdi; ilerleme sonda zorla 1.0'a çekiliyor.
3. **Suggest:** Engine'de `internal` olduğu için vfxcli'de Levenshtein'i çoğalttım (prompt izin veriyordu).
4. **Ek seçenek `--cache-dir`:** prompta yoktu; sandbox'ın çalışma kopyası önbelleğini %TEMP%\RenderSandbox\cache'e almak için `import/new`'e ekledim (tam yola çevrilir; yoksa projeye göreli yol kaydolurdu). `MediaImporter.CacheDirectory` ayarlanabildiği için sandbox varsayılan önbelleğe dokunmuyor.
5. **Başka ek:** `RenderService.WritePng` public (sandbox export_frame31.png için); `RenderService.FitHeight` public (VideoInfo.FitWithin örnek ister, medya belgesinde yalnız genişlik/yükseklik var). `frame` atMs medya süresi dışındaysa `OUT_OF_RANGE` döner.
6. **Hatalar:** Prepare hata kodları: bilinmeyen efekt → `UNKNOWN_EFFECT`, preset doğrulaması → `INVALID_VALUE`, derleme → `COMPILE_ERROR`; yol `tracks[i].items[j].effect|params`. Export'ta Prepare hatası varsa `RENDER_FAILED` + `PrepareErrors` (vfxcli bunları `errors` dizisinde birleştirir). `Export` ffmpeg yazma hatalarında (`InvalidOperationException`) istisna fırlatabilir; vfxcli bunu yakalayıp çıkış 1 yazar.
7. **Aynı kare ardışık okuma:** `frame` her çağrıda tek bir ffmpeg başlatıyor (ilk kareye ~100 ms); önizleme önbelleği G16'nın işi.
8. **EffectCache özet hesabı:** SHA-256'yı Sksl string nesnesi başına `ConditionalWeakTable` ile bir kez hesaplıyor (50 öğede ısınmış Prepare 0,38 ms).
9. `vfxcli.exe.config` sandbox bin'ine kendiliğinden kopyalandı; ayrıca bir şey gerekmedi.
10. Paralel yük yoktu; 1080p 3 efekt 62 ms/kare (hedef 15–30 ms'in üstünde; sınır 150). Skia CPU yolu; hız işi G16/D5 önbelleğinde ya da GPU'da ele alınır. Yerel tekrar ölçümü başmühendise kalır.

### Ne öğrendik?
Önizleme ile dışa aktarma AYNI `Renderer`'dan geçer; ikisi için ayrı kod yazsaydık zamanla birbirinden ayrılırlardı ve "ekranda gördüğüm videoda yok" hatası çıkardı (testte önizleme karesi ile mp4 karesi arasında fark yalnız x264 kaybı kadar: ortalama 1/255). Zamanı milisaniyeden değil KARE NUMARASINDAN hesaplıyoruz: 29.97 fps gibi kesirli hızlarda ms→double→kare çevirmesi her karede küçük hata biriktirir ve efektin başlama karesi kayar; kare numarası tamsayıdır, kayma olmaz. Shader derlemek pahalıdır, bu yüzden derlenmiş efektleri önbellekte tutuyoruz: belge her değiştiğinde (kaydırıcı sürüklerken saniyede onlarca kez) zincir yeniden kurulur ama derleme yapılmaz; 50 öğelik zincir yarım milisaniyede hazır. Önbellek anahtarı efekt kodunun özeti olduğu için kullanıcı efektin dosyasını değiştirirse otomatik yeniden derlenir. Son olarak: iki efektin sırası her zaman sonucu değiştirmez (shake ile flash yer değiştirebilir) ama geometriye bakan efektlerde (rgbsplit) değiştirir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · ✅ ONAY**
- `check.ps1` BM tarafından boş makinede yeniden: çıkış 0, 5 sandbox GEÇTİ; RenderSandbox tek başına 52/52.
- Kod: `EffectCache` derlenmiş efektlerin tek sahibi, yalnız kendi Dispose'unda bırakıyor (builder tuzağı yok); derleme hatası da önbellekte.
  `RenderFrame` zamanı kare dizininden alıyor (K-024). Export'ta iki tampon döngü öncesi; iptal/hata → using ile ffmpeg kapanır, yarım dosya silinir.
  Prepare hatalı öğeyi atlıyor, Export durduruyor (istenen ayrım). Effects/Video'ya dokunulmamış; Engine'de yalnız izinli üç dosya.
- Gözle: frame31_fx.png ile export_frame31.png aynı (flaş tepesi + shake); MAD 1.05.
- Elle vfxcli (Türkçe yol "vfx dene ğüş", 29.97 fps 1080p klip, `çıktı.mp4`): new → apply (shake+rgbsplit+marker) → describe → frame (kare 61, 854x480)
  → render 180 kare 30000/1001 ✔; `"çok"` → BAD_TYPE çıkış 1; `--at 1,5` → USAGE çıkış 2. Hepsi doğru.
- Hız (boş makine): 1080p, 3 efekt hepsi aktif **58 ms/kare** (yalnız efekt); 1080p Export ~12 kare/sn (10 sn klip ≈ 25 sn). Efektsiz kısımlar ~57–79 kare/sn.
  M1 için kabul. G05'teki 15 ms tek birleşik shader içindi; zincirde her efekt ayrı geçiş + bayt kopyası. 480p önizleme G16'da ölçülecek (hedef < 33 ms).
- Notlar (sonraya): `EffectCache` sınırsız büyür (kullanıcı efektini çok düzenlerse) — G12'de LRU/temizlik; `describe` medyayı önbellek adıyla gösteriyor
  (orijinal ad yok — `media.sourcePath` M2).
