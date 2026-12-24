BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    ALTER TABLE [Tenants] ADD [DaiLyGanLuc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    ALTER TABLE [Tenants] ADD [DaiLyId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    CREATE TABLE [Agents] (
        [Id] int NOT NULL IDENTITY,
        [Ma] varchar(20) NOT NULL,
        [Ten] nvarchar(150) NOT NULL,
        [SoDienThoai] varchar(15) NULL,
        [Email] nvarchar(150) NULL,
        [TaiKhoanNhan] nvarchar(300) NULL,
        [TyLeHoaHong] decimal(5,2) NOT NULL,
        [SoThangHuong] int NOT NULL,
        [DangHoatDong] bit NOT NULL,
        [GhiChu] nvarchar(500) NULL,
        [NgayTao] datetime2 NOT NULL,
        CONSTRAINT [PK_Agents] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    CREATE TABLE [AgentCommissions] (
        [Id] bigint NOT NULL IDENTITY,
        [AgentId] int NOT NULL,
        [TenantId] int NOT NULL,
        [InvoiceId] bigint NOT NULL,
        [TienTinh] decimal(14,0) NOT NULL,
        [TyLe] decimal(5,2) NOT NULL,
        [SoTien] decimal(14,0) NOT NULL,
        [TrangThai] int NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [TraLuc] datetime2 NULL,
        [NguoiTra] nvarchar(150) NULL,
        [GhiChu] nvarchar(300) NULL,
        CONSTRAINT [PK_AgentCommissions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AgentCommissions_Agents_AgentId] FOREIGN KEY ([AgentId]) REFERENCES [Agents] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    CREATE INDEX [IX_AgentCommissions_AgentId_TrangThai] ON [AgentCommissions] ([AgentId], [TrangThai]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    CREATE UNIQUE INDEX [IX_AgentCommissions_InvoiceId] ON [AgentCommissions] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Agents_Ma] ON [Agents] ([Ma]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214010130_DaiLy'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214010130_DaiLy', N'10.0.16');
END;

COMMIT;
GO

