BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [InTamTinhLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [TienKhachDua] decimal(14,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    CREATE TABLE [PosSoldOuts] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ProductId] int NOT NULL,
        [Den] datetime2 NOT NULL,
        [NguoiBao] nvarchar(150) NULL,
        CONSTRAINT [PK_PosSoldOuts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosSoldOuts_PosProducts_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [PosProducts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    CREATE TABLE [PosVoids] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ShopId] int NULL,
        [OrderId] bigint NOT NULL,
        [SoHoaDon] varchar(20) NOT NULL,
        [Viec] int NOT NULL,
        [Mon] nvarchar(300) NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [LyDo] nvarchar(300) NOT NULL,
        [SauTamTinh] bit NOT NULL,
        [NguoiLam] nvarchar(150) NOT NULL,
        [NguoiLamId] nvarchar(450) NULL,
        [Luc] datetime2 NOT NULL,
        CONSTRAINT [PK_PosVoids] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosSoldOuts_ProductId] ON [PosSoldOuts] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosSoldOuts_StationId_ProductId] ON [PosSoldOuts] ([StationId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    CREATE INDEX [IX_PosVoids_TenantId_Luc] ON [PosVoids] ([TenantId], [Luc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231012606_SuaDonBanHang'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231012606_SuaDonBanHang', N'10.0.16');
END;

COMMIT;
GO

