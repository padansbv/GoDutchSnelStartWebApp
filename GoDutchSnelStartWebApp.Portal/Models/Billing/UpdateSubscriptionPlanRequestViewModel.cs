namespace GoDutchSnelStartWebApp.Portal.Models.Billing;

public sealed class UpdateSubscriptionPlanRequestViewModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string BillingInterval { get; set; } = "Monthly";
    public Guid? SnelStartArtikelOmzetgroepId { get; set; }
    public bool IsActive { get; set; }
}
