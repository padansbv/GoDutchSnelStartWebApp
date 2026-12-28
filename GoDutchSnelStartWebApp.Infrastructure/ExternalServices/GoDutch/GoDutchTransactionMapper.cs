using System.Globalization;
using GoDutchSnelStartWebApp.Application.GoDutchTransactions.Dtos;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;

/// <summary>
/// Zet ruwe GoDutch-transacties om naar <see cref="BankTransactionDto"/> en past de
/// periode-/saldo-ankerlogica toe. Gedeeld door v1 en v2: beide GoDutch-API-versies leveren
/// dezelfde transactievelden (bevestigd in GoDutch's eigen v1→v2-migratiegids), dus deze
/// financieel-gevoelige mapping mag niet per versie uiteenlopen.
/// </summary>
internal static class GoDutchTransactionMapper
{
    public sealed record RawTransaction(
        string? Id,
        string? AmountValue,
        string? Side,
        string? Status,
        string? BookingDateRaw,
        string? Label,
        string? Counterparty,
        string? Reference,
        string? BalanceAfterValue,
        string? Currency);

    public static List<BankTransactionDto> MapAndFilterByPeriod(
        IReadOnlyList<RawTransaction> rawTransactions,
        DateTime fromDate,
        DateTime toDate,
        ILogger logger)
    {
        var inPeriodTransactions = new List<BankTransactionDto>();
        BankTransactionDto? lastBalanceAnchor = null;

        var skippedStatus = 0;
        var skippedAmount = 0;
        var skippedDate = 0;
        var skippedAfterRange = 0;

        foreach (var t in rawTransactions)
        {
            if (!IsBookedOrEmpty(t.Status))
            {
                skippedStatus++;
                continue;
            }

            if (!TryParseAmount(t.AmountValue, out var amount))
            {
                skippedAmount++;
                continue;
            }

            if (string.Equals(t.Side, "Debit", StringComparison.OrdinalIgnoreCase))
            {
                amount = -Math.Abs(amount);
            }
            else
            {
                amount = Math.Abs(amount);
            }

            if (!TryParseTransactionDate(t.BookingDateRaw, out var bookingDate))
            {
                skippedDate++;
                continue;
            }

            var bookingDay = bookingDate.Date;

            decimal? balanceAfter = null;
            if (TryParseAmount(t.BalanceAfterValue, out var parsedBalanceAfter))
            {
                balanceAfter = parsedBalanceAfter;
            }

            var mapped = new BankTransactionDto
            {
                Id = string.IsNullOrWhiteSpace(t.Id) ? Guid.NewGuid().ToString("N") : t.Id,
                BookingDate = bookingDay,
                Amount = amount,
                Description = BuildDescription(t),
                BalanceAfter = balanceAfter,
                Currency = t.Currency ?? "EUR",
                Status = t.Status,
                IsInRequestedPeriod = bookingDay >= fromDate && bookingDay <= toDate,
                IsBalanceAnchor = false
            };

            if (bookingDay < fromDate)
            {
                if (mapped.BalanceAfter.HasValue)
                {
                    if (lastBalanceAnchor is null ||
                        mapped.BookingDate > lastBalanceAnchor.BookingDate ||
                        (mapped.BookingDate == lastBalanceAnchor.BookingDate &&
                         string.CompareOrdinal(mapped.Id, lastBalanceAnchor.Id) > 0))
                    {
                        mapped.IsBalanceAnchor = true;
                        mapped.IsInRequestedPeriod = false;
                        lastBalanceAnchor = mapped;
                    }
                }

                continue;
            }

            if (bookingDay > toDate)
            {
                skippedAfterRange++;
                continue;
            }

            inPeriodTransactions.Add(mapped);
        }

        var result = new List<BankTransactionDto>();

        if (lastBalanceAnchor is not null)
        {
            result.Add(lastBalanceAnchor);
        }

        result.AddRange(inPeriodTransactions);

        logger.LogInformation(
            "GoDutch transacties verwerkt. Raw: {RawCount}, resultaat: {ResultCount}, inPeriod: {InPeriodCount}, hasBalanceAnchor: {HasBalanceAnchor}, skipped status: {SkippedStatus}, skipped amount: {SkippedAmount}, skipped date: {SkippedDate}, skipped after range: {SkippedAfterRange}.",
            rawTransactions.Count,
            result.Count,
            inPeriodTransactions.Count,
            lastBalanceAnchor is not null,
            skippedStatus,
            skippedAmount,
            skippedDate,
            skippedAfterRange);

        return result
            .OrderBy(x => x.BookingDate)
            .ThenBy(x => x.Id)
            .ToList();
    }

    private static string BuildDescription(RawTransaction transaction)
    {
        var description =
            transaction.Label
            ?? transaction.Counterparty
            ?? transaction.Reference
            ?? "GoDutch transactie";

        return string.IsNullOrWhiteSpace(description)
            ? "GoDutch transactie"
            : description.Trim();
    }

    private static bool TryParseAmount(string? rawValue, out decimal amount)
    {
        amount = 0m;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return false;
        }

        if (decimal.TryParse(rawValue, NumberStyles.Any, CultureInfo.InvariantCulture, out amount))
        {
            return true;
        }

        if (decimal.TryParse(rawValue, NumberStyles.Any, new CultureInfo("nl-NL"), out amount))
        {
            return true;
        }

        return false;
    }

    private static bool TryParseTransactionDate(string? rawValue, out DateTime bookingDate)
    {
        bookingDate = default;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return false;
        }

        if (DateTime.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out bookingDate))
        {
            return true;
        }

        if (DateTime.TryParse(rawValue, new CultureInfo("nl-NL"), DateTimeStyles.AssumeLocal, out bookingDate))
        {
            return true;
        }

        return false;
    }

    private static bool IsBookedOrEmpty(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return true;
        }

        var normalized = status.Trim().ToUpperInvariant();
        return normalized is "BOOKED" or "BOOK" or "PROCESSED";
    }
}
