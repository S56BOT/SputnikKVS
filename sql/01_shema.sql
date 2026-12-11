/* =====================================================================
   Sputnik KVS – shema baze SputnikKVS in pravice za KVS\LORA$
   SQL Server 2016+. Predpogoj: 00_baza.sql.
   Zažene skrbnik SQL v SSMS na SQLSRV\KVSSQL. Skripto je mogoče pognati večkrat
   (EF migracije, izvede samo tiste, ki še niso v __EFMigrationsHistory).
   Ponovno generiranje: dotnet ef migrations script --idempotent
   ===================================================================== */
USE SputnikKVS;
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- Zaščita: shema prototipa (ASP.NET Identity) ni združljiva. Najprej 02_pocisti_staro_shemo.sql.
DECLARE @prototip int = 0;
IF OBJECT_ID(N'dbo.AspNetUsers') IS NOT NULL SET @prototip = 1;
IF @prototip = 1
BEGIN
    RAISERROR(N'V bazi je shema prototipa (20261211173816_Initial). Zaženite 02_pocisti_staro_shemo.sql, nato ponovno to skripto.', 16, 1);
    SET NOEXEC ON;
END;
GO

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [Timestamp] datetime2 NOT NULL,
        [UserName] nvarchar(256) NOT NULL,
        [Action] nvarchar(100) NOT NULL,
        [Entity] nvarchar(100) NOT NULL,
        [EntityId] nvarchar(100) NULL,
        [EventId] int NULL,
        [OldValue] nvarchar(max) NULL,
        [NewValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [Locations] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        CONSTRAINT [PK_Locations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] nvarchar(256) NOT NULL,
        [FullName] nvarchar(200) NOT NULL,
        [Email] nvarchar(256) NULL,
        [PhoneNumber] nvarchar(50) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [LastLoginAt] datetime2 NULL,
        [PravnoPotrjeno] nvarchar(20) NULL,
        [PravnoPotrjenoAt] datetime2 NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [Events] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Description] nvarchar(4000) NULL,
        [LocationId] int NOT NULL,
        [StartTime] datetime2 NOT NULL,
        [EndTime] datetime2 NOT NULL,
        [RegistrationDeadline] datetime2 NULL,
        [TimeToleranceMinutes] int NOT NULL,
        CONSTRAINT [PK_Events] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Events_Locations_LocationId] FOREIGN KEY ([LocationId]) REFERENCES [Locations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [Participations] (
        [Id] int NOT NULL IDENTITY,
        [EventId] int NOT NULL,
        [UserId] nvarchar(256) NOT NULL,
        [OutboundMode] int NOT NULL,
        [ReturnMode] int NOT NULL,
        CONSTRAINT [PK_Participations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Participations_Events_EventId] FOREIGN KEY ([EventId]) REFERENCES [Events] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Participations_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [RideOffers] (
        [Id] int NOT NULL IDENTITY,
        [EventId] int NOT NULL,
        [Leg] int NOT NULL,
        [DriverUserId] nvarchar(256) NULL,
        [ExternalName] nvarchar(200) NULL,
        [ExternalContact] nvarchar(100) NULL,
        [Seats] int NOT NULL,
        [Departure] datetime2 NOT NULL,
        [Notes] nvarchar(1000) NULL,
        CONSTRAINT [PK_RideOffers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RideOffers_Events_EventId] FOREIGN KEY ([EventId]) REFERENCES [Events] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_RideOffers_Users_DriverUserId] FOREIGN KEY ([DriverUserId]) REFERENCES [Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [RideOfferStops] (
        [Id] int NOT NULL IDENTITY,
        [RideOfferId] int NOT NULL,
        [Order] int NOT NULL,
        [LocationId] int NOT NULL,
        CONSTRAINT [PK_RideOfferStops] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RideOfferStops_Locations_LocationId] FOREIGN KEY ([LocationId]) REFERENCES [Locations] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RideOfferStops_RideOffers_RideOfferId] FOREIGN KEY ([RideOfferId]) REFERENCES [RideOffers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE TABLE [RideRequests] (
        [Id] int NOT NULL IDENTITY,
        [EventId] int NOT NULL,
        [Leg] int NOT NULL,
        [UserId] nvarchar(256) NOT NULL,
        [FromLocationId] int NOT NULL,
        [ToLocationId] int NOT NULL,
        [PreferredTime] datetime2 NULL,
        [Notes] nvarchar(1000) NULL,
        [AssignedOfferId] int NULL,
        [AssignmentLocked] bit NOT NULL,
        CONSTRAINT [PK_RideRequests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RideRequests_Events_EventId] FOREIGN KEY ([EventId]) REFERENCES [Events] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_RideRequests_Locations_FromLocationId] FOREIGN KEY ([FromLocationId]) REFERENCES [Locations] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RideRequests_Locations_ToLocationId] FOREIGN KEY ([ToLocationId]) REFERENCES [Locations] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RideRequests_RideOffers_AssignedOfferId] FOREIGN KEY ([AssignedOfferId]) REFERENCES [RideOffers] ([Id]),
        CONSTRAINT [FK_RideRequests_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EventId] ON [AuditLogs] ([EventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_Timestamp] ON [AuditLogs] ([Timestamp]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_Events_LocationId] ON [Events] ([LocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Locations_Name] ON [Locations] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Participations_EventId_UserId] ON [Participations] ([EventId], [UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_Participations_UserId] ON [Participations] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideOffers_DriverUserId] ON [RideOffers] ([DriverUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideOffers_EventId] ON [RideOffers] ([EventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideOfferStops_LocationId] ON [RideOfferStops] ([LocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideOfferStops_RideOfferId] ON [RideOfferStops] ([RideOfferId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideRequests_AssignedOfferId] ON [RideRequests] ([AssignedOfferId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RideRequests_EventId_Leg_UserId] ON [RideRequests] ([EventId], [Leg], [UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideRequests_FromLocationId] ON [RideRequests] ([FromLocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideRequests_ToLocationId] ON [RideRequests] ([ToLocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    CREATE INDEX [IX_RideRequests_UserId] ON [RideRequests] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211204917_Initial'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211204917_Initial', N'10.0.16');
END;

COMMIT;
GO

/* ---------- Pravice za aplikacijo (app pool na lora = račun računalnika KVS\LORA$) ---------- */
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'KVS\LORA$')
    CREATE LOGIN [KVS\LORA$] FROM WINDOWS;
GO
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'KVS\LORA$')
    CREATE USER [KVS\LORA$] FOR LOGIN [KVS\LORA$];
GO
-- Aplikacija bere in piše v shemi dbo; DDL pravic nima (shemo spreminja samo ta skripta).
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO [KVS\LORA$];
-- Dnevnik sprememb je samo za dodajanje.
DENY UPDATE, DELETE ON dbo.AuditLogs TO [KVS\LORA$];
GO
IF OBJECT_ID(N'dbo.AuditLogs') IS NOT NULL
    PRINT 'Shema SputnikKVS in pravice za KVS\LORA$ so pripravljene.';
ELSE
    RAISERROR(N'Shema NI pripravljena (ni tabele AuditLogs). Preverite napake zgoraj.', 16, 1);
GO
SET NOEXEC OFF;
