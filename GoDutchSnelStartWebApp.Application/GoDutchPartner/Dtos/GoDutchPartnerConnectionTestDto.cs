namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

public sealed class GoDutchPartnerConnectionTestDto
{
    public bool Success { get; init; }

    /// <summary>Welke stap faalde of slaagde: "config", "token" of "partners/me".</summary>
    public string Stage { get; init; } = string.Empty;

    public string? ApiBaseUrl { get; init; }

    public int? StatusCode { get; init; }

    public string? Message { get; init; }

    public string? TokenScope { get; init; }

    public DateTimeOffset? TokenExpiresAtUtc { get; init; }

    public string? PartnerName { get; init; }

    /// <summary>Bv. "INTEGRATION".</summary>
    public string? PartnerType { get; init; }

    /// <summary>Bv. ["onboarding"]. Bepaalt welke endpoints het partneraccount mag gebruiken.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();
}
