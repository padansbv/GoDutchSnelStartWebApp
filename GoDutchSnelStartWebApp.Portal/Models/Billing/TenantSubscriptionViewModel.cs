namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class TenantSubscriptionViewModel
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SubscriptionPlanId { get; set; }
    public string? SubscriptionPlanName { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime StartDateUtc { get; set; }
    public DateTime? NextInvoiceDateUtc { get; set; }
    public DateTime CreatedUtc { get; set; }
}
