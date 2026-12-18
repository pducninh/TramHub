BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215040236_DonViVanHanh'
)
BEGIN
    ALTER TABLE [BillingSettings] ADD [DiaChiDonVi] nvarchar(300) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215040236_DonViVanHanh'
)
BEGIN
    ALTER TABLE [BillingSettings] ADD [MaSoThue] varchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215040236_DonViVanHanh'
)
BEGIN
    ALTER TABLE [BillingSettings] ADD [TenDonVi] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215040236_DonViVanHanh'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215040236_DonViVanHanh', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215090945_AnhChuyenKhoan'
)
BEGIN
    ALTER TABLE [Tenants] ADD [TamKichHoatDen] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215090945_AnhChuyenKhoan'
)
BEGIN
    CREATE TABLE [PaymentProofs] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [InvoiceId] bigint NOT NULL,
        [AnhPath] nvarchar(300) NOT NULL,
        [AnhSha256] varchar(64) NOT NULL,
        [SoTienDoc] decimal(14,0) NULL,
        [NoiDungDoc] nvarchar(500) NULL,
        [SoTaiKhoanDoc] nvarchar(40) NULL,
        [MaGiaoDichDoc] nvarchar(100) NULL,
        [AiNhaCungCap] nvarchar(100) NULL,
        [KetQuaKiem] nvarchar(500) NULL,
        [TrangThai] int NOT NULL,
        [TamKichHoatDen] date NULL,
        [LaGianLan] bit NOT NULL,
        [GuiLuc] datetime2 NOT NULL,
        [NguoiGui] nvarchar(150) NULL,
        [XuLyLuc] datetime2 NULL,
        [NguoiXuLy] nvarchar(150) NULL,
        [LyDo] nvarchar(500) NULL,
        CONSTRAINT [PK_PaymentProofs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentProofs_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215090945_AnhChuyenKhoan'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PaymentProofs_AnhSha256] ON [PaymentProofs] ([AnhSha256]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215090945_AnhChuyenKhoan'
)
BEGIN
    CREATE INDEX [IX_PaymentProofs_InvoiceId] ON [PaymentProofs] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215090945_AnhChuyenKhoan'
)
BEGIN
    CREATE INDEX [IX_PaymentProofs_TenantId_TrangThai] ON [PaymentProofs] ([TenantId], [TrangThai]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215090945_AnhChuyenKhoan'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215090945_AnhChuyenKhoan', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216075954_MayRuaXe'
)
BEGIN
    ALTER TABLE [CarWashSessions] ADD [ThietBi] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216075954_MayRuaXe'
)
BEGIN
    ALTER TABLE [CarWashPackages] ADD [ThietBi] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216075954_MayRuaXe'
)
BEGIN
    ALTER TABLE [CarWashBays] ADD [ThietBi] int NOT NULL DEFAULT 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216075954_MayRuaXe'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216075954_MayRuaXe', N'10.0.16');
END;

COMMIT;
GO

