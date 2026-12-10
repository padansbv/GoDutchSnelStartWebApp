using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;

/// <summary>Managed integration (GoDutch v2) per tenant: manager + onboarding.</summary>
public interface IGoDutchManagedIntegrationService
{
    Task<GoDutchManagedIntegrationStatusDto> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Maakt zo nodig een GoDutch-manager voor de tenant aan en start een onboarding die aan die
    /// manager is toegeschreven. Geeft de status terug, inclusief de onboarding-link voor de klant.
    /// </summary>
    Task<GoDutchManagedIntegrationStatusDto> StartOnboardingAsync(
        Guid tenantId,
        StartGoDutchOnboardingRequest request,
        CancellationToken cancellationToken = default);

    Task<GoDutchManagedIntegrationStatusDto> RefreshOnboardingStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>Vernieuwt alle actieve manager-keys die GoDutch nu laat vernieuwen (dagelijkse taak).</summary>
    Task<GoDutchManagerKeyRefreshSummary> RefreshManagerKeysAsync(CancellationToken cancellationToken = default);
}
