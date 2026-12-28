using GoDutchSnelStartWebApp.Portal.Models;

namespace GoDutchSnelStartWebApp.Portal.Api.Interfaces;

public interface IGoDutchBackendApiClient
{
    Task<TenantGoDutchConnectionViewModel?> GetTenantGoDutchConnectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task SaveTenantGoDutchConnectionAsync(
        Guid tenantId,
        TenantGoDutchConnectionViewModel request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GoDutchAccountLookupViewModel>> GetGoDutchAccountsAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<GoDutchConnectionTestResultViewModel> TestTenantGoDutchConnectionAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    // GoDutch v2 partnerverbinding (beheerder-only in de API)
    Task<GoDutchPartnerConnectionTestViewModel> TestGoDutchPartnerConnectionAsync(
        CancellationToken cancellationToken = default);

    // GoDutch v2 managed integration (beheerder-only in de API)
    Task<GoDutchManagedIntegrationViewModel> GetGoDutchV2StatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<GoDutchManagedIntegrationViewModel> CreateGoDutchV2ManagerOnlyAsync(
        Guid tenantId,
        CreateGoDutchManagerOnlyRequestViewModel request,
        CancellationToken cancellationToken = default);

    Task<GoDutchManagedIntegrationViewModel> StartGoDutchV2OnboardingAsync(
        Guid tenantId,
        StartGoDutchOnboardingRequestViewModel request,
        CancellationToken cancellationToken = default);

    Task<GoDutchManagedIntegrationViewModel> RefreshGoDutchV2OnboardingStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    Task<GoDutchManagedIntegrationViewModel> SetGoDutchV2UseForSyncAsync(
        Guid tenantId,
        bool enabled,
        CancellationToken cancellationToken = default);
}
