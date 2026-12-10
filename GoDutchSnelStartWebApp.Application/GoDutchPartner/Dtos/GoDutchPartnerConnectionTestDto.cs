namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

public sealed class GoDutchPartnerConnectionTestDto
{
    public bool Success { get; init; }

    /// <summary>Welke stap faalde of slaagde: "config", "token" of "partners/me".</summary>
    public string Stage { get; init; } = string.Empty;

    public int? StatusCode { get; init; }

    public string? Message { get; init; }

    public string? TokenScope { get; init; }

    public DateTimeOffset? TokenExpiresAtUtc { get; init; }

    /// <summary>Ruwe JSON van GET /api/v2/partners/me (vorm nog niet gedocumenteerd).</summary>
    public string? PartnerProfileJson { get; init; }
}
