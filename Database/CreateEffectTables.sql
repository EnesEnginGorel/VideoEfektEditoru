-- =======================================================
-- Efekt Tabloları Scripti (idempotent: iki kez çalıştırılabilir)
-- Konu: Matematiksel video efektleri, presetler ve paketler
--
-- NOT (silme zinciri): SQL Server, bir tabloya birden çok CASCADE yolu olmasına izin vermez.
-- Users → EffectPresets ve Users → EffectDefinitions → EffectPresets iki ayrı yol olurdu;
-- aynı şekilde Users → Packs → PackItems ile Users → EffectPresets → PackItems.
-- Bu yüzden EffectPresets.EffectDefinitionId ve PackItems.EffectPresetId NO ACTION bırakıldı;
-- bir efekt/preset silinirken bağlı kayıtların silinmesini BLL yönetir.
-- =======================================================

USE SecureUserManagementDB;
GO

-- 1. EffectDefinitions Tablosu (bir efekt = tek SkSL dosyası; UserId NULL = yerleşik efekt)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'EffectDefinitions')
BEGIN
    CREATE TABLE EffectDefinitions(
        EffectDefinitionId INT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NULL,
        Code NVARCHAR(60) NOT NULL,              -- efektin kalıcı anahtarı ("shake")
        Name NVARCHAR(100) NOT NULL,
        Category NVARCHAR(40) NOT NULL CONSTRAINT DF_EffectDefinitions_Category DEFAULT 'Genel',
        Description NVARCHAR(500) NULL,
        SkslCode NVARCHAR(MAX) NOT NULL,         -- efekt dosyasının tamamı (ASIL KAYNAK)
        DescriptorJson NVARCHAR(MAX) NULL,       -- SkslCode'dan türetilmiş önbellek (BLL yeniden üretir)
        IsBuiltIn BIT NOT NULL CONSTRAINT DF_EffectDefinitions_IsBuiltIn DEFAULT 0,
        IsPublic BIT NOT NULL CONSTRAINT DF_EffectDefinitions_IsPublic DEFAULT 0,
        SourceUrl NVARCHAR(400) NULL,            -- dış kaynaktan alınan efektin kaynağı
        License NVARCHAR(60) NULL,               -- ör. "MIT", "CC BY-NC-SA 3.0"
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_EffectDefinitions_CreatedAt DEFAULT SYSDATETIME(),
        UpdatedAt DATETIME2 NULL,
        CONSTRAINT FK_EffectDefinitions_Users FOREIGN KEY(UserId) REFERENCES Users(UserId) ON DELETE CASCADE,
        -- Küçük harfle başlar; yalnız a-z, 0-9, _ (BIN harmanlama şart: sunucu Turkish_CI_AS, harf duyarsız)
        CONSTRAINT CK_EffectDefinitions_Code CHECK (
            Code COLLATE Latin1_General_BIN LIKE '[a-z]%'
            AND Code COLLATE Latin1_General_BIN NOT LIKE '%[^a-z0-9_]%'),
        -- Yerleşik efektin sahibi olmaz, kullanıcı efektinin sahibi olur
        CONSTRAINT CK_EffectDefinitions_Owner CHECK (
            (IsBuiltIn = 1 AND UserId IS NULL) OR (IsBuiltIn = 0 AND UserId IS NOT NULL))
    );
    PRINT 'EffectDefinitions tablosu olusturuldu.';
END
GO

-- Benzersiz kod: SQL Server benzersiz indekste NULL'ları eşit sayar → yerleşiklerde (NULL,'shake') bir kez olabilir
IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'UX_EffectDefinitions_User_Code'
               AND object_id = OBJECT_ID('EffectDefinitions'))
BEGIN
    CREATE UNIQUE INDEX UX_EffectDefinitions_User_Code ON EffectDefinitions(UserId, Code);
    PRINT 'UX_EffectDefinitions_User_Code indeksi olusturuldu.';
END
GO

-- 2. EffectPresets Tablosu (kullanıcının bir efekti ayarlayıp isim vererek kaydettiği hali)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'EffectPresets')
BEGIN
    CREATE TABLE EffectPresets(
        EffectPresetId INT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NOT NULL,
        EffectDefinitionId INT NOT NULL,
        Name NVARCHAR(100) NOT NULL,
        ParamValuesJson NVARCHAR(MAX) NOT NULL,  -- {"schemaVersion":1,"params":{...},"envelope":{...}}
        IsPublic BIT NOT NULL CONSTRAINT DF_EffectPresets_IsPublic DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_EffectPresets_CreatedAt DEFAULT SYSDATETIME(),
        UpdatedAt DATETIME2 NULL,
        CONSTRAINT FK_EffectPresets_Users FOREIGN KEY(UserId) REFERENCES Users(UserId) ON DELETE CASCADE,
        -- NO ACTION: ikinci CASCADE yolu olurdu (yukarıdaki nota bak)
        CONSTRAINT FK_EffectPresets_EffectDefinitions FOREIGN KEY(EffectDefinitionId) REFERENCES EffectDefinitions(EffectDefinitionId),
        CONSTRAINT UQ_EffectPresets_User_Name UNIQUE(UserId, Name)
    );
    PRINT 'EffectPresets tablosu olusturuldu.';
END
GO

-- 3. Packs Tablosu (birden çok presetin zamanlamasıyla birlikte paketi)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Packs')
BEGIN
    CREATE TABLE Packs(
        PackId INT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NOT NULL,
        Name NVARCHAR(100) NOT NULL,
        Description NVARCHAR(500) NULL,
        IsPublic BIT NOT NULL CONSTRAINT DF_Packs_IsPublic DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Packs_CreatedAt DEFAULT SYSDATETIME(),
        UpdatedAt DATETIME2 NULL,
        CONSTRAINT FK_Packs_Users FOREIGN KEY(UserId) REFERENCES Users(UserId) ON DELETE CASCADE,
        CONSTRAINT UQ_Packs_User_Name UNIQUE(UserId, Name)
    );
    PRINT 'Packs tablosu olusturuldu.';
END
GO

-- 4. PackItems Tablosu (paketin içindeki öğe; aynı preset birden çok kez olabilir → kendi PK'sı var)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PackItems')
BEGIN
    CREATE TABLE PackItems(
        PackItemId INT IDENTITY(1,1) PRIMARY KEY,
        PackId INT NOT NULL,
        EffectPresetId INT NOT NULL,
        OffsetMs INT NOT NULL CONSTRAINT DF_PackItems_OffsetMs DEFAULT 0,
        SortOrder INT NOT NULL CONSTRAINT DF_PackItems_SortOrder DEFAULT 0,
        Intensity FLOAT NOT NULL CONSTRAINT DF_PackItems_Intensity DEFAULT 1,
        Mix FLOAT NOT NULL CONSTRAINT DF_PackItems_Mix DEFAULT 1,       -- efektin opaklığı (kuru/ıslak karışım)
        Seed INT NOT NULL CONSTRAINT DF_PackItems_Seed DEFAULT 0,       -- rastgelelik tohumu (aynı tohum = aynı desen)
        CONSTRAINT FK_PackItems_Packs FOREIGN KEY(PackId) REFERENCES Packs(PackId) ON DELETE CASCADE,
        -- NO ACTION: ikinci CASCADE yolu olurdu (yukarıdaki nota bak)
        CONSTRAINT FK_PackItems_EffectPresets FOREIGN KEY(EffectPresetId) REFERENCES EffectPresets(EffectPresetId),
        CONSTRAINT CK_PackItems_OffsetMs CHECK (OffsetMs >= 0),
        CONSTRAINT CK_PackItems_Intensity CHECK (Intensity >= 0 AND Intensity <= 4),
        CONSTRAINT CK_PackItems_Mix CHECK (Mix >= 0 AND Mix <= 1)
    );
    PRINT 'PackItems tablosu olusturuldu.';
END
GO

IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'IX_PackItems_PackId'
               AND object_id = OBJECT_ID('PackItems'))
BEGIN
    CREATE INDEX IX_PackItems_PackId ON PackItems(PackId, SortOrder);
    PRINT 'IX_PackItems_PackId indeksi olusturuldu.';
END
GO
