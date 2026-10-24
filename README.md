# Video Efekt Editörü

Matematikle üretilen efektleri (SkSL shader) videolara uygulayan, efektleri zamanlamasıyla preset ve paket olarak kaydeden, giriş-kayıt sistemli WinForms video efekt editörü.
Bir efekt, her piksel için çalışan küçük bir formüldür (`renk = f(konum, zaman, ayarlar)`); uygulama bu formülleri videonun her karesine uygular, ön izler ve mp4 olarak yazar.

| Editör (koyu tema) | Parametreler + zarf grafiği |
|---|---|
| ![Editör, koyu tema](docs/img/editor_koyu.png) | ![Parametreler ve zarf](docs/img/parametreler_zarf.png) |

| Presetlerim (üstüne gelince oynar) | Shader editörü (satır numaralı hata) |
|---|---|
| ![Presetlerim kartları](docs/img/presetlerim.png) | ![Shader editörü](docs/img/shader_editoru_hata.png) |

| Dışa aktarma | Editör (açık tema) |
|---|---|
| ![Dışa aktarma](docs/img/disa_aktar.png) | ![Editör, açık tema](docs/img/editor_acik.png) |

## Özellikler

- **44 yerleşik efekt, 6 kategoride:** Darbe (Sarsıntı, Flaş, Zoom Vuruşu, Dönme Sarsıntısı, Kamera Sekmesi, Stroboskop…) · Renk (Parlaklık/Kontrast/Doygunluk, Ton Kaydırma,
  İki Ton, Posterleştir…) · Bozulma (Blok Glitch, Girdap, Balık Gözü, Su Halkası, Yön Bulanıklığı…) · Doku (Film Greni, VHS, CRT, Kara Kalem, Yarım Ton…) ·
  Çerçeve (Vinyet, Sinema Bandı) · **Işık** (Işık Sızıntısı, Şok Halkası, Hız Çizgileri, Kıvılcımlar — siyah zeminde ışık, `add`/`screen` karışımıyla bindirilir).
  Tam liste: [docs/EFEKT_YAZMA.md §11](docs/EFEKT_YAZMA.md).
- **Proje kaydet/aç (`.vfxproj`):** son projeler, 60 sn'de bir otomatik kayıt ve kurtarma; proje dosyası dışarıda (vfxcli, yapay zekâ) değişince editör canlı yükler, Ctrl+Z geri alır.
- **Paket dışa/içe aktarma (`.pkt.json`):** paket, presetleri ve kendi efektlerinin kodu tek dosyada; başka hesap/bilgisayar içe aktarır. Biçim: [docs/PAKET_BICIMI.md](docs/PAKET_BICIMI.md).
- **Zaman çizgisinde küçük resim şeridi ve ses dalga formu;** `vfxcli scenes` ile sahne kesmelerini bulup işaret/efekt koyma, GIF dışa aktarma.
- **MCP sunucusu (`tools\vfxmcp`):** Claude Code gibi yapay zekâ asistanları editörü araçlarla kullanır (proje aç, komut uygula, kareyi görüntü olarak gör, dışa aktar). Bkz. [docs/MCP.md](docs/MCP.md).
- **Canlı önizleme** (en çok 480p, efektler anında görünür) ve CapCut benzeri düzen: solda kütüphane, ortada önizleme, sağda parametreler, altta zaman çizgisi.
- **Katmanlı, sürükle-bırak zaman çizgisi:** efekti kütüphaneden zaman çizgisine sürükle, sağ kenarından uzat, yakalama çizgileri, işaretler, **Geri Al / Yinele** (her işlem tek bir komut).
- **Zarf:** her efektin "ne zaman, ne kadar güçlü" olduğunu gösteren grafik (yükseliş · tutma · sönüm · eğri) ve ortak ayarlar (başlangıç, şiddet, karışım, tohum).
- **Preset ve paket (ekle / listele / düzenle / sil):** ayarlanmış bir efekti ad vererek kaydet; birkaç preseti gecikmeleriyle bir **pakete** topla (ör. shake + flash + shake) ve tek hareketle zaman çizgisine bırak.
- **Kendi efektini yaz:** tek `.sksl` dosyası; renklendirmeli kod editörü, **satır numaralı** derleme hatası, 1080p için **ağırlık tahmini** (hafif / orta / ağır) ve canlı önizleme. Biçim: [docs/EFEKT_YAZMA.md](docs/EFEKT_YAZMA.md).
- **Koyu ve açık tema** (kullanıcı seçer, hatırlanır). Tasarım belgesi: [docs/TASARIM.md](docs/TASARIM.md).
- **Dışa aktarma:** çözünürlük (480p / 720p / kaynak), kalite, **ses dahil**, ilerleme + kalan süre, **iptal** (yarım dosya silinir).
- **Giriş / kayıt / rol / denetim kaydı:** Admin ve User rolleri, parola politikası, parola sıfırlama, her önemli olayın denetim kaydı.
- **vfxcli:** aynı işi komut satırından yapar (LLM'ler için JSON çıktılı). Bkz. [docs/VFXCLI.md](docs/VFXCLI.md).

## Gereksinimler

- Windows 10/11, **x64**, **.NET Framework 4.8**.
- **SQL Server** (Express yeterli) — kullanıcılar, presetler, paketler ve kullanıcı efektleri burada durur.
- **ffmpeg "full" derlemesi** (gyan.dev). Telefonların HDR videoları için `zscale` filtresi gerekir; "essentials" derlemede yoktur, HDR video açılırken uygulama bunu söyleyip durur.
- **Visual C++ 2015–2022 x64 yeniden dağıtılabilir paketi** (SkiaSharp'ın yerel kütüphanesi için; yoksa `Unable to load DLL 'libSkiaSharp'` hatası çıkar).
- Derlemek için Visual Studio 2022 **ya da** .NET SDK (`dotnet build`; proje `net48` hedefler).

## Kurulum

1. **Depoyu al** ve bir PowerShell'i depo klasöründe aç.
2. **Veritabanını kur** (script'ler tekrar çalıştırılabilir; sırası önemli):
   ```powershell
   sqlcmd -S localhost -E -C -i Database\CreateDatabase.sql
   sqlcmd -S localhost -E -C -i Database\CreateEffectTables.sql
   ```
   `CreateDatabase.sql` `SecureUserManagementDB` veritabanını, kullanıcı/rol/denetim tablolarını ve `Admin`, `User` rollerini açar; `CreateEffectTables.sql` efekt, preset ve paket tablolarını ekler.
   SQL Server Express adlı örnekte sunucu adı `localhost` değil `.\SQLEXPRESS`'tir: komutlarda `-S .\SQLEXPRESS` yaz.
3. **Bağlantı dizesini** sunucuna göre ayarla: `MyProject.UI\App.config` içindeki `DbConn` satırında `Server=localhost` kısmını değiştir (Express için `Server=.\SQLEXPRESS`).
   Windows kimlik doğrulaması kullanılır (`Integrated Security=True`); kullanıcı adı/parola yazılmaz.
4. **ffmpeg'i kur** ve PATH'e ekle:
   ```powershell
   winget install Gyan.FFmpeg
   ```
   Yeni bir PowerShell aç (PATH yenilensin) ve kontrol et — ikinci komut `zscale` satırını yazmalı:
   ```powershell
   ffmpeg -version
   ffmpeg -filters | findstr zscale
   ```
5. **Derle:**
   ```powershell
   dotnet build MyProject.sln
   ```
6. **Çalıştır:**
   ```powershell
   .\MyProject.UI\bin\Debug\net48\MyProject.UI.exe
   ```
   İlk açılışta 44 yerleşik efekt otomatik olarak veritabanına eşitlenir (birkaç saniye sürebilir; sonraki açılışlarda yalnız değişen efektler güncellenir).
7. **İlk hesap:** giriş ekranındaki **Hesap oluştur** bağlantısıyla hesap aç; kayıtla açılan hesap `User` rolündedir ve editörün tamamını kullanır.
   Kullanıcı yönetimi ve denetim kaydı ekranları `Admin` rolüne aittir. Betikler hazır bir yönetici hesabı eklemez; ilk yöneticiyi bir kayıtlı hesabı yükselterek yap:
   ```powershell
   sqlcmd -S localhost -E -C -d SecureUserManagementDB -Q "UPDATE Users SET RoleId = (SELECT RoleId FROM Roles WHERE RoleName = 'Admin') WHERE Email = N'kendi@epostan.com'"
   ```

## Kullanım (kısa akış)

1. Giriş yap → ana menüden **Video Editörü**.
2. **Video Aç…** (ya da dosyayı pencereye sürükle). Video önce bir *çalışma kopyasına* çevrilir (değişken kare hızı, telefon rotasyonu, HDR düzeltilir); ilk seferde birkaç saniye sürer, sonra önbellekten açılır.
3. Soldaki **Efektler** sekmesinden bir efekti zaman çizgisine sürükle.
4. Sağda **Parametreler**'i ve **Zarf** grafiğini ayarla; oynat (Boşluk) ve sonucu önizlemede gör.
5. Beğendiğin ayarı **Preset olarak kaydet…** ile adlandır; **Presetler** sekmesinde kart olarak görünür.
6. **Paketlerim**'den birkaç preseti gecikmeleriyle bir pakete topla; **Paketler** sekmesinden zaman çizgisine bırak (tek Geri Al ile geri alınır).
7. **+ Yeni efekt…** ile shader editörünü aç, kendi efektini yaz; **Derle (F5)** hatayı satır numarasıyla ve ağırlık tahminini gösterir, **Kaydet (Ctrl+S)** efekti kütüphanene ekler.
8. **Dışa Aktar…** (Ctrl+E): dosya, çözünürlük, kalite, ses → **Başlat**.
9. Ana menüdeki **Görünüm** düğmesi (ya da editördeki tema düğmesi) koyu/açık temayı değiştirir.

10 dakikalık gösterim senaryosu ve olası sorular: [docs/SUNUM.md](docs/SUNUM.md). Yedek demo videosu ve ekran görüntüleri için betikler: [tools/demo/README.md](tools/demo/README.md).

## Mimari

```
Entities ← Helpers ← DAL ← BLL ← UI           (katmanlı yapı: UI yalnız BLL'yi çağırır)
                              UI → Engine → Effects, Video
                              BLL → Effects     (yalnız efekt kodu/preset doğrulaması)
                  tools\vfxcli → Engine         (komut satırı yüzü)
```

| Proje | Sorumluluğu |
|---|---|
| `MyProject.Entities` / `Helpers` / `DAL` / `BLL` | Veri sınıfları, yardımcılar (parola, e-posta), SQL erişimi (yalnız `SqlParameter`), iş kuralları (sahiplik, yetki, denetim) |
| `MyProject.Effects` | SkiaSharp efekt motoru: `.sksl` ayrıştırma, derleme, zarf, çizim. Veritabanını ve ffmpeg'i bilmez |
| `MyProject.Video` | ffmpeg/ffprobe süreçleri, ham kare okuma/yazma. Efekti ve Skia'yı bilmez |
| `MyProject.Engine` | Proje belgesi, `EditorSession` komutları + geri al/yinele, önizleme ve dışa aktarma. UI ve veritabanını bilmez |
| `MyProject.UI` | WinForms ekranları; **iş mantığı içermez**, komut gönderir ve modeli çizer |

- **Efekt = tek `.sksl` dosyası** (üst bilgi JSON + parametre işaretleri + `half4 main(float2 p)`); tek tanım: [docs/EFEKT_YAZMA.md](docs/EFEKT_YAZMA.md). Arayüzdeki kaydırıcılar dosyadaki işaretlerden kendiliğinden oluşur.
- **Belirlenimlilik:** aynı video + ayar + zaman = bayt bayt aynı kare. Rastgelelik yalnız tohumdan gelir (tohum projeye yazılır); render yolunda `System.Random` yoktur.
- **Komut katmanı:** her düzenleme (efekt ekle, parametre değiştir, paket yerleştir) bir komuttur; form ve `vfxcli` aynı komutları kullanır, geri al/yinele komut yığınından gelir.
- ffmpeg ayrı süreç olarak çalışır; uygulama kapanınca süreçler de kapanır (Job Object). Kareler tampon yeniden kullanılarak akıtılır, büyük videoda bellek şişmez.

## Kalite

Tek kalite kapısı: derler ve `tools\*Sandbox` konsol testlerini çalıştırır; çıkış kodu 0 = hepsi geçti.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1
```

| Sandbox | Neyi sınar |
|---|---|
| `EffectsSandbox` | Efekt ayrıştırma/derleme, zarf eğrileri, 44 efektin görüntü doğruluğu (altın kareler), add/screen/multiply karışımı |
| `VideoSandbox` | ffmpeg/ffprobe, kare okuma/yazma, içe aktarma (rotasyon, değişken fps, HDR) |
| `EngineSandbox` | Proje belgesi, komutlar, geri al/yinele, doğrulama hata mesajları |
| `RenderSandbox` | Render, belirlenimlilik, dışa aktarma, `vfxcli` komutları |
| `LibrarySandbox` | Preset/paket/efekt kütüphanesi (DAL + BLL), sahiplik, silme zinciri |
| `ThemeUiSandbox` | Koyu/açık tema, kontrast eşikleri, kontrol kiti (düğme, kaydırıcı, sayı kutusu…) |
| `PresetUiSandbox` | Presetlerim ekranı, parametre paneli, kartlar |
| `PackUiSandbox` | Paketlerim ekranı, zamanlama hesabı, düzenleme formu |
| `EditorUiSandbox` | Editör düzeni, önizleme oynatıcısı, kütüphane kartları |
| `TimelineSandbox` | Zaman çizgisi: sürükleme, yakalama, kenardan uzatma, işaretler |
| `ShaderUiSandbox` | Shader editörü, hata/ağırlık denemesi, Efektlerim ekranı, `vfxcli check-effect` |
| `McpSandbox` | MCP sunucusu: araç listesi, proje aç, komut uygula, kare görüntüsü, hata ipuçları, dışa aktarma ve iptal |
| `ExportUiSandbox` | Dışa aktarma diyaloğu, kalan süre tahmini, iptal |

Hız denetimleri yalnız `VFX_PERF_STRICT=1` iken kapıdır (boş bir makinede): `$env:VFX_PERF_STRICT = "1"; powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1`

## Sorun giderme

| Belirti | Neden / çözüm |
|---|---|
| `Unable to load DLL 'libSkiaSharp'` | Visual C++ 2015–2022 **x64** yeniden dağıtılabilir paketini kur; uygulamayı x64 çalıştır |
| "ffmpeg bulunamadı" | ffmpeg PATH'te değil: `winget install Gyan.FFmpeg`, sonra **yeni** bir terminal/uygulama aç |
| HDR (telefon) video açılmıyor / uyarı veriyor | ffmpeg "essentials" derlemesi: `zscale` yok. "full" derlemeyi kur (`winget install Gyan.FFmpeg`) ve `ffmpeg -filters \| findstr zscale` ile doğrula |
| SQL'e bağlanamadı | Sunucu adı yanlış: `MyProject.UI\App.config` içindeki `Server=` değerini kontrol et (`localhost` ya da `.\SQLEXPRESS`); SQL Server hizmeti çalışıyor mu? |
| Derleme: "dosya başka işlem tarafından kullanılıyor" | Açık `MyProject.UI.exe`'yi kapat, yeniden derle |
| Tablo/veritabanı yok hatası | Kurulum 2. adımdaki iki script sırayla çalıştırılmamış |
| Sayılar virgül/nokta karışıyor (Türkçe Windows) | Bilgi: uygulama sayıları her yerde `InvariantCulture` ile yazar/okur; `.sksl` ve JSON'da ondalık **nokta** kullan |

## Lisanslar

SkiaSharp (MIT), Newtonsoft.Json (MIT). ffmpeg derlemeye göre LGPL/GPL'dir; uygulama ffmpeg'i **ayrı süreç** olarak çalıştırır, kendisiyle birlikte dağıtmaz — kullanıcı kendi kurar.
