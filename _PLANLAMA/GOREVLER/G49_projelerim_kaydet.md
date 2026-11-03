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

**Durum: ✅ bitti (tek açık madde: EditorUiSandbox'taki G40 kaynaklı 1 kontrol, aşağıda). git commit atılmadı.**
Kapsam eki (BM mesajı: "Yeni proje" artık küçük pencere; ad/klasör/tuval) dahil.

### Değişen / eklenen dosyalar
- Veri: `Database\CreateProjectTables.sql` (yeni), `MyProject.Entities\UserProject.cs` (yeni; `Project` adı `MyProject.UI.Editor.Project` ad alanıyla çakıştığı için `UserProject`), `MyProject.DAL\ProjectRepository.cs` (yeni), `MyProject.BLL\ProjectService.cs` (yeni), `MyProject.BLL.csproj` (Microsoft.VisualBasic başvurusu: Geri Dönüşüm Kutusu).
- UI yeni: `MyProject.UI\Projects\` → `ProjectsForm`, `ProjectCard`, `ProjectCreator`, `ProjectPrompts` (ad sorusu + silme sorusu), `NewProjectDialog`.
- UI değişen: `Editor\EditorForm.cs`, `Editor\Project\ProjectController.cs`, `Settings\UserSettings.cs`, `MainMenuExtras.cs`. Ortak (yalnız ekleme): `Controls\IconButton.cs` (`IconGlyphs.Save`), `UiTheme.cs` (ProjectCardWidth, ProjectThumbHeight, ProjectCardTextLines, ProjectMenuButtonSize, ProjectNameMaxWidth). `EngineError.cs`'e dokunmadım (G40 değiştirmişti).
- Test: `tools\LibrarySandbox\ProjectTests.cs` (+ Program.cs'e 2 satır), `tools\EditorUiSandbox\G49Tests.cs` (+ Program.cs: çağrı, `G49_ONLY=1` hızlı yineleme anahtarı, eski testlerde `SilentSaveEnabled=false` ve düğme metni), `tools\ThemeUiSandbox\ClassicFormTests.cs` (+Projelerim düğmesi testi).

### SQL
`sqlcmd -S localhost -E -C -i Database\CreateProjectTables.sql` iki kez çalıştı: ilkinde "Projects tablosu olusturuldu." + "UX_Projects_User_FilePath indeksi olusturuldu.", ikincisinde sessiz (idempotent).

### Ne yapıldı
- **Projelerim**: ana ekranda (kullanıcı + admin) "Projelerim" düğmesi — hocanın formlarına dokunmadan `MainMenuExtras.AddThemeToggle` içinden eklenir (UserMainForm/AdminMainForm sahibim değildi). Kartlar 220 px, küçük resim (arka planda yüklenir), ad, "az önce düzenlendi", "00:12 · 9:16"; tıkla = aç; sağ tık/⋯ menüsü: Aç, Yeniden adlandır, Kopyasını oluştur, Klasörde göster, Sil… (onay + "dosyayı da Geri Dönüşüm Kutusu'na gönder"); dosyası olmayan kart "dosya bulunamadı" (Yerini göster / Listeden kaldır); arama; boş durum; ilk açılışta son projelerden tek seferlik sessiz içe alma.
- **Yeni proje penceresi (kapsam eki)**: ad hazır dolu ("Proje 3 Kasım 14.05", çakışırsa "(2)"), kayıt klasörü + "Değiştir…" (FolderBrowserDialog), tuval sekmeleri (Videoya göre | 16:9 | 9:16 | 1:1; seçim `setCanvas` ile belgeye yazılır, "Videoya göre" belgeye dokunmaz), "Oluştur" tek birincil (Enter), "Vazgeç" (Esc), hata satır içi ve pencere kapanmaz. Doğrulama BLL'de (`ProjectService.ValidateNewProject`: ad + klasör yazılabilirliği), dosya/kayıt üretimi `ProjectCreator`'da. Varsayılan klasör `Belgeler\VideoEfektEditoru\Projeler\<kullanıcı adı>\`; son seçilen klasör `UserSettings.lastProjectDirectory`'de hatırlanır. Projelerim'deki "Yeni proje" ve editör menüsündeki "Yeni" pencereyi açar. Ana menüdeki "Video Editörü" düğmesi (parametresiz `new EditorForm()`) pencere AÇMAZ: otomatik ad + varsayılan klasörle hemen yeni proje oluşturur (BM isterse pencereye çevrilir).
- **Editör**: araç şeridinde görünür Kaydet (E74E, ipucu "Kaydet (Ctrl+S) — projeyi kaydeder, video oluşturmaz"), tıklanabilir proje adı (yeniden adlandır), "Video olarak dışa aktar…" (tek birincil). Dosyalı projede son değişiklikten 3 sn sonra sessiz kayıt (en geç 60 sn), kapanışta/Yeni/Aç'ta sormadan kayıt (kayıt başarısızsa eski soru); her kayıtta `UpdateInfo` + arka planda `<proje>.thumb.png` (en çok 10 sn'de bir, ≤240 px); açılışta Touch; "Son projeler" DB'den.
- **Kaldığın yer (ek)**: model oynatma kafasını tutmuyor (Model dosyalarına dokunmam yasak) → `<proje>.view.json` yan dosyası (belge dışı, yıldız yakmaz); kayıt/kapanışta yazılır, açılışta `Seek`. Silme/Geri Dönüşüm bunu da kapsar.

### Testler
- LibrarySandbox: 154 kontrol geçti (G49: CRUD, sahiplik, ad önerisi, audit, silme). `bilerek-boz:` sahiplik koşulunu atlayan sahte depo DÜŞTÜ.
- EditorUiSandbox G49 bölümü: 87 kontrol geçti (G49_ONLY=1 ile). Yeni proje penceresi (varsayılanlar, Enter, Esc, 9:16 → 1080x1920, yazılamayan klasör hatası, `bilerek-boz:` boş adı kabul eden sahte doğrulayıcı DÜŞTÜ), Yeni proje tıkı 263 ms, 3 sn kayıt (≈3050 ms), Kaydet gerçek fare 1 tık = 1 kayıt, kapanışta soru yok, kapat→aç aynı belge/ad/oynatma kafası, 50 proje açılışı ≪ 1 sn. Not: Enter/Esc testi `Form.ProcessDialogKey` ile (mesaj döngüsünün çağırdığı yol), gerçek klavye mesajı değil.
- ThemeUiSandbox: 258 geçti (Projelerim düğmesi, iki ana ekran × iki tema; hocanın formlarında yerleşim değişmedi).
- check.ps1 (son koşu): çıkış 1; yalnız EditorUiSandbox'ta **1 KALDI**: `G35 dikey: yükseklik ekranı doldurur… (1707 ≈ 600.19)` — HEAD'in temiz kopyasında (git worktree) EditorUiSandbox 334/334 GEÇTİ, yani bu çalışma ağacındaki değişiklikten; tam ekranda dikey video yatay tuvalde çiziliyor → G40 (Compositor/PreviewPlayer/Renderer) kaynaklı; benim dosyalarım tam ekran/oynatıcıya dokunmuyor. Öteki 12 sandbox GEÇTİ (EffectsSandbox önceki koşuda G40 altın kare KALDI'ları veriyordu, son koşuda geçti). Bir koşuda G35 SendInput gerçek-fare kontrolü 1 kez "2 Click" verdi, tek başına yeniden koşunca geçti (gerçek masaüstü girişi; paralel oturum etkisi sanılıyor).

### PNG'ler (`%TEMP%\EditorUiSandbox\`)
`screen_g49_projelerim_dark|light.png`, `screen_g49_editor_dark|light.png` (960 px'te araç şeridi sığıyor), `screen_g49_yeni_proje_dark|light.png`; `%TEMP%\ThemeUiSandbox\screen_g49_user_main_*`, `screen_g49_admin_main_*`. Hepsine bakıldı.

### Sorunlar / tahminler / BM'den istekler
- Spec'teki "Belgeler\VideoEfektEditoru\Projeler" yerine ilk sürümde `DefaultProjectDirectory` kullanmıştım; kapsam ekiyle varsayılan artık spec'teki yol + kullanıcı adı.
- BM isteği: `ItemInspector` "Preset olarak kaydet…" düğmesi birincil mi — editör araç şeridinde tek birincil doğrulandı; denetçi içi bilgi satırında birincil olarak yalnız "Video Aç…" (boş-durum) ve Oynat çıktı, preset düğmesi birincil görünmedi; yine de G38 cilasında kontrol edilsin.
- BM isteği: `CLAUDE.md` tuzaklarına ekle — SQL harmanlaması `Turkish_CI_AS`'ta yol karşılaştırması i/I eşleştirmez (GetByPath büyük/küçük harf duyarsız ama i↔I farklı).
- BM isteği: `ProjectDocument` oynatma kafası/görünüm durumunu tutmuyor; şimdilik yan dosya (`.view.json`). Şemaya alınacaksa karar BM'nin.
- Otomatik kayıt dosyalı projede doğrudan asıl dosyaya yazıyor, `.bak` birikmiyor (kayıt sonrası siliniyor; testte doğrulandı); öğrencinin "Farklı Kaydet" yaptığı yere de yazar (yeni yol Projelerim'e yeni kayıt olarak eklenir). Eski kurtarma kopyası yalnız dosyasız projede ya da `SilentSaveEnabled=false` iken.

### Ne öğrendik?
Proje dosyası (.vfxproj) videoyu oluşturmaz, yalnız "hangi video, hangi efektler, hangi sırada" tarifini JSON olarak tutar; "Video olarak dışa aktar" ise bu tarifi kare kare işleyip MP4 üretir — CapCut'ta "projelerim"in kaldığın yerden devam etmesinin sırrı budur. Kayıt atomik yapılır: önce `.tmp`'ye yaz, doğrula, sonra yerine taşı; böylece elektrik kesilse bile eski sağlam dosya kalır. Sahiplik kontrolü hem serviste hem SQL'de (`WHERE UserId=...`) yapılır: arayüz ya da başka bir çağıran hata yapsa bile başkasının projesine erişim iki kilitte de durur; kuralı formlara değil serviste tutmak her kapıdan aynı kuralı sağlar.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (BM, 2026-11-03; commit G40-b ile birlikte, ÖĞRENCİ GERÇEK FAREYLE DENEYECEK). Strict check tek başına: G49'un sandbox'ları (Library 154, ThemeUi, EditorUi G49 bölümü) GEÇTİ; tek EditorUi KALDI'sı G40'ın (raporda doğru teşhis). screen_g49_projelerim_dark + yeni_proje_light bakıldı: kartlar, dosyası silinmiş/boş proje durumları, tek birincil düğme, satır içi hata doğru. Cila (EKSIKLER §D): koyu temada Projelerim penceresinin başlık çubuğu açık renk kalıyor (G25'teki koyu başlık uygulanmamış); klasör hatası .NET'in ham mesajını parantez içinde gösteriyor (kısalt). BM kararı bekleyen: oynatma kafası şimdilik `.view.json` yan dosyasında — şemaya alınmaz (görünüm durumu belge değil), böyle kalsın. CLAUDE.md'ye Turkish_CI_AS yol karşılaştırma tuzağı eklendi.
