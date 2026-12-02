namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class UpdateSnelStartBillingConnectionRequest
{
    public string AuthUrl { get; set; } = string.Empty;
    public string ApiBaseUrl { get; set; } = string.Empty;
    public string? AdministrationName { get; set; }

    /// <summary>
    /// Alleen meesturen als de sleutel gewijzigd moet worden; leeg laten behoudt de bestaande.
    /// </summary>
    public string? ClientKey { get; set; }

    public bool IsActive { get; set; }
}
