using GoDutchSnelStartWebApp.Domain.Entities.Billing;

namespace GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;

public interface ISubscriptionInvoiceRunRepository
{
    Task<IReadOnlyList<SubscriptionInvoiceRun>> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task CreateAsync(SubscriptionInvoiceRun run, CancellationToken cancellationToken = default);
}
