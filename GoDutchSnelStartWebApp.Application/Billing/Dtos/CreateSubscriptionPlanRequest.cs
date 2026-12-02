namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class CreateSubscriptionPlanRequest
{
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string BillingInterval { get; set; } = "Monthly";
    public Guid? SnelStartArtikelOmzetgroepId { get; set; }
    public bool IsActive { get; set; } = true;
}
