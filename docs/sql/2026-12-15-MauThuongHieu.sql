BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214232115_MauThuongHieu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [MauThuongHieu] varchar(7) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214232115_MauThuongHieu'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214232115_MauThuongHieu', N'10.0.16');
END;

COMMIT;
GO

