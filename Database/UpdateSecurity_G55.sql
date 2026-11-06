-- G55 · Guvenlik uyumu (yonerge 4.2, 4.4): parola algoritma adi + giris kilidi sutunlari.
-- Idempotent: iki kez calistirmak guvenli. Calistirma: sqlcmd -S localhost -E -C -i Database\UpdateSecurity_G55.sql
USE SecureUserManagementDB;
GO

-- NULL = eski kayit = PBKDF2-HMAC-SHA256 (algoritma hic degismedi, yalniz iterasyon)
IF COL_LENGTH('Users', 'PasswordAlgorithm') IS NULL
    ALTER TABLE Users ADD PasswordAlgorithm NVARCHAR(40) NULL;
GO
IF COL_LENGTH('PasswordHistories', 'PasswordAlgorithm') IS NULL
    ALTER TABLE PasswordHistories ADD PasswordAlgorithm NVARCHAR(40) NULL;
GO

-- Basarisiz giris sayaci ve kilit bitis zamani (zaman hep SYSDATETIME(), istemci saati degil)
IF COL_LENGTH('Users', 'FailedLoginCount') IS NULL
    ALTER TABLE Users ADD FailedLoginCount INT NOT NULL CONSTRAINT DF_Users_FailedLoginCount DEFAULT 0;
GO
IF COL_LENGTH('Users', 'LockoutEndAt') IS NULL
    ALTER TABLE Users ADD LockoutEndAt DATETIME2 NULL;
GO

-- Sifirlama talebi sayimi (CreatedAt uzerinden) icin indeks
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_PasswordResetTokens_User_CreatedAt' AND object_id = OBJECT_ID('PasswordResetTokens'))
    CREATE INDEX IX_PasswordResetTokens_User_CreatedAt ON PasswordResetTokens(UserId, CreatedAt);
GO
