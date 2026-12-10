using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers;

/// <summary>
/// Partnerniveau van de GoDutch Partner-API v2. Beheerder-only (zie TenantAccessFilter).
/// </summary>
[ApiController]
[Route("api/godutch-partner")]
public sealed class GoDutchPartnerController : ControllerBase
{
    private readonly IGoDutchPartnerClient _partnerClient;

    public GoDutchPartnerController(IGoDutchPartnerClient partnerClient)
    {
        _partnerClient = partnerClient;
    }

    /// <summary>Haalt een partnertoken op en roept GET /api/v2/partners/me aan.</summary>
    [HttpGet("connection-test")]
    [ProducesResponseType(typeof(GoDutchPartnerConnectionTestDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<GoDutchPartnerConnectionTestDto>> TestConnectionAsync(CancellationToken cancellationToken)
    {
        return Ok(await _partnerClient.TestConnectionAsync(cancellationToken));
    }
}
