BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE TABLE [PosOrders] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [SoHoaDon] varchar(20) NOT NULL,
        [Nguon] int NOT NULL,
        [ViTri] nvarchar(50) NULL,
        [TrangThai] int NOT NULL,
        [TongTien] decimal(14,0) NOT NULL,
        [SoDiemTru] int NOT NULL,
        [TienTruBangDiem] decimal(14,0) NOT NULL,
        [TienMat] decimal(14,0) NOT NULL,
        [ChuyenKhoan] decimal(14,0) NOT NULL,
        [SoDiemCong] int NOT NULL,
        [CustomerId] int NULL,
        [SoDienThoai] varchar(15) NULL,
        [GhiChu] nvarchar(300) NULL,
        [TaoLuc] datetime2 NOT NULL,
        [ThanhToanLuc] datetime2 NULL,
        [NguoiThu] nvarchar(150) NULL,
        [LyDoHuy] nvarchar(300) NULL,
        CONSTRAINT [PK_PosOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosOrders_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE TABLE [PosProducts] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NULL,
        [Ten] nvarchar(120) NOT NULL,
        [Nhom] nvarchar(50) NULL,
        [Gia] decimal(14,0) NOT NULL,
        [ThuTu] int NOT NULL,
        [DangBan] bit NOT NULL,
        [NgayTao] datetime2 NOT NULL,
        CONSTRAINT [PK_PosProducts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosProducts_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE TABLE [PosSettings] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [GiaTriMotDiemVnd] int NOT NULL,
        [TichDiemMoiVnd] int NOT NULL,
        [ChoGoiMonTaiXe] bit NOT NULL,
        CONSTRAINT [PK_PosSettings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE TABLE [PosOrderLines] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [OrderId] bigint NOT NULL,
        [ProductId] int NULL,
        [TenMon] nvarchar(120) NOT NULL,
        [DonGia] decimal(14,0) NOT NULL,
        [SoLuong] int NOT NULL,
        CONSTRAINT [PK_PosOrderLines] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosOrderLines_PosOrders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [PosOrders] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE INDEX [IX_PosOrderLines_OrderId] ON [PosOrderLines] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosOrders_SoHoaDon] ON [PosOrders] ([SoHoaDon]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE INDEX [IX_PosOrders_StationId] ON [PosOrders] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE INDEX [IX_PosOrders_TenantId_StationId_TrangThai_TaoLuc] ON [PosOrders] ([TenantId], [StationId], [TrangThai], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE INDEX [IX_PosProducts_StationId] ON [PosProducts] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE INDEX [IX_PosProducts_TenantId_DangBan_ThuTu] ON [PosProducts] ([TenantId], [DangBan], [ThuTu]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosSettings_TenantId] ON [PosSettings] ([TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213234255_BanHang'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213234255_BanHang', N'10.0.16');
END;

COMMIT;
GO

