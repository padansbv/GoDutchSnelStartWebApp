using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Dtos;

namespace GoDutchSnelStartWebApp.Application.GoDutchAccounts.Interfaces;

public interface IGoDutchAccountLookupService
{
    Task<IReadOnlyList<GoDutchAccountLookupDto>> GetAccountsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Read-only test van de opgeslagen v1-gegevens (GET api/accounts). Gooit geen exceptie bij een
    /// mislukte verbinding maar geeft die terug in het resultaat. Werkt ook als de koppeling op inactief staat.
    /// </summary>
    Task<GoDutchConnectionTestResultDto> TestConnectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);
}
