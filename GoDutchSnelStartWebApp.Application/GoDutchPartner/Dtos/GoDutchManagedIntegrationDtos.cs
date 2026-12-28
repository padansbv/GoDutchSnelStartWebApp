namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

/// <summary>Status van de GoDutch v2-koppeling van een tenant. Bevat nooit de manager-key.</summary>
public sealed class GoDutchManagedIntegrationStatusDto
{
    public Guid TenantId { get; init; }

    /// <summary>Zijn de app-brede v2-credentials (GoDutchGlobal) geconfigureerd?</summary>
    public bool V2Configured { get; init; }

    public bool HasManager { get; init; }

    /// <summary>"Active", "Expired" of null (nog geen manager).</summary>
    public string? ManagerKeyStatus { get; init; }

    public DateTime? ManagerCreatedUtc { get; init; }
    public DateTime? ManagerKeyRefreshedUtc { get; init; }

    /// <summary>Link waarmee de manager zijn eigen GoDutch-banking-identiteit koppelt.</summary>
    public string? ManagerSignupUrl { get; init; }

    public string? OnboardingId { get; init; }

    /// <summary>Ruwe status zoals GoDutch hem teruggeeft.</summary>
    public string? OnboardingStatus { get; init; }

    public string? OnboardingUrl { get; init; }
    public string? OnboardingEmail { get; init; }
    public DateTime? OnboardingStartedUtc { get; init; }
    public DateTime? OnboardingStatusCheckedUtc { get; init; }

    public bool UseV2ForSync { get; init; }
}

public sealed class StartGoDutchOnboardingRequest
{
    /// <summary>E-mailadres van de klant; leeg = e-mailadres van de tenant.</summary>
    public string? Email { get; init; }

    /// <summary>Laat GoDutch de onboarding-link zelf naar de klant mailen.</summary>
    public bool SendInvitation { get; init; }

    /// <summary>Opnieuw starten terwijl er al een onboarding bestaat.</summary>
    public bool Restart { get; init; }
}

public sealed record GoDutchManagerKeyRefreshSummary(int Checked, int Refreshed, int NotYetDue, int Expired, int Failed);

public sealed class SetGoDutchUseV2ForSyncRequest
{
    public bool Enabled { get; init; }
}

/// <summary>
/// Maakt alleen een manager aan (geen onboarding) — voor bestaande v1-klanten die niet opnieuw
/// hoeven te onboarden bij GoDutch. De klant moet de manager daarna zelf, handmatig in de
/// GoDutch-app, als member met betaalrechten uitnodigen.
/// </summary>
public sealed class CreateGoDutchManagerOnlyRequest
{
    /// <summary>E-mailadres van de manager bij GoDutch; leeg = e-mailadres van de tenant. Moet uniek
    /// zijn binnen ons partneraccount.</summary>
    public string? Email { get; init; }
}
