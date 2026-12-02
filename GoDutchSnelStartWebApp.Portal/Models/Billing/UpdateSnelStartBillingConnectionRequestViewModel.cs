namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class UpdateSnelStartBillingConnectionRequestViewModel
{
    public string AuthUrl { get; set; } = "https://auth.snelstart.nl/b2b/token";
    public string ApiBaseUrl { get; set; } = "https://b2bapi.snelstart.nl/v2";
    public string? AdministrationName { get; set; }
    public string? ClientKey { get; set; }
    public bool IsActive { get; set; }
}
