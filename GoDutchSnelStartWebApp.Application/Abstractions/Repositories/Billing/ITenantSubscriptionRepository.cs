using GoDutchSnelStartWebApp.Domain.Entities.Billing;

namespace GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;

public interface ITenantSubscriptionRepository
{
    Task<IReadOnlyList<TenantSubscription>> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<TenantSubscription?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task CreateAsync(TenantSubscription subscription, CancellationToken cancellationToken = default);
    Task UpdateAsync(TenantSubscription subscription, CancellationToken cancellationToken = default);
}
