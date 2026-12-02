using GoDutchSnelStartWebApp.Application.ConnectivityTests.Dtos;

namespace GoDutchSnelStartWebApp.Application.ConnectivityTests.Interfaces;

public interface IConnectionTestService
{
    Task<ConnectionTestResultDto> TestSnelStartAsync(
        Guid tenantId,
        Guid bankAccountId,
        CancellationToken cancellationToken = default);

    Task<ConnectionTestResultDto> TestTenantSnelStartConnectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Test de eenmalige, systeembrede SnelStart-koppeling voor abonnementsfacturatie
    /// (Padans' eigen administratie, los van tenant-koppelingen).
    /// </summary>
    Task<ConnectionTestResultDto> TestSnelStartBillingConnectionAsync(
        CancellationToken cancellationToken = default);
}
