BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102085247_AnhLichSuSacTaiXe'
)
BEGIN
    ALTER TABLE [DriverCharges] ADD [AnhBatDau] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102085247_AnhLichSuSacTaiXe'
)
BEGIN
    ALTER TABLE [DriverCharges] ADD [AnhMaPhien] varchar(24) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102085247_AnhLichSuSacTaiXe'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102085247_AnhLichSuSacTaiXe', N'10.0.16');
END;

COMMIT;
GO

