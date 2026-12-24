BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214045928_AnhMon'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [AnhTep] varchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214045928_AnhMon'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [MoTa] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214045928_AnhMon'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [NoiBat] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214045928_AnhMon'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214045928_AnhMon', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214052259_LogoQuan'
)
BEGIN
    ALTER TABLE [PosShops] ADD [GioMoCua] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214052259_LogoQuan'
)
BEGIN
    ALTER TABLE [PosShops] ADD [LogoTep] varchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214052259_LogoQuan'
)
BEGIN
    ALTER TABLE [PosShops] ADD [MoTa] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214052259_LogoQuan'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [LogoTep] varchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214052259_LogoQuan'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214052259_LogoQuan', N'10.0.16');
END;

COMMIT;
GO

