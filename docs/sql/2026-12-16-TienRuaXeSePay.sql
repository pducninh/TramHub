BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    ALTER TABLE [CarWashSettings] ADD [SePayKhoaHash] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    ALTER TABLE [CarWashSettings] ADD [SePayKhoaLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    ALTER TABLE [CarWashSettings] ADD [SePayTinCuoiLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    ALTER TABLE [CarWashSessions] ADD [NhanTienLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    CREATE TABLE [CarWashPayments] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [MaGiaoDich] varchar(100) NOT NULL,
        [SoTien] decimal(18,0) NOT NULL,
        [NoiDung] nvarchar(500) NULL,
        [ThoiGianGiaoDich] datetime2 NOT NULL,
        [NhanLuc] datetime2 NOT NULL,
        [SessionId] bigint NULL,
        [KetQua] int NOT NULL,
        [GhiChu] nvarchar(300) NULL,
        [XuLyLuc] datetime2 NULL,
        [NguoiXuLy] nvarchar(100) NULL,
        CONSTRAINT [PK_CarWashPayments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CarWashPayments_CarWashSessions_SessionId] FOREIGN KEY ([SessionId]) REFERENCES [CarWashSessions] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    CREATE INDEX [IX_CarWashPayments_SessionId] ON [CarWashPayments] ([SessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CarWashPayments_TenantId_MaGiaoDich] ON [CarWashPayments] ([TenantId], [MaGiaoDich]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    CREATE INDEX [IX_CarWashPayments_TenantId_NhanLuc] ON [CarWashPayments] ([TenantId], [NhanLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216093637_TienRuaXeSePay'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216093637_TienRuaXeSePay', N'10.0.16');
END;

COMMIT;
GO

