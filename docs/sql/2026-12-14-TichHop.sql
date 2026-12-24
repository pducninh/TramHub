BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE TABLE [ApiKeys] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Ten] nvarchar(100) NOT NULL,
        [Prefix] varchar(8) NOT NULL,
        [KeyHash] varchar(64) NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [NguoiTao] nvarchar(150) NULL,
        [LanDungCuoi] datetime2 NULL,
        [ThuHoiLuc] datetime2 NULL,
        CONSTRAINT [PK_ApiKeys] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE TABLE [WebhookEndpoints] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Url] nvarchar(500) NOT NULL,
        [SecretMaHoa] nvarchar(1000) NOT NULL,
        [SuKien] varchar(300) NOT NULL,
        [DangBat] bit NOT NULL,
        [LoiLienTiep] int NOT NULL,
        [LoiCuoi] nvarchar(300) NULL,
        [TaoLuc] datetime2 NOT NULL,
        CONSTRAINT [PK_WebhookEndpoints] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE TABLE [WebhookEvents] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [MaSuKien] varchar(32) NOT NULL,
        [Loai] varchar(50) NOT NULL,
        [DuLieu] nvarchar(max) NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [PhatTanLuc] datetime2 NULL,
        CONSTRAINT [PK_WebhookEvents] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE TABLE [WebhookDeliveries] (
        [Id] bigint NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [EndpointId] int NOT NULL,
        [EventId] bigint NOT NULL,
        [TrangThai] int NOT NULL,
        [SoLanThu] int NOT NULL,
        [LanThuTiep] datetime2 NOT NULL,
        [MaPhanHoi] int NULL,
        [Loi] nvarchar(300) NULL,
        [TaoLuc] datetime2 NOT NULL,
        [GuiLuc] datetime2 NULL,
        CONSTRAINT [PK_WebhookDeliveries] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WebhookDeliveries_WebhookEndpoints_EndpointId] FOREIGN KEY ([EndpointId]) REFERENCES [WebhookEndpoints] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_WebhookDeliveries_WebhookEvents_EventId] FOREIGN KEY ([EventId]) REFERENCES [WebhookEvents] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ApiKeys_Prefix] ON [ApiKeys] ([Prefix]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveries_EndpointId] ON [WebhookDeliveries] ([EndpointId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveries_EventId] ON [WebhookDeliveries] ([EventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveries_TenantId_TaoLuc] ON [WebhookDeliveries] ([TenantId], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveries_TrangThai_LanThuTiep] ON [WebhookDeliveries] ([TrangThai], [LanThuTiep]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE INDEX [IX_WebhookEvents_PhatTanLuc] ON [WebhookEvents] ([PhatTanLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    CREATE INDEX [IX_WebhookEvents_TenantId_TaoLuc] ON [WebhookEvents] ([TenantId], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214011202_TichHop'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214011202_TichHop', N'10.0.16');
END;

COMMIT;
GO

