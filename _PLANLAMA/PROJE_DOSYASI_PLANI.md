# Proje dosyası (F01–F11) planı — BM Oturum 13, 2026-11-04

Kaynak: `C:\Users\Gly\Desktop\projelazım\` (yönerge + kapak + F01–F11 .docx). Henüz DOLDURULMADI (öğrenci: "şimdi doldurma").

## Belgeler ne istiyor
- Tek PDF `GPXX_ProjeDosyasi.pdf`: kapak → F01…F10 (F11 jüri formu, öğrenci doldurmaz; boş eklenir). Basılı nüsha = PDF'in aynısı.
- Her sayfada üstbilgi sola "No - AD SOYAD"; altbilgi sol "GPXX : Proje Adı", sağ "Sayfa X / Y" (Word PAGE/NUMPAGES alanı, elle değil).
- USB: `GPXX_ProjeAdi\00_README_KURULUM.txt, 01_KaynakKod, 02_Database (.bak), 03_SQL_Scripts (01–05), 04_ProjeDosyasi, 05_Sunum (.pptx), 06_Test_Kanitlari, 07_Kurulum`.
  Dikkat: F10'daki klasör adları yönergeden farklı (02_VeriTabani, 04_TestVerileri, 05_ProjeDosyasi, …, 08_Kanitlar) → hocaya hangisi sorulmalı.
- Yönerge §9'daki form sırası dosya adlarıyla uyuşmuyor (yönergede F07 güvenlik, F08 test, F09 iş planı, F11 sonuç; dosyalarda F07 güvenlik+test, F08 iş planı, F09 sonuç, F10 teslim, F11 jüri) → dosyalar esas, hocaya teyit.
- Tarih KAPANDI (öğrenci 2026-11-04): proje **Aralık'ta, finalden önce** bitmeli ("bahar" = bahar döneminden önce bitsin). K-031 Aralık geçerli. Formlar/teslim paketi de buna göre Aralık'a sığmalı (öğrenci ne zaman açacağına kendisi karar verir, K-040).

## Zorunlu güvenlik maddeleri — kodda DURUM (2026-11-04 BM kontrolü)
| Yönerge maddesi | Durum | Not |
|---|---|---|
| PBKDF2 + 16 bayt salt, sabit zamanlı karşılaştırma | VAR | 100.000 iterasyon; yönerge örneği ≥ 600.000 → artır (eski hash'ler girişte yükseltilir) |
| Son 3 parola | VAR | PasswordHistoryRepository TOP 3 |
| Parola politikası (ad/soyad/doğum yılı/ardışık) | VAR | PasswordPolicyValidator |
| MustChangePassword (ilk giriş) | VAR | |
| Token SHA-256 hash, 15 dk, tek kullanım | VAR | |
| Kurulumda 1 Admin + 1 User hesabı (rastgele geçici parola) | YOK | CreateDatabase.sql yalnız rolleri ekliyor |
| Geçici parola ≥ 12 karakter (§4.6) | EKSİK | TemporaryPasswordGenerator.Generate(10) |
| Sıfırlama talep sınırı 60 sn/1, 15 dk/3, gün/10 (SEC-09) | YOK | |
| Başarısız giriş kilidi (5 deneme → 15 dk, §4.4) | YOK | yalnız audit log |
| 15 dk hareketsizlik + 14. dk uyarı + BLL'de süre kontrolü (SEC-10) | YOK | CurrentSession'da süre yok |
| E-postada HTTPS BAĞLANTI (§4.7: "yalnız token yapıştırma yerine geçmez") | EKSİK | e-posta token metni gönderiyor; küçük yerel uç nokta veya özel URI (vfxeditor://reset?token=) gerekir |
| Sıfırlama sonrası diğer oturumları geçersiz kıl + bilgilendirme e-postası | KONTROL ET | |
| Logda gereksiz kişisel veri yok (§5.3) | EKSİK | LOGIN_FAILED tanımsız e-postayı loga yazıyor |
| "Beni hatırla" parolayı DPAPI ile saklıyor | RİSK | jüri sorabilir: parola yerine süreli token sakla ya da kaldır |
| SQL dosyaları 01–05 + .bak + 00_README_KURULUM | YOK | bugün CreateDatabase/CreateEffectTables/CreateProjectTables |
| GitHub deposu + anlamlı commit | YOK | `git remote` boş; commit yazarı "Otonom Yonetici" → öğrencinin adıyla |
| Session.cs adı | FARKLI | bizde CurrentSession (formda açıklanır) |
| (2026-11-06 ek okuma) §4.3 ilk girişte e-posta doğrulama KODU (10 dk, deneme sınırlı, hash) tamamlanmadan korumalı işlem yok | YOK (aramada bulunmadı) | |
| §4.5 son etkin Admin silinemez/pasifleştirilemez + yetkisiz girişim audit | KONTROL ET (aramada bulunmadı) | |
| §4.2 HashAlgorithm alanı | YOK | yalnız PasswordIterations var |
| §4.8 IP bazlı ek sınır | YOK | masaüstünde makine adı/yerel IP ile anlamı sınırlı → formda açıkla |
| §4.9 uyarıda "Oturumu uzat" / "Çıkış yap" | YOK | SEC-10 ile birlikte |

Not (2026-11-06): yönerge başlığı "2026–2027 **Bahar** Dönemi", kapak teslim "…/…/2027". §1.2 GP numaraları **önceden atanmış konular** → öğrencinin GP konusu "Video Efekt Editörü" ile aynı mı, teyit. §7.1 uçtan uca iş akışı şart: bizde video aç → efekt/preset/kombo → kaydet → dışa aktar.

**Öğrenci kararı (2026-11-04, K-040): ŞİMDİ YAPILMAYACAK, rafta.** "Ben ne zaman istersem o zaman düşünerek yazarız." BM kendiliğinden görev açmaz, hatırlatmaz; öğrenci isteyince bu tablo + aşağıdaki görüşle başlanır.
- Kurulumda otomatik Admin/User hesabı → **öğrenci: bizde olmaz** ("video editörüyüz"). Formda gerekçesiyle "uygulanmadı" yazılacak (ya da hocaya sorulacak).
- 15 dk hareketsizlik → **öğrenci: bizde olmaz** (uzun render/izleme sırasında oturum kapanması editörü bozar). Formda gerekçe.
- Sıfırlama talep sınırı, 5 hatalı giriş kilidi → **olabilir** (sonra).
- Diğer EKSİK'ler (iterasyon, 12 karakter, bağlantı, log, beni hatırla, SQL 01–05/.bak/README, GitHub) → "belki", sonra düşünülecek.

Bu kod öğrencinin kılavuza göre yazdığı güvenlik kodu (CLAUDE.md "Dokunma") → değişiklik ayrı görev: **G55 güvenlik uyumu** (öğrenci onayıyla).
Puan ağırlığı: güvenlik 20/100 — en pahalı bölüm.

## Nasıl dolduracağız (öneri)
1. Önce G55 (yukarıdaki YOK/EKSİK'ler) + G56 teslim paketi (SQL 01–05, .bak, seed, README_KURULUM, GitHub). Formlar "Evet/Kaldı" soruyor; yalan yazılmaz.
2. BM her form için içerik taslağını koddan çıkarır (`_PLANLAMA\FORMLAR\Fxx.md`): F04/F05 diyagramları (katman, ER) koddan, F05 sözlüğü SQL'den, F06/F08 git geçmişi + SESSION_LOG'dan,
   F07 test tablosu sandbox'lardan (GEÇTİ/KALDI gerçek) + elle ekran görüntüleri. Öğrenci kendi cümleleriyle F01 problem/amaç, F09 öz değerlendirme.
3. Worker .docx şablonlarını python-docx ile doldurur (şablon biçimi korunur), kapak + formlar tek belge, üst/altbilgi alanları, PDF.
4. §12.1: yapay zekâ kullanımı açıkça yazılır (F09 + kaynakça) ve öğrenci kodu açıklayabilmeli.

## Fikirler (öğrenci 2026-11-04, kesin değil) → EKSIKLER C24 (proje kilidi), C25 (ekip ve roller)
- Bizim uygulamaya uyan "rol" karşılığı: Admin değil Ekip lideri; projeyi başkasına "Düzenleyebilir / Yalnız izler" izniyle açmak. F03 yetki matrisinde "K (koşullu)" satırları buradan dolar.
- Proje kilidi şifrelemeyle yapılmazsa yalnız görüntü: .vfxproj Gezgin'den/vfxcli'den yine açılır. Bu yüzden öneri AES-GCM + giriş parolasıyla kurtarma.
- Öğrencinin "kapamak için şifre ister" isteği: BM önerisi = açmak şifre ister, kilitlemek tek tık, korumayı KALDIRMAK şifre ister. Öğrenciye sorulacak.
- Desen: 3×3 desen ~390 bin olasılık, çoğu insan birkaç kalıp kullanır → PIN'den zayıf; ya hiç yok ya da 5-yanlış kilidiyle birlikte.
- Tek bilgisayar + localhost SQL'de "ekip" = aynı makinedeki birden çok hesap (okul laboratuvarı). Ağdaki SQL Server + paylaşımlı klasör ileride.
