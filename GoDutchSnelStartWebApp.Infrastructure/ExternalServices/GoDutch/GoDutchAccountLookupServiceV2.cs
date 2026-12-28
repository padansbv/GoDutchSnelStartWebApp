using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// GoDutch v2-variant van de bankrekeninglookup: haalt accounts op via de Partner-API met een
/// manager-scoped token i.p.v. de gedeelde v1 Basic-Auth-credentials. Gebruikt dezelfde
/// cross-tenant-veiligheidsfilter als v1 (<see cref="GoDutchCrossTenantAccountFilter"/>).
/// Wordt alleen aangeroepen door <see cref="GoDutchAccountLookupRouter"/> als
/// <c>UseV2ForSync</c> aan staat voor de tenant.
/// </summary>
public sealed class GoDutchAccountLookupServiceV2
{
    private readonly IGoDutchPartnerClient _partnerClient;
    private readonly IBankAccountRepository _bankAccountRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ILogger<GoDutchAccountLookupServiceV2> _logger;

    public GoDutchAccountLookupServiceV2(
        IGoDutchPartnerClient partnerClient,
        IBankAccountRepository bankAccountRepository,
        ITenantRepository tenantRepository,
        ILogger<GoDutchAccountLookupServiceV2> logger)
    {
        _partnerClient = partnerClient;
        _bankAccountRepository = bankAccountRepository;
        _tenantRepository = tenantRepository;
        _logger = logger;
    }

    public async Task<IReadOnlyList<GoDutchAccountLookupDto>> GetAccountsAsync(
        Guid tenantId,
        string managerKey,
        CancellationToken cancellationToken = default)
    {
        var tenant = await _tenantRepository.GetByIdAsync(tenantId, cancellationToken);
        var tenantNameTokens = new[]
            {
                GoDutchCrossTenantAccountFilter.NormalizeCompanyName(tenant?.Name),
                GoDutchCrossTenantAccountFilter.NormalizeCompanyName(tenant?.CompanyName)
            }
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToList();

        var existingBankAccounts = (await _bankAccountRepository.GetByTenantIdAsync(
            tenantId,
            cancellationToken)).ToList();

        var existingBankAccountsByIban = existingBankAccounts
            .Where(x => !string.IsNullOrWhiteSpace(x.Iban))
            .GroupBy(x => GoDutchCrossTenantAccountFilter.NormalizeIban(x.Iban), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);

        _logger.LogInformation(
            "GoDutch v2 bankrekening lookup gestart. TenantId: {TenantId}, bestaande bankaccounts: {ExistingCount}.",
            tenantId,
            existingBankAccounts.Count);

        var v2Accounts = await _partnerClient.GetAccountsAsync(managerKey, cancellationToken);

        var rawAccounts = v2Accounts
            .Select(a => new GoDutchCrossTenantAccountFilter.RawAccount(
                a.Id ?? string.Empty,
                a.Iban,
                a.Name,
                a.Holder?.Name))
            .ToList();

        var filtered = await GoDutchCrossTenantAccountFilter.ApplyAsync(
            rawAccounts,
            tenantId,
            _bankAccountRepository,
            tenantNameTokens,
            existingBankAccountsByIban,
            _logger,
            cancellationToken);

        _logger.LogInformation(
            "GoDutch v2 bankrekening lookup afgerond. TenantId: {TenantId}, ontvangen: {ReceivedCount}, bestaande matches: {ExistingMatches}, verborgen wegens cross-tenant IBAN-match: {HiddenCrossTenantCount}, verborgen wegens naamsmismatch: {HiddenNameMismatchCount}.",
            tenantId,
            filtered.Accounts.Count,
            filtered.Accounts.Count(x => x.AlreadyExists),
            filtered.HiddenCrossTenantCount,
            filtered.HiddenNameMismatchCount);

        return filtered.Accounts;
    }
}
