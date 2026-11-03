# G49 · Projelerim + CapCut tarzı kaydetme (kullanıcı başına projeler, görünür Kaydet, kaldığın yerden devam)

| Alan | Değer |
|---|---|
| Dalga | M2 Dalga B1 (G40 ‖ G49), K-035 |
| Bağımlılık | commit c164fe5 |
| Boyut | orta–büyük |
| Durum | 📝 prompt hazır |

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Ortak kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız kendi görev dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku (kod kuralları, katmanlar, tuzaklar, test düzeni). Bu promptla çelişirse bu prompt geçerlidir.
- AYNI ANDA 1 worker daha aynı klasörde çalışıyor (Dalga B1: G40 çok klipli çizim, G49 Projelerim + Kaydet). Dosya sahipliği aşağıdaki tabloda.
  Başkasının dosyasına DOKUNMA. "Ortak" dosyalarda yalnız EKLE (başkasının satırını değiştirme/silme) ve her düzenlemeden HEMEN ÖNCE dosyayı yeniden oku.
- Derleme öteki worker'ın yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse): 2–3 dk bekle, yeniden dene; onu düzeltmeye kalkma, raporda yaz.
  Kendi projeni ayrı derleyebilirsin: `dotnet build <proje.csproj>`.
- check.ps1'i yalnız işin sonunda çalıştır. Paralel koşular ortak %TEMP% klasörleri ve aynı anda ffmpeg yüzünden sahte KALDI verebilir: KALDI görürsen
  ilgili sandbox'ı tek başına yeniden çalıştır (`dotnet run --project tools\<Ad>Sandbox --no-build`) ve raporda belirt. Hız uyarıları (strict değil) kapı değildir.
- MyProject.UI.exe açıksa KAPATMA (öğrencinin olabilir); derleme kilitlenirse `-p:OutDir=<scratch>` ile derle ve raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA. Ağaçta commit dışı `MyProject.Effects\Glsl\` ve
  `tools\ShaderUiSandbox\GlslSamples.cs` var (rafta bir görev): dokunma, silme.
- Bilerek-boz kuralı: yazdığın her yeni kontrol grubunda en az bir "bilerek-boz" kontrolü olsun (bilinen KÖTÜ girdi kontrolden DÜŞMELİ, bilinen İYİ
  GEÇMELİ). Çıktıda adı "bilerek-boz:" ile başlasın.
- Oturum sınırına takılırsan yarım iş ağaçta kalır; BM aynı oturuma "kaldığın yerden devam" der. Bu yüzden büyük adımlar arasında derlenebilir durumda kal.

## Dosya sahipliği (Dalga B1)
| Görev | Yalnız o yazar |
|---|---|
| G40 Compositor | MyProject.Engine\Render\ (yeni Compositor dosyaları dahil), MyProject.Engine\Preview\ (PreviewPlayer.cs, PreviewAudio.cs), MyProject.Effects\EffectChain.cs (yalnız karışım/blend kısmı), MyProject.Video\ (gerekirse; ör. görsel okuma yoksa), tools\RenderSandbox, tools\EffectsSandbox (yalnız add/screen ışık efektlerinin altın kareleri: lightleak, shockring, sparks, speedlines), tools\VideoSandbox, tools\vfxcli\, docs\PROJE_BICIMI.md (yalnız yeni "Çizim (render)" bölümü) |
| G49 Projelerim + Kaydet | Database\ (yeni script), MyProject.Entities\, MyProject.DAL\, MyProject.BLL\, MyProject.UI\Editor\EditorForm.cs, MyProject.UI\Editor\Project\, MyProject.UI\Settings\, MyProject.UI\MainMenuExtras.cs, MyProject.UI\ altında YENİ Projects\ klasörü, tools\LibrarySandbox, tools\EditorUiSandbox, tools\ThemeUiSandbox |
| **Ortak (yalnız ekle, hemen önce yeniden oku)** | MyProject.Engine\EngineError.cs (yeni hata kodu sabitleri), MyProject.UI\UiTheme.cs (yeni belirteç), MyProject.UI\Controls\IconButton.cs (yalnız yeni glif sabiti) |
- Burada adı geçmeyen dosyaya (README.md, CLAUDE.md, check.ps1, MyProject.Engine'in Model\/Commands\/ProjectDocument*.cs'i, Effects\BuiltIn\, hocanın/öğrencinin
  giriş formları, PasswordHasher/AuthService/CurrentSession …) DOKUNMA; gerekirse raporda "BM'den istek" olarak yaz.
- G40, `RenderService.RenderFrameToPng(doc, effects, atMs, pngPath, maxHeight)` ve `RenderService.Export(...)` imzalarını DEĞİŞTİRMEZ (G49 küçük resim için çağırır).

## Görev
Öğrencinin gerçek kullanımı: "Videoyu düzenleyip kaydediyorum ama kaldığım yerden devam edemiyorum. CapCut'ta projelerimde kalır, istediğim gibi devam ederim;
bizde Kaydet dediğimde video olarak dışarı aktarıyor." Altyapı aslında VAR (proje dosyası .vfxproj, Ctrl+S, Farklı Kaydet, Son projeler, 60 sn'de bir kurtarma kaydı:
MyProject.UI\Editor\Project\ProjectController.cs) ama küçük "Proje ▾" menüsünde gizli; vurgulu (birincil) düğme "Dışa Aktar…". Ana ekranda Projelerim yok;
son projeler kullanıcıya değil bilgisayara bağlı (UserSettings).
Hedef CapCut akışı: ana ekranda **Projelerim** (kullanıcının projeleri, küçük resimli kartlar) → tıkla → editör kaldığı yerden açılır; **Yeni proje** projeyi hemen
oluşturur (kayıt yeri sorulmaz); editörde **görünür Kaydet** ve sessiz otomatik kayıt; "Dışa Aktar" adı amacını söyler. Hocanın istediği CRUD da bununla güçlenir
(Projects tablosu: ekle/listele/yeniden adlandır/sil, sahiplik kontrolü, audit).

## Okunacak dosyalar
- MyProject.UI\Editor\Project\ProjectController.cs, ProjectDialogs.cs; MyProject.UI\Editor\EditorForm.cs (araç şeridi, Proje menüsü, kapanış)
- MyProject.UI\Settings\ (UserSettings: son projeler), MyProject.UI\MainMenuExtras.cs, UserMainForm.cs / AdminMainForm.cs (yalnız MainMenuExtras'ın nasıl çağrıldığını gör)
- Kalıp: Database\CreateEffectTables.sql; MyProject.Entities\ (EffectPreset vb.), MyProject.DAL\EffectPresetRepository.cs, MyProject.BLL\EffectPresetService.cs,
  MyProject.BLL\AuditService.cs; MyProject.UI\Presets\ (kart listesi ekranı kalıbı), MyProject.UI\Controls\ (kit), docs\TASARIM.md
- MyProject.Engine\Render\RenderService.cs: yalnız `RenderFrameToPng` imzası (küçük resim için çağıracaksın; dosya senin değil)
- tools\LibrarySandbox, tools\EditorUiSandbox (kalıp; G35/G38 gerçek fare testi yöntemi)

## Ayrıntılar
### 1) Veri (Database + Entities + DAL + BLL)
- `Database\CreateProjectTables.sql` (IF NOT EXISTS, CreateEffectTables.sql stilinde): `Projects` (ProjectId PK, UserId FK→Users NOT NULL, Name NVARCHAR(100),
  FilePath NVARCHAR(400) NOT NULL, ThumbnailPath NVARCHAR(400) NULL, DurationMs INT NULL, CanvasWidth INT NULL, CanvasHeight INT NULL, CreatedAt, UpdatedAt, LastOpenedAt)
  + UX (UserId, FilePath). Script'i localhost'ta çalıştır (sqlcmd, CLAUDE.md'deki komut) ve raporda yaz.
- Entity `Project`, `ProjectRepository` (yalnız DbConnectionFactory + SqlParameter), `ProjectService`: `ListMine()` (LastOpenedAt/UpdatedAt'e göre, en yeni üstte),
  `Create(name, filePath)`, `Rename`, `Touch(id)` (açıldı), `UpdateInfo(id, durationMs, canvas, thumbnailPath)` (kaydedildi), `Delete(id, deleteFile)`, `GetByPath`.
  Her yöntem sahipliği `CurrentSession.UserId` ile denetler; `DataResult<T>`/`Result`; audit: PROJECT_CREATED, PROJECT_RENAMED, PROJECT_DELETED.
  Ad doğrulama: boş değil, ≤ 100, aynı kullanıcıda aynı ad varsa "Proje (2)" önerisi ("bunu mu demek istediniz").
- Dosya silme: `deleteFile` true ise .vfxproj ve küçük resim **Geri Dönüşüm Kutusu'na** gönderilir (kalıcı silme YOK; `Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(...,
  RecycleOption.SendToRecycleBin)`); false ise yalnız listeden çıkar. Dosyası diskte olmayan kayıt listede "dosya bulunamadı" olarak görünür (Kaldır / Yerini göster).

### 2) Projelerim ekranı (MyProject.UI\Projects\, kit + UiTheme, iki tema)
- Ana ekrana `MainMenuExtras` ile **"Projelerim"** düğmesi (kullanıcı ve admin ana ekranında; yerleşim kuralı: hocanın formlarının yerleşimi değişmez, düğme MainMenuExtras
  kalıbıyla eklenir). Bugünkü "Video Editörü" düğmesi kalır ama boş editör yerine **yeni proje** oluşturarak açar.
- Pencere: üstte **"Yeni proje"** (ekrandaki TEK birincil düğme) + arama kutusu; altta kart ızgarası: küçük resim (16:9 ya da 9:16 kutuya sığdırılmış), ad, "2 saat önce düzenlendi",
  süre (00:12), tuval ("9:16"). Kart: tıkla = aç; sağ tık/⋯ menü: Yeniden adlandır, Kopyasını oluştur, Klasörde göster, Sil (onaylı; "dosyayı da Geri Dönüşüm Kutusu'na
  gönder" onay kutusu). Boş durumda: "Henüz projen yok — Yeni proje ile başla".
- Yeni proje: ad sorulmaz; otomatik ad "Proje 3 Kasım 14.05" (tr-TR tarih), dosya `Belgeler\VideoEfektEditoru\Projeler\<ad>.vfxproj` (ProjectController.DefaultProjectDirectory
  varsa onu kullan), DB kaydı hemen; editör açılır ve "Video aç…" boş durumu görünür. Ad sonra kartta ya da editör başlığında değiştirilir.
- Mevcut UserSettings son projeleri: ilk açılışta bu kullanıcının DB'sinde olmayan, diskte duran .vfxproj'lar içe alınabilir ("Son projelerinden N tanesi Projelerim'e eklendi")
  — tek seferlik, sessiz.

### 3) Editör (EditorForm + ProjectController)
- Araç şeridinde görünür **Kaydet** IconButton (glif: Save E74E; ipucu "Kaydet (Ctrl+S) — projeyi kaydeder, video oluşturmaz") ve proje adı (tıkla = yeniden adlandır).
  Başlıkta kaydedilmedi yıldızı aynen.
- "Dışa Aktar…" düğmesinin metni **"Video olarak dışa aktar…"**; ipucu "MP4 video dosyası oluşturur; projeyi kaydetmez". Ekranda birincil düğme tek olsun: Kaydet ikincil/simge,
  dışa aktar birincil kalabilir; denetçideki "Preset olarak kaydet…" birincil İSE ikincile çevir (ItemInspector senin dosyan DEĞİL → raporda BM'den istek yaz; ParamPanel/ItemInspector'a dokunma).
- **Sessiz otomatik kayıt:** proje dosyası olan projede her değişiklikten 3 sn sonra (ve kapanışta, en geç 60 sn'de) doğrudan proje dosyasına kaydet (bugünkü atomik kayıt
  yolu: .tmp → doğrula → replace + .bak). Kapanışta "kaydedilsin mi?" SORULMAZ (CapCut gibi); kurtarma kaydı mekanizması yedek olarak kalır.
  Dosyası olmayan (eski akıştan açılmış) projede bugünkü davranış.
- Her kayıtta: ProjectService.UpdateInfo (süre, tuval) + küçük resim: oynatma kafasındaki kare (yoksa 1. sn) `RenderService.RenderFrameToPng(..., maxHeight: 240)` ile
  `<proje>.thumb.png` — arka plan iş parçacığında, kaydı bekletmeden; en fazla 10 sn'de bir.
- Proje açılınca Touch (LastOpenedAt). "Proje ▾ → Son projeler" alt menüsü DB'den (bu kullanıcı) beslenir; menü kalır.
- Editör kapanınca Projelerim açıksa liste yenilenir.

## Hedef değerler
- Yeni proje → editör açık: ≤ 1 sn (video seçmeden). Projelerim 50 projeyle ≤ 1 sn açılır (küçük resimler arka planda yüklenir).
- Otomatik kayıt: son değişiklikten 3 sn (±1) sonra dosya güncel; kapanışta veri kaybı yok.
- Kart 220x(160+metin) px, ızgara pencere genişliğine göre sütun; iki temada okunur (UiTheme belirteçleri).

## Testler
- LibrarySandbox: ProjectService CRUD; sahiplik (başka kullanıcının projesi listelenmez/silinmez/yeniden adlandırılmaz); ad çakışması önerisi; audit kayıtları;
  Delete(deleteFile:true) dosyayı diskten kaldırır (Geri Dönüşüm'e gidişi test etmek zorsa yalnız "dosya artık yerinde değil" yeter); bilerek-boz: SQL'de sahiplik koşulunu
  atlayan sahte depo testten DÜŞMELİ (ya da başka kullanıcı kimliğiyle silme denemesi reddedilmeli).
- EditorUiSandbox: Yeni proje → dosya + DB kaydı oluştu; bir efekt ekle → 3 sn sonra dosyada var; editörü kapat (soru sormadan) → Projelerim'den aç → efekt yerinde, oynatma kafası
  ve proje adı aynı; Kaydet düğmesi GERÇEK fare zinciriyle 1 tık = 1 kayıt (G35/G38 yöntemi); dışa aktar düğmesinin metni; küçük resim dosyası oluştu.
  Projelerim penceresi: kart sayısı, arama süzgeci, sağ tık menüsü, yeniden adlandır, boş durum; iki temada screen_g49_*.png (tools\Shared\ScreenCapture, PrintWindow) — kendin bak.
- ThemeUiSandbox: ana ekranda yeni Projelerim düğmesi iki temada (hocanın formlarında yerleşim değişmedi).

## Bitti sayılır
- [ ] CreateProjectTables.sql çalıştırıldı; Project/Repository/Service sahiplik + audit ile, testli
- [ ] Ana ekranda Projelerim; Yeni proje ad sormadan oluşturuyor; kartlar küçük resimli; aç/yeniden adlandır/kopyala/sil
- [ ] Editörde görünür Kaydet + sessiz otomatik kayıt + kapanışta soru yok; "Video olarak dışa aktar…"
- [ ] Kaldığın yerden devam testi (kapat → aç → aynı durum)
- [ ] screen_g49 png'ler iki temada bakıldı
- [ ] check.ps1 çıkış 0 (paralel koşu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, SQL script çıktısı, check.ps1 özeti, `git status --short`, png yolları, sorunlar, tahminler,
BM'den istekler; öğrenciye 3–6 cümle "Ne öğrendik?" (proje dosyası ile video dışa aktarma farkı; atomik kayıt; sahiplik kontrolü neden serviste).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- 2026-11-03 KAPSAM EKİ (öğrenci onayı, worker'a mesajla gitti): "Yeni proje" küçük pencere açar: hazır ad, kayıt yeri + Değiştir… (son klasör hatırlanır, varsayılan Belgeler\VideoEfektEditoru\Projeler\<kullanıcı>\), tuval seçimi (Videoya göre / 16:9 / 9:16 / 1:1), tek birincil "Oluştur" (Enter), Esc vazgeç.
- G49-b adayı (öğrenciyle konuşuldu): her proje bir klasör + "Videoları projeye kopyala" + eksik medyayı yeniden bağla; sürüm geçmişi (son 10 kayıt). Cila: önbellek boyutu/temizle, dışa aktarma ayarı proje başına, .vfxproj çift tık (sonra).
- GERÇEK FAREYLE: Projelerim → Yeni proje → efekt ekle → kapat → aç. Kapanışta soru çıkmamalı, iş kaybolmamalı.
- Otomatik kayıt dosyayı öğrencinin elle "Farklı Kaydet" ettiği yere de yazıyor mu, .bak birikiyor mu?
- MainMenuExtras: hocanın formlarının yerleşimi değişmedi mi (ThemeUiSandbox png).
- "Preset olarak kaydet" birincil düğme isteği → G38 cilasıyla birlikte (ItemInspector).

---

## WORKER RAPORU
_(worker dolduracak)_

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (G49-b)
