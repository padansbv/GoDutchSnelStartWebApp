using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.GoDutchTransactions.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchTransactions.Interfaces;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// Router die per tenant kiest tussen GoDutch v1 (Basic Auth) en v2 (Partner-API met manager-scoped
/// token) voor het ophalen van transacties, op basis van
/// <c>TenantGoDutchManagedIntegration.UseV2ForSync</c>.
/// </summary>
public sealed class GoDutchTransactionRouter : IGoDutchTransactionService
{
    private readonly GoDutchTransactionService _v1;
    private readonly GoDutchTransactionServiceV2 _v2;
    private readonly ITenantGoDutchManagedIntegrationRepository _managedIntegrationRepository;
    private readonly ISecretEncryptionService _encryptionService;
    private readonly ILogger<GoDutchTransactionRouter> _logger;

    public GoDutchTransactionRouter(
        GoDutchTransactionService v1,
        GoDutchTransactionServiceV2 v2,
        ITenantGoDutchManagedIntegrationRepository managedIntegrationRepository,
        ISecretEncryptionService encryptionService,
        ILogger<GoDutchTransactionRouter> logger)
    {
        _v1 = v1;
        _v2 = v2;
        _managedIntegrationRepository = managedIntegrationRepository;
        _encryptionService = encryptionService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<BankTransactionDto>> GetTransactionsAsync(
        Guid tenantId,
        Guid bankAccountId,
        string iban,
        DateTime from,
        DateTime to,
        CancellationToken ct = default)
    {
        var managerKey = await TryGetActiveV2ManagerKeyAsync(tenantId, ct);

        return managerKey is not null
            ? await _v2.GetTransactionsAsync(tenantId, bankAccountId, iban, from, to, managerKey, ct)
            : await _v1.GetTransactionsAsync(tenantId, bankAccountId, iban, from, to, ct);
    }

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
