BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    ALTER TABLE [Rewards] ADD [QuanId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    ALTER TABLE [Rewards] ADD [TraQuanVnd] decimal(14,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    ALTER TABLE [PosShops] ADD [NhanTraBangDiem] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    ALTER TABLE [PosShops] ADD [TraDiemToiDaPhanTram] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    CREATE TABLE [PosShopPayouts] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NOT NULL,
        [Thang] datetime2 NOT NULL,
        [SoDon] int NOT NULL,
        [DoanhThu] decimal(14,0) NOT NULL,
        [DiemTru] int NOT NULL,
        [TienTruBangDiem] decimal(14,0) NOT NULL,
        [DiemCong] int NOT NULL,
        [TienDiemCong] decimal(14,0) NOT NULL,
        [SoQua] int NOT NULL,
        [TienQua] decimal(14,0) NOT NULL,
        [GiaTriMotDiemVnd] int NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [CashEntryId] bigint NULL,
        [GhiChu] nvarchar(300) NULL,
        [NguoiChot] nvarchar(150) NULL,
        [ChotLuc] datetime2 NOT NULL,
        CONSTRAINT [PK_PosShopPayouts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosShopPayouts_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    CREATE INDEX [IX_Rewards_QuanId] ON [Rewards] ([QuanId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosShopPayouts_ShopId_Thang] ON [PosShopPayouts] ([ShopId], [Thang]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    CREATE INDEX [IX_PosShopPayouts_TenantId_Thang] ON [PosShopPayouts] ([TenantId], [Thang]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214031900_QuanDiemQua'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214031900_QuanDiemQua', N'10.0.16');
END;

COMMIT;
GO

