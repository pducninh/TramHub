BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214005043_ChienDichZalo'
)
BEGIN
    CREATE TABLE [ZaloCampaigns] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [DoiTuong] int NOT NULL,
        [NoiDung] nvarchar(400) NOT NULL,
        [KemLinkDoiQua] bit NOT NULL,
        [SoNguoiNhan] int NOT NULL,
        [SoQuaHan] int NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [NguoiTao] nvarchar(150) NULL,
        CONSTRAINT [PK_ZaloCampaigns] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214005043_ChienDichZalo'
)
BEGIN
    CREATE INDEX [IX_ZaloCampaigns_TenantId_TaoLuc] ON [ZaloCampaigns] ([TenantId], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214005043_ChienDichZalo'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214005043_ChienDichZalo', N'10.0.16');
END;

COMMIT;
GO

