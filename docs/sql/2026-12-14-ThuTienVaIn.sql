BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [BankAccountName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [BankAccountNo] varchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [BankBin] varchar(6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [ChanHoaDon] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [InPhieuBep] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [KhoGiayMm] int NOT NULL DEFAULT 80;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosShops] ADD [TuInHoaDon] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [BankAccountName] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [BankAccountNo] varchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [BankBin] varchar(6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [ChanHoaDon] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [InPhieuBep] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [KhoGiayMm] int NOT NULL DEFAULT 80;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [TuInHoaDon] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [DaInBepLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214034129_ThuTienVaIn'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214034129_ThuTienVaIn', N'10.0.16');
END;

COMMIT;
GO

