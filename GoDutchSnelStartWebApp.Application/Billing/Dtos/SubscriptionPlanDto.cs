namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class SubscriptionPlanDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string BillingInterval { get; set; } = "Monthly";
    public Guid? SnelStartArtikelId { get; set; }
    public Guid? SnelStartArtikelOmzetgroepId { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? ModifiedUtc { get; set; }
}
