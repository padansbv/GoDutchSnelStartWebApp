using GoDutchSnelStartWebApp.Domain.Entities.Billing;

namespace GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;

public interface ISnelStartBillingConnectionRepository
{
    Task<SnelStartBillingConnection?> GetAsync(CancellationToken cancellationToken = default);
    Task UpsertAsync(SnelStartBillingConnection connection, CancellationToken cancellationToken = default);
}
