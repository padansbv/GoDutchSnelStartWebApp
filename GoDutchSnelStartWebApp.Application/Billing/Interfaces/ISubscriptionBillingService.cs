using GoDutchSnelStartWebApp.Application.Billing.Dtos;

namespace GoDutchSnelStartWebApp.Application.Billing.Interfaces;

public interface ISubscriptionBillingService
{
    /// <summary>
    /// Koppelt de tenant als debiteur ("relatie") in SnelStart, als dat nog niet is gebeurd.
    /// Retourneert het SnelStart-relatie-id.
    /// </summary>
    Task<Guid> LinkTenantAsDebtorAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SnelStartVerkoopOrderSjabloonLookupDto>> GetVerkoopOrderSjablonenAsync(CancellationToken cancellationToken = default);

    Task<SubscriptionInvoiceRunDto> CreateInvoiceAsync(CreateSubscriptionInvoiceRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SubscriptionInvoiceRunDto>> GetInvoiceHistoryAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
