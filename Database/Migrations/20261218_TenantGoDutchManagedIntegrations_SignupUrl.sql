-- GoDutch v2: manager-aanmaak geeft ook een signup_url terug (link waarmee de manager zijn eigen
-- GoDutch-banking-identiteit koppelt). Die hadden we nog niet opgeslagen; nodig voor het
-- bestaande-klant-migratiepad (manager aanmaken zonder onboarding, zie CreateManagerOnlyAsync).

IF NOT EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID('dbo.TenantGoDutchManagedIntegrations')
      AND name = 'ManagerSignupUrl'
)
BEGIN
    ALTER TABLE dbo.TenantGoDutchManagedIntegrations
        ADD ManagerSignupUrl NVARCHAR(2000) NULL;
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantGoDutchManagedIntegrations_GetByTenantId
    @TenantId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, TenantId,
           ManagerKeyEncrypted, ManagerKeyStatus, ManagerExternalId, ManagerCreatedUtc, ManagerKeyRefreshedUtc,
           ManagerSignupUrl,
           OnboardingId, OnboardingStatus, OnboardingUrl, OnboardingEmail, OnboardingStartedUtc, OnboardingStatusCheckedUtc,
           UseV2ForSync, CreatedUtc, ModifiedUtc
    FROM dbo.TenantGoDutchManagedIntegrations
    WHERE TenantId = @TenantId;
END
GO

CREATE OR ALTER PROCEDURE dbo.TenantGoDutchManagedIntegrations_GetWithActiveManagerKey
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, TenantId,
           ManagerKeyEncrypted, ManagerKeyStatus, ManagerExternalId, ManagerCreatedUtc, ManagerKeyRefreshedUtc,
           ManagerSignupUrl,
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
    @ManagerSignupUrl           NVARCHAR(2000) = NULL,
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
        ManagerSignupUrl           = @ManagerSignupUrl,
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
            ManagerSignupUrl,
            OnboardingId, OnboardingStatus, OnboardingUrl, OnboardingEmail, OnboardingStartedUtc, OnboardingStatusCheckedUtc,
            UseV2ForSync, CreatedUtc, ModifiedUtc
        )
        VALUES
        (
            @Id, @TenantId,
            @ManagerKeyEncrypted, @ManagerKeyStatus, @ManagerExternalId, @ManagerCreatedUtc, @ManagerKeyRefreshedUtc,
            @ManagerSignupUrl,
            @OnboardingId, @OnboardingStatus, @OnboardingUrl, @OnboardingEmail, @OnboardingStartedUtc, @OnboardingStatusCheckedUtc,
            @UseV2ForSync, @CreatedUtc, @ModifiedUtc
        );
    END
END
GO
