BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [GiaVon] decimal(14,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [MucSapHet] int NOT NULL DEFAULT 5;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [TheoDoiKho] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [TruKhoLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    ALTER TABLE [PosOrderLines] ADD [GiaVon] decimal(14,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    ALTER TABLE [PosOptions] ADD [GiaVon] decimal(14,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE TABLE [PosPurchases] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ShopId] int NULL,
        [NhaCungCap] nvarchar(200) NULL,
        [TongTien] decimal(14,0) NOT NULL,
        [NguoiNhap] nvarchar(150) NULL,
        [Luc] datetime2 NOT NULL,
        [HuyLuc] datetime2 NULL,
        [NguoiHuy] nvarchar(150) NULL,
        [CashEntryId] bigint NULL,
        CONSTRAINT [PK_PosPurchases] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE TABLE [PosStocks] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ProductId] int NOT NULL,
        [Ton] int NOT NULL,
        CONSTRAINT [PK_PosStocks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosStocks_PosProducts_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [PosProducts] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE TABLE [PosStockMoves] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ProductId] int NOT NULL,
        [Loai] int NOT NULL,
        [SoLuong] int NOT NULL,
        [TonSau] int NOT NULL,
        [DonGia] decimal(14,0) NULL,
        [OrderId] bigint NULL,
        [PurchaseId] int NULL,
        [GhiChu] nvarchar(200) NULL,
        [NguoiLam] nvarchar(150) NULL,
        [Luc] datetime2 NOT NULL,
        CONSTRAINT [PK_PosStockMoves] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosStockMoves_PosProducts_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [PosProducts] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PosStockMoves_PosPurchases_PurchaseId] FOREIGN KEY ([PurchaseId]) REFERENCES [PosPurchases] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosPurchases_TenantId_StationId_ShopId_Luc] ON [PosPurchases] ([TenantId], [StationId], [ShopId], [Luc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PosStockMoves_OrderId_ProductId_Loai] ON [PosStockMoves] ([OrderId], [ProductId], [Loai]) WHERE [OrderId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosStockMoves_ProductId] ON [PosStockMoves] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosStockMoves_PurchaseId] ON [PosStockMoves] ([PurchaseId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosStockMoves_TenantId_StationId_ProductId_Id] ON [PosStockMoves] ([TenantId], [StationId], [ProductId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosStocks_ProductId] ON [PosStocks] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosStocks_StationId_ProductId] ON [PosStocks] ([StationId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    EXEC(N'UPDATE PosOrders SET TruKhoLuc = ThanhToanLuc WHERE ThanhToanLuc IS NOT NULL')
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231024337_KhoGiaVonBanHang'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231024337_KhoGiaVonBanHang', N'10.0.16');
END;

COMMIT;
GO

