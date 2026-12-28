using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Interfaces;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// Router die per tenant kiest tussen GoDutch v1 (Basic Auth) en v2 (Partner-API met manager-scoped
/// token) voor de bankrekeninglookup, op basis van <c>TenantGoDutchManagedIntegration.UseV2ForSync</c>.
/// <see cref="TestConnectionAsync"/> blijft bewust altijd v1 testen: die knop test expliciet de
/// opgeslagen v1-gegevens, ongeacht welke versie de sync gebruikt.
/// </summary>
public sealed class GoDutchAccountLookupRouter : IGoDutchAccountLookupService
{
    private readonly GoDutchAccountLookupService _v1;
    private readonly GoDutchAccountLookupServiceV2 _v2;
    private readonly ITenantGoDutchManagedIntegrationRepository _managedIntegrationRepository;
    private readonly ISecretEncryptionService _encryptionService;
    private readonly ILogger<GoDutchAccountLookupRouter> _logger;

    public GoDutchAccountLookupRouter(
        GoDutchAccountLookupService v1,
        GoDutchAccountLookupServiceV2 v2,
        ITenantGoDutchManagedIntegrationRepository managedIntegrationRepository,
        ISecretEncryptionService encryptionService,
        ILogger<GoDutchAccountLookupRouter> logger)
    {
        _v1 = v1;
        _v2 = v2;
        _managedIntegrationRepository = managedIntegrationRepository;
        _encryptionService = encryptionService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<GoDutchAccountLookupDto>> GetAccountsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var managerKey = await TryGetActiveV2ManagerKeyAsync(tenantId, cancellationToken);

        return managerKey is not null
            ? await _v2.GetAccountsAsync(tenantId, managerKey, cancellationToken)
            : await _v1.GetAccountsAsync(tenantId, cancellationToken);
    }

    public Task<GoDutchConnectionTestResultDto> TestConnectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        _v1.TestConnectionAsync(tenantId, cancellationToken);

    private async Task<string?> TryGetActiveV2ManagerKeyAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var integration = await _managedIntegrationRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        if (integration is null || !integration.UseV2ForSync || !integration.HasActiveManager)
        {
            return null;
        }

        var key = _encryptionService.Decrypt(integration.ManagerKeyEncrypted);
        if (string.IsNullOrWhiteSpace(key))
        {
            _logger.LogError(
                "GoDutch v2 manager-key van tenant {TenantId} kon niet worden ontsleuteld; val terug op v1 voor deze aanroep.",
                tenantId);
            return null;
        }

        return key;
    }
}
