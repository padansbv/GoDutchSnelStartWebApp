using GoDutchSnelStartWebApp.Domain.Entities.Billing;

namespace GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;

public interface ISubscriptionPlanRepository
{
    Task<IReadOnlyList<SubscriptionPlan>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<SubscriptionPlan?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task CreateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default);
    Task UpdateAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default);
    Task SetSnelStartArtikelIdAsync(Guid id, Guid snelStartArtikelId, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
