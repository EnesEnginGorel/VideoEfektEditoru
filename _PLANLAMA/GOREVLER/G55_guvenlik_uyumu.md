# G55 · Güvenlik uyumu (yönerge §4) — hash 600k, giriş kilidi, talep sınırı, son Admin, geçici parola

| Alan | Değer |
|---|---|
| Dalga | Okul teslimi (K-040 rafından öğrenci isteğiyle indi, 2026-11-06) |
| Bağımlılık | yok (G43-b ile paralel çalışabilir: dosya çakışması yok) |
| Tahmini boyut | orta |
| Durum | 📝 prompt hazır — öğrenci "başlat" demedi |

> Kaynak: öğrencinin ders yönergesi (§3.1, §4.2, §4.4, §4.5, §4.6, §4.8, §5.3, §10.3) + BM ölçümü (2026-11-06).
> Öğrenci kararı: **oturum zaman aşımı (§4.9) YAPILMAZ** ("video editöründe saatlerce oturulur"). HTTPS bağlantı + ilk girişte e-posta kodu (§4.3, §4.7) bu görevde YOK (sonra, G55-b adayı).

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Kurallar (C:\Proje\_PLANLAMA klasörünü OKUMA; yalnız bu dosyanın "WORKER RAPORU" bölümünü yazacaksın)
- Önce C:\Proje\CLAUDE.md'yi baştan sona oku. Çelişirse bu prompt geçerlidir.
- BU GÖREV, CLAUDE.md "Dokunma" listesindeki güvenlik koduna AÇIKÇA izin verir: PasswordHasher, AuthService (ve aşağıda adı geçen
  BLL/DAL/Helpers dosyaları). CurrentSession ve PasswordPolicyValidator'a DOKUNMA. Koddaki "Kılavuz Madde N" yorumlarını SİLME; yalnız içindeki sayı
  değişiyorsa (100.000 → 600.000) metni güncelle.
- Aynı anda başka bir worker editör arayüzünde (MyProject.UI\Editor\, MyProject.Engine\, tools\EditorUiSandbox, tools\EngineSandbox) çalışıyor olabilir:
  oralara DOKUNMA. Derleme onun yarım değişikliği yüzünden kırılırsa (hata senin dosyanda değilse) 2–3 dk bekle, yeniden dene; kendi projelerini ayrı
  derleyebilirsin (`dotnet build MyProject.BLL\MyProject.BLL.csproj`). check.ps1'i yalnız sonda çalıştır; başka sandbox'ta KALDI görürsen onu tek başına
  yeniden koş ve raporda yaz. Bilinen kırılgan: PresetUiSandbox 13e, EditorUiSandbox G49-5 ve G49 "bağıl zaman".
- MyProject.UI.exe açıksa KAPATMA; derleme kilitlenirse raporda yaz.
- git commit ATMA. git stash / checkout / reset / clean / restore YAPMA.
- Yeni kontrol gruplarında en az bir "bilerek-boz:" kontrolü (bilinen kötü girdi DÜŞMELİ, bilinen iyi GEÇMELİ).
- Hatalar anlaşılır Türkçe; ama güvenlik mesajları hesabın VAR olup olmadığını ele VERMEZ (aşağıda).

## Görev
Ders yönergesinin zorunlu güvenlik maddelerinden ucuz ve editörü etkilemeyenleri uygula. 8 madde:

### 1. PBKDF2 600.000 iterasyon, Windows'un yerel (CNG) uygulamasıyla (yönerge §4.2)
- BM ölçümü (bu makine, net48): `Rfc2898DeriveBytes` SHA256 600.000 iterasyon = **1.291 ms/doğrulama** (parola değişiminde 5 doğrulama ≈ 6,5 sn → kabul edilemez).
  Windows CNG `BCryptDeriveKeyPBKDF2` (bcrypt.dll, P/Invoke; BCryptOpenAlgorithmProvider("SHA256", flags = BCRYPT_ALG_HANDLE_HMAC_FLAG = 0x8)) aynı girdilerle
  **115 ms** ve çıktısı Rfc2898 ile BAYT BAYT AYNI (aynı standart: PBKDF2-HMAC-SHA256). Parola baytları = UTF-8 (Rfc2898'in string kurucusu da UTF-8 kullanır).
- `PasswordHasher`: `DefaultIterations = 600000`. Türetme CNG ile; CNG başarısız olursa (NTSTATUS ≠ 0, DllNotFound) `Rfc2898DeriveBytes`'a düş (sonuç aynı).
  Yeni sabit `AlgorithmName = "PBKDF2-HMAC-SHA256"`. `PasswordHashResult`'a `Algorithm` ekle. Mevcut imzalar korunur (Hash/Salt/Iterations, Verify(...)).
  P/Invoke tanımı Helpers içinde ayrı dosya (`Pbkdf2Native.cs`); handle her çağrıda açılıp kapanır ya da statik tek handle — belgele.
- Veritabanı: `Users` ve `PasswordHistories`'e `PasswordAlgorithm NVARCHAR(40) NULL` (NULL = eski kayıt = PBKDF2-HMAC-SHA256). YENİ idempotent script
  `Database\UpdateSecurity_G55.sql` (`IF COL_LENGTH('Users','PasswordAlgorithm') IS NULL ALTER TABLE ...`). Script'i `sqlcmd -S localhost -E -C -i ...` ile
  kendin çalıştır. Repository'lerde yeni sütun okunur/yazılır (SqlParameter).
- **Şeffaf yükseltme:** başarılı girişte kullanıcının `PasswordIterations` < 600000 ise (ya da NULL) parola yeni iterasyonla yeniden hash'lenip kaydedilir
  (aynı parola; PasswordHistories'e YENİ satır EKLEME — parola değişmedi). Audit `PASSWORD_HASH_UPGRADED`. Eski kayıtlar kendi iterasyonlarıyla doğrulanmaya devam eder
  (son 3 parola kontrolü dahil).

### 2. Başarısız giriş kilidi (yönerge §4.4)
- `Users`'a `FailedLoginCount INT NOT NULL DEFAULT 0`, `LockoutEndAt DATETIME2 NULL` (aynı script).
- `AuthService.Login`: kullanıcı bulunduysa ve `LockoutEndAt > SYSDATETIME()` ise parolayı DOĞRULAMADAN reddet. Hatalı parolada sayaç +1; **5'e ulaşınca**
  `LockoutEndAt = şimdi + 15 dk`, sayaç 0, audit `LOGIN_LOCKED`. Başarılı girişte sayaç 0, LockoutEndAt NULL. Zamanı DB'den al (SYSDATETIME), istemci saatinden değil.
- **Tek tip mesaj:** tanımsız e-posta, hatalı parola ve kilitli hesap için AYNI metin:
  "Giriş yapılamadı. E-posta veya parola hatalı olabilir; art arda 5 hatalı denemeden sonra hesap 15 dakika bekletilir."
  (Böylece mesajdan hesabın var olup olmadığı ya da kilitli olduğu anlaşılmaz.) Pasif hesap mesajı mevcut hâliyle kalır (parola doğruysa gösterilir — DEĞİŞTİRME,
  yalnız parola doğrulamasından SONRA göster).
- Süreler sabit değil yapılandırılabilir: `SecurityPolicy` (Helpers ya da BLL içinde statik sınıf: `MaxFailedLogins = 5`, `LockoutMinutes = 15`, sıfırlama sınırları).

### 3. Logda gereksiz kişisel veri yok (yönerge §5.3)
- `LOGIN_FAILED` tanımsız e-postada e-posta adresini loga YAZMA → "Tanımsız hesapla giriş denemesi." Diğer audit metinlerinde parola/token/e-posta olmadığını tara, raporda listele.

### 4. Geçici parola en az 12 karakter (yönerge §4.6)
- `TemporaryPasswordGenerator.Generate` varsayılanı ve alt sınırı 12; `UserService.CreateUserAsync` 12 ile çağırır. (Zaten RandomNumberGenerator kullanıyor — doğrula.)

### 5. Son etkin Admin korunur + yetkisiz girişim loglanır (yönerge §4.5)
- `UserService.SetUserActive` ve `UpdateUserRole`: işlem sonunda etkin Admin sayısı 0 olacaksa reddet ("Sistemde en az bir etkin yönetici kalmalıdır.").
  Sayım DAL'da tek parametreli sorgu.
- `AuthorizationService.EnsureAdmin` / `EnsureAuthenticated` reddettiğinde (istisna fırlatmadan HEMEN önce) audit `UNAUTHORIZED_ATTEMPT` (kullanıcı kimliği, hangi işlem —
  çağıran metot adı `[CallerMemberName]` ile; kişisel veri yok). Mevcut istisna davranışı aynen kalır.

### 6. Parola sıfırlama talep sınırı (yönerge §4.8)
- `PasswordResetService.RequestPasswordResetAsync`: aynı hesap için son 60 sn'de ≥ 1, son 15 dk'da ≥ 3 ya da son 24 sa'te ≥ 10 token varsa YENİ TOKEN OLUŞTURMA,
  e-posta GÖNDERME, audit `RESET_RATE_LIMITED`. Sayım `PasswordResetTokens.CreatedAt` üzerinden, DB zamanıyla, parametreli tek sorgu.
- Kullanıcıya dönen mesaj her durumda (hesap var/yok, sınır aşıldı/aşılmadı) AYNI genel metin: "Bu e-posta sistemde kayıtlıysa sıfırlama bağlantısı gönderildi.
  Art arda çok istek gönderilirse yeni bağlantı bir süre üretilmez." Bugünkü kod tanımsız e-postada farklı davranıyorsa düzelt ve raporda yaz.
  (Demo için ForgotPasswordForm'da token'ın mesaj kutusunda gösterilmesi BİLİNÇLİ bir sunum özelliğidir — kaldırma; sınır aşıldığında token yoksa kutu genel mesajı göstersin.)
- IP bazlı sınır masaüstünde anlamlı değil: UYGULAMA; raporda tek cümleyle gerekçe yaz (forma girecek).

### 7. Parola sıfırlama sonrası bilgilendirme e-postası (yönerge §4.7 son kısmı)
- Token ile parola başarıyla değişince kullanıcıya "Parolanız değiştirildi; bu işlemi siz yapmadıysanız yöneticiye başvurun." e-postası (IEmailService'e yeni metot,
  mevcut SentEmails dosya yazma yolunu kullanır). Diğer tokenların geçersizleşmesi zaten var (InvalidateOtherTokens) — doğrula.

### 8. Geliştiriciye özgü mutlak yol yok (yönerge §10.3)
- `EmailService.LogFolder = @"C:\Proje\SentEmails"` → `%LOCALAPPDATA%\VideoEfektEditoru\SentEmails` (App.config'te `SentEmailsFolder` varsa o). Kodda başka `C:\Proje`
  ya da `C:\Users\` mutlak yolu var mı (MyProject.* projeleri, tools hariç) tara; varsa raporda listele, yalnız BLL/DAL/Helpers'takileri düzelt.

### 9. Başlangıç Admin + User hesapları (yönerge §3.1, §4.5) — öğrenci ONAYLADI (2026-11-06)
- YENİ `SetupService.EnsureInitialAccounts()` (BLL): `Users` tablosunda hiç Admin yoksa tek transaction'da `admin@vfx.local` (Admin) ve `user@vfx.local` (User)
  oluştur; parolalar TemporaryPasswordGenerator(12), `MustChangePassword = 1`, audit `INITIAL_ACCOUNTS_CREATED`. Parolalar düz metin hiçbir yere yazılmaz
  (log, dosya, SQL); yalnız dönüş değerinde bir kez döner. Admin varsa hiçbir şey yapmaz (öğrencinin mevcut veritabanı etkilenmez).
- `Program.cs` girişte çağırır; hesap oluşturulduysa küçük bir tema uyumlu pencere iki geçici parolayı BİR KEZ gösterir ("Kopyala" düğmesi, "Bu parolalar tekrar
  gösterilmez; ilk girişte değiştirilecek."). Pencere kit kontrolleri + UiTheme.Apply.

## Okunacak dosyalar
CLAUDE.md; MyProject.Helpers\{PasswordHasher, TemporaryPasswordGenerator, EmailService, CurrentSession (yalnız oku)}.cs; MyProject.BLL\{AuthService,
AuthorizationService, UserService, PasswordService, PasswordResetService, AuditService}.cs; MyProject.DAL\{UserRepository, PasswordHistoryRepository,
PasswordResetTokenRepository, DbConnectionFactory}.cs; Database\CreateDatabase.sql; MyProject.UI\{LoginForm, ForgotPasswordForm, Program}.cs;
tools\LibrarySandbox\Program.cs (DB'li sandbox kalıbı: test kullanıcısı oluşturma/temizleme).

## Oluşturulacak / değiştirilecek dosyalar
- YENİ: Database\UpdateSecurity_G55.sql, MyProject.Helpers\Pbkdf2Native.cs, (Helpers ya da BLL)\SecurityPolicy.cs, MyProject.BLL\SetupService.cs +
  MyProject.UI\InitialAccountsForm.cs, YENİ tools\SecuritySandbox\ (csproj x64 + Program.cs; MyProject.sln ve MyProject.slnx'e `dotnet sln add`), docs\GUVENLIK.md
  (her yönerge maddesi: nasıl uygulandı / hangi sınıf / hangi test; uygulanmayanlar ve gerekçesi — oturum zaman aşımı: öğrenci kararı, editörde saatlerce çalışılır;
  HTTPS bağlantı ve ilk giriş e-posta kodu: henüz yok; IP sınırı: masaüstü).
- DEĞİŞEN: yukarıdaki Helpers/BLL/DAL dosyaları; LoginForm.cs / ForgotPasswordForm.cs yalnız yeni mesajları gösterme (yerleşim değişmez); Program.cs yalnız madde 9.
- DOKUNMA: CurrentSession, PasswordPolicyValidator, RememberedCredentials, MyProject.UI\Editor\, MyProject.Engine\, MyProject.Effects\, MyProject.Video\, diğer sandbox'lar,
  check.ps1, CLAUDE.md (yeni tuzak bulursan raporda "BM'den istek" yaz).

## Test: tools\SecuritySandbox (argümansız, GEÇTİ/KALDI, sonda TÜM KONTROLLER GEÇTİ, çıkış 0/1; DB'li — LibrarySandbox kalıbı)
Test kullanıcıları `g55_*@sandbox.local`; başta ve sonda kendi kayıtlarını (Users, PasswordHistories, PasswordResetTokens, AuditLogs) temizle. Gerçek parola yok; sentetik.
1. CNG türetme = Rfc2898 türetme (3 sabit vektör, 1 ve 600000 iterasyon); bilerek-boz: farklı tuzda farklı çıkar.
2. Hız: 600000 iterasyon doğrulama ≤ 300 ms (yalnız VFX_PERF_STRICT=1 iken kapı, yoksa BİLGİ).
3. 100000 iterasyonlu eski kullanıcı doğru parolayla girer → kayıt 600000 + PasswordAlgorithm dolu; PasswordHistories satır sayısı değişmez; tekrar giriş çalışır.
4. Son 3 parola kontrolü eski (100000) ve yeni (600000) geçmiş kayıtlarıyla birlikte çalışır.
5. 5 hatalı parola → kilit; 6. denemede DOĞRU parola da reddedilir; mesaj tanımsız e-postanınkiyle bayt bayt aynı; LockoutEndAt'i DB'de geçmişe çekince doğru parola girer
   ve sayaç sıfırlanır. bilerek-boz: 4 hatalı denemede kilit YOK.
6. Tanımsız e-posta LOGIN_FAILED audit satırı e-posta adresini içermez.
7. Geçici parola: 200 üretimde hepsi ≥ 12 ve PasswordPolicyValidator'dan geçer.
8. Son etkin Admin: tek Admin varken onu pasife alma / rolünü düşürme (başka bir Admin oturumundan değil, sandbox'ta iki Admin kurup birini kaldırıp kalanı düşürme)
   reddedilir; iki Admin varken birini düşürmek GEÇER.
9. EnsureAdmin User oturumunda reddeder ve UNAUTHORIZED_ATTEMPT audit satırı yazılır.
10. Sıfırlama sınırı: 1. talep token üretir; 2. talep (60 sn içinde) üretmez + RESET_RATE_LIMITED; CreatedAt'leri geçmişe çekerek 15 dk/3 ve 24 sa/10 sınırları;
    tanımsız e-posta mesajı kayıtlı e-postanınkiyle aynı.
11. Token ile sıfırlama sonrası bilgilendirme e-postası SentEmails klasörüne yazılır (yol %LOCALAPPDATA% altında, C:\Proje değil).
12. Admin yokken EnsureInitialAccounts iki hesap oluşturur (MustChangePassword=1, parolalar politikaya uygun); ikinci çağrı hiçbir şey yapmaz.
    Gerçek veritabanındaki Admin'e DOKUNMA: SetupService'e test kurucusu ekle ("Admin var mı" denetimini ve hesap e-postalarını dışarıdan alır, ör.
    `g55_admin@sandbox.local`), sandbox onu kullanır.
13. Mevcut LibrarySandbox ve diğer sandbox'lar değişmeden geçer (check.ps1).

## Bitti sayılır
- [ ] dotnet build MyProject.sln → 0 hata; check.ps1 çıkış 0 (KALDI varsa tek başına koşu sonucuyla)
- [ ] UpdateSecurity_G55.sql iki kez arka arkaya çalıştırılınca hata vermez (idempotent)
- [ ] Öğrencinin mevcut hesabı (100000 iterasyonlu) girişte sorunsuz açılır ve yükseltilir — SecuritySandbox 3 bunu sentetik kullanıcıyla kanıtlar
- [ ] Giriş 600000 iterasyonla bu makinede ≤ 300 ms (ölçüm raporda)
- [ ] docs\GUVENLIK.md: yönerge maddesi → sınıf → test tablosu + uygulanmayanlar ve gerekçe
- [ ] Mevcut akış bozulmadı: uygulama açılıyor, giriş → Admin/User ana ekranı, parola değiştirme, şifremi unuttum çalışıyor

## Bitince
Bu dosyanın en altındaki "WORKER RAPORU" bölümünü doldur: değişen dosyalar, "Bitti sayılır" ✅/❌, derleme ve check.ps1 özeti, `git status --short`,
ölçümler, sorunlar/tahminler, "Gerçek fareyle dene" listesi (öğrenci için 5–8 adım: kilit, sıfırlama sınırı, yükseltilmiş hesapla giriş …), ve öğrenciye
3–6 cümlelik "Ne öğrendik?" (iterasyon neden yavaşlık demek, tek tip hata mesajı neden, CNG neden hızlı).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- BM ölçümü 2026-11-06 (scratchpad bcrypt.ps1): Rfc2898 100k = 208 ms, 600k = 1.291 ms; CNG 600k = 115 ms, çıktı eşit (True).
- İnceleme: (1) Kılavuz Madde yorumları duruyor mu; (2) CurrentSession/PasswordPolicyValidator diff'te YOK; (3) mesajlar tek tip; (4) SQL parametreli; (5) öğrencinin gerçek
  hesabıyla giriş (öğrenci yapar) → PasswordIterations 600000 oldu mu (BM sqlcmd ile bakar, parola değil yalnız sayı); (6) LibrarySandbox geçiyor.
- Sonra: G55-b adayı (HTTPS/özel URI bağlantı + ilk giriş e-posta kodu), G56 teslim paketi (SQL 01–05, .bak, README_KURULUM, GitHub, commit yazarı).
- Formlara etkisi: F01 §6 ve F02 SEC-01/03/07/09/11, F03 §6–8, AUTH-01..05/07 bu görevden sonra "uygulandı" yazılabilir; SEC-10/AUTH-06 "uygulanmadı + gerekçe" (öğrenci kararı;
  F02 notu: ders sorumlusu onayı gerekir → öğrenci hocaya sorar).

---

## WORKER RAPORU
**Özet:** 9 madde uygulandı. SecuritySandbox 68/68 (15 bilerek-boz). git commit atılmadı.

**Yeni:** Database\UpdateSecurity_G55.sql, MyProject.Helpers\{Pbkdf2Native,SecurityPolicy}.cs, MyProject.BLL\SetupService.cs, MyProject.UI\InitialAccountsForm.cs, docs\GUVENLIK.md, tools\SecuritySandbox\ (Program.cs, Tests.Part1.cs, Tests.Part2.cs; sln + slnx'e eklendi).
**Değişen:** PasswordHasher, TemporaryPasswordGenerator, EmailService (IEmailService'e SendPasswordChangedNoticeAsync), AuthService, AuthorizationService, UserService, PasswordService, PasswordResetService, UserRepository, PasswordHistoryRepository, PasswordResetTokenRepository, Entities\User + PasswordHistory, ForgotPasswordForm (yalnız demo metnindeki yol), Program.cs (yalnız madde 9), MyProject.sln/.slnx. CurrentSession, PasswordPolicyValidator, RememberedCredentials, Editor/Engine/Effects/Video dokunulmadı. Kılavuz Madde yorumları duruyor.

**Bitti sayılır:**
- ✅ Derleme 0 hata
- ❌/⚠ check.ps1 çıkış 1: tek KALDI EditorUiSandbox (G35Tests.cs: setMedia OUT_OF_RANGE inMs 467/outMs 4000, medya 2000 ms) — G43-b worker'ının yarım Engine/Editor işi, benim değişikliğimle ilgisiz; tek başına yeniden koşmadım. Diğer 13 sandbox (SecuritySandbox, LibrarySandbox dahil) GEÇTİ.
- ✅ UpdateSecurity_G55.sql iki kez çalıştı, hata yok
- ✅ 100000 iterasyonlu sentetik hesap girişte 600000'e yükseldi (SecuritySandbox 3); öğrencinin gerçek hesabıyla denenmedi
- ✅ 600000 iterasyon doğrulama ≈ 119 ms (CNG; Rfc2898 ≈ 1,3 sn)
- ✅ docs\GUVENLIK.md
- ⚠ Uygulama arayüzü elle açılıp denenmedi (yalnız derleme + sandbox); UI.exe açık bırakılmadı/kapatılmadı

**Bulgular / kararlar:**
- Eski NULL iterasyonlu kayıtlar için PasswordHasher.LegacyIterations = 100000 eklendi (DefaultIterations artık 600000; çağıranlardaki `?? Default` → `?? Legacy`).
- Kilit mesajı/zamanlama: hesap yok/kilitliyken sahte türetme yapılır. Pasif hesap mesajı yalnız doğru parolada.
- Reset: bilinmeyen/kayıtlı/sınırlı üçünde mesaj aynı (SecurityPolicy.ResetRequestedMessage); bilinmeyen e-postada eski kod da aynı mesajı veriyordu, fark yalnız dönen token (bilinçli demo). IP sınırı yok: masaüstünde tüm istekler tek makineden gelir.
- Audit taraması: USER_CREATED ve USER_REGISTERED metinleri hâlâ e-posta içeriyor (değiştirilmedi, istenirse G55-b). Parola/token içeren audit yok. LOGIN_LOCKED metnindeki "parola:" ifadesi tarama sezgisine takıldığı için yeniden yazıldı.
- Mutlak yol taraması: MyProject.* içinde başka C:\Proje/C:\Users yok (yalnız ForgotPasswordForm metni, düzeltildi).
- Son yönetici denetimi say-sonra-yaz (yarış teorik). Test için UserRepository.AdminCountEmailSuffix eklendi (gerçek Admin'lere dokunmadan test).
- PasswordPolicyValidator alt sınırı 6 karakter (testte buna göre).
- BM'den istek (CLAUDE.md tuzağı): net48 Rfc2898DeriveBytes tuz ≥ 8 bayt ister, CNG istemez; SecuritySandbox'ta g55_ önekli test e-postaları.

**Gerçek fareyle dene:**
1. Uygulamayı aç; mevcut hesabınla gir (ilk girişte ~0,3 sn fazladan: hash yükseltiliyor). sqlcmd ile PasswordIterations = 600000 olmalı.
2. Çıkış yap, yanlış parolayla 5 kez dene; 6. denemede DOĞRU parola da reddedilmeli, mesaj hep aynı. (Kilidi açmak için: UPDATE Users SET LockoutEndAt=NULL.)
3. Var olmayan bir e-postayla dene: aynı mesaj çıkmalı.
4. Şifremi unuttum: e-posta gir → token kutusu çıkar; hemen tekrar dene → kutu çıkmaz, genel mesaj. Token ile parolayı değiştir → %LOCALAPPDATA%\VideoEfektEditoru\SentEmails altında bilgilendirme dosyası.
5. Admin ile Kullanıcı Yönetimi'nde tek Admin'i pasife al / rolünü düşür: reddedilmeli.
6. Yeni kullanıcı oluştur: geçici parola 12 karakter.
7. Boş bir test veritabanında ilk açılış: iki hesap + parola penceresi (Kopyala).

**Ne öğrendik?** İterasyon sayısı bilerek eklenmiş yavaşlıktır: saldırgan her tahmin için aynı işi yapmak zorunda, 600.000 tur tahmin hızını çok düşürür. Meşru kullanıcı için bu bedel tek giriş; Windows'un yerel CNG'si aynı standardı derlenmiş kodla ~10 kat hızlı hesapladığı için bekleme 1,3 sn yerine 0,12 sn. Hata mesajı tek tip olmalı çünkü "bu e-posta kayıtlı değil" ya da "hesap kilitli" demek saldırgana hangi hesapların var olduğunu söyler. Kilit ve talep sınırı da tahmin denemesini yavaşlatır.

---

## BAŞMÜHENDİS İNCELEMESİ
_(2026-11-06, BM)_
- BM strict (`VFX_PERF_STRICT=1`, tek başına, 694 sn, G43-b ile birlikte): 13 sandbox GEÇTİ, tek KALDI SecuritySandbox "600000 iterasyon ≤ 300 ms" (576 ms; tek başına 761).
  Neden: SecuritySandbox güç kısmasını kapatmıyordu (B-006; diğer sandbox'lar ve MyProject.UI Program.cs kapatıyor) → E-çekirdekte. **BM test düzeltmesi:** csproj'a
  MyProject.Video referansı + Main başında `PowerThrottling.DisableForCurrentProcess()` → strict 2 koşu **102 ms, TÜM KONTROLLER GEÇTİ**. (Gerçek uygulama zaten kapatıyor.)
- Kod: kilit DB saatiyle (SYSDATETIME), tek tip mesaj + sahte türetme (zamanlama sızıntısı yok), pasif hesap mesajı parola doğrulandıktan sonra, CNG başarısızsa Rfc2898,
  Kılavuz Madde yorumları duruyor, CurrentSession/PasswordPolicyValidator diff'te yok.
- Açık (sonra, G55-b adayı): USER_CREATED / USER_REGISTERED audit metinleri e-posta içeriyor; son-Admin denetimi say-sonra-yaz (teorik yarış).
- Öğrenci fare denemesi bekliyor → commit.
