using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;

/// <summary>Managed integration (GoDutch v2) per tenant: manager + onboarding.</summary>
public interface IGoDutchManagedIntegrationService
{
    Task<GoDutchManagedIntegrationStatusDto> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Maakt alleen een manager aan (geen onboarding) — voor bestaande v1-klanten. Is al een actieve
    /// manager aanwezig, dan is dit een no-op en geeft het de huidige status terug.
    /// </summary>
    Task<GoDutchManagedIntegrationStatusDto> CreateManagerOnlyAsync(
        Guid tenantId,
        CreateGoDutchManagerOnlyRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Maakt zo nodig een GoDutch-manager voor de tenant aan en start een onboarding die aan die
    /// manager is toegeschreven. Geeft de status terug, inclusief de onboarding-link voor de klant.
    /// Alleen voor NIEUWE klanten zonder bestaande GoDutch-rekening — zie <see cref="CreateManagerOnlyAsync"/>
    /// voor bestaande v1-klanten.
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

    /// <summary>
    /// Zet of de sync voor deze tenant v2 gebruikt i.p.v. v1. Inschakelen vereist een actieve manager;
    /// uitschakelen kan altijd (valt terug op v1).
    /// </summary>
    Task<GoDutchManagedIntegrationStatusDto> SetUseV2ForSyncAsync(
        Guid tenantId,
        bool enabled,
        CancellationToken cancellationToken = default);
}
