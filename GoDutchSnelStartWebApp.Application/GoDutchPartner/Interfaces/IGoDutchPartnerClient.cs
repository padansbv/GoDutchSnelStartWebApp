using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;

/// <summary>
/// Aanroepen tegen de GoDutch Partner-API v2 (<c>/api/v2/partners/…</c>).
/// Fouten worden als <see cref="GoDutchApiException"/> (HTTP) of
/// <see cref="GoDutchAuthenticationException"/> (token) gegooid, behalve bij de verbindingstest.
/// </summary>
public interface IGoDutchPartnerClient
{
    /// <summary>
    /// Vraagt een partnertoken aan en roept <c>GET /me</c> aan.
    /// Gooit niet bij fouten; het resultaat beschrijft wat er misging.
    /// </summary>
    Task<GoDutchPartnerConnectionTestDto> TestConnectionAsync(CancellationToken cancellationToken = default);

    /// <summary><c>POST /managers</c> met een partnertoken.</summary>
    Task<GoDutchManagerDto> CreateManagerAsync(CreateGoDutchManagerRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>POST /managers/refresh</c>; 400/404 worden vertaald naar een uitkomst i.p.v. een exception.</summary>
    Task<GoDutchManagerKeyRefreshResult> RefreshManagerKeyAsync(string managerKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>POST /onboardings</c>. Met <paramref name="managerKey"/> wordt de onboarding aan die manager
    /// toegeschreven (managed integration); zonder is het een lead-onboarding.
    /// </summary>
    Task<GoDutchOnboardingDto> CreateOnboardingAsync(
        CreateGoDutchOnboardingRequest request,
        string? managerKey,
        CancellationToken cancellationToken = default);

    /// <summary><c>GET /onboardings/{publicId}</c>.</summary>
    Task<GoDutchOnboardingDto> GetOnboardingAsync(
        string publicId,
        string? managerKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>GET /accounts</c> met een manager-scoped token. Vereist de <c>banking</c>-capability;
    /// zonder manager-key (partnertoken) geeft GoDutch <c>403 This endpoint requires a manager token.</c>
    /// </summary>
    Task<IReadOnlyList<GoDutchPartnerAccountDto>> GetAccountsAsync(
        string managerKey,
        CancellationToken cancellationToken = default);

    /// <summary><c>GET /accounts/{accountId}/transactions</c> met een manager-scoped token.</summary>
    Task<IReadOnlyList<GoDutchPartnerTransactionDto>> GetAccountTransactionsAsync(
        string accountId,
        string managerKey,
        CancellationToken cancellationToken = default);
}
