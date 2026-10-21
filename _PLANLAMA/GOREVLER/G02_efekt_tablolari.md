# G02 · Efekt tabloları (SQL) + Entities

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | küçük |
| Durum | 📝 prompt hazır (v2: K-019 — Code zorunlu, DescriptorJson) |

> **Öğrenciye:** `PROMPT` bölümündeki ``` içini yeni bir sohbette Sonnet'e yapıştır. Bitince bana "G02 bitti" de.

---

## PROMPT

```
Sen bu projede WORKER'sın. Başmühendisin hazırladığı tek bir görevi yapacaksın; mimari karar vermeyeceksin.

## Proje bağlamı ve kurallar (bunlar yeterli; C:\Proje\_PLANLAMA klasörünü OKUMA)
- Önce C:\Proje\CLAUDE.md dosyasını oku (genel kod kuralları ve tuzaklar). Bu promptla çelişirse bu prompt geçerlidir.
- Konum: C:\Proje — WinForms, .NET Framework 4.8, SQL Server (localhost, Windows auth), veritabanı SecureUserManagementDB, MyProject.sln
- Katmanlar: Entities ← Helpers ← DAL ← BLL ← UI.
- C# 7.3 (record, switch ifadesi, "using var", nullable reference types YOK).
- Kaynak dosyalar UTF-8. Dosya okuma/yazma için editör araçlarını kullan; PowerShell Set-Content/Out-File ile kaynak yazma.
- Kod tanımlayıcıları İngilizce, yorumlar Türkçe; mevcut dosyaların stilini taklit et.

## Görev
Uygulamaya "matematiksel video efektleri" özelliği ekleniyor. Bu görevde yalnızca VERİTABANI tablolarını ve
bunlara karşılık gelen Entity sınıflarını oluştur. Repository/Service/UI bu görevde YOK.

Kavramlar:
- EffectDefinition: bir efekt = TEK bir SkSL dosyası (başında JSON üst bilgi, içinde parametre işaretleri; biçim
  C:\Proje\docs\EFEKT_YAZMA.md — yalnızca bilgi için, bu görevde okuman gerekmez). Dosyanın tamamı SkslCode sütununda saklanır
  ve ASIL KAYNAKTIR. Her efektin kısa bir Code'u vardır (ör. "shake"). UserId NULL ise sistemin yerleşik efektidir;
  dolu ise kullanıcının kendi yazdığı efekttir.
- EffectPreset: kullanıcının bir efekti ayarlayıp isim vererek kaydettiği hali (ör. "Sert Shake"). Ayar değerleri JSON.
- Pack: birden çok presetin zamanlamasıyla birlikte paketi (ör. "Darbe" = shake@0ms + flash@0ms + shake@250ms).
- PackItem: paketin içindeki bir öğe. Aynı preset bir pakette birden çok kez olabilir; bu yüzden kendi PK'sı var.

## Okunacak dosyalar (yalnızca bunlar)
- Database\CreateDatabase.sql (stil: IF NOT EXISTS, PRINT mesajları, GO ayraçları)
- MyProject.Entities\User.cs, MyProject.Entities\PasswordHistory.cs (entity stili)

## Oluşturulacak dosyalar
1) Database\CreateEffectTables.sql — idempotent (iki kez çalıştırılınca hata vermemeli), CreateDatabase.sql stilinde, USE SecureUserManagementDB ile başlar.

   EffectDefinitions
     EffectDefinitionId INT IDENTITY PK
     UserId INT NULL  FK → Users(UserId) ON DELETE CASCADE
     Code NVARCHAR(60) NOT NULL        -- efektin kalıcı anahtarı ("shake"); projeler efekte bununla başvurur
     Name NVARCHAR(100) NOT NULL
     Category NVARCHAR(40) NOT NULL DEFAULT 'Genel'
     Description NVARCHAR(500) NULL
     SkslCode NVARCHAR(MAX) NOT NULL   -- efekt dosyasının tamamı (ASIL KAYNAK)
     DescriptorJson NVARCHAR(MAX) NULL -- SkslCode'dan türetilmiş önbellek (parametre listesi + zarf); kaydederken BLL yeniden üretir
     IsBuiltIn BIT NOT NULL DEFAULT 0
     IsPublic BIT NOT NULL DEFAULT 0     -- ileride paylaşılan galeri için
     SourceUrl NVARCHAR(400) NULL        -- dış kaynaktan alınan efektin kaynağı
     License NVARCHAR(60) NULL           -- ör. "MIT", "CC BY-NC-SA 3.0"
     CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME()
     UpdatedAt DATETIME2 NULL
     (Not: Name, Category, Description da SkslCode'daki üst bilgiden türetilir; listeleme hızlı olsun diye ayrı sütundalar.)
     + benzersiz indeks: UX_EffectDefinitions_User_Code ON (UserId, Code)
       (SQL Server benzersiz indekste NULL'ları eşit sayar → yerleşiklerde (NULL,'shake') bir kez olabilir; her kullanıcının kendi kodları ayrı)
     + CHECK: Code COLLATE Latin1_General_BIN LIKE '[a-z]%' AND Code COLLATE Latin1_General_BIN NOT LIKE '%[^a-z0-9_]%'
       (küçük harfle başlar; yalnız a-z, 0-9, _). COLLATE ŞART: sunucu Turkish_CI_AS (büyük/küçük harf duyarsız) → onsuz
       'Shake' ve 'şok' da geçer (başmühendis denedi). Negatif testlerden biri 'Shake' olsun.
     + CHECK: (IsBuiltIn = 1 AND UserId IS NULL) OR (IsBuiltIn = 0 AND UserId IS NOT NULL)

   EffectPresets
     EffectPresetId INT IDENTITY PK
     UserId INT NOT NULL  FK → Users ON DELETE CASCADE
     EffectDefinitionId INT NOT NULL  FK → EffectDefinitions   (ON DELETE yok = NO ACTION; açıklama aşağıda)
     Name NVARCHAR(100) NOT NULL
     ParamValuesJson NVARCHAR(MAX) NOT NULL   -- {"schemaVersion":1,"params":{"amplitude":12,"color":"#FFF2C0"},"envelope":{"attackMs":40,...}}
     IsPublic BIT NOT NULL DEFAULT 0
     CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME()
     UpdatedAt DATETIME2 NULL
     + benzersiz: UQ_EffectPresets_User_Name (UserId, Name)

   Packs
     PackId INT IDENTITY PK
     UserId INT NOT NULL  FK → Users ON DELETE CASCADE
     Name NVARCHAR(100) NOT NULL
     Description NVARCHAR(500) NULL
     IsPublic BIT NOT NULL DEFAULT 0
     CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME()
     UpdatedAt DATETIME2 NULL
     + benzersiz: UQ_Packs_User_Name (UserId, Name)

   PackItems
     PackItemId INT IDENTITY PK
     PackId INT NOT NULL  FK → Packs ON DELETE CASCADE
     EffectPresetId INT NOT NULL  FK → EffectPresets  (NO ACTION)
     OffsetMs INT NOT NULL DEFAULT 0      CHECK (OffsetMs >= 0)
     SortOrder INT NOT NULL DEFAULT 0
     Intensity FLOAT NOT NULL DEFAULT 1   CHECK (Intensity >= 0 AND Intensity <= 4)
     Mix FLOAT NOT NULL DEFAULT 1         CHECK (Mix >= 0 AND Mix <= 1)      -- efektin opaklığı (kuru/ıslak karışım)
     Seed INT NOT NULL DEFAULT 0          -- rastgelelik tohumu (aynı tohum = aynı glitch/gren deseni); BLL öğe oluştururken rastgele atar
     + indeks: IX_PackItems_PackId (PackId, SortOrder)

   Neden bazı FK'ler NO ACTION: SQL Server, bir tabloya birden çok CASCADE yolu olmasına izin vermez
   (Users→EffectPresets ve Users→EffectDefinitions→EffectPresets gibi). Bu durumda silme kuralını BLL yönetecek.
   Script'e bunu açıklayan kısa bir Türkçe yorum koy.

2) MyProject.Entities\EffectDefinition.cs, EffectPreset.cs, Pack.cs, PackItem.cs
   - Sütunlarla birebir özellikler (DATETIME2 NULL → DateTime?, FLOAT → double, INT NULL → int?).
   - Ekran için salt-veri yardımcı özellikler (DAL JOIN ile dolduracak, tabloda yok):
       EffectPreset: string EffectName, string EffectCode
       PackItem:     string PresetName, string EffectName
       Pack:         int ItemCount, List<PackItem> Items = new List<PackItem>()
   - ToString(): listelerde anlamlı görünsün (ör. Name).
   - Mevcut csproj SDK tarzı; yeni .cs dosyaları otomatik dahil olur, csproj'a dokunman gerekmez.

## Script'i çalıştır ve doğrula
  sqlcmd -S localhost -E -C -i C:\Proje\Database\CreateEffectTables.sql
  (iki kez çalıştır: ikincide hata olmamalı)
  sqlcmd -S localhost -E -C -d SecureUserManagementDB -Q "SELECT name FROM sys.tables ORDER BY name"
  Ayrıca bir kısıt testi yap ve geri al: BEGIN TRAN; geçersiz bir satır ekle (ör. IsBuiltIn=1 ve UserId dolu) → hata beklenir; ROLLBACK.
  sqlcmd yoksa ya da bağlanamıyorsan script'i yine yaz, durumu raporda belirt (öğrenci SSMS'te çalıştıracak).

## DOKUNMA
- Database\CreateDatabase.sql ve mevcut tablolar
- Mevcut Entity sınıfları, DAL, BLL, UI
- C:\Proje\_PLANLAMA içinde yalnızca bu dosyanın (GOREVLER\G02_efekt_tablolari.md) "WORKER RAPORU" bölümünü düzenleyebilirsin
- git commit ATMA

## Bitti sayılır
- [ ] CreateEffectTables.sql iki kez hatasız çalıştı; 4 tablo var
- [ ] CHECK kısıtları ve benzersiz indeksler çalışıyor (en az 1 negatif test, ROLLBACK ile)
- [ ] dotnet build C:\Proje\MyProject.Entities\MyProject.Entities.csproj, ardından
      powershell -NoProfile -ExecutionPolicy Bypass -File C:\Proje\check.ps1 → 0 hata, çıkış kodu 0
      (başka bir görev aynı anda derliyorsa "dosya kullanımda" hatasında biraz bekleyip tekrar dene)
- [ ] 4 entity sınıfı var, sütunlarla uyumlu

## Bitince
C:\Proje\_PLANLAMA\GOREVLER\G02_efekt_tablolari.md dosyasının en altındaki "WORKER RAPORU" bölümünü doldur:
değişen dosyalar, "Bitti sayılır" ✅/❌, sqlcmd çıktılarının özeti, derleme özeti, `git status --short`,
sorunlar/tahminler, ve öğrenciye 3–6 cümlelik "Ne öğrendik?" (çoka-çok ara tablo neden kendi PK'sına sahip,
CASCADE yolu sorunu nedir, neden ayarlar JSON tutuluyor).
```

---

## BAŞMÜHENDİS NOTLARI (worker'a gitmez)
- İncele: filtered index syntax, CHECK kısıtı, CASCADE hatası alınmadı mı, idempotency (index'ler de IF NOT EXISTS ile mi).
- G03 bu entity'lere dayanacak; özellik adları burada kesinleşiyor.
- Kullanıcı efektine projede `user/<code>` ile başvurulur (K-019); DB'de Code yalnız `<code>`, ad alanı UserId'den gelir.

---

## WORKER RAPORU
_(worker dolduracak)_

**Değişen dosyalar:**

**Bitti sayılır:**

**sqlcmd / derleme:**

**git status --short:**

**Sorunlar / tahminler:**

**Ne öğrendik?**

---

## BAŞMÜHENDİS İNCELEMESİ
_(başmühendis dolduracak)_
