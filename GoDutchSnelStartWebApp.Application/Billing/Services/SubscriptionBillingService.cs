using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Application.Billing.Services;

public sealed class SubscriptionBillingService : ISubscriptionBillingService
{
    private readonly ISnelStartBillingClient _billingClient;
    private readonly ITenantRepository _tenantRepository;
    private readonly ISubscriptionPlanRepository _planRepository;
    private readonly ISubscriptionInvoiceRunRepository _invoiceRunRepository;
    private readonly ILogger<SubscriptionBillingService> _logger;

    public SubscriptionBillingService(
        ISnelStartBillingClient billingClient,
        ITenantRepository tenantRepository,
        ISubscriptionPlanRepository planRepository,
        ISubscriptionInvoiceRunRepository invoiceRunRepository,
        ILogger<SubscriptionBillingService> logger)
    {
        _billingClient = billingClient;
        _tenantRepository = tenantRepository;
        _planRepository = planRepository;
        _invoiceRunRepository = invoiceRunRepository;
        _logger = logger;
    }

    public async Task<Guid> LinkTenantAsDebtorAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = await _tenantRepository.GetByIdAsync(tenantId, cancellationToken)
            ?? throw new InvalidOperationException("Tenant niet gevonden.");

        var relatieId = await _billingClient.EnsureRelatieAsync(tenant, cancellationToken);

        _logger.LogInformation("Tenant {TenantId} gekoppeld als SnelStart-debiteur {RelatieId}.", tenantId, relatieId);

        return relatieId;
    }

    public Task<IReadOnlyList<SnelStartVerkoopOrderSjabloonLookupDto>> GetVerkoopOrderSjablonenAsync(CancellationToken cancellationToken = default)
    {
        return _billingClient.GetVerkoopOrderSjablonenAsync(cancellationToken);
    }

    public async Task<SubscriptionInvoiceRunDto> CreateInvoiceAsync(
        CreateSubscriptionInvoiceRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            throw new InvalidOperationException("Description is required.");
        }

        var tenant = await _tenantRepository.GetByIdAsync(request.TenantId, cancellationToken)
            ?? throw new InvalidOperationException("Tenant niet gevonden.");

        var plan = await _planRepository.GetByIdAsync(request.SubscriptionPlanId, cancellationToken)
            ?? throw new InvalidOperationException("Abonnement niet gevonden.");

        var run = SubscriptionInvoiceRun.Start(
            tenant.Id,
            plan.Id,
            request.Description.Trim(),
            plan.Price,
            request.VerkoopOrderSjabloonId);

        try
        {
            var relatieId = await _billingClient.EnsureRelatieAsync(tenant, cancellationToken);
            var artikelId = await _billingClient.EnsureArtikelAsync(plan, cancellationToken);

            var result = await _billingClient.CreateInvoiceAsync(
                relatieId,
                artikelId,
                plan.Price,
                request.Description.Trim(),
                request.VerkoopOrderSjabloonId,
                cancellationToken);

            run.MarkSucceeded(result.VerkoopOrderId, result.VerkoopFactuurId);

            _logger.LogInformation(
                "Factuur aangemaakt voor tenant {TenantId}, abonnement {PlanId}: verkooporder {VerkoopOrderId}, factuur {VerkoopFactuurId}.",
                tenant.Id,
                plan.Id,
                result.VerkoopOrderId,
                result.VerkoopFactuurId);
        }
        catch (Exception ex)
        {
            run.MarkFailed(ex.Message);

            _logger.LogWarning(ex,
                "Factuur aanmaken mislukt voor tenant {TenantId}, abonnement {PlanId}.",
                tenant.Id,
                plan.Id);
        }

        await _invoiceRunRepository.CreateAsync(run, cancellationToken);

        if (run.Status == Domain.Enums.SubscriptionInvoiceRunStatus.Failed)
        {
            throw new InvalidOperationException(run.ErrorMessage ?? "Factuur aanmaken is mislukt.");
        }

        return MapToDto(run);
    }

    public async Task<IReadOnlyList<SubscriptionInvoiceRunDto>> GetInvoiceHistoryAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var runs = await _invoiceRunRepository.GetByTenantIdAsync(tenantId, cancellationToken);
        return runs.Select(MapToDto).ToList();
    }

    private static SubscriptionInvoiceRunDto MapToDto(SubscriptionInvoiceRun run)
    {
        return new SubscriptionInvoiceRunDto
        {
            Id = run.Id,
            TenantId = run.TenantId,
            SubscriptionPlanId = run.SubscriptionPlanId,
            Description = run.Description,
            Amount = run.Amount,
            SnelStartVerkoopOrderId = run.SnelStartVerkoopOrderId,
            SnelStartVerkoopFactuurId = run.SnelStartVerkoopFactuurId,
            Status = run.Status.ToString(),
            ErrorMessage = run.ErrorMessage,
            StartedUtc = run.StartedUtc,
            CompletedUtc = run.CompletedUtc
        };
    }
}
