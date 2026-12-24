BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [ShopId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [ShopId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE TABLE [PosShops] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [Ten] nvarchar(120) NOT NULL,
        [Loai] int NOT NULL,
        [LaCuaChuTram] bit NOT NULL,
        [ChuQuan] nvarchar(150) NULL,
        [SoDienThoai] varchar(15) NULL,
        [TichDiemMoiVnd] int NULL,
        [NhanGoiMonTaiXe] bit NOT NULL,
        [DangHoatDong] bit NOT NULL,
        [NgayTao] datetime2 NOT NULL,
        CONSTRAINT [PK_PosShops] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosShops_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE TABLE [PosShopStaffs] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [LaQuanLy] bit NOT NULL,
        CONSTRAINT [PK_PosShopStaffs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosShopStaffs_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE INDEX [IX_PosProducts_ShopId] ON [PosProducts] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE INDEX [IX_PosOrders_ShopId] ON [PosOrders] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE INDEX [IX_PosOrders_TenantId_ShopId_TrangThai_ThanhToanLuc] ON [PosOrders] ([TenantId], [ShopId], [TrangThai], [ThanhToanLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE INDEX [IX_PosShops_StationId] ON [PosShops] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE INDEX [IX_PosShops_TenantId_StationId] ON [PosShops] ([TenantId], [StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosShopStaffs_ShopId_UserId] ON [PosShopStaffs] ([ShopId], [UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    CREATE INDEX [IX_PosShopStaffs_UserId] ON [PosShopStaffs] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    ALTER TABLE [PosOrders] ADD CONSTRAINT [FK_PosOrders_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    ALTER TABLE [PosProducts] ADD CONSTRAINT [FK_PosProducts_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214030107_QuanTaiTram'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214030107_QuanTaiTram', N'10.0.16');
END;

COMMIT;
GO

