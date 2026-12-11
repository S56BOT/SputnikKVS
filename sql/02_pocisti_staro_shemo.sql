/* =====================================================================
   Sputnik KVS – odstrani shemo prototipa (migracija 20261211173816_Initial)
   Samo, če je bil pred 01_shema.sql zagnan stari deploy/sql/01_shema.sql
   (napaka »There is already an object named 'Locations'«).
   Zaženite v SSMS na SQLSRV\KVSSQL, nato ponovno 01_shema.sql.
   Skript se ustavi, če v bazi ni stare migracije ali so v njej dogodki.
   ===================================================================== */
USE SputnikKVS;
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.__EFMigrationsHistory') IS NULL
   OR NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261211173816_Initial')
BEGIN
    RAISERROR(N'Stare sheme ni (ni migracije 20261211173816_Initial). Ni kaj počistiti.', 16, 1);
    RETURN;
END;

IF OBJECT_ID(N'dbo.Events') IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.Events)
BEGIN
    RAISERROR(N'V tabeli Events so podatki. Skript se ne izvede.', 16, 1);
    RETURN;
END;

BEGIN TRAN;

DECLARE @sql nvarchar(max) = N'';

-- tuji ključi tabel aplikacije
SELECT @sql += N'ALTER TABLE ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name)
             + N' DROP CONSTRAINT ' + QUOTENAME(fk.name) + N';' + CHAR(10)
FROM sys.foreign_keys fk
JOIN sys.tables t ON t.object_id = fk.parent_object_id
WHERE t.schema_id = SCHEMA_ID(N'dbo')
  AND t.name IN (N'AspNetRoleClaims', N'AspNetUserClaims', N'AspNetUserLogins', N'AspNetUserRoles',
                 N'AspNetUserTokens', N'AspNetRoles', N'AspNetUsers', N'Locations', N'Events',
                 N'Participations', N'RideOffers', N'RideOfferStops', N'RideRequests',
                 N'Users', N'AuditLogs', N'__EFMigrationsHistory');

-- tabele
SELECT @sql += N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name) + N';' + CHAR(10)
FROM sys.tables t
WHERE t.schema_id = SCHEMA_ID(N'dbo')
  AND t.name IN (N'AspNetRoleClaims', N'AspNetUserClaims', N'AspNetUserLogins', N'AspNetUserRoles',
                 N'AspNetUserTokens', N'AspNetRoles', N'AspNetUsers', N'Locations', N'Events',
                 N'Participations', N'RideOffers', N'RideOfferStops', N'RideRequests',
                 N'Users', N'AuditLogs', N'__EFMigrationsHistory');

EXEC sys.sp_executesql @sql;

COMMIT;

PRINT N'Stara shema odstranjena. Zdaj ponovno zaženite 01_shema.sql.';
