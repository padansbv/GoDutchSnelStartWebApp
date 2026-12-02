namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class CreateSubscriptionInvoiceRequestViewModel
{
    public Guid TenantId { get; set; }
    public Guid SubscriptionPlanId { get; set; }
    public Guid VerkoopOrderSjabloonId { get; set; }
    public string Description { get; set; } = string.Empty;
}
