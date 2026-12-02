namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class CreateSubscriptionInvoiceRequest
{
    public Guid TenantId { get; set; }
    public Guid SubscriptionPlanId { get; set; }
    public Guid VerkoopOrderSjabloonId { get; set; }

    /// <summary>
    /// Vrije omschrijving op de factuurregel, bv. "Abonnement november 2026". Verplicht:
    /// geen automatische periode-afleiding in deze (handmatige) fase.
    /// </summary>
    public string Description { get; set; } = string.Empty;
}
