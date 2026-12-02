namespace GoDutchSnelStartWebApp.Application.Billing.Dtos;

public sealed class SnelStartInvoiceResult
{
    public Guid VerkoopOrderId { get; set; }
    public Guid? VerkoopFactuurId { get; set; }
}
