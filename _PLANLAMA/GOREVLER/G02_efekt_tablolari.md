# G02 · Efekt tabloları (SQL) + Entities

| Alan | Değer |
|---|---|
| Dalga | 1 (bağımsız) |
| Bağımlılık | — |
| Boyut | küçük |
| Durum | ✅ onaylandı |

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
**Değişen dosyalar (hepsi yeni):**
- `Database\CreateEffectTables.sql`
- `MyProject.Entities\EffectDefinition.cs`, `EffectPreset.cs`, `Pack.cs`, `PackItem.cs`

**Bitti sayılır:**
- ✅ CreateEffectTables.sql iki kez hatasız çalıştı; 4 tablo var
- ✅ CHECK kısıtları ve benzersiz indeksler çalışıyor (12 negatif/pozitif test, hepsi ROLLBACK ile)
- ✅ `dotnet build MyProject.Entities.csproj` 0 uyarı 0 hata; `check.ps1` çıkış kodu 0 ("TÜM KONTROLLER GEÇTİ", 1 sandbox: VideoSandbox)
- ✅ 4 entity sınıfı var, sütunlarla uyumlu

**sqlcmd / derleme:**
- 1. çalıştırma: 4 tablo + `UX_EffectDefinitions_User_Code` + `IX_PackItems_PackId` oluştu. 2. çalıştırma: hiçbir çıktı/hata yok (idempotent). `sys.tables`: AuditLogs, EffectDefinitions, EffectPresets, PackItems, Packs, PasswordHistories, PasswordResetTokens, Roles, Users.
- Kısıt testleri (BEGIN TRAN … ROLLBACK, test betiği scratchpad'de, projede değil). Hata beklenen ve alınanlar: IsBuiltIn=1 + UserId dolu (`CK_EffectDefinitions_Owner`); Code `Shake2` (büyük harf — `COLLATE` sayesinde yakalandı); Code `şok`; Code `1abc`; aynı (UserId, Code); ikinci yerleşik `shake` (NULL,'shake'); aynı preset adı; OffsetMs<0; Intensity>4; Mix>1; PackItems'ın başvurduğu preset'i silmek (NO ACTION). Başarı beklenen ve alınanlar: kullanıcı `shake` + yerleşik `shake` (NULL) birlikte; aynı preset bir pakette 2 kez; pack silindikten sonra kullanıcı silinince efekt/preset kaskadla gitti. ROLLBACK sonrası tüm tablolar 0 satır, test kullanıcısı kalmadı.
- Derleme: Entities 0 uyarı/0 hata. `check.ps1`: çıkış 0, yalnızca VideoSandbox çalıştı (74 kontrol geçti).

**git status --short:**
```
 M MyProject.BLL/UserService.cs
 M MyProject.UI/LoginForm.Designer.cs
 M MyProject.UI/LoginForm.cs
 M MyProject.UI/MyProject.UI.csproj
 M MyProject.sln
 M MyProject.slnx
 M _PLANLAMA/GOREVLER/G01_kayit_formu.md
 M _PLANLAMA/GOREVLER/G04_video_katmani.md
?? Database/CreateEffectTables.sql
?? MyProject.Entities/EffectDefinition.cs
?? MyProject.Entities/EffectPreset.cs
?? MyProject.Entities/Pack.cs
?? MyProject.Entities/PackItem.cs
?? MyProject.UI/RegisterForm.Designer.cs
?? MyProject.UI/RegisterForm.cs
?? MyProject.Video/
?? tools/
```
(G01/G04 ile ilgili diğer satırlar başka görevlerin çıktısı; bu görev yalnız `Database/CreateEffectTables.sql` ve 4 `MyProject.Entities/*.cs` ekledi.)

**Sorunlar / tahminler:**
- Sorun yok. Tüm kısıt/indekslere açık isim verildi (DEFAULT'lar dahil: `DF_...`), böylece ileride ALTER/DROP kolay.
- `EffectPreset.EffectDefinitionId` ve `PackItem.EffectPresetId` FK'leri NO ACTION: efekt/preset silmeden önce bağlı preset/pack öğelerinin kontrolü BLL'ye ait. Test: pack silinip sonra user silinince zincir sorunsuz çalıştı; ama doğrudan `DELETE Users` iken kullanıcının presetini kullanan başka bir kullanıcının paketi varsa (public paylaşım gelirse) engellenir — G03/BLL'de dikkate alınmalı.
- sqlcmd ile `şok` gibi UTF-8 literal test ederken `-f 65001` gerekti (yalnız test için).

**Ne öğrendik?**
- Çoka-çok ilişkide ara tablo (PackItems) neden kendi PK'sına sahip: aynı preset aynı pakette farklı zamanlarda (shake@0ms, shake@250ms) birden çok kez geçebiliyor; (PackId, EffectPresetId) birleşik anahtarı bunu yasaklardı. Ayrıca her öğenin kendi Offset/Intensity/Mix/Seed alanı var, yani ilişkinin kendisi veri taşıyor.
- CASCADE yolu sorunu: SQL Server, bir satıra birden fazla yoldan cascade silme ulaşabiliyorsa (Users→EffectPresets ve Users→EffectDefinitions→EffectPresets) tabloyu oluşturmayı reddeder, çünkü döngü/çift silme belirsizliği olur. Çözüm: bir ucu NO ACTION bırakıp silme sırasını BLL'de yönetmek.
- Ayarlar neden JSON: her efektin parametreleri farklı (shake'te amplitude, flash'ta renk); her biri için sütun açsak şema her yeni efektte değişirdi. JSON tek sütunda esnek kalır, `schemaVersion` ile sürümlenir, ayrıca yapay zekâ ve insanlar aynı metin biçimini okuyup yazabilir.
- Turkish_CI_AS harmanlamasında `LIKE '[a-z]%'` büyük harf ve "ş" gibi harfleri de geçirir; kodun gerçekten sadece küçük ASCII olması için `COLLATE Latin1_General_BIN` gerekir.

---

## BAŞMÜHENDİS İNCELEMESİ
**2026-10-22 · Karar: ✅ ONAY**

İncelenen: `Database/CreateEffectTables.sql`, 4 entity, DB'de tablo/kısıt listesi.
- ✅ İdempotent (tablolar ve indeksler `IF NOT EXISTS`), tüm kısıt ve varsayılanlar adlı (`DF_`, `CK_`, `FK_`, `UQ_`).
- ✅ K-019: `Code NOT NULL`, `UX (UserId, Code)`, `DescriptorJson` önbellek, BIN harmanlamalı kod kısıtı — `Shake2` ve `şok` gerçekten reddedildi.
- ✅ CASCADE yolu açıklaması script'te; NO ACTION olan FK'ler için silme sırası G03'te BLL'de yönetilecek.
- ✅ 12 kısıt testi ROLLBACK ile; DB'de iz bırakılmamış. Entity'ler sütunlarla uyumlu.
- G03 için not: başka kullanıcının paketinin kullandığı preset (galeri gelince) kullanıcı silmeyi engeller — BLL'de ele alınacak.
