using GoDutchSnelStartWebApp.Application.GoDutchPartner.Dtos;
using GoDutchSnelStartWebApp.Application.GoDutchPartner.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers;

/// <summary>
/// GoDutch v2 managed integration per tenant. Voorlopig beheerder-only (zie TenantAccessFilter)
/// totdat de v2-flow end-to-end tegen GoDutch is geverifieerd.
/// </summary>
[ApiController]
[Route("api/tenants/{tenantId:guid}/godutch-v2")]
public sealed class TenantGoDutchManagedIntegrationController : ControllerBase
{
    private readonly IGoDutchManagedIntegrationService _service;

    public TenantGoDutchManagedIntegrationController(IGoDutchManagedIntegrationService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(GoDutchManagedIntegrationStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<GoDutchManagedIntegrationStatusDto>> GetStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return Ok(await _service.GetStatusAsync(tenantId, cancellationToken));
    }

    [HttpPost("onboarding")]
    [ProducesResponseType(typeof(GoDutchManagedIntegrationStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<GoDutchManagedIntegrationStatusDto>> StartOnboardingAsync(
        Guid tenantId,
        [FromBody] StartGoDutchOnboardingRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await _service.StartOnboardingAsync(tenantId, request, cancellationToken));
    }

    [HttpPost("onboarding/refresh-status")]
    [ProducesResponseType(typeof(GoDutchManagedIntegrationStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<GoDutchManagedIntegrationStatusDto>> RefreshOnboardingStatusAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return Ok(await _service.RefreshOnboardingStatusAsync(tenantId, cancellationToken));
    }
}
