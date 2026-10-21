# Gxx · <Görev adı>

| Alan | Değer |
|---|---|
| Faz / Gün | Faz 1 / Gün N |
| Bağımlılık | Gxx (✅ olmalı) |
| Tahmini boyut | küçük / orta / büyük |
| Durum | 📝 prompt hazır |

> **Öğrenciye:** Aşağıdaki `PROMPT` bölümünün tamamını (```` ``` ```` içindekini) yeni bir sohbette Sonnet'e yapıştır.
> Worker bitirince bu dosyanın en altındaki "WORKER RAPORU" bölümünü dolduracak. Sonra başmühendise "Gxx bitti" de.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (bunlar yeterli; _PLANLAMA klasörünü OKUMA)
- Konum: C:\Proje — WinForms, .NET Framework 4.8, SQL Server (SecureUserManagementDB), MyProject.sln
- Katmanlar: Entities ← Helpers ← DAL ← BLL ← UI. UI yalnızca BLL'yi çağırır.
- SQL yalnızca DbConnectionFactory + SqlParameter ile; string birleştirerek SQL yasak. Yeni tablo → Database\*.sql, IF NOT EXISTS.
- Servisler DataResult<T>/Result döndürür; kayıt sahipliğini (CurrentSession.UserId) serviste kontrol eder;
  önemli olayları AuditService.Log ile loglar.
- Kaynak dosyalar UTF-8. Dosya okuma/yazma için editör araçlarını kullan; PowerShell Set-Content/Out-File ile kaynak yazma.
- Kod tanımlayıcıları İngilizce, yorumlar Türkçe; mevcut dosyaların stilini taklit et.

## Görev
<ne yapılacak, neden>

## Okunacak dosyalar (yalnızca bunlar; gereksiz geniş arama yapma)
- ...

## Oluşturulacak / değiştirilecek dosyalar
- ...

## DOKUNMA
- Hocanın güvenlik/oturum kodu: PasswordHasher, PasswordPolicyValidator, AuthService, CurrentSession (görev açıkça istemedikçe)
- _PLANLAMA\ içinde yalnızca bu görev dosyasının "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Ayrıntılar
<teknik ayrıntılar, imzalar, SQL, formüller>

## Hedef değerler (görsel işlerde zorunlu; sayıyla)
<ör. genlik 12 px, tepe 40 ms'de, 300 ms'de söner; renk #FFF2C0; referans kare: ...>
<"güzel olsun" gibi ölçülemeyen hedef YAZMA>

## Bitti sayılır
- [ ] dotnet build C:\Proje\MyProject.sln → 0 hata
- [ ] ...
- [ ] Mevcut akış bozulmadı: uygulama açılıyor, login ekranı geliyor

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\<bu dosya> dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen dosyalar, "Bitti sayılır" maddeleri ✅/❌, derleme çıktısı özeti, `git status --short` çıktısı,
karşılaşılan sorunlar, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" açıklaması (neyi neden böyle yaptın).
Belirsiz kaldığın ve tahmin yürüttüğün noktaları ayrıca listele.
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İnceleme sırasında özellikle bakılacaklar: ...
- Prompt kontrolü: kendi kendine yetiyor mu? Okunacak dosyalar ≤ ~8? Hedefler sayılı mı? (K-013)

---

## WORKER RAPORU
_(worker dolduracak)_

**Değişen dosyalar:**

**Bitti sayılır:**

**Derleme:**

**git status --short:**

**Sorunlar / tahminler:**

**Ne öğrendik?**

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_ — Sonuç: ✅ onay / 🔁 düzeltme (Gxx-b)
