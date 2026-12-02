namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class SubscriptionInvoiceRunViewModel
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid SubscriptionPlanId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public Guid? SnelStartVerkoopOrderId { get; set; }
    public Guid? SnelStartVerkoopFactuurId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
}
