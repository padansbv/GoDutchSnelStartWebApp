namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class SnelStartBillingConnectionDto
{
    public string AuthUrl { get; set; } = string.Empty;
    public string ApiBaseUrl { get; set; } = string.Empty;
    public string? AdministrationName { get; set; }
    public bool HasClientKey { get; set; }
    public bool IsActive { get; set; }
    public DateTime? ModifiedUtc { get; set; }
}
