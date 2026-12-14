BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    ALTER TABLE [Tenants] ADD [ThuongGioiThieuDiem] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    ALTER TABLE [Customers] ADD [GioiThieuBoiId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    ALTER TABLE [Customers] ADD [MaGioiThieu] varchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    ALTER TABLE [Customers] ADD [ThuongGioiThieuLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    CREATE TABLE [StationReviews] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [CustomerId] int NOT NULL,
        [SoSao] int NOT NULL,
        [NhanXet] nvarchar(500) NULL,
        [TaoLuc] datetime2 NOT NULL,
        [SuaLuc] datetime2 NULL,
        [An] bit NOT NULL,
        [PhanHoi] nvarchar(500) NULL,
        [PhanHoiLuc] datetime2 NULL,
        CONSTRAINT [PK_StationReviews] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StationReviews_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    CREATE INDEX [IX_Customers_GioiThieuBoiId_ThuongGioiThieuLuc] ON [Customers] ([GioiThieuBoiId], [ThuongGioiThieuLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Customers_MaGioiThieu] ON [Customers] ([MaGioiThieu]) WHERE [MaGioiThieu] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StationReviews_StationId_CustomerId] ON [StationReviews] ([StationId], [CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    CREATE INDEX [IX_StationReviews_TenantId_TaoLuc] ON [StationReviews] ([TenantId], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214002847_TangTruong'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214002847_TangTruong', N'10.0.16');
END;

COMMIT;
GO

