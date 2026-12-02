-- Koppeling van een tenant als debiteur ("relatie") in Padans' eigen SnelStart-administratie,
-- t.b.v. abonnementsfacturatie. Losstaand van TenantSnelStartConnection (die gaat over de
-- boekhouding vàn de tenant zelf).
ALTER TABLE dbo.Tenants ADD SnelStartRelatieId UNIQUEIDENTIFIER NULL;
GO

CREATE OR ALTER PROCEDURE dbo.Tenants_GetAll
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, Name, CustomerCode, CompanyName, ContactName, Email, Phone,
           Address, PostalCode, City, KvkNumber, DefaultIban,
           GoDutchEnabled, MyPosEnabled,
           Status, IsActive, TrialStartsUtc, TrialEndsUtc,
           OnboardingCompletedUtc, CreatedUtc, ModifiedUtc, SnelStartRelatieId
    FROM dbo.Tenants
    ORDER BY Name;
END
GO

CREATE OR ALTER PROCEDURE dbo.Tenants_GetById
    @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, Name, CustomerCode, CompanyName, ContactName, Email, Phone,
           Address, PostalCode, City, KvkNumber, DefaultIban,
           GoDutchEnabled, MyPosEnabled,
           Status, IsActive, TrialStartsUtc, TrialEndsUtc,
           OnboardingCompletedUtc, CreatedUtc, ModifiedUtc, SnelStartRelatieId
    FROM dbo.Tenants
    WHERE Id = @Id;
END
GO

CREATE OR ALTER PROCEDURE dbo.Tenants_GetByEmail
    @Email NVARCHAR(255)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP 1 Id, Name, CustomerCode, DefaultIban, IsActive, CreatedUtc, ModifiedUtc,
                 CompanyName, ContactName, Email, Phone, Status,
                 TrialStartsUtc, TrialEndsUtc, GoDutchEnabled, MyPosEnabled,
                 Address, PostalCode, City, KvkNumber, OnboardingCompletedUtc, SnelStartRelatieId
    FROM dbo.Tenants
    WHERE Email = @Email AND IsActive = 1;
END
GO

CREATE OR ALTER PROCEDURE dbo.Tenants_SetSnelStartRelatieId
    @Id UNIQUEIDENTIFIER,
    @SnelStartRelatieId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Tenants
    SET SnelStartRelatieId = @SnelStartRelatieId,
        ModifiedUtc = GETUTCDATE()
    WHERE Id = @Id;
END
GO
