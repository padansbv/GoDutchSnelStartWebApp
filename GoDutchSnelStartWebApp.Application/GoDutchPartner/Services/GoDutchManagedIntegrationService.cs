using GoDutchSnelStartWebApp.Application.Abstractions.Repositories;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.Configuration;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Services;

public sealed class GoDutchManagedIntegrationService : IGoDutchManagedIntegrationService
{
    private readonly ITenantGoDutchManagedIntegrationRepository _repository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IGoDutchPartnerClient _partnerClient;
    private readonly ISecretEncryptionService _encryption;
    private readonly IOptionsMonitor<GoDutchGlobalOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GoDutchManagedIntegrationService> _logger;

    public GoDutchManagedIntegrationService(
        ITenantGoDutchManagedIntegrationRepository repository,
        ITenantRepository tenantRepository,
        IGoDutchPartnerClient partnerClient,
        ISecretEncryptionService encryption,
        IOptionsMonitor<GoDutchGlobalOptions> options,
        TimeProvider timeProvider,
        ILogger<GoDutchManagedIntegrationService> logger)
    {
        _repository = repository;
        _tenantRepository = tenantRepository;
        _partnerClient = partnerClient;
        _encryption = encryption;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private DateTime NowUtc => _timeProvider.GetUtcNow().UtcDateTime;

    public async Task<GoDutchManagedIntegrationStatusDto> GetStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var integration = await _repository.GetByTenantIdAsync(tenantId, cancellationToken);
        return ToDto(tenantId, integration);
    }

    public async Task<GoDutchManagedIntegrationStatusDto> StartOnboardingAsync(
        Guid tenantId,
        StartGoDutchOnboardingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureConfigured();

        var tenant = await _tenantRepository.GetByIdAsync(tenantId, cancellationToken)
            ?? throw new KeyNotFoundException($"Tenant {tenantId} niet gevonden.");

        var email = (string.IsNullOrWhiteSpace(request.Email) ? tenant.Email : request.Email)?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException(
                "Een e-mailadres is verplicht: vul het in of leg een e-mailadres vast bij de tenant.");
        }

        var integration = await _repository.GetByTenantIdAsync(tenantId, cancellationToken)
                          ?? TenantGoDutchManagedIntegration.Create(tenantId, NowUtc);

        if (integration.HasOnboarding && !request.Restart)
        {
            throw new InvalidOperationException(
                "Voor deze tenant loopt al een GoDutch-onboarding. Ververs de status, of start opnieuw met 'Restart'.");
        }

        await EnsureManagerAsync(integration, tenant, tenantId, email, cancellationToken);

        var managerKey = DecryptManagerKey(integration);

        var onboarding = await _partnerClient.CreateOnboardingAsync(
            new CreateGoDutchOnboardingRequest
            {
                Type = "company",
                ExternalReference = tenantId.ToString(),
                Email = email,
                SendInvitation = request.SendInvitation
            },
            managerKey,
            cancellationToken);

        integration.StartOnboarding(onboarding.Id, onboarding.Status, onboarding.OnboardingUrl, email, NowUtc);
        await _repository.UpsertAsync(integration, cancellationToken);

        _logger.LogInformation(
            "GoDutch-onboarding {OnboardingId} gestart voor tenant {TenantId}. Status: {Status}, uitnodiging verstuurd: {SendInvitation}.",
            onboarding.Id,
            tenantId,
            onboarding.Status,
            request.SendInvitation);

        return ToDto(tenantId, integration);
    }

    public async Task<GoDutchManagedIntegrationStatusDto> CreateManagerOnlyAsync(
        Guid tenantId,
        CreateGoDutchManagerOnlyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureConfigured();

        var tenant = await _tenantRepository.GetByIdAsync(tenantId, cancellationToken)
            ?? throw new KeyNotFoundException($"Tenant {tenantId} niet gevonden.");

        var email = (string.IsNullOrWhiteSpace(request.Email) ? tenant.Email : request.Email)?.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException(
                "Een e-mailadres is verplicht: vul het in of leg een e-mailadres vast bij de tenant.");
        }

        var integration = await _repository.GetByTenantIdAsync(tenantId, cancellationToken)
                          ?? TenantGoDutchManagedIntegration.Create(tenantId, NowUtc);

        await EnsureManagerAsync(integration, tenant, tenantId, email, cancellationToken);

        return ToDto(tenantId, integration);
    }

    public async Task<GoDutchManagedIntegrationStatusDto> RefreshOnboardingStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        EnsureConfigured();

        var integration = await _repository.GetByTenantIdAsync(tenantId, cancellationToken);
        if (integration is null || !integration.HasOnboarding)
        {
            throw new InvalidOperationException("Voor deze tenant is nog geen GoDutch-onboarding gestart.");
        }

        // Onboarding is aan de manager toegeschreven; met managertoken opvragen. Zonder actieve key
        // (verlopen) proberen we het met een partnertoken.
        var managerKey = integration.HasActiveManager ? DecryptManagerKey(integration) : null;

        var onboarding = await _partnerClient.GetOnboardingAsync(integration.OnboardingId!, managerKey, cancellationToken);

        var previousStatus = integration.OnboardingStatus;
        integration.UpdateOnboardingStatus(onboarding.Status, onboarding.OnboardingUrl, NowUtc);
        await _repository.UpsertAsync(integration, cancellationToken);

        if (!string.Equals(previousStatus, onboarding.Status, StringComparison.Ordinal))
        {
            _logger.LogInformation(
                "GoDutch-onboarding {OnboardingId} van tenant {TenantId}: status {OldStatus} -> {NewStatus}.",
                integration.OnboardingId,
                tenantId,
                previousStatus,
                onboarding.Status);
        }

        return ToDto(tenantId, integration);
    }

    public async Task<GoDutchManagedIntegrationStatusDto> SetUseV2ForSyncAsync(
        Guid tenantId,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        var integration = await _repository.GetByTenantIdAsync(tenantId, cancellationToken)
            ?? throw new InvalidOperationException("Voor deze tenant is nog geen GoDutch v2-koppeling gestart.");

        integration.SetUseV2ForSync(enabled, NowUtc);
        await _repository.UpsertAsync(integration, cancellationToken);

        _logger.LogInformation(
            "GoDutch v2-sync voor tenant {TenantId} gezet op {Enabled}.",
            tenantId,
            enabled);

        return ToDto(tenantId, integration);
    }

    public async Task<GoDutchManagerKeyRefreshSummary> RefreshManagerKeysAsync(CancellationToken cancellationToken = default)
    {
        var integrations = await _repository.GetWithActiveManagerKeyAsync(cancellationToken);

        int refreshed = 0, notYetDue = 0, expired = 0, failed = 0;

        foreach (var integration in integrations)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = await _partnerClient.RefreshManagerKeyAsync(DecryptManagerKey(integration), cancellationToken);

                switch (result.Outcome)
                {
                    case GoDutchManagerKeyRefreshOutcome.Refreshed when !string.IsNullOrWhiteSpace(result.Manager?.ManagerKey):
                        integration.ReplaceManagerKey(Encrypt(result.Manager!.ManagerKey), NowUtc);
                        await _repository.UpsertAsync(integration, cancellationToken);
                        refreshed++;
                        _logger.LogInformation("GoDutch manager-key vernieuwd voor tenant {TenantId}.", integration.TenantId);
                        break;

                    case GoDutchManagerKeyRefreshOutcome.Refreshed:
                        failed++;
                        _logger.LogError(
                            "GoDutch gaf bij vernieuwen geen nieuwe manager_key terug voor tenant {TenantId}; oude key blijft staan.",
                            integration.TenantId);
                        break;

                    case GoDutchManagerKeyRefreshOutcome.NotYetDue:
                        notYetDue++;
                        break;

                    case GoDutchManagerKeyRefreshOutcome.InvalidOrExpired:
                        integration.MarkManagerKeyExpired(NowUtc);
                        await _repository.UpsertAsync(integration, cancellationToken);
                        expired++;
                        _logger.LogError(
                            "GoDutch manager-key van tenant {TenantId} is ongeldig of verlopen. Opnieuw koppelen is nodig.",
                            integration.TenantId);
                        break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                _logger.LogError(ex, "Vernieuwen GoDutch manager-key mislukt voor tenant {TenantId}.", integration.TenantId);
            }
        }

        return new GoDutchManagerKeyRefreshSummary(integrations.Count, refreshed, notYetDue, expired, failed);
    }

    /// <summary>Maakt, als er nog geen actieve manager is, er één aan en slaat die direct op.</summary>
    private async Task EnsureManagerAsync(
        TenantGoDutchManagedIntegration integration,
        Tenant tenant,
        Guid tenantId,
        string email,
        CancellationToken cancellationToken)
    {
        if (integration.HasActiveManager)
        {
            return;
        }

        var manager = await _partnerClient.CreateManagerAsync(
            new CreateGoDutchManagerRequest
            {
                Name = FirstNonEmpty(tenant.CompanyName, tenant.Name, tenant.CustomerCode, tenantId.ToString())!,
                Email = email,
                ExternalId = tenantId.ToString()
            },
            cancellationToken);

        if (string.IsNullOrWhiteSpace(manager.ManagerKey))
        {
            throw new InvalidOperationException("GoDutch gaf geen manager_key terug bij het aanmaken van de manager.");
        }

        integration.SetManager(Encrypt(manager.ManagerKey), manager.ExternalId, manager.SignupUrl, NowUtc);

        // Direct opslaan: als een eventuele onboarding hierna faalt, mag de manager (en zijn key) niet verloren gaan.
        await _repository.UpsertAsync(integration, cancellationToken);

        _logger.LogInformation("GoDutch-manager aangemaakt voor tenant {TenantId}.", tenantId);
    }

    private void EnsureConfigured()
    {
        if (!_options.CurrentValue.HasClientCredentials)
        {
            throw new InvalidOperationException(
                "GoDutch v2 is nog niet geconfigureerd (GoDutchGlobal:ClientId / ClientSecret ontbreken).");
        }
    }

    private string Encrypt(string plain) =>
        _encryption.Encrypt(plain) ?? throw new InvalidOperationException("Versleutelen van de manager-key mislukt.");

    private string DecryptManagerKey(TenantGoDutchManagedIntegration integration)
    {
        var key = _encryption.Decrypt(integration.ManagerKeyEncrypted);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException(
                $"GoDutch manager-key van tenant {integration.TenantId} kon niet worden ontsleuteld.");
        }

        return key;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private GoDutchManagedIntegrationStatusDto ToDto(Guid tenantId, TenantGoDutchManagedIntegration? i) => new()
    {
        TenantId = tenantId,
        V2Configured = _options.CurrentValue.HasClientCredentials,
        HasManager = i?.HasActiveManager ?? false,
        ManagerKeyStatus = i?.ManagerKeyStatus?.ToString(),
        ManagerCreatedUtc = i?.ManagerCreatedUtc,
        ManagerKeyRefreshedUtc = i?.ManagerKeyRefreshedUtc,
        ManagerSignupUrl = i?.ManagerSignupUrl,
        OnboardingId = i?.OnboardingId,
        OnboardingStatus = i?.OnboardingStatus,
        OnboardingUrl = i?.OnboardingUrl,
        OnboardingEmail = i?.OnboardingEmail,
        OnboardingStartedUtc = i?.OnboardingStartedUtc,
        OnboardingStatusCheckedUtc = i?.OnboardingStatusCheckedUtc,
        UseV2ForSync = i?.UseV2ForSync ?? false
    };
}
