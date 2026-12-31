BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [GopVaoId] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [NhanDonLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [PhucVuXongLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [TableId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrders] ADD [TenKhach] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrderLines] ADD [NguoiGoi] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    CREATE TABLE [PosTables] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [ShopId] int NULL,
        [Ten] nvarchar(30) NOT NULL,
        [KhuVuc] nvarchar(40) NULL,
        [ThuTu] int NOT NULL,
        [Ma] varchar(16) NOT NULL,
        [DangDung] bit NOT NULL,
        [GoiLuc] datetime2 NULL,
        [GoiViec] int NOT NULL,
        [NgayTao] datetime2 NOT NULL,
        CONSTRAINT [PK_PosTables] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PosTables_PosShops_ShopId] FOREIGN KEY ([ShopId]) REFERENCES [PosShops] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PosTables_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    CREATE INDEX [IX_PosOrders_TableId] ON [PosOrders] ([TableId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PosTables_Ma] ON [PosTables] ([Ma]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    CREATE INDEX [IX_PosTables_ShopId] ON [PosTables] ([ShopId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    CREATE INDEX [IX_PosTables_StationId] ON [PosTables] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    CREATE INDEX [IX_PosTables_TenantId_StationId_ShopId_DangDung] ON [PosTables] ([TenantId], [StationId], [ShopId], [DangDung]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    ALTER TABLE [PosOrders] ADD CONSTRAINT [FK_PosOrders_PosTables_TableId] FOREIGN KEY ([TableId]) REFERENCES [PosTables] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002412_GoiMonTaiBan'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231002412_GoiMonTaiBan', N'10.0.16');
END;

COMMIT;
GO

