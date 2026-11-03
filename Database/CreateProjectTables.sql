-- =======================================================
-- Proje Tablosu Scripti (idempotent: iki kez çalıştırılabilir)
-- Konu: "Projelerim" — kullanıcının video düzenleme projeleri (CapCut gibi: kaldığın yerden devam).
-- Proje dosyasının kendisi (.vfxproj) diskte durur; bu tablo yalnız LİSTE bilgisini tutar
-- (kimin projesi, nerede, küçük resim, süre, tuval, son açılış).
-- =======================================================

USE SecureUserManagementDB;
GO

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Projects')
BEGIN
    CREATE TABLE Projects(
        ProjectId INT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NOT NULL,
        Name NVARCHAR(100) NOT NULL,
        FilePath NVARCHAR(400) NOT NULL,         -- .vfxproj dosyasının tam yolu
        ThumbnailPath NVARCHAR(400) NULL,        -- <proje>.thumb.png
        DurationMs INT NULL,
        CanvasWidth INT NULL,
        CanvasHeight INT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Projects_CreatedAt DEFAULT SYSDATETIME(),
        UpdatedAt DATETIME2 NULL,                -- son kaydedilme
        LastOpenedAt DATETIME2 NULL,             -- son açılma
        CONSTRAINT FK_Projects_Users FOREIGN KEY(UserId) REFERENCES Users(UserId) ON DELETE CASCADE
    );
    PRINT 'Projects tablosu olusturuldu.';
END
GO

-- Aynı kullanıcı aynı dosyayı iki kez listeleyemez
IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name = 'UX_Projects_User_FilePath'
               AND object_id = OBJECT_ID('Projects'))
BEGIN
    CREATE UNIQUE INDEX UX_Projects_User_FilePath ON Projects(UserId, FilePath);
    PRINT 'UX_Projects_User_FilePath indeksi olusturuldu.';
END
GO
