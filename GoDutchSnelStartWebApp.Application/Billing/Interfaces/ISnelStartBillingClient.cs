using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Domain.Entities;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;

namespace GoDutchSnelStartWebApp.Application.Billing.Interfaces;

/// <summary>
/// Praat met Padans' eigen SnelStart-administratie (abonnementsfacturatie), via de eenmalige,
/// systeembrede koppeling in <see cref="Domain.Entities.Billing.SnelStartBillingConnection"/>.
/// Losstaand van ISnelStartLookupService, dat tenant-eigen administraties bedient.
/// </summary>
public interface ISnelStartBillingClient
{
    Task<IReadOnlyList<SnelStartOmzetgroepLookupDto>> GetArtikelOmzetgroepenAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SnelStartVerkoopOrderSjabloonLookupDto>> GetVerkoopOrderSjablonenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Maakt het artikel voor dit plan aan in SnelStart als dat nog niet is gebeurd.
    /// Retourneert het (bestaande of nieuwe) SnelStart-artikel-id.
    /// </summary>
    Task<Guid> EnsureArtikelAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Maakt de tenant als debiteur ("relatie") aan in SnelStart als dat nog niet is gebeurd.
    /// Retourneert het (bestaande of nieuwe) SnelStart-relatie-id.
    /// </summary>
    Task<Guid> EnsureRelatieAsync(Tenant tenant, CancellationToken cancellationToken = default);

    /// <summary>
    /// Maakt een verkooporder aan en zet die direct door naar factuur (SnelStart past daarbij
    /// automatisch het gekozen sjabloon toe).
    /// </summary>
    Task<SnelStartInvoiceResult> CreateInvoiceAsync(
        Guid relatieId,
        Guid artikelId,
        decimal prijs,
        string omschrijving,
        Guid verkoopOrderSjabloonId,
        CancellationToken cancellationToken = default);
}
