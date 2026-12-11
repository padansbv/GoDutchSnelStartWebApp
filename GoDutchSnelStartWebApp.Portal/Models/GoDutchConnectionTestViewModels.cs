namespace GoDutchSnelStartWebApp.Portal.Models;

/// <summary>Resultaat van de v1-verbindingstest per tenant.</summary>
public sealed class GoDutchConnectionTestResultViewModel
{
    public bool Success { get; set; }
    public int? StatusCode { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? ApiBaseUrl { get; set; }
    public DateTime TestedUtc { get; set; }
}

/// <summary>Resultaat van de v2-partnerverbindingstest (beheerder-only).</summary>
public sealed class GoDutchPartnerConnectionTestViewModel
{
    public bool Success { get; set; }
    public string Stage { get; set; } = string.Empty;
    public string? ApiBaseUrl { get; set; }
    public int? StatusCode { get; set; }
    public string? Message { get; set; }
    public string? TokenScope { get; set; }
    public DateTimeOffset? TokenExpiresAtUtc { get; set; }
    public string? PartnerName { get; set; }
    public string? PartnerType { get; set; }
    public List<string> Capabilities { get; set; } = new();
}
