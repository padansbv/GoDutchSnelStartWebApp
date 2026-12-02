using GoDutchSnelStartWebApp.Application.Billing.Dtos;

namespace GoDutchSnelStartWebApp.Application.Billing.Interfaces;

public interface ISnelStartBillingConnectionService
{
    Task<SnelStartBillingConnectionDto?> GetAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(UpdateSnelStartBillingConnectionRequest request, CancellationToken cancellationToken = default);
}
