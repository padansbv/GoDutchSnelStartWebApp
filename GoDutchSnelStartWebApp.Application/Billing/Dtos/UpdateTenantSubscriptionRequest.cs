namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class UpdateTenantSubscriptionRequest
{
    public Guid Id { get; set; }
    public Guid SubscriptionPlanId { get; set; }
    public string Status { get; set; } = "Active";
}
