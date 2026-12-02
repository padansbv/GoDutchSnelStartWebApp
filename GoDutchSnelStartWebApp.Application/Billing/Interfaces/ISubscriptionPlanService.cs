using GoDutchSnelStartWebApp.Application.Billing.Dtos;

namespace GoDutchSnelStartWebApp.Application.Billing.Interfaces;

public interface ISubscriptionPlanService
{
    Task<IReadOnlyList<SubscriptionPlanDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<SubscriptionPlanDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid> CreateAsync(CreateSubscriptionPlanRequest request, CancellationToken cancellationToken = default);
    Task UpdateAsync(UpdateSubscriptionPlanRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pusht het artikel voor dit plan naar SnelStart (idempotent: als er al een artikel-id staat,
    /// wordt die teruggegeven zonder opnieuw aan te maken).
    /// </summary>
    Task<SubscriptionPlanDto> PushToSnelStartAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SnelStartOmzetgroepLookupDto>> GetArtikelOmzetgroepenAsync(CancellationToken cancellationToken = default);
}
