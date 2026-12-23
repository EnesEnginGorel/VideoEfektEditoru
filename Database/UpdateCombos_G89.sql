-- G89 · Kombo icerigi: Packs tablosuna yalniz EKLEYICI bir sutun. Var olan satirlar ve PackItems degismez, veri donusturulmez.
-- Idempotent: iki kez calistirmak guvenli. Calistirma: sqlcmd -S localhost -E -C -i Database\UpdateCombos_G89.sql
USE SecureUserManagementDB;
GO

-- NULL = eski tur kombo (icerigi PackItems satirlarinda). Dolu = zaman cizgisinden kaydedilen kombo (efekt + yazi + ses efekti, tek JSON belge;
-- bicim: docs\PAKET_BICIMI.md "content").
IF COL_LENGTH('Packs', 'ContentJson') IS NULL
BEGIN
    ALTER TABLE Packs ADD ContentJson NVARCHAR(MAX) NULL;
    PRINT 'Packs.ContentJson sutunu eklendi.';
END
GO
