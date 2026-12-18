BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216090538_ChonMayDienThoai'
)
BEGIN
    ALTER TABLE [CarWashSessions] ADD [ChonMayLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216090538_ChonMayDienThoai'
)
BEGIN
    ALTER TABLE [CarWashSessions] ADD [LenhChonMay] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216090538_ChonMayDienThoai'
)
BEGIN
    ALTER TABLE [CarWashSessions] ADD [MayDangChay] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216090538_ChonMayDienThoai'
)
BEGIN
    ALTER TABLE [CarWashSessions] ADD [MayYeuCau] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216090538_ChonMayDienThoai'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216090538_ChonMayDienThoai', N'10.0.16');
END;

COMMIT;
GO

