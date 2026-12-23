# Video Efekt Editörü — LLM ve geliştirici kılavuzu

Matematikle üretilen efektleri (SkSL shader) videolara uygulayan, efektleri preset/paket olarak kaydettiren,
giriş-kayıt sistemli WinForms uygulaması. Okul projesi + VFX öğrenme projesi.

## Komutlar

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1   # TEK KALİTE KAPISI: derleme + tools\*Sandbox hepsi; çıkış 0 = geçti
dotnet build MyProject.sln                                       # yalnız derleme
sqlcmd -S localhost -E -C -i Database\<script>.sql               # SQL script (localhost, Windows auth)
```
Bir işi "bitti" saymadan önce `check.ps1` çıkış kodu 0 olmalı. Aynı anda başka bir görev çalışıyorsa onun yarım
sandbox'ı yüzünden kalabilir: bunu raporda belirt.

## Yapı ve bağımlılık yönü

```
Entities ← Helpers ← DAL ← BLL ← UI          (hocanın kılavuzundaki katmanlı yapı; UI yalnız BLL'yi çağırır)
UI → Engine → Effects, Video                  (Engine: ProjectDocument + komutlar + render; UI ve DB bilmez)
BLL → Effects                                 (yalnız efekt kodu/preset doğrulaması; Effects DB bilmez)
tools\vfxcli → Engine                         (komut satırı yüzü)
```
- `MyProject.Effects` — SkiaSharp efekt motoru. DB ve ffmpeg bilmez.
- `MyProject.Video` — ffmpeg/ffprobe süreçleri, ham BGRA kareler. Efekt ve Skia bilmez.
- `MyProject.Engine` — proje belgesi, `EditorSession` komutları, geri al/yinele, Video+Effects birleşimi.
- `tools\<Ad>Sandbox` — konsol test programları; `Database\*.sql` — idempotent tablo script'leri; `docs\` — biçim belgeleri.
- **İş mantığı formda olmaz.** Form yalnız komut gönderir ve modeli çizer.

## Kod kuralları

- .NET Framework 4.8, **C# 7.3** (record, switch ifadesi, `using var`, nullable reference types YOK).
- JSON: Newtonsoft.Json 13.0.3. Çizim: SkiaSharp 3.116.1. Yeni exe'ler `PlatformTarget x64`.
- Tanımlayıcılar İngilizce, yorumlar Türkçe. Efekt/formül kodunda formülün **gözle ne yaptığını** yorumla (öğrenci öğreniyor).
- Kaynak dosyalar UTF-8. Dosyaları editör araçlarıyla yaz; PowerShell `Set-Content`/`Out-File` ile kaynak YAZMA (kodlamayı bozar).
- Yeni proje → hem `MyProject.sln` hem `MyProject.slnx`'e ekle (`dotnet sln ... add`).
- SQL yalnız `DbConnectionFactory` + `SqlParameter` ile; string birleştirerek SQL **yasak**. Yeni tablo → `Database\*.sql`, `IF NOT EXISTS`.
- Servisler `DataResult<T>`/`Result` döndürür, kayıt sahipliğini (`CurrentSession.UserId`) serviste kontrol eder,
  önemli olayları `AuditService.Log` ile kaydeder.
- Hatalar anlaşılır Türkçe ve makinece okunur olsun: ne yanlış + geçerli değerler/aralık + mümkünse "bunu mu demek istediniz".

## Arayüz (WinForms) kuralları — "yumuşak modern", koyu + açık tema (tasarım belgesi: `docs\TASARIM.md`)
- Görünüm: yuvarlak köşe (8 px), düz yüzey, gölge yok, tek vurgu rengi; ekranda en fazla 1 birincil düğme. Koyu ve açık tema, kullanıcı seçer.
- Renk, yazı tipi ve boşluk **yalnız `UiTheme`'den** (`MyProject.UI\UiTheme.cs`: belirteçler `Background`, `Surface`, `SurfaceRaised`, `Text`,
  `MutedText`, `Accent`…; temaya göre değişen özellikler). Formda sabit `Color.FromArgb`, `new Font(...)` ya da sihirli piksel boşluğu yazılmaz.
- Form kökünde `UiTheme.Apply(this)` (alt kontrolleri özyinelemeli boyar, tema değişince yeniden uygular). Kendi çizen kontrol `IThemeAware` olur.
- Yeni ekranda Windows'un hazır kontrolleri yerine kit (`MyProject.UI\Controls\`): `RoundButton`, `CardPanel`, `ModernSlider` (TrackBar yerine),
  `NumberBox` (NumericUpDown yerine), `SegmentedTabs` (TabControl başlıkları yerine), `ToggleSwitch`, `ColorSwatch`.
- Giriş, kayıt, ana menü ve kullanıcı yönetimi formları da temaya girer (yalnız renk; yerleşimleri ve olayları değişmez). Ana menüye düğme `MainMenuExtras` ile eklenir.
- Tekrar eden parçalar UserControl olur (parametre paneli, efekt listesi, zaman çizgisi); form onları yalnız yerleştirir.
- Form iş mantığı içermez: kullanıcı eylemi = `EditorSession` komutu ya da BLL çağrısı; form yalnız sonucu gösterir.
- Bu mevcut formların (Login, kullanıcı yönetimi vb.) yerleşimi tasarım için değiştirilmez.

## Veri biçimleri (yapay zekâ ve insanlar aynı biçimi kullanır)

- Efekt = tek `.sksl` dosyası. **Biçimin tek tanımı: `docs\EFEKT_YAZMA.md`.**
- Her JSON'da `schemaVersion`. Zaman dış biçimlerde **tamsayı ms** ve alan adında birim (`startMs`, `decayMs`).
- Konum/boyut 0–1; piksel parametreleri `@unit px` ve 1080p referanslı.
- Öğelere kalıcı metin kimliğiyle (`fx_1`), efektlere `code` ile (`shake`, kullanıcınınki `user/<code>`) başvurulur.
- **Belirlenimlilik:** aynı girdi + ayar + zaman = bayt bayt aynı çıktı. `System.Random` render yolunda YASAK; rastgelelik tohumdan.

## Tuzaklar (hepsi bu projede yaşandı)

- **net48 + ffmpeg stdin:** `Process.StandardInput` ilk yazımda UTF-8 BOM ekler, ham video bozulur. Süreç başlatmadan önce
  `Console.InputEncoding = new UTF8Encoding(false);`.
- **ffmpeg stderr** asenkron okunmalı (`BeginErrorReadLine`), yoksa tampon dolar ve süreç kilitlenir.
- **SkiaSharp 3.116.1:** `SKRuntimeShaderBuilder`'ı dispose etmek bağlı `SKRuntimeEffect`'i de yok eder → sonraki kullanımda
  `AccessViolationException` (yakalanamaz). Efekt başına tek builder, ömür boyu; yalnız `Build()` çıktısını dispose et.
- **SkiaSharp 3.116.1 `Build()` çöp toplayıcıyla yarışır:** geçici uniform verisi native çağrı sırasında silinebilir → yığın bozulur, süreç
  sonraki bir çizimde çöker. Builder'da `Build()` çağırma; `RuntimeBuild.Shader(builder)` / `RuntimeBuild.Blender(builder)` kullan.
- **Skia uniform'ları:** yalnız `SKRuntimeEffect.Uniforms` listesindeki isimleri ata; bildirilmemiş uniform hata verir.
  SkSL yerleşik adları (`degrees`, `length`, `step`…) uniform adı olamaz (`angleDeg`, `blurLength` kullan).
- **CPU Skia hızı (1080p):** her `image.eval` ≈ 15 ms, `noise2` ≈ 60 ms, `hash12` ≈ 15 ms. Kapı 100 ms/kare; çok örnekli bulanıklıklar yalnız
  EffectsSandbox `HeavyByDesign` listesinde (250 ms). Yeni efektte örnek/gürültü sayısını buna göre seç.
- **MCP SDK + SkiaSharp (net48):** `System.Runtime.CompilerServices.Unsafe` sürüm çakışması otomatik çözülmez → `tools\vfxmcp\App.config`'deki
  binding redirect gerekir. MCP sunucusunda stdout yalnız protokoldür; günlük stderr'e.
- **Türkçe Windows:** sayıları `CultureInfo.InvariantCulture` ile ayrıştır/yaz (ondalık virgül); küçük harfe çevirirken
  `ToLowerInvariant()` (tr-TR'de `"I".ToLower()` = `"ı"`).
- **SQL harmanlaması `Turkish_CI_AS`:** büyük/küçük harf duyarsız; `LIKE '[a-z]%'` desenleri `COLLATE Latin1_General_BIN` ister.
  Dosya yolu karşılaştırmasında da dikkat: Türkçe harmanlamada `i` ile `I` eşleşmez (`ı`/`İ` ayrı harf); yolları karşılaştırmadan önce
  C#'ta `ToUpperInvariant()` ile normalleştir ya da `COLLATE Latin1_General_CI_AS` kullan.
- PowerShell 5.1 `Get-Content` BOM'suz UTF-8'i bozuk gösterir; dosya okumak için editör araçlarını kullan.
- **Telefon videosu rotasyonu:** ffprobe kodlanmış boyutu (1280×720) verir, ffmpeg kareyi döndürüp 720×1280 verir.
  Kare boyutunu hep `VideoInfo.DisplayWidth/Height`'ten al.
- **ffmpeg kesik/içi bozuk dosyada çoğu zaman 0 ile çıkar:** çıkış kodu tek başına yetmez; kare sayısına ve stderr'e de bak
  (`FrameReader.Finish(expected)` → `FrameReadOutcome`). Önbelleğe/çıktıya giden dosyayı önce `.part`'a yaz, doğrula, sonra taşı.
- **EditorSession belgeyi her komutta değiştirir:** `var d = s.Document;` önbelleği bayatlar; komuttan sonra hep `s.Document` oku.
- **fps rasyoneldir** (`FrameRate {Num, Den}`, ffmpeg'e `"30000/1001"`); `double` saklama, 29.97'de kayar.
- **Kare tamponları:** render/okuma döngüsünde kare boyutlu `new byte[]` yok (1080p = 8,3 MB → büyük nesne yığını parçalanır); tamponu yeniden kullan.
- **İş parçacığı:** Skia nesneleri ve kare okuyucu yalnız render iş parçacığında; UI'ya bitmiş kare verilir. Paylaşılan değişebilir durum yok.
- **GL kontrolü (SKGLControl) ekran görüntüsünde SİYAH:** `PrintWindow`/`DrawToBitmap` GL yüzeyini yakalamaz. Görüntü testinde kareyi GL'den
  geri oku; sandbox'larda `PreviewBackend = Cpu`. Kütüphane varsayılanı CPU'dur (belirlenimlilik); GPU'yu yalnız arayüz (önizleme, dışa aktarma) ister.
- ffmpeg süreçleri Job Object'e bağlı başlatılır (uygulama ölünce ölsünler); metin akışlarında `StandardOutputEncoding = UTF8`.

## Test

- Her katmanın `tools\<Ad>Sandbox` konsolu var: **argümansız** çalışır, her kontrol için `GEÇTİ`/`KALDI` yazar,
  sonda `TÜM KONTROLLER GEÇTİ`, çıkış kodu 0/1. `check.ps1` hepsini otomatik çalıştırır (`dotnet run --no-build`,
  çalışma dizini depo kökü olur): göreli yollara güvenme, çıktıyı `%TEMP%\<Ad>Sandbox`'a yaz, kendi dosyalarını
  `AppDomain.CurrentDomain.BaseDirectory`'den ya da gömülü kaynaktan oku.
- Görüntü testleri kodlanmış mp4 üzerinde değil, işlenmiş ham kareler/PNG üzerinde yapılır.
- Hız kontrolleri yalnız `VFX_PERF_STRICT=1` iken kapı; başmühendis boş makinede bu bayrakla çalıştırır.

## Dokunma

- Mevcut güvenlik/oturum kodu: `PasswordHasher`, `PasswordPolicyValidator`, `AuthService`, `CurrentSession` (görev açıkça istemedikçe). Bu kodu öğrenci
  hocanın kılavuzuna göre (başka bir LLM ile) yazdı; koddaki "Kılavuz Madde N" atıfları o kılavuza aittir, silme.
- `_PLANLAMA\` başmühendisin planlama klasörüdür: görev promptun aksini söylemedikçe okuma, yalnız kendi görev dosyanın
  "WORKER RAPORU" bölümünü yaz.
- `git commit` atma; commit'i inceleme sonrası öğrenci atar.
