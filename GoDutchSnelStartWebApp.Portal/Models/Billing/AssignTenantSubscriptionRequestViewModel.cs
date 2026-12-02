namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class AssignTenantSubscriptionRequestViewModel
{
    public Guid TenantId { get; set; }
    public Guid SubscriptionPlanId { get; set; }
}
