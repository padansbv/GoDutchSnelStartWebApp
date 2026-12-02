-- Abonnementsfacturatie (Padans B.V. als leverancier, tenants als debiteur in SnelStart).
-- Losstaand van de bestaande tenant-koppelingen (TenantSnelStartConnection), die over de
-- boekhouding vàn de tenant zelf gaan.

-- 1. Eenmalige, systeembrede SnelStart-koppeling voor facturatie (singleton: precies 1 rij).
CREATE TABLE dbo.SnelStartBillingConnection (
    Id                   UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),
    AuthUrl              NVARCHAR(500)    NOT NULL,
    ApiBaseUrl           NVARCHAR(500)    NOT NULL,
    AdministrationName   NVARCHAR(200)    NULL,
    ClientKeyEncrypted   NVARCHAR(MAX)    NOT NULL,
    IsActive             BIT              NOT NULL DEFAULT 0,
    CreatedUtc           DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
    ModifiedUtc          DATETIME2        NULL,
    CONSTRAINT PK_SnelStartBillingConnection PRIMARY KEY (Id)
);
GO

CREATE OR ALTER PROCEDURE dbo.SnelStartBillingConnection_Get
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP 1 Id, AuthUrl, ApiBaseUrl, AdministrationName, ClientKeyEncrypted,
                 IsActive, CreatedUtc, ModifiedUtc
    FROM dbo.SnelStartBillingConnection
    ORDER BY CreatedUtc DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.SnelStartBillingConnection_Upsert
    @AuthUrl              NVARCHAR(500),
    @ApiBaseUrl           NVARCHAR(500),
    @AdministrationName   NVARCHAR(200) = NULL,
    @ClientKeyEncrypted   NVARCHAR(MAX) = NULL,
    @IsActive             BIT
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM dbo.SnelStartBillingConnection)
    BEGIN
        UPDATE TOP (1) dbo.SnelStartBillingConnection
        SET AuthUrl = @AuthUrl,
            ApiBaseUrl = @ApiBaseUrl,
            AdministrationName = @AdministrationName,
            ClientKeyEncrypted = COALESCE(@ClientKeyEncrypted, ClientKeyEncrypted),
            IsActive = @IsActive,
            ModifiedUtc = GETUTCDATE();
    END
    ELSE
    BEGIN
        INSERT INTO dbo.SnelStartBillingConnection
            (Id, AuthUrl, ApiBaseUrl, AdministrationName, ClientKeyEncrypted, IsActive)
        VALUES
            (NEWID(), @AuthUrl, @ApiBaseUrl, @AdministrationName, @ClientKeyEncrypted, @IsActive);
    END
END
GO

-- 2. Abonnementsplannen (vrij in te voeren/te testen, geen vaste data).
CREATE TABLE dbo.SubscriptionPlans (
    Id                           UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),
    Name                         NVARCHAR(200)    NOT NULL,
    Price                        DECIMAL(18,2)    NOT NULL,
    BillingInterval              NVARCHAR(20)     NOT NULL DEFAULT 'Monthly',
    SnelStartArtikelId           UNIQUEIDENTIFIER NULL,
    SnelStartArtikelOmzetgroepId UNIQUEIDENTIFIER NULL,
    IsActive                     BIT              NOT NULL DEFAULT 1,
    CreatedUtc                   DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
    ModifiedUtc                  DATETIME2        NULL,
    CONSTRAINT PK_SubscriptionPlans PRIMARY KEY (Id)
);
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionPlans_GetAll
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, Name, Price, BillingInterval, SnelStartArtikelId, SnelStartArtikelOmzetgroepId,
           IsActive, CreatedUtc, ModifiedUtc
    FROM dbo.SubscriptionPlans
    ORDER BY Name;
END
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionPlans_GetById
    @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, Name, Price, BillingInterval, SnelStartArtikelId, SnelStartArtikelOmzetgroepId,
           IsActive, CreatedUtc, ModifiedUtc
    FROM dbo.SubscriptionPlans
    WHERE Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionPlans_Insert
    @Id                           UNIQUEIDENTIFIER,
    @Name                         NVARCHAR(200),
    @Price                        DECIMAL(18,2),
    @BillingInterval              NVARCHAR(20),
    @SnelStartArtikelOmzetgroepId UNIQUEIDENTIFIER = NULL,
    @IsActive                     BIT
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.SubscriptionPlans
        (Id, Name, Price, BillingInterval, SnelStartArtikelOmzetgroepId, IsActive)
    VALUES
        (@Id, @Name, @Price, @BillingInterval, @SnelStartArtikelOmzetgroepId, @IsActive);
END
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionPlans_Update
    @Id                           UNIQUEIDENTIFIER,
    @Name                         NVARCHAR(200),
    @Price                        DECIMAL(18,2),
    @BillingInterval              NVARCHAR(20),
    @SnelStartArtikelOmzetgroepId UNIQUEIDENTIFIER = NULL,
    @IsActive                     BIT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.SubscriptionPlans
    SET Name = @Name,
        Price = @Price,
        BillingInterval = @BillingInterval,
        SnelStartArtikelOmzetgroepId = @SnelStartArtikelOmzetgroepId,
        IsActive = @IsActive,
        ModifiedUtc = GETUTCDATE()
    WHERE Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionPlans_SetSnelStartArtikelId
    @Id                 UNIQUEIDENTIFIER,
    @SnelStartArtikelId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.SubscriptionPlans
    SET SnelStartArtikelId = @SnelStartArtikelId,
        ModifiedUtc = GETUTCDATE()
    WHERE Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionPlans_Delete
    @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM dbo.SubscriptionPlans WHERE Id = @Id;
END
GO

-- 3. Welk abonnement een tenant heeft (1 actieve rij per tenant in de praktijk, niet in de DB
--    afgedwongen, consistent met de rest van deze codebase).
CREATE TABLE dbo.TenantSubscriptions (
    Id                 UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),
    TenantId           UNIQUEIDENTIFIER NOT NULL,
    SubscriptionPlanId UNIQUEIDENTIFIER NOT NULL,
    Status             NVARCHAR(20)     NOT NULL DEFAULT 'Active',
    StartDateUtc       DATETIME2        NOT NULL,
    NextInvoiceDateUtc DATETIME2        NULL,
    CreatedUtc         DATETIME2        NOT NULL DEFAULT GETUTCDATE(),
    ModifiedUtc        DATETIME2        NULL,
    CONSTRAINT PK_TenantSubscriptions PRIMARY KEY (Id),
    CONSTRAINT FK_TenantSubscriptions_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
    CONSTRAINT FK_TenantSubscriptions_SubscriptionPlans FOREIGN KEY (SubscriptionPlanId) REFERENCES dbo.SubscriptionPlans(Id)
);
GO

CREATE OR ALTER PROCEDURE dbo.TenantSubscriptions_GetByTenantId
    @TenantId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, TenantId, SubscriptionPlanId, Status, StartDateUtc, NextInvoiceDateUtc,
           CreatedUtc, ModifiedUtc
    FROM dbo.TenantSubscriptions
    WHERE TenantId = @TenantId
    ORDER BY CreatedUtc DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantSubscriptions_GetById
    @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, TenantId, SubscriptionPlanId, Status, StartDateUtc, NextInvoiceDateUtc,
           CreatedUtc, ModifiedUtc
    FROM dbo.TenantSubscriptions
    WHERE Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantSubscriptions_Insert
    @Id                 UNIQUEIDENTIFIER,
    @TenantId           UNIQUEIDENTIFIER,
    @SubscriptionPlanId UNIQUEIDENTIFIER,
    @Status             NVARCHAR(20),
    @StartDateUtc       DATETIME2,
    @NextInvoiceDateUtc DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.TenantSubscriptions
        (Id, TenantId, SubscriptionPlanId, Status, StartDateUtc, NextInvoiceDateUtc)
    VALUES
        (@Id, @TenantId, @SubscriptionPlanId, @Status, @StartDateUtc, @NextInvoiceDateUtc);
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantSubscriptions_Update
    @Id                 UNIQUEIDENTIFIER,
    @SubscriptionPlanId UNIQUEIDENTIFIER,
    @Status             NVARCHAR(20),
    @NextInvoiceDateUtc DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.TenantSubscriptions
    SET SubscriptionPlanId = @SubscriptionPlanId,
        Status = @Status,
        NextInvoiceDateUtc = @NextInvoiceDateUtc,
        ModifiedUtc = GETUTCDATE()
    WHERE Id = @Id;
END
GO

-- 4. Logboek van gegenereerde facturen (audit + basis voor latere automatische facturatie).
CREATE TABLE dbo.SubscriptionInvoiceRuns (
    Id                           UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),
    TenantId                     UNIQUEIDENTIFIER NOT NULL,
    SubscriptionPlanId           UNIQUEIDENTIFIER NOT NULL,
    Description                  NVARCHAR(500)    NOT NULL,
    Amount                       DECIMAL(18,2)    NOT NULL,
    SnelStartVerkoopOrderId      UNIQUEIDENTIFIER NULL,
    SnelStartVerkoopFactuurId    UNIQUEIDENTIFIER NULL,
    SnelStartVerkoopOrderSjabloonId UNIQUEIDENTIFIER NULL,
    Status                       NVARCHAR(20)     NOT NULL,
    ErrorMessage                 NVARCHAR(MAX)    NULL,
    StartedUtc                   DATETIME2        NOT NULL,
    CompletedUtc                 DATETIME2        NULL,
    CONSTRAINT PK_SubscriptionInvoiceRuns PRIMARY KEY (Id),
    CONSTRAINT FK_SubscriptionInvoiceRuns_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
    CONSTRAINT FK_SubscriptionInvoiceRuns_SubscriptionPlans FOREIGN KEY (SubscriptionPlanId) REFERENCES dbo.SubscriptionPlans(Id)
);
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionInvoiceRuns_GetByTenantId
    @TenantId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, TenantId, SubscriptionPlanId, Description, Amount,
           SnelStartVerkoopOrderId, SnelStartVerkoopFactuurId, SnelStartVerkoopOrderSjabloonId,
           Status, ErrorMessage, StartedUtc, CompletedUtc
    FROM dbo.SubscriptionInvoiceRuns
    WHERE TenantId = @TenantId
    ORDER BY StartedUtc DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.SubscriptionInvoiceRuns_Insert
    @Id                              UNIQUEIDENTIFIER,
    @TenantId                        UNIQUEIDENTIFIER,
    @SubscriptionPlanId              UNIQUEIDENTIFIER,
    @Description                     NVARCHAR(500),
    @Amount                          DECIMAL(18,2),
    @SnelStartVerkoopOrderId         UNIQUEIDENTIFIER = NULL,
    @SnelStartVerkoopFactuurId       UNIQUEIDENTIFIER = NULL,
    @SnelStartVerkoopOrderSjabloonId UNIQUEIDENTIFIER = NULL,
    @Status                          NVARCHAR(20),
    @ErrorMessage                    NVARCHAR(MAX) = NULL,
    @StartedUtc                      DATETIME2,
    @CompletedUtc                    DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    INSERT INTO dbo.SubscriptionInvoiceRuns
        (Id, TenantId, SubscriptionPlanId, Description, Amount,
         SnelStartVerkoopOrderId, SnelStartVerkoopFactuurId, SnelStartVerkoopOrderSjabloonId,
         Status, ErrorMessage, StartedUtc, CompletedUtc)
    VALUES
        (@Id, @TenantId, @SubscriptionPlanId, @Description, @Amount,
         @SnelStartVerkoopOrderId, @SnelStartVerkoopFactuurId, @SnelStartVerkoopOrderSjabloonId,
         @Status, @ErrorMessage, @StartedUtc, @CompletedUtc);
END
GO
