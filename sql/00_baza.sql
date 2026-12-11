/* =====================================================================
   Sputnik KVS – nova baza SputnikKVS na SQLSRV\KVSSQL
   Zažene skrbnik SQL v SSMS (povezan na SQLSRV\KVSSQL). Varno za ponovni zagon.
   Datoteke baze gredo v privzete mape instance. Nato 01_shema.sql.
   ===================================================================== */
USE master;
GO
IF DB_ID(N'SputnikKVS') IS NULL
BEGIN
    CREATE DATABASE SputnikKVS;
    ALTER DATABASE SputnikKVS SET RECOVERY FULL;
    ALTER DATABASE SputnikKVS SET READ_COMMITTED_SNAPSHOT ON;
    PRINT 'Baza SputnikKVS je ustvarjena.';
END
ELSE PRINT 'Baza SputnikKVS že obstaja.';
GO
