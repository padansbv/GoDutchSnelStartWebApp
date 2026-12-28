using System.Text.RegularExpressions;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.GoDutchAccounts.Dtos;
using GoDutchSnelStartWebApp.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// Filtert GoDutch-accounts die (vermoedelijk door een API-scoping-fout bij GoDutch) niet bij deze
/// tenant horen. Gedeeld door de v1- en v2-accountlookup: deze veiligheidscontrole moet identiek
/// blijven, ongeacht welke GoDutch-API-versie de ruwe lijst heeft opgeleverd.
/// </summary>
internal static class GoDutchCrossTenantAccountFilter
{
    private static readonly Regex MaskedAccountSuffix = new(@"\**\d+\s*$", RegexOptions.Compiled);

    public sealed record RawAccount(string AccountId, string? Iban, string? AccountName, string? AccountHolderName);

    public sealed record FilterResult(
        List<GoDutchAccountLookupDto> Accounts,
        int HiddenCrossTenantCount,
        int HiddenNameMismatchCount);

    public static async Task<FilterResult> ApplyAsync(
        IEnumerable<RawAccount> rawAccounts,
        Guid tenantId,
        IBankAccountRepository bankAccountRepository,
        IReadOnlyList<string> tenantNameTokens,
        IReadOnlyDictionary<string, BankAccount> existingBankAccountsByIban,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var accounts = new List<GoDutchAccountLookupDto>();
        var hiddenCrossTenantCount = 0;
        var hiddenNameMismatchCount = 0;

        foreach (var raw in rawAccounts)
        {
            var accountId = raw.AccountId ?? string.Empty;
            var iban = NormalizeIban(raw.Iban);

            if (string.IsNullOrWhiteSpace(accountId) && string.IsNullOrWhiteSpace(iban))
            {
                continue;
            }

            existingBankAccountsByIban.TryGetValue(iban, out var existingBankAccount);

            if (!string.IsNullOrWhiteSpace(iban))
            {
                var claimedByOtherTenant = (await bankAccountRepository.GetByIbanAsync(iban, cancellationToken))
                    .FirstOrDefault(x => x.TenantId != tenantId);

                if (claimedByOtherTenant is not null)
                {
                    hiddenCrossTenantCount++;

                    logger.LogWarning(
                        "GoDutch account lookup: IBAN {Iban} die GoDutch teruggaf voor tenant {TenantId} staat al geregistreerd bij een andere tenant ({ExistingTenantId}). Dit account wordt niet getoond (mogelijke GoDutch-API-scoping-fout).",
                        iban,
                        tenantId,
                        claimedByOtherTenant.TenantId);

                    continue;
                }
            }

            // Een account dat nog nergens lokaal gekoppeld is EN waarvan de naam duidelijk niet bij
            // deze tenant hoort, wordt niet getoond, ook al is er nog geen eigen BankAccount-rij om
            // tegen te matchen.
            if (existingBankAccount is null
                && tenantNameTokens.Count > 0
                && !AccountNameLikelyBelongsToTenant(raw.AccountName, raw.AccountHolderName, tenantNameTokens))
            {
                hiddenNameMismatchCount++;

                logger.LogWarning(
                    "GoDutch account lookup: account {AccountId} (IBAN {Iban}, naam '{AccountName}') voor tenant {TenantId} komt naamsmatig niet overeen met de tenant. Dit account wordt niet getoond (mogelijke GoDutch-API-scoping-fout).",
                    accountId,
                    iban,
                    raw.AccountName ?? raw.AccountHolderName,
                    tenantId);

                continue;
            }

            accounts.Add(new GoDutchAccountLookupDto
            {
                GoDutchAccountId = accountId,
                Iban = iban,
                AccountName = raw.AccountName,
                AccountHolderName = raw.AccountHolderName,
                AlreadyExists = existingBankAccount is not null,
                ExistingBankAccountId = existingBankAccount?.Id
            });
        }

        var ordered = accounts
            .OrderBy(x => x.AlreadyExists)
            .ThenBy(x => x.Iban)
            .ThenBy(x => x.GoDutchAccountId)
            .ToList();

        return new FilterResult(ordered, hiddenCrossTenantCount, hiddenNameMismatchCount);
    }

    public static bool AccountNameLikelyBelongsToTenant(
        string? accountName,
        string? accountHolderName,
        IReadOnlyList<string> tenantNameTokens)
    {
        var candidates = new[] { NormalizeCompanyName(accountName), NormalizeCompanyName(accountHolderName) }
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();

        if (candidates.Count == 0)
        {
            // Geen bruikbare naam om op te vergelijken; dan kunnen we dit niet beoordelen en vallen
            // we terug op de IBAN-based cross-tenant check.
            return true;
        }

        return candidates.Any(candidate => tenantNameTokens.Any(tenantToken =>
            candidate.Contains(tenantToken, StringComparison.Ordinal)
            || tenantToken.Contains(candidate, StringComparison.Ordinal)));
    }

    public static string NormalizeCompanyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        // Verwijdert een gemaskeerde rekeningsuffix zoals " **6080" voordat op bedrijfsnaam
        // vergeleken wordt.
        var withoutMaskedSuffix = MaskedAccountSuffix.Replace(name.Trim(), string.Empty);

        return new string(withoutMaskedSuffix.Where(char.IsLetter).ToArray()).ToUpperInvariant();
    }

    public static string NormalizeIban(string? iban)
    {
        return (iban ?? string.Empty)
            .Replace(" ", string.Empty)
            .Trim()
            .ToUpperInvariant();
    }
}
