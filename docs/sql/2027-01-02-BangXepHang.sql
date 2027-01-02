BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102081230_BangXepHang'
)
BEGIN
    ALTER TABLE [Tenants] ADD [BangXepHang] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102081230_BangXepHang'
)
BEGIN
    ALTER TABLE [Tenants] ADD [GiaiThuongXepHang] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102081230_BangXepHang'
)
BEGIN
    ALTER TABLE [Customers] ADD [AnXepHang] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102081230_BangXepHang'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102081230_BangXepHang', N'10.0.16');
END;

COMMIT;
GO

