namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

/// <summary>Rekening zoals <c>GET /api/v2/partners/accounts</c> hem teruggeeft (manager-scoped).</summary>
public sealed class GoDutchPartnerAccountDto
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Status { get; set; }
    public string? Iban { get; set; }
    public string? AccountHolderId { get; set; }
    public GoDutchPartnerAccountHolderSummaryDto? Holder { get; set; }
}

public sealed class GoDutchPartnerAccountHolderSummaryDto
{
    public string? Name { get; set; }
}

/// <summary>
/// Transactie zoals <c>GET /api/v2/partners/accounts/{id}/transactions</c> hem teruggeeft. Per de
/// migratiegids heeft dit dezelfde velden als v1's <c>GET /api/accounts/{id}/transactions</c>
/// (plus <c>card</c>, die we niet gebruiken).
/// </summary>
public sealed class GoDutchPartnerTransactionDto
{
    public string? Id { get; set; }
    public GoDutchPartnerAmountDto? Amount { get; set; }
    public string? Side { get; set; }
    public string? Status { get; set; }
    public string? BookingDate { get; set; }
    public string? Label { get; set; }
    public string? Reference { get; set; }
    public string? Counterparty { get; set; }
    public GoDutchPartnerAmountDto? BookedBalanceAfter { get; set; }
}

public sealed class GoDutchPartnerAmountDto
{
    public string? Currency { get; set; }
    public string? Value { get; set; }
}
