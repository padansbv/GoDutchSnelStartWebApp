using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using GoDutchSnelStartWebApp.Application.GoDutchTransactions.Dtos;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// GoDutch v2-variant van de transactie-ophaal: zoekt het account via de Partner-API op IBAN en
/// haalt daarna de transacties op met een manager-scoped token. Gebruikt dezelfde mapping-/
/// periodelogica als v1 (<see cref="GoDutchTransactionMapper"/>). Wordt alleen aangeroepen door
/// <see cref="GoDutchTransactionRouter"/> als <c>UseV2ForSync</c> aan staat voor de tenant.
/// </summary>
public sealed class GoDutchTransactionServiceV2
{
    private readonly IGoDutchPartnerClient _partnerClient;
    private readonly ILogger<GoDutchTransactionServiceV2> _logger;

    public GoDutchTransactionServiceV2(
        IGoDutchPartnerClient partnerClient,
        ILogger<GoDutchTransactionServiceV2> logger)
    {
        _partnerClient = partnerClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<BankTransactionDto>> GetTransactionsAsync(
        Guid tenantId,
        Guid bankAccountId,
        string iban,
        DateTime from,
        DateTime to,
        string managerKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            throw new InvalidOperationException("IBAN is required.");
        }

        var normalizedIban = GoDutchCrossTenantAccountFilter.NormalizeIban(iban);
        var fromDate = from.Date;
        var toDate = to.Date;

        if (toDate < fromDate)
        {
            throw new InvalidOperationException("'to' must be greater than or equal to 'from'.");
        }

        _logger.LogInformation(
            "GoDutch v2 transacties ophalen gestart. TenantId: {TenantId}, BankAccountId: {BankAccountId}, IBAN: {Iban}, periode: {FromDate:yyyy-MM-dd} t/m {ToDate:yyyy-MM-dd}.",
            tenantId,
            bankAccountId,
            normalizedIban,
            fromDate,
            toDate);

        var accounts = await _partnerClient.GetAccountsAsync(managerKey, cancellationToken);

        var matchedAccount = accounts.FirstOrDefault(a =>
            string.Equals(GoDutchCrossTenantAccountFilter.NormalizeIban(a.Iban), normalizedIban, StringComparison.OrdinalIgnoreCase));

        if (matchedAccount is null || string.IsNullOrWhiteSpace(matchedAccount.Id))
        {
            _logger.LogWarning("Geen GoDutch v2-account gevonden voor IBAN {Iban}.", normalizedIban);
            return Array.Empty<BankTransactionDto>();
        }

        _logger.LogInformation(
            "GoDutch v2-account gevonden voor IBAN {Iban}. AccountId: {AccountId}.",
            normalizedIban,
            matchedAccount.Id);

        var transactions = await _partnerClient.GetAccountTransactionsAsync(matchedAccount.Id, managerKey, cancellationToken);

        if (transactions.Count == 0)
        {
            _logger.LogWarning(
                "GoDutch v2 transactions response bevat geen transacties voor account {AccountId}.",
                matchedAccount.Id);

            return Array.Empty<BankTransactionDto>();
        }

        _logger.LogInformation(
            "GoDutch v2 raw transacties ontvangen voor account {AccountId}: {Count}.",
            matchedAccount.Id,
            transactions.Count);

        var rawTransactions = transactions
            .Select(t => new GoDutchTransactionMapper.RawTransaction(
                t.Id,
                t.Amount?.Value,
                t.Side,
                t.Status,
                t.BookingDate,
                t.Label,
                t.Counterparty,
                t.Reference,
                t.BookedBalanceAfter?.Value,
                t.Amount?.Currency))
            .ToList();

        return GoDutchTransactionMapper.MapAndFilterByPeriod(rawTransactions, fromDate, toDate, _logger);
    }
}
