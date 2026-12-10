using System.Text.Json;

namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

public sealed class CreateGoDutchOnboardingRequest
{
    /// <summary>"company" of "individual".</summary>
    public string Type { get; init; } = "company";

    /// <summary>Onze eigen referentie (max 255); wij gebruiken de TenantId.</summary>
    public string? ExternalReference { get; init; }

    /// <summary>Verplicht: de onboarding wordt aan dit e-mailadres gebonden.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Laat GoDutch de onboarding-link ook zelf mailen.</summary>
    public bool SendInvitation { get; init; }
}

public sealed class GoDutchOnboardingDto
{
    /// <summary>public_id van de onboarding.</summary>
    public string Id { get; init; } = string.Empty;
    public string? ExternalReference { get; init; }
    public string? Type { get; init; }
    public string? Status { get; init; }
    public string? OnboardingUrl { get; init; }
    public string? AccountHolderStatus { get; init; }
    public string? KvkNumber { get; init; }
    public JsonElement? Errors { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
}
