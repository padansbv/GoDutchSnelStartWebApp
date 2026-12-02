using GoDutchSnelStartWebApp.Domain.Enums;

namespace GoDutchSnelStartWebApp.Domain.Entities.Billing;

public sealed class SubscriptionPlan
{
    public Guid Id { get; init; }

    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public SubscriptionBillingInterval BillingInterval { get; set; } = SubscriptionBillingInterval.Monthly;

    /// <summary>
    /// Id van het verkoopartikel in Padans' eigen SnelStart-administratie (facturatie),
    /// gevuld zodra het plan naar SnelStart is gepusht.
    /// </summary>
    public Guid? SnelStartArtikelId { get; set; }

    /// <summary>
    /// Omzetgroep waarmee het artikel in SnelStart wordt aangemaakt (bepaalt o.a. de btw-afhandeling
    /// bij facturatie). Verplicht om het artikel te kunnen pushen.
    /// </summary>
    public Guid? SnelStartArtikelOmzetgroepId { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedUtc { get; init; }
    public DateTime? ModifiedUtc { get; set; }
}
