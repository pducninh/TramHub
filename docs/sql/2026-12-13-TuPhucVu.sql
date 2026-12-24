BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [DaThuongGioiThieu] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [GioiThieuBoiId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [TuDangKy] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [Invoices] ADD [MaGiamGia] varchar(30) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [Invoices] ADD [TienGiamMa] decimal(14,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [BillingSettings] ADD [ChoPhepTuDangKy] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    ALTER TABLE [BillingSettings] ADD [NgayThuongGioiThieu] int NOT NULL DEFAULT 30;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE TABLE [BankTransactions] (
        [Id] bigint NOT NULL IDENTITY,
        [Nguon] varchar(30) NOT NULL,
        [MaGiaoDich] varchar(100) NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [NoiDung] nvarchar(500) NULL,
        [SoTaiKhoan] varchar(32) NULL,
        [MaThamChieu] varchar(100) NULL,
        [ThoiGianGiaoDich] datetime2 NOT NULL,
        [NhanLuc] datetime2 NOT NULL,
        [MaHoaDon] varchar(20) NULL,
        [InvoiceId] bigint NULL,
        [TenantId] int NULL,
        [KetQua] int NOT NULL,
        [GhiChu] nvarchar(500) NULL,
        CONSTRAINT [PK_BankTransactions] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE TABLE [Coupons] (
        [Id] int NOT NULL IDENTITY,
        [Ma] varchar(30) NOT NULL,
        [MoTa] nvarchar(200) NULL,
        [PhanTramGiam] decimal(5,2) NOT NULL,
        [SoTienGiam] decimal(14,0) NOT NULL,
        [HetHan] date NULL,
        [SoLanToiDa] int NULL,
        [DaDung] int NOT NULL,
        [ChiLanDau] bit NOT NULL,
        [DangBat] bit NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [NguoiTao] nvarchar(150) NULL,
        CONSTRAINT [PK_Coupons] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE TABLE [EmailMessages] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NULL,
        [Den] nvarchar(200) NOT NULL,
        [TieuDe] nvarchar(200) NOT NULL,
        [NoiDungHtml] nvarchar(max) NOT NULL,
        [Loai] varchar(30) NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [GuiLuc] datetime2 NULL,
        [ThuLaiSau] datetime2 NULL,
        [SoLanThu] int NOT NULL,
        [LoiCuoi] nvarchar(500) NULL,
        CONSTRAINT [PK_EmailMessages] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE UNIQUE INDEX [IX_BankTransactions_MaGiaoDich] ON [BankTransactions] ([MaGiaoDich]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE INDEX [IX_BankTransactions_NhanLuc] ON [BankTransactions] ([NhanLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Coupons_Ma] ON [Coupons] ([Ma]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    CREATE INDEX [IX_EmailMessages_GuiLuc_SoLanThu] ON [EmailMessages] ([GuiLuc], [SoLanThu]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213101239_TuPhucVu'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213101239_TuPhucVu', N'10.0.16');
END;

COMMIT;
GO

