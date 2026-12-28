namespace GoDutchSnelStartWebApp.Portal.Models;

public sealed class GoDutchManagedIntegrationViewModel
{
    public Guid TenantId { get; set; }
    public bool V2Configured { get; set; }
    public bool HasManager { get; set; }
    public string? ManagerKeyStatus { get; set; }
    public DateTime? ManagerCreatedUtc { get; set; }
    public DateTime? ManagerKeyRefreshedUtc { get; set; }
    public string? ManagerSignupUrl { get; set; }
    public string? OnboardingId { get; set; }
    public string? OnboardingStatus { get; set; }
    public string? OnboardingUrl { get; set; }
    public string? OnboardingEmail { get; set; }
    public DateTime? OnboardingStartedUtc { get; set; }
    public DateTime? OnboardingStatusCheckedUtc { get; set; }
    public bool UseV2ForSync { get; set; }
}

public sealed class StartGoDutchOnboardingRequestViewModel
{
    public string? Email { get; set; }
    public bool SendInvitation { get; set; }
    public bool Restart { get; set; }
}

public sealed class SetGoDutchUseV2ForSyncRequestViewModel
{
    public bool Enabled { get; set; }
}

public sealed class CreateGoDutchManagerOnlyRequestViewModel
{
    public string? Email { get; set; }
}
