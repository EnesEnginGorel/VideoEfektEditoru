-- =======================================================
-- Veritabanı ve Tablo Oluşturma Scripti
-- Ders: Görsel Programlama II - Dönem Projesi
-- Konu: Rol Tabanlı Güvenli Kullanıcı Yönetim Sistemi
-- =======================================================

USE master;
GO

IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = N'SecureUserManagementDB')
BEGIN
    CREATE DATABASE SecureUserManagementDB;
    PRINT 'SecureUserManagementDB veritabani olusturuldu.';
END
GO

USE SecureUserManagementDB;
GO

-- 1. Roles Tablosu
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Roles')
BEGIN
    CREATE TABLE Roles(
        RoleId INT IDENTITY(1,1) PRIMARY KEY,
        RoleName NVARCHAR(30) NOT NULL UNIQUE
    );
    INSERT INTO Roles(RoleName) VALUES ('Admin'), ('User');
    PRINT 'Roles tablosu olusturuldu ve baslangic rolleri eklendi.';
END
GO

-- 2. Users Tablosu
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Users')
BEGIN
    CREATE TABLE Users(
        UserId INT IDENTITY(1,1) PRIMARY KEY,
        Email NVARCHAR(150) NOT NULL UNIQUE,
        FirstName NVARCHAR(60) NOT NULL,
        LastName NVARCHAR(60) NOT NULL,
        BirthDate DATE NULL,
        PasswordHash NVARCHAR(500) NOT NULL,
        PasswordSalt NVARCHAR(500) NULL,
        PasswordIterations INT NULL,
        RoleId INT NOT NULL,
        IsActive BIT NOT NULL DEFAULT 1,
        MustChangePassword BIT NOT NULL DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
        CreatedBy INT NULL,
        CONSTRAINT FK_Users_Roles FOREIGN KEY(RoleId) REFERENCES Roles(RoleId)
    );
    PRINT 'Users tablosu olusturuldu.';
END
GO

-- 3. PasswordHistories Tablosu (Son 3 Şifre Kontrolü İçin)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PasswordHistories')
BEGIN
    CREATE TABLE PasswordHistories(
        PasswordHistoryId BIGINT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NOT NULL,
        PasswordHash NVARCHAR(500) NOT NULL,
        PasswordSalt NVARCHAR(500) NULL,
        PasswordIterations INT NULL,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
        CONSTRAINT FK_PasswordHistories_Users FOREIGN KEY(UserId) REFERENCES Users(UserId) ON DELETE CASCADE
    );
    PRINT 'PasswordHistories tablosu olusturuldu.';
END
GO

-- 4. PasswordResetTokens Tablosu (Süreli ve Tek Kullanımlık Reset Token)
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'PasswordResetTokens')
BEGIN
    CREATE TABLE PasswordResetTokens(
        TokenId BIGINT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NOT NULL,
        TokenHash CHAR(64) NOT NULL,
        ExpiresAt DATETIME2 NOT NULL,
        UsedAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
        CONSTRAINT FK_ResetTokens_Users FOREIGN KEY(UserId) REFERENCES Users(UserId) ON DELETE CASCADE
    );
    PRINT 'PasswordResetTokens tablosu olusturuldu.';
END
GO

-- 5. AuditLogs Tablosu
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'AuditLogs')
BEGIN
    CREATE TABLE AuditLogs(
        AuditLogId BIGINT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NULL,
        EventType NVARCHAR(50) NOT NULL,
        Description NVARCHAR(500) NULL,
        CreatedAt DATETIME2 NOT NULL DEFAULT SYSDATETIME()
    );
    PRINT 'AuditLogs tablosu olusturuldu.';
END
GO
