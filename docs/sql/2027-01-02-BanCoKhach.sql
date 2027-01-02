BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102082227_BanCoKhach'
)
BEGIN
    ALTER TABLE [PosTables] ADD [CoKhachTu] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102082227_BanCoKhach'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102082227_BanCoKhach', N'10.0.16');
END;

COMMIT;
GO

