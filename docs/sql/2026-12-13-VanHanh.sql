BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    ALTER TABLE [Tenants] ADD [HanDiemThang] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    CREATE TABLE [CashEntries] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NULL,
        [Ngay] date NOT NULL,
        [Loai] int NOT NULL,
        [DanhMuc] int NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [GhiChu] nvarchar(300) NULL,
        [IncidentId] bigint NULL,
        [NguoiTao] nvarchar(150) NULL,
        [TaoLuc] datetime2 NOT NULL,
        CONSTRAINT [PK_CashEntries] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CashEntries_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    CREATE TABLE [Incidents] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [StationId] int NOT NULL,
        [Loai] int NOT NULL,
        [Tru] nvarchar(100) NULL,
        [TieuDe] nvarchar(200) NOT NULL,
        [MoTa] nvarchar(1000) NULL,
        [MucDo] int NOT NULL,
        [TrangThai] int NOT NULL,
        [BaoLuc] datetime2 NOT NULL,
        [NguoiBao] nvarchar(150) NULL,
        [XuLyLuc] datetime2 NULL,
        [XongLuc] datetime2 NULL,
        [NguoiXuLy] nvarchar(150) NULL,
        [KetQua] nvarchar(1000) NULL,
        [ChiPhi] decimal(14,0) NULL,
        [HenNgay] date NULL,
        CONSTRAINT [PK_Incidents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Incidents_Stations_StationId] FOREIGN KEY ([StationId]) REFERENCES [Stations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    CREATE INDEX [IX_CashEntries_StationId] ON [CashEntries] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    CREATE INDEX [IX_CashEntries_TenantId_Ngay] ON [CashEntries] ([TenantId], [Ngay]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    CREATE INDEX [IX_Incidents_StationId] ON [Incidents] ([StationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    CREATE INDEX [IX_Incidents_TenantId_TrangThai] ON [Incidents] ([TenantId], [TrangThai]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213104652_VanHanh'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213104652_VanHanh', N'10.0.16');
END;

COMMIT;
GO

