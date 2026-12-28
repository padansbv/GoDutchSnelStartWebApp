using GoDutchSnelStartWebApp.Domain.Enums;

namespace GoDutchSnelStartWebApp.Domain.Entities;

/// <summary>
/// GoDutch Partner-API v2 "managed integration" voor één tenant: een GoDutch-manager (met
/// manager_key) plus de onboarding die aan die manager is toegeschreven. Staat los van de
/// v1-koppeling (<see cref="TenantGoDutchConnection"/>); de sync gebruikt v2 pas als
/// <see cref="UseV2ForSync"/> aan staat.
/// </summary>
public sealed class TenantGoDutchManagedIntegration
{
    private TenantGoDutchManagedIntegration() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }

    public string? ManagerKeyEncrypted { get; private set; }
    public GoDutchManagerKeyStatus? ManagerKeyStatus { get; private set; }
    public string? ManagerExternalId { get; private set; }
    public DateTime? ManagerCreatedUtc { get; private set; }
    public DateTime? ManagerKeyRefreshedUtc { get; private set; }

    /// <summary>
    /// Link waarmee de manager zijn eigen GoDutch-banking-identiteit koppelt (uit de
    /// manager-aanmaak-respons). Niet geheim zoals <see cref="ManagerKeyEncrypted"/>, maar wel
    /// alleen bruikbaar door de manager zelf.
    /// </summary>
    public string? ManagerSignupUrl { get; private set; }

    public string? OnboardingId { get; private set; }
    public string? OnboardingStatus { get; private set; }
    public string? OnboardingUrl { get; private set; }
    public string? OnboardingEmail { get; private set; }
    public DateTime? OnboardingStartedUtc { get; private set; }
    public DateTime? OnboardingStatusCheckedUtc { get; private set; }

    public bool UseV2ForSync { get; private set; }

    public DateTime CreatedUtc { get; private set; }
    public DateTime? ModifiedUtc { get; private set; }

    public bool HasActiveManager =>
        !string.IsNullOrWhiteSpace(ManagerKeyEncrypted) && ManagerKeyStatus == GoDutchManagerKeyStatus.Active;

    public bool HasOnboarding => !string.IsNullOrWhiteSpace(OnboardingId);

    public static TenantGoDutchManagedIntegration Create(Guid tenantId, DateTime nowUtc)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId is verplicht.", nameof(tenantId));
        }

        return new TenantGoDutchManagedIntegration
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CreatedUtc = nowUtc
        };
    }

    public static TenantGoDutchManagedIntegration Reconstitute(
        Guid id,
        Guid tenantId,
        string? managerKeyEncrypted,
        GoDutchManagerKeyStatus? managerKeyStatus,
        string? managerExternalId,
        DateTime? managerCreatedUtc,
        DateTime? managerKeyRefreshedUtc,
        string? managerSignupUrl,
        string? onboardingId,
        string? onboardingStatus,
        string? onboardingUrl,
        string? onboardingEmail,
        DateTime? onboardingStartedUtc,
        DateTime? onboardingStatusCheckedUtc,
        bool useV2ForSync,
        DateTime createdUtc,
        DateTime? modifiedUtc)
    {
        return new TenantGoDutchManagedIntegration
        {
            Id = id,
            TenantId = tenantId,
            ManagerKeyEncrypted = managerKeyEncrypted,
            ManagerKeyStatus = managerKeyStatus,
            ManagerExternalId = managerExternalId,
            ManagerCreatedUtc = managerCreatedUtc,
            ManagerKeyRefreshedUtc = managerKeyRefreshedUtc,
            ManagerSignupUrl = managerSignupUrl,
            OnboardingId = onboardingId,
            OnboardingStatus = onboardingStatus,
            OnboardingUrl = onboardingUrl,
            OnboardingEmail = onboardingEmail,
            OnboardingStartedUtc = onboardingStartedUtc,
            OnboardingStatusCheckedUtc = onboardingStatusCheckedUtc,
            UseV2ForSync = useV2ForSync,
            CreatedUtc = createdUtc,
            ModifiedUtc = modifiedUtc
        };
    }

    /// <summary>Nieuw aangemaakte manager vastleggen (vervangt een eventuele verlopen manager).</summary>
    public void SetManager(string managerKeyEncrypted, string? externalId, string? signupUrl, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(managerKeyEncrypted))
        {
            throw new ArgumentException("Versleutelde manager-key is verplicht.", nameof(managerKeyEncrypted));
        }

        ManagerKeyEncrypted = managerKeyEncrypted;
        ManagerKeyStatus = GoDutchManagerKeyStatus.Active;
        ManagerExternalId = externalId;
        ManagerSignupUrl = signupUrl;
        ManagerCreatedUtc = nowUtc;
        ManagerKeyRefreshedUtc = null;
        ModifiedUtc = nowUtc;
    }

    public void ReplaceManagerKey(string managerKeyEncrypted, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(managerKeyEncrypted))
        {
            throw new ArgumentException("Versleutelde manager-key is verplicht.", nameof(managerKeyEncrypted));
        }

        ManagerKeyEncrypted = managerKeyEncrypted;
        ManagerKeyStatus = GoDutchManagerKeyStatus.Active;
        ManagerKeyRefreshedUtc = nowUtc;
        ModifiedUtc = nowUtc;
    }

    public void MarkManagerKeyExpired(DateTime nowUtc)
    {
        ManagerKeyStatus = GoDutchManagerKeyStatus.Expired;
        ModifiedUtc = nowUtc;
    }

    public void StartOnboarding(string onboardingId, string? status, string? url, string email, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(onboardingId))
        {
            throw new ArgumentException("Onboarding-id is verplicht.", nameof(onboardingId));
        }

        OnboardingId = onboardingId;
        OnboardingStatus = status;
        OnboardingUrl = url;
        OnboardingEmail = email;
        OnboardingStartedUtc = nowUtc;
        OnboardingStatusCheckedUtc = nowUtc;
        ModifiedUtc = nowUtc;
    }

    /// <summary>Zet of de sync voor deze tenant v2 gebruikt i.p.v. v1. Vereist een actieve manager.</summary>
    public void SetUseV2ForSync(bool enabled, DateTime nowUtc)
    {
        if (enabled && !HasActiveManager)
        {
            throw new InvalidOperationException(
                "Sync kan pas naar v2 gezet worden als er een actieve GoDutch-manager is.");
        }

        UseV2ForSync = enabled;
        ModifiedUtc = nowUtc;
    }

    public void UpdateOnboardingStatus(string? status, string? url, DateTime nowUtc)
    {
        if (!HasOnboarding)
        {
            throw new InvalidOperationException("Er is nog geen onboarding gestart.");
        }

        OnboardingStatus = status;

        // GoDutch kan de url weglaten in latere statussen; laatst bekende link bewaren.
        if (!string.IsNullOrWhiteSpace(url))
        {
            OnboardingUrl = url;
        }

        OnboardingStatusCheckedUtc = nowUtc;
        ModifiedUtc = nowUtc;
    }
}
