# Video Efekt Editörü

Müziğin vuruşuna göre edit yapan, efektleri matematikle üreten bir Windows video editörü. C# ve WinForms ile yazıldı.
Her efekt, her piksel için çalışan küçük bir formüldür (`renk = f(konum, zaman, ayarlar)`); uygulama bu formülleri videonun her karesine uygular, canlı ön izler ve mp4 olarak yazar.

*A beat-synced video effects editor for Windows, written in C#. [English summary](#english-summary)*

![Vuruşa kilitli tanıtım editi](docs/img/demo.webp)

*3B sahneler three.js ile çizildi; ışıma, sarsıntı, renk kayması, geçişler ve başlık bu editörün motorundan. Müziği de uygulama üretti (120 BPM).*

![Editör](docs/img/editor_koyu.webp)

### 107 efektten 12'si

![Efekt galerisi](docs/img/efektler.webp)

| Müziğin vuruşuna göre efekt | Açık tema |
|---|---|
| ![Vuruş paneli](docs/img/vurus.webp) | ![Açık tema](docs/img/editor_acik.webp) |

| Kendi efektini yaz (satır numaralı hata) | Ana ekran |
|---|---|
| ![Shader editörü](docs/img/shader_editoru_hata.png) | ![Ana ekran](docs/img/ana_ekran.png) |

## Öne çıkanlar

- **Vuruşa göre edit:** müziğin temposunu ve vuruşlarını bulur; efektleri tek işlemle her, her 2. ya da her 4. vuruşa dizer. Tempo yanlışsa elle düzeltilir.
- **107 efekt, 29 geçiş, 9 üretici arka plan.** Hepsi birer `.sksl` dosyası: darbe, renk, bozulma, doku, ışık, stil…
- **Kendi efektini yaz:** renklendirmeli kod editörü, satır numaralı derleme hatası, canlı önizleme ve 1080p için ağırlık tahmini. Biçim: [docs/EFEKT_YAZMA.md](docs/EFEKT_YAZMA.md).
- **Katmanlı zaman çizgisi:** video, fotoğraf, yazı, efekt ve ses katmanları; bölme, kırpma, yakalama, anahtar kareler (keyframe), hareket bulanıklığı, geri al / yinele.
- **Yazı ve altyazı:** hazır stiller, kelime kelime vurgu, SRT içe aktarma.
- **Kombolar ve hazır ayarlar:** birkaç efekti zamanlamasıyla kaydet, tek hareketle yerleştir, dosya olarak paylaş ([biçim](docs/PAKET_BICIMI.md)).
- **Dışa aktarma:** ses dahil mp4; Reels, TikTok, Shorts ve YouTube hazır ayarları; ilerleme, kalan süre ve iptal.
- **Koyu ve açık tema, Türkçe ve İngilizce arayüz.**
- **Hesap sistemi:** Admin ve User rolleri, PBKDF2 ile parola saklama, parola sıfırlama, denetim kaydı.
- **Komut satırı ve yapay zekâ:** aynı komutlar [`vfxcli`](docs/VFXCLI.md) ile terminalden, [`vfxmcp`](docs/MCP.md) ile MCP destekleyen yapay zekâ asistanlarından çalışır.

## Teknik olarak ilginç yanları

- **Belirlenimli çizim:** CPU'da aynı proje her seferinde bayt bayt aynı kareyi verir. Rastgelelik yalnız projeye yazılan tohumdan gelir.
- **Tek komut katmanı:** arayüz, komut satırı ve MCP sunucusu aynı komutları kullanır. Toplu komut ya bütünüyle uygulanır ya hiç; tek Geri Al ile geri alınır.
- **Sabit bellekle akış:** 1080p bir kare 8,3 MB'tır; kareler yeniden kullanılan tamponlarla ffmpeg'e akar, video belleğe yüklenmez.
- **Kendi arayüz kiti:** düğme, kaydırıcı, sekme ve zaman çizgisi WinForms üzerinde sıfırdan çizildi; renkler tek bir temadan gelir ([docs/TASARIM.md](docs/TASARIM.md)).

**Teknolojiler:** C# 7.3 · .NET Framework 4.8 · WinForms · SkiaSharp (SkSL) · ffmpeg · SQL Server

## Gereksinimler

- Windows 10/11, **x64**, **.NET Framework 4.8**.
- **SQL Server** (ücretsiz Express ya da LocalDB yeterli) — kullanıcılar, presetler, paketler ve kullanıcı efektleri burada durur.
- **ffmpeg:** kurulum paketinde hazır gelir. Yalnız kaynaktan derleyen geliştirici ayrıca kurar; "full" derleme (gyan.dev) olmalı: telefonların HDR videoları için gereken `zscale` "essentials"ta yoktur.
- **Visual C++ 2015–2022 x64 yeniden dağıtılabilir paketi** gerekip gerekmediği temiz bir bilgisayarda henüz denenmedi. `Unable to load DLL 'libSkiaSharp'` hatası çıkarsa bu paketi kurmayı deneyin.
- Derlemek için Visual Studio 2022 **ya da** .NET SDK (`dotnet build`; proje `net48` hedefler).

## Kurulum (hazır paket)

Paketi `tools\paket\paketle.ps1` üretir (`dist\VideoEfektEditoru.zip`).

1. `VideoEfektEditoru.zip`'i bir klasöre **tamamen** çıkar (`ffmpeg` klasörü exe'nin yanında kalmalı).
2. Bilgisayarda SQL Server yoksa **SQL Server Express**'i "Temel" (Basic) seçeneğiyle kur.
3. `MyProject.UI.exe`'yi aç. "İlk kurulum: veritabanı" penceresi gelirse **Kur**'a bas: eksik veritabanını ve tabloları uygulama kendisi oluşturur, var olan veri değişmez.
4. "Hesaplarınız hazır" penceresindeki geçici parolaları not et: **bir kez** gösterilir, ilk girişte yeni parola istenir.

Kullanıcıya verilen adımların tamamı: [tools/paket/OKU.txt](tools/paket/OKU.txt). Paketin üretilmesi, sunucunun nasıl bulunduğu ve LocalDB: [docs/KURULUM.md](docs/KURULUM.md).

## Geliştirici kurulumu (kaynaktan)

1. **Depoyu al** ve bir PowerShell'i depo klasöründe aç.
2. **ffmpeg'i kur** (uygulama önce exe'nin yanına, sonra PATH'e bakar):
   ```powershell
   winget install Gyan.FFmpeg
   ```
   Yeni bir PowerShell aç (PATH yenilensin) ve kontrol et — ikinci komut `zscale` satırını yazmalı:
   ```powershell
   ffmpeg -version
   ffmpeg -filters | findstr zscale
   ```
3. **Derle ve çalıştır:**
   ```powershell
   dotnet build MyProject.sln
   ```
   ```powershell
   .\MyProject.UI\bin\Debug\net48\MyProject.UI.exe
   ```
   Veritabanı yoksa uygulama burada da **Kur** sunar; SQL Server'ı kendisi arar (önce `MyProject.UI\App.config` içindeki `DbConn` sunucusu, sonra `localhost`, `.\SQLEXPRESS`, LocalDB).
   İlk açılışta yerleşik efektler otomatik olarak veritabanına eşitlenir (birkaç saniye sürebilir; sonraki açılışlarda yalnız değişen efektler güncellenir).
4. **İsteğe bağlı: veritabanını elle kurmak** (script'ler tekrar çalıştırılabilir; sırası önemli). Express'te sunucu adı `.\SQLEXPRESS`'tir:
   ```powershell
   sqlcmd -S localhost -E -C -i Database\CreateDatabase.sql
   ```
   ```powershell
   sqlcmd -S localhost -E -C -i Database\CreateEffectTables.sql
   ```
   Bağlantı Windows kimlik doğrulamasıyladır (`Integrated Security=True`); kullanıcı adı/parola yazılmaz.
5. **Hesaplar:** sistemde hiç yönetici yoksa uygulama ilk açılışta bir yönetici ve bir kullanıcı hesabı açar, geçici parolalarını bir kez gösterir.
   Giriş ekranındaki **Hesap oluştur** ile açılan hesap `User` rolündedir ve editörün tamamını kullanır; kullanıcı yönetimi ve denetim kaydı `Admin` rolüne aittir.

## Kullanım (kısa akış)

1. Giriş yap → ana ekranda **Yeni proje** (ya da **Video seç** / videoyu pencereye sürükle). Son projeye dönmek için **Devam et**.
2. **Medya → Medya ekle.** Video önce bir *çalışma kopyasına* çevrilir (değişken kare hızı, telefon rotasyonu, HDR düzeltilir); ilk seferde birkaç saniye sürer, sonra önbellekten açılır.
3. Soldaki **Efekt** ya da **Geçiş** bölümünden bir kartı zaman çizgisine sürükle; ayarlarını sağdaki panelden değiştir.
4. Müzik ekledikten sonra **Vuruş → Vuruşları bul**, ardından **Vuruşlara efekt koy**: önce yerlerini görürsün, sonra hepsi tek grup olarak yerleşir.
5. Birkaç efekti seçip sağ tıkla → **Kombo olarak kaydet…**; sonra **Kombo** bölümünden tek hareketle yerleştir.
6. **+ Yeni efekt…** ile kendi efektini yaz: **Derle (F5)** hatayı satır numarasıyla gösterir, **Kaydet (Ctrl+S)** efekti kütüphanene ekler.
7. **Dışa aktar** (Ctrl+E): dosya, çözünürlük, kalite, ses → **Başlat**.

Özellik, efekt ya da ayar aramak için **Ctrl+K**. Tema ve dil ana ekrandaki **Ayarlar** sayfasında.

Tanıtım editini, 3B sahneleri ve ekran görüntülerini üreten betikler: [tools/demo/README.md](tools/demo/README.md).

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
- **Belirlenimlilik:** CPU'da aynı video + ayar + zaman = bayt bayt aynı kare. Rastgelelik yalnız tohumdan gelir (tohum projeye yazılır); render yolunda `System.Random` yoktur.
- **Komut katmanı:** her düzenleme (efekt ekle, parametre değiştir, paket yerleştir) bir komuttur; form ve `vfxcli` aynı komutları kullanır, geri al/yinele komut yığınından gelir.
- ffmpeg ayrı süreç olarak çalışır; uygulama kapanınca süreçler de kapanır (Job Object). Kareler tampon yeniden kullanılarak akıtılır, büyük videoda bellek şişmez.

## Kalite

Tek kalite kapısı: derler ve `tools\*Sandbox` konsol testlerini çalıştırır; çıkış kodu 0 = hepsi geçti.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1
```

| Sandbox | Neyi sınar |
|---|---|
| `EffectsSandbox` | Efekt ayrıştırma/derleme, zarf eğrileri, efektlerin görüntü doğruluğu (altın kareler), add/screen/multiply karışımı |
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
| `HomeUiSandbox` | Ana ekran: projeler, kütüphane, ayarlar, hesap |
| `SecuritySandbox` | Giriş, parola saklama, kilitlenme, sıfırlama, veritabanı kurulumu |
| `ExportUiSandbox` | Dışa aktarma diyaloğu, kalan süre tahmini, iptal |

Hız denetimleri yalnız `VFX_PERF_STRICT=1` iken kapıdır (boş bir makinede): `$env:VFX_PERF_STRICT = "1"; powershell -NoProfile -ExecutionPolicy Bypass -File check.ps1`

## Sorun giderme

| Belirti | Neden / çözüm |
|---|---|
| `Unable to load DLL 'libSkiaSharp'` | Visual C++ 2015–2022 **x64** yeniden dağıtılabilir paketini kurmayı dene (temiz bilgisayarda denenmedi); uygulamayı x64 çalıştır |
| "ffmpeg bulunamadı" | Pakette: zip eksik çıkarılmış, tamamını yeniden çıkar. Kaynaktan derlemede: ffmpeg PATH'te değil: `winget install Gyan.FFmpeg`, sonra **yeni** bir terminal/uygulama aç |
| HDR (telefon) video açılmıyor / uyarı veriyor | ffmpeg "essentials" derlemesi: `zscale` yok. "full" derlemeyi kur (`winget install Gyan.FFmpeg`) ve `ffmpeg -filters \| findstr zscale` ile doğrula |
| "SQL Server bulunamadı" | SQL Server hizmeti çalışıyor mu? Başlatıp pencerede "Yeniden dene"ye bas. Sunucu adını elle vermek için `MyProject.UI.exe.config` (kaynakta `MyProject.UI\App.config`) içindeki `Server=` değerini değiştir |
| Derleme: "dosya başka işlem tarafından kullanılıyor" | Açık `MyProject.UI.exe`'yi kapat, yeniden derle |
| Tablo/veritabanı yok hatası | Uygulamayı kapatıp aç ve "İlk kurulum" penceresinde **Kur**'a bas |
| Sayılar virgül/nokta karışıyor (Türkçe Windows) | Bilgi: uygulama sayıları her yerde `InvariantCulture` ile yazar/okur; `.sksl` ve JSON'da ondalık **nokta** kullan |

## Lisanslar

SkiaSharp (MIT), Newtonsoft.Json (MIT); tam liste: [docs/LISANSLAR.md](docs/LISANSLAR.md).
ffmpeg ve ffprobe kurulum paketinin içinde, değiştirilmeden gelir ve uygulamadan **ayrı süreç** olarak çalışır. Paketteki derleme **GPL v3** lisanslıdır; lisans metni ve kaynak kodunun adresi paketin `ffmpeg` klasöründedir.

## Nasıl geliştirildi

BLG2109 Görsel Programlama II dersinin dönem projesi olarak başladı. Kodun büyük bölümü yapay zekâ kodlama araçlarıyla (Claude Code) yazıldı; araçların uyduğu kurallar [CLAUDE.md](CLAUDE.md) dosyasındadır.
Ürünün yönü, tasarım kararları ve gerçek kullanım denemeleri bana ait.

## English summary

A Windows desktop video editor that builds edits around the beat of the music. Every effect is a small per-pixel formula written in SkSL (Skia's shader language) and applied to each frame.

![Editor in English](docs/img/editor_en.webp)

- **Beat-synced editing:** detects tempo and beats, then places effects on every, every 2nd or every 4th beat in one step.
- **107 effects, 29 transitions, 9 generated backgrounds**, plus a built-in shader editor with line-numbered errors and live preview.
- **Layered timeline** with video, photos, text, effects and audio; keyframes, motion blur, undo/redo.
- **Deterministic CPU rendering:** the same project always produces byte-identical frames.
- **One command layer** shared by the UI, a command-line tool (`vfxcli`) and an MCP server (`vfxmcp`) for AI assistants.
- **Accounts:** roles, PBKDF2 password hashing, password reset and an audit log on SQL Server.

**Stack:** C# 7.3, .NET Framework 4.8, WinForms, SkiaSharp, ffmpeg, SQL Server. The UI is available in Turkish and English; most documentation is in Turkish.
Started as a term project for a visual programming course. Most of the code was written with AI coding tools (Claude Code); product direction, design decisions and hands-on testing are mine.
