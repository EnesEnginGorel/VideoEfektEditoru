# G36 · Ana ekranlar koyu/açık temada + girişte "Şifremi hatırla"

| Alan | Değer |
|---|---|
| Dalga | M1 gösterim hazırlığı (G35 ‖ G36) |
| Bağımlılık | commit 5ef439c |
| Boyut | orta |
| Durum | 📝 prompt hazır |

> Öğrenci kararı (2026-10-28): K-030'daki "hocanın formları temaya girmez" kuralı ana ekranlar için kalkıyor (yalnız renk; yerleşim aynı). Girişte şifre hatırlama isteniyor.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu dosyanın en altındaki "WORKER RAPORU"nu yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi ve C:\Proje\docs\TASARIM.md'yi oku. Bu promptla çelişirse bu prompt geçerlidir: ÖĞRENCİ, ana ekranların (UserMainForm, AdminMainForm)
  ve giriş formunun temaya girmesine ve giriş formuna tek bir onay kutusu eklenmesine İZİN VERDİ. Hocanın güvenlik kodu (PasswordHasher, PasswordPolicyValidator,
  AuthService, CurrentSession) DEĞİŞMEZ.
- AYNI ANDA G35 çalışıyor: MyProject.UI\Editor\, MyProject.Engine\Preview\, MyProject.Video\ (yeni ses dosyaları), tools\EditorUiSandbox, tools\RenderSandbox. DOKUNMA.
- Senin dosyaların: MyProject.UI\ kökündeki LoginForm(.Designer).cs, UserMainForm(.Designer).cs, AdminMainForm(.Designer).cs, MainMenuExtras.cs, MyProject.UI\Settings\,
  MyProject.UI\Theme\, yeni MyProject.UI\Security\ klasörü, MyProject.UI\UiTheme.cs (G35 yalnız ekleme yapabilir: düzenlemeden hemen önce yeniden oku), tools\ThemeUiSandbox.
- MyProject.UI.exe öğrencinin bilgisayarında AÇIK olabilir: KAPATMA; derleme kilitlenirse raporda yaz. git commit/stash/checkout/reset YAPMA.

## Görev
### 1) Ana ekranlar koyu ve açık temada (öğrenci: "Kullanıcı ana ekranı beyaz, siyah yapamıyoruz")
- UserMainForm ve AdminMainForm (ve onlardan açılan ChangePasswordForm, UserManagementForm, AuditLogForm, CreateUserForm — bunlar da beyaz kalıyorsa) tema
  değişince boyansın. YERLEŞİM, metin ve olaylar AYNI; yalnız renk/yazı tipi rengi değişir. En temiz yol: UiTheme.Apply(form) bu formlarda çalışıyorsa kurucuda çağır;
  yerli Button'lar (MainMenuExtras.AddButton dahil) koyu temada okunur olsun (FlatStyle.Flat + UiTheme belirteçleri ya da kit RoundButton'a çevirme — yerleşim
  değişmeyecekse RoundButton tercih), DataGridView (UserManagementForm, AuditLogForm) başlık/satır/seçim renkleri belirteçlerden, koyu başlık çubuğu (UiTheme'deki
  mevcut DWM yolu). Tasarımcı dosyalarında sabit BackColor/ForeColor varsa onları Apply ezmeli; .Designer.cs'i elle bozma.
- Giriş formu (LoginForm), kayıt (RegisterForm), şifremi unuttum/sıfırla formları da aynı yoldan temaya girsin (öğrenci izin verdi), yerleşim aynı.
- Tema düğmesi ("Görünüm: Koyu / Açık") ana ekranda çalışmaya devam eder; değişince açık TÜM formlar anında yeniden boyanır.
- WCAG: metin ≥ 7, soluk metin ≥ 4.5 (mevcut ThemeUiSandbox kontrast kapısı); bu formlardaki her metin/zemin çifti için ölç.
### 2) Girişte "Şifremi hatırla"
- LoginForm'a "Şifremi hatırla" onay kutusu (mevcut "Şifreyi Göster"in yanına/altına, yerleşimi bozmadan; tasarımcıya kontrol ekleme yerine kodla da eklenebilir).
- İşaretliyken BAŞARILI girişten sonra: e-posta + parola Windows DPAPI ile şifrelenip (System.Security.Cryptography.ProtectedData, DataProtectionScope.CurrentUser,
  sabit olmayan ek entropi: uygulamaya özgü sabit + kullanıcı SID'i) %LOCALAPPDATA%\VideoEfektEditoru\credentials.bin'e yazılır (atomik: .tmp → Replace). Parola
  ASLA düz metin, ASLA settings.json'da, ASLA DB'de değil. Kod MyProject.UI\Security\RememberedCredentials.cs (Load/Save/Clear; DPAPI hatası → sessizce Clear).
- Açılışta kayıt varsa e-posta ve parola kutuları doldurulur, onay kutusu işaretli gelir; otomatik giriş YOK (kullanıcı "Giriş"e basar).
- İşaret kaldırılıp giriş yapılırsa ya da kayıtlı bilgilerle giriş BAŞARISIZ olursa (parola değişmiş) dosya silinir. Parola değiştirme başarılıysa (ChangePasswordForm)
  dosya silinir.
- Kayıt formunun ve AuthService'in davranışı değişmez.

## Testler (tools\ThemeUiSandbox — sen sahibisin)
- UserMainForm, AdminMainForm, LoginForm, RegisterForm, UserManagementForm, AuditLogForm: iki temada aç → zemin rengi UiTheme.Background/Surface, her Label/Button
  metni kontrast ≥ 4.5 (soluk) / ≥ 7 (metin); tema değişince açık form yeniden boyandı; kontrol konumları (Bounds) tema öncesi ile aynı (yerleşim bozulmadı). screen_*.png
  iki temada (tools\Shared\ScreenCapture; ekran kilitliyse BİLGİ). DataGridView'li formlar için sahte veri (DB'ye gerek yoksa); DB gerekiyorsa sandbox test kullanıcısı
  kalıbını kullan ve temizle.
- RememberedCredentials: Save → Load aynı; dosya düz metin parolayı İÇERMİYOR (bayt araması); başka entropiyle çözülemiyor; bozuk dosya → Load null + dosya silindi;
  Clear. Test kendi geçici klasörünü kullanır (PathOverride), gerçek %LOCALAPPDATA% dosyasına dokunmaz.
- LoginForm: kayıt varken kutular dolu ve onay işaretli; işaret kaldırılınca Clear çağrısı (giriş servisini sahte ile değiştirebiliyorsan başarı/başarısızlık yolları).

## Bitti sayılır
- [ ] İki temada ana ekranlar ve giriş formları koyu/açık, yerleşim aynı (Bounds testi), kontrast kapısı geçti; screen_*.png yolları raporda
- [ ] Şifremi hatırla: DPAPI, düz metin yok, başarısız girişte/şifre değişince silinir
- [ ] Hocanın güvenlik kodu ve AuthService değişmedi (git diff)
- [ ] check.ps1 çıkış 0 (G35'in paralel koşusu sahte KALDI verebilir: tek başına yeniden koş)

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU"nu doldur: değişen dosyalar, ✅/❌, check.ps1 özeti, `git status --short`, sorunlar, tahminler, BM'den istekler; öğrenciye
3–6 cümle "Ne öğrendik?" (DPAPI nedir, neden parolayı düz saklamıyoruz, neden otomatik giriş yok).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- K-030 güncellenecek (öğrenci kararı: ana ekranlar + giriş formları temaya girer, yerleşim aynı).
- credentials.bin'de düz parola yok mu (kendin bak); AuthService diff boş mu.
- screen png'lere iki temada bak (beyaz kalan parça).

---

## WORKER RAPORU

### Değişen / yeni dosyalar
- `MyProject.UI\Theme\ThemeApplier.cs`: yeni `ApplyColorsOnly(root)`: yalnız renk boyar, **form yazı tipine ve TextBox kenarlığına dokunmaz**. Hocanın formları
  `AutoScaleMode.Font` kullanıyor. `Apply`'daki `root.Font = BodyFont` tüm kontrolleri ölçekleyip yerleşimi kaydırırdı. Kenarlık değişince de
  (Fixed3D → FixedSingle) tek satırlı kutular 2 px kısalırdı. Test anahtarı `ColorsOnlyEnabled`. Tüm modlarda üç değişiklik:
  - `LinkLabel` → LinkColor = Accent (saf mavi koyu zeminde okunmuyordu).
  - `DateTimePicker` boyanmıyor (Windows çiziyor).
  - **GroupBox başlığı** ForeColor'ı açıkça atanıyor: miras renkte Windows siyah çiziyordu. Ekran görüntüsünde yakalandı.
- **Hata düzeltmesi (mevcut motorda):** vurgulu (Accent) yerli Button'ın yazısı formdan miras `Text` kalıyordu (kontrast 2.6). Artık hep `AccentText`.
- `MyProject.UI\UiTheme.cs`: `ApplyColorsOnly` sarmalayıcısı. Yalnız ekleme yaptım, dosyanın sonuna.
- `MyProject.UI\Security\RememberedCredentials.cs` (yeni):
  - Şifreleme: DPAPI `CurrentUser`. Ek entropi = uygulama sabiti + kullanıcı SID'i.
  - Dosya: `%LOCALAPPDATA%\VideoEfektEditoru\credentials.bin`. İçinde şifreli `{schemaVersion, email, password}` JSON'u var.
  - Yazım atomik: `.tmp` → `File.Replace`/`Move`.
  - `Load`/`Save`/`Clear` istisna fırlatmaz; bozuk ya da çözülemeyen kayıt sessizce silinir. Testler için `PathOverride` var.
- `MyProject.UI\MyProject.UI.csproj`: `<Reference Include="System.Security" />` eklendi (ProtectedData için).
- `LoginForm.cs`:
  - "Şifremi hatırla" onay kutusu kodla eklendi (`chkRemember`). "Şifreyi Göster"in sağında, aynı satırda (Left = sağ kenar + Space5).
  - Açılışta ve çıkıştan dönüşte kutular kayıttan doldurulur. Otomatik giriş yok.
  - Başarılı giriş + işaretli → kaydedilir. Başarılı + işaretsiz → silinir.
  - Başarısız giriş ve denenen bilgiler kayıttakilerle aynıysa → silinir.
  - İşaret kaldırılınca kayıt hemen silinir.
  - İlk giriş zorunlu parola değişimi yolunda kaydedilmez.
  - `btnLogin` Accent yapıldı (ekrandaki tek birincil düğme). `UiTheme.ApplyColorsOnly(this)` çağrılıyor.
- `ChangePasswordForm.cs`: başarılı değişimde `RememberedCredentials.Clear()`, `lblPolicy` → MutedText (tasarımcıdaki DarkSlateGray koyuda okunmuyordu), ApplyColorsOnly.
- `ResetPasswordForm.cs`: `lblPolicy` → MutedText, ApplyColorsOnly.
- `UserMainForm.cs`, `AdminMainForm.cs`, `RegisterForm.cs`, `ForgotPasswordForm.cs`, `CreateUserForm.cs`: kurucunun sonunda `UiTheme.ApplyColorsOnly(this)` (tek satır).
- `UserManagementForm.cs`, `AuditLogForm.cs`:
  - ApplyColorsOnly eklendi.
  - Yeni `internal` önizleme kurucuları sahte liste alır ve DB'ye gitmez (sandbox için).
  - UserManagement: `LoadUsers` gövdesi `BindUsers`'a taşındı. Davranış aynı.
  - AuditLog: `_fixedLogs ?? servis`.
- `MainMenuExtras.cs`: eklenen düğmeler kit `RoundButton` oldu. Konum ve boyut aynı.
- `.Designer.cs` dosyalarına dokunulmadı.
- `tools\ThemeUiSandbox\ClassicFormTests.cs` (yeni), `Program.cs` (`partial`, 8–9. bölümler), `.csproj` (System.Security).

### Bitti ölçütleri
- ✅ Bu formlar iki temada test edildi: Login, Register, UserMain, AdminMain, UserManagement, AuditLog, ChangePassword, Forgot, Reset.
  - Form zemini Background.
  - Tüm metin/zemin çiftleri ölçüldü. Metin ≥ 7; soluk metin, bağlantı ve birincil düğme ≥ 4.5.
    - En düşük: Login bağlantıları 5.4 (koyu) / 5.3 (açık). Parola kuralı soluk metni 6.8.
  - Tablolar: zemin Surface, başlık SurfaceRaised, seçim Accent.
  - **Bounds**: her form temasız referans örnekle aynı. Form ClientSize'ı da aynı.
  - Tema değişince açık form yeniden boyanıyor; açık → koyu dönüş de boyanıyor.
  - Ana ekrandaki "Görünüm" düğmesi kendisini ve açık LoginForm'u anında boyuyor.
- ✅ Şifremi hatırla:
  - Save → Load aynı.
  - Dosyada düz parola ve e-posta yok (UTF-8/UTF-16 bayt araması, 310 bayt).
  - Başka entropiyle ve entropisiz çözülemiyor.
  - Bozuk dosya → null + silindi. Clear çalışıyor.
  - LoginForm doldurma, otomatik girişin olmaması, başarı/başarısızlık/işaret kaldırma yolları test edildi. Bu yollar `UpdateRemembered(...)` üzerinden test edildi: AuthService sahtelenemedi.
  - Gerçek `%LOCALAPPDATA%` klasöründe credentials.bin oluşmadı (kontrol ettim).
  - ChangePasswordForm'daki `Clear` satırı DB gerektirdiği için testle değil, kod okuyarak doğrulandı.
- ✅ Hocanın güvenlik kodu: `git diff -- MyProject.BLL MyProject.Helpers MyProject.DAL` boş. AuthService, PasswordHasher, PasswordPolicyValidator ve CurrentSession değişmedi.
- ❌ **check.ps1 çıkış 1 — kod hatası değil, dosya kilidi.**
  - Kilitleyenler: öğrencinin açık `MyProject.UI.exe` (PID 30440) ve Visual Studio (12304). `MyProject.UI\bin\Debug\net48\*.dll` dosyalarını kilitliyorlar.
  - Hata: MSB3021/3027 (dll kopyalanamadı). Derleme hatası 0, yalnız 3 eski uyarı (CodeEditorBox, PreviewView).
  - Kural gereği uygulamayı kapatmadım. Bu yüzden check.ps1 sandbox'lara hiç geçemedi.
  - Bunun yerine `ThemeUiSandbox`'ı ayrı çıkış klasörüne derleyip (`-p:OutDir=<scratch>`) çalıştırdım: **TÜM KONTROLLER GEÇTİ (238)**, çıkış 0.
  - Diğer sandbox'lar bu koşuda çalışmadı. **Uygulama kapatılınca check.ps1 yeniden koşulmalı.**

### Ekran görüntüleri (`%TEMP%\ThemeUiSandbox\`)
- Biçim: her form için `screen_<form>_dark.png` / `screen_<form>_light.png`.
- Formlar: login, register, user_main, admin_main, user_management, audit_log, change_password, forgot_password, reset_password.
- Ayrıca: `screen_login_remembered_dark.png`.
- Yöntem PrintWindow'du: CopyFromScreen pencereyi yakalayamadı, yani pencere başka pencerenin altındaydı. Bu bilgi amaçlı; görüntüler doğru.
- Elle baktıklarım: user_main, admin_main, login, register, user_management (koyu) ve audit_log (açık). Beyaz kalan parçalar:
  - DateTimePicker kutusu (Register/CreateUser): Windows çiziyor, boyanamıyor.
  - Fixed3D TextBox'ların açık renkli ince çerçevesi: yerleşimi korumak için kenarlık stili değiştirilmedi.

### git status --short (benim dışımdakiler: _PLANLAMA, MyProject.Effects/Glsl, tools/ShaderUiSandbox/GlslSamples.cs)
```
 M MyProject.UI/AdminMainForm.cs
 M MyProject.UI/AuditLogForm.cs
 M MyProject.UI/ChangePasswordForm.cs
 M MyProject.UI/CreateUserForm.cs
 M MyProject.UI/ForgotPasswordForm.cs
 M MyProject.UI/LoginForm.cs
 M MyProject.UI/MainMenuExtras.cs
 M MyProject.UI/MyProject.UI.csproj
 M MyProject.UI/RegisterForm.cs
 M MyProject.UI/ResetPasswordForm.cs
 M MyProject.UI/Theme/ThemeApplier.cs
 M MyProject.UI/UiTheme.cs
 M MyProject.UI/UserMainForm.cs
 M MyProject.UI/UserManagementForm.cs
 M tools/ThemeUiSandbox/Program.cs
 M tools/ThemeUiSandbox/ThemeUiSandbox.csproj
?? MyProject.UI/Security/
?? tools/ThemeUiSandbox/ClassicFormTests.cs
```

### Sorunlar / tahminler / BM'den istekler
- Dosya listemin dışında dokunduklarım:
  - Hoca formlarının `.cs` dosyaları (ChangePassword, Register, Forgot, Reset, CreateUser, UserManagement, AuditLog): görev bunları temaya sokmamı istediği için yalnız kurucuya satır eklendi, ayrıca önizleme kurucuları.
  - `MyProject.UI.csproj`: System.Security referansı.
- `docs\TASARIM.md` ve `CLAUDE.md` hâlâ "Hocanın formları Apply çağırmaz → temaya girmez" diyor; artık yanlış. K-030 ile birlikte güncellenmeli.
  - Öneri: "hocanın formları `ApplyColorsOnly`: yalnız renk, yazı tipi/yerleşim aynı". Görevde listelenmediği için dokunmadım.
- CreateUserForm kurucusu DB'den rol okuduğu için sandbox'ta açılmadı. ApplyColorsOnly çağrısı var ama ekran görüntüsü yok.
- ResetPasswordForm başarılı olunca kayıt silinmiyor (görev yalnız ChangePassword dedi). Eski parola kayıtlıysa bir sonraki başarısız girişte siliniyor. İsterseniz tek satırla eklenebilir.

### G36-b (parola kodundaki 3 hata; öğrenci izni)
- Değişen dosyalar: `PasswordResetTokenRepository.MarkTokenUsed`, `PasswordResetService.ResetPasswordWithToken`, `ResetPasswordForm`, `UserService.UpdateUserRole`.
  - `MarkTokenUsed`: `... AND UsedAt IS NULL`, parametreli. Artık etkilenen satır sayısını döndürür.
  - `ResetPasswordWithToken`: transaction'ın ilk yazımı bu oldu. 0 satır → geri alma + "Bu bağlantı zaten kullanılmış.".
  - Transaction öncesi token, kullanıcı ve geçmiş sorgularındaki `SqlException` ile bağlantı açma hatası artık `Result.Fail` döner.
  - `ResetPasswordForm`: servis çağrısı try/catch içinde, MessageHelper ile Türkçe hata.
  - `UpdateUserRole`: Admin kimliği `RoleRepository.GetRoles()` içinde adıyla bulunuyor; sabit 1 yok.
- Değişmeyenler: ForgotPasswordForm'daki demo, PasswordHasher, PasswordPolicyValidator, AuthService, CurrentSession. "Kılavuz Madde" yorumları korundu (5/5).
- LibrarySandbox (dosyanın sonuna `RunPasswordFixes` bölümü + Main'de tek çağrı) **115/115 GEÇTİ**:
  - (a) Eşzamanlı iki istek, 3 tur: her turda tam olarak biri başarılı; kaybeden 3 turun üçünde de "zaten kullanılmış" aldı.
  - (b) Sıralı ikinci kullanım reddedildi.
  - (c) Kendi rolünü User'a ya da RoleId 9999'a düşürme reddedildi; Admin bırakmak serbest.
  - Test kullanıcıları (`password.sandbox.*@example.com`) sonda silindi. Tokenları ve geçmişleri CASCADE ile gitti.
- ThemeUiSandbox yeniden: **238/238**. İkisi de ayrı OutDir ile koşuldu (açık uygulama bin klasörünü kilitliyor). Son strict check BM'de.

### Ne öğrendik? (öğrenciye)
- DPAPI, Windows'un yerleşik şifreleme hizmetidir. Anahtarı kendimiz saklamayız: Windows bunu oturum açan kullanıcının hesabına bağlar. Bu yüzden `credentials.bin` başka bir bilgisayara ya da başka kullanıcıya kopyalanırsa çözülemez.
- Ek "entropi" (uygulama sabiti + kullanıcı SID'i) ikinci bir kilit gibidir: aynı hesapta çalışan başka bir program da bu dosyayı kolayca açamaz.
- Parolayı düz metin saklamak, dosyayı gören herkese (yedek, virüs, paylaşılan klasör) parolayı vermek demektir. Testimiz dosyada parolanın baytlarının hiç geçmediğini doğruluyor.
- Otomatik giriş yapmıyoruz: bilgisayarın başına oturan herkes hesabınıza girmesin, siz "Giriş"e basarak bilerek girin. Parola değişince eski kaydı siliyoruz ki yanlış parolayla tekrar tekrar deneme yapılmasın.

---

## BAŞMÜHENDİS İNCELEMESİ

✅ onay (G36-b ile; commit 9d39630). BM strict check.ps1 çıkış 0, 13 sandbox. screen_user_main_dark / screen_login_remembered_dark bakıldı: koyu, okunur, yerleşim aynı. Küçük: ana ekranda "Parola Değiştir"/"Çıkış Yap" köşeli yerli düğme, GroupBox kenarı açık → cila listesi. G36-b: token UsedAt IS NULL + tek kazanan testi, try/catch, Admin rolü adıyla; demo kaldı.
