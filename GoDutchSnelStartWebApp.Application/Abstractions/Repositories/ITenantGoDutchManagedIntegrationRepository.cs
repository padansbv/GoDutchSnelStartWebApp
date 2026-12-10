using GoDutchSnelStartWebApp.Domain.Entities;

namespace GoDutchSnelStartWebApp.Application.Abstractions.Repositories;

public interface ITenantGoDutchManagedIntegrationRepository
{
    Task<TenantGoDutchManagedIntegration?> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TenantGoDutchManagedIntegration>> GetWithActiveManagerKeyAsync(CancellationToken cancellationToken = default);

    /// <summary>Insert of update op TenantId.</summary>
    Task UpsertAsync(TenantGoDutchManagedIntegration integration, CancellationToken cancellationToken = default);
}
