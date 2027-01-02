BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102074817_MucDiemTheoNgayLoaiTru'
)
BEGIN
    ALTER TABLE [PointRateRules] ADD [CongSuatKw] decimal(6,1) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102074817_MucDiemTheoNgayLoaiTru'
)
BEGIN
    ALTER TABLE [PointRateRules] ADD [DenNgay] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102074817_MucDiemTheoNgayLoaiTru'
)
BEGIN
    ALTER TABLE [PointRateRules] ADD [TuNgay] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102074817_MucDiemTheoNgayLoaiTru'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102074817_MucDiemTheoNgayLoaiTru', N'10.0.16');
END;

COMMIT;
GO

