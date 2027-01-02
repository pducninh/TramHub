BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102080912_AnhMonAi'
)
BEGIN
    ALTER TABLE [PosProducts] ADD [AnhAi] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102080912_AnhMonAi'
)
BEGIN
    ALTER TABLE [AiKeys] ADD [ModelTaoAnh] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102080912_AnhMonAi'
)
BEGIN
    CREATE TABLE [AiImageUsages] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [TaoLuc] datetime2 NOT NULL,
        [Viec] nvarchar(120) NOT NULL,
        CONSTRAINT [PK_AiImageUsages] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102080912_AnhMonAi'
)
BEGIN
    CREATE INDEX [IX_AiImageUsages_TenantId_TaoLuc] ON [AiImageUsages] ([TenantId], [TaoLuc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20270102080912_AnhMonAi'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20270102080912_AnhMonAi', N'10.0.16');
END;

COMMIT;
GO

