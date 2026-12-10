using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;

namespace GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;

/// <summary>Aanroepen op partnerniveau tegen de GoDutch Partner-API v2.</summary>
public interface IGoDutchPartnerClient
{
    /// <summary>
    /// Vraagt een partnertoken aan en roept <c>GET /api/v2/partners/me</c> aan.
    /// Gooit niet bij fouten; het resultaat beschrijft wat er misging.
    /// </summary>
    Task<GoDutchPartnerConnectionTestDto> TestConnectionAsync(CancellationToken cancellationToken = default);
}
