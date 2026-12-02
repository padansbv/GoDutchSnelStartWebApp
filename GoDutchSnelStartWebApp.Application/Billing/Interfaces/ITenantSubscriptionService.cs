using GoDutchSnelStartWebApp.Application.Billing.Dtos;

namespace GoDutchSnelStartWebApp.Application.Billing.Interfaces;

public interface ITenantSubscriptionService
{
    Task<IReadOnlyList<TenantSubscriptionDto>> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<Guid> AssignAsync(AssignTenantSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task UpdateAsync(UpdateTenantSubscriptionRequest request, CancellationToken cancellationToken = default);
}
