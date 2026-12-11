/* =====================================================================
   Sputnik KVS – dostop aplikacije do baze
   Aplikacijski bazen IIS (ApplicationPoolIdentity) se na oddaljen SQL Server
   prijavi kot računalniški račun spletnega strežnika: DOMENA\STREZNIK$
   ➜ PRED ZAGONOM zamenjaj vrednost @racun spodaj (z znakom $ na koncu).
   Če IIS teče na istem strežniku kot SQL, uporabi N'IIS APPPOOL\SputnikKVS'.
   Varno za ponovni zagon.
   ===================================================================== */
DECLARE @racun sysname = N'DOMENA\STREZNIK$';   -- <== ZAMENJAJ

DECLARE @sql nvarchar(max);
IF SUSER_ID(@racun) IS NULL
BEGIN
    SET @sql = N'CREATE LOGIN ' + QUOTENAME(@racun) + N' FROM WINDOWS WITH DEFAULT_DATABASE = [SputnikKVS];';
    EXEC (@sql);
    PRINT 'Login ustvarjen: ' + @racun;
END

SET @sql = N'USE [SputnikKVS];
IF USER_ID(' + QUOTENAME(@racun, '''') + N') IS NULL
    CREATE USER ' + QUOTENAME(@racun) + N' FOR LOGIN ' + QUOTENAME(@racun) + N';
ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@racun) + N';
ALTER ROLE db_datawriter ADD MEMBER ' + QUOTENAME(@racun) + N';';
EXEC (@sql);
PRINT 'Pravice branja in pisanja dodeljene: ' + @racun;
GO
