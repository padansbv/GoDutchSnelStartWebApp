-- GoDutch Partner-API v2: managed integration per tenant.
-- Bewust een aparte tabel naast TenantGoDutchConnections (v1, Basic Auth): de v1-Update-proc
-- overschrijft alle kolommen, en v1 moet ongemoeid blijven tot de v2-sync af is.
-- UseV2ForSync = 0 (standaard): de sync blijft v1 gebruiken.

IF OBJECT_ID('dbo.TenantGoDutchManagedIntegrations', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantGoDutchManagedIntegrations
    (
        Id                          UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_TenantGoDutchManagedIntegrations PRIMARY KEY,
        TenantId                    UNIQUEIDENTIFIER NOT NULL,

        -- Manager (GoDutch) — key DPAPI-versleuteld, nooit in logs
        ManagerKeyEncrypted         NVARCHAR(MAX)    NULL,
        ManagerKeyStatus            NVARCHAR(20)     NULL,   -- Active | Expired
        ManagerExternalId           NVARCHAR(255)    NULL,
        ManagerCreatedUtc           DATETIME2(7)     NULL,
        ManagerKeyRefreshedUtc      DATETIME2(7)     NULL,

        -- Onboarding (GoDutch public_id + ruwe status)
        OnboardingId                NVARCHAR(100)    NULL,
        OnboardingStatus            NVARCHAR(100)    NULL,
        OnboardingUrl               NVARCHAR(2000)   NULL,
        OnboardingEmail             NVARCHAR(255)    NULL,
        OnboardingStartedUtc        DATETIME2(7)     NULL,
        OnboardingStatusCheckedUtc  DATETIME2(7)     NULL,

        UseV2ForSync                BIT              NOT NULL CONSTRAINT DF_TenantGoDutchManagedIntegrations_UseV2ForSync DEFAULT (0),

        CreatedUtc                  DATETIME2(7)     NOT NULL,
        ModifiedUtc                 DATETIME2(7)     NULL,

        CONSTRAINT FK_TenantGoDutchManagedIntegrations_Tenants
            FOREIGN KEY (TenantId) REFERENCES dbo.Tenants (Id) ON DELETE CASCADE
    );

    CREATE UNIQUE INDEX UX_TenantGoDutchManagedIntegrations_TenantId
        ON dbo.TenantGoDutchManagedIntegrations (TenantId);
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantGoDutchManagedIntegrations_GetByTenantId
    @TenantId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, TenantId,
           ManagerKeyEncrypted, ManagerKeyStatus, ManagerExternalId, ManagerCreatedUtc, ManagerKeyRefreshedUtc,
           OnboardingId, OnboardingStatus, OnboardingUrl, OnboardingEmail, OnboardingStartedUtc, OnboardingStatusCheckedUtc,
           UseV2ForSync, CreatedUtc, ModifiedUtc
    FROM dbo.TenantGoDutchManagedIntegrations
    WHERE TenantId = @TenantId;
END
GO

-- Voor de achtergrondtaak die manager-keys op tijd vernieuwt.
CREATE OR ALTER PROCEDURE dbo.TenantGoDutchManagedIntegrations_GetWithActiveManagerKey
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, TenantId,
           ManagerKeyEncrypted, ManagerKeyStatus, ManagerExternalId, ManagerCreatedUtc, ManagerKeyRefreshedUtc,
           OnboardingId, OnboardingStatus, OnboardingUrl, OnboardingEmail, OnboardingStartedUtc, OnboardingStatusCheckedUtc,
           UseV2ForSync, CreatedUtc, ModifiedUtc
    FROM dbo.TenantGoDutchManagedIntegrations
    WHERE ManagerKeyEncrypted IS NOT NULL
      AND ManagerKeyStatus = 'Active';
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantGoDutchManagedIntegrations_Upsert
    @Id                         UNIQUEIDENTIFIER,
    @TenantId                   UNIQUEIDENTIFIER,
    @ManagerKeyEncrypted        NVARCHAR(MAX)  = NULL,
    @ManagerKeyStatus           NVARCHAR(20)   = NULL,
    @ManagerExternalId          NVARCHAR(255)  = NULL,
    @ManagerCreatedUtc          DATETIME2(7)   = NULL,
    @ManagerKeyRefreshedUtc     DATETIME2(7)   = NULL,
    @OnboardingId               NVARCHAR(100)  = NULL,
    @OnboardingStatus           NVARCHAR(100)  = NULL,
    @OnboardingUrl              NVARCHAR(2000) = NULL,
    @OnboardingEmail            NVARCHAR(255)  = NULL,
    @OnboardingStartedUtc       DATETIME2(7)   = NULL,
    @OnboardingStatusCheckedUtc DATETIME2(7)   = NULL,
    @UseV2ForSync               BIT            = 0,
    @CreatedUtc                 DATETIME2(7),
    @ModifiedUtc                DATETIME2(7)   = NULL
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.TenantGoDutchManagedIntegrations
    SET ManagerKeyEncrypted        = @ManagerKeyEncrypted,
        ManagerKeyStatus           = @ManagerKeyStatus,
        ManagerExternalId          = @ManagerExternalId,
        ManagerCreatedUtc          = @ManagerCreatedUtc,
        ManagerKeyRefreshedUtc     = @ManagerKeyRefreshedUtc,
        OnboardingId               = @OnboardingId,
        OnboardingStatus           = @OnboardingStatus,
        OnboardingUrl              = @OnboardingUrl,
        OnboardingEmail            = @OnboardingEmail,
        OnboardingStartedUtc       = @OnboardingStartedUtc,
        OnboardingStatusCheckedUtc = @OnboardingStatusCheckedUtc,
        UseV2ForSync               = @UseV2ForSync,
        ModifiedUtc                = @ModifiedUtc
    WHERE TenantId = @TenantId;

    IF @@ROWCOUNT = 0
    BEGIN
        INSERT INTO dbo.TenantGoDutchManagedIntegrations
        (
            Id, TenantId,
            ManagerKeyEncrypted, ManagerKeyStatus, ManagerExternalId, ManagerCreatedUtc, ManagerKeyRefreshedUtc,
            OnboardingId, OnboardingStatus, OnboardingUrl, OnboardingEmail, OnboardingStartedUtc, OnboardingStatusCheckedUtc,
            UseV2ForSync, CreatedUtc, ModifiedUtc
        )
        VALUES
        (
            @Id, @TenantId,
            @ManagerKeyEncrypted, @ManagerKeyStatus, @ManagerExternalId, @ManagerCreatedUtc, @ManagerKeyRefreshedUtc,
            @OnboardingId, @OnboardingStatus, @OnboardingUrl, @OnboardingEmail, @OnboardingStartedUtc, @OnboardingStatusCheckedUtc,
            @UseV2ForSync, @CreatedUtc, @ModifiedUtc
        );
    END
END
GO
