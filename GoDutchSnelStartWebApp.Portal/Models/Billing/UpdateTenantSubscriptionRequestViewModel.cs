namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class UpdateTenantSubscriptionRequestViewModel
{
    public Guid Id { get; set; }
    public Guid SubscriptionPlanId { get; set; }
    public string Status { get; set; } = "Active";
}
