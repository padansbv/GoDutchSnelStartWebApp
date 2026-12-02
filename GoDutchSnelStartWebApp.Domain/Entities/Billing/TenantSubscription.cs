using GoDutchSnelStartWebApp.Domain.Enums;

namespace GoDutchSnelStartWebApp.Domain.Entities.Billing;

public sealed class TenantSubscription
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
    public Guid SubscriptionPlanId { get; set; }

    public TenantSubscriptionStatus Status { get; set; } = TenantSubscriptionStatus.Active;

    public DateTime StartDateUtc { get; set; }

    /// <summary>
    /// Volgende geplande facturatiedatum. Nu nog niet door een achtergrondtaak gelezen
    /// (facturatie is in deze fase handmatig), wel al bijgehouden zodat automatische
    /// facturatie later zonder schemawijziging kan worden toegevoegd.
    /// </summary>
    public DateTime? NextInvoiceDateUtc { get; set; }

    public DateTime CreatedUtc { get; init; }
    public DateTime? ModifiedUtc { get; set; }
}
