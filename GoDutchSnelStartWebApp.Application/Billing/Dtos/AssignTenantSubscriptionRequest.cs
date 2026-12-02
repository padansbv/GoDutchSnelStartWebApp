namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class AssignTenantSubscriptionRequest
{
    public Guid TenantId { get; set; }
    public Guid SubscriptionPlanId { get; set; }
}
