# G01 · Kayıt formu (kullanıcı kendi hesabını açar)

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | küçük–orta |
| Durum | 📝 prompt hazır |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G01 bitti" de.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (bunlar yeterli; C:\Proje\_PLANLAMA klasörünü OKUMA)
- Önce C:\Proje\CLAUDE.md dosyasını oku (genel kod kuralları ve tuzaklar). Bu promptla çelişirse bu prompt geçerlidir.
- Konum: C:\Proje — WinForms, .NET Framework 4.8, SQL Server (SecureUserManagementDB), MyProject.sln
- Katmanlar: Entities ← Helpers ← DAL ← BLL ← UI. UI yalnızca BLL'yi çağırır.
- SQL yalnızca DbConnectionFactory + SqlParameter ile; string birleştirerek SQL yasak.
- Servisler DataResult<T>/Result döndürür, önemli olayları AuditService.Log ile loglar.
- C# 7.3 (record, switch ifadesi, "using var", nullable reference types YOK).
- Kaynak dosyalar UTF-8. Dosya okuma/yazma için editör araçlarını kullan; PowerShell Set-Content/Out-File ile kaynak yazma.
- Kod tanımlayıcıları İngilizce, yorumlar ve arayüz metinleri Türkçe; mevcut dosyaların stilini taklit et.

## Görev
Şu an hesapları yalnızca Admin oluşturabiliyor (CreateUserForm → UserService.CreateUserAsync, geçici parola).
Kullanıcının giriş ekranından KENDİ hesabını açabilmesini ekle. Admin'in mevcut kullanıcı oluşturma akışı AYNEN kalır.

Kayıt kuralları:
- Alanlar: Ad, Soyad, E-posta, Doğum tarihi (isteğe bağlı; DateTimePicker + "Belirtmek istemiyorum" CheckBox'ı), Parola, Parola (tekrar).
- Rol her zaman "User". Rol adını RoleRepository.GetRoles() listesinden "User" adıyla bul (Id'yi sabit yazma).
  Kayıt yoluyla Admin olunamaz.
- IsActive = true, MustChangePassword = false (parolayı kullanıcı kendisi seçti), CreatedBy = NULL.
- Parola PasswordPolicyValidator.Validate(password, firstName, lastName, birthDate) ile doğrulanır;
  hata varsa PasswordService'teki gibi "Parola politikası kurallarına uymuyor:\n• ..." biçiminde döndür.
- E-posta EmailValidator.IsValid ile doğrulanır, küçük harfe çevrilip Trim edilir, benzersiz olmalı (UserRepository.GetByEmail).
- Hash: PasswordHasher.HashPassword(password).
- Kullanıcı ekleme + ilk parolanın PasswordHistoryRepository.AddHistory ile geçmişe yazılması TEK TRANSACTION içinde
  (DbConnectionFactory.CreateConnection → BeginTransaction; UserRepository.InsertUser ve AddHistory zaten SqlTransaction parametresi alıyor).
  Böylece "son 3 parola" kuralı ilk parolayı da kapsar.
- Audit: _audit.Log(newUserId, "USER_REGISTERED", $"Kullanıcı kendi hesabını oluşturdu: {email}").
- Başarılı kayıttan sonra form kapanır, LoginForm'da e-posta kutusu doldurulmuş olur, "Hesabınız oluşturuldu, giriş yapabilirsiniz." bilgisi gösterilir.
  Otomatik giriş YAPILMAZ.

## Okunacak dosyalar (yalnızca bunlar)
- MyProject.BLL\UserService.cs, MyProject.BLL\PasswordService.cs (stil ve doğrulama sırası için)
- MyProject.DAL\UserRepository.cs, MyProject.DAL\PasswordHistoryRepository.cs, MyProject.DAL\RoleRepository.cs, MyProject.DAL\DbConnectionFactory.cs
- MyProject.UI\LoginForm.cs, MyProject.UI\LoginForm.Designer.cs, MyProject.UI\CreateUserForm.cs, MyProject.UI\CreateUserForm.Designer.cs
- MyProject.UI\MyProject.UI.csproj (formların nasıl kayıtlı olduğunu görmek için)

## Oluşturulacak / değiştirilecek dosyalar
- MyProject.BLL\UserService.cs: yeni metot
    public DataResult<int> Register(string email, string firstName, string lastName, DateTime? birthDate, string password, string passwordConfirm)
  Bu metot EnsureAdmin ÇAĞIRMAZ. Sınıfın üstündeki XML yorumunu güncelle: "Kılavuz Madde 3 ve 7'ye göre: Kullanıcı oluşturma
  yalnızca Admin tarafından yapılır" ifadesini, "Admin kullanıcı oluşturabilir (geçici parola, Madde 7); kullanıcı da kendi
  hesabını Register ile açabilir" anlamına gelecek şekilde değiştir. Madde 7 (geçici parola) yorumlarına dokunma.
- MyProject.UI\RegisterForm.cs + RegisterForm.Designer.cs (yeni). CreateUserForm'un görünüm stilini taklit et.
  Parola kutularında PasswordChar '*', "Şifreyi göster" CheckBox'ı. Kaydet ve İptal butonları. Kaydet'e basınca buton
  işlem bitene kadar devre dışı.
- MyProject.UI\LoginForm.Designer.cs + LoginForm.cs: "Hesap oluştur" LinkLabel'ı ekle (lnkRegister).
  Mevcut "Şifremi Unuttum?" bağlantısının (Location 180,245) solunda/hizasında, yerleşimi bozmadan.
  Tıklanınca RegisterForm modal açılır; DialogResult.OK dönerse txtEmail'e kaydolan e-posta yazılır, txtPassword'e odaklanılır.
- MyProject.UI\MyProject.UI.csproj: RegisterForm için diğer formlardaki gibi <Compile Update> SubType/DependentUpon girdileri.

## DOKUNMA
- PasswordHasher, PasswordPolicyValidator, AuthService, CurrentSession, ChangePasswordForm, CreateUserForm, CreateUserAsync
- Veritabanı şeması (yeni tablo/sütun yok)
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G01_kayit_formu.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Bitti sayılır
- [ ] powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → derleme 0 hata, sandbox'lar GEÇTİ, çıkış kodu 0 (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] LoginForm'da "Hesap oluştur" bağlantısı görünüyor, RegisterForm açılıyor
- [ ] Geçersiz durumlar anlaşılır Türkçe mesajla reddediliyor: boş alan, geçersiz e-posta, kayıtlı e-posta, parolalar uyuşmuyor, politika ihlali
- [ ] Geçerli kayıttan sonra aynı e-posta + parola ile giriş yapılabiliyor ve UserMainForm açılıyor (ilk giriş parola değiştirme ekranı ÇIKMAMALI)
- [ ] Users'ta yeni kayıt RoleId = User rolü, MustChangePassword = 0; PasswordHistories'te 1 satır; AuditLogs'ta USER_REGISTERED var
      (doğrulama: sqlcmd -S localhost -E -C -d SecureUserManagementDB -Q "SELECT TOP 3 ..." — sqlcmd PATH'te)
- [ ] Admin'in CreateUserForm akışı hâlâ çalışıyor (geçici parola + ilk girişte değiştirme)

Not: Uygulamayı arayüzden elle test edemiyorsan, Register metodunu ve veritabanı sonucunu doğrulayan geçici bir yol bul
(ör. küçük bir geçici konsol veya sqlcmd kontrolleri) ve geçici kodu sonunda sil. Arayüz testini öğrenci yapacak; neyi
elle test etmesi gerektiğini raporda madde madde yaz.

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G01_kayit_formu.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen dosyalar, "Bitti sayılır" maddeleri ✅/❌, derleme çıktısı özeti, `git status --short` çıktısı,
karşılaşılan sorunlar ve tahmin yürüttüğün noktalar, öğrencinin elle yapacağı test adımları,
ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (özellikle: neden transaction, neden parola geçmişine ilk parolayı da yazdık,
neden rolü isimle bulduk).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: transaction gerçekten tek bağlantıda mı, hata olursa Rollback var mı; Register'da EnsureAdmin yok mu;
  rol "User" isimle bulunuyor mu; e-posta ToLowerInvariant; LoginForm yerleşimi.
- Kayıtlı e-posta mesajı kullanıcı numaralandırmaya izin verir (güvenlik inceliği); okul projesi için kabul, sunumda bahsedilebilir.

---

## WORKER RAPORU
_(worker dolduracak)_

**Değişen dosyalar:**

**Bitti sayılır:**

**Derleme:**

**git status --short:**

**Sorunlar / tahminler:**

**Öğrencinin elle test adımları:**

**Ne öğrendik?**

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
