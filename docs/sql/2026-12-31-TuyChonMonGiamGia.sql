BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosShops] ADD [GiamGiaToiDa] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [GiamGiaToiDa] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [GiamGia] decimal(14,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [GiamPhanTram] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [GiamSoTien] decimal(14,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [KhuyenMaiId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [LyDoGiam] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [PhuThu] decimal(14,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [TenPhuThu] nvarchar(80) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrderLines] ADD [GhiChu] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    ALTER TABLE [PosOrderLines] ADD [TuyChon] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE TABLE [PosOptionGroups] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NULL,
        [Ten] nvarchar(60) NOT NULL,
        [ChonNhieu] bit NOT NULL,
        [BatBuoc] bit NOT NULL,
        [ThuTu] int NOT NULL,
        CONSTRAINT [PK_PosOptionGroups] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosOptionGroups_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE TABLE [PosPromotions] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NULL,
        [StationId] int NULL,
        [Ten] nvarchar(80) NOT NULL,
        [LaPhuThu] bit NOT NULL,
        [Ma] varchar(20) NULL,
        [PhanTram] int NULL,
        [SoTien] decimal(14,0) NULL,
        [ToiDa] decimal(14,0) NULL,
        [DonToiThieu] decimal(14,0) NOT NULL,
        [TuNgay] datetime2 NULL,
        [DenNgay] datetime2 NULL,
        [TuPhut] int NULL,
        [DenPhut] int NULL,
        [Thu] int NOT NULL,
        [SoLuot] int NULL,
        [DangBat] bit NOT NULL,
        [NgayTao] datetime2 NOT NULL,
        CONSTRAINT [PK_PosPromotions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosPromotions_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PosPromotions_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE TABLE [PosOptions] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [GroupId] int NOT NULL,
        [Ten] nvarchar(60) NOT NULL,
        [GiaThem] decimal(14,0) NOT NULL,
        [ThuTu] int NOT NULL,
        [DangBan] bit NOT NULL,
        CONSTRAINT [PK_PosOptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosOptions_PosOptionGroups_GroupId] FOREIGN KEY ([GroupId]) REFERENCES [PosOptionGroups] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE TABLE [PosProductOptions] (
        [ProductId] int NOT NULL,
        [GroupId] int NOT NULL,
        [TenantId] int NOT NULL,
        CONSTRAINT [PK_PosProductOptions] PRIMARY KEY ([ProductId], [GroupId]),
        CONSTRAINT [FK_PosProductOptions_PosOptionGroups_GroupId] FOREIGN KEY ([GroupId]) REFERENCES [PosOptionGroups] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_PosProductOptions_PosProducts_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [PosProducts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_PosOrders_KhuyenMaiId] ON [PosOrders] ([KhuyenMaiId]) WHERE [KhuyenMaiId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosOptionGroups_ShopId] ON [PosOptionGroups] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosOptionGroups_TenantId_ShopId] ON [PosOptionGroups] ([TenantId], [ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosOptions_GroupId] ON [PosOptions] ([GroupId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosProductOptions_GroupId] ON [PosProductOptions] ([GroupId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosPromotions_ShopId] ON [PosPromotions] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosPromotions_StationId] ON [PosPromotions] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    CREATE INDEX [IX_PosPromotions_TenantId_ShopId_DangBat] ON [PosPromotions] ([TenantId], [ShopId], [DangBat]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231014225_TuyChonMonGiamGia'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231014225_TuyChonMonGiamGia', N'10.0.16');
END;

COMMIT;
GO

