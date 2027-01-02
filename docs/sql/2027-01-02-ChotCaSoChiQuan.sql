BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    DROP INDEX [IX_CashHandovers_TenantId_TrangThai_TaoLuc] ON [CashHandovers];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    ALTER TABLE [PosShops] ADD [ChotCaTu] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    ALTER TABLE [CashHandovers] ADD [QuanId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    CREATE TABLE [PosShopExpenses] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [ShopId] int NOT NULL,
        [Ngay] date NOT NULL,
        [Loai] int NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [GhiChu] nvarchar(200) NULL,
        [TuTienBan] bit NOT NULL,
        [NguoiTaoId] nvarchar(450) NOT NULL,
        [NguoiTao] nvarchar(150) NULL,
        [TaoLuc] datetime2 NOT NULL,
        [ChotCaId] bigint NULL,
        [XoaLuc] datetime2 NULL,
        [NguoiXoa] nvarchar(150) NULL,
        CONSTRAINT [PK_PosShopExpenses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosShopExpenses_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    EXEC(N'UPDATE [PosShops] SET [ChotCaTu] = GETDATE() WHERE [LaCuaChuTram] = 0')
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    CREATE INDEX [IX_CashHandovers_TenantId_QuanId_TrangThai_TaoLuc] ON [CashHandovers] ([TenantId], [QuanId], [TrangThai], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    CREATE INDEX [IX_PosShopExpenses_ShopId] ON [PosShopExpenses] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    CREATE INDEX [IX_PosShopExpenses_TenantId_ShopId_Ngay] ON [PosShopExpenses] ([TenantId], [ShopId], [Ngay]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102083410_ChotCaSoChiQuan'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102083410_ChotCaSoChiQuan', N'10.0.16');
END;

COMMIT;
GO

