BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosShops] ADD [SePayKhoaHash] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosShops] ADD [SePayKhoaLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosShops] ADD [SePayTinCuoiLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [SePayKhoaHash] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [SePayKhoaLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosSettings] ADD [SePayTinCuoiLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [ThueSuat] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE TABLE [PosBankPayments] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NULL,
        [MaGiaoDich] nvarchar(100) NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [NoiDung] nvarchar(500) NULL,
        [ThoiGianGiaoDich] datetime2 NOT NULL,
        [NhanLuc] datetime2 NOT NULL,
        [OrderId] bigint NULL,
        [KetQua] int NOT NULL,
        [GhiChu] nvarchar(300) NULL,
        [XuLyLuc] datetime2 NULL,
        [NguoiXuLy] nvarchar(150) NULL,
        CONSTRAINT [PK_PosBankPayments] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE TABLE [PosEInvoiceConfigs] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NULL,
        [DangBat] bit NOT NULL,
        [ChayThu] bit NOT NULL,
        [ClientId] nvarchar(200) NOT NULL,
        [SecretMaHoa] nvarchar(2000) NOT NULL,
        [TaiKhoanId] varchar(64) NULL,
        [NhaCungCap] nvarchar(100) NULL,
        [MauSo] varchar(20) NULL,
        [KyHieu] varchar(20) NULL,
        [ThueSuat] int NOT NULL,
        [TuXuat] bit NOT NULL,
        [LoiCuoi] nvarchar(500) NULL,
        CONSTRAINT [PK_PosEInvoiceConfigs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosEInvoiceConfigs_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE TABLE [PosEInvoices] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ShopId] int NULL,
        [OrderId] bigint NOT NULL,
        [SoHoaDon] varchar(20) NOT NULL,
        [TongTien] decimal(14,0) NOT NULL,
        [TienThue] decimal(14,0) NOT NULL,
        [TrangThai] int NOT NULL,
        [ChayThu] bit NOT NULL,
        [NguoiMua] nvarchar(150) NULL,
        [TenDonVi] nvarchar(250) NULL,
        [MaSoThue] varchar(20) NULL,
        [DiaChi] nvarchar(300) NULL,
        [Email] nvarchar(150) NULL,
        [MaTheoDoi] varchar(100) NULL,
        [SoHddt] nvarchar(30) NULL,
        [MauSo] varchar(20) NULL,
        [KyHieu] nvarchar(20) NULL,
        [NgayXuat] datetime2 NULL,
        [PdfUrl] nvarchar(1000) NULL,
        [Loi] nvarchar(500) NULL,
        [TaoLuc] datetime2 NOT NULL,
        [LanToi] datetime2 NOT NULL,
        [GuiLuc] datetime2 NULL,
        [SoLanThu] int NOT NULL,
        CONSTRAINT [PK_PosEInvoices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosEInvoices_PosOrders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [PosOrders] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE INDEX [IX_PosBankPayments_OrderId] ON [PosBankPayments] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosBankPayments_TenantId_ShopId_MaGiaoDich] ON [PosBankPayments] ([TenantId], [ShopId], [MaGiaoDich]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE INDEX [IX_PosEInvoiceConfigs_ShopId] ON [PosEInvoiceConfigs] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosEInvoiceConfigs_TenantId_ShopId] ON [PosEInvoiceConfigs] ([TenantId], [ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosEInvoices_OrderId] ON [PosEInvoices] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE INDEX [IX_PosEInvoices_TenantId_ShopId_TaoLuc] ON [PosEInvoices] ([TenantId], [ShopId], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    CREATE INDEX [IX_PosEInvoices_TrangThai_LanToi] ON [PosEInvoices] ([TrangThai], [LanToi]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231030835_TienVeHoaDonDienTu'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231030835_TienVeHoaDonDienTu', N'10.0.16');
END;

COMMIT;
GO

