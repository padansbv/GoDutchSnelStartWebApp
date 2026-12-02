using GoDutchSnelStartWebApp.Domain.Enums;

namespace GoDutchSnelStartWebApp.Domain.Entities.Billing;

public sealed class SubscriptionInvoiceRun
{
    private SubscriptionInvoiceRun() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid SubscriptionPlanId { get; private set; }

    public string Description { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }

    public Guid? SnelStartVerkoopOrderId { get; private set; }
    public Guid? SnelStartVerkoopFactuurId { get; private set; }
    public Guid? SnelStartVerkoopOrderSjabloonId { get; private set; }

    public SubscriptionInvoiceRunStatus Status { get; private set; }
    public string? ErrorMessage { get; private set; }

    public DateTime StartedUtc { get; private set; }
    public DateTime? CompletedUtc { get; private set; }

    public static SubscriptionInvoiceRun Start(
        Guid tenantId,
        Guid subscriptionPlanId,
        string description,
        decimal amount,
        Guid? verkoopOrderSjabloonId)
    {
        return new SubscriptionInvoiceRun
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            SubscriptionPlanId = subscriptionPlanId,
            Description = description,
            Amount = amount,
            SnelStartVerkoopOrderSjabloonId = verkoopOrderSjabloonId,
            Status = SubscriptionInvoiceRunStatus.Failed,
            StartedUtc = DateTime.UtcNow
        };
    }

    public void MarkSucceeded(Guid verkoopOrderId, Guid? verkoopFactuurId)
    {
        Status = SubscriptionInvoiceRunStatus.Succeeded;
        SnelStartVerkoopOrderId = verkoopOrderId;
        SnelStartVerkoopFactuurId = verkoopFactuurId;
        CompletedUtc = DateTime.UtcNow;
    }

    public void MarkFailed(string errorMessage)
    {
        Status = SubscriptionInvoiceRunStatus.Failed;
        ErrorMessage = errorMessage;
        CompletedUtc = DateTime.UtcNow;
    }

    public static SubscriptionInvoiceRun Reconstitute(
        Guid id,
        Guid tenantId,
        Guid subscriptionPlanId,
        string description,
        decimal amount,
        Guid? verkoopOrderId,
        Guid? verkoopFactuurId,
        Guid? verkoopOrderSjabloonId,
        SubscriptionInvoiceRunStatus status,
        string? errorMessage,
        DateTime startedUtc,
        DateTime? completedUtc)
    {
        return new SubscriptionInvoiceRun
        {
            Id = id,
            TenantId = tenantId,
            SubscriptionPlanId = subscriptionPlanId,
            Description = description,
            Amount = amount,
            SnelStartVerkoopOrderId = verkoopOrderId,
            SnelStartVerkoopFactuurId = verkoopFactuurId,
            SnelStartVerkoopOrderSjabloonId = verkoopOrderSjabloonId,
            Status = status,
            ErrorMessage = errorMessage,
            StartedUtc = startedUtc,
            CompletedUtc = completedUtc
        };
    }
}
