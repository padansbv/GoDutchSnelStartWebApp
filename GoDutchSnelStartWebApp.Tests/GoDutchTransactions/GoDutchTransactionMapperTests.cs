using GoDutchSnelStartWebApp.Infrastructure.ExternalServices.GoDutch;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GoDutchSnelStartWebApp.Tests.GoDutchTransactions;

public class GoDutchTransactionMapperTests
{
    private static readonly DateTime From = new(2026, 12, 1);
    private static readonly DateTime To = new(2026, 12, 31);

    [Fact]
    public void MapAndFilterByPeriod_DebitBecomesNegative_CreditStaysPositive()
    {
        var raw = new[]
        {
            Raw("tx-debit", "10.00", "Debit", "2026-12-05"),
            Raw("tx-credit", "20.00", "Credit", "2026-12-06")
        };

        var result = GoDutchTransactionMapper.MapAndFilterByPeriod(raw, From, To, NullLogger.Instance);

        Assert.Equal(-10.00m, result.Single(x => x.Id == "tx-debit").Amount);
        Assert.Equal(20.00m, result.Single(x => x.Id == "tx-credit").Amount);
    }

    [Fact]
    public void MapAndFilterByPeriod_TransactionBeforePeriod_KeptOnlyAsBalanceAnchor_WhenMostRecent()
    {
        var raw = new[]
        {
            Raw("tx-old-1", "5.00", "Credit", "2026-11-20", balanceAfter: "100.00"),
            Raw("tx-old-2", "5.00", "Credit", "2026-11-25", balanceAfter: "105.00"),
            Raw("tx-in-period", "1.00", "Credit", "2026-12-10")
        };

        var result = GoDutchTransactionMapper.MapAndFilterByPeriod(raw, From, To, NullLogger.Instance);

        Assert.Equal(2, result.Count);
        var anchor = result.Single(x => x.IsBalanceAnchor);
        Assert.Equal("tx-old-2", anchor.Id);
        Assert.False(anchor.IsInRequestedPeriod);
        Assert.Equal(105.00m, anchor.BalanceAfter);
        Assert.True(result.Single(x => x.Id == "tx-in-period").IsInRequestedPeriod);
    }

    [Fact]
    public void MapAndFilterByPeriod_SkipsNonBookedStatus()
    {
        var raw = new[] { Raw("tx-pending", "1.00", "Credit", "2026-12-05", status: "Pending") };

        var result = GoDutchTransactionMapper.MapAndFilterByPeriod(raw, From, To, NullLogger.Instance);

        Assert.Empty(result);
    }

    [Fact]
    public void MapAndFilterByPeriod_SkipsUnparsableAmountOrDate()
    {
        var raw = new[]
        {
            Raw("tx-bad-amount", "not-a-number", "Credit", "2026-12-05"),
            Raw("tx-bad-date", "1.00", "Credit", "not-a-date")
        };

        var result = GoDutchTransactionMapper.MapAndFilterByPeriod(raw, From, To, NullLogger.Instance);

        Assert.Empty(result);
    }

    [Fact]
    public void MapAndFilterByPeriod_TransactionAfterPeriod_IsExcluded()
    {
        var raw = new[] { Raw("tx-future", "1.00", "Credit", "2027-01-05") };

        var result = GoDutchTransactionMapper.MapAndFilterByPeriod(raw, From, To, NullLogger.Instance);

        Assert.Empty(result);
    }

    private static GoDutchTransactionMapper.RawTransaction Raw(
        string id,
        string amountValue,
        string side,
        string bookingDate,
        string? status = "Booked",
        string? balanceAfter = null) =>
        new(id, amountValue, side, status, bookingDate, "Test label", null, null, balanceAfter, "EUR");
}
