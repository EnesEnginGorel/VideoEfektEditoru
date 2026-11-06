# Güvenlik uyumu (ders yönergesi §3–§5, §10)

Bu belge yönergenin güvenlik maddelerinin **nasıl** uygulandığını gösterir: madde → sınıf → test. Testler `tools\SecuritySandbox`
içindedir (veritabanlı, argümansız; `check.ps1` çalıştırır). Veritabanı değişikliği: `Database\UpdateSecurity_G55.sql` (idempotent).

| Yönerge | Ne yapıldı | Sınıf / dosya | Test (SecuritySandbox) |
|---|---|---|---|
| §4.2 Parola özeti | PBKDF2-HMAC-SHA256, **600.000** iterasyon, 16 bayt tuz, sabit zamanlı karşılaştırma. Türetme Windows CNG (`bcrypt.dll`) ile; olmazsa `Rfc2898DeriveBytes` (çıktı bayt bayt aynı) | `Helpers\PasswordHasher`, `Helpers\Pbkdf2Native` | 1, 2 |
| §4.2 Algoritma adı | `Users` ve `PasswordHistories`'te `PasswordAlgorithm` (NULL = eski kayıt = aynı algoritma) | `UpdateSecurity_G55.sql`, `UserRepository`, `PasswordHistoryRepository` | 3 |
| §4.2 Eski kayıtlar | **Şeffaf yükseltme:** doğru parolayla girişte < 600.000 (ya da NULL = 100.000) iterasyonlu kayıt yeniden hash'lenir; geçmişe satır eklenmez; audit `PASSWORD_HASH_UPGRADED`. Eski kayıtlar son-3-parola kontrolünde kendi iterasyonlarıyla doğrulanır | `BLL\AuthService.UpgradeHashIfNeeded` | 3, 4 |
| §4.4 Hatalı giriş kilidi | 5 hatalı parola → 15 dk kilit (`LockoutEndAt`, DB saatiyle `SYSDATETIME()`); kilitliyken doğru parola da reddedilir; başarılı girişte sayaç sıfırlanır; audit `LOGIN_LOCKED`. Sayaç tek `UPDATE` ile (atomik) | `AuthService.Login`, `UserRepository.RegisterFailedLogin`, `Helpers\SecurityPolicy` | 5 |
| §4.4 Tek tip hata | Tanımsız e-posta, hatalı parola, kilitli hesap ve (yanlış parolalı) pasif hesap **aynı** metni verir; hesap yokken/kilitliyken de bir türetme yapılır (süre farkı hesabı ele vermesin) | `SecurityPolicy.LoginFailedMessage`, `AuthService.BurnVerifyTime` | 5 |
| §4.5 Son yönetici | Etkin Admin sayısı 0 olacaksa pasife alma / rol düşürme reddedilir | `UserService.SetUserActive/UpdateUserRole`, `UserRepository.CountActiveAdmins` | 8 |
| §4.5 Yetkisiz girişim | Servis katmanı reddedince (istisnadan hemen önce) audit `UNAUTHORIZED_ATTEMPT` (kullanıcı kimliği + çağıran metot adı) | `BLL\AuthorizationService` | 9 |
| §4.6 Geçici parola | En az 12 karakter, `RandomNumberGenerator` (kripto güvenli), politikaya uygun | `Helpers\TemporaryPasswordGenerator`, `SecurityPolicy.TemporaryPasswordLength` | 7 |
| §4.7 Bildirim | Token ile parola değişince "Parolanız değiştirildi; bu işlemi siz yapmadıysanız yöneticiye başvurun." e-postası; diğer açık tokenlar geçersiz | `IEmailService.SendPasswordChangedNoticeAsync`, `PasswordResetService` | 11 |
| §4.8 Sıfırlama sınırı | Aynı hesap için son 60 sn'de ≥ 1, 15 dk'da ≥ 3, 24 sa'te ≥ 10 token varsa yeni token ve e-posta yok, audit `RESET_RATE_LIMITED`; **her durumda aynı genel mesaj** | `PasswordResetService.RequestPasswordResetAsync`, `PasswordResetTokenRepository.CountRecentTokens` | 10 |
| §5.3 Logda kişisel veri | Tanımsız e-posta denemesi "Tanımsız hesapla giriş denemesi." olarak loglanır (adres yok) | `AuthService.Login` | 6 |
| §10.3 Mutlak yol yok | E-posta klasörü `%LOCALAPPDATA%\VideoEfektEditoru\SentEmails` (App.config `SentEmailsFolder` ile değişir) | `Helpers\EmailService.LogFolder` | 11 |
| §3.1 / §4.5 Başlangıç hesapları | Hiç Admin yoksa tek transaction'da `admin@vfx.local` ve `user@vfx.local`; rastgele geçici parola, `MustChangePassword = 1`, parola bir kez bir pencerede gösterilir, hiçbir yere yazılmaz | `BLL\SetupService`, `UI\InitialAccountsForm`, `UI\Program` | 12 |

Eşik değerleri tek yerde: `Helpers\SecurityPolicy` (5 deneme, 15 dk, 12 karakter, sıfırlama pencereleri).

## Uygulanmayanlar ve gerekçe

- **§4.9 Oturum zaman aşımı — yapılmadı (öğrenci kararı).** Video editöründe proje üzerinde saatlerce çalışılır; boşta kalma süresi dolunca
  oturumun düşmesi yapılan işi kesmek anlamına gelir. (Hocaya sorulacak.)
- **§4.3 HTTPS bağlantı ve §4.7 ilk girişte e-posta kodu — henüz yok.** Sıfırlama bugün token'ı doğrudan gösterir/dosyaya yazar (sunum özelliği);
  bağlantı + doğrulama kodu ayrı bir iştir (G55-b adayı).
- **IP bazlı talep sınırı — uygulanmadı.** Masaüstü uygulamada tüm istekler aynı makineden gelir, IP ayırt edici değildir; sınır hesap bazlıdır.

## Bilinen sınırlar (dürüstlük notu)

- Son yönetici denetimi "say, sonra yaz" sırasıyla çalışır (iki yönetici aynı anda birbirini düşürürse yarış teorik olarak mümkün). Masaüstü ve tek yönetici
  kullanımında pratik risk yoktur; sunucu uygulamasında tek SQL ifadesine/kilide taşınmalı.
- `USER_CREATED` ve `USER_REGISTERED` audit metinleri hâlâ e-posta adresini içerir (yönetici izleme ekranında kimlik gerekli); parola/token içermez.
