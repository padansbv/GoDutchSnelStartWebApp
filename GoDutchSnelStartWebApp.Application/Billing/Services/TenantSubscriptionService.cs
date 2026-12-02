using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using GoDutchSnelStartWebApp.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Application.Billing.Services;

public sealed class TenantSubscriptionService : ITenantSubscriptionService
{
    private readonly ITenantSubscriptionRepository _repository;
    private readonly ISubscriptionPlanRepository _planRepository;
    private readonly ILogger<TenantSubscriptionService> _logger;

    public TenantSubscriptionService(
        ITenantSubscriptionRepository repository,
        ISubscriptionPlanRepository planRepository,
        ILogger<TenantSubscriptionService> logger)
    {
        _repository = repository;
        _planRepository = planRepository;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TenantSubscriptionDto>> GetByTenantIdAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var subscriptions = await _repository.GetByTenantIdAsync(tenantId, cancellationToken);
        var plans = await _planRepository.GetAllAsync(cancellationToken);
        var plansById = plans.ToDictionary(x => x.Id);

        return subscriptions
            .Select(s => new TenantSubscriptionDto
            {
                Id = s.Id,
                TenantId = s.TenantId,
                SubscriptionPlanId = s.SubscriptionPlanId,
                SubscriptionPlanName = plansById.TryGetValue(s.SubscriptionPlanId, out var plan) ? plan.Name : null,
                Status = s.Status.ToString(),
                StartDateUtc = s.StartDateUtc,
                NextInvoiceDateUtc = s.NextInvoiceDateUtc,
                CreatedUtc = s.CreatedUtc
            })
            .ToList();
    }

    public async Task<Guid> AssignAsync(AssignTenantSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (request.TenantId == Guid.Empty)
        {
            throw new InvalidOperationException("TenantId is required.");
        }

        var plan = await _planRepository.GetByIdAsync(request.SubscriptionPlanId, cancellationToken)
            ?? throw new InvalidOperationException("Abonnement niet gevonden.");

        var startDate = DateTime.UtcNow;

        var subscription = new TenantSubscription
        {
            Id = Guid.NewGuid(),
            TenantId = request.TenantId,
            SubscriptionPlanId = plan.Id,
            Status = TenantSubscriptionStatus.Active,
            StartDateUtc = startDate,
            NextInvoiceDateUtc = CalculateNextInvoiceDate(startDate, plan.BillingInterval)
        };

        await _repository.CreateAsync(subscription, cancellationToken);

        _logger.LogInformation(
            "Abonnement {SubscriptionPlanId} toegewezen aan tenant {TenantId}.",
            plan.Id,
            request.TenantId);

        return subscription.Id;
    }

    public async Task UpdateAsync(UpdateTenantSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        var existing = await _repository.GetByIdAsync(request.Id, cancellationToken)
            ?? throw new InvalidOperationException("Tenant-abonnement niet gevonden.");

        var plan = await _planRepository.GetByIdAsync(request.SubscriptionPlanId, cancellationToken)
            ?? throw new InvalidOperationException("Abonnement niet gevonden.");

        existing.SubscriptionPlanId = plan.Id;
        existing.Status = Enum.Parse<TenantSubscriptionStatus>(request.Status, ignoreCase: true);

        if (existing.Status == TenantSubscriptionStatus.Cancelled)
        {
            existing.NextInvoiceDateUtc = null;
        }

        await _repository.UpdateAsync(existing, cancellationToken);

        _logger.LogInformation("Tenant-abonnement {SubscriptionId} bijgewerkt.", existing.Id);
    }

    private static DateTime CalculateNextInvoiceDate(DateTime startDateUtc, SubscriptionBillingInterval interval)
    {
        return interval == SubscriptionBillingInterval.Yearly
            ? startDateUtc.AddYears(1)
            : startDateUtc.AddMonths(1);
    }
}
