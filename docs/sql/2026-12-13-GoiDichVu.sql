BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [DaGiaHanDungThu] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [HetHan] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [HoaDonDiaChi] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [HoaDonEmail] nvarchar(150) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [HoaDonMaSoThue] varchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [HoaDonTenDonVi] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [LaDungThu] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [PlanId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD [SoTramDangKy] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE TABLE [BillingSettings] (
        [Id] int NOT NULL,
        [NganHangBin] varchar(6) NULL,
        [SoTaiKhoan] varchar(32) NULL,
        [TenTaiKhoan] nvarchar(100) NULL,
        [ThueSuatPhanTram] decimal(5,2) NOT NULL,
        [KyThanhToan] varchar(200) NOT NULL,
        [GiaRuaXeKhoangThang] decimal(14,0) NOT NULL,
        [GiaPosTramThang] decimal(14,0) NOT NULL,
        [TienThieuChoPhep] decimal(14,0) NOT NULL,
        [GhiChuThanhToan] nvarchar(500) NULL,
        [CapNhatLuc] datetime2 NOT NULL,
        CONSTRAINT [PK_BillingSettings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE TABLE [Plans] (
        [Id] int NOT NULL IDENTITY,
        [Ma] varchar(30) NOT NULL,
        [Ten] nvarchar(100) NOT NULL,
        [MoTa] nvarchar(500) NULL,
        [GiaTramThang] decimal(14,0) NOT NULL,
        [LaDungThu] bit NOT NULL,
        [SoNgayDungThu] int NOT NULL,
        [GioiHanTram] int NULL,
        [GioiHanPhieuAiTramThang] int NULL,
        [GioiHanNhanVienTram] int NULL,
        [TinhNang] int NOT NULL,
        [DangBan] bit NOT NULL,
        [LienHe] bit NOT NULL,
        [ThuTu] int NOT NULL,
        CONSTRAINT [PK_Plans] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE TABLE [SubscriptionHistories] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Loai] int NOT NULL,
        [PlanId] int NULL,
        [TenGoi] nvarchar(100) NOT NULL,
        [HetHanCu] date NULL,
        [HetHanMoi] date NULL,
        [InvoiceId] bigint NULL,
        [GhiChu] nvarchar(500) NULL,
        [NguoiThucHien] nvarchar(150) NULL,
        [ThoiGian] datetime2 NOT NULL,
        CONSTRAINT [PK_SubscriptionHistories] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE TABLE [Invoices] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Ma] varchar(20) NULL,
        [PlanId] int NOT NULL,
        [TenGoi] nvarchar(100) NOT NULL,
        [SoTram] int NOT NULL,
        [SoThang] int NOT NULL,
        [ChiTiet] nvarchar(4000) NOT NULL,
        [TienTruocGiam] decimal(14,0) NOT NULL,
        [PhanTramGiam] decimal(5,2) NOT NULL,
        [TienGiam] decimal(14,0) NOT NULL,
        [ThueSuatPhanTram] decimal(5,2) NOT NULL,
        [TienThue] decimal(14,0) NOT NULL,
        [TongTien] decimal(14,0) NOT NULL,
        [DaTra] decimal(14,0) NOT NULL,
        [TrangThai] int NOT NULL,
        [NgayTao] datetime2 NOT NULL,
        [HanThanhToan] date NOT NULL,
        [NgayThanhToan] datetime2 NULL,
        [KyTu] date NULL,
        [KyDen] date NULL,
        [TuDongTao] bit NOT NULL,
        [NguoiTao] nvarchar(150) NULL,
        [GhiChu] nvarchar(500) NULL,
        [HoaDonTenDonVi] nvarchar(200) NULL,
        [HoaDonMaSoThue] varchar(20) NULL,
        [HoaDonDiaChi] nvarchar(300) NULL,
        [HoaDonEmail] nvarchar(150) NULL,
        CONSTRAINT [PK_Invoices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Invoices_Plans_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [Plans] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [InvoiceId] bigint NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [Nguon] int NOT NULL,
        [MaGiaoDich] varchar(100) NULL,
        [NoiDung] nvarchar(500) NULL,
        [ThoiGian] datetime2 NOT NULL,
        [NguoiXacNhan] nvarchar(150) NULL,
        [GhiChu] nvarchar(500) NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Payments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_Tenants_HetHan] ON [Tenants] ([HetHan]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_Tenants_PlanId] ON [Tenants] ([PlanId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Invoices_Ma] ON [Invoices] ([Ma]) WHERE [Ma] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_Invoices_PlanId] ON [Invoices] ([PlanId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_Invoices_TenantId_TrangThai] ON [Invoices] ([TenantId], [TrangThai]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_Payments_InvoiceId] ON [Payments] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Payments_MaGiaoDich] ON [Payments] ([MaGiaoDich]) WHERE [MaGiaoDich] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_Payments_TenantId] ON [Payments] ([TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Plans_Ma] ON [Plans] ([Ma]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    CREATE INDEX [IX_SubscriptionHistories_TenantId] ON [SubscriptionHistories] ([TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    ALTER TABLE [Tenants] ADD CONSTRAINT [FK_Tenants_Plans_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [Plans] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213014426_GoiDichVu'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213014426_GoiDichVu', N'10.0.16');
END;

COMMIT;
GO

