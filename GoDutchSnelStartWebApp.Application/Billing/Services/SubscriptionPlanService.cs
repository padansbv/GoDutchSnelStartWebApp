using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.Billing;
using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities.Billing;
using GoDutchSnelStartWebApp.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace GoDutchSnelStartWebApp.Application.Billing.Services;

public sealed class SubscriptionPlanService : ISubscriptionPlanService
{
    private readonly ISubscriptionPlanRepository _repository;
    private readonly ISnelStartBillingClient _billingClient;
    private readonly ILogger<SubscriptionPlanService> _logger;

    public SubscriptionPlanService(
        ISubscriptionPlanRepository repository,
        ISnelStartBillingClient billingClient,
        ILogger<SubscriptionPlanService> logger)
    {
        _repository = repository;
        _billingClient = billingClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SubscriptionPlanDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var plans = await _repository.GetAllAsync(cancellationToken);
        return plans.Select(MapToDto).ToList();
    }

    public async Task<SubscriptionPlanDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var plan = await _repository.GetByIdAsync(id, cancellationToken);
        return plan is null ? null : MapToDto(plan);
    }

    public async Task<Guid> CreateAsync(CreateSubscriptionPlanRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new InvalidOperationException("Name is required.");
        }

        if (request.Price <= 0)
        {
            throw new InvalidOperationException("Price must be greater than zero.");
        }

        var plan = new SubscriptionPlan
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Price = request.Price,
            BillingInterval = Enum.Parse<SubscriptionBillingInterval>(request.BillingInterval, ignoreCase: true),
            SnelStartArtikelOmzetgroepId = request.SnelStartArtikelOmzetgroepId,
            IsActive = request.IsActive
        };

        await _repository.CreateAsync(plan, cancellationToken);

        _logger.LogInformation("Abonnement aangemaakt: {PlanId}, {Name}.", plan.Id, plan.Name);

        return plan.Id;
    }

    public async Task UpdateAsync(UpdateSubscriptionPlanRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        var existing = await _repository.GetByIdAsync(request.Id, cancellationToken);

        if (existing is null)
        {
            throw new InvalidOperationException("Abonnement niet gevonden.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new InvalidOperationException("Name is required.");
        }

        existing.Name = request.Name.Trim();
        existing.Price = request.Price;
        existing.BillingInterval = Enum.Parse<SubscriptionBillingInterval>(request.BillingInterval, ignoreCase: true);
        existing.SnelStartArtikelOmzetgroepId = request.SnelStartArtikelOmzetgroepId;
        existing.IsActive = request.IsActive;

        await _repository.UpdateAsync(existing, cancellationToken);

        _logger.LogInformation("Abonnement bijgewerkt: {PlanId}.", existing.Id);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _repository.DeleteAsync(id, cancellationToken);
        _logger.LogInformation("Abonnement verwijderd: {PlanId}.", id);
    }

    public async Task<SubscriptionPlanDto> PushToSnelStartAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var plan = await _repository.GetByIdAsync(id, cancellationToken);

        if (plan is null)
        {
            throw new InvalidOperationException("Abonnement niet gevonden.");
        }

        await _billingClient.EnsureArtikelAsync(plan, cancellationToken);

        var refreshed = await _repository.GetByIdAsync(id, cancellationToken);
        return MapToDto(refreshed!);
    }

    public Task<IReadOnlyList<SnelStartOmzetgroepLookupDto>> GetArtikelOmzetgroepenAsync(CancellationToken cancellationToken = default)
    {
        return _billingClient.GetArtikelOmzetgroepenAsync(cancellationToken);
    }

    private static SubscriptionPlanDto MapToDto(SubscriptionPlan plan)
    {
        return new SubscriptionPlanDto
        {
            Id = plan.Id,
            Name = plan.Name,
            Price = plan.Price,
            BillingInterval = plan.BillingInterval.ToString(),
            SnelStartArtikelId = plan.SnelStartArtikelId,
            SnelStartArtikelOmzetgroepId = plan.SnelStartArtikelOmzetgroepId,
            IsActive = plan.IsActive,
            CreatedUtc = plan.CreatedUtc,
            ModifiedUtc = plan.ModifiedUtc
        };
    }
}
