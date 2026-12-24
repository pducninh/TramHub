BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    ALTER TABLE [Rewards] ADD [LoaiQua] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    ALTER TABLE [PointClaims] ADD [BienSo] varchar(12) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    ALTER TABLE [PointClaims] ADD [HeSoDiem] decimal(4,2) NOT NULL DEFAULT 1.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE TABLE [CustomerVehicles] (
        [Id] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [BienSo] varchar(12) NOT NULL,
        [NgayThem] datetime2 NOT NULL,
        [LanDungCuoi] datetime2 NOT NULL,
        CONSTRAINT [PK_CustomerVehicles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerVehicles_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE TABLE [FleetCompanies] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Ten] nvarchar(150) NOT NULL,
        [MaSoThue] varchar(20) NULL,
        [NguoiLienHe] nvarchar(100) NULL,
        [SoDienThoai] varchar(15) NULL,
        [Email] nvarchar(150) NULL,
        [NgayKy] datetime2 NULL,
        [GhiChu] nvarchar(500) NULL,
        [HeSoDiem] decimal(4,2) NOT NULL DEFAULT 1.0,
        [DangHoatDong] bit NOT NULL,
        [NgayTao] datetime2 NOT NULL,
        CONSTRAINT [PK_FleetCompanies] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE TABLE [FleetDrivers] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [FleetCompanyId] int NOT NULL,
        [SoDienThoai] varchar(15) NOT NULL,
        [HoTen] nvarchar(100) NULL,
        [NgayThem] datetime2 NOT NULL,
        CONSTRAINT [PK_FleetDrivers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FleetDrivers_FleetCompanies_FleetCompanyId] FOREIGN KEY ([FleetCompanyId]) REFERENCES [FleetCompanies] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE TABLE [FleetVehicles] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [FleetCompanyId] int NOT NULL,
        [BienSo] varchar(12) NOT NULL,
        [GhiChu] nvarchar(100) NULL,
        [NgayThem] datetime2 NOT NULL,
        CONSTRAINT [PK_FleetVehicles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_FleetVehicles_FleetCompanies_FleetCompanyId] FOREIGN KEY ([FleetCompanyId]) REFERENCES [FleetCompanies] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE INDEX [IX_PointClaims_TenantId_BienSo] ON [PointClaims] ([TenantId], [BienSo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE INDEX [IX_CustomerVehicles_BienSo] ON [CustomerVehicles] ([BienSo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CustomerVehicles_CustomerId_BienSo] ON [CustomerVehicles] ([CustomerId], [BienSo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE INDEX [IX_FleetCompanies_TenantId_Ten] ON [FleetCompanies] ([TenantId], [Ten]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE INDEX [IX_FleetDrivers_FleetCompanyId] ON [FleetDrivers] ([FleetCompanyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE UNIQUE INDEX [IX_FleetDrivers_TenantId_SoDienThoai] ON [FleetDrivers] ([TenantId], [SoDienThoai]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE INDEX [IX_FleetVehicles_FleetCompanyId] ON [FleetVehicles] ([FleetCompanyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    CREATE UNIQUE INDEX [IX_FleetVehicles_TenantId_BienSo] ON [FleetVehicles] ([TenantId], [BienSo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    EXEC(N'UPDATE Rewards SET LoaiQua = CASE
        WHEN Ten COLLATE Latin1_General_CI_AI LIKE N''%rua xe%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%wash%'' THEN 1
        WHEN Ten COLLATE Latin1_General_CI_AI LIKE N''%ca phe%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%cafe%''
          OR Ten COLLATE Latin1_General_CI_AI LIKE N''%coffee%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%latte%'' THEN 2
        WHEN Ten COLLATE Latin1_General_CI_AI LIKE N''%nuoc%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%tra sua%''
          OR Ten COLLATE Latin1_General_CI_AI LIKE N''%sinh to%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%pepsi%''
          OR Ten COLLATE Latin1_General_CI_AI LIKE N''%coca%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%sting%'' THEN 3
        WHEN Ten COLLATE Latin1_General_CI_AI LIKE N''%banh%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%com %''
          OR Ten COLLATE Latin1_General_CI_AI LIKE N''%pho %'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%đo an%''
          OR Ten COLLATE Latin1_General_CI_AI LIKE N''%mon an%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%xoi%'' THEN 4
        WHEN Ten COLLATE Latin1_General_CI_AI LIKE N''%qua tang%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%voucher%''
          OR Ten COLLATE Latin1_General_CI_AI LIKE N''%phu kien%'' OR Ten COLLATE Latin1_General_CI_AI LIKE N''%moc khoa%'' THEN 5
        ELSE 0 END
    WHERE LoaiQua = 0;')
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261213005233_DoanhNghiepXe'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261213005233_DoanhNghiepXe', N'10.0.16');
END;

COMMIT;
GO

